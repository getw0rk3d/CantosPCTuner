using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace PCTuner
{
    class CleanTarget
    {
        public string Group, Name, Note, Special, Pattern;
        public List<string> Dirs = new List<string>();
        public List<string> FilePaths = new List<string>();
        public bool Recursive = true, Admin, DefaultOn, Checked;
        public int MinAgeHours;
        public long Bytes = -1;
        public int Count;

        public CleanTarget(string group, string name, bool on, string note)
        {
            Group = group; Name = name; DefaultOn = on; Checked = on; Note = note;
        }

        public CleanTarget D(params string[] dirs)
        {
            foreach (var d in dirs) if (!string.IsNullOrEmpty(d) && !Dirs.Contains(d, StringComparer.OrdinalIgnoreCase)) Dirs.Add(d);
            return this;
        }

        public bool Blocked { get { return Admin && !Util.IsAdmin; } }

        public bool Exists
        {
            get { return Special == "recycle" || Dirs.Any(Directory.Exists) || FilePaths.Any(File.Exists); }
        }
    }

    static class Cleaner
    {
        const string Win = "Windows", Br = "Browsers", Apps = "Apps", Games = "Games & graphics", Dev = "Developer caches";
        const string ShaderNote = "Games rebuild this, so each game's first launch may stutter briefly. Clean it after a graphics driver update or if games misbehave.";
        const string DevNote = "Downloaded packages for coding tools. They download again when a project needs them.";

        static string BrowserNote(string b)
        {
            return L.F("Cached web pages and images. Logins, passwords, history and bookmarks are kept. Close {0} for a full clean.", b);
        }

        static IEnumerable<string> SafeDirs(string dir)
        {
            try { return Directory.GetDirectories(dir); } catch { return new string[0]; }
        }

        static CleanTarget Chromium(string name, string userData)
        {
            var t = new CleanTarget(Br, L.F("{0} — cache", name), true, BrowserNote(name));
            if (!Directory.Exists(userData)) return t;
            foreach (var p in SafeDirs(userData))
            {
                string n = Path.GetFileName(p);
                if (n != "Default" && !n.StartsWith("Profile ") && n != "Guest Profile") continue;
                t.D(Path.Combine(p, "Cache"), Path.Combine(p, "Code Cache"), Path.Combine(p, "GPUCache"),
                    Path.Combine(p, @"Service Worker\CacheStorage"), Path.Combine(p, @"Service Worker\ScriptCache"),
                    Path.Combine(p, "DawnCache"), Path.Combine(p, "DawnGraphiteCache"), Path.Combine(p, "DawnWebGPUCache"));
            }
            t.D(Path.Combine(userData, "ShaderCache"), Path.Combine(userData, "GrShaderCache"), Path.Combine(userData, "GraphiteDawnCache"));
            return t;
        }

        static CleanTarget Electron(string group, string name, string root)
        {
            return new CleanTarget(group, name, true, "App cache. Settings and sign-ins are kept. Close the app for a full clean.")
                .D(Path.Combine(root, "Cache"), Path.Combine(root, "Code Cache"), Path.Combine(root, "GPUCache"),
                   Path.Combine(root, "DawnCache"), Path.Combine(root, "DawnGraphiteCache"),
                   Path.Combine(root, @"Service Worker\CacheStorage"), Path.Combine(root, @"Crashpad\reports"));
        }

        public static List<CleanTarget> Build()
        {
            string L = Util.L, R = Util.R, U = Util.U, W = Util.W, PD = Util.PD;
            string sysRoot = Path.GetPathRoot(W);
            var list = new List<CleanTarget>();

            // ---- Windows ----
            list.Add(new CleanTarget(Win, "Temporary files (your account)", true, "Files in your Temp folder older than 24 hours.") { MinAgeHours = 24 }.D(Path.GetTempPath()));
            list.Add(new CleanTarget(Win, "Windows temporary files", true, "C:\\Windows\\Temp, older than 24 hours.") { MinAgeHours = 24, Admin = true }.D(Path.Combine(W, "Temp")));
            list.Add(new CleanTarget(Win, "Windows Update downloads", true, "Update files that are already installed. Windows downloads again anything it still needs.") { Admin = true }.D(Path.Combine(W, @"SoftwareDistribution\Download")));
            list.Add(new CleanTarget(Win, "Delivery Optimization files", true, "Update pieces Windows keeps to share with other PCs.") { Admin = true, Special = "deliveryopt" }
                .D(Path.Combine(W, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache")));
            list.Add(new CleanTarget(Win, "Error reports", true, "Reports saved after apps crashed.") { Admin = true }
                .D(Path.Combine(PD, @"Microsoft\Windows\WER\ReportArchive"), Path.Combine(PD, @"Microsoft\Windows\WER\ReportQueue"),
                   Path.Combine(PD, @"Microsoft\Windows\WER\Temp"), Path.Combine(L, @"Microsoft\Windows\WER")));
            var dumps = new CleanTarget(Win, "Crash dumps", true, "Memory dumps written when apps or Windows crashed. Only useful for debugging.") { Admin = true }
                .D(Path.Combine(L, "CrashDumps"), Path.Combine(W, "Minidump"), Path.Combine(W, "LiveKernelReports"));
            dumps.FilePaths.Add(Path.Combine(W, "MEMORY.DMP"));
            list.Add(dumps);
            list.Add(new CleanTarget(Win, "Internet cache (Windows)", true, "Web cache used by Windows and older apps.").D(Path.Combine(L, @"Microsoft\Windows\INetCache")));
            list.Add(new CleanTarget(Win, "Old Windows servicing logs", true, "Archived CBS logs (CbsPersist files).") { Admin = true, Pattern = "CbsPersist_*", Recursive = false }.D(Path.Combine(W, @"Logs\CBS")));
            list.Add(new CleanTarget(Win, "Thumbnail cache", false, "Picture previews in File Explorer. They rebuild, so photo folders open slower the first time.") { Pattern = "thumbcache_*.db", Recursive = false }.D(Path.Combine(L, @"Microsoft\Windows\Explorer")));
            list.Add(new CleanTarget(Win, "Recent files list", false, "The list of recently opened files (privacy). The files themselves are not touched.") { Pattern = "*.lnk", Recursive = false }.D(Path.Combine(R, @"Microsoft\Windows\Recent")));
            list.Add(new CleanTarget(Win, "Recycle Bin", false, "Empties the Recycle Bin on every drive. Not ticked for you: folders removed by Leftover folders or an uninstall wait there in case you need them back.") { Special = "recycle" });
            list.Add(new CleanTarget(Win, "Previous Windows installation", false, "Windows.old and upgrade leftovers. You lose the option to go back to the previous Windows version.") { Admin = true, Special = "windowsold" }
                .D(Path.Combine(sysRoot, "Windows.old"), Path.Combine(sysRoot, "$Windows.~BT"), Path.Combine(sysRoot, "$Windows.~WS")));

            // ---- Browsers ----
            list.Add(Chromium("Google Chrome", Path.Combine(L, @"Google\Chrome\User Data")));
            list.Add(Chromium("Microsoft Edge", Path.Combine(L, @"Microsoft\Edge\User Data")));
            list.Add(Chromium("Brave", Path.Combine(L, @"BraveSoftware\Brave-Browser\User Data")));
            list.Add(Chromium("Vivaldi", Path.Combine(L, @"Vivaldi\User Data")));
            list.Add(Chromium("Chromium", Path.Combine(L, @"Chromium\User Data")));
            list.Add(new CleanTarget(Br, "Opera — cache", true, BrowserNote("Opera"))
                .D(Path.Combine(L, @"Opera Software\Opera Stable\Cache"), Path.Combine(R, @"Opera Software\Opera Stable\Code Cache"), Path.Combine(R, @"Opera Software\Opera Stable\GPUCache")));
            list.Add(new CleanTarget(Br, "Opera GX — cache", true, BrowserNote("Opera GX"))
                .D(Path.Combine(L, @"Opera Software\Opera GX Stable\Cache"), Path.Combine(R, @"Opera Software\Opera GX Stable\Code Cache"), Path.Combine(R, @"Opera Software\Opera GX Stable\GPUCache")));
            var ff = new CleanTarget(Br, "Firefox — cache", true, BrowserNote("Firefox"));
            string ffp = Path.Combine(L, @"Mozilla\Firefox\Profiles");
            if (Directory.Exists(ffp))
                foreach (var p in SafeDirs(ffp))
                    ff.D(Path.Combine(p, "cache2"), Path.Combine(p, "startupCache"), Path.Combine(p, "thumbnails"), Path.Combine(p, "jumpListCache"));
            list.Add(ff);

            // ---- Apps ----
            list.Add(Electron(Apps, "Discord — cache", Path.Combine(R, "discord")));
            list.Add(Electron(Apps, "Slack — cache", Path.Combine(R, "Slack")));
            list.Add(Electron(Apps, "Microsoft Teams (classic) — cache", Path.Combine(R, @"Microsoft\Teams")));
            list.Add(Electron(Apps, "Visual Studio Code — cache", Path.Combine(R, "Code"))
                .D(Path.Combine(R, @"Code\CachedData"), Path.Combine(R, @"Code\CachedExtensionVSIXs"), Path.Combine(R, @"Code\logs")));
            list.Add(new CleanTarget(Apps, "OBS Studio — logs and crash reports", true, "Old OBS logs. Scenes and settings are kept.")
                .D(Path.Combine(R, @"obs-studio\logs"), Path.Combine(R, @"obs-studio\crashes"), Path.Combine(R, @"obs-studio\profiler_data")));

            // ---- Games & graphics ----
            var steam = new CleanTarget(Games, "Steam — web cache and logs", true, "Steam's built-in browser cache, download cache and logs. Games and saves are not touched.")
                .D(Path.Combine(L, @"Steam\htmlcache"));
            string steamPath = Util.RegVal(RegistryHive.CurrentUser, RegistryView.Registry64, @"Software\Valve\Steam", "SteamPath") as string;
            if (!string.IsNullOrEmpty(steamPath))
            {
                steamPath = steamPath.Replace('/', '\\');
                steam.D(Path.Combine(steamPath, @"appcache\httpcache"), Path.Combine(steamPath, "logs"), Path.Combine(steamPath, "dumps"));
            }
            list.Add(steam);
            var epic = new CleanTarget(Games, "Epic Games Launcher — web cache and logs", true, "Launcher cache and logs. Games are not touched.");
            string epicSaved = Path.Combine(L, @"EpicGamesLauncher\Saved");
            if (Directory.Exists(epicSaved))
            {
                foreach (var d in SafeDirs(epicSaved))
                    if (Path.GetFileName(d).StartsWith("webcache", StringComparison.OrdinalIgnoreCase)) epic.D(d);
                epic.D(Path.Combine(epicSaved, "Logs"));
            }
            list.Add(epic);
            list.Add(new CleanTarget(Games, "Riot Client — logs", true, "Old launcher logs.").D(Path.Combine(L, @"Riot Games\Riot Client\Logs")));
            list.Add(new CleanTarget(Games, "DirectX shader cache", false, ShaderNote).D(Path.Combine(L, "D3DSCache")));
            list.Add(new CleanTarget(Games, "NVIDIA shader cache", false, ShaderNote)
                .D(Path.Combine(L, @"NVIDIA\DXCache"), Path.Combine(L, @"NVIDIA\GLCache"), Path.Combine(L + "Low", @"NVIDIA\PerDriverVersion\DXCache")));
            list.Add(new CleanTarget(Games, "AMD shader cache", false, ShaderNote)
                .D(Path.Combine(L, @"AMD\DxCache"), Path.Combine(L, @"AMD\DxcCache"), Path.Combine(L, @"AMD\GLCache"), Path.Combine(L, @"AMD\VkCache")));
            list.Add(new CleanTarget(Games, "Intel shader cache", false, ShaderNote).D(Path.Combine(L, @"Intel\ShaderCache")));

            // ---- Developer ----
            list.Add(new CleanTarget(Dev, "npm cache", false, DevNote).D(Path.Combine(L, "npm-cache")));
            list.Add(new CleanTarget(Dev, "Yarn cache", false, DevNote).D(Path.Combine(L, @"Yarn\Cache")));
            list.Add(new CleanTarget(Dev, "pip cache", false, DevNote).D(Path.Combine(L, @"pip\Cache")));
            list.Add(new CleanTarget(Dev, "Gradle caches", false, "Android/Java builds download these again (can take a while). Stop Gradle first (gradlew --stop).").D(Path.Combine(U, @".gradle\caches")));
            list.Add(new CleanTarget(Dev, "NuGet cache", false, DevNote).D(Path.Combine(L, @"NuGet\v3-cache"), Path.Combine(L, @"NuGet\plugins-cache")));
            list.Add(new CleanTarget(Dev, "Go build cache", false, DevNote).D(Path.Combine(L, "go-build")));
            list.Add(new CleanTarget(Dev, "Electron download cache", false, DevNote).D(Path.Combine(L, @"electron\Cache"), Path.Combine(L, @"electron-builder\Cache")));

            return list.Where(t => t.Exists).ToList();
        }

        static bool Match(Regex rx, int minAge, DateTime cutoff, string name, DateTime w)
        {
            if (rx != null && !rx.IsMatch(name)) return false;
            if (minAge > 0 && w > cutoff) return false;
            return true;
        }

        public static void Analyze(CleanTarget t, CancellationToken ct)
        {
            if (t.Special == "recycle")
            {
                long b, n; Fs.RecycleBinInfo(out b, out n);
                t.Bytes = b; t.Count = (int)n;
                return;
            }
            long bytes = 0; int count = 0;
            Regex rx = t.Pattern == null ? null : Fs.Wild(t.Pattern);
            DateTime cutoff = DateTime.UtcNow.AddHours(-t.MinAgeHours);
            foreach (var d in t.Dirs)
            {
                if (!Directory.Exists(d) || Fs.IsLink(d)) continue;
                Fs.Walk(d, (dir, name, size, w) => { if (Match(rx, t.MinAgeHours, cutoff, name, w)) { bytes += size; count++; } }, null, ct, t.Recursive);
            }
            foreach (var f in t.FilePaths)
            {
                try { var fi = new FileInfo(f); if (fi.Exists) { bytes += fi.Length; count++; } } catch { }
            }
            t.Bytes = bytes; t.Count = count;
        }

        public static CleanResult Clean(CleanTarget t, CancellationToken ct)
        {
            var r = new CleanResult();
            if (t.Blocked) return r;

            if (t.Special == "recycle")
            {
                long b, n; Fs.RecycleBinInfo(out b, out n);
                if (Fs.EmptyRecycleBin()) { r.Freed = b; r.Deleted = (int)n; }
                Util.Log("Emptied the Recycle Bin (" + Util.Size(b) + ")");
                return r;
            }

            if (t.Special == "windowsold")
            {
                foreach (var d in t.Dirs)
                {
                    string name = Path.GetFileName(d.TrimEnd('\\'));
                    bool atRoot = string.Equals(Path.GetDirectoryName(d.TrimEnd('\\')), Path.GetPathRoot(Util.W), StringComparison.OrdinalIgnoreCase);
                    if (!atRoot || !(name == "Windows.old" || name == "$Windows.~BT" || name == "$Windows.~WS")) continue;
                    if (!Directory.Exists(d)) continue;
                    long before = Fs.DirSize(d, ct);
                    Util.Run(Util.Sys("takeown.exe"), "/F \"" + d + "\" /R /A /D Y", 3600000);
                    Util.Run(Util.Sys("icacls.exe"), "\"" + d + "\" /grant *S-1-5-32-544:F /T /C /Q", 3600000);
                    Util.Run(Util.Sys("cmd.exe"), "/c rd /s /q \"" + d + "\"", 3600000);
                    long after = Directory.Exists(d) ? Fs.DirSize(d, ct) : 0;
                    r.Freed += Math.Max(0, before - after);
                    Util.Log("Removed " + d + " (" + Util.Size(before - after) + ")");
                }
                return r;
            }

            if (t.Special == "deliveryopt")
            {
                Analyze(t, ct);
                long before = t.Bytes;
                Util.PS("Delete-DeliveryOptimizationCache -Force -ErrorAction SilentlyContinue", 600000);
                Analyze(t, ct);
                r.Freed += Math.Max(0, before - t.Bytes);
            }

            Regex rx = t.Pattern == null ? null : Fs.Wild(t.Pattern);
            DateTime cutoff = DateTime.UtcNow.AddHours(-t.MinAgeHours);
            DateTime dirCutoff = t.MinAgeHours > 0 ? cutoff : DateTime.MaxValue;
            foreach (var d in t.Dirs)
            {
                if (ct.IsCancellationRequested) break;
                Fs.DeleteContents(d, (name, w) => Match(rx, t.MinAgeHours, cutoff, name, w), r, ct, t.Recursive && t.Pattern == null, dirCutoff);
            }
            foreach (var f in t.FilePaths)
            {
                try
                {
                    var fi = new FileInfo(f);
                    if (!fi.Exists) continue;
                    long len = fi.Length;
                    if (Fs.DeleteFile(f)) { r.Freed += len; r.Deleted++; } else r.Skipped++;
                }
                catch { r.Skipped++; }
            }
            Util.Log("Cleaned " + t.Name + ": " + Util.Size(r.Freed) + ", " + r.Deleted + " files, " + r.Skipped + " skipped (in use)");
            return r;
        }
    }
}
