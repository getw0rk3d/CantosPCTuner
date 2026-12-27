using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace PCTuner
{
    // Three things worth a notification while the program is closed: somebody new in the home network, a drive that's almost full,
    // and a better part for this PC (Better.cs). A scheduled task looks once an hour and closes again; nothing keeps running.
    // All of them are off unless chosen.
    static class Watch
    {
        public const string TaskName = "Cantos PC Tuner watch";
        const string ToldKey = "watchTold";            // what was said, and when: C:|2026-12-22 per line

        public static bool Network { get { return Settings.Bool("watchNetwork", false); } set { Settings.SetBool("watchNetwork", value); } }
        public static bool Drives { get { return Settings.Bool("watchDrives", false); } set { Settings.SetBool("watchDrives", value); } }

        public static bool Parts { get { return Settings.Bool("watchParts", false); } set { Settings.SetBool("watchParts", value); } }

        // ---- A drive that's almost full ----

        internal class Room { public string Name; public long Free, Size; public bool System; }

        internal static Func<List<Room>> Reader = () =>
        {
            string home = Path.GetPathRoot(Util.W);
            return DriveInfo.GetDrives().Where(d => { try { return d.DriveType == DriveType.Fixed && d.IsReady; } catch { return false; } })
                .Select(d => new Room { Name = d.Name.TrimEnd('\\'), Free = d.TotalFreeSpace, Size = d.TotalSize, System = d.Name.Equals(home, StringComparison.OrdinalIgnoreCase) }).ToList();
        };

        // Windows needs room to work on its own drive, so that one counts as full earlier. Small partitions made by the PC's
        // maker are full on purpose.
        internal static bool Low(Room r)
        {
            const long gb = 1L << 30; if (r.Size < 20 * gb) return false;
            return r.System ? r.Free < 10 * gb || r.Free < r.Size / 10 && r.Free < 40 * gb : r.Free < 5 * gb || r.Free < r.Size / 20 && r.Free < 20 * gb;
        }

        // The drives to tell about today: a full one is said once, then every week while it lasts. `told` is updated in place.
        internal static List<Room> Full(List<Room> all, Dictionary<string, string> told, DateTime today)
        {
            var l = new List<Room>(); var low = all.Where(Low).ToList();
            foreach (var r in low)
            {
                string last; DateTime d;
                if (told.TryGetValue(r.Name, out last) && DateTime.TryParseExact(last, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && (today - d).TotalDays < 7) continue;
                l.Add(r); told[r.Name] = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
            foreach (var k in told.Keys.Where(k => all.Any(r => r.Name == k) && low.All(r => r.Name != k)).ToList()) told.Remove(k);
            return l;
        }

        internal static string Say(List<Room> l)
        {
            return string.Join(" ", l.Select(r => L.F("Drive {0} is almost full: {1} free of {2}.", r.Name, Util.Size(r.Free), Util.Size(r.Size)))) + " " + L.T("Click to make room.");
        }

        // ---- Somebody new in the network ----

        internal static string Say(NetHome h)
        {
            var fresh = h.Devices.Where(d => d.Here && d.New).ToList();
            if (fresh.Count == 0) return null;
            Func<NetDevice, string> name = d => d.Shown.Length > 0 ? d.Shown : d.Maker.Length > 0 ? L.F("a device by {0}", d.Maker) : d.Private ? L.T("a phone, tablet or laptop") : L.F("a device at {0}", d.Ip);
            string s = fresh.Count == 1 ? L.F("New in your home network: {0}.", name(fresh[0])) : L.F("{0} new devices in your home network: {1}.", fresh.Count, string.Join(", ", fresh.Take(3).Select(name)) + (fresh.Count > 3 ? "…" : ""));
            return s + " " + L.T("Not yours? Click to look.");
        }

        // ---- The look, once an hour ----

        internal static Action<string, string, string> Teller = (title, text, page) => AutoClean.Notify(title, text, 40, "--page " + page);

        internal static Func<PcFacts> Pc = () => MyParts.With(ThisPc.Read());

        public static int Run()
        {
            try
            {
                if (Drives)
                {
                    var told = AutoClean.Pairs((Settings.Get(ToldKey) ?? "").Replace('|', '\t')); var full = Full(Reader(), told, DateTime.Today);
                    Settings.Set(ToldKey, told.Count == 0 ? null : string.Join("\n", told.Select(k => k.Key + "|" + k.Value)));
                    Util.Log("Watch: drives, " + full.Count + " to tell about");
                    if (full.Count > 0) { Teller(L.T("A drive is almost full"), Say(full), "cleaner"); return 0; }
                }
                if (Parts && Better.Due(DateTime.Today))
                {
                    bool asked; var p = PartList.Newest(true, out asked); if (asked) PriceLog.Note(p);
                    if (asked)   // no internet: again in an hour
                    {
                        Better.Done(DateTime.Today); string title, say = Better.News(p, Pc, Settings.Get("upgradeUse"), out title);
                        Util.Log("Watch: parts list of " + p.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + (say == null ? ", nothing to tell" : ", something to tell"));
                        if (say != null) { Teller(title, say, "thispc:1"); return 0; }
                    }
                }
                if (Network)
                {
                    var h = NetDevices.Scan((a, b) => { }, System.Threading.CancellationToken.None);
                    if (h.Problem != null) return 0;
                    // Only at home: a network that was looked at once in the program. A café's is nobody's business.
                    if (NetDevices.Load().All(x => x.Key != h.Network)) { Util.Log("Watch: not a network that's known here"); return 0; }
                    NetDevices.Remember(h, DateTime.Now, true); string s = Say(h);
                    Util.Log("Watch: network, " + h.Devices.Count(d => d.Here) + " devices, " + h.Devices.Count(d => d.Here && d.New) + " new");
                    if (s != null) Teller(L.T("New device in your network"), s, "network");
                }
                if (Monthly.Due(DateTime.Now)) Monthly.Tell(0);
                return 0;
            }
            catch (Exception ex) { Util.Log("Watch failed: " + ex); return 1; }
        }

        // ---- Turning it on and off ----

        public static bool IsOn() { return Util.Run(Util.Sys("schtasks.exe"), "/Query /TN \"" + TaskName + "\"", 15000).Code == 0; }

        internal static string Xml(string exe, string sid, DateTime start)
        {
            Func<string, string> x = s => SecurityElement.Escape(s ?? "");
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\n<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\n" +
                "  <RegistrationInfo><Author>Cantos PC Tuner</Author><Description>Looks once an hour for what you chose in Settings (a new device in the home network, a drive that's almost full, a better part for this PC), and closes again. Turn it off in Cantos PC Tuner, under Settings.</Description></RegistrationInfo>\n" +
                "  <Triggers><TimeTrigger><Repetition><Interval>PT1H</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition><StartBoundary>" + start.ToString("s", CultureInfo.InvariantCulture) + "</StartBoundary><Enabled>true</Enabled></TimeTrigger></Triggers>\n" +
                "  <Principals><Principal id=\"Author\"><UserId>" + x(sid) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>\n" +
                "  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>true</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
                "<StartWhenAvailable>false</StartWhenAvailable><IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>" +
                "<AllowStartOnDemand>true</AllowStartOnDemand><Enabled>true</Enabled><Hidden>false</Hidden><ExecutionTimeLimit>PT1H</ExecutionTimeLimit><Priority>7</Priority></Settings>\n" +
                "  <Actions Context=\"Author\"><Exec><Command>" + x(exe) + "</Command><Arguments>--watch</Arguments></Exec></Actions>\n</Task>\n";
        }

        internal static Func<bool, string> Switch = on => on ? Enable() : Disable();   // the tests have a stand-in

        // Saves the choice, and makes or removes the task to match. Returns null or an error; then the choice is taken back.
        public static string Set(bool network, bool on) { return Set(network ? "network" : "drives", on); }
        public static string Set(string what, bool on)
        {
            bool n = Network, d = Drives, p = Parts, was = n || d || p;
            if (what == "network") Network = on; else if (what == "parts") Parts = on; else Drives = on;
            bool now = Network || Drives || Parts, asked; string err = null;
            if (now != was) err = Switch(now);
            if (err != null) { Network = n; Drives = d; Parts = p; return err; }
            if (what == "parts" && on) Better.Remember(PartList.Newest(false, out asked));   // what's in the list today isn't news
            History.Add("Settings", on ? "Turned on an alert" : "Turned off an alert", L.T(what == "network" ? "New devices in the home network" : what == "parts" ? "A better part for this PC" : "A drive that's almost full"), "", "", on ? "Turn it off in Settings." : "");
            return null;
        }

        static string Enable()
        {
            string err = AutoClean.CopySelf(); if (err != null) return err;
            string file = Path.Combine(Path.GetTempPath(), "CantosPCTuner-hourly-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                File.WriteAllText(file, Xml(AutoClean.CopyPath, WindowsIdentity.GetCurrent().User.Value, DateTime.Now.AddMinutes(10)), Encoding.Unicode);
                var r = Util.Run(Util.Sys("schtasks.exe"), "/Create /F /TN \"" + TaskName + "\" /XML \"" + file + "\"", 30000);
                if (r.Code == 0) return null;
                AutoClean.DropCopy(); string why = (r.Err + " " + r.Out).Trim();
                return Util.IsAdmin ? why : L.F("Windows didn't allow it without administrator: {0}", why);
            }
            finally { try { File.Delete(file); } catch { } }
        }

        static string Disable()
        {
            var r = Util.Run(Util.Sys("schtasks.exe"), "/Delete /TN \"" + TaskName + "\" /F", 30000);
            if (r.Code != 0 && IsOn()) return (r.Err + r.Out).Trim();
            AutoClean.DropCopy(); return null;
        }
    }
}
