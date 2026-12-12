using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    class CleanerPage : Page
    {
        readonly DataGridView grid;
        List<CleanTarget> targets = new List<CleanTarget>();
        bool filling;

        public CleanerPage() : base("Cleaner", "Removes temporary files and caches. Your documents, logins, passwords and browser history stay.")
        {
            Act(Bar, "Analyze", Analyze, false, "Analyzing…");
            Act(Bar, "Clean selected", Clean, true, "Cleaning…");
            Bar.Controls.Add(Ui.Btn("Tick recommended", (s, e) => { foreach (var t in targets) t.Checked = t.DefaultOn && !t.Blocked; Fill(); }));
            Bar.Controls.Add(Ui.Btn("Tick everything", (s, e) => { foreach (var t in targets) t.Checked = !t.Blocked; Fill(); }));

            grid = Ui.Grid();
            Ui.CheckCol(grid);
            Ui.Col(grid, "Group", 14);
            Ui.Col(grid, "What", 30);
            var size = Ui.Col(grid, "Size", 10); size.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            var files = Ui.Col(grid, "Files", 8); files.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            Ui.Col(grid, "Notes", 62);
            grid.CellValueChanged += (s, e) =>
            {
                if (filling || e.RowIndex < 0 || e.ColumnIndex != 0) return;
                var t = grid.Rows[e.RowIndex].Tag as CleanTarget;
                if (t != null) { t.Checked = grid.Rows[e.RowIndex].Cells[0].Value is bool && (bool)grid.Rows[e.RowIndex].Cells[0].Value; ShowTotal(); }
            };
            var hint = Ui.Lbl("Tip: close your browsers, Discord and game launchers before cleaning; files that are open are skipped. Nothing here deletes games, saves or settings.", Theme.Base, Theme.Muted);
            hint.Dock = DockStyle.Bottom; hint.AutoSize = false; hint.Height = Ui.S(26); hint.TextAlign = System.Drawing.ContentAlignment.BottomLeft;

            weekly = Ui.Chk("Clean automatically every week (recommended items only; never empties the Recycle Bin)", false);
            weekly.Dock = DockStyle.Bottom; weekly.Padding = new Padding(0, Ui.S(6), 0, 0);
            Guard(weekly);
            weekly.CheckedChanged += async (s, e) => { if (!settingWeekly) await Run(weekly.Checked ? "Turning on the weekly clean…" : "Turning off the weekly clean…", SetWeekly); };
            Ui.Layout(Body, grid, weekly, hint);
        }

        readonly CheckBox weekly;
        bool settingWeekly;

        async Task SetWeekly()
        {
            bool want = weekly.Checked;
            string err = await Task.Run(() => want ? AutoClean.Enable() : AutoClean.Disable());
            if (err != null)
            {
                settingWeekly = true; weekly.Checked = !want; settingWeekly = false;
                Tell("Couldn't change the weekly clean:\n\n" + err);
                return;
            }
            SetStatus(want ? "Weekly clean is on: every Sunday at noon, or the next time the PC is on. See what it did in History." : "Weekly clean is off.");
        }

        protected override void OnFirstShow()
        {
            Task.Run(() => AutoClean.IsOn()).ContinueWith(t => { settingWeekly = true; weekly.Checked = t.Result; settingWeekly = false; }, TaskScheduler.FromCurrentSynchronizationContext());
            if (Main.State.Targets != null) { targets = Main.State.Targets; Fill(); ShowTotal(); }
            else { var t = Run("Analyzing…", Analyze); }
        }

        void Fill()
        {
            filling = true;
            grid.Rows.Clear();
            foreach (var t in targets)
            {
                int i = grid.Rows.Add(t.Checked && !t.Blocked, t.Group, t.Name, new Sz(t.Bytes), t.Bytes < 0 ? "" : t.Count.ToString("N0"),
                    (t.Blocked ? "Needs administrator. " : "") + t.Note);
                var row = grid.Rows[i];
                row.Tag = t;
                if (t.Blocked)
                {
                    row.Cells[0].ReadOnly = true;
                    row.DefaultCellStyle.ForeColor = Theme.Muted;
                }
                if (!t.DefaultOn) row.Cells[2].Style.ForeColor = Theme.Muted;
            }
            filling = false;
        }

        void UpdateRow(CleanTarget t)
        {
            foreach (DataGridViewRow r in grid.Rows)
                if (r.Tag == t) { r.Cells[3].Value = new Sz(t.Bytes); r.Cells[4].Value = t.Bytes < 0 ? "" : t.Count.ToString("N0"); }
        }

        void ShowTotal()
        {
            long sel = targets.Where(t => t.Checked && !t.Blocked && t.Bytes > 0).Sum(t => t.Bytes);
            long all = targets.Where(t => t.Bytes > 0).Sum(t => t.Bytes);
            SetStatus("Selected: " + Util.Size(sel) + "   ·   Found in total: " + Util.Size(all));
        }

        async Task Analyze()
        {
            var old = targets.ToDictionary(t => t.Group + "|" + t.Name, t => t.Checked);
            var fresh = await Task.Run(() => Cleaner.Build());
            foreach (var t in fresh) { bool c; if (old.TryGetValue(t.Group + "|" + t.Name, out c)) t.Checked = c; }
            targets = fresh;
            Fill();
            foreach (var t in targets)
            {
                var tt = t;
                SetStatus("Analyzing " + tt.Name + "…");
                await Task.Run(() => Cleaner.Analyze(tt, CancellationToken.None));
                UpdateRow(tt);
            }
            Main.State.Targets = targets;
            ShowTotal();
        }

        async Task Clean()
        {
            grid.EndEdit();
            var sel = targets.Where(t => t.Checked && !t.Blocked).ToList();
            if (sel.Count == 0) { SetStatus("Nothing is ticked."); return; }
            long sum = sel.Where(t => t.Bytes > 0).Sum(t => t.Bytes);
            string extra = sel.Any(t => t.Special == "windowsold") ? "\n\nYou ticked \"Previous Windows installation\": after this you can't go back to the earlier Windows version." : "";
            if (sel.Any(t => t.Special == "recycle")) extra += "\n\nThe Recycle Bin will be emptied.";
            if (!Ask("Clean " + Util.Plural(sel.Count, "item", "items") + " (about " + Util.Size(sum) + ")?\n\nClose browsers and apps first for the best result. Files in use are skipped." + extra)) { SetStatus("Cancelled."); return; }
            long freed = 0; int skipped = 0, deleted = 0;
            foreach (var t in sel)
            {
                var tt = t;
                SetStatus("Cleaning " + tt.Name + "…");
                var r = await Task.Run(() => Cleaner.Clean(tt, CancellationToken.None));
                freed += r.Freed; skipped += r.Skipped; deleted += r.Deleted;
                await Task.Run(() => Cleaner.Analyze(tt, CancellationToken.None));
                UpdateRow(tt);
            }
            History.Add("Cleaner", "Cleaned " + Util.Plural(sel.Count, "item", "items") + ", freed " + Util.Size(freed), string.Join(", ", sel.Select(t => t.Name).Take(10)) + (sel.Count > 10 ? "…" : ""), "", "", "Junk files aren't needed, so there's nothing to put back.");
            SetStatus("Freed " + Util.Size(freed) + " (" + deleted.ToString("N0") + " files)." + (skipped > 0 ? " " + skipped.ToString("N0") + " files were in use and were skipped." : ""));
            Tell("Freed " + Util.Size(freed) + "." + (skipped > 0 ? "\n\n" + skipped.ToString("N0") + " files were in use by running apps and were left alone. Close those apps (or restart) and clean again to get them too." : ""), "Cleaning finished");
        }
    }
}
