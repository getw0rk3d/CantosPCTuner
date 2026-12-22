using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // The checks added with 2.7 (see TESTING.md).
    static partial class SelfTest
    {
        static double Contrast(Color a, Color b) { return Theme.Contrast(a, b); }

        // Everything in a window whose text can't be read in the current theme, switched on or off.
        internal static List<string> Unreadable(Control root)
        {
            var bad = new List<string>();
            foreach (var c in Inner(root).Where(x => x.Visible))
            {
                if (c is CheckBox && !(c is ThemedCheck) || c is RadioButton && !(c is ThemedRadio) || c is ComboBox && !(c is ThemedCombo) || c is ProgressBar && !(c is ThinBar)) bad.Add(c.GetType().Name + " \"" + c.Text + "\" is drawn by Windows");
                if (c is Label && !c.Enabled && c.Text.Length > 0) bad.Add("the switched-off text \"" + c.Text + "\"");
                if (!(c is Label || c is ButtonBase || c is TextBox || c is ComboBox) || c.Text.Length == 0 && !(c is ComboBox)) continue;
                var back = c.BackColor; for (var p = c.Parent; back.A < 255 && p != null; p = p.Parent) back = p.BackColor;
                var link = c as LinkLabel; double is_ = Contrast(link != null ? link.LinkColor : c.ForeColor, back);
                if (is_ < 3) bad.Add(c.GetType().Name + " \"" + (c.Text.Length > 40 ? c.Text.Substring(0, 40) : c.Text) + "\": " + is_.ToString("0.0"));
            }
            return bad;
        }

        // The strongest contrast really drawn in a part of a control.
        static double Drawn(Control c, Func<Rectangle, Rectangle> part)
        {
            using (var bmp = new Bitmap(c.Width, c.Height))
            {
                c.DrawToBitmap(bmp, new Rectangle(0, 0, c.Width, c.Height));
                var r = part(new Rectangle(0, 0, c.Width, c.Height)); double best = 0; var count = new Dictionary<int, int>();
                for (int y = r.Top; y < r.Bottom; y++) for (int x = r.Left; x < r.Right; x++) { int v = bmp.GetPixel(x, y).ToArgb(), n; count.TryGetValue(v, out n); count[v] = n + 1; }
                var back = Color.FromArgb(count.OrderByDescending(k => k.Value).First().Key);
                foreach (var k in count.Keys) best = Math.Max(best, Contrast(Color.FromArgb(k), back));
                return best;
            }
        }

        // 93. Text that can be read when it's switched off, and the hint in an empty search box. Before 2.7 both were almost black.
        static void ReadableChecks()
        {
            using (var f = new Form { BackColor = Theme.Bg, ForeColor = Theme.Text, Font = Theme.Base, StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), ShowInTaskbar = false, Size = new Size(Ui.S(500), Ui.S(400)) })
            {
                Func<string, bool, Control> tick = (t, on) => Ui.Chk(t, on);
                var all = new List<Control> { tick("Clean junk (2.31 GB)", true), tick("Make a restore point first", false), new ThemedRadio { Text = "Cloudflare", AutoSize = true, BackColor = Theme.Bg, ForeColor = Theme.Text, Checked = true, UseMnemonic = false }, Ui.Btn("Tune up", null, true), Ui.SearchBox("Find a tool (Ctrl+F)", 190), Ui.Combo(200) };
                int y = 0; foreach (var c in all) { c.Location = new Point(Ui.S(8), y); f.Controls.Add(c); y += Ui.S(44); }
                var cb = (ComboBox)all[5]; cb.Items.Add("After some time"); cb.SelectedIndex = 0;
                f.Show(); Finish(Task.Delay(60));
                Func<Rectangle, Rectangle> words = r => new Rectangle(r.X + Ui.S(24), r.Y, r.Width - Ui.S(24), r.Height), inside = r => Rectangle.Inflate(r, -4, -4), left = r => new Rectangle(4, 4, Math.Max(1, r.Width - Ui.S(40)), r.Height - 8);
                Func<string> look = () => string.Join(", ", all.Select((c, i) => Drawn(c, i < 3 ? words : i == 5 ? left : inside)).Select(v => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)));
                Func<double> least = () => all.Select((c, i) => Drawn(c, i < 3 ? words : i == 5 ? left : inside)).Min();
                double a = least(); string sa = look();
                foreach (var c in all.Where(c => !(c is TextBox))) c.Enabled = false; Finish(Task.Delay(30));
                double b = least();
                Check("dark text: tick boxes, choices, buttons, search and lists can be read, switched on (" + sa + ") and off (" + look() + ")", a >= 3.4 && b >= 4);
                var box = (CueBox)all[4]; box.Text = "x"; Finish(Task.Delay(20)); double typed = Drawn(box, r => new Rectangle(r.Width / 2, 4, r.Width / 2 - 6, r.Height - 8));
                Check("search box: the hint goes when something is typed, and a screen reader knows it", typed < 1.2 && box.AccessibleName == box.Cue && box.Cue.Length > 0);
                f.Close();
            }
        }
    }
}
