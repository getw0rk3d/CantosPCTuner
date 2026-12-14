using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PCTuner
{
    class DeviceUse
    {
        public string App, Path, Capability, Allowed;   // Capability: "webcam", "microphone", "location"
        public DateTime? Start, Stop;                   // local time
        public bool InUse { get { return Start.HasValue && !Stop.HasValue; } }
        public DateTime? Last { get { return Stop ?? Start; } }
        public string What { get { return Capability == "webcam" ? "Camera" : Capability == "microphone" ? "Microphone" : "Location"; } }
    }

    // Which apps used the camera, microphone and location, from Windows' own record (Settings → Privacy & security).
    // Read-only: blocking an app happens in Settings.
    static class Privacy
    {
        public static readonly string[] Capabilities = { "webcam", "microphone", "location" };
        const string Store = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";

        public static List<DeviceUse> List()
        {
            var l = new List<DeviceUse>();
            foreach (var cap in Capabilities)
                foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
                    try
                    {
                        using (var b = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                        using (var k = b.OpenSubKey(Store + cap))
                        {
                            if (k == null) continue;
                            foreach (var name in k.GetSubKeyNames())
                            {
                                if (name == "NonPackaged")
                                {
                                    using (var np = k.OpenSubKey(name))
                                        if (np != null) foreach (var n in np.GetSubKeyNames()) using (var e = np.OpenSubKey(n)) Add(l, e, cap, n, false);
                                }
                                else using (var e = k.OpenSubKey(name)) Add(l, e, cap, name, true);
                            }
                        }
                    }
                    catch (Exception ex) { Util.Log("Privacy (" + cap + "): " + ex.Message); }
            // The same app can be in both hives: keep the newest.
            return l.GroupBy(u => u.Capability + "|" + (u.Path ?? u.App).ToLowerInvariant())
                    .Select(g => g.OrderByDescending(u => u.InUse).ThenByDescending(u => u.Last ?? DateTime.MinValue).First())
                    .OrderByDescending(u => u.InUse).ThenByDescending(u => u.Last ?? DateTime.MinValue).ToList();
        }

        static void Add(List<DeviceUse> l, RegistryKey e, string cap, string name, bool packaged)
        {
            if (e == null) return;
            var start = Time(e.GetValue("LastUsedTimeStart"));
            if (!start.HasValue) return;    // allowed but never used: nothing to tell
            var u = new DeviceUse { Capability = cap, Start = start, Stop = Time(e.GetValue("LastUsedTimeStop")), Allowed = Convert.ToString(e.GetValue("Value")) };
            if (packaged) u.App = PackageName(name);
            else { u.Path = name.Replace('#', '\\'); u.App = FileName(u.Path); }
            l.Add(u);
        }

        static DateTime? Time(object v)
        {
            long t = v is long ? (long)v : v is int ? (int)v : 0;
            if (t <= 0) return null;
            try { return DateTime.FromFileTimeUtc(t).ToLocalTime(); } catch { return null; }
        }

        // "Microsoft.WindowsCamera_8wekyb3d8bbwe" → "Windows Camera"; "5319275A.WhatsAppDesktop_cv1g1gvanyjgm" → "WhatsApp Desktop".
        public static string PackageName(string family)
        {
            // A few of Windows' own apps have code names instead of their names.
            string low = (family ?? "").ToLowerInvariant();
            if (low.StartsWith("windows.immersivecontrolpanel")) return L.T("Settings");
            if (low.StartsWith("microsoft.549981c3f5f10")) return "Cortana";
            if (low.StartsWith("msteams") || low.StartsWith("microsoftteams")) return "Microsoft Teams";
            string n = family;
            int us = n.LastIndexOf('_'); if (us > 0) n = n.Substring(0, us);
            int dot = n.LastIndexOf('.'); if (dot >= 0 && dot < n.Length - 1) n = n.Substring(dot + 1);
            n = Regex.Replace(n, @"(?<=[a-z0-9])(?=[A-Z][a-z])|(?<=[a-z])(?=[A-Z])", " ");
            n = Regex.Replace(n, @"\bWhats App\b", "WhatsApp");
            return n.Trim();
        }

        static string FileName(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    var v = FileVersionInfo.GetVersionInfo(path);
                    string d = (v.FileDescription ?? "").Trim();
                    if (d.Length > 2 && d.Length < 60) return d;
                    if ((v.ProductName ?? "").Trim().Length > 2) return v.ProductName.Trim();
                }
            }
            catch { }
            return System.IO.Path.GetFileNameWithoutExtension(path);
        }

        public static string Settings(string cap) { return cap == "webcam" ? "ms-settings:privacy-webcam" : cap == "microphone" ? "ms-settings:privacy-microphone" : "ms-settings:privacy-location"; }

        // "In use now", "Today 14:05", "Yesterday", "3 Dec 2026"
        public static string When(DeviceUse u, DateTime now)
        {
            if (u.InUse) return L.T("In use now");
            var t = u.Last.Value;
            if (t.Date == now.Date) return L.F("Today {0}", t.ToString("HH:mm", CultureInfo.InvariantCulture));
            if (t.Date == now.Date.AddDays(-1)) return L.F("Yesterday {0}", t.ToString("HH:mm", CultureInfo.InvariantCulture));
            return t.ToString("d MMM yyyy", L.Culture);
        }
    }
}
