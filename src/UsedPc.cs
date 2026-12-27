using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PCTuner
{
    // A whole used PC from an ad: what its parts are worth used, whether the price is fair, what's weak in it, and what the
    // same money buys new. Prices come from the parts list; used prices of most parts are worked out from the new ones.
    class UsedPc
    {
        public List<Found> Parts = new List<Found>(); public int Asked, Lo, Hi; public bool Laptop, Fresh; public Rig Rig = new Rig(); public List<Finding> Notes = new List<Finding>(), Ask = new List<Finding>(); public string Price = "", Verdict = ""; public Sev Sev = Sev.Info, PriceSev = Sev.Info; public PcPlan New; public int Least;   // Least: what the cheapest new one costs, when this money isn't enough for one
        public List<KeyValuePair<string, Cost>> Worth = new List<KeyValuePair<string, Cost>>();
        const RegexOptions I = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        internal const string LaptopWords = @"\blaptops?\b|\bnotebook\b|port[aá]til|macbook|thinkpad|ideapad|\bzenbook|vivobook|\bXPS 1[3-7]\b|\bnitro (?:v|5|16)\b|\bLOQ\b|\blegion (?:5|7|slim|pro)\b|omen (?:15|16|17)|\bcyborg 15|\bkatana\b|\bgalaxy book|surface (?:laptop|pro|book)|\binspiron 1[3-7]|\bpavilion 1[3-7]|\bROG (?:strix g1|zephyrus|flow)|\bTUF (?:gaming )?[AF]1[5-8]\b|1[3-8](?:\.\d)?\s?(?:""|-?inch|in\b|pulgadas)";

        static Cost Part(Cost c, double lo, double hi) { return c == null ? null : Cost.Of(Round(c.Lo * lo), Round((c.From ? c.Lo * 1.1 : c.Hi) * hi)); }
        static int Round(double v) { return Math.Max(5, (int)Math.Round(v / 5) * 5); }

        // What one part of it is worth used. Null: it can't be said.
        internal static Cost Used(Found x, PartList p)
        {
            var now = p.Price(x, x.Text);
            switch (x.Key)
            {
                case "graphics":
                    if (x.Card == null || x.Laptop) return null; if (x.Card.Used != null) return x.Card.Used.From ? Part(x.Card.Used, 0.9, 1.05) : x.Card.Used; if (now != null) return Part(now, 0.55, 0.75);
                    var like = p.Cards.Where(c => c.Usd != null && c.I >= x.Card.I * 0.95).OrderBy(c => c.Usd.Lo).FirstOrDefault(); return like == null ? null : Cost.Of(Round(like.Usd.Lo * 0.3 * Math.Min(1, x.Card.I * 1.2 / like.I)), Round(like.Usd.Lo * 0.55 * Math.Min(1, x.Card.I * 1.2 / like.I)));
                case "processor":
                    if (x.Chip == null || x.Chip.Core <= 0) return null; if (now != null) return Part(now, 0.45, 0.7);
                    var chip = p.Everyone.Where(c => c.Usd != null && c.Game >= x.Chip.Game * 0.95).OrderBy(c => c.Usd.Lo).FirstOrDefault(); if (chip == null) return null; double r = Math.Min(1, Math.Pow(x.Chip.Game / chip.Game, 1.5)); return Cost.Of(Round(chip.Usd.Lo * 0.3 * r), Round(chip.Usd.Lo * 0.65 * r));
                case "memory":
                    if (now != null) return Part(now, 0.5, 0.75); int gb = x.Gb * Math.Max(1, x.Sticks); var kit = p.Kits.Where(k => k.Form == (x.Laptop ? "laptop" : "desktop") && (k.Ddr == x.Ddr || x.Ddr == null)).OrderBy(k => Math.Abs(k.Gb - gb)).FirstOrDefault();
                    if (gb == 0) return null; if (x.Ddr == "DDR3") return Cost.Of(Math.Max(5, gb), Math.Max(10, gb * 2)); return kit == null ? null : Cost.Of(Round(kit.Usd.Lo * 0.5 * gb / kit.Gb), Round(kit.Usd.Lo * 0.75 * gb / kit.Gb));
                case "drives":
                    if (x.Kind == "hdd") return Cost.Of(10, 15 + Math.Min(60, x.Gb / 100)); if (now != null) return Part(now, 0.45, 0.65); if (x.Gb == 0) return null;
                    var one = p.Ssds.Where(s => s.Usd != null).SelectMany(s => s.Usd).OrderBy(u => Math.Abs(u.Key - x.Gb)).ThenBy(u => u.Value.Lo).Select(u => (KeyValuePair<int, Cost>?)u).FirstOrDefault(); return one == null ? null : Cost.Of(Round(one.Value.Value.Lo * 0.4 * Math.Min(1.2, x.Gb / (double)one.Value.Key)), Round(one.Value.Value.Lo * 0.6 * Math.Min(1.2, x.Gb / (double)one.Value.Key)));
                case "board": return now != null ? Part(now, 0.4, 0.65) : Cost.Of(30, 70);
                case "power": return now != null ? Part(now, 0.35, 0.6) : Cost.Of(20, 45);
                case "cooler": return now != null ? Part(now, 0.4, 0.7) : Cost.Of(10, 30);
                case "case": return now != null ? Part(now, 0.35, 0.6) : Cost.Of(20, 45);
                default: return null;
            }
        }

        public static UsedPc Look(string text, PartList p, string use)
        {
            var u = new UsedPc { Parts = Ad.Read(text, p), Asked = Ad.Price(text), Laptop = Regex.IsMatch(text ?? "", LaptopWords, I) }; Func<string, Found> one = k => u.Parts.FirstOrDefault(x => x.Key == k);
            u.Fresh = Regex.IsMatch(text ?? "", @"\bsealed\b|brand.new|\bnew in box\b|\bnuev[oa]\b|\bwarranty until|\brefurbished\b|reacondicionad[oa]", I) && !Regex.IsMatch(text ?? "", @"like new|como nuev[oa]", I);
            var cpu = one("processor"); var card = one("graphics"); var ram = one("memory"); var drives = u.Parts.Where(x => x.Key == "drives").ToList(); var power = one("power"); var board = one("board");
            if (u.Parts.Any(x => x.Laptop && x.Key == "graphics") || cpu != null && cpu.Chip != null && cpu.Chip.Mobile) u.Laptop = true;
            if (cpu == null && card == null) return u;
            // How fast it is.
            if (cpu != null && cpu.Chip != null && cpu.Chip.Core > 0) { u.Rig.Core = cpu.Chip.Core; u.Rig.Work = cpu.Chip.Work; u.Rig.Game = cpu.Chip.Game; }
            u.Rig.Card = card == null || card.Card == null ? (card == null ? 5 : LaptopAdvice.Speed(card)) : card.Card.I * (u.Laptop || card.Laptop ? 0.75 : 1); u.Rig.Gb = ram == null ? 0 : ram.Gb * Math.Max(1, ram.Sticks); u.Rig.Drive = drives.Any(d => d.Kind == "nvme") ? 4 : drives.Any(d => d.Kind != "hdd" && d.Kind != "usb") ? 3 : drives.Any(d => d.Kind == "hdd") ? 1 : 0;

            // What the parts are worth used. What the ad doesn't name is counted as simple ones.
            foreach (var x in u.Parts) { var c = Used(x, p); if (c != null) u.Worth.Add(new KeyValuePair<string, Cost>(x.Name, c)); }
            if (!u.Laptop) { var rest = new[] { "board", "power", "case", "cooler" }.Where(k => one(k) == null).ToArray(); if (rest.Length > 0) u.Worth.Add(new KeyValuePair<string, Cost>(L.T("Board, case and what the ad doesn't name"), Cost.Of(rest.Length * 18, rest.Length * 38))); }
            u.Lo = u.Worth.Sum(x => x.Value.Lo); u.Hi = u.Worth.Sum(x => x.Value.Hi); if (u.Fresh) { u.Lo = (int)(u.Lo * 1.2); u.Hi = (int)(u.Hi * 1.4); }

            Action<Sev, string, string> say = (s, t, d) => u.Notes.Add(new Finding(s, "Used", t, d, null));
            // What's weak in it.
            if (cpu == null) say(Sev.Warn, L.T("The ad doesn't name the processor"), L.T("Ask for its full name, like i5-12400. “Core i7” alone says nothing: the first ones are from 2008."));
            else if (cpu.Chip != null && cpu.Chip.Core > 0)
            {
                if (cpu.Chip.Win11 == false) say(Sev.Bad, L.T("Its processor is too old for Windows 11"), L.T("Windows 10 doesn't get security updates any more. Only take it for very little money, or for Linux."));
                else if (cpu.Chip.Game < 75) say(Sev.Warn, L.T("Its processor is slow by today's measure"), L.T("Fine for the web, letters and video. Not for new games or heavy work."));
                else say(Sev.Good, L.F("{0} is still a good processor", cpu.Name), "");
            }
            else say(Sev.Info, L.F("{0} isn't in the parts list", cpu.Name), L.T("Look up how old it is before you buy."));
            if (u.Rig.Gb == 0) say(Sev.Warn, L.T("The ad doesn't say how much memory it has"), L.T("Ask. 16 GB is what you want today, and more memory is expensive now.")); else if (u.Rig.Gb < 8) say(Sev.Bad, L.F("{0} GB of memory is too little", u.Rig.Gb), L.T("Count what more memory costs with the price.")); else if (u.Rig.Gb < 16) say(Sev.Warn, L.F("Only {0} GB of memory", u.Rig.Gb), L.T("Enough for the web and letters. Games and many tabs want 16 GB.")); else say(Sev.Good, L.F("{0} GB of memory is enough", u.Rig.Gb), "");
            if (u.Rig.Drive == 1) say(Sev.Warn, L.T("Windows is on a hard disk"), L.T("That makes any PC feel slow. Count an SSD with the price.")); else if (u.Rig.Drive == 0) say(Sev.Warn, L.T("The ad doesn't say what drive it has"), L.T("Ask whether it's an SSD, and how big.")); else { int gb = drives.Where(d => d.Kind != "hdd").Sum(d => d.Gb); if (gb > 0 && gb < 400) say(Sev.Info, L.F("The SSD is small: {0} GB", gb), L.T("Windows and a few programs fill it. One big game can take 150 GB.")); }
            if (card == null) say(use == "games" ? Sev.Bad : Sev.Info, L.T("No graphics card named"), L.T("Then it's only for older and simple games.")); else if (card.Card != null && use == "games") { if (card.Card.I < 38) say(Sev.Warn, L.F("The {0} is too slow for new games", card.Card.Name), L.T("Older and simple games are fine.")); else if (card.Card.Gb <= 4) say(Sev.Warn, L.F("The graphics card has only {0} GB of its own memory", card.Card.Gb), L.T("New games want 8 GB or more.")); else say(Sev.Good, L.F("The {0} plays {1}", card.Card.Name, card.Card.I >= 155 ? L.T("new games at 2560 × 1440") : card.Card.I >= 95 ? L.T("new games at 1920 × 1080 with high settings") : L.T("most games at 1920 × 1080 with medium settings")), ""); }
            if (!u.Laptop && card != null && card.Card != null && !card.Card.Slot) { if (power == null) say(Sev.Warn, L.T("The ad doesn't name the power supply"), L.F("Ask for a photo of its label. This card should have {0} watts from a known brand; a no-name one can take other parts with it when it fails.", card.Card.Psu)); else if (power.Watts > 0 && power.Watts < card.Card.Psu - 50) say(Sev.Bad, L.F("{0} watts is too little for this graphics card", power.Watts), L.F("Its maker asks for {0}.", card.Card.Psu)); }
            if (!u.Laptop && board != null && board.Board != null && (board.Board.Socket == "AM5")) say(Sev.Good, L.T("A faster processor can go in later"), L.T("Its board is for AMD's present processors."));

            // The price.
            if (u.Asked > 0 && u.Worth.Count > 0 && !u.Laptop)
            {
                string worth = L.F("Used, its parts are worth about {0} to {1}.", Cost.Usd(u.Lo), Cost.Usd(u.Hi)); double mid = (u.Lo + u.Hi) / 2.0; string head = L.F("They ask {0}.", Cost.Usd(u.Asked)) + " ";
                if (u.Asked < u.Lo * 0.55) { u.PriceSev = Sev.Warn; u.Price = head + L.T("That's suspiciously cheap.") + " " + worth + " " + L.T("Be careful: pay only after you've seen it working, and never in advance."); }
                else if (u.Asked <= mid * 0.92) { u.PriceSev = Sev.Good; u.Price = head + L.T("That's a good price.") + " " + worth; } else if (u.Asked <= u.Hi * 1.1) { u.PriceSev = Sev.Good; u.Price = head + L.T("That's a normal price.") + " " + worth; }
                else { u.PriceSev = u.Asked > u.Hi * 1.4 ? Sev.Bad : Sev.Warn; u.Price = head + L.T("That's too much.") + " " + worth + " " + L.F("Offer about {0}.", Cost.Usd(Round(mid / 5) * 5)); }
                int least; var w = new Wish { Budget = u.Asked, Use = use, Windows = false }; u.New = Planner.Best(p, null, w, out least); if (u.New == null) u.Least = least;
            }
            else if (u.Worth.Count > 0 && !u.Laptop) { u.Price = L.F("Used, its parts are worth about {0} to {1}.", Cost.Usd(u.Lo), Cost.Usd(u.Hi)) + " " + L.T("Type the price behind the ad, like $450, to compare."); }

            // What to do before paying.
            Action<string> ask = t => u.Ask.Add(new Finding(Sev.Info, "Used", L.T(t), "", null));
            ask("See it running: Windows on the screen, not only lights in the case. Meet where there's a socket."); ask("Put this program on a USB stick and take it with you: This PC shows what's really inside, and Drive health how worn the drive is.");
            if (card != null && !u.Laptop) ask("Let the graphics card test run for 5 minutes. A card that shows spots or shuts the PC down is broken.");
            if (u.Laptop) ask("Look at the battery under This PC: less than 70% left means a new battery soon. Try every key, the charger and the hinges.");
            ask("Windows has to be activated (Settings, System, Activation), and the seller has to be signed out of it."); ask("A PC from an office can have a password in its BIOS or be managed by the company. Restart it and see whether it asks for one.");
            int bad = u.Notes.Count(n => n.Sev == Sev.Bad), warn = u.Notes.Count(n => n.Sev == Sev.Warn); u.Sev = bad > 0 || u.PriceSev == Sev.Bad ? Sev.Bad : warn > 1 || u.PriceSev == Sev.Warn ? Sev.Warn : Sev.Good;
            u.Verdict = L.T(u.Sev == Sev.Bad ? "Better not, or only for much less." : u.Sev == Sev.Warn ? "Maybe: ask about the points below first." : "Looks good. Check it before you pay."); return u;
        }

        // How much faster or slower than another PC, main use first.
        internal static List<Gain> Against(Rig other, Rig mine, string use) { return Pace.Kinds.OrderBy(k => k == use ? 0 : 1).Select(k => new { k, x = Pace.Of(k, other, 1), y = Pace.Of(k, mine, 1) }).Where(q => q.x > 0 && q.y > 0).Select(q => new Gain { Kind = q.k, Ratio = q.y / q.x }).ToList(); }
    }

    class UsedPcDialog : PartsDialog
    {
        readonly TextBox box; readonly ComboBox use; readonly Label says, price, fresh; readonly FlowLayoutPanel fast, notes, worth, ask; readonly Panel low, high; internal UsedPc Now;
        public static void Open(IWin32Window owner, Adviser a, PartList p) { using (var d = new UsedPcDialog(a, p)) d.ShowDialog(owner); }

        internal UsedPcDialog(Adviser a, PartList p) : base("Check a used PC", 780, a, p)
        {
            var top = Part("What does the ad say?", "Paste the whole ad, with the price in dollars. It says what the parts are worth used, what's weak in it, and what the same money buys new. Nothing is sent anywhere.");
            box = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, MaxLength = Ad.Most, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.Sub, Size = new Size(Inside, Ui.S(92)), Margin = new Padding(0, Ui.S(10), 0, 0), AccessibleName = L.T("What does the ad say?") }; Ui.DarkScroll(box); top.Controls.Add(box);
            top.Controls.Add(Line(L.F("For example: {0}", "Gaming PC Ryzen 5 5600, RTX 3060 12GB, 16GB DDR4, 1TB NVMe SSD, 650W, $480"), Theme.Base, Theme.Muted, 0, 6, Inside));
            use = Ui.Combo(230); foreach (var q in Adviser.Uses) use.Items.Add(L.T(Adviser.UseName(q))); use.SelectedIndex = Math.Max(0, Array.IndexOf(Adviser.Uses, a.Use)); use.AccessibleName = L.T("What for?");
            var go = Ui.Btn("Check it", (s, e) => Check(), true); Row(top, go, Word("What for?"), use); use.SelectedIndexChanged += (s, e) => { if (Now != null) Check(); }; says = Says(top); price = Says(top); price.Font = Theme.Base; fresh = Says(top); fresh.Font = Theme.Base;
            var c = Part(null, null); high = c; fast = Flow(c); notes = Flow(c); var d = Part("Before you pay", null); low = d; ask = Flow(d); worth = Flow(d); high.Visible = low.Visible = false; Shown += (s, e) => box.Focus(); Ready();
        }

        static FlowLayoutPanel Flow(Control to) { var f = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(4), 0, 0) }; to.Controls.Add(f); return f; }
        internal string Answer { get { return says.Text; } }
        internal string Price { get { return price.Text; } }
        internal string Fresh { get { return fresh.Text; } }
        internal void Check(string text, string u) { box.Text = text; use.SelectedIndex = Array.IndexOf(Adviser.Uses, u); Check(); }

        void Check()
        {
            string u = Adviser.Uses[use.SelectedIndex]; Now = UsedPc.Look(box.Text, p, u); table.SuspendLayout(); foreach (var f in new[] { fast, notes, worth, ask }) { f.SuspendLayout(); Empty(f); }
            Tell(price, Sev.Info, ""); Tell(fresh, Sev.Info, ""); bool ok = Now.Notes.Count > 0; high.Visible = low.Visible = ok;
            if (box.Text.Trim().Length == 0) Tell(says, Sev.Info, ""); else if (!ok) Tell(says, Sev.Warn, L.T("No processor or graphics card recognized. Ask the seller for their full names; without them nobody can say what the PC is worth."));
            else
            {
                Tell(says, Now.Sev, Now.Verdict); Tell(price, Now.PriceSev, Now.Price);
                if (Now.Laptop) Tell(fresh, Sev.Info, L.T("This looks like a laptop: its parts can't be sold one by one, so there's no price for it here. “Pick a laptop” says what new ones cost."));
                else if (Now.New != null) { var g = UsedPc.Against(Now.New.Rig, Now.Rig, u).First(); int pct = Pace.Pct(g.Ratio); Tell(fresh, pct < -10 ? Sev.Warn : Sev.Info, L.F(pct > 5 ? "New parts for the same money would be slower: this one is about {0}% faster ({1})." : pct < -5 ? "New parts for the same money would be faster: this one is about {0}% slower ({1})." : "New parts for the same money would be about as fast ({1}), and have a warranty.", Math.Abs(pct), (Now.New.Card == null ? "" : Now.New.Card.Name + ", ") + Now.New.Cpu.Name)); }
                else if (Now.Least > Now.Asked && Now.Asked > 0) Tell(fresh, Sev.Info, L.F("There's no new PC for this money: the cheapest one for the same use costs about {0} in parts.", Cost.Usd((int)Math.Ceiling(Now.Least / 50.0) * 50)));
                Bars(fast, "Against the PC you have now", UsedPc.Against(a.Now, Now.Rig, u), Inside);
                foreach (var n in Now.Notes.OrderBy(n => n.Sev == Sev.Bad ? 0 : n.Sev == Sev.Warn ? 1 : n.Sev == Sev.Info ? 2 : 3)) Point(notes, n.Sev, n.Title, n.Detail);
                foreach (var n in Now.Ask) ask.Controls.Add(Line("•  " + n.Title, Theme.Base, Theme.Text, 0, 4, Inside));
                if (Now.Worth.Count > 0 && !Now.Laptop) { worth.Controls.Add(Line(L.T("What the parts are worth used"), Theme.Bold, Theme.Text, 0, 10, Inside)); foreach (var w in Now.Worth) worth.Controls.Add(Line(w.Key + ": " + w.Value.Range, Theme.Base, Theme.Text, 0, 2, Inside)); worth.Controls.Add(Line(L.F("Worked out from prices in {0}. An ad near you can differ by a third.", p.PriceDay), Theme.Base, Theme.Muted, 0, 4, Inside)); }
            }
            foreach (var f in new[] { fast, notes, worth, ask }) f.ResumeLayout(true); table.ResumeLayout(true);
        }

        void Point(FlowLayoutPanel to, Sev s, string title, string detail) { var r = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(6), 0, 0) }; r.Controls.Add(Mark(s)); r.Controls.Add(Line(title, Theme.Bold, Theme.For(s), 0, 2, Inside - Ui.S(30))); to.Controls.Add(r); if (detail.Length > 0) to.Controls.Add(Line(detail, Theme.Base, Theme.Text, 22, 1, Inside - Ui.S(30))); }
    }
}
