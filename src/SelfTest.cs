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
