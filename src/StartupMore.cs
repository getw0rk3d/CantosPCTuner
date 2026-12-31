using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // Start-up apps → Background services, Scheduled tasks, Right-click menu.
    partial class StartupPage
    {
        DataGridView gSvc, gTask, gMenu;
        List<ServiceItem> services;
        List<TaskItem> tasks;
        List<CtxEntry> menu;

        static readonly string BlockedFull = "HKLM\\" + Background.BlockedKey;

        // ---------- Background services ----------

        Panel BuildServices()
        {
            var p = new Panel { BackColor = Theme.Bg };
            var bar = Ui.Toolbar();
            Act(bar, "Start only when needed", () => SetSvc("demand"), true, "Changing services…");
            Act(bar, "Turn off", () => SetSvc("disabled"), false, "Changing services…");
            Act(bar, "Start with Windows", () => SetSvc("auto"), false, "Changing services…");
            Act(bar, "Refresh", LoadSvc, false, "Reading services…");
            gSvc = Ui.Grid();
            Ui.Filter(bar, gSvc);
            Ui.Tr(Ui.Col(gSvc, "Status", L.Es ? 13 : 9));
            Ui.Tip(Ui.Tr(Ui.Col(gSvc, "Starts", L.Es ? 21 : 14)), "With Windows: starts at every boot. When needed: only when a program asks for it. Off: never.");
            Ui.Col(gSvc, "Name", L.Es ? 23 : 26);
            Ui.Col(gSvc, "Publisher", 18);
            Ui.Tip(Ui.Tr(Ui.Col(gSvc, "Kind", L.Es ? 12 : 9)), "Security (antivirus, firewall, VPN) and Hardware (sound, graphics, touchpad): leave these alone. Updater: usually fine set to When needed.");
            Ui.Col(gSvc, "What it does", L.Es ? 32 : 40); ((WordGrid)gSvc).Spare("Kind");
            Lookup.Attach(gSvc, 2, -1, L.T("Windows service"));
            var hint = Ui.Hint("Other companies' background services (Windows' own aren't listed). \"Start only when needed\" is the safe choice: the service still starts when its program asks for it. Leave audio, graphics, touchpad, VPN and antivirus services as they are. Changes take effect at the next restart and can be undone in History.");
            Ui.Layout(p, gSvc, bar, hint);
            return p;
        }

        async Task LoadSvc()
        {
            services = await Task.Run(() => Background.Services());
            FillSvc();
            SvcSummary();
        }

        void FillSvc()
        {
            gSvc.Rows.Clear();
            foreach (var s in services.OrderBy(s => s.Mode == "Disabled" ? 2 : s.Mode == "Manual" ? 1 : 0).ThenBy(s => s.Display, StringComparer.CurrentCultureIgnoreCase))
            {
                int i = gSvc.Rows.Add(s.State == "Running" ? "Running" : "Stopped", s.ModeText, s.Display, s.Company, s.Kind, s.Desc);
                var r = gSvc.Rows[i];
                r.Tag = s;
                r.Cells[0].Style.ForeColor = s.State == "Running" ? Theme.Good : Theme.Muted;
                if (s.Mode == "Disabled") foreach (int c in new[] { 1, 2, 3 }) r.Cells[c].Style.ForeColor = Theme.Muted;
                if (s.Kind == "Updater") r.Cells[4].Style.ForeColor = Theme.Info;
                else if (s.Kind == "Security" || s.Kind == "Hardware") r.Cells[4].Style.ForeColor = Theme.Warn;
                r.Cells[2].ToolTipText = s.Name + "\n" + s.Command;
                r.Cells[5].ToolTipText = s.Desc;
            }
            if (gSvc.Rows.Count > 0) gSvc.ClearSelection();
        }

        void SvcSummary()
        {
            if (services == null) return; if (services.Count == 0 && Util.NoWmi) { SetStatus(Util.NoWmiText); return; }
            int auto = services.Count(s => s.Mode == "Automatic"), upd = services.Count(s => s.Mode == "Automatic" && s.Kind == "Updater");
            SetStatus(L.F("{0} from other companies; {1} with Windows.", Util.Plural(services.Count, "service", "services"), auto) +
                      (upd > 0 ? " " + L.F("{0} can safely start only when needed.", Util.Plural(upd, "updater", "updaters")) : "") +
                      (Util.IsAdmin ? "" : " " + L.T("Changing them needs administrator.")));
        }

        async Task SetSvc(string mode)
        {
            var sel = Ui.Selected<ServiceItem>(gSvc);
            if (sel.Count == 0) { SetStatus("Select one or more services first."); return; }
            if (!Util.IsAdmin) { Tell("Changing services needs administrator. Use Restart as administrator (bottom left), then try again."); return; }
            string what = mode == "demand" ? "Start only when needed" : mode == "disabled" ? "Turn off" : "Start with Windows";
            var touchy = sel.Where(s => s.Kind == "Security" || s.Kind == "Hardware").ToList();
            string text = L.F("{0}: {1}?", L.T(what), Util.Plural(sel.Count, "service", "services")) + "\n\n" + string.Join("\n", sel.Take(15).Select(s => "• " + s.Display)) +
                          (touchy.Count > 0 && mode != "auto" ? "\n\n" + L.F("Careful: {0} looks like a security or hardware service. Without it, sound, graphics, a VPN or protection can stop working.", string.Join(", ", touchy.Select(s => s.Display))) : "") +
                          "\n\n" + L.T("It takes effect at the next restart. Undo it in History.");
            if (!Ask(text)) return;
            if (mode != "auto" && !await RestorePointFirst()) return;
            var errors = new List<string>();
            await Task.Run(() =>
            {
                foreach (var s in sel)
                {
                    string err;
                    try { err = Background.SetService(s, mode); } catch (Exception ex) { err = ex.Message; }
                    if (err != null) errors.Add(s.Display + ": " + err);
                }
            });
            FillSvc();
            if (errors.Count > 0) Tell(L.F("Some items couldn't be changed:\n\n{0}", string.Join("\n", errors)));
            SetStatus(L.F("Changed {0}. Takes effect the next time Windows starts.", Util.Plural(sel.Count - errors.Count, "service", "services")));
        }

        // ---------- Scheduled tasks ----------

        Panel BuildTasks()
        {
            var p = new Panel { BackColor = Theme.Bg };
            var bar = Ui.Toolbar();
            Act(bar, "Turn off", () => SetTask(false), true, "Changing tasks…");
            Act(bar, "Turn on", () => SetTask(true), false, "Changing tasks…");
            Act(bar, "Refresh", LoadTasks, false, "Reading scheduled tasks…");
            gTask = Ui.Grid();
            Ui.Filter(bar, gTask);
            Ui.Tr(Ui.Col(gTask, "Status", 8));
            Ui.Col(gTask, "Name", 26);
            Ui.Col(gTask, "Runs", 16);   // already in the right language
            Ui.Col(gTask, "Publisher", 18);
            Ui.Tr(Ui.Col(gTask, "Kind", 9));
            Ui.Col(gTask, "Command", 40);
            Lookup.Attach(gTask, 1, 5, L.T("scheduled task"));
            var hint = Ui.Hint("Tasks other programs scheduled: updaters, helpers and reminders (Windows' own aren't listed). Turning one off stops it running; the program stays installed. Updater tasks keep apps patched: if you turn them off, update those apps in Programs → App updates.");
            Ui.Layout(p, gTask, bar, hint);
            return p;
        }

        async Task LoadTasks()
        {
            tasks = await Task.Run(() => Background.Tasks());
            FillTasks();
            TaskSummary();
            if (tasks.Count == 0 && await Task.Run(() => Util.NoScripts)) SetStatus(Util.NoScriptsText);
        }

        void FillTasks()
        {
            gTask.Rows.Clear();
            foreach (var t in tasks.OrderByDescending(t => t.Enabled).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                int i = gTask.Rows.Add(t.Enabled ? (t.State == "Running" ? "Running" : "On") : "Off", t.Name, t.When, t.Company, t.Kind, t.Command);
                var r = gTask.Rows[i];
                r.Tag = t;
                r.Cells[0].Style.ForeColor = t.Enabled ? Theme.Good : Theme.Muted;
                if (!t.Enabled) foreach (int c in new[] { 1, 2, 3 }) r.Cells[c].Style.ForeColor = Theme.Muted;
                if (t.Kind == "Updater") r.Cells[4].Style.ForeColor = Theme.Info;
                else if (t.Kind == "Security" || t.Kind == "Hardware") r.Cells[4].Style.ForeColor = Theme.Warn;
                r.Cells[1].ToolTipText = t.Path;
            }
            if (gTask.Rows.Count > 0) gTask.ClearSelection();
        }

        void TaskSummary()
        {
            if (tasks == null) return;
            SetStatus(L.F("{0} from other programs, {1} turned off.", Util.Plural(tasks.Count, "scheduled task", "scheduled tasks"), tasks.Count(t => !t.Enabled)) + " " +
                      L.T("Select one or more rows, then Turn off / Turn on."));
        }

        async Task SetTask(bool on)
        {
            var sel = Ui.Selected<TaskItem>(gTask);
            if (sel.Count == 0) { SetStatus("Select one or more tasks first."); return; }
            var errors = new List<string>();
            await Task.Run(() =>
            {
                foreach (var t in sel)
                {
                    string err;
                    try { err = StartupMgr.SetEnabled(Background.AsStartup(t), on); } catch (Exception ex) { err = ex.Message; }
                    if (err != null) errors.Add(t.Name + ": " + err);
                    else t.State = on ? "Ready" : "Disabled";
                }
            });
            FillTasks();
            if (errors.Count > 0) Tell(L.F("Some items couldn't be changed:\n\n{0}", string.Join("\n", errors)) + (Util.IsAdmin ? "" : "\n\n" + L.T("Most tasks need administrator: use Restart as administrator (bottom left).")));
            SetStatus(L.F(on ? "Turned on {0}." : "Turned off {0}.", Util.Plural(sel.Count - errors.Count, "task", "tasks")) + " " + L.T("Undo it in History."));
        }

        // ---------- Right-click menu ----------

        Panel BuildMenu()
        {
            var p = new Panel { BackColor = Theme.Bg };
            var bar = Ui.Toolbar();
            Act(bar, "Turn off", () => SetMenu(false), true, "Changing the menu…");
            Act(bar, "Turn on", () => SetMenu(true), false, "Changing the menu…");
            Act(bar, "Remove left-behind entries", RemoveMenu, false, "Removing…");
            Act(bar, "Refresh", LoadMenu, false, "Reading the right-click menu…");
            gMenu = Ui.Grid();
            Ui.Filter(bar, gMenu);
            Ui.Tr(Ui.Col(gMenu, "Status", 11));
            Ui.Col(gMenu, "Entry", 24);
            Ui.Tip(Ui.Col(gMenu, "Shows on", 20), "Where the entry appears when you right-click: files, folders, the desktop or a drive.");
            Ui.Col(gMenu, "Publisher", 16);
            Ui.Tr(Ui.Col(gMenu, "Kind", 10));
            Ui.Col(gMenu, "File", 40);
            Lookup.Attach(gMenu, 1, 5, L.T("context menu"));
            var hint = Ui.Hint("Entries other programs added to File Explorer's right-click menu. \"Left behind\" means the program is gone but its entry stayed: remove those. On Windows 11 most of these are under Show more options. Changes show in new File Explorer windows and can be undone in History.");
            Ui.Layout(p, gMenu, bar, hint);
            return p;
        }

        async Task LoadMenu()
        {
            menu = await Task.Run(() => Background.ContextMenu(Background.Roots()));
            FillMenu();
            MenuSummary();
        }

        void FillMenu()
        {
            gMenu.Rows.Clear();
            foreach (var e in menu)
            {
                string status = e.Missing ? "Left behind" : e.Enabled ? "On" : "Off";
                string where = string.Join(", ", e.Where.Split(new[] { ", " }, StringSplitOptions.None).Select(L.T));
                int i = gMenu.Rows.Add(status, e.Name, where, e.Company, e.Kind == "Handler" ? "Extension" : "Command", e.File);
                var r = gMenu.Rows[i];
                r.Tag = e;
                r.Cells[0].Style.ForeColor = e.Missing ? Theme.Warn : e.Enabled ? Theme.Good : Theme.Muted;
                if (!e.Enabled && !e.Missing) foreach (int c in new[] { 1, 2, 3 }) r.Cells[c].Style.ForeColor = Theme.Muted;
                r.Cells[1].ToolTipText = string.Join("\n", e.Keys);
                if (e.Missing) r.Cells[5].ToolTipText = L.T("This file is gone.");
            }
            if (gMenu.Rows.Count > 0) gMenu.ClearSelection();
        }

        void MenuSummary()
        {
            if (menu == null) return;
            int gone = menu.Count(e => e.Missing);
            SetStatus(L.F("{0} added by other programs.", Util.Plural(menu.Count, "right-click entry", "right-click entries")) + " " +
                      (gone > 0 ? L.F("{0} left behind by removed programs: Remove left-behind entries clears them.", gone) : L.T("None are left behind.")));
        }

        async Task SetMenu(bool on)
        {
            var sel = Ui.Selected<CtxEntry>(gMenu);
            if (sel.Count == 0) { SetStatus("Select one or more entries first."); return; }
            if (!Util.IsAdmin && (sel.Any(e => e.Kind == "Handler") || sel.Any(e => e.Keys.Any(k => k.StartsWith("HKLM")))))
            { Tell("Changing these entries needs administrator. Use Restart as administrator (bottom left), then try again."); return; }
            var errors = new List<string>();
            await Task.Run(() =>
            {
                foreach (var e in sel)
                {
                    string err;
                    try { err = Background.SetCtx(e, on, BlockedFull); } catch (Exception ex) { err = ex.Message; }
                    if (err != null) errors.Add(e.Name + ": " + err);
                }
            });
            FillMenu();
            if (errors.Count > 0) Tell(L.F("Some items couldn't be changed:\n\n{0}", string.Join("\n", errors)));
            SetStatus(L.F(on ? "Turned on {0}." : "Turned off {0}.", Util.Plural(sel.Count - errors.Count, "entry", "entries")) + " " + L.T("Open a new File Explorer window to see it."));
        }

        async Task RemoveMenu()
        {
            if (menu == null) await LoadMenu();
            var gone = menu.Where(e => e.Missing).ToList();
            if (gone.Count == 0) { SetStatus("No left-behind entries: every program in this menu is still installed."); return; }
            if (!Util.IsAdmin && gone.Any(e => e.Keys.Any(k => k.StartsWith("HKLM"))))
            { Tell("Removing these entries needs administrator. Use Restart as administrator (bottom left), then try again."); return; }
            if (!Ask(L.F("Remove {0}?", Util.Plural(gone.Count, "left-behind entry", "left-behind entries")) + "\n\n" + string.Join("\n", gone.Take(15).Select(e => "• " + e.Name + "  (" + e.File + ")")) +
                     "\n\n" + L.T("Their programs are gone, so these entries do nothing. The registry keys are backed up first and Undo in History puts them back."))) return;
            var log = new StringBuilder();
            string backup = await Task.Run(() => Background.RemoveCtx(gone, s => { lock (log) log.AppendLine(s); }));
            History.Add("Start-up", L.F("Removed {0}", Util.Plural(gone.Count, "left-behind right-click entry", "left-behind right-click entries")), string.Join(", ", gone.Select(e => e.Name)), "reg-folder", backup,
                        "Undo puts the registry keys back.");
            TextDialog.Show(this, L.T("Remove left-behind entries"), log.ToString());
            await LoadMenu();
        }
    }
}
