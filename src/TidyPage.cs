using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // Windows settings that add clutter or slow things down, each one switch, each one undoable in History.
    class TidyPage : Page
    {
        readonly DataGridView grid;
        Dictionary<Tweak, bool?> state = new Dictionary<Tweak, bool?>();
        bool filling;

        public TidyPage() : base("Windows tidy-up", "Turn off ads, tips and background extras, and choose speed settings. Every change can be undone in History.")
        {
            Act(Bar, "Apply changes", Apply, true, "Applying…");
            Bar.Controls.Add(Ui.Btn("Tick recommended", (s, e) =>
            {
                foreach (DataGridViewRow r in grid.Rows)
                {
                    var t = r.Tag as Tweak;
                    if (t != null && !r.Cells[0].ReadOnly && t.Recommended) r.Cells[0].Value = true;
                }
                ShowPending();
            }));
            Act(Bar, "Restart Explorer", async () =>
            {
                if (!Ask("Restart Explorer now?\n\nThe taskbar and open File Explorer windows close and come back in a few seconds. Your apps keep running.")) return;
                await Task.Run(() => Tweaks.RestartExplorer());
                SetStatus("Explorer restarted.");
            }, false, "Restarting Explorer…");
            Act(Bar, "Refresh", Reload, false, "Reading settings…");

            grid = Ui.Grid();
            grid.MultiSelect = false;
            var on = Ui.CheckCol(grid); on.HeaderText = "On";
            Ui.Col(grid, "Group", 16);
            Ui.Col(grid, "Setting", 30);
            Ui.Col(grid, "What it does", 58);
            Ui.Col(grid, "Takes effect", 14);
            grid.RowTemplate.Height = Ui.S(34);
            grid.CellValueChanged += (s, e) => { if (!filling && e.ColumnIndex == 0) ShowPending(); };
            var hint = Ui.Lbl("Ticked = the setting is on. Change the ticks, then Apply changes. Recommended ones are marked ★.", Theme.Base, Theme.Muted);
            hint.Dock = DockStyle.Bottom; hint.AutoSize = false; hint.Height = Ui.S(26); hint.TextAlign = ContentAlignment.BottomLeft;
            Ui.Layout(Body, grid, hint);
        }

        protected override void OnFirstShow() { var t = Run("Reading settings…", Reload); }
        protected override void OnShowAgain() { if (!Busy && Pending().Count == 0) { var t = Run("Reading settings…", Reload); } }

        async Task Reload()
        {
            var list = Tweaks.All.Where(t => !t.Hidden).ToList();
            state = await Task.Run(() => list.ToDictionary(t => t, t => { try { return t.IsOn(); } catch { return (bool?)null; } }));
            Fill();
            ShowPending();
        }

        void Fill()
        {
            filling = true;
            grid.Rows.Clear();
            foreach (var kv in state)
            {
                var t = kv.Key;
                bool? cur = kv.Value;
                string note = cur == null ? "Not on this PC" : t.Admin && !Util.IsAdmin ? "Needs admin" : t.AfterText;
                int i = grid.Rows.Add(cur == true, t.Group, (t.Recommended ? "★ " : "") + t.Name, t.Desc, note);
                var r = grid.Rows[i];
                r.Tag = t;
                r.Cells[3].ToolTipText = t.Desc;
                if (cur == null || (t.Admin && !Util.IsAdmin)) { r.Cells[0].ReadOnly = true; r.DefaultCellStyle.ForeColor = Theme.Muted; }
                if (t.Recommended && cur != true) r.Cells[2].Style.ForeColor = Theme.Warn;
            }
            filling = false;
            grid.ClearSelection();
        }

        List<Tuple<Tweak, bool>> Pending()
        {
            grid.EndEdit();
            var l = new List<Tuple<Tweak, bool>>();
            foreach (DataGridViewRow r in grid.Rows)
            {
                var t = r.Tag as Tweak;
                bool? cur;
                if (t == null || r.Cells[0].ReadOnly || !state.TryGetValue(t, out cur)) continue;
                bool want = r.Cells[0].Value is bool && (bool)r.Cells[0].Value;
                if (want != (cur == true)) l.Add(Tuple.Create(t, want));
            }
            return l;
        }

        void ShowPending()
        {
            int n = Pending().Count;
            int rec = state.Count(kv => kv.Key.Recommended && kv.Value == false);
            SetStatus(n > 0 ? Util.Plural(n, "change", "changes") + " waiting — press Apply changes."
                : rec > 0 ? Util.Plural(rec, "recommended setting is", "recommended settings are") + " still off. Press Tick recommended, then Apply changes."
                : "All recommended settings are on.");
        }

        async Task Apply()
        {
            var todo = Pending();
            if (todo.Count == 0) { SetStatus("Nothing changed."); return; }
            if (!Ask("Apply " + Util.Plural(todo.Count, "change", "changes") + "?\n\n" + string.Join("\n", todo.Select(x => (x.Item2 ? "• On: " : "• Off: ") + x.Item1.Name)) +
                     "\n\nEach one can be undone in History.")) return;
            var errors = new List<string>();
            await Task.Run(() =>
            {
                foreach (var x in todo)
                {
                    string err;
                    try { err = Tweaks.Set(x.Item1, x.Item2); } catch (Exception ex) { err = ex.Message; }
                    if (err != null) errors.Add(x.Item1.Name + ": " + err);
                }
            });
            await Reload();
            bool explorer = todo.Any(x => x.Item1.After == "explorer"), signout = todo.Any(x => x.Item1.After == "signout"), restart = todo.Any(x => x.Item1.After == "restart");
            string after = restart ? "Restart the PC to finish." : signout ? "Sign out and back in to see everything." : explorer ? "Press Restart Explorer to see the taskbar and search changes." : "";
            if (errors.Count > 0) Tell("Some settings couldn't be changed:\n\n" + string.Join("\n", errors));
            SetStatus("Applied " + (todo.Count - errors.Count) + " of " + todo.Count + ". " + after);
        }
    }
}
