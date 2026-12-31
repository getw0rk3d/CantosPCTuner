using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace PCTuner
{
    // What something costs in US dollars, new, without tax: the range seen in US shops on the date of the prices (PartList.Prices).
    // Hi = Lo: only the lowest price is known. They come from the parts list; nothing is looked up while somebody reads it.
    class Cost
    {
        public int Lo, Hi;
        public bool From { get { return Hi <= Lo; } }
        public static Cost Of(int lo, int hi) { return new Cost { Lo = lo, Hi = Math.Max(lo, hi) }; }

        // "$1,500", and in Spanish "US$1,500": "$" alone means pesos in many countries.
        public static string Usd(int n) { return (L.Es ? "US$" : "$") + n.ToString("N0", CultureInfo.InvariantCulture); }
        public string Range { get { return (From ? L.F("from about {0}", Usd(Lo)) : L.F("about {0} to {1}", Usd(Lo), Usd(Hi))) + Money.Also(Lo, From ? Lo : Hi); } }
        public static string Big(string s) { return s.Length == 0 ? s : char.ToUpper(s[0], L.Culture) + s.Substring(1); }
    }

    partial class PartList
    {
        // Every board and card is looked for with a pattern of its own. .NET only keeps 15 of them ready, and making one again takes far longer than using it.
        static PartList() { if (Regex.CacheSize < 700) Regex.CacheSize = 700; }

        public DateTime Prices;   // when the prices were looked up
        public class Kit { public string Ddr, Form; public int Gb; public Cost Usd; }
        public class ScreenCost { public int H, Hz; public Cost Usd; }
        public List<Kit> Kits = new List<Kit>(); public List<ScreenCost> ScreenCosts = new List<ScreenCost>(); public Cost CoolerUsd;
        public Dictionary<string, Dictionary<int, Cost>> HddUsd = new Dictionary<string, Dictionary<int, Cost>>();

        // Prices older than a year say nothing any more.
        public bool Priced { get { return Prices > DateTime.MinValue && (DateTime.Today - Prices).TotalDays < 366; } }
        public string PriceDay { get { return L.F("US shops, {0}", Prices.ToString("Y", L.Culture)) + ((DateTime.Today - Prices).TotalDays > 120 ? "; " + L.T("they may have changed a lot") : ""); } }

        static Cost Usd(object o)
        {
            var a = o as System.Collections.IEnumerable; if (a == null || o is string) return null;
            var n = a.OfType<int>().ToList(); return n.Count < 1 || n.Count > 2 || n.Any(x => x < 5 || x > 20000) || n.Count == 2 && n[1] < n[0] ? null : Cost.Of(n[0], n[n.Count - 1]);
        }

        // Prices for each size: { "1000": [150, 180], "2000": [280] }
        static Dictionary<int, Cost> Sizes(object o)
        {
            var r = new Dictionary<int, Cost>(); var d = o as Dictionary<string, object>; if (d == null) return r;
            foreach (var x in d) { int k; var c = Usd(x.Value); if (c != null && int.TryParse(x.Key, NumberStyles.None, CultureInfo.InvariantCulture, out k) && k > 0) r[k] = c; }
            return r;
        }

        static Cost At(Dictionary<int, Cost> d, int size) { Cost c; return d != null && d.TryGetValue(size == 1024 ? 1000 : size == 2048 ? 2000 : size == 512 || size == 480 ? 500 : size == 960 ? 1000 : size, out c) ? c : null; }

        // The cheapest to the dearest of several products that do the same.
        static Cost Span(IEnumerable<Cost> all) { var l = all.Where(c => c != null).ToList(); return l.Count == 0 ? null : Cost.Of(l.Min(c => c.Lo), l.Max(c => c.Hi)); }

        // What a part costs new. Null: not in the list (no longer sold new, or no price found). text: the words it was read from.
        public Cost Price(Found x, string text)
        {
            if (!Priced || x == null) return null;
            switch (x.Key)
            {
                case "graphics": return x.Card == null || x.OtherGb || x.Laptop ? null : x.Card.Usd;
                case "processor":
                    if (x.Chip == null) return null; string n = x.Chip.Name ?? "";
                    var c = Everyone.FirstOrDefault(q => q.Name.Equals(n, StringComparison.OrdinalIgnoreCase)); if (c != null) return c.Usd;
                    c = Everyone.FirstOrDefault(q => q.Name.Equals(n + "F", StringComparison.OrdinalIgnoreCase)); return c == null || c.Usd == null ? null : Cost.Of(c.Usd.Lo, c.Usd.Lo);   // with graphics of its own it costs a little more
                case "board": var b = Mains.Where(q => text != null && text.IndexOf(q.Name, StringComparison.OrdinalIgnoreCase) >= 0).OrderByDescending(q => q.Name.Length).FirstOrDefault(); return b == null ? null : b.Usd;
                case "memory":
                    if (x.Ddr == null || x.Gb == 0 || x.Server) return null; int all = x.Gb * Math.Max(1, x.Sticks); string form = x.Laptop ? "laptop" : "desktop";
                    var k = Kits.FirstOrDefault(q => q.Ddr == x.Ddr && q.Form == form && q.Gb == all); return k == null ? null : k.Usd;
                case "drives":
                    var s = Ssds.FirstOrDefault(q => text != null && (text.IndexOf(q.Name, StringComparison.OrdinalIgnoreCase) >= 0 || q.Was != null && text.IndexOf(q.Was, StringComparison.OrdinalIgnoreCase) >= 0));
                    if (s != null) return At(s.Usd, x.Gb);
                    if (x.Kind == "hdd") return Span(HddUsd.Values.Select(d => At(d, x.Gb)));
                    return x.Kind == "nvme" ? Span(Ssds.Where(q => q.Kind == "nvme" && q.Pcie == 4).Select(q => At(q.Usd, x.Gb))) : x.Kind == "sata" ? Span(Ssds.Where(q => q.Kind == "sata").Select(q => At(q.Usd, x.Gb))) : null;
                case "power": if (x.Psu != null) { var own = Psus.FirstOrDefault(q => q.Usd != null && q.Usd.ContainsKey(x.Watts) && Psu.Of(q.At(x.Watts), this).Model == x.Psu.Model); if (own != null) return own.Usd[x.Watts]; } return Span(Psus.Select(q => At(q.Usd, x.Watts)));
                case "wifi": var w = Wifi.FirstOrDefault(q => text != null && text.IndexOf(q.Name.Split(' ').Last(), StringComparison.OrdinalIgnoreCase) >= 0); return w == null ? null : w.Usd;
                case "case": var box = text == null ? null : CaseIn(text); return box == null ? null : box.Usd;
                case "cooler": var air = text == null ? null : CoolerIn(text); if (air != null && air.Usd != null) return air.Usd; return Cooler != null && text != null && Regex.IsMatch(text, Regex.Escape(Regex.Replace(Cooler, @"^\S+ ", "")), RegexOptions.IgnoreCase) ? CoolerUsd : null;
                case "screen": if (x.Model != null && x.Model.Usd != null) return x.Model.Usd; var m = ScreenCosts.FirstOrDefault(q => q.H == x.H && x.Hz >= q.Hz && x.Hz < q.Hz * 1.4); return m == null ? null : m.Usd;
                default: return null;
            }
        }

        public Cost Price(string buy)
        {
            Cost c; lock (known) if (known.TryGetValue(buy, out c)) return c;
            c = Price(Part(buy), buy); lock (known) known[buy] = c; return c;
        }
        readonly Dictionary<string, Cost> known = new Dictionary<string, Cost>(StringComparer.Ordinal);

        // Several parts together. missing: those without a price.
        public Cost Sum(IEnumerable<string> buy, out List<string> missing)
        {
            int lo = 0, hi = 0; missing = new List<string>();
            foreach (var b in buy) { var c = Price(b); if (c == null) missing.Add(b); else { lo += c.Lo; hi += c.Hi; } }
            return lo == 0 ? null : Cost.Of(lo, hi);
        }
    }

    partial class Adviser
    {
        // The line with the price on everything that's offered, and which card gives the most speed for the money.
        void PutPrices(List<Upgrade> l)
        {
            if (!p.Priced) return;
            foreach (var u in l) foreach (var o in u.Offers) o.Price = PriceLine(o);
            var cards = l.Where(u => u.Key == "graphics").SelectMany(u => u.Offers).Select(o => new { o, c = p.Part(o.Buy[0]) }).Where(x => x.c != null && x.c.Card != null && x.c.Card.Usd != null).ToList();
            if (cards.Count >= 3) cards.OrderByDescending(x => x.c.Card.I / (double)x.c.Card.Usd.Lo).First().o.Value = true;
        }

        string PriceLine(Offer o)
        {
            if (!p.Priced || o.Buy == null || o.Buy.Length == 0) return null;
            if (o.Sizes != null && o.Buy.Length == 1)
            {
                var each = o.Sizes.Select(s => new { s, c = p.Price(Regex.Replace(o.Buy[0], @" \d+ [GT]B$", " " + Tb(s))) }).Where(x => x.c != null).ToList();
                return each.Count == 0 ? null : string.Join("; ", each.Select(x => Tb(x.s) + ": " + x.c.Range)) + " (" + p.PriceDay + ")";
            }
            List<string> missing; var sum = p.Sum(o.Buy, out missing); if (sum == null) return null;
            if (missing.Count > 0 && o.Buy.Length - missing.Count == 1) return PartName(o.Buy.First(b => !missing.Contains(b))) + ": " + sum.Range + " (" + p.PriceDay + "). " + L.F("No price known for: {0}.", string.Join(", ", missing.Select(PartName)));
            string say = Cost.Big(o.Buy.Length > 1 ? L.F("together {0}", sum.Range) : sum.Range) + " (" + p.PriceDay + ")";
            return missing.Count == 0 ? say : say + ". " + L.F("No price known for: {0}.", string.Join(", ", missing.Select(PartName)));
        }
        string PartName(string buy) { var x = p.Part(buy); return x == null ? buy : x.Name; }

        // Is what somebody asks for it a fair price? text: the whole ad.
        internal string Deal(List<Found> found, string text, out Sev sev)
        {
            sev = Sev.Info; int asked = Ad.Price(text); if (asked == 0 || found.Count == 0 || !p.Priced) return null;
            bool fresh = Regex.IsMatch(text, @"\bsealed\b|\bunopened\b|brand.new|\bnew in box\b|\bBNIB\b|\bnuev[oa]s?\b|\bsellad[oa]s?\b|(?<!like )(?<!as )(?<!almost )\bnew\b(?! (?:for|is|costs?|at|one)\b)", RegexOptions.IgnoreCase) && !Regex.IsMatch(text, @"\bused\b|like new|como nuev[oa]|\busad[oa]", RegexOptions.IgnoreCase);
            string head = L.F("They ask {0}.", Cost.Usd(asked)) + " "; var one = found.Count == 1 ? found[0] : null; var card = one == null ? null : one.Card;
            string careful = " " + L.T("Be careful: pay only after you've seen it working, and never in advance.");
            var costs = found.Select(x => p.Price(x, text)).ToList(); string say;
            if (card != null && card.Used != null && !fresh)
            {
                int lo = card.Used.From ? (int)(card.Used.Lo * 0.85) : card.Used.Lo, hi = card.Used.From ? (int)(card.Used.Lo * 1.15) : card.Used.Hi; string others = L.F("Others ask {0} for a used one ({1}).", card.Used.From ? L.F("about {0}", Cost.Usd(card.Used.Lo)) : card.Used.Range, L.F("ads in the US, {0}", p.Prices.ToString("Y", L.Culture)));
                if (asked < lo * 0.55) { sev = Sev.Warn; say = L.T("That's suspiciously cheap.") + " " + others + careful; }
                else if (asked < lo) { sev = Sev.Good; say = L.T("That's a good price.") + " " + others; }
                else if (asked <= hi) { sev = Sev.Good; say = L.T("That's a normal price.") + " " + others; }
                else { sev = Sev.Warn; say = L.T("That's more than others ask.") + " " + others; }
            }
            else if (costs.Any(c => c == null)) { if (card == null || card.I < 1) return head + L.T("The parts list has no price for it, so compare with other ads."); say = L.T("The parts list has no price for it, so compare with other ads."); }
            else
            {
                var n = Cost.Of(costs.Sum(c => c.Lo), costs.Sum(c => c.Hi)); string shops = L.F("New it costs {0} ({1}).", n.Range, p.PriceDay); int top = n.From ? (int)(n.Lo * 1.15) : n.Hi;
                if (asked > top) { sev = Sev.Warn; say = L.T(fresh ? "That's more than in a shop." : "That's more than a new one costs.") + " " + shops; }
                else if (fresh) { sev = asked < n.Lo * 0.6 ? Sev.Warn : Sev.Good; say = L.T(asked < n.Lo * 0.6 ? "That's suspiciously cheap." : asked < n.Lo * 0.95 ? "That's a good price." : "That's a normal price.") + " " + shops + (sev == Sev.Warn ? careful : ""); }
                else if (asked < n.Lo * 0.3) { sev = Sev.Warn; say = L.T("That's suspiciously cheap.") + " " + shops + careful; }
                else if (asked >= n.Lo * 0.8) { sev = Sev.Warn; say = L.T("That's nearly as much as a new one, which has a warranty.") + " " + shops; }
                else { sev = Sev.Good; say = L.T(asked < n.Lo * 0.5 ? "That's a good price for a used one." : "That's a normal price for a used one.") + " " + shops; }
            }
            // For the same money, a new card that's at least as fast?
            if (card != null && !fresh && !Fixed)
            {
                var alt = p.Cards.Where(c => c.Usd != null && c.Use != null && !(c.Name == card.Name && c.Gb == card.Gb) && c.I >= card.I * 0.95 && c.Usd.Lo <= asked * 1.05 && (!Small || c.Slot) && (!c.Rebar || Rebar)).OrderByDescending(c => c.I).FirstOrDefault();
                if (alt != null) { say += " " + L.F(alt.I >= card.I * 1.1 ? "For about that money there's a new {0} ({1}): it's faster and has a warranty." : "For about that money there's a new {0} ({1}): it's as fast and has a warranty.", alt.Name, alt.Usd.Range); if (sev == Sev.Good) sev = Sev.Info; }
            }
            return head + say;
        }
    }

    static partial class Ad
    {
        // An amount of money in dollars: "$250", "250$", "USD 250", "US$ 1,200", "asking 250". Not other money (RD$, MX$, €).
        static readonly Regex money = new Regex(@"(?<![A-Za-z\d])(?:(?:US\s?)?\$|USD\s?\$?|US\$)\s?(\d{1,3}(?:,\d{3})+|\d{1,5})(?:\.\d{2})?(?![\d])|(?<![A-Za-z\d.,$])(\d{1,3}(?:,\d{3})+|\d{2,5})(?:\.\d{2})?\s?(?:\$(?!\s?\d)|USD\b(?!\s?\$?\d)|dollars?\b|bucks\b|d[oó]lares\b)|\b(?:asking(?: price)?|price|precio|pido|vendo (?:en|a|por))\s*:?\s*(?:is |de )?(\d{2,5})(?![\d,.]*\s?(?:GB|TB|W|watts?|MHz|Hz|mm|x))\b", I);
        static readonly Regex other = new Regex(@"\b(?:RD|MX|AR|CO|CL|C|CA|A|AU|R|S/)\s?\$|€|£|\bpesos\b|\b(?:DOP|MXN|COP|ARS|CLP|EUR|GBP|CAD|AUD)\b|\bsoles\b", I);
        static readonly Regex notAsked = new Regex(@"(?:\bwas|retails?(?: for| at)?|msrp|\bpaid|original(?:ly)?|\bcosts?(?: me)?|\bworth|sells? (?:for|at)|\bnew (?:for|is|at|they(?:'re| are))|regular(?:ly)?|bought (?:it )?(?:for|at)|antes|costaba|cost[oó]|pagu[eé]|nuev[oa] (?:cuesta|vale|a|en)|shipping|env[ií]o|deposit[oa]?)\W{0,4}(?:price\W{0,3}|precio\W{0,3})?(?:is |of |about |around |de )?$", I);

        static int Amount(Match m) { return N((m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value).Replace(",", "")); }

        // What the ad asks, in US dollars. 0: it doesn't say, or it's in other money.
        public static int Price(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return 0; if (text.Length > Most) text = text.Substring(0, Most); if (other.IsMatch(text)) return 0;
            foreach (Match m in money.Matches(text))
            {
                int v = Amount(m); string before = text.Substring(Math.Max(0, m.Index - 40), Math.Min(40, m.Index)), after = text.Substring(m.Index + m.Length, Math.Min(14, text.Length - m.Index - m.Length));
                if (v < 5 || v > 20000 || notAsked.IsMatch(before) || Regex.IsMatch(after, @"^\s*(?:off|shipping|de env[ií]o|de descuento)\b", I)) continue;
                return v;
            }
            return 0;
        }

        // Amounts of money aren't part numbers: "$560 for the card".
        static string NoMoney(string text) { return money.Replace(text, m => new string(' ', m.Length)); }
    }
}
