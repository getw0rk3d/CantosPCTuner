using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // "Undo everything": all changes this program made, the newest first, so that each setting ends up the way it was before the first
    // one. It uses the same way back as History does for a single change.
    class UndoItem { public string Title = "", Area = "", State = ""; public DateTime? When; public HistoryEntry Entry; public Func<string> Off; public bool Files, Done; }   // Off: for what runs by itself and has no entry. Files: it brings back files or leftovers

    static class UndoAll
    {
        static readonly string[] settings = { "tweak", "startup", "startup-run", "startup-task", "startup-later", "service", "ctx", "wu-pause", "dns", "wake-device", "wake-timers", "setup", "boost", "fw-block", "gameset", "screen" }, files = { "reg-folder", "held", "sorted", "emptied", "renamed" };

        // What this program runs by itself on this PC. The tests put stand-ins here.
        internal static Func<List<UndoItem>> Own = () =>
        {
            var l = new List<UndoItem>(); Action<string, Func<bool>, Func<string>> add = (t, on, off) => { try { if (on()) l.Add(new UndoItem { Title = L.T(t), Area = L.T("This program"), Off = off }); } catch (Exception ex) { Util.Log("Undo everything: " + ex.Message); } };
            add("Weekly maintenance", AutoClean.IsOn, () => Power.Armed ? AutoClean.Disable() : "not armed"); add("The start-up watch", StartWatch.IsOn, () => Power.Armed ? StartWatch.Switch(false) : "not armed"); add("Alerts every hour", Watch.IsOn, () => { if (!Power.Armed) return "not armed"; Watch.Network = Watch.Drives = Watch.Parts = false; return Watch.Switch(false); }); add("The icon by the clock", () => Tray.On || Tray.AtStart, () => Power.Armed ? Tray.Set(false, false) : "not armed"); return l;
        };
        internal static Func<HistoryEntry, string> Undo = History.Undo; internal static Func<string> Point = () => { var r = Fixes.EnsureRestorePoint("Undo everything"); return r.Ok ? null : r.Message; };

        internal static List<UndoItem> Find(List<HistoryEntry> all, out List<HistoryEntry> not)
        {
            var l = Own(); not = new List<HistoryEntry>(); foreach (var h in all.Where(h => !h.Undone).OrderByDescending(h => h.When))
            {
                bool s = settings.Contains(h.UndoKind), f = files.Contains(h.UndoKind); if (!h.CanUndo || !s && !f || h.UndoKind == "held" && Held.Until(h.UndoData) == null) { if (!Nothing(h)) not.Add(h); continue; } l.Add(new UndoItem { Title = L.T(h.Title), Area = L.T(h.Area), When = h.When, Entry = h, Files = f });
            }
            return l;
        }
        // Entries that changed nothing that could be put back: a check, a backup, a restore point, switching its own things on or off.
        static bool Nothing(HistoryEntry h) { return h.UndoKind != "recycle" && (h.Area == "Settings" || h.Area == "Weekly maintenance" || h.Area == "Backup" || h.Area == "Running now" || h.Area == "Cantos PC Tuner" || h.Title == "Created a restore point" || h.Title == "Backed up drivers"); }

        // One after another. Stops when told to; what's undone by then stays undone.
        internal static int Go(List<UndoItem> l, Action<UndoItem> step, Func<bool> stop) { int ok = 0; foreach (var x in l.OrderByDescending(x => x.When ?? DateTime.MaxValue)) { if (stop()) break; string err; try { err = x.Entry != null ? Undo(x.Entry) : x.Off(); } catch (Exception ex) { err = ex.Message; } x.Done = err == null; x.State = err ?? L.T("Undone ✓"); if (x.Done) ok++; step(x); } return ok; }
    }

    class UndoAllDialog : ListDialog
    {
        readonly Button go, tickAll, rest; readonly CheckBox point; bool busy, halt; List<HistoryEntry> not = new List<HistoryEntry>(); internal List<UndoItem> Items = new List<UndoItem>(); internal static Func<IWin32Window, string, bool> Ask = PhotosDialog.Ask;
        public static void Open(IWin32Window owner) { using (var d = new UndoAllDialog()) d.ShowDialog(owner); }

        internal UndoAllDialog() : this(Ui.Chk("Make a restore point first", Util.IsAdmin)) { }
        UndoAllDialog(CheckBox point) : base("Undo everything", 940, 620, "All changes this program made on this PC and can take back, the newest first. Settings are ticked. Files and leftovers it took away aren't: undoing those brings them back.", "Cleaned junk, uninstalled programs and installed updates can't be taken back here. Files in the Recycle Bin stay there for you to restore.", Strip(point))
        {
            this.point = point; point.Enabled = Util.IsAdmin; Ui.CheckCol(grid, false); Ui.Col(grid, "When", 14, "g"); Ui.Col(grid, "Area", 15); Ui.Col(grid, "Change", 46); Ui.Col(grid, "State", 30); Ui.Wrap(grid, 3, 4); Ui.Empty(grid, "There's nothing to undo: this program changed no settings that are still changed.");
            go = Ui.Btn("Undo the ticked ones", async (s, e) => await Go(), true); tickAll = Ui.Btn("Tick everything", (s, e) => { foreach (DataGridViewRow r in grid.Rows) r.Cells[0].Value = true; }); rest = Ui.Btn("What can't be undone", (s, e) => TextDialog.Show(this, "What can't be undone", string.Join("\r\n", not.Select(h => h.When.ToString("g", L.Culture) + "  " + L.T(h.Title) + (h.Hint.Length > 0 ? "\r\n      " + L.T(h.Hint) : ""))))); foreach (var b in new[] { go, tickAll, rest }) foot.Controls.Add(b);
            FormClosing += (s, e) => { if (!busy) return; e.Cancel = true; closing = false; halt = true; Tell(Sev.Info, L.T("Finishing the one it's at…")); }; go.Enabled = rest.Enabled = tickAll.Enabled = false; Shown += async (s, e) => await Fill();
        }

        internal async Task Fill()
        {
            Tell(Sev.Info, L.T("Looking…")); List<HistoryEntry> n = null; List<UndoItem> l = null; await Task.Run(() => l = UndoAll.Find(History.Load(), out n)); if (closing || IsDisposed) return; Items = l; not = n; grid.Rows.Clear(); foreach (var x in l) { int i = grid.Rows.Add(!x.Files, x.When, x.Area, x.Title, x.Files ? L.T("Brings back files or leftovers") : x.Entry == null ? L.T("Runs by itself: turns it off") : ""); grid.Rows[i].Tag = x; if (x.Entry != null) grid.Rows[i].Cells[3].ToolTipText = x.Entry.Detail; }
            go.Enabled = tickAll.Enabled = l.Count > 0; rest.Enabled = n.Count > 0; int files = l.Count(x => x.Files); Tell(Sev.Info, l.Count == 0 ? "" : L.F("{0} can be undone", Util.Plural(l.Count, "change", "changes")) + (files > 0 ? L.F(", {0} of them bring files back", files) : "") + (n.Count > 0 ? L.F("; {0} can't.", n.Count) : "."));
        }

        internal async Task Go()
        {
            var l = Ui.Checked<UndoItem>(grid, 0).Where(x => !x.Done).ToList(); if (l.Count == 0) { Tell(Sev.Info, L.T("Nothing is ticked.")); return; } if (!Ask(this, L.F("Undo {0}?\n\nThe newest one first. Close your games and other programs before.", Util.Plural(l.Count, "change", "changes")))) return;
            busy = true; halt = false; go.Enabled = tickAll.Enabled = false; bar.Style = ProgressBarStyle.Blocks; bar.Maximum = l.Count; bar.Value = 0; bar.Visible = true; int ok = 0, n = 0; bool save = point.Checked;
            await Task.Run(() => { if (save) { Later(() => Tell(Sev.Info, L.T("Making a restore point…"))); string err = UndoAll.Point(); if (err != null) Util.Log("Undo everything, restore point: " + err); } ok = UndoAll.Go(l, x => Later(() => Step(x, ++n, l.Count)), () => halt); }); busy = false; if (IsDisposed) return; if (halt) { closing = true; Close(); return; }
            bar.Visible = false; go.Enabled = tickAll.Enabled = true; int bad = l.Count(x => !x.Done); Tell(bad == 0 ? Sev.Good : Sev.Warn, L.F("Undone: {0}.", Util.Plural(ok, "change", "changes")) + (bad > 0 ? " " + L.F("{0} couldn't be undone: the list says why.", bad) : "") + " " + L.T("Restart the PC, so that all of it counts."));
        }
        void Step(UndoItem x, int n, int all) { bar.Value = Math.Min(bar.Maximum, n); if (busy) Tell(Sev.Info, L.F("{0} of {1}…", n, all)); foreach (DataGridViewRow r in grid.Rows) if (r.Tag == x) { r.Cells[4].Value = x.State; r.Cells[4].Style.ForeColor = x.Done ? Theme.Good : Theme.Warn; if (x.Done) r.Cells[0].Value = false; break; } }
        internal CheckBox PointTick { get { return point; } } internal List<HistoryEntry> Not { get { return not; } }
    }
}
