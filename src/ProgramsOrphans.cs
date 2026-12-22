using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // Programs → Leftover folders: folders programs that are gone left in Program Files, ProgramData and AppData.
    // Nothing is ticked: each one is checked by the person, and is kept for 30 days after it's removed (Held).
    partial class ProgramsPage
    {
        DataGridView gOrph;
        List<OrphanFolder> orphans;
        const int OrphTab = 4;

        Control BuildOrphans()
        {
            var p = new Panel { BackColor = Theme.Bg };
            var bar = Ui.Toolbar();
            Act(bar, "Find leftover folders", FindOrphans, true, "Looking for leftover folders…");
            Act(bar, "Remove ticked folders", RemoveOrphans, false, "Removing the folders…");
            bar.Controls.Add(Ui.Btn("Removed folders", (s, e) => HeldDialog.Open(this)));
            bar.Controls.Add(Ui.Btn("Broken shortcuts", (s, e) => BrokenDialog.Open(this)));
            bar.Controls.Add(Ui.Btn("Open folder", (s, e) =>
            {
                var o = Ui.Selected<OrphanFolder>(gOrph).FirstOrDefault();
                if (o != null && Directory.Exists(o.Path)) Util.ShowInExplorer(o.Path); else SetStatus("Select a folder in the list first.");
            }));
            gOrph = Ui.Grid();
            // One tick at a time: up to 1.9.0 one click on ✓ ticked every folder, looked at or not.
            Ui.Tip(Ui.CheckCol(gOrph, false), "Tick folders one by one, after a look inside. Clicking here doesn't tick them all.");
            Ui.Col(gOrph, "Folder", 46);
            var sz = Ui.Col(gOrph, "Size", 10); sz.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            Ui.Tip(Ui.Col(gOrph, "Last changed", 12, "yyyy-MM-dd"), "The newest file inside. Folders something changed in the last 3 months aren't listed: a program still uses them.");
            Ui.Tr(Ui.Col(gOrph, "In", 15));
            Ui.Tip(Ui.Tr(Ui.Col(gOrph, "Why it's listed", 17)), "No program matches it: no installed program or Store app has that name, publisher or folder, and nothing points into it (start-up entries, shortcuts, scheduled tasks, services, running programs). Empty folder: nothing inside. Holds scripts or Name says nothing: listed so you know, but it can't be ticked.");
            Lookup.Attach(gOrph, r => { var o = r.Tag as OrphanFolder; return o == null ? null : new Lookup.Item { Name = Path.GetFileName(o.Path), Path = o.Path, Hint = L.T("folder") }; });
            gOrph.CellDoubleClick += (s, e) => { var o = e.RowIndex >= 0 ? gOrph.Rows[e.RowIndex].Tag as OrphanFolder : null; if (o != null && Directory.Exists(o.Path)) Util.ShowInExplorer(o.Path); };
            var hint = Ui.Hint("Folders in Program Files, ProgramData and AppData that no installed program matches, nothing points into (start-up entries, shortcuts, scheduled tasks, services, running programs) and nothing has changed in 3 months, usually left by programs you removed. Nothing is ticked: open each one and tick only what you recognise. Folders that hold only scripts, or whose name doesn't say what they are, can't be ticked. Removed folders are kept for 30 days, so you can put them back.");
            Ui.Layout(p, gOrph, bar, hint);
            return p;
        }

        async Task FindOrphans()
        {
            if (programs == null || programs.Count == 0) programs = await Task.Run(() => Programs.List());
            var progs = programs;
            orphans = await Task.Run(() => Orphans.Find(progs, CancellationToken.None));
            FillOrphans();
            Ui.Empty(gOrph, "No leftover folders found.");
            long total = orphans.Sum(o => o.Bytes);
            int careful = orphans.Count(o => o.Caution != null);
            SetStatus(orphans.Count == 0 ? L.T("No leftover folders found.")
                : L.F("{0} found ({1}). Open each one before you tick it: double-click a row to see what's inside.", Util.Plural(orphans.Count, "leftover folder", "leftover folders"), Util.Size(total))
                  + (careful == 0 ? "" : " " + L.F("{0} at the bottom can't be ticked: they may be yours.", careful)));
        }

        void FillOrphans()
        {
            gOrph.Rows.Clear();
            if (orphans == null) return;
            foreach (var o in orphans)
            {
                int i = gOrph.Rows.Add(false, o.Path, new Sz(o.Bytes), o.Changed, o.Where, o.Caution ?? o.Why);
                var row = gOrph.Rows[i];
                row.Tag = o;
                if (o.Caution != null)
                {
                    // Not offered: the tick box stays empty.
                    row.Cells[0].ReadOnly = true;
                    row.Cells[5].Style.ForeColor = row.Cells[5].Style.SelectionForeColor = Theme.Warn;
                    row.Cells[0].ToolTipText = row.Cells[5].ToolTipText = L.T(Orphans.CautionTip(o.Caution));
                }
            }
        }

        async Task RemoveOrphans()
        {
            var sel = Ui.Checked<OrphanFolder>(gOrph, 0).Where(o => o.Caution == null).ToList();
            if (sel.Count == 0) { SetStatus("Tick the folders to remove first."); return; }
            long bytes = sel.Sum(o => o.Bytes);
            if (!Ask(L.F("Remove {0} ({1})?\n\n{2}\n\nThey're kept for 30 days. If a program stops working, select this change in History and press Undo.",
                Util.Plural(sel.Count, "folder", "folders"), Util.Size(bytes), string.Join("\n", sel.Take(8).Select(o => o.Path)) + (sel.Count > 8 ? "\n…" : "")))) return;
            var failed = new List<OrphanFolder>();
            var moved = new List<OrphanFolder>();
            var ids = new List<string>();
            await Task.Run(() =>
            {
                foreach (var o in sel)
                {
                    string why, id = Held.Keep(o.Path, out why);
                    if (id != null) { ids.Add(id); moved.Add(o); }
                    else { failed.Add(o); Util.Log("Leftover folders: " + o.Path + " wasn't moved: " + why); }
                }
            });
            if (moved.Count > 0)
                History.Add("Programs", L.F("Removed {0}", Util.Plural(moved.Count, "leftover folder", "leftover folders")),
                    string.Join("\n", moved.Select(o => o.Path)), "held", Held.Data(null, ids), "Undo puts them back where they were.");
            orphans = orphans.Except(moved).ToList();
            FillOrphans();
            bool needAdmin = failed.Count > 0 && !Util.IsAdmin && failed.Any(o => !o.Path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), StringComparison.OrdinalIgnoreCase));
            SetStatus(failed.Count == 0 ? L.F("Removed {0} ({1}). They're kept for {2} days: Undo is in History, and Removed folders frees the space now.", Util.Plural(moved.Count, "folder", "folders"), Util.Size(moved.Sum(o => o.Bytes)), Held.KeepDays)
                : needAdmin ? L.F("{0} couldn't be moved: folders in Program Files and ProgramData need administrator (Restart as administrator, bottom left).", Util.Plural(failed.Count, "folder", "folders"))
                : L.F("{0} couldn't be moved: a program may have a file in it open.", Util.Plural(failed.Count, "folder", "folders")));
        }
    }
}
