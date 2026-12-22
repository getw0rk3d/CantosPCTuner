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
            Bar.Controls.Add(Ui.Btn("Before and after", (s, e) => CompareDialog.Open(this)));
            Bar.Controls.Add(Ui.Btn("Refresh", (s, e) => Reload()));
            Bar.Controls.Add(Ui.Btn("Open backups folder", (s, e) =>
            {
                var h = Ui.Selected<HistoryEntry>(grid).FirstOrDefault();
                string dir = h != null && h.UndoKind == "reg-folder" && Directory.Exists(h.UndoData) ? h.UndoData : History.BackupDir;
                if (Directory.Exists(dir)) Util.Open(dir); else SetStatus("No backups yet.");
            }));
            Bar.Controls.Add(Ui.Btn("Removed folders", (s, e) => { HeldDialog.Open(this); Reload(); }));
            Bar.Controls.Add(Ui.Btn("Open Recycle Bin", (s, e) => Util.Open("shell:RecycleBinFolder")));
            Bar.Controls.Add(Ui.Btn("Restore points", (s, e) => Util.Open(Util.Sys("rstrui.exe"))));
            Bar.Controls.Add(Ui.Btn("Full action log", (s, e) => { if (File.Exists(Util.LogFile)) Util.Open(Util.LogFile); else SetStatus("Nothing has been changed yet."); }));

            grid = Ui.Grid();
            Ui.Filter(Bar, grid);
            Ui.Col(grid, "When", 13, "g");
            Ui.Tr(Ui.Col(grid, "Area", 11));
            Ui.Tr(Ui.Col(grid, "Change", 36));
            Ui.Tr(Ui.Col(grid, "Details", 34));
            Ui.Tr(Ui.Col(grid, "Undo", 26));
            grid.CellDoubleClick += async (s, e) => { if (e.RowIndex >= 0) await Run("Undoing…", Undo); };
            var hint = Ui.Hint("Stored on this PC in %LOCALAPPDATA%\\CantosPCTuner. For bigger rollbacks, Restore points takes the whole system back to an earlier date.");
            Ui.Layout(Body, grid, hint);
        }

        protected override void OnFirstShow() { Reload(); }
        protected override void OnShowAgain() { if (!Busy) Reload(); }

        void Reload()
        {
            entries = History.Load();
            int undoable = 0;
            grid.Rows.Clear();
            foreach (var h in entries)
            {
                // Folders it moved aside: until when they're kept, or that they're gone.
                var until = h.UndoKind == "held" && !h.Undone ? Held.Until(h.UndoData) : null;
                bool expired = h.UndoKind == "held" && !h.Undone && until == null;
                if (h.CanUndo && !expired && h.UndoKind != "recycle") undoable++;
                string undo = h.Undone ? "Undone ✓" : expired ? L.T("Not kept any more") : until != null ? L.F("Can be undone until {0}", until.Value.ToString(L.Es ? "d MMM" : "MMM d", L.Culture)) : h.CanUndo ? (h.UndoKind == "recycle" ? "In the Recycle Bin" : "Can be undone") : (h.Hint.Length > 0 ? h.Hint : "—");
                int i = grid.Rows.Add(h.When, h.Area, h.Title, h.Detail, undo);
                var r = grid.Rows[i];
                r.Tag = h;
                r.Cells[3].ToolTipText = h.Detail;
                r.Cells[4].ToolTipText = L.T(h.Hint);
                r.Cells[4].Style.ForeColor = h.CanUndo && !expired ? Theme.Good : Theme.Muted;
                if (h.Undone) { r.Cells[2].Style.ForeColor = Theme.Muted; }
            }
            if (grid.Rows.Count > 0) grid.ClearSelection();
            Ui.Empty(grid, "Nothing has been changed yet.", false);
            SetStatus(entries.Count == 0 ? "Nothing has been changed yet." : L.F("{0}, {1} can be undone here.", Util.Plural(entries.Count, "change", "changes"), undoable));
        }

        async Task Undo()
        {
            var h = Ui.Selected<HistoryEntry>(grid).FirstOrDefault();
            if (h == null) { SetStatus("Select a change first."); return; }
            if (!h.CanUndo) { Tell(h.Undone ? "That change was already undone." : L.F("This one can't be undone here.{0}", (h.Hint.Length > 0 ? "\n\n" + h.Hint : ""))); return; }
            if (h.UndoKind != "recycle" && !Ask(L.F("Undo this change?\n\n{0}", h.Title))) return;
            string err = await Task.Run(() => History.Undo(h));
            if (err == "OPENED") { SetStatus("The Recycle Bin is open: right-click the item and choose Restore."); return; }
            Reload();
            if (err != null) Tell(L.F("Couldn't undo it:\n\n{0}", err));
            else
            {
                Main.State.Startup = null;
                SetStatus(L.F("Undone: {0}.", h.Title));
            }
        }
    }
}
