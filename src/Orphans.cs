using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace PCTuner
{
    class OrphanFolder
    {
        public string Path, Where, Why;
        public long Bytes;
        public DateTime Changed;   // the newest file or folder inside, local time
        public int Files;
    }

    // Programs → Leftover folders: folders in Program Files, ProgramData and AppData that no installed program
    // matches, nothing runs from, and nothing has changed in 3 months. Only found here: removing them is the person's
    // choice, one by one, and they go to the Recycle Bin.
    static class Orphans
    {
        public const int QuietDays = 90;

        // Windows' own folders, shared ones, and places other tools keep caches.
        static readonly Regex Keep = new Regex(@"^(microsoft|windows|common files|internet explorer|modifiablewindowsapps|reference assemblies|msbuild|dotnet|uninstall information|powershell|package cache|packages|softwaredistribution|regid\.|ssh$|uso(private|shared)|comms$|temp$|tmp$|d3dscache|crashdumps|connecteddevicesplatform|placeholdertilelogofolder|publishers$|virtualstore|programs$|history$|application data|peerdistrepub|deployment$|apps$|assembly$|grouppolicy|isolatedstorage|speech|sun$|java$|identities|media center programs|elevateddiagnostics|diagnostics$|fontconfig|pip$|npm|squirreltemp|cef$|cache$|caches$|adobe$|macromedia|oracle$|desktop$|documents$|start menu|templates$|favorites$|ntuser|onedrive|nuget|gtk|\.)", RegexOptions.IgnoreCase);

        static readonly Regex NotWords = new Regex(@"\b(inc|llc|ltd|co|corp|corporation|company|gmbh|software|technologies|limited|the)\b", RegexOptions.IgnoreCase);

        // Game and software companies whose folders carry another name than their programs.
        static readonly Dictionary<string, string[]> Family = new Dictionary<string, string[]>
        {
            { "activision", new[] { "blizzard", "callofduty", "battlenet" } }, { "valve", new[] { "steam" } },
            { "electronicarts", new[] { "eaapp", "origin", "electronicarts" } }, { "ea", new[] { "eaapp", "origin", "electronicarts" } },
            { "eadesktop", new[] { "eaapp", "electronicarts" } }, { "origin", new[] { "eaapp", "electronicarts" } },
            { "cdprojektred", new[] { "gog", "cyberpunk", "witcher" } }, { "mojang", new[] { "minecraft" } },
            { "rockstargames", new[] { "rockstar" } }, { "epicgames", new[] { "epic", "fortnite" } }, { "unrealengine", new[] { "epic" } },
            { "riotgames", new[] { "riot", "valorant", "leagueoflegends" } }, { "bethesdanet", new[] { "bethesda" } },
        };

        static string Squash(string s) { return Regex.Replace(Finder.Fold(NotWords.Replace(s ?? "", " ")), "[^a-z0-9]", ""); }

        public static List<string[]> Roots()
        {
            string la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return new List<string[]>
            {
                new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Program Files" },
                new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Program Files (x86)" },
                new[] { Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ProgramData" },
                new[] { Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AppData (Roaming)" },
                new[] { la, "AppData (Local)" },
                new[] { Path.Combine(la, "Programs"), "AppData (Local)\\Programs" },
            };
        }

        // Files that something on this PC still points to: programs, services, start-up apps, what's running now.
        static List<string> InUse(List<InstalledProgram> progs)
        {
            var list = new List<string>();
            foreach (var p in progs)
            {
                list.Add(Programs.ValidLocation(p.InstallLocation) ?? Programs.GuessLocation(p));
                list.Add(Winget.IconExe(p.DisplayIcon));
                if (!string.IsNullOrWhiteSpace(p.UninstallString)) list.Add(Util.ExeFromCommand(p.UninstallString));
            }
            foreach (var x in Running.Snapshot()) list.Add(Running.PathOf(x.Pid));
            try { foreach (var s in StartupMgr.List()) list.Add(s.FilePath ?? Util.ExeFromCommand(s.Command)); } catch { }
            try
            {
                using (var hk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var k = hk.OpenSubKey(@"SYSTEM\CurrentControlSet\Services"))
                    if (k != null)
                        foreach (string n in k.GetSubKeyNames())
                            using (var sk = k.OpenSubKey(n))
                                if (sk != null) list.Add(Util.ExeFromCommand(Environment.ExpandEnvironmentVariables(Convert.ToString(sk.GetValue("ImagePath")) ?? "")));
            }
            catch { }
            // Add-ins Windows loads from a file (shell extensions, audio effects, codecs) and scheduled tasks.
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                    try
                    {
                        using (var hk = RegistryKey.OpenBaseKey(hive, view))
                        using (var k = hk.OpenSubKey(@"Software\Classes\CLSID"))
                            if (k != null)
                                foreach (string id in k.GetSubKeyNames())
                                    foreach (var server in new[] { "InprocServer32", "LocalServer32" })
                                        using (var sk = k.OpenSubKey(id + "\\" + server))
                                        {
                                            string f = sk == null ? null : Convert.ToString(sk.GetValue(""));
                                            if (!string.IsNullOrEmpty(f) && f.IndexOf('\\') >= 0) list.Add(Util.ExeFromCommand(Environment.ExpandEnvironmentVariables(f)) ?? f.Trim('"'));
                                        }
                    }
                    catch { }
            try { foreach (var t in Background.Tasks()) list.Add(Util.ExeFromCommand(Environment.ExpandEnvironmentVariables(t.Command ?? ""))); } catch { }
            return list.Where(x => !string.IsNullOrEmpty(x) && x.Length > 3).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // Why a folder belongs to something, or null when nothing claims it.
        public static string Owner(string dir, List<string> inUse, List<InstalledProgram> progs)
        {
            string name = System.IO.Path.GetFileName(dir.TrimEnd('\\'));
            if (Keep.IsMatch(name)) return "Windows or shared";
            string kind = Background.KindOf(name);
            if (kind == "Hardware" || kind == "Security") return "Hardware or security software";
            if (inUse.Any(f => Programs.Under(f, dir) || f.Equals(dir, StringComparison.OrdinalIgnoreCase) || Programs.Under(dir, f))) return "In use";
            string sq = Squash(name);
            if (sq.Length < 3) return "Name too short to match";
            string[] kin;
            if (Family.TryGetValue(sq, out kin))
            {
                var hit = progs.FirstOrDefault(p => kin.Any(k => Squash(p.Name).Contains(k) || Squash(p.Publisher).Contains(k)));
                if (hit != null) return hit.Name;
            }
            foreach (var p in progs)
            {
                string pn = Squash(p.Name), pub = Squash(p.Publisher);
                if ((pn.Length > 0 && (pn.Contains(sq) || (pn.Length >= 4 && sq.Contains(pn)))) || (pub.Length >= 3 && (pub.Contains(sq) || sq.Contains(pub)))) return p.Name;
                var first = Regex.Split(Finder.Fold(p.Name ?? ""), "[^a-z0-9]+").FirstOrDefault(w => w.Length >= 4);
                if (first != null && sq.StartsWith(first)) return p.Name;
            }
            return null;
        }

        public static List<OrphanFolder> Find(List<InstalledProgram> progs, CancellationToken ct)
        {
            var found = new List<OrphanFolder>();
            var inUse = InUse(progs);
            var cut = DateTime.UtcNow.AddDays(-QuietDays);
            var roots = Roots();
            foreach (var root in roots)
            {
                if (ct.IsCancellationRequested) break;
                if (string.IsNullOrEmpty(root[0]) || !Directory.Exists(root[0])) continue;
                string[] dirs;
                try { dirs = Directory.GetDirectories(root[0]); } catch { continue; }
                foreach (var dir in dirs)
                {
                    if (ct.IsCancellationRequested) break;
                    try
                    {
                        if (roots.Any(r => r[0].Equals(dir, StringComparison.OrdinalIgnoreCase))) continue;   // AppData\Local\Programs is a root of its own
                        var attr = File.GetAttributes(dir);
                        if ((attr & FileAttributes.ReparsePoint) != 0 || ((attr & FileAttributes.Hidden) != 0 && (attr & FileAttributes.System) != 0)) continue;
                        if (Fs.IsProtected(dir) || Fs.TooBroad(dir)) continue;
                        if (Owner(dir, inUse, progs) != null) continue;
                        DateTime newest = Directory.GetLastWriteTimeUtc(dir);
                        long bytes = 0; int files = 0; bool recent = false;
                        var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        Fs.Walk(dir, (d, n, size, w) => { bytes += size; files++; if (w > newest) newest = w; if (w > cut) { recent = true; stop.Cancel(); } },
                                (d, w) => { if (w > newest) newest = w; if (w > cut) { recent = true; stop.Cancel(); } return true; }, stop.Token);
                        if (recent || newest > cut || ct.IsCancellationRequested) continue;
                        found.Add(new OrphanFolder
                        {
                            Path = dir, Where = root[1], Bytes = bytes, Files = files, Changed = newest.ToLocalTime(),
                            Why = files == 0 ? "Empty folder" : "No program matches it",
                        });
                    }
                    catch (Exception ex) { Util.Log("Leftover folders: " + dir + ": " + ex.Message); }
                }
            }
            return found.OrderByDescending(f => f.Bytes).ToList();
        }
    }
}
