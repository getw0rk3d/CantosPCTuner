using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    class OverviewPage : Page
    {
        readonly DataGridView grid;
        readonly Tile tJunk, tUpd, tDrv, tStart, tIssues;
        readonly List<Finding> findings = new List<Finding>();

        public OverviewPage() : base("Overview", "A full check of this PC, and what to do about each thing it finds")
        {
            Act(Bar, "Scan again", Scan, true, "Scanning your PC…");
            Bar.Controls.Add(Ui.Btn("Clean junk", (s, e) => Main.Go("cleaner")));
            Bar.Controls.Add(Ui.Btn("Update apps", (s, e) => Main.Go("programs:1")));
            Bar.Controls.Add(Ui.Btn("Create a restore point", (s, e) => Main.Go("repair")));

            var tiles = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(4), 0, Ui.S(2)) };
            tJunk = new Tile("junk you can clean", (s, e) => Main.Go("cleaner"));
            tUpd = new Tile("apps with updates", (s, e) => Main.Go("programs:1"));
            tDrv = new Tile("driver issues", (s, e) => Main.Go("drivers"));
            tStart = new Tile("start-up apps", (s, e) => Main.Go("startup"));
            tIssues = new Tile("things to look at", (s, e) => { });
            foreach (var t in new[] { tJunk, tUpd, tDrv, tStart, tIssues }) tiles.Controls.Add(t);

            grid = Ui.Grid();
            grid.MultiSelect = false;
            var dot = Ui.Col(grid, "", 4);
            dot.AutoSizeMode = DataGridViewAutoSizeColumnMode.None; dot.Width = Ui.S(34); dot.SortMode = DataGridViewColumnSortMode.NotSortable;
            dot.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            dot.DefaultCellStyle.Font = new Font("Segoe UI", 12f);
            Ui.Col(grid, "Area", 12);
            Ui.Col(grid, "Finding", 38);
            Ui.Col(grid, "What to do / details", 70);
            grid.RowTemplate.Height = Ui.S(34);
            grid.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex < 0) return;
                var f = grid.Rows[e.RowIndex].Tag as Finding;
                if (f != null && f.Page != null) Main.Go(f.Page);
            };
            var hint = Ui.Lbl("Double-click a row to go where you can fix it.", Theme.Base, Theme.Muted);
            hint.Dock = DockStyle.Bottom; hint.AutoSize = false; hint.Height = Ui.S(26); hint.TextAlign = ContentAlignment.BottomLeft;
            Ui.Layout(Body, grid, tiles, hint);
        }

        protected override void OnFirstShow()
        {
            var t = Run("Scanning your PC…", Scan);
        }

        async Task Scan()
        {
            findings.Clear();
            grid.Rows.Clear();
            foreach (var t in new[] { tJunk, tUpd, tDrv, tStart, tIssues }) t.Set("…", Theme.Muted);
            var st = Main.State;
            var steps = Scanner.Steps();
            int done = 0;
            var ui = TaskScheduler.FromCurrentSynchronizationContext();
            var tasks = new List<Task>();
            foreach (var step in steps)
            {
                var s = step;
                tasks.Add(Task.Run(() => s.Run(st)).ContinueWith(t =>
                {
                    done++;
                    List<Finding> res = t.Exception == null ? t.Result
                        : new List<Finding> { new Finding(Sev.Info, s.Name, "Couldn't check " + s.Name.ToLower(), t.Exception.GetBaseException().Message, null) };
                    if (t.Exception != null) Util.Log("Scan step " + s.Name + " failed: " + t.Exception.GetBaseException());
                    findings.AddRange(res);
                    Refill();
                    UpdateTiles(st);
                    SetStatus("Scanning… " + done + " of " + steps.Count + " checks finished (" + s.Name + " done)");
                }, ui));
            }
            await Task.WhenAll(tasks);
            UpdateTiles(st);
            int bad = findings.Count(f => f.Sev >= Sev.Warn);
            SetStatus("Scan finished at " + DateTime.Now.ToString("t") + " — " + (bad == 0 ? "everything looks good." : Util.Plural(bad, "thing", "things") + " to look at (top of the list)."));
        }

        void Refill()
        {
            grid.Rows.Clear();
            foreach (var f in findings.OrderByDescending(f => (int)f.Sev).ThenBy(f => f.Area))
            {
                int i = grid.Rows.Add("●", f.Area, f.Title, f.Detail);
                var row = grid.Rows[i];
                row.Tag = f;
                row.Cells[0].Style.ForeColor = Theme.For(f.Sev);
                row.Cells[0].Style.SelectionForeColor = Theme.For(f.Sev);
                row.Cells[0].ToolTipText = f.Sev == Sev.Bad ? "Needs fixing" : f.Sev == Sev.Warn ? "Should be looked at" : f.Sev == Sev.Info ? "Good to know" : "All good";
                if (f.Page != null) row.Cells[2].ToolTipText = "Double-click to open";
            }
            if (grid.Rows.Count > 0) grid.ClearSelection();
        }

        void UpdateTiles(ScanState st)
        {
            if (st.Targets != null)
            {
                long b = st.Targets.Where(t => t.DefaultOn && !t.Blocked && t.Bytes > 0).Sum(t => t.Bytes);
                tJunk.Set(Util.Size(b), b > 1024L * 1024 * 1024 ? Theme.Warn : Theme.Text);
            }
            if (st.Updates != null) tUpd.Set(st.Updates.Count.ToString(), st.Updates.Count > 0 ? Theme.Warn : Theme.Good);
            if (st.Devices != null)
            {
                int n = st.Devices.Count(d => d.Sev == Sev.Bad) + (st.Wu != null ? st.Wu.Count(w => w.IsDriver) : 0) + (st.Keys != null ? st.Keys.Count(k => k.Sev == Sev.Warn) : 0);
                tDrv.Set(n.ToString(), n > 0 ? Theme.Warn : Theme.Good);
            }
            if (st.Startup != null)
            {
                int n = st.Startup.Count(i => i.Enabled);
                tStart.Set(n.ToString(), n > 12 ? Theme.Warn : Theme.Text);
            }
            int issues = findings.Count(f => f.Sev >= Sev.Warn);
            tIssues.Set(issues.ToString(), issues > 0 ? Theme.Warn : Theme.Good);
        }
    }
}
