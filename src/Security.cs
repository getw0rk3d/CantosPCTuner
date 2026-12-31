using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PCTuner
{
    // The security check-up: reads Windows' protections and changes nothing. Each finding's Area is the
    // check's name (Firewall, Secure Boot…); the Overview shows them under "Security".
    static class Security
    {
        const RegistryHive LM = RegistryHive.LocalMachine;
        const RegistryView V64 = RegistryView.Registry64;

        public static List<Finding> Checks(List<InstalledProgram> programs, bool antivirus)
        {
            var f = new List<Finding>();
            Add(f, () => WindowsSupportNow());
            if (antivirus) foreach (var x in Antivirus("Antivirus")) f.Add(x);
            if (antivirus) Add(f, () => Defender.LastScan(Defender.Read(false), DateTime.Now));
            Add(f, Firewall);
            Add(f, SmartScreen);
            Add(f, Uac);
            Add(f, BitLocker);
            Add(f, SecureBoot);
            Add(f, Tpm);
            Add(f, MemoryIntegrity);
            Add(f, RemoteDesktop);
            Add(f, Smb1);
            Add(f, AutoSignIn);
            try { f.AddRange(Risky(programs ?? PCTuner.Programs.List())); } catch (Exception ex) { Util.Log("Risky programs check failed: " + ex.Message); }
            f.AddRange(Hijack.Checks());
            return f;
        }

        static void Add(List<Finding> f, Func<Finding> check)
        {
            try { var x = check(); if (x != null) f.Add(x); }
            catch (Exception ex) { Util.Log("Security check failed: " + ex.Message); }
        }

        // "13 October 2026" / "13 de octubre de 2026"
        public static string Date(DateTime d) { return d.ToString(L.Es ? "d 'de' MMMM 'de' yyyy" : "d MMMM yyyy", L.Es ? L.Culture : CultureInfo.GetCultureInfo("en-GB")); }

        // What the Action buttons open. All of them only open a Windows page; nothing is changed here.
        public static void OpenFix(string what)
        {
            if (what.StartsWith("browser|", StringComparison.Ordinal))
            {
                // browser|<exe>|<page>: opens the browser's own settings or policy page, as the signed-in user.
                var p = what.Split('|');
                if (p.Length >= 3) try { Unelevated.Start(p[1], p[2]); } catch (Exception ex) { Util.Log("Couldn't open " + p[2] + ": " + ex.Message); }
                return;
            }
            switch (what)
            {
                case "network": Util.Open("windowsdefender://network"); break;
                case "hosts": System.Diagnostics.Process.Start(Util.Sys("notepad.exe"), "\"" + Hijack.HostsPath + "\""); break;
                case "proxy": Util.Open("ms-settings:network-proxy"); break;
                case "threat": Util.Open("windowsdefender://threat"); break;
                case "coreisolation": Util.Open("windowsdefender://coreisolation"); break;
                case "appbrowser": Util.Open("windowsdefender://appbrowser"); break;
                case "devicesecurity": Util.Open("windowsdefender://devicesecurity"); break;
                case "update": Util.Open("ms-settings:windowsupdate"); break;
                case "rdp": Util.Open("ms-settings:remotedesktop"); break;
                case "uac": Util.Open(Util.Sys("UserAccountControlSettings.exe")); break;
                case "features": Util.Open(Util.Sys("OptionalFeatures.exe")); break;
                case "netplwiz": Util.Open(Util.Sys("netplwiz.exe")); break;
                case "recoverykey": Util.Open("https://account.microsoft.com/devices/recoverykey"); break;
                case "bitlocker":
                    if (File.Exists(Util.Sys("BitLockerWizardElev.exe")) || File.Exists(Util.Sys("fvecpl.dll")))
                        try { System.Diagnostics.Process.Start(Util.Sys("control.exe"), "/name Microsoft.BitLockerDriveEncryption"); break; } catch { }
                    Util.Open("ms-settings:deviceencryption");
                    break;
            }
        }

        // ---------- Windows version support ----------

        class Release { public int Build; public DateTime? Home, Ent; public Release(int b, DateTime? h, DateTime? e) { Build = b; Home = h; Ent = e; } }

        static DateTime D(int y, int m, int d) { return new DateTime(y, m, d); }

        // When each version stops getting security updates (Microsoft's lifecycle pages, checked December 2026).
        // Home/Pro get 24 months, Enterprise/Education 36. Windows 10 22H2's Home date includes the free extra year.
        static readonly Release[] Releases =
        {
            new Release(19045, D(2026, 10, 13), D(2025, 10, 14)),   // Windows 10 22H2
            new Release(22000, D(2023, 10, 10), D(2024, 10, 8)),    // Windows 11 21H2
            new Release(22621, D(2024, 10, 8), D(2025, 10, 14)),    // 22H2
            new Release(22631, D(2025, 11, 11), D(2026, 11, 10)),   // 23H2
            new Release(26100, D(2026, 10, 13), D(2027, 10, 12)),   // 24H2
            new Release(26200, D(2027, 10, 12), D(2028, 10, 10)),   // 25H2
            new Release(26300, null, null),                          // 26H2: no date published yet
        };

        // Long-term (LTSC) editions: { build, Enterprise LTSC end, IoT LTSC end }
        static readonly Release[] Ltsc =
        {
            new Release(10240, D(2025, 10, 14), D(2025, 10, 14)),
            new Release(14393, D(2026, 10, 13), D(2026, 10, 13)),
            new Release(17763, D(2029, 1, 9), D(2029, 1, 9)),
            new Release(19044, D(2027, 1, 12), D(2032, 1, 13)),
            new Release(26100, D(2029, 10, 9), D(2034, 10, 10)),
        };

        static Finding WindowsSupportNow()
        {
            using (var b = RegistryKey.OpenBaseKey(LM, V64))
            using (var k = b.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            {
                if (k == null) return null;
                int build;
                int.TryParse(Util.RegStr(k, "CurrentBuild") ?? "", out build);
                return WindowsSupport(build, Util.RegStr(k, "DisplayVersion") ?? Util.RegStr(k, "ReleaseId") ?? "", Util.RegStr(k, "EditionID") ?? "", DateTime.Today);
            }
        }

        public static Finding WindowsSupport(int build, string version, string edition, DateTime today)
        {
            const string A = "Windows version";
            if (build <= 0 || edition.IndexOf("Server", StringComparison.OrdinalIgnoreCase) >= 0) return null;
            string name = (build >= 22000 ? "Windows 11" : "Windows 10") + (version.Length > 0 ? " " + version : "");
            bool ltsc = edition.EndsWith("S", StringComparison.Ordinal) && edition.IndexOf("Enterprise", StringComparison.OrdinalIgnoreCase) >= 0;
            bool ent = !ltsc && (edition.IndexOf("Enterprise", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 (edition.IndexOf("Education", StringComparison.OrdinalIgnoreCase) >= 0 && edition.IndexOf("Professional", StringComparison.OrdinalIgnoreCase) < 0));
            DateTime? end = null; bool known = false;
            if (ltsc)
            {
                name += " LTSC";
                var r = Ltsc.FirstOrDefault(x => x.Build == build);
                if (r != null) { known = true; end = edition.StartsWith("IoT", StringComparison.OrdinalIgnoreCase) ? r.Ent : r.Home; }
            }
            else
            {
                var r = Releases.FirstOrDefault(x => x.Build == build);
                if (r != null) { known = true; end = ent ? r.Ent : r.Home; }
                else if (build < 19045) { known = true; end = D(2023, 6, 13); }   // every older Windows 10 version has ended
            }
            if (known && end.HasValue && today >= end.Value)
                return new Finding(Sev.Bad, A, L.F("{0} no longer gets security updates", name),
                    L.F("Its security updates ended on {0}.", Date(end.Value)) + " " +
                    (build < 22000 && !ltsc ? L.T("Upgrade to Windows 11 if this PC can run it (Windows Update offers it for free), or ask the PC maker what's possible.")
                                            : L.T("Install the newest Windows version from Windows Update: it's free and keeps your apps and files.")), null).WithFix("sec:update", "Update");
            if (known && end.HasValue && (end.Value - today).TotalDays <= 120)
                return new Finding(Sev.Warn, A, L.F("{0}: security updates end on {1}", name, Date(end.Value)),
                    L.T("Install the newest Windows version from Windows Update before then: it's free and keeps your apps and files."), null).WithFix("sec:update", "Update");
            return new Finding(Sev.Good, A, end.HasValue ? L.F("{0} gets security updates until {1}", name, Date(end.Value)) : L.F("{0} gets security updates", name),
                end.HasValue ? "" : L.T("Microsoft hasn't published this version's end date yet."), null);
        }

        // ---------- Antivirus (Security Center) ----------

        public static List<Finding> Antivirus(string area)
        {
            var f = new List<Finding>();
            var avs = Util.Wmi("SELECT displayName, productState FROM AntiVirusProduct", @"root\SecurityCenter2");
            bool anyOn = false;
            foreach (var o in avs)
            {
                int st = Convert.ToInt32(o["productState"] ?? 0);
                bool on = ((st >> 12) & 0xF) == 1, fresh = ((st >> 4) & 0xF) == 0;
                string n = Util.Prop(o, "displayName");
                if (on) anyOn = true;
                if (on && !fresh) f.Add(new Finding(Sev.Warn, area, L.F("{0} is out of date", n), "Open it and update its virus definitions.", null).WithFix("url:windowsdefender:", "Open"));
                else if (on) f.Add(new Finding(Sev.Good, area, L.F("{0} is on and up to date", n), "", null));
            }
            if (avs.Count > 0 && !anyOn) f.Add(new Finding(Sev.Bad, area, "No antivirus is switched on", "Open Windows Security and turn on real-time protection.", null).WithFix("url:windowsdefender:", "Open").Always());
            return f;
        }

        // ---------- Windows protections ----------

        static int? Dword(string path, string name)
        {
            object v = Util.RegVal(LM, V64, path, name);
            return v is int ? (int?)(int)v : null;
        }

        static Finding Firewall()
        {
            const string A = "Firewall";
            // A firewall from another company replaces Windows' own.
            var other = Util.Wmi("SELECT displayName, productState FROM FirewallProduct", @"root\SecurityCenter2")
                            .Where(o => ((Convert.ToInt32(o["productState"] ?? 0) >> 12) & 0xF) == 1).Select(o => Util.Prop(o, "displayName")).ToList();
            if (other.Count > 0) return new Finding(Sev.Good, A, L.F("{0} is on", string.Join(", ", other)), "", null);
            int? start = Dword(@"SYSTEM\CurrentControlSet\Services\mpssvc", "Start");
            if (start == 4) return new Finding(Sev.Bad, A, "The firewall service is turned off", "Windows Firewall can't run. Other PCs on the network can reach this one's shared folders and services.", null).WithFix("sec:network", "Open").Always();
            var off = new List<string>();
            foreach (var p in new[] { new[] { "StandardProfile", "PrivateProfile", "private" }, new[] { "PublicProfile", "PublicProfile", "public" } })
            {
                int? pol = Dword(@"SOFTWARE\Policies\Microsoft\WindowsFirewall\" + p[1], "EnableFirewall");
                int? loc = Dword(@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\" + p[0], "EnableFirewall");
                if ((pol ?? loc ?? 1) == 0) off.Add(L.T(p[2]));
            }
            if (off.Count > 0)
                return new Finding(Sev.Bad, A, L.F("The firewall is off for {0} networks", string.Join(L.T(" and "), off)),
                    "Turn it back on in Windows Security. With it off, other devices on the same Wi-Fi can reach this PC.", null).WithFix("sec:network", "Turn on…").Always();
            return new Finding(Sev.Good, A, "Windows Firewall is on", "", null);
        }

        static Finding SmartScreen()
        {
            const string A = "SmartScreen";
            int? pol = Dword(@"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen");
            string val = Util.RegVal(LM, V64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled") as string;
            if (pol == 0 || (pol == null && string.Equals(val, "Off", StringComparison.OrdinalIgnoreCase)))
                return new Finding(Sev.Warn, A, "SmartScreen is off for apps and files", "It warns before you open a downloaded app that's unknown or known to be harmful. Turn on \"Check apps and files\" in Windows Security.", null).WithFix("sec:appbrowser", "Turn on…");
            return new Finding(Sev.Good, A, "SmartScreen checks downloaded apps", "", null);
        }

        static Finding Uac()
        {
            const string A = "User Account Control";
            const string P = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";
            if (Dword(P, "EnableLUA") == 0)
                return new Finding(Sev.Bad, A, "User Account Control is off", "Every program runs with full control of the PC, so anything harmful can change Windows without asking. Turn it back on (needs a restart).", null).WithFix("sec:uac", "Open");
            if (Dword(P, "ConsentPromptBehaviorAdmin") == 0)
                return new Finding(Sev.Warn, A, "User Account Control never asks", "Programs get administrator rights without the \"Do you want to allow…\" question. Move the slider back to the default.", null).WithFix("sec:uac", "Open");
            return new Finding(Sev.Good, A, "User Account Control asks before changes", "", null);
        }

        // System.Volume.BitLockerProtection: 1 on, 2 off, 3 encrypting, 4 decrypting, 5 paused, 6 on (locked), 8 waiting for activation.
        public static int BitLockerState(string drive)
        {
            int v = 0;
            Util.Sta(() =>
            {
                var t = Type.GetTypeFromProgID("Shell.Application");
                if (t == null) return;
                object sh = Activator.CreateInstance(t);
                try
                {
                    object ns = t.InvokeMember("NameSpace", BindingFlags.InvokeMethod, null, sh, new object[] { drive });
                    if (ns == null) return;
                    object self = ns.GetType().InvokeMember("Self", BindingFlags.GetProperty, null, ns, null);
                    object p = self.GetType().InvokeMember("ExtendedProperty", BindingFlags.InvokeMethod, null, self, new object[] { "System.Volume.BitLockerProtection" });
                    if (p != null) v = Convert.ToInt32(p);
                }
                finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(sh); }
            });
            return v;
        }

        static Finding BitLocker()
        {
            const string A = "Drive encryption";
            string sys = Path.GetPathRoot(Environment.SystemDirectory);   // "C:\"
            string d = sys.TrimEnd('\\');
            int s = BitLockerState(sys);
            if (s == 1 || s == 6)
                return new Finding(Sev.Good, A, L.F("Drive {0} is encrypted (BitLocker)", d), "Keep the recovery key somewhere safe: without it you can't get your files back if Windows asks for it. Yours may be saved in your Microsoft account.", null).WithFix("sec:recoverykey", "See the key");
            if (s == 3) return new Finding(Sev.Good, A, L.F("Drive {0} is being encrypted", d), "BitLocker is working through the drive. You can keep using the PC.", null);
            if (s == 5) return new Finding(Sev.Warn, A, L.F("BitLocker is paused on drive {0}", d), "It's often paused for a BIOS or Windows update and should resume after a restart. If it stays paused, resume it in BitLocker settings.", null).WithFix("sec:bitlocker", "Open");
            if (s == 8) return new Finding(Sev.Info, A, L.F("Drive {0}: encryption is waiting to be turned on", d), "Device encryption finishes when you sign in with a Microsoft account (that's also where the recovery key is saved).", null).WithFix("sec:bitlocker", "Open");
            if (s == 2 || s == 4)
                return new Finding(Sev.Info, A, L.F("Drive {0} isn't encrypted", d), "If this PC is lost or stolen, anyone can take the drive out and read your files. Turn on BitLocker (Pro) or device encryption (Home) if your PC supports it. Save the recovery key first.", null).WithFix("sec:bitlocker", "Open");
            return null;   // no BitLocker on this PC
        }

        static Finding SecureBoot()
        {
            const string A = "Secure Boot";
            const string P = @"SYSTEM\CurrentControlSet\Control\SecureBoot";
            int? on = Dword(P + @"\State", "UEFISecureBootEnabled");
            if (on == null) return new Finding(Sev.Info, A, "Secure Boot isn't available", "The PC starts in old BIOS (legacy) mode. Windows 11 and some games' anti-cheat expect UEFI with Secure Boot.", null);
            if (on == 0) return new Finding(Sev.Info, A, "Secure Boot is off", "It stops harmful software from loading before Windows. Turn it on in the PC's UEFI (BIOS) settings; some games' anti-cheat need it.", null);
            // Microsoft's 2011 Secure Boot certificates expired in 2026; Windows Update puts in the 2023 ones.
            string ca = Util.RegVal(LM, V64, P + @"\Servicing", "UEFICA2023Status") as string;
            if (ca != null && !ca.Equals("Updated", StringComparison.OrdinalIgnoreCase))
                return new Finding(Sev.Info, A, "Secure Boot certificates not updated yet", "Microsoft's original Secure Boot certificates expired in 2026. Windows Update installs the new ones; keep Windows and the PC's BIOS up to date.", null).WithFix("sec:update", "Open");
            return new Finding(Sev.Good, A, "Secure Boot is on", "", null);
        }

        // The TPM: its name in Windows' own language, whether it's 2.0, and how it's doing. Null when there's none.
        internal static Tuple<string, bool, string> Chip()
        {
            return Util.Wmi("SELECT Name, Status, HardwareID, CompatibleID FROM Win32_PnPEntity WHERE PNPClass = 'SecurityDevices'")
                       .Select(o => ChipOf(Util.Prop(o, "Name"), ((o["HardwareID"] as string[]) ?? new string[0]).Concat((o["CompatibleID"] as string[]) ?? new string[0]), Util.Prop(o, "Status"))).FirstOrDefault(x => x != null);
        }
        // "Trusted Platform Module 2.0" is "Módulo de plataforma segura 2.0" in Spanish: the number MSFT0101 is the same everywhere.
        internal static Tuple<string, bool, string> ChipOf(string name, IEnumerable<string> ids, string status)
        {
            string n = name ?? ""; bool two = ids.Any(x => x.IndexOf("MSFT0101", StringComparison.OrdinalIgnoreCase) >= 0 || x.IndexOf("VEN_MSFT&DEV_0101", StringComparison.OrdinalIgnoreCase) >= 0), old = ids.Any(x => x.IndexOf("PNP0C31", StringComparison.OrdinalIgnoreCase) >= 0);
            if (!two && !old && n.IndexOf("Trusted Platform", StringComparison.OrdinalIgnoreCase) < 0) return null;
            return Tuple.Create(n.Length > 0 ? n : two ? "TPM 2.0" : "TPM", two || !old && !n.Contains("1.2"), status ?? "OK");
        }

        static Finding Tpm()
        {
            const string A = "TPM";
            var t = Chip();
            if (t == null && Util.NoWmi) return null;
            if (t == null) return new Finding(Sev.Info, A, "No TPM found", "Windows 11, BitLocker and Windows Hello use the TPM security chip. Many PCs have one switched off in the UEFI (BIOS) settings: fTPM on AMD, PTT on Intel.", null);
            string name = t.Item1, status = t.Item3;
            if (!status.Equals("OK", StringComparison.OrdinalIgnoreCase))
                return new Finding(Sev.Warn, A, L.F("The TPM has a problem ({0})", L.T(status)), "Check it in Windows Security → Device security. A BIOS update often fixes it.", null).WithFix("sec:devicesecurity", "Open");
            if (!t.Item2) return new Finding(Sev.Info, A, "The TPM is version 1.2", "Windows 11 asks for TPM 2.0. Some PCs can switch to 2.0 with a BIOS update.", null);
            return new Finding(Sev.Good, A, L.F("{0} is ready", name), "", null);
        }

        static Finding MemoryIntegrity()
        {
            const string A = "Memory integrity";
            int? on = Dword(@"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled");
            bool running = false, known = false;
            foreach (var o in Util.Wmi("SELECT SecurityServicesRunning FROM Win32_DeviceGuard", @"root\Microsoft\Windows\DeviceGuard"))
            {
                known = true;
                var a = o["SecurityServicesRunning"] as Array;
                if (a != null) foreach (var x in a) if (Convert.ToInt32(x) == 2) running = true;
            }
            if (running) return new Finding(Sev.Good, A, "Memory integrity is on", "", null);
            if (on == 1 && known) return new Finding(Sev.Info, A, "Memory integrity starts after a restart", "It's turned on but not running yet.", null);
            return new Finding(Sev.Info, A, "Memory integrity is off", "It stops harmful drivers from taking over Windows. Windows Security lists any old driver that blocks it. It can cost a few percent in games.", null).WithFix("sec:coreisolation", "Open");
        }

        static Finding RemoteDesktop()
        {
            const string A = "Remote Desktop";
            if (Dword(@"SYSTEM\CurrentControlSet\Control\Terminal Server", "fDenyTSConnections") != 0) return null;
            if (Dword(@"SYSTEM\CurrentControlSet\Control\Terminal Server\WinStations\RDP-Tcp", "UserAuthentication") == 0)
                return new Finding(Sev.Warn, A, "Remote Desktop is on without sign-in protection", "Network Level Authentication is off, so anyone on the network reaches the sign-in screen. Turn Remote Desktop off if you don't use it.", null).WithFix("sec:rdp", "Open");
            return new Finding(Sev.Info, A, "Remote Desktop is on", "Others on the network can sign in to this PC with an account's password. Turn it off if you don't use it.", null).WithFix("sec:rdp", "Open");
        }

        static Finding Smb1()
        {
            int? start = Dword(@"SYSTEM\CurrentControlSet\Services\mrxsmb10", "Start");
            if (start == null || start == 4) return null;
            return new Finding(Sev.Warn, "File sharing", "Old file sharing (SMB 1.0) is on", "WannaCry and other worms spread through it. Turn off \"SMB 1.0/CIFS File Sharing Support\" in Windows features, unless a very old NAS or printer needs it.", null).WithFix("sec:features", "Open");
        }

        static Finding AutoSignIn()
        {
            // Only whether a password value exists: its contents are never read.
            using (var b = RegistryKey.OpenBaseKey(LM, V64))
            using (var k = b.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon"))
            {
                if (k == null || !k.GetValueNames().Contains("DefaultPassword", StringComparer.OrdinalIgnoreCase)) return null;
                return new Finding(Sev.Warn, "Sign-in", "A password is saved for automatic sign-in", "Windows signs in by itself with a password kept as plain text in the registry, where programs can read it. Turn automatic sign-in off, or set it up again with Sysinternals Autologon (which hides the password).", null).WithFix("sec:netplwiz", "Open");
            }
        }

        // ---------- Programs that no longer get security fixes ----------

        class Rule
        {
            public Regex Name; public Version Below; public Sev Sev; public string Title, Detail, Page;
        }

        static readonly Rule[] Rules =
        {
            new Rule { Name = new Regex(@"^Adobe Flash Player", RegexOptions.IgnoreCase), Sev = Sev.Warn, Title = "{0} is still installed", Detail = "Adobe ended Flash in 2020 and it gets no security fixes. Nothing needs it any more: uninstall it.", Page = "programs" },
            new Rule { Name = new Regex(@"^Adobe Shockwave", RegexOptions.IgnoreCase), Sev = Sev.Warn, Title = "{0} is still installed", Detail = "Adobe ended Shockwave in 2019 and it gets no security fixes. Uninstall it.", Page = "programs" },
            new Rule { Name = new Regex(@"^QuickTime\b", RegexOptions.IgnoreCase), Sev = Sev.Warn, Title = "{0} is still installed", Detail = "Apple stopped QuickTime for Windows in 2016 and it has known security holes. Uninstall it.", Page = "programs" },
            new Rule { Name = new Regex(@"^Microsoft Silverlight", RegexOptions.IgnoreCase), Sev = Sev.Warn, Title = "{0} is still installed", Detail = "Silverlight stopped getting security fixes in October 2021. Uninstall it.", Page = "programs" },
            new Rule { Name = new Regex(@"^Java(\(TM\))?\s*[1-7]\b", RegexOptions.IgnoreCase), Sev = Sev.Warn, Title = "{0} is out of date", Detail = "This old Java gets no security fixes. Uninstall it, and install a current Java only if a program asks for it.", Page = "programs" },
            new Rule { Name = new Regex(@"^Adobe (Acrobat( Reader)?|Reader) (X|XI|[89]|1[01]|2015|2017|2020)\b", RegexOptions.IgnoreCase), Sev = Sev.Warn, Title = "{0} no longer gets security fixes", Detail = "PDFs from strangers can attack it. Uninstall it and use the free Adobe Acrobat Reader, or your browser, to open PDFs.", Page = "programs" },
            new Rule { Name = new Regex(@"^WinRAR\b", RegexOptions.IgnoreCase), Below = new Version(7, 13), Sev = Sev.Warn, Title = "{0} has a known security hole", Detail = "Versions before 7.13 can be tricked by a booby-trapped archive into putting files anywhere, such as the Startup folder. Update WinRAR.", Page = "programs:1" },
            new Rule { Name = new Regex(@"^7-Zip\b", RegexOptions.IgnoreCase), Below = new Version(25, 0), Sev = Sev.Warn, Title = "{0} has known security holes", Detail = "Versions before 25.00 can be attacked through booby-trapped archives. Update 7-Zip.", Page = "programs:1" },
        };

        static readonly Regex Office = new Regex(@"^Microsoft (Office|Visio|Project|Word|Excel|PowerPoint|Outlook|Access|Publisher|OneNote)\b.*\b(2003|2007|2010|2013|2016|2019|2021)\b", RegexOptions.IgnoreCase);
        static readonly Regex OfficePart = new Regex(@"Interop|Runtime|Redistributable|Proofing|Language|Viewer|Engine|Shared|Web Components|Validation|Converter|Add-?in|Tools|MUI|Click-to-Run|Primary", RegexOptions.IgnoreCase);
        static readonly Dictionary<string, DateTime> OfficeEnd = new Dictionary<string, DateTime>
        {
            { "2003", D(2014, 4, 8) }, { "2007", D(2017, 10, 10) }, { "2010", D(2020, 10, 13) }, { "2013", D(2023, 4, 11) },
            { "2016", D(2025, 10, 14) }, { "2019", D(2025, 10, 14) }, { "2021", D(2026, 10, 13) }
        };

        public static List<Finding> Risky(IEnumerable<InstalledProgram> programs) { return Risky(programs, DateTime.Today); }

        public static List<Finding> Risky(IEnumerable<InstalledProgram> programs, DateTime today)
        {
            const string A = "Old programs";
            var f = new List<Finding>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in programs)
            {
                string n = (p.Name ?? "").Trim();
                if (n.Length == 0 || !seen.Add(n)) continue;
                var m = Office.Match(n);
                if (m.Success && !OfficePart.IsMatch(n) && today >= OfficeEnd[m.Groups[2].Value])
                {
                    f.Add(new Finding(Sev.Warn, A, L.F("{0} no longer gets security fixes", n),
                        L.F("Microsoft stopped its security updates on {0}. Documents from strangers can attack it. Move to Office 2024 or Microsoft 365.", Date(OfficeEnd[m.Groups[2].Value])), "programs").About(n));
                    continue;
                }
                foreach (var r in Rules)
                {
                    if (!r.Name.IsMatch(n)) continue;
                    if (r.Below != null)
                    {
                        var v = VersionOf(p);
                        if (v == null || v >= r.Below) break;
                    }
                    f.Add(new Finding(r.Sev, A, L.F(r.Title, n), r.Detail, r.Page).About(n));
                    break;
                }
            }
            return f;
        }

        // "6.24.0" from DisplayVersion, else "6.24" out of "WinRAR 6.24 (64-bit)".
        static Version VersionOf(InstalledProgram p)
        {
            foreach (var s in new[] { p.Version, p.Name })
            {
                var m = Regex.Match(s ?? "", @"(\d+)\.(\d+)");
                if (m.Success) return new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value));
            }
            return null;
        }
    }
}
