using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace PCTuner
{
    // One folder that lives on another drive now. A link in its old place leads there.
    class MovedFolder
    {
        public string Id, From, To, Old = "";   // Old: the copy that's still in the old place's drive, "" once it's deleted
        public string State;                    // "copying", "moved", "returning", "swapping" (the old copy takes its place again) or "back" (it's home; To is the copy that's left)
        public DateTime When;
        public long Files, Bytes;
        public string Left { get { return State == "back" ? To : Old; } }   // the copy that only takes room
    }

    // One copy with its check. The window reads the numbers while it works.
    class MoveRun
    {
        public class Item { public string Rel; public long Size; public DateTime Written; public uint Attrs; }

        public long Files, Bytes, DoneBytes;
        public string Fatal, Now = "";
        public bool Stopped, Looking = true, Checking;
        internal long InFile;
        internal int Cancel;
        public void Stop() { Stopped = true; Cancel = 1; }

        // Between 0 and 1. Every byte is written once and read back once.
        public double Part { get { return Bytes <= 0 ? 0 : Math.Min(1, (Interlocked.Read(ref DoneBytes) + Interlocked.Read(ref InFile)) / (Bytes * 2.0)); } }
        internal bool Fail(string why) { if (Fatal == null) Fatal = why; return false; }
    }

    // Repair → Move a folder to another drive. The folder is copied, every file is compared with its copy byte by byte, and only
    // then a link takes the old folder's place, so programs and shortcuts still find it. The old folder is kept, under another
    // name, until the person says it can go.
    static class Mover
    {
        const string Half = " (moving)", OldTag = " (old copy)", Coming = " (coming back)";

        // ---- What was moved ----

        static string FilePath { get { return Path.Combine(Util.AppDir, "moved.txt"); } }
        static readonly object gate = new object();

        public static List<MovedFolder> Load()
        {
            var l = new List<MovedFolder>();
            lock (gate)
                try
                {
                    if (!File.Exists(FilePath)) return l;
                    foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        var f = line.Split('\t').Select(x => { try { return Uri.UnescapeDataString(x); } catch { return x; } }).ToArray();
                        long files, bytes; DateTime when;
                        if (f.Length < 8 || f[1].Length < 4 || f[2].Length < 4 || !long.TryParse(f[6], out files) || !long.TryParse(f[7], out bytes)) continue;
                        DateTime.TryParse(f[5], null, System.Globalization.DateTimeStyles.RoundtripKind, out when);
                        l.Add(new MovedFolder { Id = f[0], From = f[1], To = f[2], Old = f[3], State = f[4], When = when, Files = files, Bytes = bytes });
                    }
                }
                catch (Exception ex) { Util.Log("Moved folders: couldn't read the list: " + ex.Message); }
            return l;
        }

        // Writes the whole list beside the old one and then takes its place, so a power cut can't leave half a list. Without a
        // list nothing is moved: it's what finds a folder again.
        static void Save(List<MovedFolder> l)
        {
            lock (gate)
            {
                Directory.CreateDirectory(Util.AppDir);
                string next = FilePath + ".new";
                using (var s = new FileStream(next, FileMode.Create, FileAccess.Write))
                {
                    var b = Encoding.UTF8.GetBytes(string.Concat(l.Select(m => string.Join("\t", new[] { m.Id, m.From, m.To, m.Old ?? "", m.State, m.When.ToString("o"), m.Files.ToString(), m.Bytes.ToString() }.Select(x => Uri.EscapeDataString(x))) + "\n")));
                    s.Write(b, 0, b.Length); s.Flush(true);
                }
                string err = Fs.Move(next, FilePath, true);
                if (err != null) throw new IOException(err);
            }
        }

        static void Put(MovedFolder m) { var l = Load(); int i = l.FindIndex(x => x.Id == m.Id); if (i >= 0) l[i] = m; else l.Add(m); Save(l); }
        static void Drop(MovedFolder m) { Save(Load().Where(x => x.Id != m.Id).ToList()); }

        // A link this program made, and where it leads: the backup goes through it, because the files are the person's own.
        public static bool Ours(string path) { return Load().Any(m => m.State == "moved" && Same(m.From, path) && Same(Target(path), m.To)); }

        static bool Same(string a, string b) { return a != null && b != null && string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }

        // ---- Where to, and what not ----

        internal static string Sandbox;   // the self-test's folder: its own rules about drives and AppData don't fit there

        internal static Func<List<BackupDrive>> Drives = () =>
        {
            var l = new List<BackupDrive>();
            foreach (var d in DriveInfo.GetDrives())
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady || d.DriveFormat != "NTFS" || d.TotalSize < 1L << 30) continue;
                    string kind = DriveHeat.KindOf(d.Name);
                    if (kind == "USB drive" || kind == "Memory card") continue;   // unplugged, the folder would be gone
                    l.Add(new BackupDrive { Root = d.Name, Label = d.VolumeLabel, Format = d.DriveFormat, Free = d.AvailableFreeSpace, Total = d.TotalSize, Kind = kind });
                }
                catch (Exception ex) { Util.Log("Move a folder, drive " + d.Name + ": " + ex.Message); }
            return l.OrderByDescending(d => d.Free).ToList();
        };

        // Why this folder can't be moved, or null. Quick: what's inside it is looked at later.
        public static string Refuse(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return L.T("the folder isn't there");
            string p = Path.GetFullPath(path).TrimEnd('\\');
            if (p.StartsWith(@"\\")) return L.T("That folder is on the network, not on this PC.");
            if (p.Length <= 3) return L.T("Pick a folder rather than a whole drive.");
            bool test = Sandbox != null && Backups.Inside(p, Sandbox);
            foreach (var known in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos }.Select(Environment.GetFolderPath).Concat(new[] { Path.Combine(Util.U, "Downloads") }))
                if (Same(known, p)) return L.T("Windows can move this one itself: right-click the folder, Properties, Location. Or pick a folder inside it.");
            if (Fs.IsProtected(p)) return L.T("That's a Windows folder. Pick one with your own files or a game.");
            if (Backups.LooksOneDrive(p) || Same(Environment.GetEnvironmentVariable("OneDrive"), p)) return L.T("OneDrive doesn't work through a link. Move its folder in OneDrive's own settings.");
            for (string up = p; up != null && up.Length > 3; up = Path.GetDirectoryName(up))
                if (Fs.IsLink(up)) return L.T("That folder is a link already: its files are somewhere else.");
            if (!test)
            {
                if (Backups.Inside(p, Path.GetDirectoryName(Util.L)) || Backups.Inside(p, Util.PD)) return L.T("Programs keep their settings there, and not all of them work through a link. Pick another folder.");
                string users = Path.GetDirectoryName(Util.U);
                if (Backups.Inside(p, users) && !Backups.Inside(p, Util.U)) return L.T("That folder belongs to another person on this PC.");
                if (new DriveInfo(Path.GetPathRoot(p)).DriveType != DriveType.Fixed) return L.T("Only folders on a built-in drive can be moved.");
            }
            if (p.Split('\\').Any(x => x.Equals("XboxGames", StringComparison.OrdinalIgnoreCase) || x.Equals("WindowsApps", StringComparison.OrdinalIgnoreCase))) return L.T("The Xbox app moves its own games: right-click the game there, Manage, Files.");
            var a = File.GetAttributes(p);
            if ((a & (FileAttributes.System | FileAttributes.Hidden)) == (FileAttributes.System | FileAttributes.Hidden)) return L.T("That's a Windows folder. Pick one with your own files or a game.");
            if (Backups.Inside(Util.AppDir, p) || Backups.Inside(Application.StartupPath, p)) return L.T("Cantos PC Tuner is running from that folder.");
            foreach (var m in Load())
                if (Backups.Inside(m.To, p) || Backups.Inside(p, m.To) || m.Old.Length > 0 && (Backups.Inside(m.Old, p) || Backups.Inside(p, m.Old))) return L.T("That folder belongs to one you moved before. Use Move back in the list below.");
            if (!PeopleMayWrite(p)) return L.T("Only administrators can change that folder, and on another drive that protection would be lost. Install the program again on the other drive instead.");
            return null;
        }

        // Whether normal users may change the folder. A program's folder that only administrators can change must stay so: a
        // program that runs as administrator from a folder anybody can write to is a way in for malware.
        internal static bool PeopleMayWrite(string dir)
        {
            try
            {
                var me = WindowsIdentity.GetCurrent().User;
                var people = new[] { me.Value, "S-1-1-0", "S-1-5-11", "S-1-5-32-545", "S-1-5-4" };
                foreach (FileSystemAccessRule r in new DirectoryInfo(dir).GetAccessControl(AccessControlSections.Access).GetAccessRules(true, true, typeof(SecurityIdentifier)))
                    if (r.AccessControlType == AccessControlType.Allow && people.Contains(r.IdentityReference.Value) && ((int)r.FileSystemRights & (0x2 | 0x10000000 | 0x40000000)) != 0) return true;
            }
            catch (Exception ex) { Util.Log("Move a folder, permissions: " + ex.Message); }
            return false;
        }

        // Programs that run from the folder now: it can't be moved under them.
        internal static List<string> RunningFrom(string dir)
        {
            return Running.Snapshot().Select(p => Running.PathOf(p.Pid)).Where(p => p != null && Backups.Inside(p, dir)).Select(Path.GetFileName).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList();
        }

        // "E:\Moved from C\Users\me\Videos\Old", with a number behind it when that's taken.
        internal static string PlaceFor(string from, string target)
        {
            string root = Path.GetPathRoot(from), rest = Sandbox != null && Backups.Inside(from, Sandbox) ? Path.GetFileName(from) : from.Substring(root.Length);
            string at = Path.Combine(target, "Moved from " + root.Substring(0, 1).ToUpperInvariant(), rest), to = at;
            for (int i = 2; Directory.Exists(Fs.Long(to)) || File.Exists(Fs.Long(to)); i++) to = at + " (" + i + ")";
            return to;
        }

        static string Free(string path) { string p = path; for (int i = 2; Directory.Exists(Fs.Long(p)) || File.Exists(Fs.Long(p)); i++) p = path + " " + i; return p; }

        // ---- Links ----

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] input, int inSize, byte[] output, int outSize, out int got, IntPtr overlapped);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool RemoveDirectoryW(string p);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(SafeFileHandle h, IntPtr buffer, int size, out int got, IntPtr overlapped);
        [DllImport("kernel32.dll")] static extern IntPtr VirtualAlloc(IntPtr at, IntPtr size, uint type, uint protect);
        [DllImport("kernel32.dll")] static extern bool VirtualFree(IntPtr at, IntPtr size, uint type);
        [DllImport("ntdll.dll")] static extern UIntPtr RtlCompareMemory(IntPtr a, IntPtr b, UIntPtr size);
        delegate uint Progress(long total, long moved, long streamSize, long streamMoved, uint stream, uint reason, IntPtr from, IntPtr to, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CopyFileExW(string from, string to, Progress progress, IntPtr data, ref int cancel, uint flags);

        static string Win(int e) { return CopyRun.Why(e); }

        // A folder link (junction), the kind that needs no administrator. Returns null, or what went wrong.
        internal static string MakeLink(string at, string to)
        {
            try { Directory.CreateDirectory(Fs.Long(at)); } catch (Exception ex) { return ex.Message; }
            byte[] sub = Encoding.Unicode.GetBytes(@"\??\" + to), print = Encoding.Unicode.GetBytes(to);
            int data = 8 + sub.Length + 2 + print.Length + 2;
            var b = new byte[8 + data];
            BitConverter.GetBytes(0xA0000003u).CopyTo(b, 0); BitConverter.GetBytes((ushort)data).CopyTo(b, 4);
            BitConverter.GetBytes((ushort)0).CopyTo(b, 8); BitConverter.GetBytes((ushort)sub.Length).CopyTo(b, 10);
            BitConverter.GetBytes((ushort)(sub.Length + 2)).CopyTo(b, 12); BitConverter.GetBytes((ushort)print.Length).CopyTo(b, 14);
            sub.CopyTo(b, 16); print.CopyTo(b, 16 + sub.Length + 2);
            int err = 0, got;
            using (var h = CreateFileW(Fs.Long(at), 0x40000000, 0, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero))
                if (h.IsInvalid || !DeviceIoControl(h, 0x000900A4, b, b.Length, null, 0, out got, IntPtr.Zero)) err = Marshal.GetLastWin32Error();
            if (err != 0) { RemoveDirectoryW(Fs.Long(at)); return Win(err); }
            return null;
        }

        // Where a folder link leads, or null when it isn't one.
        internal static string Target(string at)
        {
            using (var h = CreateFileW(Fs.Long(at), 0, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero))
            {
                var b = new byte[16384]; int got;
                if (h.IsInvalid || !DeviceIoControl(h, 0x000900A8, null, 0, b, b.Length, out got, IntPtr.Zero) || got < 16 || BitConverter.ToUInt32(b, 0) != 0xA0000003u) return null;
                int off = BitConverter.ToUInt16(b, 8), len = BitConverter.ToUInt16(b, 10);
                if (16 + off + len > got) return null;
                string s = Encoding.Unicode.GetString(b, 16 + off, len);
                return s.StartsWith(@"\??\") ? s.Substring(4) : s;
            }
        }

        // Takes the link away, never what it leads to.
        static string RemoveLink(string at) { return Target(at) == null ? L.T("the link isn't there any more") : RemoveDirectoryW(Fs.Long(at)) ? null : Win(Marshal.GetLastWin32Error()); }

        // ---- Copy and check ----

        // Everything in a folder, or null with the reason in r.Fatal. dirs: "" first, parents before what's in them.
        internal static List<MoveRun.Item> Look(string dir, MoveRun r, List<MoveRun.Item> dirs)
        {
            var l = new List<MoveRun.Item>(); var stack = new Stack<string>(); stack.Push("");
            while (stack.Count > 0)
            {
                if (r.Stopped) return null;
                string rel = stack.Pop(); r.Now = dir + rel;
                int err = Fs.Each(dir + rel, e =>
                {
                    string at = rel + "\\" + e.Name;
                    if (e.IsLink) { r.Fail(L.F("There's a link to another place inside: {0}. A folder like that is better left where it is.", dir + at)); return; }
                    if (!e.IsDir && e.OnlyOnline) { r.Fail(L.F("Some of its files are only online: {0}", dir + at)); return; }
                    if ((e.Attrs & 0x4000) != 0) { r.Fail(L.F("Windows has encrypted something inside: {0}", dir + at)); return; }
                    var i = new MoveRun.Item { Rel = at, Size = e.Size, Written = e.Written, Attrs = e.Attrs };
                    if (e.IsDir) { dirs.Add(i); stack.Push(at); } else l.Add(i);
                });
                if (err != 0 && err != 2) r.Fail(L.F("{0} couldn't be read: {1}", dir + rel, Win(err)));
                if (r.Fatal != null) return null;
            }
            return l;
        }

        // The first difference between two looks at the same folder, or null.
        static string Changed(List<MoveRun.Item> a, List<MoveRun.Item> b)
        {
            var had = a.ToDictionary(i => i.Rel, StringComparer.Ordinal);
            foreach (var i in b) { MoveRun.Item w; if (!had.TryGetValue(i.Rel, out w) || w.Size != i.Size || w.Written != i.Written) return i.Rel; had.Remove(i.Rel); }
            return had.Count > 0 ? had.Keys.First() : null;
        }

        // The first file a program has open to write in, or null. Windows doesn't show its new size and date until it's closed.
        static string Writing(string dir, List<MoveRun.Item> l)
        {
            foreach (var i in l) using (var h = CreateFileW(Fs.Long(dir + i.Rel), 0x80000000, 5, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero)) if (h.IsInvalid && Marshal.GetLastWin32Error() == 32) return i.Rel;
            return null;
        }

        // Copies a folder to a place that doesn't exist yet, and reads every copy back. What it leaves behind when it fails is
        // removed again. Returns what it copied, or null.
        static List<MoveRun.Item> Copy(string from, string to, bool own, MoveRun r)
        {
            var dirs = new List<MoveRun.Item>();
            var l = Look(from, r, dirs);
            if (l == null) return null;
            r.Files = l.Count; r.Bytes = l.Sum(i => i.Size);
            long have = MyBackup.Free(Path.GetPathRoot(to)), need = r.Bytes + l.Count * 4096L + (512L << 20);
            if (have >= 0 && need > have) { r.Fail(L.F("There isn't enough room on {0}: {1} needed, {2} free.", Path.GetPathRoot(to).TrimEnd('\\'), Util.Size(need), Util.Size(have))); return null; }
            r.Looking = false;
            bool ok = false;
            try
            {
                Directory.CreateDirectory(Fs.Long(to));
                if (own) OnlyMine(to);
                foreach (var d in dirs) Directory.CreateDirectory(Fs.Long(to + d.Rel));
                Progress p = (total, moved, a, b, c, d, e, f, g) => { Interlocked.Exchange(ref r.InFile, moved); return r.Cancel != 0 ? 1u : 0u; };
                foreach (var i in l)
                {
                    if (r.Stopped) return null;
                    r.Now = from + i.Rel;
                    if (!CopyFileExW(Fs.Long(from + i.Rel), Fs.Long(to + i.Rel), p, IntPtr.Zero, ref r.Cancel, 1))
                    {
                        int e = Marshal.GetLastWin32Error();
                        if (!r.Stopped) r.Fail(L.F("{0} couldn't be copied: {1}", from + i.Rel, Win(e)));
                        return null;
                    }
                    Interlocked.Exchange(ref r.InFile, 0); Interlocked.Add(ref r.DoneBytes, i.Size);
                }
                GC.KeepAlive(p);
                r.Checking = true;
                IntPtr buf = VirtualAlloc(IntPtr.Zero, (IntPtr)(Block * 2), 0x3000, 4);
                if (buf == IntPtr.Zero) { r.Fail(Win(8)); return null; }
                try
                {
                    foreach (var i in l)
                    {
                        r.Now = to + i.Rel;
                        string bad = Compare(from + i.Rel, to + i.Rel, i.Size, buf, r);
                        if (r.Stopped) return null;
                        if (bad != null) { r.Fail(L.F("The copy of {0} isn't the same as the original ({1}). That drive may be failing: look at Disk space → Drive health.", from + i.Rel, bad)); return null; }
                        Interlocked.Exchange(ref r.InFile, 0); Interlocked.Add(ref r.DoneBytes, i.Size);
                    }
                }
                finally { VirtualFree(buf, IntPtr.Zero, 0x8000); }
                for (int n = dirs.Count - 1; n >= 0; n--)
                    try { Directory.SetLastWriteTimeUtc(Fs.Long(to + dirs[n].Rel), dirs[n].Written); File.SetAttributes(Fs.Long(to + dirs[n].Rel), (FileAttributes)(dirs[n].Attrs & 0x7)); } catch { }
                ok = true;
                return l;
            }
            catch (Exception ex) { r.Fail(ex.Message); return null; }
            finally { if (!ok) Fs.DeleteTree(to); }
        }

        const int Block = 4 << 20;

        // Byte by byte. The copy is read past Windows' cache, so it's the drive that answers. null: the same.
        static string Compare(string a, string b, long size, IntPtr buf, MoveRun r)
        {
            using (var x = CreateFileW(Fs.Long(a), 0x80000000, 7, IntPtr.Zero, 3, 0x08000000, IntPtr.Zero))
            using (var y = CreateFileW(Fs.Long(b), 0x80000000, 7, IntPtr.Zero, 3, 0x28000000, IntPtr.Zero))
            {
                if (x.IsInvalid || y.IsInvalid) return Win(Marshal.GetLastWin32Error());
                long at = 0;
                while (at < size)
                {
                    if (r.Stopped) return null;
                    int n = (int)Math.Min(Block, size - at), g1, g2;
                    if (!ReadFile(x, buf, Block, out g1, IntPtr.Zero)) return Win(Marshal.GetLastWin32Error());
                    if (!ReadFile(y, buf + Block, Block, out g2, IntPtr.Zero)) return Win(Marshal.GetLastWin32Error());
                    if (g1 != n || g2 != n || (long)RtlCompareMemory(buf, buf + Block, (UIntPtr)(uint)n) != n) return L.F("different after {0}", Util.Size(at));
                    at += n; Interlocked.Exchange(ref r.InFile, at);
                }
                return null;
            }
        }

        // What came out of the person's own profile stays private: on another drive everybody on this PC could read it otherwise.
        static void OnlyMine(string dir)
        {
            var s = new DirectorySecurity(); s.SetAccessRuleProtection(true, false);
            foreach (var id in new IdentityReference[] { WindowsIdentity.GetCurrent().User, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null) })
                s.AddAccessRule(new FileSystemAccessRule(id, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(dir).SetAccessControl(s);
        }

        // ---- There and back ----

        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
        internal static Func<string, bool> TryAgain = text => false;   // the window asks the person

        // One at a time on this PC, and the PC doesn't fall asleep meanwhile.
        static void Alone(MoveRun r, Action work)
        {
            Mutex m; try { m = new Mutex(false, @"Global\CantosPCTuner-move"); } catch (UnauthorizedAccessException) { r.Fail(L.T("Another folder is being moved right now.")); return; }   // another person's, or one that runs as administrator
            using (m)
            {
                bool mine; try { mine = m.WaitOne(0); } catch (AbandonedMutexException) { mine = true; }
                if (!mine) { r.Fail(L.T("Another folder is being moved right now.")); return; }
                SetThreadExecutionState(0x80000001);
                try { HealNow(); work(); }
                catch (Exception ex) { r.Fail(ex.Message); }
                finally { SetThreadExecutionState(0x80000000); m.ReleaseMutex(); }
            }
        }

        // Gives a folder another name. Something may have it open for a moment (an antivirus, Explorer), or for longer.
        static string Rename(string from, string to)
        {
            while (true)
            {
                string err = null;
                for (int i = 0; i < 12; i++) { err = Fs.Move(from, to, false); if (err == null) return null; Thread.Sleep(250); }
                if (!TryAgain(L.F("Something still uses {0}. Close the programs and Explorer windows that have it open, and try again.\n\nEverything is copied and checked already.", from))) return err;
            }
        }

        // Moves a folder to another drive. The reason why it didn't work is in r.Fatal; then everything is as it was.
        public static MovedFolder Move(string from, string target, MoveRun r)
        {
            MovedFolder done = null;
            from = Path.GetFullPath(from).TrimEnd('\\');
            Alone(r, () =>
            {
                string no = Refuse(from); if (no != null) { r.Fail(no); return; }
                var busy = RunningFrom(from); if (busy.Count > 0) { r.Fail(L.F("Close this first, it runs from that folder: {0}", string.Join(", ", busy.Take(5)))); return; }
                // Whether the link can be made at all, before hours of copying.
                string probe = Free(from + Half);
                string err = MakeLink(probe, target); if (err != null) { r.Fail(Util.IsAdmin ? err : L.T("Windows doesn't allow changes beside that folder. Use \"Restart as administrator\" at the bottom left, and try again.")); return; }
                RemoveDirectoryW(Fs.Long(probe));
                var m = new MovedFolder { Id = Guid.NewGuid().ToString("N"), From = from, To = PlaceFor(from, target), Old = Free(from + OldTag), State = "copying", When = DateTime.Now };
                Put(m);
                var l = Copy(from, m.To, Backups.Inside(from, Util.U), r);
                if (l == null) { Tidy(Path.GetDirectoryName(m.To)); Drop(m); return; }
                err = Rename(from, m.Old);
                if (err != null) { Fs.DeleteTree(m.To); Tidy(Path.GetDirectoryName(m.To)); Drop(m); r.Fail(L.F("Something still uses {0}, so it stays where it was: {1}", from, err)); return; }
                // Nothing can change it under its new name: is it still what was copied?
                var again = Look(m.Old, new MoveRun(), new List<MoveRun.Item>());
                string diff = again == null ? "?" : Changed(l, again);
                if (diff == null) { err = MakeLink(from, m.To); if (err == null) diff = Changed(l, Look(from, new MoveRun(), new List<MoveRun.Item>()) ?? new List<MoveRun.Item>()); }
                else err = L.F("something changed inside while it was copied ({0}). Close the program that uses it and try again", diff);
                if (err != null || diff != null)
                {
                    if (Target(from) != null) RemoveLink(from);
                    string home = Rename(m.Old, from);
                    if (home == null) { Fs.DeleteTree(m.To); Tidy(Path.GetDirectoryName(m.To)); Drop(m); }
                    r.Fail(L.F("It stays where it was: {0}", err ?? L.T("the link didn't lead to the same files"))); return;
                }
                m.State = "moved"; m.When = DateTime.Now; m.Files = l.Count; m.Bytes = r.Bytes; Put(m);
                History.Add("Disk space", L.F("Moved {0} to {1}", Path.GetFileName(from), Path.GetPathRoot(target).TrimEnd('\\')), from + " → " + m.To, "", "", "Move it back in Repair → Move a folder to another drive.");
                done = m;
            });
            return done;
        }

        // Brings a folder home. Changes made since the move come along, because they were made on the other drive.
        public static bool Back(MovedFolder m, MoveRun r)
        {
            bool done = false;
            Alone(r, () =>
            {
                if (!Same(Target(m.From), m.To)) { r.Fail(L.F("The link at {0} isn't there any more, so this can't be done here. The files are in {1}.", m.From, m.To)); return; }
                if (!Directory.Exists(Fs.Long(m.To))) { r.Fail(L.F("Drive {0} isn't connected.", Path.GetPathRoot(m.To).TrimEnd('\\'))); return; }
                var busy = RunningFrom(m.To).Concat(RunningFrom(m.From)).Distinct().ToList(); if (busy.Count > 0) { r.Fail(L.F("Close this first, it runs from that folder: {0}", string.Join(", ", busy.Take(5)))); return; }
                string home; List<MoveRun.Item> l;
                if (m.Old.Length > 0 && Directory.Exists(Fs.Long(m.Old)))
                {
                    var now = Look(m.To, r, new List<MoveRun.Item>()); var old = now == null ? null : Look(m.Old, r, new List<MoveRun.Item>());
                    if (now == null || old == null) return;
                    if (Changed(old, now) != null) { r.Fail(L.T("Files changed since the move, so the old copy isn't enough. Press Free the space first, and then Move back.")); return; }
                    home = m.Old; l = now; r.Files = l.Count; r.Bytes = l.Sum(i => i.Size); r.DoneBytes = r.Bytes * 2;
                    m.State = "swapping"; Put(m);
                }
                else
                {
                    home = Free(m.From + Coming); m.State = "returning"; m.Old = home; Put(m);
                    l = Copy(m.To, home, false, r);
                    if (l == null) { m.State = "moved"; m.Old = ""; Put(m); return; }
                }
                string err = RemoveLink(m.From);
                if (err == null)
                {
                    // Without the link nothing writes there any more. A file that changed at the last moment stops it.
                    var again = Look(m.To, new MoveRun(), new List<MoveRun.Item>()); string diff = again == null ? "?" : Changed(l, again) ?? Writing(m.To, l);
                    err = diff != null ? L.F("something changed inside while it was copied ({0}). Close the program that uses it and try again", diff) : Rename(home, m.From);
                    if (err != null) MakeLink(m.From, m.To);
                }
                if (err != null)
                {
                    if (m.State == "returning") { Fs.DeleteTree(home); m.Old = ""; }
                    m.State = "moved"; Put(m);
                    r.Fail(L.F("It stays on {0}: {1}", Path.GetPathRoot(m.To).TrimEnd('\\'), err)); return;
                }
                m.State = "back"; m.Old = ""; m.When = DateTime.Now; m.Files = l.Count; m.Bytes = r.Bytes; Put(m);
                History.Add("Disk space", L.F("Moved {0} back", Path.GetFileName(m.From)), m.To + " → " + m.From, "", "", "Move it again in Repair → Move a folder to another drive.");
                done = true;
            });
            return done;
        }

        // Deletes the copy that isn't used any more, for good. Only when the other one is there. Returns null, or why not.
        public static string FreeSpace(MovedFolder m)
        {
            string left = m.Left;
            if (left.Length == 0) return null;
            if (m.State == "moved" && !(Same(Target(m.From), m.To) && Directory.Exists(Fs.Long(m.To)))) return L.F("The folder on {0} can't be reached right now, so the old copy stays.", Path.GetPathRoot(m.To).TrimEnd('\\'));
            if (m.State == "back" && (!Directory.Exists(Fs.Long(m.From)) || Fs.IsLink(m.From))) return L.F("{0} isn't there, so the copy stays.", m.From);
            if (m.State != "moved" && m.State != "back" || Same(left, m.From)) return L.T("Another folder is being moved right now.");
            int used = 0; Fs.Each(m.State == "moved" ? m.To : m.From, e => used++);
            if (m.Files > 0 && used == 0) return L.F("{0} is empty now, so the copy stays.", m.From);
            Fs.DeleteTree(left);
            if (Directory.Exists(Fs.Long(left))) return L.F("Not everything could be deleted: something still uses {0}. Close it and try again.", left);
            Tidy(m.State == "back" ? Path.GetDirectoryName(left) : null);
            if (m.State == "back") Drop(m); else { m.Old = ""; Put(m); }
            Util.Log("Moved folders: deleted the copy that wasn't used any more: " + left);
            return null;
        }

        // The empty folders on the way ("E:\Moved from C\Users\me") go too.
        static void Tidy(string dir) { while (dir != null && dir.IndexOf("\\Moved from ", StringComparison.Ordinal) > 0 && RemoveDirectoryW(Fs.Long(dir))) dir = Path.GetDirectoryName(dir); }

        // After a power cut or a crash in the middle of a move: puts things back the way they were, or finishes the last step.
        public static void Heal()
        {
            if (!File.Exists(FilePath)) return;
            Mutex m; try { m = new Mutex(false, @"Global\CantosPCTuner-move"); } catch (UnauthorizedAccessException) { return; }
            using (m)
            {
                bool mine; try { mine = m.WaitOne(0); } catch (AbandonedMutexException) { mine = true; }
                if (!mine) return;   // something is being moved right now
                try { HealNow(); } catch (Exception ex) { Util.Log("Moved folders: " + ex.Message); } finally { m.ReleaseMutex(); }
            }
        }

        // What the list says about a folder whose link somebody took away. null: all is well.
        public static string Lost(MovedFolder m) { return m.State != "moved" || Same(Target(m.From), m.To) ? null : L.F("The link is gone. The files are in {0}.", m.To); }

        static void HealNow()
        {
            foreach (var m in Load().Where(x => x.State == "moved" && Directory.Exists(Path.GetPathRoot(x.To)) && Target(x.From) == null && !Directory.Exists(Fs.Long(x.To)) && (x.Old.Length == 0 || !Directory.Exists(Fs.Long(x.Old))))) Drop(m);   // uninstalled, or deleted by hand
            foreach (var m in Load().Where(x => x.State == "copying" || x.State == "returning" || x.State == "swapping"))
            {
                if (!Directory.Exists(Path.GetPathRoot(m.From)) || !Directory.Exists(Path.GetPathRoot(m.To))) continue;   // that drive isn't there now
                bool there = Directory.Exists(Fs.Long(m.From)) || Target(m.From) != null, link = Same(Target(m.From), m.To), spare = m.Old.Length > 0 && Directory.Exists(Fs.Long(m.Old));
                Util.Log("Moved folders: " + m.From + " was interrupted while " + m.State);
                if (m.State == "copying")
                {
                    if (link) { m.State = "moved"; if (!spare) m.Old = ""; var r = new MoveRun(); var l = Look(m.To, r, new List<MoveRun.Item>()); if (l != null) { m.Files = l.Count; m.Bytes = l.Sum(i => i.Size); } Put(m); continue; }
                    if (!there && spare && Fs.Move(m.Old, m.From, false) != null) continue;   // tried again the next time
                    if (Directory.Exists(Fs.Long(m.From)) && !Fs.IsLink(m.From)) { Fs.DeleteTree(m.To); Tidy(Path.GetDirectoryName(m.To)); Drop(m); }
                }
                else if (link) { if (m.State == "returning") { if (spare) Fs.DeleteTree(m.Old); m.Old = ""; } m.State = "moved"; Put(m); }
                else if (!there && spare) { if (Fs.Move(m.Old, m.From, false) == null) { m.State = "back"; m.Old = ""; Put(m); } }
                else if (there && !Fs.IsLink(m.From)) { m.State = "back"; m.Old = ""; Put(m); }
            }
        }
    }

    // Repair → Move a folder to another drive, and Disk space → Drive map → Move to another drive.
    class MoveDialog : Form
    {
        readonly DataGridView grid;
        readonly ComboBox to;
        readonly Label note, says, path;
        readonly ProgressBar bar;
        readonly Button pick, go, stop, free, back, open, close;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 250 };
        List<BackupDrive> drives = new List<BackupDrive>();
        string from; MoveRun look, run;
        System.Diagnostics.Stopwatch clock;

        public static void Open(IWin32Window owner) { Open(owner, null); }
        public static void Open(IWin32Window owner, string start, string target = null) { using (var d = new MoveDialog(start) { wanted = target }) d.ShowDialog(owner); }
        string wanted;   // the drive to offer first

        internal static Func<IWin32Window, string, bool> Ask = (o, text) => MessageBox.Show(o, text, "Cantos PC Tuner", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

        internal MoveDialog(string start)
        {
            Text = L.T("Move a folder to another drive"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Ui.S(860), Ui.S(540)); MinimumSize = new Size(Ui.S(720), Ui.S(460));

            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Bg, Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), 0) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.Controls.Add(Wide("Makes room on a full drive. The folder is copied to another drive, every file is checked, and a link stays in the old place, so programs and shortcuts still find it. Good for games, videos and big collections.", Theme.Base, Theme.Muted, 4, 8));

            var r1 = Row(); r1.Controls.Add(Word("Folder"));
            pick = Ui.Btn("Pick a folder…", (s, e) => PickFolder()); r1.Controls.Add(pick);
            path = Ui.Lbl("", Theme.Base, Theme.Text); path.AutoSize = false; path.AutoEllipsis = true; path.Size = new Size(Ui.S(560), Ui.S(22)); path.Margin = new Padding(Ui.S(4), Ui.S(9), 0, 0); r1.Controls.Add(path);
            t.Controls.Add(r1);
            var r2 = Row(); r2.Controls.Add(Word("Move to"));
            to = Ui.Combo(380); to.AccessibleName = L.T("Move to"); r2.Controls.Add(to); t.Controls.Add(r2);
            note = Wide("", Theme.Base, Theme.Muted, 2, 8); t.Controls.Add(note);

            grid = Ui.Grid(); grid.AccessibleName = L.T("Folders you moved");
            Ui.Col(grid, "Folder", 34); Ui.Col(grid, "Now in", 34); Ui.Col(grid, "Size", 11).DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight; Ui.Col(grid, "What's left to do", 32);
            Ui.Wrap(grid, 3);
            Ui.Empty(grid, "Folders you move are listed here, with a button to bring them back.");
            grid.SelectionChanged += (s, e) => Enable();
            t.Controls.Add(grid);

            bar = new ThinBar { Height = Ui.S(8), Dock = DockStyle.Top, Maximum = 1000, Visible = false, Margin = new Padding(0, Ui.S(10), 0, 0) };
            t.Controls.Add(bar);
            says = Wide("", Theme.Bold, Theme.Text, 8, 4); t.Controls.Add(says);
            for (int i = 0; i < 7; i++) t.RowStyles.Add(i == 4 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            Controls.Add(t);

            var foot = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Bg, Padding = new Padding(Ui.S(16), Ui.S(8), Ui.S(8), Ui.S(4)) };
            go = Ui.Btn("Move it", async (s, e) => await Go(), true);
            stop = Ui.Btn("Stop", (s, e) => { if (run != null) { run.Stop(); stop.Enabled = false; } }); stop.Visible = false;
            free = Ui.Btn("Free the space", async (s, e) => await FreeIt());
            back = Ui.Btn("Move back", async (s, e) => await Home());
            open = Ui.Btn("Open the folder", (s, e) => { var m = Picked; if (m != null) Util.Open(m.From); });
            close = Ui.Btn("Close", (s, e) => Close());
            foreach (var b in new[] { go, stop, free, back, open, close }) foot.Controls.Add(b);
            Controls.Add(foot);
            CancelButton = close;

            to.SelectedIndexChanged += (s, e) => Where();
            tick.Tick += (s, e) => Tell();
            Mover.TryAgain = text => { try { return (bool)Invoke((Func<bool>)(() => Ask(this, text))); } catch (InvalidOperationException) { return false; } };
            FormClosing += (s, e) =>
            {
                if (look != null) look.Stop();
                if (run == null) return;
                if (e.CloseReason == CloseReason.WindowsShutDown) { run.Stop(); return; }   // put right the next time
                e.Cancel = true;   // the folder must be whole when the window goes
                if (deleting) { closing = true; return; }
                if (!Ask(this, L.T("Stop moving?\n\nThe folder stays where it was, and the half copy is removed."))) return;
                if (run == null) { e.Cancel = false; return; }   // it finished meanwhile
                run.Stop(); closing = true;
            };
            FormClosed += (s, e) => { tick.Dispose(); Mover.TryAgain = text => false; };
            Enable();
            Load += async (s, e) =>
            {
                await Task.Run(() => Mover.Heal()); if (IsDisposed) return;
                Fill(null);
                var l = await Task.Run(() => Mover.Drives()); if (IsDisposed) return;
                drives = l; ready = true; List();
                if (start != null) await From(start);
            };
        }
        bool closing, deleting, ready;

        static Label Wide(string text, Font f, Color c, int top, int bottom) { var l = Ui.Lbl(text, f, c); l.Margin = new Padding(0, Ui.S(top), 0, Ui.S(bottom)); l.Dock = DockStyle.Fill; return l; }
        static FlowLayoutPanel Row() { return new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, BackColor = Theme.Bg, Margin = new Padding(0, 0, 0, Ui.S(2)) }; }
        static Label Word(string s) { var l = Ui.Lbl(s, Theme.Bold, Theme.Text); l.AutoSize = false; l.Size = new Size(Ui.S(84), Ui.S(22)); l.Margin = new Padding(0, Ui.S(8), Ui.S(4), 0); return l; }

        MovedFolder Picked { get { return Ui.One<MovedFolder>(grid); } }
        internal string Says { get { return says.Text; } }
        internal string NoteSays { get { return note.Text; } }
        void Tell(Sev s, string text) { says.Text = text; says.ForeColor = s == Sev.Info ? Theme.Text : Theme.For(s); }

        // The moved folders, with what's still to do for each.
        void Fill(string select)
        {
            grid.Rows.Clear();
            foreach (var m in Mover.Load().Where(x => x.State == "moved" || x.State == "back").OrderByDescending(x => x.When))
            {
                string drive = Path.GetPathRoot(m.Left.Length > 0 ? m.Left : m.To).TrimEnd('\\');
                string lost = Mover.Lost(m), todo = lost != null ? lost : m.Left.Length == 0 ? L.T("Nothing: it's all done.")
                    : L.F(m.State == "back" ? "It's back. The copy on {0} still takes {1}: press Free the space." : "Try it first. The old copy on {0} still takes {1}: then press Free the space.", drive, Util.Size(m.Bytes));
                int i = grid.Rows.Add(Path.GetFileName(m.From) + " (" + Path.GetDirectoryName(m.From) + ")", m.State == "back" ? m.From : m.To, Util.Size(m.Bytes), todo);
                grid.Rows[i].Tag = m;
                if (m.Left.Length > 0 || lost != null) grid.Rows[i].Cells[3].Style.ForeColor = Theme.Warn;
                if (m.Id == select || select == null && i == 0) grid.Rows[i].Selected = true;
            }
            Enable();
        }

        void Enable()
        {
            var m = Picked; bool idle = run == null;
            pick.Enabled = to.Enabled = idle;
            go.Enabled = idle && from != null && look != null && !look.Looking && look.Fatal == null && to.SelectedItem != null;
            free.Enabled = idle && m != null && m.Left.Length > 0;
            back.Enabled = idle && m != null && m.State == "moved";
            open.Enabled = m != null;
        }

        void List()
        {
            var had = to.SelectedItem as BackupDrive;
            to.Items.Clear();
            string own = from == null ? null : Path.GetPathRoot(from);
            foreach (var d in drives.Where(d => own == null ? !string.Equals(d.Root, Path.GetPathRoot(Util.W), StringComparison.OrdinalIgnoreCase) : !string.Equals(d.Root, own, StringComparison.OrdinalIgnoreCase))) to.Items.Add(d);
            int want = wanted == null ? -1 : to.Items.Cast<BackupDrive>().ToList().FindIndex(d => d.Root.Equals(wanted, StringComparison.OrdinalIgnoreCase)); if (want >= 0) wanted = null;
            to.SelectedIndex = want >= 0 ? want : had != null && to.Items.Contains(had) ? to.Items.IndexOf(had) : to.Items.Count > 0 ? 0 : -1;
            Where();
        }

        // The line under the choices: what it is, whether it fits, and what to know about that drive.
        void Where()
        {
            var d = to.SelectedItem as BackupDrive; string text; var sev = Sev.Info;
            if (!ready) text = "";
            else if (to.Items.Count == 0) { text = L.T("This PC has no second built-in drive, so there's nowhere to move to. A USB drive doesn't work for this: unplugged, the folder would be gone."); sev = Sev.Warn; }
            else if (from == null) text = L.T("Pick a folder. Not sure which one is big? Disk space → Drive map shows it.");
            else if (look == null) text = "";
            else if (look.Fatal != null) { text = look.Fatal; sev = Sev.Warn; }
            else if (look.Looking) text = L.T("Looking at it…");
            else
            {
                text = L.F("{0}, {1}.", L.Plural(look.Files, "file", "files"), Util.Size(look.Bytes));
                if (d != null && look.Bytes + (512L << 20) > d.Free) { text += " " + L.F("There isn't enough room on {0}: {1} needed, {2} free.", d.Root.TrimEnd('\\'), Util.Size(look.Bytes), Util.Size(d.Free)); sev = Sev.Warn; }
                else if (d != null && d.Kind == "Hard disk") text += " " + L.F("{0} is a hard disk: games and programs open slower from there. For videos, pictures and downloads it makes no difference.", d.Root.TrimEnd('\\'));
            }
            note.Text = text; note.ForeColor = sev == Sev.Warn ? Theme.Warn : Theme.Muted;
            Enable();
            if (sev == Sev.Warn && look != null && !look.Looking && look.Fatal == null) go.Enabled = false;
        }

        void PickFolder()
        {
            using (var d = new FolderBrowserDialog { Description = L.T("Pick the folder to move"), ShowNewFolderButton = false })
                if (d.ShowDialog(this) == DialogResult.OK) { var t = From(d.SelectedPath); }
        }

        // The path in one line, with its middle left out when it's long: the folder's own name is what matters.
        string Short(string p)
        {
            string s = string.Copy(p) + new string(' ', 4);   // the call below writes into the text
            TextRenderer.MeasureText(s, path.Font, new Size(path.Width - Ui.S(8), path.Height), TextFormatFlags.PathEllipsis | TextFormatFlags.ModifyString | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            int end = s.IndexOf('\0'); return (end >= 0 ? s.Substring(0, end) : s).TrimEnd();
        }

        // A folder was picked: is it one that can move, and how big is it?
        internal async Task From(string p)
        {
            if (look != null) look.Stop();
            from = p; path.Text = Short(p); var r = look = new MoveRun(); Tell(Sev.Info, "");
            List();
            await Task.Run(() =>
            {
                string no = Mover.Refuse(p); if (no != null) { r.Fail(no); return; }
                var l = Mover.Look(Path.GetFullPath(p).TrimEnd('\\'), r, new List<MoveRun.Item>());
                if (l != null) { r.Files = l.Count; r.Bytes = l.Sum(i => i.Size); }
            });
            if (IsDisposed || look != r || r.Stopped) return;
            r.Looking = false; Where();
        }

        void Lock(bool on)
        {
            stop.Visible = on; stop.Enabled = true; go.Visible = !on; bar.Visible = on; bar.Value = 0; grid.Enabled = !on;
            if (on) { bar.Style = ProgressBarStyle.Marquee; clock = null; tick.Start(); } else tick.Stop();
            Enable();
        }

        void Tell()
        {
            var r = run; if (r == null) return;
            if (r.Looking) { Tell(Sev.Info, L.T("Looking at it…")); return; }
            if (clock == null) { clock = System.Diagnostics.Stopwatch.StartNew(); bar.Style = ProgressBarStyle.Continuous; }
            double part = r.Part; bar.Value = (int)(part * 1000);
            long at = Interlocked.Read(ref r.DoneBytes) + Interlocked.Read(ref r.InFile); if (r.Checking) at -= r.Bytes;
            Tell(Sev.Info, L.F(r.Checking ? "Checking: {0} of {1}" : "Copying: {0} of {1}", Util.Size(Math.Max(0, at)), Util.Size(r.Bytes)) + CopyDialog.ToGo(part, clock.Elapsed.TotalSeconds));
        }

        internal async Task Go()
        {
            var d = to.SelectedItem as BackupDrive;
            if (run != null || from == null || d == null) return;
            string p = from; var r = run = new MoveRun(); Lock(true); Tell();
            var m = await Task.Run(() => Mover.Move(p, d.Root, r));
            if (!Finish()) return;
            if (m == null) { Tell(r.Stopped ? Sev.Info : Sev.Bad, r.Stopped ? L.T("Stopped. The folder is where it was.") : r.Fatal); return; }
            from = null; look = null; path.Text = "";
            Tell(Sev.Good, L.F("Moved and checked: {0}. Open it, or start the game, to see that it works. Then press Free the space: that deletes the old copy.", L.Plural(m.Files, "file", "files")));
            Fill(m.Id); await Again();
        }

        internal async Task Home()
        {
            var m = Picked; if (run != null || m == null || m.State != "moved") return;
            var r = run = new MoveRun(); Lock(true); Tell();
            bool ok = await Task.Run(() => Mover.Back(m, r));
            if (!Finish()) return;
            if (!ok) { Tell(r.Stopped && r.Fatal == null ? Sev.Info : Sev.Bad, r.Fatal ?? L.T("Stopped. The folder is where it was.")); Fill(m.Id); return; }
            Tell(Sev.Good, L.F("It's back where it was, and checked. The copy on {0} can go: press Free the space.", Path.GetPathRoot(m.To).TrimEnd('\\')));
            Fill(m.Id); await Again();
        }

        internal async Task FreeIt()
        {
            var m = Picked; if (run != null || m == null || m.Left.Length == 0) return;
            if (!Ask(this, L.F("Delete this copy for good? It can't be undone, and it doesn't go to the Recycle Bin.\n\n{0}\n\nThe folder you use is the other one: {1}", m.Left, m.State == "back" ? m.From : m.To))) return;
            var r = run = new MoveRun(); long size = m.Bytes; Lock(true); Tell(Sev.Info, L.T("Deleting…")); tick.Stop(); stop.Enabled = false; deleting = true;
            string err = await Task.Run(() => Mover.FreeSpace(m)); deleting = false;
            if (!Finish()) return;
            if (err != null) Tell(Sev.Bad, err); else Tell(Sev.Good, L.F("{0} freed.", Util.Size(size)));
            Fill(m.Id); await Again();
        }

        // After a run: false when the window is gone, or goes now.
        bool Finish()
        {
            run = null; if (IsDisposed) return false;
            Lock(false);
            if (closing) { Close(); return false; }
            return true;
        }

        async Task Again() { var l = await Task.Run(() => Mover.Drives()); if (IsDisposed) return; drives = l; List(); }
    }
}
