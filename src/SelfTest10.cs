using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace PCTuner
{
    // What's new in 2.9: my parts, prices, will my games run, and the heads-up for a better part. Nothing is read from the internet
    // and no task is made: stand-ins answer for GitHub, Steam and Windows' Task Scheduler.
    static partial class SelfTest
    {
        static string Resource(string name) { using (var r = new StreamReader(typeof(PartList).Assembly.GetManifestResourceStream(name), Encoding.UTF8)) return r.ReadToEnd(); }
        static MyParts Parts(PcFacts raw, params string[] kv) { var m = new MyParts(); for (int i = 0; i < kv.Length; i += 2) { m[kv[i]] = kv[i + 1]; m.Mark(raw, kv[i]); } return m; }

        static void NewestChecks()
        {
            string[] keep = { "shopping", "myParts", "partsKnown", "partsDay", "watchParts", "watchNetwork", "watchDrives", "upgradeUse" }; var was = keep.ToDictionary(k => k, k => Settings.Get(k));
            try { foreach (var k in keep) Settings.Set(k, null); var p = PartList.BuiltIn(); var pcs = MadeUpPcs(); MyPartChecks(p, pcs); PriceChecks(p, pcs); GameChecks(p, pcs); BetterChecks(p, pcs); }
            finally { foreach (var k in keep) Settings.Set(k, was[k]); }
        }

        // 131-134. "My parts".
        static void MyPartChecks(PartList p, Dictionary<string, PcFacts> pcs)
        {
            var words = new Dictionary<string, int> { { "650", 650 }, { "650W", 650 }, { "750 watts", 750 }, { "Corsair CX650", 650 }, { "RM750e", 750 }, { "Seasonic Focus GX-850", 850 }, { "be quiet! Pure Power 13 M 750 W", 750 }, { "EVGA 600 W1", 600 }, { "80 Plus Gold", 0 }, { "no idea", 0 }, { "", 0 } };
            var bad = words.Where(x => MyParts.WattsIn(x.Key) != x.Value).Select(x => "“" + x.Key + "” = " + MyParts.WattsIn(x.Key)).ToList();
            Check("my parts: the watts are read from the number or the name" + (bad.Count > 0 ? " NOT: " + string.Join(", ", bad) : ""), bad.Count == 0);

            var raw = pcs["2019"]; string before = string.Join("|", raw.Cpu, raw.Board, raw.Gpus[0].Name, raw.Ram.Count, raw.Slots, raw.Chassis);
            Func<PcFacts, string, Upgrade> of = (f, k) => new Adviser(f, p, "games").All().FirstOrDefault(u => u.Key == k); Func<string[], PcFacts> with = kv => MyParts.With(raw, Parts(raw, kv), p);
            var weak = of(with(new[] { "power", "300" }), "power"); var some = with(new[] { "power", "Corsair CX450" }); var mid = of(some, "power"); var strong = of(with(new[] { "power", "850" }), "power"); var old = of(with(new[] { "power", "650", "powerAge", "old" }), "power"); var none = of(raw, "power");
            bool said = none.Worth == Worth.Look && none.Do == "mine:power" && weak.Worth <= Worth.Good && mid.Worth == Worth.Fine && strong.Worth == Worth.Fine && old.Worth < Worth.Fine && mid.Have.Contains("450") && strong.Do == "mine:power" && mid.Do == null;
            var cards = of(some, "graphics").Offers; var free = of(with(new[] { "power", "850" }), "graphics").Offers;
            var few = new Adviser(some, p, "games"); var aged = new Adviser(with(new[] { "power", "450", "powerAge", "old" }), p, "games"); Func<string, Card> named = n => p.Cards.First(c => c.Name == n && c.Use != null);
            Check("my parts: a card that takes less never needs a stronger power supply than one that takes more, and an old power supply has to have what the maker asks for", few.Runs(named("RX 9060 XT")) && few.Runs(named("RTX 5060")) && few.Runs(named("RTX 5050")) && !few.Runs(named("RTX 5070")) && !aged.Runs(named("RTX 5060")) && !aged.Runs(named("RTX 5050")));
            some = with(new[] { "power", "Corsair CX350" }); cards = of(some, "graphics").Offers;
            Check("my parts: with the watts filled in, the power supply gets a real answer, and a card that needs more says so (" + weak.Worth + ", " + mid.Worth + ", " + strong.Worth + ", " + old.Worth + ")", said && cards.Any(o => o.Fit == "Needs a stronger power supply" && o.Buy.Length == 2) && free.All(o => o.Fit != "Needs a stronger power supply"));

            var f2 = with(new[] { "processor", "Ryzen 7 5800X3D", "graphics", "RTX 3060 12GB", "memory", "2x16GB DDR4", "slots", "2", "kind", "small" }); var a2 = new Adviser(f2, p, "games"); var f3 = with(new[] { "board", "Z790" });
            bool right = a2.Cpu.X3d && a2.CardName == "RTX 3060" && f2.Ram.Sum(r => r.Bytes) == 32L << 30 && f2.Slots == 2 && a2.Small && f2.Filled.Count >= 5;
            var stale = Parts(raw, "graphics", "RTX 3060"); var changed = raw.Copy(); changed.Gpus = new List<GpuFacts> { new GpuFacts { Name = "NVIDIA GeForce RTX 5060", Vram = 8L << 30 } }; var after = MyParts.With(changed, stale, p);
            Check("my parts: what's corrected counts, until Windows sees another part; what Windows said stays as it was", right && stale.Stale(changed, "graphics") && !stale.Stale(raw, "graphics") && new Adviser(after, p, "games").CardName == "RTX 5060" && string.Join("|", raw.Cpu, raw.Board, raw.Gpus[0].Name, raw.Ram.Count, raw.Slots, raw.Chassis) == before);
            string wrong = null; foreach (var pc in pcs) foreach (var use in Adviser.Uses) wrong = wrong ?? Wrong(MyParts.With(pc.Value, Parts(pc.Value, "power", "550", "cooler", "box", "m2", "0", "cardRoom", "250", "coolerRoom", "120"), p), p, use);
            Check("my parts: the advice holds on every made-up PC with everything filled in" + (wrong != null ? " NOT: " + wrong : ""), wrong == null && f3 != null);

            using (var d = new MyPartsDialog(raw, p))
            {
                Off(d); d.Put("power", "Corsair CX450"); d.Put("board", "Z790"); d.Put("graphics", "RTX 3050"); d.Put("cooler", "box"); Application.DoEvents(); bool notes = d.Note("power").Contains("450") && d.Note("graphics").Contains("6 GB") && d.Answer.Contains("Z790");
                d.Put("board", ""); d.Put("graphics", ""); d.Put("memory", "banana"); Application.DoEvents(); bool lost = d.Note("memory").Length > 0 && !d.Note("memory").Contains("✓"); d.Put("memory", ""); Application.DoEvents();
                Inner(d).OfType<Button>().Single(b => b.Text == "Save and check again").PerformClick(); var kept = MyParts.Load(); Check("my parts: the window says what it understood, warns when parts don't go together, and keeps what was typed", notes && lost && d.Saved && kept.Watts == 450 && kept.SmallCooler && kept["board"] == ""); d.Close();
            }
            var fetch = PartList.Fetch; PartList.Fetch = () => null;
            try
            {
                Settings.Set("upgradeUse", "games"); Settings.Set("myParts", null);
                using (var w = new Form { ClientSize = new System.Drawing.Size(1100, 700) })
                {
                    var page = new ThisPcPage(raw); w.Controls.Add(page); Off(w); page.Activate(); page.ShowTab(1); Until(() => page.Guide.List.Count > 0 && !page.Busy, 15000); var g = page.Guide; string asked = null; g.Mine = k => { asked = k ?? "all"; return Task.FromResult(0); };
                    g.Pick("power"); Application.DoEvents(); Inner(g.Pane).OfType<Button>().Single(b => b.Text == "Fill in my power supply").PerformClick(); bool one = asked == "power"; g.MineButton.PerformClick(); bool all = asked == "all";
                    g.Pick("graphics"); Application.DoEvents(); Inner(g.Pane).OfType<Button>().Single(b => "mine".Equals(b.Tag)).PerformClick(); Check("my parts: every part leads to its own box", one && all && asked == "graphics"); w.Close();
                }
            }
            finally { PartList.Fetch = fetch; Settings.Set("myParts", null); }
        }

        // 135-137. Prices.
        static void PriceChecks(PartList p, Dictionary<string, PcFacts> pcs)
        {
            string raw = Resource("parts"); var j = (Dictionary<string, object>)new JavaScriptSerializer { MaxJsonLength = 1 << 20 }.DeserializeObject(raw); Func<string, List<Dictionary<string, object>>> rows = k => ((IEnumerable)j[k]).Cast<Dictionary<string, object>>().ToList(); Func<string, string, int> has = (k, f) => rows(k).Count(x => x.ContainsKey(f));
            bool every = p.Cpus.Count(c => c.Usd != null) == has("cpus", "usd") && p.Cards.Count(c => c.Usd != null) == has("gpus", "usd") && p.Cards.Count(c => c.Used != null) == has("gpus", "used") && p.Ssds.Sum(s => s.Usd.Count) == rows("ssds").Where(x => x.ContainsKey("usd")).Sum(x => ((Dictionary<string, object>)x["usd"]).Count) && p.Psus.Sum(s => s.Usd.Count) == rows("psus").Where(x => x.ContainsKey("usd")).Sum(x => ((Dictionary<string, object>)x["usd"]).Count) && p.Kits.Count == rows("kits").Count && p.ScreenCosts.Count == rows("screens").Count && p.CoolerUsd != null;
            bool sound = p.Cards.Where(c => c.Usd != null).All(c => c.Usd.Lo >= 100 && c.Usd.Hi <= c.Usd.Lo * 1.6) && p.Kits.GroupBy(k => k.Ddr + k.Form).All(g => g.OrderBy(k => k.Gb).Select(k => k.Usd.Lo).SequenceEqual(g.Select(k => k.Usd.Lo).OrderBy(v => v)));
            Check("prices: every price in the file is read, and bigger costs more (" + p.Prices.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ")", every && sound && p.Prices.Year >= 2026);

            var none = PartList.Parse(raw.Replace("\"usd\"", "\"was\"").Replace("\"used\"", "\"gone\"")); var aged = PartList.Parse(raw.Replace("\"prices\": \"" + p.Prices.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "\"prices\": \"" + DateTime.Today.AddDays(-400).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))); int priced = 0, hidden = 0; var odd = new List<string>();
            foreach (var pc in pcs)
            {
                foreach (var o in new Adviser(pc.Value, p, "games").All().SelectMany(u => u.Offers).Where(o => o.Price != null)) { priced++; if (o.Price.Contains("{") || !o.Price.Contains("$") || !o.Price.Contains("US shops") || o.Price.Contains("$0")) odd.Add(o.Title + ": " + o.Price); }
                hidden += new Adviser(pc.Value, none, "games").All().Concat(new Adviser(pc.Value, aged, "games").All()).SelectMany(u => u.Offers).Count(o => o.Price != null || o.Value);
            }
            Check("prices: " + priced + " offers have one; without prices, or a year later, nothing is shown" + (odd.Count > 0 ? " NOT: " + odd[0] : ""), (priced > 80 || !p.Priced) && hidden == 0 && odd.Count == 0);
            if (!p.Priced) return;   // a year from now the ones built in are no longer shown

            var a = new Adviser(pcs["2019"], p, "games"); List<string> missing; var sum = p.Sum(new[] { "NVIDIA GeForce RTX 5060 8 GB", "650W power supply", "B550 motherboard" }, out missing); List<Finding> together; var lines = Shop.Judge(new List<ShopItem> { new ShopItem { Text = "RTX 5060" }, new ShopItem { Text = "B550 motherboard" }, new ShopItem { Text = "Ryzen 5 5500", On = false } }, a, p, out together);
            int card = p.Cards.First(c => c.Name == "RTX 5060").Usd.Lo; string total = Shop.Total(lines, p); Check("prices: a list adds up what's ticked and says what has no price (" + total + ")", sum != null && sum.Lo > card && missing.Count == 1 && total.Contains(Cost.Usd(card)) && total.Contains("1 part") && !total.Contains(Cost.Usd(card + p.Cpus.First(c => c.Name == "Ryzen 5 5500").Usd.Lo)));

            var money = new Dictionary<string, int> { { "RTX 3070 8GB $370", 370 }, { "RTX 3070 $90 must go today", 90 }, { "Selling my 3070, was $499 new, asking $320 obo", 320 }, { "RTX 5070 $1100", 1100 }, { "RX 6600 $180", 180 }, { "GTX 1060 6GB 60$", 60 }, { "Ryzen 7 5800X3D 250 USD", 250 }, { "990 PRO 2TB $200 + $15 shipping", 200 }, { "2x16GB DDR4 3200 $120", 120 }, { "US$ 1,200 RTX 4080", 1200 }, { "RTX 3060 en 300 dolares", 300 }, { "RTX 3060 precio: 280", 280 }, { "RD$ 15,000 RTX 3060", 0 }, { "RTX 3060 250 €", 0 }, { "RTX 3060 12GB", 0 }, { "750W PSU", 0 }, { "retail $999, RTX 4070 SUPER $700", 700 } };
            var bad = money.Where(x => Ad.Price(x.Key) != x.Value).Select(x => "“" + x.Key + "” = " + Ad.Price(x.Key)).ToList(); Check("prices: what an ad asks is read, and other money isn't taken for dollars" + (bad.Count > 0 ? " NOT: " + string.Join("; ", bad) : ""), bad.Count == 0 && Ad.Read("$560 for a GTX 1080", p).Single().Card.Name == "GTX 1080");
            Func<string, string> deal = t => { Sev s; string d = a.Deal(Ad.Read(t, p), t, out s); return s + ": " + d; }; int used = p.Cards.First(c => c.Name == "RTX 3070").Used.Lo, chip = p.Cpus.First(c => c.Name == "Ryzen 5 9600X").Usd.Lo;
            string[] said = { deal("RTX 3070 $" + used), deal("RTX 3070 $" + used / 4), deal("RTX 3070 $" + used * 2), deal("Ryzen 5 9600X $" + chip / 2), deal("Ryzen 5 9600X $" + chip * 2), deal("Ryzen 5 9600X sealed $" + chip), deal("Ryzen 5 9600X $" + chip * 9 / 10) };
            Check("prices: a fair, a suspicious and a too high price are told apart", said[0].StartsWith("Good") && said[1].Contains("suspiciously cheap") && said[1].StartsWith("Warn") && said[2].Contains("more than others ask") && said[3].StartsWith("Good") && said[4].Contains("more than a new one") && said[5].StartsWith("Good") && said[6].Contains("nearly as much as a new one") && deal("RTX 3070").EndsWith(": "));
        }

        // 138-141. Will my games run?
        static void GameChecks(PartList p, Dictionary<string, PcFacts> pcs)
        {
            string raw = Resource("games"); { int g = raw.IndexOf("\"guards\"", StringComparison.Ordinal); if (g > 0) raw = raw.Substring(0, g); } var all = GameList.BuiltIn(p); int rows = Regex.Matches(raw, "\"n\": ").Count; var odd = new List<string>();
            foreach (var g in all.Games) foreach (var n in new[] { g.Min, g.Rec }.Where(n => n != null)) { foreach (var c in Need.Names(n.Gpu)) if (Needs.Speed(c, p) <= 0) odd.Add(g.Name + ": " + c); foreach (var c in Need.Names(n.Cpu)) if (Ad.Known(c, p).Game <= 0) odd.Add(g.Name + ": " + c); }
            foreach (var g in all.Games.Where(g => g.Min != null && g.Rec != null)) if (g.Rec.CardI > 0 && g.Rec.Lines == 0 && g.Rec.CardI < g.Min.CardI * 0.95 || g.Rec.Ram > 0 && g.Rec.Ram < g.Min.Ram || g.Rec.Chip > 0 && g.Rec.Chip < g.Min.Chip * 0.85) odd.Add(g.Name + ": less recommended than needed");
            var twice = Regex.Matches(raw, "\"n\": \"([^\"]*)").Cast<Match>().Select(m => m.Groups[1].Value).GroupBy(n => n.ToLowerInvariant()).Where(g => g.Count() > 1).Select(g => string.Join(" = ", g)); odd.AddRange(twice);
            Check("games: " + all.Games.Count + " of " + rows + " games are read, with parts that are known" + (odd.Count > 0 ? " NOT: " + string.Join("; ", odd.Take(6)) : ""), all.Games.Count == rows && rows > 100 && odd.Count == 0);
            Check("games: short names, Steam numbers and other spellings find them", all.Find("gta v") != null && all.Find("Grand Theft Auto V").Id == 271590 && all.Find("Grand Theft Auto V Enhanced").Id == 3240220 && all.Find("Grand Theft Auto V Legacy").Id == 271590 && all.Find("Counter-Strike® 2").Id == 730 && all.Find("Zzxqv", "1091500").Name == "Cyberpunk 2077" && all.Find("ELDEN RING™").Id == 1245620 && all.Find("Zzxqv") == null && all.Search("elden").Count == 2 && all.Search("zzxqv").Count == 0 && all.Search("bg3").Count == 1);

            // A better part never makes a verdict worse, and a strong PC passes more than a weak one.
            Func<string, string, GamePower> power = (pc, with) => new Adviser(pcs[pc], p, "games").PowerFor(with == null ? null : Ad.Read(with, p)); Func<GamePower, int[]> levels = w => all.Games.Select(g => (int)WillItRun.Judge(g, w).Level).ToArray(); Func<int[], int[], int> worse = (x, y) => x.Zip(y, (q, r) => q > r ? 1 : 0).Sum();
            var now = levels(power("2019", null)); var card = levels(power("2019", "RTX 5070")); var both = levels(power("2019", "RTX 5070 + Ryzen 7 5800X3D + 2x16GB DDR4")); var best = levels(power("2025", null)); var low = levels(power("old laptop", null)); Func<int[], int> well = x => x.Count(v => v == 3);
            Check("games: a better part never makes it worse (run well: laptop " + well(low) + ", 2019 PC " + well(now) + ", with a card " + well(card) + ", with everything " + well(both) + ", new PC " + well(best) + " of " + rows + ")", worse(now, card) == 0 && worse(card, both) == 0 && worse(low, best) == 0 && well(low) < well(now) && well(now) < well(card) && well(card) < well(both) && well(best) > rows * 9 / 10 && low.Count(v => v == 1) > rows / 3);
            var doom = all.Games.First(g => g.Rays); var gtx = power("2019", null); gtx.CardI = 500; gtx.Chip = 500; gtx.Ram = 64; gtx.CardGb = 24; var four = power("2025", null); four.CardI = doom.Rec.CardI; var sharp = power("2025", null); sharp.CardI = doom.Rec.CardI; sharp.Screen = 4; var strange = power("2019", null); strange.CardKnown = false;
            Check("games: ray tracing, a sharper screen and an unknown card count", WillItRun.Judge(doom, gtx).Level == Plays.Below && WillItRun.Judge(doom, sharp).Level == Plays.Low && WillItRun.Judge(doom, four).Level == Plays.Well && WillItRun.Judge(doom, strange).Level != Plays.Well && WillItRun.Judge(null, gtx).Level == Plays.Unknown);

            // The reader for what makers write on Steam.
            Func<string, string> list = s => "<ul><li><strong>" + s.Replace("|", "<br></li><li><strong>").Replace(":", ":</strong>") + "</li></ul>"; var r1 = Needs.Read("Zqxw™", 5, list("Processor: Intel® Core™i5-6600K or AMD Ryzen R5 1600|Memory: 12 GB RAM|Graphics: NVIDIA GeForce 1060 6GB / AMD Radeon RX580 8GB or Intel® Arc™ A380 with 6GB of VRAM|Storage: 90 GB available space|Additional Notes: SSD required. TPM 2.0 and Secure Boot"), list("Processor: Dual Core 2.4 GHz|Memory: 16 GB RAM|Graphics: RTX 2070 Super, 5700-XT AMD|Additional Notes: 1440p / 60 FPS"), p);
            var r2 = Needs.Read("Old", 6, list("Processor: Quad core 2.6GHz|Memory: 512 MB RAM|Graphics: Intel HD Graphics 4000 or better|Hard Drive: 500 MB"), null, p); var r3 = Needs.Read("None", 7, list("Processor: something|Graphics: a good one"), "", p);
            Check("games: the maker's words are read (" + (r1 == null ? "" : r1.Min.Gpu + "; " + r1.Min.Cpu + "; " + r1.Rec.Gpu) + ")", r1 != null && r1.Min.Gpu == "GTX 1060 / RX 580 / Arc A380" && r1.Min.Cpu == "Core i5-6600K / Ryzen 5 1600" && r1.Min.Ram == 12 && r1.Min.Vram == 6 && r1.Gb == 90 && r1.Ssd && r1.Secure && !r1.Rays && r1.Rec.Cores == 2 && r1.Rec.Cpu == null && r1.Rec.Gpu.StartsWith("RTX 2070 SUPER") && r1.Rec.Lines == 1440 && r2.Min.Gpu == "Intel HD" && r2.Min.Cores == 4 && r2.Min.Ram == 1 && r2.Gb == 1 && r3 == null);
            var js = new JavaScriptSerializer(); var rnd = new Random(29); int kept = 0; for (int i = 0; i < 60; i++) { var sb = new StringBuilder(raw.Substring(0, 9000) + "]}"); for (int k = 0; k < 12; k++) sb[rnd.Next(sb.Length)] = "\"{}[]:,0x\n"[rnd.Next(10)]; var l = GameList.Parse(sb.ToString(), p); if (l != null) kept++; }
            Check("games: a broken file is refused or read in part, never more", GameList.Parse("", p) == null && GameList.Parse("[]", p) == null && GameList.Parse("{\"format\": 2, \"date\": \"2030-01-01\", \"games\": []}", p) == null && kept < 60);

            // Asking Steam, and the window. A stand-in answers.
            var steam = GameList.Steam; var fetch = GameList.Fetch; var mine = GamesDialog.Mine; var room = GamesDialog.Room; var sec = GamesDialog.Secured; int pause = GamesDialog.Pause; string own = GameList.Own, back = File.Exists(own) ? File.ReadAllText(own, Encoding.UTF8) : null, saved = GameList.Saved, old = File.Exists(saved) ? File.ReadAllText(saved, Encoding.UTF8) : null; var urls = new List<string>();
            try
            {
                if (File.Exists(own)) File.Delete(own); GameList.Fetch = () => null; GamesDialog.Pause = 1; GamesDialog.Room = () => 20L << 30; GamesDialog.Secured = () => false;
                GameList.Steam = u => { urls.Add(u); return u.Contains("storesearch") ? (u.Contains("Zqxw") ? "{\"items\":[{\"id\":77,\"name\":\"Zqxw Racing\"}]}" : "{\"items\":[]}") : "{\"77\":{\"success\":true,\"data\":{\"name\":\"Zqxw Racing\",\"pc_requirements\":{\"minimum\":" + js.Serialize(list("Processor: Core i5-6600|Memory: 8 GB RAM|Graphics: GTX 1060|Storage: 60 GB available space")) + ",\"recommended\":" + js.Serialize(list("Processor: Core i7-8700|Memory: 16 GB RAM|Graphics: RTX 3070")) + "}}}}"; };
                GamesDialog.Mine = () => new List<Game> { new Game { Name = "Cyberpunk 2077", Launcher = "Epic" }, new Game { Name = "Zqxw Racing", Launcher = "Xbox" }, new Game { Name = "Nobody Knows", Launcher = "GOG" } };
                using (var d = new GamesDialog(pcs["2019"], p, "graphics", false))
                {
                    Off(d); Clicked(d, () => d.Load(false)); string start = string.Join(" / ", d.List.Rows.Cast<DataGridViewRow>().Select(r => r.Cells[0].Value + "=" + r.Cells[1].Value)) + " | " + d.Ask.Text + " | " + d.With + " | " + d.Text2 + " | " + urls.Count; Func<string, int, string> cell = (n, c) => d.List.Rows.Cast<DataGridViewRow>().Where(r => (string)r.Cells[0].Value == n).Select(r => (string)r.Cells[c].Value).FirstOrDefault();
                    bool first = d.List.Rows.Count == 3 && cell("Cyberpunk 2077", 1) == "With lower settings" && cell("Zqxw Racing", 1) == "Not in the list" && d.Ask.Text.Contains("2") && d.With.StartsWith("With: R") && d.Text2.Contains("Recommended") && d.Text2.Contains("Your PC") == false && !d.Text2.Contains("most free space") && urls.Count == 0;
                    Clicked(d, () => d.AskSteam()); bool asked = cell("Zqxw Racing", 1) == "With lower settings" && cell("Nobody Knows", 1) == "Not in the list" && !d.Ask.Visible && File.Exists(own) && urls.All(u => u.StartsWith("https://store.steampowered.com/api/")) && urls.Count == 3;
                    var again = GameList.Newest(p, false); bool stays = again.Find("Zqxw Racing") != null && again.Find("Zqxw Racing").Gb == 60; d.Part.SelectedIndex = 0; Application.DoEvents(); bool alone = !d.List.Columns[2].Visible; d.Box.Text = "elden"; Application.DoEvents(); bool found = d.List.Rows.Count == 2 && d.Text2.Contains("most free space"); d.Box.Text = "zzxqv"; Application.DoEvents(); bool nothing = d.List.Rows.Count == 0 && d.Ask.Visible; d.Box.Text = ""; d.Which.SelectedIndex = 1; Application.DoEvents(); bool whole = d.List.Rows.Count == rows + 1;
                    GameList.Steam = u => { throw new IOException("no line"); }; d.Box.Text = "zzxqv"; Clicked(d, () => d.AskSteam()); bool offline = d.Answer.Contains("didn't answer"); d.Close();
                    Check("games: the window lists this PC's games, compares, searches and asks Steam only when told to" + (first && asked && stays && alone && found && nothing && whole && offline ? "" : " NOT: " + string.Join(", ", new[] { first, asked, stays, alone, found, nothing, whole, offline }) + " " + start), first && asked && stays && alone && found && nothing && whole && offline);
                }
            }
            finally { GameList.Steam = steam; GameList.Fetch = fetch; GamesDialog.Mine = mine; GamesDialog.Room = room; GamesDialog.Secured = sec; GamesDialog.Pause = pause; try { if (back != null) File.WriteAllText(own, back, new UTF8Encoding(false)); else File.Delete(own); if (old == null) File.Delete(saved); } catch { } }
        }

        // 142-143. The heads-up.
        static void BetterChecks(PartList p, Dictionary<string, PcFacts> pcs)
        {
            string raw = Resource("parts"), date = p.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); string next = (p.Date > DateTime.Today ? p.Date : DateTime.Today).AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); int cost = p.Cards.First(c => c.Name == "RTX 5060").Usd.Lo; Func<string, string> later = s => s.Replace("\"date\": \"" + date, "\"date\": \"" + next);
            string row = "{ \"n\": \"RTX 6060\", \"i\": 118, \"w\": 150, \"gb\": 12, \"psu\": 550, \"buy\": \"value\", \"usd\": [400, 450] },", grown = later(raw.Replace("\"gpus\": [", "\"gpus\": [\n    " + row)), cheap = later(Regex.Replace(raw, "(\"n\": \"RTX 5060\",[^}]*\"usd\": )\\[[^\\]]*\\]", "$1[" + cost * 8 / 10 + "]")); var a = PartList.Parse(grown); var b = PartList.Parse(cheap); int reads = 0; Func<PcFacts> pc = () => { reads++; return pcs["2019"]; }; string title;
            string s1 = Better.News(p, pc, "games", out title), s2 = Better.News(p, pc, "games", out title); bool quiet = s1 == null && s2 == null && reads == 0; string s3 = Better.News(a, pc, "games", out title), t3 = title, s4 = Better.News(a, pc, "games", out title); bool told = s3 != null && s3.Contains("RTX 6060") && t3 == "A better part for this PC" && s4 == null && reads == 1;
            Settings.Set("partsKnown", null); Better.Remember(p); string s5 = Better.News(a, () => pcs["2025"], "games", out title); Settings.Set("partsKnown", null); Shop.Save(new List<ShopItem> { new ShopItem { Text = "RTX 5060" } }); Better.Remember(p); string s6 = Better.News(b, pc, "games", out title), t6 = title;
            Check("heads-up: a new part that's worth it is told once, a PC that's better already hears nothing, and a price that falls is told (" + s3 + " | " + s6 + ")", a != null && b != null && quiet && told && s5 == null && s6 != null && s6.Contains("RTX 5060") && s6.Contains(Cost.Usd(cost)) && t6.StartsWith("Cheaper"));

            var fetch = PartList.Fetch; var teller = Watch.Teller; var turn = Watch.Switch; var facts = Watch.Pc; string saved = PartList.Saved, back = File.Exists(saved) ? File.ReadAllText(saved, Encoding.UTF8) : null; var said = new List<string>(); var turned = new List<bool>(); int asked = 0;
            try
            {
                Shop.Save(new List<ShopItem>()); Settings.Set("partsKnown", null); Watch.Teller = (t, x, page) => said.Add(page + ": " + x); Watch.Switch = yes => { turned.Add(yes); return null; }; Watch.Pc = () => pcs["2019"]; Settings.Set("upgradeUse", "games"); PartList.Fetch = () => { asked++; return null; };
                Watch.Run(); bool off = asked == 0; string e = Watch.Set("parts", true); bool on = e == null && Watch.Parts && turned.SequenceEqual(new[] { true }); Watch.Run(); Watch.Run(); bool retry = asked == 2 && said.Count == 0;   // no internet: again next time
                PartList.Fetch = () => { asked++; return grown; }; Watch.Run(); Watch.Run(); bool once = asked == 3 && said.Count == 1 && said[0].StartsWith("thispc:1: ") && said[0].Contains("RTX 6060"); Settings.Set("partsDay", null); Watch.Run(); bool noMore = asked == 4 && said.Count == 1; Watch.Set("parts", false);
                Check("heads-up: off until it's turned on, once a day, and again later when there's no internet" + (off && on && retry && once && noMore ? "" : " NOT: " + string.Join(", ", new[] { off, on, retry, once, noMore }) + " " + asked + " " + string.Join(" | ", said)), off && on && retry && once && noMore && !Watch.Parts && turned.SequenceEqual(new[] { true, false }));
            }
            finally { PartList.Fetch = fetch; Watch.Teller = teller; Watch.Switch = turn; Watch.Pc = facts; try { if (back != null) File.WriteAllText(saved, back, new UTF8Encoding(false)); else File.Delete(saved); } catch { } }
        }
    }
}
