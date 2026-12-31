using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PCTuner
{
    // One registry value a tweak sets. Off = null means "remove the value" (Windows' default).
    class RegSet
    {
        public RegistryHive Hive;
        public string Path, Name;
        public object On, Off;
        public RegSet(RegistryHive h, string path, string name, object on, object off) { Hive = h; Path = path; Name = name; On = on; Off = off; }
    }

    // A Windows setting that can be switched, and switched back exactly (see History).
    class Tweak
    {
        public string Id, Group, Name, Desc;
        public bool Recommended, Admin, Hidden, Gaming;   // Gaming: shown on the Gaming page instead of in the tidy-up list
        public string After = "";                      // "", "explorer", "signout", "restart"
        public List<RegSet> Regs = new List<RegSet>();
        public Func<bool?> ReadCustom;                 // for tweaks that aren't plain registry values
        public Func<bool, string> ApplyCustom;
        public Func<string> SnapshotCustom;

        public bool? IsOn()
        {
            if (ReadCustom != null) return ReadCustom();
            foreach (var r in Regs)
            {
                object v = Util.RegVal(r.Hive, RegistryView.Registry64, r.Path, r.Name);
                if (!Tweaks.Same(v, r.On)) return false;
            }
            return true;
        }

        public string AfterText
        {
            get
            {
                switch (After)
                {
                    case "explorer": return "Explorer restart";
                    case "signout": return "Next sign-in";
                    case "restart": return "Next restart";
                    default: return "Right away";
                }
            }
        }
    }

    static class Tweaks
    {
        const string CDM = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
        const string ADV = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        const string WAI = @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI";
        const string SSP = @"Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy";
        static readonly RegistryHive U = RegistryHive.CurrentUser, M = RegistryHive.LocalMachine;

        const string HighPerf = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", Ultimate = "e9a42b02-d5df-448d-aa00-03f14749eb61", Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";

        static List<Tweak> all;
        public static List<Tweak> All { get { if (all == null) all = Build(); return all; } }
        public static Tweak Get(string id) { return All.FirstOrDefault(t => t.Id == id); }

        static Tweak T(string id, string group, string name, string desc, bool rec, params RegSet[] regs)
        {
            var t = new Tweak { Id = id, Group = group, Name = name, Desc = desc, Recommended = rec };
            t.Regs.AddRange(regs);
            t.Admin = regs.Any(r => r.Hive == RegistryHive.LocalMachine);
            return t;
        }

        static RegSet R(RegistryHive h, string path, string name, object on, object off) { return new RegSet(h, path, name, on, off); }

        static List<Tweak> Build()
        {
            const string A = "Ads & tips", S = "Speed", P = "Privacy", G = "Gaming";
            var l = new List<Tweak>
            {
                T("start-ads", A, "No suggested apps or ads in Start", "Stops Start from showing promoted apps and \"recommended\" items from Microsoft.", true,
                    R(U, CDM, "SubscribedContent-338388Enabled", 0, 1), R(U, CDM, "SystemPaneSuggestionsEnabled", 0, 1), R(U, ADV, "Start_IrisRecommendations", 0, null)),
                T("tips", A, "No tips and \"get more out of Windows\" screens", "Turns off pop-up tips, the welcome screens after updates and \"finish setting up\" reminders.", true,
                    R(U, CDM, "SubscribedContent-338389Enabled", 0, 1), R(U, CDM, "SubscribedContent-310093Enabled", 0, 1), R(U, CDM, "SoftLandingEnabled", 0, 1),
                    R(U, @"Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement", "ScoobeSystemSettingEnabled", 0, null)),
                T("silent-apps", A, "Don't install suggested apps automatically", "Stops Windows from quietly adding promoted apps and games to Start.", true,
                    R(U, CDM, "SilentInstalledAppsEnabled", 0, 1), R(U, CDM, "OemPreInstalledAppsEnabled", 0, 1), R(U, CDM, "PreInstalledAppsEnabled", 0, 1)),
                T("lockscreen", A, "No fun facts and ads on the lock screen", "Keeps the lock screen picture without Microsoft's tips and promotions on top.", true,
                    R(U, CDM, "RotatingLockScreenOverlayEnabled", 0, 1), R(U, CDM, "SubscribedContent-338387Enabled", 0, 1)),
                T("settings-ads", A, "No suggestions in Settings", "Removes the suggested content and offers shown inside the Settings app.", true,
                    R(U, CDM, "SubscribedContent-338393Enabled", 0, 1), R(U, CDM, "SubscribedContent-353694Enabled", 0, 1), R(U, CDM, "SubscribedContent-353696Enabled", 0, 1)),
                T("web-search", A, "No web results in Start search", "Start search only shows your apps, files and settings — faster, and no Bing results.", true,
                    R(U, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1, null), R(U, @"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", 0, null)),
                T("widgets", A, "Turn off Widgets (news and weather)", "Removes the news feed from the taskbar. It uses memory and network in the background. Settings may say some options are managed by your organization; that's normal.", true,
                    R(M, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0, null), R(M, @"SOFTWARE\Policies\Microsoft\Windows\Windows Feeds", "EnableFeeds", 0, null)),

                T("gamemode", G, "Game Mode on", "Windows gives games priority and holds back updates and background work while you play.", true,
                    R(U, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1, 0)),
                T("gamedvr", G, "No background game recording", "Turns off Xbox Game Bar's background capture. Leave it on if you save clips with Win+Alt+G.", false,
                    R(U, @"System\GameConfigStore", "GameDVR_Enabled", 0, 1), R(U, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0, 1)),
                T("edge-background", S, "Don't keep Edge running in the background", "Edge stops preloading at sign-in and running after you close it, which frees memory. Edge will say it's \"managed by your organization\"; that's normal.", false,
                    R(M, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", 0, null), R(M, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", 0, null)),
                T("startup-delay", S, "Start start-up apps without the delay", "Windows waits a few seconds before starting start-up apps. This removes the wait. Best with only a few start-up apps.", false,
                    R(U, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "StartupDelayInMSec", 0, null)),
                T("transparency", S, "Turn off transparency effects", "Solid colors instead of see-through Start, taskbar and windows. A small help on older PCs.", false,
                    R(U, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0, 1)),
                T("animations", S, "Turn off window animations", "Windows open and close instantly instead of zooming. Makes older PCs feel snappier.", false,
                    R(U, @"Control Panel\Desktop\WindowMetrics", "MinAnimate", "0", "1"), R(U, ADV, "TaskbarAnimations", 0, 1)),

                T("adid", P, "Turn off the advertising ID", "Apps can't use your ad ID to show you personalized ads.", true,
                    R(U, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0, 1)),
                T("tailored", P, "Turn off tailored experiences", "Microsoft stops using your diagnostic data for personalized tips and ads.", true,
                    R(U, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0, 1)),
                T("telemetry", P, "Send only required diagnostic data", "Windows sends Microsoft the minimum. Settings may say it's managed by your organization; that's normal.", false,
                    R(M, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 1, null)),
                T("activity", P, "Turn off activity history", "Windows stops keeping a timeline of the apps and files you use.", false,
                    R(M, @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", 0, null), R(M, @"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities", 0, null))
            };
            l.First(t => t.Id == "web-search").After = "explorer";
            l.First(t => t.Id == "widgets").After = "explorer";
            l.First(t => t.Id == "animations").After = "signout";
            l.First(t => t.Id == "startup-delay").After = "signout";

            // GPU scheduling: only where the graphics driver supports it (the value exists).
            if (Util.RegVal(M, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode") is int)
            {
                var h = T("hags", G, "Hardware-accelerated GPU scheduling", "Lets the graphics card manage its own memory. Can lower input lag in games on modern cards.", false,
                    R(M, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2, 1));
                h.After = "restart";
                l.Add(h);
            }

            l.Add(new Tweak
            {
                Id = "hibernate", Group = S, Name = "Turn off hibernation", Admin = true, After = "",
                Desc = L.F("Deletes the hibernation file ({0}). Also turns off Fast Startup and hybrid sleep. Leave it on for laptops you put into hibernation, and on PCs that use hybrid sleep: it keeps your open work if the power goes out while the PC sleeps.", HiberSize()),
                ReadCustom = HibernationOff,
                ApplyCustom = on => { var r = Util.Run(Util.Sys("powercfg.exe"), on ? "/hibernate off" : "/hibernate on", 30000); return r.Code == 0 ? null : (r.Out + r.Err).Trim(); },
            });
            l.Add(new Tweak
            {
                Id = "power-high", Group = S, Name = "High performance power plan", Admin = false,
                Desc = "The processor doesn't slow down to save power. Good for desktops and gaming; uses more battery on laptops.",
                ReadCustom = () => { string g = ActiveScheme(); return g == null ? (bool?)null : g == HighPerf || g == Ultimate; },
                ApplyCustom = on => SetScheme(on ? HighPerf : Balanced),
                SnapshotCustom = () => "power|" + (ActiveScheme() ?? Balanced)
            });
            // Storage Sense with a schedule: "01" turns it on, "2048" is how often (1, 7 or 30 days; 0 = only when the drive
            // runs low), "04" lets it delete temporary files. Turning this off only removes the schedule; the Recycle Bin and
            // Downloads settings are never touched. History puts back the exact values from before.
            var ssRegs = new[] { R(U, SSP, "01", 1, null), R(U, SSP, "2048", 30, null), R(U, SSP, "04", 1, null) };
            l.Add(new Tweak
            {
                Id = "storage-sense", Group = S, Name = "Storage Sense: clean up every month", Admin = false,
                Desc = "Windows deletes temporary files that apps aren't using once a month, not only when the drive runs low. What it does with the Recycle Bin and Downloads stays as you set it in Settings → System → Storage.",
                ReadCustom = () => StorageSenseScheduled(Util.RegVal(U, RegistryView.Registry64, SSP, "01"), Util.RegVal(U, RegistryView.Registry64, SSP, "2048")),
                ApplyCustom = on =>
                {
                    if (on) foreach (var r in ssRegs) WriteValue(r.Hive, r.Path, r.Name, r.On, null);
                    else WriteValue(U, SSP, "2048", 0, null);
                    return null;
                },
                SnapshotCustom = () => RegLines(ssRegs)
            });
            // Mouse acceleration ("Enhance pointer precision"): set through Windows itself, so it works at once.
            l.Add(new Tweak
            {
                Id = "mouse-accel", Group = G, Name = "Turn off mouse acceleration", Admin = false,
                Desc = "Turns off Windows' \"Enhance pointer precision\", so the same hand movement always moves the pointer the same distance. The mouse feels different at first.",
                ReadCustom = () => { var v = Gaming.Mouse(); return v == null ? (bool?)null : v[2] == 0; },
                ApplyCustom = on => Gaming.SetMouse(on ? new[] { 0, 0, 0 } : new[] { 6, 10, 1 }),
                SnapshotCustom = () => { var v = Gaming.Mouse() ?? new[] { 6, 10, 1 }; return "mouse|" + string.Join(",", v); }
            });
            int build = Environment.OSVersion.Version.Build;
            if (build >= 22000)
                l.Add(new Tweak
                {
                    Id = "windowed", Group = G, Name = "Optimizations for windowed games", Admin = false,
                    Desc = "Games in a window or borderless get less delay (DirectX 10 and 11).",
                    ReadCustom = () => Gaming.Flag(Gaming.Dx, Gaming.WindowedFlag) == true,
                    ApplyCustom = on => { Gaming.Dx = Gaming.WithFlag(Gaming.Dx, Gaming.WindowedFlag, on); return null; },
                    SnapshotCustom = () => { var v = Gaming.Flag(Gaming.Dx, Gaming.WindowedFlag); return "dx|" + (v == null ? "-" : v.Value ? "1" : "0"); }
                });
            foreach (var g in l.Where(t => t.Group == G)) g.Gaming = true;
            // Only on the Faster PC page, where hibernation is on: without it there's no Fast Startup.
            var quick = T("fast-start", S, "Fast Startup", "Shutting down keeps a part of Windows ready on the drive, so the next start is quicker. Restart still starts fresh. If something acts strange after turning the PC on, turn it off again.", false,
                R(M, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 1, 0));
            quick.Hidden = true; quick.After = "restart"; l.Add(quick);
            bool home = (Util.RegVal(M, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "EditionID") as string ?? "").StartsWith("Core", StringComparison.OrdinalIgnoreCase);
            string pro = home ? " " + L.T("Microsoft only documents this setting for Windows Pro and up.") : "";
            // Delivery Optimization's "HTTP only": updates still download from Microsoft, nothing is sent to other PCs.
            var share = T("no-sharing", S, "Don't send updates to other PCs", L.T("Windows can pass the updates it downloaded on to other PCs on your network, or on the internet if you allowed that. This stops it, so your upload stays free. Updates still download normally. Settings may say it's managed by your organization; that's normal.") + pro, false,
                R(M, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0, null));
            share.After = "restart";
            l.Add(share);
            var ext = T("file-ext", "Look", "Show file extensions", "Names show what kind of file it is: photo.jpg, invoice.pdf. A virus called invoice.pdf.exe can't pass for a document then.", false,
                R(U, ADV, "HideFileExt", 0, 1));
            ext.After = "explorer";
            l.Add(ext);
            if (build >= 22000)
                l.Add(T("taskbar-left", "Look", "Taskbar icons on the left", "Start and the taskbar icons sit in the left corner, like in Windows 10, instead of in the middle.", false,
                    R(U, ADV, "TaskbarAl", 0, null)));
            // Copilot was part of Windows until 24H2 made it an app: from then on Programs → Windows apps removes it, and
            // Microsoft says this policy no longer applies.
            if (build >= 19045 && build < 26100)
            {
                var cp = T("copilot", P, "Turn off Copilot", "Removes the Copilot button and turns Copilot off in Windows. Settings may say it's managed by your organization; that's normal.", false,
                    R(U, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1, null), R(U, ADV, "ShowCopilotButton", 0, null));
                cp.Admin = true;   // Windows only lets administrators write a policy, even your own
                cp.After = "signout";
                l.Add(cp);
            }
            if (build >= 26100)
            {
                var rc = T("recall", P, "Turn off Recall", L.T("Recall takes pictures of your screen so you can search them later. Only Copilot+ PCs have it; this keeps it off, and deletes the pictures it already took (Undo doesn't bring those back).") +
                    pro, false,
                    R(M, WAI, "AllowRecallEnablement", 0, null), R(M, WAI, "DisableAIDataAnalysis", 1, null));
                rc.After = "restart";
                l.Add(rc);
            }
            if (build >= 22000)
                l.Add(new Tweak
                {
                    Id = "classic-menu", Group = "Look", Name = "Classic right-click menu", Admin = false, After = "explorer",
                    Desc = "Right-clicking a file shows every option at once, like in Windows 10, instead of behind \"Show more options\". Microsoft doesn't support this officially, so a Windows update can bring the new menu back.",
                    ReadCustom = () => ClassicMenu(),
                    ApplyCustom = on => { foreach (var id in MenuParts()) SetClassic(id, on); return null; },
                    SnapshotCustom = () => "menu|" + string.Join(",", MenuIds.Where(HasClassic))
                });

            l.Add(new Tweak
            {
                Id = "trim", Group = S, Name = "TRIM for SSDs", Admin = true, Hidden = true, Desc = "",
                ReadCustom = () => { var r = Util.Run(Util.Sys("fsutil.exe"), "behavior query DisableDeleteNotify", 15000); return Trim(r.Out); },
                ApplyCustom = on => { var r = Util.Run(Util.Sys("fsutil.exe"), "behavior set DisableDeleteNotify " + (on ? "0" : "1"), 15000); return r.Code == 0 ? null : (r.Out + r.Err).Trim(); }
            });
            return l;
        }

        // True when hibernation is off. Many PCs only have HibernateEnabledDefault (never switched by hand),
        // so fall back to it, then to whether the hibernation file exists.
        static bool? HibernationOff()
        {
            const string P = @"SYSTEM\CurrentControlSet\Control\Power";
            object v = Util.RegVal(M, RegistryView.Registry64, P, "HibernateEnabled");
            if (v is int) return (int)v == 0;
            v = Util.RegVal(M, RegistryView.Registry64, P, "HibernateEnabledDefault");
            if (v is int) return (int)v == 0;
            try { return !new FileInfo(Path.Combine(Path.GetPathRoot(Util.W), "hiberfil.sys")).Exists; } catch { return null; }
        }

        static string HiberSize()
        {
            try { var f = new FileInfo(Path.Combine(Path.GetPathRoot(Util.W), "hiberfil.sys")); return f.Exists ? L.F("{0} here", Util.Size(f.Length)) : "none here"; }
            catch { return "usually several GB"; }
        }

        public static string ActiveScheme()
        {
            var r = Util.Run(Util.Sys("powercfg.exe"), "/getactivescheme", 15000);
            var m = Regex.Match(r.Out, @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
            return m.Success ? m.Value.ToLowerInvariant() : null;
        }

        public static string BalancedGuid { get { return Balanced; } }

        // "NTFS DisableDeleteNotify = 0  (Disabled)": TRIM is on. Older Windows 10 leaves the NTFS out; the line for ReFS doesn't count.
        internal static bool? Trim(string output) { var m = Regex.Match(output ?? "", @"(?<!ReFS\s?)DisableDeleteNotify\s*[=:\uFF1D]\s*([01])"); return m.Success ? m.Groups[1].Value == "0" : (bool?)null; }

        // The plan's name as powercfg gives it: "Power Scheme GUID: 381b4222-…  (Balanced)". Its brackets can be wide ones (Chinese, Japanese).
        internal static string PlanName(string output) { var m = Regex.Match(output ?? "", @"[(\uFF08]([^()\uFF08\uFF09]+)[)\uFF09]\s*\*?\s*$"); return m.Success ? m.Groups[1].Value.Trim() : null; }
        // Power saver, in any language: Windows' own plan by its number, a PC maker's by its name.
        internal static bool IsSaver(string output) { return (output ?? "").IndexOf(Gaming.PowerSaver, StringComparison.OrdinalIgnoreCase) >= 0 || (PlanName(output) ?? "").IndexOf("saver", StringComparison.OrdinalIgnoreCase) >= 0; }

        // Switches the power plan and records it in History (undo switches back to the plan before).
        public static string SetPowerPlan(string guid, string label, string area)
        {
            string snap = "id:power-high\npower|" + (ActiveScheme() ?? Balanced);
            string err = SetScheme(guid);
            if (err != null) return err;
            History.Add(area, L.F("Switched to the {0} power plan", label), "", "tweak", snap);
            return null;
        }

        public static string SetScheme(string guid)
        {
            var r = Util.Run(Util.Sys("powercfg.exe"), "/setactive " + guid, 15000);
            if (r.Code == 0) return null;
            if (guid == HighPerf)
            {
                // Some PCs hide the High performance plan: add it back from Windows' built-in copy.
                var d = Util.Run(Util.Sys("powercfg.exe"), "/duplicatescheme " + HighPerf, 15000);
                var m = Regex.Match(d.Out, @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
                if (m.Success && Util.Run(Util.Sys("powercfg.exe"), "/setactive " + m.Value, 15000).Code == 0) return null;
            }
            return L.F("This PC doesn't offer that power plan. {0}", (r.Out + r.Err).Trim());
        }

        public static bool Same(object v, object want)
        {
            if (want == null) return v == null;
            if (v == null) return false;
            if (want is int) return v is int && (int)v == (int)want;
            return v.ToString() == want.ToString();
        }

        // ---- Switching, with an exact snapshot for undo ----

        // Switches a tweak and records it in History. Returns null or an error.
        public static string Set(Tweak t, bool on, string source = null)
        {
            if (t.Admin && !Util.IsAdmin) return "needs administrator";
            string snap = Snapshot(t);
            string err;
            try { err = Apply(t, on); } catch (Exception ex) { err = ex.Message; }
            if (err != null)
            {
                Util.Log("Windows tidy-up failed: " + t.Name + " — " + err);
                string how;
                if (Manual.TryGetValue(t.Id, out how)) err += "\n\n" + L.T(how);
                return err;
            }
            History.Add(source ?? "Windows tidy-up", on ? L.T(t.Name) : L.F("Back to Windows' default: {0}", L.T(t.Name)), L.T(t.Desc), "tweak", snap);
            return null;
        }

        // What to do by hand when Windows won't let any app change a tweak.
        static readonly Dictionary<string, string> Manual = new Dictionary<string, string>
        {
            { "widgets", "You can still hide them yourself: Settings → Personalization → Taskbar → Widgets." },
        };

        // ---- The classic right-click menu ----
        // Windows 11's menu is a component of its own; an empty entry for it under your account makes File Explorer fall back
        // to the classic one. The November 2026 update added a second component, so both are switched where both exist.
        static readonly string[] MenuIds = { "{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}", "{51668040-5e31-4023-bbe3-149163bd80f1}" };
        internal static string MenuRoot = @"Software\Classes\CLSID";   // the self-test uses its own key

        static List<string> MenuParts() { return MenuIds.Where((id, n) => n == 0 || Util.KeyExists(M, RegistryView.Registry64, @"SOFTWARE\Classes\CLSID\" + id)).ToList(); }
        static bool HasClassic(string id) { return Util.RegVal(U, RegistryView.Registry64, MenuRoot + "\\" + id + @"\InprocServer32", "") as string == ""; }
        static bool ClassicMenu() { return MenuParts().All(HasClassic); }

        static void SetClassic(string id, bool on)
        {
            using (var b = RegistryKey.OpenBaseKey(U, RegistryView.Registry64))
                if (on) { using (var k = b.CreateSubKey(MenuRoot + "\\" + id + @"\InprocServer32")) k.SetValue("", "", RegistryValueKind.String); }
                else if (HasClassic(id)) b.DeleteSubKeyTree(MenuRoot + "\\" + id, false);
        }

        // ---- What uses the hibernation file ----
        [System.Runtime.InteropServices.DllImport("powrprof.dll")]
        static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
        [System.Runtime.InteropServices.DllImport("powrprof.dll")]
        static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
        [System.Runtime.InteropServices.DllImport("powrprof.dll")]
        static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern IntPtr LocalFree(IntPtr mem);

        // Hybrid sleep: when the PC sleeps, Windows also saves memory to the hibernation file, so a power cut loses nothing.
        // Most desktops have it on. Read from the active power plan (plugged in or on battery).
        public static bool HybridSleep()
        {
            IntPtr p;
            if (PowerGetActiveScheme(IntPtr.Zero, out p) != 0) return false;
            try
            {
                var scheme = (Guid)System.Runtime.InteropServices.Marshal.PtrToStructure(p, typeof(Guid));
                var sub = new Guid("238c9fa8-0aad-41ed-83f4-97be242c8f20");       // sleep
                var setting = new Guid("94ac6d29-73ce-41a6-809f-6363ba21b47e");   // hybrid sleep
                uint ac, dc;
                bool on = PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, out ac) == 0 && ac != 0;
                if (!on && System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline) on = PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, out dc) == 0 && dc != 0;
                return on;
            }
            finally { LocalFree(p); }
        }

        public static bool FastStartup()
        {
            object v = Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled");
            return v is int && (int)v == 1;
        }

        static string Apply(Tweak t, bool on)
        {
            if (t.ApplyCustom != null) return t.ApplyCustom(on);
            var blocked = new List<PolicyValue>();
            foreach (var r in t.Regs) WriteValue(r.Hive, r.Path, r.Name, on ? r.On : r.Off, blocked);
            return blocked.Count == 0 ? null : LocalPolicy.Set(blocked);
        }

        // Writes (or, for null, removes) a value. A policy value Windows protects even from administrators
        // goes on the blocked list instead, to be set through the local Group Policy.
        static void WriteValue(RegistryHive hive, string path, string name, object v, List<PolicyValue> blocked)
        {
            try
            {
                using (var b = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                {
                    if (v == null)
                    {
                        using (var k = b.OpenSubKey(path, true)) if (k != null) k.DeleteValue(name, false);
                        return;
                    }
                    using (var k = b.CreateSubKey(path))
                    {
                        if (v is int) k.SetValue(name, v, RegistryValueKind.DWord);
                        else k.SetValue(name, v.ToString(), RegistryValueKind.String);
                    }
                }
            }
            catch (Exception ex)
            {
                if (blocked == null || !LocalPolicy.IsProtectedPolicy(hive, path, ex)) throw;
                Util.Log("Windows refused a direct write to HKLM\\" + path + "\\" + name + "; using the local Group Policy");
                blocked.Add(new PolicyValue(path, name, v));
            }
        }

        // Format: "id:<tweak>" then one line per value: reg|hive|path|name|absent  or  reg|hive|path|name|dword|n  or  reg|hive|path|name|string|base64
        // Custom tweaks: "cmd|<0/1 was on>" or the tweak's own snapshot (power|guid).
        static string Snapshot(Tweak t)
        {
            var sb = new StringBuilder("id:" + t.Id + "\n");
            if (t.SnapshotCustom != null) { sb.Append(t.SnapshotCustom()); return sb.ToString(); }
            if (t.ApplyCustom != null) { var on = t.IsOn(); sb.Append("cmd|" + (on == true ? "1" : "0")); return sb.ToString(); }
            sb.Append(RegLines(t.Regs));
            return sb.ToString();
        }

        // Storage Sense runs by itself on a schedule (every day, week or month), not only when the drive runs low.
        public static bool StorageSenseScheduled(object on, object every)
        {
            return on is int && (int)on == 1 && every is int && ((int)every == 1 || (int)every == 7 || (int)every == 30);
        }

        static string RegLines(IEnumerable<RegSet> regs)
        {
            var sb = new StringBuilder();
            foreach (var r in regs)
            {
                object v = Util.RegVal(r.Hive, RegistryView.Registry64, r.Path, r.Name);
                string head = "reg|" + (int)r.Hive + "|" + r.Path + "|" + r.Name + "|";
                if (v == null) sb.Append(head + "absent\n");
                else if (v is int) sb.Append(head + "dword|" + (int)v + "\n");
                else sb.Append(head + "string|" + Convert.ToBase64String(Encoding.UTF8.GetBytes(v.ToString())) + "\n");
            }
            return sb.ToString();
        }

        public static string Restore(string snap)
        {
            var lines = snap.Split('\n').Where(x => x.Length > 0).ToList();
            if (lines.Count == 0 || !lines[0].StartsWith("id:")) return "Bad history entry.";
            var t = Get(lines[0].Substring(3));
            if (t != null && t.Admin && !Util.IsAdmin) return "Undoing this needs administrator rights. Use \"Restart as administrator\".";
            var blocked = new List<PolicyValue>();
            foreach (var l in lines.Skip(1))
            {
                var p = l.Split('|');
                if (p[0] == "power" && p.Length >= 2) { string e = SetScheme(p[1]); if (e != null) return e; }
                else if (p[0] == "mouse" && p.Length >= 2) { string e = Gaming.SetMouse(p[1].Split(',').Select(int.Parse).ToArray()); if (e != null) return e; }
                else if (p[0] == "dx" && p.Length >= 2) Gaming.Dx = Gaming.WithFlag(Gaming.Dx, Gaming.WindowedFlag, p[1] == "-" ? (bool?)null : p[1] == "1");
                else if (p[0] == "menu" && p.Length >= 2) { var had = p[1].Split(','); foreach (var id in MenuIds) SetClassic(id, had.Contains(id)); }
                else if (p[0] == "cmd" && t != null) { string e = Apply(t, p[1] == "1"); if (e != null) return e; }
                else if (p[0] == "reg" && p.Length >= 5)
                {
                    var hive = (RegistryHive)int.Parse(p[1]);
                    if (p[4] == "absent") WriteValue(hive, p[2], p[3], null, blocked);
                    else if (p[4] == "dword") WriteValue(hive, p[2], p[3], int.Parse(p[5]), blocked);
                    else if (p[4] == "string") WriteValue(hive, p[2], p[3], Encoding.UTF8.GetString(Convert.FromBase64String(p[5])), blocked);
                }
            }
            return blocked.Count == 0 ? null : LocalPolicy.Set(blocked);
        }

        public static void RestartExplorer()
        {
            foreach (var p in System.Diagnostics.Process.GetProcessesByName("explorer"))
                try { p.Kill(); p.WaitForExit(5000); } catch { }
            // Windows restarts the taskbar by itself; only start it if it hasn't come back.
            for (int i = 0; i < 30 && System.Diagnostics.Process.GetProcessesByName("explorer").Length == 0; i++) System.Threading.Thread.Sleep(200);
            if (System.Diagnostics.Process.GetProcessesByName("explorer").Length == 0)
                System.Diagnostics.Process.Start(Path.Combine(Util.W, "explorer.exe"));
        }
    }
}
