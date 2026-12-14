using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PCTuner
{
    // Start-up apps → Background services, Scheduled tasks and Right-click menu: what other companies'
    // programs left running or hooked into Windows. Every change goes into History and can be undone.

    class ServiceItem
    {
        public string Name, Display, Mode, State, Command, Company, Desc, Kind;
        public bool Delayed;
        // sc.exe's word for the current start type
        public string ScMode { get { return Mode == "Disabled" ? "disabled" : Mode == "Manual" ? "demand" : Delayed ? "delayed-auto" : "auto"; } }
        public string ModeText { get { return Mode == "Disabled" ? "Off" : Mode == "Manual" ? "When needed" : Delayed ? "With Windows (delayed)" : "With Windows"; } }
    }

    class TaskItem
    {
        public string Path, Name, Folder, State, When, Command, Company, Kind;
        public bool Enabled { get { return !State.Equals("Disabled", StringComparison.OrdinalIgnoreCase); } }
    }

    class CtxEntry
    {
        public string Kind;            // "Handler" (a shell extension DLL) or "Verb" (a command)
        public string Name, Where, Clsid, File, Company;
        public RegistryHive Hive;
        public List<string> Keys = new List<string>();   // the registry keys that add it (relative to the hive)
        public bool Missing, Enabled = true;
    }

    static class Background
    {
        static string CompanyOf(string file)
        {
            try { return File.Exists(file) ? (FileVersionInfo.GetVersionInfo(file).CompanyName ?? "").Trim() : ""; }
            catch { return ""; }
        }

        static bool IsMicrosoft(string company) { return company.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0; }

        static readonly Regex Updater = new Regex(@"updat", RegexOptions.IgnoreCase);
        static readonly Regex Hardware = new Regex(@"audio|sound|graphic|display|touchpad|bluetooth|wi-?fi|wireless|wlan|lan\b|ethernet|nvidia|realtek|intel|amd|radeon|synaptics|elan|keyboard|mouse|printer|scanner|battery|power|thunderbolt|asus|dell|lenovo|\bhp\b|msi|acer|razer|logitech|corsair|steelseries", RegexOptions.IgnoreCase);
        static readonly Regex Guard = new Regex(@"antivirus|anti-virus|security|defender|firewall|vpn|protect|malware|avast|avg|norton|kaspersky|bitdefender|eset|mcafee|sophos|malwarebytes|trend micro", RegexOptions.IgnoreCase);

        public static string KindOf(string text)
        {
            return Guard.IsMatch(text) ? "Security" : Hardware.IsMatch(text) ? "Hardware" : Updater.IsMatch(text) ? "Updater" : "";
        }

        // ---------- Services ----------

        public static List<ServiceItem> Services()
        {
            var list = new List<ServiceItem>();
            var rows = Util.Wmi("SELECT Name, DisplayName, StartMode, State, PathName, Description, DelayedAutoStart FROM Win32_Service");
            if (rows.Count == 0) rows = Util.Wmi("SELECT Name, DisplayName, StartMode, State, PathName, Description FROM Win32_Service");
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            foreach (var o in rows)
            {
                string cmd = Util.Prop(o, "PathName") ?? "";
                string exe = Util.ExeFromCommand(cmd) ?? "";
                string company = CompanyOf(exe);
                if (IsMicrosoft(company)) continue;
                if (company.Length == 0 && exe.StartsWith(win, StringComparison.OrdinalIgnoreCase)) continue;   // Windows' own
                bool delayed = false;
                try { object d = o["DelayedAutoStart"]; delayed = d is bool && (bool)d; } catch { }
                var s = new ServiceItem
                {
                    Name = Util.Prop(o, "Name") ?? "", Display = Util.Prop(o, "DisplayName") ?? "", Mode = Util.Prop(o, "StartMode") ?? "",
                    State = Util.Prop(o, "State") ?? "", Command = cmd, Company = company, Desc = Util.Prop(o, "Description") ?? "", Delayed = delayed
                };
                if (s.Mode == "Auto") s.Mode = "Automatic";
                s.Kind = KindOf(s.Display + " " + s.Name + " " + company);
                list.Add(s);
            }
            return list;
        }

        // mode: auto, delayed-auto, demand or disabled
        public static string SetService(ServiceItem s, string mode, bool record = true)
        {
            string old = s.ScMode;
            var r = Util.Run(Util.Sys("sc.exe"), "config \"" + s.Name + "\" start= " + mode, 30000);
            if (r.Code != 0) return r.Code == 5 ? L.T("Windows refused (needs administrator, or the service protects itself).") : (r.Out + r.Err).Trim();
            s.Mode = mode == "disabled" ? "Disabled" : mode == "demand" ? "Manual" : "Automatic";
            s.Delayed = mode == "delayed-auto";
            if (record) History.Add("Start-up", L.F("Set service {0} to: {1}", s.Display, L.T(s.ModeText)), s.Name, "service", s.Name + "|" + old);
            else Util.Log("Service " + s.Name + " start type -> " + mode);
            return null;
        }

        public static string UndoService(string data)
        {
            var p = data.Split('|');
            if (p.Length < 2) return "Bad history entry.";
            var r = Util.Run(Util.Sys("sc.exe"), "config \"" + p[0] + "\" start= " + p[1], 30000);
            return r.Code == 0 ? null : (r.Out + r.Err).Trim();
        }

        // ---------- Scheduled tasks ----------

        public static List<TaskItem> Tasks()
        {
            const string script =
                "Get-ScheduledTask | Where-Object { $_.TaskPath -notlike '\\Microsoft\\*' } | ForEach-Object { " +
                "$t = $_; $tr = (@($t.Triggers) | Where-Object { $_ -ne $null } | ForEach-Object { $_.CimClass.CimClassName -replace '^MSFT_Task','' -replace 'Trigger$','' }) -join ','; " +
                "$a = (@($t.Actions) | ForEach-Object { ([string]$_.Execute + ' ' + [string]$_.Arguments).Trim() }) -join ' ; '; " +
                "\"{0}`t{1}`t{2}`t{3}`t{4}`t{5}\" -f $t.TaskPath, $t.TaskName, $t.State, $tr, ($a -replace \"`t\",' '), ([string]$t.Author -replace \"`t\",' ') }";
            var r = Util.PS(script, 120000);
            var list = new List<TaskItem>();
            foreach (var line in r.Out.Split('\n'))
            {
                var f = line.TrimEnd('\r').Split('\t');
                if (f.Length < 6) continue;
                string exe = Util.ExeFromCommand(Environment.ExpandEnvironmentVariables(f[4].Split(new[] { " ; " }, StringSplitOptions.None)[0])) ?? "";
                string company = CompanyOf(exe);
                if (company.Length == 0) company = f[5];
                // Windows' own tips and Microsoft's apps (OneDrive, Edge updates) are left out, like Microsoft's services.
                if (f[0].StartsWith(@"\SoftLanding\", StringComparison.OrdinalIgnoreCase) || IsMicrosoft(company)) continue;
                var t = new TaskItem
                {
                    Folder = f[0], Name = f[1], Path = f[0] + f[1], State = f[2], When = When(f[3]), Command = f[4],
                    Company = company
                };
                t.Kind = KindOf(t.Name + " " + t.Company);
                list.Add(t);
            }
            return list;
        }

        public static string When(string triggers)
        {
            var words = new List<string>();
            foreach (var t in triggers.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string w = t == "Logon" ? "At sign-in" : t == "Boot" ? "At start-up" : t == "Daily" ? "Daily" : t == "Weekly" ? "Weekly" : t == "Time" ? "At set times" :
                           t == "Idle" ? "When idle" : t == "Event" ? "On an event" : t == "SessionStateChange" ? "On lock or unlock" : t == "Registration" ? "When created" : "Other";
                if (!words.Contains(w)) words.Add(w);
            }
            return words.Count == 0 ? L.T("Only when started") : string.Join(", ", words.Select(L.T));
        }

        public static StartupItem AsStartup(TaskItem t) { return new StartupItem { Kind = "Task", TaskPath = t.Path, Name = t.Name, Where = "Scheduled task", Enabled = t.Enabled }; }

        // ---------- Right-click menu ----------

        public class CtxRoot
        {
            public RegistryHive Hive; public string Classes, Blocked;
            public CtxRoot(RegistryHive h, string classes, string blocked) { Hive = h; Classes = classes; Blocked = blocked; }
        }

        public const string BlockedKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked";

        public static List<CtxRoot> Roots()
        {
            return new List<CtxRoot> { new CtxRoot(RegistryHive.LocalMachine, @"SOFTWARE\Classes", BlockedKey), new CtxRoot(RegistryHive.CurrentUser, @"Software\Classes", BlockedKey) };
        }

        static readonly string[][] Menus =
        {
            new[] { "*", "Files" }, new[] { "AllFilesystemObjects", "Files and folders" }, new[] { "Directory", "Folders" }, new[] { "Folder", "Folders" },
            new[] { @"Directory\Background", "Folder background" }, new[] { "DesktopBackground", "Desktop" }, new[] { "Drive", "Drives" }
        };

        public static List<CtxEntry> ContextMenu(List<CtxRoot> roots)
        {
            var handlers = new Dictionary<string, CtxEntry>(StringComparer.OrdinalIgnoreCase);
            var verbs = new List<CtxEntry>();
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var blocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rr in roots)
                using (var bb = RegistryKey.OpenBaseKey(rr.Hive, RegistryView.Registry64))
                using (var bk = bb.OpenSubKey(rr.Blocked))
                    if (bk != null) blocked.UnionWith(bk.GetValueNames());
            foreach (var root in roots)
                using (var b = RegistryKey.OpenBaseKey(root.Hive, RegistryView.Registry64))
                {
                    foreach (var m in Menus)
                    {
                        // Shell extensions: shellex\ContextMenuHandlers\<name> = {CLSID}
                        string hp = root.Classes + "\\" + m[0] + @"\shellex\ContextMenuHandlers";
                        using (var hk = b.OpenSubKey(hp))
                            if (hk != null)
                                foreach (var name in hk.GetSubKeyNames())
                                {
                                    string clsid;
                                    using (var k = hk.OpenSubKey(name)) clsid = k == null ? null : Util.RegStr(k, "");
                                    if (string.IsNullOrEmpty(clsid) || !clsid.StartsWith("{")) clsid = name.StartsWith("{") ? name : clsid;
                                    if (string.IsNullOrEmpty(clsid) || !Regex.IsMatch(clsid.Trim(), @"^\{[0-9A-Fa-f\-]{36}\}$")) continue;
                                    clsid = clsid.Trim().ToUpperInvariant();
                                    string dll = ClsidFile(b, root.Classes, clsid) ?? ClsidFile(b, @"SOFTWARE\Classes", clsid);
                                    CtxEntry e;
                                    if (!handlers.TryGetValue(clsid, out e))
                                    {
                                        string company = dll == null ? "" : CompanyOf(dll);
                                        if (dll == null || IsMicrosoft(company) || (company.Length == 0 && dll.StartsWith(win, StringComparison.OrdinalIgnoreCase) && File.Exists(dll))) continue;
                                        e = new CtxEntry
                                        {
                                            Kind = "Handler", Clsid = clsid, File = dll, Company = company, Hive = root.Hive, Missing = !File.Exists(dll),
                                            Name = ClsidName(b, root.Classes, clsid) ?? (name.StartsWith("{") ? Path.GetFileNameWithoutExtension(dll) : name), Where = "",
                                            Enabled = !blocked.Contains(clsid)
                                        };
                                        handlers[clsid] = e;
                                    }
                                    e.Keys.Add((root.Hive == RegistryHive.LocalMachine ? "HKLM\\" : "HKCU\\") + hp + "\\" + name);
                                    if (!e.Where.Split(new[] { ", " }, StringSplitOptions.None).Contains(m[1])) e.Where = e.Where.Length == 0 ? m[1] : e.Where + ", " + m[1];
                                }
                        // Commands: shell\<verb>\command = "app.exe" "%1"
                        string sp = root.Classes + "\\" + m[0] + @"\shell";
                        using (var sk = b.OpenSubKey(sp))
                            if (sk != null)
                                foreach (var verb in sk.GetSubKeyNames())
                                    using (var vk = sk.OpenSubKey(verb))
                                    using (var ck = vk == null ? null : vk.OpenSubKey("command"))
                                    {
                                        if (ck == null) continue;
                                        string cmd = Util.RegStr(ck, "") ?? "";
                                        string exe = Util.ExeFromCommand(cmd);
                                        if (string.IsNullOrEmpty(exe)) continue;
                                        if (!Path.IsPathRooted(exe)) continue;   // "cmd.exe", "notepad.exe": Windows' own
                                        string company = CompanyOf(exe);
                                        if (IsMicrosoft(company) || (company.Length == 0 && exe.StartsWith(win, StringComparison.OrdinalIgnoreCase) && File.Exists(exe))) continue;
                                        string label = Util.RegStr(vk, "MUIVerb") ?? Util.RegStr(vk, "") ?? verb;
                                        if (label.StartsWith("@")) label = verb;   // a resource string; the key name reads better
                                        verbs.Add(new CtxEntry
                                        {
                                            Kind = "Verb", Name = label.Replace("&", ""), Where = m[1], File = exe, Company = company, Hive = root.Hive, Missing = !File.Exists(exe),
                                            Keys = new List<string> { (root.Hive == RegistryHive.LocalMachine ? "HKLM\\" : "HKCU\\") + sp + "\\" + verb },
                                            Enabled = vk.GetValue("LegacyDisable") == null
                                        });
                                    }
                    }
                }
            // The same command on several menus (Folders and Folder background…) is one row.
            var merged = new List<CtxEntry>();
            foreach (var v in verbs)
            {
                var same = merged.FirstOrDefault(x => x.Name == v.Name && string.Equals(x.File, v.File, StringComparison.OrdinalIgnoreCase) && x.Hive == v.Hive);
                if (same == null) { merged.Add(v); continue; }
                same.Keys.AddRange(v.Keys);
                if (!same.Where.Split(new[] { ", " }, StringSplitOptions.None).Contains(v.Where)) same.Where += ", " + v.Where;
                same.Enabled = same.Enabled && v.Enabled;
            }
            return handlers.Values.Concat(merged).OrderByDescending(e => e.Missing).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static string ClsidFile(RegistryKey b, string classes, string clsid)
        {
            using (var k = b.OpenSubKey(classes + @"\CLSID\" + clsid + @"\InprocServer32"))
            {
                if (k == null) return null;
                string f = (Util.RegStr(k, "") ?? "").Trim().Trim('"');
                return f.Length == 0 ? null : Environment.ExpandEnvironmentVariables(f);
            }
        }

        static string ClsidName(RegistryKey b, string classes, string clsid)
        {
            using (var k = b.OpenSubKey(classes + @"\CLSID\" + clsid))
            {
                string n = k == null ? null : Util.RegStr(k, "");
                return string.IsNullOrWhiteSpace(n) || n.StartsWith("@") ? null : n.Trim();
            }
        }

        static RegistryKey Open(string full, bool write)
        {
            var hive = full.StartsWith("HKLM\\") ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
            var b = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            return write ? b.CreateSubKey(full.Substring(5)) : b.OpenSubKey(full.Substring(5));
        }

        // Turns an entry off or back on. Handlers: Windows' list of blocked shell extensions; commands: LegacyDisable.
        public static string SetCtx(CtxEntry e, bool on, string blockedRoot, bool record = true)
        {
            if (e.Kind == "Handler")
            {
                using (var k = Open(blockedRoot, true))
                {
                    if (on) k.DeleteValue(e.Clsid, false);
                    else k.SetValue(e.Clsid, e.Name, RegistryValueKind.String);
                }
            }
            else
                foreach (var key in e.Keys)
                    using (var k = Open(key, true))
                    {
                        if (on) k.DeleteValue("LegacyDisable", false);
                        else k.SetValue("LegacyDisable", "", RegistryValueKind.String);
                    }
            e.Enabled = on;
            string data = e.Kind + "|" + (on ? "1" : "0") + "|" + (e.Kind == "Handler" ? blockedRoot + "|" + e.Clsid : string.Join("|", e.Keys));
            if (record) History.Add("Start-up", L.F(on ? "Turned on right-click entry {0}" : "Turned off right-click entry {0}", e.Name), e.File, "ctx", data);
            return null;
        }

        public static string UndoCtx(string data)
        {
            var p = data.Split('|');
            if (p.Length < 3) return "Bad history entry.";
            bool turnedOn = p[1] == "1";   // undo does the opposite
            if (p[0] == "Handler") return p.Length < 4 ? "Bad history entry." : SetCtx(new CtxEntry { Kind = "Handler", Clsid = p[3], Name = "" }, !turnedOn, p[2], false);
            return SetCtx(new CtxEntry { Kind = "Verb", Keys = p.Skip(2).ToList() }, !turnedOn, null, false);
        }

        // Removes the menu keys of entries whose program is gone, after exporting them. Returns the backup folder.
        public static string RemoveCtx(List<CtxEntry> entries, Action<string> log)
        {
            string backup = History.NewBackupFolder();
            int n = 0;
            foreach (var e in entries)
                foreach (var key in e.Keys)
                {
                    try
                    {
                        string file = Path.Combine(backup, "menu" + (++n) + ".reg");
                        var r = Util.Run(Util.Sys("reg.exe"), "export \"" + key + "\" \"" + file + "\" /y", 60000);
                        if (r.Code != 0) { log(L.F("Skipped {0}: it couldn't be backed up first.", key)); continue; }
                        var hive = key.StartsWith("HKLM\\") ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
                        using (var b = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64)) b.DeleteSubKeyTree(key.Substring(5), false);
                        log(L.F("Removed registry key {0} (backup: {1})", key, file));
                    }
                    catch (Exception ex) { log(L.F("Could not remove registry key {0}: {1}", key, ex.Message)); }
                }
            return backup;
        }
    }
}
