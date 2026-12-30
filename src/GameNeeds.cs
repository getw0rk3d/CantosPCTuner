using System;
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
    // What a game's maker asks for, once as the least and once as recommended. The names are those of the parts list,
    // "GTX 1060 6GB / RX 580 8GB": any one of them is enough, so the slowest one counts.
    class Need
    {
        public string Gpu, Cpu; public int Ram, Vram, Cores, Lines;   // GB, GB, cores when no processor is named, and the lines of the picture it's meant for (0: 1080)
        public double CardI, ArcI, Chip;                              // worked out from the names with the parts list; 0: not known
        public bool Any { get { return CardI > 0 || ArcI > 0 || Chip > 0 || Ram > 0 || Cores > 0; } }

        public void Measure(PartList p)
        {
            CardI = ArcI = Chip = 0;
            foreach (var n in Names(Gpu)) { double i = Needs.Speed(n, p); if (i <= 0) continue; if (n.StartsWith("Arc")) ArcI = ArcI == 0 ? i : Math.Min(ArcI, i); else CardI = CardI == 0 ? i : Math.Min(CardI, i); }
            foreach (var n in Names(Cpu)) { double g = Ad.Known(n, p).Game; if (g > 0) Chip = Chip == 0 ? g : Math.Min(Chip, g); }
        }

        internal static string[] Names(string s) { return (s ?? "").Split(new[] { " / " }, StringSplitOptions.RemoveEmptyEntries); }
        // "GTX 1060 6 GB or RX 580 8 GB"
        internal static string Or(string s) { var n = Names(s).Select(x => Regex.Replace(x, @"(\d)GB$", "$1 GB")).ToArray(); return n.Length < 2 ? string.Join("", n) : L.F("{0} or {1}", string.Join(", ", n.Take(n.Length - 1)), n[n.Length - 1]); }

        public string Say()
        {
            var l = new List<string>();
            if (Cpu != null) l.Add(Or(Cpu)); else if (Cores > 0) l.Add(L.F("a processor with {0} cores", Cores));
            if (Gpu != null) l.Add(Or(Gpu)); if (Vram > 0) l.Add(L.F("{0} GB on the graphics card", Vram)); if (Ram > 0) l.Add(L.F("{0} GB of memory", Ram));
            return string.Join("; ", l);
        }
    }

    class GameInfo
    {
        public string Name; public string[] Also = new string[0]; public int Id, Gb; public bool Ssd, Rays, Secure; public Need Min, Rec;
        public bool Known { get { return Min != null && Min.Any || Rec != null && Rec.Any; } }
    }

    // Reads the requirements the way makers write them on Steam: "Intel Core i5-6600K or AMD Ryzen R5 1600, GeForce 1060 6GB…".
    static class Needs
    {
        const RegexOptions I = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        static int N(string s) { int n; return int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n) ? n : 0; }

        // How fast one of the names is, on the scale of the parts list. 0: not known.
        public static double Speed(string name, PartList p)
        {
            var m = Regex.Match(name, @"^(.+?)(?: (\d+)GB)?$"); string n = m.Groups[1].Value; int gb = N(m.Groups[2].Value);
            var c = p.Cards.Where(x => x.Name.Equals(n, StringComparison.OrdinalIgnoreCase)).OrderBy(x => gb > 0 ? Math.Abs(x.Gb - gb) : x.I).FirstOrDefault();
            return c != null ? c.I : n == "Intel UHD" ? 5 : n == "Intel HD" ? 3 : n == "Intel Iris Xe" ? 15 : n == "Radeon Vega 11" ? 12 : 0;
        }

        static string Clean(string html)
        {
            string s = Regex.Replace(html ?? "", @"<br\s*/?>|</li>|</p>|</div>", "\n", I); s = WebUtility.HtmlDecode(Regex.Replace(s, "<[^>]*>", ""));
            return Regex.Replace(Regex.Replace(Regex.Replace(s, @"[®™\uFEFF\u200B]|\((?:R|TM)\)|(?<=\bCore )TM\b", " "), @"[‐‑–—]", "-"), @"[ \t\u00A0\u3000]+", " ");
        }

        static string Part(string text, string label) { return string.Join(" | ", Regex.Matches(text, @"^\s*(?:" + label + @")\s*:\s*(.*)$", I | RegexOptions.Multiline).Cast<Match>().Select(m => m.Groups[1].Value.Trim())); }

        // Every graphics card named, as the parts list writes it.
        internal static List<string> Cards(string s, PartList p)
        {
            var l = new List<string>(); string maker = "";
            foreach (Match m in Regex.Matches(s, @"\b(?<mk>nvidia|geforce|gforce|amd|ati|radeon|intel)\b|\b(?<in>UHD|Iris(?: Xe| Plus)?|(?<=Intel )HD)(?:\s*Graphics)?(?:\s*\w?\d{1,4})?\b|(?<![\w.])(?<pre>RTX|GTX|GT|RX|R9|R7|R5|HD|Arc)?[\s-]*(?<no>(?:RX )?Vega[\s-]*(?:11|56|64)|[AB]\d{3}|\d{3,4})(?:(?<=\d)[\s-]*(?<tail>Ti Super|TiS?|Super|XTX|XT|GRE|x(?!\d))(?![a-z\d]))?(?![\d.]|\s*(?:GB|MB|Mhz|p\b|x\s*\d|SP\b|points|series))(?:[\s,(-]*(?<gb>\d{1,2})\s*GB?\b)?", I))
            {
                if (m.Groups["mk"].Success) { maker = m.Groups["mk"].Value.ToLowerInvariant(); continue; }
                if (m.Groups["in"].Success) { string v = m.Groups["in"].Value.ToUpperInvariant(); l.Add(v.StartsWith("IRIS") ? "Intel Iris Xe" : v == "UHD" ? "Intel UHD" : "Intel HD"); continue; }
                string pre = m.Groups["pre"].Value.ToUpperInvariant(), no = m.Groups["no"].Value, tail = m.Groups["tail"].Value; bool amd = maker == "amd" || maker == "ati" || maker == "radeon";
                if (no.IndexOf("Vega", StringComparison.OrdinalIgnoreCase) >= 0) { string v = Regex.Match(no, @"\d+").Value; l.Add(v == "11" ? "Radeon Vega 11" : "RX Vega " + v); continue; }
                tail = tail.Length == 0 ? "" : " " + (tail.Equals("ti", StringComparison.OrdinalIgnoreCase) ? "Ti" : tail.ToUpperInvariant().StartsWith("TI") ? "Ti SUPER" : tail.ToUpperInvariant());
                if (tail == " X") tail = pre.StartsWith("R") && pre.Length == 2 ? "X" : "";
                var pres = char.IsLetter(no[0]) ? new[] { "Arc" } : pre.Length > 0 ? new[] { pre } : amd ? new[] { "RX", "HD", "R9", "R7" } : maker == "intel" ? new string[0] : new[] { "RTX", "GTX", "GT" };
                if (pre == "R7" || pre == "R9") pres = new[] { "R9", "R7" };   // "R7 270X" is an R9
                string name = pres.Select(q => q + " " + no.ToUpperInvariant() + tail).FirstOrDefault(q => p.Cards.Any(c => c.Name.Equals(q, StringComparison.OrdinalIgnoreCase)));
                if (name == null) continue;
                var kinds = p.Cards.Where(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList(); int gb = N(m.Groups["gb"].Value);
                l.Add(kinds[0].Name + (kinds.Count > 1 && kinds.Any(c => c.Gb == gb) ? " " + gb + "GB" : ""));
            }
            return l.Distinct().Where(n => Speed(n, p) > 0).Take(5).ToList();
        }

        // Every processor named.
        internal static List<string> Chips(string s)
        {
            var l = new List<string>();
            foreach (Match m in Regex.Matches(s, @"(?:\bcore\s*|\b)i([3579])[\s-]*(\d{3,5})[\s-]?(KF|KS|K|F|T|U|HK|HQ|H|S)?\b|\b(?:Ryzen|R)[\s-]*(?:R?([3579])[\s-]+)?(\d{4})\s?(X3D|XT|X|G|GE)?\b(?!\s*series)|\bR([3579]) (\d{4})(X)?\b|\bFX[\s-]?(\d{4})\b|\bPentium (G\d{4})\b|\b(Phenom)\b|\b(Core\s?2)\b(?!\s?[.,]\d|\s?GHz)|\bCore Ultra ([3579]) (\d{3}\w*)", I))
            {
                var g = m.Groups;
                if (g[1].Success) l.Add("Core i" + g[1].Value + "-" + g[2].Value + g[3].Value.ToUpperInvariant());
                else if (g[5].Success) { char d = g[5].Value[1]; if (g[5].Value[0] == '0') continue; l.Add("Ryzen " + (g[4].Success ? g[4].Value : d <= '3' ? "3" : d <= '6' ? "5" : d <= '8' ? "7" : "9") + " " + g[5].Value + g[6].Value.ToUpperInvariant()); }
                else if (g[7].Success) l.Add("Ryzen " + g[7].Value + " " + g[8].Value + g[9].Value.ToUpperInvariant());
                else if (g[10].Success) l.Add("FX-" + g[10].Value);
                else if (g[11].Success) l.Add("Pentium " + g[11].Value.ToUpperInvariant());
                else if (g[14].Success) l.Add("Core Ultra " + g[14].Value + " " + g[15].Value.ToUpperInvariant());
                else l.Add(g[12].Success ? "Phenom II" : "Core 2");
            }
            return l.Distinct().Take(4).ToList();
        }

        static int Gb(string s) { var m = Regex.Match(s, @"(\d+(?:[.,]\d+)?)\s*(?:SSD\s*)?(GB|G\b|MB|TB)", I); if (!m.Success) return 0; double v = double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture); string u = m.Groups[2].Value.ToUpperInvariant(); return (int)Math.Min(4000, Math.Ceiling(u == "MB" ? v / 1024 : u == "TB" ? v * 1000 : v)); }

        static Need One(string text, PartList p)
        {
            string gpu = Part(text, "Graphics|Video(?: Card)?"), cpu = Part(text, "Processor|CPU"), more = gpu + " | " + Part(text, "Additional Notes|Storage|Hard Drive"); var n = new Need();
            var c = Cards(gpu, p); n.Gpu = c.Count == 0 ? null : string.Join(" / ", c); var h = Chips(cpu); n.Cpu = h.Count == 0 ? null : string.Join(" / ", h);
            if (h.Count == 0) { var k = Regex.Match(cpu, @"\b(?:(dual)|(quad))[\s-]*core|\b(\d{1,2})[\s-]*(?:physical |hardware )?(?:cores?|cpu threads)\b", I); if (k.Success) n.Cores = k.Groups[1].Success ? 2 : k.Groups[2].Success ? 4 : N(k.Groups[3].Value) <= 16 ? N(k.Groups[3].Value) : 0; }
            n.Ram = Gb(Part(text, "Memory|RAM")); if (n.Ram > 256) n.Ram = 0;
            more = Regex.Replace(more, @"[^.|\n]*(?:HD Texture|\b4K\b[^.|\n]*VRAM|VRAM[^.|\n]*\b4K\b)[^.|\n]*", " ", I);   // what a sharper picture or a texture pack asks for isn't what the game asks for
            var v = Regex.Match(more, @"(\d{1,2})\s*GB?\+?\s*(?:or more\s*)?(?:of\s*)?(?:dedicated\s*|video\s*)?(?:VRAM|video ?(?:ram|memory)|graphics memory|dedicated memory|(?<=dedicated )memory)|VRAM\s*:?\s*\(?(\d{1,2})\s*GB|video card must be (\d) GB", I); if (v.Success) n.Vram = N(v.Groups[1].Value + v.Groups[2].Value + v.Groups[3].Value); if (n.Vram > 24) n.Vram = 0;
            if (!Regex.IsMatch(more, @"1080p|1920\s*x\s*1080|full ?hd", I)) n.Lines = Regex.IsMatch(more, @"1440p|2560\s*x\s*1440", I) ? 1440 : Regex.IsMatch(more, @"2160p|3840\s*x\s*2160|\b4K\b", I) ? 2160 : 0;
            n.Measure(p); return n.Any ? n : null;
        }

        // From the two texts of Steam's shop page. Null: nothing in them that can be compared.
        public static GameInfo Read(string name, int id, string least, string better, PartList p)
        {
            string a = Clean(least), b = Clean(better), notes = Part(a, "Additional Notes|Storage|Hard Drive|Graphics|OS"); var g = new GameInfo { Name = Regex.Replace(Clean(name), @"\s+", " ").Trim(), Id = id, Min = One(a, p), Rec = One(b, p) };
            g.Gb = Gb(Part(a + "\n", "Storage|Hard Drive|Hard Disk Space")); int more = Gb(Part(b, "Storage|Hard Drive|Hard Disk Space")); if (more > g.Gb) g.Gb = more;
            g.Ssd = Regex.IsMatch(notes, @"SSD (?:storage |drive )?(?:is )?required|requires? (?:an? )?SSD|installed on an? SSD|\d+\s*GB SSD|SSD GB", I); g.Rays = Regex.IsMatch(notes, @"ray\s?tracing[ -]*(?:capable|required)", I); g.Secure = Regex.IsMatch(notes, @"secure boot|TPM 2", I);
            if (g.Rec != null) { if (g.Min != null && g.Rec.Ram < g.Min.Ram) g.Rec.Ram = g.Min.Ram; }
            return g.Known ? g : null;
        }
    }

    // The games of "Will my games run?": one more text file on GitHub (assets/games.json), read like the parts list. Games that
    // aren't in it can be asked of Steam's shop, one at a time and only when somebody presses the button; those answers stay on this PC.
    class GameList
    {
        const int Most = 1024 * 1024;
        public DateTime Date; public List<GameInfo> Games = new List<GameInfo>(); public List<GuardInfo> Guards = new List<GuardInfo>();
        readonly Dictionary<int, GameInfo> ids = new Dictionary<int, GameInfo>(); readonly Dictionary<string, GameInfo> names = new Dictionary<string, GameInfo>(StringComparer.Ordinal);

        internal static string Url = "https://raw.githubusercontent.com/" + Updater.Repo + "/main/assets/games.json";
        internal static Func<string> Fetch = () => PartList.Download(Url, Most);          // the self-test puts stand-ins here
        internal static Func<string, string> Steam = u => PartList.Download(u, Most);
        internal static string Saved { get { return Path.Combine(Util.AppDir, "games.json"); } }
        internal static string Own { get { return Path.Combine(Util.AppDir, "mygames.json"); } }

        // Letters and digits only, and without what makers put behind a name.
        internal static string Key(string name)
        {
            string s = Regex.Replace((name ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormD), @"\p{Mn}|[®™'’]", ""); s = Regex.Replace(s, @"[^a-z0-9]+", " ").Trim(); string was;
            do { was = s; s = Regex.Replace(s, @"^the | (?:edition|remastered|complete|definitive|deluxe|ultimate|standard|gold|enhanced|legacy|anniversary|goty|game of the year|directors cut|launcher|online|pc|beta|2026|early access)$", ""); } while (s != was && s.Length > 0); return s.Replace(" ", "");
        }

        void Add(GameInfo g) { Games.RemoveAll(x => g.Id > 0 && x.Id == g.Id); Games.Add(g); if (g.Id > 0) ids[g.Id] = g; foreach (var n in new[] { g.Name }.Concat(g.Also)) { string k = Key(n); if (k.Length > 0) names[k] = g; exact[Letters(n)] = g; } }

        // Two editions of one game can ask for different parts, so the whole name goes first.
        readonly Dictionary<string, GameInfo> exact = new Dictionary<string, GameInfo>();
        static string Letters(string n) { return Regex.Replace((n ?? "").ToLowerInvariant(), @"[^\p{L}\d]", ""); }

        public GameInfo Find(string name, string steamId = null) { GameInfo g; int id; return steamId != null && int.TryParse(steamId, NumberStyles.None, CultureInfo.InvariantCulture, out id) && ids.TryGetValue(id, out g) || exact.TryGetValue(Letters(name), out g) || names.TryGetValue(Key(name), out g) ? g : null; }

        public void Alias(string name, GameInfo g) { string k = Key(name); if (k.Length > 0) names[k] = g; }

        // Games with all of these words in their name (or in one of the other names people use).
        public List<GameInfo> Search(string words)
        {
            var w = Regex.Split((words ?? "").ToLowerInvariant(), @"[^\p{L}\d]+").Where(x => x.Length > 0).ToArray(); if (w.Length == 0) return new List<GameInfo>(); string whole = string.Concat(w);
            return Games.Where(g => new[] { g.Name }.Concat(g.Also).Any(n => { string k = Regex.Replace(n.ToLowerInvariant().Normalize(NormalizationForm.FormD), @"\p{Mn}|[^a-z0-9]", ""); return w.All(k.Contains) || k.Contains(whole); })).OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        public static GameList Parse(string text, PartList p)
        {
            if (string.IsNullOrEmpty(text) || text.Length > Most) return null;
            try
            {
                var d = new JavaScriptSerializer { MaxJsonLength = Most, RecursionLimit = 12 }.DeserializeObject(text) as Dictionary<string, object>; if (d == null || PartList.Num(d, "format", 0, 99) != 1) return null;
                var date = PartList.Day(d, "date"); if (date == null) return null; var l = new GameList { Date = date.Value };
                foreach (var o in PartList.Rows(d, "games", 2000))
                {
                    var g = new GameInfo { Name = PartList.Say(o, "n", 80), Id = PartList.Num(o, "id", 1, int.MaxValue), Gb = PartList.Num(o, "gb", 0, 4000), Ssd = PartList.Yes(o, "ssd"), Rays = PartList.Yes(o, "rays"), Secure = PartList.Yes(o, "secure"), Min = One(o, "min", p), Rec = One(o, "rec", p) };
                    g.Also = (PartList.Say(o, "also", 120) ?? "").Split(new[] { " / " }, StringSplitOptions.RemoveEmptyEntries); if (g.Name != null && g.Known) l.Add(g);
                }
                foreach (var o in PartList.Rows(d, "guards", 200))
                {
                    Func<string, string[]> of = k => (PartList.Say(o, k, 60) ?? "").Split(' ').Where(x => GuardInfo.Known.Contains(x)).ToArray(); string when = PartList.Say(o, "when", 12), url = GuardInfo.Page(PartList.Of(o, "url") as string);
                    var g = new GuardInfo { Name = PartList.Say(o, "n", 80), Must = of("must"), Able = of("able"), May = of("may"), When = GuardInfo.Whens.Any(w => w[0] == when) ? when : null, Url = url, Also = (PartList.Say(o, "also", 120) ?? "").Split(new[] { " / " }, StringSplitOptions.RemoveEmptyEntries) }; if (g.Name != null && g.Must.Length > 0) l.Guards.Add(g);
                }
                return l.Games.Count == 0 ? null : l;
            }
            catch (Exception ex) { Util.Log("Games list: can't be read: " + ex.Message); return null; }
        }

        static Need One(Dictionary<string, object> o, string k, PartList p)
        {
            var d = PartList.Of(o, k) as Dictionary<string, object>; if (d == null) return null;
            var n = new Need { Gpu = PartList.Say(d, "gpu", 160), Cpu = PartList.Say(d, "cpu", 160), Ram = PartList.Num(d, "ram", 1, 256), Vram = PartList.Num(d, "vram", 1, 64), Cores = PartList.Num(d, "cores", 1, 32), Lines = PartList.Num(d, "h", 480, 4320) }; n.Measure(p); return n.Any ? n : null;
        }

        static string BuiltInText() { using (var s = typeof(GameList).Assembly.GetManifestResourceStream("games")) using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd(); }
        public static GameList BuiltIn(PartList p) { return Parse(BuiltInText(), p); }

        // The newest list there is, with what Steam answered before.
        public static GameList Newest(PartList p, bool online)
        {
            GameList best = BuiltIn(p), other; var inside = best.Date;
            try { if (File.Exists(Saved) && (other = Parse(File.ReadAllText(Saved, Encoding.UTF8), p)) != null && other.Date > best.Date) best = other; } catch (Exception ex) { Util.Log("Games list: the saved copy can't be read: " + ex.Message); }
            if (online) try { string text = Fetch(); other = Parse(text, p); if (other != null && other.Date >= inside) { best = other; Keep(Saved, text); } } catch (Exception ex) { Util.Log("Games list: GitHub didn't answer: " + ex.Message); }
            try { if (File.Exists(Own) && (other = Parse(File.ReadAllText(Own, Encoding.UTF8), p)) != null) { best.mine = other; foreach (var g in other.Games) if (best.Find(g.Name, g.Id.ToString(CultureInfo.InvariantCulture)) == null) best.Add(g); } } catch (Exception ex) { Util.Log("Games list: Steam's answers can't be read: " + ex.Message); }
            return best;
        }

        GameList mine;
        static void Keep(string file, string text) { try { Directory.CreateDirectory(Util.AppDir); File.WriteAllText(file, text, new UTF8Encoding(false)); } catch (Exception ex) { Util.Log("Games list: can't be saved: " + ex.Message); } }

        // ---- Steam's shop ----

        internal static string FindUrl(string words) { return "https://store.steampowered.com/api/storesearch/?cc=us&l=english&term=" + Uri.EscapeDataString(words); }
        internal static string PageUrl(int id) { return "https://store.steampowered.com/api/appdetails?cc=us&l=english&appids=" + id.ToString(CultureInfo.InvariantCulture); }

        // The game Steam finds for these words: the one with that name, otherwise the first. 0: none.
        internal static int FindId(string words)
        {
            var d = new JavaScriptSerializer { MaxJsonLength = Most }.DeserializeObject(Steam(FindUrl(words)) ?? "") as Dictionary<string, object>; if (d == null) return 0; string key = Key(words);
            var all = PartList.Rows(d, "items", 50).Select(o => new { id = PartList.Num(o, "id", 1, int.MaxValue), n = PartList.Say(o, "name", 200) }).Where(x => x.id > 0 && x.n != null).ToList(); var hit = all.FirstOrDefault(x => Key(x.n) == key) ?? all.FirstOrDefault(x => key.Length > 2 && Key(x.n).Contains(key)) ?? all.FirstOrDefault(x => Key(x.n).Length > 3 && key.Contains(Key(x.n))); return hit == null ? 0 : hit.id;
        }

        // Asks Steam what this game needs and keeps the answer. Null: Steam doesn't have it, or its page says nothing that can be compared.
        public GameInfo Ask(int id, PartList p)
        {
            var d = new JavaScriptSerializer { MaxJsonLength = Most }.DeserializeObject(Steam(PageUrl(id)) ?? "") as Dictionary<string, object>; if (d == null) return null;
            var x = PartList.Of(d, id.ToString(CultureInfo.InvariantCulture)) as Dictionary<string, object>; x = x == null || !PartList.Yes(x, "success") ? null : PartList.Of(x, "data") as Dictionary<string, object>; if (x == null) return null;
            var r = PartList.Of(x, "pc_requirements") as Dictionary<string, object>; if (r == null) return null;
            var g = Needs.Read(PartList.Say(x, "name", 80) ?? "Steam " + id, id, PartList.Of(r, "minimum") as string, PartList.Of(r, "recommended") as string, p); if (g == null) return null;
            Add(g); if (mine == null) mine = new GameList { Date = DateTime.Today }; mine.Add(g); while (mine.Games.Count > 500) mine.Games.RemoveAt(0); Keep(Own, mine.ToText()); return g;
        }

        static string Q(string s) { return new JavaScriptSerializer().Serialize(s); }
        static string Text(Need n)
        {
            var l = new List<string>(); if (n.Gpu != null) l.Add("\"gpu\": " + Q(n.Gpu)); if (n.Cpu != null) l.Add("\"cpu\": " + Q(n.Cpu)); if (n.Cores > 0) l.Add("\"cores\": " + n.Cores); if (n.Ram > 0) l.Add("\"ram\": " + n.Ram); if (n.Vram > 0) l.Add("\"vram\": " + n.Vram); if (n.Lines > 0) l.Add("\"h\": " + n.Lines); return "{ " + string.Join(", ", l) + " }";
        }

        internal static string Row(GameInfo g)
        {
            return "    { \"n\": " + Q(g.Name) + (g.Also.Length > 0 ? ", \"also\": " + Q(string.Join(" / ", g.Also)) : "") + (g.Id > 0 ? ", \"id\": " + g.Id : "") + (g.Gb > 0 ? ", \"gb\": " + g.Gb : "") + (g.Ssd ? ", \"ssd\": true" : "") + (g.Rays ? ", \"rays\": true" : "") + (g.Secure ? ", \"secure\": true" : "") + (g.Min != null ? ",\n      \"min\": " + Text(g.Min) : "") + (g.Rec != null ? ",\n      \"rec\": " + Text(g.Rec) : "") + " }";
        }

        internal string ToText() { return "{\n  \"format\": 1,\n  \"date\": \"" + Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "\",\n  \"games\": [\n" + string.Join(",\n", Games.Select(Row)) + "\n  ]\n}\n"; }
    }
}
