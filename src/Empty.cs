using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    class EmptyDir { public string Path; public List<string> Inside = new List<string>(); public DateTime Written; }   // Inside: the folders in it, all empty too

    // "Empty folders": finds folders with nothing in them, not even in a folder further down. They're taken away with Windows' own
    // command for empty folders, which refuses as soon as there's a single file inside, and one click makes them again.
    static class EmptyDirs
    {
        static readonly HashSet<string> Leave = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "$RECYCLE.BIN", "System Volume Information", "node_modules", "WindowsApps", "Windows", "Program Files", "Program Files (x86)", "ProgramData", "AppData", "Recovery", "Config.Msi", "PerfLogs" };

        internal static List<EmptyDir> Find(IEnumerable<string> roots, CancellationToken ct, Action<string> progress = null)
        {
            var l = new List<EmptyDir>(); foreach (var r in roots.Select(x => x.TrimEnd('\\')).Distinct(StringComparer.OrdinalIgnoreCase)) { List<string> all; Look(r.Length == 2 ? r + "\\" : r, true, 0, l, out all, ct, progress); } return l.OrderBy(x => x.Path, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        // True when nothing at all is in it. The topmost empty one is listed, the ones inside it go with it.
        static bool Look(string dir, bool root, int deep, List<EmptyDir> l, out List<string> all, CancellationToken ct, Action<string> progress)
        {
            all = new List<string>(); ct.ThrowIfCancellationRequested(); if (progress != null) progress(dir); bool any = false; var subs = new List<Fs.Entry>(); int rc = Fs.Each(dir, e =>
            {
                if (!e.IsDir) { any = true; return; } if (e.IsLink || (e.Attrs & 6) != 0 || e.OnlyOnline || e.Name.StartsWith(".") || Leave.Contains(e.Name)) { any = true; return; } subs.Add(e);
            });
            if (rc != 0) any = true; if (deep > 60) return false; var empty = new List<EmptyDir>(); string at = dir.TrimEnd('\\');
            foreach (var s in subs) { List<string> inside; string p = at + "\\" + s.Name; if (Look(p, false, deep + 1, l, out inside, ct, progress) && !Fs.IsProtected(p)) empty.Add(new EmptyDir { Path = p, Inside = inside, Written = s.Written.ToLocalTime() }); else any = true; }
            if (any || root) { l.AddRange(empty); return false; } foreach (var e in empty) { all.AddRange(e.Inside); all.Add(e.Path); } return true;
        }

        // From the inside out. Each one is only taken when it's still empty. note: the list for putting them back.
        internal static int Remove(List<EmptyDir> l, out string note, List<string> stayed, CancellationToken ct, Action<int> progress = null)
        {
            var gone = new List<string>(); note = Path.Combine(Util.AppDir, "emptied-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".txt"); Directory.CreateDirectory(Util.AppDir); int n = 0, done = 0;
            File.WriteAllLines(note, l.SelectMany(d => new[] { d.Path }.Concat(d.Inside)).OrderBy(x => x.Length), Encoding.UTF8);   // before the first one goes
            foreach (var d in l) { if (ct.IsCancellationRequested) break; bool ok = !Fs.IsProtected(d.Path); foreach (var p in d.Inside.Concat(new[] { d.Path })) { if (!ok) break; try { Directory.Delete(p, false); gone.Add(p); } catch (DirectoryNotFoundException) { } catch (Exception ex) { ok = false; Util.Log("Empty folders: " + p + ": " + ex.Message); } } if (ok) n++; else stayed.Add(d.Path); if (progress != null) progress(++done); }
            if (gone.Count == 0) { File.Delete(note); note = null; } else File.WriteAllLines(note, gone.OrderBy(x => x.Length), Encoding.UTF8); return n;
        }

        // null, or what went wrong.
        internal static string Undo(string note)
        {
            if (!File.Exists(note)) return L.T("The list of the folders is gone."); int bad = 0; foreach (var p in File.ReadAllLines(note, Encoding.UTF8).Where(x => x.Length > 3 && System.IO.Path.IsPathRooted(x))) try { Directory.CreateDirectory(p); } catch (Exception ex) { bad++; Util.Log("Empty folders, undo: " + p + ": " + ex.Message); } File.Delete(note); return bad == 0 ? null : L.F("{0} couldn't be made again.", L.Plural(bad, "folder", "folders"));
        }
    }

    class EmptyDialog : ListDialog
    {
        readonly Button go, back, pick; string note, folder; CancellationTokenSource stop; internal static Func<IWin32Window, string, bool> Ask = PhotosDialog.Ask; internal static Func<List<string>> Roots = () => Dupes.UserFolders();
        public static void Open(IWin32Window owner) { using (var d = new EmptyDialog()) d.ShowDialog(owner); }

        internal EmptyDialog() : base("Empty folders", 860, 600, "Folders in Documents, Downloads, Desktop, Pictures, Music and Videos with nothing in them, not even further down. New ones aren't ticked: you may have made them for something.", "Folders of Windows and of programs are left out. A folder is only removed if it's still empty at that moment. “Put them back” or History makes them again.")
        {
            Ui.CheckCol(grid); Ui.Col(grid, "Folder", 30); Ui.Col(grid, "Where it is", 44); Ui.Col(grid, "Made or changed", 16, "d"); Ui.Col(grid, "Empty folders in it", 14);
            go = Ui.Btn("Remove the ticked ones", async (s, e) => await Go(), true); back = Ui.Btn("Put them back", async (s, e) => await PutBack()); pick = Ui.Btn("Look in another folder…", async (s, e) => { using (var d = new FolderBrowserDialog { Description = L.T("Pick the folder to look for empty folders in"), ShowNewFolderButton = false }) if (d.ShowDialog(this) == DialogResult.OK) { folder = d.SelectedPath; await Look(); } });
            foreach (var b in new[] { go, back, pick }) foot.Controls.Add(b); back.Visible = false; grid.CellDoubleClick += (s, e) => { var d = e.RowIndex >= 0 ? grid.Rows[e.RowIndex].Tag as EmptyDir : null; if (d != null && Directory.Exists(d.Path)) Util.ShowInExplorer(d.Path); }; FormClosing += (s, e) => { if (stop != null) stop.Cancel(); }; Shown += async (s, e) => await Look();
        }

        // folder: the user's own choice, or null for the usual ones.
        internal async Task Look(string said = null, string dir = null)
        {
            if (dir != null) folder = dir; if (folder != null && (folder.TrimEnd('\\') + "\\").StartsWith(Util.W.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) { folder = null; Tell(Sev.Warn, L.T("Not in Windows' own folder: it needs its empty ones.")); return; }
            if (stop != null) stop.Cancel(); stop = new CancellationTokenSource(); var ct = stop.Token; go.Enabled = pick.Enabled = false; bar.Style = ProgressBarStyle.Marquee; bar.Visible = true; Tell(Sev.Info, L.T("Looking…")); var roots = folder != null ? new List<string> { folder } : Roots(); List<EmptyDir> l = null; try { l = await Task.Run(() => EmptyDirs.Find(roots, ct)); } catch (OperationCanceledException) { } if (closing || IsDisposed || l == null) return;
            bar.Visible = false; pick.Enabled = true; grid.Rows.Clear(); var week = DateTime.Now.AddDays(-7); foreach (var d in l) { int i = grid.Rows.Add(d.Written < week, System.IO.Path.GetFileName(d.Path), System.IO.Path.GetDirectoryName(d.Path), d.Written, d.Inside.Count == 0 ? "" : d.Inside.Count.ToString()); grid.Rows[i].Tag = d; }
            go.Enabled = l.Count > 0; if (l.Count == 0) Ui.Empty(grid, "No empty folders."); else Ui.Empty(grid, null); Tell(said != null || l.Count == 0 ? Sev.Good : Sev.Info, said ?? (l.Count == 0 ? L.T("No empty folders.") : L.F("{0} found.", L.Plural(l.Count, "empty folder", "empty folders"))));
        }

        internal async Task Go()
        {
            var l = Ui.Checked<EmptyDir>(grid, 0); if (l.Count == 0) { Tell(Sev.Info, L.T("Nothing is ticked.")); return; } if (!Ask(this, L.F("Remove {0}?\n\nThere's nothing in them. You can put them back in History.", L.Plural(l.Count, "empty folder", "empty folders")))) return;
            go.Enabled = false; string n = null; var stayed = new List<string>(); int ok = 0; string err = null; var ct = stop.Token; await Task.Run(() => { try { ok = EmptyDirs.Remove(l, out n, stayed, ct); } catch (Exception ex) { err = ex.Message; } });
            if (n != null) { note = n; History.Add("Disk space", L.F("Removed {0}", L.Plural(ok, "empty folder", "empty folders")), string.Join("\n", l.Select(d => d.Path).Take(200)), "emptied", n); } if (closing || IsDisposed) return; back.Visible = note != null; await Look(err ?? L.F("{0} removed.", L.Plural(ok, "empty folder", "empty folders")) + (stayed.Count > 0 ? " " + L.F("{0} stayed: something is in it now, or it's in use.", stayed.Count) : ""));
        }

        internal async Task PutBack()
        {
            if (note == null) return; back.Visible = false; var e = History.Load().FirstOrDefault(h => h.UndoKind == "emptied" && h.UndoData == note); string err = await Task.Run(() => e != null ? History.Undo(e) : EmptyDirs.Undo(note)); note = null; if (closing || IsDisposed) return; await Look(err ?? L.T("They're back."));
        }
    }
}
