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
            Ui.Col(grid, "Name", 22);
            Ui.Col(grid, "Publisher", 18);
            Ui.Col(grid, "Starts from", 16);
            Ui.Col(grid, "Command", 50);
            var hint = Ui.Lbl("Turning an app off works like Task Manager's Startup tab and can be undone. Keep antivirus, audio and touchpad tools, and anything you want running as soon as you sign in.", Theme.Base, Theme.Muted);
            hint.Dock = DockStyle.Bottom; hint.AutoSize = false; hint.Height = Ui.S(26); hint.TextAlign = System.Drawing.ContentAlignment.BottomLeft;
            Ui.Layout(Body, grid, hint);
        }

        protected override void OnFirstShow()
        {
            if (Main.State.Startup != null) { items = Main.State.Startup; Fill(); Summary(); }
            else { var t = Run("Reading start-up apps…", Reload); }
        }

        protected override void OnShowAgain()
        {
            if (!Busy && Main.State.Startup == null) { var t = Run("Reading start-up apps…", Reload); }
        }

        async Task Reload()
        {
            items = await Task.Run(() => StartupMgr.List());
            Main.State.Startup = items;
            Fill();
            Summary();
        }

        void Summary()
        {
            SetStatus(Util.Plural(items.Count(i => i.Enabled), "app starts", "apps start") + " with Windows, " + items.Count(i => !i.Enabled) + " turned off. Select one or more rows, then Turn off / Turn on.");
        }

        void Fill()
        {
            grid.Rows.Clear();
            foreach (var i in items.OrderByDescending(i => i.Enabled).ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                int r = grid.Rows.Add(i.Enabled ? "On" : "Off", i.Name, i.Publisher, i.Where, i.Command);
                grid.Rows[r].Tag = i;
                grid.Rows[r].Cells[0].Style.ForeColor = i.Enabled ? Theme.Good : Theme.Muted;
                if (!i.Enabled) { grid.Rows[r].Cells[1].Style.ForeColor = Theme.Muted; grid.Rows[r].Cells[2].Style.ForeColor = Theme.Muted; }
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
            if (errors.Count > 0) Tell("Some items couldn't be changed:\n\n" + string.Join("\n", errors));
            SetStatus("Turned " + (on ? "on " : "off ") + Util.Plural(sel.Count - errors.Count, "app", "apps") + ". Takes effect the next time you sign in.");
        }

        async Task Delete()
        {
            var sel = Ui.Selected<StartupItem>(grid);
            if (sel.Count == 0) { SetStatus("Select one or more apps first."); return; }
            if (!Ask("Delete " + Util.Plural(sel.Count, "start-up entry", "start-up entries") + "?\n\n" + string.Join("\n", sel.Select(i => "• " + i.Name)) +
                     "\n\nThis removes the entry itself (the app stays installed). Turning it off is usually enough and is easier to undo.")) return;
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
            if (errors.Count > 0) Tell("Some entries couldn't be deleted:\n\n" + string.Join("\n", errors));
            await Reload();
        }
    }
}
