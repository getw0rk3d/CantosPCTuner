using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PCTuner
{
    // When a launcher last started each of its games, from the launcher's own files. Windows doesn't record a game a
    // launcher opens, so without this a Steam or Battle.net game is never listed as "not opened in 6 months".
    // Keys: "steam:<app id>" and "bnet:<game code>". Only play dates are read: never names, accounts or anything else.
    static class Played
    {
        static readonly DateTime Oldest = new DateTime(2003, 1, 1);

        static DateTime? Unix(string s)
        {
            long v;
            if (!long.TryParse(s, out v) || v <= 0) return null;
            var t = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(v).ToLocalTime();
            return t < Oldest || t > DateTime.Now.AddDays(2) ? (DateTime?)null : t;
        }

        static void Newest(Dictionary<string, DateTime> d, string key, DateTime? t)
        {
            DateTime had;
            if (t.HasValue && (!d.TryGetValue(key, out had) || t.Value > had)) d[key] = t.Value;
        }

        public static Dictionary<string, DateTime> All()
        {
            var d = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            try { foreach (var kv in Steam(null)) Newest(d, kv.Key, kv.Value); } catch (Exception ex) { Util.Log("Steam play dates: " + ex.Message); }
            try { foreach (var kv in BattleNet(null)) Newest(d, kv.Key, kv.Value); } catch (Exception ex) { Util.Log("Battle.net play dates: " + ex.Message); }
            return d;
        }

        // ---------- Steam ----------

        public static Dictionary<string, DateTime> Steam(string root)
        {
            var d = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            if (root == null)
            {
                object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
                if (v == null) return d;
                try { root = Path.GetFullPath(Convert.ToString(v)); } catch { return d; }
            }
            if (!Directory.Exists(root)) return d;
            // Every account that signed in on this PC: the newest date wins.
            string users = Path.Combine(root, "userdata");
            if (Directory.Exists(users))
                foreach (var u in Directory.GetDirectories(users))
                {
                    string f = Path.Combine(u, "config", "localconfig.vdf");
                    if (File.Exists(f)) foreach (var kv in FromLocalConfig(File.ReadAllText(f))) Newest(d, "steam:" + kv.Key, kv.Value);
                }
            // Each library's install records (a library on another drive included).
            var libs = new List<string> { Path.Combine(root, "steamapps") };
            string lf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (File.Exists(lf)) libs.AddRange(Libraries(File.ReadAllText(lf)).Select(p => Path.Combine(p, "steamapps")));
            foreach (var lib in libs.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(lib)) continue;
                foreach (var f in Directory.GetFiles(lib, "appmanifest_*.acf"))
                {
                    var a = FromManifest(File.ReadAllText(f));
                    if (a != null) Newest(d, "steam:" + a.Item1, a.Item2);
                }
            }
            return d;
        }

        static readonly Regex Token = new Regex(@"""((?:[^""\\]|\\.)*)""|\{|\}");

        // localconfig.vdf: …"apps" { "<id>" { … "LastPlayed" "<unix time>" … } }. Read as a tree, so other blocks
        // inside a game's entry don't confuse it.
        public static Dictionary<string, DateTime> FromLocalConfig(string text)
        {
            var d = new Dictionary<string, DateTime>();
            var path = new List<string>();
            string key = null;
            foreach (Match m in Token.Matches(text ?? ""))
            {
                if (m.Value == "{") { path.Add(key ?? ""); key = null; }
                else if (m.Value == "}") { if (path.Count > 0) path.RemoveAt(path.Count - 1); key = null; }
                else if (key == null) key = m.Groups[1].Value;
                else
                {
                    if (key.Equals("LastPlayed", StringComparison.OrdinalIgnoreCase) && path.Count >= 2
                        && path[path.Count - 2].Equals("apps", StringComparison.OrdinalIgnoreCase) && path[path.Count - 1].All(char.IsDigit))
                        Newest(d, path[path.Count - 1], Unix(m.Groups[1].Value));
                    key = null;
                }
            }
            return d;
        }

        // appmanifest_<id>.acf: "appid" and "LastPlayed" (0 when never played from this install).
        public static Tuple<string, DateTime> FromManifest(string text)
        {
            var id = Regex.Match(text ?? "", @"""appid""\s+""(\d+)""", RegexOptions.IgnoreCase);
            var lp = Regex.Match(text ?? "", @"""LastPlayed""\s+""(\d+)""", RegexOptions.IgnoreCase);
            var t = lp.Success ? Unix(lp.Groups[1].Value) : null;
            return id.Success && t.HasValue ? Tuple.Create(id.Groups[1].Value, t.Value) : null;
        }

        public static List<string> Libraries(string text)
        {
            return Regex.Matches(text ?? "", @"""path""\s+""((?:[^""\\]|\\.)*)""", RegexOptions.IgnoreCase).Cast<Match>()
                        .Select(m => m.Groups[1].Value.Replace(@"\\", @"\")).Where(p => p.Length > 2).ToList();
        }

        // ---------- Battle.net ----------

        public static Dictionary<string, DateTime> BattleNet(string file)
        {
            file = file ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Battle.net", "Battle.net.config");
            return File.Exists(file) ? FromBattleNet(File.ReadAllText(file)) : new Dictionary<string, DateTime>();
        }

        // Battle.net.config is JSON: { "Games": { "<code>": { "LastPlayed": "<unix time>", … }, … }, … }. Only that is read.
        public static Dictionary<string, DateTime> FromBattleNet(string json)
        {
            var d = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            var root = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 16 * 1048576 }.DeserializeObject(json ?? "") as Dictionary<string, object>;
            object games;
            if (root == null || !root.TryGetValue("Games", out games) || !(games is Dictionary<string, object>)) return d;
            foreach (var g in (Dictionary<string, object>)games)
            {
                var game = g.Value as Dictionary<string, object>;
                object lp;
                if (game != null && game.TryGetValue("LastPlayed", out lp) && lp != null) Newest(d, "bnet:" + g.Key, Unix(Convert.ToString(lp)));
            }
            return d;
        }

        // ---------- Which game a program is ----------

        static readonly Regex SteamId = new Regex(@"steam://uninstall/(\d+)|\bSteam App (\d+)$", RegexOptions.IgnoreCase);
        static readonly Regex BnetId = new Regex(@"--uid=""?([A-Za-z0-9_.-]+)", RegexOptions.IgnoreCase);

        // "steam:1240440" for Halo Infinite, "bnet:auks" for Call of Duty; null for anything else. Says which launcher.
        public static string Key(InstalledProgram p, out string launcher)
        {
            launcher = null;
            var m = SteamId.Match(p.UninstallString ?? "");
            if (!m.Success) m = SteamId.Match(p.RegPath ?? "");
            if (m.Success) { launcher = "Steam"; return "steam:" + (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value); }
            m = BnetId.Match(p.UninstallString ?? "");
            if (m.Success && !m.Groups[1].Value.Equals("battle.net", StringComparison.OrdinalIgnoreCase)) { launcher = "Battle.net"; return "bnet:" + m.Groups[1].Value; }
            return null;
        }
    }
}
