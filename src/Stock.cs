using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace PCTuner
{
    class Main { public string Name, Ddr; public BoardKind Kind; public Cost Usd; }   // a motherboard that's sold, by its own name

    // One line of a list to pick from. Buy: the words for the shopping list. Part: what they mean. Null: nothing new.
    class PartChoice { public string Text, Buy; public Found Part; public Cost Usd; public override string ToString() { return Text; } }

    partial class PartList
    {
        // Three tables that older versions don't read: more processors, motherboards by name, and what Windows costs.
        public List<Chip> Chips = new List<Chip>(); public List<Main> Mains = new List<Main>(); public Cost WindowsUsd;

        void ReadNew(Dictionary<string, object> d)
        {
            foreach (var o in Rows(d, "chips"))
            {
                var c = new Chip { Name = Say(o, "n"), Socket = Say(o, "s"), Gen = Say(o, "g"), P = Num(o, "p", 0, 512), E = Num(o, "e", 0, 512), T = Num(o, "t", 0, 1024), W = Num(o, "w", 0, 1000), Core = Num(o, "core", 0, 2000), X3d = Yes(o, "x3d"), Usd = Usd(Of(o, "usd")) };
                if (c.Name != null && c.Socket != null && c.Gen != null && c.P > 0 && c.T >= c.Cores && c.W > 0 && c.Core > 0 && !Cpus.Any(q => q.Name == c.Name)) Chips.Add(c);
            }
            foreach (var o in Rows(d, "mains")) { var m = new Main { Name = Say(o, "n"), Ddr = Say(o, "ddr"), Usd = Usd(Of(o, "usd")), Kind = Boards.FirstOrDefault(b => b.Name == Say(o, "chip")) }; if (m.Name != null && m.Kind != null && m.Kind.Ddr.Contains(m.Ddr) && BoardIn(m.Name) == m.Kind) Mains.Add(m); }
            foreach (var b in Bundles) { var k = BoardIn(b.Board); if (k != null && !Mains.Any(m => m.Name == b.Board)) Mains.Add(new Main { Name = b.Board, Ddr = b.Ddr, Usd = b.Usd, Kind = k }); }
            var win = Of(d, "windows") as Dictionary<string, object>; if (win != null) WindowsUsd = Usd(Of(win, "usd"));
        }

        // Every processor that's sold new.
        public IEnumerable<Chip> Sold { get { return Cpus.Where(c => !c.Used).Concat(Chips); } }
        public IEnumerable<Chip> Everyone { get { return Cpus.Concat(Chips); } }

        internal static string MainWords(Main m) { return m.Name + " motherboard" + (m.Name.EndsWith(m.Ddr, StringComparison.OrdinalIgnoreCase) ? "" : " " + m.Ddr); }
        internal static string SsdWords(Ssd s, int gb) { return s.Name + (s.Kind == "nvme" ? " NVMe SSD " : " SATA SSD ") + Adviser.Tb(gb); }
        internal static string KitWords(int sticks, int each, string ddr, bool lap) { return sticks + " x " + each + " GB " + ddr + " RAM" + (lap ? " SO-DIMM" : ""); }
        internal static string CardWords(Card c) { return Adviser.Maker(c) + c.Name + " " + c.Gb + " GB"; }
        internal static string CoolerWords(string name) { return name + " CPU cooler"; }
        internal static string ChipWords(Chip c) { return (c.Name.StartsWith("Ryzen", StringComparison.Ordinal) ? "AMD " : "Intel ") + c.Name; }

        internal PartChoice Choice(string buy, Cost usd, string more = null, string name = null) { return new PartChoice { Buy = buy, Part = Part(buy), Usd = usd, Text = (name ?? buy) + (more != null ? " (" + more + ")" : "") + (usd != null && Priced ? ": " + usd.Range : "") }; }
    }

    partial class Adviser
    {
        internal bool Lap { get { return f.Ram.Any(r => r.Form == 12) || !f.Ram.Any(r => r.Form == 8) && Fixed; } }
        internal bool OwnCard { get { return ownCard; } }
        internal string OwnCardName { get { return ownCard ? CardName : null; } }
        internal PcFacts Facts { get { return f; } }
        internal static readonly string[] Picks = { "processor", "board", "graphics", "memory", "drives", "power", "cooler" };

        // What this PC has, for the line "Keep: …".
        internal string Has_(string k)
        {
            switch (k)
            {
                case "processor": return Short(f.Cpu ?? ""); case "board": return Board != null ? Board.Name : ThisPc.Clean(f.Board ?? ""); case "graphics": return CardName ?? "";
                case "memory": { double gb = f.Ram.Sum(r => r.Bytes) / GiB; if (gb <= 0) gb = f.RamVisible / GiB; return gb <= 0 ? "" : Math.Round(gb).ToString("0", CultureInfo.InvariantCulture) + " GB" + (Ddr != null ? " " + Ddr : ""); }
                case "drives": { var d = WindowsDrive; return d == null ? "" : ThisPc.Clean(d.Name) + (d.Media == 3 ? " (" + L.T("hard disk") + ")" : ""); }
                case "power": return Supply != null ? (Supply.Bare ? L.F("{0} watts", Own) : Supply.Name) : "";
                default: return f.Mine == null ? "" : f.Mine.Cooler != null ? f.Mine.Cooler.Name : f.Mine["coolerName"].Length > 0 ? f.Mine["coolerName"] : f.Mine["cooler"].Length > 0 ? L.T(MyParts.CoolerName(f.Mine["cooler"])) : "";
            }
        }

        // The parts on sale that could go in, those that fit as the PC is now first. Empty: that part can't be changed in this PC.
        internal List<PartChoice> Stock(string k)
        {
            var l = new List<PartChoice>(); if (Fixed && k != "memory" && k != "drives") return l;
            switch (k)
            {
                case "processor":
                    foreach (var c in p.Everyone.Where(c => !c.Used || c.Socket == Cpu.Socket).Select(c => new { c, fits = Board != null ? Goes(c, Board) != null : c.Socket == Cpu.Socket }).OrderBy(x => x.fits ? 0 : 1).ThenBy(x => x.c.Socket != "AM5" && x.c.Socket != "LGA1851").ThenBy(x => Measure(x.c)))
                        l.Add(p.Choice(PartList.ChipWords(c.c), c.c.Usd, c.fits ? L.T("fits your board") : L.F("needs a board with {0}", Sock(c.c.Socket))));
                    break;
                case "board": if (Brand == null) foreach (var m in p.Mains.OrderBy(m => m.Kind.Socket == Cpu.Socket ? 0 : 1).ThenBy(m => m.Kind.Socket).ThenBy(m => m.Usd == null ? 9999 : m.Usd.Lo)) l.Add(p.Choice(PartList.MainWords(m), m.Usd, m.Kind.Socket.Replace("-2", "") + ", " + m.Ddr, m.Name)); break;
                case "graphics": foreach (var c in p.Cards.Where(c => (c.Use != null || c.Usd != null) && (!Small || c.Slot)).OrderBy(c => c.I)) l.Add(p.Choice(PartList.CardWords(c), c.Usd)); break;
                case "memory":
                    if (Ddr != null && Ddr.StartsWith("LP")) break; bool lap = Lap; int slots = Math.Max(f.Slots, f.Ram.Count);
                    foreach (var q in p.Kits.Where(q => q.Form == (lap ? "laptop" : "desktop") && (!Fixed || q.Ddr == Ddr)).OrderBy(q => q.Ddr == Ddr ? 0 : 1).ThenBy(q => q.Ddr).ThenBy(q => q.Gb)) { int n = slots == 1 && q.Ddr == Ddr ? 1 : 2; l.Add(p.Choice(PartList.KitWords(n, q.Gb / n, q.Ddr, lap), q.Usd, null, n + " x " + q.Gb / n + " GB " + q.Ddr)); }
                    break;
                case "drives": foreach (var s in p.Ssds.Where(s => s.Kind == "sata" || Pcie > 0 || Board == null).OrderBy(s => s.Kind == "nvme" ? 0 : 1)) foreach (var z in (s.Usd ?? new Dictionary<int, Cost>()).OrderBy(z => z.Key)) l.Add(p.Choice(PartList.SsdWords(s, z.Key), z.Value)); break;
                case "power": if (Brand == null) foreach (var x in p.Psus.SelectMany(s => s.W.Select(w => new { n = s.At(w), w, c = s.Usd != null && s.Usd.ContainsKey(w) ? s.Usd[w] : null })).OrderBy(x => x.w).ThenBy(x => x.c == null ? 9999 : x.c.Lo)) l.Add(p.Choice(x.n, x.c, L.F("{0} watts", x.w))); break;
                case "cooler": if (Brand == null) foreach (var c in p.CoolerModels.Where(c => c.Usd != null && (CoolerRoom == 0 || c.Mm <= CoolerRoom)).OrderBy(c => c.Usd.Lo)) l.Add(p.Choice(PartList.CoolerWords(c.Name), c.Usd, c.Mm > 0 ? L.F("{0} mm tall", c.Mm) : null, c.Name)); break;
            }
            return l.Where(x => x.Part != null && x.Part.Key == k).ToList();
        }

        // What else has to be bought so that these parts work together in this PC: a board for the processor, memory for the board, a
        // stronger power supply, a cooler. Only what's missing; what's on the list already stays.
        internal List<PartChoice> Missing(IEnumerable<Found> with)
        {
            var l = with.Where(x => x != null).ToList(); var add = new List<PartChoice>(); if (Fixed || Brand != null) return add; Action<PartChoice> put = c => { if (c != null && c.Part != null) { l.Add(c.Part); add.Add(c); } };
            var n = With(l);
            if (n.NewCpu != null && n.NewBoard == null && (Board != null ? Goes(n.Cpu, Board) == null || n.Cpu.W > Board.W : n.Cpu.Socket != Cpu.Socket)) put(BoardFor(n.Cpu, n.NewMemory != null ? n.NewMemory.Ddr : Ddr));
            else if (n.NewBoard != null && n.NewCpu == null && Goes(n.Cpu, n.Board) == null) { var c = p.Sold.Where(x => x.Usd != null && x.Usd.Hi <= 320 && Goes(x, n.Board) != null && x.W <= n.Board.W && (n.HasCard || !NoPicture(x))).OrderByDescending(Measure).FirstOrDefault(); if (c != null) put(p.Choice(PartList.ChipWords(c), c.Usd)); }
            n = With(l);
            if (n.NewBoard != null)
            {
                string[] takes = n.NewBoard.Ddr != null ? new[] { n.NewBoard.Ddr } : n.Board.Ddr;
                if (n.NewMemory == null && (n.Ddr == null || !takes.Contains(n.Ddr))) { int now = (int)Math.Round(RamWith(n)); var kit = p.Kits.Where(q => q.Form == "desktop" && takes.Contains(q.Ddr)).OrderBy(q => q.Gb < Math.Max(16, Math.Min(now, 64)) ? 1 : 0).ThenBy(q => q.Gb).FirstOrDefault(); if (kit != null) put(p.Choice(PartList.KitWords(2, kit.Gb / 2, kit.Ddr, false), kit.Usd)); }
            }
            n = With(l);
            if (n.NewPower == null && (n.NewCard != null || n.NewCpu != null && n.Cpu.W > Math.Max(65, Cpu.W) + 30) && !(n.HasCard && n.Card == null))
            {
                bool ok = Own > 0 ? Own >= Enough(n.Card, n.Cpu) : n.NewCard != null && Runs(n.Card) && n.Cpu.W <= Math.Max(65, Cpu.W) + 30; int need = Watts(n.Card, n.Cpu);
                if (!ok) put(PowerSold(need));
            }
            string socket = n.Board != null ? n.Board.Socket : n.Cpu.Socket;
            if (n.NewCooler == null && n.NewCpu != null && (Moved(socket) && n.Cpu.W > 0 && !BoxCooler(n.Cpu) || !Moved(socket) && n.Cpu.W > Math.Max(65, Cpu.W) && f.Mine != null && f.Mine.SmallCooler)) put(CoolerSold(n.Cpu, CoolerRoom));
            return add;
        }

        // The cooler of this PC has other clips than that socket.
        bool Moved(string socket) { return socket != null && Cpu.Socket != null && socket != Cpu.Socket && !clips.Any(g => g.Split(' ').Contains(Sock(socket).Replace("LGA", "")) && g.Split(' ').Contains(Sock(Cpu.Socket).Replace("LGA", ""))); }

        // Whether a cooler comes in the box: with the simpler ones it does, with K, X and X3D it doesn't.
        internal static bool BoxCooler(Chip c) { return c.W <= 65 && !Regex.IsMatch(c.Name, @"\d(?:K|KF|X|XT|X3D)$|Plus$"); }

        internal PartChoice BoardFor(Chip c, string ddr) { var m = p.Mains.Where(x => x.Usd != null && Goes(c, x.Kind) != null && c.W <= x.Kind.W).OrderBy(x => x.Ddr == ddr ? 0 : 1).ThenBy(x => Goes(c, x.Kind) == "*" ? 1 : 0).ThenBy(x => x.Usd.Hi).FirstOrDefault(); return m == null ? null : p.Choice(PartList.MainWords(m), m.Usd, null, m.Name); }
        internal PartChoice PowerSold(int need) { return PowerSold(p, need); }
        internal static PartChoice PowerSold(PartList p, int need) { var x = p.Psus.Where(s => s.Usd != null).SelectMany(s => s.Usd.Where(u => u.Key >= need && s.W.Contains(u.Key)).Select(u => new { n = s.At(u.Key), w = u.Key, c = u.Value })).OrderBy(q => q.w > need + 250 ? 1 : 0).ThenBy(q => q.c.Hi).ThenByDescending(q => q.w).FirstOrDefault(); return x == null ? null : p.Choice(x.n, x.c); }
        internal PartChoice CoolerSold(Chip c, int room) { return CoolerSold(p, c, room); }
        internal static PartChoice CoolerSold(PartList p, Chip c, int room) { var fit = p.CoolerModels.Where(x => x.Usd != null && x.Mm > 0 && (room == 0 || x.Mm <= room)).OrderBy(x => x.Usd.Hi).ToList(); var m = c.W > 90 || c.Cores > 10 ? fit.LastOrDefault() : fit.FirstOrDefault(); return m == null ? null : p.Choice(PartList.CoolerWords(m.Name), m.Usd, null, m.Name); }
    }
}
