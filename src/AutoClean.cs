using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace PCTuner
{
    // Optional weekly clean: a Windows scheduled task that runs a copy of this program with --auto-clean.
    // The copy lives in %LOCALAPPDATA% so the task keeps working when the original is on a flash drive.
    static class AutoClean
    {
        public const string TaskName = "Cantos PC Tuner weekly clean";
        public static string CopyPath { get { return Path.Combine(Util.AppDir, "app", "CantosPCTuner.exe"); } }

        public static bool IsOn()
        {
            return Util.Run(Util.Sys("schtasks.exe"), "/Query /TN \"" + TaskName + "\"", 15000).Code == 0;
        }

        // Returns null or an error.
        public static string Enable()
        {
            string err = CopySelf();
            if (err != null) return err;
            string user = Environment.UserDomainName + "\\" + Environment.UserName;
            string ps =
                "$ErrorActionPreference='Stop';" +
                "$a = New-ScheduledTaskAction -Execute '" + CopyPath.Replace("'", "''") + "' -Argument '--auto-clean';" +
                "$t = New-ScheduledTaskTrigger -Weekly -DaysOfWeek Sunday -At 12pm;" +
                "$s = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Hours 2);" +
                "$p = New-ScheduledTaskPrincipal -UserId '" + user.Replace("'", "''") + "' -LogonType Interactive -RunLevel " + (Util.IsAdmin ? "Highest" : "Limited") + ";" +
                "Register-ScheduledTask -TaskName '" + TaskName + "' -Description 'Removes temporary files and caches once a week (the Cleaner''s recommended items). Turn it off in Cantos PC Tuner > Cleaner.' -Action $a -Trigger $t -Settings $s -Principal $p -Force | Out-Null";
            var r = Util.PS(ps, 60000);
            if (r.Code != 0 || !IsOn()) return (r.Err + r.Out).Trim();
            History.Add("Cleaner", "Turned on the weekly automatic clean", "Sundays at noon, or at the next start if the PC was off" + (Util.IsAdmin ? "" : " (your own files only: turned on without administrator)"), "", "", "Turn it off with the tick box on the Cleaner page.");
            return null;
        }

        public static string Disable()
        {
            var r = Util.Run(Util.Sys("schtasks.exe"), "/Delete /TN \"" + TaskName + "\" /F", 30000);
            if (r.Code != 0 && IsOn()) return (r.Err + r.Out).Trim();
            try { if (File.Exists(CopyPath)) File.Delete(CopyPath); } catch { }
            History.Add("Cleaner", "Turned off the weekly automatic clean", "", "", "", "");
            return null;
        }

        static string CopySelf()
        {
            string me = Application.ExecutablePath;
            if (string.Equals(Path.GetFullPath(me), Path.GetFullPath(CopyPath), StringComparison.OrdinalIgnoreCase)) return null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(CopyPath));
                File.Copy(me, CopyPath, true);
                return null;
            }
            catch (Exception ex) { return "Couldn't copy the program to " + CopyPath + ": " + ex.Message; }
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

        // Runs from the scheduled task: no window, recommended items only, never the Recycle Bin
        // or the previous Windows installation (those stay a choice you make yourself).
        public static int Run()
        {
            try
            {
                var targets = Cleaner.Build().Where(t => t.DefaultOn && !t.Blocked && t.Special != "recycle" && t.Special != "windowsold").ToList();
                long freed = 0; int deleted = 0, skipped = 0;
                foreach (var t in targets)
                {
                    try
                    {
                        var r = Cleaner.Clean(t, CancellationToken.None);
                        freed += r.Freed; deleted += r.Deleted; skipped += r.Skipped;
                    }
                    catch (Exception ex) { Util.Log("Weekly clean: " + t.Name + " failed: " + ex.Message); }
                }
                History.Add("Weekly clean", "Automatic clean freed " + Util.Size(freed), deleted.ToString("N0") + " files from " + Util.Plural(targets.Count, "place", "places") + (skipped > 0 ? "; " + skipped.ToString("N0") + " in use were skipped" : ""), "", "", "Junk files aren't needed, so there's nothing to put back.");
                return 0;
            }
            catch (Exception ex) { Util.Log("Weekly clean failed: " + ex); return 1; }
        }
    }
}
