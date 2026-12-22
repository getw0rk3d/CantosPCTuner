using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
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
        public string Caution;     // set: listed so you know about it, but it can't be ticked (it may be yours)
    }

    // Something that can still start or use a program: a start-up entry, a shortcut, a scheduled task, a service or
    // what's running now. Text is the whole command (program, arguments, working folder), lower case, paths expanded.
    class OrphanRef { public string Kind, Text; }

    // A test run: more folders to scan or read like a Startup folder, or only those. Kept gets each folder left out
    // because something points into it.
    class OrphanScan
    {
        public List<string[]> ExtraRoots = new List<string[]>();
        public List<string> ExtraStartup = new List<string>();
        public bool OnlyExtra;
        public List<string> Kept;
    }

    // Programs → Leftover folders: folders in Program Files, ProgramData and AppData that no installed program or
    // Store app matches, nothing points into, and nothing has changed in 3 months. Only found here: removing them is
    // the person's choice, one by one, and they're kept for 30 days after that.
    //
    // 1.9.1: "nothing points into it" means the whole command of every start-up entry, shortcut, scheduled task,
    // service and running program, not only its .exe. Before, a Startup-folder shortcut to a Python script in AppData
    // (the PC's sleep listener) didn't count, so the folder was offered and removed.
    static class Orphans
    {
        public const int QuietDays = 90;

        // Windows' own folders, shared ones, and places other tools keep caches.
        static readonly Regex Keep = new Regex(@"^(cantospctuner$|microsoft|windows|common files|common$|internet explorer|modifiablewindowsapps|reference assemblies|msbuild|dotnet|uninstall information|powershell|package cache|packages|softwaredistribution|regid\.|ssh$|uso(private|shared)|comms$|temp$|tmp$|d3dscache|crashdumps|connecteddevicesplatform|placeholdertilelogofolder|publishers$|virtualstore|programs$|history$|application data|peerdistrepub|deployment$|apps$|assembly$|grouppolicy|isolatedstorage|speech|sun$|java$|identities|media center programs|elevateddiagnostics|diagnostics$|fontconfig|pip$|npm|squirreltemp|cef$|cache$|caches$|adobe$|macromedia|oracle$|desktop$|documents$|start menu|templates$|favorites$|ntuser|onedrive|nuget|gtk|\.)", RegexOptions.IgnoreCase);

        // Names that don't say what they belong to: they may hold the person's own files.
        static readonly Regex Generic = new Regex(@"^(backups?|bak|old|new|data|files|config|configs|settings|scripts?|tools|bin|projects?|tests?|misc|archives?|exports?|saves?|work|my .+)$", RegexOptions.IgnoreCase);

        static readonly HashSet<string> ScriptExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".py", ".pyw", ".ps1", ".psm1", ".bat", ".cmd", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".ahk", ".au3", ".sh" };
        static readonly HashSet<string> ProgramExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".exe", ".dll", ".sys", ".msi" };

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

        // Program files that installed programs, running programs and add-ins Windows loads (shell extensions, audio
        // effects, codecs) point to. Whole commands are in References.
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
            return list.Where(x => !string.IsNullOrEmpty(x) && x.Length > 3).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // ---- What still points into a folder ----

        public static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return Environment.ExpandEnvironmentVariables(s).Replace('/', '\\').Replace("\\\\", "\\").ToLowerInvariant();
        }

        // Every place that can still start something from a folder, as whole commands: Run and RunOnce (this account
        // and all users, 64- and 32-bit), the Startup folders (shortcuts with their target, arguments and working
        // folder, and small scripts' own text), shortcuts in Start and on the desktop, every scheduled task's actions
        // (program, arguments, working folder), services (and the DLL they load), and what's running now with its
        // whole command line, so a script run by Python, PowerShell or wscript counts and not only python.exe.
        public static List<OrphanRef> References(IEnumerable<string> extraStartup = null)
        {
            var refs = new List<OrphanRef>();
            Action<string, string> add = (kind, s) => { if (!string.IsNullOrWhiteSpace(s)) refs.Add(new OrphanRef { Kind = kind, Text = Norm(s) }); };

            string[] runKeys =
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnceEx", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer\Run",
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon",
            };
            foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                    foreach (var path in runKeys)
                        try
                        {
                            using (var b = RegistryKey.OpenBaseKey(hive, view))
                            using (var k = b.OpenSubKey(path))
                                if (k != null) Values(k, 1, s => add("start-up entry", s));
                        }
                        catch { }

            var startup = new List<string> { Environment.GetFolderPath(Environment.SpecialFolder.Startup), Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup) };
            if (extraStartup != null) startup.AddRange(extraStartup);
            var links = new List<string[]>();
            foreach (var dir in startup.Where(d => !string.IsNullOrEmpty(d) && Directory.Exists(d)))
                foreach (var f in Files(dir, false, 2000))
                {
                    add("Startup folder", f);
                    string ext = System.IO.Path.GetExtension(f);
                    if (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase)) links.Add(new[] { f, "Startup folder shortcut" });
                    else if (ScriptExt.Contains(ext) || ext.Equals(".url", StringComparison.OrdinalIgnoreCase))
                        try { if (new FileInfo(f).Length < 256 * 1024) add("Startup folder script", File.ReadAllText(f)); } catch { }
                }
            // A program opened from Start or the desktop isn't a leftover either.
            foreach (var sf in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory })
            {
                string dir = Environment.GetFolderPath(sf);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    foreach (var f in Files(dir, true, 5000).Where(x => x.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)))
                        links.Add(new[] { f, "shortcut" });
            }
            foreach (var l in Shortcuts(links.Select(x => x[0]).ToList()))
                add(links.First(x => x[0] == l.Key)[1], l.Value);

            var r = Util.PS("Get-ScheduledTask | ForEach-Object { foreach ($a in @($_.Actions)) { if ($a -ne $null) { (([string]$a.Execute + ' ' + [string]$a.Arguments + ' ' + [string]$a.WorkingDirectory) -replace \"`r|`n\",' ').Trim() } } }", 120000);
            foreach (var line in r.Out.Split('\n')) add("scheduled task", line.Trim());

            try
            {
                using (var hk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var k = hk.OpenSubKey(@"SYSTEM\CurrentControlSet\Services"))
                    if (k != null)
                        foreach (string n in k.GetSubKeyNames())
                            try
                            {
                                using (var sk = k.OpenSubKey(n))
                                    if (sk != null) add("service", Convert.ToString(sk.GetValue("ImagePath")));
                                using (var pk = k.OpenSubKey(n + @"\Parameters"))
                                    if (pk != null) add("service", Convert.ToString(pk.GetValue("ServiceDll")));
                            }
                            catch { }
            }
            catch { }

            foreach (var o in Util.Wmi("SELECT ExecutablePath, CommandLine FROM Win32_Process"))
            {
                add("running program", Util.Prop(o, "ExecutablePath"));
                add("running program", Util.Prop(o, "CommandLine"));
            }
            return refs;
        }

        static void Values(RegistryKey k, int depth, Action<string> add)
        {
            foreach (var v in k.GetValueNames())
            {
                object o = k.GetValue(v);
                var many = o as string[];
                if (many != null) foreach (var s in many) add(s);
                else if (o is string) add((string)o);
            }
            if (depth > 0)
                foreach (var n in k.GetSubKeyNames())
                    try { using (var sk = k.OpenSubKey(n)) if (sk != null) Values(sk, depth - 1, add); } catch { }
        }

        internal static List<string> Files(string dir, bool deep, int max)
        {
            var list = new List<string>();
            var stack = new Stack<string>();
            stack.Push(dir);
            while (stack.Count > 0 && list.Count < max)
            {
                string d = stack.Pop();
                try { list.AddRange(Directory.GetFiles(d)); } catch { }
                if (deep) try { foreach (var s in Directory.GetDirectories(d)) stack.Push(s); } catch { }
            }
            return list;
        }

        // Each shortcut's target, arguments and working folder (read the way Explorer reads them).
        static Dictionary<string, string> Shortcuts(List<string> links)
        {
            return ReadLinks(links, get => "\"" + get("TargetPath") + "\" " + get("Arguments") + " \"" + get("WorkingDirectory") + "\"");
        }

        // Only where each shortcut points ("" for Store apps and other things that aren't a file).
        internal static Dictionary<string, string> Targets(List<string> links) { return ReadLinks(links, get => get("TargetPath")); }

        static Dictionary<string, string> ReadLinks(List<string> links, Func<Func<string, string>, string> pick)
        {
            var d = new Dictionary<string, string>();
            if (links.Count == 0) return d;
            try
            {
                Util.Sta(() =>
                {
                    Type t = Type.GetTypeFromProgID("WScript.Shell");
                    object sh = Activator.CreateInstance(t);
                    try
                    {
                        foreach (var lnk in links)
                            try
                            {
                                object sc = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
                                var st = sc.GetType();
                                Func<string, string> get = n => st.InvokeMember(n, System.Reflection.BindingFlags.GetProperty, null, sc, null) as string ?? "";
                                d[lnk] = pick(get);
                                Marshal.ReleaseComObject(sc);
                            }
                            catch { }
                    }
                    finally { Marshal.ReleaseComObject(sh); }
                });
            }
            catch (Exception ex) { Util.Log("Leftover folders: reading shortcuts failed: " + ex.Message); }
            return d;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetShortPathName(string path, StringBuilder shortPath, int size);

        // The part of a command that points into the folder (or at it), with what the command is, or null.
        public static string PointsInto(string dir, List<OrphanRef> refs, out string kind)
        {
            kind = null;
            var forms = new List<string> { Norm(dir).TrimEnd('\\') };
            try
            {
                var sb = new StringBuilder(1024);
                if (GetShortPathName(dir, sb, sb.Capacity) > 0)
                {
                    string sh = Norm(sb.ToString()).TrimEnd('\\');
                    if (sh != forms[0]) forms.Add(sh);   // C:\Users\me\AppData\Roaming\SLEEPL~1
                }
            }
            catch { }
            foreach (var r in refs)
                foreach (var f in forms)
                {
                    int at = Hit(r.Text, f);
                    if (at < 0) continue;
                    kind = r.Kind;
                    int end = r.Text.IndexOfAny(new[] { '"', '\'', '\r', '\n', '\t', '|', ';' }, at);
                    string piece = r.Text.Substring(at, (end < 0 ? r.Text.Length : end) - at);
                    return piece.Length > 160 ? piece.Substring(0, 160) + "…" : piece;
                }
            return null;
        }

        // Where the folder's path is in the text as a whole folder (not C:\…\Sleep inside C:\…\SleepListener), or -1.
        public static int Hit(string text, string dir)
        {
            for (int i = text.IndexOf(dir, StringComparison.Ordinal); i >= 0; i = text.IndexOf(dir, i + 1, StringComparison.Ordinal))
            {
                int end = i + dir.Length;
                if (end == text.Length) return i;
                char c = text[end];
                if (c == '\\' || c == '"' || c == '\'' || c == ' ' || c == ';' || c == ',' || c == '\r' || c == '\n' || c == '\t' || c == ')' || c == '|') return i;
            }
            return -1;
        }

        // Listed so the person knows about it, but not offered: scripts and no programs (something they may have set up
        // themselves), or a name that doesn't say what it belongs to.
        public static string Caution(string name, int scripts, int programFiles)
        {
            if (scripts > 0 && programFiles == 0) return "Holds scripts";
            if (Generic.IsMatch(name.Trim())) return "Name says nothing";
            return null;
        }

        public static string CautionTip(string caution)
        {
            return caution == "Holds scripts" ? "It holds scripts (Python, PowerShell, batch and the like) and no programs, so it may be something you set up yourself. It can't be ticked here: open it, and delete it yourself if you're sure."
                 : caution == "Name says nothing" ? "A name like this doesn't say what it belongs to, and it may hold your own files. It can't be ticked here: open it, and delete it yourself if you're sure."
                 : null;
        }

        // Store apps (Claude, WhatsApp and the like) own folders in AppData too, but aren't in the installed programs list.
        static List<InstalledProgram> StoreOwners()
        {
            var list = new List<InstalledProgram>();
            var r = Util.PS("Get-AppxPackage | Where-Object { -not $_.IsFramework -and -not $_.IsResourcePackage } | ForEach-Object { $_.Name + \"`t\" + $_.Publisher }", 60000);
            foreach (var line in r.Out.Split('\n'))
            {
                var f = line.TrimEnd('\r').Split('\t');
                if (f.Length < 2 || f[0].Length == 0) continue;
                var m = Regex.Match(f[1], @"(?:^|,\s*)O=(""[^""]*""|[^,]*)");
                if (!m.Success) m = Regex.Match(f[1], @"(?:^|,\s*)CN=(""[^""]*""|[^,]*)");
                list.Add(new InstalledProgram { Name = StoreApps.Friendly(f[0]), Publisher = m.Success ? m.Groups[1].Value.Trim('"') : "" });
            }
            return list;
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

        public static List<OrphanFolder> Find(List<InstalledProgram> progs, CancellationToken ct, OrphanScan scan = null)
        {
            var found = new List<OrphanFolder>();
            var inUse = InUse(progs);
            var owners = progs.Concat(StoreOwners()).ToList();
            var refs = References(scan != null ? scan.ExtraStartup : null);
            var cut = DateTime.UtcNow.AddDays(-QuietDays);
            var roots = scan != null && scan.OnlyExtra ? new List<string[]>() : Roots();
            if (scan != null) roots.AddRange(scan.ExtraRoots);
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
                        if (Owner(dir, inUse, owners) != null) continue;
                        string kind, piece = PointsInto(dir, refs, out kind);
                        if (piece != null)
                        {
                            if (scan != null && scan.Kept != null) scan.Kept.Add(dir + "  <=  " + kind + ": " + piece);
                            continue;
                        }
                        DateTime newest = Directory.GetLastWriteTimeUtc(dir);
                        long bytes = 0; int files = 0, scripts = 0, programFiles = 0; bool recent = false;
                        var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        Fs.Walk(dir, (d, n, size, w) =>
                        {
                            bytes += size; files++;
                            string ext = System.IO.Path.GetExtension(n);
                            if (ScriptExt.Contains(ext)) scripts++; else if (ProgramExt.Contains(ext)) programFiles++;
                            if (w > newest) newest = w;
                            if (w > cut) { recent = true; stop.Cancel(); }
                        },
                        (d, w) => { if (w > newest) newest = w; if (w > cut) { recent = true; stop.Cancel(); } return true; }, stop.Token);
                        if (recent || newest > cut || ct.IsCancellationRequested) continue;
                        found.Add(new OrphanFolder
                        {
                            Path = dir, Where = root[1], Bytes = bytes, Files = files, Changed = newest.ToLocalTime(),
                            Why = files == 0 ? "Empty folder" : "No program matches it",
                            Caution = files == 0 ? null : Caution(System.IO.Path.GetFileName(dir), scripts, programFiles),
                        });
                    }
                    catch (Exception ex) { Util.Log("Leftover folders: " + dir + ": " + ex.Message); }
                }
            }
            return found.OrderBy(f => f.Caution != null).ThenByDescending(f => f.Bytes).ToList();
        }
    }
}
