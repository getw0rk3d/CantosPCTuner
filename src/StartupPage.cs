using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    partial class StartupPage : Page
    {
        readonly DataGridView grid;
        readonly TabStrip tabs;
        List<StartupItem> items = new List<StartupItem>();
        Dictionary<string, Impact> impacts = new Dictionary<string, Impact>();
        string impactWhy;
        List<StartWatch.News> news = new List<StartWatch.News>();   // new since this page was last looked at

        public StartupPage() : base("Start-up apps", "Apps that open when you sign in, and the services, tasks and menu entries other programs added. Fewer means a faster PC.")
        {
            tabs = new TabStrip(Body);
            var p0 = new Panel { BackColor = Theme.Bg };
            var bar0 = Ui.Toolbar();
            Act(bar0, "Turn off", () => Toggle(false), true, "Turning off…");
            Act(bar0, "Turn on", () => Toggle(true), false, "Turning on…");
            var later = Ui.Btn("Start later", null);
            later.Click += (s, e) =>
            {
                var m = Lookup.NewMenu();
                foreach (var secs in new[] { 30, 60, 120 })
                {
                    int n = secs;
                    Lookup.Add(m, L.F("{0} after sign-in", Later.Words(n)), () => { var t = Run("Setting it to start later…", () => StartLater(n)); }, n == 60);
                }
                Lookup.Shown = m;
                m.Closed += (s2, e2) => { if (Lookup.Shown == m) Lookup.Shown = null; };
                m.Show(later, new System.Drawing.Point(0, later.Height));
            };
            bar0.Controls.Add(later);
            Guard(later);
            Ui.Advanced(Act(bar0, "Delete entry", Delete, false, "Deleting…"));
            Act(bar0, "Refresh", Reload, false, "Reading start-up apps…");
            bar0.Controls.Add(Ui.Btn("Start-up times", (s, e) => BootHistoryDialog.Open(this)));
            bar0.Controls.Add(Ui.Btn("Open file location", (s, e) =>
            {
                var i = Ui.One<StartupItem>(grid);
                if (i == null) return;
                string exe = Util.ExeFromCommand(i.Command);
                if (exe != null && File.Exists(exe)) Util.ShowInExplorer(exe); else SetStatus("Couldn't find that program's file.");
            }));

            grid = Ui.Grid();
            Ui.Filter(bar0, grid);
            Ui.Col(grid, "Status", L.Es ? 13 : 9);
            Ui.Tip(Ui.Col(grid, "Start-up impact", 13), "How much it slows down signing in, measured the way Task Manager does: High = more than 1 second of processor time or 3 MB read from the disk. Needs administrator.");
            Ui.Col(grid, "Name", 22);
            Ui.Col(grid, "Publisher", 18);
            Ui.Tip(Ui.Tr(Ui.Col(grid, "Starts from", 16)), "Where Windows finds it: a registry entry (for everyone or just your account), a Start-up folder, or a scheduled task.");
            Ui.Col(grid, "Command", 50); ((WordGrid)grid).Spare("Command");
            Lookup.Attach(grid, 2, 5, null, 3);
            var hint = Ui.Hint("Turning an app off works like Task Manager's Startup tab and can be undone. Start later keeps an app but starts it a little after you sign in, so the desktop is ready sooner (good for chat, game launchers and cloud drives). Keep antivirus, audio and touchpad tools as they are.");
            Ui.Layout(p0, grid, bar0, hint);
            tabs.Add("Start-up apps", p0);
            tabs.Add("Background services", BuildServices(), true);
            tabs.Add("Scheduled tasks", BuildTasks(), true);
            tabs.Add("Right-click menu", BuildMenu(), true);
            tabs.Add("Running now", BuildRunning());
            tabs.Changed += i =>
            {
                if (i == RunTab) { StartRunning(); return; }
                runTimer.Stop();
                if (Busy) return;
                if (i == 0) Summary();
                if (i == 1) { if (services == null) { var t = Run("Reading services…", LoadSvc); } else SvcSummary(); }
                if (i == 2) { if (tasks == null) { var t = Run("Reading scheduled tasks…", LoadTasks); } else TaskSummary(); }
                if (i == 3) { if (menu == null) { var t = Run("Reading the right-click menu…", LoadMenu); } else MenuSummary(); }
            };
        }

        public override void ShowTab(int i) { tabs.Select(i); }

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
            foreach (var n in StartWatch.Take(items)) { news.RemoveAll(x => x.Name == n.Name); news.Add(n); }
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
            var fresh = news.Where(n => items.Any(i => i.Enabled && i.Name == n.Name)).ToList();
            SetStatus((fresh.Count > 0 ? L.T("New:") + " " + StartWatch.Say(fresh) + " " : "") + L.F("{0} with Windows, {1} turned off.", Util.Plural(items.Count(i => i.Enabled), "app starts", "apps start"), items.Count(i => !i.Enabled)) + " " +
                      (high > 0 ? L.F("{0} a high start-up impact.", Util.Plural(high, "has", "have")) + " " : "") +
                      (impacts.Count == 0 && impactWhy != null ? ImpactWhy() + " " : "") + L.T("Select one or more rows, then Turn off / Turn on."));
        }

        // Said once in the status line instead of in every row.
        string ImpactWhy()
        {
            return impactWhy == "Needs admin" ? L.T("Start-up impact needs administrator (Restart as administrator, bottom left).")
                 : impactWhy == "Not measured yet" ? L.T("Windows hasn't measured start-up impact yet: it does over the next few sign-ins.")
                 : L.T("Windows' start-up measurements couldn't be read.");
        }

        string Level(StartupItem i) { var m = StartupImpact.For(impacts, i); return m == null ? null : m.Level; }

        object ImpactCell(StartupItem i)
        {
            var m = StartupImpact.For(impacts, i);
            if (m == null) return new Rank(-1, impacts.Count == 0 && impactWhy != null ? "—" : L.T("Not measured"));   // why: once, in the status line
            return new Rank(m.Level == "High" ? 3 : m.Level == "Medium" ? 2 : 1, L.T(m.Level));
        }

        void Fill()
        {
            grid.Rows.Clear();
            Func<StartupItem, bool> isNew = i => i.Enabled && news.Any(n => n.Name == i.Name);
            foreach (var i in items.OrderByDescending(isNew).ThenByDescending(i => i.Enabled).ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                int r = grid.Rows.Add(L.T(isNew(i) ? "New" : i.Enabled ? "On" : "Off"), ImpactCell(i), i.Name, i.Publisher, i.Where, i.Command);
                var m = StartupImpact.For(impacts, i);
                var ic = grid.Rows[r].Cells[1];
                ic.Style.ForeColor = m == null ? Theme.Muted : m.Level == "High" ? Theme.Warn : m.Level == "Medium" ? Theme.Text : Theme.Muted;
                ic.ToolTipText = m != null ? StartupImpact.Detail(m) : impacts.Count == 0 && impactWhy != null ? ImpactWhy() : L.T("Windows hasn't measured this one (it may not have started at the last sign-in).");
                grid.Rows[r].Tag = i;
                grid.Rows[r].Cells[0].Style.ForeColor = isNew(i) ? Theme.Warn : i.Enabled ? Theme.Good : Theme.Muted;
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

        async Task StartLater(int secs)
        {
            var sel = Ui.Selected<StartupItem>(grid);
            if (sel.Count == 0) { SetStatus("Select one or more apps first."); return; }
            var ok = sel.Where(i => Later.Check(i) == null).ToList();
            var skipped = sel.Where(i => !ok.Contains(i)).Select(i => "• " + i.Name + ": " + Later.Check(i)).ToList();
            if (ok.Count == 0) { Tell(string.Join("\n", skipped)); SetStatus(""); return; }
            if (!Ask(L.F("Start {0} {1} after sign-in?", Util.Plural(ok.Count, "app", "apps"), Later.Words(secs)) + "\n\n" + string.Join("\n", ok.Select(i => "• " + i.Name)) + "\n\n"
                     + L.T("Windows starts them through a scheduled task once that time has passed, so the desktop is ready sooner. History can undo it.")
                     + (skipped.Count > 0 ? "\n\n" + L.T("Left as they are:") + "\n" + string.Join("\n", skipped) : ""))) { SetStatus(""); return; }
            var errors = new List<string>();
            await Task.Run(() =>
            {
                foreach (var i in ok)
                {
                    string err = null;
                    try { err = Later.Apply(i, secs); } catch (Exception ex) { err = ex.Message; }
                    if (err != null) errors.Add(i.Name + ": " + err);
                }
            });
            await Reload();
            if (errors.Count > 0) Tell(L.F("Some items couldn't be changed:\n\n{0}", string.Join("\n", errors)));
            SetStatus(L.F("{0} will start {1} after sign-in. Undo is in History.", Util.Plural(ok.Count - errors.Count, "app", "apps"), Later.Words(secs)));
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
