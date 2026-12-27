using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // "Rename many files": every new name is shown before anything happens, and one click puts the old ones back.
    static class Renamer
    {
        internal class One { public string From, New, Problem; public DateTime Date; public long Size; }

        // When a photo was taken, from the photo itself; else the date the file was saved.
        internal static DateTime When(string path)
        {
            if (Regex.IsMatch(path, @"\.(?:jpe?g|tiff?|heic)$", RegexOptions.IgnoreCase)) try { using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { var d = System.Windows.Media.Imaging.BitmapFrame.Create(f, System.Windows.Media.Imaging.BitmapCreateOptions.DelayCreation, System.Windows.Media.Imaging.BitmapCacheOption.None).Metadata as System.Windows.Media.Imaging.BitmapMetadata; DateTime t; if (d != null && d.DateTaken != null && DateTime.TryParse(d.DateTaken, out t) && t.Year > 1980) return t; } } catch (Exception) { } return File.GetLastWriteTime(path);
        }

        // pattern: {name} the old name, {n} a number, {date}, {time}. Everything is worked out, nothing done.
        public static void Plan(List<One> l, string pattern, string find, string put, int start, int letters)
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var own = new HashSet<string>(l.Select(x => x.From), StringComparer.OrdinalIgnoreCase); int n = start, wide = Math.Max(2, (start + l.Count - 1).ToString().Length); if (string.IsNullOrWhiteSpace(pattern)) pattern = "{name}"; bool number = pattern.IndexOf("{n}", StringComparison.OrdinalIgnoreCase) >= 0;
            foreach (var x in l)
            {
                string old = Path.GetFileNameWithoutExtension(x.From), ext = Path.GetExtension(x.From), s = pattern; if (!string.IsNullOrEmpty(find)) old = Regex.Replace(old, Regex.Escape(find), (put ?? "").Replace("$", "$$"), RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"\{name\}", m => old, RegexOptions.IgnoreCase); s = Regex.Replace(s, @"\{date\}", x.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), RegexOptions.IgnoreCase); s = Regex.Replace(s, @"\{time\}", x.Date.ToString("HH-mm-ss", CultureInfo.InvariantCulture), RegexOptions.IgnoreCase); s = Regex.Replace(s, @"\{n\}", (n++).ToString("D" + wide), RegexOptions.IgnoreCase); if (letters == 1) { s = s.ToLower(CultureInfo.CurrentCulture); ext = ext.ToLowerInvariant(); } else if (letters == 2) s = CultureInfo.CurrentCulture.TextInfo.ToTitleCase(s.ToLower(CultureInfo.CurrentCulture)); s = Regex.Replace(s, @"\s{2,}", " ").Trim().TrimEnd('.', ' ');
                x.Problem = s.Length == 0 ? "The name would be empty" : s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? "Not allowed in a name: \\ / : * ? \" < > |" : Regex.IsMatch(s, @"^(?:con|prn|aux|nul|com\d|lpt\d)(?:\..*)?$", RegexOptions.IgnoreCase) ? "Windows keeps this name for itself" : s.Length + ext.Length > 200 ? "Too long" : null; string dir = Path.GetDirectoryName(x.From), want = s;
                if (x.Problem == null && !number) for (int i = 2; taken.Contains(Path.Combine(dir, s + ext)); i++) s = want + " (" + i + ")"; x.New = s + ext; string to = Path.Combine(dir, x.New); if (x.Problem == null && (taken.Contains(to) || !own.Contains(to) && File.Exists(to))) x.Problem = "There's already a file with this name"; taken.Add(to);
            }
        }

        // All or, for those that can't be, a word why. The list for putting it back is written first, so a power cut in the middle loses nothing.
        // A file whose new name another one still has goes over a name in between, so that "1" and "2" can swap.
        public static int Do(List<One> l, out string note, List<string> bad)
        {
            note = null; var todo = l.Where(x => x.Problem == null && x.New != Path.GetFileName(x.From)).Select(x => new[] { x.From, Path.Combine(Path.GetDirectoryName(x.From), x.New) }).ToList(); if (todo.Count == 0) return 0;
            string file = Path.Combine(Util.AppDir, "sorted-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".txt"); try { Directory.CreateDirectory(Util.AppDir); File.WriteAllLines(file, todo.Select(x => x[0] + "|" + x[1]), Encoding.UTF8); } catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException)) throw; bad.Add(ex.Message); return 0; }
            var done = Swap(todo, (x, err) => bad.Add(Path.GetFileName(x[0]) + ": " + err)); try { if (done.Count == 0) File.Delete(file); else if (done.Count < todo.Count) File.WriteAllLines(file, done.Select(x => x[0] + "|" + x[1]), Encoding.UTF8); } catch (IOException ex) { Util.Log("Rename: the list: " + ex.Message); } if (done.Count > 0) note = file; return done.Count;
        }

        // Moves each from its first name to its second. What stayed is told; gives back what went.
        static List<string[]> Swap(List<string[]> l, Action<string[], string> stays)
        {
            var now = new HashSet<string>(l.Select(x => x[0]), StringComparer.OrdinalIgnoreCase); var done = new List<string[]>(); var mid = new List<Tuple<string[], string>>();
            foreach (var x in l.Where(x => now.Contains(x[1]))) { string half = Path.Combine(Path.GetDirectoryName(x[0]), "~" + Guid.NewGuid().ToString("N") + ".tmp"), err = Fs.Move(x[0], half, false); if (err != null) stays(x, err); else mid.Add(Tuple.Create(x, half)); }
            foreach (var x in l.Where(x => !now.Contains(x[1]))) { string err = Fs.Move(x[0], x[1], false); if (err != null) stays(x, err); else done.Add(x); }
            foreach (var m in mid) { string err = Fs.Move(m.Item2, m.Item1[1], false); if (err != null) { stays(m.Item1, err); Fs.Move(m.Item2, m.Item1[0], false); } else done.Add(m.Item1); } return done;
        }

        // The other way round. How many had to stay, or -1 without a list.
        public static int Undo(string note)
        {
            if (note == null || !File.Exists(note)) return -1; int stay = 0; Swap(File.ReadAllLines(note, Encoding.UTF8).Select(x => x.Split('|')).Where(x => x.Length == 2).Select(x => new[] { x[1], x[0] }).ToList(), (x, err) => stay++); File.Delete(note); return stay;
        }
    }

    class RenameDialog : ListDialog
    {
        readonly TextBox pattern, find, put; readonly NumericUpDown start; readonly ComboBox letters; readonly Button go, back; List<Renamer.One> files = new List<Renamer.One>(); string note; bool busy;
        internal static Func<IWin32Window, string[]> Pick = o => { using (var d = new OpenFileDialog { Multiselect = true, CheckFileExists = true, Title = L.T("Pick the files (Ctrl+A picks all)") }) return d.ShowDialog(o) == DialogResult.OK ? d.FileNames : null; };
        public static void Open(IWin32Window owner) { using (var d = new RenameDialog()) d.ShowDialog(owner); }

        internal RenameDialog() : base("Rename many files", 900, 680, "Pick the files, say how they should be called, and look at the list. Nothing changes until you press Rename, and one click puts the old names back.", "{name} is the old name, {n} a number, {date} the day a photo was taken or a file was saved, {time} the time. The ending (.jpg) stays.")
        {
            Func<int, string, TextBox> box = (w, name) => new TextBox { Width = Ui.S(w), BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.Sub, MaxLength = 120, Margin = new Padding(0, Ui.S(4), Ui.S(14), 0), AccessibleName = L.T(name) }; pattern = box(230, "New name"); pattern.Text = "{name}"; find = box(130, "Replace"); put = box(130, "with"); start = new NumericUpDown { Minimum = 0, Maximum = 99999, Value = 1, Width = Ui.S(70), BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.Sub, Margin = new Padding(0, Ui.S(4), Ui.S(14), 0), AccessibleName = L.T("First number") }; letters = Ui.Combo(170); foreach (var s in new[] { "Letters as they are", "all small", "Every Word Big" }) letters.Items.Add(L.T(s)); letters.SelectedIndex = 0; letters.AccessibleName = L.T("Capital letters"); letters.Margin = new Padding(0, Ui.S(4), 0, 0);
            var pick = Ui.Btn("Pick files…", async (s, e) => { var f = Pick(this); if (f != null) await Take(f); }, true); var a = Strip(pick, Word(L.T("New name")), pattern, Word(L.T("First number")), start); var b = Strip(Word(L.T("Replace")), find, Word(L.T("with")), put, letters); body.SuspendLayout(); body.Controls.Add(a); body.Controls.SetChildIndex(a, 1); body.Controls.Add(b); body.Controls.SetChildIndex(b, 2); body.RowStyles.Clear(); body.RowCount = body.Controls.Count; for (int i = 0; i < body.Controls.Count; i++) { var c = body.Controls[i]; body.SetCellPosition(c, new TableLayoutPanelCellPosition(0, i)); body.RowStyles.Add(c == grid ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize)); } body.ResumeLayout(true);
            Ui.Col(grid, "Now", 38); Ui.Col(grid, "New name", 38); Ui.Tr(Ui.Col(grid, "Problem", 24)); Ui.Wrap(grid, 2); foreach (var t in new[] { pattern, find, put }) t.TextChanged += (s, e) => Show_(); start.ValueChanged += (s, e) => Show_(); letters.SelectedIndexChanged += (s, e) => Show_();
            go = Ui.Btn("Rename", async (s, e) => await Go(), true); back = Ui.Btn("Put the old names back", async (s, e) => await Back()); foot.Controls.Add(go); foot.Controls.Add(back); back.Visible = false; go.Enabled = false; AllowDrop = true; DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; DragDrop += async (s, e) => await Take((string[])e.Data.GetData(DataFormats.FileDrop)); Ui.Empty(grid, "Pick files, or drop them here.", false);
        }
        internal string Answer { get { return says.Text; } }
        internal void Rules(string p, string f, string w, int n, int l) { pattern.Text = p; find.Text = f; put.Text = w; start.Value = n; letters.SelectedIndex = l; }

        internal async Task Take(string[] f)
        {
            if (busy || f == null) return; busy = true; Tell(Sev.Info, L.T("Reading the dates…")); var l = await Task.Run(() => f.SelectMany(x => Directory.Exists(x) ? Directory.GetFiles(x).Where(y => (File.GetAttributes(y) & (FileAttributes.Hidden | FileAttributes.System)) == 0) : new[] { x }).Where(File.Exists).Take(5000).Select(x => new Renamer.One { From = x, Date = Renamer.When(x) }).ToList()); if (closing || IsDisposed) return; busy = false; files = l.OrderBy(x => Path.GetDirectoryName(x.From)).ThenBy(x => Regex.Replace(Path.GetFileName(x.From), @"\d+", m => m.Value.PadLeft(12, '0')), StringComparer.CurrentCultureIgnoreCase).ToList(); note = null; back.Visible = false; Show_();
        }

        void Show_()
        {
            Renamer.Plan(files, pattern.Text, find.Text, put.Text, (int)start.Value, letters.SelectedIndex); grid.SuspendLayout(); grid.Rows.Clear(); foreach (var x in files.Take(1000)) { int i = grid.Rows.Add(Path.GetFileName(x.From), x.New, x.Problem ?? ""); var s = grid.Rows[i].Cells[2].Style; s.ForeColor = s.SelectionForeColor = Theme.Warn; if (x.Problem == null && x.New == Path.GetFileName(x.From)) grid.Rows[i].Cells[1].Style.ForeColor = Theme.Muted; } grid.ResumeLayout(); if (grid.Rows.Count > 0) grid.ClearSelection(); int n = files.Count(x => x.Problem == null && x.New != Path.GetFileName(x.From)), bad = files.Count(x => x.Problem != null); go.Enabled = n > 0 && !busy; Tell(bad > 0 ? Sev.Warn : Sev.Info, files.Count == 0 ? "" : L.F("{0} get a new name.", L.F("{0} of {1}", n, files.Count)) + (bad > 0 ? " " + L.F("{0} can't be renamed like this and stay as they are.", bad) : ""));
        }

        internal async Task Go()
        {
            if (busy) return; busy = true; go.Enabled = false; var bad = new List<string>(); string n = null; int ok = await Task.Run(() => Renamer.Do(files, out n, bad)); if (closing || IsDisposed) return; busy = false; note = n; if (ok > 0) History.Add("Files", L.F("Renamed {0}", Util.Plural(ok, "file", "files")), string.Join("\n", files.Take(10).Select(x => Path.GetFileName(x.From) + " → " + x.New)), "renamed", n); foreach (var b in bad) Util.Log("Rename: " + b); files = files.Select(x => new Renamer.One { From = x.Problem == null && !bad.Any(b => b.StartsWith(Path.GetFileName(x.From) + ":")) ? Path.Combine(Path.GetDirectoryName(x.From), x.New) : x.From, Date = x.Date }).ToList(); pattern.Text = "{name}"; find.Text = put.Text = ""; letters.SelectedIndex = 0; Show_(); back.Visible = note != null; Tell(bad.Count > 0 ? Sev.Warn : Sev.Good, L.F("{0} renamed.", Util.Plural(ok, "file", "files")) + (bad.Count > 0 ? " " + L.F("{0} couldn't be renamed: is it open in a program?", bad.Count) : ""));
        }

        internal async Task Back() { if (note == null || busy) return; busy = true; string n = note; note = null; back.Visible = false; var e = History.Load().FirstOrDefault(h => h.UndoKind == "renamed" && h.UndoData == n); string err = await Task.Run(() => e != null ? History.Undo(e) : Renamer.Undo(n) > 0 ? L.T("Some files were moved or renamed since, so they stay.") : null); if (closing || IsDisposed) return; busy = false; files = new List<Renamer.One>(); Show_(); Tell(err == null ? Sev.Good : Sev.Warn, err ?? L.T("The old names are back.")); }
    }
}
