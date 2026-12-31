using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace PCTuner
{
    // One part, read from an ad or from a product's name. Key is the same as in Upgrade (graphics, processor, board, memory,
    // drives, power, wifi, screen, battery), and "cooler". Text is English, in words the reader understands again.
    class Found
    {
        public string Key, Name, Text;
        public Card Card; public Chip Chip; public BoardKind Board; public Psu Psu; public CaseModel Case; public ScreenModel Model;
        public string Ddr, Kind = "";      // Kind, of a drive: nvme, sata, m2sata, ssd (not said which), hdd, usb, server; of a Wi-Fi card: usb, m2, card
        public bool Laptop, Desktop, Server, Soldered, Flat;   // Flat: a small power supply (SFX), or a drive of 2.5 inches
        public int Sticks, Gb, Pcie, Mbs, Watts, Gen, Mm, W, H, Hz; public string[] Sockets = new string[0];
        public bool OtherGb;               // a graphics card with another amount of memory than the list has
        public string TwoKinds;            // "8 GB, 16 GB": sold with either, and the ad doesn't say which
    }

    // Reads what somebody typed or pasted: "rtx3070ti 8gb", "i7 12700k", a whole ad. It only looks for names and numbers;
    // nothing is looked up online. One ad can hold several parts (a board with a processor and memory).
    static partial class Ad
    {
        const RegexOptions I = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        public const int Most = 1500;
        const string Before = @"(?<![A-Za-z0-9])", After = @"(?![A-Za-z0-9])";

        static bool Has(string s, string what) { return Regex.IsMatch(s, what, I); }
        static int N(string s) { int v; return int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out v) ? v : 0; }
        static string Blank(string s, Match m) { return s.Substring(0, m.Index) + new string(' ', m.Length) + s.Substring(m.Index + m.Length); }

        public static List<Found> Read(string text, PartList p)
        {
            var l = new List<Found>(); if (string.IsNullOrWhiteSpace(text)) return l;
            if (text.Length > Most) text = text.Substring(0, Most);
            text = Regex.Replace(Kits(NoMoney(text)), @"\((?:R|TM|C)\)|[®™©]", " ", I).Replace('×', 'x').Replace('–', '-').Replace('—', '-').Replace('\u201D', '"').Replace('\u2033', '"').Replace('\r', '\n').Replace('\t', ' ');
            string all = " " + text + " ";
            // What it goes with or needs isn't for sale: "works with B450 and B550", "needs a 650W power supply", "up to 128GB DDR4".
            string s = Regex.Replace(all, @"\b(?:works? with|compatible with|fits|suitable for|for use with|better than|faster than|like an?|similar to|upgraded from|replaced by|compatible con|funciona con|sirve para|mejor que|m[aá]s r[aá]pid[oa] que)\b[^.;\n()|]*", m => new string(' ', m.Length), I);
            s = Regex.Replace(s, @"\b(?:supports?|up to|max(?:imum)?\.?(?= ?(?:of |\d))|needs?|requires?|required|recommended|minimum|soporta|hasta|necesita|requiere|recomendad[oa]|m[ií]nimo)\b[^.,;\n()|]*", m => new string(' ', m.Length), I);

            var cpu = Processor(ref s, p); var gpu = Graphics(ref s, p); if (cpu == null) cpu = Bare(ref s, p) ?? HalfNamed(s);
            var board = Motherboard(s, p, cpu != null || gpu != null);
            var ram = Memory(s, gpu); if (board != null && ram != null && ram.Gb == 0) ram = null;   // the kind the board takes
            var drives = Drives(s, p, board != null || gpu != null || cpu != null || ram != null);
            if (ram == null && cpu != null && board == null)
            {
                // Many ads leave out the word memory: "i5-1145G7 16GB 256GB SSD", "8/256". The small amount in front of the big one is it, unless it's the graphics card's own.
                var m = Regex.Match(s, Before + @"(4|8|12|16|24|32|48|64|96|128)\s?(?:(?:GB|G)\b[\s,;/|+-]{0,4}(?=(?:\d{3,4}\s?(?:GB|G)|[1248]\s?TB|\d{2,3}\s?GB\s?eMMC)\b)|/\s?(?=(?:128|256|512|1024|[12]\s?TB)\b))", I);
                if (m.Success && (gpu == null || Regex.Matches(all, Before + @"\d{1,2}\s?GB?\b", I).Count > 1)) { ram = Memory(" " + m.Groups[1].Value + "GB RAM ", null); if (ram != null) ram.Laptop = Has(all, @"\blaptop\b|notebook|port[aá]til"); }
            }
            var power = Power(s, gpu != null || cpu != null || board != null, p);
            foreach (var x in new[] { gpu, cpu, board, ram }.Concat(drives).Concat(new[] { power })) if (x != null) l.Add(x);
            var known = p.ScreenIn(all); if (known != null && (l.Count == 0 || text.Length < 90)) return new List<Found> { new Found { Key = "screen", Name = known.Name, Text = known.Buy, W = known.W, H = known.H, Hz = known.Hz, Model = known } };
            if (board == null) { var w = Wifi(s, p); if (w != null && !Whole(all, l)) l.Add(w); }
            if (l.Count == 0) { var x = Cooler(all, p) ?? Screen(s) ?? Battery(s) ?? Box(all, p); if (x != null) l.Add(x); }
            else if (gpu != null || l.All(x => x.Key == "drives" || x.Key == "memory")) { var x = Whole(all, l) ? null : Cooler(all, p); if (x != null && gpu == null && !Has(all, @"heat ?sink|disipador|heatspreader")) l.Add(x); }
            return l;
        }

        // An ad for a whole PC or laptop instead of a part.
        public static bool Whole(string text, List<Found> l)
        {
            if (l.Count < 3 && !(l.Count == 2 && Has(text, @"\blaptop\b|notebook|all.in.one|port[aá]til"))) return false;
            if (l.Any(x => x.Key == "board") && !Has(text, @"\bPCs?\b|computer|computador|\blaptop\b|desktop")) return false;
            if (Has(text, @"\bcombo\b|\bbundle\b") || Has(text, @"motherboard|\bmobo\b|placa (?:madre|base)|tarjeta madre") && !(l.Count > 4 && Has(text, @"\bPC\b|computer|computador|desktop"))) return false;
            return l.Any(x => x.Key == "processor") && l.Any(x => x.Key == "memory" || x.Key == "drives");
        }

        // ---- Processor ----

        static readonly Regex notCpu = new Regex(@"^(?:7[5678]0|9[5678]0|10[3-8]0|16[356]0|20[678]0|30[5-9]0|40[6-9]0|50[5-9]0)$");   // "i5 3060": two parts named one after the other

        static Found Processor(ref string s, PartList p)
        {
            var hits = new List<Tuple<Match, string>>();
            foreach (Match m in Regex.Matches(s, Before + @"(?:Core\s*)?Ultra\s*([3579])\s*-?\s*(\d{3})\s?(KF|KS|K|F|T|HX|H|U|V)?" + After + @"(\s*Plus\b)?", I))
                hits.Add(Tuple.Create(m, "Core Ultra " + m.Groups[1].Value + " " + m.Groups[2].Value + m.Groups[3].Value.ToUpperInvariant() + (m.Groups[4].Success ? " Plus" : "")));
            foreach (Match m in Regex.Matches(s, Before + @"(?:Core\s*)?i([3579])[\s-]*(\d{3,5})(?!\s?(?:GB|TB|MB|W|Hz|MHz)\b)([A-Z]{0,2}\d?)" + After, I))
            {
                string no = m.Groups[2].Value, tail = m.Groups[3].Value.ToUpperInvariant();
                if (tail.Length == 0 && notCpu.IsMatch(no) && no.Length == 4 || no.Length == 4 && no[0] == '1' && tail.Length == 0 || no.Length == 5 && no[0] != '1') continue;
                hits.Add(Tuple.Create(m, "Core i" + m.Groups[1].Value + "-" + no + tail));
            }
            foreach (Match m in Regex.Matches(s, Before + @"(?:Ryzen|R(?=[3579]\s*-?\s*\d{4}))\s*-?\s*(?:([3579])\s*-?\s*)?(?:PRO\s*)?(\d{4})(\s?X3D2?|\s?XT|X|GE|GT|G|F|HX3D|HX|HS|H|U|C|AF|E)?" + After, I))
            {
                string no = m.Groups[2].Value, tail = m.Groups[3].Value.Trim().ToUpperInvariant();
                if (notCpu.IsMatch(no) && tail.Length == 0 || no[1] == '0' && tail.Length == 0) continue;   // "Ryzen 5000"
                hits.Add(Tuple.Create(m, "Ryzen " + (m.Groups[1].Success ? m.Groups[1].Value : Tier(no)) + " " + no + tail));
            }
            foreach (Match m in Regex.Matches(s, Before + @"(?:(?:Ryzen\s*)?Threadripper\s*(?:PRO\s*)?\d{4}[A-Z]*|Ryzen\s*AI\s*(?:Max\+?\s*)?(?:PRO\s*)?[3579]?\s*(?:HX\s*)?\d{3}|Xeon\s*(?:(?:Gold|Silver|Bronze|Platinum)\s*)?(?:[EWX]\d?-?\s?)?\d{3,5}[A-Z]?(?:\s*v\d)?|Athlon\s*(?:PRO\s*|II\s*X\d\s*|X\d\s*)?\d{3,4}[A-Z]*|(?:Pentium|Celeron)\s*(?:Gold\s*|Silver\s*)?[GNJ]\d{3,4}[A-Z]*|FX[\s-]?\d{4}[A-Z]?|Phenom\s*II\s*X\d\s*\d{3,4}[A-Z]*|Core\s*2\s*(?:Duo|Quad)\s*[EQT]\d{4})" + After, I))
                hits.Add(Tuple.Create(m, (m.Value.StartsWith("Thread", StringComparison.OrdinalIgnoreCase) ? "Ryzen " : "") + Regex.Replace(m.Value.Trim(), @"\s+", " ")));
            return First(ref s, hits, p);
        }

        // Without the family: "5800X3D", "12700K".
        static Found Bare(ref string s, PartList p)
        {
            var hits = new List<Tuple<Match, string>>();
            foreach (Match m in Regex.Matches(s, @"(?<![A-Za-z0-9-])([1-9]\d{3})(\s?X3D|XT|X|GE|G)" + After, I)) if (m.Groups[1].Value[1] != '0') hits.Add(Tuple.Create(m, "Ryzen " + Tier(m.Groups[1].Value) + " " + m.Groups[1].Value + m.Groups[2].Value.Trim().ToUpperInvariant()));
            foreach (Match m in Regex.Matches(s, @"(?<![A-Za-z0-9-])(1[0-4]\d{3}|[2-9]\d{3})(KF|KS|K|F|T)" + After, I))
            {
                string no = m.Groups[1].Value, tail = m.Groups[2].Value.ToUpperInvariant(); int three = N(no.Substring(no.Length - 3)), gen = N(no.Substring(0, no.Length - 3));
                if (three < 100) continue;   // "4000K"
                if (no.Length == 4 && tail == "F" && !(gen == 9 && (three == 100 || three == 400 || three == 500 || three == 700 || three == 900))) hits.Add(Tuple.Create(m, "Ryzen " + Tier(no) + " " + no + tail));
                else hits.Add(Tuple.Create(m, "Core i" + (three >= 900 ? 9 : three >= 700 || gen == 2 && three == 600 ? 7 : three >= 400 ? 5 : 3) + "-" + no + tail));
            }
            return First(ref s, hits, p);
        }

        static Found First(ref string s, List<Tuple<Match, string>> hits, PartList p)
        {
            var h = hits.OrderBy(x => x.Item1.Index).ThenByDescending(x => x.Item1.Length).FirstOrDefault(); if (h == null) return null;
            foreach (var x in hits) s = Blank(s, x.Item1);
            string n = h.Item2; var c = Known(n, p);
            return new Found { Key = "processor", Chip = c, Name = (Has(n, "^(?:Ryzen|Athlon|FX|Phenom)") ? "AMD " : "Intel ") + n, Text = n + " processor" };
        }

        // "Core i7" or "Ryzen 5" and no number after it: which one it is isn't known.
        static Found HalfNamed(string s)
        {
            var m = Regex.Match(s, Before + @"(?:Core\s*)?i([3579])" + After + @"|" + Before + @"Ryzen\s*([3579])" + After, I); if (!m.Success) return null;
            string n = m.Groups[1].Success ? "Core i" + m.Groups[1].Value : "Ryzen " + m.Groups[2].Value;
            return new Found { Key = "processor", Name = (m.Groups[1].Success ? "Intel " : "AMD ") + n, Text = n + " processor" };
        }

        // Ryzen 5 or 7? The second number says it.
        static string Tier(string no) { int d = no[1] - '0'; return d >= 9 ? "9" : d >= 7 ? "7" : d >= 4 ? "5" : "3"; }

        // A processor by its name alone. Windows says how many cores this PC's has; for one in an ad they come from its number.
        public static Chip Known(string name, PartList p)
        {
            var n = Cores(name); var c = p.ChipOf(name, n[0] + n[1], n[2]); c.Name = name;
            if (c.W == 0) { bool hot = Has(name, @"\d(?:KF?|KS)$"), nine = Has(name, @"(?:i9|Ryzen 9)[ -]"); c.P = n[0]; c.E = n[1]; c.T = n[2]; c.W = Has(name, "^Ryzen") ? (c.X3d ? (c.Socket == "AM5" ? 120 : 105) : nine && Has(name, @"\d50X|\dXT$") ? (c.Socket == "AM5" ? 170 : 105) : nine && Has(name, "X$") ? 105 : Has(name, @" (?:[235]800|[27]700|1[78]00|7600)X$") ? 105 : 65) : hot ? (c.Socket == "LGA1155" || c.Socket == "LGA1151-2" ? 95 : c.Socket == "LGA1150" ? 88 : c.Socket == "LGA1151" ? 91 : 125) : 65; }
            return c;
        }

        // Fast cores, small cores and threads.
        internal static int[] Cores(string n)
        {
            var m = Regex.Match(n, @"^Core i([3579])-(\d{3,5})([A-Z]*)", I);
            if (m.Success)
            {
                int k = N(m.Groups[1].Value), no = N(m.Groups[2].Value), gen = m.Groups[2].Value.Length == 3 ? 1 : no / 1000, three = no % 1000; bool hot = m.Groups[3].Value.StartsWith("K", StringComparison.OrdinalIgnoreCase);
                if (gen <= 7) return k == 3 ? new[] { 2, 0, 4 } : k == 5 ? new[] { 4, 0, 4 } : new[] { 4, 0, 8 };
                if (gen == 8) return k == 3 ? new[] { 4, 0, 4 } : k == 5 ? new[] { 6, 0, 6 } : new[] { 6, 0, 12 };
                if (gen == 9) return k == 3 ? new[] { 4, 0, 4 } : k == 5 ? new[] { 6, 0, 6 } : k == 7 ? new[] { 8, 0, 8 } : new[] { 8, 0, 16 };
                if (gen == 10) return k == 3 ? new[] { 4, 0, 8 } : k == 5 ? new[] { 6, 0, 12 } : k == 7 ? new[] { 8, 0, 16 } : new[] { 10, 0, 20 };
                if (gen == 11) return k == 5 ? new[] { 6, 0, 12 } : new[] { 8, 0, 16 };
                if (k == 3) return new[] { 4, 0, 8 };
                if (gen == 12) return k == 5 ? (hot ? new[] { 6, 4, 16 } : new[] { 6, 0, 12 }) : k == 7 ? new[] { 8, 4, 20 } : new[] { 8, 8, 24 };
                if (k == 5) return hot || three >= 500 ? new[] { 6, 8, 20 } : new[] { 6, 4, 16 };
                return k == 9 ? new[] { 8, 16, 32 } : gen == 13 ? new[] { 8, 8, 24 } : new[] { 8, 12, 28 };
            }
            m = Regex.Match(n, @"^Core Ultra ([3579]) (\d{3})", I);
            if (m.Success) { int k = N(m.Groups[1].Value); if (k < 9 && Regex.IsMatch(n, @"\bPlus\b", I)) return k == 7 ? new[] { 8, 16, 24 } : new[] { 6, 12, 18 }; return k == 9 ? new[] { 8, 16, 24 } : k == 7 ? new[] { 8, 12, 20 } : N(m.Groups[2].Value) < 230 ? new[] { 6, 4, 10 } : new[] { 6, 8, 14 }; }
            m = Regex.Match(n, @"^Ryzen ([3579]) (\d)(\d)(\d)\d([A-Z0-9]*)", I);
            if (m.Success)
            {
                int k = N(m.Groups[1].Value), gen = N(m.Groups[2].Value), d = N(m.Groups[3].Value), e = N(m.Groups[4].Value); bool apu = m.Groups[5].Value.StartsWith("G", StringComparison.OrdinalIgnoreCase);
                if (k == 9) return e >= 5 ? new[] { 16, 0, 32 } : gen == 5 && m.Groups[5].Value == "XT" ? new[] { 16, 0, 32 } : new[] { 12, 0, 24 };
                if (k == 7) return new[] { 8, 0, 16 };
                if (k == 5) return gen == 1 && (d == 4 || d == 5) || gen == 2 && (apu || d == 5) || gen == 3 && apu ? new[] { 4, 0, 8 } : new[] { 6, 0, 12 };
                return gen <= 2 || gen == 3 && d == 2 ? new[] { 4, 0, 4 } : new[] { 4, 0, 8 };
            }
            return Has(n, "FX") ? new[] { 8, 0, 8 } : Has(n, "Threadripper|Xeon") ? new[] { 12, 0, 24 } : Has(n, "Athlon|Pentium") ? new[] { 2, 0, 4 } : new[] { 4, 0, 4 };
        }

        // ---- Graphics card ----

        static Found Graphics(ref string s, PartList p)
        {
            bool amd = Has(s, @"\bradeon\b|\bamd\b") && !Has(s, @"geforce|nvidia"), nv = Has(s, @"geforce|nvidia"), about = Has(s, @"geforce|nvidia|radeon|graphics|\bgpu\b|video ?card|tarjeta (?:gr[aá]fica|de v[ií]deo)");
            foreach (Match m in Regex.Matches(s, @"(?<!Radeon )\b(?:UHD|Iris(?: Xe)?|HD(?=\s*(?:Graphics\s*)?(?:[2-5]000|2500|4[246]00|[5-7]\d\d)\b))\s*(?:Graphics\s*)?\d{3,4}\b", I)) s = Blank(s, m);   // the graphics inside a processor
            Found best = null; int at = int.MaxValue; Match hit = null;
            foreach (Match m in Regex.Matches(s, Before + @"(?:(RTX|GTX|GT|RX|R9|R7|R5|Arc|Quadro|Radeon HD|HD)\s*-?\s*)?(Vega\s*(?:56|64)|[ABKMPT]\d{3,4}|\d{3,4})(\s*-?\s*(?:Ti\s*SUPER|TiS|Ti|SUPER|XTX|XT|GRE)|S)?" + After, I))
            {
                if (m.Index >= at) break;
                string pre = m.Groups[1].Value.ToUpperInvariant(), no = Regex.Replace(m.Groups[2].Value, @"(?i)vega\s*", "Vega "), tail = Regex.Replace(m.Groups[3].Value.Replace("-", " "), @"\s+", " ").Trim().ToUpperInvariant(); no = no.StartsWith("Vega") ? no : no.ToUpperInvariant();
                if (pre == "R9" || pre == "R7" || pre == "R5") { if (no.Length != 3) continue; }
                tail = tail == "S" ? "SUPER" : tail == "TIS" || tail == "TISUPER" || tail == "TI SUPER" ? "Ti SUPER" : tail == "TI" ? "Ti" : tail;
                if (pre.Length == 0 && Regex.IsMatch(no, "^[KMPT]")) continue;
                if (pre.Length == 0 && (tail.Length == 0 && !about && !no.StartsWith("Vega") || Regex.IsMatch(s.Substring(m.Index + m.Length), @"^\s?(?:W|watts?|GB|TB|MB|MHz|MT|Hz|rpm|mm|p)\b", I) && tail.Length == 0)) continue;
                var pres = pre == "ARC" ? new[] { "Arc" } : pre.Length > 0 ? new[] { pre } : no[0] == 'A' || no[0] == 'B' ? new[] { "Arc" } : amd || !nv && Regex.IsMatch(no, "^[45][6-9]0$") ? new[] { "RX", "RTX", "GTX", "GT" } : new[] { "RTX", "GTX", "RX", "GT" };
                string name = null; foreach (var t in tail.Length > 0 ? new[] { " " + tail, "" } : new[] { "" }) { foreach (var q in pres) if (name == null && p.Cards.Any(c => c.Name.Equals(q + " " + no + t, StringComparison.OrdinalIgnoreCase))) name = q + " " + no + t; if (pre.Length == 0) break; }
                if (name == null && (pre.Length == 0 || pre == "HD" || pre.StartsWith("R") && pre.Length == 2 && pre != "RX")) { if (pre.Length != 2 || !about) continue; }
                at = m.Index; hit = m; var x = best = new Found { Key = "graphics" };
                if (name == null) { x.Name = Regex.Replace(m.Value.Trim(), @"\s+", " ").ToUpperInvariant().Replace("QUADRO", "Quadro").Replace("RADEON", "Radeon"); x.Text = x.Name + " graphics card"; continue; }
                string rest = s.Substring(m.Index + m.Length, Math.Min(45, s.Length - m.Index - m.Length)); var g = Regex.Match(rest, @"(?<![\dx])(?<!x )(\d{1,2})\s*(?:GB|G|gigas?)\b(?!\s*(?:DDR[2-5]|RAM|x\s*\d|SSD|NVMe))", I);
                var kinds = p.Cards.Where(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList(); int gb = g.Success ? N(g.Groups[1].Value) : 0;
                x.Card = kinds.OrderBy(c => gb > 0 ? Math.Abs(c.Gb - gb) : c.Gb).First(); x.OtherGb = gb > 0 && gb != x.Card.Gb; x.Gb = x.OtherGb ? gb : x.Card.Gb; if (kinds.Count > 1 && gb == 0) x.TwoKinds = string.Join(", ", kinds.Select(c => c.Gb).OrderBy(v => v).Select(v => v + " GB"));
                x.Name = Adviser.Maker(x.Card) + x.Card.Name + (x.TwoKinds == null ? " " + x.Gb + " GB" : "");
                x.Text = x.Name; x.Laptop = Has(rest, @"^\s*(?:\d+\s*GB\s*)?(?:laptop|mobile|max-q|para port[aá]til)");
                if (x.Laptop) x.Text += " Laptop GPU";
            }
            if (hit != null) s = Blank(s, hit);
            return best;
        }

        // ---- Motherboard ----

        static Found Motherboard(string s, PartList p, bool more)
        {
            const string sure = @"mother ?board|main ?board|\bmobo\b|placa (?:madre|base)|tarjeta madre";
            bool said = Has(s, sure); var b = p.BoardIn(s);
            if (b != null && !said && (Has(s, @"headset|headphone|auricular|keyboard|teclado|\bmouse\b|rat[oó]n|\bcase\b|gabinete|chassis|cooler|heat ?sink|disipador|\bAIO\b|\bfans?\b|ventilador|water ?block") || !more && !Has(s, @"\bATX\b|\bITX\b|socket|\bLGA|\bAM[45]\b|asus|\bmsi\b|gigabyte|asrock|biostar|\btuf\b|prime|\brog\b|aorus|tomahawk|mortar|strix|steel legend|combo|bundle|chipset|wi-?fi|ddr") && s.Trim().Length > b.Name.Length + 12)) b = null;
            if (b == null && !said) return null;
            var x = new Found { Key = "board", Board = b }; var d = Regex.Match(s, @"(?<![GL]P?)DDR\s?([345])|[\s-]D([45])\b", I);
            if (b != null) x.Ddr = b.Ddr.Length == 1 ? b.Ddr[0] : d.Success && b.Ddr.Contains("DDR" + d.Groups[1].Value + d.Groups[2].Value) ? "DDR" + d.Groups[1].Value + d.Groups[2].Value : null;
            x.Name = b == null ? L.T("Motherboard") : L.F("Motherboard with {0}", b.Name); x.Text = (b == null ? "" : b.Name + " ") + "motherboard" + (x.Ddr != null ? " " + x.Ddr : "");
            return x;
        }

        // ---- Memory ----

        static readonly int[] sticks = { 1, 2, 4, 8, 16, 24, 32, 48, 64, 96, 128 };

        static Found Memory(string s, Found gpu)
        {
            var kind = Regex.Match(s, @"(?<!G)(?<!LP)DDR\s?([2-5])(L)?|\bPC([2-5])L?-?\d{4,5}(?:[A-Z]-(?=[SRUEL]))?(?:([SRUEL])(?![A-Z]{2}))?", I); bool lp = Has(s, @"LPDDR"), word = Has(s, @"\bRAM\b|\bmemory\b|\bmemoria\b|SO-?DIMM|\bU?DIMM\b|Vengeance|Trident|Ripjaws|Fury (?:Beast|Impact|Renegade)|HyperX|Ballistix");
            if (!kind.Success && !lp && (!word || gpu != null && !Has(s, @"\bRAM\b") || Has(s, @"memory card|microSD|\bSDXC\b|USB|flash|pendrive|SSD|NVMe|keyboard|headset") && !Has(s, @"\bRAM\b"))) return null;
            var x = new Found { Key = "memory", Soldered = lp && !kind.Success };
            if (kind.Success) x.Ddr = "DDR" + kind.Groups[1].Value + kind.Groups[3].Value;
            else { var mhz = Regex.Match(s, @"\b(\d{4})\s*(?:MHz|MT/?s)\b|\b(1333|1600|1866|2133|2400|2666|2933|3000|3200|3466|3600|4000|4400|4800|5200|5600|6000|6200|6400|6600|6800|7200|8000)\b", I); int v = mhz.Success ? N(mhz.Groups[1].Value + mhz.Groups[2].Value) : 0; if (v >= 4800) x.Ddr = "DDR5"; else if (v >= 2133 && v <= 4400) x.Ddr = "DDR4"; else if (v >= 1066 && v <= 1866) x.Ddr = "DDR3"; }

            var set = Regex.Match(s, Before + @"([1248])\s*x\s*(\d{1,3})\s*(?:GB|G)\b", I); if (!set.Success) set = Regex.Match(s, @"\(\s*([1248])\s*x\s*(\d{1,3})\s*\)", I);
            var turned = set.Success ? null : Regex.Match(s, Before + @"(\d{1,3})\s*(?:GB|G)\s*x\s*([1248])\b", I);
            int most = 0;
            if (set.Success) { x.Sticks = N(set.Groups[1].Value); x.Gb = N(set.Groups[2].Value); }
            else if (turned.Success) { x.Sticks = N(turned.Groups[2].Value); x.Gb = N(turned.Groups[1].Value); }
            else
            {
                // The amount nearest to the word that says memory: "RTX 3070 8GB, 16GB DDR4, 500GB SSD".
                int at = kind.Success ? kind.Index : Regex.Match(s, @"\bRAM\b|\bmemory\b|\bmemoria\b|DIMM|LPDDR", I).Index;
                foreach (Match m in Regex.Matches(s, Before + @"(\d{1,3})\s*(?:GB|G|gigas?)\b(?!\s*(?:SSD|NVMe|M\.2|HDD|GDDR|VRAM))", I).Cast<Match>().Where(m => sticks.Contains(N(m.Groups[1].Value)) || N(m.Groups[1].Value) == 192).OrderBy(m => m.Index < at ? at - m.Index - m.Length : (m.Index - at) * 2)) { most = N(m.Groups[1].Value); break; }
                x.Gb = most; x.Sticks = most > 0 && Has(s, @"\bkit\b|\bpair\b|\bpar\b|\b2 ?pcs\b|\bdual channel\b") ? 2 : 0; if (x.Sticks == 2) x.Gb = most / 2;
            }
            if (x.Gb > 0 && !sticks.Contains(x.Gb)) { x.Gb = 0; x.Sticks = 0; }
            if (x.Gb == 0 && !kind.Success && !Has(s, @"\bRAM\b|DIMM")) return null;
            x.Laptop = Has(s, @"SO-?DIMM|\blaptop\b|notebook|port[aá]til") || kind.Groups[4].Value.ToUpperInvariant() == "S"; x.Desktop = !x.Laptop && Has(s, @"\bU?DIMM\b|\bdesktop\b|escritorio|\bRGB\b|Vengeance (?:LPX|RGB)|Trident|Ripjaws V|Fury Beast");
            x.Server = Has(s, @"RDIMM|registered|registrada|\bserver\b|servidor|\bREG\b|(?<!non[ -])(?<!no )\bECC\b(?!.*unbuffered)") || kind.Groups[4].Value.ToUpperInvariant() == "R";
            string d = x.Ddr ?? (x.Soldered ? "LPDDR" : null), size = x.Gb == 0 ? null : x.Sticks > 0 ? x.Sticks + " × " + x.Gb + " GB" : x.Gb + " GB";
            x.Name = L.T("Memory") + (size != null ? " " + size : "") + (d != null ? " " + d : ""); x.Text = (size == null ? "" : size.Replace('×', 'x') + " ") + (d == null ? "" : d + " ") + "RAM" + (x.Laptop ? " SO-DIMM" : "") + (x.Server ? " server registered" : "");
            return x;
        }

        // ---- Drives ----

        static List<Found> Drives(string s, PartList p, bool more)
        {
            var l = new List<Found>(); const string word = @"\bSSD\b|NVMe|\bM\.?2\b|\bHDD\b|hard ?(?:drive|disk)|disco duro|solid state|s[oó]lido|\bSAS\b|\bU\.2\b|Barracuda|IronWolf|SkyHawk|\bSN\d{3}\b|\bSA510\b|\b8[4-7]0 (?:EVO|PRO|QVO)|\b9[678]0 (?:EVO|PRO)|\b9100 PRO|MX500|BX500|\bNV[123]\b|\bKC3000\b|My Passport|\bT[579] (?:Shield|Portable)|WD (?:Blue|Red|Black|Purple|Green|Elements)|external drive|disco externo";
            var known = p.Ssds.Where(x => Has(s, Before + Regex.Escape(x.Name) + After) || x.Was != null && Has(s, Before + Regex.Escape(x.Was) + After)).OrderByDescending(x => x.Name.Length).FirstOrDefault();
            if (known == null && !Has(s, word)) return l;
            var sizes = Regex.Matches(s, Before + @"(\d{1,2}(?:[.,]\d{1,2})?)\s*TB\b|" + Before + @"(1[0-9]{2}|2[0-9]{2}|3[0-9]{2}|4[0-9]{2}|5[0-9]{2}|640|750|960|1000|1024|2000|2048|4000)\s*(?:GB|G)\b", I).Cast<Match>().ToList();
            if (sizes.Count == 0 && known == null && !Has(s, @"\bSSD\b|NVMe|\bHDD\b|hard ?(?:drive|disk)|disco|solid state|s[oó]lido|\bSAS\b|\bSN\d{3}|MX500|BX500|\b[89][4-9]0 (?:EVO|PRO|QVO)|My Passport|\bT[579] ")) return l;   // "M.2" alone can be a Wi-Fi card
            if (sizes.Count == 0) { if (!more || known != null) l.Add(Drive(s, 0, known)); return l; }
            for (int i = 0; i < sizes.Count; i++)
            {
                var m = sizes[i]; double tb; string part = s;
                if (sizes.Count > 1)
                {
                    // Each amount with the words around it, up to the next comma, plus sign or amount.
                    int a = i == 0 ? 0 : sizes[i - 1].Index + sizes[i - 1].Length, b = i == sizes.Count - 1 ? s.Length : sizes[i + 1].Index; int cut = s.LastIndexOfAny(new[] { ',', '+', ';', '/', '&', '\n' }, m.Index, m.Index - a); if (cut >= a) a = cut; cut = s.IndexOfAny(new[] { ',', '+', ';', '&', '\n' }, m.Index + m.Length, b - m.Index - m.Length); if (cut > 0) b = cut;
                    part = " " + s.Substring(a, b - a) + " "; if (!Has(part, word)) continue;
                }
                int gb = m.Groups[1].Success ? (double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out tb) ? (int)Math.Round(tb * 1000) : 0) : N(m.Groups[2].Value);
                l.Add(Drive(part, gb, sizes.Count == 1 ? known : null)); if (l.Count == 3) break;
            }
            return l;
        }

        static Found Drive(string s, int gb, Ssd known)
        {
            bool m2 = Has(s, @"\bM\.?2\b"), nv = Has(s, @"NVMe|\bSN\d{3}|\b9[678]0 (?:EVO|PRO)|\b9100 PRO|\bNV[123]\b|\bKC3000\b|Optimus GX|\bPCIe\b"), sata = Has(s, @"\bSATA|2[.,]5|\b8[4-7]0 (?:EVO|PRO|QVO)|MX500|BX500|\bA400\b|\bSA510\b"), ssd = nv || m2 || Has(s, @"\bSSD\b|solid state|s[oó]lido|MX500|BX500|\bSA510\b|\b8[4-7]0 (?:EVO|PRO|QVO)");
            var x = new Found { Key = "drives", Gb = gb, Flat = Has(s, @"2[.,]5") };
            x.Kind = Has(s, @"\bSAS\b|\bU\.2\b") ? "server" : Has(s, @"\bexternal\b|\bportable\b|\bextern[oa]\b|\bUSB\b|My Passport|Elements|\bT[579] (?:Shield|Portable)") ? "usb" : known != null ? known.Kind : ssd && m2 && sata && !nv ? "m2sata" : nv ? "nvme" : m2 && !sata ? "ssd" : ssd && sata ? "sata" : ssd ? "ssd" : "hdd";
            var g = Regex.Match(s, @"(?:PCIe|Gen)\s*([3-5])", I); if (x.Kind == "nvme") { x.Pcie = known != null ? known.Pcie : g.Success ? N(g.Groups[1].Value) : 0; x.Mbs = known != null ? known.Mbs : 0; }
            string size = gb == 0 ? "" : " " + (gb >= 1000 && gb != 1024 && gb != 2048 ? (gb / 1000.0).ToString("0.##", L.Culture) + " TB" : gb == 1024 ? "1 TB" : gb == 2048 ? "2 TB" : gb + " GB"), plain = size.Replace(',', '.');
            string named = known == null ? null : known.Was != null && Has(s, Regex.Escape(known.Was)) ? known.Was : known.Name;
            string kind = x.Kind == "nvme" ? "NVMe SSD" : x.Kind == "sata" ? "SATA SSD" : x.Kind == "m2sata" ? "M.2 SATA SSD" : x.Kind == "ssd" ? "SSD" : null;
            x.Name = (named ?? kind ?? L.T(x.Kind == "usb" ? "USB drive" : x.Kind == "server" ? "Server drive" : "Hard disk")) + size;
            x.Text = (named != null ? named + " " : "") + (kind ?? (x.Kind == "usb" ? "external USB drive SSD" : x.Kind == "server" ? "SAS drive" : "hard disk")) + (known == null && x.Pcie > 0 ? " PCIe " + x.Pcie : "") + plain;
            return x;
        }

        // ---- Power supply ----

        // One that's known by its brand and model, or any other with its watts.
        static Found Power(string s, bool more, PartList p)
        {
            var x = PowerIn(s, more); var k = Psu.Of(s, p, !more && x != null); if (k.Model == null || k.Watts < 200 || k.WrongWatts || Has(s, @"charger|\badapter\b|cargador|\bUPS\b")) return x;
            if (x == null && k.Brand != null && Model.Brand(Model.Words(s), new[] { k.Brand }) == null && k.Model.Find.All(f => f.Sum(w => w.Replace("{0}", "").Length) < 8) && !Has(s, @"\b(?:RM|CX|HX|TX|SF|CV)\d{3,4}")) return null;   // a few letters and a number can be anything
            string name = k.Model.At(k.Watts); return new Found { Key = "power", Watts = k.Watts, Flat = k.Sfx, Psu = k, Name = name, Text = name + " power supply" };
        }

        static Found PowerIn(string s, bool more)
        {
            if (Has(s, @"charger|\badapter\b|cargador|\bUPS\b|solar|inverter|speaker|amplifier|power ?bank")) return null;
            bool said = Has(s, @"\bPSU\b|power supply|fuente(?: de (?:poder|alimentaci[oó]n))?\b|80\s?(?:\+|plus)"), maker = Has(s, @"seasonic|supernova|thermaltake|toughpower|be quiet|super ?flower|corsair (?:RM|CX|HX|TX|SF|CV)|\bRM\d{3,4}|\bfully modular");
            if (!said && (!maker || more)) return null;
            var m = Regex.Match(s, Before + @"(\d{3,4})\s*(?:W|watts?|vatios)\b", I); if (!m.Success) m = Regex.Match(s, Before + @"(?:RM|CX|HX|TX|SF|CV|GX-?|PX-?|supernova\s?)\s?(\d{3,4})", I);
            int w = m.Success ? N(m.Groups[1].Value) : 0; if (w > 0 && (w < 150 || w > 2500)) w = 0;
            return new Found { Key = "power", Watts = w, Flat = Has(s, @"\bSFX|\bTFX\b|\bflex\b"), Name = L.T("Power supply") + (w > 0 ? " " + L.F("{0} watts", w) : ""), Text = "Power supply" + (w > 0 ? " " + w + " W" : "") + (Has(s, @"\bSFX|\bTFX\b|\bflex\b") ? " SFX" : "") };
        }

        // ---- The rest ----

        static Found Wifi(string s, PartList p)
        {
            var known = p.Wifi.FirstOrDefault(w => Has(s, Before + Regex.Escape(w.Name.Split(' ').Last()) + "(?:NGW)?" + After)); bool chip = Has(s, @"\bAX2\d\d(?:NGW)?\b|\bAX4\d\d\b|\bBE20\d(?:NGW)?\b|\bAC ?[789]\d{3}\b|\b[789][25]6[05]\b(?=.*(?:wi-?fi|wireless|AC))");
            if (known == null && !chip && !(Has(s, @"wi-?fi|wireless|inal[aá]mbric") && Has(s, @"\bcard\b|adapter|adaptador|tarjeta|dongle|\bPCIe\b"))) return null;
            if (Has(s, @"headset|mouse|keyboard|controller|router|charger|teclado|auricular")) return null;
            int gen = known != null ? known.Gen : Adviser.WifiGen(s); var named = Regex.Match(s, @"wi-?fi\s*([4-7])", I); if (gen == 0 && named.Success) gen = N(named.Groups[1].Value);
            var x = new Found { Key = "wifi", Gen = gen, Kind = Has(s, @"\bUSB\b|dongle") && !Has(s, @"\bPCI") ? "usb" : known != null ? (known.Form == "laptop" ? "m2" : "card") : chip && !Has(s, @"\bPCI") || Has(s, @"\bM\.?2\b|NGFF") ? "m2" : "card" };
            string n = known != null ? known.Name : Regex.Match(s, @"\b(?:AX|BE)\d{3}\b", I).Value.ToUpperInvariant(); string g = gen > 0 ? "Wi-Fi " + gen : "Wi-Fi";
            x.Name = (n.Length > 0 ? n + " (" + g + ")" : L.F("Card for {0}", g)); x.Text = (n.Length > 0 ? n + " " : "") + g + (x.Kind == "usb" ? " USB adapter" : x.Kind == "m2" ? " M.2 card" : " PCIe card");
            return x;
        }

        static Found Cooler(string s, PartList p)
        {
            string t = Regex.Replace(s, "cooler ?master", " ", I);
            var model = p.CoolerIn(s, false);
            if (model == null && !Has(t, @"\bcoolers?\b|heat ?sink|\bAIO\b|water ?cool|liquid cool|disipador|enfriador|refrigeraci[oó]n|\bNH-[A-Z]\d+|Hyper ?212|Peerless Assassin|Phantom Spirit|\bAK\d{3}\b") || Has(t, @"laptop cool|cooling pad|\bcase fan|SSD (?:cooler|heat)")) return null;
            var x = new Found { Key = "cooler", Name = L.T("Processor cooler") };
            x.Sockets = Regex.Matches(t, @"\b(?:LGA\s?-?)?(115[0156x]|1200|1700|1851|1366|775|2011|2066|1[12]xx)\b|\b(AM[2345])\b", I).Cast<Match>().Select(m => (m.Groups[1].Value + m.Groups[2].Value).ToUpperInvariant()).Distinct().ToArray();
            var h = Regex.Match(t, @"(\d{2,3})\s*mm\s*(?:tall|high|height|de alto|alto)|(?:height|altura|alto)\D{0,4}(\d{2,3})\s*mm", I); x.Mm = h.Success ? N(h.Groups[1].Value + h.Groups[2].Value) : 0;
            bool water = Has(t, @"\bAIO\b|water|liquid|l[ií]quida|\b(?:240|280|360|420)\s*mm"); x.Kind = water ? "water" : "air";
            if (model != null) { if (x.Mm == 0) x.Mm = model.Mm; if (model.Kind == "water") { water = true; x.Kind = "water"; } }
            var name = Regex.Match(t, @"\bNH-[A-Z]\d+\w*(?: SE-AM4| chromax)?|Hyper ?212|Peerless Assassin(?: \d+)?(?: SE)?|Phantom Spirit(?: \d+)?(?: SE| EVO)?|\bAK\d{3}\b", I); string named = model != null ? model.Name : name.Success ? name.Value : null; if (named != null) x.Name += " " + named;
            x.Text = (named != null ? named + " " : "") + "CPU cooler" + (water ? " AIO liquid" : "") + string.Concat(x.Sockets.Select(k => " " + (k.StartsWith("AM") ? k : "LGA" + k))) + (x.Mm > 0 ? " height " + x.Mm + " mm" : "");
            return x;
        }

        static Found Screen(string s)
        {
            var inch = Regex.Match(s, Before + @"(\d{2}(?:[.,]\d)?)\s*(?:""|''|-?\s?inch(?:es)?\b|in\b|pulgadas)", I); double z; if (!inch.Success || !double.TryParse(inch.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out z)) z = 0;
            if (!Has(s, @"\bmonitor\b|\bscreen\b|\bdisplay\b|\bpantalla\b") && !(z >= 19 && z <= 57 && Has(s, @"\d\s*Hz|\d{4}\s*x\s*\d{4}|\b(?:1080|1440|2160)p\b|\b4K\b"))) return null;
            if (Has(s, @"protector|phone|replacement screen|\bTV\b|cleaner")) return null;
            var x = new Found { Key = "screen" }; var r = Regex.Match(s, @"\b(\d{4})\s*x\s*(\d{3,4})\b", I);
            if (r.Success) { x.W = N(r.Groups[1].Value); x.H = N(r.Groups[2].Value); }
            else if (Has(s, @"\b4K\b|2160p|\bUHD\b")) { x.W = 3840; x.H = 2160; } else if (Has(s, @"1440p|\bW?QHD\b|\b2K\b")) { x.W = Has(s, @"ultra ?wide|UWQHD") ? 3440 : 2560; x.H = 1440; } else if (Has(s, @"1080p|\bFHD\b|full ?HD")) { x.W = 1920; x.H = 1080; }
            var hz = Regex.Match(s, @"\b(\d{2,3})\s*Hz\b", I); x.Hz = hz.Success ? N(hz.Groups[1].Value) : 0;
            string d = (z > 0 ? " " + z.ToString("0.#", L.Culture) + "\"" : "") + (x.W > 0 ? " " + x.W + " × " + x.H : "") + (x.Hz > 0 ? " " + x.Hz + " Hz" : "");
            x.Name = L.T("Screen") + d; x.Text = "Monitor" + d.Replace('×', 'x').Replace(',', '.');
            return x;
        }

        static Found Battery(string s)
        {
            return Has(s, @"\bbatter(?:y|ies)\b|\bbater[ií]a\b") && Has(s, @"laptop|notebook|\bfor\b|\bpara\b|mAh|\bWh\b|replacement|repuesto") ? new Found { Key = "battery", Name = L.T("Battery"), Text = "Laptop battery" } : null;
        }
    }
}
