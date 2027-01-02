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
    static partial class SelfTest
    {
        const string Key = @"Software\CantosPCTuner-SelfTest";
        static readonly StringBuilder log = new StringBuilder();
        static int fails;

        static void Check(string what, bool ok) { log.AppendLine((ok ? "PASS " : "FAIL ") + what); if (!ok) fails++; }

        // "1,92 TB" in Germany, "1.92 TB" in the USA.
        static string Dot(string s) { return s == null ? null : System.Text.RegularExpressions.Regex.Replace(s, @"(?<=\d)" + System.Text.RegularExpressions.Regex.Escape(L.Culture.NumberFormat.NumberDecimalSeparator) + @"(?=\d)", "."); }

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

        static void LeftBehindChecks()
        {
            // 27. Right-click menu, on a made-up registry root inside the self-test key: a left-behind extension, a
            //     working one, and one command on two menus; turning off/on, undo, and removal with a backup.
            const string Cls = Key + @"\Classes", G1 = "{11111111-2222-3333-4444-555555555555}", G2 = "{66666666-7777-8888-9999-AAAAAAAAAAAA}";
            string liveDll = Path.Combine(Util.AppDir, "live-ext.dll");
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
            string undo = History.ImportRegFolder(bk);
            var back = scan();
            Check("left-behind entries removed with a backup (" + Directory.GetFiles(bk, "*.reg").Length + " files), and the backup puts them back",
                  after.Count == 1 && after[0].Name == "live-ext" && Directory.GetFiles(bk, "*.reg").Length == 3 && undo == null && back.Count == 3);
            if (after.Count != 1 || undo != null || back.Count != 3) log.AppendLine("     after: " + string.Join(", ", after.Select(x => x.Name)) + " | undo: " + undo + " | back: " + string.Join(", ", back.Select(x => x.Name)) + " | " + string.Join(" | ", lines));
            Directory.Delete(bk, true); File.Delete(liveDll);
        }

        static volatile bool done;

        // No check for five minutes (CANTOSPCTUNER_STUCK: another number of seconds) means one hangs. Then this writes down
        // which checks passed and where the program is, and ends it: a build machine would only say "timed out".
        static void Watchdog(string outFile)
        {
            int limit; if (!int.TryParse(Environment.GetEnvironmentVariable("CANTOSPCTUNER_STUCK"), out limit) || limit < 1) limit = 300;
            var main = System.Threading.Thread.CurrentThread;
            var w = new System.Threading.Thread(() =>
            {
                int last = -1; var at = DateTime.UtcNow;
                while (!done)
                {
                    System.Threading.Thread.Sleep(500);
                    if (log.Length != last) { last = log.Length; at = DateTime.UtcNow; }
                    if ((DateTime.UtcNow - at).TotalSeconds < limit) continue;
                    string text = log + "STUCK for " + limit + " seconds after the last line above\n"; File.WriteAllText(outFile, text, new UTF8Encoding(false));
                    try
                    {
#pragma warning disable 618   // the only way to ask another thread where it is
                        main.Suspend(); string where; try { where = new System.Diagnostics.StackTrace(main, false).ToString(); } finally { main.Resume(); }
#pragma warning restore 618
                        File.AppendAllText(outFile, where + "1 FAILED\n");
                    }
                    catch (Exception ex) { File.AppendAllText(outFile, "no trace: " + ex.Message + "\n1 FAILED\n"); }
                    System.Diagnostics.Process.GetCurrentProcess().Kill();
                }
            });
            w.IsBackground = true; w.Start();
        }

        public static int Run(string outFile)
        {
            string data = Environment.GetEnvironmentVariable("CANTOSPCTUNER_DATA");
            if (string.IsNullOrEmpty(data) || !Util.AppDir.Equals(data)) { Console.Error.WriteLine("Set CANTOSPCTUNER_DATA to an empty test folder first."); return 2; }
            System.Windows.Forms.Application.EnableVisualStyles(); System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);   // text is drawn and measured as in the real app
            LikeTheApp(); Watchdog(outFile);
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
                string backup = Programs.RemoveLeftovers(items, s => log.AppendLine("     " + s), new Held.Outcome());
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
                var day0 = new DateTime(2026, 12, 7);
                Func<List<Finding>, int, int, Dictionary<string, string>, DateTime, List<string>> needs = (fl, sc, last, al, dt) => AutoClean.Needs(fl, sc, last, al, null, dt);
                Check("nothing serious: no notification", needs(ok1, 80, 85, new Dictionary<string, string>(), day0).Count == 0 && needs(ok1, 50, -1, new Dictionary<string, string>(), day0).Count == 0);
                var al1 = new Dictionary<string, string>();
                bool first = needs(bad, 80, 80, al1, day0).SequenceEqual(new[] { "Disk almost full" });
                bool quietNextWeek = needs(bad, 80, 80, al1, day0.AddDays(7)).Count == 0;
                bool againIn4Weeks = needs(bad, 80, 80, al1, day0.AddDays(28)).Count == 1;
                needs(ok1, 80, 80, al1, day0.AddDays(35));                       // fixed: forgotten
                bool newAgain = needs(bad, 80, 80, al1, day0.AddDays(42)).Count == 1;
                Check("a serious problem: notified when new, then every 4 weeks", first && quietNextWeek && againIn4Weeks && al1.Count == 1 && newAgain);
                var off = new List<Finding> { new Finding(Sev.Bad, "Security", "No antivirus is switched on", "", null).Always(), new Finding(Sev.Warn, "Windows version", "Windows 11 24H2: security updates end on 13 October 2026", "", null) };
                var al2 = new Dictionary<string, string>();
                var w1 = needs(off, 80, 80, al2, day0); var w2 = needs(off, 80, 80, al2, day0.AddDays(7));
                Check("protection off: every week; support ending: once", w1.Count == 2 && w2.SequenceEqual(new[] { "No antivirus is switched on" }));
                Check("score dropped 10+: notified", needs(ok1, 70, 80, new Dictionary<string, string>(), day0).Count == 1 && needs(ok1, 71, 80, new Dictionary<string, string>(), day0).Count == 0);
                var dk1 = new List<DiskInfo> { new DiskInfo { Name = "SSD", Serial = "S1", Health = "Warning", Wear = 14, ReadUnc = 2 } };
                var pts = new List<DiskPoint> { new DiskPoint { Day = day0.AddDays(-7), Key = "S1", Wear = 10, Errors = 0 }, new DiskPoint { Day = day0, Key = "S1", Wear = 14, Errors = 2 } };
                var ch = DiskHealth.Changes(dk1, pts, new Dictionary<string, string> { { "S1", "Healthy" } }, day0);
                var calm = DiskHealth.Changes(new List<DiskInfo> { new DiskInfo { Name = "SSD", Serial = "S1", Health = "Healthy", Wear = 11 } }, pts.Take(1).ToList(), new Dictionary<string, string> { { "S1", "Healthy" } }, day0);
                Check("drive changes: " + string.Join(" | ", ch), ch.Count == 3 && calm.Count == 0 && AutoClean.Pairs("a\tb\nbad line\nc\td").Count == 2);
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

                LeftBehindChecks();   // 27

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

                // 31. App updates winget can't really do are left out: known self-updaters, a program file that's already newer
                //     than Windows' list says, an update winget failed on before (remembered), and a version you skipped.
                var wu = Winget.Parse("Name                  Id                            Version  Available Source\r\n" +
                                      "-------------------------------------------------------------------------------\r\n" +
                                      "Epic Online Services  EpicGames.EpicOnlineServices  2.8.1    5.8.0     winget\r\n" +
                                      "Fake Stale App        Fake.StaleApp                 1.0      1.3       winget\r\n" +
                                      "Fake Real App         Fake.RealApp                  1.0      9.0       winget\r\n" +
                                      "Fake Real App         Fake.OtherApp                 2.0      3.0       winget\r\n");
                string me = System.Windows.Forms.Application.ExecutablePath;
                var wp = new List<InstalledProgram> { new InstalledProgram { Name = "Fake Stale App", Version = "1.0", DisplayIcon = "\"" + me + "\",0" },
                                                      new InstalledProgram { Name = "Fake Real App", Version = "1.0", DisplayIcon = me } };
                Winget.Classify(wu, wp, Winget.LoadSkips());
                bool firstPass = wu.Count == 4 && wu[0].SkipKind == "self" && wu[1].SkipKind == "file" && wu[2].Skip == null && wu[3].Skip == null;
                string cant = Winget.NoteResult(wu[3], -1978335189, "No applicable upgrade found.");
                Winget.SkipVersion(wu[2]);
                Winget.Classify(wu, wp, Winget.LoadSkips());
                bool learned = cant != null && wu[3].SkipKind == "cant" && wu[2].SkipKind == "user";
                Winget.NoteResult(wu[3], 0, "");
                Winget.Classify(wu, wp, Winget.LoadSkips());
                Check("app updates winget can't do are left out: " + string.Join(", ", wu.Select(x => x.Id + "=" + (x.SkipKind ?? "real"))) + "; " + Winget.Ver("0.134.0+gbf12404"),
                      firstPass && learned && wu[3].Skip == null && wu[2].SkipKind == "user" && Winget.Ver("0.134.0+gbf12404") == new Version(0, 134, 0, 0) && Winget.Ver("Unknown") == null);
                File.Delete(Winget.SkipFile);

                // 32. Hijack checks on made-up data: hosts file lines, Defender exclusions, start-up commands.
                var hClean = Hijack.HostsCheck(new[] { "# comment", "127.0.0.1 localhost", "::1 localhost" });
                var hBlock = Hijack.HostsCheck(new[] { "0.0.0.0 ads.example.net tracker.example.org", "192.168.1.5 nas.home" });
                var hAv = Hijack.HostsCheck(new[] { "127.0.0.1 update.microsoft.com", "0.0.0.0 www.malwarebytes.com" });
                var hFake = Hijack.HostsCheck(new[] { "203.0.113.9 www.paypal.com   # fake" });
                var exl = Hijack.ExclusionFindings(new List<Tuple<string, string>> { Tuple.Create("P", @"C:\"), Tuple.Create("E", ".exe"), Tuple.Create("P", @"D:\Games\Steam") });
                string la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string fakeExe = Path.Combine(Path.GetTempPath(), "cantos-selftest-start.exe");
                File.WriteAllText(fakeExe, "not a program");
                var st = Hijack.StartFindings(new List<Tuple<string, string>> {
                    Tuple.Create("Notepad", "\"" + Util.Sys("notepad.exe") + "\" x.txt"),                      // a Windows folder: ignored
                    Tuple.Create("Fake", "\"" + fakeExe + "\" --x"),                                           // Temp + no signature: listed
                    Tuple.Create("Script", "wscript.exe //B \"" + la + "\\x\\run.vbs\""),
                    Tuple.Create("Hidden PS", "powershell.exe -w hidden -c Start-Sleep 1"),
                    Tuple.Create("Python", "pythonw.exe \"" + la + "\\x\\listener.pyw\"") }, f => false);
                Check("hijack checks: hosts " + hClean.Sev + "/" + hBlock.Sev + "/" + hAv.Sev + "/" + hFake.Sev + ", exclusions " + string.Join("/", exl.Select(x => x.Sev)) + ", start-up " + st.Count,
                      hClean.Sev == Sev.Good && hBlock.Sev == Sev.Info && hAv.Sev == Sev.Bad && hFake.Sev == Sev.Bad && hFake.Title.Contains("www.paypal.com") &&
                      exl.Count == 2 && exl[0].Sev == Sev.Bad && exl[0].Detail.Contains(".exe") && exl[1].Sev == Sev.Info && exl[1].Detail.Contains("Steam") &&
                      st.Count == 2 && st[0].Detail.Contains("Script") && st[0].Detail.Contains("Hidden PS") && !st[0].Detail.Contains("Python") &&
                      st[1].Detail.Contains("Fake") && !st[1].Detail.Contains("Notepad"));
                try { File.Delete(fakeExe); } catch { }

                // 33. Windows Update history: parsing, kinds, wusa's answers.
                var wh = WinUpdate.Parse(
                    "H\t2026-12-10T18:00:00.0000000Z\t1\t2\t2026-12 Cumulative Update for Windows 11 Version 25H2 for x64-based Systems (KB5071234)\r\n" +
                    "H\t2026-12-12T08:00:00.0000000Z\t1\t2\tSecurity Intelligence Update for Microsoft Defender Antivirus - KB2267602 (Version 1.441.1.0)\r\n" +
                    "H\t2026-12-11T09:00:00.0000000Z\t1\t4\tIntel Corporation - Display - 32.0.101.6000\r\n" +
                    "H\t2026-12-09T09:00:00.0000000Z\t2\t2\t2026-11 Cumulative Update for .NET Framework 3.5 and 4.8.1 (KB5070000)\r\n" +
                    "H\tbad date\t1\t2\tIgnored\r\nK\tKB5071234\r\nK\tKB5070000\r\n");
                Check("update history: " + string.Join(", ", wh.Select(x => x.Kind + "/" + x.Result + (x.Installed ? "/inst" : ""))),
                      wh.Count == 4 && wh[0].Kind == "Defender" && wh[1].Kind == "Driver" && wh[1].Failed && wh[2].Kb == "KB5071234" && wh[2].Kind == "Windows" && wh[2].Installed &&
                      wh[3].Removal && wh[3].Result == "Removed" && !wh[3].Installed && wh[3].Kind == ".NET" &&
                      WinUpdate.Kind("Feature update to Windows 11, version 25H2") == "New Windows version" && WinUpdate.Kind("Windows Malicious Software Removal Tool x64 - v5.130") == "Malware removal tool" &&
                      WinUpdate.Kind("2026-12 Update (KB5143899) (26300.10253)") == "Windows" && WinUpdate.Kind("2026-12 Security Update (KB5143579) (26300.10251)") == "Windows" &&
                      WinUpdate.Kind("Microsoft Corporation AudioProcessingObject Driver Update (1.0.4.55794)") == "Driver" &&
                      WinUpdate.Kind("Update for Windows Security platform - KB5007651 (Version 10.0.29700.1004)") == "Defender" && WinUpdate.Kind("2026-11 .NET 8.0.34 Security Update for x64 Client (KB5135243)") == ".NET" &&
                      WinUpdate.Explain("KB1", 3010).Restart && WinUpdate.Explain("KB1", 0).Ok && WinUpdate.Explain("KB1", -2145124329).UseSettings && !WinUpdate.Explain("KB1", 2359303).Ok &&
                      WinUpdate.Uninstall("5071234").UseSettings);

                // 34. Camera and microphone use: app names and "when" words.
                var nowT = new DateTime(2026, 12, 14, 15, 0, 0);
                Check("device use names: " + Privacy.PackageName("Microsoft.WindowsCamera_8wekyb3d8bbwe") + ", " + Privacy.PackageName("5319275A.WhatsAppDesktop_cv1g1gvanyjgm"),
                      Privacy.PackageName("Microsoft.WindowsCamera_8wekyb3d8bbwe") == "Windows Camera" && Privacy.PackageName("5319275A.WhatsAppDesktop_cv1g1gvanyjgm") == "WhatsApp Desktop" &&
                      Privacy.When(new DeviceUse { Start = nowT.AddMinutes(-5) }, nowT) == L.T("In use now") &&
                      Privacy.When(new DeviceUse { Start = nowT.AddHours(-2), Stop = nowT.AddHours(-1) }, nowT).EndsWith("14:00") &&
                      Privacy.When(new DeviceUse { Start = nowT.AddDays(-1), Stop = nowT.AddDays(-1) }, nowT).EndsWith("15:00") &&
                      Privacy.List() != null);

                // 35. Start-up times: reading Windows' measurement, the summary.
                var bp = BootTimes.FromXml("<Data Name='BootTime'>45210</Data><Data Name='MainPathBootTime'>21000</Data>", nowT);
                var bl = new List<BootPoint>();
                for (int k = 0; k < 6; k++) bl.Add(new BootPoint { When = nowT.AddDays(-60 + k), TotalMs = 90000 });
                for (int k = 0; k < 10; k++) bl.Add(new BootPoint { When = nowT.AddDays(-10 + k), TotalMs = 45000 + k * 100 });
                string bsum = BootTimes.Summary(bl);
                Check("start-up times: " + bsum, bp != null && bp.TotalMs == 45210 && bp.DesktopMs == 21000 && BootTimes.FromXml("<Data Name='BootTime'>0</Data>", nowT) == null &&
                      bsum.Contains("45") && bsum.Contains("45 s") == bsum.Contains("45 s") && bsum.Contains(L.F("{0} s faster than before", 45)) && BootTimes.Word(130000) == "Slow");

                // 36. Installed together: other makers within 20 minutes, not the same maker, not a setup day.
                var t0 = new DateTime(2026, 12, 1, 10, 0, 0);
                Func<string, string, int, InstalledProgram> prog = (n, pub, min) => new InstalledProgram { Name = n, Publisher = pub, KeyTime = t0.AddMinutes(min), Installed = t0.Date };
                var main1 = prog("Free PDF Tool", "Example Soft LLC", 0);
                var progs = new List<InstalledProgram> { main1, prog("Some Toolbar", "Adware Inc.", 2), prog("Free PDF Tool Helper", "Example Soft", 1), prog("Later App", "Other", 45) };
                var tog = Programs.Together(main1, progs);
                var crowd = new List<InstalledProgram> { main1 };
                for (int k = 0; k < 12; k++) crowd.Add(prog("App " + k, "Maker " + k, k));
                Check("installed together: " + string.Join(", ", tog.Select(x => x.Name)), tog.Count == 1 && tog[0].Name == "Some Toolbar" && Programs.Together(main1, crowd).Count == 0);

                // 37. Restore point list, DNS choices and the undo script (nothing is changed).
                var rps = RestorePoints.Parse("12\t20261201093012.000000-000\t0\tInstalled Some App\r\n13\t20261210120000.000000-000\t12\tCantos PC Tuner\r\nbad\tx\t0\ty\r\n");
                var ad = new List<DnsAdapter> { new DnsAdapter { Name = "Wi-Fi", Guid = "{11111111-2222-3333-4444-555555555555}", Now = new[] { "192.168.1.53" } } };
                int? curAuto = Dns.Current(ad); string home = Dns.HomeServer(ad);
                ad[0].Static4 = Dns.Clean("9.9.9.9,149.112.112.112\0\0\0 ");
                int? curQ9 = Dns.Current(ad);
                string snap = Dns.Snapshot(ad);
                string dscript = Dns.Script(new[] { Tuple.Create("{11111111-2222-3333-4444-555555555555}", new[] { "1.1.1.1", "bad'; rm" }, new string[0]), Tuple.Create("not-a-guid", new string[0], new string[0]) });
                Check("restore points + DNS: " + rps.Count + " points, now " + curAuto + "/" + curQ9 + ", home " + home,
                      rps.Count == 2 && rps[0].Seq == 13 && rps[0].Kind == "Settings changed" && rps[1].Kind == "Program installed" &&
                      curAuto == 0 && curQ9 == 3 && home == "192.168.1.53" && snap == "{11111111-2222-3333-4444-555555555555}|9.9.9.9,149.112.112.112|" &&
                      dscript.Contains("-ResetServerAddresses; Set-DnsClientServerAddress -InterfaceIndex $a.ifIndex -ServerAddresses @('1.1.1.1')") && !dscript.Contains("rm") && !dscript.Contains("not-a-guid") && dscript.EndsWith("Clear-DnsClientCache; 'OK'"));

                // 38. Right-click "Search online": only the name is searched, never the folder (it can hold the user name).
                string tail = L.Es ? " qué es" : " what is it";
                var it1 = new Lookup.Item { Name = "SuperF4", Path = Lookup.PathIn("\"C:\\Users\\someone\\AppData\\Roaming\\SuperF4\\SuperF4.exe\" -tray"), Hint = "Some Maker" };
                string q1 = Lookup.Query(it1), url1 = Lookup.SearchUrl(it1);
                Settings.SearchEngine = "duckduckgo"; string urlDdg = Lookup.SearchUrl(it1);
                Settings.SearchEngine = "nonsense"; string engBad = Settings.SearchEngine;
                Settings.Set("searchEngine", null);
                string q2 = Lookup.Query(new Lookup.Item { Path = "D:\\Games\\SteamLibrary\\" });
                string q3 = Lookup.Query(new Lookup.Item { Name = "Corsair iCUE5 Software", Hint = "Corsair" });
                string q4 = Lookup.Query(new Lookup.Item { Name = "  Battle.net ", Hint = "Blizzard Entertainment" });
                Check("search online: " + q1 + " | " + q2 + " | " + q3 + " | " + q4,
                      it1.Path == "C:\\Users\\someone\\AppData\\Roaming\\SuperF4\\SuperF4.exe" &&
                      q1 == "\"SuperF4.exe\" Some Maker" + tail && !url1.Contains("someone") && url1.StartsWith("https://www.google.com/search?q=") && urlDdg == "https://duckduckgo.com/?q=" + url1.Substring(url1.IndexOf("?q=") + 3) && engBad == "google" &&
                      q2 == "\"SteamLibrary\"" + tail && q3 == "\"Corsair iCUE5 Software\"" + tail && q4 == "\"Battle.net\" Blizzard Entertainment" + tail &&
                      Lookup.PathIn("HKLM\\SOFTWARE\\Corsair") == null && Lookup.PathIn(L.T("Store app")) == null && Lookup.PathIn("") == null &&
                      Lookup.Query(new Lookup.Item { Path = "C:\\" }) == null && Lookup.Query(new Lookup.Item { Name = "—" }) == null);

                // 39. Find a tool ignores case and accents; Simple mode hides an advanced tool and what's on it, and only while it's on.
                var advHost = new System.Windows.Forms.Panel(); var advBtn = Ui.Advanced(new System.Windows.Forms.Button()); var advChild = new System.Windows.Forms.Label(); advBtn.Controls.Add(advChild); advHost.Controls.Add(advBtn);
                bool simpleWas = Settings.Simple;
                Settings.Simple = false; Ui.ApplySimple(); bool shownOff = !Ui.HiddenBySimple(advChild) && !Ui.HiddenBySimple(advHost);
                Settings.Simple = true; Ui.ApplySimple(); bool hiddenOn = Ui.HiddenBySimple(advChild) && Ui.HiddenBySimple(advBtn) && !Ui.HiddenBySimple(advHost);
                Settings.Simple = simpleWas; Ui.ApplySimple();
                string fold = Finder.Fold("Configuración DNS — Ñandú");
                Check("find a tool + simple mode: " + fold + ", hidden only in Simple " + (shownOff && hiddenOn), fold == "configuracion dns — nandu" && shownOff && hiddenOn);

                // 40. Overview → Open: the finding's item picks its row: exact first, then the start of a name, then inside one.
                var mg = new System.Windows.Forms.DataGridView(); mg.Columns.Add("n", "Name"); mg.Columns.Add("p", "Publisher");
                mg.Rows.Add("Microsoft Word 2010 Viewer", "Microsoft"); mg.Rows.Add("Microsoft Word 2010", "Microsoft Corporation"); mg.Rows.Add("Wi-Fi driver (Intel)", "Intel");
                var mgs = new List<System.Windows.Forms.DataGridView> { mg };
                var m1 = Page.Match(mgs, "microsoft word 2010"); var m2 = Page.Match(mgs, "Wi-Fi driver"); var m3 = Page.Match(mgs, "Nothing like it");
                var fAbout = new Finding(Sev.Warn, "Security", "t", "d", "programs").About("Microsoft Word 2010");
                Check("open on a finding: exact row " + (m1 == null ? -1 : m1.Index) + ", start " + (m2 == null ? -1 : m2.Index) + ", none " + (m3 == null),
                      m1 != null && m1.Index == 1 && m2 != null && m2.Index == 2 && m3 == null && fAbout.Item == "Microsoft Word 2010");

                // 41. Running now: Windows' process list has this program and the System process; copies group by file; nothing of Windows can be ended.
                var procs = Running.Snapshot();
                var rs = new Running(); rs.Sample(); var apps = rs.Sample();
                var meApp = apps.FirstOrDefault(a => a.Self);
                var sys = apps.FirstOrDefault(a => a.Pids.Contains(4));
                Check("running now: " + procs.Count + " processes, " + apps.Count + " programs, meApp " + (meApp == null ? "missing" : Util.Size(meApp.Memory) + " " + meApp.Advice) + ", System can end " + (sys != null && sys.CanEnd),
                      procs.Count > 20 && procs.Any(p => p.Pid == System.Diagnostics.Process.GetCurrentProcess().Id && p.PrivateWs > 0) && meApp != null && meApp.Memory > 0 && !meApp.CanEnd
                      && meApp.Advice == "This is Cantos PC Tuner" && sys != null && !sys.CanEnd && apps.Count < procs.Count);

                // 42. Last opened: Windows' ROT13 names, known folders, and which programs count as "not opened in 6 months".
                string pf = Path.Combine(data, "Program Files");
                foreach (var d in new[] { "Old Tool", "Fresh Install", "Epic Games\\Some Game", "Tray Thing", "VCR", "Never Seen" }) Directory.CreateDirectory(Path.Combine(pf, d));
                var lu = new List<InstalledProgram>
                {
                    new InstalledProgram { Name = "Old Tool", Publisher = "X", InstallLocation = pf + "\\Old Tool", Installed = DateTime.Now.AddYears(-2) },
                    new InstalledProgram { Name = "Fresh Install", Publisher = "X", InstallLocation = pf + "\\Fresh Install", Installed = DateTime.Now.AddDays(-3) },
                    new InstalledProgram { Name = "Some Game", Publisher = "X", InstallLocation = pf + "\\Epic Games\\Some Game", Installed = DateTime.Now.AddYears(-2) },
                    new InstalledProgram { Name = "Tray Thing", Publisher = "X", InstallLocation = pf + "\\Tray Thing", Installed = DateTime.Now.AddYears(-2) },
                    new InstalledProgram { Name = "Visual C++ Runtime", Publisher = "X", InstallLocation = pf + "\\VCR", Installed = DateTime.Now.AddYears(-2) },
                    new InstalledProgram { Name = "Never Seen", Publisher = "X", InstallLocation = pf + "\\Never Seen", Installed = DateTime.Now.AddYears(-2) },
                };
                var old = DateTime.Now.AddYears(-1);
                var runs = new List<LastUse.Run>();
                foreach (var d in new[] { "Old Tool", "Fresh Install", "Epic Games\\Some Game", "Tray Thing", "VCR" })
                    runs.Add(new LastUse.Run { Name = "x", Path = pf + "\\" + d + "\\app.exe", Last = old, Count = 3 });
                LastUse.Apply(lu, runs, new List<LastUse.Use>(), new List<string> { pf + "\\Tray Thing\\tray.exe" });
                string listed = string.Join(",", lu.Where(LastUse.NotIn6Months).Select(p => p.Name));
                string rot = LastUse.Rot13("{6Q809377-6NS0-444O-8957-N3773S02200R}\\Abgrcnq++\\abgrcnq++.rkr");
                string exp = LastUse.Expand(rot);
                Check("last opened: listed [" + listed + "], game date " + lu[2].LastOpened + ", expands to " + exp,
                      listed == "Old Tool" && lu[0].Opens == 3 && !lu[2].LastOpened.HasValue && lu[3].StartsItself && !lu[5].LastOpened.HasValue
                      && exp != null && exp.Equals(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) + "\\Notepad++\\notepad++.exe", StringComparison.OrdinalIgnoreCase));

                // 43. Leftover folders: Windows' own and a game company's folder (Activision for Call of Duty) aren't listed; a stranger is.
                var ownerProgs = new List<InstalledProgram> { new InstalledProgram { Name = "Call of Duty", Publisher = "Blizzard Entertainment" }, new InstalledProgram { Name = "Mozilla Firefox (x64 en-US)", Publisher = "Mozilla" } };
                var none = new List<string> { "C:\\Elsewhere\\x.exe" };
                string o1 = Orphans.Owner("C:\\ProgramData\\Activision", none, ownerProgs), o2 = Orphans.Owner("C:\\ProgramData\\Microsoft", none, ownerProgs),
                       o3 = Orphans.Owner("C:\\Program Files\\Mozilla Firefox", none, ownerProgs), o4 = Orphans.Owner("C:\\Program Files\\Gone Tool", none, ownerProgs),
                       o5 = Orphans.Owner("C:\\Program Files\\Gone Tool", new List<string> { "C:\\Program Files\\Gone Tool\\svc.exe" }, ownerProgs);
                Check("leftover folders: Activision → " + o1 + ", Microsoft → " + o2 + ", Firefox → " + o3 + ", stranger → " + (o4 ?? "listed") + ", with a service → " + o5,
                      o1 == "Call of Duty" && o2 != null && o3 == "Mozilla Firefox (x64 en-US)" && o4 == null && o5 == "In use");

                // 44. DNS speed test: the question it sends is a standard one (nothing is changed; no network here).
                var dq = Dns.Query("example.com", 0x1234);
                Check("dns question: " + dq.Length + " bytes", dq.Length == 29 && dq[0] == 0x12 && dq[1] == 0x34 && dq[2] == 1 && dq[5] == 1 && dq[12] == 7 && dq[20] == 3 && dq[24] == 0 && dq[26] == 1 && dq[28] == 1);

                // 45. End task stops only the process it listed: a copy of ping started here survives a wrong start time, then ends.
                string pingCopy = Path.Combine(data, "cantos-test-ping.exe");
                File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), pingCopy, true);
                using (var pp = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(pingCopy, "-n 60 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false }))
                {
                    System.Threading.Thread.Sleep(700);
                    var grp = new Running().Sample().FirstOrDefault(x => x.Path != null && x.Path.Equals(pingCopy, StringComparison.OrdinalIgnoreCase));
                    int wrong = -1, right = -1; bool aliveAfterWrong = false;
                    if (grp != null)
                    {
                        var stale = new RunningApp { Path = grp.Path, Name = grp.Name };
                        stale.Pids.Add(pp.Id); stale.Started.Add(grp.Started[0] - 50000000);
                        wrong = Running.End(stale);
                        aliveAfterWrong = !pp.HasExited;
                        right = Running.End(grp);
                    }
                    bool ended = pp.WaitForExit(5000);
                    if (!ended) try { pp.Kill(); } catch { }
                    Check("end task: listed " + (grp != null) + ", wrong start time refused " + wrong + " and alive " + aliveAfterWrong + ", right one failed " + right + ", ended " + ended,
                          grp != null && grp.CanEnd && wrong == 1 && aliveAfterWrong && right == 0 && ended);
                }

                // 46. Running now's disk figures: Windows' process list says what this program read and wrote, matching the
                //     documented per-process counter before and after (4 MB written and read back in between).
                var io1 = Running.OwnIo();
                string ioFile = Path.Combine(data, "io-test.bin");
                File.WriteAllBytes(ioFile, new byte[4 * 1048576]);
                File.ReadAllBytes(ioFile);
                var mine = Running.Snapshot().FirstOrDefault(p => p.Pid == System.Diagnostics.Process.GetCurrentProcess().Id);
                var io2 = Running.OwnIo();
                Check("running now disk: read " + (mine == null ? -1 : mine.IoRead) + " between " + io1[0] + " and " + io2[0] + ", written " + (mine == null ? -1 : mine.IoWrite) + " between " + io1[1] + " and " + io2[1]
                      + ", shown as " + new Rate(1.5 * 1048576) + " / " + new Rate(1000) + " / " + new Rate(0),
                      mine != null && io1 != null && io2 != null && mine.IoRead >= io1[0] && mine.IoRead <= io2[0] && mine.IoWrite >= io1[1] + 4 * 1048576 && mine.IoWrite <= io2[1]
                      && new Rate(1.5 * 1048576).ToString() == L.F("{0} MB/s", (1.5).ToString("0.0", L.Culture)) && new Rate(0).ToString() == L.F("{0} MB/s", "0"));

                // 47. Sleep and wake: Windows' wake events from samples (power button, network card, timer, unknown), device kinds,
                //     and the wake timer setting from powercfg's answer. Nothing is changed.
                Func<string, string, int, string, string, string> wx = (sl, wk, type, text, ctx) =>
                    "<Event><EventData><Data Name='SleepTime'>" + sl + "</Data><Data Name='WakeTime'>" + wk + "</Data><Data Name='WakeSourceType'>" + type +
                    "</Data><Data Name='WakeSourceText'>" + text + "</Data><Data Name='WakeTimerOwner'></Data><Data Name='WakeTimerContext'>" + ctx + "</Data></Event>";
                string wokeAt = DateTime.UtcNow.AddHours(-1).ToString("o"), sleptAt = DateTime.UtcNow.AddHours(-3).ToString("o");
                var wk1 = Sleep.FromXml(wx(sleptAt, wokeAt, 1, "", ""));
                var wk2 = Sleep.FromXml(wx(sleptAt, wokeAt, 5, "Realtek PCIe 2.5GbE Family Controller", ""));
                var wk3 = Sleep.FromXml(wx(sleptAt, wokeAt, 3, "", "Windows will execute &apos;NT TASK\\Microsoft\\Windows\\UpdateOrchestrator\\Reboot&apos; scheduled task"));
                var wk4 = Sleep.FromXml(wx(sleptAt, wokeAt, 0, "", ""));
                var wk5 = Sleep.FromXml(wx(sleptAt, wokeAt, 5, "HID Keyboard Device (002)", ""));
                var wkAll = new List<WakeEvent> { wk1, wk2, wk3, wk4, wk5 };
                string wsum = Sleep.ByItselfSummary(wkAll, 7);
                var tm = Sleep.ParseTimers("Power Setting GUID: bd3b718a-0680-4d9d-8ab2-e1d2b4ac806d  (Allow wake timers)\r\n  Possible Setting Index: 000\r\n  Current AC Power Setting Index: 0x00000001\r\n  Current DC Power Setting Index: 0x00000002\r\n");
                Check("sleep and wake: " + wk1.Who + " / " + wk2.Who + " / " + wk3.Who + " (" + wk3.Detail + ") / " + wk4.Who + " / " + wk5.Who + "; " + wsum + "; timers " + (tm == null ? "null" : tm[0] + "/" + tm[1]),
                      wk1.Who == "Power button" && !wk1.ByItself && wk2.Who == "Network card" && wk2.ByItself && wk3.Who == "Wake timer" && wk3.ByItself && wk3.Detail.Contains("'NT TASK")
                      && !wk4.ByItself && wk5.Who == "Keyboard or mouse" && !wk5.ByItself && Math.Abs((wk1.Woke - wk1.Slept).TotalHours - 2) < 0.01
                      && wsum != null && wsum.Contains("2") && !wsum.Contains("unknown") && tm != null && tm[0] == 1 && tm[1] == 2 && Sleep.ParseTimers("no numbers") == null
                      && Sleep.DeviceKind("Intel(R) USB 3.1 eXtensible Host Controller - 1.10 (Microsoft)") == "USB controller" && Sleep.DeviceKind("Infrared receiver") == "Device"
                      && Sleep.DeviceKind("ACPI Wake Alarm") == "Wake alarm" && Sleep.DeviceKind("Controlador de red Realtek") == "Network card");

                // 48. Launcher play dates: Steam's account file (a game's entry with other blocks inside it), its install
                //     record (0 = never played), library folders, Battle.net's per-game date (nothing else read), which
                //     program is which game, and "not opened in 6 months" for a game only with a launcher's record.
                long oldUnix = (long)(DateTime.UtcNow.AddMonths(-9) - new DateTime(1970, 1, 1)).TotalSeconds, newUnix = (long)(DateTime.UtcNow.AddDays(-3) - new DateTime(1970, 1, 1)).TotalSeconds;
                string vdf = "\"UserLocalConfigStore\"\n{\n\t\"Software\"\n\t{\n\t\t\"Valve\"\n\t\t{\n\t\t\t\"Steam\"\n\t\t\t{\n\t\t\t\t\"apps\"\n\t\t\t\t{\n"
                           + "\t\t\t\t\t\"1240440\"\n\t\t\t\t\t{\n\t\t\t\t\t\t\"cloud\"\n\t\t\t\t\t\t{\n\t\t\t\t\t\t\t\"last_sync_state\"\t\t\"synchronized\"\n\t\t\t\t\t\t}\n\t\t\t\t\t\t\"LastPlayed\"\t\t\"" + oldUnix + "\"\n\t\t\t\t\t\t\"Playtime\"\t\t\"500\"\n\t\t\t\t\t}\n"
                           + "\t\t\t\t\t\"999\"\n\t\t\t\t\t{\n\t\t\t\t\t\t\"LastPlayed\"\t\t\"" + newUnix + "\"\n\t\t\t\t\t}\n\t\t\t\t}\n\t\t\t\t\"LastPlayed\"\t\t\"" + newUnix + "\"\n\t\t\t}\n\t\t}\n\t}\n}\n";
                var lc = Played.FromLocalConfig(vdf);
                var acf1 = Played.FromManifest("\"AppState\"\n{\n\t\"appid\"\t\t\"2437170\"\n\t\"name\"\t\t\"Game\"\n\t\"LastPlayed\"\t\t\"0\"\n}");
                var acf2 = Played.FromManifest("\"AppState\"\n{\n\t\"appid\"\t\t\"386360\"\n\t\"LastPlayed\"\t\t\"" + oldUnix + "\"\n}");
                var libsFound = Played.Libraries("\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"C:\\\\Program Files (x86)\\\\Steam\"\n\t}\n\t\"1\"\n\t{\n\t\t\"path\"\t\t\"D:\\\\SteamLibrary\"\n\t}\n}");
                var bn = Played.FromBattleNet("{\"Client\":{\"SavedAccountNames\":\"someone@example.com\"},\"Games\":{\"battle_net\":{},\"auks\":{\"LastActioned\":\"" + newUnix + "\",\"LastPlayed\":\"" + oldUnix + "\"},\"zeus\":{\"LastPlayed\":\"0\"}}}");
                string pf86 = Path.Combine(data, "Program Files (x86)");
                Func<string, string, string, InstalledProgram> game = (nm, unStr, loc) => { Directory.CreateDirectory(loc); return new InstalledProgram { Name = nm, UninstallString = unStr, InstallLocation = loc, Publisher = "Game Maker", KeyTime = DateTime.Now.AddDays(-2) }; };
                var gSteam = game("Old Steam Game", "\"" + pf86 + "\\Steam\\steam.exe\" steam://uninstall/1240440", Path.Combine(pf86, "Steam\\steamapps\\common\\Old Steam Game"));
                var gNew = game("New Steam Game", "\"" + pf86 + "\\Steam\\steam.exe\" steam://uninstall/999", Path.Combine(pf86, "Steam\\steamapps\\common\\New Steam Game"));
                var gBnet = game("Big Shooter", "\"" + pf86 + "\\Battle.net\\Blizzard Uninstaller.exe\" --lang=enUS --uid=auks --displayname=\"Big Shooter\"", Path.Combine(pf86, "Big Shooter"));
                var gEpic = game("Epic Game", "\"" + pf86 + "\\Epic Games\\Launcher\\uninstall.exe\" Epic Game", Path.Combine(pf86, "Epic Games\\Epic Game"));
                var gBnetApp = game("Battle.net", "\"" + pf86 + "\\Battle.net\\Battle.net Uninstaller.exe\" --lang=enUS --uid=battle.net --displayname=\"Battle.net\"", Path.Combine(pf86, "Battle.net"));
                var games = new List<InstalledProgram> { gSteam, gNew, gBnet, gEpic, gBnetApp };
                var playedAll = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in lc) playedAll["steam:" + kv.Key] = kv.Value;
                foreach (var kv in bn) playedAll[kv.Key] = kv.Value;
                LastUse.Apply(games, new List<LastUse.Run>(), new List<LastUse.Use>(), new List<string>(), playedAll);
                string lnch;
                Check("launcher play dates: account file " + string.Join(",", lc.Keys) + ", install records " + (acf1 == null ? "none" : acf1.Item1) + "/" + (acf2 == null ? "none" : acf2.Item1)
                      + ", libraries " + string.Join(" + ", libsFound) + ", Battle.net " + string.Join(",", bn.Keys) + "; not opened in 6 months: "
                      + string.Join(", ", games.Where(LastUse.NotIn6Months).Select(g => g.Name + " (" + g.PlayedIn + ")")),
                      lc.Count == 2 && lc.ContainsKey("1240440") && Math.Abs((lc["1240440"] - DateTime.Now.AddMonths(-9)).TotalDays) < 1 && acf1 == null && acf2 != null && acf2.Item1 == "386360"
                      && libsFound.Count == 2 && libsFound[1] == "D:\\SteamLibrary" && bn.Count == 1 && bn.ContainsKey("bnet:auks")
                      && Played.Key(gBnetApp, out lnch) == null && Played.Key(gBnet, out lnch) == "bnet:auks" && lnch == "Battle.net"
                      && gSteam.Launcher && gSteam.PlayedIn == "Steam" && LastUse.NotIn6Months(gSteam) && !LastUse.NotIn6Months(gNew) && LastUse.NotIn6Months(gBnet)
                      && gEpic.Launcher && !gEpic.LastOpened.HasValue && !LastUse.NotIn6Months(gEpic) && !LastUse.NotIn6Months(gBnetApp));

                // 49. Start later: the task for a registry entry (its own arguments, & escaped), an all-users entry (every
                //     user's sign-in) and a Start-up folder shortcut; Task Scheduler checks each without registering it
                //     (validate only), and afterwards no such task exists. The name reads laterName as the app and the delay.
                string meSid = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
                var stRun = new StartupItem { Name = "Chat & Talk", Kind = "Run", Hive = Microsoft.Win32.RegistryHive.CurrentUser, Enabled = true,
                                              Command = "\"C:\\Users\\Someone\\AppData\\Local\\Chat\\Update.exe\" --processStart \"Chat.exe\" --a=1&b=2" };
                var stAll = new StartupItem { Name = "Cloud Drive", Kind = "Run", Hive = Microsoft.Win32.RegistryHive.LocalMachine, Enabled = true, Command = "C:\\Program Files\\Cloud\\cloud.exe /background" };
                var stLnk = new StartupItem { Name = "Notes", Kind = "Folder", Hive = Microsoft.Win32.RegistryHive.CurrentUser, Enabled = true, FilePath = "C:\\Users\\Someone\\Start Menu\\Programs\\Startup\\Notes.lnk", Command = "C:\\Notes\\notes.exe" };
                string xRun = Later.Xml(stRun, 60, meSid), xAll = Later.Xml(stAll, 120, meSid), xLnk = Later.Xml(stLnk, 30, meSid);
                string nRun = Later.TaskName(stRun.Name, 60);
                string vRun = Later.Validate(nRun, xRun), vAll = Later.Validate(Later.TaskName(stAll.Name, 120), xAll), vLnk = Later.Validate(Later.TaskName(stLnk.Name, 30), xLnk);
                var laterName = Later.Parse(nRun);
                bool notMade = Util.Run(Util.Sys("schtasks.exe"), "/Query /TN \"\\" + nRun + "\"", 30000).Code != 0;
                Check("start later: task check " + (vRun ?? "OK") + " / all users " + (vAll ?? "OK") + " / shortcut " + (vLnk ?? "OK") + "; name " + nRun + " reads back as " + (laterName == null ? "?" : laterName.Item1 + ", " + laterName.Item2 + " s")
                      + "; registered afterwards: " + (notMade ? "no" : "YES") + "; turned-off entry: " + Later.Check(new StartupItem { Name = "X", Kind = "Run", Enabled = false, Command = "x.exe" }),
                      vRun == null && vLnk == null && (vAll == null || !Util.IsAdmin) && notMade && laterName != null && laterName.Item1 == "Chat & Talk" && laterName.Item2 == 60
                      && xRun.Contains("<Delay>PT60S</Delay>") && xRun.Contains("<ExecutionTimeLimit>PT0S</ExecutionTimeLimit>") && xRun.Contains("<UserId>" + meSid + "</UserId>")
                      && xRun.Contains("<Arguments>--processStart &quot;Chat.exe&quot; --a=1&amp;b=2</Arguments>") && xRun.Contains("<WorkingDirectory>C:\\Users\\Someone\\AppData\\Local\\Chat</WorkingDirectory>")
                      && xAll.Contains("<GroupId>S-1-5-32-545</GroupId>") && !xAll.Contains("<UserId>") && xAll.Contains("<Arguments>/background</Arguments>")
                      && xLnk.Contains("explorer.exe</Command>") && xLnk.Contains("Notes.lnk&quot;</Arguments>") && Later.Parse("Some other task") == null
                      && Later.Check(new StartupItem { Name = "X", Kind = "Run", Enabled = false, Command = "x.exe" }) != null && Later.Check(new StartupItem { Name = "T", Kind = "Task", Enabled = true }) != null);

                // 50. Crashes and freezes from sample events in Windows' own format: a crash and a freeze of one program
                //     grouped together, a freeze while closing, a blue screen recorded twice (kept once), 0x1000007E read
                //     as 0x7E, a sudden power-off, the power button held, a graphics driver reset, and the summary line.
                Func<string, string> ev = body => "<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><Provider Name='X'/></System><EventData>" + body + "</EventData></Event>";
                Func<string, string, string> dn = (n, v) => "<Data Name='" + n + "'>" + v + "</Data>";
                var cT0 = DateTime.Now.AddDays(-1);
                string appPath = "C:\\Program Files\\Tool Maker\\Tool\\tool.exe";
                var cList = new List<CrashEvent>
                {
                    Crashes.FromAppError(ev(dn("AppName", "tool.exe") + dn("AppVersion", "2.1.0.0") + dn("ModuleName", "KERNELBASE.dll") + dn("ExceptionCode", "e0434352") + dn("AppPath", appPath)), cT0),
                    Crashes.FromAppError(ev(dn("AppName", "tool.exe") + dn("AppVersion", "2.1.0.0") + dn("ModuleName", "tool.dll") + dn("ExceptionCode", "c0000005") + dn("AppPath", appPath)), cT0.AddHours(2)),
                    Crashes.FromHang(ev(dn("AppName", "tool.exe") + dn("ExeFileName", appPath) + dn("HangType", "Cross-thread")), cT0.AddHours(3)),
                    Crashes.FromHang(ev(dn("AppName", "adb.exe") + dn("ExeFileName", "C:\\Sdk\\adb.exe") + dn("HangType", "Cross-thread;Quiesce")), cT0.AddHours(4)),
                    Crashes.FromKernelPower(ev(dn("BugcheckCode", "159") + dn("SleepInProgress", "0") + dn("PowerButtonTimestamp", "0")), cT0.AddHours(5)),
                    Crashes.FromBugCheck(ev(dn("param1", "0x0000009f (0x0000000000000003, 0xffffb00c1a2b3c40)") + dn("param2", "C:\\WINDOWS\\Minidump\\121426-01.dmp")), cT0.AddHours(5).AddMinutes(1)),
                    Crashes.FromKernelPower(ev(dn("BugcheckCode", "268435582")), cT0.AddHours(6)),
                    Crashes.FromKernelPower(ev(dn("BugcheckCode", "0") + dn("SleepInProgress", "0") + dn("PowerButtonTimestamp", "0") + dn("LongPowerButtonPressDetected", "false")), cT0.AddHours(7)),
                    Crashes.FromKernelPower(ev(dn("BugcheckCode", "0") + dn("SleepInProgress", "0") + dn("PowerButtonTimestamp", "133456789") + dn("LongPowerButtonPressDetected", "true")), cT0.AddHours(8)),
                    Crashes.FromDisplay("<Event><System><Provider Name='Display'/></System><EventData><Data>nvlddmkm</Data><Data></Data></EventData></Event>", cT0.AddHours(9), ""),
                    Crashes.FromAppError(ev(dn("AppVersion", "1.0")), cT0),
                };
                var cTidy = Crashes.Tidy(cList.Where(c => c != null).ToList());
                var cApps = Crashes.ByApp(cTidy);
                var blues = cTidy.Where(c => c.Kind == "bluescreen").ToList();
                string cSum = Crashes.Summary(cTidy, 30);
                Check("crashes and freezes: " + cApps.Count + " programs (" + string.Join(", ", cApps.Select(c => c.Name + " " + c.Crashes + "/" + c.Hangs)) + "), blue screens "
                      + string.Join(" + ", blues.Select(b => b.Code + " " + Crashes.StopName(b.Code))) + ", power-offs " + string.Join("/", cTidy.Where(c => c.Kind == "poweroff").Select(c => c.Detail == "" ? "plain" : c.Detail))
                      + ", driver " + string.Join("", cTidy.Where(c => c.Kind == "gpu").Select(c => c.App)) + "; " + cSum,
                      cList[10] == null && cApps.Count == 2 && cApps[0].Name == "tool.exe" && cApps[0].Crashes == 2 && cApps[0].Hangs == 1 && cApps[0].Path == appPath
                      && cList[0].Code == "0xe0434352" && cList[3].Detail == "while closing"
                      && blues.Count == 2 && blues.Any(b => b.Code == "0x0000009F" && b.Path.EndsWith(".dmp")) && blues.Any(b => Crashes.StopName(b.Code) == "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED")
                      && cTidy.Count(c => c.Kind == "poweroff") == 2 && cTidy.Any(c => c.Kind == "poweroff" && c.Detail == "button") && cTidy.Any(c => c.Kind == "gpu" && c.App == "nvlddmkm")
                      && cTidy[0].When >= cTidy[cTidy.Count - 1].When && cSum.Contains("2") && Crashes.StopCode("0x1000007E") == 0x7E && Crashes.StopCode("0xC000021A") == 0xC000021A
                      && Crashes.StopAdvice("0x00000116").Contains("graphics") && Crashes.AppAdvice(cApps[1]).Contains("being closed")
                      && Crashes.ByApp(new List<CrashEvent> { new CrashEvent { Kind = "crash", App = "h.exe", Path = "C:\\Program Files\\WindowsApps\\Maker.App_5.38.0.0_x64__abc\\h.exe", When = cT0 },
                                                             new CrashEvent { Kind = "crash", App = "h.exe", Path = "C:\\Program Files\\WindowsApps\\Maker.App_5.39.0.0_x64__abc\\h.exe", When = cT0.AddHours(1) } })
                             .Select(c => c.Crashes + " " + c.Path).SingleOrDefault() == "2 C:\\Program Files\\WindowsApps\\Maker.App_5.39.0.0_x64__abc\\h.exe");

                // 51. Why is it slow?: a made-up busy PC (processor, memory, disk, a full drive C:, a waiting restart, Power
                //     saver, many start-up apps, a program that keeps crashing) gives each answer with where to fix it; a calm
                //     PC gives only good news. Freezes while closing don't count.
                long gb = 1073741824L;
                var busyPc = Slow.Sample();
                var calmPc = new SlowInput { Cpu = 7, MemTotal = 32 * gb, MemUsed = 11 * gb, DiskTotal = 200000, FreeC = 300 * gb, SizeC = 1000 * gb, UptimeDays = 0.4, Plan = "Balanced", StartupOn = 6, Overlay = "" };
                var busyF = Slow.Judge(busyPc);
                var calmF = Slow.Judge(calmPc);
                Func<string, Finding> bf = w => busyF.FirstOrDefault(x => x.Title.Contains(w));
                var effF = Slow.Judge(new SlowInput { Cpu = 5, MemTotal = 8 * gb, MemUsed = 2 * gb, FreeC = 100 * gb, SizeC = 200 * gb, Overlay = Slow.Efficiency, UptimeDays = 30, StartupOn = 3 });
                Check("why is it slow: busy PC -> " + string.Join(" | ", busyF.Where(x => x.Sev >= Sev.Info).Select(x => x.Title + (x.Page != null ? " [" + x.Page + (x.Item != null ? " " + x.Item : "") + "]" : "") + (x.Fix != null ? " {" + x.Fix + "}" : "")))
                      + "; calm PC -> " + Slow.Summary(calmF) + "; power mode -> " + string.Join(", ", effF.Where(x => x.Sev >= Sev.Info).Select(x => x.Title + " {" + x.Fix + "}")),
                      L.Es ? busyF.Count(x => x.Sev >= Sev.Info) >= 8 && busyF[0].Sev == Sev.Warn && calmF.All(x => x.Sev == Sev.Good) && effF.Any(x => x.Fix == "restart" && x.Title.Contains("30")) :
                      bf("processor") != null && bf("processor").Sev == Sev.Warn && bf("processor").Page == "startup:4" && bf("processor").Item == "Big Game"
                      && bf("Memory") != null && bf("Memory").Sev == Sev.Warn && bf("Memory").Item == "Browser" && bf("disk is busy") != null && bf("disk is busy").Item == "Launcher"
                      && bf("almost full") != null && bf("almost full").Page == "cleaner" && bf("restart is waiting") != null && bf("restart is waiting").Fix == "restart" && bf("restart is waiting").Detail.Contains("21")
                      && bf("Power plan") != null && bf("Power plan").Fix == "power-balanced" && bf("start with Windows") != null && bf("start with Windows").Page == "startup"
                      && bf("flaky.exe") != null && bf("flaky.exe").Title.Contains("3") && bf("flaky.exe").Page == "dialog:crashes" && bf("tool.exe") == null
                      && busyF[0].Sev == Sev.Warn && calmF.All(x => x.Sev == Sev.Good) && Slow.Summary(calmF).StartsWith("Nothing")
                      && effF.Any(x => x.Fix == "url:ms-settings:powersleep") && effF.Any(x => x.Fix == "restart" && x.Title.Contains("30")));

                // 52. Prefetch: a made-up Windows 10/11 Prefetch file, packed the way Windows packs it, unpacks; its program's
                //     path comes from the volume serial (a drive that isn't here gives nothing), the newest of its run times
                //     wins, and a cut-off 29-letter name still finds its file. In the Programs list, a launcher's game gets
                //     its date from it however old it is ("from Windows"); any other program only when it's newer. An
                //     installer, updater or crash reporter running isn't a use.
                Func<uint, string, string[], DateTime[], byte[]> scca = (ver, exeName, files, runTimes) =>
                {
                    string names = string.Join("\0", files) + "\0";
                    var raw = new byte[0x200 + names.Length * 2 + 16];
                    Buffer.BlockCopy(BitConverter.GetBytes(ver), 0, raw, 0, 4);
                    Buffer.BlockCopy(System.Text.Encoding.ASCII.GetBytes("SCCA"), 0, raw, 4, 4);
                    var nb = System.Text.Encoding.Unicode.GetBytes(exeName);
                    Buffer.BlockCopy(nb, 0, raw, 0x10, Math.Min(58, nb.Length));
                    Buffer.BlockCopy(BitConverter.GetBytes(0x200), 0, raw, 0x64, 4);
                    Buffer.BlockCopy(BitConverter.GetBytes(names.Length * 2), 0, raw, 0x68, 4);
                    for (int ri = 0; ri < runTimes.Length; ri++) Buffer.BlockCopy(BitConverter.GetBytes(runTimes[ri].ToFileTime()), 0, raw, 0x80 + ri * 8, 8);
                    Buffer.BlockCopy(System.Text.Encoding.Unicode.GetBytes(names), 0, raw, 0x200, names.Length * 2);
                    return raw;
                };
                var pfDrives = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "1234abcd", "D:" } };
                DateTime pfNew = DateTime.Now.AddDays(-2), pfOld = DateTime.Now.AddMonths(-9);
                var pfRaw = scca(30, "ACSHADOWS.EXE", new[] { "\\VOLUME{01d7aaaaaaaaaaaa-1234abcd}\\WINDOWS\\SYSTEM32\\NTDLL.DLL", "\\VOLUME{01d7aaaaaaaaaaaa-1234abcd}\\GAMES\\AC SHADOWS\\ACSHADOWS.EXE" },
                                 new[] { DateTime.Now.AddDays(-20), pfNew, DateTime.Now.AddDays(-9) });
                var pfFile = Prefetch.Pack(pfRaw);
                var pfBack = Prefetch.Unpack(pfFile);
                var pfE = Prefetch.Parse(pfBack, pfDrives);
                var pfLong = Prefetch.Parse(scca(31, "AVERYLONGPROGRAMNAMETHATISCUT", new[] { "\\VOLUME{01d7aaaaaaaaaaaa-1234abcd}\\TOOLS\\AVERYLONGPROGRAMNAMETHATISCUTOFF.EXE" }, new[] { pfOld }), pfDrives);
                var pfGone = Prefetch.Parse(scca(30, "OLD.EXE", new[] { "\\VOLUME{01d7aaaaaaaaaaaa-99999999}\\OLD\\OLD.EXE" }, new[] { pfOld }), pfDrives);
                var pfJunk = Prefetch.Unpack(new byte[] { (byte)'M', (byte)'A', (byte)'M', 4, 0, 1, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 });
                string pfRoot = Path.Combine(data, "Program Files (x86)");
                Func<string, string, InstalledProgram> pfProg = (nm, folder) => { Directory.CreateDirectory(folder); return new InstalledProgram { Name = nm, InstallLocation = folder, UninstallString = "\"" + folder + "\\uninstall.exe\"", Publisher = "Maker", KeyTime = DateTime.Now.AddYears(-1) }; };
                var pfEpic = pfProg("Shadow Game", Path.Combine(pfRoot, "Epic Games\\Shadow Game"));
                var pfTool = pfProg("Plain Tool", Path.Combine(pfRoot, "Plain Tool"));
                LastUse.Apply(new List<InstalledProgram> { pfEpic, pfTool }, new List<LastUse.Run>(),
                              new List<LastUse.Use> { new LastUse.Use { Path = Path.Combine(pfRoot, "Plain Tool\\tool.exe"), When = DateTime.Now.AddDays(-30) } }, new List<string>(), null,
                              new List<Prefetch.Entry> { new Prefetch.Entry { Exe = "SHADOW.EXE", Path = Path.Combine(pfRoot, "Epic Games\\Shadow Game\\bin\\Shadow.exe"), Last = pfOld },
                                                         new Prefetch.Entry { Exe = "EASYANTICHEAT_EOS_SETUP.EXE", Path = Path.Combine(pfRoot, "Epic Games\\Shadow Game\\EasyAntiCheat\\EasyAntiCheat_EOS_Setup.exe"), Last = pfNew },
                                                         new Prefetch.Entry { Exe = "TOOL.EXE", Path = Path.Combine(pfRoot, "Plain Tool\\tool.exe"), Last = pfNew } });
                Check("prefetch: " + (pfFile == null ? "packing failed" : pfFile.Length + " bytes packed -> " + (pfBack == null ? "unpack failed" : pfBack.Length + " unpacked"))
                      + " -> " + (pfE == null ? "nothing" : pfE.Path + " " + pfE.Last.ToString("g")) + "; cut-off name -> " + (pfLong == null ? "nothing" : pfLong.Path)
                      + "; missing drive -> " + (pfGone == null ? "nothing" : pfGone.Path) + "; Epic game " + (pfEpic.LastOpened.HasValue ? pfEpic.LastOpened.Value.ToString("d") + " from " + pfEpic.PlayedIn : "no date")
                      + ", tool " + (pfTool.LastOpened.HasValue ? pfTool.LastOpened.Value.ToString("d") : "no date"),
                      pfFile != null && pfFile[0] == 'M' && pfBack != null && pfBack.SequenceEqual(pfRaw) && pfE != null && pfE.Path == "D:\\GAMES\\AC SHADOWS\\ACSHADOWS.EXE"
                      && Math.Abs((pfE.Last - pfNew).TotalSeconds) < 1 && pfLong != null && pfLong.Path == "D:\\TOOLS\\AVERYLONGPROGRAMNAMETHATISCUTOFF.EXE" && pfGone == null && pfJunk == null
                      && Prefetch.Parse(new byte[300], pfDrives) == null && Prefetch.Unpack(pfRaw) == pfRaw
                      && pfEpic.Launcher && pfEpic.PlayedIn == "Windows" && pfEpic.LastOpened.HasValue && Math.Abs((pfEpic.LastOpened.Value - pfOld).TotalSeconds) < 1 && LastUse.NotIn6Months(pfEpic)
                      && !pfTool.Launcher && pfTool.PlayedIn == null && pfTool.LastOpened.HasValue && Math.Abs((pfTool.LastOpened.Value - pfNew).TotalSeconds) < 1);

                // 53. Storage Sense: "on" means on with a schedule (every day, week or month), not only when the drive runs
                //     low; History's undo puts back each value exactly, including one that wasn't there (on the test key).
                var ssT = Tweaks.Get("storage-sense");
                string ssKey = Key + "\\StoragePolicy";
                using (var k = Registry.CurrentUser.CreateSubKey(ssKey)) { k.SetValue("01", 0, RegistryValueKind.DWord); k.SetValue("2048", 30, RegistryValueKind.DWord); k.SetValue("04", 1, RegistryValueKind.DWord); }
                string ssErr = Tweaks.Restore("id:storage-sense\nreg|" + (int)RegistryHive.CurrentUser + "|" + ssKey + "|01|dword|1\nreg|" + (int)RegistryHive.CurrentUser + "|" + ssKey + "|2048|dword|0\nreg|"
                                              + (int)RegistryHive.CurrentUser + "|" + ssKey + "|04|absent\n");
                object ss01, ss2048, ss04;
                using (var k = Registry.CurrentUser.OpenSubKey(ssKey)) { ss01 = k.GetValue("01"); ss2048 = k.GetValue("2048"); ss04 = k.GetValue("04"); }
                Check("storage sense: tweak " + (ssT == null ? "missing" : ssT.Group + (ssT.Admin ? ", administrator" : "")) + "; undo -> 01=" + ss01 + " 2048=" + ss2048 + " 04=" + (ss04 ?? "absent") + (ssErr != null ? " (" + ssErr + ")" : ""),
                      ssT != null && !ssT.Admin && !ssT.Recommended && ssErr == null && (int)ss01 == 1 && (int)ss2048 == 0 && ss04 == null
                      && Tweaks.StorageSenseScheduled(1, 30) && Tweaks.StorageSenseScheduled(1, 7) && Tweaks.StorageSenseScheduled(1, 1)
                      && !Tweaks.StorageSenseScheduled(1, 0) && !Tweaks.StorageSenseScheduled(0, 30) && !Tweaks.StorageSenseScheduled(null, null) && !Tweaks.StorageSenseScheduled("1", 30));

                // 54. This PC from a made-up PC: the rows and their wording; a self-built PC has no "Computer" row (its model is
                //     the motherboard's), a laptop has; the copied text has no network address and not the PC's name.
                var pcParts = ThisPc.Build(ThisPc.Sample());
                Func<string, PcPart> pcRow = name => pcParts.FirstOrDefault(p => p.Part == name);
                var pcMem = pcRow("Memory"); var pcCpu = pcRow("Processor"); var pcGpu = pcRow("Graphics"); var pcWin = pcRow("Windows");
                var pcDrives = pcParts.Where(p => p.Part == "Drive").ToList(); var pcScreens = pcParts.Where(p => p.Part == "Display").ToList();
                var pcLaptop = new PcFacts { Maker = "Dell Inc.", Model = "XPS 15 9520", BoardMaker = "Dell Inc.", Board = "0RH1JY", Bios = "1.21.0" };
                var pcLapRow = ThisPc.Build(pcLaptop).FirstOrDefault(p => p.Part == "Computer");
                string pcText = ThisPc.Text(pcParts);
                Check("this pc: " + pcParts.Count + " rows; memory " + (pcMem == null ? "-" : pcMem.Name + " / " + pcMem.Detail) + "; processor " + (pcCpu == null ? "-" : pcCpu.Detail)
                      + "; graphics " + (pcGpu == null ? "-" : pcGpu.Detail) + "; laptop " + (pcLapRow == null ? "-" : pcLapRow.Name),
                      L.Es ? pcParts.Count == 10 && pcMem != null && pcMem.Detail.Contains("2 × 16 GB DDR4") && pcLapRow != null && pcLapRow.Name == "Dell Inc. XPS 15 9520" :
                      pcParts.Count == 10 && pcRow("Computer") == null
                      && pcMem != null && pcMem.Name == "32 GB" && pcMem.Detail.StartsWith("2 of 4 slots used: 2 × 16 GB DDR4, 3200 MT/s") && pcMem.Detail.Contains("Corsair")
                      && pcCpu != null && pcCpu.Name == "AMD Ryzen 7 5800X 8-Core Processor" && Dot(pcCpu.Detail) == "8 cores, 16 threads; base speed 3.8 GHz"
                      && pcGpu != null && pcGpu.Detail.StartsWith("12 GB of video memory; driver 32.0.15.7680")
                      && pcWin != null && pcWin.Name == "Windows 11 Pro 24H2" && pcWin.Detail.StartsWith("build 26100.4061, 64-bit")
                      && pcDrives.Count == 2 && pcDrives[0].Detail == "932 GB, SSD, NVMe" && Dot(pcDrives[1].Detail) == "1.82 TB, hard disk, SATA"
                      && pcScreens.Count == 2 && pcScreens[0].Detail == "2560 × 1440, 165 Hz, scale 100%, main display" && pcScreens[1].Name == "Display 2"
                      && pcLapRow != null && pcLapRow.Name == "Dell Inc. XPS 15 9520"
                      && ThisPc.Gb(17179869184L) == "16 GB" && Dot(ThisPc.Gb(34282979328L)) == "31.9 GB" && ThisPc.Ddr(34) == "DDR5" && ThisPc.Ddr(2) == null
                      && ThisPc.Clean(" Intel(R) Core(TM)  i7-10700K ") == "Intel Core i7-10700K"
                      && pcText.Contains("Memory: 32 GB (2 of 4 slots") && !pcText.Contains(Environment.MachineName)
                      && !System.Text.RegularExpressions.Regex.IsMatch(pcText, "([0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}"));
                // ...and the real read (read-only) finds this PC's processor, memory and Windows.
                var pcReal = ThisPc.Read();
                Check("this pc, real: " + ThisPc.Clean(pcReal.Cpu) + ", " + ThisPc.Gb(pcReal.RamVisible) + ", " + pcReal.Drives.Count + " drive(s), " + pcReal.Screens.Count + " screen(s)",
                      !string.IsNullOrEmpty(pcReal.Cpu) && pcReal.RamVisible > 0 && pcReal.Windows != null && pcReal.Screens.Count > 0);

                // 55. Status icons: each colour has its own shape (tick, warning, error, info), so it doesn't rest on colour alone.
                Check("status icons: " + string.Join(" ", new[] { Theme.Good, Theme.Warn, Theme.Bad, Theme.Info, Theme.Text }.Select(c => Theme.Glyph(c) == null ? "none" : ((int)Theme.Glyph(c)[0]).ToString("X"))),
                      Theme.Glyph(Theme.Good) == "\uEC61" && Theme.Glyph(Theme.Warn) == "\uE7BA" && Theme.Glyph(Theme.Bad) == "\uEB90" && Theme.Glyph(Theme.Info) != null && Theme.Glyph(Theme.Text) == null);

                // 56. Empty lists say why they're empty; the words go when a row comes, and can be taken away.
                using (var eg = Ui.Grid())
                {
                    Ui.Col(eg, "Name", 1);
                    Ui.Empty(eg, "No leftover folders found.");
                    string emp1 = Ui.EmptyText(eg);
                    eg.Rows.Add("x");
                    string emp2 = Ui.EmptyText(eg);
                    eg.Rows.Clear(); Ui.Empty(eg, null);
                    string emp3 = Ui.EmptyText(eg);
                    Check("empty list: \"" + emp1 + "\", with a row: " + (emp2 ?? "nothing") + ", cleared: " + (emp3 ?? "nothing"), emp1 == L.T("No leftover folders found.") && emp2 == null && emp3 == null);
                }

                // 57. Buttons that need a word of explanation have a tooltip; plain ones don't.
                using (var tb1 = Ui.Btn("Tune up", null)) using (var tb2 = Ui.Btn("End task", null)) using (var tb3 = Ui.Btn("Close", null))
                    Check("button tips: " + Ui.BtnTips.Count + "; Tune up \"" + Ui.TipOf(tb1) + "\"; Close \"" + Ui.TipOf(tb3) + "\"",
                          Ui.TipOf(tb1) == L.T(Ui.BtnTips["Tune up"]) && Ui.TipOf(tb2).Contains(L.Es ? "guard" : "unsaved") && Ui.TipOf(tb3) == "");

                // 58. Leftover folders never offers a folder something still points into. Stand-ins in the test's own data
                //     folder, all unchanged for 200 days: a shortcut in a (stand-in) Startup folder to a .pyw script in one,
                //     a shortcut whose only link is its working folder, a .cmd in the Startup folder naming a script. A
                //     scheduled task's arguments count too (with / and %APPDATA%). A folder of scripts only, or with a vague
                //     name, is listed but can't be ticked. Store apps (Claude) own their AppData folders.
                string lfBase = Path.Combine(Util.AppDir, "leftover-test");
                string lfRoot = Path.Combine(lfBase, "Roaming"), lfStart = Path.Combine(lfBase, "Startup");
                Directory.CreateDirectory(lfRoot); Directory.CreateDirectory(lfStart);
                Func<string, string, string> lfMake = (name, file) => { string d = Path.Combine(lfRoot, name); Directory.CreateDirectory(d); File.WriteAllText(Path.Combine(d, file), "x"); return d; };
                string lfSleep = lfMake("ZqxwSleepListener", "sleep_listener.pyw"), lfWork = lfMake("ZqxwWorkFolder", "settings.dat"),
                       lfCmd = lfMake("ZqxwCmdRunner", "run.py"), lfOld = lfMake("ZqxwOldTool", "tool.dll"), lfScripts = lfMake("ZqxwScriptsOnly", "job.ps1");
                var lfAgo = DateTime.UtcNow.AddDays(-200);
                foreach (var d in Directory.GetDirectories(lfRoot)) { foreach (var f in Directory.GetFiles(d)) File.SetLastWriteTimeUtc(f, lfAgo); Directory.SetLastWriteTimeUtc(d, lfAgo); }
                Action<string, string, string> lfLink = (lnk, target, work) => Lnk.Make(lnk, target, work, null);
                lfLink(Path.Combine(lfStart, "sleep_listener.pyw - Shortcut.lnk"), Path.Combine(lfSleep, "sleep_listener.pyw"), lfBase);
                lfLink(Path.Combine(lfStart, "Notes.lnk"), Util.Sys("notepad.exe"), lfWork);
                File.WriteAllText(Path.Combine(lfStart, "runner.cmd"), "@echo off\r\nstart \"\" pythonw.exe \"" + lfCmd + "\\run.py\"\r\n");
                var lfScan = new OrphanScan { OnlyExtra = true, Kept = new List<string>() };
                lfScan.ExtraRoots.Add(new[] { lfRoot, "Test" });
                lfScan.ExtraStartup.Add(lfStart);
                var lfFound = Orphans.Find(new List<InstalledProgram>(), System.Threading.CancellationToken.None, lfScan);
                Func<string, string> lfKeptBy = d => { var k = lfScan.Kept.FirstOrDefault(x => x.StartsWith(d + "  <=  ")); return k == null ? null : k.Substring(d.Length + 6).Split(':')[0]; };
                var lfTask = new List<OrphanRef> { new OrphanRef { Kind = "scheduled task", Text = Orphans.Norm(@"C:\Python\pythonw.exe C:/Tools/Zqxw Listener/listen.pyw C:\Tools\Zqxw Listener") },
                                                   new OrphanRef { Kind = "start-up entry", Text = Orphans.Norm(@"powershell.exe -File %APPDATA%\ZqxwEnv\job.ps1") } };
                string lfK1, lfK2, lfK3;
                string lfP1 = Orphans.PointsInto(@"C:\Tools\Zqxw Listener", lfTask, out lfK1);
                string lfP2 = Orphans.PointsInto(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZqxwEnv"), lfTask, out lfK2);
                // Inside a longer name it doesn't count; before a space it does (unquoted, Windows reads the path as ending there).
                string lfP3 = Orphans.PointsInto(@"C:\Tools\Zqx", lfTask, out lfK3);
                string lfK4, lfP4 = Orphans.PointsInto(@"C:\Tools\Zqxw", lfTask, out lfK4);
                var lfClaude = new List<InstalledProgram> { new InstalledProgram { Name = StoreApps.Friendly("Claude"), Publisher = "Anthropic" } };
                Check("leftover folders: offered " + string.Join(", ", lfFound.Select(f => Path.GetFileName(f.Path) + (f.Caution != null ? " (" + f.Caution + ")" : "")))
                      + "; left out " + string.Join(", ", lfScan.Kept.Select(k => Path.GetFileName(k.Substring(0, k.IndexOf("  <=  "))) + " by " + k.Substring(k.IndexOf("  <=  ") + 6).Split(':')[0]))
                      + "; task " + lfK1 + ", %APPDATA% " + lfK2 + ", inside a name " + (lfP3 ?? "no") + ", before a space " + (lfP4 == null ? "no" : "kept"),
                      lfFound.Count == 2 && lfFound[0].Path == lfOld && lfFound[0].Caution == null && lfFound[1].Path == lfScripts && lfFound[1].Caution == "Holds scripts"
                      && lfKeptBy(lfSleep) == "Startup folder shortcut" && lfKeptBy(lfWork) == "Startup folder shortcut" && lfKeptBy(lfCmd) == "Startup folder script"
                      && lfK1 == "scheduled task" && lfP1 != null && lfK2 == "start-up entry" && lfP2 != null && lfP3 == null && lfP4 != null
                      && Orphans.Hit(@"c:\x\sleeplistener\a.pyw", @"c:\x\sleep") < 0 && Orphans.Hit(@"c:\x\sleeplistener\a.pyw", @"c:\x\sleeplistener") == 0
                      && Orphans.Caution("SleepListener", 1, 0) == "Holds scripts" && Orphans.Caution("Foo", 3, 1) == null && Orphans.Caution("Backup", 0, 0) == "Name says nothing"
                      && Orphans.Owner(@"C:\x\Claude-Data", new List<string>(), lfClaude) == "Claude" && Orphans.Owner(@"C:\x\Claude Nest-3p", new List<string>(), lfClaude) == "Claude"
                      && Orphans.Owner(@"C:\Users\x\AppData\Local\Programs\Common", new List<string>(), new List<InstalledProgram>()) == "Windows or shared");
                // ...and on this PC (read-only) the scheduled tasks, services and running programs are all read.
                var lfReal = Orphans.References();
                Func<string, int> lfCount = kind => lfReal.Count(r => r.Kind == kind);
                Check("leftover folders, real: " + lfCount("scheduled task") + " task actions, " + lfCount("service") + " services, " + lfCount("running program") + " running, "
                      + (lfCount("shortcut") + lfCount("Startup folder shortcut")) + " shortcuts, " + lfCount("start-up entry") + " start-up entries",
                      lfCount("scheduled task") > 0 && lfCount("service") > 0 && lfCount("running program") > 0);
                try { Directory.Delete(lfBase, true); } catch { }

                // 59. The Recycle Bin is never ticked for you, and a tick saved before 1.9.1 is dropped once (one made later is
                //     kept). Program folders still waiting in it are found from Windows' own notes: a made-up bin with one
                //     from AppData (Windows 10/11 note), one from ProgramData (Windows 7/8 note), and others that don't count:
                //     60 days old, a temporary folder, a folder of the person's, a file, one already restored, a broken note.
                string rbDir = Path.Combine(Util.AppDir, "bin-test");
                Directory.CreateDirectory(rbDir);
                var rbNow = DateTime.Now;
                string rbApp = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), rbLocal = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                       rbData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), rbDocs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                Action<string, int, string, long, int, string> rbAdd = (id, version, from, size, days, kind) =>
                {
                    var note = new List<byte>();
                    note.AddRange(BitConverter.GetBytes((long)version)); note.AddRange(BitConverter.GetBytes(size)); note.AddRange(BitConverter.GetBytes(rbNow.AddDays(-days).ToFileTimeUtc()));
                    var chars = Encoding.Unicode.GetBytes(from + "\0");
                    if (version == 2) note.AddRange(BitConverter.GetBytes(from.Length + 1));
                    note.AddRange(chars);
                    if (version == 1) note.AddRange(new byte[520 - chars.Length]);
                    File.WriteAllBytes(Path.Combine(rbDir, "$I" + id), note.ToArray());
                    if (kind == "folder") Directory.CreateDirectory(Path.Combine(rbDir, "$R" + id)); else if (kind == "file") File.WriteAllText(Path.Combine(rbDir, "$R" + id), "x");
                };
                rbAdd("AAAAAA", 2, Path.Combine(rbApp, "ZqxwListener"), 1000, 1, "folder");
                rbAdd("BBBBBB", 1, Path.Combine(rbData, "Zqxw Maker"), 5000, 29, "folder");
                rbAdd("CCCCCC", 2, Path.Combine(rbApp, "ZqxwOld"), 1, 60, "folder");
                rbAdd("DDDDDD", 2, Path.Combine(rbLocal, "Temp", "ZqxwTemp"), 1, 1, "folder");
                rbAdd("EEEEEE", 2, Path.Combine(rbDocs, "ZqxwPhotos"), 1, 1, "folder");
                rbAdd("FFFFFF.txt", 2, Path.Combine(rbApp, "zqxw.txt"), 1, 1, "file");
                rbAdd("GGGGGG", 2, Path.Combine(rbApp, "ZqxwRestored"), 1, 1, "");
                File.WriteAllBytes(Path.Combine(rbDir, "$IHHHHHH"), new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 9, 9 });
                Directory.CreateDirectory(Path.Combine(rbDir, "$RHHHHHH"));
                var rbAll = RecycleBin.Read(new[] { rbDir });
                var rbKept = RecycleBin.ProgramFolders(rbAll, rbNow);
                string rbAsk = RecycleBin.Question(rbKept);
                var rbTarget = Cleaner.Build().First(ct1 => ct1.Special == "recycle");
                Settings.Set("binTickForgotten", null);
                Settings.SetTable("cleanerChoices", new Dictionary<string, bool> { { Settings.CleanKey(rbTarget), true }, { "Windows|Temp", true } });
                Settings.ForgetBinTickOnce();
                bool rbDropped = !Settings.CleanerChoices.ContainsKey(Settings.CleanKey(rbTarget)) && Settings.CleanerChoices["Windows|Temp"];
                rbTarget.Checked = true; Settings.SaveCleanerChoices(new[] { rbTarget });
                Settings.ForgetBinTickOnce();
                bool rbLater = Settings.CleanerChoices[Settings.CleanKey(rbTarget)];
                Settings.ForgetChoices();
                Check("recycle bin: ticked for you " + (rbTarget.DefaultOn ? "yes" : "no") + "; old tick dropped " + rbDropped + ", a new one kept " + rbLater + "; " + rbAll.Count + " items read, waiting: " + string.Join(", ", rbKept.Select(i => Path.GetFileName(i.From))),
                      !rbTarget.DefaultOn && rbDropped && rbLater && rbAll.Count == 6 && rbKept.Count == 2 && rbKept[0].From == Path.Combine(rbData, "Zqxw Maker") && rbKept[0].Bytes == 5000
                      && rbKept[1].From == Path.Combine(rbApp, "ZqxwListener") && Math.Abs((rbKept[1].Deleted - rbNow.AddDays(-1)).TotalSeconds) < 2
                      && rbAsk.Contains(rbKept[1].From) && RecycleBin.Parse(new byte[0]) == null && RecycleBin.Parse(new byte[40]) == null);
                try { Directory.Delete(rbDir, true); } catch { }
                int rbReal = RecycleBin.Read().Count;   // this PC's bin, read-only: it only has to be readable
                Check("recycle bin, real: read without an error", rbReal >= 0);

                // 60. Clicking ✓ ticks every row that may be ticked, except in Leftover folders, where it ticks none.
                Func<bool, string> headClick = all =>
                {
                    using (var tg = Ui.Grid())
                    {
                        Ui.CheckCol(tg, all); Ui.Col(tg, "Name", 1);
                        tg.Rows.Add(false, "a"); tg.Rows.Add(false, "b"); tg.Rows.Add(false, "locked");
                        tg.Rows[2].Cells[0].ReadOnly = true;
                        typeof(System.Windows.Forms.DataGridView).GetMethod("OnColumnHeaderMouseClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                            .Invoke(tg, new object[] { new System.Windows.Forms.DataGridViewCellMouseEventArgs(0, -1, 1, 1, new System.Windows.Forms.MouseEventArgs(System.Windows.Forms.MouseButtons.Left, 1, 1, 1, 0)) });
                        return string.Join("", tg.Rows.Cast<System.Windows.Forms.DataGridViewRow>().Select(r => (bool)r.Cells[0].Value ? "1" : "0"));
                    }
                };
                string hcAll = headClick(true), hcNone = headClick(false);
                Check("tick-all header: other lists " + hcAll + ", Leftover folders " + hcNone, hcAll == "110" && hcNone == "000");

                V20();   // checks 61 and up: SelfTest2.cs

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
            done = true; log.AppendLine(fails == 0 ? "ALL PASSED" : fails + " FAILED");
            File.WriteAllText(outFile, log.ToString(), new UTF8Encoding(false));
            return fails == 0 ? 0 : 1;
        }
    }
}
