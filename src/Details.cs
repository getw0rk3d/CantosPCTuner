using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // The panel beside a list: everything about the selected row in full (columns cut off with "…" included),
    // what the column means, what the file says about itself, and buttons to search for it online or open its folder.
    // It sits beside every list that has the right-click menu, and steps aside when the window is too narrow for both.
    class DetailsPane : Panel
    {
        static readonly List<DetailsPane> all = new List<DetailsPane>();
        readonly DataGridView grid;
        readonly Func<DataGridViewRow, Lookup.Item> pick;
        readonly Panel card;
        readonly FlowLayoutPanel flow;
        bool pending;
        int ver, builtWidth;

        public DetailsPane(DataGridView g, Func<DataGridViewRow, Lookup.Item> p)
        {
            grid = g; pick = p;
            Dock = DockStyle.Right; Width = Ui.S(250); BackColor = Theme.Bg; Padding = new Padding(Ui.S(10), 0, 0, 0);
            card = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Panel, AutoScroll = true, Padding = new Padding(Ui.S(14), Ui.S(12), Ui.S(8), Ui.S(12)) };
            Ui.DarkScroll(card);
            flow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Location = new Point(Ui.S(14), Ui.S(12)), Margin = new Padding(0) };
            card.Controls.Add(flow);
            Controls.Add(card);
            AccessibleName = L.T("Details");
            all.Add(this);
            Disposed += (s, e) => all.Remove(this);   // lists in windows that close (uninstall leftovers)
            g.SelectionChanged += (s, e) => Later();
            g.DataBindingComplete += (s, e) => Later();
            ParentChanged += (s, e) => { if (Parent != null) { Parent.Resize += (s2, e2) => Fit(); Fit(); } };
            VisibleChanged += (s, e) => { if (Visible) Later(); };
            Resize += (s, e) => { if (Width != builtWidth) Later(); };   // a new display scale: the text wraps again
            Fill();
        }

        int TextWidth { get { return Width - Padding.Horizontal - card.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - Ui.S(4); } }

        // Settings → Look switched it on or off.
        public static void ApplyAll() { foreach (var d in all) d.Fit(); }
        public static void Refresh(DataGridView g) { foreach (var d in all.Where(d => d.grid == g).ToList()) d.Later(); }
        internal static string Shown(DataGridView g) { var d = all.FirstOrDefault(x => x.grid == g); return d == null || d.flow.Controls.Count == 0 ? null : d.flow.Controls[0].Text; }   // the self-test reads it

        // Shown when it's on and the list keeps at least 780 px beside it (so at the window's opening size and wider).
        void Fit()
        {
            bool show = Settings.Details && Parent != null && Parent.ClientSize.Width >= Ui.S(780) + Width;
            Visible = show;   // always set: on a page that isn't open, Visible reads false whatever the panel's own setting is
        }

        // A list being filled changes the selection many times; the panel is redrawn once afterwards.
        void Later()
        {
            if (pending || !Visible || !IsHandleCreated) return;
            pending = true;
            BeginInvoke(new Action(() => { pending = false; Fill(); }));
        }

        void Fill()
        {
            ver++;
            builtWidth = Width;
            var row = grid.CurrentRow ?? (Ui.OneRow(grid));
            if (row != null && !row.Visible) row = null;   // hidden by the search box
            flow.SuspendLayout();
            var old = new List<Control>();
            foreach (Control c in flow.Controls) old.Add(c);
            flow.Controls.Clear();
            foreach (var c in old) c.Dispose();
            if (row == null || row.Index < 0)
            {
                Add(L.T("Details"), Theme.Head, Theme.Text, 0);
                Add(L.T("Select a row to see everything about it here: the full name and path, what it is, and buttons to search for it online or open its folder."), Theme.Base, Theme.Muted, 6);
                Add(L.T("Drag over the rows to pick several at once; a right-click shows what you can do with them."), Theme.Base, Theme.Muted, 8);
                flow.ResumeLayout();
                return;
            }
            Lookup.Item it = null;
            try { it = pick(row); } catch (Exception ex) { Util.Log("Details: " + ex.Message); }
            string term = it == null ? null : Lookup.Term(it);
            string title = it == null ? null : Lookup.Clean(it.Name) ?? term;
            var shown = new List<Tuple<string, string, string>>();   // header, text, what the column means
            foreach (DataGridViewColumn col in grid.Columns)
            {
                if (!WordGrid.Shows(col) || col is DataGridViewCheckBoxColumn || col is DataGridViewImageColumn) continue;
                string v = CellText(row, col);
                if (v == null) continue;
                if (title == null) { title = v; continue; }
                if (v == title) continue;
                shown.Add(Tuple.Create(col.HeaderText, v, col.ToolTipText));
            }
            if (selectedCount() > 1) Add(L.F("{0} selected. This is the one with the cursor:", selectedCount()), Theme.Base, Theme.Muted, 0);
            Add(title ?? "—", Theme.Head, Theme.Text, 0);
            foreach (var f in shown)
            {
                Add(f.Item1, Theme.Base, Theme.Muted, 10);
                Add(f.Item2, Theme.Bold, Theme.Text, 1);
                if (!string.IsNullOrEmpty(f.Item3)) Add(f.Item3, Theme.Base, Theme.Muted, 2);
            }
            string path = it == null ? null : it.Path;
            bool file = false, dir = false;
            try { file = !string.IsNullOrEmpty(path) && File.Exists(path); dir = !file && !string.IsNullOrEmpty(path) && Directory.Exists(path); } catch { }
            if (file || dir)
            {
                Add(L.T(file ? "File" : "Folder"), Theme.Base, Theme.Muted, 10);
                Add(path, Theme.Base, Theme.Text, 1);
            }
            var bar = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(14), 0, 0) };
            if (term != null) Button(bar, "Search online", () => Lookup.Search(it), true);
            if (file || dir)
            {
                Button(bar, "Open file location", () => Util.ShowInExplorer(path), false);
                Button(bar, "Properties", () => Lookup.Properties(this, path), false);
                Button(bar, "Copy path", () => Lookup.Copy(path), false);
            }
            if (bar.Controls.Count > 0) flow.Controls.Add(bar); else bar.Dispose();
            flow.ResumeLayout();
            card.AutoScrollPosition = Point.Empty;
            if (file) ReadFile(path, ver, bar);
        }

        int selectedCount() { return grid.SelectedRows.Count; }

        // What the cell shows, as the list draws it (dates formatted, words translated). Empty cells are left out.
        static string CellText(DataGridViewRow row, DataGridViewColumn col)
        {
            object v;
            try { v = row.Cells[col.Index].FormattedValue; } catch { return null; }
            var s = v as string;
            if (s != null && (col.Tag as string) == "tr") s = L.T(s);
            if (s == null) return null;
            s = s.Trim();
            return s.Length == 0 || s == "—" || s == "-" ? null : s;
        }

        // What the program file says about itself (read in the background: a file on a slow drive mustn't stall the list).
        void ReadFile(string path, int v, Control before)
        {
            Task.Run(() =>
            {
                var lines = new List<Tuple<string, string>>();
                try
                {
                    var fv = FileVersionInfo.GetVersionInfo(path);
                    Line(lines, "Description", fv.FileDescription);
                    Line(lines, "Product", fv.ProductName);
                    Line(lines, "Company", fv.CompanyName);
                    Line(lines, "File version", fv.FileVersion);
                    var fi = new FileInfo(path);
                    Line(lines, "Size", Util.Size(fi.Length));
                    Line(lines, "Modified", fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm"));
                }
                catch (Exception ex) { Util.Log("Details: couldn't read " + Path.GetFileName(path) + ": " + ex.Message); }
                return lines;
            }).ContinueWith(t =>
            {
                if (IsDisposed || v != ver || t.Result.Count == 0) return;
                flow.SuspendLayout();
                int at = flow.Controls.IndexOf(before);
                var added = new List<Control>();
                added.Add(Make(L.T("What the file says about itself"), Theme.Bold, Theme.Text, 14));
                foreach (var l in t.Result) { added.Add(Make(l.Item1, Theme.Base, Theme.Muted, 6)); added.Add(Make(l.Item2, Theme.Base, Theme.Text, 0)); }
                foreach (var c in added) { flow.Controls.Add(c); if (at >= 0) flow.Controls.SetChildIndex(c, at++); }
                flow.ResumeLayout();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        static void Line(List<Tuple<string, string>> lines, string what, string v)
        {
            v = Lookup.Clean(v);
            if (v != null) lines.Add(Tuple.Create(L.T(what), v));
        }

        void Add(string text, Font f, Color c, int top) { flow.Controls.Add(Make(text, f, c, top)); }

        // Text is shown as it is (names and paths are never translated here; callers translate their own words).
        Label Make(string text, Font f, Color c, int top)
        {
            return new Label
            {
                UseMnemonic = false, Text = text, Font = f, ForeColor = c, AutoSize = true, BackColor = Color.Transparent,
                MaximumSize = new Size(TextWidth, 0), Margin = new Padding(0, Ui.S(top), 0, 0)
            };
        }

        // text: English (the button translates it).
        void Button(Control bar, string text, Action act, bool primary)
        {
            var b = Ui.Btn(text, (s, e) => { try { act(); } catch (Exception ex) { Util.Log("Details: " + ex.Message); } }, primary);
            b.AutoSize = false; b.Width = TextWidth; b.Margin = new Padding(0, 0, 0, Ui.S(6));
            // A long text (Spanish) takes a second line: the button grows with it.
            b.Height = Math.Max(b.MinimumSize.Height, TextRenderer.MeasureText(b.Text, b.Font, new Size(TextWidth - b.Padding.Horizontal - Ui.S(6), 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + Ui.S(14));
            bar.Controls.Add(b);
        }
    }
}
