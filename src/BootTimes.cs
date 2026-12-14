using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PCTuner
{
    class BootPoint { public DateTime When; public int TotalMs, DesktopMs; }

    // Start-up times over time, from Windows' own boot measurements (Diagnostics-Performance event 100, kept by Windows).
    // Nothing is stored by the app. Reading the log needs administrator.
    static class BootTimes
    {
        public static List<BootPoint> Load(int max = 60)
        {
            var l = new List<BootPoint>();
            if (!Util.IsAdmin) return l;
            try
            {
                var q = new System.Diagnostics.Eventing.Reader.EventLogQuery("Microsoft-Windows-Diagnostics-Performance/Operational",
                    System.Diagnostics.Eventing.Reader.PathType.LogName, "*[System[(EventID=100)]]") { ReverseDirection = true };
                using (var r = new System.Diagnostics.Eventing.Reader.EventLogReader(q))
                    for (var e = r.ReadEvent(); e != null && l.Count < max; e = r.ReadEvent())
                        using (e)
                        {
                            var p = FromXml(e.ToXml(), e.TimeCreated ?? DateTime.Now);
                            if (p != null) l.Add(p);
                        }
            }
            catch (Exception ex) { Util.Log("Start-up times: " + ex.Message); }
            l.Reverse();
            return l;
        }

        public static BootPoint FromXml(string xml, DateTime when)
        {
            Func<string, int> get = n => { var m = Regex.Match(xml, "Name='" + n + "'>(\\d+)<"); return m.Success ? int.Parse(m.Groups[1].Value) : -1; };
            int total = get("BootTime"), main = get("MainPathBootTime");
            if (total <= 0 || total > 3600000) return null;   // over an hour: a broken measurement
            return new BootPoint { When = when, TotalMs = total, DesktopMs = main > 0 && main <= total ? main : total };
        }

        static int Median(IEnumerable<int> v) { var s = v.OrderBy(x => x).ToList(); return s.Count == 0 ? 0 : s[s.Count / 2]; }

        // "Usually 48 s (last 10 starts) · 12 s faster than a month before"
        public static string Summary(List<BootPoint> l)
        {
            if (l.Count == 0) return null;
            var recent = l.Skip(Math.Max(0, l.Count - 10)).ToList();
            int now = Median(recent.Select(p => p.TotalMs)) / 1000;
            string s = L.F("Usually {0} s (last {1})", now, Util.Plural(recent.Count, "start", "starts"));
            var older = l.Where(p => p.When <= recent[0].When.AddDays(-21)).ToList();
            if (older.Count >= 3)
            {
                int then = Median(older.Skip(Math.Max(0, older.Count - 10)).Select(p => p.TotalMs)) / 1000, d = now - then;
                if (Math.Abs(d) >= 5) s += " · " + (d < 0 ? L.F("{0} s faster than before", -d) : L.F("{0} s slower than before", d));
            }
            return s;
        }

        public static string Word(int totalMs) { int s = totalMs / 1000; return s > 120 ? "Slow" : s > 70 ? "OK" : "Fast"; }
    }

    // Start-up apps → Start-up times, or the Overview's start-up row: the time each start took.
    class BootHistoryDialog : Form
    {
        public static void Open(IWin32Window owner)
        {
            using (var d = new BootHistoryDialog(BootTimes.Load())) d.ShowDialog(owner);
        }

        internal BootHistoryDialog(List<BootPoint> pts)
        {
            Text = L.T("Start-up times"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            Size = new Size(Ui.S(760), Ui.S(560)); MinimumSize = new Size(Ui.S(520), Ui.S(420));
            Padding = new Padding(Ui.S(18), Ui.S(14), Ui.S(18), Ui.S(12));
            string headText = !Util.IsAdmin ? L.T("Reading Windows' start-up measurements needs administrator. Use \"Restart as administrator\" at the bottom left.")
                            : pts.Count == 0 ? L.T("Windows hasn't recorded a start-up yet.") : BootTimes.Summary(pts);
            var head = Ui.Lbl(headText, Theme.Head, Theme.Text);
            head.Dock = DockStyle.Top; head.AutoSize = false; head.Height = Ui.S(32);
            var chart = new BootChart(pts) { Dock = DockStyle.Top, Height = Ui.S(220) };
            var key = Ui.Lbl(L.T("Line: until everything settled. Dots below it: until the desktop was ready."), Theme.Sub, Theme.Muted);
            key.Dock = DockStyle.Top; key.AutoSize = false; key.Height = Ui.S(22);
            var grid = Ui.Grid();
            grid.MultiSelect = false;
            Ui.Col(grid, "When", 30, "g");
            var c1 = Ui.Tip(Ui.Col(grid, "Everything settled", 20), "From pressing the power button until Windows and the start-up apps finished loading."); c1.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            var c2 = Ui.Tip(Ui.Col(grid, "Desktop ready", 20), "From pressing the power button until the desktop appeared and could be used."); c2.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            Ui.Tr(Ui.Col(grid, "", 20));
            foreach (var p in Enumerable.Reverse(pts))
            {
                int i = grid.Rows.Add(p.When, L.F("{0} s", p.TotalMs / 1000), L.F("{0} s", p.DesktopMs / 1000), BootTimes.Word(p.TotalMs));
                grid.Rows[i].Cells[3].Style.ForeColor = BootChart.Color(p.TotalMs);
            }
            var gap = new Panel { Dock = DockStyle.Top, Height = Ui.S(6), BackColor = Theme.Bg };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), 0, 0) };
            var ok = Ui.Btn("Close", (s, e) => Close(), true);
            bar.Controls.Add(ok);
            bar.Controls.Add(Ui.Btn("Start-up apps", (s, e) => { Close(); var m = Application.OpenForms.OfType<MainForm>().FirstOrDefault(); if (m != null) m.Go("startup"); }));
            AcceptButton = ok; CancelButton = ok;
            Ui.Layout(this, grid, head, chart, key, gap, bar);
        }
    }

    class BootChart : Control
    {
        readonly List<BootPoint> pts;

        public BootChart(List<BootPoint> p)
        {
            pts = p.Skip(Math.Max(0, p.Count - 60)).ToList();
            DoubleBuffered = true; ResizeRedraw = true; BackColor = Theme.Panel;
        }

        public static Color Color(int totalMs) { int s = totalMs / 1000; return s > 120 ? Theme.Bad : s > 70 ? Theme.Warn : Theme.Good; }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int left = Ui.S(48), top = Ui.S(14), right = Ui.S(16), bottom = Ui.S(28);
            var area = new Rectangle(left, top, Width - left - right, Height - top - bottom);
            if (area.Width < 20 || area.Height < 20) return;
            int maxS = pts.Count == 0 ? 60 : Math.Max(60, (int)Math.Ceiling(pts.Max(p => p.TotalMs) / 1000.0 / 30.0) * 30);
            Func<int, float> y = ms => area.Bottom - area.Height * Math.Min(ms / 1000f, maxS) / maxS;
            int step = maxS <= 120 ? 30 : maxS <= 300 ? 60 : 120;
            using (var pen = new Pen(Theme.Border) { DashStyle = DashStyle.Dot })
                for (int v = 0; v <= maxS; v += step)
                {
                    g.DrawLine(pen, area.Left, y(v * 1000), area.Right, y(v * 1000));
                    TextRenderer.DrawText(g, L.F("{0} s", v), Theme.Sub, new Rectangle(0, (int)y(v * 1000) - Ui.S(10), left - Ui.S(6), Ui.S(20)), Theme.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                }
            if (pts.Count == 0) return;
            Func<int, float> x = i => pts.Count == 1 ? area.Left + area.Width / 2f : area.Left + area.Width * i / (float)(pts.Count - 1);
            var line = pts.Select((p, i) => new PointF(x(i), y(p.TotalMs))).ToArray();
            if (line.Length > 1) using (var pen = new Pen(Theme.Accent, Ui.S(2))) g.DrawLines(pen, line);
            for (int i = 0; i < pts.Count; i++)
            {
                using (var b = new SolidBrush(Color(pts[i].TotalMs))) g.FillEllipse(b, line[i].X - Ui.S(4), line[i].Y - Ui.S(4), Ui.S(8), Ui.S(8));
                using (var b = new SolidBrush(Theme.Muted)) g.FillEllipse(b, line[i].X - Ui.S(2), y(pts[i].DesktopMs) - Ui.S(2), Ui.S(4), Ui.S(4));
            }
            var f = TextFormatFlags.VerticalCenter;
            TextRenderer.DrawText(g, pts[0].When.ToString("d MMM", L.Culture), Theme.Sub, new Rectangle(area.Left - Ui.S(10), area.Bottom + Ui.S(4), Ui.S(120), Ui.S(20)), Theme.Muted, f | TextFormatFlags.Left);
            if (pts.Count > 1)
                TextRenderer.DrawText(g, pts[pts.Count - 1].When.ToString("d MMM", L.Culture), Theme.Sub, new Rectangle(area.Right - Ui.S(110), area.Bottom + Ui.S(4), Ui.S(120), Ui.S(20)), Theme.Muted, f | TextFormatFlags.Right);
        }
    }
}
