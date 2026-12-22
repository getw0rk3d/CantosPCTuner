using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // One folder that can be backed up. Name is also its folder in the backup, so it stays English in every language.
    class BackupFolder
    {
        public string Name, Path;
        public bool On, Own;      // Own: a folder the person added
        public long Files = -1, Size;   // -1: not counted yet
    }

    // A drive the copies can go to.
    class BackupDrive
    {
        public string Root, Label, Format, Kind;
        public long Free, Total;
        public bool SameDisk;     // on the same disk as Windows: no help when that disk breaks
        public override string ToString()
        {
            return Root.TrimEnd('\\') + (string.IsNullOrEmpty(Label) ? "" : " " + Label) + (string.IsNullOrEmpty(Kind) ? "" : " · " + L.T(Kind)) + " · " + L.F("{0} free", Util.Size(Free));
        }
    }

    // A backup found on a drive: its folder, and what its note says.
    class BackupPlace
    {
        public string Dir, Id = "", Pc = "";
        public DateTime? Last;
        public List<KeyValuePair<string, string>> Folders = new List<KeyValuePair<string, string>>();   // name in the backup, where it came from
    }

    // One run of copying, in either direction. The window reads the numbers while it works.
    class CopyRun
    {
        // A pair of folders: everything under From goes to To.
        public class Pair { public string Name, From, To; }

        class Item { public string From, To, Name; public long Size; public bool Replaces; public string Old; }

        public long Files, Bytes, Same, DoneFiles, DoneBytes, Online, OnlineBytes, Kept, Links;   // to copy, already there, done, only in OneDrive, older copies kept
        public readonly List<string> Failed = new List<string>();   // "path: why", ready to show
        public int FailedCount;
        public string Fatal, Now = "";
        public bool Stopped, Looking = true, LookOnly;   // LookOnly: count what would be copied, and copy nothing
        long inFile;                                    // how much of the file being copied is done
        int cancel;                                     // Windows looks at this while it copies

        public long Moved { get { return Interlocked.Read(ref DoneBytes) + Interlocked.Read(ref inFile); } }
        public void Stop() { Stopped = true; cancel = 1; }

        // Between 0 and 1. A file costs time however small it is, so each one counts as 64 KB more.
        public double Part
        {
            get
            {
                double all = Bytes + Files * 65536.0;
                return all <= 0 ? 0 : Math.Min(1, (Moved + (Interlocked.Read(ref DoneFiles) + FailedCount) * 65536.0) / all);
            }
        }

        delegate uint Progress(long total, long moved, long streamSize, long streamMoved, uint stream, uint reason, IntPtr from, IntPtr to, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CopyFileExW(string from, string to, Progress progress, IntPtr data, ref int cancel, uint flags);

        const string Half = "~copying.cantos";          // a copy under way; becomes the real name when it's complete

        internal void Fail(string path, string why)
        {
            FailedCount++;
            lock (Failed) if (Failed.Count < 2000) Failed.Add(path + ": " + why);
        }

        // What Windows' error means for the person.
        internal static string Why(int e)
        {
            switch (e)
            {
                case 32: case 33: return L.T("it's open in another program");
                case 5: return L.T("Windows doesn't allow opening it");
                case 2: case 3: return L.T("it was moved or deleted meanwhile");
                case 223: return L.T("it's too big for this drive's format (FAT32 stops at 4 GB)");
                case 23: case 1117: case 1392: return L.T("the drive can't read it: it may be damaged");
                case 6000: case 6002: return L.T("it's encrypted by Windows, and this drive can't keep it that way");
                case 226: case 225: return L.T("your antivirus blocked it");
                default: return new Win32Exception(e).Message.Trim().TrimEnd('.');
            }
        }

        // Same content, as far as the size and the date tell. FAT keeps even seconds, and FAT32 the local time, so there
        // a whole hour's difference is only the clock change.
        internal static bool Alike(long size, DateTime written, long size2, DateTime written2, bool fat32)
        {
            if (size != size2) return false;
            double off = Math.Abs((written - written2).TotalSeconds);
            return off <= 2 || fat32 && Math.Abs(off - 3600) <= 2;
        }

        static readonly HashSet<string> Never = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "desktop.ini", "thumbs.db", "$RECYCLE.BIN", "System Volume Information", MyBackup.Top, Half };
        internal static bool Skip(string name) { return Never.Contains(name) || name.StartsWith("~$"); }   // ~$: Office's lock file while a document is open

        // Copies what's missing or changed. missingOnly: never touches a file that's already there (putting files back).
        // older: where a changed file's earlier copy goes; null: it's replaced.
        public void Do(List<Pair> pairs, bool missingOnly, string older, Func<string, long> free, Func<string, string> format)
        {
            var list = new List<Item>();
            var fat = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in pairs)
            {
                string root = Path.GetPathRoot(p.To);
                if (!fat.ContainsKey(root)) fat[root] = string.Equals(format(root), "FAT32", StringComparison.OrdinalIgnoreCase);
                Look(p, missingOnly, older, fat[root], list);
                if (Stopped || Fatal != null) return;
            }
            if (LookOnly) return;
            // Room for it all, on each drive that gets files, with a little left over.
            foreach (var g in pairs.GroupBy(p => Path.GetPathRoot(p.To), StringComparer.OrdinalIgnoreCase))
            {
                var under = g.Select(p => p.To.TrimEnd('\\')).ToList();
                long need = list.Where(i => under.Any(u => Backups.Inside(i.To, u))).Sum(i => i.Size), have = free(g.Key);
                if (need > 0 && have >= 0 && need + (64L << 20) > have)
                { Fatal = L.F("There isn't enough room on {0}: {1} needed, {2} free. Untick something, or use a bigger drive.", g.Key.TrimEnd('\\'), Util.Size(need), Util.Size(have)); return; }
            }
            Looking = false;
            string made = null;
            foreach (var i in list)
            {
                if (Stopped) return;
                Now = i.From + "\\" + i.Name;
                if (made != i.To)
                {
                    try { Directory.CreateDirectory(Fs.Long(i.To)); made = i.To; }
                    catch (Exception ex) { if (Gone(i.To)) return; Fail(i.To, ex.Message); continue; }
                }
                Copy(i);
                Interlocked.Exchange(ref inFile, 0);   // also after a file that failed halfway
                if (Fatal != null) return;
            }
        }

        // The other end was unplugged: say so once instead of failing every file that's left.
        bool Gone(string dir)
        {
            string root = Path.GetPathRoot(dir);
            if (Directory.Exists(root)) return false;
            Fatal = L.F("Drive {0} is gone: was it unplugged? What was copied so far is fine. Connect it and start again, and it goes on from there.", root.TrimEnd('\\'));
            return true;
        }

        void Copy(Item i)
        {
            string from = Fs.Long(i.From + "\\" + i.Name), half = Fs.Long(i.To + "\\" + Half), to = Fs.Long(i.To + "\\" + i.Name);
            Progress p = (total, moved, a, b, c, d, e, f, g) => { Interlocked.Exchange(ref inFile, moved); return cancel != 0 ? 1u : 0u; };
            Fs.DeleteFile(half);
            if (!CopyFileExW(from, half, p, IntPtr.Zero, ref cancel, 0))
            {
                int e = Marshal.GetLastWin32Error();
                GC.KeepAlive(p);
                Fs.DeleteFile(half);
                if (Stopped) return;
                if (Gone(i.To)) return;
                if (e == 112 || e == 39) { Fatal = L.F("{0} is full. What was copied so far is fine.", Path.GetPathRoot(i.To).TrimEnd('\\')); return; }
                Fail(i.From + "\\" + i.Name, Why(e));
                return;
            }
            GC.KeepAlive(p);
            string err = null; bool aside = false;
            if (i.Replaces)
            {
                // The copy from before moves aside, the first one of each day. Only then does the new one take its name.
                string old = i.Old == null ? null : i.Old + "\\" + i.Name;
                if (old != null && !Fs.FileThere(old))
                {
                    try { Directory.CreateDirectory(Fs.Long(i.Old)); err = Fs.Move(i.To + "\\" + i.Name, old, false); aside = err == null; }
                    catch (Exception ex) { err = ex.Message; }
                    if (err == null) Kept++;
                }
            }
            if (err == null) err = Fs.Move(i.To + "\\" + Half, i.To + "\\" + i.Name, i.Replaces);
            if (err != null)
            {
                if (aside) Fs.Move(i.Old + "\\" + i.Name, i.To + "\\" + i.Name, false);
                Fs.DeleteFile(half);
                if (!Gone(i.To)) Fail(i.From + "\\" + i.Name, err);
                return;
            }
            Interlocked.Exchange(ref inFile, 0); Interlocked.Add(ref DoneBytes, i.Size); Interlocked.Increment(ref DoneFiles);
        }

        // Compares both sides, folder by folder.
        void Look(Pair p, bool missingOnly, string older, bool fat32, List<Item> list)
        {
            var stack = new Stack<string>();   // folders below From, "" first
            stack.Push("");
            while (stack.Count > 0)
            {
                if (Stopped) return;
                string rel = stack.Pop(), src = p.From.TrimEnd('\\') + rel, dst = p.To.TrimEnd('\\') + rel;
                Now = src;
                var have = new Dictionary<string, Fs.Entry>(StringComparer.OrdinalIgnoreCase);
                Fs.Each(dst, e => { if (!e.IsDir) have[e.Name] = e; });
                int err = Fs.Each(src, e =>
                {
                    if (Skip(e.Name)) return;
                    if (e.IsLink && !(e.IsDir && Mover.Ours(src + "\\" + e.Name))) { if (!e.IsSystem) Links++; return; }   // following a link could go round in circles; Windows' own ones aren't worth a word
                    if (e.IsDir) { stack.Push(rel + "\\" + e.Name); return; }
                    if (e.OnlyOnline) { Online++; OnlineBytes += e.Size; return; }   // reading it would download it
                    Fs.Entry there;
                    bool exists = have.TryGetValue(e.Name, out there);
                    if (exists && (missingOnly || Alike(e.Size, e.Written, there.Size, there.Written, fat32))) { Same++; return; }
                    if (fat32 && e.Size >= 4L << 30) { Fail(src + "\\" + e.Name, Why(223)); return; }
                    list.Add(new Item { From = src, To = dst, Name = e.Name, Size = e.Size, Replaces = exists, Old = older == null ? null : older + "\\" + p.Name + rel });
                    Files++; Bytes += e.Size;
                });
                if (err != 0 && err != 2 && err != 18)
                {
                    if (Gone(src)) return;
                    Fail(src, rel.Length == 0 && err == 3 ? L.T("the folder isn't there") : Why(err));
                }
            }
        }
    }

    // Repair → Back up my files: the person's own folders, copied as normal files to another drive. Nothing in the backup
    // is ever deleted, and nothing on this PC is ever changed by a backup.
    static class MyBackup
    {
        public const string Top = "Cantos PC Tuner backup", Note = "backup.txt", Older = "Older versions";

        // ---- What ----

        [DllImport("shell32.dll")]
        static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

        static string Downloads()
        {
            IntPtr p;
            if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out p) != 0) return null;
            try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); }
        }

        // The usual folders, where they really are (OneDrive or another drive included).
        internal static Func<List<BackupFolder>> Usual = () =>
        {
            var l = new List<BackupFolder>();
            Action<string, string, bool> add = (n, p, on) => { if (!string.IsNullOrEmpty(p) && Directory.Exists(p)) l.Add(new BackupFolder { Name = n, Path = p.TrimEnd('\\'), On = on }); };
            add("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), true);
            add("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), true);
            add("Pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), true);
            add("Music", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), true);
            add("Videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), true);
            add("Downloads", Downloads(), false);
            return l;
        };

        // A folder the person added: its whole path in one name ("D_Photos_2020"), so two folders called "Photos" don't mix.
        internal static string NameFor(string path)
        {
            string n = path.TrimEnd('\\').Replace(":", "").Replace('\\', '_').Trim('_', ' ', '.');
            foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
            if (n.Length > 100) n = n.Substring(0, 60) + "_" + ((uint)Stable(path)).ToString("x8");
            return n.Length == 0 ? "Folder" : n;
        }
        static int Stable(string s) { unchecked { int h = 17; foreach (char c in s.ToUpperInvariant()) h = h * 31 + c; return h; } }

        // The list as the person left it.
        public static List<BackupFolder> Folders()
        {
            var l = Usual();
            var t = Settings.Table("backupFolders");
            if (t == null) return l;
            foreach (var f in l) { bool on; if (t.TryGetValue(f.Name, out on)) f.On = on; }
            foreach (var kv in t.Where(k => k.Value && k.Key.Contains("\\") && !l.Any(f => Same(f.Path, k.Key)))) l.Add(new BackupFolder { Name = NameFor(kv.Key), Path = kv.Key, On = true, Own = true });
            return l;
        }

        public static void Save(List<BackupFolder> l)
        {
            Settings.SetTable("backupFolders", l.Where(f => f.On || !f.Own).ToDictionary(f => f.Own ? f.Path : f.Name, f => f.On, StringComparer.OrdinalIgnoreCase));
        }

        static bool Same(string a, string b) { return string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }

        // Why this folder can't be added, or null.
        internal static string Refuse(string path, List<BackupFolder> l)
        {
            if (path.TrimEnd('\\').Length <= 2) return L.T("Pick a folder rather than a whole drive.");
            if (Backups.Inside(path, Util.W) || Backups.Inside(path, Util.PF) || Same(path, Path.GetPathRoot(Util.W) + "Users")) return L.T("That's a Windows folder. Pick one with your own files.");
            if (Same(path, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))) return L.T("That folder also has the settings and caches of every program. Pick the folders inside it that you need.");
            if (path.IndexOf("\\" + Top, StringComparison.OrdinalIgnoreCase) >= 0) return L.T("That folder is a backup already.");
            var f = l.FirstOrDefault(x => Backups.Inside(path, x.Path));
            return f == null ? null : L.F("It's already included in {0}.", f.Own ? f.Path : L.T(f.Name));
        }

        // Files and bytes in a folder, leaving out what a backup leaves out.
        public static void Count(BackupFolder f, CancellationToken stop)
        {
            long n = 0, size = 0;
            var stack = new Stack<string>(); stack.Push(f.Path);
            while (stack.Count > 0 && !stop.IsCancellationRequested)
            {
                string dir = stack.Pop();
                Fs.Each(dir, e =>
                {
                    if (e.IsLink || CopyRun.Skip(e.Name)) return;
                    if (e.IsDir) stack.Push(dir + "\\" + e.Name);
                    else if (!e.OnlyOnline) { n++; size += e.Size; }
                });
            }
            if (!stop.IsCancellationRequested) { f.Size = size; f.Files = n; }
        }

        // ---- Where ----

        internal static Func<List<BackupDrive>> Drives = () =>
        {
            var l = new List<BackupDrive>();
            string sys = Path.GetPathRoot(Util.W); int own = DriveHeat.NumberOf(sys);
            foreach (var d in DriveInfo.GetDrives())
                try
                {
                    if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable || !d.IsReady || Same(d.Name, sys) || d.TotalSize < 1L << 30) continue;
                    int n = DriveHeat.NumberOf(d.Name);
                    l.Add(new BackupDrive { Root = d.Name, Label = d.VolumeLabel, Format = d.DriveFormat, Free = d.AvailableFreeSpace, Total = d.TotalSize, Kind = DriveHeat.KindOf(d.Name), SameDisk = n >= 0 && n == own });
                }
                catch (Exception ex) { Util.Log("Backup, drive " + d.Name + ": " + ex.Message); }
            return l.OrderBy(d => d.SameDisk).ThenByDescending(d => d.Kind == "USB drive").ThenByDescending(d => d.Free).ToList();
        };

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetDiskFreeSpaceExW(string dir, out ulong mine, out ulong total, out ulong free);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetVolumeInformationW(string root, StringBuilder label, int labelSize, IntPtr serial, IntPtr longest, IntPtr flags, StringBuilder format, int formatSize);

        // Also for a folder on the network. -1: unknown.
        internal static long Free(string root) { ulong mine, total, free; return GetDiskFreeSpaceExW(root.TrimEnd('\\') + "\\", out mine, out total, out free) ? (long)Math.Min(mine, long.MaxValue) : -1; }
        internal static string Format(string root)
        {
            var b = new StringBuilder(64);
            return GetVolumeInformationW(root.TrimEnd('\\') + "\\", null, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, b, b.Capacity) ? b.ToString() : "";
        }

        static string Clean(string s) { foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_'); return s.Trim(); }

        // "E:\Cantos PC Tuner backup\MYPC - me": a drive can hold more than one PC's files.
        public static string DirOn(string target) { return Path.Combine(target, Top, Clean(Environment.MachineName + " - " + Environment.UserName)); }

        // The note in the backup's folder says what it is; the id finds it again when Windows gives the drive another letter.
        internal static BackupPlace ReadNote(string dir)
        {
            try
            {
                string f = Path.Combine(dir, Note);
                if (!File.Exists(f)) return null;
                var p = new BackupPlace { Dir = dir };
                foreach (var line in File.ReadAllLines(f, Encoding.UTF8))
                {
                    int i = line.IndexOf('='); if (i <= 0) continue;
                    string k = line.Substring(0, i), v = line.Substring(i + 1);
                    if (k == "id") p.Id = v;
                    else if (k == "pc") p.Pc = v;
                    else if (k == "last") { DateTime t; if (DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t)) p.Last = t; }
                    else if (k == "folder") { int t = v.IndexOf('\t'); if (t > 0 && Safe(v.Substring(0, t))) p.Folders.Add(new KeyValuePair<string, string>(v.Substring(0, t), v.Substring(t + 1))); }
                }
                return p.Id.Length == 0 ? null : p;
            }
            catch (Exception ex) { Util.Log("Backup note in " + dir + ": " + ex.Message); return null; }
        }

        // A name in the note is a folder right inside the backup, never a way out of it.
        static bool Safe(string name) { return name.Length > 0 && name != "." && name != ".." && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0; }

        internal static void WriteNote(BackupPlace p)
        {
            var l = new List<string> { "Files copied by Cantos PC Tuner. They're normal files: open or copy them like any others.", "id=" + p.Id, "pc=" + p.Pc };
            if (p.Last.HasValue) l.Add("last=" + p.Last.Value.ToString("o", CultureInfo.InvariantCulture));
            l.AddRange(p.Folders.Select(f => "folder=" + f.Key + "\t" + f.Value));
            string file = Path.Combine(p.Dir, Note);
            File.WriteAllLines(file + ".new", l, new UTF8Encoding(true));
            string err = Fs.Move(file + ".new", file, true);
            if (err != null) throw new IOException(err);
        }

        // Every backup on a drive or in a folder the person picked (the folder itself, or one inside it).
        public static List<BackupPlace> On(string target)
        {
            var l = new List<BackupPlace>();
            foreach (var root in new[] { target, Path.Combine(target, Top) })
            {
                var one = ReadNote(root); if (one != null) l.Add(one);
                try { if (Directory.Exists(root)) foreach (var d in Directory.GetDirectories(root)) { one = ReadNote(d); if (one != null) l.Add(one); } } catch { }
            }
            return l.GroupBy(p => p.Dir.TrimEnd('\\'), StringComparer.OrdinalIgnoreCase).Select(g => g.First()).OrderByDescending(p => p.Last ?? DateTime.MinValue).ToList();
        }

        // Where the last backup went: the same place, or the drive that has it now. null: not connected.
        public static string FindTarget()
        {
            string to = Settings.Get("backupTo"), id = Settings.Get("backupId");
            if (string.IsNullOrEmpty(to) || string.IsNullOrEmpty(id)) return null;
            Func<string, bool> has = t => { var p = ReadNote(DirOn(t)); return p != null && p.Id == id; };
            if (has(to)) return to;
            if (to.TrimEnd('\\').Length > 2) return null;   // a folder on the network or deeper in a drive
            return Drives().Select(d => d.Root).FirstOrDefault(has);
        }

        public static DateTime? Last { get { return Settings.Time("backupLast"); } }

        // ---- The work ----

        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);

        // One backup at a time, the weekly one included. null: it ran (look at the run for what happened).
        static string Alone(Action a)
        {
            using (var m = new Mutex(false, "CantosPCTuner.Backup"))
            {
                bool mine;
                try { mine = m.WaitOne(0); } catch (AbandonedMutexException) { mine = true; }
                if (!mine) return L.T("A backup is already running.");
                SetThreadExecutionState(0x80000001);   // the PC doesn't fall asleep meanwhile
                try { a(); return null; }
                finally { SetThreadExecutionState(0x80000000); m.ReleaseMutex(); }
            }
        }

        public static void Run(List<BackupFolder> what, string target, CopyRun run, string by = "Backup")
        {
            string dir = DirOn(target);
            var on = what.Where(f => f.On).ToList();
            var started = DateTime.Now;
            string err = null;
            try
            {
                err = Alone(() =>
                {
                    Directory.CreateDirectory(dir);
                    var place = ReadNote(dir) ?? new BackupPlace { Dir = dir, Id = Guid.NewGuid().ToString("N") };
                    place.Pc = Environment.MachineName;
                    foreach (var f in on) { place.Folders.RemoveAll(x => Same(x.Key, f.Name)); place.Folders.Add(new KeyValuePair<string, string>(f.Name, f.Path)); }
                    WriteNote(place);   // also shows whether the drive can be written to at all
                    Settings.Set("backupTo", target); Settings.Set("backupId", place.Id);
                    run.Do(on.Select(f => new CopyRun.Pair { Name = f.Name, From = f.Path, To = Path.Combine(dir, f.Name) }).ToList(), false,
                           Path.Combine(dir, Older, started.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), Free, Format);
                    if (run.Stopped || run.Fatal != null || run.FailedCount > 0 && run.DoneFiles + run.Same == 0) return;
                    place.Last = started; WriteNote(place);
                    Settings.SetTime("backupLast", started);
                    Settings.Set("backupHas", string.Join("\n", on.Select(f => f.Name)));
                    Settings.SetInt("backupFailed", run.FailedCount);
                });
            }
            catch (Exception ex) { err = Directory.Exists(Path.GetPathRoot(target)) ? L.F("Couldn't write to {0}: {1}", target, ex.Message) : L.F("Drive {0} isn't connected.", target.TrimEnd('\\')); Util.Log("Backup: " + ex); }
            if (err != null) run.Fatal = err;
            foreach (var f in run.Failed.Take(200)) Util.Log("Backup, not copied: " + f);
            if (run.DoneFiles > 0 || run.Fatal == null && !run.Stopped)
                History.Add(by, L.F("Backed up your files to {0}", target.TrimEnd('\\')), Said(run), "", "", "Your files on this PC weren't changed. The copies are normal files in the folder \"Cantos PC Tuner backup\".");
        }

        // Puts back what's missing on this PC. A file that's still here is never touched, whichever is newer.
        public static void Restore(BackupPlace from, CopyRun run, bool lookOnly)
        {
            string err = null;
            try
            {
                err = Alone(() =>
                {
                    var pairs = Back(from, Usual());
                    run.LookOnly = lookOnly;
                    run.Do(pairs, true, null, Free, Format);
                });
            }
            catch (Exception ex) { err = ex.Message; Util.Log("Putting files back: " + ex); }
            if (err != null) run.Fatal = err;
            if (!lookOnly && run.DoneFiles > 0) History.Add("Backup", L.F("Put {0} back from the backup", L.Plural(run.DoneFiles, "file", "files")), Said(run), "", "", "Delete the files you don't want back.");
        }

        // The usual folders go where they are on this PC now; an added one goes back to its old place if that drive exists.
        internal static List<CopyRun.Pair> Back(BackupPlace from, List<BackupFolder> usual)
        {
            var l = new List<CopyRun.Pair>();
            foreach (var f in from.Folders)
            {
                string src = Path.Combine(from.Dir, f.Key);
                if (!Directory.Exists(src)) continue;
                var here = usual.FirstOrDefault(u => Same(u.Name, f.Key));
                string to = here != null ? here.Path : f.Value.Contains("\\") && Path.IsPathRooted(f.Value) && Directory.Exists(Path.GetPathRoot(f.Value)) ? f.Value : null;
                if (to != null && !Backups.Inside(to, Util.W) && !Backups.Inside(to, Util.PF)) l.Add(new CopyRun.Pair { Name = f.Key, From = src, To = to });
            }
            return l;
        }

        // "1,234 files copied (5.6 GB). 20,000 were already there."
        public static string Said(CopyRun r)
        {
            string s = r.DoneFiles == 0 && r.FailedCount == 0 ? L.T("Nothing new to copy.") : L.F("{0} copied ({1}).", L.Plural(r.DoneFiles, "file", "files"), Util.Size(r.DoneBytes));
            if (r.Same > 0) s += " " + L.F("{0} already there.", L.Plural(r.Same, "file", "files"));
            if (r.Kept > 0) s += " " + L.F("{0} changed: the earlier copy is in Older versions.", L.Plural(r.Kept, "file", "files"));
            if (r.Online > 0) s += " " + L.F("{0} skipped: only in OneDrive, not on this PC.", L.Plural(r.Online, "file", "files"));
            if (r.Links > 0) s += " " + L.F("{0} to another place skipped.", L.Plural(r.Links, "link", "links"));
            if (r.FailedCount > 0) s += " " + L.F("{0} couldn't be copied.", L.Plural(r.FailedCount, "file", "files"));
            return s;
        }

        // Weekly maintenance: the same folders to the same drive, when it's connected. Returns what to say in the summary;
        // need: what the person should know, if anything.
        public static string Weekly(DateTime now, out string need)
        {
            need = null;
            if (string.IsNullOrEmpty(Settings.Get("backupId"))) return L.T("backup skipped (it isn't set up yet)");
            string target = FindTarget();
            var last = Last;
            if (target == null)
            {
                var said = Settings.Time("backupReminded");   // once every four weeks is enough
                if (last.HasValue && (now - last.Value).TotalDays >= 30 && (!said.HasValue || (now - said.Value).TotalDays >= 27))
                {
                    need = L.F("Your files were last backed up {0} days ago: connect the backup drive", (int)(now - last.Value).TotalDays);
                    Settings.SetTime("backupReminded", now);
                }
                return L.T("backup skipped (its drive isn't connected)");
            }
            var run = new CopyRun();
            Run(Folders(), target, run, "Weekly maintenance");
            if (run.Fatal != null) { need = L.F("The backup didn't finish: {0}", run.Fatal.TrimEnd('.')); return L.T("the backup didn't finish"); }
            return L.F("backed up {0}", L.Plural(run.DoneFiles, "file", "files"));
        }
    }

    class CopyDialog : Form
    {
        readonly DataGridView grid;
        readonly ComboBox to;
        readonly Label note, says;
        readonly ProgressBar bar;
        readonly Button go, stop, back, add, open, close, other, which;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 250 };
        readonly CancellationTokenSource counting = new CancellationTokenSource();
        List<BackupFolder> folders;
        List<BackupDrive> drives = new List<BackupDrive>();
        string custom;               // a folder picked by hand
        BackupPlace place;           // the backup that's in the chosen place, if any
        long room = -1;              // free there
        bool beside;                 // on the same disk as Windows
        CopyRun run;
        System.Diagnostics.Stopwatch clock;
        bool filling;

        public static void Open(IWin32Window owner) { using (var d = new CopyDialog()) d.ShowDialog(owner); }

        internal CopyDialog()
        {
            Text = L.T("Back up my files"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Ui.S(860), Ui.S(560)); MinimumSize = new Size(Ui.S(700), Ui.S(440));

            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Bg, Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), 0) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.Controls.Add(Wide("Copies your files to a USB or second drive as normal files that open on any PC. The next time only what's new or changed is copied. Nothing in the backup is ever deleted, and when a file changed, its earlier copy is kept too.", Theme.Base, Theme.Muted, 4, 8));

            var r1 = Row(); r1.Controls.Add(Word("Copy to"));
            to = Ui.Combo(380); to.AccessibleName = L.T("Copy to"); r1.Controls.Add(to);
            other = Ui.Btn("Another place…", (s, e) => PickPlace()); r1.Controls.Add(other);
            t.Controls.Add(r1);
            note = Wide("", Theme.Base, Theme.Muted, 0, 8); t.Controls.Add(note);

            grid = Ui.Grid(); grid.MultiSelect = false; grid.AccessibleName = L.T("What to copy");
            Ui.CheckCol(grid);
            Ui.Col(grid, "Folder", 18); Ui.Col(grid, "Where it is", 50);
            foreach (var h in new[] { "Files", "Size" }) { var c = Ui.Col(grid, h, 13); c.DefaultCellStyle.Alignment = c.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight; c.SortMode = DataGridViewColumnSortMode.NotSortable; }
            grid.CellValueChanged += (s, e) => { if (e.ColumnIndex == 0 && e.RowIndex >= 0 && !filling) Ticked(); };
            t.Controls.Add(grid);

            bar = new ProgressBar { Height = Ui.S(8), Dock = DockStyle.Top, Maximum = 1000, Visible = false, Margin = new Padding(0, Ui.S(10), 0, 0) };
            t.Controls.Add(bar);
            says = Wide("", Theme.Bold, Theme.Text, 8, 4); t.Controls.Add(says);
            for (int i = 0; i < 6; i++) t.RowStyles.Add(i == 3 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            Controls.Add(t);

            var foot = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Bg, Padding = new Padding(Ui.S(16), Ui.S(8), Ui.S(8), Ui.S(4)) };
            go = Ui.Btn("Back up now", async (s, e) => await Go(), true);
            stop = Ui.Btn("Stop", (s, e) => { if (run != null) { run.Stop(); stop.Enabled = false; } }); stop.Visible = false;
            add = Ui.Btn("Add a folder…", (s, e) => PickFolder());
            back = Ui.Btn("Put files back…", async (s, e) => await PutBack());
            open = Ui.Btn("Open the backup", (s, e) => { if (place != null) Util.Open(place.Dir); });
            which = Ui.Btn("Which ones?", (s, e) => ShowFailed()); which.Visible = false;
            close = Ui.Btn("Close", (s, e) => Close());
            foreach (var b in new[] { go, stop, which, add, back, open, close }) foot.Controls.Add(b);
            go.Enabled = back.Enabled = open.Enabled = false;   // until a drive is found
            Controls.Add(foot);
            CancelButton = close;

            to.SelectedIndexChanged += async (s, e) => { if (!filling) await Seek(); };
            tick.Tick += (s, e) => Tell();
            FormClosing += (s, e) =>
            {
                if (run == null) return;
                if (!run.Looking && !MayStop(this)) { e.Cancel = true; return; }
                if (run != null) run.Stop();
            };
            FormClosed += (s, e) => { counting.Cancel(); tick.Dispose(); later.Dispose(); };
            later.Tick += async (s, e) => { later.Stop(); if (run == null) await FindDrives(); };
            Load += async (s, e) => { Fill(MyBackup.Folders()); await FindDrives(); };
        }

        // A drive that's plugged in or taken out shows in the list by itself.
        readonly System.Windows.Forms.Timer later = new System.Windows.Forms.Timer { Interval = 1200 };
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            int what = m.Msg == 0x219 ? (int)m.WParam.ToInt64() : 0;   // WM_DEVICECHANGE: arrived, gone
            if ((what == 0x8000 || what == 0x8004) && later != null && !IsDisposed) { later.Stop(); later.Start(); }
        }

        internal static Func<IWin32Window, bool> MayStop = o => MessageBox.Show(o, L.T("Stop the backup?\n\nWhat's copied so far stays, and the next backup goes on from there."), "Cantos PC Tuner", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        internal static Func<IWin32Window, string, bool> Ask = (o, text) => MessageBox.Show(o, text, "Cantos PC Tuner", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

        static Label Wide(string text, Font f, Color c, int top, int bottom)
        {
            var l = Ui.Lbl(text, f, c); l.Margin = new Padding(0, Ui.S(top), 0, Ui.S(bottom)); l.Dock = DockStyle.Fill;   // wraps at the table's width
            return l;
        }
        static FlowLayoutPanel Row() { return new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Bg, Margin = new Padding(0, 0, 0, Ui.S(2)) }; }
        static Label Word(string s) { var l = Ui.Lbl(s, Theme.Bold, Theme.Text); l.Margin = new Padding(0, Ui.S(8), Ui.S(10), 0); return l; }

        void Fill(List<BackupFolder> l)
        {
            folders = l; filling = true;
            grid.Rows.Clear();
            foreach (var f in l) grid.Rows[grid.Rows.Add(f.On, f.Own ? Path.GetFileName(f.Path) : L.T(f.Name), f.Path, "…", "…")].Tag = f;
            grid.ClearSelection(); filling = false;
            var stop = counting.Token;
            Task.Run(() =>
            {
                foreach (var f in l)
                {
                    if (f.Files < 0) MyBackup.Count(f, stop);
                    if (stop.IsCancellationRequested) return;
                    try { BeginInvoke((Action)Counted); } catch (InvalidOperationException) { return; }
                }
            });
        }

        void Counted()
        {
            foreach (DataGridViewRow r in grid.Rows)
            {
                var f = (BackupFolder)r.Tag;
                if (f.Files >= 0) { r.Cells[3].Value = f.Files.ToString("N0", L.Culture); r.Cells[4].Value = Util.Size(f.Size); }
            }
            Where();
        }

        async Task FindDrives()
        {
            Tell(Sev.Info, L.T("Looking for drives…"));
            string found = null;
            var l = await Task.Run(() => { found = MyBackup.FindTarget(); return MyBackup.Drives(); });
            if (IsDisposed) return;
            drives = l;
            string saved = Settings.Get("backupTo");
            if (custom == null && found != null && !l.Any(d => Same(d.Root, found))) custom = found;   // a folder picked last time
            Tell(Sev.Info, "");
            await List(found ?? saved);
        }

        static bool Same(string a, string b) { return a != null && b != null && string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }

        async Task List(string pick)
        {
            filling = true; to.Items.Clear();
            foreach (var d in drives) to.Items.Add(d);
            if (custom != null) to.Items.Add(custom);
            int at = to.Items.Cast<object>().ToList().FindIndex(o => Same(o is BackupDrive ? ((BackupDrive)o).Root : o as string, pick));
            to.SelectedIndex = at >= 0 ? at : to.Items.Count > 0 ? 0 : -1;
            filling = false;
            await Seek();
        }

        // What's in the chosen place. In the background: a disk that sleeps needs seconds to answer.
        async Task Seek()
        {
            string t = Target; place = null; room = -1; beside = false; Where();
            if (t == null) return;
            BackupPlace p = null; long free = -1; bool own = false;
            await Task.Run(() =>
            {
                p = MyBackup.ReadNote(MyBackup.DirOn(t)) ?? MyBackup.On(t).FirstOrDefault(); free = MyBackup.Free(t);
                int n = DriveHeat.NumberOf(Path.GetPathRoot(t)); own = n >= 0 && n == DriveHeat.NumberOf(Path.GetPathRoot(Util.W));
            });
            if (IsDisposed || t != Target) return;
            place = p; room = free; beside = own; Where();
        }

        string Target
        {
            get { var d = to.SelectedItem as BackupDrive; return d != null ? d.Root : custom != null && Same(to.SelectedItem as string, custom) ? custom : null; }
        }

        // The line under the drive: what's on it, or what to watch out for.
        void Where()
        {
            string text; var sev = Sev.Info;
            var same = Target == null ? new List<BackupFolder>() : folders.Where(f => f.On && Same(Path.GetPathRoot(f.Path), Path.GetPathRoot(Target))).ToList();
            long size = folders.Where(f => f.On && f.Files >= 0).Sum(f => f.Size);
            if (Target == null) { text = L.T("No other drive found. Connect a USB drive or an external hard disk: it appears here by itself."); sev = Sev.Warn; }
            else if (beside) { text = L.T("This is on the same disk as Windows: if that disk breaks, the copies are gone too. A USB drive is safer."); sev = Sev.Warn; }
            else if (same.Count > 0) { text = L.F("{0}: already on this drive, so a copy here doesn't protect it if the drive breaks. Use another drive for it.", string.Join(", ", same.Select(f => f.Own ? f.Path : L.T(f.Name)))); sev = Sev.Warn; }
            else if (place != null && place.Last.HasValue) text = place.Pc == Environment.MachineName ? L.F("Last backup here: {0}.", When(place.Last.Value)) : L.F("Has a backup of the PC {0} from {1}.", place.Pc, When(place.Last.Value));
            else if (size > room && room >= 0) { text = L.F("What's ticked is {0}, and there's {1} free. Untick something, or use a bigger drive.", Util.Size(size), Util.Size(room)); sev = Sev.Warn; }
            else text = L.T("No backup here yet. The first one takes the longest.");
            if (sev == Sev.Info && size > 0) text += " " + L.F("Ticked: {0}.", Util.Size(size));
            note.Text = text; note.ForeColor = sev == Sev.Warn ? Theme.Warn : Theme.Muted;
            go.Enabled = run == null && Target != null && folders.Any(f => f.On);
            open.Enabled = place != null; back.Enabled = run == null && place != null;
        }

        static string When(DateTime t) { return t.ToString("d", L.Culture) + ", " + t.ToString("t", L.Culture); }

        void Ticked()
        {
            foreach (DataGridViewRow r in grid.Rows) ((BackupFolder)r.Tag).On = (r.Cells[0].Value as bool?) == true;
            MyBackup.Save(folders); Where();
        }

        void PickFolder()
        {
            using (var d = new FolderBrowserDialog { Description = L.T("Pick a folder to back up too"), ShowNewFolderButton = false })
                if (d.ShowDialog(this) == DialogResult.OK) Add(d.SelectedPath);
        }

        internal void Add(string path)
        {
            string no = MyBackup.Refuse(path, folders);
            if (no != null) { Tell(Sev.Warn, no); return; }
            // A folder that holds one added before takes its place.
            var l = folders.Where(f => !(f.Own && Backups.Inside(f.Path, path))).ToList();
            l.Add(new BackupFolder { Name = MyBackup.NameFor(path), Path = path.TrimEnd('\\'), On = true, Own = true });
            MyBackup.Save(l); Tell(Sev.Info, ""); Fill(l); Where();
        }

        void PickPlace()
        {
            using (var d = new FolderBrowserDialog { Description = L.T("Pick where the copies go: a folder on another drive or on your network"), ShowNewFolderButton = true })
                if (d.ShowDialog(this) == DialogResult.OK) { var t = To(d.SelectedPath); }
        }

        internal async Task To(string path)
        {
            var d = drives.FirstOrDefault(x => Same(x.Root, path));
            if (d == null)
            {
                // The backup's own folder was picked: the place is the one above it.
                int i = path.IndexOf("\\" + MyBackup.Top, StringComparison.OrdinalIgnoreCase);
                if (i > 0) path = path.Substring(0, i) + (i == 2 ? "\\" : "");
                if (folders.Any(f => f.On && Backups.Inside(path, f.Path))) { Tell(Sev.Warn, L.T("That place is inside a folder you're backing up. Pick one outside it.")); return; }
                if (!drives.Any(x => Same(x.Root, path))) custom = path;
            }
            Tell(Sev.Info, ""); await List(path);
        }

        void Tell(Sev sev, string text) { says.Text = text; says.ForeColor = sev == Sev.Info ? Theme.Text : Theme.For(sev); }
        internal string Says { get { return says.Text; } }
        internal string NoteSays { get { return note.Text; } }

        void Lock(bool on)
        {
            grid.ReadOnly = on; grid.Enabled = !on; to.Enabled = other.Enabled = add.Enabled = !on;
            stop.Visible = on; stop.Enabled = true; go.Visible = !on; bar.Visible = on; bar.Value = 0;
            if (on) { bar.Style = ProgressBarStyle.Marquee; which.Visible = false; clock = null; tick.Start(); } else { tick.Stop(); Where(); }
        }

        // While it copies: "1,204 of 5,310 files · 2.1 of 8.4 GB · about 4 minutes left".
        void Tell()
        {
            var r = run; if (r == null) return;
            if (r.Looking) { Tell(Sev.Info, L.F("Comparing: {0}", L.Plural(r.Files + r.Same, "file", "files")) + (r.Files > 0 && r.Same > 0 ? " · " + L.F("{0} new or changed", r.Files.ToString("N0", L.Culture)) : "")); return; }
            if (clock == null) { clock = System.Diagnostics.Stopwatch.StartNew(); bar.Style = ProgressBarStyle.Continuous; }
            double part = r.Part; bar.Value = (int)(part * 1000);
            Tell(Sev.Info, L.F("{0} of {1}", r.DoneFiles.ToString("N0", L.Culture), L.Plural(r.Files, "file", "files")) + " · " + L.F("{0} of {1}", Util.Size(r.Moved), Util.Size(r.Bytes)) + ToGo(part, clock.Elapsed.TotalSeconds));
        }

        internal static string ToGo(double part, double secs)
        {
            if (secs < 5 || part < 0.01) return "";
            double left = secs / part - secs;
            return " · " + (left < 60 ? L.T("less than a minute left") : left < 5400 ? L.F("about {0} left", L.Plural((long)Math.Round(left / 60), "minute", "minutes")) : L.F("about {0} hours left", (left / 3600).ToString("0.#", L.Culture)));
        }

        internal async Task Go()
        {
            if (run != null || Target == null) return;
            string target = Target; var r = run = new CopyRun(); var what = folders.ToList();
            MyBackup.Save(folders);
            Lock(true); Tell();
            await Task.Run(() => MyBackup.Run(what, target, r));
            run = null; if (IsDisposed) return;
            if (r.Fatal != null) Tell(Sev.Bad, r.Fatal);
            else if (r.Stopped) Tell(Sev.Info, L.F("Stopped. What was copied so far ({0}) stays in the backup, and the next one goes on from there.", L.Plural(r.DoneFiles, "file", "files")));
            else Tell(r.FailedCount > 0 ? Sev.Warn : Sev.Good, (r.FailedCount > 0 ? "" : L.T("Done.") + " ") + MyBackup.Said(r) + (r.DoneFiles > 0 && Removable(target) ? " " + L.T("Before you unplug the drive, use Safely Remove Hardware by the clock.") : ""));
            await Finished(r);
        }

        static bool Removable(string target) { try { return DriveHeat.KindOf(Path.GetPathRoot(target)) == "USB drive"; } catch { return false; } }

        List<string> failed = new List<string>();
        async Task Finished(CopyRun r)
        {
            Lock(false);
            failed = r.Failed.ToList(); which.Visible = failed.Count > 0;
            await Seek();
            var d = to.SelectedItem as BackupDrive; if (d != null && room >= 0) { d.Free = room; to.Invalidate(); }
        }

        void ShowFailed()
        {
            TextDialog.Show(this, "Not copied", L.T("These files weren't copied. Close the programs that use them and back up again: only what's missing is copied.") + "\r\n\r\n" + string.Join("\r\n", failed.Take(2000)));
        }

        internal async Task PutBack()
        {
            var place = this.place;
            if (run != null || place == null) return;
            var look = run = new CopyRun(); Lock(true); Tell();
            await Task.Run(() => MyBackup.Restore(place, look, true));
            run = null; if (IsDisposed) return;
            Lock(false);
            if (look.Fatal != null) { Tell(Sev.Bad, look.Fatal); return; }
            if (look.Files == 0) { Tell(Sev.Good, L.T("Nothing is missing: every file in the backup is on this PC too.")); return; }
            if (!Ask(this, L.F("In the backup from {1}, but not on this PC: {0} ({2}). Put back?\n\nFiles that are still on this PC stay as they are. Files you deleted on purpose come back too.",
                               L.Plural(look.Files, "file", "files"), place.Last.HasValue ? When(place.Last.Value) : place.Pc, Util.Size(look.Bytes)))) { Tell(Sev.Info, ""); return; }
            var r = run = new CopyRun(); Lock(true); Tell();
            await Task.Run(() => MyBackup.Restore(place, r, false));
            run = null; if (IsDisposed) return;
            if (r.Fatal != null) Tell(Sev.Bad, r.Fatal);
            else if (r.Stopped) Tell(Sev.Info, L.F("Stopped. Put back so far: {0}.", L.Plural(r.DoneFiles, "file", "files")));
            else Tell(r.FailedCount > 0 ? Sev.Warn : Sev.Good, L.F("{0} put back ({1}).", L.Plural(r.DoneFiles, "file", "files"), Util.Size(r.DoneBytes)) + (r.FailedCount > 0 ? " " + L.F("{0} couldn't be copied.", L.Plural(r.FailedCount, "file", "files")) : ""));
            await Finished(r);
        }
    }
}
