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
            Bar.Controls.Add(Ui.Btn("Tick recommended", (s, e) => { foreach (var t in targets) t.Checked = t.DefaultOn && !t.Blocked; Fill(); ShowTotal(); Settings.SaveCleanerChoices(targets); }));
            Bar.Controls.Add(Ui.Btn("Tick everything", (s, e) => { foreach (var t in targets) t.Checked = !t.Blocked; Fill(); ShowTotal(); Settings.SaveCleanerChoices(targets); }));

            grid = Ui.Grid();
            Ui.CheckCol(grid);
            Ui.Tr(Ui.Col(grid, "Group", 14));
            Ui.Tr(Ui.Col(grid, "What", 30));
            var size = Ui.Col(grid, "Size", 10); size.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            var files = Ui.Col(grid, "Files", 8); files.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            Ui.Tr(Ui.Col(grid, "Notes", 62));
            Lookup.Attach(grid, 2, -1, "Windows");
            grid.CellValueChanged += (s, e) =>
            {
                if (filling || e.RowIndex < 0 || e.ColumnIndex != 0) return;
                var t = grid.Rows[e.RowIndex].Tag as CleanTarget;
                if (t != null) { t.Checked = grid.Rows[e.RowIndex].Cells[0].Value is bool && (bool)grid.Rows[e.RowIndex].Cells[0].Value; ShowTotal(); Settings.SaveCleanerChoices(targets); }
            };
            var hint = Ui.Hint("Tip: close your browsers, Discord and game launchers before cleaning; files that are open are skipped. Nothing here deletes games, saves or settings.");

            weekly = Ui.Chk("Weekly maintenance: clean what's ticked here every week (never the Recycle Bin). More options in Settings.", false);
            weekly.Dock = DockStyle.Bottom; weekly.Padding = new Padding(0, Ui.S(6), 0, 0);
            Guard(weekly);
            weekly.CheckedChanged += async (s, e) => { if (!settingWeekly) await Run(weekly.Checked ? "Turning on the weekly clean…" : "Turning off the weekly clean…", SetWeekly); };
            Ui.Layout(Body, grid, weekly, hint); Body.Layout += (s, e) => { int w = Body.ClientSize.Width; if (w > 0 && weekly.MaximumSize.Width != w) weekly.MaximumSize = new System.Drawing.Size(w, 0); };   // two lines in a narrow window
        }

        readonly CheckBox weekly;
        bool settingWeekly;

        async Task SetWeekly()
        {
            bool want = weekly.Checked;
            if (want) Settings.WeeklyClean = true;
            string err = await Task.Run(() => want ? AutoClean.Enable() : AutoClean.Disable());
            if (err != null)
            {
                settingWeekly = true; weekly.Checked = !want; settingWeekly = false;
                Tell(L.F("Couldn't change weekly maintenance:\n\n{0}", err));
                return;
            }
            SetStatus(want ? L.F("Weekly maintenance is on: {0}, or the next time the PC is on. See what it did in History.", AutoClean.When()) : "Weekly maintenance is off.");
        }

        void SyncWeekly()
        {
            Task.Run(() => AutoClean.IsOn()).ContinueWith(t => { settingWeekly = true; weekly.Checked = t.Result; settingWeekly = false; }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        protected override void OnFirstShow()
        {
            SyncWeekly();
            if (Main.State.Targets != null) { targets = Main.State.Targets; ApplyRemembered(targets); Fill(); ShowTotal(); }
            else { var t = Run("Analyzing…", Analyze); }
        }

        // Settings may have changed weekly maintenance or forgotten the ticks.
        protected override void OnShowAgain()
        {
            if (Busy) return;
            SyncWeekly();
            bool differs = false;
            foreach (DataGridViewRow r in grid.Rows)
            {
                var t = r.Tag as CleanTarget;
                if (t != null && (r.Cells[0].Value is bool && (bool)r.Cells[0].Value) != (t.Checked && !t.Blocked)) { differs = true; break; }
            }
            if (differs) { Fill(); ShowTotal(); }   // only then: refilling scrolls back to the top
        }

        // The ticks the user chose last time (Settings → Remember my choices).
        static void ApplyRemembered(List<CleanTarget> list)
        {
            Settings.ForgetBinTickOnce();
            var mine = Settings.CleanerChoices;
            if (mine == null) return;
            foreach (var t in list)
            {
                bool on;
                if (!t.Blocked && mine.TryGetValue(Settings.CleanKey(t), out on)) t.Checked = on;
            }
        }

        void Fill()
        {
            filling = true;
            grid.Rows.Clear();
            foreach (var t in targets)
            {
                int i = grid.Rows.Add(t.Checked && !t.Blocked, t.Group, t.Name, new Sz(t.Bytes), t.Bytes < 0 ? "" : t.Count.ToString("N0"),
                    (t.Blocked ? L.T("Needs administrator.") + " " : "") + L.T(t.Note));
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
            SetStatus(L.F("Selected: {0}   ·   Found in total: {1}", Util.Size(sel), Util.Size(all)));
        }

        async Task Analyze()
        {
            var old = targets.ToDictionary(t => t.Group + "|" + t.Name, t => t.Checked);
            var fresh = await Task.Run(() => Cleaner.Build());
            if (old.Count == 0) ApplyRemembered(fresh);
            foreach (var t in fresh) { bool c; if (old.TryGetValue(t.Group + "|" + t.Name, out c)) t.Checked = c; }
            targets = fresh;
            Fill();
            foreach (var t in targets)
            {
                var tt = t;
                SetStatus(L.F("Analyzing {0}…", L.T(tt.Name)));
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
            if (sel.Any(t => t.Special == "recycle"))
            {
                // Removed program folders wait in the bin so they can be put back: ask before they go for good.
                var waiting = await Task.Run(() => RecycleBin.ProgramFolders());
                if (waiting.Count > 0)
                {
                    var a = MessageBox.Show(this, RecycleBin.Question(waiting), L.T("Recycle Bin"), MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                    if (a == DialogResult.Cancel) { SetStatus("Cancelled."); return; }
                    if (a == DialogResult.No)
                    {
                        sel.RemoveAll(t => t.Special == "recycle");
                        if (sel.Count == 0) { SetStatus("The Recycle Bin was kept."); return; }
                    }
                }
            }
            long sum = sel.Where(t => t.Bytes > 0).Sum(t => t.Bytes);
            string extra = sel.Any(t => t.Special == "windowsold") ? "\n\nYou ticked \"Previous Windows installation\": after this you can't go back to the earlier Windows version." : "";
            if (sel.Any(t => t.Special == "recycle")) extra += "\n\nThe Recycle Bin will be emptied.";
            if (!Ask(L.F("Clean {0} (about {1})?\n\nClose browsers and apps first for the best result. Files in use are skipped.{2}", Util.Plural(sel.Count, "item", "items"), Util.Size(sum), extra))) { SetStatus("Cancelled."); return; }
            long freed = 0; int skipped = 0, deleted = 0;
            foreach (var t in sel)
            {
                var tt = t;
                SetStatus(L.F("Cleaning {0}…", L.T(tt.Name)));
                var r = await Task.Run(() => Cleaner.Clean(tt, CancellationToken.None));
                freed += r.Freed; skipped += r.Skipped; deleted += r.Deleted;
                await Task.Run(() => Cleaner.Analyze(tt, CancellationToken.None));
                UpdateRow(tt);
            }
            History.Add("Cleaner", L.F("Cleaned {0}, freed {1}", Util.Plural(sel.Count, "item", "items"), Util.Size(freed)), string.Join(", ", sel.Select(t => L.T(t.Name)).Take(10)) + (sel.Count > 10 ? "…" : ""), "", "", "Junk files aren't needed, so there's nothing to put back.");
            SetStatus(L.F("Freed {0} ({1} files).", Util.Size(freed), deleted.ToString("N0")) + (skipped > 0 ? " " + L.F("{0} files were in use and were skipped.", skipped.ToString("N0")) : ""));
            Tell(L.F("Freed {0}.", Util.Size(freed)) + (skipped > 0 ? "\n\n" + L.F("{0} files were in use by running apps and were left alone. Close those apps (or restart) and clean again to get them too.", skipped.ToString("N0")) : ""), "Cleaning finished");
        }
    }
}
