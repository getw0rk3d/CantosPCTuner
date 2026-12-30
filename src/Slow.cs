using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCTuner
{
    // What "Why is it slow?" looked at. Measure() fills it from this PC; the self-test fills it by hand.
    class SlowInput
    {
        public double Cpu;                      // all cores, %
        public RunningApp TopCpu, TopMem, TopDisk;
        public double DiskTotal;                // bytes per second, every program together
        public long MemTotal, MemUsed;
        public long FreeC = -1, SizeC = -1;
        public int StartupOn = -1;
        public int BootSeconds = -1;            // the last start's length (administrator only)
        public bool RestartPending;
        public string Plan;                     // the power plan's name
        public bool PlanSaver;
        public string Overlay = "";             // Windows' power mode (lowercase GUID; empty = the default)
        public bool BatterySaver;
        public double UptimeDays;
        public bool WinHdd;                     // Windows is on a hard disk, not an SSD
        public List<CrashEvent> Crashes = new List<CrashEvent>();   // the last 7 days
    }

    // Overview → Why is it slow?: one look at what slows the PC down right now, each answer with where to fix it.
    static class Slow
    {
        public const string Efficiency = "961cc777-2547-4f9d-8174-7d86181b8a7a", BetterBattery = "3af9b8d9-7c97-431d-ad78-34a8bfea439f";

        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        [DllImport("powrprof.dll")] static extern uint PowerGetEffectiveOverlayScheme(out Guid g);
        [StructLayout(LayoutKind.Sequential)] struct PowerStatus { public byte AC, Battery, Percent, SaverFlag; public int Left, Full; }
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out PowerStatus s);

        internal static double DaysOn() { return GetTickCount64() / 86400000.0; }
        internal static bool RestartWaits()
        {
            return Util.KeyExists(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending") || Util.KeyExists(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
        }

        public static SlowInput Measure()
        {
            var i = new SlowInput();
            var run = new Running();
            run.Sample();
            Thread.Sleep(2000);
            var apps = run.Sample().Where(a => !a.Self).ToList();
            i.Cpu = Math.Min(100, apps.Sum(a => a.Cpu));
            i.TopCpu = apps.OrderByDescending(a => a.Cpu).FirstOrDefault();
            i.TopMem = apps.Where(a => a.Name != "Memory Compression").OrderByDescending(a => a.Memory).FirstOrDefault();
            i.TopDisk = apps.OrderByDescending(a => a.Disk).FirstOrDefault();
            i.DiskTotal = apps.Sum(a => a.Disk);
            var mem = Running.Memory();
            i.MemTotal = mem[0]; i.MemUsed = mem[1];
            try
            {
                var c = new DriveInfo(Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)));
                if (c.IsReady) { i.FreeC = c.TotalFreeSpace; i.SizeC = c.TotalSize; }
            }
            catch { }
            try { i.StartupOn = StartupMgr.List().Count(s => s.Enabled); } catch { }
            try { var lb = Health.LastBoot(); if (lb != null) i.BootSeconds = lb.Item1 / 1000; } catch { }
            i.RestartPending = Util.KeyExists(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending")
                            || Util.KeyExists(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
            try
            {
                var pc = Util.Run(Util.Sys("powercfg.exe"), "/getactivescheme", 15000);
                var m = System.Text.RegularExpressions.Regex.Match(pc.Out, @"\(([^)]+)\)");
                if (m.Success) i.Plan = m.Groups[1].Value;
                i.PlanSaver = (pc.Out ?? "").IndexOf("a1841308-3545-4fab-9aa3-7d9e5ad4c8b5", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch { }
            try { Guid g; if (PowerGetEffectiveOverlayScheme(out g) == 0) i.Overlay = g == Guid.Empty ? "" : g.ToString().ToLowerInvariant(); } catch { }
            try { PowerStatus ps; if (GetSystemPowerStatus(out ps)) i.BatterySaver = ps.SaverFlag == 1; } catch { }
            i.UptimeDays = GetTickCount64() / 86400000.0;
            try { i.Crashes = Crashes.Read(7); } catch { }
            try { i.WinHdd = ThisPc.WindowsOnHardDisk(); } catch { }
            return i;
        }

        // A made-up busy PC: the self-test checks every answer against it, and the screenshot test shows it.
        internal static SlowInput Sample()
        {
            long gb = 1073741824L;
            return new SlowInput
            {
                Cpu = 93, TopCpu = new RunningApp { Name = "Big Game", Cpu = 71, HasWindow = true, Kind = "" },
                MemTotal = 16 * gb, MemUsed = 15 * gb, TopMem = new RunningApp { Name = "Browser", Memory = 6 * gb, Kind = "" },
                DiskTotal = 120 * 1048576, TopDisk = new RunningApp { Name = "Launcher", Disk = 90 * 1048576, Kind = "Updater" },
                FreeC = 6 * gb, SizeC = 500 * gb, RestartPending = true, UptimeDays = 21.5, Plan = "Power saver", PlanSaver = true, StartupOn = 15,
                Crashes = new List<CrashEvent>
                {
                    new CrashEvent { Kind = "crash", App = "flaky.exe", Path = "C:\\Apps\\flaky.exe", When = DateTime.Now.AddDays(-1) },
                    new CrashEvent { Kind = "crash", App = "flaky.exe", Path = "C:\\Apps\\flaky.exe", When = DateTime.Now.AddDays(-2) },
                    new CrashEvent { Kind = "hang", App = "flaky.exe", Path = "C:\\Apps\\flaky.exe", When = DateTime.Now.AddDays(-3) },
                    new CrashEvent { Kind = "hang", App = "tool.exe", Path = "C:\\Apps\\tool.exe", Detail = "while closing", When = DateTime.Now.AddDays(-1) },
                    new CrashEvent { Kind = "hang", App = "tool.exe", Path = "C:\\Apps\\tool.exe", Detail = "while closing", When = DateTime.Now.AddDays(-2) },
                    new CrashEvent { Kind = "hang", App = "tool.exe", Path = "C:\\Apps\\tool.exe", Detail = "while closing", When = DateTime.Now.AddDays(-3) },
                }
            };
        }

        static Finding F(Sev s, string title, string detail, string page) { return new Finding(s, "Speed", title, detail, page); }

        public static List<Finding> Judge(SlowInput i)
        {
            var l = new List<Finding>();

            // Processor
            int cpu = (int)Math.Round(i.Cpu);
            bool cpuTop = i.TopCpu != null && i.TopCpu.Cpu >= 10;
            if (cpu >= 50)
                l.Add(F(cpu >= 80 ? Sev.Warn : Sev.Info, L.F("The processor is {0}% busy", cpu),
                    cpuTop ? L.F("Most of it: {0} ({1}%).", i.TopCpu.Name, Math.Round(i.TopCpu.Cpu)) + " " + L.T(Busy(i.TopCpu)) : L.T("Many programs together. See Running now."), "startup:4")
                    .About(cpuTop ? i.TopCpu.Name : null));
            else l.Add(F(Sev.Good, L.F("Processor {0}% busy", cpu), i.TopCpu != null && i.TopCpu.Cpu >= 1 ? L.F("Busiest: {0} ({1}%).", i.TopCpu.Name, Math.Round(i.TopCpu.Cpu)) : "", null));

            // Memory
            int mem = i.MemTotal > 0 ? (int)Math.Round(100.0 * i.MemUsed / i.MemTotal) : 0;
            if (mem >= 80)
                l.Add(F(mem >= 90 ? Sev.Warn : Sev.Info, L.F("Memory is {0}% used", mem),
                    (i.TopMem != null ? L.F("Most: {0} ({1}).", i.TopMem.Name, Util.Size(i.TopMem.Memory)) + " " : "")
                    + L.T("When memory runs out, Windows uses the drive instead, which is much slower. Close what you don't need; more RAM helps if this happens often."), "startup:4")
                    .About(i.TopMem != null ? i.TopMem.Name : null));
            else if (i.MemTotal > 0) l.Add(F(Sev.Good, L.F("Memory {0}% used", mem), L.F("{0} of {1}.", Util.Size(i.MemUsed), Util.Size(i.MemTotal))
                + (i.TopMem != null ? " " + L.F("Most: {0} ({1}).", i.TopMem.Name, Util.Size(i.TopMem.Memory)) : ""), null));

            if (mem >= 80 && i.MemTotal < 15.5 * 1073741824.0)   // with more than that it's the programs, not the PC
                l.Add(F(Sev.Info, L.F("This PC has little memory ({0})", Util.Size(i.MemTotal)), "A browser with many tabs fills it by itself. See which memory fits this PC and what you'd notice.", "thispc:1").About(L.T("Memory")));

            // Disk
            if (i.WinHdd)
                l.Add(F(Sev.Warn, "Windows is on a hard disk", "That's the most common reason why an older PC is always slow. An SSD changes more than any other part: see which ones fit.", "thispc:1").About(L.T("Drives")));
            if (i.DiskTotal >= 50 * 1048576)
                l.Add(F(Sev.Info, L.F("The disk is busy ({0})", new Rate(i.DiskTotal)),
                    (i.TopDisk != null && i.TopDisk.Disk > 0 ? L.F("Most of it: {0} ({1}).", i.TopDisk.Name, new Rate(i.TopDisk.Disk)) + " " : "")
                    + L.T("Everything else waits while it reads and writes. Updates, antivirus scans, game launchers and cloud drives do this for a while and then stop."), "startup:4")
                    .About(i.TopDisk != null && i.TopDisk.Disk > 0 ? i.TopDisk.Name : null));
            else l.Add(F(Sev.Good, "The disk isn't busy", "", null));

            // Room on the Windows drive
            if (i.SizeC > 0)
            {
                double pct = (double)i.FreeC / i.SizeC;
                string room = L.F("{0} free of {1}.", Util.Size(i.FreeC), Util.Size(i.SizeC));
                if (pct < 0.10 || i.FreeC < 10L * 1073741824)
                    l.Add(F(Sev.Warn, "Drive C: is almost full", room + " " + L.T("Windows slows down when its drive is nearly full: clean junk, then look at Disk space."), "cleaner"));
                else if (pct < 0.20)
                    l.Add(F(Sev.Info, "Drive C: is getting full", room + " " + L.T("Clean junk to keep room for updates and the page file."), "cleaner"));
                else l.Add(F(Sev.Good, "Drive C: has room", room, null));
            }

            // Restart
            int days = (int)Math.Floor(i.UptimeDays);
            if (i.RestartPending)
                l.Add(F(Sev.Info, "A restart is waiting", L.T("Windows has updates or changes that finish after a restart; some run in the background until then.")
                    + (days >= 7 ? " " + L.F("It hasn't restarted in {0} days.", days) : ""), null).WithFix("restart", "Restart…"));
            else if (days >= 14)
                l.Add(F(Sev.Info, L.F("Not restarted in {0} days", days), "Sleep isn't a restart, and with Fast startup on, neither is shutting down. Restarting clears memory that programs never gave back and finishes updates.", null).WithFix("restart", "Restart…"));
            else l.Add(F(Sev.Good, days == 0 ? L.T("Restarted today") : days == 1 ? L.T("Restarted yesterday") : L.F("Restarted {0} days ago", days), "", null));

            // Power
            if (i.PlanSaver)
                l.Add(F(Sev.Warn, L.F("Power plan: {0}", i.Plan ?? "Power saver"), "Power saver slows the processor down. Balanced is Windows' normal plan.", null).WithFix("power-balanced", "Use Balanced"));
            else if (i.Overlay == Efficiency || i.Overlay == BetterBattery)
                l.Add(F(Sev.Info, "Power mode: best power efficiency", "Windows slows the processor down to save power. Change it in Settings → System → Power: Power mode.", null)
                    .WithFix("url:ms-settings:powersleep", "Open settings"));
            else if (i.BatterySaver)
                l.Add(F(Sev.Info, "Battery saver is on", "It slows the PC down and pauses some background work until you plug it in or turn it off.", null).WithFix("url:ms-settings:batterysaver", "Open settings"));
            else l.Add(F(Sev.Good, i.Plan != null ? L.F("Power plan: {0}", i.Plan) : L.T("Power settings don't slow it down"), "", null));

            // Start-up
            if (i.BootSeconds > 90)
                l.Add(F(Sev.Info, L.F("Windows took {0} s to start", i.BootSeconds), L.F("{0} start with it. Turn off the ones you don't need, or set them to Start later.", Util.Plural(Math.Max(0, i.StartupOn), "app", "apps")), "startup"));
            else if (i.StartupOn >= 12)
                l.Add(F(Sev.Info, L.F("{0} start with Windows", Util.Plural(i.StartupOn, "app", "apps")), "They slow down signing in and keep running in the background. Turn off the ones you don't need, or set them to Start later.", "startup"));
            else if (i.StartupOn >= 0) l.Add(F(Sev.Good, L.F("{0} start with Windows", Util.Plural(i.StartupOn, "app", "apps")), "", null));

            // Crashes this week
            var blue = i.Crashes.Where(e => e.Kind == "bluescreen").ToList();
            var app = Crashes.ByApp(i.Crashes).FirstOrDefault(a => a.Crashes + a.Hangs - a.HangsClosing >= 3);
            if (blue.Count > 0)
                l.Add(F(Sev.Warn, L.F("Blue screen this week ({0})", blue[0].Code), L.T(Crashes.StopAdvice(blue[0].Code)), "dialog:crashes"));
            else if (app != null)
                l.Add(F(Sev.Info, L.F("{0} crashed or froze {1} this week", app.Name, Util.Plural(app.Crashes + app.Hangs - app.HangsClosing, "time", "times")), L.T(Crashes.AppAdvice(app)), "dialog:crashes").About(app.Name));
            else l.Add(F(Sev.Good, "No crashes or blue screens this week", "", null));

            return l.OrderByDescending(f => (int)f.Sev).ToList();
        }

        // What the busiest program usually is, and what to do about it.
        static string Busy(RunningApp a)
        {
            if (a.Kind == "Security" || a.Name.IndexOf("Antimalware", StringComparison.OrdinalIgnoreCase) >= 0 || a.Exe == "MsMpEng.exe")
                return "Antivirus scanning: it finishes by itself.";
            if (a.Kind == "Updater") return "An updater: it finishes by itself.";
            if (a.Windows) return "Part of Windows: usually updates or indexing that finish by itself.";
            return a.HasWindow ? "Close it if you don't need it now." : "It runs in the background: see whether you need it in Running now.";
        }

        public static string Summary(List<Finding> l)
        {
            int n = l.Count(f => f.Sev >= Sev.Info);
            return n == 0 ? L.T("Nothing is slowing the PC down right now. If it was slow earlier, open this again while it happens.")
                          : L.F("{0} may be slowing it down (top of the list).", Util.Plural(n, "thing", "things"));
        }
    }

    class SlowDialog : Form
    {
        readonly DataGridView grid;
        readonly Label summary;
        readonly Button act;
        List<Finding> found = new List<Finding>();
        public Finding Chosen;

        // Returns the finding to act on (Open or its fix), or null.
        public static Finding Open(IWin32Window owner) { using (var d = new SlowDialog()) { d.ShowDialog(owner); return d.Chosen; } }

        readonly SlowInput given;
        internal SlowDialog(SlowInput sample) : this() { given = sample; }   // the screenshot test's made-up busy PC

        internal SlowDialog()   // internal: the screenshot test opens it
        {
            Text = L.T("Why is it slow?"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Ui.S(880), Ui.S(620));
            MinimumSize = new Size(Ui.S(640), Ui.S(440));

            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Bg, Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), 0) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.Controls.Add(new Label { UseMnemonic = false, Text = L.T("A quick look at what slows the PC down right now: the processor, memory and disk, room on drive C:, restarts, power settings, start-up apps and crashes."),
                                       ForeColor = Theme.Muted, AutoSize = true, MaximumSize = new Size(Ui.S(820), 0), Margin = new Padding(0, Ui.S(4), 0, Ui.S(8)) });
            summary = new Label { UseMnemonic = false, Font = Theme.Bold, AutoSize = true, MaximumSize = new Size(Ui.S(820), 0), Margin = new Padding(0, 0, 0, Ui.S(8)) };
            t.Controls.Add(summary);
            grid = Ui.Grid();
            grid.MultiSelect = false;
            Ui.Col(grid, "", 3);
            Ui.Col(grid, "What was checked", 32);
            Ui.Col(grid, "What to do / details", 50);
            Ui.Col(grid, "Action", 15);
            Ui.Wrap(grid, 1, 2);   // each answer in full
            grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) Act(grid.Rows[e.RowIndex].Tag as Finding); };
            grid.CellClick += (s, e) => { if (e.RowIndex >= 0 && e.ColumnIndex == 3) Act(grid.Rows[e.RowIndex].Tag as Finding); };
            grid.SelectionChanged += (s, e) => { var f = Sel(); act.Enabled = f != null && (f.Fix != null || f.Page != null); if (f != null && f.Fix != null) act.Text = L.T(f.FixText); else act.Text = L.T("Open"); };
            t.Controls.Add(grid);
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(t);

            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), 0) };
            var close = Ui.Btn("Close", (s, e) => Close());
            act = Ui.Btn("Open", (s, e) => Act(Sel()), true);
            act.Enabled = false;
            var again = Ui.Btn("Check again", async (s, e) => await Check());
            bar.Controls.Add(close); bar.Controls.Add(act); bar.Controls.Add(again);
            Controls.Add(bar);
            CancelButton = close;
            Load += async (s, e) => await Check();
        }

        Finding Sel() { return grid.SelectedRows.Count > 0 ? grid.SelectedRows[0].Tag as Finding : null; }

        void Act(Finding f)
        {
            if (f == null || (f.Fix == null && f.Page == null)) return;
            Chosen = f;
            Close();
        }

        internal async Task Check()
        {
            summary.Text = L.T("Looking for 2 seconds…");
            summary.ForeColor = Theme.Text;
            grid.Rows.Clear();
            SlowInput i = null;
            await Task.Run(() => i = given ?? Slow.Measure());
            if (IsDisposed) return;
            found = Slow.Judge(i);
            foreach (var f in found)
            {
                string action = f.Fix != null ? L.T(f.FixText) : f.Page != null ? L.T("Open ›") : "";
                int r = grid.Rows.Add("●", L.T(f.Title), L.T(f.Detail), action);
                grid.Rows[r].Tag = f;
                grid.Rows[r].Cells[0].Style.ForeColor = grid.Rows[r].Cells[0].Style.SelectionForeColor = Theme.For(f.Sev);
                if (action.Length > 0) grid.Rows[r].Cells[3].Style.ForeColor = Theme.Accent;
                if (f.Sev == Sev.Good) grid.Rows[r].Cells[1].Style.ForeColor = Theme.Muted;
            }
            grid.ClearSelection();
            act.Visible = found.Any(f => f.Fix != null || f.Page != null);
            summary.Text = Slow.Summary(found);
            summary.ForeColor = found.Any(f => f.Sev >= Sev.Warn) ? Theme.Warn : Theme.Text;
        }
    }
}
