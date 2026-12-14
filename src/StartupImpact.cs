using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Xml.Linq;

namespace PCTuner
{
    class Impact
    {
        public string Level;      // "High", "Medium", "Low"
        public double CpuMs, DiskBytes;
        public int Boots;
    }

    // How much each start-up app slows down signing in: the same numbers and rules as Task Manager's
    // "Start-up impact". Windows records them after each sign-in in \Windows\System32\wdi\LogFiles\StartupInfo
    // (readable as administrator): CPU time and disk reads for every app started in the first minutes.
    static class StartupImpact
    {
        public static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "wdi", "LogFiles", "StartupInfo"); } }

        // Task Manager: High = more than 1 s of CPU or 3 MB of disk; Medium = 300 ms or 300 KB; otherwise Low.
        public static string Level(double cpuMs, double diskBytes)
        {
            if (cpuMs > 1000 || diskBytes > 3 * 1024 * 1024) return "High";
            if (cpuMs > 300 || diskBytes > 300 * 1024) return "Medium";
            return "Low";
        }

        // Program file name (lower case) → its average over the last sign-ins. Empty when Windows has nothing
        // (or this isn't running as administrator: `why` says so).
        public static Dictionary<string, Impact> Read(out string why)
        {
            why = null;
            try
            {
                if (!Util.IsAdmin) { why = "Needs admin"; return new Dictionary<string, Impact>(); }
                string sid = WindowsIdentity.GetCurrent().User.Value;
                var files = Directory.GetFiles(Folder, sid + "_StartupInfo*.xml");
                if (files.Length == 0) files = Directory.GetFiles(Folder, "*_StartupInfo*.xml");
                var texts = files.OrderByDescending(f => File.GetLastWriteTime(f)).Take(5).Select(f => { try { return File.ReadAllText(f); } catch { return null; } }).Where(t => t != null);
                var res = Parse(texts);
                if (res.Count == 0) why = "Not measured yet";
                return res;
            }
            catch (Exception ex) { why = "Not measured"; Util.Log("Start-up impact: " + ex.Message); return new Dictionary<string, Impact>(); }
        }

        public static Dictionary<string, Impact> Parse(IEnumerable<string> xmlTexts)
        {
            var sums = new Dictionary<string, Impact>(StringComparer.OrdinalIgnoreCase);
            foreach (var text in xmlTexts)
            {
                XDocument doc;
                try { doc = XDocument.Parse(text); } catch { continue; }
                var once = new Dictionary<string, Impact>(StringComparer.OrdinalIgnoreCase);   // one sign-in: an app started twice counts twice
                foreach (var p in doc.Descendants().Where(e => e.Name.LocalName == "Process"))
                {
                    string name = (string)p.Attribute("Name");
                    if (string.IsNullOrEmpty(name)) { var n = p.Elements().FirstOrDefault(e => e.Name.LocalName == "Name"); name = n != null ? n.Value : null; }
                    if (string.IsNullOrEmpty(name)) continue;
                    string exe = Path.GetFileName(name.Trim().Trim('"')).ToLowerInvariant();
                    Impact i;
                    if (!once.TryGetValue(exe, out i)) once[exe] = i = new Impact();
                    i.CpuMs += Num(p, "Cpu");
                    i.DiskBytes += Num(p, "Disk");
                }
                foreach (var kv in once)
                {
                    Impact s;
                    if (!sums.TryGetValue(kv.Key, out s)) sums[kv.Key] = s = new Impact();
                    s.CpuMs += kv.Value.CpuMs; s.DiskBytes += kv.Value.DiskBytes; s.Boots++;
                }
            }
            foreach (var s in sums.Values)
            {
                s.CpuMs /= s.Boots; s.DiskBytes /= s.Boots;
                s.Level = Level(s.CpuMs, s.DiskBytes);
            }
            return sums;
        }

        static double Num(XElement p, string part)
        {
            var e = p.Elements().FirstOrDefault(x => x.Name.LocalName.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0);
            double v;
            return e != null && double.TryParse(e.Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        // The impact of one start-up entry, by its program file.
        public static Impact For(Dictionary<string, Impact> all, StartupItem item)
        {
            string exe = Util.ExeFromCommand(item.Command);
            if (exe == null) return null;
            Impact i;
            return all.TryGetValue(Path.GetFileName(exe), out i) ? i : null;
        }

        public static string Detail(Impact i)
        {
            return L.F("CPU {0:0.0} s, disk {1} on average over the last {2}", i.CpuMs / 1000, Util.Size((long)i.DiskBytes), Util.Plural(i.Boots, "sign-in", "sign-ins"));
        }
    }
}
