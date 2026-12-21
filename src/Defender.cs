using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // Something Microsoft Defender found, and what became of it.
    class ThreatFound { public DateTime When; public string Name = "", Where = ""; public int Status; }

    // What Defender says about itself (readable without administrator).
    class DefenderState
    {
        public bool Known, On, RealTime;
        public DateTime? QuickStart, Quick, Full, Definitions;
        public string Other;   // another antivirus that's switched on
        public List<ThreatFound> Found = new List<ThreatFound>();
    }

    // Security → Quick virus scan: runs Microsoft Defender's own quick scan (MpCmdRun.exe, the documented way) and says what
    // it found. What happens to a find is Defender's decision, as in any of its scans; this program removes nothing.
    static class Defender
    {
        const string Ns = @"root\Microsoft\Windows\Defender";
        internal static string TestExe;   // the self-test's stand-in: a real scan is never started by a test

        public static DefenderState Read(bool threats)
        {
            var s = new DefenderState();
            foreach (var o in Util.Wmi("SELECT * FROM MSFT_MpComputerStatus", Ns))
            {
                s.Known = true;
                s.On = "True".Equals(Util.Prop(o, "AntivirusEnabled"));
                s.RealTime = "True".Equals(Util.Prop(o, "RealTimeProtectionEnabled"));
                s.QuickStart = Util.CimDate(Util.Prop(o, "QuickScanStartTime"));
                s.Quick = Util.CimDate(Util.Prop(o, "QuickScanEndTime"));
                s.Full = Util.CimDate(Util.Prop(o, "FullScanEndTime"));
                s.Definitions = Util.CimDate(Util.Prop(o, "AntivirusSignatureLastUpdated"));
            }
            foreach (var o in Util.Wmi("SELECT displayName, productState FROM AntiVirusProduct", @"root\SecurityCenter2"))
            {
                string n = Util.Prop(o, "displayName") ?? "";
                if (((Convert.ToInt32(o["productState"] ?? 0) >> 12) & 0xF) == 1 && n.IndexOf("Defender", StringComparison.OrdinalIgnoreCase) < 0) s.Other = n;
            }
            if (threats && s.Known) s.Found = Threats();
            return s;
        }

        static List<ThreatFound> Threats()
        {
            var names = new Dictionary<string, string>();
            var list = new List<ThreatFound>();
            foreach (var o in Util.Wmi("SELECT ThreatID, ThreatName FROM MSFT_MpThreat", Ns)) names[Util.Prop(o, "ThreatID") ?? ""] = Util.Prop(o, "ThreatName") ?? "";
            foreach (var o in Util.Wmi("SELECT * FROM MSFT_MpThreatDetection", Ns))
                try
                {
                    string name, id = Util.Prop(o, "ThreatID") ?? "";
                    var when = Util.CimDate(Util.Prop(o, "InitialDetectionTime"));
                    if (!when.HasValue) continue;
                    list.Add(new ThreatFound
                    {
                        When = when.Value, Name = names.TryGetValue(id, out name) && name.Length > 0 ? name : L.F("Threat {0}", id),
                        Where = Place(o["Resources"] as string[]), Status = Convert.ToInt32(o["ThreatStatusID"] ?? 0)
                    });
                }
                catch (Exception ex) { Util.Log("Defender's list: " + ex.Message); }
            return list.OrderByDescending(t => t.When).ToList();
        }

        // "file:_C:\Users\me\x.exe" → the path; "containerfile:" says the same file's archive again.
        internal static string Place(string[] resources)
        {
            if (resources == null) return "";
            var all = resources.Where(r => !string.IsNullOrEmpty(r)).ToList();
            string r1 = all.FirstOrDefault(r => r.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) ?? all.FirstOrDefault();
            if (r1 == null) return "";
            string p = Regex.Replace(r1, @"^[A-Za-z]+:_", "");
            return all.Count(r => r.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) > 1 ? L.F("{0} and more", p) : p;
        }

        // Microsoft's two lists of these numbers differ above 100, but every one of them is an action that failed.
        internal static string StatusText(int status, out Sev sev)
        {
            sev = Sev.Good;
            switch (status)
            {
                case 2: return "Cleaned";
                case 3: return "In quarantine";
                case 4: return "Removed";
                case 6: return "Blocked";
                case 5: sev = Sev.Warn; return "Allowed on this PC";
            }
            sev = Sev.Bad;
            return status > 100 ? "Defender couldn't remove it" : "Still there";
        }

        // The newest copy in ProgramData, where Defender updates itself; otherwise the one that came with Windows.
        public static string Exe()
        {
            if (TestExe != null) return TestExe;
            try
            {
                string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows Defender\Platform");
                if (Directory.Exists(root))
                {
                    string best = Newest(Directory.GetDirectories(root).Where(d => File.Exists(Path.Combine(d, "MpCmdRun.exe"))));
                    if (best != null) return Path.Combine(best, "MpCmdRun.exe");
                }
            }
            catch (Exception ex) { Util.Log("Defender's folder: " + ex.Message); }
            string pf = Path.Combine(Util.PF, @"Windows Defender\MpCmdRun.exe");
            return File.Exists(pf) ? pf : null;
        }

        // "4.18.26110.10-0" is newer than "4.18.26100.4-0": the parts are numbers, not text.
        internal static string Newest(IEnumerable<string> dirs)
        {
            return dirs.Select(d => new { d, v = Regex.Matches(Path.GetFileName(d), @"\d+").Cast<Match>().Select(m => long.Parse(m.Value)).ToArray() })
                       .Where(x => x.v.Length >= 4).OrderBy(x => x.v[0]).ThenBy(x => x.v[1]).ThenBy(x => x.v[2]).ThenBy(x => x.v[3]).Select(x => x.d).LastOrDefault();
        }

        // The Security check-up's line. Null when Defender isn't this PC's antivirus.
        public static Finding LastScan(DefenderState s, DateTime now)
        {
            if (!s.Known || !s.On) return null;
            const string A = "Virus scan";
            var last = Latest(s);
            if (!last.HasValue) return new Finding(Sev.Info, A, "No virus scan yet", "A quick scan looks in the places viruses use most. It takes a few minutes and you can keep using the PC.", null).WithFix("sec:scan", "Scan");
            int days = (int)(now.Date - last.Value.Date).TotalDays;
            string when = days <= 0 ? L.T("today") : days == 1 ? L.T("yesterday") : L.F("{0} days ago", days);
            return days <= 30 ? new Finding(Sev.Good, A, L.F("Last virus scan: {0}", when), "Windows also scans by itself now and then.", null).WithFix("sec:scan", "Scan")
                              : new Finding(Sev.Info, A, L.F("Last virus scan: {0}", when), "Windows normally scans by itself while the PC isn't in use. Run a quick scan now; it takes a few minutes.", null).WithFix("sec:scan", "Scan");
        }

        internal static DateTime? Latest(DefenderState s) { return !s.Quick.HasValue ? s.Full : !s.Full.HasValue || s.Quick > s.Full ? s.Quick : s.Full; }

        // What a finished scan comes down to. Exit code 0: nothing found, or all of it dealt with. 2: something is left to do, or the scan failed.
        internal static string Verdict(int code, List<ThreatFound> found, out Sev sev)
        {
            Sev each;
            int left = found.Count(f => { StatusText(f.Status, out each); return each == Sev.Bad; });
            if (left > 0) { sev = Sev.Bad; return L.F("Defender found {0} and needs you to decide. Press Open Windows Security.", Util.Plural(found.Count, "threat", "threats")); }
            if (code == 0)
            {
                sev = Sev.Good;
                return found.Count == 0 ? L.T("Nothing found.") : L.F("Defender found {0} and dealt with it. See the list.", Util.Plural(found.Count, "threat", "threats"));
            }
            sev = Sev.Warn;
            return L.T("The scan didn't finish properly, or Defender needs you. Press Open Windows Security to see.");
        }

        public static ProcessStartInfo Command(bool cancel)
        {
            return new ProcessStartInfo(Exe(), cancel ? "-Scan -Cancel" : "-Scan -ScanType 1") { UseShellExecute = false, CreateNoWindow = true };
        }
    }

    class DefenderDialog : Form
    {
        readonly DataGridView grid;
        readonly Label verdict, facts;
        readonly ProgressBar bar;
        readonly Button go;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 1000 };
        readonly DefenderState given;
        readonly bool admin;
        DefenderState state = new DefenderState();
        Process running;
        DateTime started;
        bool stopping;

        public static void Open(IWin32Window owner) { using (var d = new DefenderDialog(null, Util.IsAdmin)) d.ShowDialog(owner); }

        // sample: the picture test's and the self-test's made-up PC.
        internal DefenderDialog(DefenderState sample, bool isAdmin)
        {
            given = sample; admin = isAdmin;
            Text = L.T("Quick virus scan"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Ui.S(820), Ui.S(480)); MinimumSize = new Size(Ui.S(620), Ui.S(400));
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Bg, Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), 0) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.Controls.Add(new Label { UseMnemonic = false, Text = L.T("Microsoft Defender, the antivirus in Windows, looks in the places viruses use most. It takes a few minutes and you can keep using the PC. If it finds something, Defender blocks or removes it as it always does, and it's listed here."),
                                       ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(0, Ui.S(4), 0, Ui.S(8)) }, 0, 0);
            verdict = new Label { UseMnemonic = false, Text = " ", Font = Theme.Bold, AutoSize = true, Margin = new Padding(0, 0, 0, Ui.S(4)) };
            facts = new Label { UseMnemonic = false, Text = " ", ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(0, 0, 0, Ui.S(8)) };
            bar = new ProgressBar { Style = ProgressBarStyle.Marquee, Height = Ui.S(6), Dock = DockStyle.Top, Visible = false, Margin = new Padding(0) };
            grid = Ui.Grid();
            grid.MultiSelect = false;
            var dot = Ui.Col(grid, "", 4);
            dot.AutoSizeMode = DataGridViewAutoSizeColumnMode.None; dot.Width = Ui.S(34); dot.SortMode = DataGridViewColumnSortMode.NotSortable;
            dot.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            dot.DefaultCellStyle.Font = new Font("Segoe UI", 12f);
            Ui.Col(grid, "When", 23, "g");
            Ui.Col(grid, "What Defender found", 28);
            Ui.Tr(Ui.Col(grid, "What happened to it", 27));
            Ui.Col(grid, "Where it was", 38);
            Lookup.Attach(grid, r => { var f = r.Tag as ThreatFound; return f == null ? null : new Lookup.Item { Name = f.Name, Hint = "Microsoft Defender" }; });
            // Each in its own row: a hidden progress bar would otherwise hand its row to the list.
            t.Controls.Add(verdict, 0, 1); t.Controls.Add(facts, 0, 2); t.Controls.Add(bar, 0, 3); t.Controls.Add(grid, 0, 4);
            for (int i = 0; i < 3; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, Ui.S(14)));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.SizeChanged += (s, e) => { foreach (Control c in t.Controls) if (c is Label) c.MaximumSize = new Size(Math.Max(Ui.S(300), t.ClientSize.Width - t.Padding.Horizontal - Ui.S(6)), 0); };
            Controls.Add(t);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), 0) };
            var close = Ui.Btn("Close", (s, e) => Close());
            go = Ui.Btn("Start the scan", async (s, e) => { if (running == null) await Scan(); else Stop(); }, true);
            go.Enabled = false;
            buttons.Controls.Add(close); buttons.Controls.Add(go);
            buttons.Controls.Add(Ui.Btn("Open Windows Security", (s, e) => Util.Open("windowsdefender://threat")));
            Controls.Add(buttons);
            CancelButton = close;
            tick.Tick += (s, e) => { if (running != null && !stopping) verdict.Text = L.F("Scanning… {0}", NetWatch.Len((int)(DateTime.Now - started).TotalSeconds)); };
            FormClosing += (s, e) =>
            {
                if (running == null || Program.Testing || e.CloseReason != CloseReason.UserClosing) return;
                // Closing the window doesn't have to stop the scan: it's Defender's, and it goes on by itself.
                if (MessageBox.Show(this, L.T("Defender is still scanning. Close this window and let it finish on its own?\n\nWindows tells you if it finds something."), Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) e.Cancel = true;
            };
            FormClosed += (s, e) => tick.Dispose();
            Shown += async (s, e) => await Reload();
        }

        internal async Task Reload()
        {
            if (verdict.Text.Trim().Length == 0) verdict.Text = L.T("Checking…");
            state = given ?? await Task.Run(() => Defender.Read(true));
            if (IsDisposed) return;
            Fill();
            Sev sev;
            verdict.Text = Ready(state, admin, given != null || Defender.Exe() != null, out sev);
            verdict.ForeColor = sev == Sev.Good ? Theme.Text : Theme.For(sev);
            go.Enabled = sev == Sev.Good;
        }

        // Can a scan start here? Anything but Good means no, with why.
        internal static string Ready(DefenderState s, bool admin, bool exe, out Sev sev)
        {
            sev = Sev.Warn;
            if (!s.Known || !s.On || !exe)
                return s.Other != null ? L.F("{0} is this PC's antivirus, so Defender is off. Start a scan in {0} itself.", s.Other) : L.T("Microsoft Defender is switched off on this PC. Press Open Windows Security to turn it on.");
            if (!admin) { sev = Sev.Info; return L.T("Starting it from here needs administrator (Restart as administrator, bottom left). Or press Open Windows Security and choose Quick scan there."); }
            sev = Sev.Good;
            return L.T("Ready to scan.");
        }

        void Fill()
        {
            var parts = new List<string>();
            var last = Defender.Latest(state);
            if (state.Known && state.On)
            {
                parts.Add(last.HasValue ? L.F("Last scan: {0}", last.Value.ToString("g", L.Culture)) : L.T("No scan yet"));
                // How long the last quick one took, so people know what to expect.
                if (state.QuickStart.HasValue && state.Quick.HasValue && state.Quick > state.QuickStart && (state.Quick.Value - state.QuickStart.Value).TotalHours < 5)
                    parts.Add(L.F("a quick scan took {0}", NetWatch.Len((int)(state.Quick.Value - state.QuickStart.Value).TotalSeconds)));
                if (state.Definitions.HasValue) parts.Add(L.F("virus definitions from {0}", state.Definitions.Value.ToString("g", L.Culture)));
                if (!state.RealTime) parts.Add(L.T("real-time protection is off"));
            }
            facts.Text = parts.Count > 0 ? string.Join(" · ", parts) : " ";
            grid.Rows.Clear();
            foreach (var f in state.Found)
            {
                Sev sev; string what = Defender.StatusText(f.Status, out sev);
                int i = grid.Rows.Add("●", f.When, f.Name, what, f.Where);
                grid.Rows[i].Tag = f;
                var st = grid.Rows[i].Cells[0].Style; st.ForeColor = st.SelectionForeColor = Theme.For(sev);
            }
            grid.ClearSelection();
            // Windows may keep part of the list from programs without administrator, so an empty one isn't proof then.
            Ui.Empty(grid, admin ? "Defender's list is empty: it hasn't found anything lately." : "Nothing listed. Without administrator, Windows may leave some out.", admin);
        }

        internal async Task Scan()
        {
            if (running != null) return;
            var known = new HashSet<string>(state.Found.Select(Key));
            Process p;
            try { p = Process.Start(Defender.Command(false)); }
            catch (Exception ex) { verdict.Text = ex.Message; verdict.ForeColor = Theme.Bad; Util.Log("Quick virus scan didn't start: " + ex.Message); return; }
            running = p; started = DateTime.Now; stopping = false;
            Util.Log("Quick virus scan started (Microsoft Defender)");
            verdict.ForeColor = Theme.Text; verdict.Text = L.F("Scanning… {0}", NetWatch.Len(0));
            bar.Visible = true; go.Text = L.T("Stop"); tick.Start();
            int code = await Task.Run(() =>
            {
                try { p.WaitForExit(); return p.ExitCode; } catch { return -1; }
            });
            p.Dispose();
            Util.Log("Quick virus scan ended: code " + code + (stopping ? ", stopped" : ""));
            running = null;
            if (IsDisposed) return;
            tick.Stop(); bar.Visible = false; go.Text = L.T("Start the scan"); go.Enabled = true;
            state = given ?? await Task.Run(() => Defender.Read(true));
            if (IsDisposed) return;
            Fill();
            Sev sev;
            string say = Defender.Verdict(code, state.Found.Where(f => !known.Contains(Key(f))).ToList(), out sev);
            verdict.Text = stopping && sev != Sev.Bad ? L.T("Stopped before the end.") : say;
            verdict.ForeColor = Theme.For(stopping && sev != Sev.Bad ? Sev.Info : sev);
        }

        static string Key(ThreatFound f) { return f.When.Ticks + "|" + f.Name + "|" + f.Where; }

        // Asks Defender to cancel; the scan's own process then ends by itself.
        void Stop()
        {
            if (running == null || stopping) return;
            stopping = true; go.Enabled = false; verdict.Text = L.T("Stopping…");
            Task.Run(() =>
            {
                try { using (var c = Process.Start(Defender.Command(true))) c.WaitForExit(60000); }
                catch (Exception ex) { Util.Log("Stopping the scan: " + ex.Message); }
            });
        }

        internal string Says { get { return verdict.Text; } }   // the self-test reads it
        internal bool CanStart { get { return go.Enabled; } }
    }
}
