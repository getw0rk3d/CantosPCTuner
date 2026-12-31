using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace PCTuner
{
    // A processor: one of the list's, or the one in this PC worked out from its name.
    class Chip
    {
        public string Name, Socket, Gen, Use = ""; public int P, E, T, W; public double Core; public bool X3d, Used, Mobile, Apu; public DateTime? Since;
        public bool? Win11;   // null: not known
        public Cost Usd;
        public int Cores { get { return P + E; } }
        // How much it gets done with every core at work, and in games (where a few fast cores and extra cache count).
        // Rough numbers of our own, only used to put processors in order and to say "about twice".
        public double Work { get { return Core * (P * (T > P + E ? 1.28 : 1) + E * 0.55); } }
        public double Game { get { return Core * (P >= 8 ? 1.05 : P >= 6 ? (T > P + E || E > 0 ? 1.0 : 0.9) : P >= 4 ? (T > P + E ? 0.82 : 0.7) : 0.5) * (X3d ? 1.25 : 1); } }
    }

    class BoardKind { public string Name, Socket; public string[] Fits, Ddr; public int M2, Stick, W; }
    class Card { public Cost Usd, Used; public string Name, Use; public int I, W, Gb, Psu; public bool X8, Rebar, Pin16, Slot; public DateTime? Since; }
    class Stick { public string Name, Ddr, Form; public DateTime? Since; }
    class Ssd { public Dictionary<int, Cost> Usd; public string Name, Was, Kind, Use = ""; public int Pcie, Mbs; public DateTime? Since; }
    class Supply { public Dictionary<int, Cost> Usd; public string Name; public int[] W; public string At(int w) { return Name.Replace("{0}", w.ToString(CultureInfo.InvariantCulture)); } }
    class WifiCard { public Cost Usd; public string Name, Form, GenName; public int Gen; public DateTime? Since; }
    class Bundle { public Cost Usd; public string Board, Cpu, Ddr, Use = ""; }

    // The parts list of This PC → What can I upgrade? It's one text file on GitHub (assets/parts.json), so new parts show up
    // without a new version of the program: every check reads the newest copy. Without internet the last copy is used, or
    // the one built into the program, whichever is newer. Only names and numbers come from it: no links, nothing that runs.
    partial class PartList
    {
        public const int Format = 1;
        const int Most = 512 * 1024;

        public DateTime Date;
        public List<BoardKind> Boards = new List<BoardKind>(); public List<Chip> Cpus = new List<Chip>(); public List<Card> Cards = new List<Card>();
        public List<Stick> Memory = new List<Stick>(); public List<Ssd> Ssds = new List<Ssd>(); public List<string> Hdds = new List<string>();
        public List<Supply> Psus = new List<Supply>(); public List<WifiCard> Wifi = new List<WifiCard>(); public List<Bundle> Bundles = new List<Bundle>();
        public string Cooler; public int CoolerMm;
        readonly Dictionary<string, string[]> notes = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        // A sentence about the market or a kind of board, in the app's language. Null when there's none.
        public string Note(string key) { string[] v; return key != null && notes.TryGetValue(key, out v) ? v[L.Es ? 1 : 0] : null; }

        // On sale for less than half a year when the list was made or now, whichever is later.
        public bool IsNew(DateTime? since) { return since.HasValue && since.Value > (DateTime.Today > Date ? DateTime.Today : Date).AddDays(-183); }

        // ---- Reading the file. Anything odd in it is left out; a file that isn't a whole list is refused (null). ----

        public static PartList Parse(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > Most) return null;
            try
            {
                var d = new JavaScriptSerializer { MaxJsonLength = Most, RecursionLimit = 12 }.DeserializeObject(text) as Dictionary<string, object>;
                if (d == null || Num(d, "format", 0, 99) != Format) return null;   // a later format needs a later program
                var p = new PartList();
                var date = Day(d, "date"); if (date == null) return null; p.Date = date.Value; date = Day(d, "prices"); if (date != null) p.Prices = date.Value;
                var n = Of(d, "notes") as Dictionary<string, object>;
                if (n != null) foreach (var k in n) { var v = k.Value as Dictionary<string, object>; if (v == null) continue; string en = Say(v, "en", 300), es = Say(v, "es", 300); if (en != null && es != null) p.notes[k.Key] = new[] { en, es }; }
                foreach (var o in Rows(d, "boards"))
                {
                    var b = new BoardKind { Name = Say(o, "n"), Socket = Say(o, "s"), Fits = Words(o, "fits"), Ddr = Words(o, "ddr"), M2 = Num(o, "m2", 0, 9), Stick = Num(o, "stick", 0, 1024), W = Num(o, "w", 0, 1000) };
                    if (b.Name != null && Regex.IsMatch(b.Name, @"^[A-Z]{1,3}\d{2,4}[A-Z]?$") && b.Socket != null && b.Fits.Length > 0 && b.Ddr.Length > 0 && b.Stick > 0 && b.W > 0) p.Boards.Add(b);
                }
                foreach (var o in Rows(d, "cpus"))
                {
                    var c = new Chip { Name = Say(o, "n"), Socket = Say(o, "s"), Gen = Say(o, "g"), P = Num(o, "p", 0, 512), E = Num(o, "e", 0, 512), T = Num(o, "t", 0, 1024), W = Num(o, "w", 0, 1000), Core = Num(o, "core", 0, 2000), X3d = Yes(o, "x3d"), Used = Yes(o, "used"), Use = Say(o, "use") ?? "", Since = Day(o, "since"), Win11 = true, Usd = Usd(Of(o, "usd")) };
                    if (c.Name != null && c.Socket != null && c.Gen != null && c.P > 0 && c.T >= c.Cores && c.W > 0 && c.Core > 0) p.Cpus.Add(c);
                }
                foreach (var o in Rows(d, "gpus").Concat(Rows(d, "older")))
                {
                    var g = new Card { Name = Say(o, "n"), I = Num(o, "i", 0, 5000), W = Num(o, "w", 0, 1500), Gb = Num(o, "gb", 0, 512), Psu = Num(o, "psu", 0, 3000), Use = Say(o, "buy"), X8 = Yes(o, "x8"), Rebar = Yes(o, "rebar"), Pin16 = Yes(o, "pin16"), Slot = Yes(o, "slot"), Since = Day(o, "since"), Usd = Usd(Of(o, "usd")), Used = Usd(Of(o, "used")) };
                    if (g.Name != null && g.I > 0 && g.W > 0 && g.Psu > 0) p.Cards.Add(g);
                }
                foreach (var o in Rows(d, "memory")) { var m = new Stick { Name = Say(o, "n"), Ddr = Say(o, "ddr"), Form = Say(o, "form"), Since = Day(o, "since") }; if (m.Name != null && m.Ddr != null && m.Form != null) p.Memory.Add(m); }
                foreach (var o in Rows(d, "ssds")) { var s = new Ssd { Name = Say(o, "n"), Was = Say(o, "was"), Kind = Say(o, "kind"), Use = Say(o, "use") ?? "", Pcie = Num(o, "pcie", 0, 9), Mbs = Num(o, "mbs", 0, 200000), Since = Day(o, "since"), Usd = Sizes(Of(o, "usd")) }; if (s.Name != null && (s.Kind == "sata" || s.Kind == "nvme" && s.Pcie > 0) && s.Mbs > 0) p.Ssds.Add(s); }
                foreach (var o in Rows(d, "hdds")) if (Say(o, "n") != null) { p.Hdds.Add(Say(o, "n")); p.HddUsd[Say(o, "n")] = Sizes(Of(o, "usd")); }
                foreach (var o in Rows(d, "psus")) { var w = Of(o, "w") as IEnumerable; var s = new Supply { Name = Say(o, "n"), W = w == null ? new int[0] : w.OfType<int>().Where(x => x >= 200 && x <= 3000).ToArray(), Usd = Sizes(Of(o, "usd")) }; if (s.Name != null && s.W.Length > 0) p.Psus.Add(s); }
                foreach (var o in Rows(d, "wifi")) { var w = new WifiCard { Name = Say(o, "n"), Form = Say(o, "form"), Gen = Num(o, "gen", 0, 20), GenName = Say(o, "name"), Since = Day(o, "since"), Usd = Usd(Of(o, "usd")) }; if (w.Name != null && w.Form != null && w.Gen > 0 && w.GenName != null) p.Wifi.Add(w); }
                foreach (var o in Rows(d, "bundles")) { var b = new Bundle { Board = Say(o, "board"), Cpu = Say(o, "cpu"), Ddr = Say(o, "ddr"), Use = Say(o, "use") ?? "", Usd = Usd(Of(o, "usd")) }; if (b.Board != null && b.Ddr != null && p.Cpus.Any(c => c.Name == b.Cpu)) p.Bundles.Add(b); }
                var cool = Of(d, "cooler") as Dictionary<string, object>;
                if (cool != null) { p.Cooler = Say(cool, "n"); p.CoolerMm = Num(cool, "mm", 0, 400); p.CoolerUsd = Usd(Of(cool, "usd")); }
                foreach (var o in Rows(d, "kits")) { var k = new Kit { Ddr = Say(o, "ddr"), Form = Say(o, "form"), Gb = Num(o, "gb", 0, 4096), Usd = Usd(Of(o, "usd")) }; if (k.Ddr != null && k.Form != null && k.Gb > 0 && k.Usd != null) p.Kits.Add(k); }
                foreach (var o in Rows(d, "screens")) { var s = new ScreenCost { H = Num(o, "h", 0, 9000), Hz = Num(o, "hz", 0, 2000), Usd = Usd(Of(o, "usd")) }; if (s.H > 0 && s.Hz > 0 && s.Usd != null) p.ScreenCosts.Add(s); }
                p.ReadModels(d); p.ReadNew(d); p.ReadLaptops(d); p.ReadExact(d);
                return p.Boards.Count == 0 || p.Cpus.Count == 0 || p.Cards.Count(c => c.Use != null) == 0 || p.Memory.Count == 0 || p.Ssds.Count == 0 ? null : p;
            }
            catch (Exception ex) { Util.Log("Parts list: can't be read: " + ex.Message); return null; }
        }

        internal static object Of(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) ? v : null; }
        internal static IEnumerable<Dictionary<string, object>> Rows(Dictionary<string, object> d, string k, int most = 500) { var a = Of(d, k) as IEnumerable; return a == null || a is string ? Enumerable.Empty<Dictionary<string, object>>() : a.OfType<Dictionary<string, object>>().Take(most); }
        internal static bool Yes(Dictionary<string, object> d, string k) { return true.Equals(Of(d, k)); }
        static string[] Words(Dictionary<string, object> d, string k) { return (Say(d, k, 100) ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); }

        // Names go on the screen and into an online search, so: one line of ordinary characters, not too long, and no web address.
        internal static string Say(Dictionary<string, object> d, string k, int most = 60)
        {
            var s = Of(d, k) as string;
            if (s == null) return null;
            s = s.Trim();
            return s.Length == 0 || s.Length > most || s.Any(char.IsControl) || s.IndexOf("://", StringComparison.Ordinal) >= 0 || s.IndexOf("www.", StringComparison.OrdinalIgnoreCase) >= 0 ? null : s;
        }

        internal static int Num(Dictionary<string, object> d, string k, int least, int most) { var v = Of(d, k); return v is int && (int)v >= least && (int)v <= most ? (int)v : 0; }

        internal static DateTime? Day(Dictionary<string, object> d, string k)
        {
            DateTime t;
            return DateTime.TryParseExact(Of(d, k) as string, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) && t.Year >= 2020 && t.Year < 2100 ? t : (DateTime?)null;
        }

        // ---- Where it comes from ----

        internal static string Url = "https://raw.githubusercontent.com/" + Updater.Repo + "/main/assets/parts.json";
        internal static string Saved { get { return Path.Combine(Util.AppDir, "parts.json"); } }
        internal static Func<string> Fetch = () => Download(Url, Most);   // the self-test puts a stand-in here

        static string BuiltInText()
        {
            using (var s = typeof(PartList).Assembly.GetManifestResourceStream("parts"))
            using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
        }

        public static PartList BuiltIn() { return Parse(BuiltInText()); }

        // Asks GitHub for the file, the way any website is opened. Nothing about the PC or its parts is sent.
        internal static string Download(string url, int most)
        {
            if (!Net.Online()) return null;
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var rq = (HttpWebRequest)WebRequest.Create(url);
            rq.UserAgent = "CantosPCTuner/" + Updater.CurrentText; rq.Timeout = 8000; rq.ReadWriteTimeout = 8000;
            rq.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            rq.AutomaticDecompression = DecompressionMethods.GZip;
            using (var rs = rq.GetResponse())
            using (var sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
            {
                var buf = new char[most + 1]; int n = 0, got;
                while (n < buf.Length && (got = sr.Read(buf, n, buf.Length - n)) > 0) n += got;
                return n > most ? null : new string(buf, 0, n);
            }
        }

        // The newest list there is. online: whether to ask GitHub first; asked tells whether it answered with a list that can be used.
        public static PartList Newest(bool online, out bool asked)
        {
            asked = false;
            PartList best = BuiltIn(), other; var inside = best.Date;
            try { if (File.Exists(Saved) && (other = Parse(File.ReadAllText(Saved, Encoding.UTF8))) != null && other.Date > best.Date) best = other; }
            catch (Exception ex) { Util.Log("Parts list: the saved copy can't be read: " + ex.Message); }
            if (!online) return best;
            try
            {
                string text = Fetch();
                other = Parse(text);
                if (other == null) return best;
                asked = true;
                if (other.Date >= inside)   // also over a saved one: a list with a wrong date can be put right that way
                {
                    best = other;
                    try { Directory.CreateDirectory(Util.AppDir); File.WriteAllText(Saved, text, new UTF8Encoding(false)); } catch (Exception ex) { Util.Log("Parts list: can't be saved: " + ex.Message); }
                }
            }
            catch (Exception ex) { Util.Log("Parts list: GitHub didn't answer: " + ex.Message); }
            return best;
        }

        // ---- Finding this PC's own parts in it ----

        public BoardKind Board(string name)
        {
            return string.IsNullOrEmpty(name) ? null : Boards.FirstOrDefault(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        // The chipset from the motherboard's name ("MPG Z490 GAMING", "B550M-A", "PRIME X670E-PRO", and "P8Z77-V" on old ASUS boards) or from the name Windows
        // has for it ("Intel(R) LPC Controller (Z490) - 0685"). The longest name that fits wins: B650E before B650.
        public BoardKind BoardIn(string text)
        {
            return Boards.Where(b => Regex.IsMatch(text ?? "", @"(?<![A-Za-z0-9])(?:P8)?" + b.Name + @"(?![0-9])(?!E(?![A-Za-z]))", RegexOptions.IgnoreCase)).OrderByDescending(b => b.Name.Length).FirstOrDefault();
        }

        // The graphics card with the longest name that's in the text ("RTX 4070 SUPER" before "RTX 4070"); of two with the same
        // name, the one with this much memory.
        public Card CardIn(string text, long vram)
        {
            string t = Regex.Replace(ThisPc.Clean(text), @"\s+", " ");
            var hits = Cards.Where(c => Regex.IsMatch(t, @"(?<![A-Za-z0-9])" + Regex.Escape(c.Name) + @"(?![A-Za-z0-9])(?! (?:Ti|SUPER|XT|XTX|GRE)\b)", RegexOptions.IgnoreCase)).ToList();
            if (hits.Count == 0) return null;
            int longest = hits.Max(c => c.Name.Length); double gb = vram / 1073741824.0;
            return hits.Where(c => c.Name.Length == longest).OrderBy(c => gb > 0 ? Math.Abs(c.Gb - gb) : 0).First();
        }

        // This PC's processor, from the name Windows has for it. One that's in the list is taken from there (so new ones are
        // known too); older ones from the way Intel and AMD number them.
        public Chip ChipOf(string name, int cores, int threads)
        {
            string s = " " + Regex.Replace(ThisPc.Clean(name), @"\s+", " ") + " ";
            var c = new Chip { Name = ThisPc.Clean(name), P = Math.Max(1, cores), T = Math.Max(cores, threads) };
            var known = Everyone.Where(x => s.IndexOf(" " + x.Name + " ", StringComparison.OrdinalIgnoreCase) >= 0).OrderByDescending(x => x.Name.Length).FirstOrDefault();
            if (known != null) { c.Socket = known.Socket; c.Gen = known.Gen; c.P = known.P; c.E = known.E; c.T = known.T; c.W = known.W; c.Core = known.Core; c.X3d = known.X3d; c.Win11 = known.Socket == "LGA1155" || known.Socket == "LGA1150" || known.Socket == "LGA1151" ? false : true; return c; }

            Match m;
            if ((m = Regex.Match(s, @" Core Ultra X?[3579] (?:Pro )?(\d)(\d\d)([A-Z]*) (Plus )?", RegexOptions.IgnoreCase)).Success)
            {
                string tail = m.Groups[3].Value.ToUpperInvariant(); c.Win11 = true; c.Core = 160;
                c.Mobile = Regex.IsMatch(tail, "[HUV]") || m.Groups[1].Value != "2";
                if (!c.Mobile) { c.Socket = "LGA1851"; c.Gen = "u2" + (m.Groups[4].Success ? "+" : ""); Split(c, int.Parse(m.Groups[2].Value) >= 60 ? 8 : 6); }
                return c;
            }
            if (Regex.IsMatch(s, @" Core [3579] \d{3}[A-Z]+ ", RegexOptions.IgnoreCase)) { c.Mobile = true; c.Win11 = true; c.Core = 118; return c; }   // Core 5 120U and the like
            if (Regex.IsMatch(s, @" i[79]-(?:38|39|48|49|58|59|68|69)\d\d[KX]* | i[579]-\d{4,5}XE? ", RegexOptions.IgnoreCase)) { c.Socket = "X"; c.Core = 85; c.Win11 = null; return c; }   // Intel's big boards for workstations
            if ((m = Regex.Match(s, @" (?:Celeron|Pentium|Processor|Atom)(?: Silver| Gold)? (?:([NJ])(\d)(\d+)|x\d-?\w+|Z\d+) ", RegexOptions.IgnoreCase)).Success)
            {
                c.Mobile = true; bool small = m.Groups[1].Success && m.Groups[3].Length < 3, mid = m.Groups[1].Success && !small && m.Groups[2].Value[0] >= '4'; c.Core = small ? 88 : mid ? 52 : 34; c.Win11 = small || mid; return c;
            }
            if ((m = Regex.Match(s, @" (?:Core )?i[3579]-(\d{3,5})([A-Z]*\d?) ", RegexOptions.IgnoreCase)).Success)
            {
                string no = m.Groups[1].Value, tail = m.Groups[2].Value.ToUpperInvariant();
                int gen = no.Length == 5 ? int.Parse(no.Substring(0, 2)) : no.Length == 4 ? no[0] - '0' : 1;
                if (no.Length == 4 && no[0] == '1') gen = int.Parse(no.Substring(0, 2));   // i7-1165G7, i5-1235U
                c.Mobile = no.Length == 4 && no[0] == '1' || Regex.IsMatch(tail, "[HUYGMPQ]");
                c.Win11 = gen >= 8;
                Intel(c, gen, c.Mobile);
                if (gen >= 12 && c.T > 0 && c.T < 2 * cores) Split(c, c.T - cores);   // only the fast cores do two things at once
                return c;
            }
            if ((m = Regex.Match(s, @" (?:Pentium|Celeron) (?:Gold |Silver )?G(\d)(\d)\d\d", RegexOptions.IgnoreCase)).Success)
            {
                int a = m.Groups[1].Value[0] - '0', b = m.Groups[2].Value[0] - '0';
                int gen = a >= 7 || a == 6 && b == 9 ? 12 : a == 6 || a == 5 && b == 9 ? 10 : a == 5 || a == 4 && b == 9 ? 8 : a == 4 && b >= 5 ? 7 : a == 4 || a == 3 && b == 9 ? 6 : a == 3 ? 4 : 0;
                if (gen > 0) { c.Win11 = gen >= 8; Intel(c, gen, false); }
                return c;
            }
            if ((m = Regex.Match(s, @" Ryzen (?:Threadripper|AI|Z\d)", RegexOptions.IgnoreCase)).Success) { bool ai = !m.Value.EndsWith("ripper", StringComparison.OrdinalIgnoreCase); c.Mobile = ai; c.Win11 = ai ? true : (bool?)null; c.Core = ai ? 150 : 0; c.Socket = ai ? null : "TR"; return c; }
            if ((m = Regex.Match(s, @" Ryzen [3579] (?:PRO )?(\d)(\d)\d\d([A-Z0-9]*) ", RegexOptions.IgnoreCase)).Success)
            {
                int k = m.Groups[1].Value[0] - '0'; string tail = m.Groups[3].Value.ToUpperInvariant();
                c.X3d = tail.Contains("X3D"); c.Apu = tail.StartsWith("G"); c.Mobile = Regex.IsMatch(tail, "^(H|U|C)") || k == 6;
                int zen = k == 1 || k == 2 && c.Apu ? 10 : k == 2 || k == 3 && (c.Apu || c.Mobile) ? 11 : k == 3 || k == 4 ? 20 : k == 5 || k == 6 ? 30 : k == 7 || k == 8 ? 40 : 50;
                c.Gen = zen == 10 ? "zen1" : zen == 11 ? "zen1+" : "zen" + zen / 10; c.Core = zen == 10 ? 78 : zen == 11 ? 84 : zen == 20 ? 100 : zen == 30 ? (c.Apu ? 112 : 121) : zen == 40 ? 146 : 158;
                c.Win11 = zen >= 11; if (c.Mobile) c.Core *= 0.85; else c.Socket = zen >= 40 ? "AM5" : "AM4";
                return c;
            }
            if (Regex.IsMatch(s, @" Athlon (?:PRO )?(?:200GE|220GE|240GE|300GE|320GE|3000G) ", RegexOptions.IgnoreCase)) { c.Socket = "AM4"; c.Gen = "zen1"; c.Core = 75; c.Win11 = s.IndexOf("3000G", StringComparison.OrdinalIgnoreCase) >= 0 || s.Contains("300GE"); return c; }
            if (Regex.IsMatch(s, @" FX(?:\(tm\))?-?\s?\d{4}| Phenom | Athlon II | A(?:4|6|8|10|12)-\d{4}| Core 2 | Core2 | Pentium (?:Dual|D|4)\b", RegexOptions.IgnoreCase)) { c.Core = 48; c.Win11 = false; c.Socket = "old"; }
            return c;
        }

        static void Split(Chip c, int fast) { int all = c.P; if (fast > 0 && fast < all) { c.P = fast; c.E = all - fast; } }

        static readonly int[] intel = { 0, 55, 68, 72, 80, 84, 92, 96, 100, 103, 106, 116, 138, 150, 155 };

        static void Intel(Chip c, int gen, bool mobile)
        {
            if (gen < 1 || gen >= intel.Length) { c.Win11 = gen >= 8 ? true : (bool?)null; return; }
            c.Core = intel[gen] * (mobile ? 0.8 : 1);
            if (mobile) return;
            c.Gen = "i" + gen;
            c.Socket = gen == 1 ? "old" : gen <= 3 ? "LGA1155" : gen <= 5 ? "LGA1150" : gen <= 7 ? "LGA1151" : gen <= 9 ? "LGA1151-2" : gen <= 11 ? "LGA1200" : "LGA1700";
        }
    }
}
