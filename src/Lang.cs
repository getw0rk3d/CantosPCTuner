using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace PCTuner
{
    // The program's language: English, or Spanish (Settings → Look → Language; "Automatic" follows Windows).
    // Text is written in English in the code; T() looks up the Spanish (LangEs.cs) and falls back to the English.
    // F() is for text with values in it: the format string is the key ("Removed {0} items"), so Spanish can put
    // the values where its grammar needs them. The shared helpers (buttons, labels, columns, the status line,
    // questions) call T() themselves, so plain text passed to them is translated without wrapping it.
    static partial class L
    {
        public static readonly bool Es = Pick();
        public static readonly CultureInfo Region = CultureInfo.CurrentCulture;   // as set in Windows
        public static readonly CultureInfo Culture = Steady(!Es || Region.TwoLetterISOLanguageName == "es" ? Region : Mexican(), !Es);

        // Mexican Spanish formats, with 24-hour times: "13:30" reads well in a sentence, where "1:30 p. m." ends in a period.
        static CultureInfo Mexican()
        {
            var c = (CultureInfo)new CultureInfo("es-MX").Clone();
            c.DateTimeFormat.ShortTimePattern = "H:mm";
            c.DateTimeFormat.LongTimePattern = "H:mm:ss";
            return c;
        }

        // The region's own numbers and dates, without three things that don't go with programs: years counted another way (2026 is 2569 in
        // Thailand, 1448 in Saudi Arabia, 1405 in Iran), Turkish, where "I" and "i" are different letters, so that "INTEL" isn't "intel",
        // and months in the region's language inside an English sentence ("since Dezember").
        internal static CultureInfo Steady(CultureInfo c, bool english)
        {
            bool years = !(c.DateTimeFormat.Calendar is GregorianCalendar), letters = c.TextInfo.ToLower("I") != "i", words = english && c.TwoLetterISOLanguageName != "en"; if (!years && !letters && !words) return c;
            var en = CultureInfo.GetCultureInfo("en-US"); var own = (CultureInfo)(letters ? en : c).Clone();
            if (letters) { own.NumberFormat = (NumberFormatInfo)c.NumberFormat.Clone(); own.DateTimeFormat = (DateTimeFormatInfo)c.DateTimeFormat.Clone(); own.TextInfo.ListSeparator = c.TextInfo.ListSeparator; }
            if (years) { var g = c.OptionalCalendars.OfType<GregorianCalendar>().FirstOrDefault(); if (g != null && !letters) own.DateTimeFormat.Calendar = g; else own.DateTimeFormat = (DateTimeFormatInfo)CultureInfo.GetCultureInfo("en-GB").DateTimeFormat.Clone(); }
            if (words)
            {
                DateTimeFormatInfo d = own.DateTimeFormat, e = en.DateTimeFormat; d.DayNames = e.DayNames; d.AbbreviatedDayNames = e.AbbreviatedDayNames; d.ShortestDayNames = e.ShortestDayNames; d.MonthNames = d.MonthGenitiveNames = e.MonthNames; d.AbbreviatedMonthNames = d.AbbreviatedMonthGenitiveNames = e.AbbreviatedMonthNames;
                if (d.AMDesignator.Length > 0) { d.AMDesignator = "AM"; d.PMDesignator = "PM"; } d.LongDatePattern = "dddd, d MMMM yyyy"; d.MonthDayPattern = "d MMMM"; d.YearMonthPattern = "MMMM yyyy"; if (d.ShortDatePattern.Any(x => x > 126)) d.ShortDatePattern = "yyyy-MM-dd";
                if ((d.ShortTimePattern + d.LongTimePattern).Any(x => x > 126 && !char.IsWhiteSpace(x))) { d.ShortTimePattern = "H:mm"; d.LongTimePattern = "H:mm:ss"; }
            }
            return own;
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern int GetUserGeoID(int kind);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetGeoInfo(int id, int what, StringBuilder text, int size, int lang);

        // The country picked in Windows, like "DE", or "": not the one the language or the date format comes from.
        internal static string Land
        {
            get
            {
                try { var s = new StringBuilder(8); if (GetGeoInfo(GetUserGeoID(16), 4, s, 8, 0) > 0 && s.Length == 2 && char.IsLetter(s[0]) && char.IsLetter(s[1])) return s.ToString().ToUpperInvariant(); } catch (EntryPointNotFoundException) { }
                try { return new RegionInfo(Region.Name).TwoLetterISORegionName; } catch (ArgumentException) { return ""; }
            }
        }

        static readonly object gate = new object();
        static Dictionary<string, string> map;
        static HashSet<string> spanish;          // every Spanish text: T() leaves those alone
        static HashSet<string> misses;           // test aid: English text with no Spanish yet
        static readonly string missLog = Environment.GetEnvironmentVariable("CANTOSPCTUNER_LANGLOG");

        static bool Pick()
        {
            string force = Environment.GetEnvironmentVariable("CANTOSPCTUNER_LANG");
            string mode = force == "en" || force == "es" ? force : Settings.Language;
            if (mode == "es") return true;
            if (mode == "en") return false;
            return WindowsSpanish;
        }

        public static bool WindowsSpanish { get { return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es"; } }

        static void Load()
        {
            if (map != null) return;
            lock (gate)
            {
                if (map != null) return;
                var m = new Dictionary<string, string>(StringComparer.Ordinal);
                var es = new HashSet<string>(StringComparer.Ordinal);
                var p = EsPairs;
                for (int i = 0; i + 1 < p.Length; i += 2) { m[p[i]] = p[i + 1]; es.Add(p[i + 1]); }
                spanish = es;
                if (missLog != null)
                {
                    misses = new HashSet<string>(StringComparer.Ordinal);
                    AppDomain.CurrentDomain.ProcessExit += (s, e) => SaveMisses();
                }
                map = m;
            }
        }

        // The number of English → Spanish pairs (the self-test checks the table loads).
        internal static string Spanish(string english) { Load(); string s; return map.TryGetValue(english, out s) ? s : english; }   // for what was written down in the other language
        internal static bool HasSpanish(string english) { Load(); return map.ContainsKey(english); }   // self-test
        public static int Count { get { Load(); return map.Count; } }

        // Self-test: pairs listed twice, empty ones, and ones whose {0} values or line breaks don't match.
        public static List<string> Problems()
        {
            var res = new List<string>();
            var p = EsPairs;
            if (p.Length % 2 != 0) res.Add("odd number of entries (a pair is missing its Spanish)");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i + 1 < p.Length; i += 2)
            {
                if (!seen.Add(p[i])) res.Add("listed twice: " + p[i]);
                if (p[i + 1].Trim().Length == 0) res.Add("empty Spanish: " + p[i]);
                if (Holes(p[i]) != Holes(p[i + 1])) res.Add("values differ: " + p[i]);
                if (p[i].Count(c => c == '\n') != p[i + 1].Count(c => c == '\n')) res.Add("line breaks differ: " + p[i]);
            }
            return res;
        }

        static string Holes(string s)
        {
            return string.Join(",", System.Text.RegularExpressions.Regex.Matches(s, @"\{\d+[^}]*\}").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value).OrderBy(x => x, StringComparer.Ordinal));
        }

        // Text about "drive C:" names the drive Windows is really on. Only our own texts: a real path keeps its letter.
        static readonly string drive = Util.WinDrive;
        internal static string Drive(string s, string on)
        {
            if (on == "C:" || string.IsNullOrEmpty(s) || s.IndexOf("C:", StringComparison.Ordinal) < 0) return s;
            foreach (var p in new[] { "rive C:", "unidad C:", "free on C:", "libres en C:" }) s = s.Replace(p, p.Substring(0, p.Length - 2) + on);
            return s;
        }

        public static string T(string en)
        {
            if (!Es || string.IsNullOrEmpty(en)) return Drive(en, drive);
            Load();
            string s;
            if (map.TryGetValue(en, out s)) return Drive(s, drive);
            if (spanish.Contains(en)) return Drive(en, drive);
            lock (memo) if (memo.TryGetValue(en, out s)) return s;
            s = Pieces(en);
            lock (memo) { if (memo.Count > 5000) memo.Clear(); memo[en] = s; }
            return s;
        }

        // Exact matches only and nothing logged: for console lines, which also carry other programs' output
        // (SFC, DISM and winget already speak Windows' own language).
        public static string Exact(string en)
        {
            if (!Es || string.IsNullOrEmpty(en)) return en;
            Load();
            string s;
            return map.TryGetValue(en, out s) ? s : en;
        }

        // Grids repaint often: text that needed the slower path below is remembered.
        static readonly Dictionary<string, string> memo = new Dictionary<string, string>(StringComparer.Ordinal);

        // Text put together from whole lines or sentences that each have a translation.
        static string Pieces(string en)
        {
            if (en.IndexOf('\n') >= 0) return string.Join("\n", en.Split('\n').Select(T));
            if (en.Length > 1 && en.IndexOf(". ") > 0)
            {
                var parts = Sentences(en);
                if (parts.Count > 1 && parts.Any(x => map.ContainsKey(x.Trim())))
                    return string.Concat(parts.Select(x => { string t = x.Trim(); return x.Replace(t, T(t)); }));
            }
            Miss(en);
            return en;
        }

        public static string F(string format, params object[] args)
        {
            string f = T(format);
            try { return string.Format(Culture, f, args); }
            catch (FormatException) { return string.Format(Culture, format, args); }
        }

        // "3 apps" / "3 aplicaciones"
        public static string Plural(long n, string one, string many) { return n.ToString("N0") + " " + T(n == 1 ? one : many); }

        public static string Day(DayOfWeek d)
        {
            string s = Culture.DateTimeFormat.GetDayName(d);
            return s.Length == 0 ? s : char.ToUpper(s[0], Culture) + s.Substring(1);
        }

        static List<string> Sentences(string s)
        {
            var l = new List<string>();
            int start = 0;
            for (int i = 0; i < s.Length - 1; i++)
                if ((s[i] == '.' || s[i] == '?' || s[i] == '!') && s[i + 1] == ' ') { l.Add(s.Substring(start, i + 2 - start)); start = i + 2; }
            if (start < s.Length) l.Add(s.Substring(start));
            return l;
        }

        static void Miss(string en)
        {
            if (misses == null || en.Count(char.IsLetter) < 2) return;
            lock (misses) misses.Add(en);
        }

        static void SaveMisses()
        {
            try
            {
                var old = File.Exists(missLog) ? File.ReadAllLines(missLog, Encoding.UTF8) : new string[0];
                lock (misses)
                    File.WriteAllLines(missLog, old.Concat(misses.Select(m => m.Replace("\r", "\\r").Replace("\n", "\\n"))).Distinct().OrderBy(x => x, StringComparer.Ordinal), new UTF8Encoding(false));
            }
            catch { }
        }
    }
}
