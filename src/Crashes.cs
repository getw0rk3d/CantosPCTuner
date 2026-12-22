using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    class CrashEvent
    {
        public DateTime When;
        public string Kind;   // "crash", "hang", "bluescreen", "poweroff", "gpu"
        public string App = "", Path = "", Version = "", Module = "", Code = "", Detail = "";
    }

    class CrashApp
    {
        public string Name, Path, Company = "";
        public int Crashes, Hangs, HangsClosing;
        public DateTime Last;
        public bool Windows;   // part of Windows itself
    }

    // Repair → Crashes and freezes: programs that crashed or stopped responding, blue screens, sudden power-offs and
    // graphics driver resets, from Windows' own event logs (no administrator needed). Only the clean sources: Windows
    // Error Reporting's own list repeats one problem hundreds of times and is mostly Store update noise.
    static class Crashes
    {
        static IEnumerable<Tuple<string, DateTime, string>> Query(string log, string filter, int days, int max)
        {
            var q = new System.Diagnostics.Eventing.Reader.EventLogQuery(log, System.Diagnostics.Eventing.Reader.PathType.LogName,
                "*[System[" + filter + " and TimeCreated[timediff(@SystemTime) <= " + ((long)days * 86400000L) + "]]]") { ReverseDirection = true };
            var l = new List<Tuple<string, DateTime, string>>();
            try
            {
                using (var r = new System.Diagnostics.Eventing.Reader.EventLogReader(q))
                    for (var e = r.ReadEvent(); e != null && l.Count < max; e = r.ReadEvent())
                        using (e)
                        {
                            string msg = "";
                            if (filter.Contains("4101")) try { msg = e.FormatDescription() ?? ""; } catch { }
                            l.Add(Tuple.Create(e.ToXml(), e.TimeCreated ?? DateTime.Now, msg));
                        }
            }
            catch (Exception ex) { Util.Log("Crashes (" + log + "): " + ex.Message); }
            return l;
        }

        public static List<CrashEvent> Read(int days)
        {
            var l = new List<CrashEvent>();
            foreach (var x in Query("Application", "Provider[@Name='Application Error'] and (EventID=1000)", days, 500)) Add(l, FromAppError(x.Item1, x.Item2));
            foreach (var x in Query("Application", "Provider[@Name='Application Hang'] and (EventID=1002)", days, 500)) Add(l, FromHang(x.Item1, x.Item2));
            foreach (var x in Query("System", "Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting'] and (EventID=1001)", days, 100)) Add(l, FromBugCheck(x.Item1, x.Item2));
            foreach (var x in Query("System", "Provider[@Name='Microsoft-Windows-Kernel-Power'] and (EventID=41)", days, 100)) Add(l, FromKernelPower(x.Item1, x.Item2));
            foreach (var x in Query("System", "(EventID=4101)", days, 100)) Add(l, FromDisplay(x.Item1, x.Item2, x.Item3));
            return Tidy(l);
        }

        static void Add(List<CrashEvent> l, CrashEvent e) { if (e != null) l.Add(e); }

        // A blue screen shows up twice (the restart record and the bug check record): keep one, newest first.
        public static List<CrashEvent> Tidy(List<CrashEvent> l)
        {
            var checks = l.Where(e => e.Kind == "bluescreen" && e.Detail != "from-41").ToList();
            l.RemoveAll(e => e.Kind == "bluescreen" && e.Detail == "from-41" && checks.Any(c => Math.Abs((c.When - e.When).TotalMinutes) <= 30));
            foreach (var e in l.Where(e => e.Detail == "from-41")) e.Detail = "";
            return l.OrderByDescending(e => e.When).ToList();
        }

        static string F(string xml, string name) { return Sleep.Field(xml, name); }

        public static CrashEvent FromAppError(string xml, DateTime when)
        {
            string app = F(xml, "AppName");
            if (app.Length == 0) return null;
            string code = F(xml, "ExceptionCode");
            return new CrashEvent { When = when, Kind = "crash", App = app, Path = F(xml, "AppPath"), Version = F(xml, "AppVersion"), Module = F(xml, "ModuleName"),
                                    Code = code.Length > 0 ? "0x" + code.TrimStart('0', 'x').PadLeft(8, '0') : "" };
        }

        public static CrashEvent FromHang(string xml, DateTime when)
        {
            string app = F(xml, "AppName");
            if (app.Length == 0) return null;
            // "Quiesce": it stopped responding while Windows was closing it (signing out, shutting down).
            return new CrashEvent { When = when, Kind = "hang", App = app, Path = F(xml, "ExeFileName"), Version = F(xml, "AppVersion"),
                                    Detail = F(xml, "HangType").IndexOf("Quiesce", StringComparison.OrdinalIgnoreCase) >= 0 ? "while closing" : "" };
        }

        // "The computer has rebooted from a bugcheck": param1 = "0x0000009f (0x…, …)", param2 = the dump file.
        public static CrashEvent FromBugCheck(string xml, DateTime when)
        {
            var m = Regex.Match(F(xml, "param1"), @"0x([0-9a-fA-F]{1,8})");
            if (!m.Success) return null;
            return new CrashEvent { When = when, Kind = "bluescreen", Code = Hex(Convert.ToUInt32(m.Groups[1].Value, 16)), Path = F(xml, "param2") };
        }

        // Kernel-Power 41: Windows started again without having shut down. A bug check code there is a blue screen.
        public static CrashEvent FromKernelPower(string xml, DateTime when)
        {
            long code;
            long.TryParse(F(xml, "BugcheckCode"), out code);
            if (code != 0) return new CrashEvent { When = when, Kind = "bluescreen", Code = Hex((uint)code), Detail = "from-41" };
            string why = F(xml, "LongPowerButtonPressDetected").Equals("true", StringComparison.OrdinalIgnoreCase) || (F(xml, "PowerButtonTimestamp") != "0" && F(xml, "PowerButtonTimestamp").Length > 0)
                       ? "button" : F(xml, "SleepInProgress") != "0" && F(xml, "SleepInProgress").Length > 0 ? "asleep" : "";
            return new CrashEvent { When = when, Kind = "poweroff", Detail = why };
        }

        // Display 4101: "Display driver nvlddmkm stopped responding and has successfully recovered."
        public static CrashEvent FromDisplay(string xml, DateTime when, string message)
        {
            if (xml.IndexOf("Name='Display'", StringComparison.OrdinalIgnoreCase) < 0 && xml.IndexOf("Name=\"Display\"", StringComparison.OrdinalIgnoreCase) < 0) return null;
            var m = Regex.Match(xml, "<Data>([^<]+)</Data>");
            string drv = m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value).Trim() : "";
            if (drv.Length == 0) { var mm = Regex.Match(message ?? "", @"driver (\S+) stopped"); if (mm.Success) drv = mm.Groups[1].Value; }
            return new CrashEvent { When = when, Kind = "gpu", App = drv };
        }

        static string Hex(uint c) { return "0x" + c.ToString("X8"); }

        // ---------- Grouped by program ----------

        public static List<CrashApp> ByApp(List<CrashEvent> l)
        {
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var d = new Dictionary<string, CrashApp>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in l.Where(e => e.Kind == "crash" || e.Kind == "hang"))
            {
                // One program across its updates: Store apps and some others keep the version in a folder name.
                string key = e.Path.Length > 0 ? Regex.Replace(e.Path, @"\d+(\.\d+){1,3}", "#") : e.App;
                CrashApp a;
                if (!d.TryGetValue(key, out a)) { a = new CrashApp { Name = e.App, Last = DateTime.MinValue }; d[key] = a; }
                if (e.Kind == "crash") a.Crashes++; else { a.Hangs++; if (e.Detail == "while closing") a.HangsClosing++; }
                if (e.When >= a.Last)
                {
                    a.Last = e.When;
                    a.Path = e.Path.Length > 0 ? e.Path : null;   // the newest copy's file
                    a.Windows = a.Path != null && win.Length > 0 && a.Path.StartsWith(win + "\\", StringComparison.OrdinalIgnoreCase);
                }
            }
            foreach (var a in d.Values) a.Company = Util.Company(a.Path);
            return d.Values.OrderByDescending(a => a.Crashes * 2 + a.Hangs).ThenByDescending(a => a.Last).ToList();
        }

        public static string AppAdvice(CrashApp a)
        {
            if (a.Windows) return "Part of Windows: run Check Windows files (SFC) in Repair.";
            if (a.Crashes >= 3) return "Crashes often: update it, or reinstall it if that doesn't help.";
            if (a.Crashes > 0) return "Update it if it happens again.";
            if (a.Hangs == a.HangsClosing) return "It froze while being closed (signing out or shutting down): usually nothing to do.";
            return a.Hangs >= 3 ? "Freezes often: update it, or check whether it needs more memory." : "It froze once or twice: usually nothing to do.";
        }

        // ---------- Windows itself ----------

        static readonly Dictionary<uint, string> StopNames = new Dictionary<uint, string>
        {
            { 0x0A, "IRQL_NOT_LESS_OR_EQUAL" }, { 0x19, "BAD_POOL_HEADER" }, { 0x1A, "MEMORY_MANAGEMENT" }, { 0x1E, "KMODE_EXCEPTION_NOT_HANDLED" },
            { 0x3B, "SYSTEM_SERVICE_EXCEPTION" }, { 0x50, "PAGE_FAULT_IN_NONPAGED_AREA" }, { 0x7A, "KERNEL_DATA_INPAGE_ERROR" }, { 0x7B, "INACCESSIBLE_BOOT_DEVICE" },
            { 0x7E, "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED" }, { 0x8E, "KERNEL_MODE_EXCEPTION_NOT_HANDLED" }, { 0x9F, "DRIVER_POWER_STATE_FAILURE" },
            { 0xC2, "BAD_POOL_CALLER" }, { 0xD1, "DRIVER_IRQL_NOT_LESS_OR_EQUAL" }, { 0xEF, "CRITICAL_PROCESS_DIED" }, { 0xF4, "CRITICAL_OBJECT_TERMINATION" },
            { 0x101, "CLOCK_WATCHDOG_TIMEOUT" }, { 0x116, "VIDEO_TDR_FAILURE" }, { 0x119, "VIDEO_SCHEDULER_INTERNAL_ERROR" }, { 0x124, "WHEA_UNCORRECTABLE_ERROR" },
            { 0x133, "DPC_WATCHDOG_VIOLATION" }, { 0x139, "KERNEL_SECURITY_CHECK_FAILURE" }, { 0x154, "UNEXPECTED_STORE_EXCEPTION" },
        };

        // 0x1000007E is 0x7E with a flag: the same stop.
        public static uint StopCode(string code)
        {
            uint c;
            if (code == null || !uint.TryParse(code.Replace("0x", ""), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out c)) return 0;
            return (c & 0xF0000000) == 0x10000000 ? c & 0x0FFFFFFF : c;
        }

        public static string StopName(string code) { string n; return StopNames.TryGetValue(StopCode(code), out n) ? n : ""; }

        public static string StopAdvice(string code)
        {
            switch (StopCode(code))
            {
                case 0x1A: case 0x50: case 0x19: case 0xC2:
                    return "Often the memory (RAM) or a driver: run Check memory (RAM) in Repair, and update drivers.";
                case 0x116: case 0x119:
                    return "The graphics driver: update it from the card maker's site.";
                case 0x124: case 0x101:
                    return "A hardware error: overheating, an overclock or a failing part. Remove any overclock and check the temperatures.";
                case 0x7A: case 0x7B: case 0x154:
                    return "The drive: check Drive health (Disk space) and run Check drive C: for errors in Repair.";
                case 0xEF: case 0xF4: case 0x139:
                    return "Run Check Windows files (SFC) in Repair, then update drivers.";
                default:
                    return "Usually a driver: update drivers (Drivers page), starting with graphics, network and chipset.";
            }
        }

        public static string What(CrashEvent e)
        {
            switch (e.Kind)
            {
                case "bluescreen": return "Blue screen";
                case "poweroff": return "Sudden power-off";
                default: return "Graphics driver reset";
            }
        }

        public static string Details(CrashEvent e)
        {
            switch (e.Kind)
            {
                case "bluescreen":
                    string n = StopName(e.Code);
                    return e.Code + (n.Length > 0 ? " " + n : "");
                case "poweroff":
                    return e.Detail == "button" ? L.T("The power button was held down.") : e.Detail == "asleep" ? L.T("It lost power while asleep.") : L.T("A power cut, the plug or power strip, or it froze and was turned off.");
                default:
                    return L.F("Driver: {0}", e.App.Length > 0 ? e.App : "?");
            }
        }

        public static string Advice(CrashEvent e)
        {
            switch (e.Kind)
            {
                case "bluescreen": return StopAdvice(e.Code);
                case "poweroff": return e.Detail == "button" || e.Detail == "asleep" ? "Nothing to do if that was you or a power cut." : "If it keeps happening, check the power cable and strip, and the temperatures.";
                default: return "It recovered by itself. If it keeps happening, update the graphics driver.";
            }
        }

        // "Last 30 days: 3 crashes, 4 freezes (2 programs). No blue screens. 1 sudden power-off."
        public static string Summary(List<CrashEvent> l, int days)
        {
            int crash = l.Count(e => e.Kind == "crash"), hang = l.Count(e => e.Kind == "hang"), blue = l.Count(e => e.Kind == "bluescreen"),
                off = l.Count(e => e.Kind == "poweroff"), gpu = l.Count(e => e.Kind == "gpu");
            int apps = ByApp(l).Count;
            var parts = new List<string>();
            parts.Add(crash + hang == 0 ? L.T("no program crashed or froze")
                      : L.F("{0}, {1} ({2})", Util.Plural(crash, "crash", "crashes"), Util.Plural(hang, "freeze", "freezes"), Util.Plural(apps, "program", "programs")));
            parts.Add(blue == 0 ? L.T("no blue screens") : Util.Plural(blue, "blue screen", "blue screens"));
            if (off > 0) parts.Add(Util.Plural(off, "sudden power-off", "sudden power-offs"));
            if (gpu > 0) parts.Add(Util.Plural(gpu, "graphics driver reset", "graphics driver resets"));
            return L.F("Last {0} days: {1}.", days, string.Join(", ", parts));
        }

        // When Windows' record starts, if that's within the period (the logs are a fixed size, so older events roll off).
        public static DateTime? RecordStart(string log)
        {
            try
            {
                var q = new System.Diagnostics.Eventing.Reader.EventLogQuery(log, System.Diagnostics.Eventing.Reader.PathType.LogName, "*");
                using (var r = new System.Diagnostics.Eventing.Reader.EventLogReader(q))
                using (var e = r.ReadEvent())
                    return e == null ? null : e.TimeCreated;
            }
            catch { return null; }
        }
    }

    class CrashesDialog : Form
    {
        const int Days = 30;
        readonly DataGridView gApps, gWin;
        readonly Label summary, winNote, status;
        readonly string select;

        public static void Open(IWin32Window owner) { Open(owner, null); }
        public static void Open(IWin32Window owner, string app) { using (var d = new CrashesDialog(app)) d.ShowDialog(owner); }

        internal CrashesDialog(string app = null)   // internal: the screenshot test opens it
        {
            select = app;
            Text = L.T("Crashes and freezes"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Ui.S(900), Ui.S(640));
            MinimumSize = new Size(Ui.S(680), Ui.S(520));

            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Bg, Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), 0) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Func<string, Font, Color, Label> label = (s, f, c) => new Label { UseMnemonic = false, Text = L.T(s), Font = f, ForeColor = c, AutoSize = true, MaximumSize = new Size(Ui.S(860), 0), Margin = new Padding(0, Ui.S(4), 0, Ui.S(4)) };
            t.Controls.Add(label("Programs that crashed or stopped responding, and times Windows itself stopped, from Windows' own records. Right-click a row to search online.", Theme.Base, Theme.Muted));
            summary = label("", Theme.Bold, Theme.Text);
            t.Controls.Add(summary);
            gApps = Ui.Grid();
            gApps.MultiSelect = false;
            Ui.Col(gApps, "Program", 18);
            Ui.Col(gApps, "Crashed", 8).DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            Ui.Col(gApps, "Froze", 7).DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            Ui.Col(gApps, "Last time", 18, "g");
            Ui.Col(gApps, "Publisher", 13);
            Ui.Tr(Ui.Col(gApps, "What to do", 36));
            Ui.Col(gApps, "Program file", 1).Visible = false;
            Ui.Wrap(gApps, 5);
            Lookup.Attach(gApps, 0, 6, null, 4);
            t.Controls.Add(gApps);
            t.Controls.Add(label("Windows itself", Theme.Bold, Theme.Text));
            gWin = Ui.Grid();
            gWin.MultiSelect = false;
            Ui.Col(gWin, "When", 18, "g");
            Ui.Tr(Ui.Col(gWin, "What happened", 17));
            Ui.Col(gWin, "Details", 30);
            Ui.Tr(Ui.Col(gWin, "What to do", 35));
            Ui.Wrap(gWin, 2, 3);
            t.Controls.Add(gWin);
            winNote = label("", Theme.Base, Theme.Muted);
            t.Controls.Add(winNote);
            status = label("", Theme.Base, Theme.Muted);
            t.Controls.Add(status);
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(t);

            gApps.SelectionChanged += (s, e) =>
            {
                var a = gApps.SelectedRows.Count > 0 ? gApps.SelectedRows[0].Tag as CrashApp : null;
                if (a != null) status.Text = a.Name + ": " + L.T(Crashes.AppAdvice(a)) + (a.Path != null ? "  " + a.Path : "");
            };
            gWin.SelectionChanged += (s, e) =>
            {
                var w = gWin.SelectedRows.Count > 0 ? gWin.SelectedRows[0].Tag as CrashEvent : null;
                if (w != null) status.Text = L.T(Crashes.What(w)) + ": " + L.T(Crashes.Advice(w));
            };

            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), 0) };
            var close = Ui.Btn("Close", (s, e) => Close());
            var where = Ui.Btn("Open file location", (s, e) =>
            {
                var a = gApps.SelectedRows.Count > 0 ? gApps.SelectedRows[0].Tag as CrashApp : null;
                if (a != null && a.Path != null && File.Exists(a.Path)) Util.ShowInExplorer(a.Path); else status.Text = L.T("Select a program whose file still exists.");
            });
            var rel = Ui.Btn("Reliability history", (s, e) => Util.Open("perfmon.exe /rel"));
            bar.Controls.Add(close); bar.Controls.Add(where); bar.Controls.Add(rel);
            Controls.Add(bar);
            CancelButton = close;
            Load += async (s, e) => await Reload();
        }

        internal async Task Reload()
        {
            status.Text = L.T("Reading Windows' records…");
            Ui.Empty(gApps, null); Ui.Empty(gWin, null);
            List<CrashEvent> l = null; List<CrashApp> apps = null; DateTime? start = null;
            await Task.Run(() => { l = Crashes.Read(Days); apps = Crashes.ByApp(l); start = Crashes.RecordStart("Application"); });
            if (IsDisposed) return;
            summary.Text = Crashes.Summary(l, Days);
            gApps.Rows.Clear();
            foreach (var a in apps)
            {
                int i = gApps.Rows.Add(a.Name, a.Crashes, a.Hangs, a.Last, a.Company, Crashes.AppAdvice(a), a.Path ?? "");
                gApps.Rows[i].Tag = a;
                if (a.Crashes >= 3) gApps.Rows[i].Cells[1].Style.ForeColor = Theme.Warn;
                if (a.Hangs >= 3) gApps.Rows[i].Cells[2].Style.ForeColor = Theme.Warn;
            }
            gApps.ClearSelection();
            gWin.Rows.Clear();
            foreach (var w in l.Where(x => x.Kind == "bluescreen" || x.Kind == "poweroff" || x.Kind == "gpu"))
            {
                int i = gWin.Rows.Add(w.When, Crashes.What(w), Crashes.Details(w), Crashes.Advice(w));
                gWin.Rows[i].Tag = w;
                if (w.Kind == "bluescreen") gWin.Rows[i].Cells[1].Style.ForeColor = Theme.Warn;
            }
            gWin.ClearSelection();
            Ui.Empty(gWin, L.F("No blue screens, sudden power-offs or graphics driver resets in the last {0} days.", Days));
            Ui.Empty(gApps, L.F("No program crashed or froze in the last {0} days.", Days));
            winNote.Visible = false;
            status.Text = start.HasValue && start.Value > DateTime.Now.AddDays(-Days)
                ? L.F("Windows' record of programs starts {0}: it keeps a fixed amount, so older events are gone.", start.Value.ToString("d", L.Culture))
                : apps.Count == 0 ? L.F("No program crashed or froze in the last {0} days.", Days) : L.T("Select a row to see what to do.");
            if (select != null)
                foreach (DataGridViewRow r in gApps.Rows)
                {
                    var a = r.Tag as CrashApp;
                    if (a != null && a.Name.Equals(select, StringComparison.OrdinalIgnoreCase)) { r.Selected = true; gApps.CurrentCell = r.Cells[0]; break; }
                }
        }
    }
}
