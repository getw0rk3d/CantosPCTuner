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
