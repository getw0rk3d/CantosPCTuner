using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace PCTuner
{
    class Game
    {
        public string Name, Launcher, Folder, Id, PlayUrl;
        public long Bytes = -1;
        public DateTime? Played;
    }

    // Gaming → My games: what each launcher installed, from the launchers' own records (read-only).
    static class Games
    {
        // Things launchers install next to games: runtimes, tools, the launchers themselves.
        static readonly Regex NotGame = new Regex(@"^(Steamworks Common Redistributables|Steam Linux Runtime.*|Proton\b.*|SteamVR.*|Steam|Epic Games Launcher|Epic Online Services|Battle\.net|Ubisoft Connect|EA app|EA Desktop|Origin|GOG GALAXY|Riot Client|Rockstar Games Launcher|Rockstar Games SDK.*|Amazon Games|Xbox.*|Unreal Engine.*)$", RegexOptions.IgnoreCase);

        public static List<Game> All() { return Tidy(List()); }

        // The same without their sizes, which take a while to measure.
        public static List<Game> List()
        {
            var l = new List<Game>();
            var played = Played.All();
            Try("Steam", () => l.AddRange(Steam(null)));
            Try("Epic", () => l.AddRange(Epic(Path.Combine(Util.PD, @"Epic\EpicGamesLauncher\Data\Manifests"))));
            Try("Xbox", () => l.AddRange(Xbox(DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.RootDirectory.FullName))));
            Try("other launchers", () => { var ps = Programs.List(); LastUse.Fill(ps); l.AddRange(Others(ps)); });
            l = Once(l); DateTime t;
            foreach (var g in l.Where(g => g.Launcher == "Steam")) if (played.TryGetValue("steam:" + g.Id, out t)) g.Played = t;
            return l.Where(g => !string.IsNullOrEmpty(g.Name) && !NotGame.IsMatch(g.Name.Trim())).ToList();
        }

        // An Epic game that's in Epic's own records and in Windows' list too counts once: the own records come first and know more.
        internal static List<Game> Once(List<Game> l)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return l.Where(g => g.Launcher != "Epic" || string.IsNullOrEmpty(g.Folder) || seen.Add(g.Folder.TrimEnd('\\'))).ToList();
        }

        // One row per game, the biggest first; sizes a launcher doesn't record are measured.
        static List<Game> Tidy(List<Game> l)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var r = l.Where(g => !string.IsNullOrEmpty(g.Name) && !NotGame.IsMatch(g.Name.Trim()) && seen.Add(string.IsNullOrEmpty(g.Folder) ? g.Launcher + "|" + g.Name : g.Folder.TrimEnd('\\'))).ToList();
            System.Threading.Tasks.Parallel.ForEach(r.Where(g => g.Bytes <= 0 && !string.IsNullOrEmpty(g.Folder)), new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 },
                g => { try { if (Directory.Exists(g.Folder)) g.Bytes = Fs.DirSize(g.Folder, CancellationToken.None); } catch { } });
            return r.OrderByDescending(g => g.Bytes).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static void Try(string what, Action a) { try { a(); } catch (Exception ex) { Util.Log("My games, " + what + ": " + ex.Message); } }

        // ---- Steam: one appmanifest_<id>.acf per game in each library ----

        public static List<Game> Steam(string root)
        {
            var l = new List<Game>();
            if (root == null)
            {
                object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
                if (v == null) return l;
                root = Path.GetFullPath(Convert.ToString(v));
            }
            var libs = new List<string> { Path.Combine(root, "steamapps") };
            string lf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (File.Exists(lf)) libs.AddRange(Played.Libraries(File.ReadAllText(lf)).Select(p => Path.Combine(p, "steamapps")));
            foreach (var lib in libs.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists))
                foreach (var f in Directory.GetFiles(lib, "appmanifest_*.acf"))
                {
                    var g = FromManifest(File.ReadAllText(f), lib);
                    if (g != null) l.Add(g);
                }
            return l;
        }

        static string Value(string text, string key)
        {
            var m = Regex.Match(text ?? "", "\"" + key + "\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase);
            return m.Success ? Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1") : null;
        }

        public static Game FromManifest(string text, string lib)
        {
            string id = Value(text, "appid"), name = Value(text, "name"), dir = Value(text, "installdir");
            if (string.IsNullOrEmpty(id) || !id.All(char.IsDigit) || string.IsNullOrEmpty(name)) return null;
            long size; int state;
            long.TryParse(Value(text, "SizeOnDisk"), out size);
            if (int.TryParse(Value(text, "StateFlags"), out state) && (state & 1) != 0) return null;   // 1 = uninstalled
            var p = Played.FromManifest(text);
            return new Game
            {
                Name = name, Launcher = "Steam", Id = id, Bytes = size > 0 ? size : -1, PlayUrl = "steam://rungameid/" + id, Played = p == null ? (DateTime?)null : p.Item2,
                Folder = string.IsNullOrEmpty(dir) || dir.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ? null : Path.Combine(lib, "common", dir)
            };
        }

        // ---- Epic: one JSON file per game ----

        public static List<Game> Epic(string dir)
        {
            var l = new List<Game>();
            if (Directory.Exists(dir))
                foreach (var f in Directory.GetFiles(dir, "*.item"))
                {
                    Game g = null;
                    try { g = FromEpic(File.ReadAllText(f)); } catch (Exception ex) { Util.Log("My games, Epic: " + ex.Message); }
                    if (g != null) l.Add(g);
                }
            return l;
        }

        public static Game FromEpic(string json)
        {
            var d = new JavaScriptSerializer { MaxJsonLength = 16 * 1048576 }.DeserializeObject(json ?? "") as Dictionary<string, object>;
            if (d == null) return null;
            Func<string, string> s = k => { object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : ""; };
            string app = s("AppName"), main = s("MainGameAppName");
            if (s("DisplayName").Length == 0 || (main.Length > 0 && main != app)) return null;   // an add-on for another game
            object cats;
            if (d.TryGetValue("AppCategories", out cats) && cats is object[] && ((object[])cats).Length > 0 && !((object[])cats).Any(c => "games".Equals(c as string, StringComparison.OrdinalIgnoreCase))) return null;   // Unreal Engine and tools
            long size;
            long.TryParse(s("InstallSize"), out size);
            string ns = s("CatalogNamespace"), item = s("CatalogItemId");
            return new Game
            {
                Name = s("DisplayName"), Launcher = "Epic", Id = app, Folder = s("InstallLocation").Replace('/', '\\'), Bytes = size > 0 ? size : -1,
                PlayUrl = app.Length == 0 ? null : "com.epicgames.launcher://apps/" + (ns.Length > 0 && item.Length > 0 ? Uri.EscapeDataString(ns + ":" + item + ":" + app) : Uri.EscapeDataString(app)) + "?action=launch&silent=true"
            };
        }

        // ---- Xbox app: X:\XboxGames\<game>\Content ----

        public static List<Game> Xbox(IEnumerable<string> drives)
        {
            var l = new List<Game>();
            foreach (var d in drives)
            {
                string root = Path.Combine(d, "XboxGames");
                if (!Directory.Exists(root)) continue;
                foreach (var g in Directory.GetDirectories(root))
                    if (File.Exists(Path.Combine(g, @"Content\MicrosoftGame.config")) || File.Exists(Path.Combine(g, @"Content\MicrosoftGame.Config")))
                        l.Add(new Game { Name = Path.GetFileName(g), Launcher = "Xbox", Folder = g });
            }
            return l;
        }

        // ---- Battle.net, Riot, EA, Ubisoft, GOG…: the installed programs that belong to a launcher ----

        // The newer Epic launcher is installed for one user and keeps its records elsewhere, but it puts each game in Windows' list of programs.
        static readonly Regex EpicApp = new Regex(@"com\.epicgames\.launcher://apps/([^?""\s]+)\?action=uninstall", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static List<Game> Others(List<InstalledProgram> ps)
        {
            var l = new List<Game>();
            foreach (var p in ps.Where(p => p.Launcher))
            {
                string launcher, key = Played.Key(p, out launcher);
                if (key != null && key.StartsWith("steam:")) continue;   // listed from Steam's own records
                string loc = Programs.ValidLocation(p.InstallLocation) ?? Programs.GuessLocation(p);
                var epic = EpicApp.Match(p.UninstallString ?? "");
                if (epic.Success)
                {
                    string app = Uri.UnescapeDataString(epic.Groups[1].Value), id = app.Split(':').Last();
                    if (!id.StartsWith("UE_", StringComparison.OrdinalIgnoreCase)) l.Add(new Game { Name = p.Name, Launcher = "Epic", Id = id, Folder = loc, PlayUrl = "com.epicgames.launcher://apps/" + Uri.EscapeDataString(app) + "?action=launch&silent=true" });
                    continue;
                }
                string about = (loc ?? "") + "|" + (p.UninstallString ?? "") + "|" + (p.Publisher ?? "");
                if (launcher == null)
                    foreach (var m in new[] { new[] { "Battle.net|Blizzard|Activision", "Battle.net" }, new[] { "Riot Games", "Riot" }, new[] { "Ubisoft", "Ubisoft" }, new[] { @"EA Games|Electronic Arts|Origin", "EA" }, new[] { "GOG", "GOG" }, new[] { "Rockstar", "Rockstar" }, new[] { "Epic", "Epic" }, new[] { "Xbox", "Xbox" } })
                        if (Regex.IsMatch(about, m[0], RegexOptions.IgnoreCase)) { launcher = m[1]; break; }
                if (launcher == null || launcher == "Epic") continue;   // Epic's own programs, not games
                l.Add(new Game { Name = p.Name, Launcher = launcher, Folder = loc, Bytes = -1, Played = p.PlayedIn != null ? p.LastOpened : null });
            }
            return l;
        }
    }
}
