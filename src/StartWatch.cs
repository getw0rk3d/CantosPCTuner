using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace PCTuner
{
    // Tells when a program added itself to start-up, or turned itself back on. Nothing keeps running for this: a scheduled
    // task looks once, a minute after sign-in, and closes again. The Start-up apps page compares with the same list.
    static class StartWatch
    {
        public const string TaskName = "Cantos PC Tuner start-up watch";
        const string NewsKey = "startupNews";   // what it found, kept until the Start-up apps page has shown it

        internal class News { public string Name; public bool Back; }   // Back: it was turned off and is on again

        static string FilePath { get { return Path.Combine(Util.AppDir, "startup-known.txt"); } }

        // The same app keeps its key when only a version number or a random part in its name changes.
        internal static string KeyOf(StartupItem i) { return i.Kind + "|" + i.Where + "|" + Changes.Steady(i.Kind == "Task" ? i.TaskPath : i.Name); }

        // Our own tasks aren't news: this one, weekly maintenance, and apps the user set to start later.
        static bool Ours(StartupItem i) { return i.Name == Tray.RunName || i.Kind == "Task" && (i.TaskPath ?? "").TrimStart('\\').StartsWith("Cantos PC Tuner", StringComparison.OrdinalIgnoreCase); }

        // ---- The list of what's known ----

        // Null when there's no list yet: then nothing is new, it's only remembered.
        internal static Dictionary<string, bool> Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return null;
                var d = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int t = line.LastIndexOf('\t');
                    if (t > 0) d[line.Substring(0, t)] = line.Substring(t + 1) == "1";
                }
                return d;
            }
            catch (Exception ex) { Util.Log("Start-up watch: couldn't read the list: " + ex.Message); return null; }
        }

        static void Save(Dictionary<string, bool> d)
        {
            try
            {
                Directory.CreateDirectory(Util.AppDir);
                File.WriteAllLines(FilePath, d.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase).Select(k => k.Key.Replace('\t', ' ') + "\t" + (k.Value ? "1" : "0")), new UTF8Encoding(false));
            }
            catch (Exception ex) { Util.Log("Start-up watch: couldn't save the list: " + ex.Message); }
        }

        // Entries that aren't there now stay in the list: one that couldn't be read this time isn't new the next time.
        public static void Remember(List<StartupItem> items)
        {
            var d = Load() ?? new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in items.GroupBy(KeyOf, StringComparer.OrdinalIgnoreCase)) d[g.Key] = g.Any(i => i.Enabled);
            Save(d);
        }

        // The user turned it on or off here: that's no news.
        public static void Changed(StartupItem i)
        {
            if (string.IsNullOrEmpty(i.Where)) { Mark(i.Kind == "Task" ? i.TaskPath : i.Name, i.Enabled); return; }   // an undo knows only the name
            var d = Load(); if (d == null) return;
            d[KeyOf(i)] = i.Enabled; Save(d);
        }

        // The user deleted it: if it comes back, that is news. Undoing the delete isn't (`name`: the entry's name, or the task's path).
        public static void Deleted(StartupItem i)
        {
            var d = Load(); if (d == null) return;
            d[KeyOf(i)] = false; Save(d);
        }

        public static void PutBack(string name) { Mark(name, true); }

        static void Mark(string name, bool on)
        {
            var d = Load(); if (d == null) return;
            foreach (var k in d.Keys.Where(k => k.EndsWith("|" + Changes.Steady(name), StringComparison.OrdinalIgnoreCase)).ToList()) d[k] = on;
            Save(d);
        }

        internal static List<News> Compare(Dictionary<string, bool> known, List<StartupItem> items)
        {
            var l = new List<News>();
            if (known == null) return l;
            foreach (var g in items.Where(i => i.Enabled && !Ours(i)).GroupBy(KeyOf, StringComparer.OrdinalIgnoreCase))
            {
                bool on;
                if (!known.TryGetValue(g.Key, out on)) l.Add(new News { Name = g.First().Name });
                else if (!on) l.Add(new News { Name = g.First().Name, Back = true });
            }
            return l;
        }

        // For the Start-up apps page: what's new since it was last looked at, whether or not the watch is on.
        public static List<News> Take(List<StartupItem> items)
        {
            var l = Compare(Load(), items);
            foreach (var n in Kept()) if (l.All(x => x.Name != n.Name) && items.Any(i => i.Enabled && i.Name == n.Name)) l.Add(n);
            Seen();
            Remember(items);
            return l;
        }

        static List<News> Kept() { return (Settings.Get(NewsKey) ?? "").Split('\n').Where(s => s.Length > 1).Select(s => new News { Name = s.Substring(1), Back = s[0] == '1' }).ToList(); }
        public static void Seen() { if (Settings.Get(NewsKey) != null) Settings.Set(NewsKey, null); }
        public static string Pending() { var l = Kept(); return l.Count == 0 ? null : Say(l); }

        // "Discord now starts with Windows." "OneDrive is starting with Windows again."
        internal static string Say(List<News> l)
        {
            var added = l.Where(n => !n.Back).Select(n => n.Name).ToList(); var back = l.Where(n => n.Back).Select(n => n.Name).ToList();
            var s = new List<string>();
            if (added.Count == 1) s.Add(L.F("{0} now starts with Windows.", added[0]));
            if (added.Count > 1) s.Add(L.F("These now start with Windows: {0}.", Names(added)));
            if (back.Count == 1) s.Add(L.F("{0} was turned off, but starts with Windows again.", back[0]));
            if (back.Count > 1) s.Add(L.F("These were turned off, but start with Windows again: {0}.", Names(back)));
            return string.Join(" ", s);
        }

        static string Names(List<string> l) { return string.Join(", ", l.Take(4)) + (l.Count > 4 ? " " + L.F("(and {0} more)", l.Count - 4) : ""); }

        // ---- The look at sign-in ----

        internal static Func<List<StartupItem>> Reader = StartupMgr.List;                 // the self-test reads made-up lists
        internal static Action<string, string> Teller = (title, text) => AutoClean.Notify(title, text, 30, "--page startup");

        public static int Run()
        {
            try
            {
                var items = Reader();
                if (items.Count == 0) { Util.Log("Start-up watch: nothing could be read"); return 1; }
                var known = Load(); var news = Compare(known, items);
                Remember(items);
                Util.Log("Start-up watch: " + items.Count + " entries, " + (known == null ? "remembered for the first time" : news.Count + " new"));
                if (news.Count == 0) return 0;
                // Kept with what an earlier look found, in case that notification was missed too.
                var kept = (Settings.Get(NewsKey) ?? "").Split('\n').Where(s => s.Length > 1).Concat(news.Select(n => (n.Back ? "1" : "0") + n.Name.Replace('\n', ' '))).Distinct();
                Settings.Set(NewsKey, string.Join("\n", kept));
                Teller(L.T("New start-up app"), Say(news) + " " + L.T("Click to look at it or turn it off."));
                return 0;
            }
            catch (Exception ex) { Util.Log("Start-up watch failed: " + ex); return 1; }
        }

        // ---- Turning it on and off ----

        public static bool IsOn() { return Util.Run(Util.Sys("schtasks.exe"), "/Query /TN \"" + TaskName + "\"", 15000).Code == 0; }

        internal static string Xml(string exe, string sid)
        {
            Func<string, string> x = s => SecurityElement.Escape(s ?? "");
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\n<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\n" +
                "  <RegistrationInfo><Author>Cantos PC Tuner</Author><Description>Tells you when a program added itself to start-up. It looks once, a minute after you sign in, and closes again. Turn it off in Cantos PC Tuner, under Settings.</Description></RegistrationInfo>\n" +
                "  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + x(sid) + "</UserId><Delay>PT1M</Delay></LogonTrigger></Triggers>\n" +
                "  <Principals><Principal id=\"Author\"><UserId>" + x(sid) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>\n" +
                "  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
                "<StartWhenAvailable>false</StartWhenAvailable><IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>" +
                "<AllowStartOnDemand>true</AllowStartOnDemand><Enabled>true</Enabled><Hidden>false</Hidden><ExecutionTimeLimit>PT1H</ExecutionTimeLimit><Priority>7</Priority></Settings>\n" +
                "  <Actions Context=\"Author\"><Exec><Command>" + x(exe) + "</Command><Arguments>--startup-watch</Arguments></Exec></Actions>\n</Task>\n";
        }

        internal static Func<bool, string> Switch = on => on ? Enable() : Disable();   // the click test has a stand-in

        // Returns null or an error.
        static string Enable()
        {
            string err = AutoClean.CopySelf();
            if (err != null) return err;
            string file = Path.Combine(Path.GetTempPath(), "CantosPCTuner-watch-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                File.WriteAllText(file, Xml(AutoClean.CopyPath, WindowsIdentity.GetCurrent().User.Value), Encoding.Unicode);
                var r = Util.Run(Util.Sys("schtasks.exe"), "/Create /F /TN \"" + TaskName + "\" /XML \"" + file + "\"", 30000);
                if (r.Code != 0)
                {
                    AutoClean.DropCopy();
                    string why = (r.Err + " " + r.Out).Trim();
                    return Util.IsAdmin ? why : L.F("Windows didn't allow it without administrator: {0}", why);
                }
            }
            finally { try { File.Delete(file); } catch { } }
            Remember(Reader());   // what starts now is known; only what comes later is news
            History.Add("Settings", "Turned on the start-up watch", L.T("It looks once, a minute after you sign in, and tells you when a program added itself to start-up."), "", "", "Turn it off in Settings.");
            return null;
        }

        static string Disable()
        {
            var r = Util.Run(Util.Sys("schtasks.exe"), "/Delete /TN \"" + TaskName + "\" /F", 30000);
            if (r.Code != 0 && IsOn()) return (r.Err + r.Out).Trim();
            AutoClean.DropCopy();
            History.Add("Settings", "Turned off the start-up watch", "", "", "", "");
            return null;
        }
    }
}
