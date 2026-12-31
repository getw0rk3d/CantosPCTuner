using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // The checks for tidy windows: every word in sight, nothing covered, and rows picked by dragging (see TESTING.md).
    static partial class SelfTest
    {
        static string Short(string s) { s = s.Replace("\r", " ").Replace("\n", " "); return s.Length > 60 ? s.Substring(0, 60) + "…" : s; }
        // Visible itself and in everything it sits in, up to the window that's looked at (a window kept off the screen counts as shown).
        static bool Seen(Control c, Control root) { for (; c != null && c != root; c = c.Parent) if (!c.Visible) return false; return true; }

        // The window checks of every version hand each window over here. The picture tools listen in as well.
        internal static Action<string, Form, List<string>> Looks;
        static void Look17(string name, Form f, List<string> bad) { var l = Cut(f); if (Looks != null) Looks(name, f, l); else bad.AddRange(l.Select(x => name + ": " + x)); }

        // Everything in a window that isn't in sight as a whole: words cut off, controls outside their box, controls on top of each other.
        internal static List<string> Cut(Control root, bool lists = true)
        {
            var bad = new List<string>();
            foreach (var c in Inner(root).Where(x => x.Visible && x.Width > 0 && x.Height > 0))
            {
                var sc = c as ScrollableControl; if (sc != null && sc.AutoScroll && sc.HorizontalScroll.Visible) bad.Add(c.GetType().Name + " scrolls sideways (" + sc.DisplayRectangle.Width + " in " + sc.ClientSize.Width + ")");
                string what = c.GetType().Name + " \"" + Short(c.Text.Length > 0 ? c.Text : c.AccessibleName ?? "") + "\""; var pad = c.Padding;
                if (c is Label && c.Text.Length > 0)
                {
                    var need = TextRenderer.MeasureText(c.Text, c.Font, new Size(Math.Max(1, c.Width - pad.Horizontal), int.MaxValue), TextFormatFlags.WordBreak | (((Label)c).UseMnemonic ? 0 : TextFormatFlags.NoPrefix) | (c.AutoSize ? 0 : TextFormatFlags.TextBoxControl));
                    if (need.Width - Ui.S(7) > c.Width - pad.Horizontal || need.Height > c.Height - pad.Vertical + 2) bad.Add(what + " needs " + need.Width + "x" + need.Height + ", has " + c.Width + "x" + c.Height);
                }
                else if (c is Button && c.Text.Length > 0)
                {
                    var need = TextRenderer.MeasureText(c.Text, c.Font, new Size(Math.Max(1, c.Width - 6), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                    if (need.Width > c.Width - 2 || need.Height > c.Height - 2) bad.Add(what + " needs " + need.Width + "x" + need.Height + ", has " + c.Width + "x" + c.Height);
                }
                else if (c is CheckBox || c is RadioButton)
                {
                    var need = c.GetPreferredSize(new Size(c.MaximumSize.Width > 0 ? c.MaximumSize.Width : c.Width, 0)); if (need.Width > c.Width + 1 || need.Height > c.Height + 1) bad.Add(what + " needs " + need + ", has " + c.Size);
                }
                else if (c is ComboBox)
                {
                    var b = (ComboBox)c; int widest = b.Items.Cast<object>().Select(o => TextRenderer.MeasureText(b.GetItemText(o), b.Font).Width).DefaultIfEmpty(0).Max(), now = TextRenderer.MeasureText(b.Text, b.Font).Width, room = b.Width - SystemInformation.VerticalScrollBarWidth - 4;
                    if (now > room) bad.Add(what + " shows " + now + " in " + room); else if (widest > Math.Max(b.DropDownWidth, b.Width) - 2) bad.Add(what + ": its longest choice needs " + widest + ", the list has " + b.DropDownWidth);
                }
                else if (c is TextBox && c is CueBox && c.Text.Length == 0)
                {
                    int cue = TextRenderer.MeasureText(((CueBox)c).Cue ?? "", c.Font).Width; if (cue > c.Width - 2) bad.Add(what + ": its hint \"" + ((CueBox)c).Cue + "\" needs " + cue + ", has " + c.Width);
                }
                else if (c is DataGridView && lists) bad.AddRange(CutCells((DataGridView)c));
                if (c.Parent == null || c == root) continue;
                // Outside the box it's in, unless that one scrolls up and down.
                bool words = c.Text.Length > 0 || c is ComboBox || c is TextBox || c is DataGridView; var r = c.Bounds;
                if (words) for (var p = c.Parent; p != null; p = p.Parent)
                {
                    if (p is DataGridView || p is TextBoxBase || p is ComboBox) break;
                    var s = p as ScrollableControl; bool scrolls = s != null && s.AutoScroll; var box = p.ClientRectangle;
                    if (r.Left < -1 || r.Right > box.Width + 1) { bad.Add(what + " sticks out sideways of " + p.GetType().Name + " (" + r.Left + ".." + r.Right + " of " + box.Width + ")"); break; }
                    if (!scrolls && (r.Top < -1 || r.Bottom > box.Height + 1)) { bad.Add(what + " sticks out of " + p.GetType().Name + " (" + r.Top + ".." + r.Bottom + " of " + box.Height + ")"); break; }
                    if (scrolls || p == root) break; r.Offset(p.Left, p.Top);
                }
            }
            // Controls on top of each other.
            foreach (var p in new[] { root }.Concat(Inner(root).Where(x => x.Visible)))
            {
                if (p is DataGridView || p is ComboBox || p is TextBoxBase) continue; var l = p.Controls.Cast<Control>().Where(x => x.Visible && x.Width > 2 && x.Height > 2 && !(x is ScrollBar)).ToList();
                for (int i = 0; i < l.Count; i++) for (int j = i + 1; j < l.Count; j++)
                {
                    var both = Rectangle.Intersect(l[i].Bounds, l[j].Bounds); if (both.Width < 3 || both.Height < 3) continue;
                    bad.Add(l[i].GetType().Name + " \"" + Short(l[i].Text) + "\" and " + l[j].GetType().Name + " \"" + Short(l[j].Text) + "\" are on top of each other by " + both.Width + "x" + both.Height + " in " + p.GetType().Name);
                }
            }
            return bad;
        }

        // Cells and column titles that don't show all their words, one line for each column.
        internal static List<string> CutCells(DataGridView g)
        {
            var bad = new List<string>(); string list = g.AccessibleName ?? (g.Columns.Count > 1 ? g.Columns[1].HeaderText : "list");
            foreach (DataGridViewColumn c in g.Columns)
            {
                if (!c.Visible) continue;
                var hs = g.ColumnHeadersDefaultCellStyle; int has = c.Width - hs.Padding.Horizontal; var hd = TextRenderer.MeasureText(c.HeaderText, hs.Font, new Size(Math.Max(1, has), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);   // a title may take two lines
                if (g.ColumnHeadersVisible && c.HeaderText.Length > 1 && (hd.Width - 4 > has || hd.Height > g.ColumnHeadersHeight)) bad.Add("list \"" + list + "\", title \"" + c.HeaderText + "\" needs " + hd.Width + "x" + hd.Height + ", has " + has + "x" + g.ColumnHeadersHeight);
                if (!(c is DataGridViewTextBoxColumn)) continue; int n = 0, all = 0; string worst = null; int most = 0;
                foreach (DataGridViewRow r in g.Rows)
                {
                    if (!r.Visible || all > 400) continue; string s = Convert.ToString(r.Cells[c.Index].FormattedValue); if ("tr".Equals(c.Tag)) s = L.T(s); if (s.Length == 0) continue; all++;
                    var st = r.Cells[c.Index].InheritedStyle; int room = c.Width - st.Padding.Horizontal - 1; int over;
                    if (st.WrapMode == DataGridViewTriState.True)
                    {
                        // Rows get their height when they come into sight. A word may only be torn apart when it's as long as a path.
                        over = r.Displayed && g.GetRowDisplayRectangle(r.Index, true).Height == r.Height ? Words.Measure(s, st.Font, room).Height - (r.Height - 1) : 0;
                        if (over <= 0) { var torn = s.Split(' ', '\n').FirstOrDefault(x => x.Length < 15 && Words.Wide(x, st.Font) > room + 1); if (torn != null) over = Words.Wide(torn, st.Font) - room; }
                    }
                    else over = TextRenderer.MeasureText(s, st.Font, new Size(int.MaxValue, 100), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width - 6 - room;
                    if (over > 0) { n++; if (over > most) { most = over; worst = s; } }
                }
                if (n > 0) bad.Add("list \"" + list + "\", column \"" + c.HeaderText + "\" (" + c.Width + " wide): " + n + " of " + all + " cut, by up to " + most + ": \"" + Short(worst) + "\"");
            }
            return bad;
        }
    }
}
