using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace PCTuner
{
    // --selftest <file>: checks the History + Undo paths end to end on a throwaway key
    // (HKCU\Software\CantosPCTuner-SelfTest). Touches no Windows setting. Needs CANTOSPCTUNER_DATA
    // pointing at an empty folder so the real history isn't written to.
    static class SelfTest
    {
        const string Key = @"Software\CantosPCTuner-SelfTest";
        static readonly StringBuilder log = new StringBuilder();
        static int fails;

        static void Check(string what, bool ok) { log.AppendLine((ok ? "PASS " : "FAIL ") + what); if (!ok) fails++; }

        static object Get(string sub, string name)
        {
            using (var b = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
            using (var k = b.OpenSubKey(sub))
                return k == null ? null : k.GetValue(name);
        }

        static void Put(string sub, string name, object v)
        {
            using (var b = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
            using (var k = b.CreateSubKey(sub))
            {
                if (v is int) k.SetValue(name, v, RegistryValueKind.DWord); else k.SetValue(name, v, RegistryValueKind.String);
            }
        }

        public static int Run(string outFile)
        {
            string data = Environment.GetEnvironmentVariable("CANTOSPCTUNER_DATA");
            if (string.IsNullOrEmpty(data) || !Util.AppDir.Equals(data)) { Console.Error.WriteLine("Set CANTOSPCTUNER_DATA to an empty test folder first."); return 2; }
            try
            {
                using (var b = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64)) b.DeleteSubKeyTree(Key, false);

                // 1. A tweak: switch on, then undo back to the exact earlier values (absent / string / dword).
                Put(Key, "B", "orig"); Put(Key, "C", 5);
                var t = new Tweak { Id = "selftest", Group = "Test", Name = "Self-test tweak", Desc = "" };
                t.Regs.Add(new RegSet(RegistryHive.CurrentUser, Key, "A", 1, null));
                t.Regs.Add(new RegSet(RegistryHive.CurrentUser, Key, "B", "new", "x"));
                t.Regs.Add(new RegSet(RegistryHive.CurrentUser, Key, "C", 0, 1));
                Check("tweak starts off", t.IsOn() == false);
                Check("tweak set returns no error", Tweaks.Set(t, true, "Self-test") == null);
                Check("tweak is on", t.IsOn() == true && (int)Get(Key, "A") == 1 && (string)Get(Key, "B") == "new" && (int)Get(Key, "C") == 0);
                var h = History.Load().First();
                Check("history has the tweak, undoable", h.UndoKind == "tweak" && h.CanUndo && h.Title == "Self-test tweak");
                Check("undo returns no error", History.Undo(h) == null);
                Check("values are back exactly", Get(Key, "A") == null && (string)Get(Key, "B") == "orig" && (int)Get(Key, "C") == 5);
                Check("undone is saved", History.Load().First(x => x.Id == h.Id).Undone);
                Check("undo twice is refused", History.Undo(History.Load().First(x => x.Id == h.Id)) != null);

                // 2. A deleted start-up Run value comes back.
                Put(Key + @"\Run", "Fake app", "\"C:\\Fake Folder\\fake.exe\" --tray");
                var item = new StartupItem { Kind = "Run", Hive = RegistryHive.CurrentUser, RunPath = Key + @"\Run", Name = "Fake app", Command = "\"C:\\Fake Folder\\fake.exe\" --tray" };
                Check("start-up delete returns no error", StartupMgr.Delete(item) == null);
                Check("start-up value is gone", Get(Key + @"\Run", "Fake app") == null);
                h = History.Load().First();
                Check("start-up undo returns no error", h.UndoKind == "startup-run" && History.Undo(h) == null);
                Check("start-up value is back", (string)Get(Key + @"\Run", "Fake app") == "\"C:\\Fake Folder\\fake.exe\" --tray");

                // 3. Leftover removal: a registry key and a start-up value, both put back by one Undo.
                Put(Key + @"\Leftover\Sub", "Setting", "keep me");
                Put(Key + @"\Leftover\Sub", "Number", 42);
                Put(Key + @"\Run2", "Old app", "C:\\Old\\old.exe");
                var items = new List<Leftover>
                {
                    new Leftover { Kind = "Registry", Hive = RegistryHive.CurrentUser, SubPath = Key + @"\Leftover", Path = @"HKCU\" + Key + @"\Leftover" },
                    new Leftover { Kind = "Startup", Hive = RegistryHive.CurrentUser, SubPath = Key + @"\Run2", ValueName = "Old app", Path = @"HKCU\" + Key + @"\Run2\Old app" }
                };
                string backup = Programs.RemoveLeftovers(items, s => log.AppendLine("     " + s));
                History.Add("Programs", "Self-test leftovers", "", "reg-folder", backup, "");
                Check("leftover key is gone", Get(Key + @"\Leftover\Sub", "Setting") == null && Get(Key + @"\Run2", "Old app") == null);
                Check("backups written", Directory.GetFiles(backup, "*.reg").Length == 2);
                h = History.Load().First();
                Check("leftover undo returns no error", History.Undo(h) == null);
                Check("leftover key is back", (string)Get(Key + @"\Leftover\Sub", "Setting") == "keep me" && Get(Key + @"\Leftover\Sub", "Number") is int && (int)Get(Key + @"\Leftover\Sub", "Number") == 42);
                Check("leftover start-up value is back", (string)Get(Key + @"\Run2", "Old app") == "C:\\Old\\old.exe");

                // 4. History survives odd text (tabs, newlines, %, unicode).
                History.Add("Test", "Tab\there\nnewline 100% ✓ ñ", "d", "", "", "hint");
                Check("odd text round-trips", History.Load().First().Title == "Tab\there\nnewline 100% ✓ ñ");

                // 5. The real tweak list reads without errors.
                foreach (var tw in Tweaks.All) { bool? on = null; string err = null; try { on = tw.IsOn(); } catch (Exception ex) { err = ex.Message; } log.AppendLine("     " + tw.Id + " = " + (on.HasValue ? on.Value.ToString() : "n/a") + (err != null ? " ERROR " + err : "")); if (err != null) fails++; }

                // 6. Health score.
                var fs = new List<Finding> { new Finding(Sev.Bad, "", "", "", null), new Finding(Sev.Warn, "", "", "", null) };
                for (int i = 0; i < 12; i++) fs.Add(new Finding(Sev.Info, "", "", "", null));
                Check("score = 100-15-6-8 = 71", Fixes.Score(fs) == 71);

                // 7. The HTML report builds and escapes text.
                fs.Add(new Finding(Sev.Warn, "Test", "<script>x</script> & more", "d", null));
                string html = HtmlReport.Build(fs, new ScanState(), Fixes.Score(fs));
                Check("html report builds", html.EndsWith("</html>") && html.Contains("&lt;script&gt;") && !html.Contains("<script>x"));

                // 9. Settings: saved, read back after a reload, and a second save keeps the first key.
                Check("settings start at their defaults", Settings.RestorePointFirst && Settings.RememberChoices && Settings.CheckUpdates && Settings.ThemeMode == "auto" &&
                                                         Settings.WeeklyDay == DayOfWeek.Sunday && Settings.WeeklyHour == 12 && Settings.WeeklyClean && !Settings.WeeklyApps && Settings.WeeklyCheck);
                Settings.Set("selftest", "a=b\nc%d & ✓ ñ");
                Settings.WeeklyDay = DayOfWeek.Wednesday; Settings.WeeklyHour = 19; Settings.ThemeMode = "dark"; Settings.RestorePointFirst = false;
                var when = new DateTime(2026, 12, 13, 9, 30, 0, DateTimeKind.Local);
                Settings.SetTime("selftestTime", when);
                Settings.Reload();
                Check("settings round-trip", Settings.Get("selftest") == "a=b\nc%d & ✓ ñ" && Settings.WeeklyDay == DayOfWeek.Wednesday && Settings.WeeklyHour == 19 &&
                                             Settings.ThemeMode == "dark" && !Settings.RestorePointFirst && Settings.Time("selftestTime") == when);
                Check("settings file is one key per line", File.ReadAllLines(Settings.FilePath).Length == File.ReadAllLines(Settings.FilePath).Distinct().Count() &&
                                                          File.ReadAllLines(Settings.FilePath).All(l => l.IndexOf('=') > 0));
                Settings.Set("theme", "purple"); Settings.Set("weeklyHour", "99");
                Check("bad values fall back to the defaults", Settings.ThemeMode == "auto" && Settings.WeeklyHour == 12);
                foreach (var k in new[] { "selftest", "selftestTime", "theme", "weeklyDay", "weeklyHour", "restorePointFirst" }) Settings.Set(k, null);

                // 10. Remembered choices: the Cleaner's ticks decide what the automatic cleans clean.
                var cl = new List<CleanTarget>
                {
                    new CleanTarget("Windows", "Temp", true, ""), new CleanTarget("Windows", "Logs", true, ""),
                    new CleanTarget("Apps", "Thumbnails", false, ""), new CleanTarget("Windows", "Recycle Bin", true, "") { Special = "recycle" }
                };
                Func<string> auto = () => string.Join(",", Fixes.AutoTargets(cl).Select(x => x.Name));
                Check("no choices: the recommended ones, never the Recycle Bin (" + auto() + ")", auto() == "Temp,Logs");
                cl[1].Checked = false; cl[2].Checked = true; cl[3].Checked = true;
                Settings.SaveCleanerChoices(cl);
                Check("remembered ticks are used (" + auto() + ")", auto() == "Temp,Thumbnails");
                Settings.RememberChoices = false;
                Check("remember off: back to the recommended ones", auto() == "Temp,Logs" && Settings.CleanerChoices == null);
                Settings.RememberChoices = true;
                Settings.SaveTuneUpSteps(new Dictionary<string, bool> { { "restore", false }, { "clean", true } });
                Settings.SaveKeptApps(new[] { "Solitaire", "News" }, new string[0]);
                Settings.SaveKeptApps(new string[0], new[] { "News" });
                Check("tune-up steps + kept apps saved", Settings.TuneUpSteps["restore"] == false && Settings.TuneUpSteps["clean"] &&
                                                       Settings.KeptApps.SetEquals(new[] { "Solitaire" }));
                Settings.ForgetChoices();
                Check("forget my choices", Settings.CleanerChoices == null && Settings.TuneUpSteps == null && Settings.KeptApps.Count == 0 && auto() == "Temp,Logs");

                // 11. The restore-point wrapper on a throwaway key, with stand-ins for Checkpoint-Computer:
                //     the once-a-day limit is 0 during the call and exactly as before afterwards.
                string sr = Key + @"\SR", psKey = @"HKCU:\" + sr, inside = "New-ItemProperty -Path $k -Name Inside -Value ((Get-ItemProperty -Path $k -Name $n).$n) -PropertyType DWord -Force | Out-Null";
                var rp = Fixes.RestorePointWith(Health.RestorePointScript(psKey, inside), "Self-test");
                Check("restore point made: " + rp.Message, rp.Ok && rp.Message.StartsWith("Restore point created"));
                Check("limit was 0 during the call, absent again after", Get(sr, "Inside") is int && (int)Get(sr, "Inside") == 0 && Get(sr, "SystemRestorePointCreationFrequency") == null);
                Check("history says created + time saved", History.Load().First().Title == "Created a restore point" &&
                                                         Settings.LastRestorePoint.HasValue && DateTime.Now - Settings.LastRestorePoint.Value < TimeSpan.FromMinutes(5));
                if (Settings.LastRestorePoint.HasValue && DateTime.Now - Settings.LastRestorePoint.Value < TimeSpan.FromMinutes(5))   // never reaches the real one
                {
                    var again = Fixes.EnsureRestorePoint("Self-test");
                    Check("a second change shares it: " + again.Message, again.Ok && again.Message.StartsWith(L.Es ? "Se usa el punto de restauración" : "Using the restore point"));
                }
                Put(sr, "SystemRestorePointCreationFrequency", 1440);
                int before = History.Load().Count;
                rp = Fixes.RestorePointWith(Health.RestorePointScript(psKey, "$wv = 'One was already made in the last 24 hours.'"), "Self-test");
                Check("Windows only warned: not counted as made (" + rp.Message + ")", !rp.Ok && rp.Message.StartsWith("Note:") && History.Load().Count == before);
                Check("existing limit put back (1440)", Get(sr, "SystemRestorePointCreationFrequency") is int && (int)Get(sr, "SystemRestorePointCreationFrequency") == 1440);
                rp = Fixes.RestorePointWith(Health.RestorePointScript(psKey, "throw 'System Restore is turned off'"), "Self-test");
                Check("an error is reported (" + rp.Message.Split('\n')[0].Trim() + ")", !rp.Ok && rp.Message.StartsWith("Could not create a restore point") && rp.Message.Contains("turned off") && History.Load().Count == before);
                Check("limit put back after an error too", (int)Get(sr, "SystemRestorePointCreationFrequency") == 1440);
                Settings.LastRestorePoint = null;

                // 12. The "downloaded from the internet" mark is found and removed.
                string marked = Path.Combine(data, "marked.exe");
                File.WriteAllText(marked, "test");
                Util.PS("Set-Content -LiteralPath '" + marked.Replace("'", "''") + "' -Stream Zone.Identifier -Value \"[ZoneTransfer]`r`nZoneId=3\"", 30000);
                Check("mark found", Motw.Marked(marked));
                Check("mark removed", Motw.Clear(marked) == null && !Motw.Marked(marked) && File.ReadAllText(marked) == "test");
                Check("unmarked file: nothing to do", Motw.Clear(marked) == null);
                File.Delete(marked);

                // 13. Weekly maintenance: a notification only when something needs the user.
                var ok1 = new List<Finding> { new Finding(Sev.Warn, "", "Old drivers", "", null), new Finding(Sev.Info, "", "Info", "", null) };
                var bad = new List<Finding> { new Finding(Sev.Bad, "", "Disk almost full", "", null), new Finding(Sev.Bad, "", "Disk almost full", "", null) };
                Check("nothing serious: no notification", AutoClean.Needs(ok1, 80, 85).Count == 0 && AutoClean.Needs(ok1, 50, -1).Count == 0);
                Check("a serious problem: notified once", AutoClean.Needs(bad, 80, 80).SequenceEqual(new[] { "Disk almost full" }));
                Check("score dropped 10+: notified", AutoClean.Needs(ok1, 70, 80).Count == 1 && AutoClean.Needs(ok1, 71, 80).Count == 0);
                Settings.WeeklyApps = true;
                Check("weekly text: " + AutoClean.When() + ". " + AutoClean.Doing(), L.Es ? AutoClean.Doing() == "Limpia la basura, actualiza las apps y revisa la salud de la PC." && AutoClean.When().StartsWith("cada domingo a las ")
                                                                                     : AutoClean.Doing() == "It cleans junk, updates apps and checks the PC's health." && AutoClean.When().StartsWith("Sundays at "));
                Settings.Set("weeklyApps", null);

                // 14. Duplicates: same content found once, a same-size file with other content isn't, small files are skipped;
                //     old downloads are installers/archives older than the cut-off.
                string dd = Path.Combine(data, "dupes");
                Directory.CreateDirectory(Path.Combine(dd, "sub"));
                var rnd = new Random(7);
                var big = new byte[2 * 1024 * 1024]; rnd.NextBytes(big);
                File.WriteAllBytes(Path.Combine(dd, "a.bin"), big);
                File.WriteAllBytes(Path.Combine(dd, "sub", "copy of a.bin"), big);
                big[big.Length - 1] ^= 1;
                File.WriteAllBytes(Path.Combine(dd, "same size.bin"), big);
                var small = new byte[1000]; rnd.NextBytes(small);
                File.WriteAllBytes(Path.Combine(dd, "s1.txt"), small); File.WriteAllBytes(Path.Combine(dd, "s2.txt"), small);
                var sets = Dupes.Find(new[] { dd }, 1024 * 1024, System.Threading.CancellationToken.None, null);
                Check("one set of duplicates, two copies, one kept", sets.Count == 1 && sets[0].Count == 2 && sets[0].Count(x => x.Keep) == 1 && sets[0][1].KeepPath == sets[0][0].Path &&
                                                                     sets[0].All(x => Path.GetFileName(x.Path).Contains("a.bin")));
                foreach (var n in new[] { "old.zip", "new.zip", "old.pdf" }) File.WriteAllText(Path.Combine(dd, n), n);
                File.SetLastWriteTime(Path.Combine(dd, "old.zip"), DateTime.Now.AddDays(-60));
                File.SetLastWriteTime(Path.Combine(dd, "old.pdf"), DateTime.Now.AddDays(-60));
                var od = Dupes.OldDownloads(dd, 30, System.Threading.CancellationToken.None);
                Check("old downloads: only the old installer/archive (" + string.Join(",", od.Select(x => Path.GetFileName(x.Path))) + ")", od.Count == 1 && od[0].Path.EndsWith("old.zip"));

                // 15. Unlock & delete: a file this program holds open is found, and not once it's closed.
                string held = Path.Combine(dd, "held.txt");
                File.WriteAllText(held, "x");
                using (var hold = new FileStream(held, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    var who = Unlocker.Find(new[] { held });
                    Check("the program holding a file is found (" + string.Join(",", who.Select(w => w.Name + "/" + w.Pid)) + ")", who.Any(w => w.Pid == System.Diagnostics.Process.GetCurrentProcess().Id && !w.CanClose));
                }
                Check("nobody holds it after closing", Unlocker.Find(new[] { held }).Count == 0);
                Directory.Delete(dd, true);

                // 16. Start-up impact: Task Manager's levels, averaged over sign-ins.
                string boot1 = "<?xml version=\"1.0\" encoding=\"UTF-16\"?><StartupData><Process Name=\"\\Device\\HarddiskVolume3\\Program Files\\Big\\big.exe\" PID=\"1\"><DiskUsage Units=\"bytes\">5000000</DiskUsage><CpuUsage Units=\"ms\">2400</CpuUsage></Process>" +
                               "<Process Name=\"C:\\Apps\\mid.exe\" PID=\"2\"><DiskUsage Units=\"bytes\">100000</DiskUsage><CpuUsage Units=\"ms\">500</CpuUsage></Process><Process Name=\"C:\\Apps\\tiny.exe\" PID=\"3\"><DiskUsage>1000</DiskUsage><CpuUsage>10</CpuUsage></Process></StartupData>";
                string boot2 = "<StartupData><Process Name=\"C:\\Program Files\\Big\\BIG.EXE\"><DiskUsage Units=\"bytes\">1000000</DiskUsage><CpuUsage Units=\"ms\">600</CpuUsage></Process></StartupData>";
                var imp = StartupImpact.Parse(new[] { boot1, boot2, "not xml" });
                Check("start-up impact: big=High over 2 sign-ins, mid=Medium, tiny=Low", imp.Count == 3 && imp["big.exe"].Level == "High" && imp["big.exe"].Boots == 2 &&
                                                                                       Math.Abs(imp["big.exe"].CpuMs - 1500) < 0.01 && imp["mid.exe"].Level == "Medium" && imp["tiny.exe"].Level == "Low");
                Check("matched to a start-up entry by its program", StartupImpact.For(imp, new StartupItem { Command = "\"C:\\Program Files\\Big\\big.exe\" --tray" }) == imp["big.exe"]);

                // 17. Battery report: health from design and full-charge capacity.
                var bat = Battery.Parse("<BatteryReport xmlns=\"http://schemas.microsoft.com/battery/2012\"><Batteries><Battery><Id>DELL 1234</Id><Manufacturer>SMP</Manufacturer>" +
                                        "<DesignCapacity>56000</DesignCapacity><FullChargeCapacity>42000</FullChargeCapacity><CycleCount>311</CycleCount></Battery></Batteries></BatteryReport>");
                Check("battery: 75%, 311 cycles", bat.Count == 1 && bat[0].Percent == 75 && bat[0].Cycles == 311);
                Check("no battery in the report: nothing", Battery.Parse("<BatteryReport><Batteries/></BatteryReport>").Count == 0);

                // 18. Health score history: points saved, scans minutes apart count once, the trend compares a week back.
                File.WriteAllLines(Scores.FilePath, new[] { DateTime.Now.AddDays(-9).ToString("o") + "\t70\tscan", DateTime.Now.AddDays(-2).ToString("o") + "\t75\tweekly" });
                Scores.Add(80, "scan"); Scores.Add(82, "scan");
                var sp = Scores.Load();
                Check("score history: " + string.Join(",", sp.Select(x => x.Score)) + " / " + Scores.Trend(sp), sp.Count == 3 && sp[2].Score == 82 && Scores.Trend(sp).Contains("12"));

                // 19. Language: the Spanish table is consistent (no pair twice, same {0} values and line breaks).
                var lp = L.Problems();
                Check("Spanish table: " + L.Count + " texts, " + lp.Count + " problems" + (lp.Count > 0 ? ": " + string.Join(" | ", lp.Take(8)) : ""), lp.Count == 0 && L.Count > 0);
                Check(L.Es ? "Spanish is on" : "English is on", L.Es ? L.T("Settings") == "Configuración" && L.F("Installing {0} ({1} of {2})…", "X", 1, 2).Contains("X")
                                                                    : L.T("Settings") == "Settings" && L.F("{0} of {1}", 1, 2) == "1 of 2");

                // 20. The crash window's details: version, Windows and the error, nothing about the user.
                string cd;
                try { throw new InvalidOperationException("self-test error"); } catch (Exception ex) { cd = Crash.Details(ex); }
                Check("crash details: " + cd.Split('\n')[1].Trim(), cd.StartsWith("Cantos PC Tuner " + Updater.CurrentText) && cd.Contains("Windows") && cd.Contains("self-test error") &&
                                                                     !cd.Contains(Environment.UserName + "\\") && !cd.Contains(Environment.MachineName));

                // 21. Screen readers: the sidebar, the tiles and the score ring have names and roles, and Enter clicks them.
                int clicks = 0;
                var nav = new NavItem("", "Cleaner"); nav.Click += (s, e) => clicks++;
                var tile = new Tile("apps with updates", null); tile.Set("5", Theme.Warn);
                var ring = new ScoreRing(null); ring.Set(86, "Great");
                var nk = nav.AccessibilityObject; nav.Selected = true;
                nk.DoDefaultAction();
                Check("screen readers: \"" + nk.Name + "\" / \"" + tile.AccessibilityObject.Name + "\" / \"" + ring.AccessibilityObject.Name + "\"",
                      nk.Name == "Cleaner" && nk.Role == System.Windows.Forms.AccessibleRole.PageTab && (nk.State & System.Windows.Forms.AccessibleStates.Selected) != 0 && clicks == 1 &&
                      tile.AccessibilityObject.Name.StartsWith("5 ") && ring.AccessibilityObject.Name.Contains("86") && nav.TabStop);

                // 22. Windows support dates: Home/Pro vs Enterprise, LTSC, unknown newer builds, the 120-day warning.
                var day = new DateTime(2026, 12, 13);
                Func<int, string, string, Sev?> ws = (bld, ver, ed) => { var w = Security.WindowsSupport(bld, ver, ed, day); return w == null ? (Sev?)null : w.Sev; };
                Check("Windows support: 24H2 Pro ended, Enterprise fine, 25H2 fine, Win10 ended, LTSC 2021 ending, 26H2 fine, Server skipped",
                      ws(26100, "24H2", "Professional") == Sev.Bad && ws(26100, "24H2", "Enterprise") == Sev.Good && ws(26200, "25H2", "Core") == Sev.Good &&
                      ws(19045, "22H2", "Core") == Sev.Bad && ws(19044, "21H2", "EnterpriseS") == Sev.Warn && ws(19044, "21H2", "IoTEnterpriseS") == Sev.Good &&
                      ws(26300, "26H2", "Professional") == Sev.Good && ws(26300, "26H2", "Core") == Sev.Good && ws(18363, "1909", "Professional") == Sev.Bad &&
                      ws(26100, "24H2", "ServerDatacenter") == null && ws(22631, "23H2", "Education") == Sev.Bad && ws(22631, "23H2", "ProfessionalEducation") == Sev.Bad);

                // 23. Programs with security holes: old versions and ended products only.
                Func<string, string, InstalledProgram> ip = (n, v) => new InstalledProgram { Name = n, Version = v, Publisher = "" };
                var risky = Security.Risky(new[] {
                    ip("Adobe Flash Player 32 NPAPI", "32.0"), ip("WinRAR 6.24 (64-bit)", "6.24.0"), ip("WinRAR 7.13 (64-bit)", "7.13.0"), ip("7-Zip 24.09 (x64)", "24.09"),
                    ip("7-Zip 25.01 (x64)", "25.01"), ip("Microsoft Office Professional Plus 2016", "16.0.4266"), ip("Microsoft Office 2010 Primary Interop Assemblies", "14.0"),
                    ip("Microsoft 365 Apps for enterprise - en-us", "16.0"), ip("Microsoft Office LTSC Professional Plus 2021 - en-us", "16.0"), ip("Java 8 Update 451 (64-bit)", "8.0.4510"),
                    ip("Java(TM) 7 Update 80", "7.0.800"), ip("Adobe Acrobat (64-bit)", "25.001"), ip("Adobe Reader XI (11.0.23)", "11.0.23"), ip("Microsoft Word 2010", "14.0.7015.1000") }, day);
                var rn = risky.Select(r => r.Title).ToList();
                Check("risky programs: " + risky.Count + " (" + string.Join("; ", rn) + ")", risky.Count == 8 && rn.Any(q => q.Contains("Word 2010")) &&
                      rn.Any(q => q.Contains("Flash")) && rn.Any(q => q.Contains("WinRAR 6.24")) && !rn.Any(q => q.Contains("WinRAR 7.13")) && rn.Any(q => q.Contains("7-Zip 24.09")) &&
                      !rn.Any(q => q.Contains("25.01")) && rn.Any(q => q.Contains("Plus 2016")) && rn.Any(q => q.Contains("LTSC Professional Plus 2021")) && rn.Any(q => q.Contains("Java(TM) 7")) &&
                      rn.Any(q => q.Contains("Reader XI")) && !rn.Any(q => q.Contains("Interop") || q.Contains("365") || q.Contains("Java 8") || q.Contains("(64-bit)") && q.Contains("Acrobat")));

                // 24. Browser extensions from made-up profiles: store, unpacked (off), added by a program; Firefox add-ons.
                string ud = Path.Combine(data, "Browser"), prof = Path.Combine(ud, "Default");
                string e1 = Path.Combine(prof, "Extensions", "aaaa", "1.2_0"), e2 = Path.Combine(data, "my-dev-ext"), e3 = Path.Combine(prof, "Extensions", "cccc", "3.0_0");
                foreach (var d in new[] { Path.Combine(e1, "_locales", "en"), e2, e3 }) Directory.CreateDirectory(d);
                File.WriteAllText(Path.Combine(ud, "Local State"), "{\"profile\":{\"info_cache\":{\"Default\":{\"name\":\"Mike\"}}}}");
                File.WriteAllText(Path.Combine(e1, "manifest.json"), "{\"name\":\"__MSG_appName__\",\"version\":\"1.2\",\"default_locale\":\"en\",\"update_url\":\"https://clients2.google.com/service/update2/crx\",\"host_permissions\":[\"<all_urls>\"]}");
                File.WriteAllText(Path.Combine(e1, "_locales", "en", "messages.json"), "{\"APPNAME\":{\"message\":\"Good Blocker\"}}");
                File.WriteAllText(Path.Combine(e2, "manifest.json"), "{\"name\":\"Dev Tool\",\"version\":\"0.1\",\"permissions\":[\"tabs\",\"https://example.com/*\"]}");
                File.WriteAllText(Path.Combine(e3, "manifest.json"), "{\"name\":\"Coupon Helper\",\"version\":\"3.0\",\"content_scripts\":[{\"matches\":[\"*://*/*\"]}]}");
                File.WriteAllText(Path.Combine(prof, "Secure Preferences"), "{\"extensions\":{\"settings\":{" +
                    "\"aaaa\":{\"location\":1,\"from_webstore\":true,\"path\":\"aaaa\\\\1.2_0\"}," +
                    "\"bbbb\":{\"location\":4,\"path\":" + new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(e2) + ",\"disable_reasons\":[1]}," +
                    "\"cccc\":{\"location\":3,\"path\":\"cccc\\\\3.0_0\"}," +
                    "\"dddd\":{\"location\":5,\"path\":\"C:\\\\nowhere\"},\"eeee\":{\"location\":1,\"path\":\"eeee\\\\gone\"}}}}");
                var cx = Extensions.ReadChromium("Google Chrome", ud, null, "chrome").OrderBy(x => x.Id).ToList();
                Check("Chrome extensions: " + string.Join("; ", cx.Select(x => x.Name + "/" + x.Sev + "/" + x.Reach + (x.Enabled ? "" : "/off"))),
                      cx.Count == 3 && cx[0].Name == "Good Blocker" && cx[0].Sev == Sev.Good && cx[0].Reach == "All websites" && cx[0].Profile == "Mike" && cx[0].Page == "chrome://extensions/?id=aaaa" &&
                      cx[1].Name == "Dev Tool" && cx[1].Sev == Sev.Warn && !cx[1].Enabled && cx[1].Reach == "Some websites" && cx[2].Name == "Coupon Helper" && cx[2].Sev == Sev.Warn && cx[2].Reach == "All websites");
                string ffp = Path.Combine(data, "Firefox", "ab12cd.default-release");
                Directory.CreateDirectory(ffp);
                File.WriteAllText(Path.Combine(ffp, "extensions.json"), "{\"addons\":[" +
                    "{\"id\":\"ublock@x\",\"type\":\"extension\",\"version\":\"1.60\",\"active\":true,\"location\":\"app-profile\",\"sourceURI\":\"https://addons.mozilla.org/firefox/downloads/file/1/x.xpi\",\"defaultLocale\":{\"name\":\"uBlock\"},\"userPermissions\":{\"origins\":[\"<all_urls>\"]}}," +
                    "{\"id\":\"side@x\",\"type\":\"extension\",\"version\":\"2\",\"active\":true,\"location\":\"winreg-app-user\",\"defaultLocale\":{\"name\":\"Toolbar\"}}," +
                    "{\"id\":\"form@x\",\"type\":\"extension\",\"location\":\"app-builtin\",\"defaultLocale\":{\"name\":\"Built in\"}}," +
                    "{\"id\":\"theme@x\",\"type\":\"theme\",\"location\":\"app-profile\",\"defaultLocale\":{\"name\":\"Dark\"}}]}");
                var fx = Extensions.ReadFirefox(Path.Combine(data, "Firefox"), null).OrderBy(x => x.Name).ToList();
                Check("Firefox add-ons: " + string.Join("; ", fx.Select(x => x.Name + "/" + x.Sev + "/" + x.Profile)),
                      fx.Count == 2 && fx[0].Name == "Toolbar" && fx[0].Sev == Sev.Warn && fx[1].Name == "uBlock" && fx[1].Sev == Sev.Good && fx[1].Reach == "All websites" && fx[1].Profile == "default-release");
                Directory.Delete(ud, true); Directory.Delete(e2, true); Directory.Delete(Path.Combine(data, "Firefox"), true);

                // 25. Uninstall several: which command each program gets, and a quiet run that removes a made-up
                //     program (its "uninstaller" deletes the self-test key), plus one that fails.
                string ue, ua;
                Func<InstalledProgram, string> kindOf = x => Programs.UninstallCommand(x, out ue, out ua);
                var pq = new InstalledProgram { Name = "Q", QuietUninstallString = "\"C:\\Apps\\Q\\uninst.exe\" /S", UninstallString = "\"C:\\Apps\\Q\\uninst.exe\"" };
                var pm = new InstalledProgram { Name = "M", UninstallString = "MsiExec.exe /I{12345678-ABCD-1234-ABCD-1234567890AB}" };
                var pi = new InstalledProgram { Name = "I", UninstallString = "\"C:\\Program Files\\I\\unins000.exe\"" };
                var pn = new InstalledProgram { Name = "N", UninstallString = "\"C:\\Program Files\\N\\Uninstall.exe\"" };
                var p0 = new InstalledProgram { Name = "Z" };
                Programs.UninstallCommand(pm, out ue, out ua);
                string msiArgs = ua;
                Programs.UninstallCommand(pi, out ue, out ua);
                Check("uninstall commands: quiet/msi/inno/manual/none (" + msiArgs + " | " + ua + ")",
                      kindOf(pq) == "quiet" && kindOf(pm) == "msi" && msiArgs.StartsWith("/x {12345678-ABCD-1234-ABCD-1234567890AB} /") && kindOf(pi) == "inno" && ua.Contains("/VERYSILENT") &&
                      kindOf(pn) == "manual" && kindOf(p0) == null);
                using (var b = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64)) using (var k = b.CreateSubKey(Key + @"\FakeApp")) k.SetValue("DisplayName", "Fake App");
                string un = Path.Combine(data, "fake-uninstall.cmd"), badCmd = Path.Combine(data, "fake-fail.cmd");
                File.WriteAllText(un, "@echo off\r\nreg delete \"HKCU\\" + Key + "\\FakeApp\" /f >nul\r\nexit /b 0\r\n");
                File.WriteAllText(badCmd, "@echo off\r\nexit /b 5\r\n");
                var fake = new InstalledProgram { Name = "Fake App", Hive = RegistryHive.CurrentUser, SubPath = Key + @"\FakeApp", QuietUninstallString = "\"" + badCmd + "\" /S" };
                Programs.UninstallCommand(fake, out ue, out ua);
                string failed = Programs.RunUninstall(fake, "quiet", ue, ua, 1);
                fake.QuietUninstallString = "\"" + un + "\" /S";
                Programs.UninstallCommand(fake, out ue, out ua);
                string ran = Programs.RunUninstall(fake, "quiet", ue, ua, 1);
                Check("quiet uninstall: a failure is reported (" + failed + "), a success removes the program", failed != null && failed.Contains("5") && ran == null && !Programs.StillInstalled(fake));
                File.Delete(un); File.Delete(badCmd);

                // 26. Move to a new PC: a saved list (winget export) is read back, popular apps keep their names.
                var kit = SetupKit.ParseExport("{\"$schema\":\"https://aka.ms/winget-packages.schema.2.0.json\",\"Sources\":[" +
                    "{\"Packages\":[{\"PackageIdentifier\":\"Google.Chrome\"},{\"PackageIdentifier\":\"Microsoft.VisualStudioCode\"},{\"PackageIdentifier\":\"Python.Python.3.12\"},{\"PackageIdentifier\":\"bad id; rm\"},{\"PackageIdentifier\":\"Google.Chrome\"}]," +
                    "\"SourceDetails\":{\"Name\":\"winget\"}},{\"Packages\":[{\"PackageIdentifier\":\"9NKSQGP7F2NH\"},{\"PackageIdentifier\":\"XPDM1ZW6815MQM\"}],\"SourceDetails\":{\"Name\":\"msstore\"}}]}");
                Check("saved app list: " + string.Join(", ", kit.Select(k => k.Name + (k.Store ? "(store)" : ""))),
                      kit.Count == 5 && kit[0].Name == "Google Chrome" && kit[0].Match == "Google Chrome" && kit[1].Name == "Microsoft Visual Studio Code" && kit[2].Name == "Python 3.12" &&
                      kit[3].Name == "WhatsApp" && kit[3].Store && kit[4].Store && kit[4].Name.Contains("XPDM1ZW6815MQM") && SetupKit.Args(kit[4]).Contains("--source msstore"));
                bool threw = false;
                try { SetupKit.ParseExport("{\"hello\":1}"); } catch (FormatException) { threw = true; }
                Check("a file that isn't an app list is refused", threw);

                // 27. Right-click menu, on a made-up registry root inside the self-test key: a left-behind extension, a
                //     working one, and one command on two menus; turning off/on, undo, and removal with a backup.
                const string Cls = Key + @"\Classes", G1 = "{11111111-2222-3333-4444-555555555555}", G2 = "{66666666-7777-8888-9999-AAAAAAAAAAAA}";
                string liveDll = Path.Combine(data, "live-ext.dll");
                File.WriteAllText(liveDll, "x");
                using (var hb = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
                {
                    using (var k = hb.CreateSubKey(Cls + @"\*\shellex\ContextMenuHandlers\FakeExt")) k.SetValue("", G1);
                    using (var k = hb.CreateSubKey(Cls + @"\CLSID\" + G1)) k.SetValue("", "Fake Extension");
                    using (var k = hb.CreateSubKey(Cls + @"\CLSID\" + G1 + @"\InprocServer32")) k.SetValue("", @"C:\nowhere-cpt\fakeext.dll");
                    using (var k = hb.CreateSubKey(Cls + @"\Directory\shellex\ContextMenuHandlers\" + G2)) { }
                    using (var k = hb.CreateSubKey(Cls + @"\CLSID\" + G2 + @"\InprocServer32")) k.SetValue("", liveDll);
                    foreach (var m in new[] { "Directory", @"Directory\Background" })
                    {
                        using (var k = hb.CreateSubKey(Cls + @"\" + m + @"\shell\FakeVerb")) k.SetValue("MUIVerb", "Open with &Fake");
                        using (var k = hb.CreateSubKey(Cls + @"\" + m + @"\shell\FakeVerb\command")) k.SetValue("", "\"C:\\nowhere-cpt\\fake.exe\" \"%V\"");
                    }
                }
                var roots = new List<Background.CtxRoot> { new Background.CtxRoot(RegistryHive.CurrentUser, Cls, Key + @"\Blocked") };
                string blockedFull = "HKCU\\" + Key + @"\Blocked";
                Func<List<CtxEntry>> scan = () => Background.ContextMenu(roots);
                var cm = scan();
                Func<string, CtxEntry> pick = nm => scan().FirstOrDefault(x => x.Name == nm);
                Check("right-click menu: " + string.Join("; ", cm.Select(x => x.Name + "/" + x.Kind + "/" + x.Where + (x.Missing ? "/left behind" : ""))),
                      cm.Count == 3 && cm.Count(x => x.Missing) == 2 && pick("Fake Extension").Kind == "Handler" && pick("Fake Extension").Where == "Files" &&
                      pick("Open with Fake").Where == "Folders, Folder background" && pick("Open with Fake").Keys.Count == 2 && pick("live-ext").Kind == "Handler" && !pick("live-ext").Missing);
                Background.SetCtx(pick("live-ext"), false, blockedFull, false);
                Background.SetCtx(pick("Open with Fake"), false, null, false);
                bool offOk = !pick("live-ext").Enabled && !pick("Open with Fake").Enabled;
                string u1 = Background.UndoCtx("Handler|0|" + blockedFull + "|" + G2), u2 = Background.UndoCtx("Verb|0|" + string.Join("|", pick("Open with Fake").Keys));
                Check("menu entries turned off, then back on by undo", offOk && u1 == null && u2 == null && pick("live-ext").Enabled && pick("Open with Fake").Enabled);
                var lines = new List<string>();
                string bk = Background.RemoveCtx(scan().Where(x => x.Missing).ToList(), lines.Add);
                var after = scan();
                foreach (var f in Directory.GetFiles(bk, "*.reg")) Util.Run(Util.Sys("reg.exe"), "import \"" + f + "\"", 60000);
                var back = scan();
                Check("left-behind entries removed with a backup (" + Directory.GetFiles(bk, "*.reg").Length + " files), and the backup puts them back",
                      after.Count == 1 && after[0].Name == "live-ext" && Directory.GetFiles(bk, "*.reg").Length == 3 && back.Count == 3);
                Directory.Delete(bk, true); File.Delete(liveDll);

                // 28. Services and scheduled tasks: read-only lists of other companies' items; trigger names.
                var svcs = Background.Services();
                Check("services from other companies: " + svcs.Count + " (none by Microsoft)", svcs.All(x => x.Company.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) < 0) &&
                      new ServiceItem { Mode = "Automatic", Delayed = true }.ScMode == "delayed-auto" && new ServiceItem { Mode = "Manual" }.ScMode == "demand");
                Check("task triggers in words: " + Background.When("Logon,Daily,Logon,"), Background.When("Logon,Daily,Logon,") == (L.Es ? "Al iniciar sesión, Cada día" : "At sign-in, Daily") && Background.When("") == L.T("Only when started"));

                // 29. Drive health: the drives' report is read, saved once a day per drive, and the trend worked out.
                var dk = DiskHealth.Parse("Samsung SSD 990 PRO 2TB\tS6Z2NJ0W123\tSSD\tNVMe\t2000398934016\tHealthy\t12\t41\t70\t8760\t0\t0\t0\t0\r\n" +
                                          "USB Stick\t \tUnspecified\tUSB\t31004295168\tHealthy\t\t\t\t\t\t\t\t\r\nbad line\r\n");
                File.WriteAllLines(DiskHealth.FilePath, new[] { "2026-06-13\tS6Z2NJ0W123\t10\t40\t4380\t0", "2026-12-12\tS6Z2NJ0W123\t11\t39\t8730\t0" });
                DiskHealth.Record(dk, day); DiskHealth.Record(dk, day);
                var dp = DiskHealth.Load();
                string tr = DiskHealth.Trend(dk[0], dp, day);
                Check("drive health: " + dk.Count + " drives, " + dp.Count + " saved points, trend \"" + tr + "\"",
                      dk.Count == 2 && dk[0].Wear == 12 && dk[0].Hours == 8760 && dk[0].Counters && !dk[1].Counters && dk[1].Key == "USB Stick|31004295168" &&
                      dp.Count == 3 && dp.Count(x => x.Day == day) == 1 && tr.Contains("+2%") && tr.Contains(L.Es ? "más de 10 años" : "10+ years"));
                Check("a new drive: the change shows next week", DiskHealth.Trend(new DiskInfo { Serial = "NEW", Wear = 0 }, dp, day) == L.T("First check saved: the change shows from next week."));
                File.Delete(DiskHealth.FilePath);

                // 30. Policy values Windows protects even from administrators (Widgets) go through the local Group Policy.
                //     Only the detection is tested here: setting a real policy would change this PC.
                string edition = Convert.ToString(Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "EditionID"));
                Check("protected policy writes detected; local Group Policy " + (LocalPolicy.Available ? "available" : "not available") + " on " + edition,
                      LocalPolicy.IsProtectedPolicy(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", new UnauthorizedAccessException()) &&
                      !LocalPolicy.IsProtectedPolicy(RegistryHive.CurrentUser, @"SOFTWARE\Policies\Microsoft\Dsh", new UnauthorizedAccessException()) &&
                      !LocalPolicy.IsProtectedPolicy(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows", new UnauthorizedAccessException()) &&
                      !LocalPolicy.IsProtectedPolicy(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", new IOException()) &&
                      LocalPolicy.Available == !edition.StartsWith("Core", StringComparison.OrdinalIgnoreCase));

                // 8. The update check reads the newest GitHub release (read-only; skipped offline).
                if (Net.Online())
                {
                    var r = Updater.Latest();
                    Check("latest release read: " + (r == null ? "null" : r.Tag + " zip=" + (r.ZipUrl != null) + " sha=" + (r.Sha256 != null)), r != null && r.ZipUrl != null && r.Sha256 != null);
                }
                else log.AppendLine("SKIP update check (offline)");
            }
            catch (Exception ex) { log.AppendLine("CRASH " + ex); fails++; }
            finally
            {
                try { using (var b = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64)) b.DeleteSubKeyTree(Key, false); } catch { }
            }
            log.AppendLine(fails == 0 ? "ALL PASSED" : fails + " FAILED");
            File.WriteAllText(outFile, log.ToString(), new UTF8Encoding(false));
            return fails == 0 ? 0 : 1;
        }
    }
}
