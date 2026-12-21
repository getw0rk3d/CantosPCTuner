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
        // What Tune up, the Overview's Clean now and the weekly clean clean: what's ticked on the Cleaner page
        // (remembered in Settings), or the recommended items when the user never changed the ticks. Never the
        // Recycle Bin or the previous Windows installation: those stay a choice made on the Cleaner page.
        public static List<CleanTarget> AutoTargets(List<CleanTarget> all)
        {
            var mine = Settings.CleanerChoices;
            return all.Where(t =>
            {
                if (t.Blocked || t.Special == "recycle" || t.Special == "windowsold") return false;
                bool on;
                return mine != null && mine.TryGetValue(Settings.CleanKey(t), out on) ? on : t.DefaultOn;
            }).ToList();
        }

        public static long Clean(List<CleanTarget> targets, Action<string> status, string area = "Cleaner")
        {
            long freed = 0; int deleted = 0, skipped = 0;
            foreach (var t in targets)
            {
                status(L.F("Cleaning {0}…", L.T(t.Name)));
                try
                {
                    var r = Cleaner.Clean(t, CancellationToken.None);
                    freed += r.Freed; deleted += r.Deleted; skipped += r.Skipped;
                    Cleaner.Analyze(t, CancellationToken.None);
                }
                catch (Exception ex) { Util.Log("Clean " + t.Name + " failed: " + ex.Message); }
            }
            History.Add(area, L.F("Cleaned junk, freed {0}", Util.Size(freed)), L.F("{0} files from {1}", deleted.ToString("N0"), Util.Plural(targets.Count, "place", "places")) + (skipped > 0 ? L.F("; {0} in use were skipped", skipped.ToString("N0")) : ""), "", "", "Junk files aren't needed, so there's nothing to put back.");
            return freed;
        }

        public static int UpdateApps(List<AppUpdate> list, Action<string> status, StringBuilder log, string area = "Programs")
        {
            int ok = 0, n = 0;
            foreach (var u in list.Where(u => Winget.ValidId(u.Id)))
            {
                n++;
                status(L.F("Updating {0} ({1} of {2})…", u.Name, n, list.Count));
                var uu = u;
                var one = new StringBuilder();
                int code = Util.RunStream("winget.exe", Winget.UpgradeArgs(uu), new UTF8Encoding(false), (l, p) => { if (!p) { one.AppendLine(l); lock (log) log.AppendLine(l); } }, CancellationToken.None);
                lock (log) log.AppendLine((code == 0 ? "✓ " : "✗ ") + u.Name + ": " + u.Version + " → " + u.Available + (code == 0 ? "" : " (code " + code + ")"));
                string why = Winget.NoteResult(u, code, one.ToString());
                if (why != null) lock (log) log.AppendLine("  " + why);
                if (code == 0) ok++;
                Util.Log("winget upgrade " + u.Id + " -> exit " + code);
            }
            History.Add(area, L.F("Updated {0} of {1}", ok, Util.Plural(list.Count, "app", "apps")), string.Join(", ", list.Select(u => u.Name).Take(12)), "", "", "Updates can't be rolled back here.");
            return ok;
        }

        public static int RemoveOldPackages(List<DriverPackage> pkgs, Action<string> status, StringBuilder log, string area = "Drivers")
        {
            var sel = pkgs.Where(p => p.Old && !p.InUse && Drivers.ValidOem(p.Published)).ToList();
            int ok = 0;
            foreach (var p in sel)
            {
                status(L.F("Removing old driver {0} {1}…", p.Original, p.Version));
                var r = Util.Run(Util.Sys("pnputil.exe"), "/delete-driver " + p.Published, 120000);
                lock (log) log.AppendLine(p.Published + " (" + p.Original + " " + p.Version + "): " + (r.Code == 0 ? "removed" : "kept — " + (r.Out + r.Err).Trim().Split('\n').Last().Trim()));
                if (r.Code == 0) { ok++; p.Old = false; }
                Util.Log("pnputil /delete-driver " + p.Published + " -> " + r.Code);
            }
            if (sel.Count > 0)
                History.Add(area, L.F("Removed {0}", Util.Plural(ok, "old driver package", "old driver packages")), string.Join(", ", sel.Select(p => p.Original + " " + p.Version).Take(8)), "", "", "Old versions aren't used; Windows Update or the maker's installer brings drivers back if ever needed.");
            return ok;
        }

        public class RestoreResult { public bool Ok; public string Message; }

        // Always a fresh restore point (Windows' once-a-day limit is lifted for the call). History only
        // says "Created" when one really was made.
        public static RestoreResult RestorePoint(string area = "Safety")
        {
            if (!Util.IsAdmin) return new RestoreResult { Ok = false, Message = "Making a restore point needs administrator." };
            return RestorePointWith(Health.RestorePointScript(), area);
        }

        // The self-test runs this with a stand-in for Checkpoint-Computer on a throwaway key.
        public static RestoreResult RestorePointWith(string script, string area)
        {
            var r = Util.PS(script, 300000);
            string msg = (r.Out + r.Err).Trim();
            bool ok = msg.StartsWith("Restore point created");
            if (ok)
            {
                Settings.LastRestorePoint = DateTime.Now;
                History.Add(area, "Created a restore point", "", "", "", "Use Restore points (History page) to take the whole PC back to it.");
            }
            else Util.Log("Restore point not made: " + msg);
            return new RestoreResult { Ok = ok, Message = msg };
        }

        // Before a change: a fresh restore point, or the one made in the last 30 minutes (several changes in a
        // row share one; it still comes before all of them).
        public static RestoreResult EnsureRestorePoint(string area)
        {
            var last = Settings.LastRestorePoint;
            if (last.HasValue && last.Value <= DateTime.Now && DateTime.Now - last.Value < TimeSpan.FromMinutes(30))
                return new RestoreResult { Ok = true, Message = L.F("Using the restore point made at {0}.", last.Value.ToString("t")) };
            return RestorePoint(area);
        }

        public static void Restart()
        {
            Util.Log("Restarting the PC");
            Util.Run(Util.Sys("shutdown.exe"), "/r /t 5 /c \"Cantos PC Tuner is restarting the PC.\"", 15000);
        }

        // The tidy-up settings marked recommended that are still off. Admin-only ones are skipped without administrator.
        public static List<Tweak> TidyTodo()
        {
            return Tweaks.All.Where(t => t.Recommended && !t.Hidden && !t.Gaming && (!t.Admin || Util.IsAdmin)).Where(t => { try { return t.IsOn() == false; } catch { return false; } }).ToList();
        }

        public static List<string> ApplyTidy(List<Tweak> todo, string area)
        {
            var errors = new List<string>();
            foreach (var t in todo)
            {
                string err;
                try { err = Tweaks.Set(t, true, area); } catch (Exception ex) { err = ex.Message; }
                if (err != null) errors.Add(L.T(t.Name) + ": " + err);
            }
            return errors;
        }

        // Health score from the scan: 100, minus 15 for each problem, 6 for each warning, 1 for each note (at most 8).
        public static int Score(IEnumerable<Finding> findings)
        {
            var l = Ignored.Left(findings);   // what the person ignores doesn't count
            int s = 100 - 15 * l.Count(f => f.Sev == Sev.Bad) - 6 * l.Count(f => f.Sev == Sev.Warn) - Math.Min(8, l.Count(f => f.Sev == Sev.Info));
            return Math.Max(0, Math.Min(100, s));
        }

        public static string ScoreWord(int s) { return s >= 85 ? "Great" : s >= 70 ? "Good" : s >= 50 ? "Fair" : "Needs work"; }
    }
}
