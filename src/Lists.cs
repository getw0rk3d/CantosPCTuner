using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace PCTuner
{
    // Text that has to fit a width: it goes on in the next line, also inside a long path or a name without spaces.
    static class Words
    {
        internal const TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;
        struct Key : IEquatable<Key>
        {
            public string S; public Font F; public int W;
            public bool Equals(Key o) { return W == o.W && ReferenceEquals(F, o.F) && S == o.S; }
            public override bool Equals(object o) { return o is Key && Equals((Key)o); }
            public override int GetHashCode() { return S.GetHashCode() * 31 + W * 7 + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(F); }
        }
        static readonly Dictionary<Key, string> fitted = new Dictionary<Key, string>(); static readonly Dictionary<Key, int> widths = new Dictionary<Key, int>();
        internal static void Forget() { fitted.Clear(); widths.Clear(); }   // the fonts changed

        // How wide one line of text is, with the little room Windows leaves at both ends.
        internal static int Wide(string s, Font f)
        {
            int w; var k = new Key { S = s, F = f }; if (widths.TryGetValue(k, out w)) return w; if (widths.Count > 20000) widths.Clear();
            return widths[k] = TextRenderer.MeasureText(s, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
        }

        static bool Soft(char c) { return c == '\\' || c == '/' || c == '_' || c == '-' || c == '.' || c == ',' || c == ';' || c == '&' || c == '=' || c == '@'; }

        // The widest piece that isn't torn apart: a word, or a part of a path.
        internal static int Piece(string s, Font f)
        {
            int most = 0; foreach (var word in s.Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries)) most = Math.Max(most, Wide(word, f)); return most;
        }

        // The least width at which a title fits in two lines.
        internal static int TwoLines(string s, Font f)
        {
            int best = Wide(s, f); for (int i = s.IndexOf(' '); i > 0; i = s.IndexOf(' ', i + 1)) best = Math.Min(best, Math.Max(Wide(s.Substring(0, i), f), Wide(s.Substring(i + 1), f))); return best;
        }

        // The text with line ends put into words that are longer than the width, after a "\", "/", "." and the like where there is one.
        internal static string Fit(string s, Font f, int width)
        {
            if (width < 8 || Piece(s, f) <= width) return s;
            string got; var k = new Key { S = s, F = f, W = width }; if (fitted.TryGetValue(k, out got)) return got; if (fitted.Count > 5000) fitted.Clear();
            var sb = new StringBuilder(); int at = 0;
            while (at < s.Length)
            {
                int end = at; while (end < s.Length && !char.IsWhiteSpace(s[end])) end++;
                string word = s.Substring(at, end - at);
                while (word.Length > 1 && Wide(word, f) > width)
                {
                    int lo = 1, hi = word.Length; while (lo < hi) { int mid = (lo + hi + 1) / 2; if (Wide(word.Substring(0, mid), f) <= width) lo = mid; else hi = mid - 1; }
                    int cut = lo; for (int i = lo; i > lo / 2; i--) if (Soft(word[i - 1])) { cut = i; break; }
                    sb.Append(word, 0, cut).Append('\n'); word = word.Substring(cut);
                }
                sb.Append(word); at = end; while (at < s.Length && char.IsWhiteSpace(s[at])) sb.Append(s[at++]);
            }
            return fitted[k] = sb.ToString();
        }

        internal static Size Measure(string s, Font f, int width) { return TextRenderer.MeasureText(Fit(s, f, width), f, new Size(width, int.MaxValue), Flags); }
    }

    // A cell of such a list: when the text is longer than the column, the row gets higher.
    class WordCell : DataGridViewTextBoxCell
    {
        static string Said(object v) { return v as string ?? (v == null ? "" : v.ToString()); }

        protected override Size GetPreferredSize(Graphics g, DataGridViewCellStyle st, int row, Size room)
        {
            if (room.Width <= 0 || row < 0 || st.WrapMode != DataGridViewTriState.True) return base.GetPreferredSize(g, st, row, room);
            string s = Said(GetFormattedValue(GetValue(row), row, ref st, null, null, DataGridViewDataErrorContexts.Formatting | DataGridViewDataErrorContexts.PreferredSize));
            int h = Words.Measure(s.Length == 0 ? "x" : s, st.Font, Math.Max(8, room.Width - st.Padding.Horizontal - 1)).Height;
            return new Size(room.Width, h + Math.Max(st.Padding.Vertical, Ui.S(13)) + 1);
        }

        protected override void Paint(Graphics g, Rectangle clip, Rectangle cell, int row, DataGridViewElementStates state, object value, object formatted, string error, DataGridViewCellStyle st, DataGridViewAdvancedBorderStyle border, DataGridViewPaintParts parts)
        {
            string s = formatted as string;
            if (string.IsNullOrEmpty(s) || st.WrapMode != DataGridViewTriState.True || (parts & DataGridViewPaintParts.ContentForeground) == 0) { base.Paint(g, clip, cell, row, state, value, formatted, error, st, border, parts); return; }
            base.Paint(g, clip, cell, row, state, value, formatted, error, st, border, parts & ~DataGridViewPaintParts.ContentForeground);
            var r = new Rectangle(cell.X + st.Padding.Left, cell.Y, cell.Width - st.Padding.Horizontal - 1, cell.Height - 1); if (r.Width < 4) return;
            var need = Words.Measure(s, st.Font, r.Width); int a = (int)st.Alignment;
            if (need.Height < r.Height && (a & 0x007) == 0) r = new Rectangle(r.X, r.Y + (a >= 0x100 ? r.Height - need.Height : (r.Height - need.Height) / 2), r.Width, need.Height);
            TextRenderer.DrawText(g, Words.Fit(s, st.Font, r.Width), st.Font, r, (state & DataGridViewElementStates.Selected) != 0 ? st.SelectionForeColor : st.ForeColor,
                Words.Flags | ((a & 0x444) != 0 ? TextFormatFlags.Right : (a & 0x222) != 0 ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left));
        }
    }

    // The list used everywhere. Every column gets the room its words need, and what doesn't fit goes on in the next line.
    // Rows are picked by dragging, also from the empty space below them. In a list with boxes, dragging over the boxes ticks
    // them, and a click on one box (or Space) counts for all the rows that are picked.
    class WordGrid : DataGridView
    {
        class Own { public float Weight, Least; }   // what the column was made with; Least at a scale of 1, 0 when it had none of its own
        readonly Dictionary<DataGridViewColumn, Own> own = new Dictionary<DataGridViewColumn, Own>();
        bool waits, arranging, byHand;

        public WordGrid() { AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells; }

        // ---- Columns ----

        protected override void OnRowsAdded(DataGridViewRowsAddedEventArgs e) { base.OnRowsAdded(e); Later(); }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Later(); }
        protected override void OnSorted(EventArgs e) { base.OnSorted(e); Later(); }   // room for the little arrow
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); waits = false; Later(); }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (Visible) Later(); }
        protected override void OnColumnStateChanged(DataGridViewColumnStateChangedEventArgs e) { base.OnColumnStateChanged(e); if (e.StateChanged == DataGridViewElementStates.Visible && !arranging) Later(); }
        // Somebody pulled a column wider or narrower: from then on the columns are theirs.
        protected override void OnColumnWidthChanged(DataGridViewColumnEventArgs e) { base.OnColumnWidthChanged(e); if (!arranging && MouseButtons == MouseButtons.Left && Cursor == Cursors.SizeWE) byHand = true; }
        // A value that got longer than its column (a size while the list is read).
        protected override void OnCellValueChanged(DataGridViewCellEventArgs e)
        {
            base.OnCellValueChanged(e); if (e.RowIndex < 0 || e.ColumnIndex < 0 || waits || byHand) return; var c = Columns[e.ColumnIndex]; if (!Moves(c)) return;
            string s = Text_(Rows[e.RowIndex], c); if (s.Length > 0 && Words.Piece(s, FontOf(c)) > c.Width - Pad(c) && Words.Piece(s, FontOf(c)) < Most) Later();
        }

        void Later() { if (waits || !IsHandleCreated || IsDisposed) return; waits = true; try { BeginInvoke((Action)(() => { waits = false; if (!IsDisposed) Arrange(); })); } catch (InvalidOperationException) { waits = false; } }

        internal void Scaled() { Words.Forget(); Later(); }   // the display scale changed
        static int Most { get { return Ui.S(190); } }           // a longer word goes on in the next line
        static bool Moves(DataGridViewColumn c) { return c.Visible && c is DataGridViewTextBoxColumn && c.InheritedAutoSizeMode == DataGridViewAutoSizeColumnMode.Fill; }
        Font FontOf(DataGridViewColumn c) { return c.InheritedStyle.Font ?? Font; }
        static int Pad(DataGridViewColumn c) { return c.InheritedStyle.Padding.Horizontal + 1; }
        static string Text_(DataGridViewRow r, DataGridViewColumn c) { object v; try { v = r.Cells[c.Index].FormattedValue; } catch (Exception) { return ""; } var s = v as string; return s == null || s == "●" ? "" : s; }
        static bool Whole(DataGridViewColumn c) { int a = (int)c.InheritedStyle.Alignment; return (a & 0x666) != 0 || c.DefaultCellStyle.Format.Length > 0; }   // numbers and dates stay in one line

        // Columns that leave when the list gets too narrow for every word: the last one named goes first. What they say still
        // stands in the details, in copied rows and in saved lists.
        DataGridViewColumn[] spare = new DataGridViewColumn[0]; readonly HashSet<DataGridViewColumn> gone = new HashSet<DataGridViewColumn>();
        internal void Spare(params string[] titles) { spare = titles.Select(t => Columns.Cast<DataGridViewColumn>().First(c => c.HeaderText == L.T(t))).ToArray(); }
        internal static bool Shows(DataGridViewColumn c) { var g = c.DataGridView as WordGrid; return c.Visible || g != null && g.gone.Contains(c); }

        // word: room for the longest word (and the title's), best: room for the longest line.
        void Needs(List<DataGridViewColumn> cols, List<DataGridViewRow> rows, out double[] word, out double[] best)
        {
            int n = cols.Count; word = new double[n]; best = new double[n]; var head = ColumnHeadersDefaultCellStyle;
            for (int i = 0; i < n; i++)
            {
                var c = cols[i]; int most = 0, piece = 0; bool whole = Whole(c);
                foreach (var r in rows) { string s = Text_(r, c); if (s.Length == 0) continue; var f = r.Cells[c.Index].HasStyle ? r.Cells[c.Index].InheritedStyle.Font : FontOf(c); most = Math.Max(most, s.Length > 200 ? Ui.S(900) : Words.Wide(s, f)); if (!whole) piece = Math.Max(piece, Words.Piece(s, f)); }
                if (whole) piece = most; int pad = Pad(c) + Ui.S(3); int title = c.HeaderText.Length == 0 ? 0 : Words.TwoLines(c.HeaderText, head.Font) + head.Padding.Horizontal + (SortedColumn == c ? Ui.S(12) : 0);
                word[i] = Math.Max(Math.Max(Math.Max(Ui.S(30), (int)(own[c].Least * Ui.Scale)), title), Math.Min(piece, Most) + pad); best[i] = Math.Max(word[i], Math.Max(most + pad, c.HeaderText.Length == 0 ? 0 : Words.Wide(c.HeaderText, head.Font) + head.Padding.Horizontal));
            }
        }

        List<DataGridViewRow> Sample()
        {
            int first = Math.Max(0, FirstDisplayedScrollingRowIndex); var rows = new List<DataGridViewRow>(); for (int i = 0; i < Rows.Count && rows.Count < 260; i++) if (Rows.GetRowState(i).HasFlag(DataGridViewElementStates.Visible)) rows.Add(Rows[i]);
            if (first > 200) for (int i = first; i < Rows.Count && i < first + 60; i++) if (Rows.GetRowState(i).HasFlag(DataGridViewElementStates.Visible)) rows.Add(Rows[i]);
            return rows;
        }

        // Takes spare columns away, or brings them back when there's room again.
        void Crowd()
        {
            var cols = Columns.Cast<DataGridViewColumn>().Where(c => gone.Contains(c) || Moves(c)).ToList(); if (Rows.Count == 0) return; double[] word, best; Needs(cols, Sample(), out word, out best);
            double room = ClientSize.Width - VerticalScrollBar.Width - Columns.Cast<DataGridViewColumn>().Where(c => c.Visible && !Moves(c)).Sum(c => c.Width) - 1, need = word.Sum(); var leave = new HashSet<DataGridViewColumn>();
            for (int i = spare.Length - 1; i >= 0 && need > room; i--) { int at = cols.IndexOf(spare[i]); if (at < 0) continue; leave.Add(spare[i]); need -= word[at]; }
            if (leave.SetEquals(gone)) return; arranging = true; try { foreach (var c in spare) { if (leave.Contains(c) && gone.Add(c)) c.Visible = false; else if (!leave.Contains(c) && gone.Remove(c)) c.Visible = true; } } finally { arranging = false; }
        }

        // Least and best width of every column, then the room is shared: first what each needs, then by the share it was made with.
        internal void Arrange()
        {
            if (arranging || byHand || ClientSize.Width < Ui.S(120)) return;
            foreach (DataGridViewColumn c in Columns) if (!own.ContainsKey(c)) own[c] = new Own { Weight = c.FillWeight, Least = c.MinimumWidth > Ui.S(40) ? c.MinimumWidth / Ui.Scale : 0 };
            if (spare.Length > 0) Crowd(); var cols = Columns.Cast<DataGridViewColumn>().Where(Moves).ToList(); if (cols.Count == 0) return;
            int room = ClientSize.Width - (VerticalScrollBar.Visible ? VerticalScrollBar.Width : 0) - Columns.Cast<DataGridViewColumn>().Where(c => c.Visible && !Moves(c)).Sum(c => c.Width) - 1; if (room < Ui.S(60)) return;
            var rows = Sample();
            int n = cols.Count; double[] word, best; Needs(cols, rows, out word, out best); var least = new double[n];
            for (int i = 0; i < n; i++) least[i] = best[i] <= Ui.S(125) ? best[i] : word[i];   // a short column stays in one line when there's room
            if (least.Sum() > room) for (int i = 0; i < n; i++) least[i] = word[i];
            var w = (double[])least.Clone(); double left = room - w.Sum();
            if (left < 0)
            {
                // Not enough for every word: the columns with the longest ones give way, down to the width where all of them fit.
                // Numbers and dates can't go on in the next line, so they keep theirs as long as the others still have some.
                var firm = cols.Select(Whole).ToArray(); if (Enumerable.Range(0, n).Where(i => firm[i]).Sum(i => least[i]) + firm.Count(x => !x) * Ui.S(60) > room) firm = new bool[n];
                double lo = Ui.S(20), hi = least.Max(); for (int k = 0; k < 24; k++) { double mid = (lo + hi) / 2; if (Enumerable.Range(0, n).Sum(i => firm[i] ? least[i] : Math.Min(least[i], mid)) > room) hi = mid; else lo = mid; }
                for (int i = 0; i < n; i++) w[i] = firm[i] ? least[i] : Math.Min(least[i], lo);
            }
            else
            {
                for (int round = 0; round < 12 && left > 0.5; round++)
                {
                    var want = Enumerable.Range(0, n).Where(i => w[i] < best[i] - 0.5).ToList(); if (want.Count == 0) break; double sum = want.Sum(i => own[cols[i]].Weight), gave = 0;
                    foreach (int i in want) { double d = Math.Min(best[i] - w[i], left * own[cols[i]].Weight / sum); w[i] += d; gave += d; } left -= gave; if (gave < 0.5) break;
                }
                if (left > 0.5) { double sum = cols.Sum(c => own[c].Weight); for (int i = 0; i < n; i++) w[i] += left * own[cols[i]].Weight / sum; }
            }
            if (Enumerable.Range(0, n).All(i => Math.Abs(w[i] - cols[i].Width) < 2 && (cols[i].Width >= word[i] || w[i] < word[i]))) { Titles(); return; }
            arranging = true;
            try
            {
                foreach (var c in cols) c.MinimumWidth = 8;
                for (int i = 0; i < n; i++) cols[i].FillWeight = (float)Math.Max(1, Math.Min(6000, w[i]));
                for (int i = 0; i < n; i++) cols[i].MinimumWidth = Math.Max(8, (int)Math.Min(w[i], word[i]) - 1);
            }
            finally { arranging = false; }
            Titles();
        }

        // The titles get a second or third line's height when they need it.
        void Titles()
        {
            if (!ColumnHeadersVisible) return; var st = ColumnHeadersDefaultCellStyle; int most = Ui.S(36);
            foreach (DataGridViewColumn c in Columns) if (c.Visible && c.HeaderText.Length > 0) most = Math.Max(most, TextRenderer.MeasureText(c.HeaderText, st.Font, new Size(Math.Max(8, c.Width - st.Padding.Horizontal - (SortedColumn == c ? Ui.S(12) : 0)), int.MaxValue), Words.Flags).Height + Ui.S(4));
            if (Math.Abs(ColumnHeadersHeight - most) > 1) ColumnHeadersHeight = most;
        }

        // ---- Picking rows by dragging ----

        DataGridViewCheckBoxColumn Box { get { return Columns.OfType<DataGridViewCheckBoxColumn>().FirstOrDefault(c => c.Visible && !c.ReadOnly); } }
        internal bool HasBoxes { get { return Box != null; } }
        static bool CanTick(DataGridViewRow r, int col) { var x = r.Cells[col]; return r.Visible && x is DataGridViewCheckBoxCell && !x.ReadOnly; }
        static bool On(DataGridViewRow r, int col) { var v = r.Cells[col].Value; return v is bool && (bool)v; }

        // Ticks or unticks all the picked rows. The way: null = the other way round than `from`.
        internal int TickPicked(bool? on, DataGridViewRow from = null)
        {
            var b = Box; if (b == null) return 0; var l = SelectedRows.Cast<DataGridViewRow>().Where(r => CanTick(r, b.Index)).ToList(); if (l.Count == 0) return 0;
            bool to = on ?? !(from != null && CanTick(from, b.Index) ? On(from, b.Index) : l.All(r => On(r, b.Index))); EndEdit(); foreach (var r in l) Put(r, b.Index, to); if (CurrentCell != null && CurrentCell.ColumnIndex == b.Index) RefreshEdit(); return l.Count;
        }
        void Put(DataGridViewRow r, int col, bool on) { if (On(r, col) != on || r.Cells[col].Value == null) r.Cells[col].Value = on; }

        int swipeFrom = -1, swipeTo = -1; bool swipeOn, swiping, swallow; readonly Dictionary<DataGridViewRow, bool> before = new Dictionary<DataGridViewRow, bool>(); int bandFrom = -1; int bandTo = -1;

        protected override void OnMouseDown(MouseEventArgs e)
        {
            swipeFrom = swipeTo = bandFrom = bandTo = -1; swiping = swallow = false; before.Clear();
            if (e.Button == MouseButtons.Left && ModifierKeys == Keys.None)
            {
                var hit = HitTest(e.X, e.Y); var b = Box;
                if (hit.Type == DataGridViewHitTestType.Cell && b != null && hit.ColumnIndex == b.Index && CanTick(Rows[hit.RowIndex], b.Index))
                {
                    var r = Rows[hit.RowIndex]; if (r.Selected && SelectedRows.Count > 1) { Focus(); swallow = true; TickPicked(null, r); return; }
                    swipeFrom = swipeTo = hit.RowIndex; swipeOn = !On(r, b.Index);
                }
                else if (hit.Type == DataGridViewHitTestType.None && MultiSelect && Rows.GetRowCount(DataGridViewElementStates.Visible) > 0 && e.Y > ColumnHeadersHeight)
                {
                    int last = Rows.GetLastRow(DataGridViewElementStates.Visible), foot = Bottom_(last); if (e.Y >= foot) { Focus(); bandFrom = last; swallow = true; return; }
                }
            }
            base.OnMouseDown(e);
        }

        int Bottom_(int row) { var r = GetRowDisplayRectangle(row, true); return r.Height == 0 ? 0 : r.Bottom; }
        // The row at a height, the nearest one when the mouse is above or below the rows.
        int RowAt(int y)
        {
            int first = FirstDisplayedScrollingRowIndex; if (first < 0) return -1; int last = first;
            for (int i = first; i >= 0 && i < Rows.Count; i = Rows.GetNextRow(i, DataGridViewElementStates.Visible)) { var r = GetRowDisplayRectangle(i, true); if (r.Height == 0) break; last = i; if (y < r.Bottom) return i; }
            return last;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (swallow && bandFrom < 0) return;
            if (bandFrom >= 0)
            {
                if (!Held(e)) { bandFrom = -1; return; } bool above = e.Y < Bottom_(bandFrom); int to = above ? RowAt(e.Y) : -1; if (to == bandTo) return; bandTo = to; ClearSelection();
                if (to >= 0) { int c = Columns.GetFirstColumn(DataGridViewElementStates.Visible).Index; CurrentCell = Rows[to].Cells[c]; for (int i = to; i <= bandFrom; i++) if (Rows[i].Visible) Rows[i].Selected = true; if (to > 0 && to == FirstDisplayedScrollingRowIndex) FirstDisplayedScrollingRowIndex = Math.Max(0, Rows.GetPreviousRow(to, DataGridViewElementStates.Visible)); }
                return;
            }
            base.OnMouseMove(e); if (swipeFrom >= 0 && Held(e)) Swipe(RowAt(e.Y));
        }
        static bool Held(MouseEventArgs e) { return e.Button == MouseButtons.Left || Program.Testing; }   // the self-test moves no real mouse

        void Swipe(int to)
        {
            if (to < 0 || to == swipeTo && !swiping || to == swipeTo) return; var b = Box; if (b == null) return; swiping = true; swipeTo = to; int lo = Math.Min(swipeFrom, to), hi = Math.Max(swipeFrom, to); EndEdit();
            foreach (var r in before.Keys.Where(r => r.Index < lo || r.Index > hi).ToList()) { Put(r, b.Index, before[r]); before.Remove(r); }   // the mouse went back again
            for (int i = lo; i <= hi; i++) { var r = Rows[i]; if (!CanTick(r, b.Index)) continue; if (!before.ContainsKey(r)) before[r] = On(r, b.Index); Put(r, b.Index, swipeOn); }
            if (CurrentCell != null && CurrentCell.ColumnIndex == b.Index) RefreshEdit();
        }

        // A click that was taken care of above isn't one for the cell as well.
        protected override void OnMouseClick(MouseEventArgs e) { if (!swallow) base.OnMouseClick(e); }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { if (!swallow) base.OnMouseDoubleClick(e); }
        protected override void OnDoubleClick(EventArgs e) { if (!swallow) base.OnDoubleClick(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (swallow) { swallow = false; bandFrom = bandTo = -1; return; }
            base.OnMouseUp(e); if (swiping) { var b = Box; int lo = Math.Min(swipeFrom, swipeTo), hi = Math.Max(swipeFrom, swipeTo); EndEdit(); for (int i = lo; i <= hi && i < Rows.Count; i++) if (b != null && CanTick(Rows[i], b.Index)) Put(Rows[i], b.Index, swipeOn); if (CurrentCell != null && b != null && CurrentCell.ColumnIndex == b.Index) RefreshEdit(); }
            if (swiping && MultiSelect && swipeTo >= 0 && swipeTo < Rows.Count) { ClearSelection(); Rows[swipeTo].Selected = true; }   // only the boxes were meant: the next click on one of them counts for that one alone
            swipeFrom = swipeTo = -1; swiping = false; before.Clear();
        }

        // Space ticks everything that's picked, whichever column the cursor is in.
        protected override bool ProcessDataGridViewKey(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space && e.Modifiers == Keys.None && HasBoxes && SelectedRows.Count > 0 && TickPicked(null, SelectedRows.Count == 1 ? SelectedRows[0] : null) > 0) return true;
            return base.ProcessDataGridViewKey(e);
        }

        // A list without a menu of its own gets a small one.
        protected override void OnCellMouseClick(DataGridViewCellMouseEventArgs e)
        {
            base.OnCellMouseClick(e); if (e.Button != MouseButtons.Right || e.RowIndex < 0 || Lookup.Shown != null || ContextMenuStrip != null) return; if (!Rows[e.RowIndex].Selected) { ClearSelection(); Rows[e.RowIndex].Selected = true; }
            var m = Lookup.NewMenu(); More(m); m.Closed += (s, x) => { if (Lookup.Shown == m) Lookup.Shown = null; if (IsHandleCreated) BeginInvoke(new Action(m.Dispose)); }; Lookup.Shown = m; var rc = GetCellDisplayRectangle(Math.Max(0, e.ColumnIndex), e.RowIndex, false); m.Show(this, new Point(rc.X + e.X, rc.Y + e.Y));
        }

        // What can be done with the picked rows as a whole, for the right-click menus.
        internal void More(ContextMenuStrip m)
        {
            int n = SelectedRows.Count; if (n == 0) return;
            if (HasBoxes) { Lookup.Add(m, n == 1 ? L.T("Tick it") : L.F("Tick the {0} selected", n), () => TickPicked(true), false); Lookup.Add(m, n == 1 ? L.T("Take its tick off") : L.F("Untick the {0} selected", n), () => TickPicked(false), false); }
            Lookup.Add(m, n == 1 ? L.T("Copy this row") : L.F("Copy the {0} selected rows", n), () => Lookup.Copy(Rows_()), false); if (RowCount > 1 && MultiSelect && n < Rows.GetRowCount(DataGridViewElementStates.Visible)) Lookup.Add(m, L.T("Select all"), SelectAll, false); Lookup.Add(m, L.T("Save this list…"), () => SaveList.Ask(this), false);
        }

        // The picked rows as text, one line each, with what the list shows.
        internal string Rows_()
        {
            return string.Join("\r\n", SelectedRows.Cast<DataGridViewRow>().Where(r => r.Visible).OrderBy(r => r.Index).Select(r => string.Join("\t", Columns.Cast<DataGridViewColumn>().Where(c => Shows(c) && c is DataGridViewTextBoxColumn).OrderBy(c => c.DisplayIndex).Select(c => Text_(r, c)).Where(s => s.Length > 0))));
        }
    }
}
