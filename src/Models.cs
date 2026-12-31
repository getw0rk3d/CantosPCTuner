using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PCTuner
{
    // One screen, as it's sold: maker and number.
    class ScreenModel { public string Name, Panel; public double Inch; public int W, H, Hz, Watts; public bool Curve; public Cost Usd; internal Regex Find; public string Buy { get { return Name + " monitor"; } } public bool Oled { get { return Panel.Contains("OLED"); } } }
    // One laptop, as it's sold. Kind: which of the kinds in "Pick a laptop" it is.
    class LaptopModel { public string Name, Kind, Cpu, Gpu, Inch, Panel, Kg; public int Ram, Ssd, W, H, Hz; public bool Used; public Cost Usd; internal Regex Find; }

    partial class PartList
    {
        public List<ScreenModel> ScreenModels = new List<ScreenModel>(); public List<LaptopModel> LaptopModels = new List<LaptopModel>();

        // Words with anything but letters and digits between them: "AW2725DM", "Omen 16", "omen-16".
        static Regex Words_(string s) { return new Regex(@"(?<![A-Za-z0-9])" + string.Join(@"[\s\-_]*", s.Split(' ').Select(Regex.Escape)) + @"(?![A-Za-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant); }
        static readonly string[] panels = { "IPS", "VA", "OLED", "QD-OLED", "Mini-LED", "TN" };

        void ReadExact(Dictionary<string, object> d)
        {
            foreach (var o in Rows(d, "monitors"))
            {
                object z = Of(o, "inch"); double inch; if (z == null || !double.TryParse(Convert.ToString(z, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out inch)) continue; string find = Say(o, "find"), panel = Say(o, "panel"); var m = new ScreenModel { Name = Say(o, "n"), Panel = panel, Inch = inch, W = Num(o, "w", 0, 16000), H = Num(o, "h", 0, 9000), Hz = Num(o, "hz", 0, 2000), Watts = Num(o, "usbc", 0, 300), Curve = Yes(o, "curve"), Usd = Usd(Of(o, "usd")) };
                if (m.Name == null || find == null || find.Length < 4 || !panels.Contains(panel) || inch < 15 || inch > 70 || m.W < 1000 || m.H < 700 || m.Hz < 50) continue; m.Find = Words_(find); ScreenModels.Add(m);
            }
            foreach (var o in Rows(d, "notebooks"))
            {
                string find = Say(o, "find"); var m = new LaptopModel { Name = Say(o, "n"), Kind = Say(o, "kind"), Cpu = Say(o, "cpu"), Gpu = Say(o, "gpu"), Inch = Say(o, "inch"), Panel = Say(o, "panel"), Kg = Say(o, "kg"), Ram = Num(o, "ram", 0, 512), Ssd = Num(o, "ssd", 0, 16000), W = Num(o, "w", 0, 16000), H = Num(o, "h", 0, 9000), Hz = Num(o, "hz", 0, 2000), Used = Yes(o, "used"), Usd = Usd(Of(o, "usd")) };
                if (m.Name == null || find == null || find.Length < 3 || m.Kind == null || !Laptops.Any(k => k.Name == m.Kind) || m.Usd == null || m.Gpu != null && !Cards.Any(c => c.Name == m.Gpu)) continue; m.Find = Words_(find); LaptopModels.Add(m);
            }
        }

        public ScreenModel ScreenIn(string text) { return string.IsNullOrEmpty(text) ? null : ScreenModels.Where(m => m.Find.IsMatch(text)).OrderByDescending(m => m.Name.Length).FirstOrDefault(); }
        // gpu: the graphics chip the ad names; one model is sold with several.
        public LaptopModel LaptopIn(string text, string gpu) { return string.IsNullOrEmpty(text) ? null : LaptopModels.Where(m => m.Find.IsMatch(text) && (gpu == null || m.Gpu == null || m.Gpu == gpu)).OrderBy(m => m.Gpu == gpu ? 0 : 1).ThenByDescending(m => m.Name.Length).FirstOrDefault(); }
    }

    // "Pick a screen": the exact models that suit the money, the use and the graphics card.
    static class ScreenAdvice
    {
        internal static readonly string[] Sizes = { "", "24", "27", "32", "wide" };
        internal static string SizeName(string s) { return s == "" ? "Any size" : s == "24" ? "About 24 inches" : s == "27" ? "About 27 inches" : s == "32" ? "About 32 inches" : "Very wide (34 inches and more)"; }
        static bool Fits(ScreenModel m, string size) { bool wide = m.W > m.H * 2; return size == "wide" ? wide : !wide && (size == "" || (size == "24" ? m.Inch < 25.5 : size == "27" ? m.Inch >= 25.5 && m.Inch < 29 : m.Inch >= 29)); }

        // How fast a graphics card has to be for new games on it, on the scale of the cards. The same sum as for a screen somebody found (Fit.cs).
        internal static double Wants(int w, int h, int hz) { return 90 * Math.Pow(Math.Max(1, (double)w * h / (1920.0 * 1080)), 0.8) * (hz >= 120 ? 1.3 : 1); }

        // How good the picture is for that use. 0: not for it.
        internal static double Good(ScreenModel m, string use, double card, bool lap)
        {
            double px = (double)m.W * m.H / (1920 * 1080), ppi = Math.Sqrt((double)m.W * m.W + (double)m.H * m.H) / m.Inch, p = m.Oled ? 1.3 : m.Panel == "Mini-LED" ? 1.14 : m.Panel == "VA" ? 0.97 : m.Panel == "TN" ? 0.8 : 1;
            if (use == "games") { double hz = Math.Min(m.Hz, 240); if (hz < 100) return 0; double v = Math.Pow(hz, 0.42) * Math.Pow(px, 0.42) * p; double want = Wants(m.W, m.H, m.Hz); return card > 0 && card < want * 0.7 ? v * Math.Pow(card / (want * 0.7), 1.2) : v; }
            double still = m.Oled ? 0.8 : m.Panel == "VA" ? 0.94 : m.Panel == "TN" ? 0.75 : m.Panel == "Mini-LED" ? 1.02 : 1; double s = Math.Pow(Math.Min(ppi, 165), use == "work" ? 0.8 : 0.4) * Math.Pow(px, use == "work" ? 0.4 : 0.2) * still * (m.Hz >= 100 ? 1.05 : 1) * (lap && m.Watts >= 45 ? 1.12 : 1) * (m.Inch < 25 ? 0.93 : 1); return s;
        }

        // The best first. Cheaper wins when it's nearly as good.
        internal static List<ScreenModel> For(PartList p, int budget, string use, string size, double card, bool lap) { return p.ScreenModels.Where(m => m.Usd != null && m.Usd.Lo <= budget && Fits(m, size)).Select(m => new { M = m, V = Good(m, use, card, lap) * Math.Pow(m.Usd.Lo, use == "everyday" ? -0.3 : use == "work" ? -0.18 : -0.16) }).Where(x => x.V > 0).OrderByDescending(x => x.V).Select(x => x.M).ToList(); }

        // Different ones: at most two with the same number of dots, as long as there are others.
        internal static List<ScreenModel> Some(List<ScreenModel> all, int n) { var l = new List<ScreenModel>(); foreach (var m in all) if (l.Count < n && l.Count(x => x.W == m.W && x.H == m.H) < 2) l.Add(m); return l.Concat(all.Except(l)).Take(n).ToList(); }

        internal static string PanelSays(string panel) { return panel == "IPS" ? "Good colors from every side. In a dark room black looks a little gray." : panel == "VA" ? "Deep black. Dark things that move fast can smear a little." : panel == "Mini-LED" ? "Very bright, with deep black: good for films and games in HDR." : panel == "TN" ? "Fast, but the colors look pale from the side." : "Perfect black, and the fastest picture. What stays in one place for months, like the taskbar, can burn in, so look at its warranty."; }
        internal static string Facts(ScreenModel m) { return L.F("{0} inches", m.Inch.ToString("0.#", L.Culture)) + ", " + m.W + " × " + m.H + ", " + m.Hz + " Hz, " + m.Panel + (m.Curve ? ", " + L.T("curved") : "") + (m.Watts > 0 ? ", " + L.F("charges a laptop over USB-C ({0} W)", m.Watts) : ""); }
    }

    class ScreenPickDialog : PartsDialog
    {
        readonly TextBox money; internal readonly ComboBox Use, Size_; readonly Label says; readonly FlowLayoutPanel list; readonly Timer wait = new Timer { Interval = 350 }; internal List<ScreenModel> Picks = new List<ScreenModel>();
        public static void Open(IWin32Window owner, Adviser a, PartList p) { using (var d = new ScreenPickDialog(a, p)) d.ShowDialog(owner); }

        internal ScreenPickDialog(Adviser a, PartList p) : base("Pick a screen", 800, a, p)
        {
            var top = Part("What should it do, and what may it cost?", "It names exact models that suit your money and your graphics card, and says what you'd notice against the screen you have.");
            money = new TextBox { Width = Ui.S(90), BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.Sub, MaxLength = 7, Text = Settings.Get("screenBudget") ?? "300", Margin = new Padding(0, Ui.S(4), Ui.S(8), 0), AccessibleName = L.T("Money for it, in US dollars") };
            var row = Row(top, new Label { Text = L.T("Money for it, in US dollars"), AutoSize = true, UseMnemonic = false, Font = Theme.Base, ForeColor = Theme.Text, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(7), Ui.S(8), 0) }, money); foreach (int b in new[] { 150, 250, 400, 600, 900 }) { int n = b; var q = UpgradePane.Small(Cost.Usd(b), Cost.Usd(b), () => { money.Text = n.ToString(CultureInfo.InvariantCulture); Again(); }, Ui.S(200)); q.Margin = new Padding(0, Ui.S(2), Ui.S(6), 0); row.Controls.Add(q); }
            Use = Ui.Combo(230); foreach (var u in Adviser.Uses) Use.Items.Add(L.T(Adviser.UseName(u))); Use.SelectedIndex = Math.Max(0, Array.IndexOf(Adviser.Uses, a.Use)); Use.AccessibleName = L.T("What for?"); Size_ = Ui.Combo(230); foreach (var s in ScreenAdvice.Sizes) Size_.Items.Add(L.T(ScreenAdvice.SizeName(s))); Size_.SelectedIndex = 0; Size_.AccessibleName = L.T("How big?"); Row(top, Use, Size_); says = Says(top); list = Part(null, null);
            Use.SelectedIndexChanged += (s, e) => Again(); Size_.SelectedIndexChanged += (s, e) => Again(); money.TextChanged += (s, e) => { wait.Stop(); wait.Start(); }; wait.Tick += (s, e) => { wait.Stop(); if (!closing) Again(); }; FormClosed += (s, e) => wait.Dispose(); Again(); Ready();
        }
        internal string Answer { get { return says.Text; } }
        internal void Set(int budget, string use, string size) { money.Text = budget.ToString(CultureInfo.InvariantCulture); Use.SelectedIndex = Array.IndexOf(Adviser.Uses, use); Size_.SelectedIndex = Array.IndexOf(ScreenAdvice.Sizes, size); Again(); }

        void Again()
        {
            wait.Stop(); int b; int.TryParse(new string(money.Text.Where(char.IsDigit).ToArray()), out b); string u = Adviser.Uses[Use.SelectedIndex], size = ScreenAdvice.Sizes[Size_.SelectedIndex]; if (b > 0) Settings.Set("screenBudget", b.ToString(CultureInfo.InvariantCulture)); double card = a.CardI; Picks = p.Priced ? ScreenAdvice.Some(ScreenAdvice.For(p, b, u, size, card, a.Lap), 4) : new List<ScreenModel>(); table.SuspendLayout(); list.SuspendLayout(); Empty(list); list.Visible = Picks.Count > 0;
            var least = ScreenAdvice.For(p, int.MaxValue, u, size, card, a.Lap).OrderBy(m => m.Usd.Lo).FirstOrDefault(); Tell(says, Sev.Info, !p.Priced ? L.T("The prices in the parts list are too old to plan with. Press Check again with internet.") : Picks.Count > 0 ? "" : b == 0 ? L.T("Type how much it may cost.") : least == null ? L.T("Nothing in the list fits that. Pick another size.") : L.F("The cheapest that fits costs {0}.", least.Usd.Range));
            foreach (var m in Picks)
            {
                var it = m; bool first = m == Picks[0]; list.Controls.Add(Line((first ? "★ " : "") + m.Name + ", " + m.Usd.Range, Theme.Head, first ? Theme.Good : Theme.Text, 0, first ? 0 : 18, Inside)); list.Controls.Add(Line(ScreenAdvice.Facts(m), Theme.Bold, Theme.Text, 0, 3, Inside)); list.Controls.Add(Line(L.T(ScreenAdvice.PanelSays(m.Panel)), Theme.Base, Theme.Text, 0, 3, Inside));
                var o = new Adviser(a.Facts, p, u).One(p.Part(m.Buy), m.Buy); if (o != null) { list.Controls.Add(Line(o.Gain, Theme.Base, Theme.Good, 0, 3, Inside)); foreach (var c in o.Check.Where(x => x != L.T(Adviser.Sockets)).Take(3)) list.Controls.Add(Line("•  " + c, Theme.Base, Theme.Muted, 0, 2, Inside)); }
                var r = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MaximumSize = new Size(Inside, 0), BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(8), 0, 0) }; r.Controls.Add(Stores.Button(m.Buy, m.Name, Inside)); r.Controls.Add(UpgradePane.Small(L.T("Search online"), m.Name, () => Do("search:" + it.Buy), Inside)); Button t = null; Action name = () => { bool on = Shop.Has(new[] { it.Buy }); t.Text = on ? "✓ " + L.T("On my list") : L.T("Add to my list"); t.AccessibleName = t.Text + ": " + it.Name; t.ForeColor = on ? Theme.Good : Theme.Text; };
                t = UpgradePane.Small("", m.Name, () => { if (!Shop.Toggle(new[] { it.Buy })) { Tell(says, Sev.Warn, L.F("The shopping list is full ({0} parts). Remove something first.", Shop.Most)); return; } name(); }, Inside); name(); r.Controls.Add(t); list.Controls.Add(r);
            }
            if (Picks.Count > 0) list.Controls.Add(Line(L.F("Prices: {0}. In sales they're lower.", p.PriceDay) + " " + L.T(Adviser.Sockets) + " " + L.T("Read a test of the exact model before you buy: two screens with the same numbers can look quite different."), Theme.Base, Theme.Muted, 0, 14, Inside)); list.ResumeLayout(true); table.ResumeLayout(true);
        }
    }
}
