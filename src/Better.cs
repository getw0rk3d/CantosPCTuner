using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace PCTuner
{
    // The heads-up for This PC → What can I upgrade?: once a day the hourly look (Watch.cs) asks for the parts list. When it's a newer
    // one, this says what in it is new and worth it for this PC, and what on the shopping list got cheaper. Off unless turned on.
    static class Better
    {
        const string Key = "partsKnown";     // the list's date, the names in it, and for each part on the shopping list what it cost then
        const string DayKey = "partsDay";    // the last day the list was asked for

        class Known { public DateTime Date; public HashSet<string> Names = new HashSet<string>(StringComparer.OrdinalIgnoreCase); public Dictionary<string, int> Prices = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); }

        static string Day(DateTime d) { return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

        static Known Load()
        {
            var l = (Settings.Get(Key) ?? "").Split('\n'); DateTime d; if (l.Length < 2 || !DateTime.TryParseExact(l[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return null;
            var k = new Known { Date = d }; foreach (var n in l[1].Split('|').Where(n => n.Length > 0)) k.Names.Add(n);
            foreach (var x in l.Skip(2).Select(x => x.Split('\t')).Where(x => x.Length == 2)) { int v; if (int.TryParse(x[1], NumberStyles.None, CultureInfo.InvariantCulture, out v)) k.Prices[x[0]] = v; } return k;
        }

        static void Save(Known k) { Settings.Set(Key, Day(k.Date) + "\n" + string.Join("|", k.Names) + string.Concat(k.Prices.Select(x => "\n" + x.Key.Replace('\t', ' ') + "\t" + x.Value.ToString(CultureInfo.InvariantCulture)))); }

        // What can be bought from the list, the way it's written in an offer.
        static IEnumerable<string> Names(PartList p)
        {
            return p.Cards.Where(c => c.Use != null).Select(c => c.Name + " " + c.Gb + " GB").Concat(p.Cpus.Where(c => c.Use.Length > 0).Select(c => c.Name)).Concat(p.Ssds.Select(s => s.Name)).Concat(p.Bundles.Select(b => b.Board)).Concat(p.Wifi.Select(w => w.Name));
        }

        static Dictionary<string, int> Prices(PartList p) { var r = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); foreach (var x in Shop.Load().Where(x => x.On)) { var c = p.Price(x.Text); if (c != null) r[x.Text] = c.Lo; } return r; }

        // From now on this list is the known one: when the heads-up is turned on, and when somebody looks at the newest list in the program.
        public static void Remember(PartList p) { Save(new Known { Date = p.Date, Names = new HashSet<string>(Names(p)), Prices = Prices(p) }); }

        // Whether today's look is still to be done.
        public static bool Due(DateTime today) { return Settings.Get(DayKey) != Day(today); }
        public static void Done(DateTime today) { Settings.Set(DayKey, Day(today)); }

        // What to tell about this list. Null: nothing. The PC is only read when the list has something new in it.
        public static string News(PartList p, Func<PcFacts> read, string use, out string title)
        {
            title = null; var k = Load(); if (k == null) { Remember(p); return null; }
            if (p.Date <= k.Date) { foreach (var x in Prices(p)) if (!k.Prices.ContainsKey(x.Key)) k.Prices[x.Key] = x.Value; Save(k); return null; }   // put on the shopping list since
            var fresh = Names(p).Where(n => !k.Names.Contains(n)).ToList(); var better = new List<string>(); var cheaper = new List<string>();
            if (fresh.Count > 0)
                foreach (var u in new Adviser(read(), p, use).All().Where(u => u.Worth == Worth.Best || u.Worth == Worth.Good || u.Worth == Worth.Maybe))
                    foreach (var o in u.Offers.Where(o => o.FitSev != Sev.Bad && o.Buy != null && o.Buy.Any(b => fresh.Any(n => Regex.IsMatch(b, @"(?<![A-Za-z0-9])" + Regex.Escape(n) + @"(?![A-Za-z0-9])", RegexOptions.IgnoreCase)))).OrderBy(o => o.Pick ? 0 : 1))
                        better.Add(L.T(u.Part) + ": " + o.Title);
            foreach (var x in Prices(p)) { int was; if (k.Prices.TryGetValue(x.Key, out was) && x.Value <= was * 0.9) cheaper.Add(L.F("{0}, now from about {1} (it was {2})", x.Key, Cost.Usd(x.Value), Cost.Usd(was))); }
            Remember(p); if (better.Count + cheaper.Count == 0) return null;
            title = L.T(better.Count > 0 ? "A better part for this PC" : "Cheaper: a part on your shopping list");
            return (better.Count > 0 ? L.F("New on the parts list, and it fits: {0}.", string.Join("; ", better.Distinct().Take(2)) + (better.Distinct().Count() > 2 ? "…" : "")) + " " : "") + (cheaper.Count > 0 ? L.F("Cheaper now: {0}.", string.Join("; ", cheaper.Take(2)) + (cheaper.Count > 2 ? "…" : "")) + " " : "") + L.T("Click to look.");
        }
    }
}
