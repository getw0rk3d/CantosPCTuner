using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PCTuner
{
    // How much an upgrade is worth here, best first.
    enum Worth { Free, Best, Good, Maybe, Fine, Look, No }

    // One thing that could be bought: a product, or a size with the products that come in it.
    class Offer
    {
        public string Title, Fit, Gain, Query; public Sev FitSev; public string[] Names;
        public string Why;      // of a part somebody found: why it fits or doesn't
        public string[] Buy;    // for the shopping list: English names that the reader of ads (Found.cs) understands again
        public List<string> Check = new List<string>();
        public bool New, Pick, Value;   // Value: the most speed for the money
        public List<Gain> Speeds;   // how much faster the PC gets with it
        public string Price; public int[] Sizes;   // Sizes: a drive that's offered in more than one size, in GB
    }

    // One part of the PC: what's in it now, whether changing it is worth it and why, and what would fit.
    // Part is English (the list translates it); everything else is in the app's language already.
    class Upgrade
    {
        public string Key, Part, Have = "", Short = "", Why = "", Note, Do, DoText, Fill; public Worth Worth = Worth.Fine; public int Score; public bool NewPc, Virtual;   // Fill: the box of "My parts" for it
        public List<Offer> Offers = new List<Offer>(); public List<string> Steps = new List<string>(), Common = new List<string>();   // Common: what to check for every offer
    }

    // This PC → What can I upgrade?: goes through the PC part by part. It only thinks: nothing is read, changed or sent here.
    // The numbers for speed are rough ones of our own (see Parts.cs), enough to say "about twice as fast".
    partial class Adviser
    {
        const double GiB = 1073741824.0;
        readonly PcFacts f; readonly PartList p; readonly string use;
        internal readonly Chip Cpu; internal readonly BoardKind Board; internal readonly Card Card;
        internal readonly bool Laptop, Fixed, Small; internal readonly string Brand;
        internal readonly double CardI; internal readonly string CardName; readonly bool ownCard, unknownCard;
        internal readonly string Ddr; readonly bool stickKnown;
        internal readonly int Pcie;
        Offer cardPick; internal bool NoDriver; int mobileCard = -1;   // the memory of a graphics card made for laptops, -1 for another one

        public static readonly string[] Uses = { "everyday", "games", "work" };
        public static string UseName(string u) { return u == "games" ? "Games" : u == "work" ? "Video, photos and heavy work" : "Everyday use"; }

        public Adviser(PcFacts facts, PartList parts, string use)
        {
            f = facts; p = parts;
            Cpu = p.ChipOf(f.Cpu, f.Cores, f.Threads);
            Board = p.BoardIn(f.Board) ?? p.BoardIn(f.Chipset);
            if (Board != null && Cpu.Socket != null && Board.Socket != Cpu.Socket) Board = null;   // a number that only looks like a chipset
            var laptops = new[] { 8, 9, 10, 11, 14, 30, 31, 32 };
            bool case_ = f.Chassis >= 3 && f.Chassis <= 36;
            Laptop = laptops.Contains(f.Chassis) || f.Mobile || !case_ && f.HasBattery;
            Fixed = Laptop || f.Chassis == 13 || f.Chassis == 35 || f.Chassis == 36 || Cpu.Mobile;
            Small = f.Chassis == 4 || f.Chassis == 15 || f.Chassis == 16;
            Brand = ThisPc.Brand(f);
            foreach (var g in f.Gpus)
            {
                var c = p.CardIn(g.Name, g.Vram); double i; bool own = true;
                string n = ThisPc.Clean(g.Name);
                if (c != null) i = c.I * (n.IndexOf("Laptop", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Max-Q", StringComparison.OrdinalIgnoreCase) >= 0 ? 0.75 : 1);
                else { i = BuiltInSpeed(n); own = i == 0 && Regex.IsMatch(n, @"NVIDIA|GeForce|Quadro|Radeon|FirePro", RegexOptions.IgnoreCase); if (i == 0 && !own) continue; }
                if (CardName != null && i <= CardI) continue;
                CardI = i; mobileCard = c != null && i < c.I ? (int)Math.Round(g.Vram / GiB) : -1; CardName = c != null ? c.Name : n; Card = c; ownCard = own; unknownCard = own && c == null;
            }
            NoDriver = CardName == null && f.Gpus.Any(g => Regex.IsMatch(g.Name ?? "", @"Basic Display|Standard VGA|^(?!.*(?:Hyper-V|Remote|Virtual|Matrox)).*\bMicrosoft\b", RegexOptions.IgnoreCase));   // Windows' own simple driver, by its name in any language
            Ddr = f.Ram.Select(r => ThisPc.Ddr(r.Type)).FirstOrDefault(t => t != null);
            stickKnown = Ddr != null && !Ddr.StartsWith("LP");
            Pcie = Lanes();
            this.use = Uses.Contains(use) ? use : ownCard && CardI >= 27 ? "games" : "everyday";
        }

        public string Use { get { return use; } }

        // "Ryzen 5 2600, B450, GTX 1660 SUPER, 16 GB DDR4": for the top of a printed list.
        internal string Named
        {
            get
            {
                long ram = f.Ram.Sum(r => r.Bytes);
                return string.Join(", ", new[] { Brand != null ? Nice(Brand) : null, Short(f.Cpu ?? ""), Board != null ? Board.Name : null, CardName, ram > 0 ? ThisPc.Gb(ram) + (Ddr != null ? " " + Ddr : "") : null, Own > 0 ? (Supply != null && Supply.Model != null ? Supply.Name : Own + " W") : null }.Where(x => !string.IsNullOrEmpty(x)));
            }
        }

        // What the user filled in: the watts of the power supply (0: not known), and whether there's a free M.2 slot (null: not known).
        internal int Own { get { return Fixed || f.Mine == null ? 0 : f.Mine.Watts; } }
        internal Psu Supply { get { return Fixed || f.Mine == null ? null : f.Mine.Supply; } }   // the same by brand and model, when that's known
        bool? Slot2 { get { return Fixed || f.Mine == null ? null : f.Mine.M2; } }
        int CardRoom { get { return f.Mine == null ? 0 : f.Mine.CardRoom; } }
        internal int Roomy { get { return CoolerRoom; } }
        int CoolerRoom { get { return f.Mine == null ? 0 : f.Mine.CoolerRoom; } }

        // Whether the cooler the list names goes into this case.
        string CoolerFits { get { int room = CoolerRoom; return room == 0 || p.CoolerMm == 0 ? null : room >= p.CoolerMm ? L.F("That cooler fits in your case, which has room for {0} mm.", room) : L.F("Your case only has room for {0} mm, so take a lower cooler than that one.", room); } }

        // Graphics built into the processor, on the same scale as the cards. 0: not one of those.
        double BuiltInSpeed(string n)
        {
            if (Regex.IsMatch(n, @"Intel.*Arc", RegexOptions.IgnoreCase)) return 30;
            if (Regex.IsMatch(n, @"Iris.*Xe", RegexOptions.IgnoreCase)) return 15;
            if (Regex.IsMatch(n, @"Iris", RegexOptions.IgnoreCase)) return 8;
            if (Regex.IsMatch(n, @"UHD|Intel.*Graphics", RegexOptions.IgnoreCase)) return n.IndexOf("UHD", StringComparison.OrdinalIgnoreCase) >= 0 ? 5 : 3;
            var m = Regex.Match(n, @"Radeon.* ([6-8]\d0M)", RegexOptions.IgnoreCase); if (m.Success) return m.Groups[1].Value[0] == '8' ? 36 : m.Groups[1].Value[1] >= '8' ? 28 : 20;
            if (Regex.IsMatch(n, @"Vega( \d+)?( Mobile)?( Graphics| Gfx)|Radeon Graphics|Radeon Vega \d+ Graphics", RegexOptions.IgnoreCase)) return Cpu.Socket == "AM5" && !Cpu.Apu ? 4 : 12;
            return 0;
        }

        // The fastest M.2 slot this board and processor have together (0: none for an NVMe SSD).
        int Lanes()
        {
            if (Board == null) return Fixed ? (Cpu.Core >= 115 * (Cpu.Mobile ? 0.8 : 1) && !Regex.IsMatch(Cpu.Name, @"Ryzen \d 5\d{3}") ? 4 : Cpu.Core > 60 ? 3 : 0) : Cpu.Socket == "AM4" ? 3 : 0;
            if (Board.M2 > 3 && Board.Socket == "LGA1200" && Cpu.Gen == "i10") return 3;
            if (Board.M2 > 3 && Board.Socket == "AM4" && (Cpu.Apu || Cpu.Gen == "zen1+" || Cpu.Name.IndexOf("5 5500", StringComparison.Ordinal) >= 0)) return 3;
            return Board.M2;
        }

        // Whether the board has Resizable BAR, without which Intel's cards are much slower.
        bool Rebar { get { return Board != null && (Board.Socket == "AM5" || Board.Socket == "LGA1700" || Board.Socket == "LGA1851" || Board.Socket == "LGA1200" || Board.Socket == "AM4" && Regex.IsMatch(Board.Name, "^(A520|B550|X570)$") && (Cpu.Gen == "zen3" || Cpu.Gen == "zen2" && !Cpu.Apu)); } }

        double Measure(Chip c) { return use == "games" ? c.Game : use == "work" ? c.Work : c.Core; }
        double Least { get { return use == "work" ? 1.25 : 1.12; } }

        // How strong a graphics card this processor can keep busy.
        double Cap { get { return Feeds(Cpu); } }
        static double Feeds(Chip c) { return c.Core > 0 ? c.Game * 2.6 : 9999; }

        public List<Upgrade> All()
        {
            var l = new List<Upgrade>();
            l.AddRange(Free());
            l.Add(Memory());
            if (f.Drives.Count > 0) l.Add(Drives());
            l.Add(Graphics());
            var cpu = Processor(); l.Add(cpu);
            l.Add(Motherboard(cpu));
            if (!Fixed) l.Add(Power());
            l.Add(Wifi());
            if (f.Screens.Any(s => s.W > 0 && s.H > 0)) l.Add(Display());
            if (Laptop && f.Batteries.Any(b => b.Percent > 0)) l.Add(Battery());
            foreach (var u in l.Where(u => u.Offers.Count > 1))
            {
                u.Offers = u.Offers.OrderBy(o => o.Pick ? 0 : 1).ToList();
                u.Common = u.Offers[0].Check.Where(t => u.Offers.All(o => o.Check.Contains(t))).ToList();
                foreach (var o in u.Offers) o.Check = o.Check.Except(u.Common).ToList();
            }
            foreach (var u in l)
            {
                u.Fill = u.Key == "memory" || u.Key == "graphics" || u.Key == "processor" || u.Key == "board" || u.Key == "wifi" || u.Key == "power" ? u.Key : u.Key == "drives" && !Fixed && Pcie > 0 ? "m2" : null;
                bool blank = u.Key == "memory" && !stickKnown && !(Ddr ?? "").StartsWith("LP") || u.Key == "graphics" && (CardName == null || unknownCard) || u.Key == "processor" && Cpu.Core <= 0 || u.Key == "board" && Board == null && !Fixed && Brand == null;
                if (blank && u.Do == null) { u.Do = "mine:" + u.Key; u.DoText = "Fill it in yourself"; }
            }
            PutPrices(l); PutSpeeds(l);
            if (ThisPc.Virtual(f))
            {
                l.RemoveAll(u => u.Worth == Worth.Free);
                foreach (var u in l) { u.Virtual = true; u.Worth = Worth.No; u.NewPc = false; u.Do = u.DoText = u.Note = null; u.Offers.Clear(); u.Steps.Clear(); u.Common.Clear(); u.Short = L.T("Made up by the virtual PC"); u.Why = L.T("Windows runs inside another PC here (a virtual machine). How much memory, how many cores and how big a drive it gets is set in the program it runs in."); }
            }
            var best = l.Where(u => u.Worth == Worth.Good).OrderByDescending(u => u.Score).FirstOrDefault();
            if (best != null) best.Worth = Worth.Best;
            return l.Select((u, i) => new { u, i }).OrderBy(x => x.u.Worth).ThenByDescending(x => x.u.Worth == Worth.Good ? x.u.Score : 0).ThenBy(x => x.i).Select(x => x.u).ToList();
        }

        // The line above the list.
        public static string Summary(List<Upgrade> l)
        {
            if (l.Count > 0 && l.All(u => u.Virtual)) return L.T("This is a PC inside another PC (a virtual machine), so there's nothing to buy for it. Look at the PC it runs on.");
            var free = l.Where(u => u.Worth == Worth.Free).Select(u => L.T(u.Part)).ToList(); var best = l.FirstOrDefault(u => u.Worth == Worth.Best);
            string s = free.Count > 0 ? L.F("Free, so do this first: {0}.", string.Join(", ", free)) + " " : "";
            var maybe = l.Where(u => u.Worth == Worth.Maybe).Select(u => L.T(u.Part)).ToList();
            s += best != null ? L.F("Best upgrade for this PC: {0}.", L.T(best.Part)) : maybe.Count > 0 ? L.F("This PC doesn't need a new part for what you do. If you want something better: {0}.", string.Join(", ", maybe)) : L.T("This PC doesn't need a new part for what you do. The list shows what would fit anyway.");
            return s + (l.Any(u => u.NewPc) ? " " + L.T("For faster games you'd need another PC: the graphics chip in this one can't be changed.") : "");
        }

        // ---- What costs nothing ----

        IEnumerable<Upgrade> Free()
        {
            var sticks = f.Ram.Where(r => r.Bytes > 0).ToList();
            int now = sticks.Select(r => r.Speed).Where(s => s > 0).DefaultIfEmpty(0).Min();
            var rates = sticks.Select(r => Math.Max(r.Rated, Gaming.SoldAs(r.Part))).ToList();
            int rated = rates.Count > 0 && rates.All(v => v > 0) ? rates.Min() : 0;
            if (!Fixed && now > 0 && rated > 0 && now < rated * 0.95 && Math.Abs(now * 2 - rated) > rated * 0.03)
                yield return new Upgrade
                {
                    Key = "free:memory", Part = "Memory speed", Worth = Worth.Free, Have = L.F("{0} MT/s, made for {1}", now, rated), Short = L.T("You already paid for faster memory"),
                    Why = L.F("Your memory is made for {0} MT/s, but it runs at {1}. A setting in the BIOS turns the full speed on. It's a free speed-up in many games and in heavy work.", rated, now),
                    Steps = { L.T("Restart the PC and press Delete or F2 again and again to open the BIOS."), L.T("Look for XMP, EXPO or DOCP, choose Profile 1, then save and exit."), L.T("If the PC gets unstable afterwards, turn it off again the same way.") }
                };
            foreach (var s in f.Screens.Where(s => s.Hz > 1 && s.MaxHz >= s.Hz + 10).Take(1))
                yield return new Upgrade
                {
                    Key = "free:screen", Part = "Screen speed", Worth = Worth.Free, Have = L.F("{0} Hz, can do {1}", s.Hz, s.MaxHz), Short = L.T("Your screen can be smoother right now"),
                    Why = L.F("Your screen can show {0} pictures a second, but Windows sends it {1}. At the higher setting everything that moves looks smoother.", s.MaxHz, s.Hz),
                    Steps = { L.T("Open the display settings with the button below, and pick the highest refresh rate.") }, Do = "ms-settings:display-advanced", DoText = "Open display settings"
                };
            foreach (var n in f.Nets.Where(n => !n.Wifi && n.Bps == 100000000 && Regex.IsMatch(n.Name ?? "", @"gigabit|gbe|gbit|2\.5g|5g|10g|I21\d|I22\d", RegexOptions.IgnoreCase)).Take(1))
                yield return new Upgrade
                {
                    Key = "free:cable", Part = "Network cable", Worth = Worth.Free, Have = L.T("100 Mbit/s, can do 1000 or more"), Short = L.T("Probably an old or damaged cable"),
                    Why = L.T("Your network adapter can do ten times what it does now. Nearly always the cable is the reason: an old one, or one with a broken wire. The port on the router can be it too."),
                    Steps = { L.T("Try another cable that says Cat 5e or Cat 6, and another port on the router. A new cable costs very little.") }
                };
        }

        // ---- Memory ----

        int MaxStick
        {
            get
            {
                if (Board != null) return Ddr == "DDR3" ? 8 : Board.Stick;
                if (Ddr == "DDR3") return 8;
                if (Ddr == "DDR5") return 48;
                return Cpu.Gen == null && !Cpu.Mobile || Cpu.Core > 0 && Cpu.Core < (Cpu.Mobile ? 82 : 100) ? 16 : 32;
            }
        }

        Upgrade Memory()
        {
            var u = new Upgrade { Key = "memory", Part = "Memory" };
            long bytes = f.Ram.Sum(r => r.Bytes); if (bytes == 0) bytes = f.RamVisible;
            int gb = (int)Math.Round(bytes / GiB), n = f.Ram.Count, slots = Math.Max(f.Slots, n), free = slots - n;
            string sticks = string.Join(" + ", f.Ram.GroupBy(r => r.Bytes).OrderByDescending(g => g.Key).Select(g => g.Count() + " × " + ThisPc.Gb(g.Key)));
            u.Have = gb + " GB" + (Ddr != null ? " " + Ddr : "") + (n > 0 ? " (" + sticks + ")" : "") + (n > 0 && !Fixed ? ", " + L.F("{0} of {1} slots used", n, slots) : "");

            if (gb == 0) { u.Worth = Worth.Look; u.Have = L.T("Not recognized"); u.Short = u.Why = L.T("Windows doesn't say how much memory is in this PC."); return u; }
            if (gb < 7) { u.Worth = Worth.Good; u.Score = 95; u.Short = L.T("Too little: the PC keeps waiting"); u.Why = L.F("Windows and a browser alone fill {0} GB. Then Windows uses the drive as memory, which is much slower, and everything waits.", gb); }
            else if (gb < 15)
            {
                u.Worth = Worth.Good; u.Score = use == "everyday" ? 70 : 88; u.Short = L.T(use == "everyday" ? "More helps with many tabs and programs open" : "Too little for what you do");
                u.Why = L.F("{0} GB is enough for one or two things at a time. With many tabs, a new game or a photo program open it runs out, and then everything waits.", gb);
            }
            else if (use == "games" && gb < 24) { u.Worth = Worth.Maybe; u.Short = L.T("Enough for most games, 32 GB is comfortable"); u.Why = L.F("{0} GB is still enough for most games. Some new ones, or a game with a browser and voice chat beside it, run smoother with 32 GB.", gb); }
            else if (use == "work" && gb < 31) { u.Worth = Worth.Good; u.Score = 70; u.Short = L.T("Tight for video, big photos and 3D"); u.Why = L.F("Video, big photos, 3D and virtual machines fill {0} GB quickly, and then everything waits.", gb); }
            else if (use == "work" && gb < 47) { u.Worth = Worth.Maybe; u.Short = L.T("Enough for most work"); u.Why = L.F("{0} GB is plenty for most work. Only long videos in 4K, large 3D scenes and virtual machines use more.", gb); }
            else { u.Short = L.T("Enough for what you do"); u.Why = L.T("That's enough for what you do. More memory only helps a PC that runs out of it: it doesn't make this one faster."); }
            if (f.RamUsedPct >= 85 && (u.Worth == Worth.Fine || u.Worth == Worth.Maybe)) { bool up = u.Worth == Worth.Maybe; u.Worth = up ? Worth.Good : Worth.Maybe; if (up) u.Score = 60; u.Short = L.F("{0}% of it is in use right now", f.RamUsedPct); u.Why = L.F("{0} GB is usually enough for what you do, but right now {1}% of it is in use. See Start-up apps, Running now for what takes it. If it's like this often, more memory helps.", gb, f.RamUsedPct); }
            else if (f.RamUsedPct > 0) u.Why += " " + L.F("Right now {0}% of it is in use.", f.RamUsedPct);

            if (Ddr != null && Ddr.StartsWith("LP"))
            {
                if (u.Worth != Worth.Fine) u.Short = L.T("Soldered to the board, so it can't be changed");
                u.Worth = Worth.No; u.Why += " " + L.F("But this kind of memory ({0}) is soldered to the board, so it can't be changed. Closing programs that start with Windows is what helps here.", Ddr);
                return u;
            }
            if (!stickKnown || Ddr == "DDR" || Ddr == "DDR2") { if (n > 0 || gb > 0) u.Why += " " + L.T("Windows doesn't say which kind of memory is in this PC, so look it up by its model before you buy."); return u; }

            bool lap = f.Ram.Any(r => r.Form == 12) || !f.Ram.Any(r => r.Form == 8) && Fixed;
            var names = p.Memory.Where(m => m.Ddr == Ddr && m.Form == (lap ? "laptop" : "desktop")).Select(m => m.Name).ToArray();
            if (names.Length == 0) return u;
            int most = slots * MaxStick; if (Board == null && f.MaxRam >= 4 * GiB && f.MaxRam <= 2048 * GiB) most = Math.Min(most, (int)Math.Round(f.MaxRam / GiB));
            int size = n > 0 ? (int)Math.Round(f.Ram[0].Bytes / GiB) : 0; bool same = f.Ram.All(r => r.Bytes == f.Ram[0].Bytes);
            int want = use == "games" ? 32 : use == "work" ? 64 : 16; if (want <= gb) want = gb + 1;

            Action<string, int, bool> add = (title, total, keep) =>
            {
                var o = new Offer { Title = title, Names = names, Fit = L.T(Fixed ? "Look up your model first" : "Fits"), FitSev = Fixed ? Sev.Info : Sev.Good };
                o.Gain = u.Worth == Worth.Fine ? L.T("You'd only notice it when this PC runs out of memory. Games and Windows don't get faster by it.")
                       : gb < 15 && total < 24 ? L.F("{0} GB instead of {1}: many tabs and programs stay open without waiting.", total, gb)
                       : use == "games" ? L.F("{0} GB instead of {1}: fewer hitches in new games, with room for a browser and voice chat.", total, gb)
                       : use == "work" ? L.F("{0} GB instead of {1}: bigger projects stay in memory, so less waiting.", total, gb)
                       : L.F("{0} GB instead of {1}: many tabs and programs stay open without waiting.", total, gb);
                if (n == 1 && slots >= 2) o.Gain += " " + L.T("Two sticks also work side by side, which gives games and built-in graphics more speed than one.");
                string part = f.Ram.Select(r => ThisPc.Clean(r.Part)).FirstOrDefault(x => x.Length > 3);
                if (keep) o.Check.Add(part != null ? L.F("Best is the same kind as what's in there now ({0}). Other sticks usually work beside it, sometimes at a lower speed.", part) : L.T("Best is the same kind as what's in there now. Other sticks usually work beside it, sometimes at a lower speed."));
                else o.Check.Add(L.T("Take the old sticks out: this is a matched pair, and mixing can make the PC unstable."));
                string model = Brand != null ? Nice(Brand) : ThisPc.Clean(f.Board);
                if (Fixed) o.Check.Add(model.Length == 0 ? L.T("Search for your model with “memory upgrade” first. In some, part of the memory is soldered or the cover is hard to open.") : L.F("Search for your model ({0}) with “memory upgrade” first. In some, part of the memory is soldered or the cover is hard to open.", model));
                else if (!keep) o.Check.Add(L.T("Afterwards, turn on its full speed in the BIOS (XMP or EXPO)."));
                int count = keep ? n : Math.Min(2, Math.Max(1, slots)); o.Buy = new[] { count + " x " + (keep ? size : total / count) + " GB " + Ddr + " RAM" + (lap ? " SO-DIMM" : "") };
                u.Offers.Add(o);
            };
            if (n > 0 && same && free >= n && n <= 2 && gb * 2 >= 8 && gb * 2 <= most && size <= MaxStick && !(n == 2 && Ddr == "DDR5"))
                add(L.F("Add {0} × {1} GB ({2} GB in all)", n, size, gb * 2), gb * 2, true);
            int per = Math.Min(2, Math.Max(1, slots)); var kits = new[] { 4, 8, 16, 32, 48, 64 }.Where(k => k <= MaxStick && per * k <= most && per * k >= gb * 1.4 && (k != 48 || Ddr == "DDR5")).ToList();
            var take = kits.Where(k => per * k >= want).Take(use == "work" ? 2 : 1).ToList(); if (take.Count == 0 && kits.Count > 0) take.Add(kits.Last());
            foreach (int k in take) add(L.F(per == 1 ? "1 × {0} GB in place of the old one" : "2 × {0} GB in place of the old ones ({1} GB in all)", k, per * k), per * k, false);
            if (u.Offers.Count == 0)
            {
                if (u.Worth != Worth.Fine) { u.Worth = Worth.No; u.Short = L.T("This board doesn't take more"); }
                u.Why += " " + L.F("This board takes up to {0} GB, so there's nothing to add.", most); return u;
            }
            if (!Fixed && Board != null) u.Why += " " + L.F("This board takes up to {0} GB.", most);
            u.Steps.Add(L.T("Turn the PC off, unplug it and hold the power button for a few seconds.")); u.Steps.Add(L.T(lap ? "Open the bottom cover, press the clips aside, put the new stick in at an angle and press it down." : "Open the clips, line up the notch and press each stick down until the clips close by themselves. With two sticks and four slots, use the second and fourth from the processor."));
            u.Note = p.Note("memory");
            return u;
        }

        // ---- Drives ----

        internal static string Tb(int gb) { return gb >= 1000 ? (gb / 1000) + " TB" : gb + " GB"; }

        static string Bracket(params string[] t) { string s = string.Join(", ", t.Where(x => !string.IsNullOrEmpty(x))); return s.Length == 0 ? "" : "(" + s + ")"; }

        Upgrade Drives()
        {
            var u = new Upgrade { Key = "drives", Part = "Drives" };
            var inside = f.Drives.Where(d => d.Bus != "USB" && d.Bus != "SD").ToList();
            var win = inside.FirstOrDefault(d => d.Windows) ?? (inside.Count == 1 ? inside[0] : null);
            u.Have = string.Join("; ", inside.Select(d => ThisPc.Join(ThisPc.Clean(d.Name), Bracket(d.Bytes > 0 ? Util.Size(d.Bytes) : null, d.Media == 3 ? L.T("hard disk") : d.Media == 4 ? L.T("SSD") : null))).Where(t => t.Length > 0)); if (u.Have.Length == 0) u.Have = L.T("Not recognized");
            var sick = inside.FirstOrDefault(d => d.Health == 1 || d.Health == 2); var disk = inside.FirstOrDefault(d => d.Media == 3 && !d.Windows);
            bool hdd = win != null && win.Media == 3, full = f.SizeC > 0 && (f.FreeC < f.SizeC * 0.1 || f.FreeC < 15 * GiB), nvme = win != null && win.Bus == "NVMe", flash = win != null && win.Bus == "MMC", games = false;
            if (sick != null) { u.Worth = Worth.Good; u.Score = 110; u.Short = L.T("A drive reports a problem: replace it"); u.Why = L.F("Windows gets a warning from {0}. Copy your files to another drive today, then replace it. A drive can keep working for months after a warning, or stop tomorrow.", ThisPc.Clean(sick.Name)); u.Do = "back up"; u.DoText = "Back up my files"; }
            else if (hdd) { u.Worth = Worth.Good; u.Score = 100; u.Short = L.T("An SSD: the change you notice most"); u.Why = L.T("Windows is on a hard disk, where an arm has to move to every small file. An SSD has no moving parts and finds small files about a hundred times faster. No other part changes an older PC as much as this one."); }
            else if (full) { u.Worth = Worth.Good; u.Score = 75; u.Short = L.F("Only {0} free on C:", Util.Size(f.FreeC)); u.Why = L.F("The Windows drive has {0} of {1} left. Windows needs room to work and to update. Cleaning helps for a while; a bigger or second SSD solves it.", Util.Size(f.FreeC), Util.Size(f.SizeC)); }
            else if (flash) { u.Short = L.T("Simple storage, soldered to the board"); u.Why = L.T("This PC keeps Windows on simple storage that's soldered to the board. It can't be swapped; some models have a free slot for an SSD beside it."); }
            else if (use == "games" && disk != null && !Fixed) { games = true; u.Worth = Worth.Maybe; u.Short = L.T("A second SSD, if your games are on the hard disk"); u.Why = L.F("Windows is on an SSD, that's good. Games on the hard disk ({0}) load slowly, and some new ones stutter there. A second SSD fixes that.", ThisPc.Clean(disk.Name)); }
            else if (win != null && !nvme && Pcie > 0 && use != "everyday" && !Fixed) { u.Worth = Worth.Maybe; u.Short = L.T("Good already; a newer kind copies big files faster"); u.Why = L.T("Windows is already on an SSD. A newer kind (NVMe) copies big files several times faster, but Windows, games and most programs open only a little quicker."); }
            else if (win == null || win.Media != 4 && win.Bus != "NVMe") { u.Worth = Worth.Look; u.Short = L.T("Windows doesn't say what kind of drive it is"); u.Why = L.T("If Windows starts in under half a minute, it's an SSD and all is well. With a hard disk you hear it work, and an SSD would be the change you notice most."); }
            else { u.Short = L.T("Fast, with enough room"); u.Why = L.T("Windows is on an SSD with enough room. A newer one wouldn't feel different in daily use."); }
            if (flash && !full && sick == null) return u;
            if (Fixed && Regex.IsMatch(f.Maker ?? "", @"^Apple\b", RegexOptions.IgnoreCase)) { u.Why += " " + L.T("Apple uses SSDs of its own, or solders them to the board, so a normal one doesn't fit. A drive in a USB case works."); return u; }

            // Sizes: at least one and a half times what's used now, and the next one up.
            double used = (f.SizeC - f.FreeC) / 1e9; int a = new[] { 500, 1000, 2000, 4000, 8000 }.First(s => s >= Math.Min(8000, (full ? Math.Max(used * 1.5, f.SizeC / 1e9 * 1.4) : used * 1.5))), b = a >= 4000 ? a : a * 2;
            if (games || a < 1000 && use != "everyday") { a = 1000; b = 2000; }
            string sizes = a == b ? Tb(a) : L.F("{0} or {1}", Tb(a), Tb(b));
            bool plain = inside.Any(d => d.Bus == "SATA" || d.Bus == "ATA");

            Action<Ssd> add = s =>
            {
                var o = new Offer { Title = L.F("{0}, {1}", s.Name, sizes), Query = s.Name + " " + Tb(a) + " SSD", Sizes = a == b ? null : new[] { a, b }, New = p.IsNew(s.Since), Buy = new[] { s.Name + (s.Kind == "nvme" ? " NVMe SSD " : " SATA SSD ") + Tb(a) } };
                bool m2 = s.Kind == "nvme", bare = !m2 && win != null && Regex.IsMatch(win.Name ?? "", @"NGFF|M\.2|\b22(?:30|42|60|80)\b", RegexOptions.IgnoreCase);   // bare: the one in there is a SATA SSD of the small, flat kind
                if (!m2) { bool swap = win != null && (win.Bus == "SATA" || win.Bus == "ATA") && !games && !bare; o.Fit = L.T(swap ? "Fits in place of the old one" : Laptop ? "Check the slot" : "Check for a free place"); o.FitSev = swap ? Sev.Good : Sev.Info; }
                else { bool swap = nvme && !games, tiny = swap && Fixed && Regex.IsMatch((f.Model ?? "") + "|" + (win.Name ?? ""), @"\bAlly\b|Legion Go|\bClaw\b|Surface|Steam|\b22(?:30|42)\b|SN[57][23]0|SN740|PM991|\bBG[3-6]\b|_24[05]0\b", RegexOptions.IgnoreCase); o.Fit = L.T(tiny ? "Check its length first" : swap ? "Fits in place of the old one" : Slot2 == true ? "Fits" : "Check for a free M.2 slot"); o.FitSev = !tiny && (swap || Slot2 == true) ? Sev.Good : Sev.Info; }
                int cap = m2 ? Math.Min(s.Mbs, Pcie == 3 ? 3500 : Pcie == 4 ? 7300 : 99999) : s.Mbs;
                o.Gain = hdd ? L.T("Windows starts in well under a minute, programs open almost at once, and the drive makes no sound.")
                       : games ? L.T("Games load in a fraction of the time, and there's room for more of them.")
                       : full ? L.T("Room again for programs, games and Windows' own updates.")
                       : L.T(s.Pcie >= 5 ? "The fastest there is. You'd only notice it when you copy or edit very large files." : m2 && !nvme ? "Big files copy much faster. Windows and programs open a little quicker." : "More room. In speed you'd hardly notice a difference.");
                o.Gain += " " + (cap < s.Mbs * 0.9 ? L.F("In this PC it reads up to about {0} MB/s, because its slots are an older version.", cap.ToString("N0", L.Culture)) : L.F("Reads up to {0} MB/s.", s.Mbs.ToString("N0", L.Culture)));
                if (s.Was != null) o.Check.Add(L.F("Shops may still have it under its old name, {0}.", s.Was));
                if (m2 && !(nvme && !games) && Slot2 == null) o.Check.Add(L.T("Look for a free M.2 slot on the board first: a small flat connector with a screw, often under a metal cover. The board's manual shows how many there are."));
                if (m2 && !Laptop && plain && !(nvme && !games)) o.Check.Add(L.T("On some boards an SSD in that slot turns one or two SATA ports off. The manual says which."));
                if (bare) o.Check.Add(L.T("The SSD in there seems to be a small flat one (M.2 SATA). This one has the size of a small book, so it needs a place and a plug of its own, or take an M.2 SATA one."));
                if (m2 && Laptop) o.Check.Add(L.T("Check the length: most laptops take 2280 (80 mm), some small ones only 2230 or 2242."));
                if (!m2 && !Laptop) o.Check.Add(L.T("It needs a SATA cable to the board and a plug from the power supply. A desktop case may need a small bracket for it."));
                u.Offers.Add(o);
            };
            if (plain || !Fixed) foreach (var s in p.Ssds.Where(s => s.Kind == "sata").Take(hdd || Pcie == 0 || Slot2 == false && !(nvme && !games) ? 2 : 0)) add(s);
            if (Pcie > 0 && !(Laptop && hdd && Cpu.Core < 80) && !(Slot2 == false && !(nvme && !games))) foreach (var s in p.Ssds.Where(s => s.Kind == "nvme" && s.Pcie <= Math.Max(4, Pcie) && (Pcie > 3 || s.Use == "value") && (s.Pcie < 5 || use == "work") && !(Fixed && s.Use == "fast")).Take(use == "work" ? 4 : 2)) add(s);
            if (!Fixed && (use == "work" || full) && p.Hdds.Count > 0)
                u.Offers.Add(new Offer { Title = L.T("A hard disk of 4 TB or more, beside the SSD"), Names = p.Hdds.ToArray(), Query = "4 TB", Buy = new[] { "hard disk 4 TB" }, Fit = L.T("Check for a free place"), FitSev = Sev.Info, Gain = L.T("A lot of room for little money, for photos, videos and backups. Too slow for Windows and new games."), Check = { L.T("It needs a free 3.5-inch place in the case, a SATA cable and a power plug.") } });
            if (u.Offers.Count > 0) u.Offers[0].Pick = u.Worth == Worth.Good;
            u.Steps.Add(L.T("Back up your files first (Repair, Back up my files)."));
            if (!games) { u.Steps.Add(L.T("To move Windows: the SSD maker's free program copies the whole drive (called cloning), or you install Windows fresh. Windows stays activated.")); u.Steps.Add(L.T("If the drive is encrypted (BitLocker), keep the recovery key at hand. It's in your Microsoft account.")); }
            u.Note = p.Note("ssd");
            return u;
        }

        // ---- Graphics card ----

        // How strong a card this screen asks for in new games at good settings.
        internal double Wanted
        {
            get
            {
                var s = f.Screens.FirstOrDefault(x => x.Main) ?? f.Screens.FirstOrDefault(); if (s == null || s.W <= 0) return 90;
                return 90 * Math.Pow(Math.Max(1, s.W * (double)s.H / (1920 * 1080)), 0.8) * (Math.Max(s.Hz, s.MaxHz) >= 120 ? 1.3 : 1);
            }
        }

        static string Times(double r, string name)
        {
            return r >= 5 ? L.F("The card alone is many times faster than the {0}.", name) : r >= 3.4 ? L.F("The card alone is more than 3 times as fast as the {0}.", name) : r >= 2.6 ? L.F("The card alone is about 3 times as fast as the {0}.", name)
                 : r >= 1.8 ? L.F("The card alone is about twice as fast as the {0}.", name) : L.F("The card alone is about {0}% faster than the {1}.", (int)Math.Round((r - 1) * 10) * 10, name);
        }

        Upgrade Graphics()
        {
            var u = new Upgrade { Key = "graphics", Part = "Graphics card" };
            var s = f.Screens.FirstOrDefault(x => x.Main) ?? f.Screens.FirstOrDefault(); string res = s == null ? "" : s.W + " × " + s.H;
            u.Have = CardName == null ? L.T("Not recognized") : mobileCard >= 0 ? CardName + " Laptop" + (mobileCard > 0 ? " (" + mobileCard + " GB)" : "") : CardName + (Card != null && Card.Gb > 0 ? " (" + Card.Gb + " GB)" : !ownCard ? " (" + L.T("built into the processor") + ")" : "");
            double r = CardI / Wanted; string shown = f.Gpus.Select(g => ThisPc.Clean(g.Name)).FirstOrDefault(n => n.Length > 0);
            if (CardName == null && shown != null && !NoDriver) u.Have = shown;
            if (NoDriver) { u.Worth = Worth.Free; u.Short = L.T("Its driver is missing"); u.Why = L.T("Windows shows the picture with a simple driver of its own, so it can't say which graphics card this is. Until the right driver is in, everything on the screen is slow and the screen doesn't reach its best size. Install it, then check again."); u.Do = "drivers"; u.DoText = "Download drivers"; return u; }
            if (CardName == null && shown == null) { u.Worth = Fixed ? Worth.No : Worth.Look; u.Short = L.T("Windows doesn't say which one it is"); u.Why = L.T("Without knowing what's in there, nothing can be compared. You can fill it in yourself."); return u; }
            if (use == "everyday") { u.Short = L.T("Enough for daily use"); u.Why = L.T("For websites, video and office work the graphics you have is enough. A faster card wouldn't change any of that."); if (!Fixed) u.Why += " " + L.T("To see which cards fit this PC, pick “Games” above the list."); }
            else if (CardName == null || unknownCard) { u.Worth = Worth.Maybe; u.Short = L.T("This card isn't in the list"); u.Why = L.T("This graphics card isn't in the parts list, so it can't be compared. It's probably an old one or one for professional work."); }
            else if (use == "work") { u.Worth = CardI < 40 ? Worth.Good : CardI < 100 ? Worth.Maybe : Worth.Fine; u.Score = 60; u.Short = L.T(CardI < 40 ? "A real card speeds up video and 3D" : CardI < 100 ? "Fine, a newer one exports video faster" : "Strong enough for this work"); u.Why = L.T("Video editing, 3D and AI programs let the graphics card do much of the work. Many of them work best with an NVIDIA card, and like one with a lot of memory of its own. Photo editing depends on it much less."); }
            else if (r < 0.75) { u.Worth = Worth.Good; u.Score = r < 0.45 ? 90 : 65; u.Short = L.F(r < 0.45 ? "Much too slow for new games at {0}" : "Slow for new games at {0}", res); u.Why = L.T("In games the graphics card does most of the work, so this is what makes them run smoother and look better. Older and simpler games may run fine as it is."); }
            else if (r < 1) { u.Worth = Worth.Maybe; u.Short = L.F("Good; the newest games need lower settings at {0}", res); u.Why = L.F("It runs most games well on your screen ({0}). In the heaviest new ones you'd lower a few settings, or use DLSS or FSR in the game.", res); }
            else { u.Short = L.F("Strong enough for {0}", res); u.Why = L.F("It's strong enough for new games on your screen ({0}). Wait until a game you play feels slow.", res); }

            if (Fixed)
            {
                if (u.Worth != Worth.Fine) { u.Worth = Worth.No; u.Short = L.T("Part of the board, so it can't be changed"); }
                u.Why += " " + L.T("In a laptop, an all-in-one or a mini PC the graphics chip is part of the board, so it can't be changed. For much faster games you'd need another PC.");
                u.NewPc = use == "games" && r < 0.75;
                return u;
            }
            if (use == "everyday") return u;

            bool slim = Small || Brand != null; double cap = Cap, now = Math.Max(CardI, 1);
            var fit = p.Cards.Where(c => c.Use != null && c.I >= Math.Max(now * 1.35, 40) && c.I <= cap * 1.3 && (!c.Rebar || Rebar) && (!Small || c.Slot) && (c.Use != "small" || slim || !ownCard)).OrderBy(c => c.I).ToList();
            var calm = fit.Where(c => c.I <= Math.Max(Wanted * 1.7, now * 1.6)).ToList(); if (calm.Count > 0) fit = calm;   // not twice what this screen can show
            if (fit.Count == 0)
            {
                if (u.Worth == Worth.Good || u.Worth == Worth.Maybe) { u.Worth = Worth.No; u.Short = L.T("Not before the rest of the PC"); }
                u.Why += " " + (Small ? L.T("This is a small case: only a few low cards fit in it, and none of those is clearly faster than what you have.") : cap * 1.3 < now * 1.35 ? L.T("A faster card would be held back by the processor, so look at Processor and Motherboard first.") : L.T("There's no card that's clearly faster than what you have."));
                return u;
            }
            // The one to look at first: a sensible price for what it does, not more than the processor can feed, and if possible no new power supply.
            var value = fit.Where(c => c.Use != "games" && c.I <= cap).ToList();
            var pick = value.Where(Runs).OrderByDescending(c => c.I).FirstOrDefault(c => c.I >= now * 1.35) ?? value.FirstOrDefault(c => c.I >= Wanted) ?? value.LastOrDefault();
            if (pick != null && !ownCard && pick.Slot && value.Any(c => c.I >= Wanted * 0.75 && !slim)) pick = value.First(c => c.I >= Wanted * 0.75);   // no card yet: one that's good enough, not the smallest
            if (fit.Count > 4) { var keep = new List<Card> { fit[0], fit[(fit.Count - 1) / 3], fit[(fit.Count - 1) * 2 / 3], fit[fit.Count - 1] }; if (pick != null && !keep.Contains(pick)) keep[pick.I < keep[1].I ? 0 : pick.I > keep[2].I ? 3 : pick.I - keep[1].I < keep[2].I - pick.I ? 1 : 2] = pick; fit = keep.Distinct().OrderBy(c => c.I).ToList(); }
            foreach (var c in fit)
            {
                var o = CardOffer(c, Cpu, 0); o.Pick = c == pick && (u.Worth == Worth.Good || u.Worth == Worth.Maybe);
                if (Own > 0 && !Runs(c))
                {
                    int w = p.Psus.SelectMany(x => x.W).Where(x => x >= Watts(c, Cpu)).DefaultIfEmpty(0).Min();   // the new power supply goes on the list with it
                    if (w > 0) { o.Buy = o.Buy.Concat(new[] { "Power supply " + w + " W" }).ToArray(); o.Check.Add(L.F("“Add to my list” puts a new power supply with it ({0} watts).", w)); }
                }
                u.Offers.Add(o); if (c == pick) cardPick = o;
            }
            pickCard = pick;
            if (f.Uefi == false) u.Why += " " + L.T("Careful: Windows starts the old way here (legacy BIOS). New cards are made for UEFI and may show no picture. Search for your board's name with the card's name first.");
            if (Brand != null) u.Why += " " + L.T("This is a brand PC: many have a small power supply with plugs of their own, and little room. Search for its model with “graphics card upgrade” first.");
            u.Steps.Add(L.T("Download the driver for the new card first (nvidia.com, amd.com or intel.com)."));
            u.Steps.Add(L.T("Turn the PC off, unplug it, press the clip at the end of the slot and swap the cards. Connect the screen to the new card, not to the board."));
            return u;
        }
        Card pickCard;

        // The power supply that runs the present card runs this one too.
        internal bool Runs(Card c) { return c.Slot || Own > 0 && Own >= Enough(c, Cpu) || Own == 0 && ownCard && Card != null && (c.Psu <= Card.Psu || c.W <= Card.W + 10); }

        internal static string Maker(Card c) { return c.Name.StartsWith("Arc") ? "Intel " : c.Name.StartsWith("RTX") || c.Name.StartsWith("G") ? "NVIDIA GeForce " : "AMD Radeon "; }

        // Makers ask for a lot, to be safe with a bad power supply, and one asks for more than the other for the same card. What the parts
        // take at most, with 50 watts to spare, is enough for a good one. An old or a simple one has to have what the maker asks for.
        internal int Enough(Card c, Chip cpu) { int asks = Watts(c, cpu); return f.Mine != null && f.Mine.OldPower || Supply != null && Supply.Simple ? asks : Math.Min(asks, Draw(c, cpu) + 50); }

        // One graphics card for this PC. cpu: the processor it will have. psu: watts of a new power supply bought with it (0: it keeps the present one).
        Offer CardOffer(Card c, Chip cpu, int psu)
        {
            int have = ownCard && Card != null ? Card.Psu : 0; double now = Math.Max(CardI, 1), cap = Feeds(cpu), r = c.I / now;
            string full = Maker(c) + c.Name + " " + c.Gb + " GB";
            var o = new Offer { Title = full, Query = full, New = p.IsNew(c.Since), Buy = new[] { full } };
            int need = Watts(c, cpu), own = psu > 0 ? 0 : Own; bool power = psu > 0 ? psu >= need : own > 0 ? c.Slot || own >= Enough(c, cpu) : Runs(c), weak = own > 0 && !power;
            o.Fit = L.T(f.Uefi == false ? "May not start in this PC" : power ? "Fits" : psu > 0 ? "The new power supply is too weak for it" : weak ? "Needs a stronger power supply" : "Check the power supply"); o.FitSev = f.Uefi == false || !power && psu > 0 || weak ? Sev.Warn : power ? Sev.Good : Sev.Info;
            o.Gain = (unknownCard || CardName == null ? "" : (r >= 1.1 ? Times(r, CardName) : r > 0.92 ? L.F("About as fast in games as the {0} you have, so it isn't worth the money.", CardName) : L.F("Slower in games than the {0} you have.", CardName)) + " ") + L.T(c.I >= 270 ? "Made for 3840 × 2160 (4K)." : c.I >= 155 ? "Good for 2560 × 1440 at high settings." : c.I >= 95 ? "Good for 1920 × 1080 at high settings." : c.I >= 38 ? "Good for 1920 × 1080 at medium settings." : "Only for older and simple games.");
            if (Card != null && c.Gb > Card.Gb) o.Gain += " " + L.F("It has {0} GB of memory of its own; yours has {1}.", c.Gb, Card.Gb);
            if (c.Slot) o.Check.Add(L.T("It takes all its power from the board, so any power supply is enough."));
            else if (psu > 0) o.Check.Add(L.F(power ? "The new power supply ({0} watts) is enough for it." : "It needs about {1} watts, and the new power supply has {0}.", psu, need));
            else if (own > 0) o.Check.Add(weak ? L.F("It needs about {0} watts, and your power supply has {1}. Count a new one in.", need, own) : own < need && Supply != null && Supply.Years >= 7 ? L.F("Its maker asks for about {0} watts. Yours has {1}, and it's a good one ({2}), so that's enough for this PC.", need, own, Supply.Name) : own < need ? L.F("Its maker asks for about {0} watts. Yours has {1}, which is enough for this PC when it's a good one, not when it's old or cheap.", need, own) : L.F("Your power supply ({0} watts) is enough for it. Check that it has the plugs the card needs.", own));
            else o.Check.Add(power && c.Psu > have ? L.F("It takes about as much power as the {0}, so your power supply is enough.", CardName) : power ? L.F("It needs a power supply of about {0} watts. Yours should have that, because the {1} needs about {2}.", c.Psu, CardName, have) : L.F("It needs a power supply of about {0} watts or more. Read the label on yours first (see Power supply in the list).", c.Psu));
            if (Small && c.Slot) o.Check.Add(L.T("Get the low version (called low profile), with the short metal plate in the box: a normal one doesn't fit in this small case."));
            else if (CardRoom > 0) o.Check.Add(L.F("Your case has room for {0} mm. The maker's page gives the card's length: take one that's shorter.", CardRoom));
            else o.Check.Add(L.T("Measure the room in the case: from the back to the first thing in the way. The maker's page gives the card's length."));
            bool? plug = psu > 0 || Supply == null ? null : Supply.Plug;
            if (c.Pin16) o.Check.Add(L.T(plug == true ? "It uses a newer, small power plug, and your power supply has the cable for it: use that one instead of the adapter. Push it in until nothing of the plug shows." : plug == false ? "It uses a newer, small power plug, and your power supply has no cable for it. The adapter in the box works: push it in until nothing of the plug shows." : "It uses a newer, small power plug. An adapter is in the box: push it in until nothing of the plug shows."));
            if (c.I > cap) o.Check.Add(L.F("Your processor ({0}) can't keep up with it in every game, so you'd get less than the card can do.", Short(cpu.Name)));
            if (c.Gb <= 8) o.Check.Add(L.F("{0} GB of its own memory is tight for the newest games at high settings.", c.Gb));
            if (c.X8 && c.Gb <= 8 && Pcie <= 3) o.Check.Add(L.T("The slot in this PC is an older version, which costs this card a few percent."));
            if (c.I >= 300) o.Check.Add(L.T("One of the most expensive cards there are."));
            if (Cpu.Socket == "LGA1155" || Cpu.Socket == "old") { o.Check.Add(L.T("This PC is from before 2014, and new cards don't always start in one that old. Buy where you can return it.")); if (o.FitSev == Sev.Good) { o.Fit = L.T("Probably fits"); o.FitSev = Sev.Info; } }
            if (c.Rebar) o.Check.Add(L.T("Turn on Resizable BAR in the BIOS, otherwise it's much slower."));
            return o;
        }

        // "AMD Ryzen 7 5800X 8-Core Processor" → "Ryzen 7 5800X"
        internal static string Short(string cpu)
        {
            string s = Regex.Replace(ThisPc.Clean(cpu), @"^\d+th Gen |CPU|@.*$|\b\d+-Core\b.*$|\b(?:Six|Eight|Quad|Twelve|Sixteen)-Core\b.*$|Processor|with Radeon.*$|^Intel |^AMD ", "", RegexOptions.IgnoreCase);
            return Regex.Replace(s.Replace("Intel ", "").Replace("AMD ", ""), @"\s+", " ").Trim();
        }

        // ---- Processor ----

        static int Pct(double r) { return (int)Math.Round((r - 1) * 20) * 5; }

        string Faster(Chip c)
        {
            double g = c.Game / Cpu.Game, w = c.Work / Cpu.Work, one = c.Core / Cpu.Core; var l = new List<string>();
            string gt = g >= 1.95 ? L.T("Up to twice as fast in games, if the graphics card keeps up.") : g >= 1.1 ? L.F("Up to {0}% faster in games, if the graphics card keeps up.", Pct(g)) : null;
            string wt = w >= 3.4 ? L.T("More than 3 times the work in the same time (video, 3D, many programs at once).") : w >= 1.95 ? L.T("At least twice the work in the same time (video, 3D, many programs at once).") : w >= 1.1 ? L.F("About {0}% more work in the same time (video, 3D, many programs at once).", Pct(w)) : null;
            string ot = one >= 1.95 ? L.T("Programs and websites react about twice as fast.") : one >= 1.1 ? L.F("Programs and websites react about {0}% quicker.", Pct(one)) : null;
            foreach (var t in use == "games" ? new[] { gt, wt } : use == "work" ? new[] { wt, gt } : new[] { ot, wt }) if (t != null) l.Add(t);
            return string.Join(" ", l);
        }

        // Fast enough, worth it or in the way?
        Worth CpuNeed(out int score, out string say, out string why)
        {
            score = 60; bool holds = use == "games" && ownCard && Card != null && CardI > Cap;
            if (holds) { score = 80; say = L.T("It holds your graphics card back"); why = L.F("In many games the {0} waits for the processor. A faster processor lets it do what it can.", CardName); return Worth.Good; }
            double m = use == "games" ? Cpu.Game : use == "work" ? Cpu.Work : Cpu.Core;
            int low = use == "work" ? 500 : use == "games" ? 75 : 78, mid = use == "work" ? 900 : use == "games" ? 105 : 95;
            if (m < low) { say = L.T("Old and slow for what you do"); why = L.T("This processor is many years old. A newer one makes everything react quicker, not only games or heavy work."); return Worth.Good; }
            if (m < mid) { score = 40; say = L.T("Still fine, a newer one is quicker"); why = L.T("It's still quick enough for most things. A newer one helps in heavy programs and in games that use the processor a lot."); return Worth.Maybe; }
            say = L.T("Fast enough for what you do"); why = L.T("It's fast enough for what you do. You'd hardly notice a newer one."); return Worth.Fine;
        }

        Upgrade Processor()
        {
            var u = new Upgrade { Key = "processor", Part = "Processor", Have = Short(f.Cpu ?? "") + (f.Cores > 0 ? " (" + Util.Plural(f.Cores, "core", "cores") + ")" : "") };
            if (ThisPc.Clean(f.Cpu).Length == 0) { u.Have = L.T("Not recognized"); u.Worth = Fixed ? Worth.No : Worth.Look; u.Short = L.T("Windows doesn't say which one it is"); u.Why = L.T("Without knowing what's in there, nothing can be compared. You can fill it in yourself."); return u; }
            if (Cpu.Core <= 0) { u.Worth = Fixed ? Worth.No : Worth.Look; u.Short = L.T("This processor isn't in the list"); u.Why = L.T("This processor isn't in the parts list, so it can't be compared. The board's own support list says which processors fit."); if (!Fixed) Support(u); return u; }
            string say, why; int score; u.Worth = CpuNeed(out score, out say, out why); u.Score = score; u.Short = say; u.Why = why;
            if (Fixed) { if (u.Worth != Worth.Fine) { u.Worth = Worth.No; u.Short = L.T("Part of the board, so it can't be changed"); } u.Why += " " + L.T("In a laptop, an all-in-one or a mini PC the processor is soldered or made for that model, so it can't be changed."); return u; }

            bool shows = f.Gpus.Any(g => p.CardIn(g.Name, g.Vram) != null) || unknownCard;   // a graphics card of its own
            var l = new List<Tuple<Chip, string>>();
            foreach (var c in p.Cpus.Where(c => c.Socket == Cpu.Socket && c.Name != Cpu.Name && Measure(c) >= Measure(Cpu) * Least))
            {
                string how = Board == null ? (c.Gen == Cpu.Gen ? "" : "?") : Board.Fits.Contains(c.Gen) ? "" : Board.Fits.Contains(c.Gen + "*") ? "*" : null;
                if (how == null || Board != null && c.W > Board.W || Brand != null && c.W > Math.Max(65, Cpu.W)) continue;
                if (Brand != null) how = "?";   // the maker only lets in the processors it sold this model with
                if (how == "*" && c.Gen == Cpu.Gen && f.BiosDate.HasValue && f.BiosDate.Value.Year >= 2024) how = "";   // its generation runs here already
                if (c.Use == "value" || c.Use == use || use == "work" && c.Use == "games" && Cpu.Work * 2 < c.Work) l.Add(Tuple.Create(c, how));
            }
            l = l.OrderBy(x => Measure(x.Item1)).ToList(); if (l.Count > 4) l = l.Skip(l.Count - 4).ToList();
            var first = l.Where(x => x.Item1.Use == (use == "everyday" ? "value" : use)).Select(x => x.Item1).LastOrDefault() ?? l.Select(x => x.Item1).LastOrDefault();
            foreach (var x in l)
            {
                var c = x.Item1; var o = ChipOffer(c, x.Item2, shows, false); o.Pick = c == first && (u.Worth == Worth.Good || u.Worth == Worth.Maybe);
                u.Offers.Add(o);
            }
            if (u.Offers.Count == 0)
            {
                bool need = u.Worth != Worth.Fine; if (need) { u.Worth = Worth.No; u.Short = L.T("A faster one needs another board"); }
                u.Why += " " + L.T(need ? "But this board takes no processor that's clearly faster. See Motherboard for what does." : "This board takes no processor that's clearly faster.");
                return u;
            }
            Support(u);
            u.Why += " " + (Board != null ? L.F("Your board ({0}, socket {1}) takes these. The board maker's own list has the last word.", Board.Name, Board.Socket.Replace("-2", "")) : L.F("These have the same socket ({0}), but Windows doesn't say which board this is. Look at the maker's list first.", Cpu.Socket.Replace("-2", "")));
            u.Steps.Add(L.T("Check the board maker's list with the button below. It also says which BIOS version each processor needs."));
            u.Steps.Add(L.T("Swapping a processor takes about half an hour and a calm hand: the pins bend easily. A repair shop does it for a small fee."));
            return u;
        }

        // One processor for this board. how: "" fits, "*" after a BIOS update, "?" the maker's list has to say. shows: there's a graphics card.
        // exact: this one and no other; otherwise the same model with graphics of its own is named when there's no card.
        Offer ChipOffer(Chip c, string how, bool shows, bool exact)
        {
            bool bare = NoPicture(c) && !shows, trim = bare && !exact && c.Name.EndsWith("F"), dark = bare && !trim;
            string name = trim ? c.Name.TrimEnd('F') : c.Name;
            var o = new Offer { Title = (name.StartsWith("Ryzen") ? "AMD " : "Intel ") + name + " (" + Util.Plural(c.Cores, "core", "cores") + ")", Query = name, New = p.IsNew(c.Since), Buy = new[] { name }, Gain = Faster(c) };
            o.Fit = L.T(dark ? "Needs a graphics card too" : how == "*" ? "Fits after a BIOS update" : how == "?" ? "Check your board's list" : "Fits"); o.FitSev = dark ? Sev.Warn : how == "" ? Sev.Good : Sev.Info;
            if (c.Used) o.Check.Add(L.T("No longer made: look for a used one from a shop that lets you return it."));
            if (how == "?" && Brand != null) o.Check.Add(L.T("A brand PC often only starts with the processors it was sold with. Look up your model with this processor's name first."));
            if (how == "*") o.Check.Add(L.T("Update the BIOS first, with the present processor still in the PC. Otherwise it may not start with the new one."));
            if (dark) o.Check.Add(L.T("It has no graphics of its own, and this PC has no graphics card: without one the screen stays dark."));
            else if (NoPicture(c) && !bare) o.Check.Add(L.T("It has no graphics of its own, so your graphics card stays necessary."));
            if (c.X3d) o.Check.Add(L.T("Its strength is games. For video and 3D a model with more cores does more."));
            if (Regex.IsMatch(c.Gen, "^i1[34]$") && c.W > 65) o.Check.Add(L.T("Install the board's newest BIOS before you use it: it holds Intel's fix for the voltage that damaged some of these processors."));
            if (c.W > 65 && f.Mine != null && f.Mine.BigCooler) o.Check.Add(L.T("It gets hot and comes without a cooler. Yours is a big one, so it should be enough, with fresh thermal paste."));
            else if (c.W > 65 && p.Cooler != null)
            {
                o.Check.Add(f.Mine != null && f.Mine.SmallCooler ? L.F("It gets hot and comes without a cooler, and yours is a small one. Take a bigger one, like the {0} ({1} mm tall).", p.Cooler, p.CoolerMm) : L.F("It gets hot and comes without a cooler. If yours is a small one, take a bigger one, like the {0} ({1} mm tall: measure your case).", p.Cooler, p.CoolerMm));
                if (CoolerFits != null) o.Check.Add(CoolerFits);
            }
            else o.Check.Add(L.T("You need fresh thermal paste for the cooler."));
            return o;
        }

        internal static bool NoPicture(Chip c) { return c.Name.EndsWith("F") || c.Socket == "AM4" && !c.Apu; }

        void Support(Upgrade u)
        {
            string b = Brand != null ? Nice(Brand) : ThisPc.Join(MakerName(f.BoardMaker), Regex.Replace(ThisPc.Clean(f.Board), @"\s*\([^)]*\)$", "")); if (string.IsNullOrWhiteSpace(b)) return;
            u.Do = "search:" + b + (Brand != null ? " processor upgrade" : " CPU support list"); u.DoText = "Find the board's processor list";
        }

        // "Dell Inc. XPS 13 9320" → "Dell XPS 13 9320"
        internal static string Nice(string s) { return Regex.Replace(Regex.Replace(s ?? "", @",? (Inc\.?|Corporation|Corp\.?|Co\., ?Ltd\.?|Ltd\.?|INC\.|COMPUTER INC\.|Computer Inc\.)(?= |$)", ""), @"\s+", " ").Trim(); }

        // "Micro-Star International Co., Ltd." → "MSI": what people type.
        internal static string MakerName(string m)
        {
            m = ThisPc.Clean(m);
            return m.StartsWith("Micro-Star", StringComparison.OrdinalIgnoreCase) ? "MSI" : m.StartsWith("ASUSTeK", StringComparison.OrdinalIgnoreCase) ? "ASUS" : m.StartsWith("Gigabyte", StringComparison.OrdinalIgnoreCase) ? "Gigabyte" : m.StartsWith("ASRock", StringComparison.OrdinalIgnoreCase) ? "ASRock" : Nice(m);
        }

        // ---- Motherboard ----

        Upgrade Motherboard(Upgrade cpu)
        {
            var u = new Upgrade { Key = "board", Part = "Motherboard", Have = Regex.Replace(ThisPc.Join(MakerName(f.BoardMaker), ThisPc.Clean(f.Board)), @"\s*\([^)]*\)$", "") + (Board != null ? " (" + L.F("socket {0}", Board.Socket.Replace("-2", "")) + ")" : "") };
            if (Fixed) { u.Worth = Worth.No; u.Short = L.T("Made for this model only"); u.Why = L.T("The board of a laptop, an all-in-one or a mini PC is made for that model only. When you need more than memory or an SSD can give, another PC is the better buy."); return u; }
            if (Cpu.Core <= 0) { u.Worth = Worth.Look; u.Short = L.T("This processor isn't in the list"); u.Why = L.T("This PC's processor isn't in the parts list, so a new board with a new processor can't be compared with it."); return u; }
            bool win = Cpu.Win11 == false, eleven = (f.Windows ?? "").Contains("11");
            string nothing = L.T("A board by itself doesn't make a PC faster. You only change it for a processor or memory that doesn't fit the present one.");
            int score; string say, why; var need = CpuNeed(out score, out say, out why); bool stuck = cpu.Offers.Count == 0;
            if (win) { u.Worth = Worth.Good; u.Score = use == "everyday" ? 58 : 62; u.Short = L.T("For Windows 11 and a modern processor"); u.Why = eleven ? L.F("Windows 11 runs here, but your processor ({0}) isn't on Microsoft's list for it, so a later version may not install.", Short(Cpu.Name)) : L.F("Your processor ({0}) isn't on Microsoft's list for Windows 11, and the free updates for Windows 10 have ended. A new board and processor solve that.", Short(Cpu.Name)); }
            else if (need == Worth.Good && stuck) { u.Worth = Worth.Good; u.Score = 72; u.Short = L.T("With a new processor: a big step"); u.Why = L.T("This board takes no processor that's clearly faster, so the next step is a new board with a new processor."); }
            else if (need == Worth.Maybe && stuck) { u.Worth = Worth.Maybe; u.Short = L.T("With a new processor, when you want more"); u.Why = L.T("This board takes no processor that's clearly faster. If this PC feels slow one day, the next step is a new board with a new processor."); }
            else { u.Short = L.T(need == Worth.Good || need == Worth.Maybe ? "Not needed: this board takes a faster processor" : "Nothing to gain now"); u.Why = nothing; }

            if (Brand != null)
            {
                if (u.Worth != Worth.Fine) { u.Worth = Worth.No; u.Short = L.T("Another PC is the better buy"); }
                u.Why += " " + L.T("In a brand PC the board, the case and the power supply are made for each other, so a normal board doesn't fit. When you need more than this PC can give, another PC is the better buy, and your drives can move to it.");
                return u;
            }
            foreach (var b in p.Bundles)
            {
                var c = p.Cpus.First(x => x.Name == b.Cpu);
                if (c.Socket == Cpu.Socket || Measure(c) < Measure(Cpu) * 1.3 || b.Use != "value" && b.Use != use) continue;
                bool keep = b.Ddr == Ddr, bare = NoPicture(c) && !ownCard;
                var o = new Offer { Title = L.F("{0} with {1}", b.Board, c.Name), Names = new[] { b.Board, c.Name }, New = p.IsNew(c.Since), Buy = new[] { b.Board + " motherboard " + b.Ddr, c.Name } };
                o.Fit = L.T(bare ? "Needs a graphics card too" : keep ? "Keeps your memory" : "Needs new memory too"); o.FitSev = bare ? Sev.Warn : keep ? Sev.Good : Sev.Info;
                o.Gain = Faster(c); string note = p.Note(c.Socket); if (note != null) o.Gain = (o.Gain + " " + note).Trim();
                o.Check.Add(keep ? L.F("Your {0} memory goes over to it, which saves a lot of money.", Ddr) : L.F("It takes {0} memory. What you have ({1}) doesn't fit, so count that in.", b.Ddr, Ddr ?? "?"));
                if (!keep) { int gb = use == "work" ? 32 : use == "games" || f.Ram.Sum(r => r.Bytes) > 17 * GiB ? 16 : 8; o.Buy = o.Buy.Concat(new[] { "2 x " + gb + " GB " + b.Ddr + " RAM" }).ToArray(); o.Check.Add(L.F("“Add to my list” puts new memory with it ({0}).", "2 × " + gb + " GB " + b.Ddr)); }
                if (bare) o.Check.Add(L.T("This processor has no graphics of its own: it needs a graphics card."));
                var kind = p.BoardIn(b.Board); if (kind != null && kind.Fits.Contains(c.Gen + "*")) o.Check.Add(L.T("Buy it where they put the newest BIOS on it: one that was in stock for long may not start with this processor without it."));
                if (c.W > 65 && p.Cooler != null) o.Check.Add(L.F("The processor comes without a cooler, and an old one often doesn't fit the new socket. A good one: {0} ({1} mm tall: measure your case).", p.Cooler, p.CoolerMm) + (CoolerFits == null ? "" : " " + CoolerFits));
                else o.Check.Add(L.T("Check whether your cooler fits the new socket."));
                o.Check.Add(L.T("It's a full-size (ATX) board. A small case only takes a small one (micro-ATX)."));
                u.Offers.Add(o);
            }
            u.Offers = u.Offers.OrderBy(o => o.FitSev == Sev.Good ? 0 : 1).ToList();
            if (u.Offers.Count > 0) { u.Offers[0].Pick = u.Worth == Worth.Good || u.Worth == Worth.Maybe; }
            if (u.Offers.Count > 0)
            {
                u.Steps.Add(L.T("Sign in to Windows with a Microsoft account before you start (Settings, System, Activation). After the change, the troubleshooter there activates Windows again."));
                u.Steps.Add(L.T("Back up your files first. Your drives, case, graphics card and often the power supply stay."));
            }
            return u;
        }

        // ---- Power supply ----

        Upgrade Power()
        {
            int now = ownCard && Card != null ? Card.Psu : 0, need = Math.Max(now, pickCard != null ? pickCard.Psu : 0), own = Own;
            var u = new Upgrade { Key = "power", Part = "Power supply", Worth = Worth.Look, Have = L.T("Windows can't see it"), Short = L.T("Read its label before you buy a graphics card") };
            if (own > 0)
            {
                Card c = ownCard ? Card : null; int asks = Watts(c, Cpu); bool old = f.Mine.OldPower, known = !unknownCard && Cpu.Core > 0;
                var ps = Supply; u.Have = (ps.Bare ? L.F("{0} watts", own) : ps.Name + " (" + L.F("{0} watts", own) + ")") + ", " + L.T("filled in by you");
                string what = c != null ? L.F("With the {0} and the {1} it should be about {2} watts.", Short(Cpu.Name), CardName, asks) : L.F("This PC needs about {0} watts.", asks);
                if (!known) { u.Short = L.T("Compare it with what your parts need"); u.Why = L.T("One of the parts in this PC isn't in the parts list, so what they need together can't be worked out. The maker's page of the graphics card says how many watts it needs."); }
                else if (own < Enough(c, Cpu)) { u.Worth = Worth.Good; u.Score = 85; u.Short = L.T("Too weak for the parts in this PC"); u.Why = what + " " + L.F("Yours has {0}. The PC can turn off by itself in games, and the power supply wears out faster.", own); }
                else if (old) { u.Worth = Worth.Maybe; u.Short = L.T("Strong enough, but old"); u.Why = what + " " + L.F("Yours has {0}, which is enough.", own) + " " + L.T("But after about ten years a power supply gets weaker, and when it fails it can take other parts with it. Plan a new one, at the latest with the next graphics card."); }
                else if (pickCard != null && !Runs(pickCard)) { u.Worth = Worth.Maybe; u.Short = L.F("Enough now, not for a {0}", pickCard.Name); u.Why = what + " " + L.F("Yours has {0}, which is enough.", own) + " " + L.F("The {0} suggested under Graphics card needs about {1}.", pickCard.Name, Watts(pickCard, Cpu)); }
                else { u.Worth = Worth.Fine; u.Short = L.T("Strong enough"); u.Why = what + " " + L.F("Yours has {0}, which is enough.", own) + " " + L.T("A new one doesn't make the PC faster."); }
                // What's known about this very model.
                if (ps.Warn != null) { if (u.Worth == Worth.Fine || u.Worth == Worth.Maybe) { u.Worth = ps.Model.Years > 0 ? Worth.Good : Worth.Look; u.Score = 70; u.Short = L.T("Look up its serial number"); } u.Why = ps.Warn + " " + u.Why; }
                if (ps.Facts.Length > 0) u.Why += " " + L.F("What it is: {0}.", ps.Facts);
                if (ps.Warn == null) { if (ps.Level.Length > 0) u.Why += " " + ps.Level; if (ps.Bare) { u.Do = "mine:power"; u.DoText = "Add its brand and model"; u.Why += " " + L.T("Two power supplies with the same number can be very different: with the brand and the model it says more."); } }
                need = Math.Max(asks, u.Worth == Worth.Fine || u.Worth == Worth.Maybe && !old ? Math.Max(own + 1, pickCard != null ? Watts(pickCard, Cpu) : 0) : asks);
            }
            else
            {
                u.Do = "mine:power"; u.DoText = "Fill in my power supply";
                u.Why = L.T("The power supply doesn't tell Windows anything. Turn the PC off, open the side of the case and read the label: the number with a W is how many watts it delivers.");
                if (now > 0) u.Why += " " + L.F("With your {0} it should be about {1} watts or more.", CardName, now);
                u.Why += " " + L.T("A new one doesn't make the PC faster. Change it when a new graphics card needs more, when it's more than about ten years old, or when the PC turns off by itself under load.");
            }
            if (own == 0 && Cpu.Core <= 0 && Regex.IsMatch(f.Cpu ?? "", @"Threadripper|EPYC|Xeon.*\bW\b|Xeon\(R\) (?:Gold|Platinum|Silver)|i9-\d+XE?\b", RegexOptions.IgnoreCase)) need = Math.Max(need, 1000);   // these take twice as much as a normal processor
            int last = 0, shown = 0;
            foreach (int w in p.Psus.SelectMany(x => x.W).Distinct().OrderBy(x => x))
            {
                if (w < Math.Max(need, 550) || shown >= 3) { last = w; continue; }
                var cards = p.Cards.Where(c => c.Use != null && !c.Slot && c.Psu <= w && c.Psu > last).OrderByDescending(c => c.I).Select(c => c.Name).Distinct().Take(3).ToList();
                var o = new Offer { Title = L.F("{0} watts", w), Names = p.Psus.Where(x => x.W.Contains(w)).Select(x => x.At(w)).ToArray(), Buy = new[] { "Power supply " + w + " W" }, Fit = L.T(Brand != null || Small ? "Look up your model first" : "Fits"), FitSev = Brand != null || Small ? Sev.Info : Sev.Good };
                o.Why = string.Join("\n", p.Psus.Where(x => x.W.Contains(w)).Select(x => Psu.Of(x.At(w), p)).Where(x => x.Model != null && x.Facts.Length > 0).Select(x => x.Name + ": " + x.Facts));
                o.Gain = cards.Count > 0 ? L.F("Enough for a card like the {0}.", string.Join(", ", cards)) : L.T("Room for a stronger card later.");
                o.Check.Add(L.T("Use only the cables that come with it. Loose cables of the old one can look the same and still burn your parts."));
                if (Brand != null) o.Check.Add(L.T("Many Dell, HP and Lenovo PCs have a power supply in a size and with plugs of their own. A normal one doesn't fit those."));
                u.Offers.Add(o); last = w; shown++;
            }
            if (u.Worth == Worth.Good && u.Offers.Count > 0) u.Offers[0].Pick = true;
            return u;
        }

        // ---- Wi-Fi ----

        internal static int WifiGen(string n)
        {
            n = n ?? "";
            if (Regex.IsMatch(n, @"Wi-?Fi 7|\bBE\d{3,4}|802\.11be|MT7925|MT7927|NCM865", RegexOptions.IgnoreCase)) return 7;
            if (Regex.IsMatch(n, @"Wi-?Fi 6(?!\d)|\bAX\d{3,4}|802\.11ax|MT7921|MT7922|8852|\bAX\b", RegexOptions.IgnoreCase)) return 6;
            if (Regex.IsMatch(n, @"Wi-?Fi 5|802\.11ac|-AC\b|\bAC\b|\bAC \d{4}|8821C|8822[BC]|AC-?\d{4}|\b9[45]6[0-2]\b|QCA61|QCA9377", RegexOptions.IgnoreCase)) return 5;
            return Regex.IsMatch(n, @"Wi-?Fi 4|802\.11(b/g/n|bgn|n\b)|-N\b|Wireless N|Centrino|RTL81[89]", RegexOptions.IgnoreCase) ? 4 : 0;
        }

        Upgrade Wifi()
        {
            var u = new Upgrade { Key = "wifi", Part = "Wi-Fi" }; bool on = f.Nets.Any(n => n.Wifi), wired = f.Nets.Any(n => !n.Wifi && n.Bps > 0); int gen = WifiGen(f.WifiCard);
            u.Have = f.WifiCard == null ? L.T("No Wi-Fi in this PC") : ThisPc.Clean(f.WifiCard);
            if (f.WifiCard == null) { u.Short = wired ? L.T("The cable is better anyway") : L.T("Only if you want to go without a cable"); u.Why = L.T("This PC is made for a network cable, which is faster and steadier than any Wi-Fi. A card adds Wi-Fi, and usually Bluetooth too."); if (Laptop) return u; }
            else if (gen == 0) { u.Short = L.T("Works; its age isn't known"); u.Why = L.T("This Wi-Fi card isn't in the list. If your internet is slower here than on your phone in the same place, a newer card can help."); }
            else if (gen >= 6) { u.Short = L.T("New enough"); u.Why = L.F("Your Wi-Fi card is a Wi-Fi {0} one, which is faster than most internet connections.", gen); }
            else if (on && !wired) { u.Worth = gen == 4 ? Worth.Good : Worth.Maybe; u.Score = 40; u.Short = L.T(gen == 4 ? "Old and slow" : "A newer one is faster near a new router"); u.Why = L.F("Your Wi-Fi card is a Wi-Fi {0} one. A newer card is faster and steadier, mostly when many devices are online, but only if your router is newer too. Look at the router first.", gen); }
            else { u.Short = L.T(wired ? "You use the cable, which is better" : "Not in use now"); u.Why = L.F("Your Wi-Fi card is a Wi-Fi {0} one, but this PC isn't using it now.", gen); }
            foreach (var w in p.Wifi.Where(w => w.Form == (Fixed ? "laptop" : "desktop") && w.Gen > gen))
            {
                var o = new Offer { Title = w.Name + " (Wi-Fi " + w.GenName + ")", Query = w.Name, New = p.IsNew(w.Since), Buy = new[] { w.Name + " Wi-Fi " + w.Gen + (w.Form == "laptop" ? " M.2 card" : " PCIe card") }, Fit = L.T(Fixed ? "Look up your model first" : "Check for a free slot"), FitSev = Sev.Info };
                o.Gain = f.WifiCard == null ? L.T("Internet without a cable, and Bluetooth for headphones and controllers.") : L.T("Faster near the router and steadier when many devices are online.");
                o.Check.Add(L.F("You only get the full speed with a router that has Wi-Fi {0} too.", w.Gen));
                if (Fixed) o.Check.Add(L.T("Some laptops only accept cards from their own maker, and in some the card is soldered."));
                else o.Check.Add(L.T("It needs a free short slot (PCIe x1) under the graphics card, and for Bluetooth a free USB plug on the board."));
                if (w.Gen >= 7) o.Check.Add(L.T("The new speeds of Wi-Fi 7 need Windows 11."));
                u.Offers.Add(o);
            }
            return u;
        }

        // ---- Screen and battery ----

        Upgrade Display()
        {
            if (NoDriver) { var x = f.Screens.FirstOrDefault(y => y.Main) ?? f.Screens[0]; return new Upgrade { Key = "screen", Part = "Screen", Worth = Worth.Look, Have = x.W + " × " + x.H, Short = L.T("First the graphics driver"), Why = L.T("Without it Windows can't say what this screen can do.") }; }
            var s = f.Screens.FirstOrDefault(x => x.Main) ?? f.Screens[0]; int hz = Math.Max(s.Hz, s.MaxHz); long px = (long)s.W * s.H; const long hd = 1920L * 1080;
            var u = new Upgrade { Key = "screen", Part = "Screen", Have = (string.IsNullOrEmpty(s.Name) ? "" : s.Name + ", ") + s.W + " × " + s.H + (hz > 1 ? ", " + hz + " Hz" : "") };
            if (px < hd * 0.95 && s.W > s.H) { u.Worth = Worth.Good; u.Score = 45; u.Short = L.T("Little room and not sharp"); u.Why = L.T("This screen shows less than 1920 × 1080. A bigger, sharper one makes everything you do nicer, and it lasts longer than any other part."); }
            else if (use == "games" && hz > 1 && hz < 100 && CardI >= 60) { u.Worth = Worth.Maybe; u.Short = L.T("Your graphics card can show more than this"); u.Why = L.F("Your graphics card can draw more pictures than this screen shows ({0} a second). A faster screen makes every movement smoother.", hz); }
            else if (use == "work" && px <= hd) { u.Worth = Worth.Maybe; u.Short = L.T("More room helps with this work"); u.Why = L.T("With more pixels you see more of a photo or a timeline at once, and text is sharper. A second screen beside this one helps as much."); }
            else { u.Short = L.T("Good for what you do"); u.Why = L.T("This screen suits what you do. A second one beside it is worth a thought when you often work with two windows."); }
            if (Laptop && u.Worth != Worth.Fine) u.Why += " " + L.T("The laptop's own screen stays; you connect a bigger one when it's on the desk.");
            Action<string, string, string, bool, int, int> add = (title, gain, q, pick, lines, rate) => { if (lines * lines * 16L / 9 > px * 1.1 || rate > hz * 1.3 && lines * lines * 16L / 9 > px * 0.9) u.Offers.Add(new Offer { Title = L.T(title), Gain = L.T(gain), Query = q, Buy = new[] { q }, Fit = L.T("Fits"), FitSev = Sev.Good, Pick = pick && u.Worth != Worth.Fine, Check = { L.T(q.Contains("4K") && q.Contains("144") ? "Use DisplayPort or HDMI 2.1, and the cable from the box." : "Check which sockets your PC and the screen have in common: DisplayPort, HDMI or USB-C.") } }); };
            if (use == "games" && CardI >= 60)
            {
                if (CardI < 170) add("24 to 25 inches, 1920 × 1080, 144 Hz or more", "Smooth, and light work for your graphics card, so games stay fast.", "24 inch 1080p 144Hz monitor", CardI < 130, 1080, 144);
                if (CardI >= 110) add("27 inches, 2560 × 1440, 144 Hz or more", "Sharper and smoother. The best balance for a card like yours.", "27 inch 1440p 144Hz monitor", CardI >= 130 && CardI < 260, 1440, 144);
                if (CardI >= 210) add("27 to 32 inches, 3840 × 2160 (4K), 144 Hz or more", "The sharpest picture. In the heaviest games you'd use DLSS or FSR.", "32 inch 4K 144Hz monitor", CardI >= 260, 2160, 144);
            }
            else
            {
                add("24 to 27 inches, 1920 × 1080, 100 Hz", "A simple, good screen for daily use.", "27 inch 1080p 100Hz IPS monitor", use == "everyday", 1080, 100);
                add("27 inches, 2560 × 1440", "Room for two windows side by side, and sharper text.", "27 inch 1440p IPS monitor", false, 1440, 60);
                if (CardI >= 5 || Cpu.Core >= 95) add("27 to 32 inches, 3840 × 2160 (4K)", "Text as sharp as in print, and much more of a photo or a timeline in view.", "27 inch 4K IPS monitor", use == "work", 2160, 60);
            }
            // The exact models for each kind, the cheapest first; a click looks one up.
            foreach (var o in u.Offers) { int lines = o.Query.Contains("4K") ? 2160 : o.Query.Contains("1440p") ? 1440 : 1080; bool fast = o.Query.Contains("144Hz"); var m = p.ScreenModels.Where(x => x.H == lines && x.W < x.H * 2 && x.Usd != null && (lines == 2160 || x.Inch < 29) && (fast ? x.Hz >= 144 : !x.Oled)).OrderBy(x => x.Usd.Lo).Take(fast ? 5 : 3).Select(x => x.Name).ToArray(); if (m.Length > 0) { o.Names = m; o.Query = null; } }
            if (p.ScreenModels.Count > 0 && u.Do == null) { u.Do = "pick-screen"; u.DoText = "Pick a screen"; } return u;
        }

        Upgrade Battery()
        {
            var b = f.Batteries.Where(x => x.Percent > 0).OrderBy(x => x.Percent).First();
            var u = new Upgrade { Key = "battery", Part = "Battery", Have = L.F("holds {0}% of the charge it held when new", b.Percent), Worth = b.Percent < 60 ? Worth.Good : b.Percent < 80 ? Worth.Maybe : Worth.Fine, Score = 80 };
            u.Short = L.T(b.Percent < 60 ? "Worn: a new one lasts much longer" : b.Percent < 80 ? "Getting older" : "Still good");
            u.Why = b.Percent >= 80 ? L.T("The battery is in good shape. It stays that way longer if it isn't always at 100%: many laptops have a setting to stop at 80%.") : L.T("Every battery holds less over the years. A new one brings back the hours the laptop had at the start.");
            if (b.Percent >= 80) return u;
            string model = Brand != null ? Nice(Brand) : ThisPc.Clean(f.Model);
            u.Offers.Add(new Offer
            {
                Title = L.F("Battery for {0}", model), Query = model + " battery replacement", Fit = L.T("Look up your model first"), FitSev = Sev.Info, Pick = true, Gain = L.F("About {0} times as long without a plug as now.", (100.0 / b.Percent).ToString("0.0", L.Culture)),
                Check = { L.T("Take the original or a known brand. Cheap copies can swell or catch fire."), L.T("In many laptops it's screwed in under the bottom cover. A repair shop changes it quickly.") }
            });
            return u;
        }

        // ---- As text, for the clipboard ----

        public static string WorthName(Worth w)
        {
            switch (w) { case Worth.Free: return "Free"; case Worth.Best: return "Best upgrade"; case Worth.Good: return "Worth it"; case Worth.Maybe: return "Optional"; case Worth.Fine: return "Fine as it is"; case Worth.Look: return "Look yourself"; default: return "No upgrade here"; }
        }

        public static string Text(List<Upgrade> l, PartList p, string use)
        {
            var sb = new StringBuilder();
            sb.AppendLine(L.F("What can I upgrade in this PC? (from Cantos PC Tuner {0}, parts list of {1})", Updater.CurrentText, p.Date.ToString("d", L.Culture)));
            sb.AppendLine(L.F("Used for: {0}", L.T(UseName(use)))); sb.AppendLine(Summary(l));
            foreach (var u in l)
            {
                sb.AppendLine(); sb.AppendLine(L.T(u.Part) + ": " + L.T(WorthName(u.Worth)) + ". " + u.Short); if (u.Have.Length > 0) sb.AppendLine("  " + L.F("Now: {0}", u.Have));
                foreach (var o in u.Offers) sb.AppendLine("  - " + o.Title + (o.Names != null && o.Names.Length > 0 && !o.Title.Contains(o.Names[0]) ? " (" + string.Join(", ", o.Names) + ")" : "") + ": " + o.Fit + ". " + (Pace.Line(o.Speeds).Length > 0 ? L.F("This PC gets about this much faster: {0}.", Pace.Line(o.Speeds)) + " " : "") + o.Gain + (o.Price == null ? "" : " " + o.Price + "."));
            }
            sb.AppendLine(); sb.AppendLine(L.T(Small_));
            return sb.ToString();
        }

        internal const string Small_ = "Worked out from what Windows knows about this PC and what you filled in under My parts. Windows can't see the room in the case, the power supply or which slots are free, so look inside before you buy, and buy where you can return it. How much faster is a rough guess.";
    }
}
