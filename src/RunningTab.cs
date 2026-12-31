using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // Start-up apps → Running now: what's using the processor and memory this minute, every program with its
    // copies together, whether it can be closed, and Close / End task. Updates every 2 seconds while it's open.
    partial class StartupPage
    {
        DataGridView gRun;
        CheckBox runLive;
        readonly Running running = new Running();
        Timer runTimer;
        bool runBusy;
        Dictionary<string, DataGridViewRow> runRows = new Dictionary<string, DataGridViewRow>(StringComparer.OrdinalIgnoreCase);
        const int RunTab = 4;

        Control BuildRunning()
        {
            var p = new Panel { BackColor = Theme.Bg };
            var bar = Ui.Toolbar();
            bar.Controls.Add(Ui.Btn("Close app", (s, e) => CloseApps(), true));
            bar.Controls.Add(Ui.Btn("End task", (s, e) => EndApps()));
            bar.Controls.Add(Ui.Btn("Open file location", (s, e) =>
            {
                var a = Ui.One<RunningApp>(gRun);
                if (a != null && a.Path != null && File.Exists(a.Path)) Util.ShowInExplorer(a.Path); else SetStatus("Windows doesn't show where that one's file is without administrator.");
            }));
            bar.Controls.Add(Ui.Btn("Live graphs", (s, e) => LiveDialog.Open()));
            bar.Controls.Add(Ui.Btn("Internet use", (s, e) => NetUseDialog.Open(this)));
            runLive = Ui.Chk("Keep updating", true);
            runLive.Margin = new Padding(Ui.S(4), Ui.S(9), 0, 0);
            bar.Controls.Add(runLive);

            gRun = Ui.Grid();
            Ui.Filter(bar, gRun, skip: 6).Margin = new Padding(Ui.S(14), Ui.S(5), 0, Ui.S(6));
            Ui.Col(gRun, "Name", 24);
            var cpu = Ui.Tip(Ui.Col(gRun, "Processor", 9, "0.0'%'"), "Share of all processor cores over the last 2 seconds, like Task Manager's CPU column.");
            cpu.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            var mem = Ui.Tip(Ui.Col(gRun, "Memory", 10), "Memory it uses for itself (the private working set), like Task Manager's Memory column.");
            mem.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            var dsk = Ui.Tip(Ui.Col(gRun, "Disk", 9), "Reading and writing over the last 2 seconds: files on the drives, and for some apps network transfers too. A program that keeps the disk busy makes everything else wait.");
            dsk.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            var cnt = Ui.Tip(Ui.Col(gRun, "Copies", 7), "How many processes it runs. Browsers, chat apps and game launchers run many.");
            cnt.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            Ui.Col(gRun, "Publisher", 13);
            Ui.Tip(Ui.Tr(Ui.Col(gRun, "Can it be closed?", L.Es ? 27 : 22)), "Open apps close like clicking their X. A background helper is part of an app and starts again with it. Windows' own processes, services, security software and hardware tools are best left running.");
            Ui.Col(gRun, "Program file", 18); ((WordGrid)gRun).Spare("Copies", "Program file");
            // Processor ties (an idle PC shows 0.0% for most) are ordered by memory, the bigger first.
            gRun.SortCompare += (s, e) =>
            {
                if (e.Column.Index != 1) return;
                var a = gRun.Rows[e.RowIndex1].Tag as RunningApp; var b = gRun.Rows[e.RowIndex2].Tag as RunningApp;
                if (a == null || b == null) return;
                int c = Math.Round(a.Cpu, 1).CompareTo(Math.Round(b.Cpu, 1));
                if (c == 0) c = a.Memory.CompareTo(b.Memory) * (gRun.SortOrder == SortOrder.Ascending ? -1 : 1);
                e.SortResult = c; e.Handled = true;
            };
            Lookup.Attach(gRun, r => { var a = r.Tag as RunningApp; return a == null ? null : new Lookup.Item { Name = a.Name, Path = a.Path, Hint = Lookup.Clean(a.Company) }; });
            var hint = Ui.Hint("Close asks the app to close, like clicking its X, so it can still ask to save. End task stops it at once and anything unsaved is lost. Windows' own processes can't be ended here.");
            Ui.Layout(p, gRun, bar, hint);

            runTimer = new Timer { Interval = 2000 };
            runTimer.Tick += async (s, e) => await RunTick();
            runLive.CheckedChanged += (s, e) => { if (runLive.Checked) { var t = RunTick(); } };
            VisibleChanged += (s, e) => { if (!Visible) runTimer.Stop(); else if (tabs.Index == RunTab) StartRunning(); };
            return p;
        }

        void StartRunning()
        {
            runTimer.Start();
            var t = RunTick();
        }

        async Task RunTick()
        {
            if (runBusy || !Visible || tabs.Index != RunTab) { if (tabs.Index != RunTab || !Visible) runTimer.Stop(); return; }
            var form = FindForm();
            if (form != null && form.WindowState == FormWindowState.Minimized) return;
            if (!runLive.Checked && runRows.Count > 0) return;
            runBusy = true;
            try
            {
                bool first = runRows.Count == 0;
                var apps = await Task.Run(() => running.Sample());
                if (first) { await Task.Delay(600); apps = await Task.Run(() => running.Sample()); }   // the processor needs two looks
                ShowRunning(apps);
            }
            catch (Exception ex) { Util.Log("Running now: " + ex.Message); }
            finally { runBusy = false; }
        }

        void ShowRunning(List<RunningApp> apps)
        {
            bool first = runRows.Count == 0;
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in apps)
            {
                keep.Add(a.Key);
                DataGridViewRow r;
                if (!runRows.TryGetValue(a.Key, out r))
                {
                    int i = gRun.Rows.Add(a.Name, a.Cpu, new Sz(a.Memory), new Rate(a.Disk), a.Count, a.Company, L.T(a.Advice), a.Path ?? a.Exe);
                    r = gRun.Rows[i];
                    runRows[a.Key] = r;
                }
                else
                {
                    r.Cells[1].Value = a.Cpu;
                    r.Cells[2].Value = new Sz(a.Memory);
                    r.Cells[3].Value = new Rate(a.Disk);
                    r.Cells[4].Value = a.Count;
                    r.Cells[6].Value = L.T(a.Advice);
                }
                r.Tag = a;
                bool quiet = a.Windows || a.Path == null;
                r.Cells[0].Style.ForeColor = quiet ? Theme.Muted : Theme.Text;
                r.Cells[1].Style.ForeColor = a.Cpu >= 25 ? Theme.Warn : quiet ? Theme.Muted : Theme.Text;
                r.Cells[3].Style.ForeColor = a.Disk >= 20 * 1048576 ? Theme.Warn : quiet || a.Disk <= 0 ? Theme.Muted : Theme.Text;
                r.Cells[6].Style.ForeColor = a.HasWindow && !a.Windows ? Theme.Good : a.Kind == "Security" || a.Kind == "Hardware" ? Theme.Warn : Theme.Muted;
            }
            foreach (var gone in runRows.Keys.Where(k => !keep.Contains(k)).ToList())
            {
                var r = runRows[gone];
                runRows.Remove(gone);
                if (r.Index >= 0) gRun.Rows.Remove(r);
            }
            if (first) gRun.Sort(gRun.Columns[1], System.ComponentModel.ListSortDirection.Descending);
            else if (gRun.SortedColumn != null)
                gRun.Sort(gRun.SortedColumn, gRun.SortOrder == SortOrder.Ascending ? System.ComponentModel.ListSortDirection.Ascending : System.ComponentModel.ListSortDirection.Descending);
            if (first && gRun.Rows.Count > 0 && gRun.CurrentRow == null) gRun.ClearSelection();
            RunSummary(apps);
        }

        void RunSummary(List<RunningApp> apps)
        {
            if (apps == null || apps.Count == 0) return;
            double cpu = Math.Min(100, apps.Sum(a => a.Cpu));
            var mem = Running.Memory();
            var top = apps.Where(a => !a.Windows).OrderByDescending(a => a.Memory).FirstOrDefault();
            string memText = mem[0] > 0 ? L.F("memory {0}% used ({1} of {2})", (int)Math.Round(100.0 * mem[1] / mem[0]), Util.Size(mem[1]), Util.Size(mem[0])) : "";
            var disk = apps.OrderByDescending(a => a.Disk).FirstOrDefault();
            string busy = disk != null && disk.Disk >= 1048576 ? " " + L.F("Busiest disk: {0} ({1}).", disk.Name, new Rate(disk.Disk)) : "";
            SetStatus(L.F("Processor {0}% busy, {1}. Most memory: {2} ({3}). {4} programs running.", cpu.ToString("0"), memText,
                top == null ? "—" : top.Name, top == null ? "" : Util.Size(top.Memory), apps.Count) + busy);
        }

        List<RunningApp> PickedRunning(out string refusal)
        {
            refusal = null;
            var sel = Ui.Selected<RunningApp>(gRun);
            if (sel.Count == 0) { refusal = "Select an app in the list first."; return sel; }
            var bad = sel.FirstOrDefault(a => !a.CanEnd);
            if (bad != null)
                refusal = bad.Self ? L.T("That's Cantos PC Tuner itself: close it with its X.")
                        : bad.Windows ? L.F("{0} is part of Windows and can't be closed here.", bad.Name)
                        : L.F("{0} runs as a system service. Change it under Background services (as administrator).", bad.Name);
            return sel;
        }

        void CloseApps()
        {
            string no;
            var sel = PickedRunning(out no);
            if (no != null) { SetStatus(no); return; }
            var touchy = sel.FirstOrDefault(a => a.Kind == "Security" || a.Kind == "Hardware");
            if (touchy != null && !Ask(L.F("{0} looks like security software or a hardware tool. Closing it can switch off protection, sound or other features until it starts again. Close it anyway?", touchy.Name))) return;
            var noWindow = new List<string>();
            foreach (var a in sel)
            {
                int n = Running.Close(a);
                if (n == 0) noWindow.Add(a.Name);
                else { Util.Log("Running now: asked " + a.Name + " to close (" + n + " windows)"); History.Add("Running now", L.F("Closed {0}", a.Name), a.Path ?? ""); }
            }
            SetStatus(noWindow.Count == 0 ? L.F("Asked {0} to close. If it asks to save, answer it in its window.", string.Join(", ", sel.Select(a => a.Name)))
                                          : L.F("{0} has no window to close. Use End task to stop it.", string.Join(", ", noWindow)));
            var t = Task.Delay(2500).ContinueWith(_ => BeginInvoke(new Action(() => { var u = RunTick(); })));
        }

        void EndApps()
        {
            string no;
            var sel = PickedRunning(out no);
            if (no != null) { SetStatus(no); return; }
            int copies = sel.Sum(a => a.Count);
            if (!Ask(L.F("End {0} now ({1})? It stops at once: anything not saved in it is lost.", string.Join(", ", sel.Select(a => a.Name)), Util.Plural(copies, "process", "processes")))) return;
            var failed = new List<string>();
            foreach (var a in sel)
            {
                int bad = Running.End(a);
                Util.Log("Running now: ended " + a.Name + " (" + a.Count + " processes, " + bad + " refused)");
                if (bad > 0) failed.Add(a.Name);
                if (bad < a.Count) History.Add("Running now", L.F("Ended {0}", a.Name), a.Path ?? "");
            }
            SetStatus(failed.Count == 0 ? L.F("Ended {0}.", string.Join(", ", sel.Select(a => a.Name)))
                                        : L.F("Windows didn't let {0} be ended. It may need administrator (Restart as administrator, bottom left).", string.Join(", ", failed)));
            var t = RunTick();
        }
    }
}
