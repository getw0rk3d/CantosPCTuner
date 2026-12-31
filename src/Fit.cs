using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PCTuner
{
    // Whether a part that somebody found (Found.cs) fits this PC, and whether the parts on the shopping list go together.
    // The same rules as the advice in Upgrade.cs. A part is judged together with the others on the list: with a new board,
    // the processor and the memory have to fit that one.
    partial class Adviser
    {
        // This PC with the parts of the list in it.
        internal class Plan
        {
            public Chip Cpu; public BoardKind Board; public string Ddr; public Found NewCpu, NewBoard, NewMemory, NewCard, NewPower, NewCooler;
            public Card Card; public double CardI; public bool HasCard;
        }

        internal Plan With(IEnumerable<Found> list)
        {
            var l = list.ToList(); Func<string, Func<Found, bool>, Found> first = (k, ok) => l.FirstOrDefault(x => x.Key == k && ok(x));
            var n = new Plan { NewCpu = first("processor", x => x.Chip != null && !x.Chip.Mobile && x.Chip.Socket != null), NewBoard = first("board", x => x.Board != null), NewMemory = first("memory", x => x.Ddr != null && !x.Server), NewCard = first("graphics", x => x.Card != null && !x.Laptop), NewPower = first("power", x => x.Watts > 0), NewCooler = first("cooler", x => true) };
            if (Fixed || Brand != null) n.NewBoard = null; if (Fixed) n.NewCpu = n.NewCard = n.NewPower = null;   // those can't go in, so they change nothing for the others
            n.Cpu = n.NewCpu != null ? n.NewCpu.Chip : Cpu; n.Board = n.NewBoard != null ? n.NewBoard.Board : Board;
            n.Ddr = n.NewMemory != null ? n.NewMemory.Ddr : Ddr;
            n.Card = n.NewCard != null ? n.NewCard.Card : ownCard ? Card : null; n.CardI = n.NewCard != null ? n.NewCard.Card.I : CardI; n.HasCard = n.NewCard != null || ownCard;
            return n;
        }

        static string Sock(string s) { return (s ?? "?").Replace("-2", ""); }
        static Offer Say(Found x, Sev sev, string fit, string why) { return new Offer { Title = x.Name, Query = x.Text, Buy = new[] { x.Text }, Fit = L.T(fit), FitSev = sev, Why = why, Gain = "" }; }
        static Offer No(Found x, string why) { return Say(x, Sev.Bad, "Doesn't fit this PC", why); }

        internal const string Sockets = "Check which sockets your PC and the screen have in common: DisplayPort, HDMI or USB-C.";
        internal Offer One(Found x, string words) { return x == null ? null : For(x, With(new[] { x }), words); }
        internal Offer For(Found x, Plan n, string words = null) { var o = ForPart(x, n); o.Speeds = Shown(o, new[] { x }); if (o.FitSev != Sev.Bad) { var c = p.Price(x, words ?? x.Text); if (c != null) o.Price = Cost.Big(c.Range) + " (" + L.F("new, {0}", p.PriceDay) + ")"; } return o; }

        Offer ForPart(Found x, Plan n)
        {
            switch (x.Key)
            {
                case "graphics": return ForCard(x, n);
                case "processor": return ForChip(x, n);
                case "board": return ForBoard(x, n);
                case "memory": return ForMemory(x, n);
                case "drives": return ForDrive(x);
                case "power": return ForPower(x, n);
                case "wifi": return ForWifi(x);
                case "cooler": return ForCooler(x, n);
                case "case": return ForCase(x, n);
                case "screen": return ForScreen(x, n);
                default: return ForBattery(x);
            }
        }

        Offer ForCard(Found x, Plan n)
        {
            if (Fixed) return No(x, L.T("In a laptop, an all-in-one or a mini PC the graphics chip is part of the board, so it can't be changed."));
            if (x.Laptop) return No(x, L.T("That's the version for laptops. It's soldered into the laptop and isn't sold as a card, so the ad is for a whole laptop or it's wrong."));
            if (x.Card == null) return Say(x, Sev.Info, "Can't be compared", L.T("This graphics card isn't in the parts list, so it can't be compared. It's probably an old one or one for professional work."));
            var c = x.Card; var o = CardOffer(c, n.Cpu, n.NewPower == null ? 0 : n.NewPower.Watts); o.Title = x.Name; o.Query = x.Text; o.Buy = new[] { x.Text };
            if (use == "everyday") o.Gain += " " + L.T("For websites, video and office work you wouldn't notice it.");
            if (x.TwoKinds != null && Card != null) o.Gain = o.Gain.Replace(L.F("It has {0} GB of memory of its own; yours has {1}.", c.Gb, Card.Gb), "").Replace("  ", " ").Trim();
            if (x.TwoKinds != null) o.Check.Insert(0, L.F("It's sold with different amounts of memory ({0}). Ask which one this is: the one with more lasts longer.", x.TwoKinds));
            if (x.OtherGb) o.Check.Insert(0, L.F("The parts list only knows this card with {0} GB, so this version can be a bit slower or faster.", c.Gb));
            if (Small && !c.Slot) { o.Fit = L.T("Too big for this PC"); o.FitSev = Sev.Bad; o.Why = L.T("This is a small case: only a few low cards fit in it, and this isn't one of them."); }
            else if (c.Rebar && !Rebar && n.NewBoard == null) { o.Fit = L.T("Much slower in this PC"); o.FitSev = Sev.Warn; o.Why = L.T("Intel's cards need a function called Resizable BAR, and this PC doesn't seem to have it. Without it they lose a lot of their speed."); o.Check.Remove(L.T("Turn on Resizable BAR in the BIOS, otherwise it's much slower.")); }
            else if (f.Uefi == false) o.Why = L.T("Careful: Windows starts the old way here (legacy BIOS). New cards are made for UEFI and may show no picture. Search for your board's name with the card's name first.");
            else if (Brand != null) o.Why = L.T("This is a brand PC: many have a small power supply with plugs of their own, and little room. Search for its model with “graphics card upgrade” first.");
            if (o.FitSev == Sev.Good && CardName != null && !unknownCard && c.I < Math.Max(CardI, 1) * 1.1) { o.Fit = L.T("Fits, but it isn't faster"); o.FitSev = Sev.Info; }
            if (o.FitSev == Sev.Bad) o.Check.Clear();
            if (o.FitSev == Sev.Good && Brand != null) { o.Fit = L.T("Look up your model first"); o.FitSev = Sev.Info; }
            return o;
        }

        // What another processor changes here, also when it's no faster.
        string ChipGain(Chip c)
        {
            if (Cpu.Core <= 0 || c.Core <= 0) return "";
            string s = Faster(c); double r = Measure(c) / Measure(Cpu), all = Math.Min(c.Game / Cpu.Game, Math.Min(c.Work / Cpu.Work, c.Core / Cpu.Core));
            if (s.Length == 0) s = r < 0.93 ? L.F("Slower than the {0} you have.", Short(Cpu.Name)) : L.F("About as fast as the {0} you have, so you wouldn't notice it.", Short(Cpu.Name));
            else if (all < 0.9) s += " " + L.T("In other things it's slower than what you have.");
            if (c.Win11 == true && Cpu.Win11 == false) s += " " + L.T("It's on Microsoft's list for Windows 11; the one you have isn't.");
            return s;
        }

        // Does this processor go into this board? "" yes, "*" after a BIOS update, "?" not known, null no.
        internal static string Goes(Chip c, BoardKind b) { return c.Gen != null && b.Fits.Contains(c.Gen) ? "" : c.Gen != null && b.Fits.Contains(c.Gen + "*") ? "*" : null; }

        Offer ForChip(Found x, Plan n)
        {
            var c = x.Chip;
            if (Fixed) return No(x, L.T("In a laptop, an all-in-one or a mini PC the processor is soldered or made for that model, so it can't be changed."));
            if (c == null) return Say(x, Sev.Info, "Which one exactly?", L.T("The ad doesn't give the whole name. Ask for it (like Core i5-12400 or Ryzen 5 5600): the number says how fast it is and which board it needs."));
            if (c.Mobile) return No(x, L.T("That's a processor for laptops. It's soldered into the laptop and isn't sold by itself, so the ad is for a whole laptop or it's wrong."));
            bool other = c.Socket == "X" || c.Socket == "TR" || c.Socket == "old" || Regex.IsMatch(x.Name, "Xeon");
            if (other && c.Socket != Cpu.Socket) return No(x, L.T(c.Socket == "old" ? "It's from before 2012 and needs a board from that time. It's slower than nearly everything sold today." : "It's made for workstations and servers and needs a special board."));
            if (c.Socket == null || c.Core <= 0 || c.Gen == null) return Say(x, Sev.Info, "Can't be compared", L.T("This processor isn't in the parts list, so it can't be compared. The board's own support list says which processors fit."));
            if (n.NewBoard == null && Cpu.Core > 0 && Short(Cpu.Name).Equals(c.Name, StringComparison.OrdinalIgnoreCase)) return Say(x, Sev.Info, "You already have this one", L.T("It's the same processor as the one in this PC."));
            string sock = n.Board != null ? n.Board.Socket : Cpu.Socket, gain = ChipGain(c); bool mine = n.NewBoard == null;
            if (sock == null || n.Board == null && Cpu.Core <= 0) { var q = Say(x, Sev.Info, "Check your board's list", L.F("It needs a board with socket {0}. Windows doesn't say which socket this PC has.", Sock(c.Socket))); q.Gain = gain; return q; }
            string board = n.Board == null ? "" : n.Board.Name;
            if (c.Socket != sock)
            {
                string why = Sock(c.Socket) == Sock(sock) ? L.F("The socket has the same name ({0}), but it's another version: this processor doesn't start in {1}.", Sock(sock), mine ? L.T("your board") : board)
                           : mine ? L.F("It needs a board with socket {0}; yours has {1}.", Sock(c.Socket), Sock(sock)) : L.F("It needs a board with socket {0}; the new {1} has {2}.", Sock(c.Socket), board, Sock(sock));
                bool new5 = !p.Boards.Any(b => b.Socket == c.Socket && Ddr != null && b.Ddr.Contains(Ddr)) && Ddr != null;
                if (mine && Brand == null) why += " " + (new5 ? L.F("You'd have to buy a board and other memory with it: {0} doesn't fit those boards.", Ddr) : L.T("You'd have to buy a board with it."));
                var o = mine ? No(x, why) : Say(x, Sev.Bad, "Doesn't fit the new board", why); o.Gain = gain; return o;
            }
            string how = n.Board == null ? (c.Gen == Cpu.Gen ? "" : "?") : Goes(c, n.Board);
            if (how == null) { var o = mine ? No(x, L.F("The socket is the same ({0}), but a {1} board doesn't know this generation of processors, so the PC wouldn't start.", Sock(sock), board)) : Say(x, Sev.Bad, "Doesn't fit the new board", L.F("The socket is the same ({0}), but a {1} board doesn't know this generation of processors, so the PC wouldn't start.", Sock(sock), board)); o.Gain = gain; return o; }
            if (Brand != null && mine) how = "?";
            if (how == "*" && mine && c.Gen == Cpu.Gen && f.BiosDate.HasValue && f.BiosDate.Value.Year >= 2024) how = "";
            var r = ChipOffer(c, mine ? how : "", n.HasCard, true); if (!mine && how == "*" && r.FitSev == Sev.Good) { r.Fit = L.T("Fits after a BIOS update"); r.FitSev = Sev.Info; } r.Title = x.Name; r.Query = x.Text; r.Buy = new[] { x.Text }; r.Gain = gain;
            if (n.Board != null && c.W > n.Board.W) { r.Fit = L.T("Too much for this board"); r.FitSev = Sev.Warn; r.Why = L.F("It fits in the socket, but it takes more power than most {0} boards are made for. Look for it in the board maker's list, or take one without a K or X in its name.", board); }
            else if (Brand != null && mine) r.Why = L.F("The socket is right ({0}), but in a brand PC that's not enough.", Sock(sock));
            else r.Why = mine ? (n.Board != null ? L.F("Your board ({0}, socket {1}) takes it. The board maker's own list has the last word.", board, Sock(sock)) : L.F("It has the same socket ({0}) as yours, but Windows doesn't say which board this is. Look at the maker's list first.", Sock(sock))) : L.F("It fits the new {0} board.", board);
            if (r.FitSev == Sev.Good && Cpu.Core > 0 && Faster(c).Length == 0) { r.Fit = L.T("Fits, but it isn't faster"); r.FitSev = Sev.Info; }
            return r;
        }

        Offer ForBoard(Found x, Plan n)
        {
            var b = x.Board;
            if (Fixed) return No(x, L.T("The board of a laptop, an all-in-one or a mini PC is made for that model only."));
            if (Brand != null) return No(x, L.T("In a brand PC the board, the case and the power supply are made for each other, so a normal board doesn't fit."));
            if (b == null) return Say(x, Sev.Info, "Which one exactly?", L.T("The ad doesn't say which kind of board it is. Look for a letter with three numbers, like B550 or Z790: it says which processors and memory fit."));
            bool mine = n.NewCpu == null; var c = n.Cpu; string who = Short(c.Name); string how = c.Socket == b.Socket ? Goes(c, b) : null; Offer o;
            if (c.Core <= 0 || c.Socket == null) o = Say(x, Sev.Info, "Check the board maker's list", L.F("It takes processors with socket {0}. The processor in this PC isn't in the parts list, so look it up in the board maker's list.", Sock(b.Socket)));
            else if (how == null)
            {
                o = Say(x, Sev.Bad, mine ? "Doesn't fit your processor" : "Doesn't fit the new processor", c.Socket == b.Socket ? L.F("The socket is the same ({0}), but this board doesn't know the {1}, so the PC wouldn't start.", Sock(b.Socket), who)
                    : Sock(c.Socket) == Sock(b.Socket) ? L.F("The socket has the same name ({0}), but it's another version: the {1} doesn't start in this board.", Sock(b.Socket), who) : L.F("This board has socket {0}; the {1} needs {2}. You'd have to buy a processor with it.", Sock(b.Socket), who, Sock(c.Socket)));
            }
            else o = Say(x, how == "*" ? Sev.Info : Sev.Good, how == "*" ? "Fits after a BIOS update" : mine ? "Fits your processor" : "Fits the new processor", L.F("The {0} goes into this board (socket {1}).", who, Sock(b.Socket)));
            string ram = n.Ddr != null && !n.Ddr.StartsWith("LP") ? n.Ddr : null;
            if (ram != null && x.Ddr != null && x.Ddr != ram || ram != null && !b.Ddr.Contains(ram))
            {
                if (o.FitSev < Sev.Warn) { o.Fit = L.T("Needs new memory too"); o.FitSev = Sev.Warn; }
                o.Check.Add(L.F("It takes {0} memory. What you have ({1}) doesn't fit, so count that in.", x.Ddr ?? string.Join("/", b.Ddr), ram));
            }
            else if (x.Ddr == null) o.Check.Add(ram == null ? L.F("It's sold in two versions, for {0}. Take the one for the memory you'll use.", string.Join(L.T(" and for "), b.Ddr)) : L.F("It's sold in two versions, for {0}. Yours has to be the one for {1}.", string.Join(L.T(" and for "), b.Ddr), ram));
            else if (ram != null) o.Check.Add(n.NewMemory != null ? L.F("The new {0} memory fits it.", ram) : L.F("Your {0} memory goes over to it, which saves a lot of money.", ram));
            o.Gain = mine ? L.T("A board by itself doesn't make a PC faster. You only change it for a processor or memory that doesn't fit the present one.") : L.T("The speed comes from the new processor; the board only has to fit it.");
            if (how == "*") o.Check.Add(L.T("Ask which BIOS version is on it. With an old one the PC stays dark until it's updated, and some boards can't be updated without an older processor."));
            if (b.Socket != Cpu.Socket) o.Check.Add(L.T("Check whether your cooler fits the new socket."));
            o.Check.Add(L.T("Measure your case: a full-size (ATX) board doesn't fit in one made for small boards (micro-ATX or Mini-ITX)."));
            o.Check.Add(L.T("Used: ask for a clear picture of the processor's socket. Bent pins are the most common reason why a cheap board doesn't work."));
            return o;
        }

        // How much memory the PC has with this kit in it: beside what's there when there's room and they go together, otherwise in its place.
        internal int GbWith(Found x, bool fresh, out bool beside)
        {
            int have = (int)Math.Round((f.Ram.Sum(r => r.Bytes) > 0 ? f.Ram.Sum(r => r.Bytes) : f.RamVisible) / GiB), count = f.Ram.Count, free = Math.Max(f.Slots, count) - count, k = Math.Max(1, x.Sticks), pack = k * x.Gb;
            bool keep = !fresh && count > 0 && free >= k, same = keep && f.Ram.All(r => Math.Abs(r.Bytes / GiB - x.Gb) < 0.6); beside = keep && (k == 1 || same || pack <= have) && !(x.Ddr == "DDR5" && count + k > 2 && pack > have);
            return beside ? have + pack : pack;
        }

        Offer ForMemory(Found x, Plan n)
        {
            if (x.Soldered) return No(x, L.T("LPDDR memory is soldered to a board and isn't sold as a stick, so the ad is for a whole PC or it's wrong."));
            if (Ddr != null && Ddr.StartsWith("LP") && n.NewBoard == null) return No(x, L.F("The memory in this PC ({0}) is soldered to the board, so it can't be changed.", Ddr));
            bool lap = f.Ram.Any(r => r.Form == 12) || !f.Ram.Any(r => r.Form == 8) && Fixed, fresh = n.NewBoard != null;
            if (x.Server && !Regex.IsMatch(Cpu.Name ?? "", "Xeon|EPYC|Threadripper")) return No(x, L.T("This is memory for servers (ECC registered). It's often cheap, because normal PCs don't start with it."));
            if (x.Laptop && !lap) return No(x, L.T("This is the short kind for laptops (SO-DIMM). A desktop board has longer slots."));
            if (x.Desktop && lap) return No(x, L.T("This is the long kind for desktops. This PC takes the short one (SO-DIMM)."));
            string[] takes = fresh ? (n.NewBoard.Ddr != null ? new[] { n.NewBoard.Ddr } : n.NewBoard.Board.Ddr) : stickKnown ? new[] { Ddr } : null;
            if (takes == null) return Say(x, Sev.Info, "Check your board first", L.T("Windows doesn't say which kind of memory is in this PC, so look it up by its model before you buy."));
            if (x.Ddr == null) return Say(x, Sev.Info, "Which one exactly?", L.F("The ad doesn't say which kind it is. This PC needs {0}; another kind doesn't go into the slot.", string.Join("/", takes)));
            if (!takes.Contains(x.Ddr)) return fresh ? Say(x, Sev.Bad, "Doesn't fit the new board", L.F("That board takes {0} and this is {1}. The notch is in another place, so it doesn't go into the slot.", string.Join("/", takes), x.Ddr)) : No(x, L.F("This PC takes {0} and this is {1}. The notch is in another place, so it doesn't go into the slot.", string.Join("/", takes), x.Ddr));

            int have = (int)Math.Round((f.Ram.Sum(r => r.Bytes) > 0 ? f.Ram.Sum(r => r.Bytes) : f.RamVisible) / GiB), count = f.Ram.Count, slots = fresh ? 4 : Math.Max(f.Slots, count), free = slots - count, k = Math.Max(1, x.Sticks), most = fresh ? n.NewBoard.Board.Stick : MaxStick;
            if (x.Gb == 0) { var q = Say(x, Sev.Info, "How much is it?", L.F("The kind is right ({0}), but the ad doesn't say how many GB it is.", x.Ddr)); return q; }
            if (x.Gb > most) return No(x, L.F("One stick has {0} GB, and this board takes up to {1} GB in each slot.", x.Gb, most));
            if (slots > 0 && k > slots) return No(x, L.F("It's {0} sticks, and this PC has {1} slots.", k, slots));
            bool beside; int all = GbWith(x, fresh, out beside);
            var o = Say(x, Fixed ? Sev.Info : Sev.Good, Fixed ? "Look up your model first" : fresh ? "Fits the new board" : "Fits", beside ? L.F("It goes into the free slots beside what's there now: {0} GB in all.", all) : fresh || count == 0 ? L.F("It gives {0} GB.", all) : L.F("It goes in place of what's there now: {0} GB instead of {1}.", all, have));
            if (all <= have) { o.Gain = all == have ? L.T("As much as you have now, so you wouldn't notice it.") : L.T("Less than you have now."); if (o.FitSev == Sev.Good) { o.Fit = L.T("Fits, but it isn't more"); o.FitSev = Sev.Info; } }
            else
            {
                var u = Memory(); int want = use == "games" ? 32 : use == "work" ? 64 : 16;
                o.Gain = u.Worth == Worth.Fine || have >= want ? L.T("You'd only notice it when this PC runs out of memory. Games and Windows don't get faster by it.") : use == "games" && all >= 24 ? L.F("{0} GB instead of {1}: fewer hitches in new games, with room for a browser and voice chat.", all, have)
                       : use == "work" && all >= 24 ? L.F("{0} GB instead of {1}: bigger projects stay in memory, so less waiting.", all, have) : L.F("{0} GB instead of {1}: many tabs and programs stay open without waiting.", all, have);
                if (count == 1 && slots >= 2 && (beside || k >= 2)) o.Gain += " " + L.T("Two sticks also work side by side, which gives games and built-in graphics more speed than one.");
            }
            if (x.Sticks == 0) o.Check.Add(L.F("Ask how many sticks it is. This was worked out for one stick of {0} GB; two work faster than one.", x.Gb));
            if (beside) o.Check.Add(L.T("Best is the same kind as what's in there now. Other sticks usually work beside it, sometimes at a lower speed."));
            if (beside && x.Ddr == "DDR5" && count + k > 2) o.Check.Add(L.T("With more than two sticks, DDR5 often runs a lot slower. For games, one pair with more GB is better."));
            if (!beside && !fresh && count > 0) o.Check.Add(L.T(k > 1 ? "Take the old sticks out: this is a matched pair, and mixing can make the PC unstable." : free < 1 ? "There's no free slot, so the old sticks have to come out. A pair of two is the better buy." : "Take the old sticks out: this kind of memory gets slow with more than two sticks."));
            if (Fixed) o.Check.Add(L.T("Search for your model with “memory upgrade” first. In some, part of the memory is soldered or the cover is hard to open."));
            else o.Check.Add(L.T("Afterwards, turn on its full speed in the BIOS (XMP or EXPO)."));
            if (lap && !x.Laptop) o.Check.Add(L.T("It has to be the short kind for laptops (SO-DIMM). Ask, because the ad doesn't say it."));
            else if (!lap && !x.Desktop && !x.Laptop) o.Check.Add(L.T("It has to be the long kind for desktops, not the short one for laptops (SO-DIMM)."));
            return o;
        }

        Offer ForDrive(Found x)
        {
            var inside = f.Drives.Where(d => d.Bus != "USB" && d.Bus != "SD").ToList(); var win = inside.FirstOrDefault(d => d.Windows) ?? (inside.Count == 1 ? inside[0] : null);
            bool hdd = win != null && win.Media == 3, nvme = win != null && win.Bus == "NVMe", plain = inside.Any(d => d.Bus == "SATA" || d.Bus == "ATA"), full = f.SizeC > 0 && (f.FreeC < f.SizeC * 0.1 || f.FreeC < 15 * GiB), old = Pcie == 0 && (Board != null || Fixed && Cpu.Core > 0) && !nvme; Offer o;
            string more = L.T(full ? "Room again for programs, games and Windows' own updates." : "More room. In speed you'd hardly notice a difference.");
            switch (x.Kind)
            {
                case "server": return No(x, L.T("This drive is made for servers and has a plug (SAS or U.2) that normal PCs don't have. That's why it's cheap."));
                case "usb":
                    o = Say(x, Sev.Good, "Fits every PC", L.T("It plugs into a USB port, so there's nothing to open.")); o.Gain = L.T("Good for backups, photos and films. For Windows and new games a drive inside the PC is better."); break;
                case "hdd":
                    o = Laptop && !x.Flat ? Say(x, Sev.Warn, "Usually doesn't fit in a laptop", L.T("Most hard disks are made for desktops (3.5 inches). A laptop takes at most a flat one of 2.5 inches, and many new ones not even that.")) : Say(x, Sev.Info, "Check for a free place", L.T("It needs a free 3.5-inch place in the case, a SATA cable and a power plug."));
                    o.Gain = L.T("A lot of room for little money, for photos, videos and backups. Too slow for Windows and new games."); break;
                case "ssd":
                    o = Say(x, Sev.Info, "Which one exactly?", L.T("Ask whether it's an NVMe one (a small strip that goes into an M.2 slot) or a SATA one (a flat box with a cable).") + " " + L.T(old ? "This PC only takes a SATA one." : "NVMe is the faster one, when this PC has a slot for it.")); o.Gain = hdd ? L.T("Windows starts in well under a minute, programs open almost at once, and the drive makes no sound.") : more; break;
                case "m2sata":
                    o = old ? No(x, L.T("It needs an M.2 slot, and this PC is too old to have one.")) : Say(x, Sev.Info, "Check the slot", L.T("It looks like an NVMe SSD, but it's the older SATA kind. Only some M.2 slots take it: the board's or laptop's manual says so. An NVMe one is the safer buy.")); o.Gain = hdd ? L.T("Windows starts in well under a minute, programs open almost at once, and the drive makes no sound.") : more; break;
                case "nvme":
                    if (old) { o = Say(x, Sev.Bad, "Doesn't fit this PC", L.T("It needs an M.2 slot for NVMe, and this PC is too old to have one. Take a SATA SSD: it feels nearly as fast.")); return o; }
                    if (!nvme && Slot2 == false) { o = Say(x, Sev.Bad, "No free slot for it", L.T("It needs a free M.2 slot, and you filled in that there's none. A SATA SSD feels nearly as fast.")); return o; }
                    o = nvme ? Say(x, Sev.Good, "Fits in place of the old one", L.T("Windows is on the same kind of SSD now, so there's a slot for it. For a second one, look for another free M.2 slot.")) : Slot2 == true ? Say(x, Sev.Good, "Fits", L.T("It goes into the free M.2 slot.")) : Say(x, Sev.Info, "Check for a free M.2 slot", L.T("Look for a free M.2 slot on the board first: a small flat connector with a screw, often under a metal cover. The board's manual shows how many there are."));
                    o.Gain = hdd ? L.T("Windows starts in well under a minute, programs open almost at once, and the drive makes no sound.") : full ? more : nvme ? L.T("More room. In speed you'd hardly notice a difference.") : L.T("Big files copy much faster. Windows and programs open a little quicker.");
                    if (Pcie > 0 && x.Pcie > Pcie) o.Check.Add(L.T("It's a newer version than the slots in this PC. It works, but not at its full speed, so a cheaper one is just as fast here."));
                    if (Laptop) o.Check.Add(L.T("Check the length: most laptops take 2280 (80 mm), some small ones only 2230 or 2242.")); break;
                default:
                    o = plain ? Say(x, Sev.Good, "Fits in place of the old one", L.T("There's a drive with the same plug in this PC now.") + (Laptop ? "" : " " + L.T("As a second one it needs a free SATA port and a power plug."))) : Laptop ? Say(x, Sev.Warn, "Probably doesn't fit", L.T("The drive in this laptop is a small one on the board. Most laptops like that have no room for a flat box with a cable.")) : Say(x, Sev.Info, "Check for a free place", L.T("It needs a SATA cable to the board and a plug from the power supply. A desktop case may need a small bracket for it."));
                    o.Gain = hdd ? L.T("Windows starts in well under a minute, programs open almost at once, and the drive makes no sound.") : more; break;
            }
            double used = (f.SizeC - f.FreeC) / 1e9;
            if (x.Gb > 0 && x.Kind != "usb" && f.SizeC > 0 && x.Gb < used * 1.1) o.Check.Add(L.F("It's too small to take the place of the Windows drive: {0} are in use there now.", Util.Size(f.SizeC - f.FreeC)));
            else if (x.Gb > 0 && x.Gb < 400 && x.Kind != "usb") o.Check.Add(L.T("Under 500 GB fills up fast. The bigger one often costs only a little more."));
            if (x.Kind != "usb") o.Check.Add(L.T("Used: ask for a picture of its health (the free program CrystalDiskInfo shows it). Under 90%, leave it."));
            o.Check.Add(L.T("New: compare the price with other shops. Drives that are far too cheap often hold much less than they say."));
            return o;
        }

        // Watts for this card and processor together: the card maker's number, or more when the processor takes a lot. Draw: what they take at most, with some room.
        internal static int Draw(Card c, Chip cpu)
        {
            double peak = cpu.W <= 0 ? 120 : cpu.W >= 125 && !(cpu.Socket ?? "").StartsWith("AM") ? cpu.W * 2 : cpu.W * 1.35;
            int sum = (int)Math.Ceiling(((c == null ? 0 : c.W) + peak + 75) / 0.9 / 50) * 50; return sum;
        }
        internal static int Watts(Card c, Chip cpu) { return Math.Max(c == null || c.Slot ? 300 : c.Psu, Draw(c, cpu)); }

        Offer ForPower(Found x, Plan n)
        {
            if (Fixed) return No(x, L.T("A laptop, an all-in-one or a mini PC has a power supply made for that model."));
            if (x.Watts == 0) return Say(x, Sev.Info, "How strong is it?", L.T("The ad doesn't say how many watts it delivers. Ask for a picture of the label."));
            string card = n.Card == null ? null : n.Card.Name; int need = Watts(n.Card, n.Cpu); Offer o;
            if (card == null && !n.HasCard && n.Cpu.Core <= 0) o = Say(x, Sev.Info, "Check what your PC needs", L.T("Windows doesn't say which processor or graphics card this PC has, so look up how many watts they need."));
            else if (card == null && n.HasCard) o = Say(x, x.Watts >= 550 ? Sev.Good : Sev.Info, x.Watts >= 550 ? "Fits" : "Check what your card needs", L.T("Your graphics card isn't in the parts list. Its maker's page says how many watts it needs."));
            else if (x.Watts >= need) o = Say(x, Sev.Good, "Strong enough", card != null ? L.F("With the {0} it should be about {1} watts or more, so this is enough.", card, need) : L.F("This PC needs about {0} watts, so this is enough.", need));
            else o = Say(x, Sev.Bad, "Too weak", card != null ? L.F("With the {0} it should be about {1} watts or more. This one has {2}.", card, need, x.Watts) : L.F("This PC needs about {0} watts. This one has {1}.", need, x.Watts));
            o.Gain = L.T("A new one doesn't make the PC faster. Change it when a new graphics card needs more, when it's more than about ten years old, or when the PC turns off by itself under load.");
            if (x.Psu != null && x.Psu.Model != null)
            {
                string facts = x.Psu.Facts; if (facts.Length > 0) o.Why += " " + L.F("What it is: {0}.", facts);
                if (x.Psu.Warn != null) { o.Why = x.Psu.Warn + " " + o.Why; if (o.FitSev != Sev.Bad) { o.Fit = L.T("Look up its serial number"); o.FitSev = Sev.Warn; } } else if (x.Psu.Level.Length > 0) o.Why += " " + x.Psu.Level;
                if (n.Card != null && n.Card.Pin16 && x.Psu.Plug == true) o.Why += " " + L.F("It has the cable the {0} needs.", n.Card.Name);
            }
            if (Own > 0 && x.Watts <= Own) { o.Why += " " + L.F("But it isn't stronger than the one you have ({0} watts).", Own); if (o.FitSev == Sev.Good && !f.Mine.OldPower) { o.Fit = L.T("Fits, but it isn't stronger"); o.FitSev = Sev.Info; } }
            var top = p.Cards.Where(c => c.Use != null && !c.Slot && c.Psu <= x.Watts).OrderByDescending(c => c.I).FirstOrDefault(); if (top != null && (n.Card == null || top.I > n.CardI * 1.1)) o.Gain += " " + L.F("It's enough for a card up to the {0}.", top.Name);
            if (Brand != null || Small) { if (o.FitSev == Sev.Good) { o.Fit = L.T("Look up your model first"); o.FitSev = Sev.Info; } o.Check.Add(L.T("Many Dell, HP and Lenovo PCs have a power supply in a size and with plugs of their own. A normal one doesn't fit those.")); }
            if (x.Flat) o.Check.Add(L.T("It's the small size (SFX). In a normal case it needs a metal plate to screw it in, which is often in the box."));
            o.Check.Add(L.T("Use only the cables that come with it. Loose cables of the old one can look the same and still burn your parts."));
            o.Check.Add(L.T("Don't buy an old or no-name one: when a bad one fails, it can take other parts with it. New, from a known brand, is worth the money here."));
            return o;
        }

        Offer ForWifi(Found x)
        {
            int now = WifiGen(f.WifiCard); Offer o;
            if (x.Kind == "usb") o = Say(x, Sev.Good, "Fits every PC", L.T("It plugs into a USB port, so there's nothing to open."));
            else if (x.Kind == "card") { if (Fixed) return No(x, L.T("This is a card for desktops. A laptop or a mini PC takes the small kind (M.2), or a USB one.")); o = Say(x, Sev.Info, "Check for a free slot", L.T("It needs a free short slot (PCIe x1) under the graphics card, and for Bluetooth a free USB plug on the board.")); }
            else o = Fixed ? Say(x, Sev.Info, "Look up your model first", L.T("Some laptops only accept cards from their own maker, and in some the card is soldered.")) : Say(x, Sev.Info, "Check the slot", L.T("This is the small kind for laptops. Some desktop boards have a slot for it, but then you also need antennas. A PCIe card with everything in the box is easier."));
            if (Regex.IsMatch(x.Name, @"\b(?:AX2[01]1|AX411|BE2[01]1)\b") && Cpu.Name != null) { bool amd = Cpu.Name.IndexOf("Ryzen", StringComparison.OrdinalIgnoreCase) >= 0 || Cpu.Name.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0; if (amd) return No(x, L.T("This Intel card only works with certain Intel processors. The AX210 looks the same and works everywhere.")); o.Check.Add(L.T("This Intel card only works with certain Intel processors. The AX210 looks the same and works everywhere.")); }
            o.Gain = f.WifiCard == null ? L.T("Internet without a cable, and Bluetooth for headphones and controllers.") : x.Gen == 0 ? L.T("The ad doesn't say how new it is. Look for Wi-Fi 6 or 7.") : x.Gen > now ? L.T("Faster near the router and steadier when many devices are online.") : L.T("Not faster than the Wi-Fi this PC has now.");
            if (f.WifiCard == null && x.Kind == "usb") o.Gain = L.T("Internet without a cable. A card inside the PC is usually faster and steadier than a small USB one.");
            if (x.Gen >= 5) o.Check.Add(L.F("You only get the full speed with a router that has Wi-Fi {0} too.", x.Gen)); if (x.Gen >= 7) o.Check.Add(L.T("The new speeds of Wi-Fi 7 need Windows 11."));
            return o;
        }

        // Sockets that take the same coolers. A new kind of clip is often in the box, or free from the maker.
        static readonly string[] clips = { "1150 1151 1155 1156 115X 1200 11XX 12XX", "1700 1851", "AM4 AM5", "AM2 AM3", "2011 2066" };

        Offer ForCooler(Found x, Plan n)
        {
            if (Fixed) return No(x, L.T("In a laptop, an all-in-one or a mini PC the cooler is made for that model."));
            if (Brand != null) { var q = Say(x, Sev.Warn, "Look up your model first", L.T("Many brand PCs have a cooler with screws or a plug of their own, so a normal one often doesn't fit.")); return q; }
            string sock = n.Board != null ? n.Board.Socket : n.Cpu.Socket, mine = Sock(sock).Replace("LGA", ""), group = clips.FirstOrDefault(g => g.Split(' ').Contains(mine)); Offer o;
            if (sock == null || group == null) o = Say(x, Sev.Info, "Check your socket", L.T("Windows doesn't say which socket this PC has. The board's page does; it has to be in the cooler's list."));
            else if (x.Sockets.Length == 0) o = Say(x, Sev.Info, "Check your socket", L.F("The ad doesn't say which sockets it's for. It has to have {0} in its list.", Sock(sock)));
            else if (x.Sockets.Contains(mine)) o = Say(x, Sev.Good, "Fits your socket", L.F("It's made for {0} too.", Sock(sock)));
            else if (x.Sockets.Any(s => group.Split(' ').Contains(s))) o = Say(x, Sev.Info, "Probably fits", L.F("Your socket ({0}) isn't named, but one that takes the same coolers is. Ask whether the right clip is in the box.", Sock(sock)));
            else o = Say(x, Sev.Bad, "Not for your socket", L.F("This PC has {0}, and that isn't in the list. Some makers send the missing clip for free: ask before you buy.", Sock(sock)));
            o.Gain = L.T("Quieter, and the processor can keep its full speed in long heavy work. If it isn't hot now, programs don't get faster by it.");
            o.Check.Add(x.Kind == "water" ? L.T("Check that your case has a place for the radiator and its fans. Don't buy a used one: the pump wears out and the liquid gets less.") : x.Mm > 0 ? L.F("It's {0} mm tall. Measure from the board to the side panel of your case.", x.Mm) : L.T("Measure from the board to the side panel of your case, and compare it with the cooler's height."));
            if (CoolerRoom > 0 && x.Kind != "water") { o.Check.RemoveAt(o.Check.Count - 1); if (x.Mm > CoolerRoom) { o.Fit = L.T("Too tall for your case"); o.FitSev = Sev.Bad; o.Why = L.F("It's {0} mm tall, and your case has room for {1} mm.", x.Mm, CoolerRoom); } else o.Check.Add(x.Mm > 0 ? L.F("It's {0} mm tall, and your case has room for {1} mm.", x.Mm, CoolerRoom) : L.F("Your case has room for {0} mm. Look up how tall this one is.", CoolerRoom)); }
            if (n.Cpu.W >= 105 && x.Kind == "air" && x.Mm > 0 && x.Mm < 120) o.Check.Add(L.F("It's a low one, which is little for a processor like the {0}.", Short(n.Cpu.Name)));
            return o;
        }

        Offer ForScreen(Found x, Plan n)
        {
            var o = Say(x, Sev.Good, "Fits", L.T("A screen works with every PC, as long as they have a plug in common.")); var s = f.Screens.FirstOrDefault(q => q.Main) ?? f.Screens.FirstOrDefault(); var l = new List<string>();
            if (x.Model != null) o.Why = ScreenAdvice.Facts(x.Model) + ". " + L.T(ScreenAdvice.PanelSays(x.Model.Panel));
            int hz = s == null ? 0 : Math.Max(s.Hz, s.MaxHz); long px = s == null ? 0 : (long)s.W * s.H, its = (long)x.W * x.H;
            if (px > 0 && its > px * 1.1) l.Add(L.F("Sharper, with more room: {0} instead of {1}.", x.W + " × " + x.H, s.W + " × " + s.H)); else if (px > 0 && its > 0 && its < px * 0.9) l.Add(L.F("Less sharp than what you have: {0} instead of {1}.", x.W + " × " + x.H, s.W + " × " + s.H));
            if (hz > 1 && x.Hz >= hz * 1.25) l.Add(L.F("Smoother: {0} pictures a second instead of {1}.", x.Hz, hz)); else if (hz > 1 && x.Hz > 0 && x.Hz < hz * 0.8) l.Add(L.F("Less smooth than what you have: {0} pictures a second instead of {1}.", x.Hz, hz));
            o.Gain = l.Count > 0 ? string.Join(" ", l) : L.T("A second screen beside the one you have gives room for two things at once.");
            if (use == "games" && its > 0 && n.CardI > 0) { double want = ScreenAdvice.Wants(x.W, x.H, x.Hz); if (n.CardI < want * 0.7) o.Check.Add(L.F("It asks a lot of your graphics card. In new games you'd have to lower the settings or play at a smaller size than {0}.", x.W + " × " + x.H)); }
            o.Check.Add(L.T(its >= 3840L * 2160 && x.Hz >= 100 ? "Use DisplayPort or HDMI 2.1, and the cable from the box." : Sockets));
            return o;
        }

        Offer ForBattery(Found x)
        {
            if (!Laptop) return No(x, L.T("This PC has no battery that can be changed."));
            string model = Brand != null ? Nice(Brand) : ThisPc.Clean(f.Model); var o = Say(x, Sev.Info, "It has to be for your model", model.Length > 0 ? L.F("A battery only fits the laptops it's made for. The name of yours has to be in the ad: {0}.", model) : L.T("A battery only fits the laptops it's made for. The name of yours has to be in the ad."));
            o.Buy = null; o.Query = (model.Length > 0 ? model + " " : "") + "battery replacement"; o.Gain = L.T("Every battery holds less over the years. A new one brings back the hours the laptop had at the start.");
            o.Check.Add(L.T("Take the original or a known brand. Cheap copies can swell or catch fire.")); return o;
        }

        // ---- The whole list ----

        // What has to be right between the parts, and with what stays in the PC. The worst first.
        internal List<Finding> Together(List<Found> l)
        {
            var r = new List<Finding>(); if (l.Count == 0) return r; var n = With(l); Action<Sev, string, string> add = (s, t, d) => r.Add(new Finding(s, "Shopping", t, d, null));
            foreach (var g in l.GroupBy(x => x.Key).Where(g => g.Count() > 1 && g.Key != "drives" && g.Key != "screen"))
                add(Sev.Warn, L.F("{0} of the same: {1}", g.Count(), string.Join(", ", g.Select(x => x.Name))), g.Key == "memory" ? L.T("Don't mix two kits: buy one with all the sticks you want. Untick the other one.") : L.T("This PC only uses one. Untick the ones you're not going to buy; the first one is used here."));
            if (Fixed) return Ordered(r);

            // Power: the one question that's about the whole PC.
            if (n.NewCard != null || n.NewPower != null || n.NewCpu != null && n.Cpu.W > Math.Max(65, Cpu.W) + 30)
            {
                int need = Watts(n.Card, n.Cpu); string card = n.Card == null ? null : n.Card.Name, what = card == null ? L.F("This PC needs about {0} watts.", need) : L.F("The {0} and the {1} together need about {2} watts.", card, n.Cpu.Core > 0 ? Short(n.Cpu.Name) : L.T("processor"), need);
                if (n.Card == null && (n.HasCard || n.Cpu.Core <= 0)) { if (n.NewPower != null) add(Sev.Info, L.T(n.HasCard ? "Check what your card needs" : "Check what your PC needs"), L.T(n.HasCard ? "Your graphics card isn't in the parts list. Its maker's page says how many watts it needs." : "Windows doesn't say which processor or graphics card this PC has, so look up how many watts they need.")); }   // not known, so no number either
                else if (n.NewPower != null) add(n.NewPower.Watts >= need ? Sev.Good : Sev.Bad, L.T(n.NewPower.Watts >= need ? "The power supply on the list is strong enough" : "The power supply on the list is too weak"), what + " " + L.F("It has {0}.", n.NewPower.Watts));
                else if (Own > 0)
                {
                    bool ok = n.Card != null && n.Card.Slot && n.NewCpu == null || Own >= Enough(n.Card, n.Cpu);
                    add(!ok ? Sev.Bad : Own >= need ? Sev.Good : Sev.Info, L.T(!ok ? "Your power supply is too weak for this" : "Your present power supply is enough"), what + " " + L.F(!ok ? "Yours has {0}. Put a new one on the list." : Own >= need ? "Yours has {0}." : "Yours has {0}, which is just enough when it's a good one.", Own));
                }
                else if (Brand != null) add(Sev.Warn, L.T("Power supply: look inside first"), what + " " + L.T("Brand PCs often have a small one that can't be swapped for a normal one."));
                else if (n.NewCard != null && Runs(n.Card) && (n.NewCpu == null || n.Cpu.W <= Cpu.W + 30)) add(Sev.Good, L.T("Your present power supply is enough"), n.Card.Slot ? L.T("The new card takes all its power from the board.") : L.F("It runs the {0} now, which needs about as much.", CardName));
                else add(Sev.Info, L.F("Your power supply has to have about {0} watts", need), what + " " + L.T("Windows can't see what yours has. Turn the PC off, open the side and read the number with a W on its label. If it's less, put a new one on the list."));
            }

            // Board, processor and memory.
            if (n.NewBoard != null)
            {
                var b = n.Board; string how = n.Cpu.Socket == b.Socket ? Goes(n.Cpu, b) : null;
                if (n.Cpu.Core > 0 && n.Cpu.Socket != null)
                {
                    if (how == null) add(Sev.Bad, L.T(n.NewCpu != null ? "The board and the processor on the list don't fit each other" : "The board needs another processor"), L.F("The board has socket {0} and the {1} doesn't work in it.", Sock(b.Socket), Short(n.Cpu.Name)));
                    else add(how == "*" ? Sev.Info : Sev.Good, L.T(how == "*" ? "Board and processor fit after a BIOS update" : "Board and processor fit each other"), L.F("The {0} goes into this board (socket {1}).", Short(n.Cpu.Name), Sock(b.Socket)));
                }
                string[] takes = n.NewBoard.Ddr != null ? new[] { n.NewBoard.Ddr } : b.Ddr; string ram = n.Ddr != null && !n.Ddr.StartsWith("LP") ? n.Ddr : null;
                if (ram != null && !takes.Contains(ram)) add(Sev.Bad, L.F(n.NewMemory != null ? "The memory on the list is {0}, and the board takes {1}" : "The board needs {1} memory; you have {0}", ram, string.Join("/", takes)), L.T("Put memory of the right kind on the list, or take a board for the kind you have."));
                else if (ram != null) add(n.NewBoard.Ddr == null ? Sev.Info : Sev.Good, L.T(n.NewBoard.Ddr == null ? "Take the right version of the board" : "The memory fits the board"), n.NewBoard.Ddr == null ? L.F("It's sold in two versions, for {0}. Yours has to be the one for {1}.", string.Join(L.T(" and for "), b.Ddr), ram) : n.NewMemory != null ? L.F("Both are {0}.", ram) : L.F("Your {0} memory goes over to it, which saves a lot of money.", ram));
                add(Sev.Info, L.T("Windows has to be activated again"), L.T("Sign in to Windows with a Microsoft account before you start (Settings, System, Activation). After the change, the troubleshooter there activates Windows again."));
            }

            // Cooling.
            string socket = n.Board != null ? n.Board.Socket : n.Cpu.Socket; bool moved = socket != null && Cpu.Socket != null && socket != Cpu.Socket && !clips.Any(g => g.Split(' ').Contains(Sock(socket).Replace("LGA", "")) && g.Split(' ').Contains(Sock(Cpu.Socket).Replace("LGA", "")));
            if (n.NewCooler == null && moved) add(Sev.Warn, L.T("The cooler probably doesn't fit the new board"), p.Cooler == null ? L.T("The new socket needs other clips. Some makers send them for free; otherwise put a cooler on the list.") : L.F("The new socket needs other clips. Some makers send them for free; otherwise put a cooler on the list, like the {0} ({1} mm tall: measure your case).", p.Cooler, p.CoolerMm));
            else if (n.NewCooler == null && n.NewCpu != null && n.Cpu.W > Math.Max(65, Cpu.W) && !(f.Mine != null && f.Mine.BigCooler)) { bool low = f.Mine != null && f.Mine.SmallCooler; add(low ? Sev.Warn : Sev.Info, L.T(low ? "Your cooler is too small" : "Is your cooler big enough?"), L.F("The {0} gets hotter than the processor you have. With a small cooler it gets loud and slows down.", Short(n.Cpu.Name))); }

            // A picture, and what holds what back.
            if (n.NewCpu != null && NoPicture(n.Cpu) && !n.HasCard) add(Sev.Bad, L.T("Without a graphics card the screen stays dark"), L.F("The {0} has no graphics of its own. Put a graphics card on the list, or take a processor that has them.", Short(n.Cpu.Name)));
            if (n.NewCard != null && n.Cpu.Core > 0 && n.CardI > Feeds(n.Cpu) * 1.05) add(Sev.Info, L.T("The processor would hold the new card back"), L.F("The {0} can't keep up with the {1} in every game. A cheaper card gives nearly the same here.", Short(n.Cpu.Name), n.Card.Name));
            else if (n.NewCpu != null && n.NewCard == null && ownCard && Card != null && use == "games" && CardI < Wanted * 0.75) add(Sev.Info, L.T("In games the graphics card would hold you back"), L.F("With the {0} a new processor changes little in new games. For games, change the graphics card first.", CardName));
            InTheCase(r, l, n); return Ordered(r);
        }

        static List<Finding> Ordered(List<Finding> l) { return l.OrderByDescending(x => (int)x.Sev).ToList(); }

        // The line above the list: whether to buy it like this.
        internal static string Verdict(IEnumerable<Sev> all, int count, out Sev worst)
        {
            worst = all.DefaultIfEmpty(Sev.Good).Max();
            return worst == Sev.Bad ? L.T("Don't buy it like this: something doesn't fit. Look at the red lines.") : worst == Sev.Warn ? L.T("This can work, but sort out the orange lines before you buy.") : worst == Sev.Info ? L.T("Nothing speaks against it. Check the blue lines before you buy.") : L.T(count == 1 ? "It fits this PC." : "Everything on the list fits this PC and goes together.");
        }
    }
}
