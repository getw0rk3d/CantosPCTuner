using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace PCTuner
{
    class DeviceIssue { public string Name, Class, Problem, HardwareId, DeviceId; public int Code; public bool Missing; public Sev Sev; }
    class DriverInfo { public string Device, Class, Provider, Version, Inf, Note; public DateTime? Date; public bool Microsoft; }
    class WuUpdate { public string Id, Title, Detail; public bool IsDriver; public int SizeMB; }
    class DriverPackage { public string Published, Original, Provider, Class, ClassId, Version, Folder; public DateTime? Date; public bool InUse, Old; public long Bytes = -1; }
    class KeyComponent { public string Kind, Name, Version, Advice, Link; public DateTime? Date; public Sev Sev; }
    class RuntimeComponent { public string Name, Why, Detail, WingetId, Special; public bool Installed, Important; }

    static class Drivers
    {
        static readonly Dictionary<int, string> Codes = new Dictionary<int, string>
        {
            { 1, "Not set up correctly — driver missing or wrong" }, { 3, "Driver may be damaged, or the PC is low on memory" },
            { 10, "Device can't start" }, { 12, "Not enough free resources" }, { 14, "Needs a restart" },
            { 18, "Drivers need to be reinstalled" }, { 19, "Registry settings are damaged" }, { 21, "Being removed" },
            { 22, "Disabled" }, { 24, "Not present or not working" }, { 28, "Driver not installed (missing driver)" },
            { 29, "Disabled in the BIOS/firmware" }, { 31, "Not working properly — Windows can't load its driver" },
            { 32, "Driver service is disabled" }, { 37, "Driver failed to start" }, { 38, "Old copy of the driver is still loaded" },
            { 39, "Driver is damaged or missing" }, { 40, "Registry information is missing" }, { 41, "Driver loaded but the device wasn't found" },
            { 43, "Device stopped after reporting problems" }, { 47, "Prepared for safe removal" }, { 48, "Driver blocked (known compatibility problem)" },
            { 52, "Driver blocked — its signature can't be verified" }
        };

        internal static string CodeText(int code) { string s; return Codes.TryGetValue(code, out s) ? s : null; }

        public static List<DeviceIssue> ProblemDevices()
        {
            var list = new List<DeviceIssue>();
            foreach (var o in Util.Wmi("SELECT Name, PNPClass, DeviceID, ConfigManagerErrorCode, Status, HardwareID FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0 OR Status = 'Error' OR Status = 'Degraded'"))
            {
                int code = Convert.ToInt32(o["ConfigManagerErrorCode"] ?? 0);
                if (code == 45) continue;
                var d = new DeviceIssue
                {
                    Name = Util.Prop(o, "Name") ?? L.T("(unknown device)"), Class = Util.Prop(o, "PNPClass") ?? "",
                    DeviceId = Util.Prop(o, "DeviceID") ?? "", Code = code
                };
                var hw = o["HardwareID"] as string[];
                d.HardwareId = hw != null && hw.Length > 0 ? hw[0] : d.DeviceId;
                string text;
                d.Problem = Codes.TryGetValue(code, out text) ? text : code == 0 ? L.F("Status: {0} (usually harmless for virtual/system devices)", L.T(Util.Prop(o, "Status"))) : L.F("Problem code {0}", code);
                d.Missing = code == 28 || code == 1 || code == 18 || code == 39;
                d.Sev = code == 0 || code == 22 || code == 14 ? Sev.Info : Sev.Bad;
                list.Add(d);
            }
            return list;
        }

        public static List<DriverInfo> InstalledDrivers()
        {
            var list = new List<DriverInfo>();
            foreach (var o in Util.Wmi("SELECT DeviceName, DeviceClass, DriverProviderName, DriverVersion, DriverDate, InfName FROM Win32_PnPSignedDriver"))
            {
                string name = Util.Prop(o, "DeviceName");
                if (string.IsNullOrEmpty(name)) continue;
                var d = new DriverInfo
                {
                    Device = name, Class = Util.Prop(o, "DeviceClass") ?? "", Provider = Util.Prop(o, "DriverProviderName") ?? "",
                    Version = Util.Prop(o, "DriverVersion") ?? "", Inf = (Util.Prop(o, "InfName") ?? "").ToLowerInvariant(),
                    Date = Util.CimDate(Util.Prop(o, "DriverDate"))
                };
                d.Microsoft = d.Provider.Length == 0 || d.Provider.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) || d.Provider.StartsWith("(") && !Regex.IsMatch(d.Inf, @"^oem\d");   // "(Standard system devices)", in any language
                d.Note = NoteFor(d);
                list.Add(d);
            }
            return list.GroupBy(d => d.Device + "|" + d.Version + "|" + d.Inf).Select(g => g.First())
                       .OrderBy(d => d.Microsoft).ThenBy(d => d.Date ?? DateTime.MaxValue).ToList();
        }

        static string NoteFor(DriverInfo d)
        {
            if (d.Date.HasValue && d.Date.Value.Year < 2006) return "Placeholder date — normal for Intel chipset/system drivers";
            if (d.Class == "DISPLAY") return "Graphics driver — update it with the graphics card maker's app";
            if (!d.Microsoft && d.Date.HasValue && (DateTime.Now - d.Date.Value).TotalDays > 365 * 3) return "Over 3 years old — check the maker's website";
            return "";
        }

        // ---- Windows Update (software and drivers) ----

        public static List<WuUpdate> WindowsUpdates()
        {
            if (!Net.Online()) throw new InvalidOperationException(L.F("{0}: Windows Update needs internet.", Net.NoInternet));
            const string script =
                "$s = New-Object -ComObject Microsoft.Update.Session; $s.ClientApplicationID='Cantos PC Tuner'; $q = $s.CreateUpdateSearcher(); " +
                "$r = $q.Search(\"IsInstalled=0 and IsHidden=0\"); " +
                "foreach ($u in $r.Updates) { $dc=''; $dm=''; $dd=''; if ($u.Type -eq 2) { $dc=[string]$u.DriverClass; $dm=[string]$u.DriverManufacturer; if ($u.DriverVerDate) { $dd=$u.DriverVerDate.ToString('yyyy-MM-dd') } }; " +
                "\"{0}`t{1}`t{2}`t{3}`t{4}`t{5}`t{6}\" -f $u.Identity.UpdateID, $u.Type, ($u.Title -replace \"`t\",' '), $dc, $dm, $dd, [math]::Round($u.MaxDownloadSize/1MB) }";
            var r = Util.PS(script, 600000);
            var list = new List<WuUpdate>();
            foreach (var line in r.Out.Split('\n'))
            {
                var f = line.TrimEnd('\r').Split('\t');
                if (f.Length < 7 || !Regex.IsMatch(f[0], @"^[0-9a-fA-F\-]{36}$")) continue;
                var w = new WuUpdate { Id = f[0], IsDriver = f[1] == "2", Title = f[2] };
                int mb; int.TryParse(f[6], out mb); w.SizeMB = mb;
                w.Detail = w.IsDriver ? string.Join(" · ", new[] { f[3], f[4], f[5] }.Where(x => x.Length > 0)) : "Windows / Microsoft update";
                list.Add(w);
            }
            if (list.Count == 0 && r.Code != 0 && r.Err.Length > 0) throw new InvalidOperationException(L.F("Windows Update check failed: {0}", r.Err.Split('\n')[0]));
            return list;
        }

        public static string InstallScript(IEnumerable<WuUpdate> updates)
        {
            var ids = updates.Where(u => Regex.IsMatch(u.Id, @"^[0-9a-fA-F\-]{36}$")).Select(u => "UpdateID='" + u.Id + "'").ToList();
            if (ids.Count == 0) throw new InvalidOperationException("Nothing to install.");
            return
                "$s = New-Object -ComObject Microsoft.Update.Session; $s.ClientApplicationID='Cantos PC Tuner'; $q = $s.CreateUpdateSearcher(); " +
                "$c = New-Object -ComObject Microsoft.Update.UpdateColl; 'Looking up the selected updates...'; " +
                "$r = $q.Search(\"" + string.Join(" or ", ids) + "\"); " +
                "foreach ($u in $r.Updates) { if (-not $u.EulaAccepted) { $u.AcceptEula() }; [void]$c.Add($u); 'Selected: ' + $u.Title } " +
                "if ($c.Count -eq 0) { 'Nothing found to install (maybe already installed).'; return } " +
                "'Downloading...'; $d = $s.CreateUpdateDownloader(); $d.Updates = $c; $dr = $d.Download(); " +
                "'Installing...'; $i = $s.CreateUpdateInstaller(); $i.Updates = $c; $ir = $i.Install(); " +
                "$names = @('Not started','In progress','Succeeded','Succeeded with errors','Failed','Cancelled'); " +
                "for ($k = 0; $k -lt $c.Count; $k++) { $c.Item($k).Title + '  ->  ' + $names[$ir.GetUpdateResult($k).ResultCode] } " +
                "if ($ir.RebootRequired) { 'RESTART NEEDED to finish installing.' } else { 'Finished.' }";
        }

        // ---- Old driver packages in the Driver Store ----

        public static List<DriverPackage> DriverStore(List<DriverInfo> installed, CancellationToken ct)
        {
            var list = new List<DriverPackage>();
            var r = Util.Run(Util.Sys("pnputil.exe"), "/enum-drivers", 180000);
            list = ParseStore(r.Out);
            var inUse = new HashSet<string>(installed.Select(d => d.Inf), StringComparer.OrdinalIgnoreCase);
            foreach (var p in list) p.InUse = inUse.Contains(p.Published);

            // Find each package's folder (its name carries the architecture: name.inf_amd64_hash).
            string repo = Util.Sys(@"DriverStore\FileRepository");
            var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in list)
            {
                if (ct.IsCancellationRequested) break;
                try
                {
                    foreach (var dir in Directory.GetDirectories(repo, p.Original + "_*"))
                    {
                        if (claimed.Contains(dir)) continue;
                        string inf = Path.Combine(dir, p.Original);
                        if (!File.Exists(inf)) continue;
                        var m = Regex.Match(File.ReadAllText(inf), @"^\s*DriverVer\s*=\s*([^,\r\n]*),\s*([0-9.]+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                        if (m.Success && ParseVer(m.Groups[2].Value.Trim()) == ParseVer(p.Version)) { p.Folder = dir; claimed.Add(dir); break; }
                    }
                }
                catch { }
            }

            if (installed.Count == 0) return list;   // which ones are in use isn't known: none counts as old
            foreach (var g in list.GroupBy(p => (p.Original + "|" + p.Provider + "|" + Arch(p.Folder, p.Original)).ToLowerInvariant()))
            {
                var items = g.ToList();
                if (items.Count < 2) continue;
                // Print drivers are used by printer queues, which this check can't see; Microsoft's own are serviced by Windows.
                if (items.Any(p => p.Folder == null || ForPrinter(p) || (p.Provider ?? "").StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase))) continue;
                var newest = items.OrderByDescending(p => ParseVer(p.Version)).ThenByDescending(p => p.Date ?? DateTime.MinValue).First();
                foreach (var p in items)
                    if (p != newest && !p.InUse && ParseVer(p.Version) <= ParseVer(newest.Version)) p.Old = true;
            }
            foreach (var p in list.Where(x => x.Old && x.Folder != null)) p.Bytes = Fs.DirSize(p.Folder, ct);
            return list.OrderByDescending(p => p.Old).ThenBy(p => p.Original, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // pnputil speaks Windows' own language, so the lines are known by what's in them: oem12.inf, then the maker's own name,
        // who made it and what kind it is, and further down {the kind's number} and "05/16/2023 1.3.40.14".
        internal static List<DriverPackage> ParseStore(string text)
        {
            var list = new List<DriverPackage>(); DriverPackage cur = null; int at = 0;
            foreach (var raw in (text ?? "").Split('\n'))
            {
                string line = raw.Trim(); if (line.Length == 0) { cur = null; continue; }
                int c = line.IndexOfAny(new[] { ':', '\uFF1A' }); if (c < 0) continue; string v = line.Substring(c + 1).Trim();
                if (cur == null) { if (!ValidOem(v)) continue; cur = new DriverPackage { Published = v.ToLowerInvariant() }; list.Add(cur); at = 0; continue; }
                at++;
                if (at == 1) cur.Original = v; else if (at == 2) cur.Provider = v; else if (at == 3) cur.Class = v;
                else if (cur.ClassId == null && Regex.IsMatch(v, @"^\{[0-9A-Fa-f-]{36}\}$")) cur.ClassId = v.ToLowerInvariant();
                else if (cur.Version == null)
                {
                    var m = Regex.Match(v, @"^(\d{1,4}[./-]\s?\d{1,2}[./-]\s?\d{1,4})\.?\s+(\d+(?:\.\d+)+)$"); DateTime dt; if (!m.Success) continue;
                    cur.Version = m.Groups[2].Value; if (DateTime.TryParseExact(m.Groups[1].Value, "MM/dd/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt) || DateTime.TryParse(m.Groups[1].Value, L.Region, DateTimeStyles.None, out dt)) cur.Date = dt;
                }
            }
            return list.Where(p => !string.IsNullOrEmpty(p.Original) && p.Version != null).ToList();
        }

        // Windows' numbers for printers, print queues and printer ports.
        static readonly string[] printing = { "{4d36e979-e325-11ce-bfc1-08002be10318}", "{1ed2bbf9-11f0-4084-b21f-ad83a8e6dcdc}", "{4658ee7e-f050-11d1-b6bd-00c04fa372a7}" };
        internal static bool ForPrinter(DriverPackage p) { return p.ClassId == null || printing.Contains(p.ClassId) || (p.Class ?? "").IndexOf("Print", StringComparison.OrdinalIgnoreCase) >= 0; }

        static string Arch(string folder, string original)
        {
            if (folder == null) return "?";
            string rest = Path.GetFileName(folder).Substring(original.Length).TrimStart('_');
            int u = rest.IndexOf('_');
            return u > 0 ? rest.Substring(0, u) : rest;
        }

        static Version ParseVer(string s)
        {
            Version v;
            return Version.TryParse(s ?? "", out v) ? v : new Version(0, 0);
        }

        public static bool ValidOem(string inf) { return inf != null && Regex.IsMatch(inf, @"^oem\d+\.inf$", RegexOptions.IgnoreCase); }

        // ---- Key components (graphics, board, BIOS, CPU platform) ----

        public static string NvidiaVersion(string winVer)
        {
            var parts = (winVer ?? "").Split('.');
            if (parts.Length < 4) return winVer;
            string digits = parts[2] + parts[3].PadLeft(4, '0');
            if (digits.Length < 5) return winVer;
            digits = digits.Substring(digits.Length - 5);
            return digits.Substring(0, 3) + "." + digits.Substring(3);
        }

        internal static string BoardLink(string maker, string product)
        {
            string m = (maker ?? "").ToLowerInvariant();
            string prod = Regex.Replace(product ?? "", @"\s*\(MS-\w+\)", "").Trim();
            if (m.Contains("micro-star") || m.Contains("msi")) return "https://www.msi.com/Motherboard/" + Regex.Replace(prod, @"\s+", "-") + "/support";
            if (m.Contains("asus")) return "https://www.asus.com/support/";
            if (m.Contains("gigabyte")) return "https://www.gigabyte.com/Support";
            if (m.Contains("asrock")) return "https://www.asrock.com/support/index.asp";
            return "https://www.bing.com/search?q=" + Uri.EscapeDataString((maker + " " + prod + " support drivers BIOS").Trim());
        }

        public static List<KeyComponent> KeyComponents(List<DriverInfo> drivers)
        {
            var list = new List<KeyComponent>();
            foreach (var o in Util.Wmi("SELECT Name, DriverVersion, DriverDate, AdapterCompatibility FROM Win32_VideoController"))
            {
                string name = Util.Prop(o, "Name") ?? "Graphics";
                if (Regex.IsMatch(name, "Basic Display|Remote|Parsec|Virtual|Meta Virtual|Mirage", RegexOptions.IgnoreCase)) continue;
                var k = new KeyComponent { Kind = "Graphics card", Name = name, Version = Util.Prop(o, "DriverVersion"), Date = Util.CimDate(Util.Prop(o, "DriverDate")) };
                double age = k.Date.HasValue ? (DateTime.Now - k.Date.Value).TotalDays : 9999;
                string vendor = (Util.Prop(o, "AdapterCompatibility") ?? "") + " " + name;
                if (vendor.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    k.Version = NvidiaVersion(k.Version) + "  (" + k.Version + ")";
                    k.Link = "https://www.nvidia.com/en-us/software/nvidia-app/";
                    k.Advice = age > 60 ? "Open the NVIDIA app → Drivers to get the newest Game Ready driver" : "Recent driver. Keep updating it through the NVIDIA app";
                }
                else if (vendor.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 || vendor.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    k.Link = "https://www.amd.com/en/support/download/drivers.html";
                    k.Advice = age > 60 ? "Update with AMD Software: Adrenalin Edition" : "Recent driver. Keep updating it through AMD Software";
                }
                else if (vendor.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    k.Link = "https://www.intel.com/content/www/us/en/support/detect.html";
                    k.Advice = age > 90 ? "Update with Intel Driver & Support Assistant" : "Recent driver";
                }
                else k.Advice = "Check the maker's website for a newer driver";
                k.Sev = age > 180 ? Sev.Warn : age > 60 ? Sev.Info : Sev.Good;
                list.Add(k);
            }

            var board = Util.Wmi("SELECT Manufacturer, Product FROM Win32_BaseBoard").FirstOrDefault();
            var bios = Util.Wmi("SELECT SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS").FirstOrDefault();
            if (board != null)
            {
                string maker = Util.Prop(board, "Manufacturer"), prod = Util.Prop(board, "Product");
                var k = new KeyComponent { Kind = "Motherboard + BIOS", Name = (maker + " " + prod).Trim(), Link = BoardLink(maker, prod) };
                if (bios != null) { k.Version = "BIOS " + Util.Prop(bios, "SMBIOSBIOSVersion"); k.Date = Util.CimDate(Util.Prop(bios, "ReleaseDate")); }
                double age = k.Date.HasValue ? (DateTime.Now - k.Date.Value).TotalDays : 0;
                k.Advice = age > 730
                    ? L.F("BIOS is from {0}. Check the board's support page for a newer BIOS and chipset/LAN/audio drivers. Only flash a BIOS if it fixes something you need", k.Date.Value.Year)
                    : "Check the board's support page now and then for chipset, LAN and audio drivers";
                k.Sev = age > 730 ? Sev.Info : Sev.Good;
                list.Add(k);
            }

            var cpu = Util.Wmi("SELECT Name, Manufacturer FROM Win32_Processor").FirstOrDefault();
            if (cpu != null)
            {
                string cname = (Util.Prop(cpu, "Name") ?? "").Trim();
                bool intel = (Util.Prop(cpu, "Manufacturer") ?? "").IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0;
                var me = drivers.FirstOrDefault(d => d.Device.IndexOf("Management Engine Interface", StringComparison.OrdinalIgnoreCase) >= 0);
                var k = new KeyComponent { Kind = "Processor + chipset", Name = cname };
                if (intel)
                {
                    k.Link = "https://www.intel.com/content/www/us/en/support/detect.html";
                    if (me != null) { k.Version = "Intel ME " + me.Version; k.Date = me.Date; }
                    k.Advice = "Run Intel Driver & Support Assistant to check chipset, Management Engine, Wi-Fi and Bluetooth drivers";
                    k.Sev = me != null && me.Date.HasValue && (DateTime.Now - me.Date.Value).TotalDays > 730 ? Sev.Info : Sev.Good;
                }
                else
                {
                    k.Link = "https://www.amd.com/en/support/download/drivers.html";
                    k.Advice = "Install the latest AMD chipset drivers for your board's chipset";
                    k.Sev = Sev.Good;
                }
                list.Add(k);
            }

            Func<DriverInfo, bool> real = d => !Regex.IsMatch(d.Device, "Virtual|Tunnel|WAN Miniport|Wi-Fi Direct|Kernel Debug|TAP-|Hyper-V|Loopback|Bluetooth Device \\(|VPN|Tailscale|WireGuard|ZeroTier", RegexOptions.IgnoreCase);
            foreach (var d in drivers.Where(d => d.Class == "NET" && !d.Microsoft && real(d)).Take(3))
                list.Add(new KeyComponent { Kind = "Network", Name = d.Device, Version = d.Version, Date = d.Date, Advice = OldAdvice(d), Sev = OldSev(d), Link = MakerLink(d.Provider) });
            foreach (var d in drivers.Where(d => d.Class == "MEDIA" && !d.Microsoft && real(d)).Take(3))
                list.Add(new KeyComponent { Kind = "Audio", Name = d.Device, Version = d.Version, Date = d.Date, Advice = OldAdvice(d), Sev = OldSev(d), Link = MakerLink(d.Provider) });
            return list;
        }

        static string OldAdvice(DriverInfo d)
        {
            if (!d.Date.HasValue || d.Date.Value.Year < 2006) return "OK";
            double age = (DateTime.Now - d.Date.Value).TotalDays;
            return age > 365 * 3 ? L.F("Over 3 years old — check {0}'s site or your board's support page", d.Provider) : "OK";
        }

        static Sev OldSev(DriverInfo d)
        {
            return d.Date.HasValue && d.Date.Value.Year >= 2006 && (DateTime.Now - d.Date.Value).TotalDays > 365 * 3 ? Sev.Info : Sev.Good;
        }

        static string MakerLink(string provider)
        {
            string p = (provider ?? "").ToLowerInvariant();
            if (p.Contains("intel")) return "https://www.intel.com/content/www/us/en/support/detect.html";
            if (p.Contains("realtek")) return "https://www.realtek.com/Download/List?cate_id=584";
            if (p.Contains("nvidia")) return "https://www.nvidia.com/en-us/software/nvidia-app/";
            if (p.Contains("amd") || p.Contains("advanced micro")) return "https://www.amd.com/en/support/download/drivers.html";
            return "https://www.bing.com/search?q=" + Uri.EscapeDataString(provider + " driver download");
        }

        // ---- Runtimes that apps and games need ----

        public static List<RuntimeComponent> Runtimes(List<InstalledProgram> progs)
        {
            var l = new List<RuntimeComponent>();
            Func<object, bool> one = o => o is int && (int)o == 1;
            object x64 = Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64", "Installed");
            object x86 = Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x86", "Installed");
            l.Add(new RuntimeComponent { Name = "Visual C++ 2015-2022 (64-bit)", Why = "Needed by most apps and games", Important = true, Installed = one(x64), WingetId = "Microsoft.VCRedist.2015+.x64",
                Detail = Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64", "Version") as string });
            l.Add(new RuntimeComponent { Name = "Visual C++ 2015-2022 (32-bit)", Why = "Needed by most apps and games (32-bit ones)", Important = true, Installed = one(x86), WingetId = "Microsoft.VCRedist.2015+.x86",
                Detail = Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x86", "Version") as string });

            var all = Programs.List();
            all.AddRange(progs ?? new List<InstalledProgram>());
            foreach (var y in new[] { "2013", "2012", "2010", "2008", "2005" })
                foreach (var arch in new[] { "x64", "x86" })
                {
                    var hit = all.FirstOrDefault(p => p.Name.IndexOf("Visual C++ " + y, StringComparison.OrdinalIgnoreCase) >= 0
                        && (arch == "x64" ? p.Name.IndexOf("x64", StringComparison.OrdinalIgnoreCase) >= 0 : p.Name.IndexOf("x64", StringComparison.OrdinalIgnoreCase) < 0));
                    l.Add(new RuntimeComponent
                    {
                        Name = "Visual C++ " + y + " (" + (arch == "x64" ? "64-bit" : "32-bit") + ")", Why = "Older games and apps sometimes need it",
                        Installed = hit != null, Detail = hit != null ? hit.Version : "", WingetId = "Microsoft.VCRedist." + y + "." + arch
                    });
                }

            bool dx = File.Exists(Util.Sys("d3dx9_43.dll")) || File.Exists(Path.Combine(Util.W, @"SysWOW64\d3dx9_43.dll"));
            l.Add(new RuntimeComponent { Name = "DirectX End-User Runtime (June 2010)", Why = "Extra DirectX 9/10/11 files many older games need", Installed = dx, Special = "directx" });

            object nf35 = Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\NET Framework Setup\NDP\v3.5", "Install");
            l.Add(new RuntimeComponent { Name = ".NET Framework 3.5", Why = "Some older apps and games need it", Installed = one(nf35), Special = "netfx3" });

            string dn = Path.Combine(Util.PF, @"dotnet\shared\Microsoft.WindowsDesktop.App");
            var vers = Directory.Exists(dn) ? Directory.GetDirectories(dn).Select(Path.GetFileName).OrderBy(v => v).ToList() : new List<string>();
            l.Add(new RuntimeComponent
            {
                Name = ".NET Desktop Runtime 10", Why = "Newer Windows apps built with .NET need it",
                Installed = vers.Any(v => v.StartsWith("10.")), Detail = vers.Count > 0 ? L.F("Installed: {0}", string.Join(", ", vers)) : "None installed",
                WingetId = "Microsoft.DotNet.DesktopRuntime.10"
            });

            string wv = (Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}", "pv") as string)
                     ?? (Util.RegVal(RegistryHive.CurrentUser, RegistryView.Registry64, @"Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}", "pv") as string);
            l.Add(new RuntimeComponent
            {
                Name = "Microsoft Edge WebView2 Runtime", Why = "Many apps (Teams, Discord overlays, installers) use it to show web content", Important = true,
                Installed = !string.IsNullOrEmpty(wv) && wv != "0.0.0.0", Detail = wv ?? "", WingetId = "Microsoft.EdgeWebView2Runtime"
            });
            return l;
        }
    }
}
