using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PCTuner
{
    // A kind of laptop for a certain amount of money: what should be in it. Not one model, because those change every month.
    class LaptopKind
    {
        public string Name, Cpu, Gpu, Inch, Kg, Examples, Buy; public string[] Say; public Cost Usd; public string[] Use = new string[0]; public bool Used, Mac; public int Ram, Ssd; public Rig Rig = new Rig();
        public string Text { get { return Say[L.Es ? 1 : 0]; } }
    }

    partial class PartList
    {
        public List<LaptopKind> Laptops = new List<LaptopKind>();
        void ReadLaptops(Dictionary<string, object> d)
        {
            foreach (var o in Rows(d, "laptops"))
            {
                var say = Of(o, "say") as System.Collections.IEnumerable; var use = Of(o, "use") as System.Collections.IEnumerable; if (say == null || use == null) continue; var chip = new Chip { Core = Num(o, "core", 1, 500), P = Num(o, "p", 1, 64), E = Num(o, "e", 0, 64), T = Num(o, "t", 1, 128) }; string gpu = Say(o, "gpu"); var card = gpu == null ? null : Cards.FirstOrDefault(c => c.Name == gpu);
                var k = new LaptopKind { Name = Say(o, "n"), Cpu = Say(o, "cpu"), Gpu = gpu, Inch = Say(o, "inch"), Kg = Say(o, "kg"), Examples = Say(o, "eg", 120), Buy = Say(o, "buy", 90), Say = say.OfType<string>().Where(x => x.Length > 0 && x.Length < 400).ToArray(), Usd = Usd(Of(o, "usd")), Use = use.OfType<string>().Where(x => Adviser.Uses.Contains(x)).ToArray(), Used = Yes(o, "used"), Mac = Yes(o, "mac"), Ram = Num(o, "ram", 1, 512), Ssd = Num(o, "ssd", 1, 16000) };
                if (k.Name == null || k.Cpu == null || k.Buy == null || k.Say.Length != 2 || k.Usd == null || k.Use.Length == 0 || k.Ram == 0 || k.Ssd == 0 || gpu != null && card == null) continue;
                k.Rig = new Rig { Core = chip.Core, Work = chip.Work, Game = chip.Game, Card = card == null ? 14 : card.I * 0.75, Gb = k.Ram, Drive = 4 }; Laptops.Add(k);
            }
        }
    }

    // "Pick a laptop": what to look for at a price, and what to think of one somebody found.
    static class LaptopAdvice
    {
        // The best kind first. mac: also those with macOS.
        public static List<LaptopKind> For(PartList p, int budget, string use, bool light, bool mac)
        {
            return p.Laptops.Where(k => k.Use.Contains(use) && (mac || !k.Mac) && k.Usd.Lo <= budget && !(light && (k.Gpu != null || (k.Inch ?? "").StartsWith("15"))))
                .OrderByDescending(k => (use == "games" ? k.Rig.Card : use == "work" ? k.Rig.Work * (k.Gpu != null ? 1.15 : 1) * (k.Ram >= 32 ? 1.1 : 1) : Math.Min(k.Rig.Core, 160) * (k.Ram >= 16 ? 1.1 : 1)) * (budget >= (k.Usd.Lo + k.Usd.Hi) / 2.0 ? 1 : 0.93) * Math.Pow(k.Usd.Lo, use == "everyday" ? -0.35 : -0.1)).ToList();
        }

        // How fast its graphics chip is, on the scale of the cards. Some only exist in laptops, so they aren't in the list of cards.
        static readonly Dictionary<string, double> only = new Dictionary<string, double> { { "4050", 82 }, { "2050", 45 } };
        internal static double Speed(Found c) { if (c == null) return 0; if (c.Card != null) return c.Card.I * 0.75; var m = Regex.Match(c.Name + " " + c.Text, @"\bRTX (\d{4})\b", RegexOptions.IgnoreCase); double v; return m.Success && only.TryGetValue(m.Groups[1].Value, out v) ? v : 0; }

        internal static string Facts(LaptopModel m) { return string.Join(", ", new[] { m.Cpu, m.Gpu, m.Ram > 0 ? m.Ram + " GB" : null, m.Ssd > 0 ? Adviser.Tb(m.Ssd) : null, m.Inch == null ? null : L.F("{0} inches", m.Inch), m.W > 0 ? m.W + " × " + m.H + (m.Hz > 60 ? L.F(" at {0} Hz", m.Hz) : "") : null, m.Panel }.Where(x => x != null)); }
        internal static string Words(LaptopModel m) { return Regex.Replace(m.Name, @"\s*\((?:(?!\bM\d).)*?\)", "").Replace("(", "").Replace(")", "") + (m.Gpu == null ? "" : " " + m.Gpu) + (m.Used ? " refurbished" : ""); }

        // Laptops with these say little about themselves in ads, and are slow however new they are.
        static readonly Regex weak = new Regex(@"\b(?:celeron|pentium|athlon silver|atom|N[1-6]\d{2,3}|A[469]-\d{4}|Core i3-N\d+|MT8\d+|snapdragon 7c)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // An ad for a laptop: what's good, what isn't, and whether the price is right for what's in it.
        public static List<Finding> Check(string text, PartList p, string use, out string verdict, out Sev sev, out LaptopKind like)
        {
            var l = new List<Finding>(); Action<Sev, string, string> say = (s, t, d) => l.Add(new Finding(s, "Laptop", t, d, null)); var parts = Ad.Read(text, p); Func<string, Found> one = k => parts.FirstOrDefault(x => x.Key == k); var cpu = one("processor"); var card = one("graphics"); var ram = one("memory"); var ssd = parts.Where(x => x.Key == "drives").ToList(); int asked = Ad.Price(text);
            bool mac = Regex.IsMatch(text, @"\bmacbook\b", RegexOptions.IgnoreCase), apple = Regex.IsMatch(text, @"\b(?:M[1-6]|A1[89])\b(?:\s?(?:Pro|Max))?", RegexOptions.IgnoreCase) && mac; int gb = ram == null ? 0 : ram.Gb * Math.Max(1, ram.Sticks), inside = ssd.Where(d => d.Kind != "hdd").Sum(d => d.Gb); like = null; verdict = ""; sev = Sev.Info;
            if (cpu == null && !apple && !weak.IsMatch(text) && card == null) return l; double core = 0;
            if (weak.IsMatch(text)) say(Sev.Bad, L.F("{0} is a very slow processor", weak.Match(text).Value), L.T("Windows feels slow on it from the first day. A used office laptop for the same money is several times faster."));
            else if (apple) { core = 160; say(Regex.IsMatch(text, @"\bM1\b", RegexOptions.IgnoreCase) ? Sev.Info : Sev.Good, L.T("Apple's own processor: quick and easy on the battery"), L.T("It runs macOS. Windows programs and many games don't work on it.")); }
            else if (cpu != null && cpu.Chip != null && cpu.Chip.Core > 0) { core = cpu.Chip.Core; if (cpu.Chip.Win11 == false) say(Sev.Bad, L.T("Its processor is too old for Windows 11"), L.T("Windows 10 doesn't get security updates any more. Only take it for very little money, or for Linux.")); else if (core < 95) say(Sev.Warn, L.F("{0} is an older processor", cpu.Name), L.T("Fine for the web and letters, but it won't stay quick for long.")); else say(Sev.Good, L.F("{0} is quick enough", cpu.Name), ""); }
            else say(Sev.Warn, L.T("The ad doesn't name the processor"), L.T("Ask for its full name, like i5-12400. “Core i7” alone says nothing: the first ones are from 2008."));
            if (gb == 0) say(Sev.Warn, L.T("The ad doesn't say how much memory it has"), L.T("Ask. 16 GB is what you want today, and more memory is expensive now.")); else if (gb < 8) say(Sev.Bad, L.F("{0} GB of memory is too little", gb), L.T("In many laptops it's soldered, so it can't be added later.")); else if (gb < 16) say(mac ? Sev.Info : Sev.Warn, L.F("Only {0} GB of memory", gb), L.T("Ask whether more can be added. In many thin laptops it's soldered.")); else say(Sev.Good, L.F("{0} GB of memory is enough", gb), "");
            if (Regex.IsMatch(text, @"\beMMC\b", RegexOptions.IgnoreCase)) say(Sev.Bad, L.T("Its storage is eMMC: slow, and soldered"), L.T("Take one with an SSD.")); else if (inside == 0) say(Sev.Warn, L.T(ssd.Any(d => d.Kind == "hdd") ? "Windows is on a hard disk" : "The ad doesn't say what drive it has"), L.T("Ask whether it's an SSD, and how big.")); else if (inside < 400) say(Sev.Info, L.F("The SSD is small: {0} GB", inside), L.T("Enough for the web and letters. In most laptops a bigger one can go in later, but not in a MacBook.")); else say(Sev.Good, L.F("{0} of space is enough", Adviser.Tb(inside)), "");
            double i = Speed(card); string gpu = card == null ? null : card.Card != null ? card.Card.Name : card.Name; if (use == "games") { if (card != null && i <= 0) say(Sev.Warn, L.F("{0} isn't in the parts list", gpu), L.T("Look up how fast it is in games before you buy.")); else if (i <= 0) say(Sev.Bad, L.T("No graphics card named"), L.T("Then it's only for older and simple games.")); else if (i < 60) say(Sev.Warn, L.F("The {0} is weak for new games", gpu), L.T("Older and simple games are fine.")); else say(Sev.Good, L.F("The {0} is good for games", gpu), L.T("Ask how many watts it gets in this laptop: the more, the faster. Thin ones give it less.")); }
            if (Regex.IsMatch(text, @"\b1366\s?x\s?768\b|\bHD screen\b|\bTN\b", RegexOptions.IgnoreCase)) say(Sev.Warn, L.T("The screen isn't sharp"), L.T("Take one with at least 1920 × 1080, better one that says IPS or OLED.")); if (Regex.IsMatch(text, @"\bS[- ]mode\b|modo S\b", RegexOptions.IgnoreCase)) say(Sev.Info, L.T("Windows in S mode"), L.T("It only takes programs from the Store until you turn S mode off, which is free (Settings, System, Activation)."));
            // One of the exact models in the list: what it costs new.
            var known = p.Priced ? p.LaptopIn(text, card == null || card.Card == null ? null : card.Card.Name) : null; if (known != null) { bool worn = !known.Used && Regex.IsMatch(text, @"\bused\b|refurb|renewed|\busad[oa]\b|reacondicionad", RegexOptions.IgnoreCase); double top = known.Usd.Hi * (worn ? 0.8 : 1.12); say(asked == 0 ? Sev.Info : asked > top ? Sev.Warn : Sev.Good, L.F(known.Used ? "{0}: used it costs {1}" : "{0}: new it costs {1}", known.Name, known.Usd.Range), (asked > top ? L.T(worn ? "That's too much for a used one." : "Another shop has it for less.") + " " : "") + L.F("In the list with: {0}.", Facts(known)) + " " + L.T("The same name is sold with different parts, so compare them.")); }
            // The price, against the kind it's most like.
            string price = ""; double c1 = core, i1 = i; bool used = !Regex.IsMatch(text, @"\bnew\b|\bnuev[oa]\b", RegexOptions.IgnoreCase) && Regex.IsMatch(text, @"\bused\b|refurb|renewed|\busad[oa]\b|reacondicionad", RegexOptions.IgnoreCase); Sev ps = Sev.Info;
            if (core > 0 && gb > 0) { like = p.Laptops.Where(k => k.Mac == mac && (k.Gpu != null) == (i1 >= 60)).OrderBy(k => Math.Abs(Math.Log(k.Rig.Core / c1)) + (i1 >= 60 ? 2 * Math.Abs(Math.Log(k.Rig.Card / i1)) : 0) + Math.Abs(Math.Log(k.Ram / (double)gb)) * 0.4 + (k.Used != used ? 0.3 : 0)).FirstOrDefault(); if (like != null && asked > 0) { double lo = like.Usd.Lo, hi = like.Usd.Hi; if (used && !like.Used) { lo *= 0.5; hi *= 0.75; } ps = asked < lo * 0.6 ? Sev.Warn : asked <= hi * 1.05 ? Sev.Good : asked <= hi * 1.3 ? Sev.Warn : Sev.Bad; price = L.F("They ask {0}.", Cost.Usd(asked)) + " " + L.F(used && !like.Used ? "Used, ones like it cost about {0} to {1}." : "Ones like it cost about {0} to {1}.", Cost.Usd((int)(lo / 10) * 10), Cost.Usd((int)(hi / 10) * 10)) + " " + L.T(asked < lo * 0.6 ? "That's suspiciously cheap." : asked <= lo * 1.05 ? "That's a good price." : asked <= hi * 1.05 ? "That's a normal price." : "That's too much."); } }
            int bad = l.Count(x => x.Sev == Sev.Bad), warn = l.Count(x => x.Sev == Sev.Warn); sev = bad > 0 || ps == Sev.Bad ? Sev.Bad : warn > 0 || ps == Sev.Warn ? Sev.Warn : Sev.Good; verdict = L.T(bad > 0 ? "Better not." : ps == Sev.Bad ? "Not for that price." : sev == Sev.Warn ? "Maybe: look at the points below." : "Looks good.") + (price.Length > 0 ? " " + price : ""); return l;
        }
    }

    class LaptopDialog : PartsDialog
    {
        readonly TextBox money, ad; readonly ComboBox use; readonly CheckBox light, mac; readonly Label says, judged; readonly FlowLayoutPanel list, points; readonly Timer wait = new Timer { Interval = 350 }; internal List<LaptopKind> Kinds = new List<LaptopKind>(); internal List<Finding> Points = new List<Finding>();
        public static void Open(IWin32Window owner, Adviser a, PartList p) { using (var d = new LaptopDialog(a, p)) d.ShowDialog(owner); }

        internal LaptopDialog(Adviser a, PartList p) : base("Pick a laptop", 800, a, p)
        {
            var top = Part("What should it do, and what may it cost?", "It says what should be inside a laptop at that price, so you can tell a good offer from a bad one. Models change every month; what's in them counts.");
            money = new TextBox { Width = Ui.S(90), BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.Sub, MaxLength = 7, Text = Settings.Get("laptopBudget") ?? "900", Margin = new Padding(0, Ui.S(4), Ui.S(8), 0), AccessibleName = L.T("Money for it, in US dollars") };
            var row = Row(top, Word("Money for it, in US dollars"), money); foreach (int b in new[] { 400, 700, 1000, 1400, 2200 }) { int n = b; var q = UpgradePane.Small(Cost.Usd(b), Cost.Usd(b), () => { money.Text = n.ToString(CultureInfo.InvariantCulture); Again(); }, Ui.S(200)); q.Margin = new Padding(0, Ui.S(2), Ui.S(6), 0); row.Controls.Add(q); }
            use = Ui.Combo(230); foreach (var u in Adviser.Uses) use.Items.Add(L.T(Adviser.UseName(u))); use.SelectedIndex = Math.Max(0, Array.IndexOf(Adviser.Uses, a.Use)); use.AccessibleName = L.T("What for?"); light = Tick("Small and light", false); mac = Tick("A MacBook is fine too", false); Row(top, Word("What for?"), use, light, mac); says = Says(top); says.Font = Theme.Base; list = Part(null, null);
            var low = Part("Found one?", "Paste the ad. It says what's good and bad about it, and whether the price is right. Nothing is sent anywhere."); ad = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, MaxLength = Ad.Most, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.Sub, Size = new Size(Inside, Ui.S(64)), Margin = new Padding(0, Ui.S(8), 0, 0), AccessibleName = L.T("What does the ad say?") }; Ui.DarkScroll(ad); low.Controls.Add(ad);
            low.Controls.Add(Line(L.F("For example: {0}", "Acer Nitro V 15, Core i5-13420H, RTX 4050, 8GB DDR5, 512GB SSD, $749"), Theme.Base, Theme.Muted, 0, 6, Inside)); Row(low, Ui.Btn("Check it", (s, e) => Check(), true)); judged = Says(low); points = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = Padding.Empty }; low.Controls.Add(points);
            EventHandler now = (s, e) => { Again(); if (ad.Text.Trim().Length > 0) Check(); }; use.SelectedIndexChanged += now; light.CheckedChanged += now; mac.CheckedChanged += now; money.TextChanged += (s, e) => { wait.Stop(); wait.Start(); }; wait.Tick += (s, e) => { wait.Stop(); if (!closing) Again(); }; FormClosed += (s, e) => wait.Dispose(); Again(); Ready();
        }

        internal string Answer { get { return says.Text; } }
        internal string Judged { get { return judged.Text; } }
        internal void Set(int budget, string u, bool small, bool apple) { money.Text = budget.ToString(CultureInfo.InvariantCulture); use.SelectedIndex = Array.IndexOf(Adviser.Uses, u); light.Checked = small; mac.Checked = apple; Again(); }
        internal void Check(string text) { ad.Text = text; Check(); }

        void Again()
        {
            wait.Stop(); int b; int.TryParse(new string(money.Text.Where(char.IsDigit).ToArray()), out b); string u = Adviser.Uses[use.SelectedIndex]; if (b > 0) Settings.Set("laptopBudget", b.ToString(CultureInfo.InvariantCulture)); Kinds = p.Priced ? LaptopAdvice.For(p, b, u, light.Checked, mac.Checked).Take(3).ToList() : new List<LaptopKind>(); table.SuspendLayout(); list.SuspendLayout(); Empty(list);
            var least = p.Laptops.Where(k => k.Use.Contains(u) && (mac.Checked || !k.Mac)).OrderBy(k => k.Usd.Lo).FirstOrDefault(); Tell(says, Sev.Info, !p.Priced ? L.T("The prices in the parts list are too old to plan with. Press Check again with internet.") : Kinds.Count > 0 ? "" : b == 0 ? L.T("Type how much it may cost.") : least == null || least.Usd.Lo <= b ? L.T("Nothing in the list fits that. Try without “Small and light”.") : L.F("That isn't enough for a laptop for this: the least is about {0}.", Cost.Usd(least.Usd.Lo))); if (Kinds.Count == 0) list.Controls.Add(Line(L.T("Nothing found."), Theme.Base, Theme.Muted, 0, 0, Inside));
            foreach (var k in Kinds)
            {
                var kind = k; list.Controls.Add(Line((k == Kinds[0] ? "★ " : "") + L.T(k.Name) + ", " + k.Usd.Range, Theme.Head, k == Kinds[0] ? Theme.Good : Theme.Text, 0, k == Kinds[0] ? 0 : 18, Inside)); list.Controls.Add(Line(k.Text, Theme.Base, Theme.Text, 0, 3, Inside)); Action<string, string> fact = (n, v) => { if (!string.IsNullOrEmpty(v)) { var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(3), 0, 0) }; t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(170))); t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Inside - Ui.S(170))); t.Controls.Add(Line(L.T(n), Theme.Base, Theme.Muted, 0, 0, Ui.S(160)), 0, 0); t.Controls.Add(Line(v, Theme.Base, Theme.Text, 0, 0, Inside - Ui.S(180)), 1, 0); list.Controls.Add(t); } };
                fact("Processor like", k.Cpu); fact("Graphics card", k.Gpu == null ? null : k.Gpu + " Laptop GPU"); fact("Memory and SSD", L.F("at least {0} GB and {1}", k.Ram, Adviser.Tb(k.Ssd))); fact("Screen and weight", (k.Inch == null ? "" : L.F("{0} inches", k.Inch)) + (k.Kg == null ? "" : ", " + k.Kg)); var exact = p.LaptopModels.Where(x => x.Kind == kind.Name).OrderBy(x => x.Usd.Lo).ToList(); if (exact.Count == 0) fact("For example", k.Examples); else foreach (var x in exact.Take(4))
                {
                    var one = x; var line = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(8), 0, 0) }; var words = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = Padding.Empty }; int side = Inside - Ui.S(190); words.Controls.Add(Line(x.Name + ", " + x.Usd.Range + (x.Used ? " " + L.T("(used)") : ""), Theme.Bold, Theme.Text, 0, 0, side)); words.Controls.Add(Line(LaptopAdvice.Facts(x), Theme.Base, Theme.Muted, 0, 1, side)); words.MinimumSize = new Size(side, 0); line.Controls.Add(words); line.Controls.Add(Stores.Button(LaptopAdvice.Words(x), x.Name, Ui.S(180))); list.Controls.Add(line);
                }
                var g = UsedPc.Against(a.Now, k.Rig, u).Take(1).ToList(); if (g.Count > 0 && a.Now.Core > 0) { var f = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(4), 0, 0) }; list.Controls.Add(f); Bars(f, "Against the PC you have now", g, Inside); }
                var s = UpgradePane.Small(L.T(exact.Count == 0 ? "Search online" : "Search for others like these"), L.T(k.Name), () => Do("search:" + kind.Buy), Ui.S(360)); s.Margin = new Padding(0, Ui.S(8), 0, 0); list.Controls.Add(s);
            }
            if (Kinds.Count > 0) list.Controls.Add(Line(L.F("Prices: {0}. In sales they're lower.", p.PriceDay) + " " + L.T("Don't take one with a Celeron, Pentium or N-series processor, or with eMMC storage, however new it is."), Theme.Base, Theme.Muted, 0, 14, Inside)); list.ResumeLayout(true); table.ResumeLayout(true);
        }

        void Check()
        {
            string v; Sev s; LaptopKind like; Points = LaptopAdvice.Check(ad.Text, p, Adviser.Uses[use.SelectedIndex], out v, out s, out like); table.SuspendLayout(); points.SuspendLayout(); Empty(points);
            if (ad.Text.Trim().Length == 0) Tell(judged, Sev.Info, ""); else if (Points.Count == 0) Tell(judged, Sev.Warn, L.T("No processor or graphics card recognized. Ask the seller for their full names; without them nobody can say what the PC is worth.")); else Tell(judged, s, v);
            foreach (var x in Points.OrderBy(n => n.Sev == Sev.Bad ? 0 : n.Sev == Sev.Warn ? 1 : n.Sev == Sev.Info ? 2 : 3)) { var r = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(6), 0, 0) }; r.Controls.Add(Mark(x.Sev)); r.Controls.Add(Line(x.Title, Theme.Bold, Theme.For(x.Sev), 0, 2, Inside - Ui.S(30))); points.Controls.Add(r); if (x.Detail.Length > 0) points.Controls.Add(Line(x.Detail, Theme.Base, Theme.Text, 22, 1, Inside - Ui.S(30))); }
            points.ResumeLayout(true); table.ResumeLayout(true);
        }
    }
}
