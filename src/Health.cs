using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace PCTuner
{
    class ScanState
    {
        public List<CleanTarget> Targets;
        public List<AppUpdate> Updates;
        public List<WuUpdate> Wu;
        public List<DeviceIssue> Devices;
        public List<DriverInfo> Drivers;
        public List<KeyComponent> Keys;
        public List<StartupItem> Startup;
        public Dictionary<string, Impact> Impacts;
        public List<InstalledProgram> Programs;
        public List<Finding> Security;
        public List<RuntimeComponent> Runtimes;
        public List<DriverPackage> Packages;
    }

    class ScanStep
    {
        public string Name;
        public Func<ScanState, List<Finding>> Run;
        public ScanStep(string n, Func<ScanState, List<Finding>> r) { Name = n; Run = r; }
    }

    static class Health
    {
        internal static Finding NoAnswer() { return new Finding(Sev.Warn, "System", "Windows' list of hardware doesn't answer", "Parts, drivers and drives can't be checked, here or in other programs. Repair → “Repair Windows' list of hardware” helps most of the time.", "repair"); }

        // Opened with an administrator's password by somebody without administrator rights.
        internal static Finding OtherUser(string who, string asWho)
        {
            return new Finding(Sev.Warn, "System", L.F("Opened with the account {0}", asWho), L.F("You're signed in as {0}. What's for the whole PC works as usual, but start-up apps, personal folders and the switches for one person are the ones of {1}, not yours. For your own, open the app again and press No when Windows asks.", who, asWho), null);
        }

        public static List<Finding> Checks()
        {
            var f = new List<Finding>();
            const string A = "System";
            string who = Util.SignedIn(); if (who != null) f.Add(OtherUser(who, Environment.UserName));

            var os = Util.Wmi("SELECT LastBootUpTime, TotalVisibleMemorySize, FreePhysicalMemory FROM Win32_OperatingSystem").FirstOrDefault();
            if (os == null) f.Add(NoAnswer());
            if (os != null)
            {
                var boot = Util.CimDate(Util.Prop(os, "LastBootUpTime"));
                if (boot.HasValue)
                {
                    var up = DateTime.Now - boot.Value;
                    f.Add(up.TotalDays > 7
                        ? new Finding(Sev.Warn, A, L.F("Not restarted in {0} days", (int)up.TotalDays), "Restart to clear memory and finish updates. \"Shut down\" with Fast Startup doesn't reset Windows; use Restart.", null).WithFix("restart", "Restart…")
                        : new Finding(Sev.Good, A, "Restarted recently", L.F("Running for {0}.", Util.Span(up)), null));
                }
                double total = Convert.ToDouble(os["TotalVisibleMemorySize"] ?? 0), free = Convert.ToDouble(os["FreePhysicalMemory"] ?? 0);
                if (total > 0)
                {
                    int used = (int)Math.Round(100 - free / total * 100);
                    string gb = L.F("{0} GB", (total / 1048576).ToString("0"));
                    f.Add(used >= 85
                        ? Scanner.MemoryFinding(used, gb)
                        : new Finding(Sev.Good, A, L.F("Memory {0}% used", used), L.F("Total memory: {0}.", gb), null));
                }
            }

            // Crashes: a blue screen in the last 2 weeks, a program that crashed 3 times this week, sudden power-offs or
            // graphics driver resets twice in 2 weeks. Open shows the list.
            try
            {
                var cr = Crashes.Read(14);
                var blue = cr.Where(e => e.Kind == "bluescreen").ToList();
                if (blue.Count > 0)
                    f.Add(new Finding(Sev.Warn, A, L.F("Windows stopped with a blue screen {0} in the last 2 weeks", Util.Plural(blue.Count, "time", "times")),
                        blue[0].Code + " " + Crashes.StopName(blue[0].Code) + ". " + L.T(Crashes.StopAdvice(blue[0].Code)), "dialog:crashes"));
                var app = Crashes.ByApp(cr.Where(e => e.When >= DateTime.Now.AddDays(-7)).ToList()).FirstOrDefault(a => a.Crashes >= 3);
                if (app != null)
                    f.Add(new Finding(Sev.Info, A, L.F("{0} crashed {1} this week", app.Name, Util.Plural(app.Crashes, "time", "times")), L.T(Crashes.AppAdvice(app)), "dialog:crashes").About(app.Name));
                int off = cr.Count(e => e.Kind == "poweroff" && e.Detail == ""), gpu = cr.Count(e => e.Kind == "gpu");
                if (off >= 2)
                    f.Add(new Finding(Sev.Info, A, L.F("The PC turned off without shutting down {0} in 2 weeks", Util.Plural(off, "time", "times")),
                        L.T("If it wasn't a power cut, check the power cable and strip, and the temperatures."), "dialog:crashes"));
                if (gpu >= 2)
                    f.Add(new Finding(Sev.Info, A, L.F("The graphics driver stopped and recovered {0} in 2 weeks", Util.Plural(gpu, "time", "times")),
                        L.T("Update the graphics driver from the card maker's site."), "dialog:crashes"));
            }
            catch (Exception ex) { Util.Log("Crash check: " + ex.Message); }

            // Woke up by itself (a network card, a timer, unknown) at least twice in the last week: Open shows what can wake it.
            try
            {
                var wakes = Sleep.Wakes(40);
                int self = wakes.Count(w => w.ByItself && w.Woke >= DateTime.Now.AddDays(-7));
                if (self >= 2)
                    f.Add(new Finding(Sev.Info, A, L.F("The PC woke up by itself {0} this week", Util.Plural(self, "time", "times")),
                        Sleep.ByItselfSummary(wakes, 7) + " " + L.T("If you didn't wake it from another device, see what can wake it."), "dialog:sleep"));
            }
            catch (Exception ex) { Util.Log("Sleep check: " + ex.Message); }

            var lb = LastBoot();
            if (lb != null)
            {
                int total = lb.Item1 / 1000, desk = lb.Item2 / 1000;
                Sev bs = total > 120 ? Sev.Warn : total > 70 ? Sev.Info : Sev.Good;
                f.Add(new Finding(bs, "Start-up", L.F(bs == Sev.Warn ? "Windows took {0} s to start (slow)" : "Windows took {0} s to start", total),
                    L.F("Desktop ready after {0} s, everything settled after {1} s ({2}).", desk, total, lb.Item3.ToString("g", L.Culture)) + (bs == Sev.Good ? "" : " " + L.T("Fewer start-up apps make it faster.")), bs == Sev.Good ? null : "startup")
                    .WithFix("boot-history", "History"));
            }

            bool pending = Util.KeyExists(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending")
                        || Util.KeyExists(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
            if (pending) f.Add(new Finding(Sev.Warn, A, "A restart is waiting", "Windows has updates or changes that finish after a restart.", null).WithFix("restart", "Restart…"));

            foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
            {
                double pct = d.TotalSize > 0 ? (double)d.TotalFreeSpace / d.TotalSize : 1;
                string txt = L.F("{0} free of {1} ({2}%)", Util.Size(d.TotalFreeSpace), Util.Size(d.TotalSize), (int)(pct * 100));
                Sev s = pct < 0.10 ? Sev.Bad : pct < 0.20 ? Sev.Warn : Sev.Good;
                f.Add(new Finding(s, "Storage", L.F(s == Sev.Good ? "Drive {0} has room" : "Drive {0} is getting full", d.Name.TrimEnd('\\')),
                    txt + (s == Sev.Good ? "." : ". " + L.T("Windows slows down when a drive is nearly full: clean junk, then look at Disk space.")), s == Sev.Good ? null : "disk"));
            }

            foreach (var o in Util.Wmi("SELECT FriendlyName, HealthStatus, MediaType FROM MSFT_PhysicalDisk", @"root\Microsoft\Windows\Storage"))
            {
                int hs = Convert.ToInt32(o["HealthStatus"] ?? 5);
                int mt = Convert.ToInt32(o["MediaType"] ?? 0);
                string name = Util.Prop(o, "FriendlyName") + (mt == 4 ? " (SSD)" : mt == 3 ? " (hard drive)" : "");
                f.Add(hs == 0 ? new Finding(Sev.Good, "Storage", L.F("Disk healthy: {0}", name), "Windows reports no problems with this disk.", "disk:3").About(Util.Prop(o, "FriendlyName"))
                    : hs == 1 ? new Finding(Sev.Warn, "Storage", L.F("Disk warning: {0}", name), "Windows reports this disk may be failing. Back up your files now.", "disk:3").About(Util.Prop(o, "FriendlyName"))
                    : hs == 2 ? new Finding(Sev.Bad, "Storage", L.F("Disk unhealthy: {0}", name), "Windows reports this disk is failing. Back up your files now and plan to replace it.", "disk:3").About(Util.Prop(o, "FriendlyName"))
                    : new Finding(Sev.Info, "Storage", L.F("Disk health unknown: {0}", name), "", null));
            }
            // Wear, temperature and errors (administrator only); each read is saved for Disk space → Drive health.
            if (Util.IsAdmin) f.AddRange(DiskHealth.Check());

            var trim = Util.Run(Util.Sys("fsutil.exe"), "behavior query DisableDeleteNotify", 15000);
            if (Tweaks.Trim(trim.Out) == false)
                f.Add(new Finding(Sev.Warn, "Storage", "TRIM is turned off", L.T("SSDs slow down without TRIM, which keeps them fast.") + (Util.IsAdmin ? "" : " " + L.T("Turning it on needs administrator.")), null).WithFix(Util.IsAdmin ? "tweak:trim" : null, Util.IsAdmin ? "Turn on" : null));
            else if (Tweaks.Trim(trim.Out) == true)
                f.Add(new Finding(Sev.Good, "Storage", "TRIM is on for SSDs", "", null));

            var pc = Util.Run(Util.Sys("powercfg.exe"), "/getactivescheme", 15000);
            string plan = Tweaks.PlanName(pc.Out);
            if (plan != null)
            {
                f.Add(Tweaks.IsSaver(pc.Out)
                    ? new Finding(Sev.Warn, A, L.F("Power plan: {0}", plan), "Power saver slows the PC down. Balanced is Windows' normal plan.", null).WithFix("power-balanced", "Use Balanced")
                    : new Finding(Sev.Good, A, L.F("Power plan: {0}", plan), "", null));
            }

            f.AddRange(Security.Antivirus("Security"));

            if (Util.IsAdmin)
            {
                var rps = Util.Wmi("SELECT CreationTime, Description FROM SystemRestore", @"root\default");
                var last = rps.Select(o => Util.CimDate(Util.Prop(o, "CreationTime"))).Where(d => d.HasValue).Select(d => d.Value).DefaultIfEmpty(DateTime.MinValue).Max();
                f.Add(last == DateTime.MinValue
                    ? new Finding(Sev.Warn, "Safety", "No restore point", "Create one before big changes so you can undo them.", "repair").WithFix("restore-point", "Create one")
                    : new Finding(Sev.Good, "Safety", L.F("Last restore point: {0}", last.ToString("d")), "", null));
            }

            object hags = Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode");
            if (hags is int)
                f.Add((int)hags == 2
                    ? new Finding(Sev.Good, "Gaming", "Hardware-accelerated GPU scheduling is on", "", null)
                    : new Finding(Sev.Info, "Gaming", "Hardware-accelerated GPU scheduling is off", L.T("On modern graphics cards it can lower input lag. Needs a restart.") + (Util.IsAdmin ? "" : " " + L.T("Turning it on needs administrator.")), "gaming").WithFix(Util.IsAdmin ? "tweak:hags" : null, Util.IsAdmin ? "Turn on" : null).About(L.T("Hardware-accelerated GPU scheduling is off")));
            object gm = Util.RegVal(RegistryHive.CurrentUser, RegistryView.Registry64, @"Software\Microsoft\GameBar", "AutoGameModeEnabled");
            if (gm is int && (int)gm == 0)
                f.Add(new Finding(Sev.Info, "Gaming", "Game Mode is off", "With Game Mode on, games get priority and Windows holds back background work while you play.", "gaming").WithFix("tweak:gamemode", "Turn on").About(L.T("Game Mode is off")));

            f.AddRange(Warmth.ForOverview(DateTime.Now));   // warmer than some months ago, or time to clean the dust out

            string hib = Path.Combine(Path.GetPathRoot(Util.W), "hiberfil.sys");
            try
            {
                var hf = new FileInfo(hib);
                if (hf.Exists && hf.Length > 8L * 1024 * 1024 * 1024)
                    f.Add(Scanner.Hibernation(hf.Length, new DriveInfo(Path.GetPathRoot(Util.W))));
            }
            catch { }

            return f;
        }

        // The last start-up's times from Windows' own boot measurements (needs administrator to read).
        // Item1 = total ms, Item2 = ms until the desktop was ready, Item3 = when.
        public static Tuple<int, int, DateTime> LastBoot()
        {
            if (!Util.IsAdmin) return null;
            try
            {
                var q = new System.Diagnostics.Eventing.Reader.EventLogQuery("Microsoft-Windows-Diagnostics-Performance/Operational",
                    System.Diagnostics.Eventing.Reader.PathType.LogName, "*[System[(EventID=100)]]") { ReverseDirection = true };
                using (var r = new System.Diagnostics.Eventing.Reader.EventLogReader(q))
                using (var e = r.ReadEvent())
                {
                    if (e == null) return null;
                    string xml = e.ToXml();
                    Func<string, int> get = n => { var m = Regex.Match(xml, "Name='" + n + "'>(\\d+)<"); return m.Success ? int.Parse(m.Groups[1].Value) : -1; };
                    int total = get("BootTime"), main = get("MainPathBootTime");
                    if (total <= 0) return null;
                    return Tuple.Create(total, main > 0 ? main : total, e.TimeCreated ?? DateTime.Now);
                }
            }
            catch { return null; }
        }

        public const string RestoreKey = @"HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore";

        // Makes a fresh restore point. Windows normally allows one every 24 hours and quietly skips the rest
        // (only a warning), so the limit (SystemRestorePointCreationFrequency) is lifted for this one call and
        // put back exactly as it was afterwards. The first line of output is "Restore point created." only
        // when one really was made. `key` and `make` are for the self-test (a throwaway key, a stand-in command).
        public static string RestorePointScript(string key = RestoreKey, string make = null)
        {
            make = make ?? "Checkpoint-Computer -Description 'Cantos PC Tuner' -RestorePointType 'MODIFY_SETTINGS' -ErrorAction Stop -WarningVariable wv -WarningAction SilentlyContinue";
            return "$k = '" + key.Replace("'", "''") + "'; $n = 'SystemRestorePointCreationFrequency'; $wv = $null; " +
                   "$old = (Get-ItemProperty -Path $k -Name $n -ErrorAction SilentlyContinue).$n; " +
                   "try { if (-not (Test-Path $k)) { New-Item -Path $k -Force | Out-Null }; New-ItemProperty -Path $k -Name $n -Value 0 -PropertyType DWord -Force -ErrorAction Stop | Out-Null } catch { } " +
                   "try { " + make + "; if ($wv) { 'Note: Windows did not make a new restore point: ' + ($wv -join ' ') } else { 'Restore point created.' } } " +
                   "catch { 'Could not create a restore point: ' + $_.Exception.Message; 'If System Restore is off, use \"Turn on System Restore\" on the Repair page first.' } " +
                   "finally { if ($null -eq $old) { Remove-ItemProperty -Path $k -Name $n -ErrorAction SilentlyContinue } else { New-ItemProperty -Path $k -Name $n -Value $old -PropertyType DWord -Force | Out-Null } }";
        }
    }

    static class Scanner
    {
        public static List<ScanStep> Steps()
        {
            return new List<ScanStep>
            {
                new ScanStep("System health", s => Health.Checks()),
                new ScanStep("Junk files", Junk),
                new ScanStep("App updates", AppUpdates),
                new ScanStep("Windows Update", WindowsUpdate),
                new ScanStep("Drivers", DriverCheck),
                new ScanStep("Start-up apps", StartupCheck),
                new ScanStep("Missing components", Components),
                new ScanStep("Old driver packages", Packages),
                new ScanStep("Windows tidy-up", Tidy),
                new ScanStep("Windows changed it back", s => ChangedBack.Check()),
                new ScanStep("Battery", s => Battery.Check()),
                new ScanStep("Backup", s => Backups.Check()),
                new ScanStep("Security", SecurityCheck)
            };
        }

        // The Security page's check-up, minus antivirus (System health has it): only what needs a look,
        // Memory nearly full: Open shows Start-up apps → Running now with the program using the most selected.
        internal static Finding MemoryFinding(int used, string gb)
        {
            RunningApp top = null;
            try { top = new Running().Sample().Where(a => !a.Windows && !a.Self).OrderByDescending(a => a.Memory).FirstOrDefault(); } catch { }
            string most = top == null ? "" : " " + L.F("{0} uses the most ({1}).", top.Name, Util.Size(top.Memory));
            return new Finding(Sev.Warn, "System", L.F("Memory is {0}% used", used), L.F("Close apps you aren't using, and trim start-up apps. Total memory: {0}.", gb) + most, "startup:4").About(top == null ? null : top.Name);
        }

        // or one line saying all is well.
        static List<Finding> SecurityCheck(ScanState s)
        {
            var all = Security.Checks(s.Programs, false);
            s.Security = all;
            // Open: an old program is selected on Programs; anything else, its own line in the Security check-up.
            var f = all.Where(x => x.Sev != Sev.Good).Select(x => new Finding(x.Sev, "Security", x.Title, x.Detail, x.Page ?? "security") { Fix = x.Fix, FixText = x.FixText, AlwaysAlert = x.AlwaysAlert, Item = x.Item ?? (x.Page == null ? x.Title : null) }).ToList();
            if (f.Count == 0) f.Add(new Finding(Sev.Good, "Security", L.F("Security check-up: all {0} passed", Util.Plural(all.Count, "check", "checks")), "", "security"));
            return f;
        }

        static List<Finding> Junk(ScanState s)
        {
            var targets = Cleaner.Build();
            foreach (var t in targets) Cleaner.Analyze(t, CancellationToken.None);
            s.Targets = targets;
            // What "Clean now" cleans: the Cleaner's ticks (remembered) or the recommended items.
            var auto = new HashSet<CleanTarget>(Fixes.AutoTargets(targets));
            long main = auto.Where(t => t.Bytes > 0).Sum(t => t.Bytes);
            long extra = targets.Where(t => t.Special != "recycle" && !t.DefaultOn && !auto.Contains(t) && !t.Blocked && t.Bytes > 0).Sum(t => t.Bytes);
            var top = auto.Where(t => t.Bytes > 50L * 1024 * 1024).OrderByDescending(t => t.Bytes).Take(4).Select(t => L.T(t.Name) + " " + Util.Size(t.Bytes));
            var f = new List<Finding>();
            f.Add(new Finding(main > 1024L * 1024 * 1024 ? Sev.Warn : main > 100L * 1024 * 1024 ? Sev.Info : Sev.Good, "Cleaner",
                L.F("{0} of junk can be cleaned", Util.Size(main)), (top.Any() ? L.F("Biggest: {0}.", string.Join(", ", top)) + " " : "") + L.T("Open Cleaner to review and clean."), "cleaner").WithFix(main > 100L * 1024 * 1024 ? "clean" : null, "Clean now"));
            if (extra > 500L * 1024 * 1024)
                f.Add(new Finding(Sev.Info, "Cleaner", L.F("{0} more in optional caches", Util.Size(extra)), "Shader and developer caches. Not ticked by default because they get rebuilt or downloaded again.", "cleaner"));
            return f;
        }

        static List<Finding> AppUpdates(ScanState s)
        {
            if (!Net.Online())
                return new List<Finding> { new Finding(Sev.Info, "Apps", "App updates not checked (no internet)", "Everything else works offline. Connect to the internet and press Scan again to check for updates.", null) };
            if (!OfflineKit.HasWinget)
                return new List<Finding> { new Finding(Sev.Info, "Apps", "App updates not checked (winget isn't on this PC)", "Install \"App Installer\" from the Microsoft Store to get app updates.", null) };
            var u = Winget.ListUpdates();
            s.Updates = u;
            string left = Winget.LastSkipped.Count == 0 ? "" : " " + L.F("{0} left out: they update themselves or are already up to date.", Util.Plural(Winget.LastSkipped.Count, "app", "apps"));
            if (u.Count == 0) return new List<Finding> { new Finding(Sev.Good, "Apps", "All apps are up to date", L.T("Checked with winget.") + left, "programs") };
            return new List<Finding> { new Finding(Sev.Warn, "Apps", Util.Plural(u.Count, "app has an update", "apps have updates"),
                string.Join(", ", u.Take(6).Select(x => x.Name)) + (u.Count > 6 ? " " + L.T("and more") : "") + ". " + L.T("Update them in Programs → App updates."), "programs:1").WithFix(OfflineKit.HasWinget ? "update-apps" : null, "Update all") };
        }

        // Sleep itself doesn't use the hibernation file, but hybrid sleep (on most desktops) and Fast Startup do.
        // Only suggest turning it off when nothing uses it, or when the drive is short on space (and then say what's lost).
        public static Finding Hibernation(long size, DriveInfo d)
        {
            bool hybrid = false, fast = false;
            try { hybrid = Tweaks.HybridSleep(); } catch { }
            try { fast = Tweaks.FastStartup(); } catch { }
            bool tight = d.IsReady && (d.AvailableFreeSpace < 30L * 1024 * 1024 * 1024 || d.AvailableFreeSpace < d.TotalSize / 10);
            string title = L.F("Hibernation file uses {0}", Util.Size(size));
            string admin = Util.IsAdmin ? "" : " " + L.T("Needs administrator.");
            if (hybrid && !tight)
                return new Finding(Sev.Good, "Storage", title, L.T("Keep it: your PC uses hybrid sleep, which saves your open work to this file so a power cut while the PC sleeps loses nothing."), "tidy").About(L.T("Turn off hibernation"));
            if (hybrid)
                return new Finding(Sev.Info, "Storage", title, L.T("The drive is short on space. Turning hibernation off frees it, but hybrid sleep stops too: a power cut while the PC sleeps would lose unsaved work. Sleep itself keeps working.") + admin, "tidy").WithFix(Util.IsAdmin ? "tweak:hibernate" : null, Util.IsAdmin ? "Turn off" : null).About(L.T("Turn off hibernation"));
            return new Finding(Sev.Info, "Storage", title, L.T("Sleep doesn't use it. If you never hibernate, turning hibernation off frees it.") + (fast ? " " + L.T("It also turns off Fast Startup.") : "") + admin, "tidy").WithFix(Util.IsAdmin ? "tweak:hibernate" : null, Util.IsAdmin ? "Turn off" : null).About(L.T("Turn off hibernation"));
        }

        static List<Finding> WindowsUpdate(ScanState s)
        {
            var f = new List<Finding>();
            DateTime? paused = null;
            try { paused = WinUpdate.PausedUntil(); } catch { }
            if (paused.HasValue)
                f.Add(new Finding(paused.Value > DateTime.Now.AddDays(21) ? Sev.Warn : Sev.Info, "Windows", L.F("Windows updates are paused until {0}", Security.Date(paused.Value)),
                    L.T("Security fixes wait too. Resume them once the problem update is fixed or removed."), "drivers:3"));
            if (!Net.Online())
            {
                f.Add(new Finding(Sev.Info, "Windows", "Windows Update not checked (no internet)", "Drivers already on this PC are still checked. To add drivers without internet, use Drivers → Install drivers from a folder.", null));
                return f;
            }
            var w = Drivers.WindowsUpdates();
            s.Wu = w;
            var sw = w.Where(x => !x.IsDriver).ToList();
            var dr = w.Where(x => x.IsDriver).ToList();
            f.Add(sw.Count == 0 ? new Finding(Sev.Good, "Windows", "Windows is up to date", "", null)
                : new Finding(Sev.Warn, "Windows", Util.Plural(sw.Count, "Windows update is waiting", "Windows updates are waiting"), string.Join("; ", sw.Take(3).Select(x => x.Title)), "drivers:2"));
            if (dr.Count > 0)
                f.Add(new Finding(Sev.Warn, "Drivers", L.F("{0} from Windows Update", Util.Plural(dr.Count, "driver update", "driver updates")), string.Join("; ", dr.Take(3).Select(x => x.Title)), "drivers:2"));
            return f;
        }

        static List<Finding> DriverCheck(ScanState s)
        {
            var f = new List<Finding>();
            var dev = Drivers.ProblemDevices();
            var drv = Drivers.InstalledDrivers();
            if (drv.Count == 0 && Util.NoWmi) return f;   // no answer isn't "all fine": the tile shows a dash
            s.Devices = dev; s.Drivers = drv;
            s.Keys = Drivers.KeyComponents(drv);
            foreach (var d in dev)
                f.Add(new Finding(d.Sev, "Drivers", L.F(d.Missing ? "Missing driver: {0}" : "Device problem: {0}", d.Name), L.F("{0}. Hardware ID: {1}", L.T(d.Problem), d.HardwareId), "drivers").About(d.Name));
            if (!dev.Any(d => d.Sev == Sev.Bad)) f.Add(new Finding(Sev.Good, "Drivers", "No missing or broken drivers", "Every device has a working driver.", "drivers"));
            foreach (var k in s.Keys.Where(k => k.Sev != Sev.Good))
                f.Add(new Finding(k.Sev, "Drivers", L.T(k.Kind) + ": " + k.Name, L.T(k.Advice) + (k.Version != null ? " (" + L.F("now: {0}", k.Version + (k.Date.HasValue ? ", " + k.Date.Value.ToString("yyyy-MM-dd") : "")) + ")" : ""), "drivers").About(k.Name));
            var gpu = s.Keys.FirstOrDefault(k => k.Kind == "Graphics card" && k.Sev == Sev.Good);
            if (gpu != null) f.Add(new Finding(Sev.Good, "Drivers", "Graphics driver is recent", gpu.Name + " — " + gpu.Version, "drivers"));
            int old = drv.Count(d => d.Note.StartsWith("Over 3 years"));
            if (old > 0) f.Add(new Finding(Sev.Info, "Drivers", L.F("{0} over 3 years old", Util.Plural(old, "driver is", "drivers are")), "Often fine (mice, keyboards, monitors rarely get updates). See Drivers → All drivers.", "drivers:1"));
            return f;
        }

        static List<Finding> StartupCheck(ScanState s)
        {
            var items = StartupMgr.List();
            s.Startup = items;
            var on = items.Where(i => i.Enabled).ToList();
            string why;
            s.Impacts = StartupImpact.Read(out why);
            Sev sev = on.Count > 12 ? Sev.Warn : on.Count > 7 ? Sev.Info : Sev.Good;
            var f = new List<Finding> { new Finding(sev, "Start-up", L.F("{0} with Windows", Util.Plural(on.Count, "app starts", "apps start")),
                string.Join(", ", on.Take(8).Select(i => i.Name)) + (on.Count > 8 ? "…" : "") + (sev == Sev.Good ? "" : ". " + L.T("Turning off the ones you don't need at sign-in makes Windows start faster.")), "startup") };
            var high = on.Where(i => { var m = StartupImpact.For(s.Impacts, i); return m != null && m.Level == "High"; }).ToList();
            if (high.Count > 0)
                f.Add(new Finding(high.Count >= 3 ? Sev.Warn : Sev.Info, "Start-up", L.F("{0} with a high start-up impact", Util.Plural(high.Count, "app", "apps")),
                    L.F("{0}. They use the most CPU and disk while you sign in (the same measure as Task Manager). Turn off the ones you don't need straight away.", string.Join(", ", high.Take(6).Select(i => i.Name))), "startup").About(high[0].Name));
            return f;
        }

        static List<Finding> Components(ScanState s)
        {
            var progs = Programs.List();
            s.Programs = progs;
            var rts = Drivers.Runtimes(progs);
            s.Runtimes = rts;
            var f = new List<Finding>();
            foreach (var r in rts.Where(r => r.Important && !r.Installed))
                f.Add(new Finding(Sev.Warn, "Components", L.F("Missing: {0}", r.Name), L.F("{0}. Install it from Drivers → Missing components.", r.Why), "drivers:5").About(r.Name));
            var opt = rts.Where(r => !r.Important && !r.Installed).ToList();
            if (opt.Count > 0)
                f.Add(new Finding(Sev.Info, "Components", Util.Plural(opt.Count, "optional runtime isn't installed", "optional runtimes aren't installed"),
                    string.Join(", ", opt.Select(r => r.Name)) + ". " + L.T("Only needed if an app or older game asks for them."), "drivers:5"));
            else f.Add(new Finding(Sev.Good, "Components", "All common runtimes are installed", "", "drivers:5"));
            return f;
        }

static List<Finding> Tidy(ScanState s)
        {
            var off = Tweaks.All.Where(t => t.Recommended && !t.Hidden && !t.Gaming).Where(t => { try { return t.IsOn() == false; } catch { return false; } }).ToList();
            if (off.Count == 0) return new List<Finding> { new Finding(Sev.Good, "Windows", "Ads, tips and background extras are tidied up", "", "tidy") };
            var can = off.Where(t => !t.Admin || Util.IsAdmin).ToList();
            return new List<Finding> { new Finding(off.Count >= 4 ? Sev.Warn : Sev.Info, "Windows", L.F("{0} off", Util.Plural(off.Count, "recommended tidy-up is", "recommended tidy-ups are")),
                string.Join(", ", off.Take(4).Select(t => L.T(t.Name))) + (off.Count > 4 ? "…" : "") + ". " + L.T("Each one can be undone in History."), "tidy").WithFix(can.Count > 0 ? "tidy" : null, L.F("Apply {0}", can.Count)).About(L.T(off[0].Name)) };
        }

        static List<Finding> Packages(ScanState s)
        {
            var drv = s.Drivers ?? Drivers.InstalledDrivers();
            var p = Drivers.DriverStore(drv, CancellationToken.None);
            s.Packages = p;
            var old = p.Where(x => x.Old).ToList();
            if (old.Count == 0) return new List<Finding> { new Finding(Sev.Good, "Drivers", "No old driver versions stored", "", null) };
            long bytes = old.Where(x => x.Bytes > 0).Sum(x => x.Bytes);
            return new List<Finding> { new Finding(bytes > 1024L * 1024 * 1024 ? Sev.Warn : Sev.Info, "Drivers",
                L.F("{0} stored ({1})", Util.Plural(old.Count, "old driver version is", "old driver versions are"), Util.Size(bytes)),
                L.T("Windows keeps old copies after driver updates. Windows won't remove a driver that's in use.") + (Util.IsAdmin ? "" : " " + L.T("Removing them needs administrator.")), "drivers:4").WithFix(Util.IsAdmin ? "old-packages" : null, "Remove") };
        }
    }

    static class Report
    {
        // The whole scan without a window (the report and the weekly health check). Steps run side by side.
        public static List<Finding> ScanAll(ScanState st, Dictionary<string, TimeSpan> times = null)
        {
            var all = new List<Finding>();
            var tasks = Scanner.Steps().Select(step => Task.Run(() =>
            {
                var sw = Stopwatch.StartNew();
                List<Finding> r;
                try { r = step.Run(st); }
                catch (Exception ex) { r = new List<Finding> { new Finding(Sev.Info, step.Name, "CHECK FAILED", ex.ToString(), null) }; }
                lock (all) { all.AddRange(r); if (times != null) times[step.Name] = sw.Elapsed; }
            })).ToArray();
            Task.WaitAll(tasks);
            return all;
        }

        public static int Write(string path)
        {
            var st = new ScanState();
            var times = new Dictionary<string, TimeSpan>();
            var all = ScanAll(st, times);

            var sb = new StringBuilder();
            sb.AppendLine("Cantos PC Tuner report " + DateTime.Now + (Util.IsAdmin ? " (administrator)" : " (NOT administrator)"));
            foreach (var t in times) sb.AppendLine("  step " + t.Key + ": " + t.Value.TotalSeconds.ToString("0.0") + " s");
            sb.AppendLine();
            sb.AppendLine("== Findings ==");
            foreach (var f in all.OrderByDescending(f => (int)f.Sev))
                sb.AppendLine("[" + f.Sev + "] " + f.Area + " | " + f.Title + " | " + f.Detail + (f.Page != null ? "  -> " + f.Page : ""));
            sb.AppendLine();
            sb.AppendLine("== Security check-up ==");
            if (st.Security != null) foreach (var f in st.Security) sb.AppendLine("[" + f.Sev + "] " + f.Area + " | " + f.Title + (f.Fix != null ? "  (" + f.Fix + ")" : ""));
            sb.AppendLine();
            sb.AppendLine("== Browser extensions ==");
            try { foreach (var x in Extensions.List()) sb.AppendLine("[" + x.Sev + "] " + x.Browser + " (" + x.Profile + ") | " + x.Name + " " + x.Version + " | " + x.From + " | " + x.Reach + (x.Enabled ? "" : " | off")); }
            catch (Exception ex) { sb.AppendLine("failed: " + ex.Message); }
            sb.AppendLine();
            sb.AppendLine("== Drives ==");
            try { foreach (var d in DiskHealth.Read()) sb.AppendLine(d.Name + " | " + d.Media + " " + d.Bus + " | " + Util.Size(d.Size) + " | " + d.Health + " | wear " + d.Wear + " temp " + d.Temp + " hours " + d.Hours + " uncorrected " + d.Uncorrected); }
            catch (Exception ex) { sb.AppendLine("failed: " + ex.Message); }
            sb.AppendLine();
            sb.AppendLine("== Background services (other companies) ==");
            try { foreach (var x in Background.Services()) sb.AppendLine(x.Mode + (x.Delayed ? " (delayed)" : "") + " | " + x.State + " | " + x.Display + " | " + x.Company + " | " + x.Kind); }
            catch (Exception ex) { sb.AppendLine("failed: " + ex.Message); }
            sb.AppendLine();
            sb.AppendLine("== Scheduled tasks (other programs) ==");
            try { foreach (var x in Background.Tasks()) sb.AppendLine(x.State + " | " + x.Path + " | " + x.When + " | " + x.Company + " | " + x.Kind); }
            catch (Exception ex) { sb.AppendLine("failed: " + ex.Message); }
            sb.AppendLine();
            sb.AppendLine("== Right-click menu (other programs) ==");
            try { foreach (var x in Background.ContextMenu(Background.Roots())) sb.AppendLine((x.Missing ? "LEFT BEHIND" : x.Enabled ? "on" : "off") + " | " + x.Kind + " | " + x.Name + " | " + x.Where + " | " + x.Company + " | " + x.File); }
            catch (Exception ex) { sb.AppendLine("failed: " + ex.Message); }
            sb.AppendLine();
            sb.AppendLine("== Cleaner ==");
            if (st.Targets != null)
                foreach (var t in st.Targets)
                    sb.AppendLine((t.DefaultOn ? "[x] " : "[ ] ") + t.Group + " / " + t.Name + ": " + Util.Size(t.Bytes) + ", " + t.Count + " files" + (t.Blocked ? " (needs admin)" : "") + "  dirs=" + t.Dirs.Count);
            sb.AppendLine();
            sb.AppendLine("== App updates ==");
            if (st.Updates != null) foreach (var u in st.Updates) sb.AppendLine(u.Name + " | " + u.Id + " | " + u.Version + " -> " + u.Available);
            sb.AppendLine();
            sb.AppendLine("== Windows Update ==");
            if (st.Wu != null) foreach (var w in st.Wu) sb.AppendLine((w.IsDriver ? "[driver] " : "") + w.Title + " | " + w.Detail);
            sb.AppendLine();
            sb.AppendLine("== Key components ==");
            if (st.Keys != null) foreach (var k in st.Keys) sb.AppendLine("[" + k.Sev + "] " + k.Kind + " | " + k.Name + " | " + k.Version + " | " + (k.Date.HasValue ? k.Date.Value.ToString("yyyy-MM-dd") : "") + " | " + k.Advice + " | " + k.Link);
            sb.AppendLine();
            sb.AppendLine("== Problem devices ==");
            if (st.Devices != null) foreach (var d in st.Devices) sb.AppendLine(d.Name + " | " + d.Class + " | code " + d.Code + " | " + d.Problem + " | " + d.HardwareId);
            sb.AppendLine();
            sb.AppendLine("== Start-up ==");
            if (st.Startup != null) foreach (var i in st.Startup) sb.AppendLine((i.Enabled ? "[on]  " : "[off] ") + i.Name + " | " + i.Publisher + " | " + i.Where + " | " + i.Command);
            sb.AppendLine();
            sb.AppendLine("== Runtimes ==");
            if (st.Runtimes != null) foreach (var r in st.Runtimes) sb.AppendLine((r.Installed ? "[ok] " : "[--] ") + r.Name + " | " + r.Detail);
            sb.AppendLine();
            sb.AppendLine("== Driver packages (old) ==");
            if (st.Packages != null) foreach (var p in st.Packages.Where(x => x.Old)) sb.AppendLine(p.Published + " | " + p.Original + " | " + p.Provider + " | " + p.Version + " | " + Util.Size(p.Bytes) + " | " + p.Folder);
            sb.AppendLine("total packages: " + (st.Packages == null ? 0 : st.Packages.Count));
            sb.AppendLine();
            sb.AppendLine("== Programs: " + (st.Programs == null ? 0 : st.Programs.Count) + " ==");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
            return 0;
        }

        // Dry run: lists what Force remove would offer for programs whose name contains `filter`. Deletes nothing.
        // Programs → Leftover folders as a text file: what it would list (and what can't be ticked), then each folder left
        // out because something still points into it. --root adds a folder to scan, --startup one to read like a Startup folder.
        public static int LeftoverFolders(string path, string extraRoot, string extraStartup)
        {
            var scan = new OrphanScan { Kept = new List<string>() };
            if (!string.IsNullOrEmpty(extraRoot)) scan.ExtraRoots.Add(new[] { Path.GetFullPath(extraRoot), "Test folder" });
            if (!string.IsNullOrEmpty(extraStartup)) scan.ExtraStartup.Add(Path.GetFullPath(extraStartup));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var found = Orphans.Find(Programs.List(), CancellationToken.None, scan);
            var sb = new StringBuilder();
            sb.AppendLine("Leftover folders: " + found.Count(f => f.Caution == null) + " offered, " + found.Count(f => f.Caution != null) + " listed but can't be ticked, "
                          + scan.Kept.Count + " left out because something points into them (" + sw.Elapsed.TotalSeconds.ToString("0.0") + " s)");
            foreach (var f in found)
                sb.AppendLine((f.Caution == null ? "[ ] " : "[-] ") + f.Path + " | " + f.Where + " | " + (f.Caution ?? f.Why) + " | " + Util.Size(f.Bytes) + " | " + f.Changed.ToString("yyyy-MM-dd"));
            sb.AppendLine();
            sb.AppendLine("Left out, still in use:");
            foreach (var k in scan.Kept) sb.AppendLine("    " + k);
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
            return 0;
        }

        public static int Leftovers(string path, string filter)
        {
            var progs = Programs.List();
            var sb = new StringBuilder();
            foreach (var p in progs.Where(p => p.Name.IndexOf(filter ?? "", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                sb.AppendLine("### " + p.Name + " | " + p.Publisher + " | loc=" + p.InstallLocation + " | " + p.RegPath);
                foreach (var l in Programs.FindLeftovers(p, true, progs, CancellationToken.None))
                    sb.AppendLine("   " + (l.Checked ? "[x] " : "[ ] ") + l.Kind + " | " + l.Path + " | " + l.Why + " | " + Util.Size(l.Bytes));
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
            return 0;
        }
    }
}
