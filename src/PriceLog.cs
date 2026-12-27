using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace PCTuner
{
    class PricePoint { public DateTime Day; public int Lo, Hi; public double Mid { get { return (Lo + Hi) / 2.0; } } }

    // What the parts cost over time. The parts list only has today's prices, so every time it brings newer ones they're written
    // down here, in pricelog.txt in the program's data folder. A price that didn't change isn't written again.
    static class PriceLog
    {
        internal static string Path_ { get { return Path.Combine(Util.AppDir, "pricelog.txt"); } }
        static readonly object gate = new object();

        // Everything in the list with a price of its own, under the name people buy it by.
        internal static IEnumerable<KeyValuePair<string, Cost>> Priced(PartList p)
        {
            foreach (var c in p.Cards.Where(c => c.Usd != null)) yield return new KeyValuePair<string, Cost>(PartList.CardWords(c), c.Usd);
            foreach (var c in p.Everyone.Where(c => c.Usd != null)) yield return new KeyValuePair<string, Cost>(PartList.ChipWords(c), c.Usd);
            foreach (var m in p.Mains.Where(m => m.Usd != null)) yield return new KeyValuePair<string, Cost>(PartList.MainWords(m), m.Usd);
            foreach (var k in p.Kits.Where(k => k.Usd != null)) yield return new KeyValuePair<string, Cost>(PartList.KitWords(2, k.Gb / 2, k.Ddr, k.Form == "laptop"), k.Usd);
            foreach (var s in p.Ssds.Where(s => s.Usd != null)) foreach (var u in s.Usd) yield return new KeyValuePair<string, Cost>(PartList.SsdWords(s, u.Key), u.Value);
            foreach (var s in p.Psus.Where(s => s.Usd != null)) foreach (var u in s.Usd) yield return new KeyValuePair<string, Cost>(s.At(u.Key), u.Value);
            foreach (var c in p.CoolerModels.Where(c => c.Usd != null)) yield return new KeyValuePair<string, Cost>(PartList.CoolerWords(c.Name), c.Usd);
        }

        internal static Dictionary<string, List<PricePoint>> Load()
        {
            var d = new Dictionary<string, List<PricePoint>>(StringComparer.OrdinalIgnoreCase); string[] lines; try { if (!File.Exists(Path_)) return d; lines = File.ReadAllLines(Path_, Encoding.UTF8); } catch (Exception ex) { Util.Log("Price history: can't be read: " + ex.Message); return d; }
            foreach (var x in lines)
            {
                var c = x.Split('\t'); DateTime day; int lo, hi; if (c.Length != 4 || !DateTime.TryParseExact(c[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day) || !int.TryParse(c[2], NumberStyles.None, CultureInfo.InvariantCulture, out lo) || !int.TryParse(c[3], NumberStyles.None, CultureInfo.InvariantCulture, out hi) || lo <= 0 || hi < lo) continue;
                List<PricePoint> l; if (!d.TryGetValue(c[1], out l)) d[c[1]] = l = new List<PricePoint>(); l.Add(new PricePoint { Day = day, Lo = lo, Hi = hi });
            }
            foreach (var l in d.Values) l.Sort((x, y) => x.Day.CompareTo(y.Day)); return d;
        }

        // Writes down what's new. How many prices that were.
        public static int Note(PartList p)
        {
            if (p.Prices <= DateTime.MinValue || p.Prices > DateTime.Today.AddDays(2)) return 0;
            lock (gate)
            {
                try
                {
                    var have = Load(); var sb = new StringBuilder(); int n = 0; string day = p.Prices.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var x in Priced(p))
                    {
                        if (!seen.Add(x.Key)) continue; List<PricePoint> l; var last = have.TryGetValue(x.Key, out l) ? l[l.Count - 1] : null; if (last != null && (last.Day >= p.Prices.Date || last.Lo == x.Value.Lo && last.Hi == x.Value.Hi)) continue;
                        sb.Append(day).Append('\t').Append(x.Key.Replace('\t', ' ')).Append('\t').Append(x.Value.Lo.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(x.Value.Hi.ToString(CultureInfo.InvariantCulture)).Append("\r\n"); n++;
                    }
                    if (n > 0) { Directory.CreateDirectory(Util.AppDir); File.AppendAllText(Path_, sb.ToString(), new UTF8Encoding(false)); } return n;
                }
                catch (Exception ex) { Util.Log("Price history: can't be written: " + ex.Message); return 0; }
            }
        }

        // "In October 2026 it cost about $500: now 12% less." Empty when there's only one price, or it hardly changed.
        internal static string Say(List<PricePoint> l, out Sev sev)
        {
            sev = Sev.Info; if (l == null || l.Count < 2) return ""; var now = l[l.Count - 1]; var then = l[0]; double low = l.Min(x => x.Mid); int pct = (int)Math.Round((now.Mid / then.Mid - 1) * 100);
            string s = Math.Abs(pct) < 3 ? L.F("About the same price as in {0}.", then.Day.ToString("Y", L.Culture)) : L.F(pct < 0 ? "{0}% cheaper than in {1}." : "{0}% dearer than in {1}.", Math.Abs(pct), then.Day.ToString("Y", L.Culture)); if (pct <= -3) sev = Sev.Good; else if (pct >= 10) sev = Sev.Warn;
            if (l.Count > 2 && now.Mid <= low * 1.005) s += " " + L.T("The lowest price so far."); return s;
        }
        public static string Say(string buy, out Sev sev) { List<PricePoint> l; sev = Sev.Info; return buy != null && Load().TryGetValue(buy, out l) ? Say(l, out sev) : ""; }
    }

    // A small line of prices over time, drawn the same way as the other small charts.
    class PriceLine : Control
    {
        readonly List<PricePoint> l; public PriceLine(List<PricePoint> points, int w, int h) { l = points; Size = new Size(w, h); DoubleBuffered = true; BackColor = Theme.Panel; AccessibleRole = AccessibleRole.Chart; AccessibleName = string.Join(", ", l.Select(x => x.Day.ToString("d", L.Culture) + ": " + Cost.Usd((int)x.Mid))); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; if (l.Count == 0) return; double lo = l.Min(x => x.Mid), hi = l.Max(x => x.Mid); if (hi - lo < hi * 0.1) { double m = (hi + lo) / 2; lo = m * 0.95; hi = m * 1.05; }
            double days = Math.Max(1, (l[l.Count - 1].Day - l[0].Day).TotalDays); int pad = Ui.S(6), w = Width - 2 * pad, h = Height - 2 * pad; Func<PricePoint, PointF> at = x => new PointF((float)(pad + w * (x.Day - l[0].Day).TotalDays / days), (float)(pad + h * (1 - (x.Mid - lo) / (hi - lo))));
            using (var b = new Pen(Theme.Border)) g.DrawLine(b, pad, Height - pad, Width - pad, Height - pad);
            var p = l.Select(at).ToList(); if (p.Count == 1) p.Add(new PointF(Width - pad, p[0].Y)); using (var pen = new Pen(Theme.Accent, Ui.S(2))) for (int i = 1; i < p.Count; i++) { g.DrawLine(pen, p[i - 1].X, p[i - 1].Y, p[i].X, p[i - 1].Y); g.DrawLine(pen, p[i].X, p[i - 1].Y, p[i].X, p[i].Y); }   // a price holds until the next one
            using (var b = new SolidBrush(Theme.Accent)) foreach (var q in p.Take(l.Count)) g.FillEllipse(b, q.X - Ui.S(3), q.Y - Ui.S(3), Ui.S(6), Ui.S(6));
        }
    }

    // "Price history": every part with more than one price, those on the shopping list first, then the ones that changed most.
    class PriceLogDialog : PartsDialog
    {
        readonly FlowLayoutPanel list; readonly Label says; readonly TextBox find; internal List<KeyValuePair<string, List<PricePoint>>> Shown_ = new List<KeyValuePair<string, List<PricePoint>>>(); readonly Dictionary<string, List<PricePoint>> all;
        public static void Open(IWin32Window owner, Adviser a, PartList p) { using (var d = new PriceLogDialog(a, p)) d.ShowDialog(owner); }
        internal PriceLogDialog(Adviser a, PartList p) : base("Price history", 760, a, p)
        {
            all = PriceLog.Load(); var top = Part("What did it cost before?", "Each time the parts list brings new prices, they're kept on this PC. The parts on your shopping list come first, then what changed most."); find = new TextBox { Width = Ui.S(300), BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.Sub, Margin = new Padding(0, Ui.S(4), 0, 0), AccessibleName = L.T("Look for a part") }; Row(top, Word("Look for a part"), find); says = Says(top); says.Font = Theme.Base; list = Part(null, null); find.TextChanged += (s, e) => Again(); Again(); Ready();
        }
        internal string Answer { get { return says.Text; } }
        internal void Look(string s) { find.Text = s; }
        void Again()
        {
            string[] w = find.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); var on = new HashSet<string>(Shop.Load().Select(x => x.Text), StringComparer.OrdinalIgnoreCase); int more = all.Values.Count(l => l.Count > 1);
            Shown_ = all.Where(x => w.Length > 0 ? w.All(q => x.Key.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) : on.Contains(x.Key) || x.Value.Count > 1).OrderByDescending(x => on.Contains(x.Key)).ThenByDescending(x => Math.Abs(x.Value[x.Value.Count - 1].Mid / x.Value[0].Mid - 1)).Take(25).ToList();
            table.SuspendLayout(); list.SuspendLayout(); Empty(list); Tell(says, Sev.Info, all.Count == 0 ? L.T("No prices are kept yet. Open “What can I upgrade?” once.") : more == 0 ? L.F("{0} prices are kept, all from the same day. The first change shows up here when the parts list gets new prices.", all.Count) : L.F("{0} prices are kept; {1} changed since the first time.", all.Count, more));
            foreach (var x in Shown_) { Sev s; string t = PriceLog.Say(x.Value, out s); var now = x.Value[x.Value.Count - 1]; list.Controls.Add(Line(x.Key + (on.Contains(x.Key) ? "  ·  " + L.T("On my list") : ""), Theme.Bold, Theme.Text, 0, x.Key == Shown_[0].Key ? 0 : 12, Inside)); list.Controls.Add(Line(Cost.Big(Cost.Of(now.Lo, now.Hi).Range) + ". " + t, Theme.Base, s == Sev.Info ? Theme.Text : Theme.For(s), 0, 2, Inside)); if (x.Value.Count > 1) list.Controls.Add(new PriceLine(x.Value, Inside - Ui.S(20), Ui.S(54))); }
            if (Shown_.Count == 0) list.Controls.Add(Line(L.T(w.Length > 0 ? "Nothing found." : "Nothing changed yet."), Theme.Base, Theme.Muted, 0, 0, Inside)); list.ResumeLayout(true); table.ResumeLayout(true);
        }
    }
}
