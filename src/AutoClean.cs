using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PCTuner
{
    // Weekly maintenance: a Windows scheduled task that runs a copy of this program with --auto-clean.
    // The copy lives in %LOCALAPPDATA% so the task keeps working when the original is on a flash drive.
    // What it does comes from Settings at run time (clean junk, back up, update apps, check the PC's health), and it
    // shows a Windows notification only when something needs the user.
    static class AutoClean
    {
        public const string TaskName = "Cantos PC Tuner weekly maintenance";
        const string OldTaskName = "Cantos PC Tuner weekly clean";   // the name 1.1.0 used
        public static string CopyPath { get { return Path.Combine(Util.AppDir, "app", "CantosPCTuner.exe"); } }

        static bool Exists(string name) { return Util.Run(Util.Sys("schtasks.exe"), "/Query /TN \"" + name + "\"", 15000).Code == 0; }

        public static bool IsOn() { return Exists(TaskName) || Exists(OldTaskName); }

        // "Sundays at 12:00 PM" ("cada domingo a las 12:00 p. m.")
        public static string When()
        {
            string day = L.Es ? L.Culture.DateTimeFormat.GetDayName(Settings.WeeklyDay) : Settings.WeeklyDay.ToString();
            return L.F("{0}s at {1}", day, DateTime.Today.AddHours(Settings.WeeklyHour).ToString("t", L.Culture));
        }

        // "It cleans junk and checks the PC's health."
        public static string Doing()
        {
            var l = new List<string>();
            if (Settings.WeeklyClean) l.Add(L.T("cleans junk"));
            if (Settings.WeeklyBackup) l.Add(L.T("backs up your files"));
            if (Settings.WeeklyApps) l.Add(L.T("updates apps"));
            if (Settings.WeeklyCheck) l.Add(L.T("checks the PC's health"));
            if (l.Count == 0) return L.T("Nothing is ticked, so it does nothing.");
            return Cap(L.F("It {0}.", l.Count == 1 ? l[0] : L.F("{0} and {1}", string.Join(", ", l.Take(l.Count - 1)), l.Last())));   // Spanish starts with the verb
        }

        // Turns weekly maintenance on, or moves it to the day and hour in Settings. Returns null or an error.
        public static string Enable()
        {
            bool wasOn = IsOn();
            string err = CopySelf();
            if (err != null) return err;
            string user = Environment.UserDomainName + "\\" + Environment.UserName;
            string ps =
                "$ErrorActionPreference='Stop';" +
                "$a = New-ScheduledTaskAction -Execute '" + CopyPath.Replace("'", "''") + "' -Argument '--auto-clean';" +
                "$t = New-ScheduledTaskTrigger -Weekly -DaysOfWeek " + Settings.WeeklyDay + " -At ([datetime]::Today.AddHours(" + Settings.WeeklyHour + "));" +
                "$s = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Hours 2);" +
                "$p = New-ScheduledTaskPrincipal -UserId '" + user.Replace("'", "''") + "' -LogonType Interactive -RunLevel " + (Util.IsAdmin ? "Highest" : "Limited") + ";" +
                "Register-ScheduledTask -TaskName '" + TaskName + "' -Description 'Cantos PC Tuner weekly maintenance: cleans junk and, if you chose, updates apps and checks the PC''s health. Change it or turn it off in Cantos PC Tuner > Settings.' -Action $a -Trigger $t -Settings $s -Principal $p -Force | Out-Null";
            var r = Util.PS(ps, 60000);
            if (r.Code != 0 || !Exists(TaskName)) return (r.Err + r.Out).Trim();
            if (Exists(OldTaskName)) Util.Run(Util.Sys("schtasks.exe"), "/Delete /TN \"" + OldTaskName + "\" /F", 30000);
            History.Add("Settings", wasOn ? "Changed weekly maintenance" : "Turned on weekly maintenance",
                Cap(L.F("{0}, or at the next start if the PC was off.", When())) + " " + Doing() + (Util.IsAdmin ? "" : " " + L.T("Turned on without administrator, so it only cleans your own files.")),
                "", "", "Change it or turn it off in Settings.");
            return null;
        }

        public static string Disable()
        {
            foreach (var name in new[] { TaskName, OldTaskName })
            {
                var r = Util.Run(Util.Sys("schtasks.exe"), "/Delete /TN \"" + name + "\" /F", 30000);
                if (r.Code != 0 && Exists(name)) return (r.Err + r.Out).Trim();
            }
            DropCopy();
            History.Add("Settings", "Turned off weekly maintenance", "", "", "", "");
            return null;
        }

        // The copy goes when nothing runs it any more: weekly maintenance, the start-up watch and the hourly look share it.
        internal static void DropCopy()
        {
            try { if (File.Exists(CopyPath) && !IsOn() && !StartWatch.IsOn() && !Watch.IsOn()) File.Delete(CopyPath); } catch { }
        }

        internal static string CopySelf()
        {
            string me = Application.ExecutablePath;
            if (string.Equals(Path.GetFullPath(me), Path.GetFullPath(CopyPath), StringComparison.OrdinalIgnoreCase)) return null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(CopyPath));
                File.Copy(me, CopyPath, true);
                return null;
            }
            catch (Exception ex) { return L.F("Couldn't copy the program to {0}: {1}", CopyPath, ex.Message); }
        }

        // Keeps the task's copy as new as the program the user runs.
        public static void RefreshCopy()
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    if (!File.Exists(CopyPath)) return;
                    var theirs = AssemblyName.GetAssemblyName(CopyPath).Version;
                    if (theirs < Updater.Current) CopySelf();
                }
                catch { }
            });
        }

        // Runs from the scheduled task, without a window. Never empties the Recycle Bin or removes the previous
        // Windows installation (those stay a choice made on the Cleaner page).
        public static int Run()
        {
            var done = new List<string>();    // what it did: History and the Settings page
            var needs = new List<string>();   // what needs the user: the notification
            try
            {
                try { Held.Purge(DateTime.Now); } catch (Exception ex) { Util.Log("Removed folders: " + ex.Message); }   // what has waited its 30 days
                Changes.Remember();   // today's list for "What changed?"
                if (Settings.WeeklyClean)
                {
                    try
                    {
                        long freed = Fixes.Clean(Fixes.AutoTargets(Cleaner.Build()), s => { }, "Weekly maintenance");
                        done.Add(L.F("freed {0}", Util.Size(freed)));
                    }
                    catch (Exception ex) { Util.Log("Weekly clean failed: " + ex); done.Add("the clean failed"); }
                }

                if (Settings.WeeklyBackup)
                {
                    try { string need; done.Add(MyBackup.Weekly(DateTime.Now, out need)); if (need != null) needs.Add(need); }
                    catch (Exception ex) { Util.Log("Weekly backup failed: " + ex); done.Add(L.T("the backup didn't finish")); }
                }

                if (Settings.WeeklyApps)
                {
                    try
                    {
                        if (!Net.Online()) done.Add("app updates skipped (no internet)");
                        else if (!OfflineKit.HasWinget) done.Add("app updates skipped (winget isn't on this PC)");
                        else
                        {
                            var ups = Winget.ListUpdates().Where(u => Winget.ValidId(u.Id)).ToList();
                            if (ups.Count == 0) done.Add("apps were up to date");
                            else
                            {
                                if (Settings.RestorePointFirst && Util.IsAdmin)
                                {
                                    var rp = Fixes.EnsureRestorePoint("Weekly maintenance");
                                    if (!rp.Ok) Util.Log("Weekly maintenance: no restore point before app updates: " + rp.Message);
                                }
                                int ok = Fixes.UpdateApps(ups, s => { }, new StringBuilder(), "Weekly maintenance");
                                done.Add(L.F("updated {0} of {1}", ok, Util.Plural(ups.Count, "app", "apps")));
                                if (ok < ups.Count) needs.Add(L.F("{0} didn't finish (Programs → App updates)", Util.Plural(ups.Count - ok, "app update", "app updates")));
                            }
                        }
                    }
                    catch (Exception ex) { Util.Log("Weekly app updates failed: " + ex); done.Add("app updates failed"); }
                }

                if (Settings.WeeklyCheck)
                {
                    try
                    {
                        var before = DiskHealth.Load();   // before the scan adds today's reading
                        var findings = Report.ScanAll(new ScanState());
                        int score = Fixes.Score(findings), last = Settings.Int("weeklyScore", -1);
                        Settings.SetInt("weeklyScore", score);
                        Scores.Add(score, "weekly"); Warmth.Look(); HomePcs.Keep(findings);
                        done.Add(L.F("health score {0} ({1})", score, L.T(Fixes.ScoreWord(score))));
                        var disks = DiskHealth.LastRead ?? new List<DiskInfo>();
                        var diskChanges = DiskHealth.Changes(disks, before, Pairs(Settings.Get("weeklyDiskHealth")), DateTime.Today);
                        if (disks.Count > 0) Settings.Set("weeklyDiskHealth", string.Join("\n", disks.Select(d => d.Key + "\t" + d.Health)));
                        var alerted = Pairs(Settings.Get("weeklyAlerted"));
                        needs.AddRange(Needs(findings, score, last, alerted, diskChanges, DateTime.Today));
                        Settings.Set("weeklyAlerted", string.Join("\n", alerted.Select(kv => kv.Key + "\t" + kv.Value)));
                        History.Add("Weekly maintenance", L.F("Health check: score {0} ({1})", score, L.T(Fixes.ScoreWord(score))),
                            string.Join("; ", Ignored.Left(findings).Where(f => f.Sev >= Sev.Warn).OrderByDescending(f => (int)f.Sev).Take(4).Select(f => f.Title)),
                            "", "", "Open Cantos PC Tuner to see the full list.");
                    }
                    catch (Exception ex) { Util.Log("Weekly health check failed: " + ex); done.Add("the health check failed"); }
                }

                Settings.SetTime("weeklyLastRun", DateTime.Now); bool month = Monthly.Due(DateTime.Now);
                Settings.Set("weeklyLastSummary", done.Count == 0 ? "Nothing was ticked." : Cap(string.Join(", ", done)) + ".");
                // The app also says it the next time it opens, in case the notification was missed.
                Settings.Set("weeklyNeeds", needs.Count > 0 ? string.Join("\n", needs.Select(Cap)) : null);
                if (needs.Count > 0)
                    Notify(L.T("Your PC needs a look"), Cap(needs[0]) + (needs.Count > 1 ? " " + L.F("(and {0} more)", needs.Count - 1) : "") + ". " + L.T("Click to open Cantos PC Tuner."), 90);
                else if (month) Monthly.Tell(90);
                return 0;
            }
            catch (Exception ex) { Util.Log("Weekly maintenance failed: " + ex); return 1; }
        }

        // Worth a notification:
        //  - protection turned off (antivirus, firewall): every week until it's back on;
        //  - another serious problem, or Windows' security updates ending soon: when it's new, then every 4 weeks while it lasts;
        //  - the score dropping 10 points or more, and drive changes (health, wear, new errors).
        // `alerted` (title → day last said) is updated in place, and problems that went away are dropped from it.
        public static List<string> Needs(List<Finding> findings, int score, int lastScore, Dictionary<string, string> alerted, List<string> diskChanges, DateTime today)
        {
            var l = new List<string>();
            var now = new HashSet<string>();
            foreach (var f in Ignored.Left(findings))
            {
                bool supportEnd = f.Area == "Windows version" && f.Sev == Sev.Warn;
                if (f.Sev != Sev.Bad && !supportEnd && !f.AlwaysAlert) continue;
                if (!now.Add(f.Title)) continue;
                string last; DateTime d;
                bool due = f.AlwaysAlert || !alerted.TryGetValue(f.Title, out last) ||
                           !DateTime.TryParseExact(last, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) || (today - d).TotalDays >= 27;
                if (!due) continue;
                l.Add(f.Title);
                alerted[f.Title] = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
            foreach (var k in alerted.Keys.Where(k => !now.Contains(k)).ToList()) alerted.Remove(k);
            if (lastScore >= 0 && lastScore - score >= 10) l.Add(L.F("Health score dropped from {0} to {1}", lastScore, score));
            if (diskChanges != null) l.AddRange(diskChanges);
            return l;
        }

        public static Dictionary<string, string> Pairs(string saved)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var line in (saved ?? "").Split('\n'))
            {
                int t = line.IndexOf('\t');
                if (t > 0) d[line.Substring(0, t)] = line.Substring(t + 1).Trim();
            }
            return d;
        }

        static string Cap(string s) { return s.Length == 0 ? s : char.ToUpper(s[0]) + s.Substring(1); }

        // A Windows notification (a toast on Windows 10/11). Windows hides it after a few seconds, so the
        // tray icon stays for `minutes` (or until clicked or dismissed): clicking either opens Cantos PC Tuner, with `args`
        // on a certain page. Those are news rather than a warning.
        public static void Notify(string title, string text, int minutes, string args = "")
        {
            try
            {
                using (var ni = new NotifyIcon())
                using (var menu = new ContextMenuStrip())
                using (var timer = new System.Windows.Forms.Timer { Interval = Math.Max(1, minutes) * 60000 })
                {
                    try { ni.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { ni.Icon = SystemIcons.Warning; }
                    string tip = L.F("Cantos PC Tuner: {0}", title);
                    ni.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;   // Windows' limit for tray tooltips
                    EventHandler open = (s, e) =>
                    {
                        try { Process.Start(new ProcessStartInfo(Application.ExecutablePath, args) { UseShellExecute = true }); } catch (Exception ex) { Util.Log("Couldn't open the app: " + ex.Message); }
                        Application.ExitThread();
                    };
                    menu.Items.Add(L.T("Open Cantos PC Tuner"), null, open);
                    menu.Items.Add(L.T("Dismiss"), null, (s, e) => Application.ExitThread());
                    ni.ContextMenuStrip = menu;
                    ni.BalloonTipClicked += open;
                    ni.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) open(s, e); };
                    timer.Tick += (s, e) => Application.ExitThread();
                    ni.Visible = true;
                    timer.Start();
                    ni.ShowBalloonTip(20000, title, text.Length > 250 ? text.Substring(0, 247) + "…" : text, args.Length > 0 ? ToolTipIcon.Info : ToolTipIcon.Warning);
                    Application.Run();
                    ni.Visible = false;
                }
            }
            catch (Exception ex) { Util.Log("Notification failed: " + ex.Message); }
        }
    }
}
