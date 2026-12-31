using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PCTuner
{
    // One step of a job that's done by hand. Texts are ready to show.
    class HandStep { public string Id, Title, Text, Button; public Action<IWin32Window> Open; }

    // A job in steps: what this PC has first, then a card for each step with a tick that stays, and a page to print, because the
    // PC may be off while it's done. Nothing happens by itself.
    class StepsDialog : CardDialog
    {
        readonly string key; readonly List<CheckBox> ticks = new List<CheckBox>(); readonly Label says; internal readonly List<HandStep> Steps; internal List<string[]> Paper; readonly List<Finding> facts; readonly string title;

        internal StepsDialog(string title, string key, string intro, List<Finding> facts, List<HandStep> steps) : base(title, 720)
        {
            this.title = title; this.key = key; Steps = steps; this.facts = facts; var head = Part("Step by step, from the top", intro); foreach (var f in facts) { var l = new Label { UseMnemonic = false, AutoSize = true, MaximumSize = new Size(Inside, 0), Font = Theme.Bold, ForeColor = f.Sev == Sev.Info ? Theme.Text : Theme.For(f.Sev), BackColor = Theme.Panel, Text = f.Title, Margin = new Padding(0, Ui.S(8), 0, 0) }; head.Controls.Add(l); if (!string.IsNullOrEmpty(f.Detail)) head.Controls.Add(new Label { UseMnemonic = false, AutoSize = true, MaximumSize = new Size(Inside, 0), Font = Theme.Base, ForeColor = Theme.Text, BackColor = Theme.Panel, Text = f.Detail, Margin = new Padding(0, Ui.S(2), 0, 0) }); }
            says = Says(head); var on = Settings.Table(key) ?? new Dictionary<string, bool>(); int n = 0;
            foreach (var s in steps)
            {
                var step = s; var p = Part(null, null); bool done; on.TryGetValue(s.Id, out done); p.Padding = new Padding(Ui.S(16), Ui.S(6), Ui.S(16), Ui.S(10)); var t = Tick("", done); t.UseMnemonic = false; t.Text = ++n + ".  " + s.Title; t.Font = Theme.Bold; t.Margin = new Padding(0, Ui.S(4), 0, 0); p.Controls.Add(t); ticks.Add(t);
                p.Controls.Add(new Label { UseMnemonic = false, AutoSize = true, Font = Theme.Base, ForeColor = Theme.Muted, BackColor = Theme.Panel, Text = s.Text, MaximumSize = new Size(Inside - Ui.S(24), 0), Margin = new Padding(Ui.S(24), Ui.S(2), 0, 0) }); if (s.Button != null) { var b = Ui.Btn(s.Button, (x, e) => step.Open(this)); b.Margin = new Padding(Ui.S(24), Ui.S(8), 0, 0); p.Controls.Add(b); }
                t.CheckedChanged += (x, e) => { var d = Settings.Table(this.key) ?? new Dictionary<string, bool>(); d[step.Id] = t.Checked; Settings.SetTable(this.key, d); Count(); };
            }
            foot.Controls.Add(Ui.Btn("Start over", (s, e) => { foreach (var t in ticks) t.Checked = false; })); foot.Controls.Add(Ui.Btn("Print or save", (s, e) => Print())); Count(); Ready();
        }

        void Count() { int n = ticks.Count(t => t.Checked); Tell(says, n == ticks.Count ? Sev.Good : Sev.Info, n == ticks.Count ? L.T("All done.") : L.F("{0} of {1} done", n, ticks.Count)); }
        internal List<CheckBox> Boxes { get { return ticks; } }

        static string H(string s) { return WebUtility.HtmlEncode(s ?? "").Replace("\n", "<br>"); }
        internal string Html() { var sb = new StringBuilder(HtmlReport.Head(L.T(title))); sb.Append("<h1>" + H(L.T(title)) + "</h1>"); foreach (var f in facts) sb.Append("<p><b>" + H(f.Title) + "</b><br>" + H(f.Detail) + "</p>"); int n = 0; foreach (var s in Steps) sb.Append("<h2>" + ++n + ". " + H(s.Title) + "</h2><p>☐ " + H(s.Text) + "</p>"); if (Paper != null) foreach (var x in Paper) sb.Append("<h2>" + H(x[0]) + "</h2><p>" + H(x[1]) + "</p>"); return sb.Append("</main></body></html>").ToString(); }
        internal string Print() { string path = HtmlReport.Keep(Html(), string.Concat(L.T(title).Where(c => Array.IndexOf(Path.GetInvalidFileNameChars(), c) < 0)) + ".html"); Tell(says, Sev.Good, L.F("Saved, and open in your browser: {0}", path)); if (Power.Armed) Util.Open(path); return path; }

        // The windows over the page, one or two: the page itself can only show another part of the app when the window is gone.
        internal static void Leave(IWin32Window w, string to, string item = null) { var f = w as Form; var main = Application.OpenForms.OfType<MainForm>().FirstOrDefault(); while (f != null && f != main) { var under = f.Owner; f.Close(); f = under; } if (main != null && main.IsHandleCreated) main.BeginInvoke(new Action(() => main.Go(to, item))); }
    }

    // "Move to a new SSD": Windows and everything else from the old drive to a bigger or faster one.
    static class NewSsd
    {
        // The free copying program of the new drive's maker.
        static readonly string[][] Tools =
        {
            new[] { "Samsung", "Samsung Magician (Data Migration)", "https://semiconductor.samsung.com/consumer-storage/magician/", @"^samsung|^mz" }, new[] { "Crucial", "Acronis True Image for Crucial", "https://www.crucial.com/support/storage-executive", @"^ct\d|crucial|micron" }, new[] { "WD, SanDisk", "Acronis True Image for Western Digital", "https://support-en.wd.com/app/products/downloads/softwaredownloads", @"^wd|^western|sandisk" },
            new[] { "Kingston", "Acronis True Image for Kingston", "https://www.kingston.com/en/support/technical/acronis-download", @"kingston|^skc|^snv|^sa400" }, new[] { "Seagate", "Seagate DiscWizard", "https://www.seagate.com/support/downloads/discwizard/", @"^st\d|seagate|firecuda|barracuda" }
        };
        internal static string[] ToolFor(string drive) { return Tools.FirstOrDefault(t => Regex.IsMatch(ThisPc.Clean(drive ?? ""), t[3], RegexOptions.IgnoreCase)); }

        // locked: Security.BitLockerState of the Windows drive.
        internal static List<Finding> Look(PcFacts f, int locked)
        {
            var l = new List<Finding>(); Action<Sev, string, string> say = (s, t, d) => l.Add(new Finding(s, "Drive", t, d, null)); var old = f.Drives.FirstOrDefault(d => d.Windows); long used = f.SizeC - f.FreeC;
            if (old != null) say(Sev.Info, L.F("Windows is on: {0}", ThisPc.Clean(old.Name) + ", " + NewSsd.Tb(old.Bytes)), old.Health > 0 ? L.T("This drive reports problems. Copy your files off it first, today, before anything else.") : ""); if (old != null && old.Health > 0) l[0].Sev = Sev.Bad;
            if (used > 0) say(Sev.Info, L.F("{0} are used, so the new one needs at least {1}", Util.Size(used), NewSsd.Tb(Needed(used))), L.T("A fifth should stay free, or it gets slow."));
            var others = f.Drives.Where(d => !d.Windows && d.Media == 4 && d.Bus != "USB" && d.Bytes > used * 1.05).ToList(); foreach (var o in others.Take(3)) say(Sev.Info, L.F("Also in this PC: {0}", ThisPc.Clean(o.Name) + ", " + NewSsd.Tb(o.Bytes)), L.T("If that's the new one: copying Windows to it deletes everything that's on it now."));
            if (locked == 1 || locked == 3 || locked == 5) say(Sev.Warn, L.T("The Windows drive is encrypted (BitLocker)"), L.T("Get the recovery key before you start: it's at account.microsoft.com/devices/recoverykey. Without it you may be locked out after the move."));
            if (f.Uefi == false) say(Sev.Info, L.T("This PC starts Windows the old way (BIOS)"), L.T("The copy will start the same way. For Windows 11, installing it fresh on the new drive is the better choice.")); return l;
        }
        // "1 TB", the way it's written on the box.
        internal static string Tb(long bytes) { double g = bytes / 1e9; return g >= 950 ? (g / 1000).ToString(Math.Abs(g / 1000 - Math.Round(g / 1000)) < 0.06 ? "0" : "0.#", L.Culture) + " TB" : Math.Round(g) + " GB"; }
        // The next size that's sold, with a fifth to spare.
        internal static long Needed(long used) { const long g = 1000000000; long want = used * 5 / 4; foreach (var s in new long[] { 250, 500, 1000, 2000, 4000, 8000 }) if (s * g >= want) return s * g; return want; }

        internal static List<HandStep> Steps(PcFacts f, int locked)
        {
            bool lap = f.Portable; var l = new List<HandStep>(); Action<string, string, string, string, Action<IWin32Window>> add = (id, t, d, b, o) => l.Add(new HandStep { Id = id, Title = L.T(t), Text = L.T(d), Button = b, Open = o });
            add("backup", "Back up your files", "On a drive that isn't part of this: the copy can go wrong, and a mix-up of the two drives deletes the wrong one.", "Back up my files", o => CopyDialog.Open(o));
            if (locked == 1 || locked == 3 || locked == 5) add("key", "Write down the BitLocker key, then pause it", "Sign in on the page, find this PC and write the 48 digits down on paper. Then choose “Suspend protection” in BitLocker's settings, so the copy can start.", "Microsoft's page with the key", o => UpgradeTab.Browser("https://account.microsoft.com/devices/recoverykey"));
            add("in", "Put the new SSD in", lap ? "Most laptops have room for one SSD only. Then put the new one in a USB case for M.2 drives (about $20), copy, and swap them at the end." : "Next to the old one, if there's a second M.2 slot or a free SATA cable. Otherwise use a USB case for M.2 drives (about $20) while you copy.", "How to do it, with pictures", o => GuideDialog.Open(o, lap ? "laptop" : "m2"));
            add("way", "Copy, or start fresh?", "Copying takes everything along: programs, settings and files, in about an hour. Starting fresh is cleaner, and better when Windows makes trouble now; but every program has to be installed again. “Save my setup” in Settings keeps the list of them.", null, null);
            var tools = string.Join("\n", Tools.Select(t => "• " + t[0] + ": " + t[1])); l.Add(new HandStep { Id = "copy", Title = L.T("Copy with the free program of the new SSD's maker"), Text = L.F("It only works when a drive of that maker is in the PC. Check twice which drive is the old one (“source”) and which the new one (“target”): the target is deleted.\n{0}", tools), Button = "Open the maker's page", Open = o => { var pick = f.Drives.Where(d => !d.Windows).Select(d => ToolFor(d.Name)).FirstOrDefault(t => t != null); if (pick != null) UpgradeTab.Browser(pick[2]); else Lookup.ShowMenu(o, Tools.Select(t => new KeyValuePair<string, Action>(t[0], () => UpgradeTab.Browser(t[2])))); } });
            add("fresh", "Or: install Windows fresh", "Make a stick with Microsoft's own program on this PC. Take the old drive out before you install, so nothing can go wrong with it. Your Windows license comes back by itself.", "Microsoft's page", o => UpgradeTab.Browser("https://www.microsoft.com/software-download/windows11"));
            add("start", "Start from the new drive", "Turn the PC off and take the old drive out, or pick the new one in the BIOS as the first to start from. If both stay in, Windows can keep starting from the old one.", "How to get into the BIOS", o => RescueStick.Open(o));
            add("check", "Check that it worked", "Open this window again: at the top it should say that Windows is on the new drive. Then open Disk space and see that it has its full size.", "Disk space", o => StepsDialog.Leave(o, "disk:0"));
            add("old", "Keep the old one for two weeks", "Unchanged, in a drawer. After that, use it for backups, or delete it for good before you give it away.", "Delete for good", o => WipeDialog.Open(o)); return l;
        }

        internal static StepsDialog Make(PcFacts f, int locked) { return new StepsDialog("Move to a new SSD", "ssdSteps", L.T("From the old drive to a new one, without losing anything. Each button only opens the right place. Print the steps: the PC is off for some of them."), Look(f, locked), Steps(f, locked)); }
        public static void Open(IWin32Window owner) { Facts.Then(owner, (f, locked) => { using (var d = Make(f, locked)) d.ShowDialog(owner); }); }
    }

    // "Rescue USB stick": for the day Windows doesn't start any more. Windows makes the stick itself.
    static class RescueStick
    {
        // The key that shows where to start from, and the one for the BIOS. Boards first by the board's maker, whole PCs by theirs.
        static readonly string[][] Keys =
        {
            new[] { @"\bdell\b|alienware", "F12", "F2" }, new[] { @"\bhp\b|hewlett", "F9", "F10" }, new[] { "lenovo", "F12", "F1 / F2" }, new[] { "acer|gateway|packard bell", "F12", "F2" }, new[] { "asus", "F8", "Del / F2", "Esc" }, new[] { "micro-star|\\bmsi\\b", "F11", "Del" },
            new[] { "gigabyte|aorus", "F12", "Del" }, new[] { "asrock", "F11", "Del / F2" }, new[] { "biostar", "F9", "Del" }, new[] { "samsung", "F10", "F2" }, new[] { "razer", "F12", "F1" }, new[] { "framework", "F12", "F2" }, new[] { "\\blg\\b", "F10", "F2" }, new[] { "toshiba|dynabook", "F12", "F2" }, new[] { "intel", "F10", "F2" }, new[] { "huawei|honor", "F12", "F2" }
        };
        internal static string[] KeysFor(PcFacts f) { string brand = ThisPc.Brand(f) != null ? f.Maker : null; var k = Keys.FirstOrDefault(x => Regex.IsMatch(brand ?? f.BoardMaker ?? "", x[0], RegexOptions.IgnoreCase)); if (k == null) return null; return new[] { k.Length > 3 && f.Mobile ? k[3] : k[1], k[2] }; }

        internal class Stick { public string Root, Label; public long Size, Used; }
        internal static Func<List<Stick>> Sticks = () => DriveInfo.GetDrives().Where(d => { try { return d.DriveType == DriveType.Removable && d.IsReady; } catch (Exception) { return false; } }).Select(d => new Stick { Root = d.Name.TrimEnd('\\'), Label = d.VolumeLabel, Size = d.TotalSize, Used = d.TotalSize - d.TotalFreeSpace }).ToList();

        internal static List<Finding> Look(PcFacts f, List<Stick> sticks, int locked)
        {
            var l = new List<Finding>(); Action<Sev, string, string> say = (s, t, d) => l.Add(new Finding(s, "Rescue", t, d, null)); var big = sticks.Where(s => s.Size > 15L * 1000000000).ToList(); var k = KeysFor(f);
            if (big.Count > 0) foreach (var s in big.Take(3)) say(s.Used > 200L * 1048576 ? Sev.Warn : Sev.Good, L.F("This stick is big enough: {0}", s.Root + (s.Label.Length > 0 ? " " + s.Label : "") + ", " + NewSsd.Tb(s.Size)), s.Used > 200L * 1048576 ? L.F("There are {0} on it, and all of it will be deleted. Copy it away first.", Util.Size(s.Used)) : ""); else say(Sev.Info, L.T("No stick with 16 GB or more is plugged in"), sticks.Count > 0 ? L.T("The one that's in is too small.") : L.T("Any USB stick will do; it's emptied. It should be used for nothing else afterwards."));
            say(Sev.Info, k == null ? L.T("To start from the stick: F12, F11, F9, F8 or Esc, right after turning the PC on") : L.F("To start from the stick, press {0} again and again right after turning the PC on", k[0]), k == null ? L.T("The first picture often says which one: “Boot menu”.") : L.F("{0} opens the BIOS. Write both on the stick.", L.T(k[1])));
            if (f.Model != null && Regex.IsMatch(f.Model, "Surface")) { l.RemoveAt(l.Count - 1); say(Sev.Info, L.T("On a Surface: hold the volume-down button while you turn it on"), ""); } if (locked == 1 || locked == 3) say(Sev.Warn, L.T("The Windows drive is encrypted (BitLocker)"), L.T("The rescue stick asks for the recovery key. It's at account.microsoft.com/devices/recoverykey: write it down on paper now.")); return l;
        }

        internal static List<HandStep> Steps(PcFacts f)
        {
            var l = new List<HandStep>(); Action<string, string, string, string, Action<IWin32Window>> add = (id, t, d, b, o) => l.Add(new HandStep { Id = id, Title = L.T(t), Text = L.T(d), Button = b, Open = o });
            add("stick", "Take an empty stick with 16 GB or more", "Everything on it is deleted. Pull out other USB drives, so nothing gets mixed up.", null, null);
            add("make", "Let Windows make the stick", "Its own program asks for administrator rights. Leave “Back up system files” ticked, pick the stick and wait: it takes 30 to 60 minutes.", "Windows' recovery drive", o => { if (Power.Armed) Util.Open(Util.Sys("RecoveryDrive.exe")); });
            add("other", "Or: a stick for any PC", "If that program gives an error, or for a PC that already doesn't start: Microsoft's page makes a Windows 11 stick on any other PC. It can repair too, and install Windows fresh.", "Microsoft's page", o => UpgradeTab.Browser("https://www.microsoft.com/software-download/windows11"));
            add("test", "Try it once", "Start the PC from it, look that the blue menu comes, and choose “Turn off your PC” or “Continue”. Then you know the key, and that it works.", null, null);
            add("label", "Write on it and put it away", "What it is, the date and the key to press. Make it again once a year; Windows changes.", null, null);
            add("use", "When Windows doesn't start", "Start from the stick → Troubleshoot → Advanced options. In this order: Startup Repair, Uninstall Updates, System Restore. Only then “Recover from a drive”, which deletes your files and programs.", null, null);
            add("sooner", "The same menu, without a stick", "As long as Windows starts, it's under Settings → System → Recovery → Advanced startup. When it fails to start three times in a row, it comes by itself.", "Recovery in Windows", o => Util.Open("ms-settings:recovery")); return l;
        }

        internal static StepsDialog Make(PcFacts f, List<Stick> sticks, int locked) { return new StepsDialog("Rescue USB stick", "rescueSteps", L.T("For the day the PC doesn't start any more. Make it while everything works, and print this page: you can't open it then."), Look(f, sticks, locked), Steps(f)); }
        public static void Open(IWin32Window owner) { Facts.Then(owner, (f, locked) => { using (var d = Make(f, Sticks(), locked)) d.ShowDialog(owner); }); }
    }

    // "Clean graphics driver": takes the old driver out completely and puts a new one in, with the maker's own installer.
    static class CleanGpu
    {
        internal class Way { public string Maker, App, Site, How; }
        static readonly Way[] Ways =
        {
            new Way { Maker = "NVIDIA", App = "NVIDIA", Site = "https://www.nvidia.com/en-us/drivers/", How = "Start the file. Choose “NVIDIA Graphics Driver”, then “Custom (Advanced)”, then tick “Perform a clean installation”. That removes the old one with all its settings." },
            new Way { Maker = "AMD", App = "AMD Software", Site = "https://www.amd.com/en/support/download/drivers.html", How = "Start the file. Under “Additional Options”, tick “Factory Reset (Optional)”. It removes the old one, restarts the PC and goes on by itself." },
            new Way { Maker = "Intel", App = "Intel", Site = "https://www.intel.com/content/www/us/en/download-center/home.html", How = "Start the file. On the page with the options, tick “Execute a clean installation”." }
        };
        internal static Way For(string card) { return Ways.FirstOrDefault(w => Regex.IsMatch(card ?? "", w.Maker == "AMD" ? "AMD|Radeon" : w.Maker == "NVIDIA" ? "NVIDIA|GeForce|Quadro" : "Intel", RegexOptions.IgnoreCase)); }

        internal static List<Finding> Look(PcFacts f)
        {
            var l = new List<Finding>(); foreach (var g in f.Gpus.Where(g => For(g.Name) != null)) l.Add(new Finding(Sev.Info, "Driver", ThisPc.Clean(g.Name), string.IsNullOrEmpty(g.Driver) ? "" : L.F("Driver {0}", g.Driver) + (g.DriverDate.HasValue ? " · " + g.DriverDate.Value.ToString("d", L.Culture) : ""), null));
            l.Add(new Finding(Sev.Info, "Driver", L.T("Only worth it when something is wrong"), L.T("Black screens, flicker, crashes in games, or after changing from one maker's card to another's. For a simple update, just install the new driver over the old one."), null)); return l;
        }
        internal static List<HandStep> Steps(PcFacts f)
        {
            var card = f.Gpus.Where(g => For(g.Name) != null).OrderByDescending(g => g.Vram).FirstOrDefault(); var w = card == null ? null : For(card.Name); var l = new List<HandStep>(); Action<string, string, string, string, Action<IWin32Window>> add = (id, t, d, b, o) => l.Add(new HandStep { Id = id, Title = L.T(t), Text = L.T(d), Button = b, Open = o });
            add("get", "Download the new driver first", f.Portable ? "Before you remove anything. On a laptop, look at the laptop maker's page too: some need their own version. If games crash since an update, take the version before it." : "Before you remove anything. If games crash since an update, take the version before it, not the newest.", w == null ? "Download drivers" : "Open the download page", o => { if (w == null) StepsDialog.Leave(o, "thispc:2"); else UpgradeTab.Browser(w.Site); });
            add("point", "Make a restore point", "Then you can go back if the screen stays black.", "Create a restore point", o => StepsDialog.Leave(o, "repair", "restore-point"));
            add("offline", "Turn the internet off for a moment", "Otherwise Windows puts its own older driver in while you work. Pull the cable or turn on airplane mode.", "Airplane mode", o => Util.Open("ms-settings:network-airplanemode"));
            l.Add(new HandStep { Id = "install", Title = L.T("Install it with “clean installation”"), Text = L.T(w == null ? "Start the file and look for “clean installation” among the options. The screen goes black a few times; that's normal." : w.How) + (w == null ? "" : " " + L.T("The screen goes black a few times; that's normal.")) });
            add("stuck", "If its installer fails", "Remove the old driver by hand: Settings → Apps → Installed apps, everything of the card's maker, then restart and start the file again. The picture is coarse until then.", "Installed apps", o => Util.Open("ms-settings:appsfeatures"));
            add("restart", "Restart, and turn the internet on again", "Then set the screen's full speed again: a clean installation forgets it.", "Screen settings", o => Util.Open("ms-settings:display-advanced"));
            add("shaders", "Clear the shader cache", "It was made by the old driver. Games build it again, so the first start takes longer.", "Cleaner", o => StepsDialog.Leave(o, "cleaner"));
            add("test", "See whether it's gone", "Run the graphics card test for a few minutes. If the picture still breaks up, the card gets too warm or is failing.", "Graphics card test", o => GpuDialog.Open(o)); return l;
        }
        internal static StepsDialog Make(PcFacts f) { return new StepsDialog("Clean graphics driver", "gpuSteps", L.T("Takes the old graphics driver out completely and puts a new one in, with the maker's own installer. Each button only opens the right place."), Look(f), Steps(f)); }
        public static void Open(IWin32Window owner) { Facts.Then(owner, (f, locked) => { using (var d = Make(f)) d.ShowDialog(owner); }); }
    }
}
