using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PCTuner
{
    class WuHistoryEntry
    {
        public DateTime Date;          // local time
        public string Title, Kb, Kind, Result;
        public bool Failed, Removal, Installed;
    }

    // Windows Update's own history (works offline), uninstalling a recent update, and pausing updates the same way Settings does.
    static class WinUpdate
    {
        // ---------- history ----------

        public static List<WuHistoryEntry> History()
        {
            const string script =
                "$s = New-Object -ComObject Microsoft.Update.Session; $h = $s.CreateUpdateSearcher(); $n = $h.GetTotalHistoryCount(); " +
                "if ($n -gt 0) { foreach ($e in $h.QueryHistory(0, [math]::Min($n, 300))) { if ($e.Title) { \"H`t{0}`t{1}`t{2}`t{3}\" -f $e.Date.ToUniversalTime().ToString('o'), $e.Operation, $e.ResultCode, ($e.Title -replace \"`t\",' ') } } }; " +
                "foreach ($q in Get-CimInstance Win32_QuickFixEngineering -ErrorAction SilentlyContinue) { \"K`t\" + $q.HotFixID }";
            var r = Util.PS(script, 180000);
            return Parse(r.Out);
        }

        public static List<WuHistoryEntry> Parse(string output)
        {
            var list = new List<WuHistoryEntry>();
            var kbs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in output.Split('\n'))
            {
                var f = raw.TrimEnd('\r').Split('\t');
                if (f.Length == 2 && f[0] == "K") { kbs.Add(f[1].Trim()); continue; }
                if (f.Length < 5 || f[0] != "H") continue;
                DateTime d;
                if (!DateTime.TryParse(f[1], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out d)) continue;
                int code; int.TryParse(f[3], out code);
                var e = new WuHistoryEntry { Date = d.ToLocalTime(), Title = f[4].Trim(), Removal = f[2] == "2" };
                var m = Regex.Match(e.Title, @"\b(KB\d{6,8})\b", RegexOptions.IgnoreCase);
                e.Kb = m.Success ? m.Groups[1].Value.ToUpperInvariant() : "";
                e.Kind = Kind(e.Title);
                e.Failed = code == 4 || code == 5;
                e.Result = e.Removal ? (code == 2 || code == 3 ? "Removed" : "Removal failed")
                         : code == 2 ? "Installed" : code == 3 ? "Installed with errors" : code == 4 ? "Failed" : code == 5 ? "Cancelled" : "In progress";
                list.Add(e);
            }
            foreach (var e in list) e.Installed = e.Kb.Length > 0 && kbs.Contains(e.Kb) && !e.Removal;
            return list.OrderByDescending(e => e.Date).ToList();
        }

        public static string Kind(string title)
        {
            string t = title ?? "";
            if (Regex.IsMatch(t, @"Security Intelligence|Defender Antivirus|antimalware platform|Microsoft Defender|Windows Security platform|KB(?:2267602|4052623|5007651)\b", RegexOptions.IgnoreCase)) return "Defender";
            if (Regex.IsMatch(t, @"Malicious Software Removal|KB890830\b", RegexOptions.IgnoreCase)) return "Malware removal tool";
            if (Regex.IsMatch(t, @"Feature update|Windows 1[01], version \d|Insider Preview", RegexOptions.IgnoreCase) && !Regex.IsMatch(t, @"Cumulative|Update for", RegexOptions.IgnoreCase)) return "New Windows version";
            if (Regex.IsMatch(t, @"\.NET", RegexOptions.IgnoreCase)) return ".NET";
            if (Regex.IsMatch(t, @"^[^-]{2,60} - [^-]{2,60} - |\bDriver Update\b|\bFirmware\b", RegexOptions.IgnoreCase)) return "Driver";
            if (Regex.IsMatch(t, @"Cumulative Update|Security Update|Servicing Stack|^\d{4}-\d{2} (\w+ )?Update\b", RegexOptions.IgnoreCase)) return "Windows";
            if (Regex.IsMatch(t, @"Microsoft Edge|Office|Microsoft 365", RegexOptions.IgnoreCase)) return "Microsoft app";
            if (Regex.IsMatch(t, @"\b20\d\d-\d\d\b.*\bWindows\b|\bWindows\b.*\b20\d\d-\d\d\b", RegexOptions.IgnoreCase)) return "Windows";   // "2026-12 Kumulatives Update für Windows 11"
            return "Other";
        }

        // ---------- uninstall ----------

        public class UninstallResult { public bool Ok, Restart, UseSettings; public string Message; }

        // wusa removes most updates. Windows 11's monthly updates come bundled with the servicing stack, which wusa can't
        // remove: those go through Settings → Windows Update → Update history → Uninstall updates.
        public static UninstallResult Uninstall(string kb)
        {
            var m = Regex.Match(kb ?? "", @"^KB(\d{6,8})$", RegexOptions.IgnoreCase);
            if (!m.Success) return new UninstallResult { Message = L.T("This update has no KB number, so it can't be removed here."), UseSettings = true };
            var r = Util.Run(Util.Sys("wusa.exe"), "/uninstall /kb:" + m.Groups[1].Value + " /quiet /norestart", 1800000);
            Util.Log("wusa /uninstall /kb:" + m.Groups[1].Value + " -> " + r.Code);
            return Explain(kb, r.Code);
        }

        public static UninstallResult Explain(string kb, int code)
        {
            switch (code)
            {
                case 0: return new UninstallResult { Ok = true, Message = L.F("{0} was removed.", kb) };
                case 3010: case 1641: return new UninstallResult { Ok = true, Restart = true, Message = L.F("{0} was removed. Restart the PC to finish.", kb) };
                case 2359303: return new UninstallResult { Message = L.F("{0} isn't installed any more (or it was replaced by a newer update).", kb) };
                case 1223: case -2145124318: return new UninstallResult { Message = L.T("Cancelled.") };
                default:
                    return new UninstallResult { UseSettings = true, Message = L.F("Windows' remover couldn't remove {0} (code {1}). Windows 11's monthly updates can only be removed in Settings → Windows Update → Update history → Uninstall updates, which opens now.", kb, code) };
            }
        }

        // ---------- pause ----------

        const string UX = @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings";
        static readonly string[] PauseNames = { "PauseUpdatesStartTime", "PauseUpdatesExpiryTime", "PauseFeatureUpdatesStartTime", "PauseFeatureUpdatesEndTime", "PauseQualityUpdatesStartTime", "PauseQualityUpdatesEndTime" };

        static string Iso(DateTime utc) { return utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture); }

        public static DateTime? PausedUntil()
        {
            var v = Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry64, UX, "PauseUpdatesExpiryTime") as string;
            DateTime d;
            if (string.IsNullOrEmpty(v) || !DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out d)) return null;
            return d > DateTime.UtcNow ? d.ToLocalTime() : (DateTime?)null;
        }

        // What's there now, so History can put it back: "name=value;…" ("" = nothing was set).
        static string Snapshot()
        {
            var parts = new List<string>();
            foreach (var n in PauseNames)
            {
                var v = Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry64, UX, n) as string;
                if (!string.IsNullOrEmpty(v)) parts.Add(n + "=" + v);
            }
            return string.Join(";", parts);
        }

        // Windows allows up to 35 days in a row; it then installs what's waiting before it can be paused again.
        public static string Pause(int days)
        {
            if (!Util.IsAdmin) return L.T("Needs administrator.");
            days = Math.Max(1, Math.Min(35, days));
            string before = Snapshot();
            var now = DateTime.UtcNow; var end = now.AddDays(days);
            using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var k = b.CreateSubKey(UX))
            {
                foreach (var n in new[] { "PauseUpdatesStartTime", "PauseFeatureUpdatesStartTime", "PauseQualityUpdatesStartTime" }) k.SetValue(n, Iso(now));
                foreach (var n in new[] { "PauseUpdatesExpiryTime", "PauseFeatureUpdatesEndTime", "PauseQualityUpdatesEndTime" }) k.SetValue(n, Iso(end));
            }
            string until = Security.Date(end.ToLocalTime());
            Util.Log("Paused Windows updates until " + Iso(end));
            PCTuner.History.Add("Windows Update", L.F("Paused Windows updates until {0}", until), "", "wu-pause", before);
            return null;
        }

        public static string Resume()
        {
            if (!Util.IsAdmin) return L.T("Needs administrator.");
            string before = Snapshot();
            if (before.Length == 0) return null;
            Restore("");
            Util.Log("Resumed Windows updates");
            PCTuner.History.Add("Windows Update", L.T("Resumed Windows updates"), "", "wu-pause", before);
            return null;
        }

        // Undo: puts the pause values back exactly as they were ("" = none).
        public static string Restore(string data)
        {
            if (!Util.IsAdmin) return L.T("Needs administrator.");
            using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var k = b.CreateSubKey(UX))
            {
                foreach (var n in PauseNames) k.DeleteValue(n, false);
                foreach (var p in (data ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int eq = p.IndexOf('=');
                    if (eq > 0 && PauseNames.Contains(p.Substring(0, eq))) k.SetValue(p.Substring(0, eq), p.Substring(eq + 1));
                }
            }
            return null;
        }
    }
}
