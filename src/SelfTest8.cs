using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace PCTuner
{
    // The checks of 2.8's upgrade guide (This PC → What can I upgrade?). The PCs are made up, nothing is asked online, and no browser opens.
    static partial class SelfTest
    {
        const long OneGb = 1073741824L;

        // drives: "name,bus,kind (3 hard disk, 4 SSD),GB|…", Windows on the first. type: 24 DDR3, 26 DDR4, 34 DDR5, 35 LPDDR5. form: 8 desktop, 12 laptop.
        static PcFacts MadeUp(string cpu, int cores, int threads, string maker, string board, int sticks, int gb, int type, string gpu, double vram, string drives, int chassis = 3, string model = null, int w = 1920, int h = 1080, int hz = 60, int slots = 4, int form = 8, double free = 50)
        {
            int speed = type == 24 ? 1600 : type == 26 ? 3200 : 5600;
            var f = new PcFacts { Cpu = cpu, Cores = cores, Threads = threads, BoardMaker = maker, Board = board, Slots = slots, Chassis = chassis, Model = model, Maker = model == null ? null : maker, Uefi = true, Windows = "Microsoft Windows 11 Home", RamUsedPct = 45, RamVisible = sticks * gb * OneGb };
            for (int i = 0; i < sticks; i++) f.Ram.Add(new RamStick { Bytes = gb * OneGb, Speed = speed, Rated = speed, Type = type, Form = form });
            if (gpu != null) f.Gpus.Add(new GpuFacts { Name = gpu, Vram = (long)(vram * OneGb) });
            int k = 0; foreach (var d in drives.Split('|')) { var x = d.Split(','); f.Drives.Add(new DriveFacts { Name = x[0], Bus = x[1], Media = int.Parse(x[2]), Bytes = long.Parse(x[3]) * 1000000000L, Number = k, Windows = k == 0 }); k++; }
            f.SizeC = f.Drives[0].Bytes; f.FreeC = (long)(f.SizeC * free / 100);
            f.Screens.Add(new ScreenFacts { W = w, H = h, Hz = hz, MaxHz = hz, Main = true }); f.Nets.Add(new NetFacts { Name = "Realtek PCIe GbE Family Controller", Bps = 1000000000 });
            return f;
        }

        static Dictionary<string, PcFacts> MadeUpPcs()
        {
            var s = new Dictionary<string, PcFacts>();
            s["2011"] = MadeUp("Intel(R) Core(TM) i5-2500 CPU @ 3.30GHz", 4, 4, "ASUSTeK Computer INC.", "P8H67-M PRO", 2, 4, 24, "NVIDIA GeForce GTX 750 Ti", 2, "WDC WD10EZEX,SATA,3,1000");
            s["2014"] = MadeUp("Intel(R) Core(TM) i7-4790K CPU @ 4.00GHz", 4, 8, "ASUSTeK COMPUTER INC.", "Z97-A", 2, 8, 24, "NVIDIA GeForce GTX 970", 4, "Samsung SSD 850 EVO 250GB,SATA,4,250|ST2000DM001,SATA,3,2000", free: 5);
            s["2019"] = MadeUp("AMD Ryzen 5 2600 Six-Core Processor             ", 6, 12, "Micro-Star International Co., Ltd.", "B450 TOMAHAWK (MS-7C02)", 2, 8, 26, "NVIDIA GeForce GTX 1660 SUPER", 6, "Kingston A2000,NVMe,4,500", hz: 144);
            s["2022"] = MadeUp("12th Gen Intel(R) Core(TM) i5-12400F", 6, 12, "Gigabyte Technology Co., Ltd.", "B660M DS3H DDR4", 2, 8, 26, "NVIDIA GeForce RTX 3060", 12, "WD Blue SN570 1TB,NVMe,4,1000", w: 2560, h: 1440, hz: 165);
            s["2025"] = MadeUp("AMD Ryzen 7 9800X3D 8-Core Processor", 8, 16, "ASUSTeK COMPUTER INC.", "TUF GAMING B850-PLUS WIFI", 2, 16, 34, "NVIDIA GeForce RTX 5080", 16, "Samsung SSD 990 PRO 2TB,NVMe,4,2000", w: 2560, h: 1440, hz: 165);
            s["thin laptop"] = MadeUp("12th Gen Intel(R) Core(TM) i7-1260P", 12, 16, "Dell Inc.", "0RH1JY", 8, 2, 35, "Intel(R) Iris(R) Xe Graphics", 0.1, "PM9A1 NVMe,NVMe,4,512", 10, "XPS 13 9320", slots: 8, form: 0);
            s["thin laptop"].Batteries.Add(new BatteryInfo { Design = 50000, Full = 27000, Cycles = 600 }); s["thin laptop"].HasBattery = true; s["thin laptop"].WifiCard = "Killer(R) Wi-Fi 6E AX1675i 160MHz";
            s["old laptop"] = MadeUp("Intel(R) Core(TM) i5-8250U CPU @ 1.60GHz", 4, 8, "HP", "83F8", 1, 8, 26, "Intel(R) UHD Graphics 620", 1, "TOSHIBA MQ04ABF100,SATA,3,1000", 10, "HP Laptop 15-da0xxx", 1366, 768, slots: 2, form: 12);
            s["old laptop"].WifiCard = "Realtek RTL8821CE 802.11ac PCIe Adapter"; s["old laptop"].Nets.Clear(); s["old laptop"].Nets.Add(new NetFacts { Name = "Realtek RTL8821CE 802.11ac PCIe Adapter", Bps = 200000000, Wifi = true });
            s["office"] = MadeUp("Intel(R) Core(TM) i5-8500 CPU @ 3.00GHz", 6, 6, "Dell Inc.", "0Y7WYT", 1, 8, 26, "Intel(R) UHD Graphics 630", 1, "SK hynix SC311 SATA 256GB,SATA,4,256", 15, "OptiPlex 5060"); s["office"].Chipset = "Intel(R) Q370 Chipset LPC/eSPI Controller - A306";
            s["workstation"] = MadeUp("Intel(R) Xeon(R) CPU E5-2670 0 @ 2.60GHz", 8, 16, "HUANANZHI", "X79", 4, 8, 24, "AMD Radeon RX 580 2048SP", 8, "SSD,SATA,4,480");
            s["nothing known"] = new PcFacts();
            return s;
        }

        // Goes through the advice for one PC and says the first thing that can't be right (null: nothing). These hold for every PC there is.
        static string Wrong(PcFacts f, PartList p, string use)
        {
            var a = new Adviser(f, p, use); var l = a.All(); double present = f.Ram.Sum(r => (double)r.Bytes) / OneGb;
            if (l.Select(u => u.Key).Distinct().Count() != l.Count) return "a part twice";
            if (l.Zip(l.Skip(1), (x, y) => x.Worth <= y.Worth).Any(ok => !ok)) return "not best first";
            if (l.Count(u => u.Worth == Worth.Best) > 1 || l.Any(u => u.Worth == Worth.Good) && !l.Any(u => u.Worth == Worth.Best)) return "the best one";
            foreach (var u in l)
            {
                foreach (var t in new[] { u.Short, u.Why }.Concat(u.Steps).Concat(u.Common).Concat(u.Offers.SelectMany(o => new[] { o.Title, o.Fit, o.Gain }.Concat(o.Check))))
                    if (string.IsNullOrWhiteSpace(t) || Regex.IsMatch(t, @"\{\d|\(\)|  |\.\.$|NaN|Infinity|∞| ,")) return u.Key + ": the text “" + t + "”";
                if (u.Offers.Count(o => o.Pick) > 1) return u.Key + ": two to look at first";
                if (u.Offers.Any(o => string.IsNullOrWhiteSpace(o.Query) && (o.Names == null || o.Names.Length == 0))) return u.Key + ": nothing to search for";
                if (u.Worth == Worth.No && u.Offers.Count > 0) return u.Key + ": offers something for a part that can't be changed";
                if (a.Fixed && (u.Key == "graphics" || u.Key == "processor" || u.Key == "board") && u.Offers.Count > 0 || a.Fixed && u.Key == "power") return u.Key + ": offered for a laptop";
                foreach (var o in u.Offers)
                {
                    if (u.Key == "processor")
                    {
                        var c = p.Cpus.Where(x => o.Title.Contains(x.Name) || x.Name.EndsWith("F") && o.Title.Contains(x.Name.TrimEnd('F') + " ")).OrderByDescending(x => x.Name.Length).FirstOrDefault(); if (c == null) return u.Key + ": offers something that isn't in the list: " + o.Title;
                        if (c.Socket != a.Cpu.Socket || a.Board != null && (c.W > a.Board.W || !a.Board.Fits.Contains(c.Gen) && !a.Board.Fits.Contains(c.Gen + "*"))) return o.Title + " doesn't fit " + (a.Board == null ? a.Cpu.Socket : a.Board.Name);
                        if (a.Board != null && !a.Board.Fits.Contains(c.Gen) && o.FitSev == Sev.Good) return o.Title + ": the BIOS update isn't mentioned";
                    }
                    if (u.Key == "graphics")
                    {
                        var c = p.Cards.Where(x => o.Title.Contains(x.Name)).OrderByDescending(x => x.Name.Length).FirstOrDefault(); if (c == null) return u.Key + ": offers something that isn't in the list: " + o.Title;
                        if (c.Use == null || c.I < a.CardI * 1.1) return o.Title + " isn't faster than " + a.CardName;
                        if (a.Small && !c.Slot) return o.Title + " in a small case";
                        if (a.Own > 0 && !a.Runs(c) && o.FitSev == Sev.Good) return o.Title + ": too much for " + a.Own + " watts, and that isn't said";
                        if (a.Own == 0 && !c.Slot && o.FitSev == Sev.Good && (a.Card == null || a.Card.Psu < c.Psu && a.Card.W + 10 < c.W)) return o.Title + ": the power supply isn't mentioned";
                    }
                    if (u.Key == "board")
                    {
                        var b = p.Bundles.First(x => o.Names.Contains(x.Board) && o.Names.Contains(x.Cpu)); var c = p.Cpus.First(x => x.Name == b.Cpu);
                        if (p.BoardIn(b.Board).Fits.Contains(c.Gen + "*") && !o.Check.Concat(u.Common).Any(t => t.Contains("BIOS"))) return o.Title + ": the BIOS isn't mentioned";
                        if (c.Socket == a.Cpu.Socket) return o.Title + ": the same socket";
                    }
                    if (u.Key == "memory")
                    {
                        var n = Regex.Match(o.Title, @"\((\d+) GB (in all|en total)\)"); double all = n.Success ? int.Parse(n.Groups[1].Value) : int.Parse(Regex.Match(o.Title, @"1 × (\d+) GB").Groups[1].Value);
                        if (all <= present || a.Board != null && all > a.Board.Stick * Math.Max(f.Slots, f.Ram.Count)) return "memory: " + o.Title + ", now " + present;
                        if (a.Ddr != null && o.Names != null && o.Names.Any(x => !x.Contains(a.Ddr))) return "memory of another kind: " + string.Join(", ", o.Names);
                    }
                    if (u.Key == "drives" && a.Pcie == 0 && p.Ssds.Any(x => x.Kind == "nvme" && o.Title.Contains(x.Name))) return o.Title + ": no slot for it";
                }
            }
            string text = Adviser.Text(l, p, a.Use); return Adviser.Summary(l).Length < 20 || text.Length < 200 || text.Contains("{") ? "the text to copy" : null;
        }

        static void UpgradeChecks()
        {
            var p = PartList.BuiltIn(); string raw; using (var r = new StreamReader(typeof(PartList).Assembly.GetManifestResourceStream("parts"), Encoding.UTF8)) raw = r.ReadToEnd();
            Func<string, string, bool> better = (x, y) => p.ChipOf(x, 8, 16).Game > p.ChipOf(y, 8, 16).Game;

            // 113. The list of parts in the program: everything in the file is read, and it all goes together.
            var j = (Dictionary<string, object>)new JavaScriptSerializer { MaxJsonLength = 1 << 20 }.DeserializeObject(raw); Func<string, int> rows = k => ((IEnumerable)j[k]).Cast<object>().Count();
            var read = new Dictionary<string, int> { { "boards", p.Boards.Count }, { "cpus", p.Cpus.Count }, { "gpus", p.Cards.Count }, { "memory", p.Memory.Count }, { "ssds", p.Ssds.Count }, { "hdds", p.Hdds.Count }, { "psus", p.Psus.Count }, { "wifi", p.Wifi.Count }, { "bundles", p.Bundles.Count } };
            var lost = read.Where(x => x.Value != rows(x.Key) || x.Value == 0).Select(x => x.Key + " " + x.Value + "/" + rows(x.Key)).ToList(); if (p.Cards.Count == rows("gpus") + rows("older")) lost.RemoveAll(x => x.StartsWith("gpus "));
            Check("parts list: every line in the file is used (" + string.Join(", ", read.Select(x => x.Value + " " + x.Key)) + (lost.Count > 0 ? "; LOST " + string.Join(", ", lost) : "") + ")", lost.Count == 0 && p.Date.Year >= 2026 && p.Cooler != null && p.CoolerMm > 0);
            var odd = new List<string>();
            odd.AddRange(p.Cpus.Where(c => !p.Boards.Any(b => b.Socket == c.Socket && b.W >= c.W && (b.Fits.Contains(c.Gen) || b.Fits.Contains(c.Gen + "*")))).Select(c => c.Name + ": no board"));
            foreach (var b in p.Bundles) { var k = p.BoardIn(b.Board); var c = p.Cpus.First(x => x.Name == b.Cpu); if (k == null || k.Socket != c.Socket || k.W < c.W || !k.Ddr.Contains(b.Ddr) || !k.Fits.Contains(c.Gen) && !k.Fits.Contains(c.Gen + "*")) odd.Add(b.Board + " + " + b.Cpu); }
            odd.AddRange(p.Boards.SelectMany(b => b.Ddr).Distinct().Where(d => !p.Memory.Any(m => m.Ddr == d && m.Form == "desktop")).Select(d => d + ": no memory"));
            odd.AddRange(p.Cards.Where(c => c.Use != null && (c.Gb == 0 || c.Psu < c.W * 1.6 && !c.Slot)).Select(c => c.Name + ": power or memory"));
            odd.AddRange(p.Boards.GroupBy(b => b.Name).Where(g => g.Count() > 1).Select(g => g.Key + " twice")); odd.AddRange(p.Cards.GroupBy(b => b.Name + b.Gb).Where(g => g.Count() > 1).Select(g => g.Key + " twice")); odd.AddRange(p.Cpus.GroupBy(b => b.Name).Where(g => g.Count() > 1).Select(g => g.Key + " twice"));
            odd.AddRange(p.Cpus.Where(c => { var x = p.ChipOf((c.Name.StartsWith("Ryzen") ? "AMD " : "Intel(R) ") + c.Name, c.Cores, c.T); return !x.Name.EndsWith(c.Name) || x.Socket != c.Socket || x.Gen != c.Gen || x.Core != c.Core; }).Select(c => c.Name + ": not recognized in a PC"));
            odd.AddRange(p.Cards.Where(c => { var x = p.CardIn(c.Name.StartsWith("RX") ? "AMD Radeon " + c.Name : c.Name.StartsWith("Arc") ? "Intel(R) " + c.Name + " Graphics" : "NVIDIA GeForce " + c.Name, c.Gb * OneGb); return x == null || x.Name != c.Name; }).Select(c => c.Name + ": not recognized in a PC"));
            Check("parts list: every part has something it fits in" + (odd.Count > 0 ? " NOT: " + string.Join("; ", odd.Take(12)) : ""), odd.Count == 0);

            // 114. A file that isn't a whole, sound list is refused, and an odd line in it is left out.
            Func<string, string, PartList> with = (x, y) => { if (!raw.Contains(x)) throw new Exception("not in the parts list: " + x); return PartList.Parse(raw.Replace(x, y)); };
            string date = "\"date\": \"" + p.Date.ToString("yyyy-MM-dd") + "\"", format = "\"format\": 1";
            Check("parts list: rubbish is refused", PartList.Parse(null) == null && PartList.Parse("") == null && PartList.Parse("<html>404</html>") == null && PartList.Parse("[1,2]") == null && PartList.Parse("{}") == null && PartList.Parse(raw.Substring(0, raw.Length / 2)) == null
                  && PartList.Parse(new string(' ', 600000) + raw) == null && with(format, "\"format\": 2") == null && with(date, "\"date\": \"soon\"") == null && with("\"gpus\"", "\"cards\"") == null && with(date, date) != null);
            string some = p.Cards.First(c => c.Use != null).Name; Func<string, bool> gone = n => { var q = with("\"n\": \"" + some + "\"", "\"n\": \"" + n + "\""); return q != null && q.Cards.Count < p.Cards.Count; };
            Check("parts list: a name with a web address, a new line or no end is left out", gone("RTX https://zqxw.example") && gone("RTX www.zqxw.example") && gone("RTX\\u000a5090") && gone(new string('x', 61)) && !gone("RTX Zqxw"));

            // 115. The newest of three: the one in the program, the one kept from last time and the one online.
            var fetch = PartList.Fetch; bool asked; Func<int, string> dated = days => raw.Replace(date, "\"date\": \"" + p.Date.AddDays(days).ToString("yyyy-MM-dd") + "\"");
            try
            {
                if (File.Exists(PartList.Saved)) File.Delete(PartList.Saved);
                int calls = 0; PartList.Fetch = () => { calls++; return dated(30); };
                var q = PartList.Newest(false, out asked); bool quiet = calls == 0 && !asked && q.Date == p.Date && !File.Exists(PartList.Saved);
                q = PartList.Newest(true, out asked); bool newer = calls == 1 && asked && q.Date == p.Date.AddDays(30) && File.Exists(PartList.Saved);
                PartList.Fetch = () => { throw new System.Net.WebException("no internet"); }; q = PartList.Newest(true, out asked); bool kept = !asked && q.Date == p.Date.AddDays(30);
                PartList.Fetch = () => "<html>Sign in to this Wi-Fi</html>"; q = PartList.Newest(true, out asked); kept &= !asked && q.Date == p.Date.AddDays(30) && PartList.Parse(File.ReadAllText(PartList.Saved)) != null;
                Check("newest parts: only asked when it may, the newer list is used and kept, and without internet the kept one is used", quiet && newer && kept);
                PartList.Fetch = () => dated(9000); PartList.Newest(true, out asked); PartList.Fetch = () => dated(31); q = PartList.Newest(true, out asked); bool right = asked && q.Date == p.Date.AddDays(31);
                PartList.Fetch = () => dated(-400); q = PartList.Newest(true, out asked); bool notOlder = asked && q.Date == p.Date.AddDays(31);
                File.WriteAllText(PartList.Saved, "rubbish"); PartList.Fetch = () => null; q = PartList.Newest(true, out asked); bool damaged = !asked && q.Date == p.Date;
                File.WriteAllText(PartList.Saved, dated(-400)); q = PartList.Newest(false, out asked); damaged &= q.Date == p.Date;
                Check("newest parts: a wrong date can be put right, an older or damaged list never wins", right && notOlder && damaged);
                Check("newest parts: the address asks for a file and says nothing about the PC", PartList.Url == "https://raw.githubusercontent.com/" + Updater.Repo + "/main/assets/parts.json");
            }
            finally { PartList.Fetch = fetch; try { File.Delete(PartList.Saved); } catch { } }

            // 116. Knowing the parts by the names Windows gives them.
            var bad = new List<string>();
            foreach (var t in new[] { "Intel(R) Core(TM) i5-2500 CPU @ 3.30GHz|LGA1155|i2|n", "Intel(R) Core(TM) i7-4790K CPU @ 4.00GHz|LGA1150|i4|n", "Intel(R) Core(TM) i7-6700K CPU @ 4.00GHz|LGA1151|i6|n", "Intel(R) Core(TM) i5-8500 CPU @ 3.00GHz|LGA1151-2|i8|y", "11th Gen Intel(R) Core(TM) i5-11400F @ 2.60GHz|LGA1200|i11|y",
                "13th Gen Intel(R) Core(TM) i7-13700K|LGA1700|i13|y", "Intel(R) Core(TM) Ultra 7 265K|LGA1851|u2|y", "AMD Ryzen 5 1600 Six-Core Processor|AM4|zen1|n", "AMD Ryzen 7 5800X3D 8-Core Processor|AM4|zen3|y", "AMD Ryzen 5 7600 6-Core Processor|AM5|zen4|y", "AMD Ryzen 7 9800X3D 8-Core Processor|AM5|zen5|y" })
            { var x = t.Split('|'); var c = p.ChipOf(x[0], 8, 16); if (c.Socket != x[1] || c.Gen != x[2] || c.Mobile || (c.Win11 == true) != (x[3] == "y") || c.Core <= 0) bad.Add(x[0] + " = " + c.Socket + " " + c.Gen + " " + c.Mobile + " " + c.Win11 + " " + c.Core); }
            foreach (var n in new[] { "Intel(R) Core(TM) i5-8250U CPU @ 1.60GHz", "12th Gen Intel(R) Core(TM) i7-1260P", "13th Gen Intel(R) Core(TM) i7-13700H", "Intel(R) Core(TM) Ultra 7 155H", "Intel(R) Core(TM) 5 120U", "AMD Ryzen 7 5800H with Radeon Graphics", "AMD Ryzen 9 7945HX3D 16-Core Processor", "AMD Ryzen AI 9 HX 370 w/ Radeon 890M", "Intel(R) N100", "Intel(R) Celeron(R) N4020 CPU @ 1.10GHz" }) if (!p.ChipOf(n, 8, 16).Mobile && n != "Intel(R) N100") bad.Add(n + " isn't seen as a laptop's");
            foreach (var n in new[] { "Intel(R) Core(TM) i7-5820K CPU @ 3.30GHz", "Intel(R) Core(TM) i9-10900X CPU @ 3.70GHz", "Intel(R) Xeon(R) CPU E5-2670 0 @ 2.60GHz", "AMD FX(tm)-8350 Eight-Core Processor", "Zqxw 9000", "" }) { var c = p.ChipOf(n, 8, 16); if (p.Cpus.Any(x => x.Socket == c.Socket)) bad.Add(n + " = " + c.Socket); }
            foreach (var t in new[] { "MAG B550 TOMAHAWK (MS-7C91)|B550", "ROG STRIX B650E-F GAMING WIFI|B650E", "PRIME X670E-PRO WIFI|X670E", "P8Z77-V LX|Z77", "B660M DS3H DDR4|B660", "Z97-A|Z97", "A320M-S2H-CF|A320", "Intel(R) Q370 Chipset LPC/eSPI Controller - A306|Q370", "Intel(R) LPC Controller (Z490) - 0685|Z490", "0Y7WYT|", "83F8|", "B6500 Zqxw|", "|" }) { var x = t.Split('|'); var b = p.BoardIn(x[0]); if ((b == null ? "" : b.Name) != x[1]) bad.Add(x[0] + " = " + (b == null ? "none" : b.Name)); }
            foreach (var t in new[] { "NVIDIA GeForce RTX 4070 SUPER|12|RTX 4070 SUPER", "NVIDIA GeForce RTX 4070|12|RTX 4070", "NVIDIA GeForce RTX 4070 Ti SUPER|16|RTX 4070 Ti SUPER", "NVIDIA GeForce GTX 1060 3GB|3|GTX 1060", "AMD Radeon RX 6700 XT|12|RX 6700 XT", "Intel(R) UHD Graphics 630|1|", "NVIDIA GeForce RTX 40700|1|", "Microsoft Basic Display Adapter|0|" })
            { var x = t.Split('|'); var c = p.CardIn(x[0], int.Parse(x[1]) * OneGb); if (c == null ? x[2] != "" : x[2] == "" || !c.Name.StartsWith(x[2]) || x[2] == "RTX 4070" && c.Name != x[2]) bad.Add(x[0] + " = " + (c == null ? "none" : c.Name)); }
            Check("parts known by Windows' names for them" + (bad.Count > 0 ? " NOT: " + string.Join("; ", bad) : ""), bad.Count == 0);
            Check("the faster processor counts as faster", better("AMD Ryzen 7 9800X3D 8-Core Processor", "AMD Ryzen 5 7600 6-Core Processor") && better("AMD Ryzen 7 5800X3D 8-Core Processor", "AMD Ryzen 7 5800X 8-Core Processor") && better("13th Gen Intel(R) Core(TM) i7-13700K", "Intel(R) Core(TM) i7-4790K CPU @ 4.00GHz"));

            // 117. The advice for eleven kinds of PCs, and three uses each.
            var pcs = MadeUpPcs(); var wrong = pcs.SelectMany(k => new[] { "everyday", "games", "work", null }.Select(u => new { k.Key, u, w = Wrong(k.Value, p, u) })).Where(x => x.w != null).Select(x => x.Key + " (" + x.u + "): " + x.w).ToList();
            Check("upgrades: nothing that can't be, for " + pcs.Count + " kinds of PCs" + (wrong.Count > 0 ? " NOT: " + string.Join("; ", wrong.Take(8)) : ""), wrong.Count == 0);
            Func<string, string, List<Upgrade>> ask = (k, u) => new Adviser(pcs[k], p, u).All(); Func<List<Upgrade>, string> top = l => { var b = l.FirstOrDefault(u => u.Worth == Worth.Best); return b == null ? "-" : b.Key; };
            Func<List<Upgrade>, string, Upgrade> of = (l, k) => l.First(u => u.Key == k); Func<Upgrade, string> pick = u => { var o = u.Offers.FirstOrDefault(x => x.Pick); return o == null ? "" : o.Title; };
            string got = string.Join(", ", new[] { "2011/everyday", "2011/games", "2019/games", "2022/games", "2025/games", "2025/everyday", "old laptop/everyday", "office/everyday", "office/games" }.Select(x => x + " " + top(ask(x.Split('/')[0], x.Split('/')[1]))));
            Check("upgrades: the best one: " + got, got == "2011/everyday drives, 2011/games drives, 2019/games graphics, 2022/games graphics, 2025/games -, 2025/everyday -, old laptop/everyday drives, office/everyday memory, office/games graphics");
            var g22 = ask("2022", "games"); var g25 = ask("2025", "games");
            Check("upgrades: a good card for a good PC (" + pick(of(g22, "graphics")) + "), and a PC with the best is left alone", pick(of(g22, "graphics")).Length > 0 && of(g22, "processor").Offers.Count > 0 && g25.All(u => u.Worth >= Worth.Maybe) && of(g25, "processor").Worth == Worth.Fine);
            var thin = ask("thin laptop", "games"); Check("upgrades: a thin laptop: soldered memory, no card, a new battery, and it says that games need another PC", of(thin, "memory").Offers.Count == 0 && of(thin, "graphics").Worth == Worth.No && of(thin, "battery").Worth <= Worth.Good && of(thin, "battery").Offers.Count == 1 && thin.Any(u => u.NewPc) && !ask("thin laptop", "everyday").Any(u => u.NewPc));
            var old = ask("2011", "everyday"); Check("upgrades: a PC too old for Windows 11 hears about a new board, and only gets SATA drives", of(old, "board").Worth == Worth.Good && of(old, "board").Offers.Count > 0 && of(old, "drives").Offers.Count >= 2 && !of(old, "drives").Offers.Any(o => o.Title.Contains("NV3")));
            var small = of(ask("office", "games"), "graphics"); Check("upgrades: a small office PC only gets a low card without a power plug (" + pick(small) + ")", small.Offers.Count == 1 && small.Offers[0].Title.Contains("RTX 3050") && of(ask("office", "games"), "board").Offers.Count == 0);

            // 118. What's free comes first: memory, a screen and a cable below what they can do.
            var slow = MadeUpPcs()["2022"]; foreach (var r in slow.Ram) r.Speed = 2133; slow.Screens[0].Hz = 60; slow.Nets[0].Bps = 100000000;
            var fr = new Adviser(slow, p, "games").All(); var keys = string.Join(" ", fr.Where(u => u.Worth == Worth.Free).Select(u => u.Key.Substring(5)));
            slow.Mobile = true; var frl = new Adviser(slow, p, "games").All();
            Check("upgrades: what's free first (" + keys + "), and never for a PC that's set right", keys == "memory screen cable" && fr[0].Worth == Worth.Free && fr.Count(u => u.Worth == Worth.Best) == 1 && !g22.Any(u => u.Worth == Worth.Free) && !frl.Any(u => u.Key == "free:memory"));

            // 119. A thousand PCs put together by chance, some of which can't exist: the advice never breaks and never offers what doesn't fit.
            var rnd = new Random(28); Func<string[], string> any = x => x[rnd.Next(x.Length)]; wrong.Clear(); int t0 = Environment.TickCount;
            var chips = p.Cpus.Select(c => (c.Name.StartsWith("Ryzen") ? "AMD " : "Intel(R) ") + c.Name).Concat(pcs.Values.Select(f => f.Cpu ?? "")).ToArray(); var boards = p.Boards.Select(b => b.Name + "M PRO").Concat(new[] { "", "0Y7WYT", "Zqxw" }).ToArray(); var cards = p.Cards.Select(c => c.Name).Concat(new[] { "Intel(R) UHD Graphics 630", "AMD Radeon(TM) Graphics", "Zqxw", "NVIDIA Quadro K600" }).ToArray();
            for (int i = 0; i < 1000 && wrong.Count < 5; i++)
            {
                int[] kinds = { 24, 26, 34, 35, 0 }; int slots = new[] { 0, 1, 2, 4, 8 }[rnd.Next(5)], ram = rnd.Next(0, 5);
                string line = any(new[] { "Zqxw,SATA,3,1000", "Zqxw,NVMe,4,500", "Zqxw,SATA,4,120", "Zqxw,MMC,4,64", "Zqxw,USB,0,2000", "Zqxw,RAID,4,1000|Zqxw,SATA,3,4000" });
                var f = MadeUp(any(chips), rnd.Next(0, 33), rnd.Next(0, 65), any(new[] { "Dell Inc.", "ASUSTeK COMPUTER INC.", "", null }), any(boards), ram, new[] { 1, 2, 4, 8, 16, 24, 32, 48, 64 }[rnd.Next(9)], kinds[rnd.Next(5)], any(cards), rnd.Next(0, 33), line,
                    new[] { 0, 3, 4, 7, 10, 13, 15, 35 }[rnd.Next(8)], rnd.Next(3) == 0 ? "OptiPlex Zqxw" : null, new[] { 0, 1366, 1920, 2560, 3840 }[rnd.Next(5)], new[] { 0, 768, 1080, 1440, 2160 }[rnd.Next(5)], new[] { 0, 60, 144, 240 }[rnd.Next(4)], slots, rnd.Next(2) == 0 ? 8 : 12, rnd.Next(0, 101));
                f.MaxRam = rnd.Next(3) == 0 ? 32 * OneGb : 0; f.Uefi = rnd.Next(4) > 0; f.RamUsedPct = rnd.Next(0, 101); f.Windows = any(new[] { "Microsoft Windows 10 Pro", "Microsoft Windows 11 Pro", null }); if (rnd.Next(8) == 0) f.Drives.Clear(); if (rnd.Next(8) == 0) f.Nets.Clear(); if (rnd.Next(8) == 0) f.Gpus.Clear();
                string use = any(new[] { "everyday", "games", "work", null }), w; try { w = Wrong(f, p, use); } catch (Exception ex) { w = ex.GetType().Name + " " + string.Join(" ", ex.StackTrace.Split('\n').Take(3).Select(x => x.Trim())); }
                if (w != null) wrong.Add("#" + i + " " + f.Cpu + " / " + f.Board + " / " + use + ": " + w);
            }
            Check("upgrades: 1,000 PCs by chance" + (wrong.Count > 0 ? " NOT: " + string.Join("; ", wrong) : " in " + (Environment.TickCount - t0) + " ms"), wrong.Count == 0);

            UpgradePageChecks(raw, date);
            if (!L.Es) { FoundChecks(); NewestChecks(); ThirdChecks(); }   // these judge the advice by its English words; the rest runs in both languages
            FourthChecks(); FifthChecks(); SixthChecks(); SeventhChecks();   // SelfTest9.cs to SelfTest20.cs
        }

        // 120. The page: the list, the explanation beside it, the use you choose, the searches and the text to copy.
        static void UpgradePageChecks(string raw, string date)
        {
            var fetch = PartList.Fetch; var browser = UpgradeTab.Browser; string was = Settings.Get("upgradeUse"); var opened = new List<string>(); int calls = 0;
            try
            {
                Settings.Set("upgradeUse", null); UpgradeTab.Browser = opened.Add; PartList.Fetch = () => { calls++; return null; };
                using (var w = new Form { ClientSize = new System.Drawing.Size(1100, 700) })
                {
                    var page = new ThisPcPage(MadeUpPcs()["2019"]); w.Controls.Add(page); Off(w); page.Activate(); Until(() => !page.Busy, 15000); bool lazy = !page.Guide.Loaded && calls == 0;
                    page.ShowTab(1); Until(() => page.Guide.List.Count > 0 && !page.Busy, 15000); var g = page.Guide; int first = calls;
                    Check("upgrade page: opens with the list (" + g.List.Count + " parts), looked for a newer one once, and only when it's opened", lazy && g.Grid.Rows.Count == g.List.Count && g.List.Count >= 8 && first == (Settings.CheckUpdates ? 1 : 0));
                    bool follows = true; string missing = ""; foreach (var u in g.List) { g.Pick(u.Key); Application.DoEvents(); string s = g.Pane.Shown; foreach (var t in new[] { L.T(u.Part), u.Why }.Concat(u.Offers.Select(o => o.Title)).Concat(u.Common)) if (!s.Contains(t)) { follows = false; missing = u.Key + ": " + t; } }
                    Check("upgrade page: each part shows its own explanation and what fits" + (follows ? "" : " MISSING " + missing), follows);
                    g.Pick("memory"); g.UseFor("work"); Application.DoEvents(); string work = g.Pane.Shown; g.UseFor("everyday"); Application.DoEvents(); string day = g.Pane.Shown; bool kept = Settings.Get("upgradeUse") == "everyday" && work != day && ((Upgrade)g.Grid.SelectedRows[0].Tag).Key == "memory";
                    g.UseFor("games"); g.Pick("graphics"); Application.DoEvents(); var offers = g.List.First(u => u.Key == "graphics").Offers; var buttons = Inner(g.Pane).OfType<Button>().Where(b => !(b.Tag is string)).ToList(); foreach (var b in buttons) b.PerformClick();
                    Check("upgrade page: another use gives other advice, stays on the same part and is remembered", kept);
                    Check("upgrade page: a button for each card opens a search with only its name (" + opened.Count + ")", buttons.Count == offers.Count && opened.Count == offers.Count && opened.All(x => x.StartsWith("https://") && !x.Contains("B450") && !x.Contains("MS-7C02")) && offers.All(o => opened.Any(x => x.Contains(Uri.EscapeDataString(o.Query)) || x.Contains(Uri.EscapeDataString(o.Query).Replace("%20", "+")))));
                    PartList.Fetch = () => { calls++; return raw.Replace(date, "\"date\": \"2031-05-06\""); }; int before = calls; var again = Inner(page).OfType<Button>().First(b => b.Visible && b.Text == L.T("Check again")); again.PerformClick(); Until(() => calls > before && !page.Busy, 15000); bool one = calls == before + 1 && page.StatusNow.Contains("2031"); again.PerformClick(); Until(() => calls > before + 1 && !page.Busy, 15000);
                    Check("upgrade page: every press of Check again asks for the newest list, uses it and says so (" + page.StatusNow + ")", one && calls == before + 2 && ((Upgrade)g.Grid.SelectedRows[0].Tag).Key == "graphics");
                    string text = g.AsText(); Check("upgrade page: the text to copy has every part and offer", g.List.All(u => text.Contains(L.T(u.Part)) && u.Offers.All(o => text.Contains(o.Title))));
                    w.Close();
                }
            }
            finally { PartList.Fetch = fetch; UpgradeTab.Browser = browser; Settings.Set("upgradeUse", was); try { File.Delete(PartList.Saved); } catch { } }
        }
    }
}
