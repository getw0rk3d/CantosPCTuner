using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // The checks added with 2.5 (see TESTING.md).
    static partial class SelfTest
    {
        // 85 and 86. Back up my files, with real files in a scratch folder. The person's own folders and drives are never touched.
        static void MyBackupChecks()
        {
            string root = Path.Combine(Util.AppDir, "bk"), pc = Path.Combine(root, "pc"), usb = Path.Combine(root, "usb"), docs = Path.Combine(pc, "Documents"), pics = Path.Combine(pc, "Pictures");
            var usual = MyBackup.Usual; var drives = MyBackup.Drives; var ask = CopyDialog.Ask; var may = CopyDialog.MayStop;
            FileStream locked = null;
            Func<List<BackupFolder>> two = () => new List<BackupFolder> { new BackupFolder { Name = "Documents", Path = docs, On = true }, new BackupFolder { Name = "Pictures", Path = pics, On = true } };
            Func<CopyRun> back = () => { var r = new CopyRun(); MyBackup.Run(two(), usb, r); return r; };
            Action<string, string, int> put = (path, text, daysAgo) =>
            {
                Directory.CreateDirectory(Fs.Long(Path.GetDirectoryName(path)));
                File.WriteAllText(Fs.Long(path), text); File.SetLastWriteTimeUtc(Fs.Long(path), new DateTime(2026, 12, 21, 10, 0, 1).AddDays(-daysAgo));
            };
            Func<string, string> read = path => File.Exists(Fs.Long(path)) ? File.ReadAllText(Fs.Long(path)) : null;
            Func<string, Dictionary<string, string>> all = dir =>
            {
                var d = new Dictionary<string, string>();
                Fs.Walk(dir, (a, n, size, w) => { using (var h = System.Security.Cryptography.SHA256.Create()) d[(a + "\\" + n).Substring(dir.Length)] = Convert.ToBase64String(h.ComputeHash(File.ReadAllBytes(Fs.Long(a + "\\" + n)))) + w.ToString("s"); }, null, System.Threading.CancellationToken.None);
                return d;
            };
            try
            {
                MyBackup.Usual = two; MyBackup.Drives = () => new List<BackupDrive>();
                Directory.CreateDirectory(usb); Directory.CreateDirectory(pics);
                string deep = docs; while (deep.Length < 330) deep += @"\a folder with a long name";
                put(docs + @"\letter.txt", "first", 9); put(docs + @"\Café ñ 日本.txt", "names", 8); put(docs + @"\empty.txt", "", 7); put(docs + @"\sub\read only.txt", "ro 1", 6);
                put(deep + @"\deep.txt", "deep", 5); put(docs + @"\desktop.ini", "x", 5); put(docs + @"\~$letter.docx", "x", 5); put(pics + @"\photo.jpg", "photo", 4); put(root + @"\elsewhere\secret.txt", "x", 4);
                File.SetAttributes(docs + @"\sub\read only.txt", FileAttributes.ReadOnly);
                Util.Run(Util.Sys("cmd.exe"), "/c mklink /J \"" + docs + "\\link\" \"" + root + "\\elsewhere\"", 10000);
                bool linked = Directory.Exists(docs + @"\link");
                var before = all(pc);

                // The first one copies everything, the second one nothing.
                var r1 = back(); string dir = MyBackup.DirOn(usb), older = Path.Combine(dir, MyBackup.Older);
                var there = all(dir + @"\Documents").Concat(all(dir + @"\Pictures")).Select(k => k.Value).OrderBy(x => x).ToList();
                var want = before.Where(k => !k.Key.EndsWith("desktop.ini") && !k.Key.Contains("~$")).Select(k => k.Value).OrderBy(x => x).ToList();
                Check("backup: the first one copies all " + want.Count + " files, bytes and dates the same (long paths, other alphabets, empty, read-only)", r1.Fatal == null && r1.FailedCount == 0 && r1.DoneFiles == 6 && want.Count == 6 && there.SequenceEqual(want));
                Check("backup: a link to another folder isn't followed" + (linked ? "" : " (couldn't make one here)"), !linked || r1.Links == 1 && !File.Exists(dir + @"\Documents\link\secret.txt"));
                var r2 = back();
                Check("backup: the second one finds nothing new", r2.Fatal == null && r2.DoneFiles == 0 && r2.Same == 6 && !Directory.Exists(older) && MyBackup.Said(r2).StartsWith(L.T("Nothing new to copy.")));

                // Changed, deleted, new; then changed again the same day.
                put(docs + @"\letter.txt", "second", 2); File.SetAttributes(docs + @"\sub\read only.txt", FileAttributes.Normal); put(docs + @"\sub\read only.txt", "ro 2", 2); File.SetAttributes(docs + @"\sub\read only.txt", FileAttributes.ReadOnly);
                File.Delete(pics + @"\photo.jpg"); put(pics + @"\new.jpg", "new", 1);
                var r3 = back(); string day = Directory.Exists(older) ? Directory.GetDirectories(older).Single() : "none";
                bool once = read(day + @"\Documents\letter.txt") == "first";
                put(docs + @"\letter.txt", "third!", 0); var r4 = back();
                Check("backup: a changed file is replaced and its earlier copy kept", r3.DoneFiles == 3 && r3.Kept == 2 && once && read(dir + @"\Documents\letter.txt") == "third!" && read(dir + @"\Documents\sub\read only.txt") == "ro 2" && read(day + @"\Documents\sub\read only.txt") == "ro 1");
                Check("backup: the day's first copy stays when a file changes again", r4.DoneFiles == 1 && r4.Kept == 0 && read(day + @"\Documents\letter.txt") == "first");
                Check("backup: what you delete on the PC stays in the backup", read(dir + @"\Pictures\photo.jpg") == "photo");
                Check("backup: this PC's files weren't changed", all(pc).Count == before.Count && read(docs + @"\empty.txt") == "" && read(deep + @"\deep.txt") == "deep");

                // A file another program keeps to itself.
                put(docs + @"\mail.pst", "mail", 1); put(docs + @"\zz.txt", "zz", 1);
                locked = new FileStream(docs + @"\mail.pst", FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                var r5 = back(); locked.Dispose(); locked = null;
                Check("backup: a file in use is reported, the rest goes on: " + r5.Failed.FirstOrDefault(), r5.Fatal == null && r5.FailedCount == 1 && r5.DoneFiles == 1 && r5.Failed[0].Contains("mail.pst") && r5.Failed[0].EndsWith(L.T("it's open in another program"))
                      && !all(dir).Keys.Any(k => k.Contains("copying")) && Settings.Int("backupFailed", 0) == 1);
                var r6 = back(); Check("backup: and it's copied the next time", r6.DoneFiles == 1 && r6.FailedCount == 0 && Settings.Int("backupFailed", -1) == 0);

                // No room, a drive that isn't there, and one that vanishes.
                put(docs + @"\big.bin", new string('x', 5000), 0); var last = MyBackup.Last;
                var pairs = new List<CopyRun.Pair> { new CopyRun.Pair { Name = "Documents", From = docs, To = dir + @"\Documents" } };
                var full = new CopyRun(); full.Do(pairs, false, older, x => 1000, x => "NTFS");
                var gone = new CopyRun(); string free = "QXYZ".Select(c => c + @":\").First(x => !Directory.Exists(x)); MyBackup.Run(two(), free, gone);
                var pulled = new CopyRun(); pulled.Do(new List<CopyRun.Pair> { new CopyRun.Pair { Name = "Documents", From = docs, To = free + "Documents" } }, false, null, x => -1, x => "NTFS");
                Check("backup: too little room is said before anything is copied", full.Fatal != null && full.DoneFiles == 0 && read(dir + @"\Documents\big.bin") == null);
                Check("backup: a drive that isn't connected or gets pulled out: " + pulled.Fatal, gone.Fatal != null && pulled.Fatal != null && pulled.FailedCount == 0 && MyBackup.Last == last);

                // Stopping in the middle of a big file leaves no half copy, and doesn't count as a backup.
                Util.Run(Util.Sys("fsutil.exe"), "file createnew \"" + pics + "\\film.mp4\" 629145600", 20000);
                var cut = new CopyRun(); var task = Task.Run(() => MyBackup.Run(two(), usb, cut));
                var clock = System.Diagnostics.Stopwatch.StartNew(); while (cut.Moved < 1 << 20 && !task.IsCompleted && clock.ElapsedMilliseconds < 20000) System.Threading.Thread.Sleep(0);
                System.Threading.Thread.Sleep(5); cut.Stop(); clock.Restart(); task.Wait();
                bool whole = File.Exists(dir + @"\Pictures\film.mp4");
                Check("backup: stopped in " + clock.ElapsedMilliseconds + " ms" + (whole ? " (this drive was too fast to stop in the middle)" : ", in the middle of a file, and nothing half is left"), cut.Stopped && !all(dir).Keys.Any(k => k.Contains("copying")) && clock.ElapsedMilliseconds < 5000 && (whole || MyBackup.Last == last));
                File.Delete(pics + @"\film.mp4"); File.Delete(dir + @"\Pictures\film.mp4");

                // Putting back: only what's missing here.
                back(); File.Delete(docs + @"\zz.txt"); Directory.Delete(Fs.Long(docs + @"\a folder with a long name"), true); File.Delete(pics + @"\photo.jpg"); put(docs + @"\letter.txt", "mine, newer", -1);
                var place = MyBackup.On(usb).Single(); var look = new CopyRun(); MyBackup.Restore(place, look, true); bool only = read(docs + @"\zz.txt") == null;
                var put1 = new CopyRun(); MyBackup.Restore(place, put1, false);
                Check("put files back: " + look.Files + " missing ones, a newer file stays", look.Files == 3 && only && put1.DoneFiles == 3 && read(docs + @"\zz.txt") == "zz" && read(deep + @"\deep.txt") == "deep" && read(pics + @"\photo.jpg") == "photo" && read(docs + @"\letter.txt") == "mine, newer");

                // The drive got another letter; the note leads to it, and can't lead out of the backup.
                Settings.Set("backupTo", free); MyBackup.Drives = () => new List<BackupDrive> { new BackupDrive { Root = root }, new BackupDrive { Root = usb } };
                bool found = MyBackup.FindTarget() == usb; Settings.Set("backupId", "other"); bool other = MyBackup.FindTarget() == null; Settings.Set("backupId", place.Id);
                string evil = Path.Combine(root, "evil"); Directory.CreateDirectory(evil + @"\Fonts"); File.WriteAllLines(evil + "\\" + MyBackup.Note, new[] { "id=1", @"folder=..\..\x" + "\t" + docs, "folder=.." + "\t" + docs, @"folder=Fonts" + "\t" + Util.W + @"\Fonts", "folder=Documents\t" + Util.W });
                var bad = MyBackup.ReadNote(evil);
                Check("backup: found again when the drive has another letter", found && other);
                Check("backup: a strange note can't write outside your folders", bad.Folders.Count == 2 && MyBackup.Back(bad, two()).Count == 0);

                // Names, folders that can't be added, and what counts as the same file.
                var l = two();
                Check("backup: folders that can be added, and their names", MyBackup.NameFor(@"D:\Photos\2020") == "D_Photos_2020" && MyBackup.NameFor(@"\\nas\share\x") == "nas_share_x" && MyBackup.NameFor(@"D:\" + new string('a', 300)).Length < 100
                      && MyBackup.Refuse(@"D:\", l) != null && MyBackup.Refuse(Util.W + @"\Temp", l) != null && MyBackup.Refuse(docs + @"\sub", l) != null && MyBackup.Refuse(@"D:\x\" + MyBackup.Top, l) != null
                      && MyBackup.Refuse(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), l) != null && MyBackup.Refuse(@"D:\Photos", l) == null);
                var t0 = new DateTime(2026, 12, 21, 10, 0, 0);
                Check("backup: the same file on NTFS, exFAT and FAT32", CopyRun.Alike(5, t0, 5, t0.AddSeconds(2), false) && !CopyRun.Alike(5, t0, 6, t0, false) && !CopyRun.Alike(5, t0, 5, t0.AddSeconds(3), false) && !CopyRun.Alike(5, t0, 5, t0.AddHours(1), false) && CopyRun.Alike(5, t0, 5, t0.AddHours(-1).AddSeconds(1), true));
                Func<uint, uint, Fs.Entry> en = (a, tag) => new Fs.Entry { Name = "x", Attrs = a, Tag = tag };
                Check("backup: OneDrive's folders are followed, links aren't, files that are only online aren't downloaded", !en(0x410, 0x9000001A).IsLink && en(0x410, 0xA0000003).IsLink && en(0x400, 0xA000000C).IsLink && en(0x401620, 0x9000001A).OnlyOnline && !en(0x420, 0x9000001A).OnlyOnline);

                WeeklyBackupChecks(place, usb, free, docs, put);
                WindowBackupChecks(usb, docs, pics, read);
            }
            finally
            {
                if (locked != null) locked.Dispose();
                MyBackup.Usual = usual; MyBackup.Drives = drives; CopyDialog.Ask = ask; CopyDialog.MayStop = may;
                foreach (var k in new[] { "backupTo", "backupId", "backupLast", "backupHas", "backupFailed", "backupFolders", "backupReminded" }) Settings.Set(k, null);
                if (Directory.Exists(docs + @"\link")) Directory.Delete(docs + @"\link");
                Fs.DeleteTree(root);
            }
            Check("backup: the test left nothing behind", !Directory.Exists(root));
        }

        static void WeeklyBackupChecks(BackupPlace place, string usb, string free, string docs, Action<string, string, int> put)
        {
            string need; var now = DateTime.Now; string id = Settings.Get("backupId");
            Settings.Set("backupId", null); string none = MyBackup.Weekly(now, out need); bool quiet = need == null;
            Settings.Set("backupId", id); Settings.Set("backupTo", free); var drives = MyBackup.Drives; MyBackup.Drives = () => new List<BackupDrive>();
            Settings.SetTime("backupLast", now.AddDays(-5)); MyBackup.Weekly(now, out need); quiet &= need == null;
            Settings.SetTime("backupLast", now.AddDays(-45)); string away = MyBackup.Weekly(now, out need); bool told = need != null && need.Contains("45"); MyBackup.Weekly(now.AddDays(7), out need); bool again = need == null; MyBackup.Weekly(now.AddDays(28), out need);
            Check("weekly backup: not set up, not connected, and one reminder every four weeks", quiet && told && again && need != null && none == L.T("backup skipped (it isn't set up yet)") && away == L.T("backup skipped (its drive isn't connected)"));
            Settings.Set("backupTo", usb); put(docs + @"\weekly.txt", "w", 0); string did = MyBackup.Weekly(now, out need);
            Check("weekly backup: copies when the drive is there: " + did, need == null && did.Contains("2") && MyBackup.Last > now.AddMinutes(-1) && History.Load()[0].Area == "Weekly maintenance");
            MyBackup.Drives = drives;

            // What the Backup check and the Overview make of it.
            var day = new DateTime(2026, 12, 21, 12, 0, 0);
            Func<int, string, string, string> judge = (age, has, root) =>
            {
                var i = new BackupInput { OwnLast = day.AddDays(-age), OwnTarget = "E:", OwnNames = has.Split(' ').ToList() };
                foreach (var n in new[] { "Desktop", "Documents", "Pictures" }) i.Folders.Add(new OwnFolder { Name = n, Path = root + n, HasFiles = true, Main = true });
                string v; Sev w; Finding o; var rows = Backups.Judge(i, day, out v, out w, out o);
                return o.Sev + "|" + w + "|" + o.Title + "|" + rows.Count(f => f.Fix == "mybackup");
            };
            const string U = @"C:\Users\zqxw\";
            string a = judge(3, "Desktop Documents Pictures", U), b = judge(45, "Desktop Documents Pictures", U), c = judge(3, "Documents", U), d2 = judge(3, "Desktop Documents Pictures", U + @"OneDrive\");
            if (!L.Es) Check("backup check knows your own backup: " + a + " / " + b + " / " + c, a == "Good|Info|Your files are backed up|1" && b == "Warn|Warn|Your backup is 45 days old|1" && c == "Warn|Warn|Not backed up: Desktop, Pictures|2" && d2 == a);
        }

        static void WindowBackupChecks(string usb, string docs, string pics, Func<string, string> read)
        {
            MyBackup.Drives = () => new List<BackupDrive> { new BackupDrive { Root = usb, Label = "Zqxw", Kind = "USB drive", Format = "NTFS", Free = 50L << 30, Total = 60L << 30 } };
            Settings.Set("backupTo", usb);
            File.WriteAllText(docs + @"\window.txt", "w");
            using (var d = new CopyDialog { StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), ShowInTaskbar = false })
            {
                bool early = d.Controls.OfType<FlowLayoutPanel>().SelectMany(p => p.Controls.OfType<Button>()).First(b => b.Text == L.T("Back up now")).Enabled;
                d.Show(); Finish(Task.Delay(700)); Clicked(d, () => d.Go());
                string done = d.Says; bool copied = read(MyBackup.DirOn(usb) + @"\Documents\window.txt") == "w";
                File.Delete(docs + @"\window.txt"); string asked = null; CopyDialog.Ask = (o, t) => { asked = t; return false; };
                Clicked(d, () => d.PutBack()); bool no = read(docs + @"\window.txt") == null; CopyDialog.Ask = (o, t) => true; Clicked(d, () => d.PutBack());
                Check("backup window: " + done, !early && copied && done.StartsWith(L.T("Done.")) && d.NoteSays.Length > 0);
                Check("backup window: putting back asks first", no && asked != null && read(docs + @"\window.txt") == "w");
                d.Add(docs + @"\sub"); bool refused = d.Says.Contains(L.T("Documents")); d.Add(Path.GetDirectoryName(docs)); var l = MyBackup.Folders();
                Check("backup window: an added folder is remembered, one that's already in is refused", refused && l.Count(f => f.Own && f.On) == 1);
                Clicked(d, () => d.To(docs)); Check("backup window: a place inside what's copied is refused", d.Says == L.T("That place is inside a folder you're backing up. Pick one outside it."));
                d.Close();
            }
            Check("backup: how long it still takes", CopyDialog.ToGo(0.5, 2) == "" && CopyDialog.ToGo(0.9, 60).Contains(L.T("less than a minute left")) && CopyDialog.ToGo(0.25, 100).Contains("5") && CopyDialog.ToGo(0.1, 1000).Contains(2.5.ToString("0.#", L.Culture)));
        }

        // 87. Keyboard and mouse test, with made-up presses.
        static void KeyChecks()
        {
            using (var d = new KeysDialog(false))
            {
                var h = d.Handle; var b = d.Board; int t = 1000;
                Action<int, int, bool> tap = (vk, scan, two) => { b.Hit(vk, scan, two, true, t); t += 80; b.Hit(vk, scan, two, false, t); t += 120; };
                Check("keyboard: 104 keys, 105 with the European shape", b.Total == 104 && !b.Iso);
                tap(0x41, 0x1E, false); tap(0x41, 0x1E, false); bool slow = b.Find(0x1E).Count == 2 && b.Doubles == 0;
                for (int i = 0; i < 30; i++) { b.Hit(0x53, 0x1F, false, true, t); t += 33; } b.Hit(0x53, 0x1F, false, false, t); t += 200;
                Check("keyboard: two quick presses are fine, holding a key counts once", slow && b.Find(0x1F).Count == 1 && b.Doubles == 0 && b.Seen == 2);
                b.Hit(0x45, 0x12, false, true, t); b.Hit(0x45, 0x12, false, false, t + 60); b.Hit(0x45, 0x12, false, true, t + 76); b.Hit(0x45, 0x12, false, false, t + 90); t += 300;
                Check("keyboard: a key that presses itself twice is caught: " + d.Says, b.Doubles == 1 && b.LastTwice.Code == 0x12 && d.Says.StartsWith(b.LastTwice.Name));
                tap(0x24, 0x47, true); tap(0x24, 0x47, false); tap(0x90, 0x45, true); tap(0x13, 0x45, false); b.Hit(0x2C, 0x37, true, false, t); tap(0x6A, 0x37, false); tap(0x0D, 0x1C, true); tap(0x10, 0x36, true);
                Check("keyboard: Home, number 7, Num Lock, Pause, Print Screen and both Enters aren't mixed up", new[] { 0x147, 0x47, 0x145, 0x45, 0x137, 0x37, 0x11C, 0x36 }.All(c => b.Find(c).Count == 1) && b.Find(0x1C).Count == 0);
                b.Hit(0x11, 0x1D, false, true, t); b.Hit(0x12, 0x38, true, true, t); b.Hit(0x11, 0x1D, false, false, t + 50); b.Hit(0x12, 0x38, true, false, t + 50); t += 200;
                Check("keyboard: AltGr doesn't light up Ctrl", b.Find(0x138).Count == 1 && !b.Find(0x1D).Down);
                foreach (var c in new[] { 0x20, 0x21, 0x22, 0x23 }) b.Hit(0x44, c, false, true, t); foreach (var c in new[] { 0x20, 0x21, 0x22, 0x23 }) b.Hit(0x44, c, false, false, t + 90); t += 300;
                tap(0xAF, 0, true); tap(0xE2, 0x56, false);
                Check("keyboard: most at once, volume keys, and the extra European key", b.Most == 4 && b.Others.SequenceEqual(new[] { L.T("Volume up") }) && b.Iso && b.Total == 105 && b.Find(0x56).Count == 1 && b.Find(0x1E).Count == 2);
                bool shut = false; b.HeldEsc += () => shut = true; tap(1, 1, false); bool early = shut; b.Hit(27, 1, false, true, t); for (int i = 0; i < 50 && !shut; i++) b.Hit(27, 1, false, true, t += 33);
                Check("keyboard: Esc is a key like the others, holding it closes", !early && shut);
                d.Pad.Press(MouseButtons.Left, true, 10); d.Pad.Press(MouseButtons.Left, false, 90); d.Pad.Press(MouseButtons.Left, true, 190); d.Pad.Press(MouseButtons.Left, false, 260); bool ok = d.Pad.Doubles == 0;
                d.Pad.Press(MouseButtons.Left, true, 276); d.Pad.Press(MouseButtons.Left, false, 330); d.Pad.Wheel(120); d.Pad.Wheel(-120); d.Pad.Press(MouseButtons.XButton1, true, 400);
                Check("mouse: a double-click is fine, a button that clicks twice by itself isn't: " + d.MouseSays, ok && d.Pad.Doubles == 1 && d.Pad.LastTwice != null && d.Pad.Seen == 4);
                b.Restart(); d.Pad.Restart(); Check("keyboard and mouse: start over", b.Seen == 0 && d.Pad.Seen == 0 && b.Doubles == 0 && b.Others.Count == 0);
            }
        }

        // 88. Every window on a small laptop's screen (1366 x 768 with 125% text is about this big, and some are smaller).
        static void SmallScreenChecks()
        {
            var room = Ui.Room; int w = Ui.S(1024), hgt = Ui.S(540);
            var usual = MyBackup.Usual; var drives = MyBackup.Drives; var other = Mover.Drives; Mover.Drives = () => new List<BackupDrive>();
            var live = Enumerable.Range(0, 60).Select(i => new LiveNow { At = DateTime.Now.AddSeconds(i - 60) }).ToList();
            var wins = new Dictionary<string, Func<Form>>
            {
                { "Backup check", () => new BackupDialog(new BackupInput()) }, { "Back up my files", () => new CopyDialog() }, { "Start-up times", () => new BootHistoryDialog(new List<BootPoint>()) }, { "Broken shortcuts", () => new BrokenDialog(new List<BrokenLink>()) },
                { "What changed", () => new ChangesDialog(new Changes.Snap { When = DateTime.Now.AddDays(-7) }, new Changes.Snap { When = DateTime.Now }) }, { "An error", () => new CrashDialog("x") }, { "Crashes", () => new CrashesDialog() },
                { "Virus scan", () => new DefenderDialog(new DefenderState(), true) }, { "Removed folders", () => new HeldDialog() }, { "Keyboard", () => new KeysDialog() }, { "Live graphs", () => new LiveDialog(live, "Zqxw 9000") },
                { "Copy my setup", () => new MySetupDialog(new MySetup.Saved(), t => null, true, null) }, { "Internet check", () => new NetCheckDialog(new NetInput()) }, { "Internet use", () => new NetUseDialog(new List<NetUser>()) }, { "Watch my internet", () => new NetWatchDialog() },
                { "Leftovers", () => new LeftoverDialog("Zqxw", new List<Leftover>(), false) }, { "Restore points", () => new RestorePointsDialog() }, { "DNS", () => new DnsDialog() }, { "Scores", () => new ScoreHistoryDialog() }, { "Sleep", () => new SleepDialog() },
                { "Slow", () => new SlowDialog(new SlowInput()) }, { "Speed", () => new SpeedDialog(new List<string> { "C:\\" }, null) }, { "Not working", () => new TroublesDialog(true) }, { "Screen and sound", () => new TryOutDialog("Zqxw speakers", "Zqxw mic") },
                { "Tune up", () => new TuneUpDialog(new ScanState(), 80) }, { "Text", () => new TextDialog("x", "y") }, { "Welcome", () => new WelcomeDialog() }, { "What's new", () => new WhatsNewDialog() },
                { "Move a folder", () => new MoveDialog(null) }, { "Who's on my network", () => new NetDevicesDialog(new NetHome()) }, { "Turn off later", () => new OffDialog() },
                { "Check a part", () => { var d = new PartCheckDialog(new Adviser(MadeUpPcs()["2019"], PartList.BuiltIn(), "games"), PartList.BuiltIn()); d.Words = "i5-12400F, B660 motherboard, RTX 3070, 650W PSU, 16GB DDR5"; d.Check(); return d; } },
                { "Shopping list", () => { string was = Settings.Get("shopping"); Shop.Save(new[] { "i5-13600K", "Z690 motherboard DDR4", "RTX 4070 Ti Super", "650W PSU" }.Select(x => new ShopItem { Text = x }).ToList()); var d = new ShopDialog(new Adviser(MadeUpPcs()["2019"], PartList.BuiltIn(), "games"), PartList.BuiltIn()); Settings.Set("shopping", was); return d; } },
                { "Controller", () => new PadDialog() }, { "Webcam", () => new CamDialog(new List<string>()) }, { "Graphics card", () => new GpuDialog(new List<GpuCard> { new GpuCard { Name = "Zqxw 9000" } }) }, { "Internet speed", () => new WebSpeedDialog() }, { "Game servers", () => new PingDialog(false) }, { "Wi-Fi", () => new WifiDialog(false) }, { "Game boost", () => new BoostDialog() }, { "Similar photos", () => new PhotosDialog() }, { "Sort my Downloads", () => new SortDialog() }, { "Older versions", () => new VersionsDialog() }, { "Delete for good", () => new WipeDialog() }, { "Ready to sell", () => new SellDialog() }, { "Before and after", () => new CompareDialog(new List<Snap>()) }, { "The last minute", () => new OffSoon("off", 60) }
            };
            var bad = new List<string>(); var dark = new List<string>(); string now = "";
            System.Threading.ThreadExceptionEventHandler oops = (s, e) => bad.Add(now + ": " + e.Exception);   // an error while a window works or closes
            Application.ThreadException += oops;
            try
            {
                MyBackup.Usual = () => new List<BackupFolder>(); MyBackup.Drives = () => new List<BackupDrive>();
                Ui.Room = f => new Rectangle(0, 0, w, hgt);
                foreach (var win in wins)
                    try
                    {
                        now = win.Key;
                        using (var f = win.Value())
                        {
                            f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-30000, -30000); f.ShowInTaskbar = false; f.Show(); Finish(Task.Delay(60)); f.PerformLayout();
                            string size = f.Width + "x" + f.Height;
                            if (f.Width > w || f.Height > hgt) bad.Add(win.Key + " is " + size);
                            foreach (var b in Inner(f).OfType<Button>().Where(x => x.Visible))
                            {
                                bool scrolls = false; for (var p = b.Parent; p != null && p != f; p = p.Parent) { var sc = p as ScrollableControl; if (sc != null && sc.AutoScroll) scrolls = true; }
                                var r = f.RectangleToClient(b.RectangleToScreen(b.ClientRectangle)); var host = b.Parent.ClientRectangle;
                                if (!scrolls && (!f.ClientRectangle.Contains(r) || !host.Contains(b.Bounds))) bad.Add(win.Key + " (" + size + "): " + b.Text + " is out of sight");
                            }
                            foreach (var g in Inner(f).OfType<DataGridView>().Where(x => x.Visible && x.Height < Ui.S(90))) bad.Add(win.Key + " (" + size + "): the list is only " + g.Height + " high");
                            dark.AddRange(Unreadable(f).Select(x => win.Key + ": " + x));
                            Look17(win.Key, f, bad); f.Close();
                        }
                    }
                    catch (Exception ex) { bad.Add(win.Key + ": " + ex.GetType().Name + " " + ex.Message); }
            }
            finally { Finish(Task.Delay(100)); Application.ThreadException -= oops; Ui.Room = room; MyBackup.Usual = usual; MyBackup.Drives = drives; Mover.Drives = other; }
            foreach (var x in bad.Concat(dark)) log.AppendLine("     " + x);
            Check("every window: all text can be read in the " + (Theme.Light ? "light" : "dark") + " theme", dark.Count == 0);
            Check("small screen: " + wins.Count + " windows fit " + w + " x " + hgt + " with every button in sight", bad.Count == 0);
        }

        static IEnumerable<Control> Inner(Control c) { foreach (Control x in c.Controls) { yield return x; foreach (var y in Inner(x)) yield return y; } }
    }
}
