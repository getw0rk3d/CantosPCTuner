using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    class StartupPage : Page
    {
        readonly DataGridView grid;
        List<StartupItem> items = new List<StartupItem>();
        Dictionary<string, Impact> impacts = new Dictionary<string, Impact>();
        string impactWhy;

        public StartupPage() : base("Start-up apps", "Apps that open when you sign in. Fewer means Windows starts faster and has more memory free.")
        {
            Act(Bar, "Turn off", () => Toggle(false), true, "Turning off…");
            Act(Bar, "Turn on", () => Toggle(true), false, "Turning on…");
            Act(Bar, "Delete entry", Delete, false, "Deleting…");
            Act(Bar, "Refresh", Reload, false, "Reading start-up apps…");
            Bar.Controls.Add(Ui.Btn("Open file location", (s, e) =>
            {
                var i = Ui.Selected<StartupItem>(grid).FirstOrDefault();
                if (i == null) return;
                string exe = Util.ExeFromCommand(i.Command);
                if (exe != null && File.Exists(exe)) Util.ShowInExplorer(exe); else SetStatus("Couldn't find that program's file.");
            }));

            grid = Ui.Grid();
            Ui.Col(grid, "Status", 8);
            Ui.Col(grid, "Start-up impact", 13);
            Ui.Col(grid, "Name", 22);
            Ui.Col(grid, "Publisher", 18);
            Ui.Tr(Ui.Col(grid, "Starts from", 16));
            Ui.Col(grid, "Command", 50);
            var hint = Ui.Hint("Turning an app off works like Task Manager's Startup tab and can be undone. Keep antivirus, audio and touchpad tools, and anything you want running as soon as you sign in.");
            Ui.Layout(Body, grid, hint);
        }

        protected override void OnFirstShow()
        {
            var t = Run("Reading start-up apps…", Reload);
        }

        protected override void OnShowAgain()
        {
            if (!Busy && Main.State.Startup == null) { var t = Run("Reading start-up apps…", Reload); }
        }

        async Task Reload()
        {
            string why = null;
            items = await Task.Run(() => StartupMgr.List());
            impacts = await Task.Run(() => StartupImpact.Read(out why));
            impactWhy = why;
            Main.State.Impacts = impacts;
            Main.State.Startup = items;
            Fill();
            Summary();
        }

        void Summary()
        {
            int high = items.Count(i => i.Enabled && Level(i) == "High");
            SetStatus(L.F("{0} with Windows, {1} turned off.", Util.Plural(items.Count(i => i.Enabled), "app starts", "apps start"), items.Count(i => !i.Enabled)) + " " +
                      (high > 0 ? L.F("{0} a high start-up impact.", Util.Plural(high, "has", "have")) + " " : "") + L.T("Select one or more rows, then Turn off / Turn on."));
        }

        string Level(StartupItem i) { var m = StartupImpact.For(impacts, i); return m == null ? null : m.Level; }

        object ImpactCell(StartupItem i)
        {
            var m = StartupImpact.For(impacts, i);
            if (m == null) return new Rank(-1, L.T(impacts.Count == 0 && impactWhy != null ? impactWhy : "Not measured"));
            return new Rank(m.Level == "High" ? 3 : m.Level == "Medium" ? 2 : 1, L.T(m.Level));
        }

        void Fill()
        {
            grid.Rows.Clear();
            foreach (var i in items.OrderByDescending(i => i.Enabled).ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                int r = grid.Rows.Add(L.T(i.Enabled ? "On" : "Off"), ImpactCell(i), i.Name, i.Publisher, i.Where, i.Command);
                var m = StartupImpact.For(impacts, i);
                var ic = grid.Rows[r].Cells[1];
                ic.Style.ForeColor = m == null ? Theme.Muted : m.Level == "High" ? Theme.Warn : m.Level == "Medium" ? Theme.Text : Theme.Muted;
                ic.ToolTipText = m == null ? L.T("Windows hasn't measured this one (it may not have started at the last sign-in).") : StartupImpact.Detail(m);
                grid.Rows[r].Tag = i;
                grid.Rows[r].Cells[0].Style.ForeColor = i.Enabled ? Theme.Good : Theme.Muted;
                if (!i.Enabled) { grid.Rows[r].Cells[2].Style.ForeColor = Theme.Muted; grid.Rows[r].Cells[3].Style.ForeColor = Theme.Muted; }
            }
        }

        async Task Toggle(bool on)
        {
            var sel = Ui.Selected<StartupItem>(grid);
            if (sel.Count == 0) { SetStatus("Select one or more apps first."); return; }
            var errors = new List<string>();
            await Task.Run(() =>
            {
                foreach (var i in sel)
                {
                    string err = null;
                    try { err = StartupMgr.SetEnabled(i, on); } catch (Exception ex) { err = ex.Message; }
                    if (err != null) errors.Add(i.Name + ": " + err);
                }
            });
            Fill();
            if (errors.Count > 0) Tell(L.F("Some items couldn't be changed:\n\n{0}", string.Join("\n", errors)));
            SetStatus(L.F(on ? "Turned on {0}. Takes effect the next time you sign in." : "Turned off {0}. Takes effect the next time you sign in.", Util.Plural(sel.Count - errors.Count, "app", "apps")));
        }

        async Task Delete()
        {
            var sel = Ui.Selected<StartupItem>(grid);
            if (sel.Count == 0) { SetStatus("Select one or more apps first."); return; }
            if (!Ask(L.F("Delete {0}?", Util.Plural(sel.Count, "start-up entry", "start-up entries")) + "\n\n" + string.Join("\n", sel.Select(i => "• " + i.Name)) +
                     "\n\n" + L.T("This removes the entry itself (the app stays installed). Turning it off is usually enough and is easier to undo."))) return;
            var errors = new List<string>();
            await Task.Run(() =>
            {
                foreach (var i in sel)
                {
                    string err = null;
                    try { err = StartupMgr.Delete(i); } catch (Exception ex) { err = ex.Message; }
                    if (err != null) errors.Add(i.Name + ": " + err);
                }
            });
            if (errors.Count > 0) Tell(L.F("Some entries couldn't be deleted:\n\n{0}", string.Join("\n", errors)));
            await Reload();
        }
    }
}
