using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace PCTuner
{
    class BrowserExt
    {
        public string Browser, Profile, ProfileDir, Id, Name, Version, From, Exe, Page;
        public Sev Sev;            // Good = from the official store; Warn = sideloaded or loaded from a folder
        public bool Enabled = true;
        public string Reach = "";  // "All websites", "Some websites" or ""
    }

    // Reads the extensions installed in Chrome, Edge, Brave, Vivaldi and Firefox from their profile files.
    // Read-only: removing one happens in the browser itself (Open in browser).
    static partial class Extensions
    {
        class Chromium { public string Name, Dir, Exe, Scheme; }

        static List<Chromium> Browsers()
        {
            string la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return new List<Chromium>
            {
                new Chromium { Name = "Google Chrome", Dir = Path.Combine(la, @"Google\Chrome\User Data"), Exe = "chrome.exe", Scheme = "chrome" },
                new Chromium { Name = "Microsoft Edge", Dir = Path.Combine(la, @"Microsoft\Edge\User Data"), Exe = "msedge.exe", Scheme = "edge" },
                new Chromium { Name = "Brave", Dir = Path.Combine(la, @"BraveSoftware\Brave-Browser\User Data"), Exe = "brave.exe", Scheme = "brave" },
                new Chromium { Name = "Vivaldi", Dir = Path.Combine(la, @"Vivaldi\User Data"), Exe = "vivaldi.exe", Scheme = "vivaldi" },
            };
        }

        public static List<BrowserExt> List()
        {
            var all = new List<BrowserExt>();
            foreach (var b in Browsers())
                if (Directory.Exists(b.Dir))
                    try { all.AddRange(ReadChromium(b.Name, b.Dir, AppPath(b.Exe), b.Scheme)); } catch (Exception ex) { Util.Log("Extensions (" + b.Name + "): " + ex.Message); }
            string ff = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Mozilla\Firefox\Profiles");
            if (Directory.Exists(ff)) try { all.AddRange(ReadFirefox(ff, AppPath("firefox.exe"))); } catch (Exception ex) { Util.Log("Extensions (Firefox): " + ex.Message); }
            return all;
        }

        static string AppPath(string exe)
        {
            foreach (var h in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            {
                var p = Util.RegVal(h, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + exe, "") as string;
                if (!string.IsNullOrEmpty(p)) { p = p.Trim('"'); if (File.Exists(p)) return p; }
            }
            return null;
        }

        static Dictionary<string, object> Json(string file)
        {
            if (!File.Exists(file)) return null;
            try
            {
                var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 512 };
                return js.Deserialize<Dictionary<string, object>>(File.ReadAllText(file));
            }
            catch (Exception ex) { Util.Log("Couldn't read " + file + ": " + ex.Message); return null; }
        }

        static object Get(object o, params string[] path)
        {
            foreach (var k in path)
            {
                var d = o as IDictionary<string, object>;
                if (d == null || !d.TryGetValue(k, out o)) return null;
            }
            return o;
        }

        static string Str(object o, params string[] path) { var v = Get(o, path); return v == null ? null : v.ToString(); }

        static int Num(object o, string key, int def)
        {
            var v = Get(o, key);
            if (v is int) return (int)v;
            if (v is long) return (int)(long)v;
            if (v is decimal) return (int)(decimal)v;
            int n;
            return v != null && int.TryParse(v.ToString(), out n) ? n : def;
        }

        static bool Bool(object o, string key) { var v = Get(o, key); return v is bool && (bool)v; }

        static IEnumerable<string> Strings(object o, string key)
        {
            var a = Get(o, key) as IEnumerable;
            if (a == null || a is string) yield break;
            foreach (var x in a) if (x is string) yield return (string)x;
        }

        // ---------- Chrome, Edge, Brave, Vivaldi ----------

        const string ChromeStore = "clients2.google.com/service/update2/crx", EdgeStore = "edge.microsoft.com/extensionwebstorebase/v1/crx";

        public static List<BrowserExt> ReadChromium(string browser, string userData, string exe, string scheme)
        {
            var list = new List<BrowserExt>();
            var names = Get(Json(Path.Combine(userData, "Local State")), "profile", "info_cache") as IDictionary<string, object>;
            foreach (var dir in Directory.GetDirectories(userData))
            {
                string pdir = Path.GetFileName(dir);
                if (!(pdir == "Default" || pdir.StartsWith("Profile ", StringComparison.Ordinal))) continue;
                // Extension settings are in Secure Preferences, Preferences or both.
                var merged = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
                foreach (var file in new[] { "Secure Preferences", "Preferences" })
                {
                    var s = Get(Json(Path.Combine(dir, file)), "extensions", "settings") as IDictionary<string, object>;
                    if (s == null) continue;
                    foreach (var kv in s)
                    {
                        var e = kv.Value as IDictionary<string, object>;
                        if (e == null) continue;
                        Dictionary<string, object> m;
                        if (!merged.TryGetValue(kv.Key, out m)) merged[kv.Key] = m = new Dictionary<string, object>();
                        foreach (var x in e) if (!m.ContainsKey(x.Key)) m[x.Key] = x.Value;
                    }
                }
                string profile = Str(names, pdir, "name") ?? pdir;
                foreach (var kv in merged)
                {
                    var e = kv.Value;
                    int loc = Num(e, "location", 1);
                    if (loc == 5 || loc == 10) continue;   // built into the browser
                    string rel = Str(e, "path");
                    if (string.IsNullOrEmpty(rel)) continue;
                    string folder = Path.IsPathRooted(rel) ? rel : Path.Combine(dir, "Extensions", rel);
                    var man = Json(Path.Combine(folder, "manifest.json")) ?? (Get(e, "manifest") as Dictionary<string, object>);
                    if (man == null) continue;   // left over in the settings, not installed
                    if (Get(man, "theme") != null) continue;   // themes only change colours
                    var x = new BrowserExt
                    {
                        Browser = browser, Profile = profile, ProfileDir = pdir, Id = kv.Key, Exe = exe,
                        Page = scheme + "://extensions/?id=" + kv.Key,
                        Name = Localize(Str(man, "name") ?? kv.Key, folder, Str(man, "default_locale")),
                        Version = Str(man, "version") ?? ""
                    };
                    // Turned off: disable_reasons is a number or a list in newer versions; state 0 in old ones.
                    var dr = Get(e, "disable_reasons");
                    bool off = (dr is IEnumerable && !(dr is string) && ((IEnumerable)dr).Cast<object>().Any()) || (!(dr is IEnumerable) && Num(e, "disable_reasons", 0) != 0) ||
                               (Get(e, "state") != null && Num(e, "state", 1) == 0);
                    x.Enabled = !off;
                    string upd = Str(man, "update_url") ?? "";
                    bool store = Bool(e, "from_webstore") || upd.Contains(ChromeStore) || upd.Contains(EdgeStore);
                    string storeName = upd.Contains(EdgeStore) ? "Microsoft Edge Add-ons" : "Chrome Web Store";
                    if (Bool(e, "was_installed_by_default") && store) { x.Sev = Sev.Good; x.From = "Came with the browser"; }
                    else if (Bool(e, "was_installed_by_oem")) { x.Sev = Sev.Info; x.From = "Added by the PC maker"; }
                    else if (loc == 4 || loc == 8) { x.Sev = Sev.Warn; x.From = "Loaded from a folder (developer mode)"; }
                    else if (loc == 7 || loc == 9) { x.Sev = store ? Sev.Info : Sev.Warn; x.From = store ? "Added by a policy on this PC (from the store)" : "Added by a policy on this PC"; }
                    else if (loc == 2 || loc == 3 || loc == 6) { x.Sev = store ? Sev.Info : Sev.Warn; x.From = store ? "Added by another program (from the store)" : "Added by another program"; }
                    else if (store) { x.Sev = Sev.Good; x.From = storeName; }
                    else { x.Sev = Sev.Warn; x.From = "Not from an official store"; }
                    x.Reach = Reach(Strings(man, "permissions").Concat(Strings(man, "host_permissions"))
                                    .Concat(((Get(man, "content_scripts") as IEnumerable) ?? new object[0]).Cast<object>().SelectMany(cs => Strings(cs, "matches"))));
                    list.Add(x);
                }
            }
            return list;
        }

        // "__MSG_appName__" → the text from _locales/<default>/messages.json (keys aren't case-sensitive).
        static string Localize(string name, string folder, string locale)
        {
            var m = Regex.Match(name, @"^__MSG_(.+)__$");
            if (!m.Success) return name;
            foreach (var loc in new[] { locale, "en", "en_US" }.Where(l => !string.IsNullOrEmpty(l)).Distinct())
            {
                var msgs = Json(Path.Combine(folder, "_locales", loc, "messages.json"));
                if (msgs == null) continue;
                foreach (var kv in msgs)
                    if (kv.Key.Equals(m.Groups[1].Value, StringComparison.OrdinalIgnoreCase))
                    {
                        string t = Str(kv.Value, "message");
                        if (!string.IsNullOrEmpty(t)) return t;
                    }
            }
            return name;
        }

        static readonly Regex AllHosts = new Regex(@"^(<all_urls>|(\*|https?|file)://\*/.*|(\*|https?)://\*\.?/?\*?)$", RegexOptions.IgnoreCase);

        public static string Reach(IEnumerable<string> perms)
        {
            bool any = false;
            foreach (var p in perms)
            {
                if (AllHosts.IsMatch(p)) return "All websites";
                if (p.Contains("://")) any = true;
            }
            return any ? "Some websites" : "";
        }

        // ---------- Firefox ----------

        public static List<BrowserExt> ReadFirefox(string profilesDir, string exe)
        {
            var list = new List<BrowserExt>();
            foreach (var dir in Directory.GetDirectories(profilesDir))
            {
                var addons = Get(Json(Path.Combine(dir, "extensions.json")), "addons") as IEnumerable;
                if (addons == null) continue;
                string pname = Path.GetFileName(dir);
                int dot = pname.IndexOf('.');
                if (dot >= 0 && dot < pname.Length - 1) pname = pname.Substring(dot + 1);
                foreach (var a in addons)
                {
                    if (Str(a, "type") != "extension") continue;
                    string loc = Str(a, "location") ?? "";
                    if (Bool(a, "isBuiltin") || Bool(a, "isSystem") || loc == "app-builtin" || loc == "app-system-defaults" || loc == "app-system-addons" || loc == "app-builtin-addons") continue;
                    var x = new BrowserExt
                    {
                        Browser = "Firefox", Profile = pname, ProfileDir = dir, Id = Str(a, "id") ?? "", Exe = exe, Page = "about:addons",
                        Name = Str(a, "defaultLocale", "name") ?? Str(a, "id") ?? "?", Version = Str(a, "version") ?? "",
                        Enabled = Bool(a, "active") && !Bool(a, "userDisabled")
                    };
                    string src = Str(a, "sourceURI") ?? "", how = Str(a, "installTelemetryInfo", "source") ?? "";
                    bool amo = src.IndexOf("addons.mozilla.org", StringComparison.OrdinalIgnoreCase) >= 0 || how == "amo";
                    if (how == "enterprise-policy") { x.Sev = amo ? Sev.Info : Sev.Warn; x.From = "Added by a policy on this PC"; }
                    else if (loc != "app-profile") { x.Sev = Sev.Warn; x.From = "Added by another program"; }
                    else if (amo) { x.Sev = Sev.Good; x.From = "Firefox Add-ons"; }
                    else if (Num(a, "signedState", 0) == 2) { x.Sev = Sev.Info; x.From = "Signed by Mozilla, not listed on Firefox Add-ons"; }
                    else { x.Sev = Sev.Warn; x.From = "Not from Firefox Add-ons"; }
                    x.Reach = Reach(Strings(Get(a, "userPermissions"), "origins").Concat(Strings(Get(a, "userPermissions"), "permissions")));
                    list.Add(x);
                }
            }
            return list;
        }

        // Opens the extension's page in its browser, as the signed-in user (not as administrator).
        public static string Open(BrowserExt x)
        {
            if (x.Exe == null) return L.F("Couldn't find {0}'s program file. Open its extensions page yourself: {1}", x.Browser, x.Page);
            string args = x.Browser == "Firefox" ? x.Page : "--profile-directory=\"" + x.ProfileDir + "\" \"" + x.Page + "\"";
            return Unelevated.Start(x.Exe, args) ? null : L.F("Couldn't open {0}. Open its extensions page yourself: {1}", x.Browser, x.Page);
        }
    }
}
