using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Img = System.Windows.Media.Imaging;
using Med = System.Windows.Media;

namespace PCTuner
{
    class Photo
    {
        public string Path; public long Size; public DateTime Written; public DateTime? Taken;
        public int W, H;                 // the picture's own size
        public ulong Across, Down;       // where it gets lighter and darker, 64 places each
        public byte[] Colors;            // 4 × 4 average colors
        public Photo Best;               // the one of its group to keep; null for that one itself
    }

    // Repair → Similar photos: pictures that look alike even when size, format or brightness differ, such as a photo that also
    // came by chat, or five shots of the same moment. Nothing is ticked by itself, and one of each group always stays.
    static class Photos
    {
        static readonly HashSet<string> Types = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".jfif", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic", ".heif", ".avif" };

        // The picture, no longer than that many dots, turned the way it was taken. Windows' own reader, so HEIC works where Windows has it.
        static Img.BitmapSource Load(string path, int longest, Photo about)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16))
            {
                var frame = Img.BitmapDecoder.Create(f, Img.BitmapCreateOptions.DelayCreation | Img.BitmapCreateOptions.IgnoreColorProfile, Img.BitmapCacheOption.None).Frames[0];
                int w = frame.PixelWidth, h = frame.PixelHeight, turn = 1; string taken = null;
                try { var m = frame.Metadata as Img.BitmapMetadata; if (m != null) { taken = m.DateTaken; var o = m.GetQuery("System.Photo.Orientation"); if (o != null) turn = Convert.ToInt32(o); } }
                catch (Exception) { }   // a format without these
                f.Position = 0; var b = new Img.BitmapImage(); b.BeginInit(); b.CacheOption = Img.BitmapCacheOption.OnLoad; b.CreateOptions = Img.BitmapCreateOptions.IgnoreColorProfile;
                if (w >= h) b.DecodePixelWidth = Math.Min(w, longest); else b.DecodePixelHeight = Math.Min(h, longest);
                b.StreamSource = f; b.EndInit(); b.Freeze(); Img.BitmapSource r = b; int deg = turn == 3 ? 180 : turn == 6 ? 90 : turn == 8 ? 270 : 0;
                if (deg != 0) { r = new Img.TransformedBitmap(b, new Med.RotateTransform(deg)); r.Freeze(); }
                if (about != null) { DateTime t; about.W = deg % 180 == 0 ? w : h; about.H = deg % 180 == 0 ? h : w; if (taken != null && DateTime.TryParse(taken, CultureInfo.CurrentCulture, DateTimeStyles.None, out t)) about.Taken = t; }
                return new Img.FormatConvertedBitmap(r, Med.PixelFormats.Bgr32, null, 0);
            }
        }

        // For the window. null when it can't be shown.
        internal static Bitmap Show(string path, int longest)
        {
            try
            {
                var s = Load(path, longest, null); var b = new Bitmap(s.PixelWidth, s.PixelHeight, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), System.Drawing.Imaging.ImageLockMode.WriteOnly, b.PixelFormat); s.CopyPixels(System.Windows.Int32Rect.Empty, d.Scan0, d.Stride * d.Height, d.Stride); b.UnlockBits(d); return b;
            }
            catch (Exception ex) { Util.Log("Similar photos, " + ex.GetType().Name); return null; }
        }

        // What it looks like, or null: not a picture, or one color all over, which would look like every other such one.
        internal static Photo Look(string path)
        {
            try
            {
                var i = new FileInfo(path); var p = new Photo { Path = path, Size = i.Length, Written = i.LastWriteTime }; var s = Load(path, 72, p); int w = s.PixelWidth, h = s.PixelHeight; if (w < 9 || h < 9) return null;
                var px = new byte[w * h * 4]; s.CopyPixels(px, w * 4, 0); var a = Shrink(px, w, h, 9, 8); var d = Shrink(px, w, h, 8, 9); double lo = 255, hi = 0; Func<double[], int, double> gray = (x, k) => x[k * 3] * 0.114 + x[k * 3 + 1] * 0.587 + x[k * 3 + 2] * 0.299;
                for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++)
                { double g = gray(a, y * 9 + x), n = gray(a, y * 9 + x + 1), u = gray(d, y * 8 + x), v = gray(d, (y + 1) * 8 + x); if (n > g) p.Across |= 1UL << (y * 8 + x); if (v > u) p.Down |= 1UL << (y * 8 + x); lo = Math.Min(lo, g); hi = Math.Max(hi, g); }
                if (hi - lo < 12) return null; p.Colors = Shrink(px, w, h, 4, 4).Select(c => (byte)c).ToArray(); return p;
            }
            catch (Exception) { return null; }
        }

        // Average blue, green and red of each field of a grid.
        static double[] Shrink(byte[] px, int w, int h, int cols, int rows)
        {
            var r = new double[cols * rows * 3]; var n = new int[cols * rows];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int c = y * rows / h * cols + x * cols / w, i = (y * w + x) * 4; r[c * 3] += px[i]; r[c * 3 + 1] += px[i + 1]; r[c * 3 + 2] += px[i + 2]; n[c]++; }
            for (int c = 0; c < n.Length; c++) for (int k = 0; k < 3; k++) if (n[c] > 0) r[c * 3 + k] /= n[c]; return r;
        }

        static int Bits(ulong v) { v -= (v >> 1) & 0x5555555555555555; v = (v & 0x3333333333333333) + ((v >> 2) & 0x3333333333333333); return (int)(((v + (v >> 4)) & 0x0F0F0F0F0F0F0F0F) * 0x0101010101010101 >> 56); }

        // moments: also other shots of the same moment, taken within two minutes.
        internal static bool Alike(Photo a, Photo b, bool moments)
        {
            int far = Bits(a.Across ^ b.Across) + Bits(a.Down ^ b.Down); bool together = moments && a.Taken.HasValue && b.Taken.HasValue && Math.Abs((a.Taken.Value - b.Taken.Value).TotalSeconds) <= 120; if (far > (together ? 40 : 12)) return false;
            double shape = (double)a.W * b.H / ((double)a.H * b.W); if (shape < 0.94 || shape > 1.06) return false;
            int off = 0; for (int i = 0; i < 48; i++) off += Math.Abs(a.Colors[i] - b.Colors[i]); return off / 48 <= (together ? 26 : 18);
        }

        // Groups of two or more, the best one first: the most dots, then the biggest file, then the oldest. Everything in a group looks like its best one.
        internal static List<List<Photo>> Group(List<Photo> all, bool moments)
        {
            var l = all.OrderByDescending(p => (long)p.W * p.H).ThenByDescending(p => p.Size).ThenBy(p => p.Written).ThenBy(p => p.Path.Length).ToArray(); var used = new bool[l.Length]; var groups = new List<List<Photo>>();
            for (int i = 0; i < l.Length; i++)
            {
                if (used[i]) continue; List<Photo> g = null; l[i].Best = null;
                for (int k = i + 1; k < l.Length; k++) if (!used[k] && Alike(l[i], l[k], moments)) { used[k] = true; if (g == null) g = new List<Photo> { l[i] }; g.Add(l[k]); l[k].Best = l[i]; }
                if (g != null) groups.Add(g);
            }
            return groups.OrderByDescending(g => g.Skip(1).Sum(p => p.Size)).ToList();
        }

        public static List<Photo> Read(IEnumerable<string> roots, CancellationToken stop, Action<int, int> progress)
        {
            var files = roots.SelectMany(r => Dupes.Files(r, stop)).Where(f => Types.Contains(f.Extension) && f.Length >= 4096).Select(f => f.FullName).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); int done = 0; var l = new List<Photo>();
            Parallel.ForEach(files, new ParallelOptions { CancellationToken = stop, MaxDegreeOfParallelism = Math.Max(1, Math.Min(8, Environment.ProcessorCount / 2)) }, f =>
            { var p = Look(f); if (p != null) lock (l) l.Add(p); int n = Interlocked.Increment(ref done); if (progress != null && n % 20 == 0) progress(n, files.Count); });
            return l;
        }
    }

    class PhotosDialog : ListDialog
    {
        readonly ComboBox where, how; readonly Button find, tick, bin, show; readonly PictureBox one = Box(), best = Box(); readonly Label oneIs = Under(), bestIs = Under();
        CancellationTokenSource stop; List<Photo> found; string folder; int looking; internal static Func<string, bool> Bin = Fs.ToRecycleBin; internal static Func<IWin32Window, string, bool> Ask = (o, text) => MessageBox.Show(o, text, "Cantos PC Tuner", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

        public static void Open(IWin32Window owner) { using (var d = new PhotosDialog()) d.ShowDialog(owner); }
        static PictureBox Box() { return new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.Panel, Margin = new Padding(Ui.S(10), 0, 0, Ui.S(4)) }; }
        static Label Under() { var l = Ui.Lbl("", Theme.Base, Theme.Muted); l.Margin = new Padding(Ui.S(10), 0, 0, Ui.S(10)); l.AutoEllipsis = true; return l; }

        internal PhotosDialog() : this(Ui.Combo(250), Ui.Combo(290)) { }
        PhotosDialog(ComboBox where, ComboBox how) : base("Similar photos", 980, 640,
            "Finds pictures that look alike, even when their size, format or brightness differ: a photo that also came by chat, a smaller copy, or five shots of the same moment.",
            "Nothing is ticked by itself: look first. One of each group always stays, and the others go to the Recycle Bin. Photos that are only in OneDrive or iCloud aren't downloaded.", Strip(where, how))
        {
            this.where = where; this.how = how; where.AccessibleName = L.T("Where to look"); how.AccessibleName = L.T("How alike");
            where.Items.AddRange(new object[] { L.T("Pictures, Desktop, Documents, Downloads"), L.T("A folder you pick…") }); how.Items.AddRange(new object[] { L.T("The same picture"), L.T("Also shots of the same moment") }); where.DropDownWidth = Ui.S(340); where.SelectedIndex = how.SelectedIndex = 0;
            Ui.CheckCol(grid, false); Ui.Col(grid, "Picture", 34); Ui.Col(grid, "Folder", 34); Ui.Col(grid, "Dots", 17); var z = Ui.Col(grid, "Size", 14); z.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight; foreach (DataGridViewColumn c in grid.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
            var side = new TableLayoutPanel { ColumnCount = 1, RowCount = 4, Dock = DockStyle.Fill, BackColor = Theme.Bg, Margin = Padding.Empty }; side.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); foreach (bool big in new[] { true, false, true, false }) side.RowStyles.Add(big ? new RowStyle(SizeType.Percent, 50) : new RowStyle(SizeType.AutoSize)); foreach (Control c in new Control[] { one, oneIs, best, bestIs }) side.Controls.Add(c);
            var two = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, BackColor = Theme.Bg, Margin = Padding.Empty }; two.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68)); two.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32)); two.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); body.Controls.Remove(grid); two.Controls.Add(grid, 0, 0); two.Controls.Add(side, 1, 0); body.Controls.Add(two, 0, 3); body.Controls.SetChildIndex(two, 3);
            find = Ui.Btn("Find", async (s, e) => { if (stop != null) stop.Cancel(); else await Find(); }, true); tick = Ui.Btn("Tick all but the best", (s, e) => TickRest()); bin = Ui.Btn("Ticked ones to the Recycle Bin", async (s, e) => await Go()); show = Ui.Btn("Show in Explorer", (s, e) => { var p = Picked<Photo>(); if (p != null) Util.ShowInExplorer(p.Path); });
            foreach (var b in new[] { find, bin, tick, show }) foot.Controls.Add(b); grid.CurrentCellDirtyStateChanged += (s, e) => { if (grid.IsCurrentCellDirty) grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            grid.CellValueChanged += (s, e) => { if (e.ColumnIndex == 0) Buttons(); }; grid.SelectionChanged += async (s, e) => await Preview(); how.SelectedIndexChanged += (s, e) => { if (found != null) Fill(); }; where.SelectionChangeCommitted += (s, e) => { if (where.SelectedIndex == 1) PickFolder(); };
            FormClosing += (s, e) => { if (stop != null) stop.Cancel(); }; FormClosed += (s, e) => { foreach (var b in new[] { one, best }) if (b.Image != null) { b.Image.Dispose(); b.Image = null; } };
            Tell(Sev.Info, L.T("Press Find to start. A thousand photos take about half a minute.")); Buttons();
        }

        void Buttons() { bool idle = stop == null; tick.Enabled = idle && grid.Rows.Count > 0; bin.Enabled = idle && Ui.Checked<Photo>(grid, 0).Count > 0; show.Enabled = grid.Rows.Count > 0; where.Enabled = how.Enabled = idle; find.Text = L.T(idle ? "Find" : "Stop"); }
        bool PickFolder()
        {
            using (var d = new FolderBrowserDialog { Description = L.T("Pick the folder with photos"), ShowNewFolderButton = false }) { if (d.ShowDialog(this) == DialogResult.OK) { if (Fs.IsProtected(d.SelectedPath)) { Tell(Sev.Warn, L.T("That's a Windows folder. Pick one with your own files.")); where.SelectedIndex = 0; return false; } In(d.SelectedPath); return true; } where.SelectedIndex = 0; return false; }
        }
        internal void In(string path) { folder = path; where.Items[1] = L.F("Folder: {0}", path); where.SelectedIndex = 1; }

        internal async Task Find()
        {
            var roots = where.SelectedIndex == 1 && folder != null ? new List<string> { folder } : Dupes.UserFolders(); stop = new CancellationTokenSource(); var ct = stop.Token; Buttons(); grid.Rows.Clear(); found = null; bar.Value = 0; bar.Maximum = 1000; bar.Visible = true; Tell(Sev.Info, L.T("Looking for photos…"));
            try { found = await Task.Run(() => Photos.Read(roots, ct, (n, all) => Later(() => { if (stop == null) return; bar.Value = (int)(1000L * n / Math.Max(1, all)); Tell(Sev.Info, L.F("{0} of {1} photos looked at", n.ToString("N0", L.Culture), all.ToString("N0", L.Culture))); }))); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Util.Log("Similar photos: " + ex); }
            stop = null; if (closing || IsDisposed) return; bar.Visible = false; if (found == null) { Tell(Sev.Info, L.T("Stopped. Press Find to look again.")); Buttons(); return; } Fill();
        }

        void Fill()
        {
            grid.Rows.Clear(); var groups = Photos.Group(found, how.SelectedIndex == 1); int k = 0;
            foreach (var g in groups.Take(2000)) { k++; foreach (var p in g) { int i = grid.Rows.Add(false, Path.GetFileName(p.Path), Path.GetDirectoryName(p.Path), p.W + " × " + p.H, new Sz(p.Size)); var r = grid.Rows[i]; r.Tag = p; r.DefaultCellStyle.BackColor = k % 2 == 0 ? Theme.PanelAlt : Theme.Panel; if (p.Best == null) r.Cells[1].Style.Font = Theme.Bold; r.Cells[1].ToolTipText = p.Path; } }
            int more = groups.Sum(g => g.Count - 1); if (more == 0) Ui.Empty(grid, "No similar photos found.");
            Tell(more == 0 ? Sev.Good : Sev.Info, more == 0 ? L.F("{0} looked at. None of them look alike.", L.Plural(found.Count, "photo", "photos")) : L.F("{0} look like a better one ({1}), in {2}. The best of each group is in bold.", L.Plural(more, "photo", "photos"), Util.Size(groups.Sum(g => g.Skip(1).Sum(p => p.Size))), L.Plural(groups.Count, "group", "groups")));
            Buttons();
        }

        internal void TickRest() { foreach (DataGridViewRow r in grid.Rows) r.Cells[0].Value = ((Photo)r.Tag).Best != null; Buttons(); }

        async Task Preview()
        {
            var p = Picked<Photo>(); if (p == null || closing) return; int me = ++looking; int size = Ui.S(420); var top = p.Best ?? p; var both = await Task.Run(() => new[] { Photos.Show(p.Path, size), top == p ? null : Photos.Show(top.Path, size) });
            if (closing || IsDisposed || me != looking) { foreach (var b in both) if (b != null) b.Dispose(); return; }
            Action<PictureBox, Bitmap> set = (b, i) => { var old = b.Image; b.Image = i; if (old != null) old.Dispose(); }; set(one, both[0]); set(best, both[1]); Func<Photo, string> about = x => x.W + " × " + x.H + " · " + Util.Size(x.Size) + (x.Taken.HasValue ? " · " + x.Taken.Value.ToString("g", L.Culture) : "");
            oneIs.Text = (top == p ? L.T("The best one") : L.T("The chosen one")) + "\n" + about(p); bestIs.Text = top == p ? "" : L.T("The best one") + "\n" + about(top);
        }

        internal async Task Go()
        {
            var sel = Ui.Checked<Photo>(grid, 0); if (sel.Count == 0) return; var rows = grid.Rows.Cast<DataGridViewRow>().Select(r => (Photo)r.Tag).ToList(); int kept = 0;
            foreach (var g in rows.GroupBy(p => p.Best ?? p)) if (g.All(sel.Contains)) { sel.Remove(g.Key); kept++; }   // all of a group are ticked: the best one stays
            if (sel.Count == 0) return; if (!Ask(this, L.F("Move {0} ({1}) to the Recycle Bin?", L.Plural(sel.Count, "photo", "photos"), Util.Size(sel.Sum(p => p.Size))) + (kept > 0 ? "\n\n" + L.F("In {0} everything was ticked: the best one stays.", L.Plural(kept, "group", "groups")) : ""))) return;
            Tell(Sev.Info, L.T("Moving them…")); foreach (var b in new[] { find, bin, tick }) b.Enabled = false; int bad = 0; var gone = new List<Photo>();
            await Task.Run(() => { foreach (var p in sel) { var stay = p.Best != null ? new[] { p.Best } : rows.Where(x => x.Best == p && !sel.Contains(x)).ToArray(); if (!stay.Any(x => File.Exists(x.Path))) { bad++; continue; } if (Bin(p.Path)) gone.Add(p); else bad++; } });   // only while another one of its group is still there
            if (gone.Count > 0) History.Add("Disk space", L.F("Moved {0} to the Recycle Bin ({1})", L.Plural(gone.Count, "similar photo", "similar photos"), Util.Size(gone.Sum(p => p.Size))), string.Join("\n", gone.Take(25).Select(p => p.Path)) + (gone.Count > 25 ? "\n…" : ""), "recycle", "", L.T("Restore them from the Recycle Bin."));
            if (closing || IsDisposed) return; found.RemoveAll(gone.Contains); Fill(); Tell(bad > 0 ? Sev.Warn : Sev.Good, L.F("{0} moved to the Recycle Bin.", L.Plural(gone.Count, "photo", "photos")) + (bad > 0 ? " " + L.F("{0} couldn't be moved.", L.Plural(bad, "photo", "photos")) : ""));
        }
    }
}
