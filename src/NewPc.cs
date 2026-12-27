using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Windows.Forms;

namespace PCTuner
{
    // What somebody wants from a new PC.
    class Wish
    {
        public int Budget = 1200, Lines = 1080; public string Use = "games"; public bool Windows, Screen; public HashSet<string> Keep = new HashSet<string>();   // Keep: "graphics", "drives", "memory", "power", "case", from this PC
        public double Sharp { get { return Math.Pow(Math.Pow(Lines / 1080.0, 2), 0.8); } }
    }

    // One part of the plan. Usd null: it comes from this PC.
    class PlanLine { public string Part, Name, Why, Buy; public Cost Usd; }

    class PcPlan
    {
        public List<PlanLine> Lines = new List<PlanLine>(); public Chip Cpu; public Main Board; public Card Card; public int Gb, SsdGb, Watts; public string Ddr; public double Score; public int Lo, Hi, Safe;   // Safe: what was counted with, a little more where only a lowest price is known
       
        public Rig Rig { get { return new Rig { Core = Cpu.Core, Work = Cpu.Work, Game = Cpu.Game, Card = Card == null ? 0 : Card.I, Gb = Gb, Drive = 4 }; } }
        public Cost Total { get { return Cost.Of(Lo, Hi); } }
    }

    // Plans a whole new PC for an amount of money: it tries every board, processor, graphics card, memory and SSD that's on sale and
    // has a price, and keeps the ones that fit each other. The slowest part decides how fast a PC is, so the money goes where it counts.
    static class Planner
    {
        // What to count with: the high end of a range. Where only a lowest price is known, a little more.
        static int Safe(Cost c) { return c == null ? 0 : c.From ? (int)Math.Ceiling(c.Lo * 1.05) : c.Hi; }

        public static readonly int[] Budgets = { 600, 900, 1200, 1600, 2500 };

        // own: this PC, for the parts that stay. cheapest: what the least expensive one costs, when the money isn't enough.
        public static PcPlan Best(PartList p, Adviser own, Wish w, out int cheapest)
        {
            cheapest = 0; if (!p.Priced) return null; bool keepCard = w.Keep.Contains("graphics") && own != null && own.OwnCard && own.Card != null, keepRam = w.Keep.Contains("memory") && own != null && own.Ddr != null && !own.Lap, keepSsd = w.Keep.Contains("drives"), keepPower = w.Keep.Contains("power") && own != null && own.Own > 0, keepCase = w.Keep.Contains("case");
            var extra = new List<PlanLine>(); if (w.Windows && p.WindowsUsd != null) extra.Add(new PlanLine { Part = "Windows", Name = "Windows 11 Home", Buy = "Windows 11 Home license", Usd = p.WindowsUsd, Why = L.T("Only when you can't move the license of an old PC to it.") });
            if (w.Screen) { var s = p.ScreenCosts.Where(x => x.H == w.Lines).OrderBy(x => x.Usd.Hi).FirstOrDefault(); if (s != null) extra.Add(new PlanLine { Part = "Screen", Name = L.F("{0} × {1}, {2} Hz", s.H * 16 / 9, s.H, s.Hz), Buy = s.H + "p " + s.Hz + "Hz monitor", Usd = s.Usd, Why = L.T("Sharp enough for this PC, and smooth.") }); }
            int fixedCost = extra.Sum(x => Safe(x.Usd)); var boxes = p.CaseModels.Where(c => c.Usd != null).OrderBy(c => c.Usd.Hi).ToList(); var box = boxes.FirstOrDefault(); if (box == null && !keepCase) return null;
            var cards = keepCard ? new List<Card> { own.Card } : new List<Card> { null }.Concat(p.Cards.Where(c => c.Usd != null && !c.Slot)).ToList(); var ssds = p.Ssds.Where(s => s.Kind == "nvme" && s.Usd != null).SelectMany(s => s.Usd.Where(u => u.Key <= 4000).Select(u => new { s, gb = u.Key, c = u.Value })).GroupBy(x => x.gb).Select(g => g.OrderBy(x => x.c.Hi).First()).OrderBy(x => x.gb).ToList();
            int have = own == null ? 0 : (int)Math.Round(own.Now.Gb); var kits = p.Kits.Where(k => k.Form == "desktop" && k.Usd != null && k.Gb >= 16).ToList();
            int leastGb = w.Use == "work" ? 32 : 16; PcPlan best = null; double top = 0; int low = int.MaxValue;
            var power = new Dictionary<int, PartChoice>(); Func<int, PartChoice> supply = need => { PartChoice c; if (!power.TryGetValue(need, out c)) power[need] = c = Adviser.PowerSold(p, need); return c; };
            foreach (var m in p.Mains.Where(m => m.Usd != null && (!keepRam || m.Ddr == own.Ddr)))
            foreach (var c in p.Sold.Where(c => c.Usd != null && c.W <= m.Kind.W && Adviser.Goes(c, m.Kind) != null))
            {
                var cool = Adviser.BoxCooler(c) && c.Cores <= 10 ? null : Adviser.CoolerSold(p, c, keepCase && own != null ? own.Roomy : box == null ? 0 : box.Cooler); if (cool == null && !Adviser.BoxCooler(c)) continue;
                int basis = fixedCost + Safe(m.Usd) + Safe(c.Usd) + (cool == null ? 0 : Safe(cool.Usd)) + (keepCase ? 0 : Safe(box.Usd));
                foreach (var g in cards)
                {
                    if (g == null && Adviser.NoPicture(c)) continue; if (g == null && w.Use == "games") continue;
                    int need = Math.Max(g == null ? 450 : 0, Adviser.Watts(g, c)); PartChoice psu = keepPower && own.Own >= need ? null : supply(need); if (psu == null && !(keepPower && own.Own >= need)) continue;
                    int with = basis + (g == null || keepCard ? 0 : Safe(g.Usd)) + (psu == null ? 0 : Safe(psu.Usd));
                    foreach (var k in keepRam ? new List<PartList.Kit> { new PartList.Kit { Ddr = own.Ddr, Gb = have } } : kits.Where(k => k.Ddr == m.Ddr && k.Gb >= leastGb || k.Ddr == m.Ddr && w.Use == "work" && k.Gb >= 16 && w.Budget < 1100))
                    foreach (var s in keepSsd ? ssds.Take(1) : ssds)
                    {
                        int sum = with + (keepRam ? 0 : Safe(k.Usd)) + (keepSsd ? 0 : Safe(s.c)); low = Math.Min(low, sum); if (sum > w.Budget) continue;
                        var rig = new Rig { Core = c.Core, Work = c.Work, Game = c.Game, Card = g == null ? 0 : g.I, Gb = k.Gb, Drive = 4 }; double v;
                        if (w.Use == "games") v = Pace.Games(rig, w.Sharp) * (g.Gb <= 8 && w.Lines >= 1440 ? 0.9 : 1) ; else if (w.Use == "work") v = Pace.Work(rig) * (g == null ? 1 : 1 + 0.12 * Math.Min(1, g.I / 150.0)); else v = Pace.Everyday(rig) * 100 * (c.Cores >= 6 ? 1 : 0.97);
                        if (!keepSsd) v *= s.gb < 1000 ? 0.94 : s.gb >= 2000 ? 1.015 : 1; if (m.Kind.Socket == "AM4" || m.Kind.Socket == "LGA1700") v *= 0.97;   // no newer processors will come for these
                        // Nearly as fast for clearly less money is the better plan. In everyday use a fast PC and a very fast one feel the same.
                        double worth = v * Math.Pow(Math.Max(300, sum), w.Use == "everyday" ? -0.6 : -0.04); if (worth <= top) continue; top = worth;
                        best = new PcPlan { Cpu = c, Board = m, Card = g, Gb = k.Gb, Ddr = m.Ddr, SsdGb = keepSsd ? 0 : s.gb, Watts = psu == null ? own.Own : psu.Part.Watts, Score = v, Safe = sum };
                        best.Lines = Say(p, w, own, m, c, g, keepCard, cool, k, keepRam, s.s, s.gb, s.c, keepSsd, psu, box, keepCase, extra);
                    }
                }
            }
            if (best != null) { best.Lo = best.Lines.Where(x => x.Usd != null).Sum(x => x.Usd.Lo); best.Hi = Math.Max(best.Lo, best.Lines.Where(x => x.Usd != null).Sum(x => x.Usd.Hi)); }
            cheapest = low == int.MaxValue ? 0 : low; return best;
        }

        static List<PlanLine> Say(PartList p, Wish w, Adviser own, Main m, Chip c, Card g, bool keepCard, PartChoice cool, PartList.Kit k, bool keepRam, Ssd s, int gb, Cost sc, bool keepSsd, PartChoice psu, CaseModel box, bool keepCase, List<PlanLine> extra)
        {
            string stays = L.T("From this PC."); var l = new List<PlanLine>();
            l.Add(new PlanLine { Part = "Processor", Name = PartList.ChipWords(c), Buy = PartList.ChipWords(c), Usd = c.Usd, Why = Util.Plural(c.Cores, "core", "cores") + ". " + L.T(c.X3d ? "Its extra cache makes it one of the best for games." : w.Use == "work" && c.Cores >= 12 ? "Many cores for video, 3D and many programs at once." : g == null ? "It has graphics of its own, so no graphics card is needed." : "Fast enough for this graphics card.") });
            if (g != null) l.Add(new PlanLine { Part = "Graphics card", Name = PartList.CardWords(g), Buy = keepCard ? null : PartList.CardWords(g), Usd = keepCard ? null : g.Usd, Why = (keepCard ? stays + " " : "") + L.T(g.I >= 270 ? "Made for 3840 × 2160 (4K)." : g.I >= 155 ? "Good for 2560 × 1440 at high settings." : g.I >= 95 ? "Good for 1920 × 1080 at high settings." : g.I >= 38 ? "Good for 1920 × 1080 at medium settings." : "Only for older and simple games.") });
            l.Add(new PlanLine { Part = "Motherboard", Name = m.Name, Buy = PartList.MainWords(m), Usd = m.Usd, Why = L.F("Socket {0} for this processor, and slots for {1} memory.", m.Kind.Socket.Replace("-2", ""), m.Ddr) + (m.Kind.Socket == "AM5" ? " " + L.T("A faster processor can go in later.") : "") + (Adviser.Goes(c, m.Kind) == "*" ? " " + L.T("Ask the seller for one with a recent BIOS, or the PC may not start.") : "") });
            string ram = "2 x " + k.Gb / 2 + " GB " + k.Ddr; l.Add(keepRam ? new PlanLine { Part = "Memory", Name = k.Gb + " GB " + k.Ddr, Why = stays } : new PlanLine { Part = "Memory", Name = ram, Buy = PartList.KitWords(2, k.Gb / 2, k.Ddr, false), Usd = k.Usd, Why = L.T(k.Gb >= 64 ? "Room for long videos and large projects." : k.Gb >= 32 ? "Room for new games, or for photos and video." : "Enough for most games and programs. Two sticks, because one alone is slower.") });
            l.Add(keepSsd ? new PlanLine { Part = "Drive", Name = own == null || own.Has_("drives").Length == 0 ? L.T("Your drives") : own.Has_("drives"), Why = stays + " " + L.T("Back up your files first, and install Windows again.") } : new PlanLine { Part = "Drive", Name = PartList.SsdWords(s, gb), Buy = PartList.SsdWords(s, gb), Usd = sc, Why = L.T(gb >= 2000 ? "Room for many games or videos." : gb >= 1000 ? "Room for Windows, programs and several games." : "Room for Windows and programs. Large games fill it quickly.") });
            if (psu == null) l.Add(new PlanLine { Part = "Power supply", Name = own.Has_("power"), Why = stays + " " + L.T("Strong enough for these parts.") });
            else { var f = psu.Part.Psu; l.Add(new PlanLine { Part = "Power supply", Name = psu.Buy, Buy = psu.Buy, Usd = psu.Usd, Why = L.F("These parts need about {0} watts.", Adviser.Watts(g, c)) + (f != null && f.Facts.Length > 0 ? " " + f.Facts + "." : "") }); }
            if (cool != null) l.Add(new PlanLine { Part = "Processor cooler", Name = cool.Text.Split(':')[0], Buy = cool.Buy, Usd = cool.Usd, Why = L.T(Adviser.BoxCooler(c) ? "Quieter and better than the one in the box." : "This processor comes without one.") });
            l.Add(keepCase ? new PlanLine { Part = "Case", Name = L.T("Your case"), Why = stays + " " + L.T("It has to be a normal one, not that of a small or brand PC.") } : new PlanLine { Part = "Case", Name = box.Name, Buy = box.Name + " PC case", Usd = box.Usd, Why = L.F("Room for a graphics card of {0} mm.", box.Card) + " " + L.T("Any other normal case works too.") });
            l.AddRange(extra); return l;
        }

        // The planned PC as if Windows had read it, to look at it with the same rules as every other PC.
        internal static PcFacts Facts(PcPlan n, Wish w)
        {
            var f = new PcFacts { Cpu = n.Cpu.Name, Cores = n.Cpu.Cores, Threads = n.Cpu.T, Board = n.Board.Name, BoardMaker = "", Slots = 4, Chassis = 3, Uefi = true, Windows = "Microsoft Windows 11 Home", SizeC = 1000L << 30, FreeC = 900L << 30 };
            for (int i = 0; i < 2; i++) f.Ram.Add(new RamStick { Bytes = (long)n.Gb / 2 << 30, Type = n.Ddr == "DDR5" ? 34 : 26, Form = 8 }); f.RamVisible = (long)n.Gb << 30; if (n.Card != null) f.Gpus.Add(new GpuFacts { Name = Adviser.Maker(n.Card) + n.Card.Name, Vram = (long)n.Card.Gb << 30 });
            f.Drives.Add(new DriveFacts { Name = "SSD", Bus = "NVMe", Media = 4, Bytes = (long)Math.Max(500, n.SsdGb) * 1000000000L, Windows = true }); f.Screens.Add(new ScreenFacts { W = w.Lines * 16 / 9, H = w.Lines, Hz = 144, MaxHz = 144, Main = true }); return f;
        }

        static string H(string s) { return WebUtility.HtmlEncode(s ?? ""); }
        internal static string Money(PlanLine x) { return x.Usd == null ? L.T("nothing") : Cost.Big(x.Usd.Range); }
        internal static string AsText(PcPlan n, string total, string runs) { var sb = new StringBuilder(); sb.AppendLine(L.T("Plan for a new PC")); foreach (var x in n.Lines) sb.AppendLine("- " + L.T(x.Part) + ": " + x.Name + " (" + Money(x) + ")"); sb.AppendLine(total); if (runs.Length > 0) sb.AppendLine(runs); return sb.ToString(); }
        internal static string Html(PcPlan n, string total, string runs)
        {
            var sb = new StringBuilder(HtmlReport.Head(L.T("Plan for a new PC")).Replace("</style>", "button{font:600 14px 'Segoe UI',sans-serif;padding:8px 18px;border:0;border-radius:8px;background:#0b5bb5;color:#fff;cursor:pointer;margin-top:14px}@media print{button{display:none}}</style>")); sb.Append("<h1>" + H(L.T("Plan for a new PC")) + "</h1><div class=\"sub\">" + H(L.F("Made by Cantos PC Tuner {0} on {1}", Updater.CurrentText, DateTime.Now.ToString("f", L.Culture))) + "</div><button onclick=\"print()\">" + H(L.T("Print")) + "</button><p><b>" + H(total) + "</b></p>" + (runs.Length > 0 ? "<p>" + H(runs) + "</p>" : ""));
            sb.Append("<table><tr><th>" + H(L.T("Part")) + "</th><th>" + H(L.T("What to buy")) + "</th><th>" + H(L.T("Why this one")) + "</th><th>" + H(L.T("Price new")) + "</th></tr>"); foreach (var x in n.Lines) sb.Append("<tr><td>" + H(L.T(x.Part)) + "</td><td><b>" + H(x.Name) + "</b></td><td>" + H(x.Why) + "</td><td>" + H(Money(x)) + "</td></tr>"); return sb.Append("</table><p class=\"sub\">" + H(L.T(Small)) + "</p></main></body></html>").ToString();
        }
        internal const string Small = "Prices are from US shops and change every day, so look them up before you buy. Check that the case fits the board and the cooler, and buy where you can return it. A ready-made PC or a used one can cost less.";
    }

    // "Plan a new PC": how much money, what for, and what stays from this PC. The plan changes with every choice.
    class NewPcDialog : PartsDialog
    {
        readonly TextBox money; readonly ComboBox use, lines; readonly Dictionary<string, CheckBox> keep = new Dictionary<string, CheckBox>(); readonly CheckBox windows, screen; readonly FlowLayoutPanel parts, fast; readonly Label says, total, runs, more; readonly Button print, copy, keepIt; readonly GameList games; readonly Timer wait = new Timer { Interval = 350 };
        internal PcPlan Plan; static readonly int[] heights = { 1080, 1440, 2160 }; const int Wide = 860;

        public static void Open(IWin32Window owner, Adviser a, PartList p, Wish start = null) { using (var d = new NewPcDialog(a, p)) { if (start != null) d.Set(start); d.ShowDialog(owner); } }
        internal void Set(Wish w) { windows.Checked = w.Windows; screen.Checked = w.Screen; Set(w.Budget, w.Use, w.Lines, w.Keep.ToArray()); }

        internal NewPcDialog(Adviser a, PartList p) : base("Plan a new PC", Wide, a, p)
        {
            games = GameList.BuiltIn(p); var top = Part("What should it do, and what may it cost?", "It picks parts that fit each other and spends the money where it counts. Prices are from US shops. Nothing is bought here.");
            money = new TextBox { Width = Ui.S(90), BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.Sub, MaxLength = 7, Text = Settings.Get("planBudget") ?? "1200", Margin = new Padding(0, Ui.S(4), Ui.S(8), 0), AccessibleName = L.T("Money for it, in US dollars") };
            var row = Row(top, Word("Money for it, in US dollars"), money); foreach (int b in Planner.Budgets) { int n = b; var q = UpgradePane.Small(Cost.Usd(b), Cost.Usd(b), () => { money.Text = n.ToString(CultureInfo.InvariantCulture); Again(); }, Ui.S(200)); q.Margin = new Padding(0, Ui.S(2), Ui.S(6), 0); row.Controls.Add(q); }
            use = Ui.Combo(230); foreach (var u in Adviser.Uses) use.Items.Add(L.T(Adviser.UseName(u))); use.SelectedIndex = Math.Max(0, Array.IndexOf(Adviser.Uses, a.Use)); use.AccessibleName = L.T("What for?"); lines = Ui.Combo(230); lines.Items.AddRange(new object[] { L.T("1920 × 1080 (Full HD)"), "2560 × 1440", L.T("3840 × 2160 (4K)") }); lines.AccessibleName = L.T("Screen"); lines.SelectedIndex = 0;
            var now = a.PowerFor(null).Screen; lines.SelectedIndex = now > 3 ? 2 : now > 1.5 ? 1 : 0; Row(top, Word("What for?"), use, Word("Screen"), lines);
            var stay = new List<Control> { Word("Keep from this PC") }; Action<string, string, bool> tick = (k, name, can) => { if (!can) return; var c = keep[k] = Tick(name, false); c.CheckedChanged += (s, e) => Again(); stay.Add(c); };
            bool box = !a.Fixed && a.Brand == null && !a.Small; tick("graphics", "Graphics card", box && a.OwnCard && a.Card != null); tick("memory", "Memory", !a.Lap && (a.Ddr == "DDR4" || a.Ddr == "DDR5") && a.Now.Gb >= 8); tick("drives", "Drives", a.Now.Drive >= 3); tick("power", "Power supply", box && a.Own > 0); tick("case", "Case", box);
            if (stay.Count > 1) Row(top, stay.ToArray());
            windows = Tick("Windows license", false); screen = Tick("A screen", false); windows.CheckedChanged += (s, e) => Again(); screen.CheckedChanged += (s, e) => Again(); Row(top, Word("Buy with it"), windows, screen);
            says = Says(top);

            var low = Part("The plan", null); total = Says(low); total.Font = Theme.Bold; runs = Says(low); fast = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(8), 0, 0) }; low.Controls.Add(fast);
            parts = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(4), 0, 0) }; low.Controls.Add(parts); more = Says(low); low.Controls.Add(Line(L.T(Planner.Small), Theme.Base, Theme.Muted, 0, 10, Inside));
            print = Ui.Btn("Print or save", (s, e) => Print(), true); copy = Ui.Btn("Copy as text", (s, e) => { Lookup.Copy(Planner.AsText(Plan, total.Text, runs.Text)); Tell(says, Sev.Good, L.T("Copied. Paste it into a message or a note.")); }); foot.Controls.Add(print); foot.Controls.Add(copy); keepIt = Ui.Btn("Keep this plan", (s, e) => Keep()); foot.Controls.Add(keepIt); foot.Controls.Add(Ui.Btn("My plans", (s, e) => { var x = PlansDialog.Open(this, a, p); if (x != null) Set(x.Wish); }));
            use.SelectedIndexChanged += (s, e) => Again(); lines.SelectedIndexChanged += (s, e) => Again(); money.TextChanged += (s, e) => { wait.Stop(); wait.Start(); }; wait.Tick += (s, e) => { wait.Stop(); if (!closing) Again(); }; FormClosed += (s, e) => wait.Dispose(); Again(); Ready();
        }

        static Label Word(string s) { var l = Line(L.T(s), Theme.Base, Theme.Text, 0, 9, Ui.S(300)); l.Margin = new Padding(0, Ui.S(9), Ui.S(8), 0); return l; }

        internal Wish Wish { get { string d = new string(money.Text.Where(char.IsDigit).ToArray()); int n; var w = new Wish { Budget = int.TryParse(d, out n) ? Math.Min(n, 50000) : 0, Use = Adviser.Uses[use.SelectedIndex], Lines = heights[lines.SelectedIndex], Windows = windows.Checked, Screen = screen.Checked }; foreach (var k in keep) if (k.Value.Checked) w.Keep.Add(k.Key); return w; } }
        internal void Set(int budget, string u, int h, params string[] stay) { money.Text = budget.ToString(CultureInfo.InvariantCulture); use.SelectedIndex = Array.IndexOf(Adviser.Uses, u); lines.SelectedIndex = Array.IndexOf(heights, h); foreach (var k in keep) k.Value.Checked = stay.Contains(k.Key); Again(); }
        internal string Answer { get { return says.Text; } }
        internal string Money { get { return total.Text; } }
        internal string Runs { get { return runs.Text; } }
        internal string More { get { return more.Text; } }
        internal string[] CanKeep { get { return keep.Keys.ToArray(); } }

        internal void Again()
        {
            wait.Stop(); var w = Wish; int least; Plan = Planner.Best(p, a, w, out least); table.SuspendLayout(); parts.SuspendLayout(); Empty(parts); Bars(fast, "", new List<Gain>(), 0); if (w.Budget > 0) Settings.Set("planBudget", w.Budget.ToString(CultureInfo.InvariantCulture));
            print.Enabled = copy.Enabled = keepIt.Enabled = Plan != null; Tell(total, Sev.Info, ""); Tell(runs, Sev.Info, ""); Tell(more, Sev.Info, "");
            if (Plan == null)
            {
                Tell(says, Sev.Warn, !p.Priced ? L.T("The prices in the parts list are too old to plan with. Press Check again with internet.") : w.Budget == 0 ? L.T("Type how much it may cost.") : least == 0 ? L.T("No plan is possible with the parts that should stay.") : L.F("That isn't enough for a whole new PC for this: the least is about {0}. Keep parts of this PC, or look at What can I upgrade?.", Cost.Usd((int)Math.Ceiling(least / 10.0) * 10)));
                parts.ResumeLayout(true); table.ResumeLayout(true); return;
            }
            Tell(says, Sev.Info, ""); int left = w.Budget - Plan.Safe; string next = Next(w); Tell(total, Sev.Info, L.F("All together, new: {0} ({1}).", Plan.Total.Range, p.PriceDay) + (left >= 50 ? " " + L.F(next.Length > 0 ? "About {0} stays over." : "About {0} stays over: more money wouldn't change much here.", Cost.Usd(left / 10 * 10)) : ""));
            var mine = new Adviser(Planner.Facts(Plan, w), p, w.Use); if (w.Use == "games") Tell(runs, Sev.Info, L.F("Of the {0} games in the list: {1}.", games.Games.Count, WillItRun.Count(games.Games.Select(g => WillItRun.Judge(g, mine.PowerFor(null))))));
            var g_ = Pace.Kinds.OrderBy(k => k == w.Use ? 0 : 1).Select(k => new { k, x = Pace.Of(k, a.Now, w.Sharp), y = Pace.Of(k, Plan.Rig, w.Sharp) }).Where(q => q.x > 0 && q.y > 0).Select(q => new Gain { Kind = q.k, Ratio = q.y / q.x }).ToList(); Bars(fast, "Against the PC you have now", g_, Inside);
            int c1 = Ui.S(140), c3 = Ui.S(150), c4 = Math.Max(Ui.S(120), TextRenderer.MeasureText(L.T("Search online"), Theme.Base).Width + Ui.S(40)), c2 = Inside - c1 - c3 - c4;
            foreach (var x in Plan.Lines)
            {
                var line = x; var t = new TableLayoutPanel { ColumnCount = 4, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(8), 0, 0) }; foreach (int n in new[] { c1, c2, c3, c4 }) t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, n));
                t.Controls.Add(Line(L.T(x.Part), Theme.Base, Theme.Muted, 0, 2, c1 - Ui.S(8)), 0, 0); var name = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = Padding.Empty }; name.Controls.Add(Line(x.Name, Theme.Bold, Theme.Text, 0, 2, c2 - Ui.S(10))); name.Controls.Add(Line(x.Why, Theme.Base, Theme.Text, 0, 1, c2 - Ui.S(10))); t.Controls.Add(name, 1, 0);
                t.Controls.Add(Line(Planner.Money(x), Theme.Base, x.Usd == null ? Theme.Good : Theme.Text, 0, 2, c3 - Ui.S(8)), 2, 0); if (x.Buy != null) { var b = UpgradePane.Small(L.T("Search online"), x.Name, () => Do("search:" + line.Buy), c4); b.Margin = Padding.Empty; t.Controls.Add(b, 3, 0); } parts.Controls.Add(t);
            }
            Tell(more, Sev.Info, next); parts.ResumeLayout(true); table.ResumeLayout(true);
        }

        // What a little more money would bring, when it's worth saying.
        string Next(Wish w)
        {
            if (w.Use == "everyday") return ""; string say = "";
            foreach (int step in new[] { 100, 200, 300 }) { int x; var n = Planner.Best(p, a, new Wish { Budget = w.Budget + step, Use = w.Use, Lines = w.Lines, Windows = w.Windows, Screen = w.Screen, Keep = w.Keep }, out x); if (n == null) continue; int pct = Pace.Pct(n.Score / Plan.Score); if (pct < 10) continue; say = L.F("With {0} more it would be about {1}% faster ({2}).", Cost.Usd(step), pct, n.Card != null && (Plan.Card == null || n.Card.Name != Plan.Card.Name) ? n.Card.Name : n.Cpu.Name != Plan.Cpu.Name ? n.Cpu.Name : n.Gb != Plan.Gb ? n.Gb + " GB" : Adviser.Tb(n.SsdGb)); break; }
            return say;
        }

        internal void Keep() { var w = Wish; string n = Plans.NameFor(w); Tell(says, Plans.Keep(n, w) ? Sev.Good : Sev.Warn, Plans.Load().Any(x => x.Name == n) ? L.F("Kept as “{0}”. “My plans” compares it with others.", n) : L.F("There are {0} plans already. Remove one under “My plans” first.", Plans.Most)); }
        internal string Print() { string path = HtmlReport.Keep(Planner.Html(Plan, total.Text, runs.Text), L.T("Plan for a new PC") + " " + DateTime.Now.ToString("yyyy-MM-dd HHmm") + ".html"); Tell(says, Sev.Good, L.F("Saved, and open in your browser: {0}", path)); if (Power.Armed) Util.Open(path); return path; }
    }
}
