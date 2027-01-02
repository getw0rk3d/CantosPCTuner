using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Xml.Linq;

namespace PCTuner
{
    class BatteryInfo
    {
        public string Name;
        public long Design, Full;   // mWh
        public int Cycles = -1;
        public int Percent { get { return Design > 0 ? (int)Math.Round(Full * 100.0 / Design) : -1; } }
    }

    // Laptops: how much charge the battery still holds compared to when it was new, from Windows' own
    // battery report (powercfg /batteryreport). Desktops have no battery, so nothing is shown.
    static class Battery
    {
        public static bool Present()
        {
            try { using (var s = new ManagementObjectSearcher("SELECT DeviceID FROM Win32_Battery")) return s.Get().Count > 0; }
            catch { return false; }
        }

        public static List<BatteryInfo> Read()
        {
            if (!Present()) return new List<BatteryInfo>();
            string file = Path.Combine(Path.GetTempPath(), "CantosPCTuner-battery-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                Util.Run(Util.Sys("powercfg.exe"), "/batteryreport /xml /output \"" + file + "\"", 60000);
                return File.Exists(file) ? Parse(File.ReadAllText(file)) : new List<BatteryInfo>();
            }
            finally { try { File.Delete(file); } catch { } }
        }

        public static List<BatteryInfo> Parse(string xml)
        {
            var res = new List<BatteryInfo>();
            XDocument doc;
            try { doc = XDocument.Parse(xml); } catch { return res; }
            foreach (var b in doc.Descendants().Where(e => e.Name.LocalName == "Battery"))
            {
                Func<string, string> v = n => { var e = b.Elements().FirstOrDefault(x => x.Name.LocalName == n); return e == null ? null : e.Value.Trim(); };
                long design, full; int cycles;
                if (!long.TryParse(v("DesignCapacity"), NumberStyles.Integer, CultureInfo.InvariantCulture, out design) || design <= 0) continue;
                if (!long.TryParse(v("FullChargeCapacity"), NumberStyles.Integer, CultureInfo.InvariantCulture, out full)) continue;
                var info = new BatteryInfo { Design = design, Full = full, Name = ((v("Manufacturer") ?? "") + " " + (v("Id") ?? "")).Trim() };
                if (int.TryParse(v("CycleCount"), NumberStyles.Integer, CultureInfo.InvariantCulture, out cycles)) info.Cycles = cycles;
                res.Add(info);
            }
            return res;
        }

        // Scan step. Nothing at all on a PC without a battery.
        public static List<Finding> Check()
        {
            var f = new List<Finding>();
            foreach (var b in Read())
            {
                int p = Math.Min(100, b.Percent);
                Sev sev = p >= 80 ? Sev.Good : p >= 60 ? Sev.Info : p >= 40 ? Sev.Warn : Sev.Bad;
                string detail = L.F("It holds {0} mWh when full; it held {1} mWh when new.", b.Full.ToString("N0"), b.Design.ToString("N0")) +
                                (b.Cycles > 0 ? " " + L.F("{0} charge cycles so far.", b.Cycles.ToString("N0")) : "") + " " +
                                L.T(p >= 80 ? "That's healthy." : p >= 60 ? "It's worn, which is normal for an older battery: it runs out sooner than it used to." : p >= 40 ? "It's well worn: think about a new battery." : "It's worn out: a new battery is worth it, and a very worn battery can swell.");
                f.Add(new Finding(sev, "Battery", L.F("Battery holds {0}% of its original charge", p), detail, p >= 80 ? "tool:battery-years" : "tool:battery-use"));
            }
            return f;
        }
    }
}
