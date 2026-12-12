using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // Everything Cantos PC Tuner changed on this PC, newest first, with Undo.
    class HistoryPage : Page
    {
        readonly DataGridView grid;
        List<HistoryEntry> entries = new List<HistoryEntry>();

        public HistoryPage() : base("History", "Every change made on this PC, newest first. Select one and press Undo.")
        {
            Act(Bar, "Undo selected", Undo, true, "Undoing…");
            Bar.Controls.Add(Ui.Btn("Refresh", (s, e) => Reload()));
            Bar.Controls.Add(Ui.Btn("Open backups folder", (s, e) =>
            {
                var h = Ui.Selected<HistoryEntry>(grid).FirstOrDefault();
                string dir = h != null && h.UndoKind == "reg-folder" && Directory.Exists(h.UndoData) ? h.UndoData : History.BackupDir;
                if (Directory.Exists(dir)) Util.Open(dir); else SetStatus("No backups yet.");
            }));
            Bar.Controls.Add(Ui.Btn("Open Recycle Bin", (s, e) => Util.Open("shell:RecycleBinFolder")));
            Bar.Controls.Add(Ui.Btn("Restore points", (s, e) => Util.Open(Util.Sys("rstrui.exe"))));
            Bar.Controls.Add(Ui.Btn("Full action log", (s, e) => { if (File.Exists(Util.LogFile)) Util.Open(Util.LogFile); else SetStatus("Nothing has been changed yet."); }));

            grid = Ui.Grid();
            Ui.Col(grid, "When", 13, "g");
            Ui.Col(grid, "Area", 11);
            Ui.Col(grid, "Change", 36);
            Ui.Col(grid, "Details", 34);
            Ui.Col(grid, "Undo", 26);
            grid.CellDoubleClick += async (s, e) => { if (e.RowIndex >= 0) await Run("Undoing…", Undo); };
            var hint = Ui.Lbl("Stored on this PC in %LOCALAPPDATA%\\CantosPCTuner. For bigger rollbacks, Restore points takes the whole system back to an earlier date.", Theme.Base, Theme.Muted);
            hint.Dock = DockStyle.Bottom; hint.AutoSize = false; hint.Height = Ui.S(26); hint.TextAlign = ContentAlignment.BottomLeft;
            Ui.Layout(Body, grid, hint);
        }

        protected override void OnFirstShow() { Reload(); }
        protected override void OnShowAgain() { if (!Busy) Reload(); }

        void Reload()
        {
            entries = History.Load();
            grid.Rows.Clear();
            foreach (var h in entries)
            {
                string undo = h.Undone ? "Undone ✓" : h.CanUndo ? (h.UndoKind == "recycle" ? "In the Recycle Bin" : "Can be undone") : (h.Hint.Length > 0 ? h.Hint : "—");
                int i = grid.Rows.Add(h.When, h.Area, h.Title, h.Detail, undo);
                var r = grid.Rows[i];
                r.Tag = h;
                r.Cells[3].ToolTipText = h.Detail;
                r.Cells[4].ToolTipText = h.Hint;
                r.Cells[4].Style.ForeColor = h.Undone ? Theme.Muted : h.CanUndo ? Theme.Good : Theme.Muted;
                if (h.Undone) { r.Cells[2].Style.ForeColor = Theme.Muted; }
            }
            if (grid.Rows.Count > 0) grid.ClearSelection();
            SetStatus(entries.Count == 0 ? "Nothing has been changed yet." : Util.Plural(entries.Count, "change", "changes") + ", " + entries.Count(e => e.CanUndo && e.UndoKind != "recycle") + " can be undone here.");
        }

        async Task Undo()
        {
            var h = Ui.Selected<HistoryEntry>(grid).FirstOrDefault();
            if (h == null) { SetStatus("Select a change first."); return; }
            if (!h.CanUndo) { Tell(h.Undone ? "That change was already undone." : "This one can't be undone here." + (h.Hint.Length > 0 ? "\n\n" + h.Hint : "")); return; }
            if (h.UndoKind != "recycle" && !Ask("Undo this change?\n\n" + h.Title)) return;
            string err = await Task.Run(() => History.Undo(h));
            if (err == "OPENED") { SetStatus("The Recycle Bin is open: right-click the item and choose Restore."); return; }
            Reload();
            if (err != null) Tell("Couldn't undo it:\n\n" + err);
            else
            {
                Main.State.Startup = null;
                SetStatus("Undone: " + h.Title + ".");
            }
        }
    }
}
