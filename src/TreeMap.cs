using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace PCTuner
{
    // A map of a folder: each sub-folder is a box sized by how much space it takes (squarified treemap).
    // Click selects it in the list, double-click opens it.
    class TreeMap : Control
    {
        class Box { public DirNode Node; public long Size; public string Name; public RectangleF R; public int Color; }

        readonly List<Box> boxes = new List<Box>();
        readonly ToolTip tip = new ToolTip();
        DirNode folder;
        Box hover;
        public DirNode Selected;
        public event Action<DirNode> Picked, Opened;

        static readonly Color[] Dark =
        {
            Color.FromArgb(46, 104, 196), Color.FromArgb(34, 140, 124), Color.FromArgb(124, 86, 186), Color.FromArgb(186, 112, 40),
            Color.FromArgb(60, 132, 70), Color.FromArgb(176, 70, 98), Color.FromArgb(80, 98, 164), Color.FromArgb(140, 130, 52)
        };
        static readonly Color[] LightPal =
        {
            Color.FromArgb(126, 172, 238), Color.FromArgb(112, 196, 178), Color.FromArgb(186, 160, 230), Color.FromArgb(238, 182, 124),
            Color.FromArgb(142, 200, 142), Color.FromArgb(232, 150, 170), Color.FromArgb(152, 166, 220), Color.FromArgb(212, 200, 120)
        };

        public TreeMap()
        {
            AccessibleName = L.T("Drive map"); AccessibleRole = AccessibleRole.Graphic;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel; Font = Theme.Base;
        }

        public void Show(DirNode n)
        {
            folder = n; Selected = null; hover = null;
            Relayout();
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }

        void Relayout()
        {
            boxes.Clear();
            if (folder == null || folder.Size <= 0) return;
            var items = folder.Children.Where(c => c.Size > 0).OrderByDescending(c => c.Size).Take(80)
                .Select((c, i) => new Box { Node = c, Size = c.Size, Name = c.Name, Color = i }).ToList();
            if (folder.OwnFiles > 0) items.Add(new Box { Node = null, Size = folder.OwnFiles, Name = "(files here)", Color = -1 });
            long rest = folder.Size - items.Sum(b => b.Size);
            if (rest > folder.Size / 200) items.Add(new Box { Node = null, Size = rest, Name = "(smaller folders)", Color = -1 });
            items = items.OrderByDescending(b => b.Size).ToList();
            var area = new RectangleF(1, 1, Math.Max(1, Width - 2), Math.Max(1, Height - 2));
            double total = items.Sum(b => (double)b.Size), scale = area.Width * area.Height / total;
            var v = items.Select(b => b.Size * scale).ToList();
            Squarify(v, area, items);
            boxes.AddRange(items);
        }

        static double Worst(List<double> v, int i, int j, double sum, double side)
        {
            double s2 = side * side, sum2 = sum * sum;
            return Math.Max(s2 * v[i] / sum2, sum2 / (s2 * v[j]));
        }

        static void Squarify(List<double> v, RectangleF r, List<Box> outBoxes)
        {
            int i = 0, n = v.Count;
            while (i < n)
            {
                double side = Math.Min(r.Width, r.Height), sum = 0, best = double.MaxValue;
                int j = i;
                while (j < n)
                {
                    double s = sum + v[j], w = Worst(v, i, j, s, side);
                    if (w > best) break;
                    best = w; sum = s; j++;
                }
                if (r.Width >= r.Height)
                {
                    float w = (float)(sum / r.Height), y = r.Y;
                    for (int k = i; k < j; k++) { float h = (float)(v[k] / w); outBoxes[k].R = new RectangleF(r.X, y, w, h); y += h; }
                    r = new RectangleF(r.X + w, r.Y, Math.Max(0, r.Width - w), r.Height);
                }
                else
                {
                    float h = (float)(sum / r.Width), x = r.X;
                    for (int k = i; k < j; k++) { float w = (float)(v[k] / h); outBoxes[k].R = new RectangleF(x, r.Y, w, h); x += w; }
                    r = new RectangleF(r.X, r.Y + h, r.Width, Math.Max(0, r.Height - h));
                }
                i = j;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Panel);
            if (boxes.Count == 0)
            {
                TextRenderer.DrawText(g, L.T("A map of the folder shows here after a scan: bigger box = more space."), Font, ClientRectangle, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }
            var pal = Theme.Light ? LightPal : Dark;
            Color text = Theme.Light ? Color.FromArgb(20, 24, 32) : Color.White;
            foreach (var b in boxes)
            {
                var r = Rectangle.Round(b.R);
                r.Inflate(-1, -1);
                if (r.Width <= 0 || r.Height <= 0) continue;
                Color c = b.Color < 0 ? Theme.Panel2 : pal[b.Color % pal.Length];
                if (b == hover) c = ControlPaint.Light(c, 0.25f);
                using (var br = new SolidBrush(c)) g.FillRectangle(br, r);
                if (b.Node != null && b.Node == Selected)
                    using (var p = new Pen(Theme.Text, 2)) g.DrawRectangle(p, r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
                if (r.Width >= Ui.S(56) && r.Height >= Ui.S(20))
                {
                    var tr = new Rectangle(r.X + Ui.S(5), r.Y + Ui.S(3), r.Width - Ui.S(8), r.Height - Ui.S(4));
                    string label = b.Name + (r.Height >= Ui.S(38) ? "\n" + Util.Size(b.Size) : "  " + Util.Size(b.Size));
                    TextRenderer.DrawText(g, label, Font, tr, b.Color < 0 ? Theme.Muted : text, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.WordBreak);
                }
            }
        }

        Box At(Point p) { return boxes.FirstOrDefault(b => b.R.Contains(p)); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var b = At(e.Location);
            if (b == hover) return;
            hover = b;
            Cursor = b != null && b.Node != null ? Cursors.Hand : Cursors.Default;
            tip.SetToolTip(this, b == null ? "" : b.Name + " — " + Util.Size(b.Size) + (folder != null && folder.Size > 0 ? " (" + (100.0 * b.Size / folder.Size).ToString("0") + "%)" : "") + (b.Node != null && b.Node.Children.Count > 0 ? "\n" + L.T("Double-click to open") : ""));
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = null; Invalidate(); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            var b = At(e.Location);
            if (b == null || b.Node == null) return;
            Selected = b.Node; Invalidate();
            if (Picked != null) Picked(b.Node);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            var b = At(e.Location);
            if (b != null && b.Node != null && Opened != null) Opened(b.Node);
        }
    }
}
