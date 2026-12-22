using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace PCTuner
{
    // Fills the screen with the same shape gliding along at the screen's full speed, at half and at a quarter of it. The
    // difference between the rows is what more pictures per second bring; a trail behind the shape is the screen being slow.
    class MotionTest : Form
    {
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Mode
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; public short Spec, Driver, Size, Extra; public int Fields, X, Y, Turned, Fixed; public short Color, Duplex, Yres, Tt, Collate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form; public short Log; public int Bits, Width, Height, Flags, Hz, A, B, C, D, E, F, G, H;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string device, int mode, ref Mode m);

        static readonly int[] Speeds = { 480, 960, 1440 };   // dots per second
        readonly int hz, best;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly List<double> gaps = new List<double>();
        Thread beat; volatile bool over; int queued; long frame; double last = -1, shown; int speed = 1; bool hint = true;

        // What the screen is set to, and the most it can do at the same size.
        internal static void Rates(string device, out int now, out int most)
        {
            var m = new Mode { Size = (short)Marshal.SizeOf(typeof(Mode)) }; now = most = 0;
            if (!EnumDisplaySettings(device, -1, ref m)) return;
            now = most = m.Hz; int w = m.Width, h = m.Height;
            for (int i = 0; i < 4000; i++)
            {
                var x = new Mode { Size = m.Size }; if (!EnumDisplaySettings(device, i, ref x)) break;
                if (x.Width == w && x.Height == h && x.Hz > most) most = x.Hz;
            }
        }

        // On the screen the window is on. Escape or a right-click ends it.
        public static void Open(IWin32Window owner) { var c = owner as Control; using (var t = new MotionTest(c == null ? Screen.PrimaryScreen : Screen.FromControl(c))) t.ShowDialog(owner); }

        internal MotionTest(Screen s)
        {
            Rates(s.DeviceName, out hz, out best);
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; Bounds = s.Bounds; ShowInTaskbar = false; BackColor = Color.FromArgb(38, 40, 48);
            Text = L.T("Motion test"); AccessibleName = Text;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            MouseClick += (o, e) => { if (e.Button == MouseButtons.Right) Close(); else Next(); };
            Shown += (o, e) => { Cursor.Hide(); beat = new Thread(Beat) { IsBackground = true, Priority = ThreadPriority.AboveNormal }; beat.Start(); };
            FormClosed += (o, e) => { over = true; Cursor.Show(); };
        }

        void Next() { speed = (speed + 1) % Speeds.Length; }
        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (k == Keys.Escape) { Close(); return true; }
            if (k == Keys.Space || k == Keys.Enter || k == Keys.Right) { Next(); return true; }
            if (k == Keys.H) { hint = !hint; Invalidate(); return true; }
            return base.ProcessCmdKey(ref m, k);
        }

        // One step per picture the screen shows.
        void Beat()
        {
            while (!over)
            {
                if (DwmFlush() != 0) Thread.Sleep(7);
                if (over || Interlocked.CompareExchange(ref queued, 1, 0) != 0) continue;
                try { BeginInvoke((Action)(() => { Interlocked.Exchange(ref queued, 0); if (!over) { Step(clock.Elapsed.TotalSeconds); } })); } catch (InvalidOperationException) { return; }
            }
        }

        int Lane { get { return Ui.S(120); } }
        Rectangle Row(int i) { int h = Lane + Ui.S(34), top = (Height - 3 * h) / 2; return new Rectangle(0, top + i * h, Width, h); }

        internal void Step(double t)
        {
            if (last >= 0) { gaps.Add(t - last); if (gaps.Count > 120) gaps.RemoveAt(0); }
            last = t; frame++;
            if (gaps.Count > 20 && frame % 30 == 0) { shown = Rate(gaps); Invalidate(new Rectangle(0, 0, Width, Ui.S(150))); }
            Invalidate(new Rectangle(0, Row(0).Top, Width, Row(2).Bottom - Row(0).Top)); Update();
        }

        // Pictures per second from the times between them: the middle one, so a hiccup doesn't count.
        internal static double Rate(List<double> gaps) { var l = new List<double>(gaps); l.Sort(); double m = l[l.Count / 2]; return m > 0 ? 1 / m : 0; }

        // Where a shape is: every row moves equally fast, but the second and third only move every 2nd and 4th picture.
        internal static float At(long frame, int every, double perFrame, int width, int size) { return (float)((frame / every * every * perFrame) % (width + size)) - size; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; double real = hz > 1 ? hz : 60, per = Speeds[speed] / real;
            using (var f = new Font("Segoe UI Semibold", 12f)) using (var white = new SolidBrush(Color.White)) using (var soft = new SolidBrush(Color.FromArgb(170, 176, 190)))
            {
                if (hint && e.ClipRectangle.Top < Ui.S(150))
                {
                    string now = L.F("This screen is set to {0} Hz", hz) + (shown > 0 ? ", " + L.F("and shows {0} pictures per second.", shown.ToString("0", L.Culture)) : ".") + (best > hz + 1 ? " " + L.F("It can do {0} Hz: Windows Settings → Display → Advanced display.", best) : "");
                    g.DrawString(now, f, white, Ui.S(24), Ui.S(20));
                    g.DrawString(L.T("Follow a shape with your eyes. A shadow or a trail behind it: the screen is slow to change. Two edges: normal in the lower rows, they get fewer pictures.") + "\n" + L.F("Click or Space: another speed (now {0} dots per second).  Right-click or Esc: stop.", Speeds[speed]), f, soft, new RectangleF(Ui.S(24), Ui.S(50), Width - Ui.S(48), Ui.S(96)));
                }
                for (int i = 0; i < 3; i++)
                {
                    var r = Row(i); if (!e.ClipRectangle.IntersectsWith(r)) continue; int every = 1 << i;
                    g.DrawString(L.F("{0} pictures per second", (real / every).ToString("0", L.Culture)), f, soft, Ui.S(24), r.Top + Ui.S(4));
                    int size = Lane - Ui.S(24); float y = r.Top + Ui.S(32); long n = frame;
                    float x = At(n, every, per, Width, size * 2);
                    using (var b = new SolidBrush(Color.FromArgb(56, 132, 255))) g.FillRectangle(b, x, y, size * 2, size);
                    using (var b = new SolidBrush(Color.White)) { g.FillRectangle(b, x + size * 1.55f, y + size * 0.2f, size * 0.25f, size * 0.6f); g.FillEllipse(b, x + size * 0.25f, y + size * 0.25f, size * 0.5f, size * 0.5f); }
                    using (var p = new Pen(Color.Black, 1)) for (int k = 0; k < 6; k++) g.DrawLine(p, x + size * 0.95f + k * Ui.S(5), y + size * 0.15f, x + size * 0.95f + k * Ui.S(5), y + size * 0.85f);
                }
            }
        }
    }
}
