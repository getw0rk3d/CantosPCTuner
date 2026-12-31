using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace PCTuner
{
    // "Compare parts side by side": two or three graphics cards or processors, with their speed, what they need, what they
    // cost and what they'd do in this PC. The part in this PC can be one of them.
    partial class VersusDialog : PartsDialog
    {
        readonly ComboBox kind; readonly ComboBox[] who = new ComboBox[3]; readonly TableLayoutPanel sheet; readonly Label says; readonly GameList games; bool filling; PartChoice own_; internal List<string[]> Rows = new List<string[]>();
        const int Wide = 900, First = 190;

        public static void Open(IWin32Window owner, Adviser a, PartList p, string first = null) { using (var d = new VersusDialog(a, p, first)) d.ShowDialog(owner); }

        internal VersusDialog(Adviser a, PartList p, string first = null) : base("Compare parts side by side", Wide, a, p)
        {
            games = GameList.BuiltIn(p);
            var top = Part("Which ones?", "Pick two or three. The bars show how each compares with the first one. The numbers for speed are rough ones of our own.");
            kind = Ui.Combo(220); foreach (var n in KindNames) kind.Items.Add(L.T(n)); kind.AccessibleName = L.T("What to compare"); kind.SelectedIndex = Math.Max(0, Array.IndexOf(kinds, first)); Row(top, kind);
            var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(8), 0, 0) };
            for (int i = 0; i < 3; i++) { var c = who[i] = Ui.Combo(250); c.Width = (Inside - Ui.S(24)) / 3; c.Margin = new Padding(0, 0, Ui.S(8), 0); c.MaxDropDownItems = 18; c.AccessibleName = L.F("Part {0}", i + 1); row.Controls.Add(c); }
            top.Controls.Add(row); says = Says(top); says.Font = Theme.Bold;
            var low = Part(null, null); sheet = new TableLayoutPanel { ColumnCount = 4, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = Padding.Empty }; low.Controls.Add(sheet);
            kind.SelectedIndexChanged += (s, e) => { Fill(); Again(); }; foreach (var c in who) c.SelectedIndexChanged += (s, e) => { if (!filling) Again(); };
            foot.Controls.Add(Ui.Btn("Copy as text", (s, e) => { Lookup.Copy(AsText()); Tell(says, Sev.Good, L.T("Copied. Paste it into a message or a note.")); }));
            Fill(); Again(); Ready();
        }

        bool Cards { get { return KindNow == "graphics"; } }
        bool Chips { get { return KindNow == "processor"; } }

        // All parts of that kind, the strongest first. To start with: this PC's own, the one to look at first and the next better one.
        void Fill()
        {
            filling = true; string k = KindNow; var l = new List<PartChoice>(); string own = !Cards && !Chips ? null : Cards ? (a.OwnCard && a.Card != null ? PartList.CardWords(a.Card) : null) : a.Cpu.Core > 0 && !a.Cpu.Mobile ? Adviser.Short(a.Cpu.Name) : null;
            if (Cards) { foreach (var c in p.Cards.OrderByDescending(c => c.Use != null || c.Usd != null).ThenByDescending(c => c.I)) l.Add(new PartChoice { Buy = PartList.CardWords(c), Part = p.Part(PartList.CardWords(c)), Usd = c.Usd, Text = c.Name + " " + c.Gb + " GB" }); }
            else if (!Chips) l = Others(k);
            else foreach (var c in p.Everyone.OrderBy(c => c.Used).ThenByDescending(c => c.Game)) l.Add(new PartChoice { Buy = PartList.ChipWords(c), Part = p.Part(PartList.ChipWords(c)), Usd = c.Usd, Text = c.Name });
            if (Cards || Chips) l = l.Where(x => x.Part != null && (Cards ? x.Part.Card != null : x.Part.Chip != null)).GroupBy(x => x.Text).Select(g => g.First()).ToList();
            PartChoice mine = null; if (own != null) { var f = p.Part(own); if (f != null && (Cards ? f.Card != null : f.Chip != null)) { l.RemoveAll(x => x.Part.Name == f.Name); mine = new PartChoice { Buy = own, Part = f, Text = L.F("In this PC: {0}", Cards ? a.Card.Name + " " + a.Card.Gb + " GB" : own), Usd = p.Price(own) }; l.Insert(0, mine); } } own_ = mine;
            var ideas = !Cards && !Chips ? new List<string>() : a.All().Where(u => u.Key == k || k == "processor" && u.Key == "board").SelectMany(u => u.Offers.Where(o => o.Buy != null).OrderBy(o => o.Pick ? 0 : 1)).SelectMany(o => o.Buy).Select(b => p.Part(b)).Where(x => x != null && x.Key == k).Select(x => x.Name).Distinct().ToList();
            var sold = l.Where(x => x != mine && x.Usd != null).ToList(); if (ideas.Count < 3) ideas.AddRange(sold.Where((x, i) => i % Math.Max(1, sold.Count / 3) == 1).Select(x => x.Part.Name));
            int from = mine == null ? 0 : 1; for (int i = 0; i < 3; i++) { var c = who[i]; c.Items.Clear(); if (i == 2) c.Items.Add(new PartChoice { Text = L.T("Only two") }); foreach (var x in l) c.Items.Add(x); c.DropDownWidth = Math.Max(c.Width, l.Count == 0 ? 0 : l.Max(x => TextRenderer.MeasureText(x.Text, c.Font).Width) + Ui.S(30)); }
            var starts = !Cards && !Chips ? Starts(k, l).ToList() : (mine != null ? new[] { mine.Part.Name } : new string[0]).Concat(ideas).Distinct().Take(3).ToList();
            for (int i = 0; i < 3; i++) { var items = who[i].Items.Cast<PartChoice>().ToList(); int at = i < starts.Count ? items.FindIndex(x => x.Part != null && (x.Part.Name == starts[i] || x.Text == starts[i])) : -1; if (items.Count > 0) who[i].SelectedIndex = Math.Max(0, at >= 0 ? at : i == 2 ? 0 : Math.Min(i, items.Count - 1)); }
            filling = false;
        }

        internal void Pick(int i, string name) { var items = who[i].Items.Cast<PartChoice>().ToList(); who[i].SelectedIndex = Math.Max(0, items.FindIndex(x => x.Part != null && (x.Part.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 || x.Text.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0))); }
        internal void Kind(string k) { kind.SelectedIndex = Array.IndexOf(kinds, k); }
        internal string Answer { get { return says.Text; } }
        List<PartChoice> Chosen { get { return who.Select(c => (PartChoice)c.SelectedItem).Where(x => x != null && x.Part != null).ToList(); } }

        void Again()
        {
            var l = Chosen; table.SuspendLayout(); sheet.SuspendLayout(); Empty(sheet); sheet.RowStyles.Clear(); sheet.RowCount = 0; Rows.Clear();
            int w = (Inside - Ui.S(First)) / Math.Max(1, l.Count) - Ui.S(10); sheet.ColumnStyles.Clear(); sheet.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(First))); for (int i = 0; i < 3; i++) sheet.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, i < l.Count ? w + Ui.S(10) : 0));
            Line("", l.Select(x => Cards || Chips ? x.Part.Name : x.Text).ToArray(), null, w, true);
            if (l.Count > 0) { if (Cards) CardRows(l, w); else if (Chips) ChipRows(l, w); else OtherRows(KindNow, l, w); Buttons(l, w); }
            Tell(says, Sev.Info, l.Count < 2 ? L.T("Pick two parts above.") : !Cards && !Chips ? OtherVerdict(KindNow, l) : Cards ? Verdict(l, x => x.Part.Card.I, "In games") : Verdict(l, x => a.Use == "work" ? x.Part.Chip.Work : a.Use == "games" ? x.Part.Chip.Game : x.Part.Chip.Core, a.Use == "work" ? "In heavy work" : a.Use == "games" ? "In games" : "In everyday use"));
            sheet.ResumeLayout(true); table.ResumeLayout(true);
        }

        void CardRows(List<PartChoice> l, int w)
        {
            double one = l[0].Part.Card.I; Bars("Speed of the card alone", l.Select(x => x.Part.Card.I / one).ToArray(), w);
            if (!a.Fixed) { var g = l.Select(x => Games(x)).ToArray(); if (g.All(x => x > 0)) Bars("Games on this PC, against now", g, w, false); }
            var runs = l.Select(x => games.Games.Count(q => WillItRun.Judge(q, a.PowerFor(new List<Found> { x.Part })).Level == Plays.Well)).ToArray(); if (!a.Fixed && games.Games.Count > 0) Line("Games in the list that run well", runs.Select(n => L.F("{0} of {1}", n, games.Games.Count)).ToArray(), Top(runs.Select(n => (double)n), true), w);
            Line("Memory of its own", l.Select(x => x.Part.Card.Gb + " GB").ToArray(), Top(l.Select(x => (double)x.Part.Card.Gb), true), w);
            Line("Takes at most", l.Select(x => L.F("{0} watts", x.Part.Card.W)).ToArray(), Top(l.Select(x => (double)x.Part.Card.W), false), w);
            Line("Power supply it should have", l.Select(x => x.Part.Card.Slot ? L.T("any") : L.F("{0} watts", x.Part.Card.Psu)).ToArray(), null, w);
            Costs(l, x => x.Part.Card.I, w);
            Line("Good for", l.Select(x => L.T(x.Part.Card.I >= 270 ? "3840 × 2160 (4K)" : x.Part.Card.I >= 155 ? "2560 × 1440, high settings" : x.Part.Card.I >= 95 ? "1920 × 1080, high settings" : x.Part.Card.I >= 38 ? "1920 × 1080, medium settings" : "older and simple games")).ToArray(), null, w);
            Fits(l, w);
        }

        void ChipRows(List<PartChoice> l, int w)
        {
            Chip one = l[0].Part.Chip; Bars("Games", l.Select(x => x.Part.Chip.Game / one.Game).ToArray(), w); Bars("Heavy work", l.Select(x => x.Part.Chip.Work / one.Work).ToArray(), w); Bars("Everyday use", l.Select(x => x.Part.Chip.Core / one.Core).ToArray(), w);
            if (!a.Fixed) { var g = l.Select(x => Games(x)).ToArray(); if (g.All(x => x > 0)) Bars("Games on this PC, against now", g, w, false); }
            Line("Cores", l.Select(x => x.Part.Chip.E > 0 ? L.F("{0} fast and {1} small", x.Part.Chip.P, x.Part.Chip.E) : x.Part.Chip.Cores.ToString(CultureInfo.InvariantCulture)).ToArray(), null, w);
            Line("Goes into a board with", l.Select(x => L.F("socket {0}", (x.Part.Chip.Socket ?? "?").Replace("-2", ""))).ToArray(), null, w);
            Line("Power, as its maker says", l.Select(x => x.Part.Chip.W > 0 ? L.F("{0} watts", x.Part.Chip.W) : "?").ToArray(), Top(l.Select(x => (double)x.Part.Chip.W), false), w);
            Line("Cooler in the box", l.Select(x => L.T(Adviser.BoxCooler(x.Part.Chip) ? "usually yes" : "no")).ToArray(), null, w);
            Costs(l, x => a.Use == "work" ? x.Part.Chip.Work : x.Part.Chip.Game, w); Fits(l, w);
        }

        double Games(PartChoice x) { var g = a.Gains(new[] { x.Part }).FirstOrDefault(q => q.Kind == "games"); return g == null ? 0 : g.Ratio; }

        void Costs(List<PartChoice> l, Func<PartChoice, double> speed, int w)
        {
            if (!p.Priced || !l.Any(x => x.Usd != null)) return; Line("Price new", l.Select(x => x.Usd == null ? L.T("not known") : Cost.Big(x.Usd.Range)).ToArray(), Top(l.Select(x => x.Usd == null ? 0 : (double)x.Usd.Lo), false), w);
            var each = l.Select(x => x.Usd == null ? 0 : speed(x) / ((x.Usd.Lo + x.Usd.Hi) / 2.0)).ToArray(); double best = each.Max(); if (each.Count(x => x > 0) >= 2) Line("Speed for the money", each.Select(x => x <= 0 ? "–" : x >= best * 0.995 ? L.T("the most") : L.F("{0}% less", Math.Max(1, (int)Math.Round((1 - x / best) * 100)))).ToArray(), Top(each, true), w);
        }

        void Fits(List<PartChoice> l, int w)
        {
            var o = l.Select(x => a.For(x.Part, a.With(new[] { x.Part }), x.Buy)).ToList(); Row_("In this PC", o.Select((x, i) => l[i] == own_ ? L.T("You already have this one") : x.Fit).ToArray(), i => Theme.For(l[i] == own_ ? Sev.Info : o[i].FitSev), w, Theme.Bold);
        }

        void Buttons(List<PartChoice> l, int w)
        {
            int r = sheet.RowCount++; for (int i = 0; i < l.Count; i++)
            {
                var x = l[i]; var f = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MaximumSize = new Size(w, 0), BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(12), 0, 0) };
                f.Controls.Add(Stores.Button(x.Buy, x.Part.Name, w)); f.Controls.Add(UpgradePane.Small(L.T("Search online"), x.Part.Name, () => Do("search:" + x.Buy), w)); Button b = null; Action name = () => { bool on = Shop.Has(new[] { x.Buy }); b.Text = on ? "✓ " + L.T("On my list") : L.T("Add to my list"); b.AccessibleName = b.Text + ": " + x.Part.Name; b.ForeColor = on ? Theme.Good : Theme.Text; };
                b = UpgradePane.Small("", x.Part.Name, () => { if (!Shop.Toggle(new[] { x.Buy })) { Tell(says, Sev.Warn, L.F("The shopping list is full ({0} parts). Remove something first.", Shop.Most)); return; } name(); }, w); name(); f.Controls.Add(b); sheet.Controls.Add(f, i + 1, r);
            }
        }

        // Which of them are the best in a row: none when they're all the same.
        static bool[] Top(IEnumerable<double> all, bool high) { var l = all.ToList(); var known = l.Where(x => x > 0).ToList(); if (known.Count < 2 || known.Max() - known.Min() < known.Max() * 0.005) return null; double best = high ? known.Max() : known.Min(); return l.Select(x => x > 0 && Math.Abs(x - best) < 1e-9).ToArray(); }

        void Line(string name, string[] cells, bool[] best, int w, bool head = false) { Row_(name, cells, i => best != null && best[i] ? Theme.Good : Theme.Text, w, head ? Theme.Bold : null, best); }

        void Row_(string name, string[] cells, Func<int, Color> shade, int w, Font f, bool[] best = null)
        {
            int r = sheet.RowCount++; string t = name.Length == 0 ? "" : L.T(name); Rows.Add(new[] { t }.Concat(cells).ToArray()); sheet.Controls.Add(Line(t, Theme.Base, Theme.Muted, 0, 8, Ui.S(First - 12)), 0, r);
            for (int i = 0; i < cells.Length; i++) sheet.Controls.Add(Line(cells[i], f ?? (best != null && best[i] ? Theme.Bold : Theme.Base), shade(i), 0, 8, w), i + 1, r);
        }

        void Bars(string name, double[] ratio, int w, bool first = true)
        {
            int r = sheet.RowCount++; string t = L.T(name); Func<int, string> value = i => first && i == 0 ? "100%" : Pace.Say(ratio[i]); Rows.Add(new[] { t }.Concat(ratio.Select((x, i) => value(i))).ToArray()); sheet.Controls.Add(Line(t, Theme.Base, Theme.Muted, 0, 8, Ui.S(First - 12)), 0, r); double most = ratio.Max();
            for (int i = 0; i < ratio.Length; i++) { var b = new SpeedBar("", ratio[i], most, w, Theme.Panel, null, value(i)); b.Margin = new Padding(Ui.S(3), Ui.S(6), 0, 0); b.AccessibleName = t + ": " + value(i); sheet.Controls.Add(b, i + 1, r); }
        }

        // One sentence: which is the fastest, by how much, and what that costs.
        string Verdict(List<PartChoice> l, Func<PartChoice, double> speed, string where)
        {
            var o = l.OrderByDescending(speed).ToList(); var top = o[0]; var next = o[1]; int more = Pace.Pct(speed(top) / speed(next)); string s = L.T(where) + ": " + (more == 0 ? L.F("the {0} and the {1} are about as fast.", top.Part.Name, next.Part.Name) : L.F("the {0} is about {1}% faster than the {2}.", top.Part.Name, more, next.Part.Name));
            if (p.Priced && top.Usd != null && next.Usd != null) { double c = (top.Usd.Lo + top.Usd.Hi) / (double)(next.Usd.Lo + next.Usd.Hi); int d = Pace.Pct(c); s += " " + (d > 0 ? L.F("It costs about {0}% more.", d) : d < 0 ? L.F("It even costs about {0}% less.", -d) : L.T("They cost about the same.")); }
            return s;
        }

        internal string AsText() { var l = Rows.Skip(1).Select(r => r[0] + ": " + string.Join(" | ", r.Skip(1))); return string.Join("\r\n", new[] { string.Join(" | ", Rows[0].Skip(1)) }.Concat(l).Concat(new[] { says.Text })); }
    }
}
