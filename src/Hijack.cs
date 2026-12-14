using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PCTuner
{
    // The tricks adware and malware use to stay in control: a changed hosts file, a proxy, a swapped search engine or
    // home page, browser policies, antivirus exclusions and unsigned programs starting from user folders.
    // Read-only: each finding's Action opens the place where you change it yourself.
    static class Hijack
    {
        public static List<Finding> Checks()
        {
            var f = new List<Finding>();
            Try(f, () => new[] { Hosts() });
            Try(f, () => new[] { Proxy() });
            Try(f, Browsers);
            Try(f, DefenderExclusions);
            Try(f, StartsFromUserFolders);
            return f;
        }

        static void Try(List<Finding> f, Func<IEnumerable<Finding>> check)
        {
            try { foreach (var x in check()) if (x != null) f.Add(x); }
            catch (Exception ex) { Util.Log("Hijack check failed: " + ex.Message); }
        }

        static bool Under(string host, IEnumerable<string> domains) { return domains.Any(d => host == d || host.EndsWith("." + d, StringComparison.Ordinal)); }

        // ---------- hosts file ----------

        public static string HostsPath { get { return Path.Combine(Environment.SystemDirectory, @"drivers\etc\hosts"); } }

        // Sites people log in to or update from: sending one elsewhere is how fake sites get shown.
        static readonly string[] Important = { "microsoft.com", "windows.com", "windowsupdate.com", "live.com", "office.com", "outlook.com", "bing.com",
            "google.com", "gmail.com", "youtube.com", "facebook.com", "instagram.com", "whatsapp.com", "amazon.com", "paypal.com", "apple.com", "icloud.com",
            "github.com", "steampowered.com", "steamcommunity.com", "epicgames.com", "netflix.com", "x.com", "twitter.com", "yahoo.com", "discord.com",
            "chase.com", "bankofamerica.com", "wellsfargo.com", "citi.com", "capitalone.com" };

        // Blocking these keeps antivirus and Windows from updating.
        static readonly string[] SecuritySites = { "avast.com", "avg.com", "avira.com", "bitdefender.com", "bitdefender.net", "eset.com", "f-secure.com",
            "kaspersky.com", "kaspersky-labs.com", "malwarebytes.com", "mcafee.com", "norton.com", "symantec.com", "sophos.com", "trendmicro.com",
            "webroot.com", "emsisoft.com", "virustotal.com", "fortect.com", "update.microsoft.com", "windowsupdate.com", "wdcp.microsoft.com",
            "definitionupdates.microsoft.com", "download.microsoft.com", "go.microsoft.com" };

        public static Finding Hosts() { return HostsCheck(File.Exists(HostsPath) ? File.ReadAllLines(HostsPath) : new string[0]); }

        public static Finding HostsCheck(string[] lines)
        {
            const string A = "Hosts file";
            var moved = new List<string>(); var blockedSecurity = new List<string>();
            int blocked = 0, other = 0;
            foreach (var raw in lines)
            {
                string l = raw; int h = l.IndexOf('#'); if (h >= 0) l = l.Substring(0, h);
                var p = l.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 2) continue;
                string ip = p[0];
                bool nowhere = ip == "0.0.0.0" || ip == "::" || ip == "::1" || ip.StartsWith("127.", StringComparison.Ordinal);
                foreach (var name in p.Skip(1))
                {
                    string host = name.ToLowerInvariant().TrimEnd('.');
                    if (host == "localhost" || host == "localhost.localdomain" || host.EndsWith(".localhost", StringComparison.Ordinal)) continue;
                    if (nowhere) { if (Under(host, SecuritySites)) blockedSecurity.Add(host); else blocked++; }
                    else if (Under(host, Important)) moved.Add(host + " → " + ip);
                    else other++;
                }
            }
            if (blockedSecurity.Count > 0)
                return new Finding(Sev.Bad, A, L.T("The hosts file blocks security updates"),
                    L.F("It stops {0} from being reached, which is how some malware keeps antivirus and Windows from updating. Remove those lines unless you added them.", string.Join(", ", blockedSecurity.Distinct().Take(4))), null).WithFix("sec:hosts", "Open");
            if (moved.Count > 0)
                return new Finding(Sev.Bad, A, L.F("The hosts file sends {0} to another address", moved[0].Split(' ')[0]),
                    L.F("{0}. Scams use this to show a fake copy of a site. Remove those lines unless you added them.", string.Join(", ", moved.Distinct().Take(3))), null).WithFix("sec:hosts", "Open");
            if (blocked + other > 0)
                return new Finding(Sev.Info, A, L.F("The hosts file has {0}", Util.Plural(blocked + other, "custom entry", "custom entries")),
                    (blocked > 0 ? L.F("{0} blocked (ad and tracker blockers add these).", Util.Plural(blocked, "site", "sites")) + " " : "") +
                    (other > 0 ? L.F("{0} sent to another address.", Util.Plural(other, "site", "sites")) + " " : "") + L.T("None of them are well-known or security sites."), null).WithFix("sec:hosts", "Open");
            return new Finding(Sev.Good, A, L.T("The hosts file is clean"), "", null);
        }

        // ---------- proxy ----------

        static Finding Proxy()
        {
            const string A = "Proxy";
            const string K = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
            object en = Util.RegVal(RegistryHive.CurrentUser, RegistryView.Registry64, K, "ProxyEnable");
            string server = Util.RegVal(RegistryHive.CurrentUser, RegistryView.Registry64, K, "ProxyServer") as string;
            string pac = Util.RegVal(RegistryHive.CurrentUser, RegistryView.Registry64, K, "AutoConfigURL") as string;
            string set = !string.IsNullOrWhiteSpace(pac) ? pac.Trim() : (en is int && (int)en == 1 && !string.IsNullOrWhiteSpace(server)) ? server.Trim() : null;
            if (set == null) return new Finding(Sev.Good, A, L.T("Web traffic goes straight out (no proxy)"), "", null);
            return new Finding(Sev.Warn, A, L.T("A proxy handles your web traffic"),
                L.F("Set to {0}. VPNs, work or school networks and some ad blockers set one; if you didn't, adware may be reading your browsing.", set), null).WithFix("sec:proxy", "Open");
        }

        // ---------- browsers: search engine, start pages, policies ----------

        static readonly string[] SearchSites = { "google.com", "bing.com", "duckduckgo.com", "yahoo.com", "ecosia.org", "brave.com", "startpage.com",
            "yandex.ru", "yandex.com", "baidu.com", "naver.com", "qwant.com", "you.com", "perplexity.ai", "kagi.com", "aol.com", "mojeek.com", "chatgpt.com" };

        static bool KnownSearch(string url)
        {
            string host = Host(url);
            if (host == null) return true;   // nothing we can judge
            if (Regex.IsMatch(host, @"(^|\.)google\.[a-z.]{2,6}$")) return true;
            return Under(host, SearchSites);
        }

        static string Host(string url)
        {
            var m = Regex.Match(url ?? "", @"^[a-z][a-z0-9+.\-]*://([^/:?#{]+)", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.ToLowerInvariant() : null;
        }

        static List<Finding> Browsers()
        {
            var f = new List<Finding>();
            foreach (var s in Extensions.SearchSettings())
            {
                if (!string.IsNullOrEmpty(s.SearchUrl) && !KnownSearch(s.SearchUrl))
                    f.Add(new Finding(Sev.Warn, "Browser", L.F("{0} searches with {1}", s.Browser, string.IsNullOrEmpty(s.SearchName) ? Host(s.SearchUrl) : s.SearchName),
                        L.F("{0}. Search hijackers swap the search engine to show their ads. If you didn't choose it, change it in the browser's search settings.", Host(s.SearchUrl)), null)
                        .WithFix("sec:browser|" + s.Exe + "|" + s.Scheme + "://settings/searchEngines", "Open"));
                var odd = s.StartUrls.Where(u => Host(u) != null && !KnownSearch(u)).ToList();
                if (odd.Count > 0)
                    f.Add(new Finding(Sev.Info, "Browser", L.F("{0} opens {1} when it starts", s.Browser, Host(odd[0])),
                        L.F("{0}. Fine if you set it; if not, change it in the browser's start-up settings.", string.Join(", ", odd.Take(3))), null)
                        .WithFix("sec:browser|" + s.Exe + "|" + s.Scheme + "://settings/onStartup", "Open"));
            }
            f.AddRange(Policies());
            return f;
        }

        class PolicyRoot { public string Browser, Key, Exe, Page; }

        // Policies lock a setting so it can't be changed back in the browser: adware loves them.
        static List<Finding> Policies()
        {
            var f = new List<Finding>();
            var roots = new[]
            {
                new PolicyRoot { Browser = "Google Chrome", Key = @"SOFTWARE\Policies\Google\Chrome", Exe = "chrome.exe", Page = "chrome://policy" },
                new PolicyRoot { Browser = "Microsoft Edge", Key = @"SOFTWARE\Policies\Microsoft\Edge", Exe = "msedge.exe", Page = "edge://policy" },
                new PolicyRoot { Browser = "Brave", Key = @"SOFTWARE\Policies\BraveSoftware\Brave", Exe = "brave.exe", Page = "brave://policy" },
            };
            var what = new Dictionary<string, string>
            {
                { "DefaultSearchProviderSearchURL", "the search engine" }, { "HomepageLocation", "the home page" },
                { "NewTabPageLocation", "the new tab page" }, { "RestoreOnStartupURLs", "the pages it opens at start" },
                { "ExtensionInstallForcelist", "extensions that can't be removed" },
            };
            foreach (var r in roots)
                foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                    using (var b = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                    using (var k = b.OpenSubKey(r.Key))
                    {
                        if (k == null) continue;
                        foreach (var kv in what)
                        {
                            string val = null;
                            if (k.GetValueNames().Contains(kv.Key, StringComparer.OrdinalIgnoreCase)) val = Convert.ToString(k.GetValue(kv.Key));
                            else using (var sub = k.OpenSubKey(kv.Key)) if (sub != null && sub.ValueCount > 0) val = string.Join(", ", sub.GetValueNames().Take(3).Select(n => Convert.ToString(sub.GetValue(n))));
                            if (string.IsNullOrEmpty(val)) continue;
                            f.Add(new Finding(Sev.Warn, "Browser", L.F("A policy locks {0} in {1}", L.T(kv.Value), r.Browser),
                                L.F("{0}. Work and school PCs use policies; on a home PC, adware often sets them so you can't change the setting back.", val.Length > 120 ? val.Substring(0, 120) + "…" : val), null)
                                .WithFix("sec:browser|" + r.Exe + "|" + r.Page, "Open"));
                        }
                    }
            using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var k = b.OpenSubKey(@"SOFTWARE\Policies\Mozilla\Firefox"))
                if (k != null && (k.GetSubKeyNames().Any(n => n.Equals("Homepage", StringComparison.OrdinalIgnoreCase) || n.Equals("SearchEngines", StringComparison.OrdinalIgnoreCase) || n.Equals("ExtensionSettings", StringComparison.OrdinalIgnoreCase))))
                    f.Add(new Finding(Sev.Warn, "Browser", L.F("A policy locks settings in {0}", "Firefox"),
                        L.T("Its home page, search engine or extensions are set by a policy. Work and school PCs use policies; on a home PC, adware often sets them."), null)
                        .WithFix("sec:browser|firefox.exe|about:policies", "Open"));
            return f;
        }

        // ---------- Windows Defender exclusions (needs administrator to read) ----------

        static List<Finding> DefenderExclusions()
        {
            var f = new List<Finding>();
            if (!Util.IsAdmin) return f;
            var r = Util.PS("$p = Get-MpPreference -ErrorAction Stop; foreach ($x in @($p.ExclusionPath)) { if ($x) { \"P`t\" + $x } }; " +
                            "foreach ($x in @($p.ExclusionProcess)) { if ($x) { \"R`t\" + $x } }; foreach ($x in @($p.ExclusionExtension)) { if ($x) { \"E`t\" + $x } }", 60000);
            if (r.Code != 0) return f;
            var items = r.Out.Split('\n').Select(l => l.Trim().Split(new[] { '\t' }, 2)).Where(p => p.Length == 2 && p[1].Length > 0).ToList();
            return ExclusionFindings(items.Select(p => Tuple.Create(p[0], p[1])).ToList());
        }

        public static List<Finding> ExclusionFindings(List<Tuple<string, string>> items)
        {
            const string A = "Antivirus";
            var f = new List<Finding>();
            if (items.Count == 0) return f;
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\');
            var wide = new[] { Environment.GetEnvironmentVariable("SystemDrive") + "\\", profile, profile + "\\AppData", profile + "\\AppData\\Local", profile + "\\AppData\\Roaming",
                               profile + "\\AppData\\Local\\Temp", profile + "\\Downloads", profile + "\\Desktop", Environment.GetEnvironmentVariable("TEMP"),
                               Environment.GetEnvironmentVariable("windir"), Environment.GetEnvironmentVariable("ProgramData"), Environment.GetEnvironmentVariable("ProgramFiles"),
                               @"C:\", @"C:\Users", @"C:\Windows", @"C:\Windows\Temp", @"C:\ProgramData" }
                       .Where(x => !string.IsNullOrEmpty(x)).Select(x => Environment.ExpandEnvironmentVariables(x).TrimEnd('\\')).ToList();
            var riskyExt = new[] { "exe", "dll", "scr", "ps1", "bat", "cmd", "vbs", "js", "jse", "hta", "msi", "com", "pif" };
            var riskyProc = new[] { "powershell.exe", "pwsh.exe", "cmd.exe", "rundll32.exe", "regsvr32.exe", "wscript.exe", "cscript.exe", "mshta.exe", "explorer.exe", "svchost.exe" };
            var bad = new List<string>(); var rest = new List<string>();
            foreach (var x in items)
            {
                string v = x.Item2.Trim();
                bool risky = x.Item1 == "P" ? wide.Any(w => v.TrimEnd('\\').Equals(w, StringComparison.OrdinalIgnoreCase)) || Regex.IsMatch(v, @"^[A-Za-z]:\\?$")
                           : x.Item1 == "E" ? riskyExt.Contains(v.TrimStart('.', '*').ToLowerInvariant())
                           : riskyProc.Contains(Path.GetFileName(v).ToLowerInvariant());
                (risky ? bad : rest).Add(v);
            }
            if (bad.Count > 0)
                f.Add(new Finding(Sev.Bad, A, L.F("Windows Defender skips {0}", bad[0]),
                    L.F("{0}. Malware adds exclusions like this so it isn't scanned. Remove it in Windows Security → Virus & threat protection → Manage settings → Exclusions, unless you added it.", string.Join(", ", bad.Take(4))), null).WithFix("sec:threat", "Open"));
            if (rest.Count > 0)
                f.Add(new Finding(Sev.Info, A, L.F("Windows Defender skips {0}", Util.Plural(rest.Count, "place", "places")),
                    L.F("{0}. Games, developer tools and backup programs add these. Check you know each one.", string.Join(", ", rest.Take(4))), null).WithFix("sec:threat", "Open"));
            return f;
        }

        // ---------- programs that start from user folders ----------

        static readonly string[] ScriptHosts = { "wscript.exe", "cscript.exe", "mshta.exe" };

        static List<Finding> StartsFromUserFolders()
        {
            var cmds = new List<Tuple<string, string>>();
            try { foreach (var s in StartupMgr.List().Where(x => x.Enabled)) cmds.Add(Tuple.Create(s.Name, s.Command ?? s.FilePath)); } catch { }
            try { foreach (var s in Background.Services().Where(x => x.Mode != "Disabled")) cmds.Add(Tuple.Create(s.Display, s.Command)); } catch { }
            return StartFindings(cmds, f => OfflineKit.HasValidSignature(f));
        }

        public static List<Finding> StartFindings(List<Tuple<string, string>> cmds, Func<string, bool> signed)
        {
            var f = new List<Finding>();
            string la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ra = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var userDirs = new[] { la, ra, Path.GetTempPath(), Path.Combine(profile, "Downloads"), Environment.GetEnvironmentVariable("PUBLIC"), Environment.GetEnvironmentVariable("ProgramData") }
                           .Where(d => !string.IsNullOrEmpty(d)).Select(d => d.TrimEnd('\\') + "\\").ToList();
            var unsigned = new List<string>(); var unsignedNames = new List<string>(); var scripts = new List<string>();
            foreach (var c in cmds)
            {
                if (string.IsNullOrEmpty(c.Item2)) continue;
                string exe = Util.ExeFromCommand(c.Item2);
                if (string.IsNullOrEmpty(exe)) continue;
                string name = Path.GetFileName(exe).ToLowerInvariant();
                bool hidden = Regex.IsMatch(c.Item2, @"-(e|en|enc|encodedcommand)\s+[A-Za-z0-9+/=]{20,}|-w(indowstyle)?\s+hidden", RegexOptions.IgnoreCase);
                if (ScriptHosts.Contains(name) || ((name == "powershell.exe" || name == "pwsh.exe") && hidden)) { scripts.Add(c.Item1); continue; }
                if (!userDirs.Any(d => exe.StartsWith(d, StringComparison.OrdinalIgnoreCase))) continue;
                if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(exe)) continue;
                if (!signed(exe)) { unsigned.Add(c.Item1 + " (" + exe + ")"); unsignedNames.Add(c.Item1); }
            }
            if (scripts.Count > 0)
                f.Add(new Finding(Sev.Warn, "Start-up", L.F("Start-up items that run a hidden script: {0}", scripts.Distinct().Count()),
                    L.F("{0}. Malware often starts this way. If you don't know it, turn it off in Start-up apps and scan the PC.", string.Join(", ", scripts.Distinct().Take(4))), "startup").About(scripts[0]));
            if (unsigned.Count > 0)
                f.Add(new Finding(Sev.Info, "Start-up", L.F("Unsigned start-up programs in your user folders: {0}", unsigned.Distinct().Count()),
                    L.F("{0}. Small free tools often have no signature. If you don't know one, scan it with your antivirus or turn it off in Start-up apps.", string.Join(", ", unsigned.Distinct().Take(3))), "startup").About(unsignedNames[0]));
            return f;
        }
    }

    static partial class Extensions
    {
        public class SearchSetting { public string Browser, SearchName, SearchUrl, Exe, Scheme; public List<string> StartUrls = new List<string>(); }

        // Each Chromium profile's chosen search engine (only there when it isn't the browser's own) and its start-up pages.
        public static List<SearchSetting> SearchSettings()
        {
            var l = new List<SearchSetting>();
            foreach (var b in Browsers())
            {
                if (!Directory.Exists(b.Dir)) continue;
                var names = Get(Json(Path.Combine(b.Dir, "Local State")), "profile", "info_cache") as IDictionary<string, object>;
                foreach (var dir in Directory.GetDirectories(b.Dir))
                {
                    string pdir = Path.GetFileName(dir);
                    if (!(pdir == "Default" || pdir.StartsWith("Profile ", StringComparison.Ordinal))) continue;
                    var prefs = Json(Path.Combine(dir, "Preferences"));
                    if (prefs == null) continue;
                    string profile = Str(names, pdir, "name") ?? pdir;
                    var s = new SearchSetting
                    {
                        Browser = b.Name + " (" + profile + ")", Exe = AppPath(b.Exe) ?? b.Exe, Scheme = b.Scheme,
                        SearchName = Str(prefs, "default_search_provider_data", "template_url_data", "short_name"),
                        SearchUrl = Str(prefs, "default_search_provider_data", "template_url_data", "url"),
                    };
                    if (Num(Get(prefs, "session"), "restore_on_startup", 0) == 4) s.StartUrls.AddRange(Strings(Get(prefs, "session"), "startup_urls"));
                    l.Add(s);
                }
            }
            return l;
        }
    }
}
