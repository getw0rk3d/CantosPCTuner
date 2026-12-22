using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace PCTuner
{
    // The user's settings and remembered choices, kept per PC in %LOCALAPPDATA%\CantosPCTuner\settings.txt
    // (one key=value per line, values URL-escaped). The weekly task and the app both use it, so every
    // save re-reads the file first and only changes its own key.
    static class Settings
    {
        static readonly object gate = new object();
        static Dictionary<string, string> cache;

        public static string FilePath { get { return Path.Combine(Util.AppDir, "settings.txt"); } }

        static Dictionary<string, string> Read()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(FilePath))
                    foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        int i = line.IndexOf('=');
                        if (i > 0) d[line.Substring(0, i).Trim()] = Uri.UnescapeDataString(line.Substring(i + 1));
                    }
            }
            catch (Exception ex) { Util.Log("Settings: couldn't read " + FilePath + ": " + ex.Message); }
            return d;
        }

        // Reads the file again (the weekly task may have written to it).
        public static void Reload() { lock (gate) cache = null; }

        public static string Get(string key, string def = null)
        {
            lock (gate)
            {
                if (cache == null) cache = Read();
                string v;
                return cache.TryGetValue(key, out v) ? v : def;
            }
        }

        // null removes the key.
        public static void Set(string key, string value)
        {
            lock (gate)
            {
                var d = Read();
                if (value == null) d.Remove(key); else d[key] = value;
                cache = d;
                try
                {
                    Directory.CreateDirectory(Util.AppDir);
                    string tmp = FilePath + ".tmp";
                    File.WriteAllLines(tmp, d.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).Select(kv => kv.Key + "=" + Uri.EscapeDataString(kv.Value)), new UTF8Encoding(false));
                    try { if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath); }
                    catch { File.Copy(tmp, FilePath, true); File.Delete(tmp); }
                }
                catch (Exception ex) { Util.Log("Settings: couldn't save " + key + ": " + ex.Message); }
            }
        }

        public static bool Bool(string key, bool def) { string v = Get(key); return v == null ? def : v == "1"; }
        public static void SetBool(string key, bool v) { Set(key, v ? "1" : "0"); }

        public static int Int(string key, int def)
        {
            int v;
            return int.TryParse(Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : def;
        }
        public static void SetInt(string key, int v) { Set(key, v.ToString(CultureInfo.InvariantCulture)); }

        public static DateTime? Time(string key)
        {
            DateTime t;
            return DateTime.TryParse(Get(key), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t) ? t : (DateTime?)null;
        }
        public static void SetTime(string key, DateTime? t) { Set(key, t.HasValue ? t.Value.ToString("o", CultureInfo.InvariantCulture) : null); }

        // A small name → on/off table, stored as "name=1" lines inside one value. null when never saved.
        public static Dictionary<string, bool> Table(string key)
        {
            string v = Get(key);
            if (v == null) return null;
            var d = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in v.Split('\n'))
            {
                int i = line.LastIndexOf('=');
                if (i > 0) d[line.Substring(0, i)] = line.Substring(i + 1) == "1";
            }
            return d;
        }
        public static void SetTable(string key, Dictionary<string, bool> d)
        {
            Set(key, d == null ? null : string.Join("\n", d.Select(kv => kv.Key + "=" + (kv.Value ? "1" : "0"))));
        }

        // ---- The settings on the Settings page ----

        // "auto" follows Windows' app mode; "light" or "dark" overrides it.
        public static string ThemeMode
        {
            get { string v = Get("theme", "auto"); return v == "light" || v == "dark" ? v : "auto"; }
            set { Set("theme", value); }
        }

        // "auto" follows Windows' display language; "en" or "es" picks one.
        public static string Language
        {
            get { string v = Get("language", "auto"); return v == "en" || v == "es" ? v : "auto"; }
            set { Set("language", value); }
        }

        public static bool RestorePointFirst { get { return Bool("restorePointFirst", true); } set { SetBool("restorePointFirst", value); } }
        public static bool RememberChoices { get { return Bool("rememberChoices", true); } set { SetBool("rememberChoices", value); } }
        public static bool CheckUpdates { get { return Bool("checkUpdates", true); } set { SetBool("checkUpdates", value); } }

        public static DayOfWeek WeeklyDay
        {
            get { int v = Int("weeklyDay", 0); return v >= 0 && v <= 6 ? (DayOfWeek)v : DayOfWeek.Sunday; }
            set { SetInt("weeklyDay", (int)value); }
        }
        public static int WeeklyHour
        {
            get { int v = Int("weeklyHour", 12); return v >= 0 && v <= 23 ? v : 12; }
            set { SetInt("weeklyHour", value); }
        }
        public static bool WeeklyClean { get { return Bool("weeklyClean", true); } set { SetBool("weeklyClean", value); } }
        public static bool WeeklyApps { get { return Bool("weeklyApps", false); } set { SetBool("weeklyApps", value); } }
        public static bool WeeklyCheck { get { return Bool("weeklyCheck", true); } set { SetBool("weeklyCheck", value); } }
        public static bool WeeklyBackup { get { return Bool("weeklyBackup", false); } set { SetBool("weeklyBackup", value); } }

        // Simple mode hides the tools that change Windows deeply (Ui.Advanced). Off unless chosen.
        public static bool Simple { get { return Bool("simple", false); } set { SetBool("simple", value); } }

        // The details panel beside lists (DetailsPane). On unless switched off.
        public static bool Details { get { return Bool("details", true); } set { SetBool("details", value); } }

        // The Live graphs window: how many seconds the graphs show, and whether it stays on top.
        public static int LiveSpan { get { int v; return int.TryParse(Get("liveSpan"), out v) ? v : 60; } set { SetInt("liveSpan", value); } }
        // Where the mini view was left. null: never moved.
        public static System.Drawing.Point? LiveMiniAt
        {
            get { var f = (Get("liveMiniAt") ?? "").Split(','); int x, y; return f.Length == 2 && int.TryParse(f[0], out x) && int.TryParse(f[1], out y) ? new System.Drawing.Point(x, y) : (System.Drawing.Point?)null; }
            set { Set("liveMiniAt", value.HasValue ? value.Value.X + "," + value.Value.Y : null); }
        }
        public static bool LiveTop { get { return Bool("liveTop", false); } set { SetBool("liveTop", value); } }

        // Right-click → Search online: "google", "bing" or "duckduckgo" (Lookup.Engines).
        public static string SearchEngine
        {
            get { string v = Get("searchEngine", "google"); return Lookup.Engines.Any(e => e[0] == v) ? v : "google"; }
            set { Set("searchEngine", value); }
        }

        public static bool WelcomeShown { get { return Bool("welcomeShown", false); } set { SetBool("welcomeShown", value); } }

        // When this program last made a restore point (several changes in a row share one).
        public static DateTime? LastRestorePoint { get { return Time("lastRestorePoint"); } set { SetTime("lastRestorePoint", value); } }

        // ---- Remembered choices (only while "Remember my choices" is on) ----

        public static string CleanKey(CleanTarget t) { return t.Group + "|" + t.Name; }

        // The Cleaner's ticks, or null when the user never changed them (then the recommended ones count).
        public static Dictionary<string, bool> CleanerChoices { get { return RememberChoices ? Table("cleanerChoices") : null; } }
        public static void SaveCleanerChoices(IEnumerable<CleanTarget> targets)
        {
            if (!RememberChoices) return;
            var d = Table("cleanerChoices") ?? new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in targets.Where(t => !t.Blocked)) d[CleanKey(t)] = t.Checked;
            SetTable("cleanerChoices", d);
        }

        // Up to 1.9.0 the Recycle Bin was ticked for everyone, and any change on the Cleaner page saved that tick with the
        // rest, so a saved one doesn't mean the person chose it. It's dropped once; a tick made after that is kept.
        public static void ForgetBinTickOnce()
        {
            if (Bool("binTickForgotten", false)) return;
            var d = Table("cleanerChoices");
            if (d != null && d.Remove("Windows|Recycle Bin")) SetTable("cleanerChoices", d);
            SetBool("binTickForgotten", true);
        }

        public static Dictionary<string, bool> TuneUpSteps { get { return RememberChoices ? Table("tuneUpSteps") : null; } }
        public static void SaveTuneUpSteps(Dictionary<string, bool> steps)
        {
            if (!RememberChoices) return;
            var d = Table("tuneUpSteps") ?? new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in steps) d[kv.Key] = kv.Value;
            SetTable("tuneUpSteps", d);
        }

        // Recommended Windows apps the user chose to keep: "Tick recommended" leaves them alone.
        public static HashSet<string> KeptApps
        {
            get
            {
                var t = RememberChoices ? Table("keptApps") : null;
                return new HashSet<string>(t == null ? new string[0] : t.Where(kv => kv.Value).Select(kv => kv.Key), StringComparer.OrdinalIgnoreCase);
            }
        }
        public static void SaveKeptApps(IEnumerable<string> kept, IEnumerable<string> removed)
        {
            if (!RememberChoices) return;
            var d = Table("keptApps") ?? new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var k in kept) d[k] = true;
            foreach (var r in removed) d.Remove(r);
            SetTable("keptApps", d);
        }

        public static void ForgetChoices()
        {
            Set("cleanerChoices", null);
            Set("tuneUpSteps", null);
            Set("keptApps", null);
        }
    }
}
