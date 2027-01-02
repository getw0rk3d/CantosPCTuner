using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PCTuner
{
    // The checks of 2.7's file tools. Everything happens to files made here, in a folder of the test's own.
    static partial class SelfTest
    {
        static string Own(string name) { string d = Path.Combine(Util.AppDir, "files-" + name); if (Directory.Exists(d)) Directory.Delete(d, true); Directory.CreateDirectory(d); return d; }
        static string Put(string path, string text, DateTime when) { Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path, text); File.SetCreationTime(path, when); File.SetLastWriteTime(path, when); return path; }

        static Bitmap Scene(int w, int h, int kind, float brighter = 0)
        {
            var b = new Bitmap(w, h); int up = (int)(brighter * 255); Func<int, int, int, Color> c = (r, g, u) => Color.FromArgb(Math.Min(255, r + up), Math.Min(255, g + up), Math.Min(255, u + up));
            using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; using (var sky = new LinearGradientBrush(new Rectangle(0, 0, w, h), kind == 1 ? c(30, 60, 160) : c(200, 120, 40), kind == 1 ? c(190, 210, 230) : c(20, 30, 20), kind == 1 ? 80f : 10f)) g.FillRectangle(sky, 0, 0, w, h); var rnd = new Random(kind * 77);
                for (int i = 0; i < 14; i++) using (var br = new SolidBrush(c(rnd.Next(220), rnd.Next(220), rnd.Next(220)))) { float x = (float)rnd.NextDouble() * w, y = (float)rnd.NextDouble() * h, s = (0.08f + 0.2f * (float)rnd.NextDouble()) * w; if (i % 2 == 0) g.FillEllipse(br, x - s / 2, y - s / 2, s, s); else g.FillRectangle(br, x - s / 2, y - s / 2, s, s * 0.6f); }
            }
            return b;
        }
        static void Jpeg(Bitmap b, string path, int quality) { using (var p = new EncoderParameters(1)) { p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)quality); b.Save(path, ImageCodecInfo.GetImageEncoders().First(e => e.MimeType == "image/jpeg"), p); } }

        // 109. Before and after.
        static void CompareChecks()
        {
            var a = new Snap { When = new DateTime(2026, 12, 1, 10, 0, 0) }; foreach (var k in new Dictionary<string, double> { { "score", 71 }, { "fix", 6 }, { "free", 80e9 }, { "junk", 9e9 }, { "start", 14 }, { "boot", 41000 }, { "bootAt", 1 }, { "programs", 90 } }) a.Of[k.Key] = k.Value;
            var b = new Snap { When = a.When.AddDays(1) }; foreach (var k in new Dictionary<string, double> { { "score", 93 }, { "fix", 1 }, { "free", 95e9 }, { "junk", 9e9 + 1000 }, { "start", 8 }, { "boot", 41000 }, { "bootAt", 1 }, { "updates", 2 } }) b.Of[k.Key] = k.Value;
            var back = Snap.Parse(a.Line); var speed = new List<SpeedMark> { new SpeedMark { When = a.When.AddDays(-2), All = 900, Read = 3000, Drive = "C:" }, new SpeedMark { When = b.When.AddHours(1), All = 1000, Read = 3010, Drive = "C:" } }; var r = Compare.Rows(a, b, speed, new List<WebMark>()); Func<string, Compare.Row> row = w => r.First(x => x.What == L.T(w));
            Check("before and after: a scan survives being saved, and damaged lines are skipped", back.When == a.When && back.Of.Count == 8 && back.Of["free"] == 80e9 && Snap.Parse("rubbish") == null && Snap.Parse(a.When.ToString("o")) == null);
            Check("before and after: better, worse, the same, and what wasn't measured (" + string.Join("; ", r.Select(x => x.What + " " + x.Change)) + ")", row("Health score").Better == 1 && row("Things to look at").Better == 1 && row("Free on the Windows drive").Better == 1 && row("Junk to clean").Better == 0 && row("Start-up apps that are on").Better == 1 && row("Time to start Windows").After == "—" && row("Programs").After == "—" && row("Apps with updates").Before == "—" && row("Processor speed (points)").Better == 1 && row("Drive speed, reading (MB/s)").Better == 0);
            string html = Compare.Html(a, b, r, new List<HistoryEntry> { new HistoryEntry { When = a.When.AddHours(1), Title = "Zqxw <b>" } }); Check("before and after: the report has the numbers, and names can't break it", html.Contains("Zqxw &lt;b&gt;") && !html.Contains("Zqxw <b>") && html.StartsWith("<!DOCTYPE html>") && html.Contains(">93<") && html.EndsWith("</html>"));
            using (var d = new CompareDialog(new List<Snap> { a, b })) { Off(d); Check("before and after window: compares the last two (" + d.Answer + ")", d.List.Rows.Count == r.Count - 2 && d.Answer.Length > 5); d.Close(); }
        }

        // 110. The icon by the clock: its menu, and what turning it on writes, under a test key.
        static void TrayChecks()
        {
            var launch = Tray.Launch; var stop = Tray.Stop; string key = Tray.RunKey; int started = 0, ended = 0; bool real = Tray.Launch();
            try
            {
                Tray.RunKey = @"Software\CantosPCTuner-SelfTest\Run"; Tray.Launch = () => { started++; return true; }; Tray.Stop = () => ended++; bool none = !Tray.On && !Tray.AtStart; string e1 = Tray.Set(true, true); bool both = Tray.On && Tray.AtStart; string e2 = Tray.Set(true, false); bool one = Tray.On && !Tray.AtStart; string e3 = Tray.Set(false, false);
                Check("icon by the clock: off at first; on, with Windows and off again", !real && none && e1 == null && both && e2 == null && one && e3 == null && !Tray.On && !Tray.AtStart && started == (Tray.Running ? 0 : 2) && ended == 1);
                Check("icon by the clock: isn't news for the start-up watch", StartWatch.Compare(new Dictionary<string, bool>(), new List<StartupItem> { new StartupItem { Name = Tray.RunName, Kind = "Registry", Where = "x", Enabled = true } }).Count == 0);
                var said = new List<string>(); using (var m = Tray.Menu(said.Add)) { foreach (ToolStripItem i in m.Items) if (!(i is ToolStripSeparator)) i.PerformClick(); Check("icon by the clock: every line of its menu does its own thing (" + string.Join(", ", said) + ")", said.Count == 9 && said.Distinct().Count() == 9 && said[0] == "open" && said[8] == "exit"); }
            }
            finally { Tray.Launch = launch; Tray.Stop = stop; Tray.RunKey = key; Settings.Set("tray", null); Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\CantosPCTuner-SelfTest\Run", false); }
        }

        // 111. Every look can be read: each combination of shades and color.
        static void StyleChecks()
        {
            var bad = new List<string>(); int n = 0;
            foreach (bool light in new[] { true, false }) foreach (var s in light ? Theme.LightStyles : Theme.DarkStyles) foreach (var a in Theme.Accents)
            {
                var c = Theme.Colors(light, s, a); n++; string name = (light ? "light " : "dark ") + s + " " + a; Action<string, Color, Color, double> need = (what, x, y, least) => { double v = Contrast(x, y); if (v < least) bad.Add(name + ": " + what + " " + v.ToString("0.0")); };
                foreach (int i in new[] { 0, 1, 2, 3, 4, 5, 11, 12 }) need("text on " + i, c[7], c[i], 7); foreach (int i in new[] { 0, 1, 2, 3, 11 }) need("soft text on " + i, c[8], c[i], 4.5); need("white on a button", Color.White, c[9], 3.4); need("white on a button under the mouse", Color.White, c[10], 2.7); need("color on the page", c[9], c[2], 3);
                foreach (var k in new[] { light ? Color.FromArgb(14, 135, 64) : Color.FromArgb(64, 200, 110), light ? Color.FromArgb(186, 104, 0) : Color.FromArgb(255, 180, 50), light ? Color.FromArgb(205, 35, 35) : Color.FromArgb(255, 95, 95) }) { need("green, orange or red", k, c[2], 4); need("green, orange or red on the chosen row", Theme.Clear(k, c[12], c[7]), c[12], 4.5); }
                need("color on the chosen row", Theme.Clear(c[9], c[12], c[7]), c[12], 4.5);
            }
            Check("colors: all " + n + " looks can be read" + (bad.Count > 0 ? " (" + bad.Count + ": " + string.Join("; ", bad.Take(12)) + ")" : ""), n == 56 && bad.Count == 0);
            Settings.Set("styleDark", "nonsense"); Settings.Set("accent", "nonsense"); bool safe = Theme.Style(false) == "standard" && Theme.AccentName == "blue"; Settings.Set("styleDark", null); Settings.Set("accent", null); Check("colors: a value it doesn't know falls back to the usual look", safe);
        }

        // 112. A copy that winget installed: it starts through a link, and winget updates it.
        static void WingetChecks()
        {
            string d = Own("winget"), exe = Path.Combine(d, "real", "a.exe"), link = Path.Combine(d, "link"); Put(exe, "x", DateTime.Now);
            string err = Mover.MakeLink(link, Path.Combine(d, "real")), to = err == null ? Updater.Final(Path.Combine(link, "a.exe")) : err;
            Check("winget: the real file behind a link is found, and a normal copy isn't one (" + to + ")", string.Equals(to, Updater.Final(exe), StringComparison.OrdinalIgnoreCase) && to.EndsWith(@"real\a.exe") && Updater.Real(exe) == null && Updater.Real(Application.ExecutablePath) == null && Updater.Real(d + @"\none.exe") == null); Directory.Delete(link);
            Check("winget: knows its own copies", Updater.FromWinget(@"C:\Users\a\AppData\Local\Microsoft\WinGet\Packages\getw0rk3d.CantosPCTuner_x\Cantos PC Tuner\CantosPCTuner.exe") && Updater.FromWinget(@"C:\Program Files\WinGet\Packages\a\b.exe") && !Updater.FromWinget(@"D:\Tools\Cantos PC Tuner\CantosPCTuner.exe"));
        }

        // 104. Similar photos.
        static void PhotoChecks()
        {
            string d = Own("photos"); using (var a = Scene(1600, 1200, 1)) { Jpeg(a, d + "\\a.jpg", 92); a.Save(d + "\\a copy.png", ImageFormat.Png); } using (var a = Scene(640, 480, 1)) Jpeg(a, d + "\\chat.jpg", 55); using (var a = Scene(1600, 1200, 1, 0.04f)) Jpeg(a, d + "\\brighter.jpg", 80);
            for (int k = 2; k <= 9; k++) using (var o = Scene(1200, 900, k)) Jpeg(o, d + "\\other" + k + ".jpg", 85); using (var w = new Bitmap(800, 600)) { using (var g = Graphics.FromImage(w)) g.Clear(Color.White); w.Save(d + "\\white1.bmp"); w.Save(d + "\\white2.bmp"); } File.WriteAllBytes(d + "\\broken.jpg", new byte[9000]);
            var l = Photos.Read(new[] { d }, CancellationToken.None, null); var gr = Photos.Group(l, false); var names = gr.Count == 1 ? gr[0].Select(p => Path.GetFileName(p.Path)).OrderBy(x => x).ToList() : new List<string>();
            Check("similar photos: finds the smaller, brighter and PNG copies, and nothing else (" + l.Count + " read, " + gr.Count + " group: " + string.Join(", ", names) + ")", l.Count == 12 && gr.Count == 1 && names.SequenceEqual(new[] { "a copy.png", "a.jpg", "brighter.jpg", "chat.jpg" }) && gr[0][0].W == 1600 && gr[0][0].Best == null && gr[0].Skip(1).All(p => p.Best == gr[0][0]));
            var x1 = new Photo { W = 40, H = 30, Across = 0xFFFFF, Colors = new byte[48], Taken = new DateTime(2026, 5, 1, 12, 0, 0) }; var x2 = new Photo { W = 40, H = 30, Across = 0, Colors = new byte[48], Taken = new DateTime(2026, 5, 1, 12, 1, 0) }; var x3 = new Photo { W = 40, H = 30, Across = 0, Colors = new byte[48], Taken = new DateTime(2026, 5, 1, 13, 0, 0) };
            Check("similar photos: other shots of a moment only when asked for, and only within two minutes", !Photos.Alike(x1, x2, false) && Photos.Alike(x1, x2, true) && !Photos.Alike(x1, x3, true));
            var bin = PhotosDialog.Bin; var ask = PhotosDialog.Ask; var gone = new List<string>();
            try
            {
                PhotosDialog.Bin = p => { gone.Add(Path.GetFileName(p)); File.Delete(p); return true; }; string asked = null; PhotosDialog.Ask = (o, t) => { asked = t; return true; };
                using (var f = new PhotosDialog())
                {
                    Off(f); f.In(d); Clicked(f, () => f.Find()); bool none = f.List.Rows.Count == 4 && f.List.Rows.Cast<DataGridViewRow>().All(r => !(bool)r.Cells[0].Value); foreach (DataGridViewRow r in f.List.Rows) r.Cells[0].Value = true; Clicked(f, () => f.Go());
                    Check("similar photos window: nothing is ticked by itself, and with everything ticked the best one stays (" + string.Join(", ", gone) + ")", none && gone.Count == 3 && asked != null && Directory.GetFiles(d).Length == 12 && f.List.Rows.Count == 0); f.Close();
                }
            }
            finally { PhotosDialog.Bin = bin; PhotosDialog.Ask = ask; }
            Directory.Delete(d, true);
        }

        // 105. Older versions from a backup.
        static void VersionChecks()
        {
            string d = Own("versions"), home = d + "\\Documents", place = d + "\\backup"; DateTime t1 = new DateTime(2026, 3, 1, 9, 30, 0), t2 = t1.AddDays(9), t3 = t1.AddDays(20);
            Put(home + "\\Plan.txt", "third", t3); Put(home + "\\Same.txt", "same", t1); Put(place + "\\Documents\\Plan.txt", "second!", t2); Put(place + "\\Documents\\Same.txt", "same", t1); Put(place + "\\Documents\\sub\\Lost.txt", "lost", t1); Put(place + "\\Older versions\\2026-03-10\\Documents\\Plan.txt", "first", t1); Put(place + "\\Older versions\\not a day\\Documents\\Plan.txt", "x", t1);
            var b = new BackupPlace { Dir = place, Id = "x" }; b.Folders.Add(new KeyValuePair<string, string>("Documents", home)); MyBackup.WriteNote(b); var usual = new List<BackupFolder> { new BackupFolder { Name = "Documents", Path = home, On = true } }; var l = Versions.Read(b, usual, CancellationToken.None);
            Check("older versions: the last copy and the earlier one of a changed file, and a deleted file, not the same ones (" + string.Join(", ", l.Select(v => v.Name + " " + v.Written.ToString("MM-dd"))) + ")", l.Count == 3 && l[0].Name == "Plan.txt" && l[0].Until == null && l.Any(v => v.Name == "Plan.txt" && v.Until == new DateTime(2026, 3, 10)) && l.Any(v => v.Name == "Lost.txt" && v.To == home + "\\sub"));
            string s1 = Versions.Save(l.First(v => v.Until != null), d), s2 = Versions.Save(l.First(v => v.Until != null), d), s3 = Versions.Save(l.First(v => v.Name == "Lost.txt"), d);
            Check("older versions: saved beside the file with its date, never over anything (" + Path.GetFileName(s2) + ")", File.ReadAllText(home + "\\Plan.txt") == "third" && Path.GetFileName(s1) == "Plan (2026-03-01 09.30).txt" && Path.GetFileName(s2) == "Plan (2026-03-01 09.30) (2).txt" && File.ReadAllText(s1) == "first" && s3.StartsWith(home + "\\sub\\Lost (") && File.Exists(place + "\\Older versions\\2026-03-10\\Documents\\Plan.txt"));
            var where = VersionsDialog.Where; var us = MyBackup.Usual;
            try
            {
                VersionsDialog.Where = () => b; MyBackup.Usual = () => usual; using (var f = new VersionsDialog()) { Off(f); Until(() => f.List.Rows.Count == 3, 4000); int rows = f.List.Rows.Count; int before = Directory.GetFiles(home).Length; Clicked(f, () => f.Go()); Check("older versions window: lists them and saves the chosen one (" + f.Answer + ")", rows == 3 && Directory.GetFiles(home).Length == before + 1); f.Close(); }
                VersionsDialog.Where = () => null; using (var f = new VersionsDialog()) { Off(f); Clicked(f, () => f.Read()); Check("older versions window: says when there's no backup", f.Answer.Length > 20 && f.List.Rows.Count == 0); f.Close(); }
            }
            finally { VersionsDialog.Where = where; MyBackup.Usual = us; }
            Directory.Delete(d, true);
        }

        // 106. Sort my Downloads.
        static void SortChecks()
        {
            string d = Own("downloads"); var old = DateTime.Now.AddDays(-20); var now = DateTime.Now; foreach (var n in new[] { "a.jpg", "b.PDF", "c.zip", "d.exe", "half.mkv", "odd.zqxw", "none" }) Put(d + "\\" + n, n, old); Put(d + "\\half.mkv.crdownload", "x", old); Put(d + "\\now.png", "new", now); Put(d + "\\week.mp3", "x", now.AddDays(-3)); Put(d + "\\mine\\in.jpg", "x", old); Put(d + "\\" + L.T("Pictures") + "\\a.jpg", "other", old);
            int left; var p = Sorting.Plan(d, 0, now, out left); int left7; var p7 = Sorting.Plan(d, 7, now, out left7);
            Check("sort Downloads: the plan leaves unfinished, new, unknown and sorted files alone (" + string.Join(", ", p.Select(m => Path.GetFileName(m.From))) + "; " + left + " stay)", string.Join(",", p.Select(m => Path.GetFileName(m.From)).OrderBy(x => x, StringComparer.Ordinal)) == "a.jpg,b.PDF,c.zip,d.exe,week.mp3" && left == 5 && p7.Count == 4 && File.Exists(d + "\\a.jpg"));
            var folder = Sorting.Folder;
            try
            {
                Sorting.Folder = () => d; var before = Directory.GetFiles(d, "*", SearchOption.AllDirectories).OrderBy(x => x).ToList();
                using (var f = new SortDialog())
                {
                    Off(f); Until(() => f.List.Rows.Count == 5, 4000); foreach (DataGridViewRow r in f.List.Rows) if ((string)r.Cells[1].Value == "d.exe") r.Cells[0].Value = false; Clicked(f, () => f.Go()); string pic = d + "\\" + L.T("Pictures");
                    bool moved = File.Exists(pic + "\\a (2).jpg") && File.ReadAllText(pic + "\\a.jpg") == "other" && File.Exists(d + "\\d.exe") && !File.Exists(d + "\\b.PDF") && File.Exists(d + "\\" + L.T("Documents") + "\\b.PDF"); Clicked(f, () => f.PutBack()); var after = Directory.GetFiles(d, "*", SearchOption.AllDirectories).OrderBy(x => x).ToList();
                    Check("sort Downloads window: moves the ticked ones, never over another, and puts everything back (" + f.Answer + ")", moved && before.SequenceEqual(after) && Directory.Exists(pic) && !Directory.Exists(d + "\\" + L.T("Documents")) && !Directory.GetFiles(Util.AppDir, "sorted-*").Any()); f.Close();
                }
            }
            finally { Sorting.Folder = folder; }
            Directory.Delete(d, true);
        }

        // 107. Delete for good, on files made here; the free-space part only fills a few megabytes in the test's folder.
        static void WipeChecks()
        {
            string d = Own("wipe"); var ask = WipeDialog.Ask; string secret = "zqxw-secret-" + Guid.NewGuid().ToString("N");
            try
            {
                Check("delete for good: refuses Windows, programs, settings folders and the big folders", new[] { Util.W, Path.Combine(Util.W, "notepad.exe"), Util.PF, Path.Combine(Util.PF, "Zqxw"), Util.U, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), @"C:\", Path.Combine(Util.R, "Zqxw") }.All(p => Wipe.Refuse(p) != null) && Wipe.Refuse(d) == null);
                Put(d + "\\a.txt", secret + new string('x', 9000), DateTime.Now); Put(d + "\\ro.txt", secret, DateTime.Now); File.SetAttributes(d + "\\ro.txt", FileAttributes.ReadOnly); Put(d + "\\linked.txt", secret, DateTime.Now); Put(d + "\\used.txt", secret, DateTime.Now); Put(d + "\\dir\\sub\\deep.txt", secret, DateTime.Now); Put(d + "\\keep.txt", secret, DateTime.Now); bool hard = CreateHardLinkW(d + "\\second.txt", d + "\\linked.txt", IntPtr.Zero);
                var bad = new List<string>(); long moved = 0; int ok; string seen = null; using (var hold = new FileStream(d + "\\used.txt", FileMode.Open, FileAccess.Read, FileShare.Read))
                { var dirs = new List<string>(); var files = Wipe.Files(new[] { d + "\\a.txt", d + "\\ro.txt", d + "\\linked.txt", d + "\\used.txt", d + "\\dir" }, dirs); ok = Wipe.Shred(files, dirs, n => { moved += n; if (seen == null) using (var r = new FileStream(d + "\\keep.txt", FileMode.Open)) seen = "ok"; }, () => false, bad); }
                Check("delete for good: read-only files and folders go; one in use, one with a second name and the rest stay whole (" + ok + " gone, " + string.Join("; ", bad) + ")", ok == 3 && bad.Count == 2 && moved >= 12288 + 4096 * 2 && !File.Exists(d + "\\a.txt") && !Directory.Exists(d + "\\dir") && hard && File.ReadAllText(d + "\\second.txt") == secret && File.ReadAllText(d + "\\linked.txt") == secret && File.ReadAllText(d + "\\used.txt") == secret && File.ReadAllText(d + "\\keep.txt") == secret && !Directory.GetFiles(d, "*.tmp").Any());
                Put(d + "\\away\\stays.txt", secret, DateTime.Now); Put(d + "\\tied\\in\\goes.txt", secret, DateTime.Now); string tie = Mover.MakeLink(d + "\\tied\\in\\link", d + "\\away"); var less = new List<string>(); var ds = new List<string>(); int went = Wipe.Shred(Wipe.Files(new[] { d + "\\tied" }, ds), ds, n => { }, () => false, less);
                Check("delete for good: a link in a folder isn't followed, and the folder that stays is told once (" + (tie ?? string.Join("; ", less)) + ")", tie == null && went == 1 && less.Count == 1 && less[0].StartsWith("tied:") && File.ReadAllText(d + "\\away\\stays.txt") == secret); Directory.Delete(d + "\\tied\\in\\link");
                string half = Put(d + "\\big.txt", new string('q', 9 << 20), DateTime.Now); int calls = 0; string why = Wipe.One(half, n => { }, () => ++calls > 1); byte[] head = new byte[64]; using (var r = File.OpenRead(half)) r.Read(head, 0, 64); Check("delete for good: what's written over is random, not the old text", why != null && head.Any(b => b != (byte)'q') && head.Distinct().Count() > 20);
                var f = new Wipe.Fill(); string w = d + "\\room"; int most = 0; var watch = new System.Threading.Timer(_ => { try { most = Math.Max(most, Directory.GetFiles(w).Length); } catch (Exception) { } }, null, 0, 5); Wipe.FreeSpace(Path.GetPathRoot(d), f, 40 << 20, w); watch.Dispose();
                Check("wiping free space: fills only as much as it may, and leaves nothing behind (" + Util.Size(f.Done) + ", " + (f.Error ?? "no error") + ")", f.Error == null && f.Done == 40 << 20 && most == 1 && !Directory.Exists(w)); var stopped = new Wipe.Fill { Stop = true }; Wipe.FreeSpace(Path.GetPathRoot(d), stopped, 40 << 20, w); Check("wiping free space: stops at once", stopped.Done == 0 && !Directory.Exists(w));
                using (var g = new WipeDialog())
                {
                    Off(g); int asked = 0; WipeDialog.Ask = (o, t) => { asked++; return false; }; g.Add(new[] { d + "\\keep.txt" }); Clicked(g, () => g.Shred()); bool no = asked == 1 && File.Exists(d + "\\keep.txt"); WipeDialog.Ask = (o, t) => { asked++; return true; }; Clicked(g, () => g.Shred()); bool yes = !File.Exists(d + "\\keep.txt");
                    WipeDialog.Limit = 8 << 20; WipeDialog.Where = w; WipeDialog.Ask = (o, t) => { asked++; return false; }; Clicked(g, () => g.Free()); bool idle = g.Said.Length == 0; WipeDialog.Ask = (o, t) => true; Clicked(g, () => g.Free()); Check("delete for good window: asks first, both times (" + g.Told + " " + g.Said + ")", no && yes && idle && asked == 3 && g.Said.Length > 0 && !Directory.Exists(w)); g.Close();
                }
            }
            finally { WipeDialog.Ask = ask; WipeDialog.Limit = long.MaxValue; WipeDialog.Where = null; Directory.Delete(d, true); }
        }
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern bool CreateHardLinkW(string made, string from, IntPtr sec);

        // 108. Ready to sell: the ticks stay.
        static void SellChecks()
        {
            Settings.Set("sellSteps", null); using (var a = new SellDialog()) { Off(a); a.Boxes[1].Checked = true; a.Boxes[3].Checked = true; a.Close(); } using (var b = new SellDialog()) { Off(b); Check("ready to sell: the ticks are remembered", b.Boxes.Count == 8 && b.Boxes.Count(c => c.Checked) == 2 && b.Boxes[1].Checked && b.Boxes[3].Checked); b.Close(); } Settings.Set("sellSteps", null);
        }
    }
}
