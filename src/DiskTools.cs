using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // Disk space → Duplicates & old downloads, and Unlock & delete.
    partial class DiskPage
    {
        ComboBox dupWhere;
        DataGridView gDup, gLock;
        Label lockLabel;
        CancellationTokenSource dupCts;
        string dupFolder, lockTarget;
        List<List<DupFile>> dupSets = new List<List<DupFile>>();
        List<DupFile> dupOld = new List<DupFile>();
        List<Locker> lockers = new List<Locker>();

        // Windows and program folders aren't deleted from here.
        bool Refused(string p)
        {
            if (!Fs.IsProtected(p) && !p.StartsWith(Util.PF, StringComparison.OrdinalIgnoreCase) && !p.StartsWith(Util.PF86, StringComparison.OrdinalIgnoreCase)) return false;
            Tell(L.F("Cantos PC Tuner won't delete this location here:\n{0}\n\nIt's a Windows or program folder. To remove a program, use Programs → Uninstall.", p));
            return true;
        }

        // ---------- Duplicates & old downloads ----------

        Panel BuildDupes()
        {
            var p = new Panel { BackColor = Theme.Bg };
            var bar = Ui.Toolbar();
            dupWhere = Ui.Combo(330);
            dupWhere.Margin = new Padding(0, Ui.S(5), Ui.S(10), 0);
            dupWhere.Items.Add(L.T("Your folders: Downloads, Desktop, Documents, Pictures, Videos, Music"));
            dupWhere.Items.Add(L.T("Downloads only"));
            dupWhere.Items.Add(L.T("A folder you pick…"));
            dupWhere.SelectedIndex = 0;
            dupWhere.SelectionChangeCommitted += (s, e) => { if (dupWhere.SelectedIndex == 2) PickDupFolder(); };
            bar.Controls.Add(dupWhere);
            Guard(dupWhere);
            Act(bar, "Find", FindDupes, true, "Looking for duplicates and old downloads…");
            bar.Controls.Add(Ui.Btn("Stop", (s, e) => { if (dupCts != null) dupCts.Cancel(); }));
            Act(bar, "Delete ticked (to Recycle Bin)", DeleteDupes, false, "Deleting…");
            bar.Controls.Add(Ui.Btn("Show in Explorer", (s, e) => { var d = Ui.Selected<DupFile>(gDup).FirstOrDefault(); if (d != null) Util.ShowInExplorer(d.Path); }));

            gDup = Ui.Grid();
            Ui.CheckCol(gDup);
            Ui.Col(gDup, "What it is", 17);
            Ui.Col(gDup, "File", 48);
            var sz = Ui.Col(gDup, "Size", 9); sz.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            Ui.Col(gDup, "Changed", 10, "yyyy-MM-dd");
            Ui.Col(gDup, "Same as (the copy that stays)", 40);
            Lookup.Attach(gDup, -1, 2, null);
            gDup.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) { var d = gDup.Rows[e.RowIndex].Tag as DupFile; if (d != null) Util.ShowInExplorer(d.Path); } };
            var hint = Ui.Hint("One copy of every file always stays. Only files of 1 MB or more in your own folders are compared, never Windows or programs. Deleted files go to the Recycle Bin.");
            Ui.Layout(p, gDup, bar, hint);
            return p;
        }

        bool PickDupFolder()
        {
            using (var d = new FolderBrowserDialog { Description = L.T("Pick the folder to look for duplicates in"), ShowNewFolderButton = false })
            {
                if (dupFolder != null) d.SelectedPath = dupFolder;
                if (d.ShowDialog(this) != DialogResult.OK) { if (dupFolder == null) dupWhere.SelectedIndex = 0; return false; }
                if (Fs.IsProtected(d.SelectedPath) || Fs.TooBroad(d.SelectedPath))
                {
                    Tell(L.F("Pick a folder of your own files, not a whole drive or a Windows folder:\n{0}", d.SelectedPath));
                    if (dupFolder == null) dupWhere.SelectedIndex = 0;
                    return false;
                }
                dupFolder = d.SelectedPath;
                dupWhere.Items[2] = L.F("Folder: {0}", dupFolder);
                return true;
            }
        }

        async Task FindDupes()
        {
            string dl = Dupes.Downloads;
            List<string> roots;
            if (dupWhere.SelectedIndex == 2) { if (dupFolder == null && !PickDupFolder()) return; roots = new List<string> { dupFolder }; }
            else if (dupWhere.SelectedIndex == 1) roots = dl != null ? new List<string> { dl } : new List<string>();
            else roots = Dupes.UserFolders();
            if (roots.Count == 0) { SetStatus("There's no folder to look in."); return; }
            bool withOld = dupWhere.SelectedIndex != 2;
            dupCts = new CancellationTokenSource();
            var ct = dupCts.Token;
            List<List<DupFile>> sets = null;
            List<DupFile> old = null;
            try
            {
                await Task.Run(() =>
                {
                    old = withOld ? Dupes.OldDownloads(dl, 30, ct) : new List<DupFile>();
                    sets = Dupes.Find(roots, 1024 * 1024, ct, s => SetStatus(s));
                });
            }
            catch (OperationCanceledException) { SetStatus("Stopped. Press Find to look again."); return; }
            FillDupes(sets, old);
            Ui.Empty(gDup, "No duplicates or old downloads found.");
            int n = sets.Sum(s => s.Count - 1);
            long bytes = sets.Sum(s => s.Skip(1).Sum(d => d.Size));
            var oldOnly = dupOld.Where(d => d.Group == 0).ToList();
            SetStatus(n == 0 && oldOnly.Count == 0 ? L.T("No duplicates or old downloads found.")
                : L.F("{0} ({1}) and {2} in Downloads ({3}). The ticked ones can go; one copy of every file stays.",
                      Util.Plural(n, "duplicate copy", "duplicate copies"), Util.Size(bytes), Util.Plural(oldOnly.Count, "old installer or archive", "old installers and archives"), Util.Size(oldOnly.Sum(d => d.Size))));
        }

        void FillDupes(List<List<DupFile>> sets, List<DupFile> old)
        {
            var inSets = new HashSet<string>(sets.SelectMany(s => s).Select(d => d.Path), StringComparer.OrdinalIgnoreCase);
            dupSets = sets;
            dupOld = old.Where(d => !inSets.Contains(d.Path)).ToList();
            gDup.Rows.Clear();
            foreach (var s in sets)
                foreach (var d in s)
                {
                    int i = gDup.Rows.Add(!d.Keep, L.T(d.Keep ? "Copy that stays" : "Duplicate"), d.Path, new Sz(d.Size), d.Written == DateTime.MinValue ? null : (object)d.Written, d.Keep ? "" : d.KeepPath);
                    var r = gDup.Rows[i];
                    r.Tag = d;
                    r.DefaultCellStyle.BackColor = d.Group % 2 == 0 ? Theme.PanelAlt : Theme.Panel;   // each set in one shade
                    if (d.Keep) { r.Cells[0].ReadOnly = true; r.DefaultCellStyle.ForeColor = Theme.Muted; }
                }
            foreach (var d in dupOld)
            {
                int days = (int)(DateTime.Now - d.Written).TotalDays;
                int i = gDup.Rows.Add(true, L.F("Old download ({0} days)", days), d.Path, new Sz(d.Size), d.Written, "");
                gDup.Rows[i].Tag = d;
            }
            if (gDup.Rows.Count > 0) gDup.ClearSelection();
        }

        async Task DeleteDupes()
        {
            gDup.EndEdit();
            var sel = Ui.Checked<DupFile>(gDup, 0).Where(d => !d.Keep).ToList();
            if (sel.Count == 0) { SetStatus("Nothing is ticked."); return; }
            if (!Ask(L.F("Move {0} ({1}) to the Recycle Bin?\n\nA duplicate is only deleted while the copy that stays is still there.", Util.Plural(sel.Count, "file", "files"), Util.Size(sel.Sum(d => d.Size))))) return;
            int ok = 0; long freed = 0;
            var failed = new List<string>();
            await Task.Run(() =>
            {
                foreach (var d in sel)
                {
                    if (d.KeepPath != null && !File.Exists(d.KeepPath)) { failed.Add(d.Path + " (" + L.T("the copy that stays is gone, so this one was kept") + ")"); continue; }
                    if (Fs.ToRecycleBin(d.Path)) { ok++; freed += d.Size; } else failed.Add(d.Path);
                }
            });
            if (ok > 0)
                History.Add("Disk space", L.F("Moved {0} to the Recycle Bin ({1})", Util.Plural(ok, "duplicate or old file", "duplicate or old files"), Util.Size(freed)),
                    string.Join("\n", sel.Where(d => !File.Exists(d.Path)).Take(25).Select(d => d.Path)) + (ok > 25 ? "\n…" : ""), "recycle", "", L.T("Restore them from the Recycle Bin."));
            FillDupes(dupSets.Select(s => s.Where(d => File.Exists(d.Path)).ToList()).Where(s => s.Count > 1 && s.Any(d => d.Keep)).ToList(), dupOld.Where(d => File.Exists(d.Path)).ToList());
            if (failed.Count > 0) Tell(L.F("{0} couldn't be moved. Files that are in use can be removed on the Unlock & delete tab.\n\n{1}", Util.Plural(failed.Count, "file", "files"), string.Join("\n", failed.Take(15))));
            SetStatus(L.F("Moved {0} to the Recycle Bin. Empty the Recycle Bin (Cleaner) to free {1}.", Util.Plural(ok, "file", "files"), Util.Size(freed)));
        }

        // ---------- Unlock & delete ----------

        Panel BuildUnlock()
        {
            var p = new Panel { BackColor = Theme.Bg, AllowDrop = true };
            var bar = Ui.Toolbar();
            bar.Controls.Add(Ui.Btn("Pick a file…", async (s, e) => await PickLock(false)));
            bar.Controls.Add(Ui.Btn("Pick a folder…", async (s, e) => await PickLock(true)));
            Act(bar, "Close them and delete", UnlockDelete, true, "Closing programs and deleting…");
            Act(bar, "Delete at next restart", DeleteAtRestart, false, "Setting it up…");
            Act(bar, "Check again", CheckLock, false, "Checking which programs use it…");
            lockLabel = Ui.Lbl("Pick a file or folder that Windows says is in use, or drag it here.", Theme.Bold, Theme.Text);
            lockLabel.Dock = DockStyle.Top; lockLabel.AutoSize = false; lockLabel.Height = Ui.S(30); lockLabel.AutoEllipsis = true;
            gLock = Ui.Grid();
            gLock.MultiSelect = false;
            gLock.AllowDrop = true;
            Ui.Col(gLock, "Program using it", 24);
            Ui.Col(gLock, "Process id", 9);
            Ui.Col(gLock, "Can it be closed?", 34);
            Ui.Col(gLock, "Program file", 40);
            Lookup.Attach(gLock, 0, 3, null);
            var hint = Ui.Hint("For \"The action can't be completed because the file is open in another program\". Closing a program loses anything unsaved in it. Deleted items go to the Recycle Bin.");
            foreach (Control c in new Control[] { p, gLock })
            {
                c.DragEnter += (s, e) => { e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) && !Busy ? DragDropEffects.Link : DragDropEffects.None; };
                c.DragDrop += async (s, e) =>
                {
                    var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (files != null && files.Length > 0) await SetLock(files[0]);
                };
            }
            Ui.Layout(p, gLock, bar, lockLabel, hint);
            return p;
        }

        async Task PickLock(bool folder)
        {
            if (Busy) return;
            string path = null;
            if (folder)
                using (var d = new FolderBrowserDialog { Description = L.T("Pick the folder that won't delete"), ShowNewFolderButton = false })
                { if (d.ShowDialog(this) == DialogResult.OK) path = d.SelectedPath; }
            else
                using (var d = new OpenFileDialog { Title = L.T("Pick the file that won't delete"), CheckFileExists = true, DereferenceLinks = false })
                { if (d.ShowDialog(this) == DialogResult.OK) path = d.FileName; }
            if (path != null) await SetLock(path);
        }

        async Task SetLock(string path)
        {
            lockTarget = path;
            lockLabel.Text = path;
            await Run("Checking which programs use it…", CheckLock);
        }

        async Task CheckLock()
        {
            if (lockTarget == null) { SetStatus("Pick a file or folder first."); return; }
            if (!File.Exists(lockTarget) && !Directory.Exists(lockTarget)) { lockers.Clear(); FillLock(); SetStatus("It isn't there any more."); return; }
            var target = lockTarget;
            lockers = await Task.Run(() => Unlocker.Find(Unlocker.FilesOf(target)));
            FillLock();
            SetStatus(lockers.Count == 0 ? L.T("No program is using it right now, so it should delete normally. Close them and delete moves it to the Recycle Bin.")
                : L.F("{0} using it. Close them and delete closes the ones it can, then moves it to the Recycle Bin.", Util.Plural(lockers.Count, "program is", "programs are")));
        }

        void FillLock()
        {
            gLock.Rows.Clear();
            foreach (var l in lockers)
            {
                int i = gLock.Rows.Add(l.Name, l.Pid, l.CanClose ? L.T("Yes. Anything unsaved in it is lost.") : L.T(l.Why), l.Path ?? "");
                gLock.Rows[i].Tag = l;
                gLock.Rows[i].Cells[2].Style.ForeColor = l.CanClose ? Theme.Text : Theme.Warn;
            }
            if (gLock.Rows.Count > 0) gLock.ClearSelection();
        }

        async Task UnlockDelete()
        {
            if (lockTarget == null) { SetStatus("Pick a file or folder first."); return; }
            if (Refused(lockTarget)) return;
            await CheckLock();
            if (lockTarget == null || (!File.Exists(lockTarget) && !Directory.Exists(lockTarget))) return;
            var close = lockers.Where(l => l.CanClose).ToList();
            var stuck = lockers.Where(l => !l.CanClose).ToList();
            string q = L.F("Delete this?\n{0}", lockTarget);
            if (close.Count > 0) q += "\n\n" + L.T("These programs are closed first. Anything unsaved in them is lost:") + "\n" + string.Join("\n", close.Select(l => "• " + l.Name));
            if (stuck.Count > 0) q += "\n\n" + L.T("These can't be closed from here:") + "\n" + string.Join("\n", stuck.Select(l => "• " + l.Name + ": " + L.T(l.Why)));
            q += "\n\n" + L.T("It goes to the Recycle Bin.");
            if (!Ask(q)) return;
            var errs = new List<string>();
            if (close.Count > 0)
            {
                SetStatus(L.F("Closing {0}…", string.Join(", ", close.Select(l => l.Name))));
                await Task.Run(() => { foreach (var l in close) { string e = Unlocker.Close(l); if (e != null) errs.Add(l.Name + ": " + e); } });
                Util.Log("Unlock & delete: closed " + string.Join(", ", close.Select(l => l.Name + " (" + l.Pid + ")")) + " for " + lockTarget);
            }
            var target = lockTarget;
            bool ok = await Task.Run(() => Fs.ToRecycleBin(target));
            if (ok)
            {
                History.Add("Disk space", L.F("Unlocked and moved to the Recycle Bin: {0}", Path.GetFileName(target.TrimEnd('\\'))),
                    target + (close.Count > 0 ? "\n" + L.F("Closed: {0}", string.Join(", ", close.Select(l => l.Name))) : ""), "recycle", "", L.T("Restore it from the Recycle Bin."));
                lockers.Clear(); FillLock();
                lockTarget = null;
                lockLabel.Text = L.T("Pick a file or folder that Windows says is in use, or drag it here.");
                SetStatus(L.F("Moved to the Recycle Bin: {0}", target));
                return;
            }
            await CheckLock();
            Tell(L.T("It's still in use, so it couldn't be deleted.") + (errs.Count > 0 ? "\n\n" + string.Join("\n", errs) : "") +
                 "\n\n" + L.T("Delete at next restart removes it while Windows starts, before any program can use it."));
        }

        async Task DeleteAtRestart()
        {
            if (lockTarget == null) { SetStatus("Pick a file or folder first."); return; }
            if (Refused(lockTarget)) return;
            if (!Util.IsAdmin) { Tell("Deleting at the next restart needs administrator. Press Restart as administrator (bottom left) first."); return; }
            if (!Ask(L.F("Delete this the next time Windows starts?\n{0}\n\nIt's deleted for good then, not moved to the Recycle Bin.", lockTarget))) return;
            var target = lockTarget;
            int n = await Task.Run(() => Fs.DeleteAtRestart(target));
            if (n == 0) { Tell("Windows didn't accept it. It may already be gone, or it's in a protected place."); return; }
            History.Add("Disk space", L.F("Set to delete at the next restart: {0}", Path.GetFileName(target.TrimEnd('\\'))), target, "", "", L.T("It's deleted for good while Windows starts."));
            SetStatus(L.F("{0} will be deleted the next time Windows starts.", Util.Plural(n, "item", "items")));
        }
    }
}
