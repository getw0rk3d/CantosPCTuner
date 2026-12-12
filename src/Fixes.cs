using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;

namespace PCTuner
{
    // Fixes shared by the Overview's Fix buttons and Tune up. Each one records itself in History.
    static class Fixes
    {
        // The Cleaner's recommended items, except the Recycle Bin and the previous Windows installation:
        // those stay a choice made on the Cleaner page.
        public static List<CleanTarget> AutoTargets(List<CleanTarget> all)
        {
            return all.Where(t => t.DefaultOn && !t.Blocked && t.Special != "recycle" && t.Special != "windowsold").ToList();
        }

        public static long Clean(List<CleanTarget> targets, Action<string> status, string area = "Cleaner")
        {
            long freed = 0; int deleted = 0, skipped = 0;
            foreach (var t in targets)
            {
                status("Cleaning " + t.Name + "…");
                try
                {
                    var r = Cleaner.Clean(t, CancellationToken.None);
                    freed += r.Freed; deleted += r.Deleted; skipped += r.Skipped;
                    Cleaner.Analyze(t, CancellationToken.None);
                }
                catch (Exception ex) { Util.Log("Clean " + t.Name + " failed: " + ex.Message); }
            }
            History.Add(area, "Cleaned junk, freed " + Util.Size(freed), deleted.ToString("N0") + " files from " + Util.Plural(targets.Count, "place", "places") + (skipped > 0 ? "; " + skipped.ToString("N0") + " in use were skipped" : ""), "", "", "Junk files aren't needed, so there's nothing to put back.");
            return freed;
        }

        public static int UpdateApps(List<AppUpdate> list, Action<string> status, StringBuilder log, string area = "Programs")
        {
            int ok = 0, n = 0;
            foreach (var u in list.Where(u => Winget.ValidId(u.Id)))
            {
                n++;
                status("Updating " + u.Name + " (" + n + " of " + list.Count + ")…");
                var uu = u;
                int code = Util.RunStream("winget.exe", Winget.UpgradeArgs(uu), new UTF8Encoding(false), (l, p) => { if (!p) lock (log) log.AppendLine(l); }, CancellationToken.None);
                lock (log) log.AppendLine((code == 0 ? "✓ " : "✗ ") + u.Name + ": " + u.Version + " → " + u.Available + (code == 0 ? "" : " (code " + code + ")"));
                if (code == 0) ok++;
                Util.Log("winget upgrade " + u.Id + " -> exit " + code);
            }
            History.Add(area, "Updated " + ok + " of " + Util.Plural(list.Count, "app", "apps"), string.Join(", ", list.Select(u => u.Name).Take(12)), "", "", "Updates can't be rolled back here.");
            return ok;
        }

        public static int RemoveOldPackages(List<DriverPackage> pkgs, Action<string> status, StringBuilder log, string area = "Drivers")
        {
            var sel = pkgs.Where(p => p.Old && !p.InUse && Drivers.ValidOem(p.Published)).ToList();
            int ok = 0;
            foreach (var p in sel)
            {
                status("Removing old driver " + p.Original + " " + p.Version + "…");
                var r = Util.Run(Util.Sys("pnputil.exe"), "/delete-driver " + p.Published, 120000);
                lock (log) log.AppendLine(p.Published + " (" + p.Original + " " + p.Version + "): " + (r.Code == 0 ? "removed" : "kept — " + (r.Out + r.Err).Trim().Split('\n').Last().Trim()));
                if (r.Code == 0) { ok++; p.Old = false; }
                Util.Log("pnputil /delete-driver " + p.Published + " -> " + r.Code);
            }
            if (sel.Count > 0)
                History.Add(area, "Removed " + Util.Plural(ok, "old driver package", "old driver packages"), string.Join(", ", sel.Select(p => p.Original + " " + p.Version).Take(8)), "", "", "Old versions aren't used; Windows Update or the maker's installer brings drivers back if ever needed.");
            return ok;
        }

        public static string RestorePoint(string area = "Safety")
        {
            var r = Util.PS(Health.RestorePointScript(), 300000);
            string msg = (r.Out + r.Err).Trim();
            bool ok = msg.StartsWith("Restore point created") || msg.StartsWith("Note:");
            if (ok) History.Add(area, "Created a restore point", msg, "", "", "Use Restore points to take the whole PC back to it.");
            return msg;
        }

        public static void Restart()
        {
            Util.Log("Restarting the PC");
            Util.Run(Util.Sys("shutdown.exe"), "/r /t 5 /c \"Cantos PC Tuner is restarting the PC.\"", 15000);
        }

        // The tidy-up settings marked recommended that are still off. Admin-only ones are skipped without administrator.
        public static List<Tweak> TidyTodo()
        {
            return Tweaks.All.Where(t => t.Recommended && !t.Hidden && (!t.Admin || Util.IsAdmin)).Where(t => { try { return t.IsOn() == false; } catch { return false; } }).ToList();
        }

        public static List<string> ApplyTidy(List<Tweak> todo, string area)
        {
            var errors = new List<string>();
            foreach (var t in todo)
            {
                string err;
                try { err = Tweaks.Set(t, true, area); } catch (Exception ex) { err = ex.Message; }
                if (err != null) errors.Add(t.Name + ": " + err);
            }
            return errors;
        }

        // Health score from the scan: 100, minus 15 for each problem, 6 for each warning, 1 for each note (at most 8).
        public static int Score(IEnumerable<Finding> findings)
        {
            var l = findings.ToList();
            int s = 100 - 15 * l.Count(f => f.Sev == Sev.Bad) - 6 * l.Count(f => f.Sev == Sev.Warn) - Math.Min(8, l.Count(f => f.Sev == Sev.Info));
            return Math.Max(0, Math.Min(100, s));
        }

        public static string ScoreWord(int s) { return s >= 85 ? "Great" : s >= 70 ? "Good" : s >= 50 ? "Fair" : "Needs work"; }
    }
}
