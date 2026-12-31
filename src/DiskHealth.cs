using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    class DiskInfo
    {
        public string Name, Serial, Media, Bus, Health;
        public long Size;
        public int? Wear, Temp, TempMax, Hours, ReadErr, WriteErr, ReadUnc, WriteUnc, Number;
        public int? TempNow;       // read without administrator: shown, but never saved as a check of the drive
        public bool Counters { get { return Wear.HasValue || Temp.HasValue || Hours.HasValue; } }
        public string Key { get { return (Serial ?? "").Trim().Length > 0 ? Serial.Trim() : Name + "|" + Size; } }
        public int Uncorrected { get { return (ReadUnc ?? 0) + (WriteUnc ?? 0); } }
    }

    class DiskPoint { public DateTime Day; public string Key; public int? Wear, Temp, Hours, Errors; }

    // Disk space → Drive health: what the drives report about themselves (wear, temperature, hours, errors),
    // saved at each check so the change over time shows.
    static class DiskHealth
    {
        public static string FilePath { get { return Path.Combine(Util.AppDir, "diskhealth.txt"); } }

        public static List<DiskInfo> Read()
        {
            // The reliability counters need administrator; without it only the basics come back.
            string script = "function Raw($n) { $p = $d.CimInstanceProperties[$n]; if ($p) { $p.Value } }; Get-PhysicalDisk | ForEach-Object { $d = $_; $c = $null; " +
                (Util.IsAdmin ? "$c = $d | Get-StorageReliabilityCounter -ErrorAction SilentlyContinue; " : "") +
                "\"{0}`t{1}`t{2}`t{3}`t{4}`t{5}`t{6}`t{7}`t{8}`t{9}`t{10}`t{11}`t{12}`t{13}`t{14}\" -f ($d.FriendlyName -replace \"`t\",' '), ([string]$d.SerialNumber).Trim(), (Raw 'MediaType'), (Raw 'BusType'), $d.Size, (Raw 'HealthStatus'), " +
                "$c.Wear, $c.Temperature, $c.TemperatureMax, $c.PowerOnHours, $c.ReadErrorsTotal, $c.WriteErrorsTotal, $c.ReadErrorsUncorrected, $c.WriteErrorsUncorrected, $d.DeviceId }";
            var list = Parse(Util.PS(script, 90000).Out);
            foreach (var d in list)
                if (!d.Temp.HasValue && d.Number.HasValue) { double? t = DriveHeat.Read(d.Number.Value); if (t.HasValue) d.TempNow = (int)Math.Round(t.Value); }
            return list;
        }

        public static List<DiskInfo> Parse(string text)
        {
            var list = new List<DiskInfo>();
            foreach (var line in (text ?? "").Split('\n'))
            {
                var f = line.TrimEnd('\r').Split('\t');
                if (f.Length < 14 || f[0].Trim().Length == 0) continue;
                long size; long.TryParse(f[4], out size);
                list.Add(new DiskInfo
                {
                    Name = f[0].Trim(), Serial = f[1].Trim(), Media = Word(f[2], "3=HDD|4=SSD|5=SCM|0=Unspecified"), Bus = Word(f[3], "1=SCSI|3=ATA|7=USB|8=RAID|10=SAS|11=SATA|12=SD|13=MMC|14=Virtual|15=File Backed Virtual|16=Storage Spaces|17=NVMe|19=UFS"), Size = size, Health = Word(f[5], "0=Healthy|1=Warning|2=Unhealthy|5=Unknown"),
                    Wear = N(f[6]), Temp = N(f[7]), TempMax = N(f[8]), Hours = N(f[9]), ReadErr = N(f[10]), WriteErr = N(f[11]), ReadUnc = N(f[12]), WriteUnc = N(f[13]), Number = f.Length > 14 ? N(f[14]) : null
                });
            }
            return list;
        }

        static string Word(string s, string words) { s = (s ?? "").Trim(); int i; return int.TryParse(s, out i) ? words.Split('|').Where(x => x.StartsWith(s + "=", StringComparison.Ordinal)).Select(x => x.Substring(s.Length + 1)).FirstOrDefault() ?? "" : s; }

        static int? N(string s)
        {
            long v;
            return long.TryParse((s ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) && v >= 0 ? (int?)(int)Math.Min(v, int.MaxValue) : null;
        }

        static string S(int? v) { return v.HasValue ? v.Value.ToString(CultureInfo.InvariantCulture) : ""; }

        // One point per drive per day (a later check that day replaces it).
        public static void Record(IEnumerable<DiskInfo> disks, DateTime day)
        {
            var now = disks.Where(d => d.Counters).ToList();
            if (now.Count == 0) return;
            try
            {
                var keep = Load().Where(p => !(p.Day == day.Date && now.Any(d => d.Key == p.Key))).ToList();
                foreach (var d in now) keep.Add(new DiskPoint { Day = day.Date, Key = d.Key, Wear = d.Wear, Temp = d.Temp, Hours = d.Hours, Errors = d.Counters ? (int?)d.Uncorrected : null });
                // A few years of daily points at most.
                keep = keep.GroupBy(p => p.Key).SelectMany(g => g.OrderBy(p => p.Day).Skip(Math.Max(0, g.Count() - 1500))).ToList();
                Directory.CreateDirectory(Util.AppDir);
                File.WriteAllLines(FilePath, keep.Select(p => string.Join("\t", p.Day.ToString("yyyy-MM-dd"), p.Key.Replace("\t", " "), S(p.Wear), S(p.Temp), S(p.Hours), S(p.Errors))), new UTF8Encoding(false));
            }
            catch (Exception ex) { Util.Log("Couldn't save drive health: " + ex.Message); }
        }

        public static List<DiskPoint> Load()
        {
            var list = new List<DiskPoint>();
            if (!File.Exists(FilePath)) return list;
            foreach (var line in File.ReadAllLines(FilePath))
            {
                var f = line.Split('\t');
                DateTime d;
                if (f.Length < 6 || !DateTime.TryParseExact(f[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) continue;
                list.Add(new DiskPoint { Day = d, Key = f[1], Wear = N(f[2]), Temp = N(f[3]), Hours = N(f[4]), Errors = N(f[5]) });
            }
            return list;
        }

        // "+2% since 13 Jun 2026 · about 20 years left at this rate", or "" without enough history.
        public static string Trend(DiskInfo d, List<DiskPoint> points, DateTime today)
        {
            if (!d.Wear.HasValue) return "";
            var first = points.Where(p => p.Key == d.Key && p.Wear.HasValue && (today.Date - p.Day).TotalDays >= 7).OrderBy(p => p.Day).FirstOrDefault();
            if (first == null) return L.T("First check saved: the change shows from next week.");
            int grew = d.Wear.Value - first.Wear.Value;
            double days = (today.Date - first.Day).TotalDays;
            string since = first.Day.ToString(L.Es ? "d MMM yyyy" : "d MMM yyyy", L.Culture);
            string txt = grew <= 0 ? L.F("No wear since {0}", since) : L.F("+{0}% since {1}", grew, since);
            if (grew > 0 && days >= 60)
            {
                double years = (100 - d.Wear.Value) / (grew / days * 365.0);
                txt += " · " + (years >= 10 ? L.T("10+ years left at this rate") : L.F("about {0} left at this rate", Util.Plural((int)Math.Max(1, Math.Round(years)), "year", "years")));
            }
            var errs = points.Where(p => p.Key == d.Key && p.Errors.HasValue).OrderBy(p => p.Day).FirstOrDefault();
            if (errs != null && d.Uncorrected > errs.Errors.Value) txt += " · " + L.F("{0} new errors", d.Uncorrected - errs.Errors.Value);
            return txt;
        }

        public static string Hours(int h)
        {
            return h < 48 ? Util.Plural(h, "hour", "hours") : h < 24 * 60 ? L.F("{0} ({1})", Util.Plural(h, "hour", "hours"), Util.Plural(h / 24, "day", "days"))
                 : L.F("{0} ({1} years)", Util.Plural(h, "hour", "hours"), (h / 24.0 / 365).ToString("0.0", L.Culture));
        }

        public static List<DiskInfo> LastRead;   // the scan's read, for the weekly check's comparison

        // What changed since the last weekly check that's worth a notification: the drive's own health verdict
        // got worse, wear jumped (3% or more in a week is far beyond normal use), or new errors it couldn't fix.
        public static List<string> Changes(List<DiskInfo> disks, List<DiskPoint> points, IDictionary<string, string> lastHealth, DateTime today)
        {
            var l = new List<string>();
            foreach (var d in disks)
            {
                string was;
                if (lastHealth != null && lastHealth.TryGetValue(d.Key, out was) && was == "Healthy" && (d.Health == "Warning" || d.Health == "Unhealthy"))
                    l.Add(L.F("{0}'s health changed to {1}: back up your files", d.Name, L.T(d.Health)));
                var prev = points.Where(p => p.Key == d.Key && p.Day <= today.Date.AddDays(-5)).OrderByDescending(p => p.Day).FirstOrDefault();
                if (prev == null) continue;
                if (d.Wear.HasValue && prev.Wear.HasValue && d.Wear.Value - prev.Wear.Value >= 3)
                    l.Add(L.F("{0} wore {1}% in a week", d.Name, d.Wear.Value - prev.Wear.Value));
                if (prev.Errors.HasValue && d.Uncorrected > prev.Errors.Value)
                    l.Add(L.F("{0} reported {1} new errors it couldn't fix: back up your files", d.Name, d.Uncorrected - prev.Errors.Value));
            }
            return l;
        }

        // Findings for the Overview, from one read (saved to the history when the counters are there).
        public static List<Finding> Check()
        {
            var f = new List<Finding>();
            var disks = Read();
            LastRead = disks;
            Record(disks, DateTime.Today);
            foreach (var d in disks)
            {
                if (d.Wear.HasValue && d.Wear.Value >= 70)
                    f.Add(new Finding(d.Wear.Value >= 90 ? Sev.Bad : Sev.Warn, "Storage", L.F("{0} is {1}% worn", d.Name, d.Wear.Value), "SSDs wear out with writes. Keep a backup and plan a replacement.", "disk:3").About(d.Name));
                if (d.Temp.HasValue && d.Temp.Value >= 65)
                    f.Add(new Finding(Sev.Warn, "Storage", L.F("{0} is running hot ({1} °C)", d.Name, d.Temp.Value), "Check airflow or the drive's heatsink.", "disk:3").About(d.Name));
                if (d.Uncorrected > 0)
                    f.Add(new Finding(Sev.Warn, "Storage", L.F("{0} has reported errors it couldn't fix", d.Name), "Back up your files now: errors the drive can't correct often come before it fails.", "disk:3").About(d.Name));
            }
            return f;
        }
    }

    partial class DiskPage
    {
        DataGridView gHealth;
        List<DiskInfo> disks;

        Panel BuildHealth()
        {
            var p = new Panel { BackColor = Theme.Bg };
            var bar = Ui.Toolbar();
            Act(bar, "Check again", LoadHealth, true, "Reading the drives…");
            bar.Controls.Add(Ui.Btn("Windows' drive settings", (s, e) => Util.Open("ms-settings:disksandvolumes")));
            gHealth = Ui.Grid();
            Ui.Col(gHealth, "Drive", 24);
            Ui.Col(gHealth, "Type", 12);
            var sz = Ui.Col(gHealth, "Size", 9); sz.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            Ui.Tr(Ui.Col(gHealth, "Health", 10));
            var w = Ui.Tip(Ui.Col(gHealth, "Wear", 7), "How much of an SSD's rated life is used up. 100% means it reached its rating; most drives keep working well past it."); w.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            var t = Ui.Tip(Ui.Col(gHealth, "Temperature", 11), "Now, and the highest the drive allows. Under 50 °C is comfortable; most SSDs slow down above 70 °C."); t.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            Ui.Tip(Ui.Col(gHealth, "Powered on", L.Es ? 21 : 17), "How long the drive has been running in total, as it counts it.");
            Ui.Tip(Ui.Col(gHealth, "Errors", 8), "Read and write errors the drive couldn't correct. Anything above 0 is a reason to back up.");
            Ui.Col(gHealth, "Change over time", L.Es ? 28 : 32); ((WordGrid)gHealth).Spare("Powered on", "Type");
            var hint = Ui.Hint("Wear is how much of an SSD's rated writing life is used up; most drives work well past 100%, but plan a replacement by then. Each check is saved, so the change over time shows here.");
            Ui.Layout(p, gHealth, bar, hint);
            tabs.Changed += i => { if (i == 3 && disks == null && !Busy) { var x = Run("Reading the drives…", LoadHealth); } };
            return p;
        }

        async Task LoadHealth()
        {
            disks = await Task.Run(() => { var d = DiskHealth.Read(); DiskHealth.Record(d, DateTime.Today); return d; });
            var pts = await Task.Run(() => DiskHealth.Load());
            gHealth.Rows.Clear();
            foreach (var d in disks)
            {
                string type = string.Join(" · ", new[] { d.Media, d.Bus }.Where(x => !string.IsNullOrEmpty(x) && x != "Unspecified"));
                string errs = !d.Counters ? "—" : d.Uncorrected > 0 ? L.F("{0} not fixed", d.Uncorrected) : L.T("None");
                int i = gHealth.Rows.Add(d.Name, type, new Sz(d.Size), d.Health, d.Wear.HasValue ? d.Wear.Value + "%" : "—",
                                         !d.Temp.HasValue && d.TempNow.HasValue ? d.TempNow.Value + " °C" : d.Temp.HasValue ? d.Temp.Value + " °C" + (d.TempMax.HasValue && d.TempMax.Value > 0 ? "  (" + L.F("max {0}", d.TempMax.Value) + ")" : "") : "—",
                                         d.Hours.HasValue ? DiskHealth.Hours(d.Hours.Value) : "—", errs, DiskHealth.Trend(d, pts, DateTime.Today));
                var r = gHealth.Rows[i];
                r.Tag = d;
                r.Cells[3].Style.ForeColor = d.Health == "Healthy" ? Theme.Good : d.Health == "Warning" ? Theme.Warn : d.Health == "Unhealthy" ? Theme.Bad : Theme.Muted;
                if (d.Wear.HasValue) r.Cells[4].Style.ForeColor = d.Wear.Value >= 90 ? Theme.Bad : d.Wear.Value >= 70 ? Theme.Warn : Theme.Text;
                if (d.Temp.HasValue || d.TempNow.HasValue) r.Cells[5].Style.ForeColor = (d.Temp ?? d.TempNow) >= 65 ? Theme.Warn : Theme.Text;
                if (d.Uncorrected > 0) r.Cells[7].Style.ForeColor = Theme.Warn;
                r.Cells[0].ToolTipText = d.Serial;
            }
            if (gHealth.Rows.Count > 0) gHealth.ClearSelection();
            int bad = disks.Count(d => d.Health != "Healthy" || (d.Wear ?? 0) >= 70 || d.Uncorrected > 0);
            if (disks.Count == 0 && await Task.Run(() => Util.NoScripts)) { SetStatus(Util.NoScriptsText); return; }
            SetStatus((disks.Count == 0 ? L.T("No drives reported their health.") : bad == 0 ? L.F("{0}: all healthy.", Util.Plural(disks.Count, "drive", "drives")) : L.F("{0}: {1} to look at.", Util.Plural(disks.Count, "drive", "drives"), bad)) +
                      (Util.IsAdmin ? "" : " " + L.T(disks.Any(d => d.TempNow.HasValue) ? "Wear, hours and errors need administrator (Restart as administrator, bottom left)." : "Wear, temperature, hours and errors need administrator (Restart as administrator, bottom left).")));
        }
    }
}
