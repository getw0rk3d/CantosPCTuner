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
        public List<InstalledProgram> Programs;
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
        public static List<Finding> Checks()
        {
            var f = new List<Finding>();
            const string A = "System";

            var os = Util.Wmi("SELECT LastBootUpTime, TotalVisibleMemorySize, FreePhysicalMemory FROM Win32_OperatingSystem").FirstOrDefault();
            if (os != null)
            {
                var boot = Util.CimDate(Util.Prop(os, "LastBootUpTime"));
                if (boot.HasValue)
                {
                    var up = DateTime.Now - boot.Value;
                    f.Add(up.TotalDays > 7
                        ? new Finding(Sev.Warn, A, "Not restarted in " + (int)up.TotalDays + " days", "Restart to clear memory and finish updates. \"Shut down\" with Fast Startup doesn't reset Windows; use Restart.", null).WithFix("restart", "Restart…")
                        : new Finding(Sev.Good, A, "Restarted recently", "Running for " + Util.Span(up) + ".", null));
                }
                double total = Convert.ToDouble(os["TotalVisibleMemorySize"] ?? 0), free = Convert.ToDouble(os["FreePhysicalMemory"] ?? 0);
                if (total > 0)
                {
                    int used = (int)Math.Round(100 - free / total * 100);
                    string gb = (total / 1048576).ToString("0") + " GB";
                    f.Add(used >= 85
                        ? new Finding(Sev.Warn, A, "Memory is " + used + "% used", "Close apps you aren't using, and trim start-up apps. Total memory: " + gb + ".", "startup")
                        : new Finding(Sev.Good, A, "Memory " + used + "% used", "Total memory: " + gb + ".", null));
                }
            }

            var lb = LastBoot();
            if (lb != null)
            {
                int total = lb.Item1 / 1000, desk = lb.Item2 / 1000;
                Sev bs = total > 120 ? Sev.Warn : total > 70 ? Sev.Info : Sev.Good;
                f.Add(new Finding(bs, "Start-up", "Windows took " + total + " s to start" + (bs == Sev.Good ? "" : (bs == Sev.Warn ? " (slow)" : "")),
                    "Desktop ready after " + desk + " s, everything settled after " + total + " s (" + lb.Item3.ToString("g") + ")." + (bs == Sev.Good ? "" : " Fewer start-up apps make it faster."), bs == Sev.Good ? null : "startup"));
            }

            bool pending = Util.KeyExists(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending")
                        || Util.KeyExists(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
            if (pending) f.Add(new Finding(Sev.Warn, A, "A restart is waiting", "Windows has updates or changes that finish after a restart.", null).WithFix("restart", "Restart…"));

            foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
            {
                double pct = d.TotalSize > 0 ? (double)d.TotalFreeSpace / d.TotalSize : 1;
                string txt = Util.Size(d.TotalFreeSpace) + " free of " + Util.Size(d.TotalSize) + " (" + (int)(pct * 100) + "%)";
                Sev s = pct < 0.10 ? Sev.Bad : pct < 0.20 ? Sev.Warn : Sev.Good;
                f.Add(new Finding(s, "Storage", "Drive " + d.Name.TrimEnd('\\') + (s == Sev.Good ? " has room" : " is getting full"),
                    txt + (s == Sev.Good ? "." : ". Windows slows down when a drive is nearly full: clean junk, then look at Disk space."), s == Sev.Good ? null : "disk"));
            }

            foreach (var o in Util.Wmi("SELECT FriendlyName, HealthStatus, MediaType FROM MSFT_PhysicalDisk", @"root\Microsoft\Windows\Storage"))
            {
                int hs = Convert.ToInt32(o["HealthStatus"] ?? 5);
                int mt = Convert.ToInt32(o["MediaType"] ?? 0);
                string name = Util.Prop(o, "FriendlyName") + (mt == 4 ? " (SSD)" : mt == 3 ? " (hard drive)" : "");
                f.Add(hs == 0 ? new Finding(Sev.Good, "Storage", "Disk healthy: " + name, "Windows reports no problems with this disk.", null)
                    : hs == 1 ? new Finding(Sev.Warn, "Storage", "Disk warning: " + name, "Windows reports this disk may be failing. Back up your files now.", null)
                    : hs == 2 ? new Finding(Sev.Bad, "Storage", "Disk unhealthy: " + name, "Windows reports this disk is failing. Back up your files now and plan to replace it.", null)
                    : new Finding(Sev.Info, "Storage", "Disk health unknown: " + name, "", null));
            }
            if (Util.IsAdmin)
            {
                var rel = Util.PS("Get-PhysicalDisk | ForEach-Object { $c = $_ | Get-StorageReliabilityCounter -ErrorAction SilentlyContinue; \"{0}`t{1}`t{2}\" -f $_.FriendlyName, $c.Wear, $c.Temperature }", 60000);
                foreach (var line in rel.Out.Split('\n'))
                {
                    var p = line.TrimEnd('\r').Split('\t');
                    if (p.Length < 3) continue;
                    int wear, temp;
                    if (int.TryParse(p[1], out wear) && wear >= 70)
                        f.Add(new Finding(wear >= 90 ? Sev.Bad : Sev.Warn, "Storage", p[0] + " is " + wear + "% worn", "SSDs wear out with writes. Keep a backup and plan a replacement.", null));
                    if (int.TryParse(p[2], out temp) && temp >= 65)
                        f.Add(new Finding(Sev.Warn, "Storage", p[0] + " is running hot (" + temp + " °C)", "Check airflow or the drive's heatsink.", null));
                }
            }

            var trim = Util.Run(Util.Sys("fsutil.exe"), "behavior query DisableDeleteNotify", 15000);
            if (Regex.IsMatch(trim.Out, @"NTFS DisableDeleteNotify\s*=\s*1"))
                f.Add(new Finding(Sev.Warn, "Storage", "TRIM is turned off", "SSDs slow down without TRIM, which keeps them fast." + (Util.IsAdmin ? "" : " Turning it on needs administrator."), null).WithFix(Util.IsAdmin ? "tweak:trim" : null, Util.IsAdmin ? "Turn on" : null));
            else if (Regex.IsMatch(trim.Out, @"NTFS DisableDeleteNotify\s*=\s*0"))
                f.Add(new Finding(Sev.Good, "Storage", "TRIM is on for SSDs", "", null));

            var pc = Util.Run(Util.Sys("powercfg.exe"), "/getactivescheme", 15000);
            var pm = Regex.Match(pc.Out, @"\(([^)]+)\)");
            if (pm.Success)
            {
                string plan = pm.Groups[1].Value;
                f.Add(plan.IndexOf("saver", StringComparison.OrdinalIgnoreCase) >= 0
                    ? new Finding(Sev.Warn, A, "Power plan: " + plan, "Power saver slows the PC down. Balanced is Windows' normal plan.", null).WithFix("power-balanced", "Use Balanced")
                    : new Finding(Sev.Good, A, "Power plan: " + plan, "", null));
            }

            var avs = Util.Wmi("SELECT displayName, productState FROM AntiVirusProduct", @"root\SecurityCenter2");
            bool anyOn = false;
            foreach (var o in avs)
            {
                int st = Convert.ToInt32(o["productState"] ?? 0);
                bool on = ((st >> 12) & 0xF) == 1, fresh = ((st >> 4) & 0xF) == 0;
                string n = Util.Prop(o, "displayName");
                if (on) anyOn = true;
                if (on && !fresh) f.Add(new Finding(Sev.Warn, "Security", n + " is out of date", "Open it and update its virus definitions.", null).WithFix("url:windowsdefender:", "Open"));
                else if (on) f.Add(new Finding(Sev.Good, "Security", n + " is on and up to date", "", null));
            }
            if (avs.Count > 0 && !anyOn) f.Add(new Finding(Sev.Bad, "Security", "No antivirus is switched on", "Open Windows Security and turn on real-time protection.", null).WithFix("url:windowsdefender:", "Open"));

            if (Util.IsAdmin)
            {
                var rps = Util.Wmi("SELECT CreationTime, Description FROM SystemRestore", @"root\default");
                var last = rps.Select(o => Util.CimDate(Util.Prop(o, "CreationTime"))).Where(d => d.HasValue).Select(d => d.Value).DefaultIfEmpty(DateTime.MinValue).Max();
                f.Add(last == DateTime.MinValue
                    ? new Finding(Sev.Warn, "Safety", "No restore point", "Create one before big changes so you can undo them.", "repair").WithFix("restore-point", "Create one")
                    : new Finding(Sev.Good, "Safety", "Last restore point: " + last.ToString("d"), "", null));
            }

            object hags = Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode");
            if (hags is int)
                f.Add((int)hags == 2
                    ? new Finding(Sev.Good, "Gaming", "Hardware-accelerated GPU scheduling is on", "", null)
                    : new Finding(Sev.Info, "Gaming", "Hardware-accelerated GPU scheduling is off", "On modern graphics cards it can lower input lag. Needs a restart." + (Util.IsAdmin ? "" : " Turning it on needs administrator."), "tidy").WithFix(Util.IsAdmin ? "tweak:hags" : null, Util.IsAdmin ? "Turn on" : null));
            object gm = Util.RegVal(RegistryHive.CurrentUser, RegistryView.Registry64, @"Software\Microsoft\GameBar", "AutoGameModeEnabled");
            if (gm is int && (int)gm == 0)
                f.Add(new Finding(Sev.Info, "Gaming", "Game Mode is off", "With Game Mode on, games get priority and Windows holds back background work while you play.", "tidy").WithFix("tweak:gamemode", "Turn on"));

            string hib = Path.Combine(Path.GetPathRoot(Util.W), "hiberfil.sys");
            try
            {
                var hf = new FileInfo(hib);
                if (hf.Exists && hf.Length > 8L * 1024 * 1024 * 1024)
                    f.Add(new Finding(Sev.Info, "Storage", "Hibernation file uses " + Util.Size(hf.Length), "If you never hibernate, turning hibernation off frees it (it also turns off Fast Startup)." + (Util.IsAdmin ? "" : " Needs administrator."), "tidy").WithFix(Util.IsAdmin ? "tweak:hibernate" : null, Util.IsAdmin ? "Turn off" : null));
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

        public static string RestorePointScript()
        {
            return "try { Checkpoint-Computer -Description 'Cantos PC Tuner' -RestorePointType 'MODIFY_SETTINGS' -ErrorAction Stop -WarningVariable wv -WarningAction SilentlyContinue; " +
                   "if ($wv) { 'Note: ' + ($wv -join ' ') } else { 'Restore point created.' } } " +
                   "catch { 'Could not create a restore point: ' + $_.Exception.Message; 'If System Restore is off, use \"Turn on System Restore\" first.' }";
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
                new ScanStep("Windows tidy-up", Tidy)
            };
        }

        static List<Finding> Junk(ScanState s)
        {
            var targets = Cleaner.Build();
            foreach (var t in targets) Cleaner.Analyze(t, CancellationToken.None);
            s.Targets = targets;
            long main = targets.Where(t => t.DefaultOn && !t.Blocked && t.Bytes > 0).Sum(t => t.Bytes);
            long extra = targets.Where(t => !t.DefaultOn && !t.Blocked && t.Bytes > 0).Sum(t => t.Bytes);
            var top = targets.Where(t => t.DefaultOn && !t.Blocked && t.Bytes > 50L * 1024 * 1024).OrderByDescending(t => t.Bytes).Take(4).Select(t => t.Name + " " + Util.Size(t.Bytes));
            var f = new List<Finding>();
            f.Add(new Finding(main > 1024L * 1024 * 1024 ? Sev.Warn : main > 100L * 1024 * 1024 ? Sev.Info : Sev.Good, "Cleaner",
                Util.Size(main) + " of junk can be cleaned", (top.Any() ? "Biggest: " + string.Join(", ", top) + ". " : "") + "Open Cleaner to review and clean.", "cleaner").WithFix(main > 100L * 1024 * 1024 ? "clean" : null, "Clean now"));
            if (extra > 500L * 1024 * 1024)
                f.Add(new Finding(Sev.Info, "Cleaner", Util.Size(extra) + " more in optional caches", "Shader and developer caches. Not ticked by default because they get rebuilt or downloaded again.", "cleaner"));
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
            if (u.Count == 0) return new List<Finding> { new Finding(Sev.Good, "Apps", "All apps are up to date", "Checked with winget.", "programs") };
            return new List<Finding> { new Finding(Sev.Warn, "Apps", Util.Plural(u.Count, "app has an update", "apps have updates"),
                string.Join(", ", u.Take(6).Select(x => x.Name)) + (u.Count > 6 ? " and more" : "") + ". Update them in Programs → App updates.", "programs:1").WithFix(OfflineKit.HasWinget ? "update-apps" : null, "Update all") };
        }

        static List<Finding> WindowsUpdate(ScanState s)
        {
            if (!Net.Online())
                return new List<Finding> { new Finding(Sev.Info, "Windows", "Windows Update not checked (no internet)", "Drivers already on this PC are still checked. To add drivers without internet, use Drivers → Install drivers from a folder.", null) };
            var w = Drivers.WindowsUpdates();
            s.Wu = w;
            var f = new List<Finding>();
            var sw = w.Where(x => !x.IsDriver).ToList();
            var dr = w.Where(x => x.IsDriver).ToList();
            f.Add(sw.Count == 0 ? new Finding(Sev.Good, "Windows", "Windows is up to date", "", null)
                : new Finding(Sev.Warn, "Windows", Util.Plural(sw.Count, "Windows update is waiting", "Windows updates are waiting"), string.Join("; ", sw.Take(3).Select(x => x.Title)), "drivers:2"));
            if (dr.Count > 0)
                f.Add(new Finding(Sev.Warn, "Drivers", Util.Plural(dr.Count, "driver update", "driver updates") + " from Windows Update", string.Join("; ", dr.Take(3).Select(x => x.Title)), "drivers:2"));
            return f;
        }

        static List<Finding> DriverCheck(ScanState s)
        {
            var f = new List<Finding>();
            var dev = Drivers.ProblemDevices();
            var drv = Drivers.InstalledDrivers();
            s.Devices = dev; s.Drivers = drv;
            s.Keys = Drivers.KeyComponents(drv);
            foreach (var d in dev)
                f.Add(new Finding(d.Sev, "Drivers", (d.Missing ? "Missing driver: " : "Device problem: ") + d.Name, d.Problem + ". Hardware ID: " + d.HardwareId, "drivers"));
            if (!dev.Any(d => d.Sev == Sev.Bad)) f.Add(new Finding(Sev.Good, "Drivers", "No missing or broken drivers", "Every device has a working driver.", "drivers"));
            foreach (var k in s.Keys.Where(k => k.Sev != Sev.Good))
                f.Add(new Finding(k.Sev, "Drivers", k.Kind + ": " + k.Name, k.Advice + (k.Version != null ? " (now: " + k.Version + (k.Date.HasValue ? ", " + k.Date.Value.ToString("yyyy-MM-dd") : "") + ")" : ""), "drivers"));
            var gpu = s.Keys.FirstOrDefault(k => k.Kind == "Graphics card" && k.Sev == Sev.Good);
            if (gpu != null) f.Add(new Finding(Sev.Good, "Drivers", "Graphics driver is recent", gpu.Name + " — " + gpu.Version, "drivers"));
            int old = drv.Count(d => d.Note.StartsWith("Over 3 years"));
            if (old > 0) f.Add(new Finding(Sev.Info, "Drivers", Util.Plural(old, "driver is", "drivers are") + " over 3 years old", "Often fine (mice, keyboards, monitors rarely get updates). See Drivers → All drivers.", "drivers:1"));
            return f;
        }

        static List<Finding> StartupCheck(ScanState s)
        {
            var items = StartupMgr.List();
            s.Startup = items;
            var on = items.Where(i => i.Enabled).ToList();
            Sev sev = on.Count > 12 ? Sev.Warn : on.Count > 7 ? Sev.Info : Sev.Good;
            return new List<Finding> { new Finding(sev, "Start-up", Util.Plural(on.Count, "app starts", "apps start") + " with Windows",
                string.Join(", ", on.Take(8).Select(i => i.Name)) + (on.Count > 8 ? "…" : "") + (sev == Sev.Good ? "" : ". Turning off the ones you don't need at sign-in makes Windows start faster."), "startup") };
        }

        static List<Finding> Components(ScanState s)
        {
            var progs = Programs.List();
            s.Programs = progs;
            var rts = Drivers.Runtimes(progs);
            s.Runtimes = rts;
            var f = new List<Finding>();
            foreach (var r in rts.Where(r => r.Important && !r.Installed))
                f.Add(new Finding(Sev.Warn, "Components", "Missing: " + r.Name, r.Why + ". Install it from Drivers → Missing components.", "drivers:4"));
            var opt = rts.Where(r => !r.Important && !r.Installed).ToList();
            if (opt.Count > 0)
                f.Add(new Finding(Sev.Info, "Components", Util.Plural(opt.Count, "optional runtime isn't installed", "optional runtimes aren't installed"),
                    string.Join(", ", opt.Select(r => r.Name)) + ". Only needed if an app or older game asks for them.", "drivers:4"));
            else f.Add(new Finding(Sev.Good, "Components", "All common runtimes are installed", "", "drivers:4"));
            return f;
        }

static List<Finding> Tidy(ScanState s)
        {
            var off = Tweaks.All.Where(t => t.Recommended && !t.Hidden).Where(t => { try { return t.IsOn() == false; } catch { return false; } }).ToList();
            if (off.Count == 0) return new List<Finding> { new Finding(Sev.Good, "Windows", "Ads, tips and background extras are tidied up", "", "tidy") };
            var can = off.Where(t => !t.Admin || Util.IsAdmin).ToList();
            return new List<Finding> { new Finding(off.Count >= 4 ? Sev.Warn : Sev.Info, "Windows", Util.Plural(off.Count, "recommended tidy-up is", "recommended tidy-ups are") + " off",
                string.Join(", ", off.Take(4).Select(t => t.Name)) + (off.Count > 4 ? "…" : "") + ". Each one can be undone in History.", "tidy").WithFix(can.Count > 0 ? "tidy" : null, "Apply " + can.Count) };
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
                Util.Plural(old.Count, "old driver version is", "old driver versions are") + " stored (" + Util.Size(bytes) + ")",
                "Windows keeps old copies after driver updates. Windows won't remove a driver that's in use." + (Util.IsAdmin ? "" : " Removing them needs administrator."), "drivers:3").WithFix(Util.IsAdmin ? "old-packages" : null, "Remove") };
        }
    }

    static class Report
    {
        public static int Write(string path)
        {
            var st = new ScanState();
            var all = new List<Finding>();
            var times = new Dictionary<string, TimeSpan>();
            var tasks = Scanner.Steps().Select(step => Task.Run(() =>
            {
                var sw = Stopwatch.StartNew();
                List<Finding> r;
                try { r = step.Run(st); }
                catch (Exception ex) { r = new List<Finding> { new Finding(Sev.Info, step.Name, "CHECK FAILED", ex.ToString(), null) }; }
                lock (all) { all.AddRange(r); times[step.Name] = sw.Elapsed; }
            })).ToArray();
            Task.WaitAll(tasks);

            var sb = new StringBuilder();
            sb.AppendLine("Cantos PC Tuner report " + DateTime.Now + (Util.IsAdmin ? " (administrator)" : " (NOT administrator)"));
            foreach (var t in times) sb.AppendLine("  step " + t.Key + ": " + t.Value.TotalSeconds.ToString("0.0") + " s");
            sb.AppendLine();
            sb.AppendLine("== Findings ==");
            foreach (var f in all.OrderByDescending(f => (int)f.Sev))
                sb.AppendLine("[" + f.Sev + "] " + f.Area + " | " + f.Title + " | " + f.Detail + (f.Page != null ? "  -> " + f.Page : ""));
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
