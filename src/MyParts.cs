using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PCTuner
{
    // What the user filled in about this PC: parts that don't tell Windows anything (the power supply, the cooler, the room in
    // the case, free slots) and parts Windows reads wrong or not at all. Kept with the settings, on this PC only.
    // A correction only counts as long as Windows says the same as when it was made: after a real change (a new card with its
    // driver) Windows knows better.
    class MyParts
    {
        const string Key = "myParts";
        readonly Dictionary<string, string> v = new Dictionary<string, string>(StringComparer.Ordinal);

        internal static readonly string[] Seen = { "processor", "board", "graphics", "memory", "slots", "kind", "wifi" };   // Windows says something about these

        public string this[string k]
        {
            get { string s; return v.TryGetValue(k, out s) ? s : ""; }
            set { value = Regex.Replace(value ?? "", @"\s+", " ").Trim(); if (value.Length > 120) value = value.Substring(0, 120).Trim(); if (value.Length == 0) v.Remove(k); else v[k] = value; }
        }

        public bool Any { get { return v.Keys.Any(k => !k.StartsWith("was:", StringComparison.Ordinal)); } }

        public static MyParts Load()
        {
            var m = new MyParts();
            foreach (var line in (Settings.Get(Key) ?? "").Split('\n')) { int i = line.IndexOf('\t'); if (i > 0) m[line.Substring(0, i)] = line.Substring(i + 1); }
            return m;
        }

        // raw: what Windows says now, to notice later that it says something else.
        public void Save(PcFacts raw)
        {
            foreach (var k in Seen) if (this[k].Length > 0) Mark(raw, k); else v.Remove("was:" + k);
            Settings.Set(Key, Any ? string.Join("\n", v.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "\t" + x.Value)) : null);
        }

        internal void Mark(PcFacts raw, string k) { v["was:" + k] = Print(raw, k); }

        // Filled in, but Windows says something else since then.
        public bool Stale(PcFacts raw, string k) { return Seen.Contains(k) && this[k].Length > 0 && this["was:" + k] != Print(raw, k); }

        // What Windows says about a part, the same in every language.
        static string Print(PcFacts f, string k)
        {
            string s;
            switch (k)
            {
                case "processor": s = ThisPc.Clean(f.Cpu); break;
                case "board": s = ThisPc.Join(ThisPc.Clean(f.BoardMaker), ThisPc.Clean(f.Board)); break;
                case "graphics": s = string.Join("+", f.Gpus.Select(g => ThisPc.Clean(g.Name)).OrderBy(x => x, StringComparer.Ordinal)); break;
                case "memory": s = string.Join("+", f.Ram.Select(r => r.Bytes / 1048576 + "/" + r.Type)); break;
                case "slots": s = f.Slots.ToString(CultureInfo.InvariantCulture); break;
                case "kind": s = f.Chassis + (f.Mobile ? "m" : ""); break;
                default: s = ThisPc.Clean(f.WifiCard); break;
            }
            return s.Length == 0 ? "-" : s.Length > 120 ? s.Substring(0, 120).Trim() : s;
        }

        // The same for people.
        internal static string Said(PcFacts f, string k)
        {
            switch (k)
            {
                case "processor": return ThisPc.Clean(f.Cpu);
                case "board": return ThisPc.Join(ThisPc.Clean(f.BoardMaker), ThisPc.Clean(f.Board));
                case "graphics": return string.Join(", ", f.Gpus.Select(g => ThisPc.Clean(g.Name) + (g.Vram >= 1L << 30 ? " (" + ThisPc.Gb(g.Vram) + ")" : "")));
                case "memory": { string d = f.Ram.Select(r => ThisPc.Ddr(r.Type)).FirstOrDefault(x => x != null); long all = f.Ram.Sum(r => r.Bytes); return all == 0 ? (f.RamVisible > 0 ? ThisPc.Gb(f.RamVisible) : "") : string.Join(" + ", f.Ram.GroupBy(r => r.Bytes).Select(g => g.Count() + " × " + ThisPc.Gb(g.Key))) + (d != null ? " " + d : ""); }
                case "slots": return f.Slots > 0 ? f.Slots.ToString(CultureInfo.InvariantCulture) : "";
                case "kind": { string q = KindOf(f); return q.Length == 0 ? "" : L.T(KindName(q)); }
                default: return ThisPc.Clean(f.WifiCard);
            }
        }

        // ---- The kinds of case ----

        internal static readonly string[] Kinds = { "tower", "small", "laptop", "aio", "mini" };
        internal static string KindName(string k) { return k == "tower" ? "Desktop with a normal case" : k == "small" ? "Desktop with a small, low case" : k == "laptop" ? "Laptop" : k == "aio" ? "All-in-one (the PC is in the screen)" : "Mini PC"; }

        internal static string KindOf(PcFacts f)
        {
            int c = f.Chassis;
            return f.Mobile || new[] { 8, 9, 10, 11, 14, 30, 31, 32 }.Contains(c) ? "laptop" : c == 13 ? "aio" : c == 35 || c == 36 ? "mini" : c == 4 || c == 15 || c == 16 ? "small" : c >= 3 && c <= 36 ? "tower" : f.HasBattery ? "laptop" : "";
        }

        internal static readonly string[] Coolers = { "box", "tower", "water" };
        internal static string CoolerName(string k) { return k == "box" ? "A small one, like those in the processor's box" : k == "tower" ? "A big one with metal fins and a fan" : "Water cooling"; }

        // What's on the label of a power supply that isn't in the list: its 80 PLUS badge.
        internal static readonly string[] Badges = { "none", "White", "Bronze", "Silver", "Gold", "Platinum", "Titanium" };
        internal static string BadgeName(string k) { return k == "none" ? "No badge" : k == "White" ? "80 PLUS, without a metal" : "80 PLUS " + k; }

        internal static readonly string[] Ages = { "new", "mid", "old" };
        internal static string AgeName(string k) { return k == "new" ? "Less than 5 years" : k == "mid" ? "5 to 10 years" : "More than 10 years"; }

        // ---- Numbers ----

        public int Watts { get { return supply != null ? supply.Watts : WattsIn(this["power"]); } }
        public bool OldPower { get { return this["powerAge"] == "old"; } }
        string CoolerKind { get { return cooler != null ? cooler.Kind : this["cooler"]; } }
        public bool BigCooler { get { return CoolerKind == "tower" || CoolerKind == "water"; } }
        public bool SmallCooler { get { return CoolerKind == "box"; } }
        public int CardRoom { get { int n = Mm(this["cardRoom"], 100, 600); return n > 0 ? n : box != null ? box.Card : 0; } }
        public int CoolerRoom { get { int n = Mm(this["coolerRoom"], 30, 250); return n > 0 ? n : box != null ? box.Cooler : 0; } }

        // The power supply, the cooler and the case by brand and model, once Look has read them. Null: not filled in, or not known.
        Psu supply; CoolerModel cooler; CaseModel box;
        public Psu Supply { get { return supply; } }
        public CoolerModel Cooler { get { return cooler; } }
        public CaseModel Case { get { return box; } }

        // Finds them in the parts list. What somebody read on the label counts where the list says nothing.
        internal MyParts Look(PartList p)
        {
            cooler = p.CoolerIn(this["coolerName"]); box = p.CaseIn(this["case"]); supply = null; if (this["power"].Length == 0) return this;
            supply = Psu.Of(this["power"], p); string badge = this["powerBadge"], plug = this["powerPlug"];
            if (supply.Eff == null && badge.Length > 0) supply.Eff = badge; if (supply.Plug == null && plug.Length > 0) supply.Plug = plug == "1";
            return this;
        }
        public bool? M2 { get { string s = this["m2"]; return s == "1" ? true : s == "0" ? false : (bool?)null; } }

        static int Mm(string s, int least, int most)
        {
            var m = Regex.Match(s, @"(\d{1,3})(?:[.,](\d))?\s*(cm|mm)?", RegexOptions.IgnoreCase); if (!m.Success) return 0;
            double n = double.Parse(m.Groups[1].Value + "." + (m.Groups[2].Success ? m.Groups[2].Value : "0"), CultureInfo.InvariantCulture);
            if (m.Groups[3].Value.Equals("cm", StringComparison.OrdinalIgnoreCase) || m.Groups[3].Length == 0 && n < least && n * 10 >= least && n * 10 <= most) n *= 10;
            return n >= least && n <= most ? (int)Math.Round(n) : 0;
        }

        // "650", "Corsair CX650", "RM850e", "be quiet! Pure Power 11 500W", "80 Plus Gold 750 W". 0: no number that can be right.
        internal static int WattsIn(string s)
        {
            s = Regex.Replace(s ?? "", @"80\s?(?:\+|plus)", " ", RegexOptions.IgnoreCase);
            var w = Regex.Match(s, @"(?<!\d)(\d{3,4})\s*(?:W|watts?|vatios|watios)(?![a-z])", RegexOptions.IgnoreCase);
            foreach (Match m in w.Success ? new[] { w } : Regex.Matches(s, @"(?<!\d)(\d{3,4})(?!\d)").Cast<Match>())
            {
                int n = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); if (n >= 150 && n <= 2500 && (w.Success || n % 5 == 0)) return n;
            }
            return 0;
        }

        // ---- The PC as it is, with what was filled in ----

        // Gives a copy: raw stays as Windows said it. Nothing filled in: raw itself.
        public static PcFacts With(PcFacts raw) { var m = Load(); bool asked; return m.Any ? With(raw, m, PartList.Newest(false, out asked)) : raw; }

        internal static PcFacts With(PcFacts raw, MyParts m, PartList p)
        {
            var f = raw.Copy(); f.Raw = raw; f.Mine = m.Look(p); bool own = ThisPc.Brand(raw) == null;
            foreach (var k in Seen)
            {
                string s = m[k]; if (s.Length == 0 || m.Stale(raw, k)) continue; bool used = true;
                switch (k)
                {
                    case "processor":
                        var chip = Cpu(s, p); if (chip == null || chip.Chip == null) { used = false; break; }
                        f.Cpu = chip.Name; f.Cores = chip.Chip.Cores; f.Threads = chip.Chip.T; f.MHz = 0; break;
                    case "board":
                        if (p.BoardIn(s) == null) { used = false; break; }
                        f.Board = s; f.BoardMaker = null; f.Chipset = null; f.Bios = null; f.BiosDate = null; if (own) f.Model = null; break;   // the model name of a self-built PC is its board's
                    case "graphics":
                        var card = Gpu(s, p); if (card == null || card.Card == null) { used = false; break; }
                        f.Gpus = f.Gpus.Where(g => p.CardIn(g.Name, g.Vram) == null && !Regex.IsMatch(g.Name ?? "", "Microsoft Basic", RegexOptions.IgnoreCase)).ToList();
                        f.Gpus.Insert(0, new GpuFacts { Name = Adviser.Maker(card.Card) + card.Card.Name + (card.Laptop ? " Laptop GPU" : ""), Vram = (long)card.Gb << 30 }); break;
                    case "memory": used = Ram(s, f, p); break;
                    case "slots": int n; if (int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n >= 1 && n <= 16) f.Slots = n; else used = false; break;
                    case "kind": f.Mobile = s == "laptop"; f.Chassis = s == "tower" ? 3 : s == "small" ? 4 : s == "laptop" ? 10 : s == "aio" ? 13 : s == "mini" ? 35 : f.Chassis; break;
                    default: if (!Regex.IsMatch(s, "^[4-7]$")) { used = false; break; } f.WifiCard = (ThisPc.Clean(f.WifiCard) + " (Wi-Fi " + s + ")").Trim(); break;
                }
                if (used) f.Filled.Add(k);
            }
            foreach (var k in new[] { "power", "cooler", "coolerName", "case" }) if (m[k].Length > 0) f.Filled.Add(k);
            return f;
        }

        internal static Found Cpu(string s, PartList p) { return Ad.Read(s, p).FirstOrDefault(x => x.Key == "processor"); }
        internal static Found Gpu(string s, PartList p) { return Ad.Read("graphics card " + s, p).FirstOrDefault(x => x.Key == "graphics"); }

        static readonly Dictionary<string, int> types = new Dictionary<string, int> { { "DDR2", 19 }, { "DDR3", 24 }, { "DDR4", 26 }, { "DDR5", 34 }, { "LPDDR3", 29 }, { "LPDDR4", 30 }, { "LPDDR5", 35 } };

        // "2x8 GB DDR4", "16 GB DDR5", or only the kind when Windows knows the rest. False: not enough to go by.
        static bool Ram(string s, PcFacts f, PartList p)
        {
            var kind = Regex.Match(s, @"(LP)?DDR\s?([2-5])", RegexOptions.IgnoreCase); var x = Ad.Read("RAM " + s, p).FirstOrDefault(q => q.Key == "memory"); int type = 0;
            if (kind.Success) types.TryGetValue((kind.Groups[1].Success ? "LPDDR" : "DDR") + kind.Groups[2].Value, out type); else type = f.Ram.Select(r => r.Type).FirstOrDefault(t => ThisPc.Ddr(t) != null);
            if (x == null || x.Gb == 0) { if (!kind.Success || type == 0 || f.Ram.Count == 0) return false; f.Ram = f.Ram.Select(r => new RamStick { Bytes = r.Bytes, Speed = r.Speed, Rated = r.Rated, Type = type, Form = r.Form, Maker = r.Maker, Part = r.Part }).ToList(); return true; }
            int form = x.Laptop ? 12 : x.Desktop ? 8 : f.Ram.Select(r => r.Form).FirstOrDefault(q => q == 8 || q == 12); if (form == 0) form = KindOf(f) == "laptop" ? 12 : 8;
            long total = (long)(Math.Max(1, x.Sticks) * x.Gb) << 30;
            if (x.Sticks == 0 && f.Ram.Count > 0 && Math.Abs(f.Ram.Sum(r => r.Bytes) - total) < 1L << 29) { f.Ram = f.Ram.Select(r => new RamStick { Bytes = r.Bytes, Speed = r.Speed, Rated = r.Rated, Type = type, Form = r.Form, Maker = r.Maker, Part = r.Part }).ToList(); return true; }   // the same amount: Windows knows how many sticks
            f.Ram = Enumerable.Range(0, Math.Max(1, x.Sticks)).Select(i => new RamStick { Bytes = (long)x.Gb << 30, Type = type, Form = form }).ToList(); f.RamVisible = total; f.Slots = Math.Max(f.Slots, f.Ram.Count);
            return true;
        }

        static string Agrees(string name, Found windows) { return windows != null && windows.Name == name ? ". " + L.T("Windows says the same.") : ""; }

        // How something that was typed is understood: the line under its box. "" for an empty box.
        internal static string Understood(string k, string s, PcFacts raw, PartList p, out Sev sev)
        {
            sev = Sev.Good; s = (s ?? "").Trim(); if (s.Length == 0) { sev = Sev.Info; return ""; }
            switch (k)
            {
                case "power": return Psu.Of(s, p).Say(out sev);
                case "coolerName": { var c = p.CoolerIn(s); if (c != null) return c.Name + (c.Mm > 0 ? ": " + L.F("{0} mm tall", c.Mm) : c.Kind == "water" ? ": " + L.T("water cooling") : ""); sev = Sev.Info; return L.T("This model isn't in the list. Pick its kind below."); }
                case "case": { var c = p.CaseIn(s); if (c != null) return c.Name + ": " + L.F("room for a graphics card of {0} mm", c.Card) + (c.Cooler > 0 ? " " + L.F("and a cooler of {0} mm", c.Cooler) : ""); sev = Sev.Info; return L.T("This case isn't in the list. Its maker's page says how much room it has: type that below."); }
                case "cardRoom": { int n = Mm(s, 100, 600); if (n > 0) return n + " mm"; sev = Sev.Warn; return L.T("Type a number of millimeters, like 300."); }
                case "coolerRoom": { int n = Mm(s, 30, 250); if (n > 0) return n + " mm"; sev = Sev.Warn; return L.T("Type a number of millimeters, like 160."); }
                case "processor": { var x = Cpu(s, p); if (x != null && x.Chip != null && x.Chip.Core > 0) return x.Name + " (" + Util.Plural(x.Chip.Cores, "core", "cores") + (x.Chip.Socket != null && x.Chip.Socket.Length > 2 ? ", " + L.F("socket {0}", x.Chip.Socket.Replace("-2", "")) : "") + (x.Chip.W > 0 ? ", " + L.F("{0} watts", x.Chip.W) : "") + ")" + Agrees(x.Name, Cpu(raw.Cpu, p)); sev = Sev.Warn; return L.T("Not recognized. Type the whole name with its number, like i5-12400 or Ryzen 5 5600."); }
                case "board": { var b = p.BoardIn(s); if (b != null) return L.F("{0}, socket {1}", b.Name, b.Socket.Replace("-2", "")); sev = Sev.Warn; return L.T("Not recognized. Look for a letter with three numbers in its name, like B550 or Z790."); }
                case "graphics": { var x = Gpu(s, p); if (x != null && x.Card != null) { if (x.TwoKinds == null) return x.Name + (x.Card.Slot ? "" : " (" + L.F("takes about {0} watts, its maker asks for a power supply of {1}", x.Card.W, x.Card.Psu) + ")") + Agrees(x.Name, raw.Gpus.Select(g => Gpu(g.Name + (g.Vram >= 1L << 30 ? " " + Math.Round(g.Vram / 1073741824.0) + " GB" : ""), p)).FirstOrDefault(q => q != null && q.Name == x.Name)); sev = Sev.Info; return x.Name + ". " + L.F("It's sold with different amounts of memory ({0}): type which one it is.", x.TwoKinds); } sev = Sev.Warn; return L.T("Not in the parts list, so it can't be compared. Type the nearest one you know, like GTX 1060."); }
                case "memory":
                {
                    var f = raw.Copy(); if (Ram(s, f, p)) return Said(f, "memory"); sev = Sev.Warn; return L.T("Type how many sticks, how big and which kind, like 2x8 GB DDR4.");
                }
                default: return "";
            }
        }
    }

    // The window for it. After saving, everything is checked again.
    class MyPartsDialog : PartsDialog
    {
        readonly PcFacts raw; readonly MyParts old; readonly Dictionary<string, Control> boxes = new Dictionary<string, Control>(); readonly Dictionary<string, Label> notes = new Dictionary<string, Label>();
        readonly List<Control> inside = new List<Control>(); readonly Label says; readonly Button save; internal bool Saved; readonly string first;

        // raw: what Windows says. first: the box to start in. True: something was saved.
        public static bool Open(IWin32Window owner, PcFacts raw, PartList p, string first) { using (var d = new MyPartsDialog(raw, p, first)) { d.ShowDialog(owner); return d.Saved; } }

        internal MyPartsDialog(PcFacts raw, PartList p, string first = null) : base("My parts", 780, null, p)
        {
            this.raw = raw; this.first = first; old = MyParts.Load();
            var top = Part("What Windows can't see", "These parts don't tell Windows anything. Fill in what you know and leave the rest empty. Then everything is checked again with it. It stays on this PC.");
            Text_(top, "power", "Power supply", "Brand, model and watts, from its label: {0}. Only the watts help too.", true, "Corsair RM750e  ·  EVGA 750 GQ");
            Pick(top, "powerBadge", "80 PLUS badge on its label", MyParts.Badges.Select(a => Tuple.Create(a, MyParts.BadgeName(a))), true);
            Pick(top, "powerPlug", "Cable for new graphics cards", new[] { Tuple.Create("1", "Yes, one flat plug with 12 + 4 small pins"), Tuple.Create("0", "No, only plugs with 6 or 8 pins") }, true);
            Pick(top, "powerAge", "How old is the power supply?", MyParts.Ages.Select(a => Tuple.Create(a, MyParts.AgeName(a))), true);
            Text_(top, "coolerName", "Processor cooler", "Brand and model, for example: {0}", true, "Peerless Assassin 120 SE  ·  NH-U12S");
            Pick(top, "cooler", "Kind of cooler", MyParts.Coolers.Select(a => Tuple.Create(a, MyParts.CoolerName(a))), true);
            Pick(top, "m2", "Free M.2 slot for an SSD", new[] { Tuple.Create("1", "Yes, at least one"), Tuple.Create("0", "No") }, false);
            Text_(top, "case", "Case", "Brand and model, for example: {0}", true, "Corsair 4000D  ·  NZXT H5 Flow");
            Text_(top, "cardRoom", "Room for a graphics card (mm)", "From the back of the case to the first thing in the way.", true);
            Text_(top, "coolerRoom", "Room for a cooler (mm)", "From the board to the side panel.", true);

            var low = Part("Is something wrong or missing?", "This is what Windows says. Only fill in what isn't right: that counts instead, until Windows says something else.");
            Pick(low, "kind", "Kind of PC", MyParts.Kinds.Select(a => Tuple.Create(a, MyParts.KindName(a))), false);
            Text_(low, "processor", "Processor", "For example: {0}", false, "i5-12400  ·  Ryzen 7 5800X3D");
            Text_(low, "board", "Motherboard", "For example: {0}", false, "MSI B550 Tomahawk  ·  Z790");
            Text_(low, "graphics", "Graphics card", "For example: {0}", false, "RTX 3060 12GB  ·  RX 6600");
            Text_(low, "memory", "Memory", "For example: {0}", false, "2x8 GB DDR4  ·  1x16 GB DDR5");
            Pick(low, "slots", "Slots for memory", new[] { "1", "2", "4", "8" }.Select(a => Tuple.Create(a, a)), false);
            Pick(low, "wifi", "Wi-Fi card", new[] { "4", "5", "6", "7" }.Select(a => Tuple.Create(a, "Wi-Fi " + a)), false);

            save = Ui.Btn("Save and check again", (s, e) => { Keep(); Close(); }, true); foot.Controls.Add(save); foot.Controls.Add(Ui.Btn("Clear everything", (s, e) => Clear())); foot.Controls.Add(Ui.Btn("My part isn't in the list", (s, e) => Missing())); AcceptButton = save;
            says = Says(low); Changed(null);
            Shown += (s, e) => { Control c; if (first != null && boxes.TryGetValue(first, out c)) { c.Focus(); all.ScrollControlIntoView(c.Parent); } else boxes["power"].Focus(); };
            Ready();
        }

        new const int Left = 236;

        // One line: what it is, the box, and under it what Windows says, an example and how it's understood.
        void Line_(FlowLayoutPanel to, string k, string name, Control c, string hint, bool box)
        {
            bool seen = MyParts.Seen.Contains(k); string was = seen ? MyParts.Said(raw, k) : null; int w = Inside - Ui.S(Left);
            var row = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(12), 0, 0) };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(Left))); row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, w));
            var l = Line(L.T(name), Theme.Bold, Theme.Text, 0, 5, Ui.S(Left - 14)); row.Controls.Add(l, 0, 0); c.Margin = new Padding(0, Ui.S(2), 0, 0); c.AccessibleName = l.Text; row.Controls.Add(c, 1, 0); int at = 1;
            if (seen) row.Controls.Add(Line(L.F("Windows says: {0}", was.Length > 0 ? was : L.T("nothing")), Theme.Base, Theme.Muted, 0, 3, w), 1, at++);
            if (hint != null) row.Controls.Add(Line(hint, Theme.Base, Theme.Muted, 0, 3, w), 1, at++);
            if (seen && old.Stale(raw, k)) row.Controls.Add(Line(L.F("You filled in “{0}” before. Windows says something else now, so that isn't used any more.", Shows(k, old[k])), Theme.Base, Theme.Info, 0, 3, w), 1, at++);
            var n = Line("", Theme.Base, Theme.Good, 0, 3, w); n.Visible = false; notes[k] = n; row.Controls.Add(n, 1, at++);
            if (Lookable.Contains(k)) { var find = UpgradePane.Small(L.T("Look it up online"), l.Text, () => Do("search:" + Words(k)), w); find.Margin = new Padding(0, Ui.S(5), 0, 0); find.Visible = false; looks[k] = find; row.Controls.Add(find, 1, at); }
            to.Controls.Add(row); boxes[k] = c; rows[k] = row; if (box) inside.Add(row);
        }

        static readonly string[] Lookable = { "power", "coolerName", "case" };
        readonly Dictionary<string, Button> looks = new Dictionary<string, Button>(); readonly Dictionary<string, Control> rows = new Dictionary<string, Control>();
        string Words(string k) { return Value(k).Trim() + (k == "power" ? " power supply specifications" : k == "case" ? " PC case specifications" : " CPU cooler specifications"); }
        internal bool Shown_(string k) { Control c; Button b; return k.StartsWith("find:") ? looks.TryGetValue(k.Substring(5), out b) && Showing(b) : rows.TryGetValue(k, out c) && Showing(c); }
        static bool Showing(Control c) { return (bool)typeof(Control).GetMethod("GetState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(c, new object[] { 2 }); }

        static string Shows(string k, string v) { return k == "kind" ? L.T(MyParts.KindName(v)) : k == "wifi" ? "Wi-Fi " + v : v; }
        string Now(string k) { return old.Stale(raw, k) ? "" : old[k]; }

        // box: a part that only a PC with a case of its own has.
        void Text_(FlowLayoutPanel to, string k, string name, string hint, bool box, string example = null)
        {
            var t = new TextBox { MaxLength = 120, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.Sub, Width = Inside - Ui.S(Left + 4) }; t.Text = Now(k); t.TextChanged += (s, e) => Changed(k); Line_(to, k, name, t, example == null ? L.T(hint) : L.F(hint, example), box);
        }

        void Pick(FlowLayoutPanel to, string k, string name, IEnumerable<Tuple<string, string>> what, bool box)
        {
            var c = Ui.Combo(300); c.Width = Inside - Ui.S(Left + 4); bool seen = MyParts.Seen.Contains(k); var l = new[] { Tuple.Create("", seen ? "As Windows says" : "I don't know") }.Concat(what).ToList(); foreach (var x in l) c.Items.Add(new Choice { Value = x.Item1, Text = L.T(x.Item2) });
            c.SelectedIndex = Math.Max(0, l.FindIndex(x => x.Item1 == Now(k))); c.SelectedIndexChanged += (s, e) => Changed(k); Line_(to, k, name, c, null, box);
        }
        class Choice { public string Value, Text; public override string ToString() { return Text; } }

        string Value(string k) { var c = boxes[k] as ComboBox; return c == null ? boxes[k].Text : ((Choice)c.SelectedItem).Value; }
        internal void Put(string k, string value) { var c = boxes[k] as ComboBox; if (c == null) boxes[k].Text = value; else c.SelectedIndex = Math.Max(0, c.Items.Cast<Choice>().ToList().FindIndex(x => x.Value == value)); }
        internal string Note(string k) { return notes[k].Text; }
        internal string Answer { get { return says.Text; } }

        MyParts Typed() { var m = new MyParts(); foreach (var k in boxes.Keys) m[k] = Value(k); return m; }

        void Changed(string k)
        {
            if (says == null) return;
            table.SuspendLayout();
            foreach (var x in k == null ? boxes.Keys.ToList() : new List<string> { k }) if (!(boxes[x] is ComboBox)) { Sev s; string t = MyParts.Understood(x, Value(x), raw, p, out s); notes[x].Text = (s == Sev.Good && t.Length > 0 ? "✓ " : "") + t; notes[x].ForeColor = s == Sev.Info ? Theme.Muted : Theme.For(s); notes[x].Visible = t.Length > 0; }
            // A laptop, an all-in-one and a mini PC have none of the parts that only a case of its own has.
            var m = Typed(); foreach (var q in MyParts.Seen) if (m[q].Length > 0) m.Mark(raw, q);
            var a = new Adviser(MyParts.With(raw, m, p), p, null); foreach (var c in inside) c.Visible = !a.Fixed;
            // What the list already knows isn't asked again.
            if (!a.Fixed)
            {
                m.Look(p); bool power = m["power"].Trim().Length > 0; var bare = power ? Psu.Of(m["power"], p) : null;
                rows["powerBadge"].Visible = power && bare.Eff == null; rows["powerPlug"].Visible = power && bare.Plug == null; rows["cooler"].Visible = m.Cooler == null;
                looks["power"].Visible = power && bare.Model == null && !bare.Bare; looks["coolerName"].Visible = m["coolerName"].Trim().Length > 0 && m.Cooler == null; looks["case"].Visible = m["case"].Trim().Length > 0 && m.Case == null;
            }
            // The two that have to go together.
            var b = p.BoardIn(m["board"]); bool clash = b != null && a.Cpu.Socket != null && a.Cpu.Socket != b.Socket;
            Tell(says, Sev.Warn, clash ? L.F("The {0} doesn't go into a {1} board, so one of the two can't be right. The processor counts.", Adviser.Short(a.Cpu.Name), b.Name) : "");
            table.ResumeLayout(true);
        }

        // The first part that was typed in and isn't known goes along, so nobody has to write it twice.
        void Missing()
        {
            var kinds = new[] { new[] { "power", "power" }, new[] { "coolerName", "cooler" }, new[] { "case", "case" }, new[] { "graphics", "graphics" }, new[] { "processor", "processor" }, new[] { "board", "board" }, new[] { "memory", "memory" } }; var m = Typed(); m.Look(p);
            Func<string, bool> known = k => k == "power" ? Psu.Of(m["power"], p).Model != null : k == "coolerName" ? m.Cooler != null : k == "case" ? m.Case != null : k == "board" ? p.BoardIn(m["board"]) != null : false; var x = kinds.FirstOrDefault(k => m[k[0]].Trim().Length > 2 && !known(k[0])) ?? kinds.FirstOrDefault(k => k[0] == first);
            ReportDialog.Part_(this, x == null ? null : x[1], x == null ? null : m[x[0]].Trim(), x != null && MyParts.Seen.Contains(x[0]) ? MyParts.Said(raw, x[0]) : null);
        }

        void Clear() { foreach (var k in boxes.Keys.ToList()) Put(k, ""); }
        internal void Keep() { Typed().Save(raw); Saved = true; }
    }
}
