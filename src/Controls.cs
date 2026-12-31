using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PCTuner
{
    // Tick boxes, round choices, drop-downs, search boxes and progress bars in the app's own colours. Windows draws the
    // text of a switched-off one, and the hint in an empty search box, almost black: unreadable on the dark theme.
    static class Skin
    {
        internal const TextFormatFlags Words = TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.VerticalCenter;

        internal static int Box { get { return Ui.S(15); } }

        // As wide as its text plus the box. With a widest size set, the text goes on to a second line.
        internal static Size Fit(Control c, bool wrap)
        {
            int left = Box + Ui.S(7), most = c.MaximumSize.Width > 0 ? c.MaximumSize.Width - left - c.Padding.Horizontal : int.MaxValue;
            var t = TextRenderer.MeasureText(c.Text.Length == 0 ? " " : c.Text, c.Font, new Size(Math.Max(1, most), int.MaxValue), Words | (wrap ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine));
            return new Size(left + t.Width + c.Padding.Horizontal, Math.Max(t.Height, Box + Ui.S(2)) + c.Padding.Vertical);
        }

        internal static Rectangle BoxAt(Control c)
        {
            int line = TextRenderer.MeasureText("X", c.Font, Size.Empty, Words).Height, b = Box;
            int y = c.Height > line * 3 / 2 && c.MaximumSize.Width > 0 ? Math.Max(0, (line - b) / 2) : (c.Height - b) / 2;   // beside the first line of a long text
            return new Rectangle(c.Padding.Left, Math.Max(0, y), b, b);
        }

        internal static void Text(Graphics g, Control c, bool wrap)
        {
            int left = c.Padding.Left + Box + Ui.S(7);
            var r = new Rectangle(left, 0, Math.Max(1, c.Width - left), c.Height);
            TextRenderer.DrawText(g, c.Text, c.Font, r, c.Enabled ? c.ForeColor : Theme.Muted, Words | (wrap ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis));
        }

        internal static void Focus(Graphics g, Control c)
        {
            using (var p = new Pen(Theme.Muted) { DashStyle = DashStyle.Dot })
            {
                int left = c.Padding.Left + Box + Ui.S(5);
                g.SmoothingMode = SmoothingMode.None;
                g.DrawRectangle(p, left, 0, Math.Max(1, c.Width - left - 1), c.Height - 1);
            }
        }

        internal static GraphicsPath Round(Rectangle r, int d)
        {
            var p = new GraphicsPath(); d = Math.Max(1, d * 2);
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // The colours of a box: its edge, its inside and its tick.
        internal static void Colors(bool enabled, bool on, bool hover, out Color edge, out Color fill, out Color tick)
        {
            if (!enabled) { edge = Theme.Muted; fill = on ? Theme.Panel2 : Color.Transparent; tick = Theme.Muted; }
            else if (on) { edge = fill = hover ? Theme.AccentHover : Theme.Accent; tick = Color.White; }
            else { edge = hover ? Theme.Accent : Theme.Muted; fill = Theme.Panel2; tick = Theme.Text; }
        }
    }

    class ThemedCheck : CheckBox
    {
        bool hover;

        public ThemedCheck() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }

        public override Size GetPreferredSize(Size proposed) { return Skin.Fit(this, MaximumSize.Width > 0); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; base.OnMouseLeave(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            var b = Skin.BoxAt(this);
            Color edge, fill, tick;
            Skin.Colors(Enabled, CheckState != CheckState.Unchecked, hover, out edge, out fill, out tick);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Skin.Round(new Rectangle(b.X, b.Y, b.Width - 1, b.Height - 1), Ui.S(3)))
            {
                if (fill.A > 0) using (var br = new SolidBrush(fill)) g.FillPath(br, path);
                using (var p = new Pen(edge)) g.DrawPath(p, path);
            }
            using (var p = new Pen(tick, Math.Max(1.6f, Ui.S(2) * 0.9f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                if (CheckState == CheckState.Checked)
                    g.DrawLines(p, new[] { new PointF(b.X + b.Width * 0.24f, b.Y + b.Height * 0.50f), new PointF(b.X + b.Width * 0.42f, b.Y + b.Height * 0.68f), new PointF(b.X + b.Width * 0.74f, b.Y + b.Height * 0.30f) });
                else if (CheckState == CheckState.Indeterminate)
                    g.DrawLine(p, b.X + b.Width * 0.27f, b.Y + b.Height * 0.48f, b.X + b.Width * 0.70f, b.Y + b.Height * 0.48f);
            }
            Skin.Text(g, this, MaximumSize.Width > 0);
            if (Focused && ShowFocusCues) Skin.Focus(g, this);
        }
    }

    class ThemedRadio : RadioButton
    {
        bool hover;

        public ThemedRadio() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }

        public override Size GetPreferredSize(Size proposed) { return Skin.Fit(this, MaximumSize.Width > 0); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; base.OnMouseLeave(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            var b = Skin.BoxAt(this);
            Color edge, fill, dot;
            Skin.Colors(Enabled, Checked, hover, out edge, out fill, out dot);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (fill.A > 0) using (var br = new SolidBrush(fill)) g.FillEllipse(br, b.X, b.Y, b.Width - 1, b.Height - 1);
            using (var p = new Pen(edge)) g.DrawEllipse(p, b.X, b.Y, b.Width - 1, b.Height - 1);
            if (Checked)
            {
                float d = (b.Width - 1) * 0.42f;
                using (var br = new SolidBrush(dot)) g.FillEllipse(br, b.X + (b.Width - 1 - d) / 2, b.Y + (b.Height - 1 - d) / 2, d, d);
            }
            Skin.Text(g, this, MaximumSize.Width > 0);
            if (Focused && ShowFocusCues) Skin.Focus(g, this);
        }
    }

    // A text box with a hint while it's empty. Windows' own hint has a fixed grey that can't be read on the dark theme.
    class CueBox : TextBox
    {
        readonly string cue;

        public CueBox(string cue) { this.cue = cue; }
        internal string Cue { get { return cue; } }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0x000F && m.Msg != 0x0318) return;   // WM_PAINT, WM_PRINTCLIENT
            if (TextLength > 0 || cue.Length == 0) return;
            if (m.Msg == 0x0318) Hint(new Paper { Dc = m.WParam });   // a picture of the window: Windows already moved the start to inside the edge
            else using (var g = CreateGraphics()) Hint(g);
        }

        class Paper : IDeviceContext { public IntPtr Dc; public IntPtr GetHdc() { return Dc; } public void ReleaseHdc() { } public void Dispose() { } }

        void Hint(IDeviceContext g)
        {
            TextRenderer.DrawText(g, cue, Font, new Rectangle(Ui.S(3), 1, ClientSize.Width - Ui.S(4), ClientSize.Height - 2), Theme.Muted, BackColor,
                TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }

    // A drop-down whose edge and arrow follow the theme too (Windows draws them white).
    class ThemedCombo : ComboBox
    {
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        // The open list is as wide as its longest line, and the box itself as wide as what's chosen, as far as its row has the room.
        void Room()
        {
            if (Items.Count == 0) return; int most = 0, arrow = SystemInformation.VerticalScrollBarWidth; for (int i = 0; i < Items.Count && i < 500; i++) most = Math.Max(most, PCTuner.Words.Wide(GetItemText(Items[i]), Font));
            int open = Math.Max(Width, most + Ui.S(6) + (Items.Count > MaxDropDownItems ? arrow : 0)); if (DropDownWidth != open) DropDownWidth = open;
            var row = Parent as FlowLayoutPanel; if (row == null || Dock != DockStyle.None) return; int room = row.Dock == DockStyle.None && row.AutoSize ? (row.MaximumSize.Width > 0 ? row.MaximumSize.Width : row.Parent == null ? 0 : row.Parent.ClientSize.Width - row.Left) : row.ClientSize.Width;
            int need = Math.Min(PCTuner.Words.Wide(Text, Font) + arrow + Ui.S(8), room - row.Padding.Horizontal - Margin.Horizontal); if (need > Width) Width = need;
        }
        protected override void OnSelectedIndexChanged(EventArgs e) { Room(); base.OnSelectedIndexChanged(e); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Room(); }
        protected override void OnParentChanged(EventArgs e) { base.OnParentChanged(e); var row = Parent as FlowLayoutPanel; if (row != null) row.SizeChanged += (s, x) => { if (!IsDisposed && Parent == row) Room(); }; }
        protected override void OnDropDown(EventArgs e) { Room(); base.OnDropDown(e); }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x000F) using (var g = CreateGraphics()) Edge(g);
            else if (m.Msg == 0x0317 || m.Msg == 0x0318) using (var g = Graphics.FromHdc(m.WParam)) Edge(g);   // WM_PRINT, WM_PRINTCLIENT
        }

        void Edge(Graphics g)
        {
            int w = SystemInformation.VerticalScrollBarWidth + Ui.S(1);
            using (var b = new SolidBrush(Theme.Panel2)) g.FillRectangle(b, Width - w - 1, 1, w, Height - 2);
            using (var p = new Pen(Theme.Panel2)) g.DrawRectangle(p, 1, 1, Width - 3, Height - 3);   // Windows' own white line
            using (var p = new Pen(Focused && Enabled ? Theme.Accent : Theme.Light ? Color.FromArgb(178, 184, 196) : Color.FromArgb(92, 96, 112))) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float x = Width - w / 2f - 1, y = Height / 2f, s = Ui.S(4);
            using (var p = new Pen(Enabled ? Theme.Text : Theme.Muted, Math.Max(1.4f, Ui.S(1) * 1.3f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(p, new[] { new PointF(x - s, y - s / 2), new PointF(x, y + s / 2), new PointF(x + s, y - s / 2) });
        }
    }

    // A thin progress bar in the theme's colours: with a value, or moving while it isn't known how long it takes.
    class ThinBar : ProgressBar
    {
        readonly Timer step = new Timer { Interval = 30 };
        float at;

        public ThinBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            step.Tick += (s, e) => { at = (at + 0.018f) % 1.3f; Invalidate(); };
        }

        void Run() { step.Enabled = Visible && Style == ProgressBarStyle.Marquee && IsHandleCreated; }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); Run(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Run(); }
        protected override void OnStyleChanged(EventArgs e) { base.OnStyleChanged(e); Run(); }
        protected override void Dispose(bool all) { if (all) step.Dispose(); base.Dispose(all); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var b = new SolidBrush(Theme.Panel2)) g.FillRectangle(b, ClientRectangle);
            using (var b = new SolidBrush(Theme.Accent))
            {
                if (Style == ProgressBarStyle.Marquee) { Run(); g.FillRectangle(b, (at - 0.3f) * Width, 0, Width * 0.3f, Height); }
                else if (Maximum > Minimum) g.FillRectangle(b, 0, 0, Width * (float)(Value - Minimum) / (Maximum - Minimum), Height);
            }
        }
    }
}
