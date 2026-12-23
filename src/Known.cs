using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace PCTuner
{
    // Power supplies, coolers and cases by brand and model. Windows can't see any of them, so somebody types what's on the label,
    // and this says what it is: whether it's sold with that many watts, its badge, its plugs, how long the maker stands behind it,
    // how tall a cooler is and how much room a case has. The facts come from the parts list ("supplies", "coolers", "cases").
    class Model
    {
        public string Name, By; public string[][] Find; public bool[] Sure;   // Find: every word of one of them has to be there. Sure: also in an ad with other parts

        // "RM750e", "RM 750e", "220-G6-0750-X1": capital letters and digits, split at everything else.
        internal static List<string> Words(string s) { return Regex.Matches((s ?? "").ToUpperInvariant(), "[A-Z0-9]+").Cast<Match>().Select(m => m.Value).ToList(); }

        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, List<string>> split = new System.Collections.Concurrent.ConcurrentDictionary<string, List<string>>();
        static List<string> Split(string brand) { return split.GetOrAdd(brand, Words); }

        internal void Read(string find)
        {
            var l = (find ?? "").Split(new[] { " / " }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            Sure = l.Select(x => !x.StartsWith("=", StringComparison.Ordinal)).ToArray(); Find = l.Select(x => x.TrimStart('=').ToUpperInvariant().Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries)).ToArray();
        }

        // The words, and each two beside each other as one.
        internal static HashSet<string> Joined(List<string> typed) { return new HashSet<string>(typed.Concat(typed.Zip(typed.Skip(1), (a, b) => a + b)), StringComparer.Ordinal); }

        // How well it fits what was typed, 0: not at all. watts: the number inside its name, when it has one there.
        internal int Fits(HashSet<string> all, bool alone, out int watts)
        {
            watts = 0; int best = 0;
            for (int i = 0; i < Find.Length; i++)
            {
                if (!alone && !Sure[i]) continue;
                int score = 0, w = 0;
                foreach (var word in Find[i])
                {
                    int at = word.IndexOf("{0}", StringComparison.Ordinal); bool ok = false;
                    if (at < 0) { ok = all.Contains(word); score += word.Length + 1; }
                    else
                    {
                        string a = word.Substring(0, at), b = word.Substring(at + 3);
                        foreach (var t in all)
                        {
                            if (t.Length < a.Length + b.Length + 3 || !t.StartsWith(a, StringComparison.Ordinal) || !t.EndsWith(b, StringComparison.Ordinal)) continue;
                            string n = t.Substring(a.Length, t.Length - a.Length - b.Length).TrimStart('0'); int v; if (n.Length < 3 || n.Length > 4 || !int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out v) || v < 150 || v > 3000) continue;
                            ok = true; w = v; break;
                        }
                        score += a.Length + b.Length + 1;
                    }
                    if (!ok) { score = 0; break; }
                }
                if (score > best) { best = score; watts = w; }
            }
            return best;
        }

        // The one that was meant. A model of another brand than the one that was typed doesn't count.
        internal static T Best<T>(IEnumerable<T> l, string typed, IEnumerable<string> brands, bool alone, Func<T, int, bool> also = null) where T : Model
        {
            var words = Words(typed); if (words.Count == 0) return null; string by = Brand(words, brands); var all = Joined(words); T best = null; int top = 0; bool right = false;
            foreach (var m in l)
            {
                if (by != null && m.By != null && !m.By.Equals(by, StringComparison.OrdinalIgnoreCase)) continue;
                int w, score = m.Fits(all, alone, out w); if (score == 0) continue; bool r = also == null || also(m, w);
                if (score > top || score == top && r && !right) { best = m; top = score; right = r; }
            }
            return best;
        }

        // The maker's name in it. "be quiet!" is also written as one word.
        internal static string Brand(List<string> words, IEnumerable<string> brands)
        {
            var all = Joined(words); return brands.OrderByDescending(b => b.Length).FirstOrDefault(b => { var w = Split(b); return w.All(all.Contains) || w.Count > 1 && all.Contains(string.Concat(w)); });
        }
    }

    class SupplyModel : Model
    {
        public int[] W; public string Eff, Atx, Mod; public bool Plug, Sfx, Newer; public int Years; public string[] Warn;   // Newer: a later edition of the same name can do more
        public string At(int w) { return Regex.Replace(Name.Replace("{0}", w > 0 ? w.ToString(CultureInfo.InvariantCulture) : ""), @"\s+(W\b)?|-(?=\s|$)", m => w > 0 ? m.Value : " ").Trim(); }
    }
    class CoolerModel : Model { public string Kind; public int Mm; public Cost Usd; }
    class CaseModel : Model { public int Card, Cooler; public Cost Usd; }

    partial class PartList
    {
        public List<SupplyModel> SupplyModels = new List<SupplyModel>(); public List<CoolerModel> CoolerModels = new List<CoolerModel>(); public List<CaseModel> CaseModels = new List<CaseModel>(); public List<string> PowerMakers = new List<string>();

        void ReadModels(Dictionary<string, object> d)
        {
            foreach (var o in Rows(d, "supplies"))
            {
                var w = Of(o, "w") as IEnumerable; var warn = Of(o, "warn") as Dictionary<string, object>;
                var m = new SupplyModel { Name = Say(o, "n"), By = Say(o, "by"), W = w == null || w is string ? new int[0] : w.OfType<int>().Where(x => x >= 200 && x <= 3000).ToArray(), Eff = Say(o, "eff"), Atx = Say(o, "atx", 12), Mod = Say(o, "mod"), Plug = Yes(o, "plug"), Sfx = Yes(o, "sfx"), Newer = Yes(o, "newer"), Years = Num(o, "years", 0, 30) };
                if (warn != null && Say(warn, "en", 300) != null && Say(warn, "es", 300) != null) m.Warn = new[] { Say(warn, "en", 300), Say(warn, "es", 300) };
                if (m.Eff != null && !MyParts.Badges.Contains(m.Eff)) m.Eff = null; if (m.Mod != "full" && m.Mod != "semi" && m.Mod != "no") m.Mod = null;
                m.Read(Say(o, "find", 200)); if (m.Name != null && m.Name.Contains("{0}") && m.By != null && m.Find.Length > 0) SupplyModels.Add(m);
            }
            var more = Of(d, "makers") as IEnumerable; PowerMakers = SupplyModels.Select(m => m.By).Concat(more == null || more is string ? new string[0] : more.OfType<string>().Where(x => x.Length > 1 && x.Length <= 40)).Distinct().ToList();
            foreach (var o in Rows(d, "coolers")) { var m = new CoolerModel { Name = Say(o, "n"), Kind = Say(o, "kind"), Mm = Num(o, "mm", 20, 250), Usd = Usd(Of(o, "usd")) }; m.Read(Say(o, "find", 200)); if (m.Name != null && m.Find.Length > 0 && MyParts.Coolers.Contains(m.Kind)) CoolerModels.Add(m); }
            foreach (var o in Rows(d, "cases")) { var m = new CaseModel { Name = Say(o, "n"), Card = Num(o, "card", 100, 600), Cooler = Num(o, "cooler", 30, 250), Usd = Usd(Of(o, "usd")) }; m.Read(Say(o, "find", 200)); if (m.Name != null && m.Find.Length > 0 && m.Card > 0) CaseModels.Add(m); }
        }

        public CoolerModel CoolerIn(string typed, bool alone = true) { return Model.Best(CoolerModels, typed, new string[0], alone); }
        public CaseModel CaseIn(string typed) { return Model.Best(CaseModels, typed, new string[0], true); }
    }

    // One power supply: what's known about it, from its name or from what somebody read on the label.
    class Psu
    {
        public SupplyModel Model; public string Typed = "", Brand, Eff, Atx, Mod; public int Watts, Years; public bool? Plug; public bool Sfx;
        public string Name { get { return Model == null ? Typed : Model.At(Watts); } }
        public bool Bare { get { return Regex.IsMatch(Typed, @"^\d+\s*(?:w|watts?|vatios)?$", RegexOptions.IgnoreCase); } }   // only a number
        public bool WrongWatts { get { return Model != null && Watts > 0 && Model.W.Length > 0 && !Model.W.Contains(Watts); } }
        public string Warn { get { return Model == null || Model.Warn == null ? null : Model.Warn[L.Es ? 1 : 0]; } }

        // alone: the words are about a power supply and nothing else.
        public static Psu Of(string typed, PartList p, bool alone = true)
        {
            typed = Regex.Replace(typed ?? "", @"\s+", " ").Trim(); var words = PCTuner.Model.Words(Regex.Replace(typed, @"80\s?(?:\+|plus)", " ", RegexOptions.IgnoreCase)); int inName = 0; var x = new Psu { Typed = typed, Brand = PCTuner.Model.Brand(words, p.PowerMakers) };
            var loose = words.Select(w => Regex.Match(w, @"^0?(\d{3,4})W?$")).Where(m => m.Success).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).Where(v => v >= 150 && v <= 3000).ToList();
            var best = PCTuner.Model.Best(p.SupplyModels, string.Join(" ", words), p.PowerMakers, alone, (m, w) => m.W.Length == 0 || (w > 0 ? m.W.Contains(w) : loose.Any(m.W.Contains)));
            if (best != null) { best.Fits(PCTuner.Model.Joined(words), alone, out inName); x.Model = best; x.Brand = best.By; x.Eff = best.Eff; x.Atx = best.Atx; x.Mod = best.Mod; x.Years = best.Years; x.Sfx = best.Sfx; if (best.Plug) x.Plug = true; }
            var used = best == null ? new HashSet<string>() : new HashSet<string>(best.Find.SelectMany(f => f)); var free = words.Where(w => !used.Contains(w)).Select(w => Regex.Match(w, @"^0?(\d{3,4})W?$")).Where(m => m.Success).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
            x.Watts = inName > 0 ? inName : best == null ? MyParts.WattsIn(typed) : best.W.Length > 0 && free.Any(best.W.Contains) ? free.First(best.W.Contains) : free.FirstOrDefault(v => v >= 150 && v <= 3000);
            if (best == null)
            {
                var badge = Regex.Match(typed, @"\b(Titanium|Platinum|Gold|Silver|Bronze|White)\b", RegexOptions.IgnoreCase); if (badge.Success) x.Eff = MyParts.Badges.First(b => b.Equals(badge.Value, StringComparison.OrdinalIgnoreCase));
                var atx = Regex.Match(typed, @"\bATX\s?(?:v)?(3\.[01])", RegexOptions.IgnoreCase); if (atx.Success) x.Atx = atx.Groups[1].Value;
            }
            if (Regex.IsMatch(typed, @"\bATX\s?v?3\.1", RegexOptions.IgnoreCase)) x.Atx = "3.1";
            if (Regex.IsMatch(typed, @"12V-?2x6|12VHPWR|PCIE\s?5", RegexOptions.IgnoreCase)) x.Plug = true;
            if (Regex.IsMatch(typed, @"\bSFX", RegexOptions.IgnoreCase)) x.Sfx = true;
            return x;
        }

        // "80 PLUS Gold · ATX 3.1 · has the cable for new graphics cards (12V-2x6) · 7 years of warranty"
        public string Facts { get { return string.Join(" · ", FactList); } }
        public List<string> FactList
        {
            get
            {
                var l = new List<string>();
                if (Eff == "none") l.Add(L.T("no 80 PLUS badge")); else if (Eff != null) l.Add("80 PLUS " + Eff);
                if (Atx != null) l.Add("ATX " + Atx);
                if (Plug == true) l.Add(L.T("has the cable for new graphics cards (12V-2x6)")); else if (Plug == false) l.Add(L.T("no cable for new graphics cards (12V-2x6)"));
                if (Sfx) l.Add(L.T("small size (SFX)"));
                if (Mod != null) l.Add(L.T(Mod == "full" ? "all cables can be taken off" : Mod == "semi" ? "most cables can be taken off" : "fixed cables"));
                if (Years > 0) l.Add(L.F("{0} years of warranty", Years));
                return l;
            }
        }

        // How good it is, from things anyone can check: how long the maker stands behind it, and the badge. "" when neither is known.
        public string Level
        {
            get
            {
                if (Years >= 10) return L.F("That's one of the better ones: its maker stands behind it for {0} years.", Years);
                if (Years >= 7) return L.F("That's a good one: its maker stands behind it for {0} years.", Years);
                if (Years >= 5) return L.F("That's a solid one for everyday use: its maker stands behind it for {0} years.", Years);
                if (Years > 0) return L.F("That's a simple one: its maker gives only {0} years. Don't use it to its limit.", Years);
                if (Eff == "none" || Eff == "White") return L.T("That's a simple one. Don't use it to its limit.");
                if (Eff == "Gold" || Eff == "Platinum" || Eff == "Titanium") return L.T("The badge says it wastes little power. It doesn't say how well it's built: a long warranty does.");
                return "";
            }
        }
        // Simple ones get what the graphics card's maker asks for, without counting it closely.
        public bool Simple { get { return Years > 0 && Years < 5 || Years == 0 && (Eff == "none" || Eff == "White") || Warn != null; } }

        // What was typed, understood: the line under the box.
        public string Say(out Sev sev)
        {
            sev = Sev.Good; string w = L.F("{0} watts", Watts), facts = Facts;
            if (Watts == 0) { sev = Sev.Warn; return Model != null ? L.F("{0}, but with how many watts? Type the number with a W on its label too.", Model.At(0)) : L.T("How many watts? Type the number with a W on its label."); }
            if (WrongWatts) { sev = Sev.Warn; return L.F("The list doesn't know a {0} with {1} watts, only with {2}. Look at the label again.", Model.At(0), Watts, string.Join(", ", Model.W)); }
            if (Model != null) { if (Warn != null) sev = Sev.Warn; return L.F("{0}, {1} watts", Name, Watts) + (facts.Length > 0 ? ": " + facts : "") + ". " + (Warn ?? Level) + (Model.Newer && Plug != true ? " " + L.T("It was sold for years. The newer edition is made for ATX 3.1 and has the cable for new graphics cards: its label says so.") : ""); }
            sev = Sev.Info;
            if (Bare) return w + ". " + L.T("Add the brand and the model from the label: two with the same number can be very different.");
            return w + (facts.Length > 0 ? ": " + facts : "") + ". " + (Brand != null ? L.F("It's from {0}, but which model? Type the name on the label, like {1}.", Brand, Example(Brand)) : L.T("This model isn't in the list. Look it up, and fill in what its page or its label says."));
        }

        static string Example(string by) { return by == "Corsair" ? "RM750e" : by == "EVGA" ? "750 GQ" : by == "Seasonic" ? "Focus GX-750" : by == "Thermaltake" ? "Toughpower GF3" : by == "MSI" ? "MAG A750GL" : "Pure Power 12 M 750 W"; }
    }

    static partial class Ad
    {
        // A kit's part number says how many sticks it has, how big, which kind and how fast: "CMK16GX4M2B3200C16" is 2 x 8 GB DDR4-3200.
        internal static string Kit(string part)
        {
            Match m = Match.Empty; Func<int, int> n = i => N(m.Groups[i].Value); Func<int, int, string, int, string> say = (sticks, each, ddr, mhz) => sticks < 1 || each < 1 || each > 128 ? null : sticks + "x" + each + " GB DDR" + ddr + (mhz >= 800 && mhz <= 10000 ? "-" + mhz : "");
            string s = (part ?? "").ToUpperInvariant();
            m = Regex.Match(s, @"\bCM[A-Z]{1,2}(\d{1,3})GX([345])M(\d)[A-Z]\d?(\d{4})[CZ]\d\d"); if (m.Success) return n(3) == 0 || n(1) % n(3) != 0 ? null : say(n(3), n(1) / n(3), m.Groups[2].Value, n(4));                    // Corsair
            m = Regex.Match(s, @"\bF([34])-(\d{4})C\d\d([SDQ])-(\d{1,3})G"); if (m.Success) { int k = m.Groups[3].Value == "S" ? 1 : m.Groups[3].Value == "D" ? 2 : 4; return n(4) % k != 0 ? null : say(k, n(4) / k, m.Groups[1].Value, n(2)); }   // G.Skill
            m = Regex.Match(s, @"\bF5-(\d{4})[A-Z]\d{4}[A-Z](\d{2})GX?(\d)?"); if (m.Success) return say(m.Groups[3].Success ? n(3) : 1, n(2), "5", n(1));
            m = Regex.Match(s, @"\b(?:KF|HX)([345])(\d\d)[CLS]\d\d[A-Z0-9]*?(?:K(\d))?[/-](\d{1,3})\b"); if (m.Success) { int k = m.Groups[3].Success ? Math.Max(1, n(3)) : 1; return n(4) % k != 0 ? null : say(k, n(4) / k, m.Groups[1].Value, n(2) * 100); }   // Kingston
            m = Regex.Match(s, @"\bCT(?:(\d)K)?(\d{1,2})G(48|52|56|60|64)C\d\d[A-Z]*[US]\d"); if (m.Success) return say(m.Groups[1].Success ? n(1) : 1, n(2), "5", n(3) * 100);                                                             // Crucial
            m = Regex.Match(s, @"\bCT(?:(\d)K)?(\d{1,2})G4[DSX]F[A-Z]?[A-Z0-9]\d?(21|24|26|29|32)\d?A?"); if (m.Success) return say(m.Groups[1].Success ? n(1) : 1, n(2), "4", 0);
            m = Regex.Match(s, @"\bBL(\d)K(\d{1,2})G(\d\d)C\d\d[US]4"); if (m.Success) return say(n(1), n(2), "4", n(3) * 100);
            m = Regex.Match(s, @"\bT[A-Z0-9]{2,5}D([345])(\d{1,3})G(\d{4})HC\d\d[A-Z]?(DC|SC|QC)\d\d"); if (m.Success) { int k = m.Groups[4].Value == "SC" ? 1 : m.Groups[4].Value == "DC" ? 2 : 4; return n(2) % k != 0 ? null : say(k, n(2) / k, m.Groups[1].Value, n(3)); }   // TeamGroup
            return null;
        }

        // Puts what a part number means behind it, so the rest reads it like any other ad.
        static string Kits(string text)
        {
            return Regex.Replace(text, @"\b(?:CM|F[345]-|KF|HX|CT|BL|T)[A-Za-z0-9]+(?:[/-][A-Za-z0-9]+)*", m => { string k = Kit(m.Value); return k == null ? m.Value : k + " "; }, I);
        }
    }
}
