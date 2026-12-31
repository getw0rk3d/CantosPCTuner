using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PCTuner
{
    // Every kind of PC: Windows in other languages and regions, tools that answer in them, laptops, AMD, Intel, old and unusual PCs.
    static partial class SelfTest
    {
        static void FifthH() { WordsChecks(); RegionChecks(); LinkChecks(); Fifth((p, pcs) => AnyPcChecks(p, pcs)); }

        // 258. Shortcuts named and placed in any language are read and made; the plain ones read the same as Windows' older way.
        static void LinkChecks()
        {
            var bad = new List<string>(); string dir = Path.Combine(Util.AppDir, "Zqxw O'Neil & \u738B\u4F1F \u0416\u0435\u043D\u044F \u015A"); Directory.CreateDirectory(dir);
            foreach (var name in new[] { "\u539F\u795E\u2122.lnk", "\u0418\u0433\u0440\u0430.lnk", "\u0141\u00F3d\u017A.lnk", "plain.lnk" })
            {
                string f = Path.Combine(dir, name), aim = Path.Combine(dir, Path.GetFileNameWithoutExtension(name) + " tool.exe"); File.WriteAllText(aim, "x"); Lnk.Make(f, aim, dir, "Zqxw");
                var i = Lnk.Read(f); if (i == null || i.Target != aim || i.Work != dir || i.Args != "") bad.Add(name + ": " + (i == null ? "not read" : i.Target)); if (Programs.ShortcutTarget(f) != aim) bad.Add(name + " (Programs)");
                if (Orphans.Targets(new List<string> { f }).Values.FirstOrDefault() != aim) bad.Add(name + " (leftover folders)");
            }
            if (Lnk.Read(Path.Combine(dir, "not there.lnk")) != null) bad.Add("one that isn't there"); File.WriteAllText(Path.Combine(dir, "rubbish.lnk"), "x"); var junk = Lnk.Read(Path.Combine(dir, "rubbish.lnk")); if (junk != null && junk.Target.Length > 0) bad.Add("rubbish");
            var all = new List<string>(); foreach (var r in new[] { Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.CommonStartMenu }) try { all.AddRange(Directory.GetFiles(Environment.GetFolderPath(r), "*.lnk", SearchOption.AllDirectories)); } catch (UnauthorizedAccessException) { }
            var now = Lnk.Read(all); int other = 0; Util.Sta(() =>
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell"); object sh = Activator.CreateInstance(t);
                foreach (var x in now) { string was; try { object sc = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, sh, new object[] { x.Key }); was = sc.GetType().InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, sc, null) as string ?? ""; } catch (System.Reflection.TargetInvocationException) { continue; } if (!was.Equals(x.Value.Target, StringComparison.OrdinalIgnoreCase)) other++; }
            });
            if (other > 0) bad.Add(other + " of the real ones read differently"); if (now.Count < all.Count) bad.Add((all.Count - now.Count) + " of the real ones can't be read");
            try { Directory.Delete(dir, true); } catch (IOException) { }
            Check("258. Shortcuts in any language are read and made (" + all.Count + " real ones read the same as before)" + (bad.Count == 0 ? "" : ": " + string.Join(" | ", bad)), bad.Count == 0);
        }

        static void WordsChecks()
        {
            var bad = new List<string>(); Action<string, bool> must = (w, ok) => { if (!ok) bad.Add(w); };
            // winget's table in German, Spanish, Japanese (letters two places wide), French and Korean (titles of two words), and a list with no updates.
            string line = new string('-', 100);
            var de = Winget.Parse("Name                 ID                    Version       Verfügbar     Quelle\r\n" + line + "\r\nMozilla Firefox (de) Mozilla.Firefox       145.0         146.0.1       winget\r\nGerät-Prüfer         Firma.Pruefer         Unbekannt     2.1           winget\r\nAlt App              Alt.App               < 1.2.3       1.4           msstore\r\n3 Aktualisierungen verfügbar.\r\n");
            must("German: " + string.Join(" / ", de.Select(u => u.Id + "=" + u.Version + ">" + u.Available)), de.Count == 3 && de[0].Name == "Mozilla Firefox (de)" && de[0].Id == "Mozilla.Firefox" && de[0].Available == "146.0.1" && de[0].Source == "winget" && de[1].Id == "Firma.Pruefer" && de[2].Version == "< 1.2.3" && de[2].Source == "msstore");
            must("German: an unknown version is asked for", de.Count > 1 && Winget.UpgradeArgs(de[1]).Contains("--include-unknown") && !Winget.UpgradeArgs(de[0]).Contains("--include-unknown"));
            var es = Winget.Parse("Nombre                        Id.                    Versión   Disponible Origen\r\n" + line + "\r\nVLC media player de Año Nuevo VideoLAN.VLC           3.0.21    3.0.23     winget\r\n1 actualizaciones disponibles.\r\n");
            must("Spanish", es.Count == 1 && es[0].Id == "VideoLAN.VLC" && es[0].Version == "3.0.21" && es[0].Available == "3.0.23");
            var ja = Winget.Parse("\u540D\u524D                   ID              \u30D0\u30FC\u30B8\u30E7\u30F3 \u5229\u7528\u53EF\u80FD \u30BD\u30FC\u30B9\r\n" + line + "\r\n\u30A6\u30A7\u30D6\u4F1A\u8B70\u30A2\u30D7\u30EA         Zoom.Zoom       6.1        6.2      winget\r\n7-Zip                  7zip.7zip       24.09      25.01    winget\r\n2 \u30A2\u30C3\u30D7\u30B0\u30EC\u30FC\u30C9\u3092\u5229\u7528\u3067\u304D\u307E\u3059\u3002\r\n");
            must("Japanese: " + string.Join(" / ", ja.Select(u => u.Name + "|" + u.Id + "|" + u.Version + "|" + u.Available)), ja.Count == 2 && ja[0].Id == "Zoom.Zoom" && ja[0].Version == "6.1" && ja[0].Available == "6.2" && ja[1].Id == "7zip.7zip");
            var ko = Winget.Parse("\uC774\uB984                  \uC7A5\uCE58 ID          \uBC84\uC804      \uC0AC\uC6A9 \uAC00\uB2A5   \uC6D0\uBCF8\r\n" + line + "\r\nNotepad++ (64-bit x64) Notepad++.Notepad++ 8.6       8.7.1       winget\r\n1 \uC5C5\uADF8\uB808\uC774\uB4DC\uB97C \uC0AC\uC6A9\uD560 \uC218 \uC788\uC2B5\uB2C8\uB2E4.\r\n");
            must("Korean: " + string.Join(" / ", ko.Select(u => u.Name + "|" + u.Id + "|" + u.Version + "|" + u.Available + "|" + u.Source)), ko.Count == 1 && ko[0].Name == "Notepad++ (64-bit x64)" && ko[0].Id == "Notepad++.Notepad++" && ko[0].Version == "8.6" && ko[0].Available == "8.7.1" && ko[0].Source == "winget");
            must("no updates", Winget.Parse("Es wurde kein installiertes Paket gefunden, das den Eingabekriterien entspricht.\r\n").Count == 0 && Winget.Parse("").Count == 0 && Winget.Parse(null).Count == 0);
            // pnputil's driver list, German and Japanese.
            string g = "Microsoft-PnP-Dienstprogramm\r\n\r\nVer\u00F6ffentlichter Name:     oem12.inf\r\nOriginalname:      nv_dispi.inf\r\nAnbietername:      NVIDIA\r\nKlassenname:         Grafikkarten\r\nKlassen-GUID:         {4d36e968-e325-11ce-bfc1-08002be10318}\r\nTreiberversion:     05/16/2023 31.0.15.3598\r\nSignaturgebername:        Microsoft Windows Hardware Compatibility Publisher\r\n\r\n"
                     + "Ver\u00F6ffentlichter Name:     oem3.inf\r\nOriginalname:      hpdrucker.inf\r\nAnbietername:      HP\r\nKlassenname:         Drucker\r\nKlassen-GUID:         {4d36e979-e325-11ce-bfc1-08002be10318}\r\nErweiterungs-ID:       {11111111-2222-3333-4444-555555555555}\r\nTreiberversion:     06/21/2006 10.0.1.2\r\nSignaturgebername:        HP Inc.\r\n";
            var dr = Drivers.ParseStore(g); must("German drivers: " + dr.Count, dr.Count == 2 && dr[0].Published == "oem12.inf" && dr[0].Original == "nv_dispi.inf" && dr[0].Provider == "NVIDIA" && dr[0].Class == "Grafikkarten" && dr[0].Version == "31.0.15.3598" && dr[0].Date == new DateTime(2023, 5, 16) && !Drivers.ForPrinter(dr[0]) && Drivers.ForPrinter(dr[1]));
            var jd = Drivers.ParseStore("\u516C\u958B\u540D:     oem7.inf\r\n\u5143\u306E\u540D\u524D:      rt640x64.inf\r\n\u30D7\u30ED\u30D0\u30A4\u30C0\u30FC\u540D:      Realtek\r\n\u30AF\u30E9\u30B9\u540D:         \u30CD\u30C3\u30C8\u30EF\u30FC\u30AF\r\n\u30AF\u30E9\u30B9 GUID:         {4d36e972-e325-11ce-bfc1-08002be10318}\r\n\u30C9\u30E9\u30A4\u30D0\u30FC \u30D0\u30FC\u30B8\u30E7\u30F3:     01/02/2024 10.68.815.2023\r\n");
            must("Japanese drivers", jd.Count == 1 && jd[0].Original == "rt640x64.inf" && jd[0].Version == "10.68.815.2023");
            // Power plans.
            must("saver", Tweaks.IsSaver("GUID des Energieschemas: a1841308-3541-4fab-bc81-f71556f20b4a  (Energiesparmodus)") && Tweaks.IsSaver("Power Scheme GUID: 11111111-1111-1111-1111-111111111111  (Dell Power saver)") && !Tweaks.IsSaver("GUID des Energieschemas: 381b4222-f694-41f0-9685-ff5bb260df2e  (Ausbalanciert)") && !Tweaks.IsSaver(""));
            must("plan names", Tweaks.PlanName("GUID des Energieschemas: 381b4222-f694-41f0-9685-ff5bb260df2e  (Ausbalanciert)\r\n") == "Ausbalanciert" && Tweaks.PlanName("\u96FB\u6E90\u8A2D\u5B9A\u306E GUID: 381b4222-f694-41f0-9685-ff5bb260df2e  (\u30D0\u30E9\u30F3\u30B9)") == "\u30D0\u30E9\u30F3\u30B9" && Tweaks.PlanName("x \uFF08\u5E73\u8861\uFF09") == "\u5E73\u8861" && Tweaks.PlanName("") == null);
            must("trim", Tweaks.Trim("NTFS DisableDeleteNotify = 0  (Deaktiviert)\r\nReFS DisableDeleteNotify = 1") == true && Tweaks.Trim("DisableDeleteNotify = 1") == false && Tweaks.Trim("ReFS DisableDeleteNotify = 1\r\nNTFS DisableDeleteNotify = 0") == true && Tweaks.Trim("Zugriff verweigert") == null);
            // The TPM by its number.
            Func<string, string, Tuple<string, bool, string>> chip = (n, id) => Security.ChipOf(n, id.Split('|'), "OK");
            must("tpm", chip("M\u00F3dulo de plataforma segura 2.0", @"ACPI\VEN_MSFT&DEV_0101|ACPI\MSFT0101|*MSFT0101").Item2 && chip("AMD PSP 11.0", @"PCI\VEN_1022&DEV_1649") == null && !chip("Trusted Platform Module 1.2", @"ACPI\PNP0C31").Item2 && chip("Trusted Platform Module 2.0", "").Item2 && !chip("TPM 1.2", @"ACPI\IFX0102|*PNP0C31").Item2);
            // Windows Update's titles.
            must("updates", WinUpdate.Kind("Security Intelligence-Update f\u00FCr Microsoft Defender Antivirus \u2013 KB2267602 (Version 1.441.1.0)") == "Defender" && WinUpdate.Kind("Actualizaci\u00F3n de inteligencia de seguridad para antivirus \u2013 KB2267602 (versi\u00F3n 1.441.1.0)") == "Defender" && WinUpdate.Kind("Windows-Tool zum Entfernen b\u00F6sartiger Software x64 \u2013 v5.130 (KB890830)") == WinUpdate.Kind("Windows Malicious Software Removal Tool x64 - v5.130 (KB890830)")
                && WinUpdate.Kind("2026-12 Kumulatives Update f\u00FCr Windows 11 Version 25H2 f\u00FCr x64-basierte Systeme (KB5143579)") == "Windows" && WinUpdate.Kind("2026-12 \u7D2F\u7A4D\u66F4\u65B0\u30D7\u30ED\u30B0\u30E9\u30E0 (Windows 11 Version 25H2 \u7528, x64) (KB5143579)") == "Windows");
            // Drives by Windows' numbers instead of its words.
            var d = DiskHealth.Parse("Zqxw SSD\tS1\t4\t17\t1000\t0\t3\t40\t70\t5\t0\t0\t0\t0\t1\nZqxw alt\tS2\t3\t11\t1000\t2\t\t\t\t\t\t\t\t\t0\nZqxw stick\tS3\t0\t7\t1000\t5\t\t\t\t\t\t\t\t\t2");
            must("drives", d.Count == 3 && d[0].Media == "SSD" && d[0].Bus == "NVMe" && d[0].Health == "Healthy" && d[1].Media == "HDD" && d[1].Bus == "SATA" && d[1].Health == "Unhealthy" && d[2].Bus == "USB" && d[2].Health == "Unknown" && d[2].Media == "Unspecified");
            must("yes letter", Util.YesLetter == Util.YesOf("en") || !WindowsEnglish && Util.YesLetter.Length == 1); must("yes in other languages", Util.YesOf("de") == "J" && Util.YesOf("es") == "S" && Util.YesOf("fr") == "O" && Util.YesOf("en") == "Y" && Util.YesOf("ja") == "Y");
            must("other person", L.T(Health.OtherUser("Zqxw", "Admin").Title).Contains("Admin") && Health.OtherUser("Zqxw", "Admin").Detail.Contains("Zqxw") && Util.SignedIn() == null);
            Check("254. Windows in other languages: app updates, drivers, power plans, TRIM, TPM, updates and drives are read right" + (bad.Count == 0 ? "" : ": " + string.Join(" | ", bad)), bad.Count == 0);
        }
        static bool WindowsEnglish { get { return CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "en"; } }

        static void RegionChecks()
        {
            var bad = new List<string>(); var day = new DateTime(2026, 12, 30, 9, 5, 0); int n = 0;
            foreach (var c in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
            {
                n++; var s = L.Steady(c, true); string at = s == c ? "" : " (made steady)";
                if (day.ToString("yyyy-MM-dd", s) != "2026-12-30") bad.Add(c.Name + " year " + day.ToString("yyyy-MM-dd", s) + at);
                if (s.TextInfo.ToLower("INTEL WIFI") != "intel wifi" || s.TextInfo.ToUpper("intel") != "INTEL") bad.Add(c.Name + " letters" + at);
                if (s.NumberFormat.NumberDecimalSeparator != c.NumberFormat.NumberDecimalSeparator) bad.Add(c.Name + " numbers");
                try { day.ToString("g", s); day.ToString("D", s); if (day.ToString("dddd d MMMM", s) != "Wednesday 30 December" || (day.ToString("g", s) + day.ToString("D", s) + day.ToString("MMM", s)).Any(x => x > 126 && !char.IsWhiteSpace(x) && x != 0x202F && x != 0x200F && x != 0x200E)) bad.Add(c.Name + " words " + day.ToString("g", s) + " " + day.ToString("D", s)); var home = L.Steady(c, false); if (home.DateTimeFormat.GetMonthName(12).Length == 0) bad.Add(c.Name + " its own words"); } catch (Exception ex) { bad.Add(c.Name + " " + ex.Message); }
            }
            Check("255. Dates and letters work in every region Windows knows (" + n + ")" + (bad.Count == 0 ? "" : ": " + bad.Count + ": " + string.Join(" | ", bad.Take(12))), n > 100 && bad.Count == 0);
            bad.Clear(); if (L.Land.Length != 2) bad.Add("country '" + L.Land + "'"); if (Util.Oem == null || Util.Oem.GetString(Encoding.ASCII.GetBytes("OK")) != "OK") bad.Add("letters of the command line");
            var ps = Util.PS("'{0}|{1}' -f 0.5, [datetime]'2026-12-30'"); if (!ps.Out.StartsWith("0.5|12/30/2026")) bad.Add("scripts answer " + ps.Out.Trim());
            if (L.Drive("Drive C: has room", "D:") != "Drive D: has room" || L.Drive("Only {0} free on C:", "E:") != "Only {0} free on E:" || L.Drive("La unidad C: tiene espacio", "D:") != "La unidad D: tiene espacio" || L.Drive(@"C:\Users\me", "D:") != @"C:\Users\me" || L.Drive("Drive C: has room", "C:") != "Drive C: has room") bad.Add("the Windows drive's letter");
            Check("256. Scripts, the country and the Windows drive don't depend on the region" + (bad.Count == 0 ? "" : ": " + string.Join(" | ", bad)), bad.Count == 0);
        }

        // PCs unlike the ones above: ARM, handhelds, tiny PCs, Macs, virtual PCs, two graphics cards, very old and very new, and lists with holes in them.
        internal static Dictionary<string, PcFacts> OddPcs()
        {
            var s = new Dictionary<string, PcFacts>(); Action<string, Action<PcFacts>> more = (k, change) => change(s[k]);
            s["arm laptop"] = MadeUp("Snapdragon(R) X Elite - X1E80100 - Qualcomm(R) Oryon(TM) CPU", 12, 12, "Microsoft Corporation", "Surface Laptop 7", 8, 2, 35, "Qualcomm(R) Adreno(TM) X1-85 GPU", 0, "WD PC SN740,NVMe,4,512", 9, "Surface Laptop, 7th Edition", 2304, 1536, 120, 8, 0);
            s["handheld"] = MadeUp("AMD Ryzen Z1 Extreme", 8, 16, "ASUSTeK COMPUTER INC.", "RC71L", 4, 4, 35, "AMD Radeon(TM) Graphics", 4, "MICRON_2400,NVMe,4,512", 30, "ROG Ally RC71L_RC71L", 1920, 1080, 120, 4, 0);
            s["tiny n100"] = MadeUp("Intel(R) N100", 4, 4, "AZW", "MINI S", 1, 16, 26, "Intel(R) UHD Graphics", 0.125, "NGFF 2280 512GB SSD,SATA,4,512", 35, "MINI S", slots: 1, form: 12);
            s["intel mac"] = MadeUp("Intel(R) Core(TM) i9-9880H CPU @ 2.30GHz", 8, 16, "Apple Inc.", "Mac-E1008331FDC96864", 2, 8, 26, "AMD Radeon Pro 5500M", 4, "APPLE SSD AP1024N,NVMe,4,1000", 9, "MacBookPro16,1", 3072, 1920, 60, 2, 12);
            s["virtual"] = MadeUp("Intel(R) Xeon(R) Platinum 8370C CPU @ 2.80GHz", 2, 4, "Microsoft Corporation", "Virtual Machine", 1, 8, 0, "Microsoft Hyper-V Video", 0, "Msft Virtual Disk,SAS,0,127", 3, "Virtual Machine", 1024, 768, 64, 1, 0);
            s["vmware"] = MadeUp("AMD EPYC 7763 64-Core Processor", 8, 8, "Intel Corporation", "440BX Desktop Reference Platform", 1, 16, 2, "VMware SVGA 3D", 1, "VMware Virtual S,SCSI,0,60", 1, "VMware20,1", 1718, 926, 60, 128, 8);
            s["two cards"] = MadeUp("Intel(R) Core(TM) Ultra 7 155H", 16, 22, "LENOVO", "LNVNB161216", 2, 16, 34, "Intel(R) Arc(TM) Graphics", 0.125, "SAMSUNG MZVL21T0HCLR-00BL2,NVMe,4,1024", 10, "83DV", 2560, 1600, 165, 2, 12); more("two cards", f => f.Gpus.Add(new GpuFacts { Name = "NVIDIA GeForce RTX 4060 Laptop GPU", Vram = 8 * OneGb }));
            s["amd apu"] = MadeUp("AMD Ryzen 5 8600G w/ Radeon 760M Graphics", 6, 12, "ASRock", "B650M-HDV/M.2", 1, 16, 34, "AMD Radeon(TM) 760M Graphics", 0.5, "CT1000P3PSSD8,NVMe,4,1000", slots: 2);
            s["threadripper"] = MadeUp("AMD Ryzen Threadripper PRO 5975WX 32-Cores", 32, 64, "ASUSTeK COMPUTER INC.", "Pro WS WRX80E-SAGE SE WIFI", 8, 32, 26, "NVIDIA RTX A6000", 48, "Samsung SSD 980 PRO 2TB,NVMe,4,2000|WDC WUH721818ALE6L4,SATA,3,18000", w: 7680, h: 2160, hz: 120, slots: 8);
            s["intel arc"] = MadeUp("Intel(R) Core(TM) Ultra 5 245K", 14, 14, "Micro-Star International Co., Ltd.", "PRO Z890-P WIFI (MS-7E34)", 2, 24, 34, "Intel(R) Arc(TM) B580 Graphics", 12, "KINGSTON SNV3S1000G,NVMe,4,1000", w: 3440, h: 1440, hz: 144);
            s["amd new"] = MadeUp("AMD Ryzen 9 9950X3D 16-Core Processor", 16, 32, "Gigabyte Technology Co., Ltd.", "X870E AORUS MASTER", 4, 48, 34, "AMD Radeon RX 9070 XT", 16, "Samsung SSD 9100 PRO 4TB,NVMe,4,4000", w: 3840, h: 2160, hz: 240);
            s["core2"] = MadeUp("Intel(R) Core(TM)2 Duo CPU     E8400  @ 3.00GHz", 2, 2, "Dell Inc.", "0G261D", 2, 2, 19, "ATI Radeon HD 4350", 0.5, "ST3250318AS,SATA,3,250", 6, "OptiPlex 760", 1280, 1024, 75, 4, 8, 3); more("core2", f => { f.Uefi = false; f.Windows = "Microsoft Windows 10 Pro"; });
            s["athlon"] = MadeUp("AMD FX(tm)-6300 Six-Core Processor             ", 3, 6, "Gigabyte Technology Co., Ltd.", "GA-78LMT-USB3 6.0", 2, 4, 24, "AMD Radeon R7 200 Series", 2, "SanDisk SDSSDA240G,SATA,4,240"); more("athlon", f => f.Uefi = false);
            s["celeron stick"] = MadeUp("Intel(R) Celeron(R) N4020 CPU @ 1.10GHz", 2, 2, "HP", "8796", 1, 4, 30, "Intel(R) UHD Graphics 600", 1, "BIWIN 64GB,MMC,4,64", 10, "HP Stream 11", 1366, 768, 60, 1, 0, 4);
            s["all-in-one"] = MadeUp("AMD Ryzen 5 5500U with Radeon Graphics         ", 6, 12, "LENOVO", "3721", 1, 8, 26, "AMD Radeon(TM) Graphics", 0.5, "WDC PC SN530,NVMe,4,256|ST1000LM035,SATA,3,1000", 13, "F0FY", slots: 2, form: 12);
            s["miners"] = MadeUp("Intel(R) Pentium(R) CPU G4400 @ 3.30GHz", 2, 2, "BIOSTAR Group", "TB250-BTC", 1, 4, 26, "AMD Radeon RX 6600", 8, "Patriot Burst,SATA,4,120"); more("miners", f => { for (int i = 0; i < 5; i++) f.Gpus.Add(new GpuFacts { Name = "AMD Radeon RX 6600", Vram = 8 * OneGb }); });
            s["server"] = MadeUp("Intel(R) Xeon(R) Silver 4208 CPU @ 2.10GHz", 8, 16, "Dell Inc.", "0923K0", 1, 16, 26, "Matrox G200eW3 (Microsoft Corporation - WDDM 1.2)", 0.01, "DELL PERC H330 Adp,RAID,0,480", 23, "PowerEdge R440"); more("server", f => f.Screens.Clear());
            s["laptop card in a desktop"] = MadeUp("12th Gen Intel(R) Core(TM) i7-12800HX", 16, 24, "Default string", "Default string", 2, 16, 34, "NVIDIA GeForce RTX 3080 Ti Laptop GPU", 16, "Netac NVMe SSD 1TB,NVMe,4,1024", 3, "Default string");
            s["portrait screens"] = MadeUp("AMD Ryzen 7 5700X 8-Core Processor", 8, 16, "ASRock", "B550M Pro4", 2, 16, 26, "NVIDIA GeForce RTX 4060 Ti", 8, "WD_BLACK SN770 1TB,NVMe,4,1000", w: 1440, h: 2560, hz: 144); more("portrait screens", f => { f.Screens.Add(new ScreenFacts { Name = "Zqxw TV", W = 3840, H = 2160, Hz = 60, MaxHz = 120, Scale = 300 }); f.Screens.Add(new ScreenFacts { W = 640, H = 480 }); });
            s["holes"] = new PcFacts { Cpu = "", Board = "", BoardMaker = "To Be Filled By O.E.M.", Maker = "System manufacturer", Model = "System Product Name", Slots = 0, Windows = null }; more("holes", f => { f.Ram.Add(new RamStick()); f.Gpus.Add(new GpuFacts { Name = null }); f.Gpus.Add(new GpuFacts { Name = "" }); f.Drives.Add(new DriveFacts()); f.Screens.Add(new ScreenFacts()); f.Nets.Add(new NetFacts()); });
            s["no driver"] = MadeUp("AMD Ryzen 5 5600X 6-Core Processor             ", 6, 12, "Micro-Star International Co., Ltd.", "MAG B550 TOMAHAWK (MS-7C91)", 1, 32, 26, "Microsoft Basic Display Adapter", 0, "Samsung SSD 970 EVO Plus 1TB,NVMe,4,1000", w: 1024, h: 768, hz: 64);
            s["other cpu"] = MadeUp("ZHAOXIN KaiXian KX-6640MA@2.2+GHz", 4, 4, "\u8054\u60F3", "\u5F00\u5929 M630Z", 1, 8, 26, "ZHAOXIN C-960 GPU", 0.25, "\u957F\u6C5F\u5B58\u50A8 PC005,NVMe,4,256", 35, "\u5F00\u5929 M630Z");
            return s;
        }

        // Every string in what a function gave back.
        static IEnumerable<string> Words19(object o, int deep = 0)
        {
            if (o == null || deep > 5) yield break; var text = o as string; if (text != null) { yield return text; yield break; }
            var many = o as System.Collections.IEnumerable; if (many != null) { foreach (var x in many) foreach (var w in Words19(x, deep + 1)) yield return w; yield break; }
            var c = o as System.Windows.Forms.Control; if (c != null) { yield return c.Text; foreach (System.Windows.Forms.Control k in c.Controls) foreach (var w in Words19(k, deep)) yield return w; yield break; }
            var t = o.GetType(); if (t.Assembly != typeof(SelfTest).Assembly || t.IsEnum || o is PcFacts || o is PartList || o is Adviser) yield break;
            foreach (var f in t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)) if (!f.FieldType.IsPrimitive) foreach (var w in Words19(f.GetValue(o), deep + 1)) yield return w;
        }

        static void AnyPcChecks(PartList p, Dictionary<string, PcFacts> pcs)
        {
            var bad = new List<string>(); int asked = 0; var all = pcs.Concat(OddPcs()).ToList(); var games = GameList.BuiltIn(p); var guard = new[] { new GuardState(), new GuardState { Boot = false, Tpm = false, Uefi = false }, new GuardState { Boot = true, Tpm = true, Uefi = true, Win11 = true } };
            foreach (var x in all)
            {
                var f = x.Value; Action<string, Func<object>> ask = (what, get) =>
                {
                    asked++; try { var got = get(); foreach (var w in Words19(got)) if (System.Text.RegularExpressions.Regex.IsMatch(w, @"\{\d\}|NaN|Infinity|\u221E|(?<![\w.])-\d+ (?:GB|MB|Hz|W|%)|\(0 B|(?i:\b(HP|Lenovo|Dell|ASUS|Apple|Microsoft)\s+\1\b)")) { bad.Add(x.Key + ", " + what + ": \u201C" + (w.Length > 120 ? w.Substring(0, 120) : w) + "\u201D"); break; } var form = got as IDisposable; if (form != null) form.Dispose(); }
                    catch (Exception ex) { bad.Add(x.Key + ", " + what + ": " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Split('\n').FirstOrDefault()); }
                };
                foreach (var use in Adviser.Uses)
                {
                    string u = use; ask("advice for " + u, () => { string wrong = L.Es ? null : Wrong(f, p, u); if (wrong != null) throw new InvalidOperationException(wrong); return null; });
                    ask("upgrade or new for " + u, () => OrNew.Look(new Adviser(f, p, u), p, u)); ask("a new PC for " + u, () => { int least; return Planner.Best(p, new Adviser(f, p, u), new Wish { Use = u, Budget = 1200 }, out least); });
                }
                ask("games", () => { var w = new Adviser(f, p, "games").PowerFor(null); string head; return games.Games.Select(g => new object[] { WillItRun.Judge(g, w), GameTune.For(g, w, 60, out head), GameTune.For(g, w, 0, out head), head }).ToArray(); });
                ask("this pc", () => { var l = ThisPc.Build(f); return new object[] { l.Select(r => new[] { r.Part, r.Name, r.Detail }), ThisPc.Text(l) }; }); ask("drivers", () => PartDrivers.Build(f, new List<KeyComponent>(), new List<DeviceIssue>(), null));
                foreach (int locked in new[] { -1, 0, 1 }) { int n = locked; ask("bios", () => new object[] { BiosGuide.Look(f, n), BiosGuide.Steps(f, n) }); ask("ssd", () => new object[] { NewSsd.Look(f, n), NewSsd.Steps(f, n) }); }
                foreach (var g in guard) { var s = g; ask("game start", () => new object[] { GameStart.Steps(f, s, 0), GameStart.Facts_(s) }); }
                ask("clean graphics", () => new object[] { CleanGpu.Look(f), CleanGpu.Steps(f) }); ask("worth", () => OldWorth.Of(f, p)); ask("rescue", () => new object[] { RescueStick.KeysFor(f), RescueStick.Steps(f) });
                ask("compare", () => Peer.Mine(f, null, new List<SpeedMark>(), new Dictionary<string, double>())); ask("my parts", () => MyParts.KindOf(f)); ask("board", () => ThisPc.BoardName(f) + ThisPc.Brand(f));
            }
            // What each of the unusual ones must and mustn't be told.
            Func<string, string, string, Upgrade> of = (k, use, key) => new Adviser(OddPcs()[k], p, use).All().FirstOrDefault(u => u.Key == key); Action<string, bool> must = (what, ok) => { asked++; if (!ok) bad.Add(what); };
            foreach (var use in Adviser.Uses)
            {
                foreach (var k in new[] { "virtual", "vmware" }) must(k + ": nothing to buy for a PC inside a PC", new Adviser(OddPcs()[k], p, use).All().All(u => u.Virtual && u.Offers.Count == 0 && u.Do == null));
                var g = of("no driver", use, "graphics"); must("no driver: the driver first", g.Worth == Worth.Free && g.Do == "drivers" && g.Offers.Count == 0 && of("no driver", use, "screen").Offers.Count == 0);
                foreach (var k in new[] { "arm laptop", "handheld", "tiny n100" }) must(k + ": a small SSD isn't promised to fit", of(k, use, "drives").Offers.All(o => o.FitSev != Sev.Good));
                must("intel mac: no SSD for it", of("intel mac", use, "drives").Offers.Count == 0); must("two cards: a normal laptop SSD still fits", of("two cards", use, "drives").Offers.Any(o => o.FitSev == Sev.Good));
                must("threadripper: a strong power supply", of("threadripper", use, "power").Offers.All(o => int.Parse(System.Text.RegularExpressions.Regex.Match(o.Title, @"\d+").Value) >= 1000));
                foreach (var key in new[] { "drives", "processor", "graphics", "memory" }) must("holes: " + key + " isn't called fine", of("holes", use, key) == null || of("holes", use, key).Worth != Worth.Fine);
            }
            foreach (var k in new[] { "no driver", "holes" }) { var w = new Adviser(OddPcs()[k], p, "games").PowerFor(null); must(k + ": no game is said to run well", games.Games.Where(g => g.Known).All(g => { var v = WillItRun.Judge(g, w).Level; return v == Plays.Unknown || v == Plays.Below; })); }
            foreach (var x in all) must(x.Key + ": is a virtual PC or not", ThisPc.Virtual(x.Value) == (x.Key == "virtual" || x.Key == "vmware"));
            foreach (var n in new[] { "Microsoft Basic Display Adapter", "Microsoft Basic Display-Adapter", "Adaptador de pantalla b\u00E1sico de Microsoft", "Carte graphique de base Microsoft", "Microsoft \u57FA\u672C\u663E\u793A\u9002\u914D\u5668", "Standard VGA Graphics Adapter" }) { var f = OddPcs()["no driver"]; f.Gpus[0].Name = n; must("the simple driver: " + n, new Adviser(f, p, "games").NoDriver); }
            Check("257. " + all.Count + " kinds of PC, from a Core 2 Duo to ARM, a handheld, a Mac and a virtual PC: every advice is right and nothing fails (" + asked + " questions)" + (bad.Count == 0 ? "" : ": " + bad.Count + ": " + string.Join(" | ", bad.Take(25))), bad.Count == 0);
        }
    }
}
