using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // Repair → Older versions of a file: from the backup, next to the file as it is now. Nothing is ever overwritten.
    static class Versions
    {
        internal class One { public string From, To, Name; public long Size; public DateTime Written; public DateTime? Until; public string Now = ""; }   // Until: replaced in the backup that day; null: the last copy

        // Every earlier copy, and the last copy of each file that has changed or gone since.
        internal static List<One> Read(BackupPlace place, List<BackupFolder> usual, CancellationToken stop)
        {
            var l = new List<One>(); bool fat = string.Equals(MyBackup.Format(Path.GetPathRoot(place.Dir)), "FAT32", StringComparison.OrdinalIgnoreCase); var homes = MyBackup.Back(place, usual).ToDictionary(p => p.Name, p => p.To, StringComparer.OrdinalIgnoreCase);
            Action<string, string, DateTime?> walk = (from, home, until) =>
            {
                var todo = new Stack<string>(); todo.Push("");
                while (todo.Count > 0)
                {
                    stop.ThrowIfCancellationRequested(); string rel = todo.Pop(); var here = new Dictionary<string, Fs.Entry>(StringComparer.OrdinalIgnoreCase); if (home != null) Fs.Each(home.TrimEnd('\\') + rel, e => { if (!e.IsDir) here[e.Name] = e; });
                    Fs.Each(from + rel, e =>
                    {
                        if (e.IsLink) return; if (e.IsDir) { todo.Push(rel + "\\" + e.Name); return; } if (CopyRun.Skip(e.Name)) return; Fs.Entry now; bool is_ = here.TryGetValue(e.Name, out now); if (is_ && CopyRun.Alike(now.Size, now.Written, e.Size, e.Written, fat)) return;
                        l.Add(new One { From = from + rel + "\\" + e.Name, To = home == null ? null : home.TrimEnd('\\') + rel, Name = e.Name, Size = e.Size, Written = e.Written.ToLocalTime(), Until = until, Now = is_ ? now.Written.ToLocalTime().ToString("g", L.Culture) : L.T("not there any more") });
                    });
                }
            };
            foreach (var f in place.Folders) { string home; homes.TryGetValue(f.Key, out home); if (Directory.Exists(Path.Combine(place.Dir, f.Key))) walk(Path.Combine(place.Dir, f.Key), home, null); }
            string old = Path.Combine(place.Dir, MyBackup.Older); DateTime d;
            if (Directory.Exists(old)) foreach (var day in Directory.GetDirectories(old)) if (DateTime.TryParseExact(Path.GetFileName(day), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) foreach (var f in Directory.GetDirectories(day)) { string home; homes.TryGetValue(Path.GetFileName(f), out home); walk(f, home, d); }
            return l.OrderByDescending(x => x.Written).ToList();
        }

        // "Budget (2026-12-01 14.30).xlsx", in the folder of the file itself, or on the desktop when that's gone. Returns where, or throws.
        internal static string Save(One v, string desktop)
        {
            string dir = v.To != null && Directory.Exists(Path.GetPathRoot(v.To)) ? v.To : desktop; Directory.CreateDirectory(Fs.Long(dir)); string ext = Path.GetExtension(v.Name), name = v.Name.Substring(0, v.Name.Length - ext.Length) + " (" + v.Written.ToString("yyyy-MM-dd HH.mm", CultureInfo.InvariantCulture) + ")"; string to = Free(dir, name, ext);
            File.Copy(Fs.Long(v.From), Fs.Long(to), false); return to;
        }
        internal static string Free(string dir, string name, string ext) { string to = Path.Combine(dir, name + ext); for (int i = 2; Fs.FileThere(to) || Directory.Exists(to); i++) to = Path.Combine(dir, name + " (" + i + ")" + ext); return to; }
    }

    class VersionsDialog : ListDialog
    {
        readonly TextBox find; readonly Button save, show; readonly CancellationTokenSource stop = new CancellationTokenSource(); List<Versions.One> all; string saved; internal static Func<BackupPlace> Where = () => { string t = MyBackup.FindTarget(); return t == null ? null : MyBackup.ReadNote(MyBackup.DirOn(t)); };

        public static void Open(IWin32Window owner) { using (var d = new VersionsDialog()) d.ShowDialog(owner); }
        internal VersionsDialog() : this(new CueBox(L.T("Part of the name")) { Width = Ui.S(300), Font = Theme.Sub, BackColor = Theme.Panel2, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, Ui.S(4), 0, 0) }) { }
        VersionsDialog(TextBox find) : base("Older versions of a file", 940, 580,
            "Saved over something, or deleted the wrong thing? These are the copies in your backup that differ from what's on this PC now. The newest are on top.",
            "The chosen version is saved next to the file, with its date in the name. Nothing is overwritten. \"Back up my files\" makes these copies: the more often it runs, the more versions there are.", Strip(find))
        {
            this.find = find; find.AccessibleName = L.T("Part of the name"); Ui.Col(grid, "File", 26); Ui.Col(grid, "Folder", 34); Ui.Col(grid, "This version is from", 18); Ui.Col(grid, "On this PC", 18); var z = Ui.Col(grid, "Size", 11); z.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            save = Ui.Btn("Save this version", async (s, e) => await Go(), true); show = Ui.Btn("Show in Explorer", (s, e) => { var v = Picked<Versions.One>(); if (saved != null) Util.ShowInExplorer(saved); else if (v != null) Util.ShowInExplorer(v.From); }); foot.Controls.Add(save); foot.Controls.Add(show);
            find.TextChanged += (s, e) => Fill(); grid.SelectionChanged += (s, e) => { saved = null; }; grid.CellDoubleClick += async (s, e) => { if (e.RowIndex >= 0) await Go(); }; FormClosing += (s, e) => stop.Cancel(); Shown += async (s, e) => await Read(); save.Enabled = show.Enabled = false;
        }

        internal async Task Read()
        {
            Tell(Sev.Info, L.T("Reading the backup…")); BackupPlace place = null; string err = null;
            await Task.Run(() => { try { place = Where(); if (place != null) all = Versions.Read(place, MyBackup.Usual(), stop.Token); } catch (OperationCanceledException) { } catch (Exception ex) { err = ex.Message; Util.Log("Older versions: " + ex); } }); if (closing || IsDisposed) return;
            if (err != null) { Tell(Sev.Bad, err); return; } if (place == null) { Tell(Sev.Warn, L.T(Settings.Get("backupTo") == null ? "There's no backup yet. Repair → Back up my files makes one." : "The drive with your backup isn't connected. Connect it and open this again.")); return; } Fill();
        }

        void Fill()
        {
            if (all == null) return; string q = find.Text.Trim(); var l = all.Where(v => q.Length == 0 || v.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList(); grid.Rows.Clear();
            foreach (var v in l.Take(1000)) { int i = grid.Rows.Add(v.Name, v.To ?? Path.GetDirectoryName(v.From), v.Written.ToString("g", L.Culture), v.Now, new Sz(v.Size)); grid.Rows[i].Tag = v; if (v.Until != null) grid.Rows[i].Cells[2].ToolTipText = L.F("Replaced in the backup on {0}", v.Until.Value.ToString("d", L.Culture)); }
            if (l.Count == 0) Ui.Empty(grid, q.Length > 0 ? "No file with that name." : "Everything in the backup is the same as on this PC."); save.Enabled = show.Enabled = l.Count > 0;
            Tell(Sev.Info, L.F("{0} in the backup.", L.Plural(l.Count, "version", "versions")) + (l.Count > 1000 ? " " + L.T("The newest 1,000 are shown: type part of the name.") : ""));
        }

        internal async Task Go()
        {
            var v = Picked<Versions.One>(); if (v == null || !save.Enabled) return; save.Enabled = false; Tell(Sev.Info, L.T("Copying…")); string to = null, err = null; await Task.Run(() => { try { to = Versions.Save(v, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)); } catch (Exception ex) { err = ex.Message; } });
            if (to != null) History.Add("Backup", L.F("Got an older version of {0} from the backup", v.Name), to, "", "", "Delete the files you don't want back."); if (closing || IsDisposed) return; save.Enabled = true; saved = to; Tell(err != null ? Sev.Bad : Sev.Good, err ?? L.F("Saved as {0}", to));
        }
    }

    // Repair → Sort my Downloads: loose files into folders by type, after a look at the list, and back again if it's not liked.
    static class Sorting
    {
        internal class Move { public string From, To, Kind; public long Size; public DateTime Written; }
        static readonly string[][] Kinds =
        {
            new[] { "Pictures", ".jpg", ".jpeg", ".jfif", ".png", ".gif", ".bmp", ".webp", ".heic", ".heif", ".avif", ".svg", ".tif", ".tiff", ".ico", ".psd", ".raw", ".cr2", ".cr3", ".nef", ".arw", ".dng" },
            new[] { "Videos", ".mp4", ".mkv", ".mov", ".avi", ".webm", ".wmv", ".m4v", ".mpg", ".mpeg", ".ts", ".flv", ".srt" }, new[] { "Music and sound", ".mp3", ".flac", ".wav", ".m4a", ".ogg", ".opus", ".aac", ".wma", ".mid", ".aiff" },
            new[] { "Documents", ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".xlsm", ".ppt", ".pptx", ".txt", ".rtf", ".odt", ".ods", ".odp", ".csv", ".md", ".epub", ".mobi", ".pages", ".numbers", ".key", ".ics", ".vcf", ".eml", ".msg" },
            new[] { "Programs", ".exe", ".msi", ".msix", ".msixbundle", ".appx", ".appxbundle", ".apk", ".bat", ".ps1", ".jar" }, new[] { "Archives", ".zip", ".7z", ".rar", ".tar", ".gz", ".tgz", ".xz", ".iso", ".img", ".cab" },
            new[] { "3D and design", ".stl", ".3mf", ".obj", ".step", ".stp", ".gcode", ".dxf", ".dwg", ".blend", ".f3d" }, new[] { "Fonts", ".ttf", ".otf", ".woff", ".woff2" },
        };
        internal static Func<string> Folder = () => Dupes.Downloads;
        internal static string KindOf(string name) { string e = Path.GetExtension(name).ToLowerInvariant(); var k = e.Length == 0 ? null : Kinds.FirstOrDefault(x => x.Skip(1).Contains(e)); return k == null ? null : k[0]; }

        // Only files right in the folder. One that's still coming in, or came just now, stays where the browser expects it, and what isn't a known type stays too.
        internal static List<Move> Plan(string dir, int days, DateTime now, out int left)
        {
            var l = new List<Move>(); int stay = 0; var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase); Fs.Each(dir, e => names.Add(e.Name));
            Fs.Each(dir, e =>
            {
                if (e.IsDir || (e.Attrs & 6) != 0) return; string kind = KindOf(e.Name); var w = e.Written.ToLocalTime(); bool coming = new[] { ".crdownload", ".part", ".partial", ".opdownload", ".aria2" }.Any(x => names.Contains(e.Name + x));
                DateTime came = w; try { var c = File.GetCreationTime(Fs.Long(dir + "\\" + e.Name)); if (c > came) came = c; } catch (Exception) { }
                if (kind == null || e.IsLink || e.OnlyOnline || coming || came > now.AddMinutes(-10) || days > 0 && came > now.AddDays(-days)) { stay++; return; } l.Add(new Move { From = Path.Combine(dir, e.Name), To = Path.Combine(dir, L.T(kind)), Kind = kind, Size = e.Size, Written = came });
            });
            left = stay; return l.OrderBy(m => m.Kind).ThenBy(m => m.From, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        internal static int Do(List<Move> l, out string note, List<string> bad)
        {
            var done = new List<string>(); var made = new List<string>(); note = Path.Combine(Util.AppDir, "sorted-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".txt"); Directory.CreateDirectory(Util.AppDir);
            foreach (var m in l)
            {
                try
                {
                    if (!Directory.Exists(m.To)) { Directory.CreateDirectory(m.To); made.Add("+" + m.To); } string ext = Path.GetExtension(m.From), to = Versions.Free(m.To, Path.GetFileNameWithoutExtension(m.From), ext), err = Fs.Move(m.From, to, false); if (err != null) { bad.Add(Path.GetFileName(m.From) + ": " + err); continue; }
                    done.Add(m.From + "|" + to); if (done.Count % 25 == 0) File.WriteAllLines(note, made.Concat(done), Encoding.UTF8);
                }
                catch (Exception ex) { bad.Add(Path.GetFileName(m.From) + ": " + ex.Message); }
            }
            if (done.Count > 0) File.WriteAllLines(note, made.Concat(done), Encoding.UTF8); return done.Count;
        }

        // Back to where they were. A file that was moved or renamed since, or whose old place is taken, stays. null when all of them are back.
        internal static string Undo(string note)
        {
            if (!File.Exists(note)) return L.T("The list of what was moved is gone."); int stay = 0; var lines = File.ReadAllLines(note, Encoding.UTF8);
            foreach (var line in lines.Where(x => !x.StartsWith("+"))) { int i = line.IndexOf('|'); if (i < 0) continue; string from = line.Substring(0, i), to = line.Substring(i + 1); if (!Fs.FileThere(to) || Fs.FileThere(from) || Fs.Move(to, from, false) != null) stay++; }
            foreach (var d in lines.Where(x => x.StartsWith("+"))) try { if (Directory.Exists(d.Substring(1)) && !Directory.EnumerateFileSystemEntries(d.Substring(1)).Any()) Directory.Delete(d.Substring(1)); } catch (Exception) { }
            File.Delete(note); if (stay > 0) Util.Log("Sort my Downloads, undo: " + stay + " stayed"); return null;
        }
    }

    class SortDialog : ListDialog
    {
        readonly ComboBox age; readonly Button go, back, open; string note; internal static Func<IWin32Window, string, bool> Ask = PhotosDialog.Ask;
        public static void Open(IWin32Window owner) { using (var d = new SortDialog()) d.ShowDialog(owner); }
        internal SortDialog() : this(Ui.Combo(260)) { }
        SortDialog(ComboBox age) : base("Sort my Downloads", 860, 580,
            "Puts the loose files in your Downloads folder into folders by type: Pictures, Documents, Programs and so on. This is what would move; untick what should stay.",
            "Folders you already have, unknown types and downloads that are still running stay as they are. Nothing is deleted or overwritten, and \"Put them back\" or History undoes it.", Strip(Word("Which ones"), age))
        {
            this.age = age; age.AccessibleName = L.T("Which ones"); age.Items.AddRange(new object[] { L.T("All of them"), L.T("Older than a week"), L.T("Older than a month") }); age.SelectedIndex = 0; age.SelectedIndexChanged += async (s, e) => await Look();
            Ui.CheckCol(grid); Ui.Col(grid, "File", 46); Ui.Col(grid, "Goes to", 22); Ui.Col(grid, "Came in", 18); var z = Ui.Col(grid, "Size", 12); z.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            go = Ui.Btn("Sort them", async (s, e) => await Go(), true); back = Ui.Btn("Put them back", async (s, e) => await PutBack()); open = Ui.Btn("Open Downloads", (s, e) => { if (Sorting.Folder() != null) Util.Open(Sorting.Folder()); }); foreach (var b in new[] { go, back, open }) foot.Controls.Add(b); go.Enabled = false; back.Visible = false; Shown += async (s, e) => await Look();
        }

        internal async Task Look(string said = null)
        {
            string dir = Sorting.Folder(); if (dir == null) { Tell(Sev.Warn, L.T("There's no Downloads folder.")); return; } int days = new[] { 0, 7, 30 }[age.SelectedIndex], left = 0; var l = await Task.Run(() => Sorting.Plan(dir, days, DateTime.Now, out left)); if (closing || IsDisposed) return; grid.Rows.Clear();
            foreach (var m in l) { int i = grid.Rows.Add(true, Path.GetFileName(m.From), Path.GetFileName(m.To), m.Written.ToString("g", L.Culture), new Sz(m.Size)); grid.Rows[i].Tag = m; } go.Enabled = l.Count > 0; if (l.Count == 0) Ui.Empty(grid, "Nothing to sort.");
            Tell(said != null || l.Count == 0 ? Sev.Good : Sev.Info, said ?? (l.Count == 0 ? L.T("Nothing to sort.") : L.F("{0} in {1}.", L.Plural(l.Count, "file", "files"), L.Plural(l.Select(m => m.Kind).Distinct().Count(), "folder", "folders"))) + (left > 0 ? " " + L.F("Not moved: {0}.", L.Plural(left, "file", "files")) : ""));
        }

        internal async Task Go()
        {
            var l = Ui.Checked<Sorting.Move>(grid, 0); if (l.Count == 0) { Tell(Sev.Info, L.T("Nothing is ticked.")); return; } go.Enabled = false; string n = null; var bad = new List<string>(); int ok = 0; string err = null; await Task.Run(() => { try { ok = Sorting.Do(l, out n, bad); } catch (Exception ex) { err = ex.Message; } });
            if (ok > 0) { note = n; History.Add("Disk space", L.F("Sorted {0} in Downloads", L.Plural(ok, "file", "files")), string.Join("\n", l.GroupBy(m => m.To).Select(g => g.Key + ": " + g.Count())), "sorted", n); } foreach (var b in bad) Util.Log("Sort my Downloads: " + b);
            if (closing || IsDisposed) return; back.Visible = ok > 0; await Look(err ?? L.F("{0} sorted.", L.Plural(ok, "file", "files")) + (bad.Count > 0 ? " " + L.F("{0} in use, so they stayed.", L.Plural(bad.Count, "file", "files")) : ""));
        }

        internal async Task PutBack()
        {
            if (note == null) return; back.Visible = false; var e = History.Load().FirstOrDefault(h => h.UndoKind == "sorted" && h.UndoData == note); string err = await Task.Run(() => e != null ? History.Undo(e) : Sorting.Undo(note)); note = null; if (closing || IsDisposed) return; await Look(err ?? L.T("They're back where they were."));
        }
    }
}
