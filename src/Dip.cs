using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace PCTuner
{
    // Another program that had work to do in one second of a recording. Cpu: percent of the whole processor. Disk: megabytes a second.
    class Busy { public string Name; public double Cpu, Disk; }

    // What ran beside the game: one look every second, from Windows' own list of what's running (the one Task Manager reads).
    class Beside
    {
        // They work for the game or for the screen, or they're not programs at all.
        static readonly HashSet<string> skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "", "System", "System Idle Process", "Registry", "Memory Compression", "Secure System", "Interrupts", "dwm.exe", "audiodg.exe", "csrss.exe", "vmmem", "NVDisplay.Container.exe", "atieclxx.exe" };
        Dictionary<string, long[]> last = new Dictionary<string, long[]>(); DateTime at = DateTime.MinValue; readonly Dictionary<string, string> names = new Dictionary<string, string>();
        internal static Func<List<Running.Proc>> List = Running.Snapshot; internal static Func<Running.Proc, string> Name = Called; internal static Func<DateTime> Clock = () => DateTime.UtcNow;   // the self-test puts stand-ins here

        // game: its process; what it needs itself goes to own. The first look only starts the count.
        internal List<Busy> Look(int game, out double? own)
        {
            own = null; var l = List(); var now = Clock(); double secs = at == DateTime.MinValue ? 0 : (now - at).TotalSeconds; var next = new Dictionary<string, long[]>(l.Count); var by = new Dictionary<string, Busy>(); var me = l.FirstOrDefault(p => p.Pid == game); double full = secs * 1e7 * Environment.ProcessorCount;
            foreach (var p in l)
            {
                string id = p.Pid + "@" + p.Created; next[id] = new[] { p.Cpu100ns, p.IoRead + p.IoWrite }; long[] was; if (secs <= 0 || secs > 30 || !last.TryGetValue(id, out was)) continue; double cpu = Math.Max(0, (p.Cpu100ns - was[0]) / full * 100), disk = Math.Max(0, (p.IoRead + p.IoWrite - was[1]) / secs / 1048576);
                if (p.Pid == game || me != null && p.Image == me.Image) { own = (own ?? 0) + cpu; continue; } if (skip.Contains(p.Image ?? "") || cpu < 0.5 && disk < 5) continue;
                string n; if (!names.TryGetValue(id, out n)) names[id] = n = Name(p); Busy b; if (!by.TryGetValue(n, out b)) by[n] = b = new Busy { Name = n }; b.Cpu += cpu; b.Disk += disk;
            }
            last = next; at = now; if (names.Count > 2000) names.Clear(); return by.Values.Where(b => b.Cpu >= 3 || b.Disk >= 20).OrderByDescending(b => b.Cpu + b.Disk / 20).Take(5).ToList();
        }

        // What it calls itself. Windows' own parts keep their file's name, so that they can be told apart in every language (see Dips.Known).
        static string Called(Running.Proc p)
        {
            string exe = Regex.Replace(p.Image ?? "", @"\.exe$", "", RegexOptions.IgnoreCase); if (Dips.Known.ContainsKey(exe)) return exe; string path = Running.PathOf(p.Pid); if (path == null) return exe; string d = ""; try { d = (System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileDescription ?? "").Trim(); } catch (Exception) { } return PlaySession.Plain(d.Length > 1 && d.Length < 60 ? d : exe);
        }
    }

    enum Cause { Program, Drive, Memory, Hot, Card, Self, Full, Waits }

    // A moment in which a game got clearly slower than right before and after it.
    class Dip
    {
        public int At, Long; public double Usual, Low, Lost, Use, Before; public Cause Why; public string Who; public bool Sure = true;   // At, Long: in seconds of the recording. Use: how much the cause used then; Before: usually
        public string Time { get { return Dips.Clock(At); } }
    }

    // "What caused that dip?"
    static class Dips
    {
        // Windows' own parts, in words. The names in the list are their files'.
        internal static readonly Dictionary<string, string> Known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "MsMpEng", "The virus scan (Windows Security)" }, { "MpCmdRun", "The virus scan (Windows Security)" }, { "MpDefenderCoreService", "The virus scan (Windows Security)" }, { "TiWorker", "Windows Update" }, { "TrustedInstaller", "Windows Update" }, { "MoUsoCoreWorker", "Windows Update" }, { "wuauclt", "Windows Update" }, { "DismHost", "Windows Update" },
            { "SearchIndexer", "Windows' file search" }, { "SearchProtocolHost", "Windows' file search" }, { "SearchFilterHost", "Windows' file search" }, { "CompatTelRunner", "A check of Windows' own" }, { "svchost", "A Windows service" }, { "WmiPrvSE", "A Windows service" }, { "Defrag", "The care of the drives" }, { "explorer", "Windows Explorer" }, { "ngen", "The care of .NET programs" }, { "mscorsvw", "The care of .NET programs" }
        };
        internal static string Show(string who) { string s; return who == null ? "" : Known.TryGetValue(who, out s) ? L.T(s) : who; }
        internal static string Clock(int secs) { return secs >= 3600 ? secs / 3600 + ":" + (secs / 60 % 60).ToString("00") + ":" + (secs % 60).ToString("00") : secs / 60 + ":" + (secs % 60).ToString("00"); }

        static double Mid(IEnumerable<double> l) { var v = l.OrderBy(x => x).ToList(); return v.Count == 0 ? -1 : v[v.Count / 2]; }
        static double Avg(IEnumerable<double?> l) { var v = l.Where(x => x.HasValue).Select(x => x.Value).ToList(); return v.Count == 0 ? -1 : v.Average(); }

        // Slower than 85% of what's usual in the minute before and after, for two seconds or more, or a single second below 60%.
        // Loading screens and menus don't count, unless another program was busy in that very moment.
        internal static List<Dip> Find(PlaySession s)
        {
            var l = new List<Dip>(); if (s == null || !s.Clean || s.Ticks.Count < 60) return l; var t = s.Ticks; int n = t.Count, own; bool fresh = s.With.Count > 0; string c; int cap = s.With.TryGetValue("cap", out c) && int.TryParse(c, out own) ? BestSet.Top(own, s.Hz) : 0;
            var wait = PlaySession.Waits(t); var game = new HashSet<PlayTick>(s.Within(cap)); var usual = Usual(t); var fps = t.Select(x => x.Fps ?? (fresh && !x.Back ? 0.0 : (double?)null)).ToArray();
            var inside = new bool[n]; for (int i = 0; i < n; i++) inside[i] = game.Contains(t[i]) || !t[i].Fps.HasValue && fps[i].HasValue && (i > 0 && game.Contains(t[i - 1]) || i + 1 < n && game.Contains(t[i + 1])) || wait[i];
            var mid = new double[n]; for (int i = 0; i < n; i += 4) { double m = Mid(Enumerable.Range(Math.Max(0, i - 60), Math.Min(n - 1, i + 60) - Math.Max(0, i - 60) + 1).Where(k => !wait[k] && game.Contains(t[k])).Select(k => t[k].Fps.Value)); for (int k = i; k < Math.Min(n, i + 4); k++) mid[k] = m; }
            Func<int, bool> low = i => mid[i] > 20 && fps[i].HasValue && inside[i] && fps[i] < mid[i] * 0.85 && (!wait[i] || (t[i].Who ?? none).Any(b => b.Cpu >= 10 && b.Cpu > 3 * Of(usual, b.Name)));
            for (int i = 0; i < n; i++)
            {
                if (!low(i)) continue; int z = i; for (int k = i + 1; k < n && k - z <= 3; k++) if (low(k)) z = k; var part = Enumerable.Range(i, z - i + 1).Where(k => fps[k].HasValue).ToList(); double least = part.Min(k => fps[k].Value); if (z - i >= 1 || least < mid[i] * 0.6) l.Add(Explain(s, usual, new Dip { At = i, Long = z - i + 1, Usual = mid[i], Low = least, Lost = part.Sum(k => Math.Max(0, mid[k] - fps[k].Value)) })); i = z;
            }
            return l;
        }
        static readonly List<Busy> none = new List<Busy>(); static double Of(Dictionary<string, double> d, string k) { double v; return d.TryGetValue(k, out v) ? v : 0; }

        // What each other program needs in most seconds; most of them: nothing.
        static Dictionary<string, double> Usual(List<PlayTick> t)
        {
            var by = new Dictionary<string, List<double>>(); foreach (var b in t.Where(x => x.Who != null).SelectMany(x => x.Who)) { List<double> v; if (!by.TryGetValue(b.Name, out v)) by[b.Name] = v = new List<double>(); v.Add(b.Cpu); }
            return by.ToDictionary(x => x.Key, x => { int zero = t.Count - x.Value.Count, at = t.Count / 2; return at < zero ? 0 : x.Value.OrderBy(q => q).ElementAt(Math.Min(x.Value.Count - 1, at - zero)); });
        }

        static Dip Explain(PlaySession s, Dictionary<string, double> usual, Dip d)
        {
            int a = Math.Max(0, d.At - 1), z = Math.Min(s.Ticks.Count, d.At + d.Long); var part = s.Ticks.Skip(a).Take(z - a).ToList(); int n = part.Count; var by = part.Where(x => x.Who != null).SelectMany(x => x.Who).GroupBy(b => b.Name).Select(g => new { g.Key, Cpu = g.Sum(b => b.Cpu) / n, Disk = g.Sum(b => b.Disk) / n, Was = Of(usual, g.Key) }).ToList();
            double cpu = Avg(part.Select(x => x.Cpu)), was = Mid(s.Ticks.Where(x => x.Cpu.HasValue).Select(x => x.Cpu.Value)), gpu = Avg(part.Select(x => x.Hard ?? x.Gpu)), own = Avg(part.Select(x => x.Own)), ownWas = Mid(s.Ticks.Where(x => x.Own.HasValue).Select(x => x.Own.Value)), temp = part.Select(x => x.Temp ?? 0).Max(), mem = part.Select(x => x.Mem ?? 0).Max();
            var top = by.OrderByDescending(x => x.Cpu - x.Was).FirstOrDefault(); double more = top == null ? 0 : top.Cpu - top.Was; var disk = by.OrderByDescending(x => x.Disk).FirstOrDefault(); Func<Cause, double, double, string, Dip> it = (w, use, before, who) => { d.Why = w; d.Use = use; d.Before = before; d.Who = who; return d; };
            if (more >= 15 || more >= 8 && cpu >= 75) return it(Cause.Program, top.Cpu, top.Was, top.Key); if (mem >= 96) return it(Cause.Memory, mem, 0, null); if (gpu >= 92) return it(temp >= LiveDialog.HotGpu ? Cause.Hot : Cause.Card, temp >= LiveDialog.HotGpu ? temp : gpu, 0, null);
            if (own >= 0 && own >= ownWas * 1.5 && own >= ownWas + 10) return it(Cause.Self, own, ownWas, null); if (cpu >= 85 || cpu >= was + 25 && own < 0) return it(Cause.Full, cpu, was, null);
            if (disk != null && disk.Disk >= 50) { d.Sure = false; return it(Cause.Drive, disk.Disk, 0, disk.Key); } if (more >= 6) { d.Sure = false; return it(Cause.Program, top.Cpu, top.Was, top.Key); } return it(Cause.Waits, 0, 0, null);
        }

        // ---- In words ----

        internal static string Title(Dip d) { return L.F("At {0}: down to {1}, usually {2}", d.Time, Math.Round(d.Low), Math.Round(d.Usual)) + (d.Long > 1 ? ", " + L.F("for {0}", Util.Plural(d.Long, "second", "seconds")) : ""); }
        internal static string Why(Dip d)
        {
            string who = Show(d.Who); switch (d.Why)
            {
                case Cause.Program: return (d.Sure ? L.F("“{0}” used {1}% of the processor just then, and usually {2}%.", who, Math.Round(d.Use), Math.Round(d.Before)) : L.F("Maybe “{0}”: it had more to do than usual just then ({1}% of the processor).", who, Math.Round(d.Use)));
                case Cause.Drive: return L.F("Maybe “{0}”: it read or wrote {1} MB a second just then.", who, Math.Round(d.Use));
                case Cause.Memory: return L.T("The memory was full, so Windows moved things to the drive.");
                case Cause.Hot: return L.F("The graphics card was {0} °C hot and slowed itself down.", Math.Round(d.Use));
                case Cause.Card: return L.T("There was more to draw than usual: the graphics card couldn't do more. A step lower in the game's settings helps.");
                case Cause.Self: return L.T("The game itself was busy: loading a part of the map, or getting its shaders ready. That gets rarer the longer you play it.");
                case Cause.Full: return L.F("The processor was at {0}%, and usually at {1}%.", Math.Round(d.Use), Math.Round(d.Before)) + " " + L.T("A new recording shows which program it is.");
                default: return L.T("Nothing in the PC was busy: the game waited, for the next round, for its server or for the drive.");
            }
        }
        // What to do about a program that got in the way.
        internal static string Help(string who)
        {
            string k; if (who != null && Known.TryGetValue(who, out k)) return k.StartsWith("The virus") ? L.T("Let it finish before you play: start a quick scan yourself now and then, and it has less to do later.") : k == "Windows Update" ? L.T("Let the updates finish before you play, or pause them for a week.") : L.T("It belongs to Windows and stops by itself. Turn the PC on a few minutes before you play."); return L.T("Close it before you play. “Game boost” can do that by itself.");
        }

        // The short answer: how many, and which program was behind them most often.
        internal static Finding Sum(List<Dip> l, PlaySession s)
        {
            if (s == null || !s.Clean || s.Ticks.Count < 60 || s.Fps < 0) return null; if (l.Count == 0) return new Finding(Sev.Good, "Game", L.T("No dips: it never got clearly slower"), "", null);
            string head = L.F("{0}, {1} seconds together", Util.Plural(l.Count, "dip", "dips"), l.Sum(d => d.Long)); var top = l.Where(d => d.Why == Cause.Program && d.Sure).GroupBy(d => Show(d.Who)).OrderByDescending(g => g.Sum(d => d.Lost)).FirstOrDefault();
            if (top != null) return new Finding(Sev.Warn, "Game", head + ". " + L.F("“{0}” got in the way", top.Key), Help(top.First().Who), null); return new Finding(Sev.Info, "Game", head, L.T("Short dips are normal between two rounds and in places the game loads for the first time."), null);
        }

        // The five that cost the most pictures, in the order in which they came.
        internal static List<Dip> Worst(List<Dip> l, int most = 5) { return l.OrderByDescending(d => d.Lost).Take(most).OrderBy(d => d.At).ToList(); }

        // ---- "That felt bad": the moments the player marked ----

        internal static List<Finding> Marks(PlaySession s, List<Dip> l)
        {
            var o = new List<Finding>(); foreach (int m in s.Marks)
            {
                string head = L.F("You marked {0}", Clock(m)); var d = l.Where(x => x.At <= m + 1 && x.At + x.Long >= m - 10).OrderByDescending(x => x.Lost).FirstOrDefault(); if (d != null) { o.Add(new Finding(Sev.Warn, "Game", head + ": " + L.F("down to {0} pictures a second", Math.Round(d.Low)), Why(d), null)); continue; }
                var part = s.Ticks.Skip(Math.Max(0, m - 10)).Take(Math.Min(m + 1, 11)).Where(x => x.Fps.HasValue).Select(x => x.Fps.Value).ToList(); if (part.Count == 0) { o.Add(new Finding(Sev.Info, "Game", head, L.T("No pictures were counted then."), null)); continue; }
                o.Add(new Finding(Sev.Info, "Game", head + ": " + L.T("the PC ran as usual"), L.F("Never below {0} pictures a second in the ten seconds before. If hits didn't count or you jumped back, it was the connection or the game's server.", Math.Round(part.Min())), null));
            }
            return o;
        }

        // All of it, for the report and the copied text.
        internal static List<Finding> All(PlaySession s)
        {
            var l = Find(s); var o = new List<Finding>(); var sum = Sum(l, s); if (sum != null) o.Add(sum); foreach (var d in Worst(l)) o.Add(new Finding(d.Why == Cause.Program && d.Sure || d.Why == Cause.Memory || d.Why == Cause.Hot ? Sev.Warn : Sev.Info, "Game", Title(d), Why(d), null)); o.AddRange(Marks(s, l)); return o;
        }
    }
}
