using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // Repair → Delete for good. Two things: files that nobody should bring back, and what was deleted earlier from a drive.
    static class Wipe
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr template);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(IntPtr h, uint code, int[] into, int inSize, byte[] outOf, int outSize, out int got, IntPtr o);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, [Out] uint[] info);
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);

        // true: an SSD or a stick without moving parts; false: a hard drive; null: it doesn't say.
        internal static Func<string, bool?> Solid = root =>
        {
            IntPtr h = CreateFileW(@"\\.\" + root.TrimEnd('\\'), 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); if (h == new IntPtr(-1)) return null;
            try { var b = new byte[12]; int n; return DeviceIoControl(h, 0x2D1400, new[] { 7, 0, 0 }, 12, b, 12, out n, IntPtr.Zero) && n >= 9 ? b[8] == 0 : (bool?)null; } finally { CloseHandle(h); }
        };

        static readonly byte[] noise = new byte[(8 << 20) + 65536]; static readonly Random at = new Random();
        static void Stir() { using (var r = new RNGCryptoServiceProvider()) r.GetBytes(noise); }

        // ---- Free space ----

        internal class Fill { public long Done, Goal; public volatile bool Stop; public string Error; public Stopwatch Clock = Stopwatch.StartNew(); }

        // Fills what's free with random data and gives it straight back. The files are gone as soon as they're closed, also when this
        // program or the PC stops halfway. Existing files aren't touched. limit: the self-test's few megabytes.
        internal static void FreeSpace(string root, Fill f, long limit = long.MaxValue, string where = null)
        {
            bool windows = Util.W.StartsWith(root, StringComparison.OrdinalIgnoreCase); long keep = windows ? 2L << 30 : 64L << 20, most = string.Equals(MyBackup.Format(root), "FAT32", StringComparison.OrdinalIgnoreCase) ? 3L << 30 : 64L << 30;
            string dir = where ?? (windows ? Path.Combine(Util.AppDir, "wipe") : Path.Combine(root, "CantosPCTuner-wipe")); var open = new List<FileStream>(); SetThreadExecutionState(0x80000001);
            try
            {
                Directory.CreateDirectory(dir); long free = MyBackup.Free(root); f.Goal = Math.Min(limit, Math.Max(0, free - keep)); long room = f.Goal; Stir(); const int step = 8 << 20;
                while (!f.Stop && f.Done < f.Goal)
                {
                    var s = new FileStream(Path.Combine(dir, Guid.NewGuid().ToString("N") + ".tmp"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.DeleteOnClose | FileOptions.WriteThrough); open.Add(s);
                    for (long n = 0; n < most && !f.Stop && f.Done < f.Goal; )
                    {
                        if (MyBackup.Free(root) < keep + step && limit == long.MaxValue) { f.Goal = f.Done; break; }   // something else is using the drive too
                        int part = (int)Math.Min(step, f.Goal - f.Done); s.Write(noise, at.Next(0, 65536), part); n += part; f.Done += part; if (n % (1L << 30) == 0) Stir();
                    }
                    s.Flush(true);
                }
            }
            catch (IOException ex) { if ((ex.HResult & 0xFFFF) != 112) f.Error = ex.Message; }   // 112: full, which is the aim
            catch (UnauthorizedAccessException) { f.Error = L.T("Windows doesn't let this program write there. Start it as administrator and try again."); }
            finally { foreach (var s in open) try { s.Dispose(); } catch (IOException) { } try { if (Directory.Exists(dir)) Directory.Delete(dir, false); } catch (Exception) { } SetThreadExecutionState(0x80000000); }
        }

        // ---- Files ----

        // Why these can't be taken, or null.
        internal static string Refuse(string path)
        {
            if (Fs.IsProtected(path) || Directory.Exists(path) && Fs.TooBroad(path) || new[] { Util.PF, Util.PF86, Util.PD, Util.R, Util.L }.Any(d => !string.IsNullOrEmpty(d) && Backups.Inside(path, d) && !Backups.Inside(path, Path.GetTempPath()) && !Backups.Inside(path, Util.AppDir))) return L.F("{0} belongs to Windows or a program. Only your own files can be deleted here.", path);
            if (Fs.IsLink(path)) return L.F("{0} is a link to another place.", path); return null;
        }

        // The files in what was picked. dirs: the folders, the deepest first.
        internal static List<string> Files(IEnumerable<string> picked, List<string> dirs)
        {
            var l = new List<string>();
            foreach (var p in picked)
            {
                if (File.Exists(p)) { l.Add(p); continue; } var todo = new Stack<string>(); todo.Push(p.TrimEnd('\\')); var here = new List<string>();
                while (todo.Count > 0) { string d = todo.Pop(); here.Add(d); Fs.Each(d, e => { if (e.IsLink) return; if (e.IsDir) todo.Push(d + "\\" + e.Name); else l.Add(d + "\\" + e.Name); }); } here.Reverse(); dirs.AddRange(here);
            }
            return l.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // Writes over all of it, takes its name away, and deletes it. null, or why not: then it's still there as it was.
        internal static string One(string path, Action<long> moved, Func<bool> stop)
        {
            string p = Fs.Long(path); if (Fs.IsProtected(path)) return L.T("it belongs to Windows");
            try
            {
                var a = File.GetAttributes(p); if ((a & FileAttributes.ReparsePoint) != 0 || ((int)a & 0x441000) != 0) return L.T("it's also online (OneDrive): delete it there"); if ((a & FileAttributes.ReadOnly) != 0) File.SetAttributes(p, FileAttributes.Normal);
                using (var s = new FileStream(p, FileMode.Open, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    var info = new uint[13]; if (!GetFileInformationByHandle(s.SafeFileHandle, info) || info[10] != 1) return L.T("the same file is also in another folder under another name");   // writing over it would ruin that one too
                    long len = (s.Length + 4095) / 4096 * 4096;   // up to the end of its last block
                    for (long n = 0; n < len; ) { if (stop()) return L.T("stopped halfway: what's in it is already ruined"); int part = (int)Math.Min(4 << 20, len - n); s.Write(noise, at.Next(0, 65536), part); n += part; moved(part); } s.Flush(true); s.SetLength(0); s.Flush(true);
                }
                string bare = Path.Combine(Path.GetDirectoryName(path), Guid.NewGuid().ToString("N").Substring(0, 12) + ".tmp"); if (Fs.Move(path, bare, false) != null) bare = path; File.Delete(Fs.Long(bare)); return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        internal static int Shred(List<string> files, List<string> dirs, Action<long> moved, Func<bool> stop, List<string> bad)
        {
            int ok = 0; Stir(); foreach (var f in files) { if (stop()) break; string why = One(f, moved, stop); if (why == null) ok++; else bad.Add(Path.GetFileName(f) + ": " + why); }
            foreach (var d in dirs) try { if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); } catch (Exception) { }
            // Nothing went wrong and a folder is still there: something in it was left out on purpose.
            if (bad.Count == 0 && !stop()) foreach (var d in dirs.Where(d => Directory.Exists(d) && !dirs.Any(o => o.Length < d.Length && Backups.Inside(d, o)))) bad.Add(Path.GetFileName(d) + ": " + L.T("it stays, because something in it can't be taken here, like a link to another place"));
            return ok;
        }
    }

    class WipeDialog : CardDialog
    {
        readonly ComboBox drive; readonly Button go, add, addDir, kill; readonly Label says, picked, answer, about; readonly ThinBar bar, bar2; readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 500 };
        readonly List<string> roots = new List<string>(), mine = new List<string>(); Wipe.Fill fill; bool shredding, halt; long moved, whole;
        internal static Func<IWin32Window, string, bool> Ask = (o, text) => MessageBox.Show(o, text, "Cantos PC Tuner", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        internal static long Limit = long.MaxValue; internal static string Where; internal string Said { get { return says.Text; } } internal string Told { get { return answer.Text; } }

        public static void Open(IWin32Window owner) { using (var d = new WipeDialog()) d.ShowDialog(owner); }
        internal WipeDialog() : base("Delete for good", 660)
        {
            var a = Part("Files nobody should bring back", "The Recycle Bin and a normal delete leave what was in a file on the drive until something else needs the room. Here it's written over first. There's no way back, also not for you.");
            add = Ui.Btn("Add files…", (s, e) => { using (var d = new OpenFileDialog { Multiselect = true, Title = L.T("Files to delete for good"), CheckFileExists = true, DereferenceLinks = false }) if (d.ShowDialog(this) == DialogResult.OK) Add(d.FileNames); });
            addDir = Ui.Btn("Add a folder…", (s, e) => { using (var d = new FolderBrowserDialog { Description = L.T("The folder to delete for good, with everything in it"), ShowNewFolderButton = false }) if (d.ShowDialog(this) == DialogResult.OK) Add(new[] { d.SelectedPath }); });
            kill = Ui.Btn("Delete for good", async (s, e) => { if (shredding) halt = true; else await Shred(); }, true); Row(a, add, addDir, kill); picked = Ui.Lbl("", Theme.Base, Theme.Muted); picked.MaximumSize = new Size(Inside, 0); picked.Margin = new Padding(0, Ui.S(8), 0, 0); picked.Visible = false; a.Controls.Add(picked);
            bar2 = Bar(a); answer = Says(a);
            var b = Part("What was deleted earlier", "Fills the free space of a drive once with random data and gives it straight back, so that nothing you deleted before can be brought back. Your files stay as they are. For before you sell or give away a drive."); drive = Ui.Combo(330); drive.AccessibleName = L.T("Drive");
            foreach (var d in DriveInfo.GetDrives()) try { if (d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable)) { roots.Add(d.Name); drive.Items.Add(d.Name.TrimEnd('\\') + (d.VolumeLabel.Length > 0 ? "  " + d.VolumeLabel : "") + "  (" + L.F("{0} free", Util.Size(d.AvailableFreeSpace)) + ")"); } } catch (IOException) { }
            go = Ui.Btn("Wipe the free space", async (s, e) => { if (fill != null) fill.Stop = true; else await Free(); }, true); Row(b, drive, go); about = Ui.Lbl("", Theme.Base, Theme.Muted); about.MaximumSize = new Size(Inside, 0); about.Margin = new Padding(0, Ui.S(8), 0, 0); b.Controls.Add(about); bar = Bar(b); says = Says(b);
            Part(null, "Good to know: restore points, backups and OneDrive can hold older copies of the same files. On an SSD no program can promise that every last bit is gone, because the drive itself decides where it writes. To give away the whole PC, use \"Get this PC ready to sell\".");
            drive.SelectedIndexChanged += (s, e) => About(); if (roots.Count > 0) drive.SelectedIndex = 0; tick.Tick += (s, e) => Going(); Buttons(); Ready();
            FormClosing += (s, e) => { if (fill != null) fill.Stop = true; if (shredding) { halt = true; e.Cancel = true; } }; FormClosed += (s, e) => tick.Dispose();
        }

        ThinBar Bar(Control parent) { var b = new ThinBar { Width = Inside, Height = Ui.S(8), Maximum = 1000, Visible = false, Margin = new Padding(0, Ui.S(12), 0, 0) }; parent.Controls.Add(b); return b; }
        void About() { bool? solid = drive.SelectedIndex < 0 ? null : Wipe.Solid(roots[drive.SelectedIndex]); about.Text = L.T(solid == true ? "This drive has no moving parts (an SSD or a stick). An SSD clears deleted files by itself soon after, so this is rarely needed, and it uses up a little of its life." : solid == false ? "This is a hard drive: it can take hours. You can stop at any time." : "It can take hours. You can stop at any time."); }
        void Buttons() { bool idle = fill == null && !shredding; add.Enabled = addDir.Enabled = drive.Enabled = idle; go.Enabled = !shredding && roots.Count > 0; go.Text = L.T(fill != null ? "Stop" : "Wipe the free space"); kill.Enabled = shredding ? !halt : idle && mine.Count > 0; kill.Text = L.T(shredding ? "Stop" : "Delete for good"); }

        internal void Add(IEnumerable<string> paths)
        {
            Tell(answer, Sev.Info, ""); foreach (var p in paths) { string no = Wipe.Refuse(p); if (no != null) { Tell(answer, Sev.Warn, no); continue; } if (!mine.Contains(p, StringComparer.OrdinalIgnoreCase)) mine.Add(p); }
            picked.Text = mine.Count == 0 ? "" : string.Join("\n", mine.Take(8)) + (mine.Count > 8 ? "\n" + L.F("… and {0} more", mine.Count - 8) : ""); picked.Visible = mine.Count > 0; Buttons();
        }

        internal async Task Shred()
        {
            kill.Enabled = add.Enabled = addDir.Enabled = go.Enabled = false;   // counting a big folder takes a moment: one press is enough
            var dirs = new List<string>(); var files = await Task.Run(() => Wipe.Files(mine, dirs)); long size = files.Sum(f => { try { return new FileInfo(Fs.Long(f)).Length; } catch (Exception) { return 0; } }); if (closing || IsDisposed) return;
            if (!Ask(this, L.F("Delete {0} ({1}) for good?", L.Plural(files.Count, "file", "files"), Util.Size(size)) + "\n\n" + string.Join("\n", mine.Take(6)) + (mine.Count > 6 ? "\n…" : "") + "\n\n" + L.T("They don't go to the Recycle Bin. Nobody can bring them back, this program included."))) { Buttons(); return; }
            shredding = true; halt = false; moved = 0; whole = Math.Max(1, size); bar2.Value = 0; bar2.Visible = true; Tell(answer, Sev.Info, L.T("Writing over them…")); Buttons(); tick.Start(); var bad = new List<string>(); int ok = 0;
            await Task.Run(() => ok = Wipe.Shred(files, dirs, n => Interlocked.Add(ref moved, n), () => halt, bad)); shredding = false; tick.Stop(); if (ok > 0) History.Add("Disk space", L.F("Deleted {0} for good", L.Plural(ok, "file", "files")), "", "", "", "This can't be brought back."); if (IsDisposed) return;
            bar2.Visible = false; mine.Clear(); picked.Visible = false; Tell(answer, bad.Count > 0 ? Sev.Warn : Sev.Good, L.F("{0} gone for good.", L.Plural(ok, "file", "files")) + (bad.Count > 0 ? "\n" + string.Join("\n", bad.Take(6)) + (bad.Count > 6 ? "\n…" : "") : "")); Buttons();
        }

        internal async Task Free()
        {
            string root = roots[drive.SelectedIndex]; if (!Ask(this, L.F("Wipe the free space of {0}?", root.TrimEnd('\\')) + "\n\n" + L.T("Your files stay as they are. The drive is nearly full while this runs, so close other programs first."))) return;
            var f = fill = new Wipe.Fill(); bar.Value = 0; bar.Visible = true; Buttons(); Tell(says, Sev.Info, L.T("Starting…")); tick.Start(); await Task.Run(() => Wipe.FreeSpace(root, f, Limit, Where)); fill = null; tick.Stop();
            if (f.Error == null && f.Done > 0) History.Add("Disk space", L.F("Wiped the free space of {0}", root.TrimEnd('\\')), L.F("{0} written over", Util.Size(f.Done)), "", "", "Your files weren't changed."); if (closing || IsDisposed) return; bar.Visible = false; Buttons();
            Tell(says, f.Error != null ? Sev.Bad : f.Stop ? Sev.Warn : Sev.Good, f.Error ?? (f.Stop ? L.F("Stopped after {0}. Start again to do all of it.", Util.Size(f.Done)) : L.F("Done: {0} of free space written over. What was deleted there before can't be brought back.", Util.Size(f.Done))));
        }

        void Going()
        {
            if (shredding) bar2.Value = (int)Math.Min(1000, 1000 * Interlocked.Read(ref moved) / whole); var f = fill; if (f == null || f.Goal <= 0) return; double part = Math.Min(1, (double)f.Done / f.Goal); bar.Value = (int)(1000 * part);
            Tell(says, Sev.Info, L.F("{0} of {1}", Util.Size(f.Done), Util.Size(f.Goal)) + CopyDialog.ToGo(part, f.Clock.Elapsed.TotalSeconds));
        }
    }

    // Repair → Get this PC ready to sell: the steps in the right order. It opens each place; the person does it.
    class SellDialog : CardDialog
    {
        class Step { public string Id, Title, Text, Button; public Action<IWin32Window> Open; }
        readonly Label says; readonly List<CheckBox> ticks = new List<CheckBox>();
        static readonly Step[] Steps =
        {
            new Step { Id = "backup", Title = "Back up your files", Text = "Copy them to a USB or second drive that you keep, and open two or three of the copies to check them.", Button = "Back up my files", Open = o => CopyDialog.Open(o) },
            new Step { Id = "setup", Title = "Save your list of programs", Text = "Then the next PC can get the same programs and settings in one go. Keep the file with your backup.", Button = "Save my setup…", Open = o => { string err; if (SettingsPage.SaveSetup(o, MySetup.Write(t => t.IsOn(), DateTime.Now), out err) == null && err != null) MessageBox.Show(o, L.F("The file couldn't be saved:\n\n{0}", err), "Cantos PC Tuner", MessageBoxButtons.OK, MessageBoxIcon.Warning); } },
            new Step { Id = "licences", Title = "Free your paid programs", Text = "Office, Adobe, games and others count the PCs they're on: sign out of them inside each program, and write down the keys you'll need again." },
            new Step { Id = "accounts", Title = "Sign out of your accounts", Text = "The browser (check that its passwords are synced first), OneDrive, mail, chat and game launchers.", Button = "Accounts in Windows", Open = o => Util.Open("ms-settings:emailandaccounts") },
            new Step { Id = "device", Title = "Take the PC off your Microsoft account", Text = "On the page that opens, find this PC and choose Remove device. Otherwise the new owner's PC stays in your list.", Button = "Microsoft's page", Open = o => Util.Open("https://account.microsoft.com/devices") },
            new Step { Id = "drives", Title = "Second drives and sticks", Text = "Take out what you keep. For a drive that goes along: delete your files on it, then wipe its free space.", Button = "Delete for good", Open = o => WipeDialog.Open(o) },
            new Step { Id = "reset", Title = "Reset the PC, as the last step", Text = "Choose Reset PC, then \"Remove everything\". Under \"Change settings\", turn on \"Clean data\": it takes hours longer, and then your files can't be brought back. A laptop has to be plugged in.", Button = "Recovery in Windows", Open = o => Util.Open("ms-settings:recovery") },
            new Step { Id = "handover", Title = "Hand it over", Text = "When the first screen of a new Windows shows (pick your country), hold the power button to turn it off. Add the charger, the keyboard and the box." },
        };

        public static void Open(IWin32Window owner) { using (var d = new SellDialog()) d.ShowDialog(owner); }
        internal SellDialog() : base("Get this PC ready to sell", 660)
        {
            var head = Part("Step by step, from the top", "Nothing happens by itself: each button only opens the right place. Tick what's done; the ticks stay when you close this."); says = Says(head); var on = Settings.Table("sellSteps") ?? new Dictionary<string, bool>(); int n = 0;
            foreach (var s in Steps)
            {
                var step = s; var p = Part(null, null); bool done; on.TryGetValue(s.Id, out done); p.Padding = new Padding(Ui.S(16), Ui.S(6), Ui.S(16), Ui.S(10)); var t = Tick("", done); t.Text = ++n + ".  " + L.T(s.Title); t.Font = Theme.Bold; t.Margin = new Padding(0, Ui.S(4), 0, 0); p.Controls.Add(t); ticks.Add(t);
                var l = Ui.Lbl(s.Text, Theme.Base, Theme.Muted); l.MaximumSize = new Size(Inside - Ui.S(24), 0); l.Margin = new Padding(Ui.S(24), Ui.S(2), 0, 0); p.Controls.Add(l); if (s.Button != null) { var b = Ui.Btn(s.Button, (x, e) => step.Open(this)); b.Margin = new Padding(Ui.S(24), Ui.S(8), 0, 0); p.Controls.Add(b); }
                t.CheckedChanged += (x, e) => { var d = Settings.Table("sellSteps") ?? new Dictionary<string, bool>(); d[step.Id] = t.Checked; Settings.SetTable("sellSteps", d); Count(); };
            }
            var again = Ui.Btn("Start over", (s, e) => { foreach (var t in ticks) t.Checked = false; }); foot.Controls.Add(again); Count(); Ready();
        }
        void Count() { int n = ticks.Count(t => t.Checked); Tell(says, n == ticks.Count ? Sev.Good : Sev.Info, n == ticks.Count ? L.T("All done. Good luck with the sale!") : L.F("{0} of {1} done", n, ticks.Count)); }
        internal List<CheckBox> Boxes { get { return ticks; } }
    }
}
