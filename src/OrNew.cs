using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // Upgrade or buy new? For an amount of money: the most speed new parts bring into this PC, what a new PC for the same money
    // would bring, and one clear answer. It only thinks, with the prices of the parts list.
    class OrNew
    {
        public class Way { public List<Offer> Take = new List<Offer>(); public List<KeyValuePair<string, Cost>> Buy = new List<KeyValuePair<string, Cost>>(); public Rig Rig; public int Cost; public double Ratio = 1; public bool Power; }
        public class Row { public int Money; public Way Up; public PcPlan New; public double NewRatio; public string Answer; }   // Answer: "up", "new", "either", "save" (neither is worth it yet)
        internal static readonly int[] Steps = { 150, 300, 500, 700, 900, 1200, 1600, 2000, 2500, 3500 };
        internal const double Little = 1.1;   // less than ten percent isn't worth money

        public List<Row> Rows = new List<Row>(); public bool Fixed, Old, Blind; public int Least;   // Old: its processor is too old for Windows 11. Least: what the cheapest new PC costs
        static int Safe(Cost c) { return c.From ? (int)Math.Ceiling(c.Lo * 1.05) : c.Hi; }

        // Every sensible combination of the parts that fit, with what it costs and how fast the PC gets.
        internal static List<Way> Ways(Adviser a, PartList p, string use)
        {
            var keys = new[] { "graphics", "processor", "board", "memory", "drives" }; var ways = new List<Way> { new Way { Rig = a.Now } }; var groups = new List<List<Way>>(); double now = Pace.Of(use, a.Now, a.Sharp); if (now <= 0) return ways;
            foreach (var u in a.All().Where(u => keys.Contains(u.Key)))
            {
                var g = new List<Way>(); foreach (var o in u.Offers.Where(o => o.Buy != null && o.Buy.Length > 0 && o.FitSev != Sev.Bad))
                {
                    var w = new Way(); w.Take.Add(o); foreach (var b in o.Buy) { var x = p.Part(b); var c = x == null ? null : p.Price(x, b); if (c == null) { w = null; break; } w.Buy.Add(new KeyValuePair<string, Cost>(b, c)); w.Cost += Safe(c); } if (w != null) g.Add(w);
                }
                if (g.Count > 0) groups.Add(g.OrderBy(w => w.Cost).Take(6).ToList());
            }
            foreach (var g in groups) foreach (var w in ways.ToList()) foreach (var n in g)
            {
                var have = w.Buy.Select(b => p.Part(b.Key).Key).ToList(); if (n.Buy.Any(b => have.Contains(p.Part(b.Key).Key))) continue;   // a new board often comes with memory of another kind already
                ways.Add(new Way { Take = w.Take.Concat(n.Take).ToList(), Buy = w.Buy.Concat(n.Buy).ToList(), Cost = w.Cost + n.Cost });
            }
            foreach (var w in ways)
            {
                var parts = w.Buy.Select(b => p.Part(b.Key)).ToList(); w.Rig = a.RigOf(parts); double then = Pace.Of(use, w.Rig, a.Sharp); w.Ratio = then / now; var card = parts.FirstOrDefault(x => x.Card != null); var chip = parts.FirstOrDefault(x => x.Chip != null); if (card == null && chip == null || a.Fixed) continue;
                int need = Adviser.Watts(card != null ? card.Card : a.OwnCard ? a.Card : null, chip != null ? chip.Chip : a.Cpu); if (a.Own > 0 && a.Own < need && !parts.Any(x => x.Key == "power")) { var s = Adviser.PowerSold(p, need); if (s != null) { w.Buy.Add(new KeyValuePair<string, Cost>(s.Buy, s.Usd)); w.Cost += Safe(s.Usd); w.Power = true; } }
            }
            return ways;
        }

        public static OrNew Look(Adviser a, PartList p, string use, IEnumerable<int> steps = null)
        {
            var o = new OrNew { Fixed = a.Fixed, Old = a.Cpu != null && a.Cpu.Win11 == false }; double now = Pace.Of(use, a.Now, a.Sharp); if (now <= 0) { o.Blind = true; return o; } var ways = Ways(a, p, use); int lines = a.Lines; Way last = ways[0];
            foreach (int m in (steps ?? Steps).OrderBy(x => x))
            {
                // The most speed for the money, but not a lot of money for the last few percent.
                var can = ways.Where(w => w.Cost <= m).ToList(); double top = can.Max(w => w.Ratio); var up = top < Little ? ways[0] : can.Where(w => w.Ratio >= 1 + (top - 1) * 0.93 - 0.001).OrderBy(w => w.Cost).First(); if (up.Ratio < last.Ratio) up = last; last = up;
                int least = 0; var plan = a.Fixed ? null : Planner.Best(p, null, new Wish { Budget = m, Use = use, Lines = lines }, out least); if (least > 0) o.Least = least;
                var r = new Row { Money = m, Up = up, New = plan, NewRatio = plan == null ? 0 : Pace.Of(use, plan.Rig, a.Sharp) / now }; r.Answer = Judge(r, o.Old); o.Rows.Add(r);
            }
            return o;
        }

        // One word for one amount of money.
        internal static string Judge(Row r, bool old)
        {
            double u = r.Up.Ratio, n = r.NewRatio; bool up = u >= Little, fresh = n >= Little; if (!up && !fresh) return old && n > 0 ? "new" : "save"; if (!fresh) return up && !(old && r.Up.Cost > 250) ? "up" : "save"; if (!up) return "new";
            // A new PC comes with new everything, but the old one still works and the upgrade leaves money over.
            if (old && n >= u * 0.9) return "new"; double saves = r.Up.Cost / (double)Math.Max(1, r.New.Safe), need = saves < 0.5 ? 1.5 : saves < 0.75 ? 1.3 : 1.12; return n >= u * need ? "new" : n >= u * 1.0 && saves > 0.85 ? "either" : "up";
        }

        // From this amount on, a new PC is the better way. 0: never, within what's looked at.
        public int Tips { get { var l = Rows.OrderBy(r => r.Money).ToList(); int i = l.FindLastIndex(r => r.Answer != "new"); return i + 1 < l.Count ? l[i + 1].Money : 0; } }
        // The least money that brings something worth having.
        public Row Start { get { return Rows.OrderBy(r => r.Money).FirstOrDefault(r => r.Answer == "up" || r.Answer == "either"); } }
    }

    partial class Adviser { internal int Lines { get { var s = f.Screens.FirstOrDefault(x => x.Main) ?? f.Screens.FirstOrDefault(); int h = s == null ? 1080 : Math.Min(s.W, s.H); return h >= 2000 ? 2160 : h >= 1400 ? 1440 : 1080; } } }

    class OrNewDialog : PartsDialog
    {
        readonly ComboBox money, use; readonly Label says, why; readonly FlowLayoutPanel up, fresh, rows; readonly Panel upCard, newCard, rowCard; readonly Button list; internal OrNew Now; OrNew.Row row; bool filling; string seen;
        public static void Open(IWin32Window owner, Adviser a, PartList p) { using (var d = new OrNewDialog(a, p)) d.ShowDialog(owner); }

        internal OrNewDialog(Adviser a, PartList p) : base("Upgrade or buy new?", 780, a, p)
        {
            var top = Part("How much would you spend?", "It works out the best parts for this PC, and a whole new PC for the same money, and tells you which one gets you further."); money = Ui.Combo(200); foreach (int m in OrNew.Steps) money.Items.Add(L.F("Up to {0}", Cost.Usd(m) + Money.Also(m, m))); money.AccessibleName = L.T("How much would you spend?");
            use = Ui.Combo(230); foreach (var q in Adviser.Uses) use.Items.Add(L.T(Adviser.UseName(q))); use.SelectedIndex = Math.Max(0, Array.IndexOf(Adviser.Uses, a.Use)); use.AccessibleName = L.T("What for?"); int was; int.TryParse(Settings.Get("orNew"), out was); money.SelectedIndex = Array.IndexOf(OrNew.Steps, was) >= 0 ? Array.IndexOf(OrNew.Steps, was) : 3; Row(top, money, Word("What for?"), use);
            says = Says(top); says.Font = Theme.Head; why = Says(top); why.Font = Theme.Base; upCard = Part("New parts for this PC", null); up = Flow(upCard); newCard = Part("A new PC", null); fresh = Flow(newCard); rowCard = Part("With other amounts", null); rows = Flow(rowCard);
            list = Ui.Btn("Put the parts on my list", (s, e) => { if (row == null) return; foreach (var b in row.Up.Buy) if (!Shop.Has(new[] { b.Key })) Shop.Toggle(new[] { b.Key }); Tell(says, Sev.Good, L.T("They're on your shopping list.")); }); foot.Controls.Add(list); foot.Controls.Add(Ui.Btn("Plan a new PC", (s, e) => NewPcDialog.Open(this, a, p, new Wish { Budget = OrNew.Steps[money.SelectedIndex], Use = Adviser.Uses[use.SelectedIndex], Lines = a.Lines }))); foot.Controls.Add(Ui.Btn("What are my old parts worth?", (s, e) => Facts.Then(this, (f, l) => OldWorthDialog.Open(this, f, p))));
            money.SelectedIndexChanged += (s, e) => { if (!filling) { Settings.Set("orNew", OrNew.Steps[money.SelectedIndex].ToString(CultureInfo.InvariantCulture)); Show_(); } }; use.SelectedIndexChanged += (s, e) => { if (!filling) Work(); }; upCard.Visible = newCard.Visible = rowCard.Visible = false; list.Enabled = false; Shown += (s, e) => Work(); Ready();
        }
        static FlowLayoutPanel Flow(Control to) { var f = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(4), 0, 0) }; to.Controls.Add(f); return f; }
        internal string Answer { get { return says.Text; } } internal string Why { get { return why.Text; } } internal OrNew.Row Row_ { get { return row; } }
        internal void Pick(int usd, string u) { filling = true; money.SelectedIndex = Array.IndexOf(OrNew.Steps, usd); use.SelectedIndex = Array.IndexOf(Adviser.Uses, u); filling = false; if (seen == u) Show_(); else Work(); }

        async void Work()
        {
            string u = Adviser.Uses[use.SelectedIndex]; seen = u; use.Enabled = money.Enabled = false; Tell(says, Sev.Info, L.T("Working it out…")); Tell(why, Sev.Info, ""); OrNew o = null; try { o = await Task.Run(() => OrNew.Look(a, p, u)); } catch (Exception ex) { Util.Log("Upgrade or new: " + ex); }
            if (closing || IsDisposed) return; use.Enabled = money.Enabled = true; if (o == null) { Tell(says, Sev.Warn, L.T("That didn't work. The details are in the action log.")); return; } Now = o; Show_();
        }

        List<Gain> Gains(Rig then) { return Pace.Kinds.OrderBy(k => k == seen ? 0 : 1).Select(k => new { k, x = Pace.Of(k, a.Now, a.Sharp), y = Pace.Of(k, then, a.Sharp) }).Where(q => q.x > 0 && q.y > 0).Select(q => new Gain { Kind = q.k, Ratio = q.y / q.x }).ToList(); }

        void Show_()
        {
            if (Now == null) return; table.SuspendLayout(); foreach (var f in new[] { up, fresh, rows }) { f.SuspendLayout(); Empty(f); } row = null; list.Enabled = false;
            if (Now.Blind || !p.Priced) { Tell(says, Sev.Warn, L.T(Now.Blind ? "This PC's processor or graphics card isn't in the parts list" : "There are no prices in the parts list")); Tell(why, Sev.Info, L.T(Now.Blind ? "Fill it in under “My parts”, then it can be compared." : "Press “Check again” under “What can I upgrade?” to get them.")); upCard.Visible = newCard.Visible = rowCard.Visible = false; }
            else
            {
                int m = OrNew.Steps[money.SelectedIndex]; row = Now.Rows.First(r => r.Money == m); Verdict(); upCard.Visible = newCard.Visible = rowCard.Visible = true; table.Controls.SetChildIndex(upCard, 1); table.Controls.SetChildIndex(newCard, 2); table.Controls.SetChildIndex(rowCard, 3); bool some = row.Up.Ratio >= OrNew.Little || row.Up.Take.Count > 0 && row.Up.Ratio > 1.02; list.Enabled = some; int w = Inside;
                if (!some) up.Controls.Add(Line(L.T(Now.Fixed ? "For this money nothing makes it clearly faster. In this kind of PC only the memory and the drive can be changed." : "For this money nothing makes it clearly faster."), Theme.Base, Theme.Text, 0, 2, w));
                else
                {
                    foreach (var b in row.Up.Buy) up.Controls.Add(Line("•  " + (p.Part(b.Key).Board != null ? Regex.Replace(b.Key, " motherboard.*$", "") : p.Part(b.Key).Name) + "  ·  " + b.Value.Range, Theme.Base, Theme.Text, 0, 2, w)); up.Controls.Add(Line(L.F("Together about {0}", Cost.Usd(row.Up.Cost) + Money.Also(row.Up.Cost, row.Up.Cost)), Theme.Bold, Theme.Text, 0, 6, w)); if (row.Up.Power) up.Controls.Add(Line(L.T("A stronger power supply is counted in: yours is too weak for these parts."), Theme.Base, Theme.Muted, 0, 2, w));
                    else if (!Now.Fixed && a.Own == 0 && row.Up.Take.Count > 0 && row.Up.Buy.Any(b => p.Part(b.Key).Card != null)) up.Controls.Add(Line(L.T("Look at the label of your power supply and fill it in under “My parts”: if it's too weak, a new one comes on top."), Theme.Base, Theme.Warn, 0, 2, w)); var f1 = Flow(up); Bars(f1, "This much faster than now", Gains(row.Up.Rig), w);
                }
                if (Now.Fixed) fresh.Controls.Add(Line(L.T("Laptops and mini PCs are sold as a whole, so there's no list of parts here. “Pick a laptop” says what should be in one for this money."), Theme.Base, Theme.Text, 0, 2, w));
                else if (row.New == null) fresh.Controls.Add(Line(Now.Least > 0 ? L.F("Not for this money: the cheapest one that makes sense costs about {0} in parts.", Cost.Usd((int)Math.Ceiling(Now.Least / 50.0) * 50)) : L.T("Not for this money."), Theme.Base, Theme.Text, 0, 2, w));
                else { fresh.Controls.Add(Line(string.Join(", ", row.New.Lines.Where(x => x.Part == "Processor" || x.Part == "Graphics card" || x.Part == "Memory" || x.Part == "Drive").Select(x => x.Name)), Theme.Base, Theme.Text, 0, 2, w)); fresh.Controls.Add(Line(L.F("All its parts together about {0}", Cost.Usd(row.New.Safe) + Money.Also(row.New.Safe, row.New.Safe)), Theme.Bold, Theme.Text, 0, 6, w)); fresh.Controls.Add(Line(L.T("Windows isn't counted in: a license you bought can usually move to the new PC. You put it together yourself; a finished one costs a little more."), Theme.Base, Theme.Muted, 0, 2, w)); var f2 = Flow(fresh); Bars(f2, "This much faster than now", Gains(row.New.Rig), w); }
                foreach (var r in Now.Rows) rows.Controls.Add(Line(Cost.Usd(r.Money) + ":  " + L.T(r.Answer == "new" ? "buy new" : r.Answer == "up" ? "upgrade" : r.Answer == "either" ? "both are about as good" : "keep it as it is") + "   " + L.F("(new parts {0}, new PC {1})", Pace.Say(r.Up.Ratio), Now.Fixed ? "—" : r.New == null ? L.T("too expensive") : Pace.Say(r.NewRatio)), r.Money == m ? Theme.Bold : Theme.Base, r.Money == m ? Theme.Text : Theme.Muted, 0, 3, w)); rows.Controls.Add(Line(L.F("Worked out for {0}, with prices of {1}.", L.T(Adviser.UseName(seen)).ToLower(L.Culture), p.PriceDay), Theme.Base, Theme.Muted, 0, 8, w));
            }
            foreach (var f in new[] { up, fresh, rows }) f.ResumeLayout(true); table.ResumeLayout(true);
        }

        void Verdict()
        {
            string t = row.Answer; Tell(says, t == "save" ? Sev.Info : Sev.Good, L.T(t == "up" ? "Upgrade this PC" : t == "new" ? "Buy a new one" : t == "either" ? "Both are about as good" : "Keep it as it is for now")); var l = new List<string>(); int tips = Now.Tips;
            if (t == "up") { l.Add(row.New == null || Now.Fixed ? L.F("New parts for about {0} make it {1} faster.", Cost.Usd(row.Up.Cost), Pct(row.Up.Ratio)) : row.NewRatio > row.Up.Ratio * 1.05 ? L.F("New parts for about {0} make it {1} faster. A new PC would be {2} faster than now, but costs {3}.", Cost.Usd(row.Up.Cost), Pct(row.Up.Ratio), Pct(row.NewRatio), Cost.Usd(row.New.Safe)) : L.F("New parts for about {0} make it {1} faster. A new PC for this money isn't faster than that.", Cost.Usd(row.Up.Cost), Pct(row.Up.Ratio))); if (tips > row.Money) l.Add(L.F("From about {0} on, a new PC is the better way.", Cost.Usd(tips))); }
            else if (t == "new") { l.Add(row.NewRatio <= 0 ? "" : row.Up.Ratio >= OrNew.Little ? L.F("For this money a new PC is {0} faster than this one. New parts would only make it {1} faster.", Pct(row.NewRatio), Pct(row.Up.Ratio)) : L.F("For this money a new PC is {0} faster than this one, and new parts change next to nothing.", Pct(row.NewRatio))); l.Add(L.T("Sell the old one or its parts: that pays for a part of it.")); }
            else if (t == "either") l.Add(L.T("The new parts are quicker to put in. The new PC lasts longer, and you can sell this one."));
            else if (row.Up.Ratio >= OrNew.Little) { l.Add(L.T("New parts would make it faster, but its processor is too old for Windows 11, and Windows 10 gets no more security updates. Save the money for a new one.")); if (tips > row.Money) l.Add(L.F("From about {0} on, a new PC is the better way.", Cost.Usd(tips))); }
            else { l.Add(L.T("This amount changes little.")); var s = Now.Start; if (s != null && s.Money > row.Money) l.Add(L.F("From about {0} on, new parts make a difference you notice.", Cost.Usd(s.Money))); else if (tips > row.Money) l.Add(L.F("From about {0} on, a new PC is the better way.", Cost.Usd(tips))); else if (s == null && tips == 0) l.Add(L.T("It's already fast for this. Spend the money when something doesn't run well any more.")); }
            if (Now.Old && !(t == "save" && row.Up.Ratio >= OrNew.Little)) l.Add(L.T("Its processor is too old for Windows 11, and Windows 10 gets no more security updates: that speaks for a new one.")); Tell(why, Now.Old && t != "new" ? Sev.Warn : Sev.Info, string.Join(" ", l.Where(x => x.Length > 0)));
        }
        static string Pct(double r) { return Pace.Pct(r).ToString(CultureInfo.InvariantCulture) + "%"; }
    }

    // What are my old parts worth? A fair used price for this PC or single parts of it, and a text for the ad.
    class OldWorth
    {
        public class Item { public string Part, Name, Ad; public Cost Usd; public bool On = true; }
        public List<Item> Items = new List<Item>(); public bool Laptop;

        public static OldWorth Of(PcFacts f, PartList p)
        {
            var o = new OldWorth { Laptop = f.Portable }; Action<string, string, string> add = (part, name, words) =>
            {
                name = ThisPc.Clean(name ?? "").Trim(); if (name.Length == 0) return; var x = Ad.Read(words ?? name, p).FirstOrDefault(); Cost c = x == null || o.Laptop && part != "Memory" && part != "Drive" ? null : UsedPc.Used(x, p); o.Items.Add(new Item { Part = part, Name = name, Ad = name, Usd = c });
            };
            add("Processor", Regex.Replace(f.Cpu ?? "", @"\bCPU\b|@.*$|\d+-Core Processor|\bProcessor\b", " ", RegexOptions.IgnoreCase), null); foreach (var g in f.Gpus.Where(g => g.Vram > 0 && !Regex.IsMatch(g.Name ?? "", @"UHD Graphics|Iris|Radeon\(TM\) Graphics|Radeon Graphics|HD Graphics|Basic Display|Virtual", RegexOptions.IgnoreCase))) { double gb = Math.Round(g.Vram / 1073741824.0); add("Graphics card", g.Name + (gb >= 1 ? " " + gb + " GB" : ""), g.Name + (gb >= 1 ? " " + gb + "GB" : "")); }
            foreach (var g in f.Ram.GroupBy(r => new { r.Bytes, r.Speed, r.Type })) { double gb = Math.Round(g.Key.Bytes / 1073741824.0); int t = g.Key.Type; string d = t == 34 ? "DDR5" : t == 26 ? "DDR4" : t == 24 ? "DDR3" : t == 35 ? "LPDDR5" : t == 30 ? "LPDDR4" : ""; bool solder = d.StartsWith("LP"); if (gb > 0 && !solder) add("Memory", (g.Count() > 1 ? g.Count() + " × " : "") + gb + " GB " + d + (g.Key.Speed > 0 ? "-" + g.Key.Speed : ""), g.Count() + "x" + gb + "GB " + d + (o.Laptop ? " SODIMM laptop" : "") + " RAM"); }
            foreach (var d in f.Drives.Where(d => d.Bus != "USB" && d.Bus != "SD" && d.Bytes > 0)) { string tb = NewSsd.Tb(d.Bytes), kind = d.Media == 3 ? "HDD" : d.Bus == "NVMe" ? "NVMe SSD" : "SATA SSD"; string name = ThisPc.Clean(d.Name ?? ""); add("Drive", name + (Regex.IsMatch(name, @"\d\s?[TG]B", RegexOptions.IgnoreCase) ? "" : ", " + tb) + " (" + kind + ")", tb.Replace(" ", "") + " " + kind); }
            if (!o.Laptop) { add("Motherboard", ThisPc.BoardName(f), f.Board); if (f.Mine != null) { add("Power supply", f.Mine["power"], f.Mine["power"] + (Regex.IsMatch(f.Mine["power"], @"psu|power supply", RegexOptions.IgnoreCase) ? "" : " PSU")); add("Processor cooler", f.Mine["coolerName"], f.Mine["coolerName"] + " CPU cooler"); add("Case", f.Mine["case"], f.Mine["case"] + " PC case"); } } return o;
        }

        // What the ticked ones bring. whole: sold as one PC, with the board and case counted too when nobody named them. state: 0 like new, 1 used, 2 with scratches.
        public Cost Total(bool whole, int state)
        {
            var on = Items.Where(i => i.On || whole).ToList(); double lo = on.Where(i => i.Usd != null).Sum(i => i.Usd.Lo), hi = on.Where(i => i.Usd != null).Sum(i => i.Usd.Hi); if (whole && !Laptop) { int rest = new[] { "Motherboard", "Power supply", "Processor cooler", "Case" }.Count(k => !on.Any(i => i.Part == k && i.Usd != null)); lo += rest * 18; hi += rest * 38; lo *= 0.88; hi *= 0.95; }   // one buyer, one price: a little less than part by part
            double d = hi - lo; hi = lo + d * 0.75; lo += d * 0.25;   // the ends of all ranges at once never happen
            double k_ = state == 0 ? 1.08 : state == 2 ? 0.82 : 1; Func<double, int> r = v => v <= 0 ? 0 : Math.Max(5, (int)Math.Round(v * k_ / 5) * 5); return hi <= 0 ? null : Cost.Of(r(lo), Math.Max(r(lo) + 5, r(hi)));
        }

        public string Text(bool whole, int state, Cost price, bool win11)
        {
            var on = Items.Where(i => i.On || whole).ToList(); var b = new StringBuilder(); var card = on.FirstOrDefault(i => i.Part == "Graphics card"); var cpu = on.FirstOrDefault(i => i.Part == "Processor"); string kind = L.T(Laptop ? "Laptop" : card != null ? "Gaming PC" : "Desktop PC");
            b.AppendLine(whole ? kind + ": " + string.Join(", ", new[] { cpu, card }.Where(i => i != null).Select(i => i.Ad)) : string.Join(", ", on.Select(i => i.Ad))); b.AppendLine(); if (whole) { foreach (var i in on) b.AppendLine("• " + L.T(i.Part) + ": " + i.Ad); if (win11) b.AppendLine("• " + L.T("Windows 11, freshly installed")); b.AppendLine(); }
            b.AppendLine(L.T(state == 0 ? "Hardly used, looks like new." : state == 2 ? "Works fine. It has scratches, see the pictures." : "Used, works without problems.")); b.AppendLine(L.T(whole ? "You can see it running and try it before you buy." : "Taken out of a PC that works. You can see it running before you buy.")); if (price != null) b.AppendLine(L.F("Price: {0}", Money.Code == null || Money.Rate <= 0 ? Cost.Usd(price.Hi) : Local(price.Hi))); return b.ToString().TrimEnd();
        }
        static string Local(int usd) { double v = usd * Money.Rate, step = v >= 1000 ? 50 : v >= 200 ? 10 : 5; return (Math.Round(v / step) * step).ToString("N0", L.Culture) + " " + Money.Code; }
    }

    class OldWorthDialog : CardDialog
    {
        readonly OldWorth o; readonly PcFacts f; readonly PartList p; readonly ComboBox how, state; readonly List<CheckBox> ticks = new List<CheckBox>(); readonly Label says, note; readonly TextBox ad; bool own;
        public static void Open(IWin32Window owner, PcFacts f, PartList p) { using (var d = new OldWorthDialog(f, p)) d.ShowDialog(owner); }

        internal OldWorthDialog(PcFacts f, PartList p) : base("What are my old parts worth?", 760)
        {
            this.f = f; this.p = p; o = OldWorth.Of(f, p); var top = Part("What do you want to sell?", o.Laptop ? "A laptop is sold as a whole, and its price depends on the model more than on what's inside. Look what others ask for the same model; its memory and drive are worth this much on their own." : "The parts in this PC with a fair used price. It's worked out from what they cost new now; an ad near you can differ by a third.");
            how = Ui.Combo(240); how.Items.Add(L.T("The whole PC")); how.Items.Add(L.T("Only the ticked parts")); how.SelectedIndex = o.Laptop ? 1 : 0; how.AccessibleName = L.T("What do you want to sell?"); state = Ui.Combo(240); foreach (var s in new[] { "Like new", "Used, works fine", "With scratches" }) state.Items.Add(L.T(s)); state.SelectedIndex = 1; state.AccessibleName = L.T("What condition is it in?"); Row(top, how, state);
            foreach (var i in o.Items) { var it = i; var t = Tick("", true); t.UseMnemonic = false; t.Text = L.T(i.Part) + ": " + i.Name + "  ·  " + (i.Usd == null ? L.T(o.Laptop ? "sold with the laptop" : "no price known") : i.Usd.Range); t.MaximumSize = new Size(Inside, 0); t.Margin = new Padding(0, Ui.S(7), 0, 0); t.CheckedChanged += (s, e) => { it.On = t.Checked; if (how.SelectedIndex == 0) how.SelectedIndex = 1; else Again(); }; ticks.Add(t); top.Controls.Add(t); }
            says = Says(top); says.Font = Theme.Head; note = Says(top); note.Font = Theme.Base;
            var q = Part("Text for the ad", "Change it as you like. It has no serial numbers and nothing about you."); ad = new TextBox { Multiline = true, Width = Inside, Height = Ui.S(170), BackColor = Theme.Panel2, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, ScrollBars = ScrollBars.Vertical, Margin = new Padding(0, Ui.S(10), 0, 0), AccessibleName = L.T("Text for the ad") }; Ui.DarkScroll(ad); ad.TextChanged += (s, e) => { if (ad.Focused) own = true; }; q.Controls.Add(ad);
            Row(q, Ui.Btn("Copy the text", (s, e) => { Lookup.Copy(ad.Text); Tell(note, Sev.Good, L.T("Copied. Paste it into the ad.")); }, true), Ui.Btn("Write it again", (s, e) => { own = false; Again(); }));
            var r = Part("Before you hand it over", "Your files come off the drive with a normal delete only in part. “Get this PC ready to sell” goes through all of it: backup, signing out, and deleting for good. Meet in a public place, let the buyer try it, and hand it over when the money is there."); Row(r, Ui.Btn("Get this PC ready to sell", (s, e) => { var h = MyTools.Get("sell"); var m = Application.OpenForms.OfType<MainForm>().FirstOrDefault(); if (h != null && m != null) h.Open(m); }), Ui.Btn("Look what others ask", (s, e) => { var i = o.Items.FirstOrDefault(x => x.On && x.Part == "Graphics card") ?? o.Items.FirstOrDefault(x => x.On); if (i != null) UpgradeTab.Browser(Lookup.Url(i.Name + " " + L.T("used price"))); }));
            how.SelectedIndexChanged += (s, e) => Again(); state.SelectedIndexChanged += (s, e) => Again(); Again(); Ready();
        }

        void Again()
        {
            bool whole = how.SelectedIndex == 0; var c = o.Total(whole, state.SelectedIndex); if (o.Laptop && whole) c = null; var apart = o.Total(false, state.SelectedIndex); Tell(says, c == null ? Sev.Info : Sev.Good, c == null ? L.T(o.Laptop && whole ? "Look what the same model sells for" : "No price for what's ticked") : L.F("Ask for {0}, and don't go below {1}", Cost.Usd(c.Hi) + Money.Also(c.Hi, c.Hi), Cost.Usd(c.Lo) + Money.Also(c.Lo, c.Lo)));
            Tell(note, Sev.Info, c == null ? "" : L.T(whole ? (apart != null && apart.Hi > c.Hi ? "One by one the parts bring a little more, but it takes longer and you need a buyer for each." : "One by one takes longer, and you need a buyer for each part.") : "Start with the higher one: most people ask for less.")); if (!own) ad.Text = o.Text(whole, state.SelectedIndex, c, f.Windows != null && f.Windows.Contains("11"));
        }
        internal OldWorth Worth { get { return o; } } internal string Answer { get { return says.Text; } } internal TextBox AdBox { get { return ad; } } internal ComboBox How { get { return how; } } internal List<CheckBox> Ticks { get { return ticks; } }
    }
}
