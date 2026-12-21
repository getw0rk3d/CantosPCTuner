using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace PCTuner
{
    // Overview → Ignore this: findings the person has decided to live with. They stay at the bottom of the list, greyed,
    // and don't lower the health score or show in the weekly notification. One comes back by itself when it gets worse
    // (yellow to red). Antivirus or firewall turned off can't be ignored.
    static class Ignored
    {
        const string Setting = "ignoredFindings";
        static readonly Regex Number = new Regex(@"\d+(?:[.,:]\d+)*");

        // What stays the same about a finding while its numbers change ("Not restarted in 9 days" → "…in 12 days").
        public static string Key(Finding f)
        {
            string fix = f.Fix != null && (f.Fix.StartsWith("tweak:") || f.Fix.StartsWith("sec:")) ? f.Fix : "";
            string title = fix.Length > 0 ? "" : Number.Replace(f.Title ?? "", "#");
            return string.Join("|", new[] { f.Area, (f.Page ?? "").Split(':')[0], f.Item, fix, title }.Select(x => (x ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ')));
        }

        static Dictionary<string, Sev> Load()
        {
            var d = new Dictionary<string, Sev>();
            foreach (var line in (Settings.Get(Setting) ?? "").Split('\n'))
            {
                int t = line.LastIndexOf('\t');
                Sev s;
                if (t > 0 && Enum.TryParse(line.Substring(t + 1), out s)) d[line.Substring(0, t)] = s;
            }
            return d;
        }

        static void Save(Dictionary<string, Sev> d) { Settings.Set(Setting, d.Count == 0 ? null : string.Join("\n", d.Select(kv => kv.Key + "\t" + kv.Value))); }

        public static bool Can(Finding f) { return f != null && f.Sev > Sev.Good && !f.AlwaysAlert; }

        public static bool Is(Finding f)
        {
            if (!Can(f)) return false;
            Sev s;
            return Load().TryGetValue(Key(f), out s) && f.Sev <= s;
        }

        // The findings that still count.
        public static List<Finding> Left(IEnumerable<Finding> all)
        {
            var d = Load();
            Sev s;
            return all.Where(f => !(Can(f) && d.Count > 0 && d.TryGetValue(Key(f), out s) && f.Sev <= s)).ToList();
        }

        public static void Set(Finding f, bool ignore)
        {
            if (!Can(f)) return;
            var d = Load();
            if (ignore) d[Key(f)] = f.Sev; else d.Remove(Key(f));
            Save(d);
            Util.Log((ignore ? "Ignoring: " : "Not ignoring any more: ") + f.Title);
        }
    }
}
