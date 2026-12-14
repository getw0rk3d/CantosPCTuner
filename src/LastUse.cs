using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PCTuner
{
    // Programs → "Not opened in 6 months": when Windows last saw each program opened. Windows keeps this itself
    // (UserAssist): every program started from Start, the taskbar, the desktop or a double-click, with a count and the
    // last time. The names are ROT13 and start with a known-folder id. Programs started another way (by a launcher,
    // a service or another program) aren't in it, so "no record" never counts as "not used".
    static class LastUse
    {
        const string Root = @"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist\";
        const string ExeIds = "{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}", LnkIds = "{F4E57C4B-2036-45F0-A9AB-443BCFE33D9F}";

        public class Run { public string Name, Path, Target; public int Count; public DateTime Last; public bool Shortcut; }

        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

        // "Let Windows improve Start and search results by tracking app launches" is off: nothing new is recorded.
        public static bool TrackingOff()
        {
            object v = Util.RegVal(RegistryHive.CurrentUser, RegistryView.Registry64, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_TrackProgs");
            return v is int && (int)v == 0;
        }

        public static string Rot13(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
                sb.Append(c >= 'a' && c <= 'z' ? (char)('a' + (c - 'a' + 13) % 26) : c >= 'A' && c <= 'Z' ? (char)('A' + (c - 'A' + 13) % 26) : c);
            return sb.ToString();
        }

        static readonly Dictionary<string, string> known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Regex Lead = new Regex(@"^\{[0-9A-Fa-f-]{36}\}");

        // "{6D809377-…}\Notepad++\notepad++.exe" → "C:\Program Files\Notepad++\notepad++.exe"
        public static string Expand(string name)
        {
            var m = Lead.Match(name);
            if (!m.Success) return name.Length > 2 && name[1] == ':' ? name : null;
            string folder;
            lock (known)
                if (!known.TryGetValue(m.Value, out folder))
                {
                    folder = null;
                    IntPtr p;
                    try { if (SHGetKnownFolderPath(new Guid(m.Value), 0, IntPtr.Zero, out p) == 0) { folder = Marshal.PtrToStringUni(p); Marshal.FreeCoTaskMem(p); } } catch { }
                    known[m.Value] = folder;
                }
            return folder == null ? null : folder + name.Substring(m.Length);
        }

        // Every record with a time: programs and shortcuts (a shortcut's target is read when its file still exists).
        public static List<Run> Read()
        {
            var list = new List<Run>();
            foreach (var id in new[] { ExeIds, LnkIds })
                try
                {
                    using (var hk = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
                    using (var k = hk.OpenSubKey(Root + id + @"\Count"))
                    {
                        if (k == null) continue;
                        foreach (string raw in k.GetValueNames())
                        {
                            var d = k.GetValue(raw) as byte[];
                            if (d == null || d.Length < 68) continue;
                            long ft = BitConverter.ToInt64(d, 60);
                            if (ft <= 0) continue;
                            DateTime last;
                            try { last = DateTime.FromFileTime(ft); } catch { continue; }
                            if (last.Year < 2000 || last > DateTime.Now.AddDays(2)) continue;
                            string name = Rot13(raw);
                            var r = new Run { Name = name, Count = BitConverter.ToInt32(d, 4), Last = last, Shortcut = id == LnkIds, Path = Expand(name) };
                            list.Add(r);
                        }
                    }
                }
                catch (Exception ex) { Util.Log("Last opened: " + ex.Message); }
            foreach (var r in list.Where(x => x.Shortcut && x.Path != null && x.Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(x.Path)))
                r.Target = Programs.ShortcutTarget(r.Path);
            return list;
        }

        static readonly HashSet<string> Common = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "microsoft", "windows", "com", "exe", "app", "apps", "desktop", "client", "squirrel", "setup", "update", "helper", "launcher", "service", "corporation", "inc" };

        // Games a launcher installs and opens (Steam, Epic, Battle.net…): Windows only records the times they were
        // opened from a shortcut, so its date says nothing about how often they're played.
        static readonly Regex Launcher = new Regex(@"\\steamapps\\|steam://|\\Epic Games\\|Battle\.net|Blizzard|\\Riot Games\\|Ubisoft|\\EA Games\\|\\Electronic Arts\\|Origin Games|\\GOG Galaxy\\|\\XboxGames\\|\\Rockstar Games\\|\\Amazon Games\\|\\WindowsApps\\", RegexOptions.IgnoreCase);

        // Parts other programs use (never opened themselves): runtimes, kits, drivers.
        static readonly Regex Part = new Regex(@"runtime|redistributable|\bsdk\b|development kit|\bjdk\b|\bjre\b|driver|framework|toolkit|library|\bvc\+\+|webview|\bplug-?in\b|codec", RegexOptions.IgnoreCase);

        public static bool ByLauncher(InstalledProgram p, string loc)
        {
            return Launcher.IsMatch((loc ?? "") + "|" + (p.UninstallString ?? "") + "|" + (p.DisplayIcon ?? "") + "|" + (p.Publisher ?? ""));
        }

        static IEnumerable<string> Words(string s)
        {
            return Regex.Split(Finder.Fold(s ?? ""), @"[^a-z0-9]+").Where(w => w.Length >= 4 && !Common.Contains(w));
        }

        public class Use { public string Path; public DateTime When; }

        // Everything at once for the Programs list: the records, plus other signs of use Windows keeps (programs running
        // now, the camera and microphone record) and programs that start by themselves (start-up apps, automatic services).
        public static void Fill(List<InstalledProgram> progs)
        {
            var other = new List<Use>();
            foreach (var x in Running.Snapshot())
            {
                string f = Running.PathOf(x.Pid);
                if (f != null) other.Add(new Use { Path = f, When = DateTime.Now });
            }
            try { foreach (var d in Privacy.List()) if (d.Path != null && d.Last.HasValue) other.Add(new Use { Path = d.Path, When = d.Last.Value }); } catch { }
            var auto = new List<string>();
            try { foreach (var s in StartupMgr.List().Where(s => s.Enabled)) { string f = s.FilePath ?? Util.ExeFromCommand(s.Command); if (f != null) auto.Add(f); } } catch { }
            try
            {
                using (var hk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var k = hk.OpenSubKey(@"SYSTEM\CurrentControlSet\Services"))
                    if (k != null)
                        foreach (string n in k.GetSubKeyNames())
                            using (var sk = k.OpenSubKey(n))
                            {
                                if (sk == null || !(sk.GetValue("Start") is int) || (int)sk.GetValue("Start") != 2) continue;   // 2 = automatic
                                string f = Util.ExeFromCommand(Environment.ExpandEnvironmentVariables(Convert.ToString(sk.GetValue("ImagePath")) ?? ""));
                                if (f != null) auto.Add(f);
                            }
            }
            catch { }
            Apply(progs, Read(), other, auto, Played.All(), Prefetch.Read());   // Prefetch: administrator only (empty otherwise)
        }

        // When each program was last opened, from the records: its own files (by folder or by its icon's file), a
        // shortcut to it or named like it, or an app id with a word of its name (Chrome → Google Chrome); plus the
        // other signs of use. A program with a file that starts by itself is marked, never "not opened".
        public static void Apply(List<InstalledProgram> progs, List<Run> runs, List<Use> other, List<string> auto, Dictionary<string, DateTime> played = null, List<Prefetch.Entry> pf = null)
        {
            var ids = runs.Where(r => r.Path == null && r.Name.IndexOf('\\') < 0)
                          .Select(r => new { r, words = new HashSet<string>(Words(r.Name.Replace("!", "."))) }).ToList();
            foreach (var p in progs)
            {
                p.LastOpened = null; p.Opens = 0; p.StartsItself = false; p.PlayedIn = null;
                string loc = Programs.ValidLocation(p.InstallLocation) ?? Programs.GuessLocation(p);
                p.Launcher = ByLauncher(p, loc);
                string icon = Winget.IconExe(p.DisplayIcon);
                string fold = Finder.Fold(p.Name);
                var nameWords = new HashSet<string>(Words(p.Name));
                // A launcher's game: only a recent sign counts (an old one says nothing about the plays since).
                var cut = DateTime.Now.AddMonths(-6);
                Action<DateTime, int> seen = (t, n) =>
                {
                    if (p.Launcher && t < cut) return;
                    if (!p.LastOpened.HasValue || t > p.LastOpened.Value) { p.LastOpened = t; p.PlayedIn = null; }   // newer than the launcher's date
                    p.Opens += Math.Max(0, n);
                };
                // The launcher's own record of the last play (Steam, Battle.net) counts however old it is.
                string launcher, key = Played.Key(p, out launcher);
                DateTime last;
                if (played != null && key != null && played.TryGetValue(key, out last)) { p.LastOpened = last; p.PlayedIn = launcher; }
                foreach (var r in runs)
                {
                    if (r.Path == null || p.Launcher) continue;
                    string file = r.Target ?? r.Path;
                    bool mine = (loc != null && Programs.Under(file, loc)) || (icon != null && file.Equals(icon, StringComparison.OrdinalIgnoreCase))
                             || (r.Shortcut && Finder.Fold(Path.GetFileNameWithoutExtension(r.Path)) == fold);
                    if (mine) seen(r.Last, r.Count);
                }
                if (nameWords.Count > 0 && !p.Launcher)
                    foreach (var x in ids)
                        if (x.words.Count > 0 && x.words.All(w => nameWords.Contains(w) || w.All(char.IsDigit))) seen(x.r.Last, x.r.Count);
                if (loc == null) continue;
                foreach (var u in other) if (Programs.Under(u.Path, loc)) seen(u.When, 0);
                // Windows' Prefetch record of any of its files running: for a launcher's game it counts however old it is,
                // like the launcher's own record.
                if (pf != null)
                    foreach (var e in pf)
                        if (Programs.Under(e.Path, loc) && !Prefetch.Chore(e.Exe))
                        {
                            if (!p.Launcher) seen(e.Last, 0);
                            else if (!p.LastOpened.HasValue || e.Last > p.LastOpened.Value) { p.LastOpened = e.Last; p.PlayedIn = "Windows"; }
                        }
                p.StartsItself = auto.Any(f => Programs.Under(f, loc));
            }
        }

        // Listed under "Not opened in 6 months": a record older than that, installed (or reinstalled) before then,
        // and nothing of it starts by itself. No record never counts. A launcher's game only with the launcher's own
        // record; launchers rewrite its uninstall entry at every update, so only a real install date says it's new.
        public static bool NotIn6Months(InstalledProgram p)
        {
            var cut = DateTime.Now.AddMonths(-6);
            var since = p.PlayedIn != null ? p.Installed : p.Installed ?? p.KeyTime;
            return p.LastOpened.HasValue && p.LastOpened.Value < cut && !p.StartsItself && (!p.Launcher || p.PlayedIn != null) && !Part.IsMatch(p.Name ?? "") && (!since.HasValue || since.Value < cut);
        }
    }
}
