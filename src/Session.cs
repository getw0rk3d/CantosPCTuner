using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Windows.Forms;

namespace PCTuner
{
    // One second of a recording. A value that couldn't be read is null.
    class PlayTick { public double? Fps, Cpu, Gpu, Temp, Mem, Hard, Own; public List<Busy> Who; public bool Back; }   // Hard: how much of what the card can do was asked of it. Own: what the game itself needed of the processor. Who: other programs that were busy. Back: the player just came back to the game

    // A recorded game: a line for every second, and how long each picture took.
    class PlaySession
    {
        public string Game = "", File_; public DateTime Start; public List<PlayTick> Ticks = new List<PlayTick>(); public int[] Frames = new int[Steps + 1]; public int Hz;   // Frames: how many pictures took 0.0, 0.1, 0.2… milliseconds
        public double Card = -1;   // the graphics card's memory, how full at most, in percent
        public bool Clean;   // Frames has only the seconds that were played. Recordings from before 3.2 counted loading screens too.
        public Dictionary<string, string> With = new Dictionary<string, string>();   // what it was played with: driver, windows, game, card, set, cap. Empty: from before 3.3
        public List<int> Marks = new List<int>();   // the seconds in which the player pressed the key: "that felt bad"
        internal const int Steps = 3000;
        internal static string Plain(string s) { return (s ?? "").Replace("\r", " ").Replace("\n", " ").Replace(';', ',').Replace('|', '/').Trim(); }

        public void Frame(double ms) { if (ms <= 0 || ms >= 1000) return; Frames[Math.Min(Steps, (int)Math.Round(ms * 10))]++; }   // over a second: a loading screen, or the game wasn't in front
        public long Count { get { return Frames.Sum(x => (long)x); } }
        static double Avg(IEnumerable<double?> l) { var v = l.Where(x => x.HasValue).Select(x => x.Value).ToList(); return v.Count == 0 ? -1 : v.Average(); }
        static double Max(IEnumerable<double?> l) { var v = l.Where(x => x.HasValue).Select(x => x.Value).ToList(); return v.Count == 0 ? -1 : v.Max(); }

        // ---- Which seconds count ----

        // Loading screens and waiting: three seconds or more in a row with less than half the usual pictures, or none, while the card
        // isn't busy. A single slow second is a stutter, and a slow stretch of over a minute is how the game runs: both count.
        internal static bool[] Waits(List<PlayTick> t)
        {
            var w = new bool[t.Count]; var v = t.Where(x => x.Fps.HasValue).Select(x => x.Fps.Value).OrderBy(x => x).ToList(); if (v.Count < 20) return w; double half = v[v.Count / 2] / 2; Func<int, bool> slow = i => !t[i].Fps.HasValue || t[i].Fps < half;
            for (int i = 0; i < t.Count; i++) { if (!slow(i)) continue; int z = i; while (z < t.Count && slow(z)) z++; if (z - i >= 3 && z - i <= (i == 0 ? 180 : 60) && Avg(t.Skip(i).Take(z - i).Select(x => x.Gpu)) < 85) for (int k = i; k < z; k++) w[k] = true; i = z; } return w;
        }
        internal List<PlayTick> Played { get { var w = Waits(Ticks); return Ticks.Where((t, i) => !w[i]).ToList(); } }

        // A game that may not run faster stays at one number: its seconds lie close together there, with few just below and hardly any above. Menus often have
        // a limit of their own, so there can be two. Only numbers people and programs really use as a limit are looked at.
        internal class Limit { public int Fps, Seconds; }
        static IEnumerable<double> Caps(int hz) { var l = new List<double> { 30, 40, 45, 50, 60, 72, 75, 90, 100, 120, 144, 160, 165, 180, 200, 240, 300, 360 }; if (hz > 0) l.AddRange(new[] { hz, hz - 1, hz - 2, hz - 3, hz - hz * hz / 3600.0, hz / 2.0, hz / 3.0 }); return l.Where(x => x >= 28); }   // hz - hz²/3600: NVIDIA Reflex with V-Sync
        internal List<Limit> Limits()
        {
            var t = Played.Where(x => x.Fps.HasValue).ToList(); var l = new List<Limit>(); if (t.Count < 20) return l; var taken = new List<double>();
            foreach (var c in Caps(Hz).Select(c => new { c, at = t.Where(x => Math.Abs(x.Fps.Value - c) <= c * 0.025).ToList() }).OrderByDescending(x => x.at.Count))
            {
                if (c.at.Count < Math.Max(10, t.Count * 0.08)) break; if (taken.Any(x => Math.Abs(x - c.c) <= x * 0.051) || t.Count(x => x.Fps > c.c * 1.025 && x.Fps <= c.c * 1.2) * 8 > c.at.Count || t.Count(x => x.Fps >= c.c * 0.925 && x.Fps < c.c * 0.975) * 2 > c.at.Count || Avg(c.at.Select(x => x.Gpu)) >= 93) continue;
                var v = c.at.Select(x => x.Fps.Value).OrderBy(x => x).ToList(); double top = v[(int)(v.Count * 0.9)]; if (v.Count(x => x >= top * 0.99) < v.Count * 0.45) continue;   // spread out: that's just how fast it is
                taken.Add(c.c); l.Add(new Limit { Fps = (int)Math.Round(top), Seconds = v.Count });
            }
            return l.OrderBy(x => x.Fps).ToList();
        }
        double Share(List<Limit> l) { int n = Played.Count(x => x.Fps.HasValue); return n == 0 ? 0 : l.Sum(x => x.Seconds) / (double)n; }
        internal bool Limited { get { return Share(Limits()) >= 0.5; } }

        // The game itself: without loading screens, and without the menus when those have a limit of their own. A second belongs to the
        // limit that was reached last or next, whichever is nearer.
        internal List<PlayTick> Inside { get { return Within(0); } }

        // own: the limit the game itself has, from its settings file, or 0. When it never came near that one, a lower limit is the menu's
        // (Fortnite: 120), and the match is what's slower or faster than that. In a menu the graphics card has little to do.
        internal bool Below(int own) { var lim = Limits(); return own > 0 && lim.Count > 0 && lim.All(m => m.Fps < own * 0.85); }
        static bool At(PlayTick x, double fps, double near) { return x.Fps.HasValue && Math.Abs(x.Fps.Value - fps) <= fps * near; }
        internal List<PlayTick> Within(int own)
        {
            var p = Played.Where(x => x.Fps.HasValue).ToList(); int n = p.Count; var menu = own > 0 ? Menu(p, own) : new bool[n]; if (Below(own)) return p.Where((x, i) => !menu[i]).ToList();
            var lim = Limits(); if (lim.Count < 2) return p.Where((x, i) => !menu[i]).ToList(); int top = lim[lim.Count - 1].Fps; var l = new List<PlayTick>(); var at = p.Select(x => lim.Where(m => At(x, m.Fps, 0.03)).Select(m => m.Fps).DefaultIfEmpty(0).Max()).ToList();
            for (int i = 0; i < n; i++) { int d = 0; while (d < n && (i - d < 0 || at[i - d] == 0) && (i + d >= n || at[i + d] == 0)) d++; int near = Math.Max(i - d >= 0 ? at[i - d] : 0, i + d < n ? at[i + d] : 0); if (!menu[i] && (near == 0 || near > top * 0.95)) l.Add(p[i]); } return l;
        }
        // Stretches that stay at one of the usual limits below the game's own, with little to do for the graphics card: also a short time in the lobby.
        bool[] Menu(List<PlayTick> p, int own)
        {
            int n = p.Count; var menu = new bool[n]; foreach (double c in Caps(0).Where(c => c < own * 0.85))
            {
                var on = p.Select(x => At(x, c, 0.02)).ToArray();
                for (int i = 0; i < n; i++) { if (!on[i]) continue; int a = Math.Max(0, i - 7), z = Math.Min(n - 1, i + 7); var w = Enumerable.Range(a, z - a + 1).Where(j => on[j]).ToList(); if (w.Count >= (z - a + 1) * 0.7 && Avg(w.Select(j => p[j].Hard ?? p[j].Gpu)) < 80) for (int j = Math.Max(0, i - 5); j <= Math.Min(n - 1, i + 5); j++) menu[j] = true; }
            } return menu;
        }

        // ---- The numbers ----

        public double Fps { get { double a = Avg(Played.Select(t => t.Fps)); if (a > 0) return a; long n = Count; if (n < 60) return -1; double ms = 0; for (int i = 0; i <= Steps; i++) ms += Frames[i] * i / 10.0; return ms <= 0 ? -1 : n * 1000 / ms; } }

        // "1% low": as fast as the slowest picture of a hundred. That's what one feels as a stutter.
        public double Low { get { if (!Clean && Waits(Ticks).Any(x => x)) return -1; long n = Count, left = Math.Max(1, n / 100); if (n < 300) return -1; for (int i = Steps; i > 0; i--) { left -= Frames[i]; if (left <= 0) return 10000.0 / i; } return -1; } }
        public double Cpu { get { return Avg(Played.Select(t => t.Cpu)); } }
        public double Gpu { get { return Avg(Played.Select(t => t.Gpu)); } }
        public double Temp { get { return Max(Ticks.Select(t => t.Temp)); } }
        public double Mem { get { return Max(Ticks.Select(t => t.Mem)); } }
        public TimeSpan Waited { get { return TimeSpan.FromSeconds(Waits(Ticks).Count(x => x)); } }
        public TimeSpan Time { get { return TimeSpan.FromSeconds(Ticks.Count); } }

        // What held the game back, and what to do about it.
        public List<Finding> Judge()
        {
            var l = new List<Finding>(); Action<Sev, string, string> say = (s, t, d) => l.Add(new Finding(s, "Game", t, d, null)); double fps = Fps, low = Low, gpu = Gpu; var played = Played; if (played.Count < 20) { say(Sev.Info, L.T("Too short to say much"), L.T("Play for at least a few minutes: loading screens and menus count differently.")); return l; }
            var lim = Limits(); double share = Share(lim); string at = string.Join(L.T(" and "), lim.Select(x => x.Fps.ToString())); if (share >= 0.15 && share < 0.5) { var free = played.Where(x => x.Fps.HasValue && !lim.Any(m => Math.Abs(x.Fps.Value - m.Fps) <= m.Fps * 0.05)).ToList(); if (free.Count >= 10) gpu = Avg(free.Select(x => x.Gpu)); }
            if (share >= 0.5) say(Sev.Good, L.T("Something limits it on purpose, and that's fine"), L.F("It stayed at about {0} pictures a second. That's V-Sync, a limit in the game's settings, or your screen's {1} Hz.", at, Hz > 0 ? Hz : 60) + (lim.Count > 1 ? " " + L.T("Many games have a lower limit for their menus.") : ""));
            else if (gpu >= 90) say(Sev.Info, L.T("The graphics card held it back"), L.F("It worked at {0}% on average: it couldn't do more. That's normal and good in a demanding game. For more pictures a second, lower the settings for shadows and lighting, or use DLSS or FSR.", Math.Round(gpu)));
            else if (gpu >= 0 && gpu < 80 && fps > 0) say(Sev.Info, L.T("The processor or the game itself held it back"), L.F("The graphics card only worked at {0}%. Lower settings for crowds, view distance and physics help; a sharper picture costs nothing then. Close other programs while you play.", Math.Round(gpu)));
            else if (gpu >= 0) say(Sev.Good, L.T("Graphics card and processor go well together"), L.F("The graphics card worked at {0}% on average.", Math.Round(gpu)));
            if (share >= 0.15 && share < 0.5) say(Sev.Info, L.T("Part of the time it ran at a limit"), L.F("For {0}% of the time it stayed at about {1} pictures a second. What's above is about the rest.", Math.Round(share * 100), at));
            if (Mem >= 93) say(Sev.Warn, L.T("The memory was nearly full"), L.F("At most {0}% was used. Then Windows moves things to the drive, which stutters. Close the browser before you play, or add memory.", Math.Round(Mem)));
            if (Temp >= 88) say(Sev.Warn, L.F("The graphics card got hot: {0} °C", Math.Round(Temp)), L.T("It slows itself down at that point. Clean the dust from its fans, and look whether the case lets air in and out.")); else if (Temp > 0) say(Sev.Good, L.F("The graphics card stayed at {0} °C or less", Math.Round(Temp)), "");
            if (low > 0 && fps > 0) { if (low < fps * 0.45) say(Sev.Warn, L.T("It stuttered"), L.F("One picture in a hundred was as slow as {0} a second, against {1} on average. Common reasons: the game is still preparing its shaders (it gets better after an hour), it's on a hard disk, or the memory is full.", Math.Round(low), Math.Round(fps))); else say(Sev.Good, L.T("It ran evenly"), L.F("Even the slowest pictures came at {0} a second.", Math.Round(low))); }
            else if (fps > 0 && !Clean && Waited.TotalSeconds > 0) say(Sev.Info, L.T("Whether it stuttered can't be told"), L.T("This recording is from an older version, which counted loading screens too. Record the game again to see it."));
            if (fps < 0) say(Sev.Info, L.T("Pictures a second weren't counted"), L.T("Windows only gives them to administrators. Press “Restart as administrator” at the bottom left before you record.")); return l;
        }

        // ---- Kept as small text files, the newest 30 ----

        internal static string Dir { get { return Path.Combine(Util.AppDir, "sessions"); } }
        static string N(double? v) { return v.HasValue ? v.Value.ToString("0.#", CultureInfo.InvariantCulture) : ""; }
        internal string Text() { var sb = new StringBuilder("1\n" + Game.Replace("\n", " ") + "\n" + Start.ToString("o", CultureInfo.InvariantCulture) + "\n" + Hz + "\n"); sb.Append(string.Join(" ", Frames.Select((n, i) => new { n, i }).Where(x => x.n > 0).Select(x => x.i + ":" + x.n))).Append('\n'); foreach (var t in Ticks) sb.Append(N(t.Fps) + ";" + N(t.Cpu) + ";" + N(t.Gpu) + ";" + N(t.Temp) + ";" + N(t.Mem) + "\n"); if (Clean) sb.Append("clean\n"); if (Card >= 0) sb.Append("card " + N(Card) + "\n"); if (Ticks.Any(t => t.Hard.HasValue)) sb.Append("hard " + string.Join(" ", Ticks.Select(t => t.Hard.HasValue ? N(t.Hard) : "-")) + "\n"); More(sb); return sb.ToString(); }
        // What came with 3.3. Older versions pass over all of it: none of these lines has the four semicolons of a second.
        void More(StringBuilder sb)
        {
            foreach (var k in With.OrderBy(k => k.Key)) sb.Append("with " + k.Key + " " + Plain(k.Value) + "\n"); if (Marks.Count > 0) sb.Append("mark " + string.Join(" ", Marks) + "\n"); if (Ticks.Any(t => t.Own.HasValue)) sb.Append("own " + string.Join(" ", Ticks.Select(t => t.Own.HasValue ? N(t.Own) : "-")) + "\n"); var back = Ticks.Select((t, i) => new { t, i }).Where(x => x.t.Back).Select(x => x.i).ToList(); if (back.Count > 0) sb.Append("back " + string.Join(" ", back) + "\n");
            var names = Ticks.Where(t => t.Who != null).SelectMany(t => t.Who).Select(b => Plain(b.Name)).Distinct().ToList(); if (names.Count == 0) return; sb.Append("names " + string.Join("|", names) + "\n"); for (int i = 0; i < Ticks.Count; i++) if (Ticks[i].Who != null && Ticks[i].Who.Count > 0) sb.Append("who " + i + " " + string.Join(" ", Ticks[i].Who.Select(b => names.IndexOf(Plain(b.Name)) + ":" + N(b.Cpu) + ":" + N(b.Disk))) + "\n");
        }
        void ReadMore(string x, ref string[] names)
        {
            int cut = x.IndexOf(' '); if (cut < 0) return; string k = x.Substring(0, cut), rest = x.Substring(cut + 1); double d; int n; var v = rest.Split(' ');
            if (k == "with") { int c = rest.IndexOf(' '); if (c > 0) With[rest.Substring(0, c)] = rest.Substring(c + 1); } else if (k == "mark") { foreach (var q in v) if (int.TryParse(q, out n) && n >= 0 && n <= Ticks.Count) Marks.Add(n); } else if (k == "back") { foreach (var q in v) if (int.TryParse(q, out n) && n >= 0 && n < Ticks.Count) Ticks[n].Back = true; } else if (k == "names") names = rest.Split('|');
            else if (k == "own" && v.Length == Ticks.Count) { for (int i = 0; i < v.Length; i++) if (double.TryParse(v[i], NumberStyles.Float, CultureInfo.InvariantCulture, out d)) Ticks[i].Own = d; }
            else if (k == "who" && names != null && int.TryParse(v[0], out n) && n >= 0 && n < Ticks.Count) { var l = new List<Busy>(); foreach (var q in v.Skip(1)) { var p = q.Split(':'); int at; double cpu, disk; if (p.Length == 3 && int.TryParse(p[0], out at) && at >= 0 && at < names.Length && double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out cpu) && double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out disk)) l.Add(new Busy { Name = names[at], Cpu = cpu, Disk = disk }); } if (l.Count > 0) Ticks[n].Who = l; }
        }
        internal static PlaySession Read(string text)
        {
            var l = (text ?? "").Replace("\r", "").Split('\n'); DateTime at; int hz; if (l.Length < 5 || l[0] != "1" || !DateTime.TryParse(l[2], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out at) || !int.TryParse(l[3], out hz)) return null; var s = new PlaySession { Game = l[1], Start = at, Hz = hz };
            foreach (var f in l[4].Split(' ')) { var p = f.Split(':'); int i, n; if (p.Length == 2 && int.TryParse(p[0], out i) && int.TryParse(p[1], out n) && i >= 0 && i <= Steps && n > 0) s.Frames[i] = n; }
            s.Clean = l.Skip(5).Contains("clean"); foreach (var x in l.Skip(5).Where(x => x.Length > 0)) { var v = x.Split(';').Select(q => { double d; return double.TryParse(q, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : (double?)null; }).ToArray(); if (v.Length == 5) s.Ticks.Add(new PlayTick { Fps = v[0], Cpu = v[1], Gpu = v[2], Temp = v[3], Mem = v[4] }); }
            foreach (var x in l.Skip(5)) { double d; if (x.StartsWith("card ") && double.TryParse(x.Substring(5), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) s.Card = d; if (!x.StartsWith("hard ")) continue; var v = x.Substring(5).Split(' '); if (v.Length == s.Ticks.Count) for (int i = 0; i < v.Length; i++) if (double.TryParse(v[i], NumberStyles.Float, CultureInfo.InvariantCulture, out d)) s.Ticks[i].Hard = d; }   // older versions pass over these lines
            string[] names = null; foreach (var x in l.Skip(5)) s.ReadMore(x, ref names);
            return s;
        }
        internal void Save() { Directory.CreateDirectory(Dir); File_ = Path.Combine(Dir, Start.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".txt"); File.WriteAllText(File_, Text(), new UTF8Encoding(false)); foreach (var old in new DirectoryInfo(Dir).GetFiles("*.txt").OrderByDescending(f => f.Name).Skip(30)) try { old.Delete(); } catch (IOException) { } }
        internal static List<PlaySession> All() { var l = new List<PlaySession>(); if (Directory.Exists(Dir)) foreach (var f in new DirectoryInfo(Dir).GetFiles("*.txt").OrderByDescending(f => f.Name).Take(30)) try { if (f.Length > 4 * 1048576) continue; var s = Read(File.ReadAllText(f.FullName, Encoding.UTF8)); if (s != null) { s.File_ = f.FullName; l.Add(s); } } catch (IOException) { } return l; }

        static string One(double v, string unit = "") { return v < 0 ? "–" : Math.Round(v).ToString("0", L.Culture) + unit; }
        internal List<KeyValuePair<string, string>> Facts() { var l = new List<KeyValuePair<string, string>> { F("Recorded", Span(Time)), F("Pictures a second, on average", One(Fps)), F("The slowest 1% of them", One(Low)), F("Graphics card, on average", One(Gpu, "%")), F("Processor, on average", One(Cpu, "%")), F("Graphics card, warmest", One(Temp, " °C")), F("Memory, at most", One(Mem, "%")) }; if (Waited.TotalSeconds > 0) l.Insert(1, F("Loading and waiting, not counted", Span(Waited))); return l; }
        static KeyValuePair<string, string> F(string k, string v) { return new KeyValuePair<string, string>(k, v); }
        internal static string Span(TimeSpan t) { return t.TotalMinutes < 1 ? Util.Plural((int)t.TotalSeconds, "second", "seconds") : t.TotalHours < 1 ? Util.Plural((int)t.TotalMinutes, "minute", "minutes") : (int)t.TotalHours + " h " + t.Minutes + " min"; }
        internal string AsText() { return Game + ", " + Start.ToString("g", L.Culture) + "\r\n" + string.Join("\r\n", Facts().Select(x => L.T(x.Key) + ": " + x.Value)) + "\r\n" + string.Join("\r\n", Judge().Select(x => "- " + x.Title + (x.Detail.Length > 0 ? ". " + x.Detail : ""))) + string.Concat(Dips.All(this).Select(x => "\r\n- " + x.Title + (x.Detail.Length > 0 ? ". " + x.Detail : ""))); }

        // Against the last time the same game was recorded.
        internal string Against(PlaySession o) { if (o == null || Fps <= 0 || o.Fps <= 0) return ""; if (Limited && o.Limited) return L.F("On {0} it ran at its limit too, so the two can't show which was faster.", o.Start.ToString("d", L.Culture)); int p = (int)Math.Round((Fps / o.Fps - 1) * 100); return Math.Abs(p) < 3 ? L.F("About as fast as on {0}.", o.Start.ToString("d", L.Culture)) : L.F(p > 0 ? "{0}% faster than on {1}." : "{0}% slower than on {1}.", Math.Abs(p), o.Start.ToString("d", L.Culture)); }
    }

    // Does the recording. It waits until a game is in front, notes one line every second while it is, and ends when the game is
    // closed or somebody presses Stop. Nothing is put into the game: the pictures are counted by Windows (Fps.cs).
    static class Recorder
    {
        internal static Func<LiveNow> Meter; internal static Func<int> Front = () => Boost.Front(); internal static Func<int, string> FileOf = Running.PathOf; internal static Func<List<string>> Places = () => new List<string>(); internal static Func<int, bool> Alive = pid => { try { using (var p = System.Diagnostics.Process.GetProcessById(pid)) return !p.HasExited; } catch (ArgumentException) { return false; } catch (Exception) { return true; } };   // the self-test puts stand-ins here
        static readonly object gate = new object(); static LiveMeter own; static System.Threading.Timer timer; static int pid, maybe, seen, gone; static bool busy, was;
        internal static Func<long> Clock = () => DateTime.UtcNow.ToFileTimeUtc();   // the same clock as the pictures' times
        static Beside beside; static string played;   // played: the game's program
        static readonly object pics = new object(); static readonly long[] last = new long[3]; static Dictionary<long, List<ushort>>[] secs; static List<long> of;   // what the pictures of each second took, in 0.1 ms, for the three ways to count them; and which second each line of the recording is about
        public static PlaySession Now { get; private set; }
        public static bool On { get { return timer != null || Testing; } }
        internal static bool Testing; public static string Problem { get; private set; }
        public static event Action<PlaySession> Done; internal static Action<PlaySession, bool> Before;   // Before: comes before Done, also with no window open; true: the player pressed Stop
        public static bool Playing { get { return pid != 0; } }
        const int Longest = 4 * 3600;

        public static void Start()
        {
            lock (gate) { if (On) return; Ready(); own = new LiveMeter(); Meter = () => own.Read(); Problem = Fps.Hold("session"); Fps.Also = Frame; timer = new System.Threading.Timer(x => Tick(), null, 1000, 1000); }
        }
        internal static void Ready() { pid = maybe = seen = gone = 0; was = false; beside = new Beside(); played = null; Empty_(); Now = new PlaySession { Start = DateTime.Now }; }
        static void Empty_() { lock (pics) { Array.Clear(last, 0, 3); of = new List<long>(); secs = new[] { new Dictionary<long, List<ushort>>(), new Dictionary<long, List<ushort>>(), new Dictionary<long, List<ushort>>() }; } }

        // Every picture of the game, in steps of 100 nanoseconds.
        internal static void Frame(int p, int kind, long at)
        {
            if (p != pid || p == 0) return; lock (pics) { long before = last[kind], s = at / 10000000; last[kind] = at; double ms = (at - before) / 10000.0; if (before == 0 || ms <= 0 || ms >= 1000) return; List<ushort> l; if (!secs[kind].TryGetValue(s, out l)) secs[kind][s] = l = new List<ushort>(); if (l.Count < 5000) l.Add((ushort)Math.Round(ms * 10)); }
        }

        static readonly System.Text.RegularExpressions.Regex other = new System.Text.RegularExpressions.Regex(@"\\(?:explorer|dwm|searchhost|startmenuexperiencehost|shellexperiencehost|chrome|msedge|firefox|brave|opera|vivaldi|discord|obs64|obs32|steam|steamwebhelper|epicgameslauncher|battle\.net|vlc|spotify|code|devenv|windowsterminal|taskmgr|teams|ms-teams|slack|telegram|whatsapp|zoom|applicationframehost|photos|video\.ui|powerpnt|winword|excel|acrobat|acrord32)\.exe$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        internal static bool LooksLikeGame(string path, double? fps, List<string> places) { return !string.IsNullOrEmpty(path) && !other.IsMatch(path) && !path.Equals(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) && (Boost.IsGame(path, places) || fps >= 20 && !path.StartsWith(Util.W, StringComparison.OrdinalIgnoreCase)); }

        internal static void Tick()
        {
            if (busy) return; busy = true;
            try
            {
                var n = Meter(); int front = Front(); if (front != 0 && Fps.On) n.Fps = Fps.Of(front, DateTime.UtcNow.ToFileTimeUtc());
                if (pid == 0)
                {
                    string path = front == 0 ? null : FileOf(front); if (!LooksLikeGame(path, n.Fps, Places())) { maybe = seen = 0; return; } if (front != maybe) { maybe = front; seen = 0; } if (++seen < 3) return;   // three seconds in front
                    Empty_(); was = true; Now.Game = NameOf(path); Now.Start = DateTime.Now; pid = front; played = path; var s = Now; System.Threading.Tasks.Task.Run(() => { try { var with = PlayWith.Read(path); lock (pics) foreach (var k in with) s.With[k.Key] = k.Value; } catch (Exception ex) { Util.Log("Recording: " + ex.Message); } }); double? none; beside.Look(pid, out none); return;
                }
                if (front == pid) { gone = 0; bool full = false; double? own; var who = beside.Look(pid, out own); lock (pics) { var s = Now; if (s == null) return; s.Ticks.Add(new PlayTick { Fps = n.Fps, Cpu = n.Cpu, Gpu = n.Gpu, Temp = n.Temp, Mem = n.Mem, Hard = n.Effort, Own = own, Who = who.Count > 0 ? who : null, Back = !was }); if (n.GpuTotal > 0) s.Card = Math.Max(s.Card, 100.0 * n.GpuUsed / n.GpuTotal); of.Add(was ? Clock() / 10000000 - 1 : -1); full = s.Ticks.Count >= Longest; } was = true; if (full) Finish(false); }   // the second that just ended, if the game was in front for all of it
                else { was = false; if (!Alive(pid) && ++gone >= 3) Finish(false); }
            }
            catch (Exception ex) { Util.Log("Recording: " + ex.Message); }
            finally { busy = false; }
        }

        // "That felt bad": the player pressed the key. false: no game is being recorded, or it only just began.
        internal static bool Mark() { lock (pics) { var s = Now; if (s == null || pid == 0 || s.Ticks.Count == 0) return false; int at = s.Ticks.Count - 1; if (s.Marks.Count == 0 || at - s.Marks[s.Marks.Count - 1] >= 3) s.Marks.Add(at); return true; } }

        // The name people know: the folder in the launcher's library, else the program's own name.
        internal static string NameOf(string path)
        {
            var m = System.Text.RegularExpressions.Regex.Match(path, @"\\(?:steamapps\\common|XboxGames|Epic Games|GOG Galaxy\\Games|Ubisoft Game Launcher\\games|EA Games|Riot Games)\\([^\\]+)\\", System.Text.RegularExpressions.RegexOptions.IgnoreCase); if (m.Success) return m.Groups[1].Value;
            try { string d = System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileDescription; if (!string.IsNullOrWhiteSpace(d) && d.Length < 60) return d.Trim(); } catch (Exception) { } return Path.GetFileNameWithoutExtension(path);
        }

        // Windows hands the pictures over a second or so late, so they're put to their second at the end. Those that came while the game
        // was behind another window, or loading, don't count: many games go down to 30 then.
        static void Sort(PlaySession s)
        {
            var best = secs.OrderByDescending(d => d.Values.Sum(l => (long)l.Count)).First(); if (best.Count == 0) return; List<ushort> v;
            for (int i = 0; i < s.Ticks.Count; i++) { double ms = best.TryGetValue(of[i], out v) ? v.Sum(x => (int)x) / 10.0 : 0; s.Ticks[i].Fps = ms > 0 ? best[of[i]].Count * 1000 / ms : (double?)null; }
            var w = PlaySession.Waits(s.Ticks); var done = new HashSet<long>(); for (int i = 0; i < w.Length; i++) if (!w[i] && done.Add(of[i]) && best.TryGetValue(of[i], out v)) foreach (var x in v) s.Frames[Math.Min(PlaySession.Steps, (int)x)]++; s.Clean = true;
        }

        internal static PlaySession Finish(bool byPlayer = true)
        {
            PlaySession s; lock (gate)
            {
                s = Now; if (timer != null) { timer.Dispose(); timer = null; Fps.Also = null; Fps.Free("session"); if (own != null) own.Dispose(); own = null; } if (s == null) return null;
                lock (pics) { Sort(s); Now = null; pid = 0; if (played != null) foreach (var k in PlayWith.Sets(played)) s.With[k.Key] = k.Value; played = null; } Empty_(); if (s.Hz == 0) try { s.Hz = Screens(); } catch (Exception) { }
                if (s.Ticks.Count < 5) s = null; else try { s.Save(); Warm(s); } catch (Exception ex) { Util.Log("Recording: can't be saved: " + ex.Message); }
            }
            if (Before != null) try { Before(s, byPlayer); } catch (Exception ex) { Util.Log("Recording: " + ex.Message); }
            if (Done != null) Done(s); return s;
        }
        // For "Is my PC getting warmer?": the card's temperature after ten minutes and more, while it had work to do.
        static void Warm(PlaySession s) { if (Testing || s.Ticks.Count < 600) return; var t = s.Ticks.Skip(300).Where(x => x.Temp.HasValue && x.Gpu > 85).Select(x => x.Temp.Value).OrderBy(x => x).ToList(); if (t.Count < 200) return; using (var m = new LiveMeter()) if (m.Gpu != null) Warmth.Note(m.Gpu.Name, "game", t[t.Count / 2], s.Start); }
        internal static Func<int> Screens = () => { var l = ThisPc.ScreensNow(); return l.Count == 0 ? 60 : l.Max(x => x.Hz); };
    }

    // "Record a game"
    class SessionDialog : CardDialog
    {
        readonly Label says; readonly Button go, copy, print, remove, pair; readonly ComboBox pick; readonly FlowLayoutPanel body; readonly Timer tick = new Timer { Interval = 1000 }; List<PlaySession> all = new List<PlaySession>(); Action<PlaySession> done; internal readonly ComboBox Key; readonly Label keyNote;
        public static void Open(IWin32Window owner) { using (var d = new SessionDialog()) d.ShowDialog(owner); }

        internal SessionDialog() : base("Record a game", 780)
        {
            var top = Part("How does the game run?", "Press Start, then play. It notes every second how many pictures come, how hard the parts work and how warm they get, and says afterwards what held the game back. You can close this window; it goes on until the game is closed. Nothing is put into the game.");
            go = Ui.Btn("Start", (s, e) => Press(), true); Row(top, go); says = Says(top);
            Key = Ui.Combo(170); Key.AccessibleName = L.T("One key while playing"); foreach (var k in PlayKey.Keys) Key.Items.Add(L.T(k.Name)); Key.SelectedIndex = Math.Max(0, Array.IndexOf(PlayKey.Keys, PlayKey.Now)); Row(top, Word("One key while playing"), Key); keyNote = Says(top); Key.SelectedIndexChanged += (s, e) => KeyPicked(PlayKey.Set(PlayKey.Keys[Key.SelectedIndex].Id)); if (PlayKey.Now.Id.Length > 0) KeyPicked(PlayKey.Held || !Power.Armed);
            pick = Ui.Combo(420); pick.AccessibleName = L.T("Recordings"); pick.Margin = new Padding(0, Ui.S(10), 0, 0); top.Controls.Add(pick); body = Part(null, null);
            pick.SelectedIndexChanged += (s, e) => Show_(); copy = Ui.Btn("Copy as text", (s, e) => { if (Now != null) Lookup.Copy(Now.AsText()); }); print = Ui.Btn("Print or save", (s, e) => Print()); pair = Ui.Btn("Compare with another", (s, e) => { if (Now != null) TwoRunsDialog.Open(this, all, Now); }); remove = Ui.Btn("Delete this recording", (s, e) => { var x = Now; if (x == null) return; try { if (x.File_ != null) File.Delete(x.File_); } catch (IOException) { } Load_(null); }); foreach (var b in new[] { print, copy, pair, remove }) foot.Controls.Add(b);
            done = s => Later(() => { Load_(s); State(); if (s == null) Tell(says, Sev.Info, L.T("Nothing was recorded: no game was in front for long enough.")); }); Recorder.Done += done; tick.Tick += (s, e) => State(); FormClosed += (s, e) => { tick.Dispose(); Recorder.Done -= done; }; Load_(null); State(); tick.Start(); Ready();
        }

        void KeyPicked(bool ok) { Tell(keyNote, ok ? Sev.Info : Sev.Warn, PlayKey.Now.Id.Length == 0 ? "" : ok ? L.T("The first press starts the recording, every further one marks a moment that felt bad. You hear a short tone. Cantos PC Tuner has to be open, but it can be behind the game.") : L.T("Another program already uses that key. Pick a different one.")); }
        internal string KeyNote { get { return keyNote.Text; } }

        internal PlaySession Now { get { int i = pick.SelectedIndex; return i >= 0 && i < all.Count ? all[i] : null; } }
        internal string Answer { get { return says.Text; } }

        void Press()
        {
            if (Recorder.On) { Recorder.Finish(); return; } go.Enabled = false; Tell(says, Sev.Info, L.T("Getting ready…")); System.Threading.Tasks.Task.Run(() => { try { Recorder.Places = () => Boost.GamePlaces(); Recorder.Start(); } catch (Exception ex) { Util.Log("Recording: " + ex.Message); } Later(() => { go.Enabled = true; State(); }); });
        }

        void State()
        {
            go.Text = L.T(Recorder.On ? "Stop" : "Start"); Sev how; string doing = Doing(out how); if (doing != null) Tell(says, how, doing); else { if (says.Text.Length == 0 && !Util.IsAdmin) Tell(says, Sev.Info, L.T("Without administrator rights the pictures a second can't be counted; the rest works.")); }
        }

        // What the recording is doing. null: there's none.
        internal static string Doing(out Sev how)
        {
            how = Sev.Info; var n = Recorder.Now; if (!Recorder.On || n == null) return null;
            if (!Recorder.Playing) return L.T("Waiting for a game. Start it, or switch to it.") + (Recorder.Problem == null ? "" : " " + L.T("Without administrator rights the pictures a second can't be counted; the rest works."));
            how = Sev.Good; var t = n.Ticks.LastOrDefault(); return L.F("Recording {0}: {1}.", n.Game, PlaySession.Span(n.Time)) + (t != null && t.Fps.HasValue ? " " + L.F("{0} pictures a second.", Math.Round(t.Fps.Value)) : "");
        }

        void Load_(PlaySession first)
        {
            all = PlaySession.All(); pick.Items.Clear(); foreach (var s in all) pick.Items.Add(s.Game + ", " + s.Start.ToString("g", L.Culture)); pick.Visible = all.Count > 0; if (all.Count > 0) pick.SelectedIndex = Math.Max(0, first == null ? 0 : all.FindIndex(x => x.File_ == first.File_)); else Show_();
        }

        void Show_()
        {
            var s = Now; copy.Enabled = print.Enabled = remove.Enabled = s != null; pair.Enabled = s != null && all.Count > 1; table.SuspendLayout(); body.SuspendLayout(); var old = body.Controls.Cast<Control>().ToList(); body.Controls.Clear(); foreach (var x in old) x.Dispose(); Func<string, Font, Color, int, int, Label> line = (t, f, c, left, top) => new Label { UseMnemonic = false, Text = t, Font = f, ForeColor = c, AutoSize = true, MaximumSize = new Size(Inside - Ui.S(left), 0), BackColor = Theme.Panel, Margin = new Padding(Ui.S(left), Ui.S(top), 0, 0) };
            if (s == null) body.Controls.Add(line(L.T("No recording yet."), Theme.Base, Theme.Muted, 0, 0));
            else
            {
                body.Controls.Add(line(s.Game, Theme.Head, Theme.Text, 0, 0)); string than = s.Against(all.Where(x => x.Game == s.Game && x.Start < s.Start).OrderByDescending(x => x.Start).FirstOrDefault()); if (than.Length > 0) body.Controls.Add(line(than, Theme.Bold, than.IndexOf('%') >= 0 ? Theme.Info : Theme.Text, 0, 4)); var since = PlayWith.Slower(s, all); if (since != null) { body.Controls.Add(line(since.Title, Theme.Bold, Theme.For(since.Sev), 0, 8)); body.Controls.Add(line(since.Detail, Theme.Base, Theme.Text, 0, 2)); } var dips = Dips.Find(s);
                var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(6), 0, 0) }; t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(300))); t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Inside - Ui.S(300))); int r = 0; foreach (var f in s.Facts()) { t.Controls.Add(line(L.T(f.Key), Theme.Base, Theme.Muted, 0, 3), 0, r); t.Controls.Add(line(f.Value, Theme.Bold, Theme.Text, 0, 3), 1, r++); } body.Controls.Add(t);
                foreach (var k in new[] { new { n = "Pictures a second", v = s.Ticks.Select(x => x.Fps).ToList(), top = 0.0, c = Theme.Accent }, new { n = "Graphics card (%)", v = s.Ticks.Select(x => x.Gpu).ToList(), top = 100.0, c = Theme.Good }, new { n = "Processor (%)", v = s.Ticks.Select(x => x.Cpu).ToList(), top = 100.0, c = Theme.Warn } }) if (k.v.Count(x => x.HasValue) > 5) { body.Controls.Add(line(L.T(k.n), Theme.Base, Theme.Muted, 0, 10)); body.Controls.Add(new PlayLine(k.v, k.top, k.c, Inside - Ui.S(10), Ui.S(56), k.top == 0 ? dips : null, k.top == 0 ? s.Marks : null) { AccessibleName = L.T(k.n) }); }
                foreach (var f in s.Judge()) { body.Controls.Add(line(f.Title, Theme.Bold, Theme.For(f.Sev), 0, 10)); if (f.Detail.Length > 0) body.Controls.Add(line(f.Detail, Theme.Base, Theme.Text, 0, 2)); }
                var bad = Dips.All(s); if (bad.Count > 0) { body.Controls.Add(line(L.T("When it got slower"), Theme.Head, Theme.Text, 0, 16)); foreach (var f in bad) { body.Controls.Add(line(f.Title, Theme.Bold, Theme.For(f.Sev), 0, 8)); if (f.Detail.Length > 0) body.Controls.Add(line(f.Detail, Theme.Base, Theme.Text, 0, 2)); } }
                if (dips.Any(d => d.Why == Cause.Program && !Dips.Known.ContainsKey(d.Who))) { var b = Ui.Btn("Close programs before I play", (o, e) => BoostDialog.Open(this)); b.Margin = new Padding(0, Ui.S(10), 0, 0); body.Controls.Add(b); }
            }
            body.ResumeLayout(true); table.ResumeLayout(true);
        }

        static string H(string s) { return WebUtility.HtmlEncode(s ?? ""); }
        internal static string Html(PlaySession s)
        {
            var sb = new StringBuilder(HtmlReport.Head(s.Game)); sb.Append("<h1>" + H(s.Game) + "</h1><div class=\"sub\">" + H(s.Start.ToString("f", L.Culture)) + "</div><table>"); foreach (var f in s.Facts()) sb.Append("<tr><td>" + H(L.T(f.Key)) + "</td><td><b>" + H(f.Value) + "</b></td></tr>"); sb.Append("</table>");
            var v = s.Ticks.Select(t => t.Fps).ToList(); if (v.Count(x => x.HasValue) > 5) using (var b = PlayLine.Picture(v, 0, 900, 160, Dips.Find(s), s.Marks)) using (var m = new MemoryStream()) { b.Save(m, System.Drawing.Imaging.ImageFormat.Png); sb.Append("<h2>" + H(L.T("Pictures a second")) + "</h2><img style=\"max-width:100%\" alt=\"\" src=\"data:image/png;base64," + Convert.ToBase64String(m.ToArray()) + "\">"); }
            sb.Append("<h2>" + H(L.T("What held it back")) + "</h2>"); foreach (var f in s.Judge()) sb.Append("<p><b>" + H(f.Title) + "</b><br>" + H(f.Detail) + "</p>"); var bad = Dips.All(s); if (bad.Count > 0) { sb.Append("<h2>" + H(L.T("When it got slower")) + "</h2>"); foreach (var f in bad) sb.Append("<p><b>" + H(f.Title) + "</b><br>" + H(f.Detail) + "</p>"); } return sb.Append("</main></body></html>").ToString();
        }
        internal string Print() { var s = Now; if (s == null) return null; string n = string.Concat((s.Game + " " + s.Start.ToString("yyyy-MM-dd HHmm")).Where(c => Array.IndexOf(Path.GetInvalidFileNameChars(), c) < 0)) + ".html", path = HtmlReport.Keep(Html(s), n); Tell(says, Sev.Good, L.F("Saved, and open in your browser: {0}", path)); if (Power.Armed) Util.Open(path); return path; }
    }

    // A line for one value over the whole recording: the average of each stretch, and a lighter band from its lowest to its highest.
    class PlayLine : Control
    {
        readonly List<double?> v; readonly double top; readonly Color c; readonly List<Dip> dips; readonly List<int> marks;
        public PlayLine(List<double?> values, double top, Color color, int w, int h, List<Dip> dips = null, List<int> marks = null) { v = values; this.dips = dips; this.marks = marks; this.top = top; c = color; Size = new Size(w, h); DoubleBuffered = true; BackColor = Theme.Panel; AccessibleRole = AccessibleRole.Chart; Margin = new Padding(0, Ui.S(2), 0, 0); }
        protected override void OnPaint(PaintEventArgs e) { Draw(e.Graphics, v, top, Width, Height, c, Theme.Border, Theme.Muted, Theme.Base, dips, marks, Theme.For(Sev.Warn), Theme.For(Sev.Bad)); }
        internal static Bitmap Picture(List<double?> v, double top, int w, int h, List<Dip> dips = null, List<int> marks = null) { var b = new Bitmap(w, h); using (var g = Graphics.FromImage(b)) using (var f = new Font("Segoe UI", 9f)) { g.Clear(Color.White); Draw(g, v, top, w, h, Color.FromArgb(11, 91, 181), Color.FromArgb(200, 205, 214), Color.FromArgb(92, 98, 112), f, dips, marks, Color.FromArgb(196, 120, 0), Color.FromArgb(190, 30, 45)); } return b; }
        static void Draw(Graphics g, List<double?> v, double top, int w, int h, Color c, Color line, Color text, Font f, List<Dip> dips, List<int> marks, Color warn, Color bad)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; double most = top > 0 ? top : Math.Max(30, v.Where(x => x.HasValue).Select(x => x.Value).DefaultIfEmpty(0).Max() * 1.05); int left = Ui.S(34), wide = Math.Max(1, w - left - 2), n = Math.Min(wide / 2, v.Count); if (n < 2) return;
            using (var p = new Pen(line)) { g.DrawLine(p, left, h - 1, w, h - 1); g.DrawLine(p, left, 1, w, 1); } using (var b = new SolidBrush(text)) { g.DrawString(Math.Round(most).ToString("0"), f, b, 0, 0); g.DrawString("0", f, b, 0, h - f.Height); }
            float per = wide / (float)v.Count; if (dips != null) using (var b = new SolidBrush(Color.FromArgb(60, warn))) foreach (var d in dips) g.FillRectangle(b, left + d.At * per - 1, 1, Math.Max(3f, d.Long * per + 2), h - 2); if (marks != null) using (var p = new Pen(bad, Math.Max(2f, Ui.S(2) * 0.8f))) foreach (int m in marks) g.DrawLine(p, left + (m + 0.5f) * per, 1, left + (m + 0.5f) * per, h - 1);   // where it got slower, and what the player marked
            var mid = new List<PointF>(); using (var band = new SolidBrush(Color.FromArgb(70, c))) for (int i = 0; i < n; i++) { int a = (int)((long)i * v.Count / n), z = Math.Max(a + 1, (int)((long)(i + 1) * v.Count / n)); var part = v.Skip(a).Take(z - a).Where(x => x.HasValue).Select(x => x.Value).ToList(); if (part.Count == 0) continue; Func<double, float> y = q => (float)(1 + (h - 2) * (1 - Math.Min(1, q / most))); float x_ = left + (float)(i + 0.5) * wide / n; g.FillRectangle(band, x_ - wide / (2f * n), y(part.Max()), Math.Max(1f, wide / (float)n), Math.Max(1f, y(part.Min()) - y(part.Max()))); mid.Add(new PointF(x_, y(part.Average()))); }
            if (mid.Count > 1) using (var p = new Pen(c, Math.Max(1.5f, Ui.S(2) * 0.8f))) g.DrawLines(p, mid.ToArray());
        }
    }
}
