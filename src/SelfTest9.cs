using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PCTuner
{
    // The self-test's part about "Check a part I found" and "My shopping list".
    static partial class SelfTest
    {
        // What the reader makes of an ad, in one line: "graphics NVIDIA GeForce RTX 3070 8 GB + power Power supply 650 watts".
        static string Said(string ad, PartList p) { var l = Ad.Read(ad, p); return string.Join(" + ", l.Select(x => x.Key + " " + x.Name + (x.Laptop ? " (laptop)" : "") + (x.Server ? " (server)" : "") + (string.IsNullOrEmpty(x.Kind) ? "" : " <" + x.Kind + ">"))) + (Ad.Whole(ad, l) ? " = PC" : ""); }

        static readonly string[] Ads =
        {
            "RTX 3070 8GB", "graphics NVIDIA GeForce RTX 3070 8 GB", "rtx3070ti", "graphics NVIDIA GeForce RTX 3070 Ti 8 GB", "4070S", "graphics NVIDIA GeForce RTX 4070 SUPER 12 GB",
            "MSI GeForce RTX 3070 Ventus 3X 8GB GDDR6 used, works great, needs 650W PSU", "graphics NVIDIA GeForce RTX 3070 8 GB", "gtx1660super 6gb", "graphics NVIDIA GeForce GTX 1660 SUPER 6 GB",
            "RX 6700XT 12GB red devil", "graphics AMD Radeon RX 6700 XT 12 GB", "radeon 580 8gb", "graphics AMD Radeon RX 580 8 GB", "Intel Arc B580 12GB Limited Edition", "graphics Intel Arc B580 12 GB", "5700XT", "graphics AMD Radeon RX 5700 XT 8 GB",
            "RTX 3060 Laptop GPU 6GB", "graphics NVIDIA GeForce RTX 3060 6 GB (laptop)", "Quadro P2000 5GB", "graphics Quadro P2000", "RTX 3080 10GB, faster than RTX 4070", "graphics NVIDIA GeForce RTX 3080 10 GB", "Intel UHD Graphics 770", "",
            "i7 12700k", "processor Intel Core i7-12700K", "Intel Core i5 12400F BX8071512400F", "processor Intel Core i5-12400F", "9400F", "processor Intel Core i5-9400F", "5800 X3D", "processor AMD Ryzen 7 5800X3D", "R5 3600 CPU", "processor AMD Ryzen 5 3600",
            "Ryzen 9 5900XT", "processor AMD Ryzen 9 5900XT", "Core Ultra 7 265K", "processor Intel Core Ultra 7 265K", "8700G", "processor AMD Ryzen 7 8700G", "Threadripper 3960X", "processor AMD Ryzen Threadripper 3960X", "Core i7 9th gen", "processor Intel Core i7",
            "MSI B550M PRO-VDH WIFI AM4 DDR4 mATX motherboard", "board Motherboard with B550", "ASUS ROG STRIX Z790-E GAMING WIFI DDR5", "board Motherboard with Z790", "B450M DS3H works with Ryzen 5000, supports up to 128GB DDR4", "board Motherboard with B450", "placa madre B450M AM4", "board Motherboard with B450",
            "2x16GB DDR4 3200", "memory Memory 2 × 16 GB DDR4", "Corsair Vengeance LPX 32GB (2 x 16) 3200", "memory Memory 2 × 16 GB DDR4", "8GB DDR3 1600MHz SODIMM laptop", "memory Memory 8 GB DDR3 (laptop)", "PC4-25600S 16GB", "memory Memory 16 GB DDR4 (laptop)",
            "32GB PC4-2400T-R ECC Registered server", "memory Memory 32 GB DDR4 (server)", "Kingston FURY Beast 16GB 6000MT/s", "memory Memory 16 GB DDR5", "memoria ram 8gb ddr4 para portátil", "memory Memory 8 GB DDR4 (laptop)", "SanDisk 128GB microSD memory card", "",
            "Samsung 990 PRO 2TB", "drives Samsung 990 PRO 2 TB <nvme>", "Samsung 870 EVO 1TB SATA", "drives Samsung 870 EVO 1 TB <sata>", "Seagate Barracuda 4TB HDD", "drives Hard disk 4 TB <hdd>", "1TB SSD + 2TB HDD", "drives SSD 1 TB <ssd> + drives Hard disk 2 TB <hdd>", "512GB M.2 SATA SSD", "drives M.2 SATA SSD 512 GB <m2sata>",
            "Samsung T7 Portable SSD 1TB USB", "drives USB drive 1 TB <usb>", "1.92TB SAS SSD", "drives Server drive 1.92 TB <server>", "disco duro 1tb", "drives Hard disk 1 TB <hdd>",
            "Corsair RM850e", "power Corsair RM850e", "fuente de poder 650W", "power Power supply 650 watts", "Cooler Master 750W PSU", "power Power supply 750 watts", "90W laptop charger", "",
            "AX210NGW", "wifi Intel AX210 (Wi-Fi 6) <m2>", "wifi 6 pcie card", "wifi Card for Wi-Fi 6 <card>", "Cooler Master Hyper 212 for LGA1151", "cooler Processor cooler Cooler Master Hyper 212 <air>", "RTX 3070 with triple fan cooler", "graphics NVIDIA GeForce RTX 3070 8 GB",
            "27 inch 1440p 165Hz monitor", "screen Screen 27\" 2560 × 1440 165 Hz", "laptop battery for HP 15", "battery Battery", "Logitech H390 headset", "", "NZXT H510 case white", "case NZXT H510", "hello world", "", "1234", "", "red bicycle", "",
            "i5-12400F + B660M + 16GB DDR4 combo", "processor Intel Core i5-12400F + board Motherboard with B660 + memory Memory 16 GB DDR4",
            "Gaming PC i5-12400F, RTX 3060 12GB, 16GB DDR4 3200, 1TB NVMe SSD, 650W PSU, B660 motherboard, Windows 11", "graphics NVIDIA GeForce RTX 3060 12 GB + processor Intel Core i5-12400F + board Motherboard with B660 + memory Memory 16 GB DDR4 + drives NVMe SSD 1 TB <nvme> + power Power supply 650 watts = PC",
            "Dell laptop i5-8250U 8GB RAM 256GB SSD", "processor Intel Core i5-8250U + memory Memory 8 GB (laptop) + drives SSD 256 GB <ssd> = PC",
        };

        // PC, what it's used for, the ad, and how it has to be judged.
        static readonly string[] Fits =
        {
            "2019/games/RTX 3070 8GB", "Info Check the power supply", "2019/games/GTX 1060 6GB", "Info Fits, but it isn't faster", "2019/games/5800X3D", "Info Fits after a BIOS update", "2019/games/i7-12700K", "Bad Doesn't fit this PC", "2019/games/Ryzen 7 7800X3D", "Bad Doesn't fit this PC",
            "2019/games/2x16GB DDR4 3200", "Good Fits", "2019/games/16GB DDR5", "Bad Doesn't fit this PC", "2019/games/B550M motherboard", "Bad Doesn't fit your processor", "2019/games/B760 motherboard DDR5", "Bad Doesn't fit your processor", "2019/games/Hyper 212 cooler LGA1700 LGA1200", "Bad Not for your socket",
            "2022/games/RTX 5060", "Good Fits", "2022/games/i5-12600K", "Good Fits", "2022/games/i5-12400F", "Info You already have this one", "2025/games/Ryzen 5 9600X", "Info Fits, but it isn't faster", "2025/games/AX211 card M.2", "Bad Doesn't fit this PC", "2025/games/32GB DDR4 ECC REG", "Bad Doesn't fit this PC",
            "2014/everyday/NVMe SSD 1TB", "Bad Doesn't fit this PC", "2014/everyday/1TB SATA SSD", "Good Fits in place of the old one", "2014/games/i7-8700K", "Bad Doesn't fit this PC", "2011/everyday/i7-2600", "Good Fits", "2011/everyday/8GB DDR4", "Bad Doesn't fit this PC",
            "old laptop/everyday/16GB DDR4 SODIMM", "Info Look up your model first", "old laptop/everyday/16GB DDR4 DIMM desktop RAM", "Bad Doesn't fit this PC", "old laptop/everyday/RTX 3060", "Bad Doesn't fit this PC", "old laptop/everyday/1TB SATA SSD", "Good Fits in place of the old one", "old laptop/everyday/laptop battery", "Info It has to be for your model",
            "thin laptop/work/16GB DDR5", "Bad Doesn't fit this PC", "office/games/RTX 3060 12GB", "Bad Too big for this PC", "office/games/RTX 3050 6GB", "Info Look up your model first", "office/everyday/B550 motherboard", "Bad Doesn't fit this PC", "office/everyday/i7-8700", "Info Check your board's list",
            "nothing known/everyday/i5-12400", "Info Check your board's list", "nothing known/everyday/16GB DDR4", "Info Check your board first", "nothing known/everyday/650W PSU", "Info Check what your PC needs", "2011/games/Intel Arc B580", "Warn Much slower in this PC", "2014/games/550W PSU", "Good Strong enough", "2025/games/750W PSU", "Bad Too weak", "nothing known/everyday/27 inch 4K monitor", "Good Fits",
        };

        static void FoundChecks()
        {
            var p = PartList.BuiltIn(); var pcs = MadeUpPcs(); var uses = new[] { "everyday", "games", "work" }; var wrong = new List<string>();

            // 121. Reading an ad: names as people write them, in English and Spanish, and what isn't a part.
            for (int i = 0; i < Ads.Length; i += 2) { string s = Dot(Said(Ads[i], p)); if (s != Ads[i + 1]) wrong.Add("“" + Ads[i] + "” = " + s); }
            Check("found: " + Ads.Length / 2 + " ads read right" + (wrong.Count > 0 ? " NOT: " + string.Join("; ", wrong) : ""), wrong.Count == 0); wrong.Clear();

            // 122. Everything the advice offers can go on the list: it's read back as that part, and it's never called wrong for the same PC.
            int n = 0;
            foreach (var pc in pcs) foreach (var use in uses)
            {
                var a = new Adviser(pc.Value, p, use);
                foreach (var u in a.All()) foreach (var o in u.Offers)
                {
                    if (o.Buy == null) { if (u.Key != "battery") wrong.Add(pc.Key + ": nothing to put on the list for " + o.Title); continue; }
                    var l = o.Buy.SelectMany(b => { var r = Ad.Read(b, p); if (r.Count != 1) wrong.Add(pc.Key + ": “" + b + "” is read as " + r.Count + " parts"); return r; }).ToList(); var plan = a.With(l); n++;
                    foreach (var x in l) { var f = a.For(x, plan); if (f.FitSev >= Sev.Bad || f.FitSev == Sev.Warn && o.FitSev < Sev.Warn) wrong.Add(pc.Key + "/" + use + ": " + o.Title + " → " + x.Name + ": " + f.Fit); }
                    if (o.Buy.Length > 1) foreach (var t in a.Together(l)) if (t.Sev == Sev.Bad) wrong.Add(pc.Key + "/" + use + ": " + o.Title + " → " + t.Title);
                }
            }
            Check("found: all " + n + " offers of the advice can be put on the list and are judged the same there" + (wrong.Count > 0 ? " NOT: " + string.Join("; ", wrong.Distinct().Take(8)) : ""), wrong.Count == 0 && n > 100); wrong.Clear();
            foreach (var c in p.Cpus) { var x = Ad.Cores(c.Name); if (x == null || x[0] != c.P || x[1] != c.E || x[2] != c.T) wrong.Add(c.Name + " " + (x == null ? "?" : string.Join("/", x))); }
            Check("found: cores worked out from the name, for all " + p.Cpus.Count + " processors in the list" + (wrong.Count > 0 ? " NOT: " + string.Join("; ", wrong.Take(8)) : ""), wrong.Count == 0); wrong.Clear();

            // 123. Does it fit? One part on one PC.
            for (int i = 0; i < Fits.Length; i += 2)
            {
                var x = Fits[i].Split(new[] { '/' }, 3); var l = Ad.Read(x[2], p); var a = new Adviser(pcs[x[0]], p, x[1]); if (l.Count != 1) { wrong.Add(Fits[i] + ": " + l.Count + " parts"); continue; }
                var o = a.For(l[0], a.With(l)); if (o.FitSev + " " + o.Fit != Fits[i + 1]) wrong.Add(Fits[i] + ": " + o.FitSev + " " + o.Fit);
            }
            Check("found: " + Fits.Length / 2 + " parts judged right" + (wrong.Count > 0 ? " NOT: " + string.Join("; ", wrong) : ""), wrong.Count == 0); wrong.Clear();

            // 124. Several parts together.
            Func<string, string, string> both = (k, ads) => { var l = ads.Split('+').SelectMany(t => Ad.Read(t, p)).ToList(); return string.Join("|", new Adviser(pcs[k], p, "games").Together(l).Select(t => t.Sev + " " + t.Title)); };
            var tog = new Dictionary<string, string[]>
            {
                { "2019|i5-13600K + Z690 motherboard DDR4 + RTX 4070 Ti Super + 650W PSU", new[] { "Bad The power supply on the list is too weak", "Warn The cooler probably doesn't fit the new board", "Info Windows has to be activated again", "Good The memory fits the board" } },
                { "2019|i5-13600K + Z690 motherboard DDR4 + RTX 4070 Ti Super + 850W PSU", new[] { "Good The power supply on the list is strong enough" } },
                { "2019|Ryzen 5 5600 + Z690 motherboard DDR4", new[] { "Bad The board and the processor on the list don't fit each other" } },
                { "2014|B550 motherboard + Ryzen 5 5600 + 16GB DDR3", new[] { "Bad The memory on the list is DDR3, and the board takes DDR4" } },
                { "2014|B550 motherboard + Ryzen 5 5600", new[] { "Bad The board needs DDR4 memory; you have DDR3" } },
                { "2019|Ryzen 7 5800X3D + RTX 5070", new[] { "Info Your power supply has to have about 650 watts" } },
                { "2019|RTX 5060 + RTX 5070", new[] { "Warn 2 of the same: NVIDIA GeForce RTX 5060 8 GB, NVIDIA GeForce RTX 5070 12 GB" } },
            };
            foreach (var t in tog) { var x = t.Key.Split('|'); string s = both(x[0], x[1]); foreach (var w in t.Value) if (!s.Split('|').Contains(w)) wrong.Add(t.Key + ": “" + w + "” is missing in: " + s); }
            Check("list: what goes together and what doesn't, " + tog.Count + " lists" + (wrong.Count > 0 ? " NOT: " + string.Join(" / ", wrong) : ""), wrong.Count == 0); wrong.Clear();
            Sev worst; Check("list: one sentence for the whole list", Adviser.Verdict(new[] { Sev.Good, Sev.Bad }, 2, out worst).StartsWith("Don't buy") && worst == Sev.Bad && Adviser.Verdict(new[] { Sev.Good, Sev.Good }, 2, out worst).StartsWith("Everything") && worst == Sev.Good && Adviser.Verdict(new[] { Sev.Good }, 1, out worst) == "It fits this PC.");

            // 125. Parts and PCs by chance, odd text and very long text: never an error, an empty answer or an open {0}.
            var rnd = new Random(29); var words = Ads.Where((x, i) => i % 2 == 0).SelectMany(x => x.Split(' ')).Concat(new[] { "(", "{0}", "\\", "x", "GB", "2x", "DDR", "i9-", "Ryzen", "RTX", "99999999999999999999GB", "\u0000", "é", "🙂", "\"" }).ToArray(); var names = pcs.Keys.ToArray(); long slowest = 0; string slow = "";
            for (int i = 0; i < 1500 && wrong.Count < 5; i++)
            {
                string ad = i % 3 == 0 ? Ads[2 * rnd.Next(Ads.Length / 2)] + " + " + Ads[2 * rnd.Next(Ads.Length / 2)] : string.Join(" ", Enumerable.Range(0, i % 100 == 1 ? 400 : rnd.Next(1, 14)).Select(k => words[rnd.Next(words.Length)])); string k0 = names[rnd.Next(names.Length)];
                try
                {
                    var w = System.Diagnostics.Stopwatch.StartNew(); var l = Ad.Read(ad, p); if (w.ElapsedMilliseconds > slowest) { slowest = w.ElapsedMilliseconds; slow = ad; }
                    var a = new Adviser(pcs[k0], p, uses[i % 3]); var plan = a.With(l); var all = l.Select(x => a.For(x, plan)).ToList();
                    foreach (var s in all.SelectMany(o => new[] { o.Title, o.Fit, o.Why ?? "-", o.Gain ?? "-" }.Concat(o.Check)).Concat(a.Together(l).SelectMany(t => new[] { t.Title, t.Detail }))) if (s == null || s.Length == 0 && !all.Any(o => o.Gain == "" || o.Why == "") || Regex.IsMatch(s, @"\{\d\}|  |NaN|∞")) wrong.Add(k0 + " / " + ad + ": “" + s + "”");
                    foreach (var o in all) if (string.IsNullOrEmpty(o.Fit) || string.IsNullOrEmpty(o.Title)) wrong.Add(k0 + " / " + ad + ": no answer");
                }
                catch (Exception ex) { wrong.Add(k0 + " / " + ad + ": " + ex.GetType().Name + " " + string.Join(" ", ex.StackTrace.Split('\n').Take(3).Select(x => x.Trim()))); }
            }
            foreach (var junk in new[] { new string('1', 3000), string.Concat(Enumerable.Repeat("2x", 1500)), string.Concat(Enumerable.Repeat("16GB ", 600)), string.Concat(Enumerable.Repeat("i5 ", 1000)), new string(' ', 3000), string.Concat(Enumerable.Repeat("RTX ", 700)), null })
            { var w = System.Diagnostics.Stopwatch.StartNew(); try { Ad.Read(junk, p); } catch (Exception ex) { wrong.Add("long text: " + ex.GetType().Name); } if (w.ElapsedMilliseconds > slowest) { slowest = w.ElapsedMilliseconds; slow = (junk ?? "").Substring(0, 12) + "…"; } }
            Check("found: 1,500 ads by chance and very long ones (slowest " + slowest + " ms)" + (wrong.Count > 0 ? " NOT: " + string.Join("; ", wrong) : slowest > 1500 ? " SLOW: " + slow : ""), wrong.Count == 0 && slowest <= 1500); wrong.Clear();

            ShopChecks(p, pcs); PartLinkChecks(p, pcs);
        }

        // 126-128. The list that's kept, both windows and the page to print.
        static void ShopChecks(PartList p, Dictionary<string, PcFacts> pcs)
        {
            string was = Settings.Get("shopping"); var browser = UpgradeTab.Browser; var opened = new List<string>(); var made = new List<string>();
            try
            {
                Settings.Set("shopping", null); UpgradeTab.Browser = opened.Add; Func<string> kept = () => (Settings.Get("shopping") ?? "").Replace("\n", " / ");
                bool on = Shop.Toggle(new[] { "RTX 5060" }), two = Shop.Toggle(new[] { "Ryzen 5 5600", "B550 motherboard" }); string three = kept(); bool has = Shop.Has(new[] { "rtx 5060" }) && !Shop.Has(new[] { "RTX 5060 Ti" }) && !Shop.Has(null) && Shop.Title.EndsWith("(3)"); Shop.Toggle(new[] { "RTX 5060" }); string rest = kept();
                Shop.Save(Enumerable.Range(1, 40).Select(i => new ShopItem { Text = "part " + i }).ToList()); int most = Shop.Load().Count; bool full = !Shop.Toggle(new[] { "one more" }) && Shop.Load().Count == most;
                Settings.Set("shopping", "0|RTX 5060\n\nZqxw\n1|\n1|650W PSU"); var odd = Shop.Load();
                Check("list: kept, ticked off, at most " + most + " parts, and an odd line does no harm (" + three + ")", on && two && has && three == "1|RTX 5060 / 1|Ryzen 5 5600 / 1|B550 motherboard" && rest == "1|Ryzen 5 5600 / 1|B550 motherboard" && most == Shop.Most && full && odd.Count(x => x.Text == "RTX 5060" && !x.On) == 1 && odd.Count(x => x.Text == "650W PSU" && x.On) == 1 && odd.All(x => x.Text.Trim().Length > 0));

                Settings.Set("shopping", null); var a = new Adviser(pcs["2019"], p, "games");
                using (var d = new PartCheckDialog(a, p))
                {
                    Off(d); Func<List<Button>> list = () => Inner(d).OfType<Button>().Where(b => "list".Equals(b.Tag)).ToList(); Func<string, bool> shows = t => Inner(d).OfType<Label>().Any(x => x.Text.Contains(t));
                    d.Words = "red bicycle"; d.Check(); bool none = d.Answers.Count == 0 && shows("No part recognized") && list().Count == 0;
                    d.Words = "MSI Gaming X RTX 3070 8GB, used"; d.Check(); Application.DoEvents(); bool one = d.Answers.Count == 1 && shows("Check the power supply") && !shows("No part recognized") && list().Count == 1; list()[0].PerformClick(); Application.DoEvents(); string put = kept(); var search = Inner(d).OfType<Button>().FirstOrDefault(b => b.Text == "Search online"); if (search != null) search.PerformClick();
                    list()[0].PerformClick(); Application.DoEvents(); bool off = kept() == ""; list()[0].PerformClick();
                    d.Words = "Ryzen 7 5800X3D\r\n16GB DDR5 5600"; d.Check(); bool more = d.Answers.Count == 2 && shows("2 parts found") && shows("Doesn't fit this PC");
                    d.Words = "Gaming PC i5-12400F, RTX 3060 12GB, 16GB DDR4, 1TB SSD"; d.Check(); bool pc = shows("This looks like a whole PC"); d.Words = ""; d.Check(); bool empty = d.Answers.Count == 0 && list().Count == 0; d.Close();
                    Check("found: the window says what fits, and puts it on the list and takes it off (" + put + ")", none && one && put == "1|MSI Gaming X RTX 3070 8GB, used" && off && more && pc && empty && opened.Count == 1 && opened[0].StartsWith("https://"));
                }

                Shop.Save(new[] { "i5-13600K", "Z690 motherboard DDR4", "RTX 4070 Ti Super", "650W PSU", "<script>alert(1)</script>" }.Select(x => new ShopItem { Text = x }).ToList());
                using (var d = new ShopDialog(a, p))
                {
                    Off(d); Func<List<CheckBox>> ticks = () => Inner(d).OfType<CheckBox>().ToList(); Func<string, bool> shows = t => Inner(d).OfType<Label>().Any(x => x.Text.Contains(t));
                    bool bad = d.Lines.Count == 5 && ticks().Count == 5 && d.Together.Any(t => t.Sev == Sev.Bad) && shows("Don't buy it like this") && d.Lines[4].Fit.Fit == "Not recognized";
                    string path = d.Print(), html = File.ReadAllText(path), text = Shop.AsText(d.Lines, d.Together); made.Add(path);
                    Check("list: the page to print has every part and answer, and nothing from an ad runs in it", d.Lines.All(x => html.Contains(System.Net.WebUtility.HtmlEncode(x.Fit.Title)) || x == d.Lines[4]) && d.Together.All(t => html.Contains(System.Net.WebUtility.HtmlEncode(t.Title)) && text.Contains(t.Title)) && !html.Contains("<script") && html.Contains("&lt;script&gt;") && !html.Contains("MS-7C02") && html.Contains("onclick=\"print()\""));
                    ticks()[3].Checked = false; Until(() => d.Together.All(t => t.Sev != Sev.Bad), 3000); bool less = d.Together.All(t => t.Sev != Sev.Bad) && kept().Contains("0|650W PSU") && ticks().Count == 5 && !ticks()[3].Checked;
                    Inner(d).OfType<Button>().Last(b => b.Text == "Remove").PerformClick(); Until(() => d.Lines.Count == 4, 3000); bool gone = d.Lines.Count == 4 && !kept().Contains("script");
                    while (d.Lines.Count > 0) { int k = d.Lines.Count; Inner(d).OfType<Button>().First(b => b.Text == "Remove").PerformClick(); Until(() => d.Lines.Count < k, 3000); if (d.Lines.Count == k) break; }
                    bool none = d.Lines.Count == 0 && shows("The list is empty") && !Inner(d).OfType<Button>().Single(b => b.Text == "Print or save").Enabled; d.Close();
                    Check("list: the window checks again after each tick and each part taken off", bad && less && gone && none && Shop.Load().Count == 0);
                }
            }
            finally { Settings.Set("shopping", was); UpgradeTab.Browser = browser; foreach (var f in made) try { File.Delete(f); } catch { } }
        }

        // 129-130. The ways in: the buttons on the tab, and the findings of "Why is it slow?" and Gaming that lead to it.
        static void PartLinkChecks(PartList p, Dictionary<string, PcFacts> pcs)
        {
            string was = Settings.Get("shopping"), use = Settings.Get("upgradeUse"); var fetch = PartList.Fetch;
            try
            {
                Settings.Set("shopping", null); Settings.Set("upgradeUse", "games"); PartList.Fetch = () => null;
                using (var w = new Form { ClientSize = new System.Drawing.Size(1100, 700) })
                {
                    var page = new ThisPcPage(pcs["2019"]); w.Controls.Add(page); Off(w); page.Activate(); page.ShowTab(1); Until(() => page.Guide.List.Count > 0 && !page.Busy, 15000); var g = page.Guide; g.Pick("graphics"); Application.DoEvents();
                    Func<List<Button>> list = () => Inner(g.Pane).OfType<Button>().Where(b => "list".Equals(b.Tag)).ToList(); int offers = g.List.First(u => u.Key == "graphics").Offers.Count, all = list().Count; list()[0].PerformClick(); Application.DoEvents();
                    bool put = Shop.Load().Count == 1 && list()[0].Text.Contains("On my list") && g.ShopButton.Text.EndsWith("(1)"); list()[0].PerformClick(); Application.DoEvents(); bool off = Shop.Load().Count == 0 && list()[0].Text == "Add to my list" && g.ShopButton.Text == "My shopping list";
                    Shop.Save(Enumerable.Range(1, Shop.Most).Select(i => new ShopItem { Text = "part " + i }).ToList()); list()[0].PerformClick(); Application.DoEvents(); bool full = page.StatusNow.Contains("full");
                    Check("upgrade page: every offer can go on the shopping list and off again, and a full list says so", offers == all && all > 0 && g.FoundButton.Enabled && g.ShopButton.Enabled && put && off && full); w.Close();
                }
            }
            finally { Settings.Set("shopping", was); Settings.Set("upgradeUse", use); PartList.Fetch = fetch; }

            long gb = 1073741824L; Func<int, int, bool, List<Finding>> slow = (total, used, hdd) => Slow.Judge(new SlowInput { MemTotal = total * gb, MemUsed = used * gb, FreeC = 100 * gb, SizeC = 200 * gb, WinHdd = hdd }).Where(f => f.Page == "thispc:1").ToList();
            var both = slow(8, 7, true); Check("slow: little memory and a hard disk lead to the parts that help; a big memory that's full doesn't", both.Count == 2 && both.Any(f => f.Item == "Memory" && f.Title.Contains("8")) && both.Any(f => f.Item == "Drives" && f.Sev == Sev.Warn) && slow(32, 30, false).Count == 0 && slow(8, 3, false).Count == 0);
            Func<string, List<Finding>> game = k => { var i = new GameInput { Parts = new Adviser(pcs[k], p, "games").All(), Ram = pcs[k].Ram.ToList(), Slots = 4 }; return Gaming.Judge(i).Where(f => f.Fix != null && f.Fix.StartsWith("go:")).ToList(); };
            var weak = game("2019"); var best = game("2025"); var shown = new HashSet<string>(new Adviser(pcs["2019"], p, "games").All().Select(u => L.T(u.Part)));
            Check("gaming: the parts that hold games back lead to what fits (" + string.Join(", ", weak.Select(f => f.Item)) + "), a PC with the best has none", weak.Any(f => f.Item == "Graphics card") && weak.All(f => f.Sev == Sev.Info && shown.Contains(f.Item) && f.FixText == "See what fits") && best.Count == 0 && Gaming.Judge(new GameInput()).All(f => f.Fix == null || !f.Fix.StartsWith("go:")));
        }
    }
}
