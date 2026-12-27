using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace PCTuner
{
    class SavedPlan { public string Name; public Wish Wish; }

    // The plans for a new PC somebody keeps: what they asked for, not the parts. So each is worked out again with today's prices.
    static class Plans
    {
        public const int Most = 6;
        static readonly string[] stays = { "graphics", "drives", "memory", "power", "case" };

        internal static string Line(SavedPlan s) { return string.Join("|", new[] { s.Name.Replace("|", "/").Replace("\n", " ").Replace("\r", " "), s.Wish.Budget.ToString(CultureInfo.InvariantCulture), s.Wish.Lines.ToString(CultureInfo.InvariantCulture), s.Wish.Use, s.Wish.Windows ? "1" : "0", s.Wish.Screen ? "1" : "0", string.Join(",", s.Wish.Keep.OrderBy(k => k)) }); }
        internal static SavedPlan Read(string x)
        {
            var c = x.Split('|'); int b, l; if (c.Length != 7 || c[0].Trim().Length == 0 || !int.TryParse(c[1], NumberStyles.None, CultureInfo.InvariantCulture, out b) || b <= 0 || b > 50000 || !int.TryParse(c[2], NumberStyles.None, CultureInfo.InvariantCulture, out l) || !new[] { 1080, 1440, 2160 }.Contains(l) || !Adviser.Uses.Contains(c[3])) return null;
            return new SavedPlan { Name = c[0], Wish = new Wish { Budget = b, Lines = l, Use = c[3], Windows = c[4] == "1", Screen = c[5] == "1", Keep = new HashSet<string>(c[6].Split(',').Where(k => stays.Contains(k))) } };
        }
        public static List<SavedPlan> Load() { return (Settings.Get("plans") ?? "").Split('\n').Select(Read).Where(x => x != null).Take(Most).ToList(); }
        static void Save(List<SavedPlan> l) { Settings.Set("plans", l.Count == 0 ? null : string.Join("\n", l.Select(Line))); }
        // A plan with that name is replaced. False: there are six already.
        public static bool Keep(string name, Wish w) { var l = Load(); int at = l.FindIndex(x => x.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)); var s = new SavedPlan { Name = name, Wish = w }; if (at >= 0) l[at] = s; else if (l.Count >= Most) return false; else l.Add(s); Save(l); return true; }
        public static void Remove(string name) { Save(Load().Where(x => x.Name != name).ToList()); }
        public static string NameFor(Wish w) { return L.T(Adviser.UseName(w.Use)) + ", " + Cost.Usd(w.Budget) + (w.Keep.Count > 0 ? ", " + L.T("with parts of this PC") : "") + (w.Lines > 1080 ? ", " + w.Lines + "p" : ""); }
    }

    // "My plans": up to three next to each other.
    class PlansDialog : PartsDialog
    {
        readonly FlowLayoutPanel names; readonly TableLayoutPanel sheet; readonly Label says; readonly HashSet<string> off = new HashSet<string>(); internal List<string[]> Rows = new List<string[]>(); internal string Chosen; const int First = 170;
        // What was picked to look at again, or null.
        public static SavedPlan Open(IWin32Window owner, Adviser a, PartList p) { using (var d = new PlansDialog(a, p)) { d.ShowDialog(owner); return d.Chosen == null ? null : Plans.Load().FirstOrDefault(x => x.Name == d.Chosen); } }

        internal PlansDialog(Adviser a, PartList p) : base("My plans", 900, a, p)
        {
            var top = Part("Which ones?", "Tick up to three plans. Each is worked out again with the prices the parts list has today, so the parts can differ from when you kept it."); names = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MaximumSize = new Size(Inside, 0), BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(6), 0, 0) }; top.Controls.Add(names); says = Says(top);
            var low = Part(null, null); sheet = new TableLayoutPanel { ColumnCount = 4, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = Padding.Empty }; low.Controls.Add(sheet); foot.Controls.Add(Ui.Btn("Copy as text", (s, e) => Lookup.Copy(AsText())));
            var l = Plans.Load(); foreach (var x in l.Skip(3)) off.Add(x.Name); Names(); Again(); Ready();
        }
        internal string Answer { get { return says.Text; } }

        void Names() { Empty(names); foreach (var x in Plans.Load()) { string n = x.Name; var t = Tick("", !off.Contains(n)); t.Text = n; t.CheckedChanged += (s, e) => { if (t.Checked) off.Remove(n); else off.Add(n); Again(); }; names.Controls.Add(t); } }

        void Again()
        {
            var l = Plans.Load().Where(x => !off.Contains(x.Name)).ToList(); bool many = l.Count > 3; l = l.Take(3).ToList(); table.SuspendLayout(); sheet.SuspendLayout(); Empty(sheet); sheet.RowStyles.Clear(); sheet.RowCount = 0; Rows.Clear(); int w = (Inside - Ui.S(First)) / Math.Max(1, l.Count) - Ui.S(10); sheet.ColumnStyles.Clear(); sheet.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(First))); for (int i = 0; i < 3; i++) sheet.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, i < l.Count ? w + Ui.S(10) : 0));
            var n = l.Select(x => { int least; return Planner.Best(p, a, x.Wish, out least); }).ToList(); Cells("", l.Select(x => x.Name).ToArray(), w, true);
            if (l.Count > 0)
            {
                Func<PcPlan, string, string> part = (q, k) => q == null ? "–" : q.Lines.Where(x => x.Part == k).Select(x => x.Usd == null ? x.Name + " (" + L.T("yours") + ")" : x.Name).FirstOrDefault() ?? "–"; Cells("Price new", n.Select(q => q == null ? L.T("not possible for this money today") : Cost.Big(q.Total.Range)).ToArray(), w, true);
                foreach (var k in Pace.Kinds) { var v = n.Select((q, i) => q == null ? 0 : Pace.Of(k, q.Rig, l[i].Wish.Sharp)).ToArray(); double now = Pace.Of(k, a.Now, 1); if (v.All(x => x <= 0)) continue; Bar(k == "games" ? "Games" : k == "work" ? "Heavy work" : "Everyday use", v, now, w); }
                foreach (var k in new[] { "Processor", "Graphics card", "Motherboard", "Memory", "Drive", "Power supply", "Processor cooler", "Case", "Screen", "Windows" }) if (n.Any(q => q != null && q.Lines.Any(x => x.Part == k))) Cells(k, n.Select(q => part(q, k)).ToArray(), w, false);
                int r = sheet.RowCount++; for (int i = 0; i < l.Count; i++) { string name = l[i].Name; var f = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MaximumSize = new Size(w, 0), BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(12), 0, 0) }; f.Controls.Add(UpgradePane.Small(L.T("Open"), name, () => { Chosen = name; Close(); }, w)); f.Controls.Add(UpgradePane.Small(L.T("Remove"), name, () => { Plans.Remove(name); BeginInvoke((Action)(() => { if (!IsDisposed) { Names(); Again(); } })); }, w)); sheet.Controls.Add(f, i + 1, r); }
            }
            Tell(says, Sev.Info, l.Count == 0 ? L.T("No plan is kept yet. Under “Plan a new PC”, press “Keep this plan”.") : many ? L.T("Only the first three are shown.") : ""); sheet.ResumeLayout(true); table.ResumeLayout(true);
        }

        void Cells(string name, string[] c, int w, bool bold) { int r = sheet.RowCount++; string t = name.Length == 0 ? "" : L.T(name); Rows.Add(new[] { t }.Concat(c).ToArray()); sheet.Controls.Add(Line(t, Theme.Base, Theme.Muted, 0, 8, Ui.S(First - 12)), 0, r); for (int i = 0; i < c.Length; i++) sheet.Controls.Add(Line(c[i], bold ? Theme.Bold : Theme.Base, Theme.Text, 0, 8, w), i + 1, r); }
        void Bar(string name, double[] v, double now, int w)
        {
            double one = now > 0 ? now : v.First(x => x > 0), most = v.Max() / one; Func<double, string> say = x => x <= 0 ? "–" : now > 0 ? L.F("{0} than now", Pace.Say(x / one)) : Math.Round(x / one * 100) + "%"; int r = sheet.RowCount++; string t = L.T(name); Rows.Add(new[] { t }.Concat(v.Select(say)).ToArray()); sheet.Controls.Add(Line(t, Theme.Base, Theme.Muted, 0, 8, Ui.S(First - 12)), 0, r);
            for (int i = 0; i < v.Length; i++) if (v[i] > 0) { var b = new SpeedBar("", v[i] / one, most, w, Theme.Panel, null, Pace.Say(v[i] / one)); b.Margin = new Padding(Ui.S(3), Ui.S(6), 0, 0); b.AccessibleName = t + ": " + say(v[i]); sheet.Controls.Add(b, i + 1, r); }
        }
        internal string AsText() { return string.Join("\r\n", Rows.Select(r => (r[0].Length > 0 ? r[0] + ": " : "") + string.Join(" | ", r.Skip(1)))); }
    }
}
