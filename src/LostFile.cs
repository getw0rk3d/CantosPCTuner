using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    class LostHit { public string Path, Name; public long Size = -1; public DateTime Written; public bool Dir, Binned, Online; }

    // What's looked for. Everything that's set has to fit.
    class LostWish
    {
        public string[] Words = new string[0]; public string[] Types; public bool Dirs; public DateTime? From, To; public long Min;
        public bool Empty { get { return Words.Length == 0 && Types == null && !Dirs && From == null && To == null && Min == 0; } }
    }

    // "Find a lost file": goes through the folders itself instead of asking Windows' index, so it also finds what Windows search
    // doesn't. Only reads names, dates and sizes; no file is opened.
    static class LostFile
    {
        internal static readonly string[][] Kinds =
        {
            new[] { "Pictures", ".jpg", ".jpeg", ".jfif", ".png", ".gif", ".bmp", ".webp", ".heic", ".heif", ".avif", ".tif", ".tiff", ".psd", ".svg", ".raw", ".cr2", ".cr3", ".nef", ".arw", ".dng" },
            new[] { "Documents", ".pdf", ".doc", ".docx", ".odt", ".rtf", ".txt", ".md", ".xls", ".xlsx", ".xlsm", ".ods", ".csv", ".ppt", ".pptx", ".odp", ".one", ".epub", ".pages", ".numbers", ".key", ".asd", ".wbk", ".xlsb", ".pub", ".vsdx" },
            new[] { "Videos", ".mp4", ".mkv", ".mov", ".avi", ".wmv", ".webm", ".m4v", ".mpg", ".mpeg", ".mts", ".m2ts", ".3gp", ".flv" }, new[] { "Music and sound", ".mp3", ".m4a", ".flac", ".wav", ".ogg", ".opus", ".aac", ".wma", ".aiff", ".mid" },
            new[] { "Packed files", ".zip", ".rar", ".7z", ".tar", ".gz", ".iso", ".cab" }, new[] { "Programs and installers", ".exe", ".msi", ".msix", ".appx", ".bat", ".ps1" }
        };
        const int Most = 3000;

        // "invoice 2025 *.pdf" → the words, and the ending if one is named.
        internal static LostWish Wish(string text, int kind, int when, long min, DateTime now)
        {
            var w = new LostWish { Min = min }; var words = new List<string>(); var ends = new List<string>(); foreach (var x in Regex.Split((text ?? "").Trim(), @"\s+").Select(q => q.Trim('*', '"', '“', '”')).Where(q => q.Length > 0)) if (Regex.IsMatch(x, @"^\.\w{1,8}$")) ends.Add(x.ToLowerInvariant()); else words.Add(x);
            w.Words = words.ToArray(); if (kind > 0 && kind <= Kinds.Length) w.Types = Kinds[kind - 1].Skip(1).ToArray(); else if (kind == Kinds.Length + 1) w.Dirs = true; if (ends.Count > 0) w.Types = ends.ToArray();
            if (when == 1) w.From = now.Date; else if (when == 2) w.From = now.Date.AddDays(-7); else if (when == 3) w.From = now.Date.AddMonths(-1); else if (when == 4) w.From = now.Date.AddYears(-1); else if (when == 5) w.To = now.Date.AddYears(-1); return w;
        }

        static readonly CompareInfo Same = CultureInfo.InvariantCulture.CompareInfo;
        static bool Has(string name, string word) { if (name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return true; for (int i = 0; i < name.Length; i++) if (name[i] > 127) return Same.IndexOf(name, word, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0; for (int i = 0; i < word.Length; i++) if (word[i] > 127) return Same.IndexOf(name, word, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0; return false; }
        internal static bool Fits(LostWish w, string name, bool dir, long size, DateTime writtenUtc)
        {
            if (dir && (w.Types != null || w.Min > 0 || !w.Dirs && w.Words.Length == 0) || !dir && w.Dirs) return false; if (!dir && size < w.Min) return false; foreach (var x in w.Words) if (!Has(name, x)) return false;
            if (w.Types != null) { int i = name.LastIndexOf('.'); if (i < 0) return false; string end = name.Substring(i); bool ok = false; foreach (var t in w.Types) if (end.Equals(t, StringComparison.OrdinalIgnoreCase)) { ok = true; break; } if (!ok) return false; }
            if (w.From.HasValue || w.To.HasValue) { var at = writtenUtc.ToLocalTime(); if (w.From.HasValue && at < w.From.Value || w.To.HasValue && at >= w.To.Value) return false; } return true;
        }

        // Windows itself and the bins are left out: nobody's file gets lost there, and the bins are read on their own.
        static bool Skip(string parent, string name) { return parent.Length <= 3 && (name.Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase) || name.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase) || (parent + "\\" + name).Replace("\\\\", "\\").Equals(Util.W.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)); }

        // Three at a time: that's quicker on an SSD and does no harm on a hard disk. seen: how many names were looked at.
        internal static void Search(LostWish w, IEnumerable<string> roots, bool profile, CancellationToken ct, Action<LostHit> on, Action<long, string> progress)
        {
            var todo = new ConcurrentStack<string>(roots.Select(r => r.TrimEnd('\\'))); int open = todo.Count; long seen = 0; int hits = 0; string data = Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
            Action work = () =>
            {
                while (Volatile.Read(ref open) > 0 && !ct.IsCancellationRequested && Volatile.Read(ref hits) < Most)
                {
                    string dir; if (!todo.TryPop(out dir)) { Thread.Sleep(2); continue; } try
                    {
                        if (progress != null) progress(Interlocked.Read(ref seen), dir); int n = 0; Fs.Each(dir.Length == 2 ? dir + "\\" : dir, e =>
                        {
                            n++; if (ct.IsCancellationRequested) return; string path = dir + "\\" + e.Name;
                            if (e.IsDir) { if (e.IsLink || Skip(dir + (dir.Length == 2 ? "\\" : ""), e.Name) || profile && data != null && path.Equals(data, StringComparison.OrdinalIgnoreCase)) return; Interlocked.Increment(ref open); todo.Push(path); }
                            if (Fits(w, e.Name, e.IsDir, e.Size, e.Written) && Interlocked.Increment(ref hits) <= Most) on(new LostHit { Path = path, Name = e.Name, Size = e.IsDir ? -1 : e.Size, Written = e.Written.ToLocalTime(), Dir = e.IsDir, Online = e.OnlyOnline });
                        }); Interlocked.Add(ref seen, n);
                    }
                    catch (Exception ex) { Util.Log("Lost file: " + dir + ": " + ex.Message); }
                    finally { Interlocked.Decrement(ref open); }
                }
            };
            var t = Enumerable.Range(0, 3).Select(i => Task.Run(work)).ToArray(); Task.WaitAll(t); if (progress != null) progress(Interlocked.Read(ref seen), null);
        }

        // What waits in the Recycle Bin, with the name it had. dirs: the bins themselves.
        internal static List<LostHit> Binned(LostWish w, IEnumerable<string> dirs)
        {
            var l = new List<LostHit>(); foreach (var d in dirs) { try { foreach (var f in Directory.EnumerateFiles(d, "$I*")) { var h = Note(File.ReadAllBytes(f)); if (h == null) continue; string real = Path.Combine(d, "$R" + Path.GetFileName(f).Substring(2)); h.Dir = Directory.Exists(real); if (!h.Dir && !File.Exists(real)) continue; if (Fits(w, h.Name, h.Dir, h.Size, h.Written.ToUniversalTime())) l.Add(h); } } catch (Exception ex) { Util.Log("Lost file, bin: " + ex.Message); } } return l;
        }
        // One of the small files in which Windows notes where a deleted file was. Written: when it was deleted.
        internal static LostHit Note(byte[] b)
        {
            if (b == null || b.Length < 28) return null; long kind = BitConverter.ToInt64(b, 0); string path; if (kind == 1) path = Encoding.Unicode.GetString(b, 24, Math.Min(520, b.Length - 24) / 2 * 2); else if (kind == 2) { int n = BitConverter.ToInt32(b, 24); if (n < 1 || n > 32767 || b.Length < 28 + n * 2) return null; path = Encoding.Unicode.GetString(b, 28, n * 2); } else return null;
            int end = path.IndexOf('\0'); if (end >= 0) path = path.Substring(0, end); if (path.Length < 3) return null; DateTime at; try { at = DateTime.FromFileTime(BitConverter.ToInt64(b, 16)); } catch (ArgumentOutOfRangeException) { return null; }
            string name; try { name = Path.GetFileName(path.TrimEnd('\\')); } catch (ArgumentException) { return null; } return name.Length == 0 ? null : new LostHit { Path = path, Name = name, Size = BitConverter.ToInt64(b, 8), Written = at, Binned = true };
        }
        internal static Func<List<string>> Bins = () => { string sid = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value; return Drives().Select(d => Path.Combine(d, "$Recycle.Bin", sid)).Where(Directory.Exists).ToList(); };
        internal static List<string> Drives() { return DriveInfo.GetDrives().Where(d => { try { return d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable); } catch (Exception) { return false; } }).Select(d => d.Name).ToList(); }
        internal static string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    class LostFileDialog : ListDialog
    {
        class Place { public string Text; public List<string> Roots; public bool Own; public override string ToString() { return Text; } }
        internal readonly TextBox Name_; internal readonly ComboBox Kind, When, Size_, Where; readonly Button go, open, show, everywhere, bin; CancellationTokenSource stop; readonly ConcurrentQueue<LostHit> fresh = new ConcurrentQueue<LostHit>(); int count; internal bool Busy_; string at; long seen;
        public static void Open(IWin32Window owner) { using (var d = new LostFileDialog()) d.ShowDialog(owner); }
        internal LostFileDialog() : this(Strip()) { }
        LostFileDialog(FlowLayoutPanel top) : base("Find a lost file", 960, 700, "Looks through the folders itself, so it also finds what Windows search doesn't. Fill in what you still know: a part of the name is enough. It only reads names, dates and sizes.", "Not there? Leave the name empty and look at all pictures of last week, for example. “Older versions of a file” gets files back from your backup.", top)
        {
            Name_ = new TextBox { Width = Ui.S(220), BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.Sub, MaxLength = 120, Margin = new Padding(0, Ui.S(4), Ui.S(14), Ui.S(4)), AccessibleName = L.T("A part of its name") };
            Name_.KeyDown += async (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await Go(); } };
            Kind = Box("What it is", new[] { "Anything" }.Concat(LostFile.Kinds.Select(k => k[0])).Concat(new[] { "Folders" })); When = Box("Last changed", new[] { "Any time", "Today", "In the last week", "In the last month", "In the last year", "Longer ago than a year" }); Size_ = Box("How large", new[] { "Any size", "Over 1 MB", "Over 10 MB", "Over 100 MB", "Over 1 GB" });
            Where = Ui.Combo(170); Where.AccessibleName = L.T("Where to look"); var drives = LostFile.Drives(); Where.Items.Add(new Place { Text = L.T("My folders"), Roots = new List<string> { LostFile.Home }, Own = true }); Where.Items.Add(new Place { Text = L.T("The whole PC"), Roots = drives }); if (drives.Count > 1) foreach (var d in drives) Where.Items.Add(new Place { Text = L.F("Drive {0}", d.TrimEnd('\\')), Roots = new List<string> { d } }); Where.SelectedIndex = 0; Where.Margin = new Padding(0, Ui.S(4), Ui.S(14), Ui.S(4));
            go = Ui.Btn("Find it", async (s, e) => { if (Busy_) stop.Cancel(); else await Go(); }, true); top.Controls.AddRange(new Control[] { Word(L.T("A part of its name")), Name_, Word(L.T("What it is")), Kind, Word(L.T("Last changed")), When, Word(L.T("How large")), Size_, Word(L.T("Where to look")), Where, go });
            Ui.Col(grid, "Name", 32); Ui.Col(grid, "Where it is", 40); Ui.Col(grid, "Last changed", 16, "g"); var z = Ui.Col(grid, "Size", 10); z.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            open = Ui.Btn("Open", (s, e) => Do(true)); show = Ui.Btn("Show in its folder", (s, e) => Do(false), true); bin = Ui.Btn("Open the Recycle Bin", (s, e) => Util.Open("shell:RecycleBinFolder")); everywhere = Ui.Btn("Look on the whole PC", async (s, e) => { Where.SelectedIndex = 1; await Go(); }); foreach (var b in new[] { show, open, bin, everywhere }) { foot.Controls.Add(b); b.Visible = false; }
            grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) Do(false); }; grid.SelectionChanged += (s, e) => Keys_(); FormClosing += (s, e) => { if (stop != null) stop.Cancel(); }; Shown += (s, e) => Name_.Focus(); Ui.Empty(grid, "Fill in what you know, then press “Find it”.");
        }
        static ComboBox Box(string name, IEnumerable<string> l) { var c = Ui.Combo(130); c.Items.AddRange(l.Select(x => (object)L.T(x)).ToArray()); c.SelectedIndex = 0; c.AccessibleName = L.T(name); c.Width = c.Items.Cast<object>().Max(x => TextRenderer.MeasureText(x.ToString(), c.Font).Width) + Ui.S(30); c.Margin = new Padding(0, Ui.S(4), Ui.S(14), Ui.S(4)); return c; }

        void Keys_() { var h = Picked<LostHit>(); open.Visible = h != null && !h.Binned && !Runs(h.Name); show.Visible = h != null && !h.Binned; bin.Visible = h != null && h.Binned; }
        static bool Runs(string n) { return Regex.IsMatch(n, @"\.(exe|msi|msix|appx|bat|cmd|ps1|vbs|js|jse|wsf|scr|com|pif|hta|lnk|reg|jar)$", RegexOptions.IgnoreCase); }   // a program isn't started from here
        void Do(bool really) { var h = Picked<LostHit>(); if (h == null) return; if (h.Binned) { Util.Open("shell:RecycleBinFolder"); return; } if (h.Dir ? !Directory.Exists(h.Path) : !Fs.FileThere(h.Path)) { Tell(Sev.Warn, L.T("It isn't there any more.")); return; } if (really && !Runs(h.Name)) Util.Open(h.Path); else Util.ShowInExplorer(h.Path); }

        internal async Task Go()
        {
            if (Busy_) return; var place = (Place)Where.SelectedItem; long min = new[] { 0L, 1L << 20, 10L << 20, 100L << 20, 1L << 30 }[Size_.SelectedIndex]; var w = LostFile.Wish(Name_.Text, Kind.SelectedIndex, When.SelectedIndex, min, DateTime.Now); if (w.Empty) { Tell(Sev.Info, L.T("Fill in at least one thing: a part of the name, what it is, or when it was changed.")); return; }
            Busy_ = true; stop = new CancellationTokenSource(); var ct = stop.Token; count = 0; LostHit old; while (fresh.TryDequeue(out old)) { } grid.Rows.Clear(); Ui.Empty(grid, null); everywhere.Visible = false; go.Text = L.T("Stop"); bar.Style = ProgressBarStyle.Marquee; bar.Visible = true; Tell(Sev.Info, L.T("Looking…")); at = null; seen = 0;
            using (var t = new System.Windows.Forms.Timer { Interval = 250 })
            {
                t.Tick += (s, e) => { Take(400); string p = at; Tell(Sev.Info, L.F("{0} found, {1} looked at: {2}", count, seen.ToString("N0", L.Culture), p == null ? "" : p.Length > 70 ? p.Substring(0, 32) + "…" + p.Substring(p.Length - 36) : p)); }; t.Start(); string bad = null;
                await Task.Run(() => { try { foreach (var h in LostFile.Binned(w, LostFile.Bins())) fresh.Enqueue(h); LostFile.Search(w, place.Roots, place.Own, ct, fresh.Enqueue, (n, p) => { seen = n; if (p != null) at = p; }); } catch (Exception ex) { bad = ex.Message; Util.Log("Lost file: " + ex.Message); } }); t.Stop(); if (closing || IsDisposed) return; Take(int.MaxValue);
                Busy_ = false; go.Text = L.T("Find it"); bar.Visible = false; grid.Sort(grid.Columns[2], System.ComponentModel.ListSortDirection.Descending); if (grid.Rows.Count > 0) { grid.ClearSelection(); grid.Rows[0].Selected = true; grid.FirstDisplayedScrollingRowIndex = 0; } Keys_(); everywhere.Visible = place.Own && !ct.IsCancellationRequested;
                string much = seen.ToString("N0", L.Culture); Tell(bad != null ? Sev.Warn : count == 0 ? Sev.Info : Sev.Good, bad ?? (count == 0 ? L.F("Nothing fits, of {0} names. Try fewer letters of the name, or leave it empty and choose what it is and when.", much) : count >= 3000 ? L.T("Too many fit. These are the first 3,000: add a word or a time.") : L.F("{0} found, of {1} names. The newest are at the top.", L.Plural(count, "file or folder", "files and folders"), much)));
                if (count == 0) Ui.Empty(grid, "Nothing fits.");
            }
        }

        void Take(int most) { LostHit h; grid.SuspendLayout(); while (most-- > 0 && fresh.TryDequeue(out h)) { count++; int i = grid.Rows.Add(h.Name, h.Binned ? L.F("In the Recycle Bin (was in {0})", Folder(h.Path)) : Folder(h.Path) + (h.Online ? "  ·  " + L.T("only online") : ""), h.Written, new Sz(h.Size)); grid.Rows[i].Tag = h; if (h.Binned) grid.Rows[i].Cells[1].Style.ForeColor = grid.Rows[i].Cells[1].Style.SelectionForeColor = Theme.Warn; } grid.ResumeLayout(); }
        static string Folder(string p) { int i = p.LastIndexOf('\\'); return i <= 2 ? p.Substring(0, Math.Min(3, p.Length)) : p.Substring(0, i); }
    }
}
