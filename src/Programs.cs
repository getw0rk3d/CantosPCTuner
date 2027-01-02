using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace PCTuner
{
    class InstalledProgram
    {
        public string Name, Publisher, Version, InstallLocation, UninstallString, QuietUninstallString, DisplayIcon, RegPath, Kind;
        public RegistryHive Hive;
        public string SubPath;
        public DateTime? Installed;
        public DateTime? KeyTime;   // when its uninstall entry was last written (install or update), to the second
        public long SizeBytes = -1;
        public bool Msi;
        public DateTime? LastOpened;   // when Windows last saw it opened (LastUse); null = no record
        public int Opens;
        public bool StartsItself;
        public bool Launcher;          // a game Steam, Epic, Battle.net… opens: Windows doesn't record its use
        public string PlayedIn;        // "Steam" or "Battle.net" when LastOpened is that launcher's own record of the last play
    }

    class Leftover
    {
        public string Kind, Path, Why;
        public long Bytes = -1;
        public bool Checked;
        public RegistryHive Hive;
        public string SubPath, ValueName;
    }

    static class Programs
    {
        const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

        public static List<InstalledProgram> List()
        {
            var list = new List<InstalledProgram>();
            Read(list, RegistryHive.LocalMachine, RegistryView.Registry64, UninstallKey, "64-bit");
            Read(list, RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", "32-bit");
            Read(list, RegistryHive.CurrentUser, RegistryView.Registry64, UninstallKey, "Your account");
            return list
                .GroupBy(p => (p.Name + "|" + p.Version).ToLowerInvariant())
                .Select(g => g.First())
                .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        static void Read(List<InstalledProgram> list, RegistryHive hive, RegistryView view, string fullSub, string kind)
        {
            try
            {
                using (var b = RegistryKey.OpenBaseKey(hive, view))
                using (var un = b.OpenSubKey(UninstallKey))
                {
                    if (un == null) return;
                    foreach (string sub in un.GetSubKeyNames())
                    {
                        try
                        {
                            using (var k = un.OpenSubKey(sub))
                            {
                                if (k == null) continue;
                                string name = Util.RegStr(k, "DisplayName");
                                if (string.IsNullOrWhiteSpace(name)) continue;
                                object sc = k.GetValue("SystemComponent");
                                if (sc is int && (int)sc == 1) continue;
                                if (!string.IsNullOrEmpty(Util.RegStr(k, "ParentKeyName"))) continue;
                                string rt = Util.RegStr(k, "ReleaseType") ?? "";
                                if (rt.IndexOf("Update", StringComparison.OrdinalIgnoreCase) >= 0 || rt == "Hotfix") continue;
                                var p = new InstalledProgram
                                {
                                    Name = name.Trim(),
                                    Publisher = (Util.RegStr(k, "Publisher") ?? "").Trim(),
                                    Version = (Util.RegStr(k, "DisplayVersion") ?? "").Trim(),
                                    InstallLocation = (Util.RegStr(k, "InstallLocation") ?? "").Trim().Trim('"'),
                                    UninstallString = Util.RegStr(k, "UninstallString"),
                                    QuietUninstallString = Util.RegStr(k, "QuietUninstallString"),
                                    DisplayIcon = Util.RegStr(k, "DisplayIcon"),
                                    Hive = hive, Kind = kind,
                                    SubPath = fullSub + "\\" + sub,
                                    RegPath = (hive == RegistryHive.LocalMachine ? "HKLM\\" : "HKCU\\") + fullSub + "\\" + sub
                                };
                                object es = k.GetValue("EstimatedSize");
                                if (es is int) p.SizeBytes = (long)(uint)(int)es * 1024;
                                string d = Util.RegStr(k, "InstallDate");
                                DateTime dt;
                                if (d != null && DateTime.TryParseExact(d.Trim(), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) p.Installed = dt;
                                p.KeyTime = KeyWritten(k);
                                if (!p.Installed.HasValue && p.KeyTime.HasValue) p.Installed = p.KeyTime.Value.Date;
                                object wi = k.GetValue("WindowsInstaller");
                                p.Msi = (wi is int && (int)wi == 1) || (p.UninstallString ?? "").IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0;
                                list.Add(p);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        [System.Runtime.InteropServices.DllImport("advapi32.dll")]
        static extern int RegQueryInfoKey(Microsoft.Win32.SafeHandles.SafeRegistryHandle key, IntPtr cls, IntPtr clsLen, IntPtr reserved, IntPtr subKeys, IntPtr maxSubKeyLen,
                                          IntPtr maxClassLen, IntPtr values, IntPtr maxValueNameLen, IntPtr maxValueLen, IntPtr securityDescriptor, out long lastWrite);

        static DateTime? KeyWritten(RegistryKey k)
        {
            try { long t; return RegQueryInfoKey(k.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out t) == 0 && t > 0 ? DateTime.FromFileTimeUtc(t).ToLocalTime() : (DateTime?)null; }
            catch { return null; }
        }

        // Programs from other makers set up within 20 minutes of this one: installers sometimes add extras ("bundleware").
        // More than 8 means a new PC being set up, so nothing is said.
        public static List<InstalledProgram> Together(InstalledProgram p, IEnumerable<InstalledProgram> all)
        {
            var l = new List<InstalledProgram>();
            if (!p.KeyTime.HasValue) return l;
            foreach (var o in all)
            {
                if (o == p || !o.KeyTime.HasValue || Math.Abs((o.KeyTime.Value - p.KeyTime.Value).TotalMinutes) > 20) continue;
                if (p.Installed.HasValue && o.Installed.HasValue && p.Installed.Value.Date != o.Installed.Value.Date) continue;   // one was only updated then
                if (Maker(o.Publisher) == Maker(p.Publisher) && Maker(p.Publisher).Length > 0) continue;
                l.Add(o);
            }
            return l.Count > 8 ? new List<InstalledProgram>() : l;
        }

        // "NVIDIA Corporation" and "NVIDIA" are one maker.
        static string Maker(string publisher)
        {
            string s = Regex.Replace((publisher ?? "").ToLowerInvariant(), @"[,.]|\b(inc|llc|ltd|corp|corporation|co|gmbh|limited|software|technologies|s\.?a)\b", " ");
            var w = s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return w.Length == 0 ? "" : w[0];
        }

        public static bool StillInstalled(InstalledProgram p)
        {
            return Util.KeyExists(p.Hive, RegistryView.Registry64, p.SubPath);
        }

        public static Process StartUninstall(InstalledProgram p)
        {
            string cmd = p.UninstallString;
            if (string.IsNullOrWhiteSpace(cmd)) throw new InvalidOperationException(L.F("{0} has no uninstaller registered.", p.Name));
            string exe, args;
            Util.SplitCommand(Environment.ExpandEnvironmentVariables(cmd), out exe, out args);
            if (Path.GetFileName(exe).Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase) || exe.Equals("msiexec", StringComparison.OrdinalIgnoreCase))
                args = Regex.Replace(args, @"/I\s*\{", "/X{", RegexOptions.IgnoreCase);
            Util.Log("Uninstall " + p.Name + ": " + exe + " " + args);
            return Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true });
        }

        // How a program is removed in a batch: "quiet" (its own silent command), "msi" (Windows Installer, no windows),
        // "inno" (Inno Setup's silent switches), "manual" (its uninstaller opens for the user) or null (none registered).
        public static string UninstallCommand(InstalledProgram p, out string exe, out string args)
        {
            exe = args = null;
            if (!string.IsNullOrWhiteSpace(p.QuietUninstallString))
            {
                Util.SplitCommand(Environment.ExpandEnvironmentVariables(p.QuietUninstallString), out exe, out args);
                return "quiet";
            }
            string u = p.UninstallString;
            if (string.IsNullOrWhiteSpace(u)) return null;
            Util.SplitCommand(Environment.ExpandEnvironmentVariables(u), out exe, out args);
            string file = "";
            try { file = Path.GetFileName(exe); } catch { }
            bool msi = file.Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase) || file.Equals("msiexec", StringComparison.OrdinalIgnoreCase);
            var guid = Regex.Match(u, @"\{[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\}");
            if (msi && guid.Success)
            {
                // Without administrator rights /qn can't ask for them; /passive shows a progress bar and can.
                exe = Util.Sys("msiexec.exe"); args = "/x " + guid.Value + (Util.IsAdmin ? " /qn" : " /passive") + " /norestart";
                return "msi";
            }
            if (Regex.IsMatch(file, @"^unins\d{3}\.exe$", RegexOptions.IgnoreCase))
            {
                args = (args + " /VERYSILENT /SUPPRESSMSGBOXES /NORESTART").Trim();
                return "inno";
            }
            if (msi) args = Regex.Replace(args, @"/I\s*\{", "/X{", RegexOptions.IgnoreCase);
            return "manual";
        }

        // Runs one uninstall from a batch and waits for it. Returns null when it ran (check StillInstalled), or what went wrong.
        public static string RunUninstall(InstalledProgram p, string kind, string exe, string args, int quietMinutes = 20)
        {
            Util.Log("Uninstall (" + kind + ") " + p.Name + ": " + exe + " " + args);
            Process proc;
            bool quiet = kind != "manual";
            try { proc = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true, WindowStyle = quiet ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal }); }
            catch (Exception ex) { return ex.Message; }
            if (proc != null)
            {
                if (!quiet) proc.WaitForExit();
                else if (!proc.WaitForExit(quietMinutes * 60000)) return L.F("still running after {0} minutes", quietMinutes);
                int code = 0;
                try { code = proc.ExitCode; } catch { }
                if (quiet && code != 0 && code != 3010 && code != 1641 && code != 1605 && StillInstalled(p))
                    return code == 1618 ? L.T("another install is running; try again when it's finished") : L.F("it stopped with error {0}", code);
            }
            // Many uninstallers hand over to a copy of themselves and return at once: give it time to finish.
            for (int i = 0; i < (quiet ? 60 : 3) && StillInstalled(p); i++) Thread.Sleep(2000);
            return null;
        }

        // ---------- Leftovers ----------

        static readonly HashSet<string> Generic = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "microsoft", "microsoft corporation", "windows", "common files", "intel", "intel corporation", "nvidia", "nvidia corporation",
            "amd", "advanced micro devices", "google", "google llc", "packages", "temp", "tmp", "programs", "apps", "app", "data", "cache",
            "logs", "log", "update", "updater", "updates", "installer", "installers", "setup", "system", "system32", "drivers", "users", "public", "default",
            "program files", "games", "software", "tools", "x64", "x86", "bin", "classes", "policies", "wow6432node", "clients", "config",
            "crashpad", "local", "roaming", "locallow", "settings", "the", "inc", "llc", "ltd", "corporation", "unknown", "application data",
            "start menu", "desktop", "documents", "downloads", "registeredapplications", "runtime", "runtimes", "redistributable", "sdk", "driver",
            "service", "services", "plugins", "plugin", "lib", "library", "shared", "user data", "profiles", "package cache"
        };

        static bool Ok(string n)
        {
            return !string.IsNullOrWhiteSpace(n) && n.Trim().Length >= 3 && !Generic.Contains(n.Trim()) && n.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        }

        public static string CleanName(string name)
        {
            string s = name ?? "";
            s = Regex.Replace(s, @"\((x64|x86|64-bit|32-bit|64 bit|32 bit|user|machine|amd64|arm64)\)", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\s+-?\s*v?\d+(\.\d+)+.*$", "");
            s = Regex.Replace(s, @"\s+\(\s*\)", "");
            return s.Trim(' ', '-', '_', '.');
        }

        static string CleanPublisher(string p)
        {
            if (string.IsNullOrWhiteSpace(p)) return null;
            string s = Regex.Replace(p, @"[,.]?\s*(Inc\.?|LLC|L\.L\.C\.|Ltd\.?|Limited|Corporation|Corp\.?|GmbH|Co\.,?\s*Ltd\.?|S\.A\.|AB|AG|B\.V\.|Pty\.?|International)\s*$", "", RegexOptions.IgnoreCase);
            return s.Trim(' ', ',', '.');
        }

        public static string ValidLocation(string loc)
        {
            if (string.IsNullOrWhiteSpace(loc)) return null;
            try
            {
                string p = Path.GetFullPath(Environment.ExpandEnvironmentVariables(loc.Trim().Trim('"'))).TrimEnd('\\');
                if (p.Length < 8 || !Directory.Exists(p) || Fs.IsProtected(p)) return null;
                return p;
            }
            catch { return null; }
        }

        // Folder of the program's own uninstaller or icon, when InstallLocation is empty.
        static readonly HashSet<string> SubDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "bin", "64bit", "32bit", "x64", "x86", "bin64", "bin32", "win64", "win32", "uninstall", "uninst", "_uninstall", "app" };

        internal static string GuessLocation(InstalledProgram p)
        {
            // The uninstaller usually sits in the top folder; the icon is often deeper (bin\64bit).
            foreach (var src in new[] { p.UninstallString, p.DisplayIcon })
            {
                if (string.IsNullOrWhiteSpace(src)) continue;
                string exe = Util.ExeFromCommand(src.Split(',')[0]);
                if (string.IsNullOrEmpty(exe) || Path.GetFileName(exe).Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    string dir = Path.GetDirectoryName(exe);
                    while (dir != null && SubDirs.Contains(Path.GetFileName(dir))) dir = Path.GetDirectoryName(dir);
                    if (dir == null) continue;
                    string leaf = Path.GetFileName(dir);
                    // Skip shared folders such as "Package Cache" or "Installer".
                    if (!Ok(leaf) || dir.IndexOf("Package Cache", StringComparison.OrdinalIgnoreCase) >= 0 || dir.IndexOf(@"\Installer", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    string v = ValidLocation(dir);
                    if (v != null) return v;
                }
                catch { }
            }
            return null;
        }

        // "Node.js" is installed as "nodejs", "OBS Studio" as "obs-studio" and so on.
        static IEnumerable<string> Variants(string n)
        {
            yield return n;
            foreach (var v in new[] { n.Replace(".", ""), n.Replace(" ", ""), n.Replace(" ", "-"), n.Replace(" ", "_"), n.Replace(".", "").Replace(" ", "") })
                if (v != n && v.Length >= 4) yield return v;
        }

        static bool OnlyChild(string dir, string child)
        {
            try
            {
                if (Directory.GetFiles(dir).Length > 0) return false;
                var subs = Directory.GetDirectories(dir);
                return subs.Length == 1 && Path.GetFileName(subs[0]).Equals(child, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        static bool KeyOnlyChild(RegistryHive hive, string path, string child)
        {
            try
            {
                using (var b = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (var k = b.OpenSubKey(path))
                {
                    if (k == null) return false;
                    var subs = k.GetSubKeyNames();
                    return k.ValueCount == 0 && subs.Length == 1 && subs[0].Equals(child, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        }

        static IEnumerable<string> Files(string dir, string pattern, bool recursive)
        {
            try { return Directory.EnumerateFiles(dir, pattern, recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly).ToList(); }
            catch { return new string[0]; }
        }

        internal static string ShortcutTarget(string lnk)
        {
            try { var i = Lnk.Read(lnk); return i == null ? null : i.Target; } catch (Exception ex) { Util.Log("A shortcut couldn't be read: " + ex.Message); return null; }
        }

        internal static bool Under(string path, string folder)
        {
            return path != null && folder != null && path.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        public static List<Leftover> FindLeftovers(InstalledProgram p, bool includeUninstallKey, List<InstalledProgram> all, CancellationToken ct)
        {
            var found = new List<Leftover>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<Leftover> add = l => { if (seen.Add(l.Kind + "|" + l.Path)) found.Add(l); };

            string loc = ValidLocation(p.InstallLocation) ?? GuessLocation(p);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string clean = CleanName(p.Name);
            if (Ok(clean)) names.Add(clean);
            var pubs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string pub = CleanPublisher(p.Publisher);
            if (!string.IsNullOrEmpty(pub))
            {
                pubs.Add(pub);
                string first = pub.Split(' ')[0];
                if (first.Length >= 3) pubs.Add(first);
            }
            foreach (var pb in pubs.ToList())
                if (clean.StartsWith(pb + " ", StringComparison.OrdinalIgnoreCase))
                {
                    string rest = clean.Substring(pb.Length + 1).Trim();
                    if (Ok(rest)) names.Add(rest);
                }
            foreach (var n in names.ToList()) foreach (var v in Variants(n)) if (Ok(v)) names.Add(v);
            if (loc != null && Ok(Path.GetFileName(loc))) names.Add(Path.GetFileName(loc));
            pubs.RemoveWhere(x => !Ok(x));
            // "Python 3.14" or "Visual C++ 2013": other versions often share folders and keys named after the product.
            bool versioned = Regex.IsMatch(p.Name, @"\d+\.\d+") || Regex.IsMatch(p.Name, @"\b(19|20)\d\d\b");

            // Other programs' folders must not be swept up with this one.
            var others = all.Where(o => o != p)
                .Select(o => ValidLocation(o.InstallLocation))
                .Where(o => o != null && (loc == null || !o.Equals(loc, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            Func<string, bool> holdsOther = f => others.Any(o => o.Equals(f, StringComparison.OrdinalIgnoreCase) || Under(o, f));

            // byName: matched only by its name, so it might belong to something else too.
            Action<string, string, bool> tryFolder = (path, why, byName) =>
            {
                if (!Directory.Exists(path) || Fs.IsProtected(path) || Fs.IsLink(path)) return;
                string warn = null;
                if (holdsOther(path)) warn = "ANOTHER INSTALLED PROGRAM IS INSIDE";
                else if (byName && loc != null && Under(loc, path) && !OnlyChild(path, Path.GetFileName(loc))) warn = "holds the install folder AND other things — check it first";
                else if (byName && versioned) warn = "may be shared with other versions — check it first";
                add(new Leftover { Kind = "Folder", Path = path, Why = warn == null ? why : L.F("{0} — {1} (left unticked)", why, warn), Checked = warn == null });
            };

            if (loc != null) tryFolder(loc, "Install folder", false);

            var roots = new List<string>
            {
                Util.PF, Util.PF86, Path.Combine(Util.PF, "Common Files"), Path.Combine(Util.PF86, "Common Files"),
                Util.PD, Util.R, Util.L, Util.L + "Low", Path.Combine(Util.L, "Programs"),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                Environment.GetFolderPath(Environment.SpecialFolder.Programs)
            };
            foreach (var root in roots.Where(r => !string.IsNullOrEmpty(r)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (ct.IsCancellationRequested) break;
                if (!Directory.Exists(root)) continue;
                foreach (var n in names)
                {
                    tryFolder(Path.Combine(root, n), L.F("Folder named \"{0}\"", n), true);
                    foreach (var pb in pubs)
                    {
                        string pd = Path.Combine(root, pb);
                        if (!Directory.Exists(Path.Combine(pd, n))) continue;
                        if (OnlyChild(pd, n)) tryFolder(pd, "Maker's folder (holds only this program)", false);
                        else tryFolder(Path.Combine(pd, n), pb + "\\" + n, true);
                    }
                }
            }

            // Registry
            foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            {
                var softs = hive == RegistryHive.LocalMachine ? new[] { "SOFTWARE", @"SOFTWARE\WOW6432Node" } : new[] { "SOFTWARE" };
                foreach (var soft in softs)
                    foreach (var n in names)
                    {
                        TryKey(add, hive, soft + "\\" + n, L.F("Settings key \"{0}\"", n), versioned);
                        foreach (var pb in pubs)
                        {
                            string pk = soft + "\\" + pb;
                            if (!Util.KeyExists(hive, RegistryView.Registry64, pk + "\\" + n)) continue;
                            if (KeyOnlyChild(hive, pk, n)) TryKey(add, hive, pk, "Maker's key (holds only this program)", false);
                            else TryKey(add, hive, pk + "\\" + n, L.F("Settings key {0}\\{1}", pb, n), versioned);
                        }
                    }
            }
            if (includeUninstallKey && Util.KeyExists(p.Hive, RegistryView.Registry64, p.SubPath))
                add(new Leftover { Kind = "Registry", Path = p.RegPath, Hive = p.Hive, SubPath = p.SubPath, Why = "Entry in the installed programs list", Checked = true });

            if (loc != null)
            {
                // Services that run from the install folder
                try
                {
                    using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                    using (var svcs = b.OpenSubKey(@"SYSTEM\CurrentControlSet\Services"))
                        if (svcs != null)
                            foreach (var s in svcs.GetSubKeyNames())
                                using (var k = svcs.OpenSubKey(s))
                                {
                                    if (k == null) continue;
                                    string img = Util.ExeFromCommand(Util.RegStr(k, "ImagePath"));
                                    if (Under(img, loc)) add(new Leftover { Kind = "Service", Path = s, Why = img, Checked = true });
                                }
                }
                catch { }

                // Start-up entries
                foreach (var spot in new[] {
                    Tuple.Create(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"),
                    Tuple.Create(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"),
                    Tuple.Create(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run") })
                {
                    try
                    {
                        using (var b = RegistryKey.OpenBaseKey(spot.Item1, RegistryView.Registry64))
                        using (var k = b.OpenSubKey(spot.Item2))
                            if (k != null)
                                foreach (var v in k.GetValueNames())
                                {
                                    string exe = Util.ExeFromCommand(Util.RegStr(k, v));
                                    if (Under(exe, loc))
                                        add(new Leftover { Kind = "Startup", Path = (spot.Item1 == RegistryHive.LocalMachine ? "HKLM\\" : "HKCU\\") + spot.Item2 + " : " + v, Why = exe, Checked = true, Hive = spot.Item1, SubPath = spot.Item2, ValueName = v });
                                }
                    }
                    catch { }
                }

                // Scheduled tasks that start something from the install folder
                string tasks = Util.Sys("Tasks");
                foreach (var f in Files(tasks, "*", true))
                {
                    try
                    {
                        if (new FileInfo(f).Length > 200000) continue;
                        string xml = File.ReadAllText(f);
                        if (xml.IndexOf(loc + "\\", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        string rel = f.Substring(tasks.Length);
                        if (rel.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase)) continue;
                        add(new Leftover { Kind = "Task", Path = rel, Why = "Scheduled task that runs from the install folder", Checked = true });
                    }
                    catch { }
                }
            }

            // Shortcuts
            var lnkDirs = new[] {
                Tuple.Create(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), true),
                Tuple.Create(Environment.GetFolderPath(Environment.SpecialFolder.Programs), true),
                Tuple.Create(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), false),
                Tuple.Create(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), false),
                Tuple.Create(Path.Combine(Util.R, @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar"), false) };
            var folders = found.Where(x => x.Kind == "Folder").Select(x => x.Path).ToList();
            foreach (var ld in lnkDirs)
            {
                if (string.IsNullOrEmpty(ld.Item1) || !Directory.Exists(ld.Item1)) continue;
                foreach (var lnk in Files(ld.Item1, "*.lnk", ld.Item2))
                {
                    if (folders.Any(f => Under(lnk, f))) continue;
                    bool byName = names.Contains(Path.GetFileNameWithoutExtension(lnk)) || Path.GetFileNameWithoutExtension(lnk).Equals(p.Name, StringComparison.OrdinalIgnoreCase);
                    string target = loc != null || byName ? ShortcutTarget(lnk) : null;
                    bool byTarget = loc != null && Under(target, loc);
                    if (byTarget || (byName && (target == null || !File.Exists(target) || (loc != null && Under(target, loc)))))
                        add(new Leftover { Kind = "Shortcut", Path = lnk, Why = string.IsNullOrEmpty(target) ? "Shortcut named like the program" : L.F("Points to {0}", target), Checked = true });
                }
            }

            foreach (var l in found.Where(x => x.Kind == "Folder")) l.Bytes = Fs.DirSize(l.Path, ct);
            foreach (var l in found.Where(x => x.Kind == "Shortcut")) { try { l.Bytes = new FileInfo(l.Path).Length; } catch { } }
            return found;
        }

        static void TryKey(Action<Leftover> add, RegistryHive hive, string path, string why, bool shared)
        {
            if (!Util.KeyExists(hive, RegistryView.Registry64, path)) return;
            string last = path.Substring(path.LastIndexOf('\\') + 1);
            if (!Ok(last)) return;
            add(new Leftover
            {
                Kind = "Registry", Path = (hive == RegistryHive.LocalMachine ? "HKLM\\" : "HKCU\\") + path, Hive = hive, SubPath = path,
                Why = shared ? L.F("{0} — may be shared with other versions (left unticked)", why) : why, Checked = !shared
            });
        }

        public static List<Tuple<int, string>> ProcessesIn(IEnumerable<string> folders)
        {
            var list = new List<Tuple<int, string>>();
            var fs = folders.ToList();
            if (fs.Count == 0) return list;
            foreach (var o in Util.Wmi("SELECT ProcessId, ExecutablePath FROM Win32_Process"))
            {
                string ep = Util.Prop(o, "ExecutablePath");
                if (ep != null && fs.Any(f => Under(ep, f))) list.Add(Tuple.Create(Convert.ToInt32(o["ProcessId"]), ep));
            }
            return list;
        }

        public static void Kill(IEnumerable<Tuple<int, string>> procs)
        {
            foreach (var p in procs)
            {
                try { using (var pr = Process.GetProcessById(p.Item1)) { pr.Kill(); pr.WaitForExit(5000); } }
                catch { }
            }
        }

        // Returns the folder with the registry backups.
        public static string RemoveLeftovers(List<Leftover> items, Action<string> log, Held.Outcome moved)
        {
            string backup = History.NewBackupFolder();
            int regN = 0;

            foreach (var it in items.Where(i => i.Kind == "Service"))
            {
                Util.Run(Util.Sys("sc.exe"), "stop \"" + it.Path + "\"", 30000);
                var r = Util.Run(Util.Sys("sc.exe"), "delete \"" + it.Path + "\"", 30000);
                log(L.F(r.Code == 0 ? "Removed service {0}" : "Could not remove service {0}", it.Path));
            }
            foreach (var it in items.Where(i => i.Kind == "Task"))
            {
                var r = Util.Run(Util.Sys("schtasks.exe"), "/Delete /TN \"" + it.Path + "\" /F", 30000);
                log(L.F(r.Code == 0 ? "Removed scheduled task {0}" : "Could not remove scheduled task {0}", it.Path));
            }
            foreach (var it in items.Where(i => i.Kind == "Startup"))
            {
                try
                {
                    using (var b = RegistryKey.OpenBaseKey(it.Hive, RegistryView.Registry64))
                    using (var k = b.OpenSubKey(it.SubPath, true))
                    {
                        if (k != null)
                        {
                            string val = Util.RegStr(k, it.ValueName);
                            File.AppendAllText(Path.Combine(backup, "startup.txt"), it.Path + " = " + val + Environment.NewLine);
                            // A .reg copy too, so History's Undo puts the entry back.
                            if (val != null && (it.Hive == RegistryHive.CurrentUser || it.Hive == RegistryHive.LocalMachine))
                            {
                                Func<string, string> esc = x => x.Replace("\\", "\\\\").Replace("\"", "\\\"");
                                File.WriteAllText(Path.Combine(backup, "startup" + (++regN) + ".reg"),
                                    "Windows Registry Editor Version 5.00\r\n\r\n[" + (it.Hive == RegistryHive.CurrentUser ? "HKEY_CURRENT_USER" : "HKEY_LOCAL_MACHINE") + "\\" + it.SubPath + "]\r\n\"" +
                                    esc(it.ValueName) + "\"=\"" + esc(val) + "\"\r\n", System.Text.Encoding.Unicode);
                            }
                            k.DeleteValue(it.ValueName, false);
                        }
                    }
                    log(L.F("Removed start-up entry {0}", it.ValueName));
                }
                catch (Exception ex) { log(L.F("Could not remove start-up entry {0}: {1}", it.ValueName, ex.Message)); }
            }
            foreach (var it in items.Where(i => i.Kind == "Folder" || i.Kind == "Shortcut" || i.Kind == "File"))
                log(RemovePath(it.Path, moved));
            foreach (var it in items.Where(i => i.Kind == "Registry"))
            {
                try
                {
                    string file = Path.Combine(backup, "registry" + (++regN) + ".reg");
                    if (!Util.KeyExists(it.Hive, RegistryView.Registry64, it.SubPath)) { log(L.F("Already gone: {0}", it.Path)); continue; }   // it was inside another one
                    if (!History.Backup(it.Path, file)) { moved.Failed++; log(L.F("Skipped {0}: it couldn't be backed up first.", it.Path)); continue; }
                    using (var b = RegistryKey.OpenBaseKey(it.Hive, RegistryView.Registry64))
                        b.DeleteSubKeyTree(it.SubPath, false);
                    log(L.F("Removed registry key {0} (backup: {1})", it.Path, file));
                }
                catch (Exception ex) { log(L.F("Could not remove registry key {0}: {1}", it.Path, ex.Message)); }
            }
            foreach (var it in items) Util.Log("Leftover removed: " + it.Kind + " " + it.Path);
            log(L.F("Backups of removed registry keys are in {0}", backup));
            return backup;
        }

        // Moved aside for 30 days (Held); to the Recycle Bin when it's on another drive or can't be moved aside.
        public static string RemovePath(string path, Held.Outcome moved)
        {
            if (Fs.IsProtected(path)) return L.F("Skipped (protected system location): {0}", path);
            if (!File.Exists(path) && !Directory.Exists(path)) return L.F("Already gone: {0}", path);
            string why, id = Held.Keep(path, out why);
            if (id != null) { moved.Ids.Add(id); return L.F("Removed (kept for {0} days): {1}", Held.KeepDays, path); }
            if (Fs.ToRecycleBin(path)) { moved.Binned++; return L.F("Moved to Recycle Bin: {0}", path); }
            if (Directory.Exists(path))
            {
                Util.TakeOver(path, 600000);
                id = Held.Keep(path, out why);
                if (id != null) { moved.Ids.Add(id); return L.F("Removed (kept for {0} days): {1}", Held.KeepDays, path); }
                if (Fs.ToRecycleBin(path)) { moved.Binned++; return L.F("Moved to Recycle Bin (after taking ownership): {0}", path); }
            }
            moved.Failed++;
            int n = Fs.DeleteAtRestart(path);
            return n > 0 ? L.F("In use — {0} items will be deleted at the next restart: {1}", n, path) : L.F("Could not remove: {0}", path);
        }
    }

    // ---------- App updates (winget) ----------

    // Skip: why this isn't a real update (null when it is): the app updates itself, its file is already newer, or you skipped it.
    // SkipKind: "self", "file", "cant" (winget failed on it before) or "user".
    class AppUpdate { public string Name, Id, Version, Available, Source, Skip, SkipKind; }

    static class Winget
    {
        public static bool Available()
        {
            var r = Util.Run("winget.exe", "--version", 20000);
            return r.Code == 0;
        }

        public static List<AppUpdate> ListUpdates()
        {
            if (!Net.Online()) throw new InvalidOperationException(L.F("{0}: app updates need internet.", Net.NoInternet));
            var r = Util.Run("winget.exe", "upgrade --include-unknown --accept-source-agreements --disable-interactivity", 300000, new UTF8Encoding(false));
            if (r.Code == -1 && r.Out.Length == 0) throw new InvalidOperationException(L.F("winget is not available ({0}). Install \"App Installer\" from the Microsoft Store.", r.Err));
            var all = Parse(r.Out);
            List<InstalledProgram> progs;
            try { progs = Programs.List(); } catch { progs = new List<InstalledProgram>(); }
            Classify(all, progs, LoadSkips());
            LastSkipped = all.Where(u => u.Skip != null).ToList();
            return all.Where(u => u.Skip == null).ToList();
        }

        // ---- Updates winget lists but can't really do ----
        // winget compares the version in Windows' list of programs with its own. Some apps update themselves and never
        // change that number (Epic Online Services says 2.8.1 while its files are 5.8.1), and some match a different
        // package of the same name (the per-user Epic Games Launcher), so winget keeps offering an update that fails.

        // The updates the last check left out, with the reason in Skip.
        public static List<AppUpdate> LastSkipped = new List<AppUpdate>();

        // Apps known to update themselves, where winget's update fails or is a different product. Value: what keeps it current.
        static readonly Dictionary<string, string> SelfUpdating = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "EpicGames.EpicGamesLauncher", "" }, { "EpicGames.EpicOnlineServices", "Epic Games Launcher" },
        };

        // winget's codes for "this update can't be done this way": no applicable update (0x8A15002B),
        // no uninstall information (0x8A15002F), the old version's uninstall failed (0x8A150030).
        static readonly int[] CantCodes = { -1978335189, -1978335185, -1978335184 };

        public static string SkipFile { get { return Path.Combine(Util.AppDir, "skipped-updates.txt"); } }

        // One line per skip: kind TAB id TAB version. "cant" is keyed on the version you have (it fails until that changes),
        // "user" on the version you skipped (a newer one shows again).
        public static List<string[]> LoadSkips()
        {
            var l = new List<string[]>();
            try { if (File.Exists(SkipFile)) foreach (var line in File.ReadAllLines(SkipFile)) { var p = line.Split('\t'); if (p.Length >= 3) l.Add(p); } } catch { }
            return l;
        }

        static void SaveSkips(List<string[]> l)
        {
            try { Directory.CreateDirectory(Util.AppDir); File.WriteAllLines(SkipFile, l.Select(p => string.Join("\t", p)).ToArray()); } catch { }
        }

        public static void Classify(List<AppUpdate> list, List<InstalledProgram> progs, List<string[]> skips)
        {
            foreach (var u in list)
            {
                u.Skip = null; u.SkipKind = null;
                string by;
                if (SelfUpdating.TryGetValue(u.Id ?? "", out by)) { u.SkipKind = "self"; u.Skip = by.Length == 0 ? L.T("It updates itself") : L.F("{0} keeps it up to date", by); continue; }
                if (skips.Any(p => p[0] == "cant" && p[1].Equals(u.Id, StringComparison.OrdinalIgnoreCase) && p[2] == u.Version)) { u.SkipKind = "cant"; u.Skip = L.T("winget couldn't update it last time; it likely updates itself"); continue; }
                if (skips.Any(p => p[0] == "user" && p[1].Equals(u.Id, StringComparison.OrdinalIgnoreCase) && p[2] == u.Available)) { u.SkipKind = "user"; u.Skip = L.T("You skipped this version"); continue; }
                string fv = FileVersion(u, progs);
                if (fv != null) { u.SkipKind = "file"; u.Skip = L.F("Already up to date: its program file is version {0}", fv); }
            }
        }

        // When Windows' list of programs has an old number but the program's own file is newer than it and at least the
        // version winget offers, the update is already there. Returns the file's version then, otherwise null.
        static string FileVersion(AppUpdate u, List<InstalledProgram> progs)
        {
            Version have = Ver(u.Version), avail = Ver(u.Available);
            if (have == null || avail == null) return null;
            foreach (var p in progs.Where(p => SameText(p.Name, u.Name) && SameText(p.Version, u.Version)))
            {
                string exe = IconExe(p.DisplayIcon);
                if (exe == null) continue;
                try
                {
                    var fi = FileVersionInfo.GetVersionInfo(exe);
                    Version f = Ver(fi.ProductVersion) ?? Ver(fi.FileVersion);
                    if (f != null && f > have && f >= avail) return f.ToString();
                }
                catch { }
            }
            return null;
        }

        // winget cuts long names and versions with "…".
        static bool SameText(string full, string shown)
        {
            if (full == null || shown == null) return false;
            if (shown.EndsWith("…")) return full.StartsWith(shown.TrimEnd('…'), StringComparison.OrdinalIgnoreCase);
            return full.Trim().Equals(shown.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        internal static string IconExe(string icon)
        {
            if (string.IsNullOrWhiteSpace(icon)) return null;
            string s = icon.Trim();
            int c = s.LastIndexOf(',');
            if (c > 0 && Regex.IsMatch(s.Substring(c + 1).Trim(), @"^-?\d+$")) s = s.Substring(0, c);
            s = Environment.ExpandEnvironmentVariables(s.Trim().Trim('"'));
            return s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(s) ? s : null;
        }

        // "0.134.0+gbf12404" → 0.134.0.0; "5.8" → 5.8.0.0. Null when it doesn't start with a number.
        public static Version Ver(string s)
        {
            var m = Regex.Match(s ?? "", @"^\s*v?(\d+)(?:\.(\d+))?(?:\.(\d+))?(?:\.(\d+))?");
            if (!m.Success) return null;
            try
            {
                Func<int, int> g = i => m.Groups[i].Success ? int.Parse(m.Groups[i].Value) : 0;
                return new Version(g(1), g(2), g(3), g(4));
            }
            catch { return null; }
        }

        // After winget ran an update: remembers one winget can't do, and forgets a skip once an update worked.
        // Returns a plain explanation for the log, or null.
        public static string NoteResult(AppUpdate u, int code, string output)
        {
            var skips = LoadSkips();
            if (code == 0)
            {
                int before = skips.Count;
                skips.RemoveAll(p => p[1].Equals(u.Id, StringComparison.OrdinalIgnoreCase));
                if (skips.Count != before) SaveSkips(skips);
                return null;
            }
            string o = output ?? "";
            bool notApplicable = code == -1978335189 || o.IndexOf("No applicable upgrade", StringComparison.OrdinalIgnoreCase) >= 0 || o.IndexOf("does not apply to your system", StringComparison.OrdinalIgnoreCase) >= 0;
            bool oldGone = code == -1978335184 || code == -1978335185 || o.IndexOf("Uninstall failed", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!notApplicable && !oldGone && Array.IndexOf(CantCodes, code) < 0) return null;
            if (!skips.Any(p => p[0] == "cant" && p[1].Equals(u.Id, StringComparison.OrdinalIgnoreCase) && p[2] == u.Version))
            {
                skips.Add(new[] { "cant", u.Id, u.Version });
                SaveSkips(skips);
            }
            Util.Log("winget can't update " + u.Id + " " + u.Version + " (code " + code + "); left out of the update count from now on");
            return notApplicable
                ? L.F("{0}: winget can't update this copy (it was installed another way, and it updates itself). It isn't counted as an update from now on.", u.Name)
                : L.F("{0}: winget couldn't remove the old version first. Windows' list of programs often shows an old number for apps that update themselves. It isn't counted as an update from now on.", u.Name);
        }

        // Skip this version: it shows again when a newer one comes out.
        public static void SkipVersion(AppUpdate u)
        {
            var skips = LoadSkips();
            if (!skips.Any(p => p[0] == "user" && p[1].Equals(u.Id, StringComparison.OrdinalIgnoreCase) && p[2] == u.Available)) skips.Add(new[] { "user", u.Id, u.Available });
            SaveSkips(skips);
            Util.Log("Skipped update " + u.Id + " " + u.Available);
        }

        public static List<AppUpdate> Parse(string text)
        {
            var res = new List<AppUpdate>();
            text = Regex.Replace(text ?? "", @"\x1B\[[0-9;?]*[A-Za-z]", "");
            var lines = text.Replace("\r\n", "\n").Split('\n').Select(l => { int i = l.LastIndexOf('\r'); return i >= 0 ? l.Substring(i + 1) : l; }).ToList();
            // winget speaks Windows' own language ("Nombre  Id.  Versión  Disponible  Origen"), so the title row is the one above the line of dashes.
            int h = lines.FindIndex(l => Regex.IsMatch(l, @"^\s*-{10,}\s*$")) - 1;
            if (h < 0) return res;
            var at = Regex.Matches(lines[h], @"\S+").Cast<Match>().Select(m => Wide(lines[h].Substring(0, m.Index))).ToList(); bool titles = at.Count == 4 || at.Count == 5;
            for (int i = h + 2; i < lines.Count; i++)
            {
                string l = lines[i]; if (l.Trim().Length == 0) break;
                var u = titles ? ByPlace(l, at) : ByWords(l); if (u == null) continue;
                res.Add(u);
            }
            return res;
        }

        // The columns start where their titles do. Chinese, Japanese and Korean letters take two places.
        static AppUpdate ByPlace(string l, List<int> at)
        {
            var c = new List<int>(); int w = 0, k = 0; for (int i = 0; i <= l.Length && k < at.Count; i++) { while (k < at.Count && w >= at[k]) { c.Add(i); k++; } if (i < l.Length) w += Wide(l[i].ToString()); }
            if (c.Count < 4 || c[3] >= l.Length || c[1] > 0 && l[c[1] - 1] != ' ') return null;   // "3 upgrades available."
            var u = new AppUpdate { Name = Cut(l, 0, c[1]), Id = Cut(l, c[1], c[2]), Version = Cut(l, c[2], c[3]), Available = Cut(l, c[3], c.Count > 4 ? c[4] : l.Length), Source = c.Count > 4 ? Cut(l, c[4], l.Length) : "" };
            return u.Id.Length == 0 || u.Id.Contains(" ") || u.Available.Contains(" ") ? null : u;
        }

        // Titles of two words (Korean): read from the end instead. Only the name can have spaces in it, and "< 1.2.3" as a version.
        static AppUpdate ByWords(string l)
        {
            var m = Regex.Match(l.TrimEnd(), @"^(?<n>.+?)\s+(?<i>[A-Za-z0-9][\w.+-]*\.?[\w.+-]*…?)\s+(?<v>(?:[<>] )?\S+)\s+(?<a>v?\d\S*)(?:\s+(?<s>[A-Za-z]\w*))?$");
            return m.Success ? new AppUpdate { Name = m.Groups["n"].Value.Trim(), Id = m.Groups["i"].Value, Version = m.Groups["v"].Value, Available = m.Groups["a"].Value, Source = m.Groups["s"].Value } : null;
        }

        static int Wide(string s) { return s.Sum(c => c >= 0x1100 && c <= 0x115F || c >= 0x2E80 && c <= 0xA4CF || c >= 0xAC00 && c <= 0xD7A3 || c >= 0xF900 && c <= 0xFAFF || c >= 0xFE30 && c <= 0xFE6F || c >= 0xFF00 && c <= 0xFF60 || c >= 0xFFE0 && c <= 0xFFE6 ? 2 : 1); }

        static string Cut(string s, int a, int b)
        {
            if (a >= s.Length) return "";
            b = Math.Min(b, s.Length);
            return b > a ? s.Substring(a, b - a).Trim() : "";
        }

        public static bool ValidId(string id) { return id != null && Regex.IsMatch(id, @"^[A-Za-z0-9][\w.\-+]*$"); }

        public static string UpgradeArgs(AppUpdate u)
        {
            string a = "upgrade --id \"" + u.Id + "\" -e --silent --accept-package-agreements --accept-source-agreements --disable-interactivity";
            if ((u.Version ?? "").StartsWith("<") || Ver(u.Version) == null) a += " --include-unknown";   // "Unknown", in any language
            return a;
        }

        public static string InstallArgs(string id)
        {
            return "install --id \"" + id + "\" -e --silent --accept-package-agreements --accept-source-agreements --disable-interactivity";
        }
    }

    // ---------- Built-in Windows apps ----------

    class StoreApp { public string Name, FullName, Version, Display, Advice, Signature; public bool NonRemovable, Recommend, Keep, System; }

    static class StoreApps
    {
        static readonly Dictionary<string, string> Remove = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Clipchamp.Clipchamp", "Clipchamp video editor" }, { "Microsoft.BingNews", "News" }, { "Microsoft.BingWeather", "Weather" },
            { "Microsoft.BingSearch", "Bing Search" }, { "Microsoft.BingFinance", "Money" }, { "Microsoft.BingSports", "Sports" },
            { "Microsoft.BingTravel", "Travel" }, { "Microsoft.BingFoodAndDrink", "Food & Drink" }, { "Microsoft.BingHealthAndFitness", "Health & Fitness" },
            { "Microsoft.GetHelp", "Get Help" }, { "Microsoft.Getstarted", "Tips" }, { "Microsoft.MicrosoftSolitaireCollection", "Solitaire Collection" },
            { "Microsoft.People", "People" }, { "Microsoft.WindowsFeedbackHub", "Feedback Hub" }, { "Microsoft.WindowsMaps", "Maps" },
            { "Microsoft.MixedReality.Portal", "Mixed Reality Portal" }, { "Microsoft.SkypeApp", "Skype" }, { "MicrosoftTeams", "Teams (personal, old)" },
            { "Microsoft.Todos", "Microsoft To Do" }, { "Microsoft.ZuneVideo", "Movies & TV" }, { "Microsoft.MicrosoftOfficeHub", "Microsoft 365 (Office) hub" },
            { "Microsoft.Office.OneNote", "OneNote for Windows 10 (old)" }, { "Microsoft.PowerAutomateDesktop", "Power Automate" },
            { "MicrosoftCorporationII.MicrosoftFamily", "Microsoft Family" }, { "Microsoft.549981C3F5F10", "Cortana" },
            { "Microsoft.Microsoft3DViewer", "3D Viewer" }, { "Microsoft.MSPaint", "Paint 3D" }, { "Microsoft.Wallet", "Wallet" },
            { "Microsoft.Windows.DevHome", "Dev Home" }, { "Microsoft.WindowsCommunicationsApps", "Mail and Calendar (retired)" },
            { "Microsoft.Messaging", "Messaging" }, { "Microsoft.OneConnect", "Mobile Plans" }, { "Microsoft.Print3D", "Print 3D" },
            { "Microsoft.XboxApp", "Xbox Console Companion (old)" }, { "Microsoft.MicrosoftJournal", "Journal" }, { "Microsoft.News", "News" },
            { "Microsoft.OutlookForWindows", "Outlook (new) — remove if you don't use it" }, { "Microsoft.Copilot", "Copilot — remove if you don't use it" },
            { "Microsoft.YourPhone", "Phone Link — remove if you don't link a phone" }, { "MicrosoftCorporationII.QuickAssist", "Quick Assist — remote help" },
            { "Microsoft.ZuneMusic", "Media Player — keep if you play music/videos with it" }, { "MSTeams", "Microsoft Teams — remove if you don't use it" }
        };

        static readonly Dictionary<string, string> KeepList = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Microsoft.WindowsStore", "Microsoft Store — needed to install and update apps" },
            { "Microsoft.DesktopAppInstaller", "App Installer — needed for app updates (winget)" },
            { "Microsoft.SecHealthUI", "Windows Security" }, { "Microsoft.StorePurchaseApp", "Store purchases" },
            { "Microsoft.GamingApp", "Xbox app — needed for PC Game Pass" }, { "Microsoft.GamingServices", "Gaming Services — many PC games need it" },
            { "Microsoft.XboxIdentityProvider", "Xbox sign-in — games use it" }, { "Microsoft.Xbox.TCUI", "Xbox UI for games" },
            { "Microsoft.XboxGamingOverlay", "Game Bar — recording and some games need it" }, { "Microsoft.XboxGameOverlay", "Xbox Game overlay" },
            { "Microsoft.XboxSpeechToTextOverlay", "Xbox speech overlay" }, { "Microsoft.WindowsCalculator", "Calculator" },
            { "Microsoft.Windows.Photos", "Photos" }, { "Microsoft.WindowsNotepad", "Notepad" }, { "Microsoft.WindowsTerminal", "Terminal" },
            { "Microsoft.Paint", "Paint" }, { "Microsoft.ScreenSketch", "Snipping Tool" }, { "Microsoft.WindowsAlarms", "Clock" },
            { "Microsoft.WindowsCamera", "Camera" }, { "Microsoft.WindowsSoundRecorder", "Sound Recorder" }, { "Microsoft.MicrosoftStickyNotes", "Sticky Notes" },
            { "NVIDIACorp.NVIDIAControlPanel", "NVIDIA Control Panel" }, { "Microsoft.MicrosoftEdge.Stable", "Microsoft Edge" }
        };

        public static string Friendly(string name)
        {
            string s;
            if (Remove.TryGetValue(name, out s)) return s.Split(new[] { " — " }, StringSplitOptions.None)[0];
            if (KeepList.TryGetValue(name, out s)) return s.Split(new[] { " — " }, StringSplitOptions.None)[0];
            s = Regex.Replace(name, @"^(Microsoft|MicrosoftCorporationII|MicrosoftWindows|Windows)\.", "");
            s = Regex.Replace(s, @"^[0-9A-F]{4,}\.", "");
            s = Regex.Replace(s, @"(?<=[a-z])(?=[A-Z])", " ").Replace(".", " ");
            return s;
        }

        public static List<StoreApp> List()
        {
            string all = Util.IsAdmin ? " -AllUsers" : "";
            var r = Util.PS("Get-AppxPackage" + all + " | Where-Object { -not $_.IsFramework -and -not $_.IsResourcePackage } | ForEach-Object { \"{0}`t{1}`t{2}`t{3}`t{4}\" -f $_.Name, $_.PackageFullName, $_.Version, $_.NonRemovable, $_.SignatureKind }", 240000);
            var list = new List<StoreApp>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in r.Out.Split('\n'))
            {
                var f = line.TrimEnd('\r').Split('\t');
                if (f.Length < 5 || !seen.Add(f[0])) continue;
                var a = new StoreApp { Name = f[0], FullName = f[1], Version = f[2], NonRemovable = f[3] == "True", Signature = f[4] };
                a.Display = Friendly(a.Name);
                string adv;
                bool sysName = Regex.IsMatch(a.Name, @"^(MicrosoftWindows\.|Microsoft\.Windows\.|Windows\.|Microsoft\.VCLibs|Microsoft\.UI\.Xaml|Microsoft\.NET\.|Microsoft\.WindowsAppRuntime|Microsoft\.Services\.Store|Microsoft\.LanguageExperiencePack|Microsoft\.AAD|Microsoft\.AccountsControl|Microsoft\.Win32WebViewHost|Microsoft\.ECApp|Microsoft\.LockApp|Microsoft\.CredDialogHost|Microsoft\.AsyncTextService|Microsoft\.BioEnrollment|NcsiUwpApp|Microsoft\.Windows\.)", RegexOptions.IgnoreCase)
                    || Regex.IsMatch(a.Name, @"Extension(s)?$", RegexOptions.IgnoreCase);
                if (a.NonRemovable || a.Signature == "System") { a.System = true; a.Keep = true; a.Advice = L.T("Part of Windows — can't be removed"); }
                else if (KeepList.TryGetValue(a.Name, out adv)) { a.Keep = true; a.Advice = L.F("Keep — {0}", L.T(adv.Contains(" — ") ? adv.Substring(adv.IndexOf(" — ") + 3) : "useful Windows app")); }
                else if (Remove.TryGetValue(a.Name, out adv))
                {
                    a.Recommend = !adv.Contains(" — ");
                    a.Advice = a.Recommend ? L.T("Safe to remove") : L.F("Optional: {0}", L.T(adv.Substring(adv.IndexOf(" — ") + 3)));
                }
                else if (sysName) { a.System = true; a.Keep = true; a.Advice = L.T("Windows component or codec — keep"); }
                else a.Advice = "";
                list.Add(a);
            }
            return list.OrderBy(a => a.Recommend ? 0 : a.Keep ? 2 : 1).ThenBy(a => a.Display, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        public static string RemoveScript(StoreApp a)
        {
            if (!Regex.IsMatch(a.Name, @"^[A-Za-z0-9.\-_]+$")) throw new InvalidOperationException(L.F("Unexpected package name: {0}", a.Name));
            string n = a.Name;
            if (Util.IsAdmin)
                return "$ErrorActionPreference='Continue'; Get-AppxPackage -AllUsers -Name '" + n + "' | ForEach-Object { Remove-AppxPackage -Package $_.PackageFullName -AllUsers }; " +
                       "Get-AppxProvisionedPackage -Online | Where-Object { $_.DisplayName -eq '" + n + "' } | ForEach-Object { Remove-AppxProvisionedPackage -Online -PackageName $_.PackageName | Out-Null; 'Removed from new user accounts too' }; " +
                       "if (Get-AppxPackage -Name '" + n + "') { 'Still installed for this account' } else { 'Removed: " + n + "' }";
            return "$ErrorActionPreference='Continue'; Get-AppxPackage -Name '" + n + "' | Remove-AppxPackage; if (Get-AppxPackage -Name '" + n + "') { 'Still installed' } else { 'Removed: " + n + "' }";
        }
    }
}
