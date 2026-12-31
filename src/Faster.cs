using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // One thing that makes this PC faster. Do: the program can do it (null = it worked, else what went wrong). Without it, only the person can.
    class FastItem
    {
        public string Key, Name, Why, Helps = "", When = "", Link, LinkText;   // all but Key and Link already in the right language
        public bool Tick, Better, Admin, Locked, Warn; public Func<string> Do;   // Better: worth it here. Locked: needs administrator, and this isn't. Tick: better, and possible right now
    }

    // What the Faster PC tab looks at. Read() fills it from this PC, the self-test makes it up.
    class FastInput
    {
        public bool Admin, Laptop, Wifi, Integrity, RestartPending, WinHdd, CanFastStart;
        public long Memory, FreeC = -1, SizeC = -1; public int Cores; public double DaysOn; public DateTime? CardDriver;
        public List<StartupItem> Startup = new List<StartupItem>(); public Dictionary<string, Impact> Impact = new Dictionary<string, Impact>();
        public List<ServiceItem> Services = new List<ServiceItem>(); public List<RunningApp> Apps = new List<RunningApp>(); public List<string> Overlays = new List<string>();
        public List<InstalledProgram> Unused = new List<InstalledProgram>(); public List<string> Extras = new List<string>();   // Extras: apps that came with Windows and are fine to remove
        public HashSet<string> Off = new HashSet<string>();   // Off: the switches (Tweaks) that could still be set the fast way
        public GameInput Game; public List<Boost.App> Chosen = new List<Boost.App>();
    }

    // Gaming → Faster PC: what starts, runs or is switched on here without games needing it. It only offers what's known to be
    // harmless, says what will be missing, and every change can be undone. Security, updates, sound, graphics and Windows' own
    // services are never offered: turning those off doesn't make games faster.
    static class Faster
    {
        // The self-test puts stand-ins here. Without Power.Arm, which only the real start calls, the real ones do nothing.
        internal static Func<FastInput> Source = Read;
        internal static Func<Tweak, string> Switch = t => Real(() => Tweaks.Set(t, true, "Gaming"));
        internal static Func<StartupItem, string> Quiet = s => Real(() => StartupMgr.SetEnabled(s, false));
        internal static Func<ServiceItem, string> Calm = s => Real(() => Background.SetService(s, "demand"));
        internal static Func<string> Balance = () => Real(() => Tweaks.SetPowerPlan(Tweaks.BalancedGuid, "Balanced", "Gaming"));
        static string Real(Func<string> work) { return Power.Armed ? work() : L.T("This only works in the program itself."); }

        // ---- What starts with Windows ----

        const string Start = "Start of Windows", Mem = "Memory", Net_ = "Internet", Games_ = "Games", Look = "Everyday use";
        class Known { public Regex Match; public bool Tick; public string Why, Name; }
        static Known K(string match, bool tick, string why, string name = null) { return new Known { Match = new Regex(match, RegexOptions.IgnoreCase), Tick = tick, Why = why, Name = name }; }

        // Never offered: protection, VPNs, sound, graphics, touchpads, anti-cheat that must start with Windows, and this program.
        static readonly Regex Keep = new Regex(@"securityhealth|realtek|rtkaud|rtkngui|\bdts|dolby|nahimic|sonic ?studio|waves|maxxaudio|synaptics|\belan|touchpad|igfx|nvcpl|nvbackend|radeon|\bamd|tailscale|wireguard|zerotier|openvpn|nordvpn|expressvpn|protonvpn|surfshark|mullvad|vgtray|vanguard|faceit|cantos ?pc ?tuner", RegexOptions.IgnoreCase);

        static readonly Known[] Starts =
        {
            K(@"onedrive|dropbox|googledrive|google drive|icloud|megasync|\bbox\b|nextcloud|syncthing|backblaze", false, "Your files aren't copied to the cloud until you open it yourself."),
            K(@"\bsteam|epicgames|epic games|eadesktop|ea desktop|\bea app|\borigin\b|ubisoft|uplay|battle\.net|galaxyclient|gog galaxy|riotclient|riot client|rockstar|xboxpcapp|xbox app|playnite", true, "It opens by itself when you start one of its games, so it doesn't have to wait in the background."),
            K(@"autolaunch|chrome|msedge|firefox|\bopera|\bbrave|vivaldi", true, "It keeps a browser in memory before you need one."),
            K(@"torrent", true, "It can use your internet while you play. It still works whenever you open it."),
            K(@"discord|slack|whatsapp|telegram|\bsignal\b|messenger|viber", false, "Messages and calls only arrive once you open it."),
            K(@"teams|skype|zoom|webex|spotify|adobe|acrobat|creative cloud|itunes|quicktime|jusched|ccleaner|overwolf|cyberlink|wondershare|pdf|cortana|copilot|yourphone|phonelink|phone link|deezer|tidal", true, "It still opens when you click it. It just doesn't wait in the background from the start."),
            K(@"icue|corsair|razer|logitech|\blogi|lghub|steelseries|armoury|\basus|msi ?center|dragon ?center|ngenuity|hyperx|nzxt|signalrgb|openrgb|roccat|gigabyte|alienware|vantage|\bomen|wooting|glorious", false, "Lights, extra buttons and profiles can go back to normal until you open it. Keep it if you use those."),
            K(@"afterburner|rtss|rivatuner|fancontrol|fan control|speedfan", false, "Your fan curve and overclock aren't set until you open it."),
            K(@"\bhp\b|epson|canon|brother|scanner", false, "Printing still works. Buttons on the printer and ink warnings may not.")
        };

        // null: it stays, and isn't shown.
        static Known For(StartupItem s)
        {
            string t = s.Name + " | " + s.Publisher + " | " + Path.GetFileName(Util.ExeFromCommand(s.Command ?? "") ?? "") + " | " + (s.TaskPath ?? ""); if (Keep.IsMatch(t) || Background.KindOf(s.Name + " " + s.Publisher) == "Security") return null;
            var k = Starts.FirstOrDefault(x => x.Match.IsMatch(t)); if (k != null) return k;
            if (Background.KindOf(s.Name) == "Updater") return K("", true, "It looks for updates at every start. Programs still update when you open them, or all in one go under Programs → App updates.");
            return K("", false, s.Kind == "Task" ? "This program doesn't know this one. Only turn it off when you know what it's for." : "This program doesn't know this one. If you don't need it right at the start, turn it off: it still opens when you click it.");
        }

        // ---- Services of other companies ----

        static readonly Known[] Serves =
        {
            K(@"^IntelTelemetryAgent$|^IntelCollectorService$|^SystemUsageReportSvc|^ESRV_SVC|^USER_ESRV", true, "Part of Intel's program that collects how PCs are used. No driver needs it.", "Intel's data collection"),
            K(@"^NvTelemetryContainer$", true, "Sends NVIDIA data about how the card is used. The driver doesn't need it.", "NVIDIA's data collection"),
            K(@"^AdobeARMservice$|^AdobeUpdateService$", true, "Looks for Adobe updates. Adobe's programs still update when you open them.", "Adobe's updater"),
            K(@"^DSAService$|^DSAUpdateService$", false, "Looks for new Intel drivers. Without it you look yourself, under This PC → Download drivers.", "Intel Driver & Support Assistant"),
            K(@"^TeamViewer|^AnyDesk|^RustDesk|^LogMeIn|^SplashtopRemote", false, "Nobody can reach this PC from outside until you open it. Keep it if you get help that way, or use this PC from elsewhere.", null),
            K(@"^GooglePlayGamesServices", false, "Only for Android games in Google Play Games. If those don't start anymore, undo it.", "Google Play Games"),
            K(@"^PresentMonSharedService$", false, "Only for Intel's PresentMon, which counts pictures per second.", "Intel PresentMon")
        };

        // ---- Switches in Windows: Tweaks has their names and what they do. ----

        class Knob { public string Id, Helps; public int Tick; }   // Tick: 1 yes, 0 no, 2 only on a PC with little memory or few cores
        static readonly Knob[] Knobs = new[]
        {
            new Knob { Id = "gamemode", Helps = Games_, Tick = 1 }, new Knob { Id = "gamedvr", Helps = Games_, Tick = 1 }, new Knob { Id = "windowed", Helps = Games_, Tick = 1 }, new Knob { Id = "no-sharing", Helps = Net_, Tick = 1 },
            new Knob { Id = "widgets", Helps = Mem, Tick = 1 }, new Knob { Id = "edge-background", Helps = Mem, Tick = 1 }, new Knob { Id = "silent-apps", Helps = Look, Tick = 1 }, new Knob { Id = "web-search", Helps = Look, Tick = 1 },
            new Knob { Id = "transparency", Helps = Look, Tick = 2 }, new Knob { Id = "animations", Helps = Look, Tick = 2 }, new Knob { Id = "hags", Helps = Games_ }, new Knob { Id = "power-high", Helps = Games_ }, new Knob { Id = "mouse-accel", Helps = Games_ },
            new Knob { Id = "startup-delay", Helps = Start }, new Knob { Id = "fast-start", Helps = Start }
        };
        internal static IEnumerable<string> Ids { get { return Knobs.Select(k => k.Id); } }

        // ---- Reading ----

        static readonly string[][] Draws = { new[] { "NVIDIA Overlay", "NVIDIA" }, new[] { "NVIDIA Share", "NVIDIA" }, new[] { "Overwolf", "Overwolf" }, new[] { "RTSS", "RivaTuner" }, new[] { "Medal", "Medal" }, new[] { "GameBar", "Xbox Game Bar" } };

        public static FastInput Read()
        {
            var i = new FastInput { Admin = Util.IsAdmin, Laptop = Battery.Present(), DaysOn = Slow.DaysOn(), RestartPending = Slow.RestartWaits(), Cores = Environment.ProcessorCount, Memory = Running.Memory()[0], Chosen = Boost.Chosen }; var jobs = new List<Action>
            {
                () => i.Startup = StartupMgr.List().Where(s => s.Enabled).ToList(), () => { string why; i.Impact = StartupImpact.Read(out why); }, () => i.Services = Background.Services().Where(s => s.Mode == "Automatic").ToList(), () => i.Game = Gaming.Read(),
                () => { Boost.LookAgain(); var r = new Running(); r.Sample(); System.Threading.Thread.Sleep(1500); var now = r.Sample(); i.Apps = now.Where(Boost.Can).ToList(); i.Overlays = now.Where(a => a.Path != null).Select(a => Draws.FirstOrDefault(d => d[0].Equals(Path.GetFileNameWithoutExtension(a.Path), StringComparison.OrdinalIgnoreCase))).Where(d => d != null).Select(d => d[1]).Distinct().ToList(); },
                () => { var l = Programs.List(); LastUse.Fill(l); i.Unused = l.Where(LastUse.NotIn6Months).ToList(); }, () => i.WinHdd = ThisPc.WindowsOnHardDisk(), () => i.Extras = StoreApps.List().Where(a => a.Recommend && !a.NonRemovable && !a.Keep && !a.System).Select(a => a.Display).Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList(),
                () => { var c = new DriveInfo(Util.W.Substring(0, 3)); i.FreeC = c.AvailableFreeSpace; i.SizeC = c.TotalSize; },
                () => { foreach (var t in Knobs.Select(k => Tweaks.Get(k.Id)).Where(t => t != null)) if (t.IsOn() == false) lock (i.Off) i.Off.Add(t.Id); i.CanFastStart = Tweaks.Get("hibernate").IsOn() == false; },
                () => { object v = Util.RegVal(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled"); i.Integrity = v is int && (int)v == 1; },
                () => { foreach (var o in Util.Wmi("SELECT Name, DriverDate FROM Win32_VideoController")) { DateTime d; string s = Util.Prop(o, "DriverDate"); if (Regex.IsMatch(Util.Prop(o, "Name") ?? "", "nvidia|geforce|radeon|arc", RegexOptions.IgnoreCase) && s != null && s.Length >= 8 && DateTime.TryParseExact(s.Substring(0, 8), "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out d) && (!i.CardDriver.HasValue || d < i.CardDriver)) i.CardDriver = d; } },
                () => { var n = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().Where(x => x.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up && x.GetIPProperties().GatewayAddresses.Count > 0).ToList(); i.Wifi = n.Count > 0 && n.All(x => x.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211); }
            };
            // One part that fails leaves only its own rows out.
            Task.WaitAll(jobs.Select(j => Task.Factory.StartNew(() => { try { j(); } catch (Exception ex) { Util.Log("Faster PC: " + ex.Message); } }, TaskCreationOptions.LongRunning)).ToArray()); return i;
        }

        // ---- What to say ----

        static string Names(IEnumerable<string> l) { var n = l.Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList(); return string.Join(", ", n.Take(4)) + (n.Count > 4 ? "…" : ""); }
        static string Listed(IEnumerable<string> l) { string s = Names(l); return s + (s.EndsWith("…") || s.EndsWith(".") ? " " : ". "); }

        public static List<FastItem> Judge(FastInput i)
        {
            var l = new List<FastItem>(); bool weak = i.Memory > 0 && i.Memory < 9L << 30 || i.Cores > 0 && i.Cores <= 4;

            // What starts with Windows, the slow ones first.
            foreach (var x in i.Startup.Where(s => s.Enabled).Select(s => new { S = s, K = For(s), I = StartupImpact.For(i.Impact, s) }).Where(x => x.K != null).OrderByDescending(x => x.I == null ? 0 : x.I.CpuMs))
            {
                var s = x.S; string slow = x.I != null && x.I.Level == "High" ? " " + L.F("It's one of the slow ones: {0} s of work for the processor at every start.", (x.I.CpuMs / 1000).ToString("0.0", L.Culture)) : "";
                l.Add(new FastItem { Key = "start:" + s.Name, Name = L.F("Don't start {0} with Windows", Short(s.Name)), Why = L.T(x.K.Why) + slow, Helps = Start, Tick = x.K.Tick, When = L.T("Next start"), Admin = s.Kind == "Task" || s.Hive == Microsoft.Win32.RegistryHive.LocalMachine, Do = () => Quiet(s) });
            }

            // Services: every known group is one row.
            foreach (var k in Serves)
            {
                var mine = i.Services.Where(s => s.Mode == "Automatic" && k.Match.IsMatch(s.Name)).ToList(); if (mine.Count == 0) continue;
                l.Add(Service(k.Name != null ? L.T(k.Name) : mine[0].Display, k.Why, k.Tick, mine));
            }
            var ups = i.Services.Where(s => s.Mode == "Automatic" && s.Kind == "Updater" && s.State == "Running" && !Serves.Any(k => k.Match.IsMatch(s.Name))).ToList();
            foreach (var s in ups) l.Add(Service(s.Display, "An updater that runs all the time. Started only when needed, its program still updates.", true, new List<ServiceItem> { s }));

            // Windows' own switches.
            foreach (var k in Knobs)
            {
                var t = Tweaks.Get(k.Id); if (t == null || !i.Off.Contains(k.Id) || k.Id == "power-high" && (i.Laptop || i.Game != null && i.Game.Plan == Gaming.PowerSaver) || k.Id == "startup-delay" && i.Startup.Count > 6 || k.Id == "fast-start" && !i.CanFastStart) continue;
                l.Add(new FastItem { Key = t.Id, Name = L.T(t.Name), Why = L.T(t.Desc), Helps = k.Helps, Tick = k.Tick == 1 || k.Tick == 2 && weak, When = L.T(t.AfterText), Admin = t.Admin, Do = () => Switch(t) });
            }
            if (i.Game != null && i.Game.Plan == Gaming.PowerSaver) l.Insert(0, new FastItem { Key = "power", Name = L.T("Balanced power plan instead of Power saver"), Why = L.T("Power saver slows the processor down."), Helps = Games_, Tick = true, When = L.T("Right away"), Do = () => Balance() });

            // What uses a lot right now, and could be closed while playing. That's Game boost's work.
            foreach (var a in i.Apps.Where(a => (a.Memory >= 400L << 20 || a.Cpu >= 3) && !i.Chosen.Any(c => Boost.Same(c.Path) == Boost.Same(a.Path))).OrderByDescending(a => a.Memory).Take(4))
            {
                var app = a; l.Add(new FastItem { Key = "boost:" + a.Name, Name = L.F("Close {0} while you play", a.Name), Why = L.F("It uses {0} of memory right now. It's closed when a game starts and opened again afterwards, as long as Cantos PC Tuner or its icon by the clock is running. Anything that asks to be saved stays open.", Util.Size(a.Memory)), Helps = Mem, When = L.T("When a game starts"), Do = () => Boosted(app) });
            }
            foreach (var x in l) { x.Better = x.Tick; x.Locked = x.Admin && !i.Admin; if (x.Locked) x.Tick = false; }

            // Only the person can do these.
            Action<bool, string, string, string, string> ask = (warn, name, why, link, text) => l.Add(new FastItem { Key = "you:" + name, Name = L.T(name), Why = L.T(why), Link = link, LinkText = text == null ? "" : L.T(text), Warn = warn });
            if (i.SizeC > 0 && i.FreeC >= 0 && i.FreeC < Math.Min(60L << 30, i.SizeC / 10)) ask(true, L.F("Only {0} free on the Windows drive", Util.Size(i.FreeC)), "Windows and games slow down when it's nearly full. Keep about a tenth of it free.", "go:cleaner", "Clean up");
            if (i.RestartPending || i.DaysOn > 7) ask(false, "Restart the PC", i.RestartPending ? "Windows waits for a restart to finish something." : "It hasn't been restarted for more than a week. A restart clears what piled up in the meantime.", null, null);
            if (i.WinHdd) ask(true, "Windows is on a hard disk", "An SSD is the biggest step for a faster start, and for games that load slowly.", "go:thispc:1", "See what fits");
            if (i.Game != null) foreach (var f in Gaming.Judge(i.Game).Where(f => f.Sev != Sev.Good && (f.Fix == null || f.Fix.StartsWith("url:") || f.Fix.StartsWith("go:") || f.Fix == "screens"))) ask(f.Sev >= Sev.Warn, f.Title, f.Detail, f.Fix == null ? null : f.Fix == "screens" ? "tool:screens" : f.Fix.StartsWith("go:") ? "go:thispc:1|" + f.Item : f.Fix, f.Fix == null ? null : f.FixText);
            if (i.Unused.Count > 0) ask(false, L.F("{0} you haven't opened in 6 months", Util.Plural(i.Unused.Count, "program", "programs")), Listed(i.Unused.OrderByDescending(p => p.SizeBytes).Select(p => p.Name)) + L.T("Uninstall what you don't need: it frees space, and nothing of it can run in the background."), "go:programs:0", "Show me");
            if (i.Extras.Count > 0) ask(false, L.F("{0} you may not need", L.Plural(i.Extras.Count, "app from Windows", "apps from Windows")), Listed(i.Extras) + L.T("They came with Windows and are safe to remove. You can get them back from the Microsoft Store."), "go:programs:2", "Show me");
            if (i.CardDriver.HasValue && i.CardDriver.Value < DateTime.Now.AddMonths(-12)) ask(false, L.F("The graphics driver is from {0}", i.CardDriver.Value.ToString("Y", L.Culture)), "Newer ones often make new games faster, and fix stutter.", "go:thispc:2", "Download drivers");
            if (i.Overlays.Count > 0) ask(false, L.F("Something draws over your games: {0}", Names(i.Overlays)), "An overlay can cost a few pictures per second or make a game stutter. Turn it off in that program's own settings if you don't use it.", null, null);
            if (i.Wifi) ask(false, "This PC is on Wi-Fi", "In online games a cable gives less delay and no sudden jumps. Nothing in Windows helps as much.", null, null);
            if (i.Integrity) ask(false, "Memory integrity is on", "It keeps harmful drivers out of Windows, and can cost a few percent in some games. Best leave it on: some online games even ask for it.", "url:windowsdefender://coreisolation", "Open");
            return l;
        }

        // The line above the list. clean: there's nothing to recommend, also not with administrator.
        internal static string Sum(List<FastItem> l, out bool clean)
        {
            var mine = l.Where(x => x.Do != null).ToList(); int yes = mine.Count(x => x.Tick), locked = mine.Count(x => x.Locked), rest = mine.Count - yes - locked; clean = !mine.Any(x => x.Better); bool first = yes == 0 && !clean;
            string t = first ? L.T("To turn off what you don't need to play, use “Restart as administrator” at the bottom left first.") : clean ? L.T("Nothing is in the way: this PC is set up well for games.") : yes == 1 ? L.T("One of these isn't needed to play. It's ticked.") : L.F("{0} of these aren't needed to play. They're ticked.", yes);
            if (rest > 0) t += " " + L.F("{0} up to you.", L.Plural(rest, "more is", "more are")); if (locked > 0 && !first) t += " " + L.F("{0} administrator: use “Restart as administrator” at the bottom left.", L.Plural(locked, "needs", "need")); return t;
        }

        // "GoogleChromeAutoLaunch_C68C669C8D167C5B" → "Google Chrome", "com.squirrel.Teams.Teams" → "Teams", "electron.app.Notion" → "Notion"
        internal static string Short(string name) { return Regex.Replace(Regex.Replace(name, @"^(Google|Microsoft)(Chrome|Edge)AutoLaunch_.*$", "$1 $2"), @"^(com\.squirrel\.[^.]+|electron\.app)\.(?=.)", ""); }

        static FastItem Service(string name, string why, bool tick, List<ServiceItem> mine)
        {
            return new FastItem { Key = "service:" + name, Name = L.F("{0}: only when needed", name), Why = L.T(why), Helps = Mem, Tick = tick, Admin = true, When = L.T("Next restart"), Do = () => { string bad = null; foreach (var s in mine) { string e = Calm(s); if (e != null) bad = e; } return bad; } };
        }

        // Game boost closes it from now on. Undo takes it off the list again.
        static string Boosted(RunningApp a)
        {
            bool was = Boost.Auto; var me = Boost.Of(a); var l = Boost.Chosen; if (!l.Any(c => Boost.Same(c.Path) == Boost.Same(me.Path))) l.Add(me); Boost.Chosen = l; Boost.Auto = true; Boost.LookAgain();
            History.Add("Gaming", L.F("Game boost closes {0} while you play", a.Name), "", "boost", Uri.EscapeDataString(me.Path) + "|" + (was ? "1" : "0")); return null;
        }
        internal static string UndoBoost(string data)
        {
            var f = data.Split('|'); if (f.Length != 2) return "Bad history entry."; string path = Uri.UnescapeDataString(f[0]); var l = Boost.Chosen.Where(c => Boost.Same(c.Path) != Boost.Same(path)).ToList(); Boost.Chosen = l; if (l.Count == 0 && f[1] == "0") Boost.Auto = false; return null;
        }

        // ---- Doing and undoing ----

        // Does the ticked ones and remembers what it changed. Returns what couldn't be done.
        public static List<string> Apply(List<FastItem> l)
        {
            var bad = new List<string>(); var before = new HashSet<string>(History.Load().Select(h => h.Id));
            foreach (var x in l.Where(x => x.Do != null)) { string err; try { err = x.Do(); } catch (Exception ex) { err = ex.Message; } if (err != null) bad.Add(x.Name + ": " + L.T(err)); }
            var made = History.Load().Where(h => !before.Contains(h.Id) && h.CanUndo).Select(h => h.Id).ToList(); if (made.Count > 0) { var had = Mine().Select(h => h.Id); if (Changed == null || Mine().Count == 0) Settings.Set("fasterAt", DateTime.Now.ToString("o")); Settings.Set("fasterIds", string.Join(",", had.Concat(made))); } return bad;
        }
        // What was changed here and isn't undone yet, the newest first.
        public static List<HistoryEntry> Mine() { var ids = new HashSet<string>((Settings.Get("fasterIds") ?? "").Split(',')); return History.Load().Where(h => ids.Contains(h.Id) && h.CanUndo).ToList(); }
        public static List<string> UndoAll() { var bad = new List<string>(); foreach (var h in Mine()) { string err = History.Undo(h); if (err != null) bad.Add(h.Title + ": " + L.T(err)); } if (bad.Count == 0) { Settings.Set("fasterIds", null); Settings.Set("fasterAt", null); } return bad; }
        public static DateTime? Changed { get { DateTime d; return DateTime.TryParse(Settings.Get("fasterAt") ?? "", null, System.Globalization.DateTimeStyles.RoundtripKind, out d) ? d : (DateTime?)null; } }

        // Windows' own times of its starts, before the changes and since. null: not enough starts yet.
        public static string Since(DateTime at, List<BootPoint> l, out bool faster)
        {
            faster = false; var a = l.Where(b => b.When < at).ToList(); a = a.Skip(Math.Max(0, a.Count - 5)).ToList(); var z = l.Where(b => b.When > at).ToList(); z = z.Skip(Math.Max(0, z.Count - 5)).ToList(); if (a.Count < 2 || z.Count < 2) return null;
            Func<List<BootPoint>, double> mid = q => q.Select(b => b.TotalMs).OrderBy(v => v).ElementAt(q.Count / 2) / 1000.0; double was = mid(a), now = mid(z); string x = Math.Round(was).ToString(L.Culture), y = Math.Round(now).ToString(L.Culture); faster = now <= was - 2;
            return faster ? L.F("Since your changes Windows starts in {0} seconds instead of {1}.", y, x) : now >= was + 5 ? L.F("Windows starts in {0} seconds now and took {1} before. Something else must be slowing it down.", y, x) : L.F("Windows starts about as fast as before your changes ({0} seconds).", y);
        }
    }

    partial class GamingPage
    {
        DataGridView gFast; Label fastSays; Button fastDo, fastBack; List<FastItem> fast; string fastBoot; bool fastBetter; const int LinkCol = 4;
        internal TabStrip Tabs { get { return tabs; } } internal List<FastItem> Fast { get { return fast; } } internal DataGridView FastList { get { return gFast; } } internal string FastSays { get { return fastSays.Text; } } internal Button FastDo { get { return fastDo; } } internal Button FastBack { get { return fastBack; } }

        Panel FasterTab()
        {
            var p = new Panel { BackColor = Theme.Bg }; var bar = Ui.Toolbar(); fastDo = Act(bar, "Do what's ticked", DoFast, true, "Changing…"); bar.Controls.Add(Ui.Btn("Tick the recommended", (s, e) => TickFast())); Act(bar, "Check again", LoadFast, false, "Checking…"); fastBack = Act(bar, "Undo it all", UndoFast, false, "Undoing…"); fastBack.Visible = false;
            fastSays = new Label { UseMnemonic = false, Font = Theme.Bold, ForeColor = Theme.Text, Dock = DockStyle.Top, AutoSize = false, Height = Ui.S(30), TextAlign = ContentAlignment.MiddleLeft };
            EventHandler fit = (s, e) => { if (fastSays.Width < 60) return; int h = Math.Max(Ui.S(30), TextRenderer.MeasureText(fastSays.Text, fastSays.Font, new Size(fastSays.Width - Ui.S(6), 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + Ui.S(10)); if (h != fastSays.Height) fastSays.Height = h; }; fastSays.SizeChanged += fit; fastSays.TextChanged += fit;
            gFast = Ui.Grid(); Ui.CheckCol(gFast, false); Ui.Col(gFast, "What", 30); Ui.Col(gFast, "What it does, and what you'd miss", 46); Ui.Col(gFast, "Helps", L.Es ? 15 : 12); var act = Ui.Col(gFast, "When it counts", L.Es ? 16 : 14); foreach (DataGridViewColumn c in gFast.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable; Ui.Wrap(gFast, 1, 2, 3, 4);
            gFast.CurrentCellDirtyStateChanged += (s, e) => { if (gFast.IsCurrentCellDirty) gFast.CommitEdit(DataGridViewDataErrorContexts.Commit); }; gFast.CellValueChanged += (s, e) => { if (e.ColumnIndex == 0 && e.RowIndex >= 0) CountFast(); };
            gFast.CellClick += (s, e) => { var x = e.RowIndex >= 0 && e.ColumnIndex == LinkCol ? gFast.Rows[e.RowIndex].Tag as FastItem : null; if (x != null && x.Link != null) Follow(x.Link); };
            gFast.CellMouseEnter += (s, e) => { var x = e.RowIndex >= 0 && e.ColumnIndex == LinkCol ? gFast.Rows[e.RowIndex].Tag as FastItem : null; gFast.Cursor = x != null && x.Link != null ? Cursors.Hand : Cursors.Default; }; gFast.MouseLeave += (s, e) => gFast.Cursor = Cursors.Default;
            var hint = Ui.Hint("Left alone on purpose: antivirus, updates, sound, graphics, VPN and Windows' own services. Turning those off doesn't make games faster. Expect a faster start and steadier games. For more pictures per second, use Best settings.");
            Ui.Layout(p, gFast, bar, fastSays, hint); return p;
        }

        void Follow(string link)
        {
            if (link.StartsWith("url:")) { Util.Open(link.Substring(4)); SetStatus("Windows' own settings page is open. Press Check again when you're done."); return; }
            if (link.StartsWith("tool:")) { var h = MyTools.Get(link.Substring(5)); if (h != null && Main != null) h.Open(Main); return; }
            var f = link.Substring(3).Split('|'); if (Main != null) Main.Go(f[0], f.Length > 1 && f[1].Length > 0 ? f[1] : null);
        }

        async Task LoadFast()
        {
            Ui.Empty(gFast, null); if (fast == null) { fastSays.ForeColor = Theme.Muted; fastSays.Text = L.T("Looking at what starts, runs and is switched on…"); }
            var at = Faster.Mine().Count > 0 ? Faster.Changed : null; bool better = false; string boot = null; var i = await Task.Run(() => { if (at.HasValue) boot = Faster.Since(at.Value, BootTimes.Load(), out better); return Faster.Source(); }); if (IsDisposed) return;
            fast = Faster.Judge(i); fastBoot = boot; fastBetter = better; FillFast(null); SetStatus("");
        }

        void FillFast(string after)
        {
            gFast.Rows.Clear(); var mine = fast.Where(x => x.Do != null).ToList();
            Action<string, List<FastItem>> part = (title, l) =>
            {
                if (l.Count == 0) return; int h = gFast.Rows.Add(false, L.T(title), "", "", ""); var top = gFast.Rows[h]; top.Cells[0] = new DataGridViewTextBoxCell { Value = "" }; top.Cells[0].ReadOnly = true; top.DefaultCellStyle.Font = Theme.Bold; top.DefaultCellStyle.ForeColor = top.DefaultCellStyle.SelectionForeColor = Theme.Accent; top.DefaultCellStyle.BackColor = top.DefaultCellStyle.SelectionBackColor = Theme.Panel2;
                foreach (var x in l)
                {
                    bool locked = x.Locked; int n = gFast.Rows.Add(x.Tick && after == null, x.Name, x.Why, L.T(x.Helps), x.Do == null ? x.LinkText : locked ? L.T("Needs administrator") : x.When); var r = gFast.Rows[n]; r.Tag = x; r.Cells[1].Style.Font = Theme.Bold;
                    if (x.Do == null || locked) { r.Cells[0] = new DataGridViewTextBoxCell { Value = "" }; r.Cells[0].ReadOnly = true; } if (locked) r.Cells[LinkCol].Style.ForeColor = r.Cells[LinkCol].Style.SelectionForeColor = Theme.Muted;
                    if (x.Link != null) { var c = r.Cells[LinkCol].Style; c.Font = Theme.Bold; c.ForeColor = c.SelectionForeColor = Theme.Accent; } if (x.Warn) r.Cells[1].Style.ForeColor = r.Cells[1].Style.SelectionForeColor = Theme.Warn;
                }
            };
            part("You don't need these to play", mine.Where(x => x.Better).ToList()); part("Up to you", mine.Where(x => !x.Better).ToList()); part("Only you can do these", fast.Where(x => x.Do == null).OrderByDescending(x => x.Warn).ToList());
            gFast.ClearSelection(); Ui.Empty(gFast, "Nothing is in the way: this PC is set up well for games."); fastBack.Visible = Faster.Mine().Count > 0; CountFast(); if (after != null) { fastSays.Text = after; return; }
            bool clean; string t = Faster.Sum(fast, out clean); if (fastBoot != null) t = fastBoot + "\n" + t; fastSays.Text = t; fastSays.ForeColor = fastBetter || clean ? Theme.Good : Theme.Text;
        }
        void TickFast() { if (fast == null) return; foreach (DataGridViewRow r in gFast.Rows) { var x = r.Tag as FastItem; if (x != null && r.Cells[0] is DataGridViewCheckBoxCell) r.Cells[0].Value = x.Better; } CountFast(); }
        void CountFast() { int n = Ui.Checked<FastItem>(gFast, 0).Count; fastDo.Text = L.T("Do what's ticked") + (n > 0 ? " (" + n + ")" : ""); }

        internal async Task DoFast()
        {
            gFast.EndEdit(); var l = Ui.Checked<FastItem>(gFast, 0); if (l.Count == 0) { fastSays.ForeColor = Theme.Warn; fastSays.Text = L.T("Tick what to change first."); SetStatus(""); return; } if (Power.Armed && l.Any(x => x.Admin) && !await RestorePointFirst()) return; SetStatus("Changing…");
            var bad = await Task.Run(() => Faster.Apply(l)); if (IsDisposed) return; bool start = l.Any(x => x.Key.StartsWith("start:") || x.Admin); string t = L.F("Done: {0} of {1}.", l.Count - bad.Count, l.Count) + (bad.Count > 0 ? " " + L.F("Not done: {0}", string.Join("; ", bad.Take(3))) : "") + (bad.Count < l.Count && start ? " " + L.T("Restart the PC when it suits you. After two starts it says here how much faster Windows starts.") : "") + (bad.Count < l.Count ? " " + L.T("“Undo it all” puts everything back.") : "");
            var i = await Task.Run(() => Faster.Source()); if (IsDisposed) return; fast = Faster.Judge(i); FillFast(t); fastSays.ForeColor = bad.Count > 0 ? Theme.Warn : Theme.Good; SetStatus("");
        }

        internal async Task UndoFast()
        {
            var bad = await Task.Run(() => Faster.UndoAll()); var i = await Task.Run(() => Faster.Source()); if (IsDisposed) return; fast = Faster.Judge(i); fastBoot = null; fastBetter = false; FillFast(bad.Count == 0 ? L.T("Everything is back the way it was.") : L.F("Not done: {0}", string.Join("; ", bad.Take(3)))); fastSays.ForeColor = bad.Count > 0 ? Theme.Warn : Theme.Good; SetStatus("");
        }
    }
}
