using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PCTuner
{
    // What's new in 3.0: the row of tools on the Overview, parts known by brand and model, how much faster in percent, several
    // parts together, side by side, and the plan for a new PC. Nothing is read from the internet.
    static partial class SelfTest
    {
        static void ThirdChecks()
        {
            string[] keep = { "shopping", "myParts", "upgradeUse", "planBudget", "myTools", "simple" }; var was = keep.ToDictionary(k => k, k => Settings.Get(k));
            try { foreach (var k in keep) Settings.Set(k, null); var p = PartList.BuiltIn(); var pcs = MadeUpPcs(); ToolChecks(); ModelChecks(p, pcs); PaceChecks(p, pcs); TryChecks(p, pcs); VersusChecks(p, pcs); PlanChecks(p, pcs); }
            finally { foreach (var k in keep) Settings.Set(k, was[k]); }
        }

        // 144-147. The tools on the Overview, the All tools window and the tabs of the Repair page.
        static void ToolChecks()
        {
            var all = MyTools.All; var twice = all.GroupBy(h => h.Id).Where(g => g.Count() > 1).Select(g => g.Key).ToList(); var poor = all.Where(h => !Regex.IsMatch(h.Id ?? "", "^[a-z0-9-]{2,24}$") || string.IsNullOrEmpty(h.Name) || string.IsNullOrEmpty(h.Desc) || string.IsNullOrEmpty(h.Icon) || string.IsNullOrEmpty(h.Where) || h.Open == null).Select(h => h.Id).ToList();
            string[] saved = { "trouble", "restore-point", "sfc", "dism", "chkdsk", "net-check", "net-speed", "backup", "cleaner", "uninstall", "app-updates", "kit", "running", "live", "map", "dupes", "drive-health", "boost", "games", "upgrade", "found-part", "shopping", "try-parts", "compare-parts", "plan-pc", "as-fast", "part-guide", "used-pc", "laptop", "my-plans", "currency", "price-history", "record-game", "game-settings", "game-saves", "monthly", "warmth", "peer", "part-drivers", "new-ssd", "rescue-stick", "gpu-clean", "usb-check", "backup-test", "keep-sets", "wifi-code", "web-notes", "suspect", "rename", "shrink", "whats-wrong", "help-file", "bios", "or-new", "old-worth", "corner", "game-start", "screens", "repair-install", "scam", "lost-file", "opens", "empty" }; var gone = saved.Concat(MyTools.First).Where(i => MyTools.Get(i) == null).ToList();
            Check("tools: all " + all.Count + " have a name, a picture and an id of their own that never changes" + (twice.Count + poor.Count + gone.Count > 0 ? " NOT: " + string.Join(", ", twice.Concat(poor).Concat(gone)) : ""), all.Count >= 40 && twice.Count + poor.Count + gone.Count == 0);

            int told = 0; Action hear = () => told++; MyTools.Changed += hear;
            try
            {
                bool first = MyTools.Ids.SequenceEqual(MyTools.First); MyTools.Set("map", true); MyTools.Set("games", false); bool put = MyTools.Has("map") && !MyTools.Has("games") && MyTools.Ids.Last() == "map" && told == 2;
                MyTools.Move("map", -1); bool moved = MyTools.Ids.IndexOf("map") == MyTools.Ids.Count - 2; bool edge = !MyTools.Move(MyTools.Ids[0], -1);
                foreach (var h in all) if (MyTools.Ids.Count < MyTools.Most) MyTools.Set(h.Id, true); bool full = MyTools.Ids.Count == MyTools.Most && !MyTools.Set(all.First(h => !MyTools.Has(h.Id)).Id, true) && MyTools.Ids.Count == MyTools.Most;
                foreach (string i in MyTools.Ids) MyTools.Set(i, false); bool none = MyTools.Mine.Count == 0 && Settings.Get("myTools") != null;
                var deep = all.First(h => h.Advanced); Settings.Set("myTools", "tool-of-the-future|" + deep.Id + "|map"); bool later = MyTools.Mine.Count == 2; Settings.Simple = true; bool simple = MyTools.Mine.Count == 1; Settings.Simple = false; MyTools.Set("map", false); bool stays = MyTools.Ids.Contains("tool-of-the-future");
                Check("tools: a star puts one on the Overview and takes it off, they can be moved, " + MyTools.Most + " is the most, and Simple mode hides the deep ones", first && put && moved && edge && full && none && later && simple && stays);
            }
            finally { MyTools.Changed -= hear; Settings.Simple = false; Settings.Set("myTools", null); }

            using (var w = new Form { ClientSize = new System.Drawing.Size(900, 300) }) using (var d = new ToolsDialog())
            {
                var row = new ToolRow(() => null); w.Controls.Add(row); Off(w); Off(d); Application.DoEvents(); var g = Inner(d).OfType<DataGridView>().First(); int before = row.Controls.Count; var line = g.Rows.Cast<DataGridViewRow>().First(r => ((Handy)r.Tag).Id == "map"); d.Toggle(line); Application.DoEvents();
                bool on = row.Controls.Count == before + 1 && Convert.ToString(line.Cells[0].Value) == "\uE735"; d.Toggle(line); Application.DoEvents(); bool off = row.Controls.Count == before && Convert.ToString(line.Cells[0].Value) == "\uE734";
                w.ClientSize = new System.Drawing.Size(420, 300); row.Low = true; Application.DoEvents(); var seen = row.Controls.Cast<Control>().Where(c => c.Visible).ToList(); bool one = seen.Count >= 2 && seen.Count < before && seen.All(c => c.Top == seen[0].Top) && seen.Last() == row.Controls[row.Controls.Count - 1]; row.Low = false; bool back = row.Controls.Cast<Control>().All(c => c.Visible);
                Check("tools: the window lists all of them, its stars change the Overview at once, and in a low window one line stays with All tools on it", g.Rows.Count == all.Count && on && off && one && back); d.Close(); w.Close(); Settings.Set("myTools", null);
            }

            var tools = RepairPage.Tools(); int heads = tools.Count(t => t.Head != null); using (var page = new RepairPage())
            {
                bool cards = tools.Where(t => t.Head == null).All(t => { try { return page.CardOf(t.Id) != null && Inner(page.CardOf(t.Id)).Any(c => c.Name == "star-" + t.Id); } catch (KeyNotFoundException) { return false; } });
                Check("repair: every tool has its card with a star in one of the " + heads + " tabs", heads >= 3 && tools[0].Head != null && cards);
            }
        }

        // 148-151. Parts known by brand and model.
        static void ModelChecks(PartList p, Dictionary<string, PcFacts> pcs)
        {
            var bad = new List<string>(); int n = 0; foreach (var m in p.SupplyModels) foreach (int w in m.W) { n++; string name = m.At(w); var s = Psu.Of(name, p); if (s.Model != m || s.Watts != w || s.WrongWatts || s.Facts.Length == 0 && s.Warn == null) bad.Add(name + " = " + (s.Model == null ? "?" : s.Name) + " " + s.Watts); }
            Check("parts by name: all " + n + " power supplies in the list are known by their name, with their watts" + (bad.Count > 0 ? " NOT: " + string.Join(", ", bad.Take(6)) : ""), n > 300 && bad.Count == 0);

            Sev sev; var one = Psu.Of("Corsair RM1000x", p); var two = Psu.Of("Seasonic Focus GX-1000", p); var bare = Psu.Of("1000", p); string say = bare.Say(out sev); var odd = Psu.Of("Corsair RM751x 751W", p); var brand = Psu.Of("Corsair 1000W", p); var alien = Psu.Of("Banana Power 1000W", p); var no = Psu.Of("Corsair", p);
            bool same = one.Watts == 1000 && two.Watts == 1000 && one.Name != two.Name && p.SupplyModels.Where(m => m.W.Contains(1000)).Select(m => Psu.Of(m.At(1000), p).Facts).Distinct().Count() >= 5 && one.Brand == "Corsair" && two.Brand == "Seasonic"; bool asks = bare.Bare && bare.Model == null && bare.Watts == 1000 && say.Contains("brand");
            bool careful = odd.Model == null || odd.WrongWatts; bool half = brand.Model == null && brand.Brand == "Corsair" && brand.Say(out sev).Contains("which model") && alien.Model == null && alien.Watts == 1000 && no.Model == null;
            Check("parts by name: two power supplies of 1000 watts aren't the same one, and a number alone asks for the brand and the model" + (same && asks && careful && half ? "" : " NOT: " + one.Name + " / " + two.Name + " / " + say + " / " + brand.Say(out sev)), same && asks && careful && half);

            bad = p.CoolerModels.Where(c => c.Kind != "water" && p.CoolerIn(c.Name) != c || c.Find.Any(q => p.CoolerIn(string.Join(" ", q)) != c)).Select(c => c.Name).Concat(p.CaseModels.Where(c => p.CaseIn(c.Name) != c || c.Find.Any(q => p.CaseIn(string.Join(" ", q)) != c)).Select(c => c.Name)).ToList();   // water coolers stand there as families
            var kits = new Dictionary<string, string> { { "CMK16GX4M2B3200C16", "2x8 GB DDR4-3200" }, { "CMK32GX5M2B6000C36", "2x16 GB DDR5-6000" }, { "F4-3600C16D-32GTZN", "2x16 GB DDR4-3600" }, { "KF436C18BBK2/16", "2x8 GB DDR4-3600" }, { "CT2K16G4DFRA32A", "2x16 GB DDR4" }, { "CT16G56C46U5", "1x16 GB DDR5-5600" } }; bad.AddRange(kits.Where(k => Ad.Kit(k.Key) != k.Value).Select(k => k.Key + " = " + Ad.Kit(k.Key)));
            Check("parts by name: " + p.CoolerModels.Count + " coolers, " + p.CaseModels.Count + " cases and the part numbers of memory" + (bad.Count > 0 ? " NOT: " + string.Join(", ", bad.Take(6)) : ""), bad.Count == 0 && Ad.Kit("CM-1234") == null && Ad.Kit(null) == null);

            var raw = pcs["2019"]; var f = MyParts.With(raw, Parts(raw, "power", "Corsair CX450", "case", "NZXT H5 Flow", "coolerName", "Peerless Assassin 120 SE"), p); var a = new Adviser(f, p, "games"); var u = a.All().First(x => x.Key == "power");
            using (var d = new MyPartsDialog(raw, p))
            {
                Off(d); Application.DoEvents(); d.Put("power", "Banana Power 700W"); Application.DoEvents(); bool open = d.Shown_("powerBadge") && d.Shown_("find:power"); d.Put("power", "Corsair RM850x"); Application.DoEvents(); bool shut = !d.Shown_("powerBadge") && d.Note("power").Contains("Gold");
                d.Put("case", "NZXT H5 Flow"); Application.DoEvents(); bool room = d.Note("case").Contains("365"); d.Put("coolerName", "Peerless Assassin 120 SE"); Application.DoEvents(); bool tall = d.Note("coolerName").Contains("155");
                Check("parts by name: Fill in my parts says what the list knows, asks only for the rest, and the advice counts with it", open && shut && room && tall && u.Have.Contains("CX450") && f.Mine.CardRoom == 365 && f.Mine.BigCooler && u.Why.Contains("Bronze")); d.Close();
            }
        }

        // 152-153. How much faster.
        static void PaceChecks(PartList p, Dictionary<string, PcFacts> pcs)
        {
            Func<double, double, double, double, int, Rig> rig = (core, work, card, gb, drive) => new Rig { Core = core, Work = work, Game = core, Card = card, Gb = gb, Drive = drive }; var now = rig(100, 100, 100, 16, 3); bool up = true; foreach (string k in Pace.Kinds) foreach (double sharp in new[] { 1, 1.6, 3.2 }) { double x = Pace.Of(k, now, sharp); foreach (var better in new[] { rig(140, 100, 100, 16, 3), rig(100, 180, 100, 16, 3), rig(100, 100, 200, 16, 3), rig(100, 100, 100, 32, 3), rig(100, 100, 100, 16, 4) }) up &= Pace.Of(k, better, sharp) >= x - 1e-9; up &= Pace.Of(k, rig(140, 180, 200, 32, 4), sharp) > x; }
            double alone = Pace.Games(rig(100, 100, 400, 16, 3), 1) / Pace.Games(now, 1), both = Pace.Games(rig(160, 160, 400, 16, 3), 1) / Pace.Games(now, 1); bool slow = alone < 2.5 && both > alone && Pace.Games(rig(60, 60, 400, 16, 3), 1) < Pace.Games(rig(60, 60, 200, 16, 3), 1) * 1.2;
            bool words = Pace.Say(1) == "the same" && Pace.Say(1.45) == "+45%" && Pace.Say(3.2).StartsWith("+220%") && Pace.Say(0.8).Contains("20%");
            Check("percent: a better part never makes a PC slower, and the slowest part decides: four times the card alone gives " + Pace.Say(alone) + ", with a faster processor " + Pace.Say(both), up && slow && words);

            string wrong = null; int n = 0; foreach (var pc in pcs) foreach (string use in Adviser.Uses) foreach (var u in new Adviser(pc.Value, p, use).All()) foreach (var o in u.Offers) { n++; var got = o.Speeds ?? new List<Gain>(); foreach (var g in got) if (double.IsNaN(g.Ratio) || double.IsInfinity(g.Ratio) || g.Ratio < 0.5 || g.Ratio > 60) wrong = wrong ?? pc.Key + "/" + use + ": " + o.Title + " " + g.Kind + " " + g.Ratio; if (o.Pick && got.Any(g => g.Pct < -5)) wrong = wrong ?? pc.Key + "/" + use + ": " + o.Title + " is slower"; if (o.FitSev == Sev.Bad && got.Count > 0) wrong = wrong ?? pc.Key + ": " + o.Title + " doesn't fit but is faster"; }
            Check("percent: " + n + " offers for the made-up PCs have a number that makes sense" + (wrong != null ? " NOT: " + wrong : ""), wrong == null && n > 200);
        }

        // 154-155. Several parts at once.
        static void TryChecks(PartList p, Dictionary<string, PcFacts> pcs)
        {
            Settings.Set("shopping", null); var a = new Adviser(pcs["2019"], p, "games");
            using (var d = new TryPartsDialog(a, p))
            {
                Off(d); Application.DoEvents(); bool empty = !d.Add_.Enabled && d.Speeds.Count == 0; Func<double> games = () => d.Speeds.Where(g => g.Kind == "games").Select(g => g.Ratio).FirstOrDefault(); d.Pick("graphics", x => x.Part.Name.Contains("RTX 5070 Ti")); double card = games(); d.Clear(); d.Pick("processor", x => x.Part.Name.Contains("9800X3D")); double chip = games(); d.Pick("graphics", x => x.Part.Name.Contains("RTX 5070 Ti")); double both = games();
                string first = d.Answer; bool lacks = d.Missing_.Contains("motherboard") && d.Missing_.Contains("memory") && first.Length > 0; d.Complete(); Application.DoEvents(); var got = d.Picked.Select(x => x.Part.Key).ToList(); bool whole = !d.Together.Any(t => t.Sev == Sev.Bad) && d.Missing_.Length == 0 && d.Answer != first && got.Contains("board") && got.Contains("memory") && got.Contains("power") && games() >= both - 0.001;
                string again = Pace.Say(games()) + " " + string.Join(" / ", d.Together.Select(t => t.Sev + " " + t.Title)); bool money = d.Money.Contains("$"); d.ToList(); bool list = Shop.Load().Count == got.Count; d.Clear(); bool cleared = d.Speeds.Count == 0 && !d.Picked.Any(); Check("together: a card gives " + Pace.Say(card) + ", a processor " + Pace.Say(chip) + ", both " + Pace.Say(both) + "; what's still missing is added, and all of it goes on the shopping list" + (empty && lacks && whole && money && list && cleared ? "" : " NOT: " + string.Join(" ", empty, lacks, whole, money, list, cleared, string.Join("+", got), d.Missing_, again, first)), empty && both > card && both > chip && card > 1.1 && lacks && whole && money && list && cleared); d.Close();
            }
            Settings.Set("shopping", null); string wrong = null; int n = 0;
            foreach (var pc in pcs)
            {
                var b = new Adviser(pc.Value, p, "games"); if (b.Fixed || b.Brand != null || b.Small) continue;
                foreach (var c in p.Sold.Where(c => c.Usd != null)) { var l = new List<Found> { p.Part(PartList.ChipWords(c)) }; if (Adviser.NoPicture(c) && !b.OwnCard) continue; n++; var more = b.Missing(l); l.AddRange(more.Select(x => x.Part)); if (l.Any(x => x == null)) { wrong = wrong ?? pc.Key + ": " + c.Name + " isn't read"; continue; } var t = b.Together(l).FirstOrDefault(x => x.Sev == Sev.Bad); if (t != null || b.Missing(l).Count > 0) wrong = wrong ?? pc.Key + " + " + string.Join(" + ", l.Select(x => x.Name)) + ": " + (t == null ? "still missing" : t.Title); }
            }
            Check("together: with what's added, " + n + " new processors work in the made-up PCs" + (wrong != null ? " NOT: " + wrong : ""), wrong == null && n > 50);
        }

        // 156. Side by side.
        static void VersusChecks(PartList p, Dictionary<string, PcFacts> pcs)
        {
            var a = new Adviser(pcs["2019"], p, "games"); Settings.Set("shopping", null);
            using (var d = new VersusDialog(a, p))
            {
                Off(d); Application.DoEvents(); bool own = d.Rows[0].Length == 4 && d.Rows[0].Skip(1).Distinct().Count() == 3 && d.Rows.First(r => r[0] == "In this PC")[1] == "You already have this one"; d.Pick(0, "RTX 5060 8"); d.Pick(1, "RTX 5070 12"); d.Pick(2, "nothing like that"); Application.DoEvents(); Func<string, string[]> row = t => d.Rows.FirstOrDefault(r => r[0] == t); var speed = row("Speed of the card alone"); bool two = d.Rows[0].Length == 3 && speed != null && speed[1] == "100%" && speed[2].StartsWith("+") && d.Answer.Contains("faster than the") && row("In this PC") != null && row("Price new")[1].Contains("$");
                Inner(d).OfType<Button>().First(b => b.Text == L.T("Add to my list")).PerformClick(); bool put = Shop.Load().Count == 1; bool text = d.AsText().Contains("RTX 5070") && d.AsText().Contains(d.Answer);
                d.Kind("processor"); Application.DoEvents(); d.Pick(0, "Ryzen 5 5600"); d.Pick(1, "Ryzen 7 9800X3D"); Application.DoEvents(); bool chips = row("Games") != null && row("Games")[2].StartsWith("+") && row("Cores") != null && row("Goes into a board with")[2].Contains("AM5"); Check("compare: two or three cards or processors side by side, with one sentence that says which is faster (“" + d.Answer + "”)", own && two && put && text && chips); d.Close();
            }
            string wrong = null; foreach (var pc in pcs) foreach (string k in new[] { "graphics", "processor" }) try { using (var d = new VersusDialog(new Adviser(pc.Value, p, "work"), p, k)) { if (d.Rows.Count < 6 || d.Answer.Length == 0) wrong = wrong ?? pc.Key + " " + k; } } catch (Exception ex) { wrong = wrong ?? pc.Key + " " + k + ": " + ex.Message; }
            Check("compare: the window opens for every made-up PC" + (wrong != null ? " NOT: " + wrong : ""), wrong == null); Settings.Set("shopping", null);
        }

        // 157-158. The plan for a new PC.
        static void PlanChecks(PartList p, Dictionary<string, PcFacts> pcs)
        {
            string wrong = null; int n = 0, least; var own = new Adviser(MyParts.With(pcs["2019"], Parts(pcs["2019"], "power", "Corsair RM850x"), p), p, "games"); var keeps = new[] { "", "graphics", "memory power case", "graphics drives memory power case" };
            foreach (string use in Adviser.Uses) foreach (string keep in keeps) foreach (int h in use == "games" ? new[] { 1080, 2160 } : new[] { 1080 })
            {
                double before = 0; foreach (int money in new[] { 600, 900, 1200, 1600, 2500, 4000 })
                {
                    var w = new Wish { Budget = money, Use = use, Lines = h, Windows = money == 1600, Screen = money == 2500, Keep = new HashSet<string>(keep.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) }; var x = Planner.Best(p, own, w, out least); string who = use + " $" + money + " keeps “" + keep + "”: "; if (x == null) { if (least <= money || before > 0 && money < 1600) wrong = wrong ?? who + "no plan, but the least is " + least; continue; }
                    n++; if (x.Hi > money || x.Safe > money || x.Safe < x.Hi || x.Lo > x.Hi || x.Lines.Count(l => l.Usd == null && l.Why.StartsWith("From this PC")) != w.Keep.Count) wrong = wrong ?? who + "costs " + x.Hi; var parts = x.Lines.Where(l => l.Buy != null && l.Part != "Windows" && l.Part != "Screen" && l.Part != "Case").Select(l => new { l, f = p.Part(l.Buy) }).ToList(); var lost = parts.FirstOrDefault(q => q.f == null || L.T(q.l.Part) == null); if (lost != null) { wrong = wrong ?? who + lost.l.Buy + " isn't read"; continue; }
                    var clash = own.Together(parts.Select(q => q.f).ToList()).FirstOrDefault(t => t.Sev == Sev.Bad); if (clash != null) wrong = wrong ?? who + clash.Title; var a = new Adviser(Planner.Facts(x, w), p, use); if (a.Cpu.Core != x.Cpu.Core || a.Board == null || Adviser.Goes(x.Cpu, a.Board) == null || !a.Board.Ddr.Contains(x.Ddr) || x.Card != null && a.Now.Card != x.Card.I) wrong = wrong ?? who + "the plan reads back as something else";
                    if (x.Card == null && Adviser.NoPicture(x.Cpu)) wrong = wrong ?? who + "no picture"; if (!w.Windows && !w.Screen) { if (x.Score < before * 0.97) wrong = wrong ?? who + "worse than for less money"; before = x.Score; }
                }
            }
            Check("new PC: " + n + " plans fit together, stay within the money, and more money never gives a slower PC" + (wrong != null ? " NOT: " + wrong : ""), wrong == null && n > 50);

            using (var d = new NewPcDialog(own, p))
            {
                Off(d); d.Set(1600, "games", 1440); Application.DoEvents(); bool good = d.Plan != null && d.Money.Contains("$") && d.Runs.Contains("run well") && Inner(d).OfType<SpeedBar>().Count() == 3 && Inner(d).OfType<Button>().Count(b => b.Text == "Search online") >= 7; string page = Planner.Html(d.Plan, d.Money, d.Runs), text = Planner.AsText(d.Plan, d.Money, d.Runs); bool paper = d.Plan.Lines.All(l => page.Contains(System.Net.WebUtility.HtmlEncode(l.Name)) && text.Contains(l.Name)) && page.EndsWith("</html>");
                d.Set(150, "games", 1080); Application.DoEvents(); bool poor = d.Plan == null && d.Answer.Contains("isn't enough") && Inner(d).OfType<Button>().Where(b => b.Text == "Print or save" || b.Text == "Copy as text").All(b => !b.Enabled); d.Set(0, "games", 1080); bool zero = d.Answer == "Type how much it may cost."; Check("new PC: the window shows the plan, prints it, and says so when the money isn't enough", good && paper && poor && zero && d.CanKeep.Length == 5); d.Close();
            }
            wrong = null; foreach (var pc in pcs) try { using (var d = new NewPcDialog(new Adviser(pc.Value, p, "everyday"), p)) { d.Set(1600, "everyday", 1080); if (d.Plan == null) wrong = wrong ?? pc.Key + ": no plan"; d.Set(2500, "work", 2160, d.CanKeep); } } catch (Exception ex) { wrong = wrong ?? pc.Key + ": " + ex.Message; }
            Check("new PC: the window works for every made-up PC" + (wrong != null ? " NOT: " + wrong : ""), wrong == null);
        }
    }
}
