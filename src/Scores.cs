using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace PCTuner
{
    class ScorePoint { public DateTime When; public int Score; public string Source; }

    // The health score over time: every full scan and weekly health check adds a point (scores.txt in the data folder).
    static class Scores
    {
        static readonly object gate = new object();
        public static string FilePath { get { return Path.Combine(Util.AppDir, "scores.txt"); } }

        public static List<ScorePoint> Load()
        {
            var l = new List<ScorePoint>();
            try
            {
                if (!File.Exists(FilePath)) return l;
                foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    var p = line.Split('\t');
                    DateTime t; int s;
                    if (p.Length >= 2 && DateTime.TryParse(p[0], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t) && int.TryParse(p[1], out s))
                        l.Add(new ScorePoint { When = t, Score = Math.Max(0, Math.Min(100, s)), Source = p.Length > 2 ? p[2] : "scan" });
                }
            }
            catch (Exception ex) { Util.Log("Scores: couldn't read: " + ex.Message); }
            return l.OrderBy(x => x.When).ToList();
        }

        // source: "scan" or "weekly". Scans a few minutes apart (Scan again, Tune up) count once: the newest.
        public static void Add(int score, string source)
        {
            lock (gate)
            {
                try
                {
                    var l = Load();
                    if (l.Count > 0 && (DateTime.Now - l[l.Count - 1].When).TotalMinutes < 15) l.RemoveAt(l.Count - 1);
                    l.Add(new ScorePoint { When = DateTime.Now, Score = score, Source = source });
                    Directory.CreateDirectory(Util.AppDir);
                    File.WriteAllLines(FilePath, l.Skip(Math.Max(0, l.Count - 400)).Select(x => x.When.ToString("o", CultureInfo.InvariantCulture) + "\t" + x.Score + "\t" + x.Source), new UTF8Encoding(false));
                }
                catch (Exception ex) { Util.Log("Scores: couldn't save: " + ex.Message); }
            }
        }

        // "▲ 6 since 6 Dec": the newest score against the newest one at least 6 days older (or the first one).
        public static string Trend(List<ScorePoint> l)
        {
            if (l.Count < 2) return null;
            var now = l[l.Count - 1];
            var then = l.LastOrDefault(x => x.When <= now.When.AddDays(-6)) ?? l[0];
            int d = now.Score - then.Score;
            string when = then.When.ToString("d MMM", L.Culture);
            if (d == 0) return L.F("Same as on {0}", when);
            return L.F("{0} {1} since {2}", d > 0 ? "▲" : "▼", Math.Abs(d), when);
        }
    }

    // Overview → click the health score: the score over time.
    class ScoreHistoryDialog : Form
    {
        public static void Open(IWin32Window owner)
        {
            using (var d = new ScoreHistoryDialog()) d.ShowDialog(owner);
        }

        internal ScoreHistoryDialog()
        {
            Text = L.T("Health score over time"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            Size = new Size(Ui.S(760), Ui.S(560)); MinimumSize = new Size(Ui.S(520), Ui.S(420));
            Padding = new Padding(Ui.S(18), Ui.S(14), Ui.S(18), Ui.S(12));
            var pts = Scores.Load();
            var head = Ui.Lbl(pts.Count == 0 ? "No scores yet: each full scan and weekly health check adds one." : (Scores.Trend(pts) ?? L.T("One score so far: each scan adds another.")), Theme.Head, Theme.Text);
            head.Dock = DockStyle.Top; head.AutoSize = false; head.Height = Ui.S(32);
            var chart = new ScoreChart(pts) { Dock = DockStyle.Top, Height = Ui.S(220) };
            var grid = Ui.Grid();
            grid.MultiSelect = false;
            Ui.Col(grid, "When", 30, "g");
            var sc = Ui.Col(grid, "Score", 12); sc.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            Ui.Col(grid, "", 22);
            Ui.Col(grid, "From", 30);
            foreach (var p in Enumerable.Reverse(pts))
            {
                int i = grid.Rows.Add(p.When, p.Score, L.T(Fixes.ScoreWord(p.Score)), L.T(p.Source == "weekly" ? "Weekly health check" : "Full scan"));
                grid.Rows[i].Cells[1].Style.ForeColor = Theme.ForScore(p.Score);
            }
            var gap = new Panel { Dock = DockStyle.Top, Height = Ui.S(10), BackColor = Theme.Bg };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), 0, 0) };
            var ok = Ui.Btn("Close", (s, e) => Close(), true);
            bar.Controls.Add(ok);
            AcceptButton = ok; CancelButton = ok;
            Ui.Layout(this, grid, head, chart, gap, bar);
        }
    }

    class ScoreChart : Control
    {
        readonly List<ScorePoint> pts;

        public ScoreChart(List<ScorePoint> p)
        {
            pts = p.Skip(Math.Max(0, p.Count - 60)).ToList();
            DoubleBuffered = true; ResizeRedraw = true; BackColor = Theme.Panel;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int left = Ui.S(40), top = Ui.S(14), right = Ui.S(16), bottom = Ui.S(28);
            var area = new Rectangle(left, top, Width - left - right, Height - top - bottom);
            if (area.Width < 20 || area.Height < 20) return;
            Func<int, float> y = v => area.Bottom - area.Height * v / 100f;
            using (var pen = new Pen(Theme.Border) { DashStyle = DashStyle.Dot })
            using (var b = new SolidBrush(Theme.Muted))
                foreach (int v in new[] { 0, 50, 70, 85, 100 })
                {
                    g.DrawLine(pen, area.Left, y(v), area.Right, y(v));
                    TextRenderer.DrawText(g, v.ToString(), Theme.Sub, new Rectangle(0, (int)y(v) - Ui.S(10), left - Ui.S(6), Ui.S(20)), Theme.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                }
            if (pts.Count == 0) return;
            var xy = new List<PointF>();
            for (int i = 0; i < pts.Count; i++)
                xy.Add(new PointF(pts.Count == 1 ? area.Left + area.Width / 2f : area.Left + area.Width * i / (float)(pts.Count - 1), y(pts[i].Score)));
            if (xy.Count > 1) using (var pen = new Pen(Theme.Accent, Ui.S(2))) g.DrawLines(pen, xy.ToArray());
            for (int i = 0; i < xy.Count; i++)
                using (var b = new SolidBrush(Theme.ForScore(pts[i].Score)))
                    g.FillEllipse(b, xy[i].X - Ui.S(4), xy[i].Y - Ui.S(4), Ui.S(8), Ui.S(8));
            // First and last date under the line.
            var f = TextFormatFlags.VerticalCenter;
            TextRenderer.DrawText(g, pts[0].When.ToString("d MMM", L.Culture), Theme.Sub, new Rectangle(area.Left - Ui.S(10), area.Bottom + Ui.S(4), Ui.S(120), Ui.S(20)), Theme.Muted, f | TextFormatFlags.Left);
            if (pts.Count > 1)
                TextRenderer.DrawText(g, pts[pts.Count - 1].When.ToString("d MMM", L.Culture), Theme.Sub, new Rectangle(area.Right - Ui.S(110), area.Bottom + Ui.S(4), Ui.S(120), Ui.S(20)), Theme.Muted, f | TextFormatFlags.Right);
        }
    }
}
