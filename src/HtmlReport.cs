using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace PCTuner
{
    // A one-file HTML report of the last scan: easy to keep, print or send to whoever helps you with the PC.
    static class HtmlReport
    {
        static string H(object s) { return WebUtility.HtmlEncode(s == null ? "" : s.ToString()); }

        static string SevClass(Sev s) { return s == Sev.Bad ? "bad" : s == Sev.Warn ? "warn" : s == Sev.Info ? "info" : "good"; }
        static string SevWord(Sev s) { return s == Sev.Bad ? "Needs fixing" : s == Sev.Warn ? "Look at" : s == Sev.Info ? "Note" : "OK"; }

        // The start of a page of our own: this report and "Before and after".
        internal static string Head(string title)
        {
            var sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html lang=\"" + (L.Es ? "es" : "en") + "\"><head><meta charset=\"utf-8\"><title>").Append(H(title)).Append("</title><style>")
              .Append("body{font:14px/1.45 'Segoe UI',system-ui,sans-serif;color:#1b1d23;background:#f4f5f8;margin:0;padding:28px}")
              .Append("main{max-width:1100px;margin:auto}h1{font-size:24px;margin:0 0 4px}h2{font-size:17px;margin:28px 0 8px}")
              .Append(".sub{color:#5c6270}.card{background:#fff;border:1px solid #dfe2e8;border-radius:10px;padding:14px 18px;margin:10px 0}")
              .Append(".grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(220px,1fr));gap:10px}.k{color:#5c6270;font-size:12px}.v{font-weight:600}")
              .Append("table{border-collapse:collapse;width:100%;background:#fff;border:1px solid #dfe2e8;border-radius:10px;overflow:hidden}")
              .Append("th,td{text-align:left;padding:7px 10px;border-bottom:1px solid #eceef2;vertical-align:top}th{background:#f0f2f6;font-weight:600;font-size:13px}")
              .Append(".tag{display:inline-block;border-radius:10px;padding:1px 8px;font-size:12px;font-weight:600;white-space:nowrap}")
              .Append(".bad{background:#fde3e3;color:#b01c1c}.warn{background:#fdf0dc;color:#8a4e00}.info{background:#e1edfd;color:#0b5bb5}.good{background:#dff5e7;color:#0e7a3c}")
              .Append(".score{font-size:40px;font-weight:700}@media print{body{background:#fff;padding:0}.card,table{break-inside:avoid}}")
              .Append("</style></head><body><main>");
            return sb.ToString();
        }

        // In "Reports" beside the program, or in Documents when that can't be written to. Returns where it is.
        internal static string Keep(string html, string name)
        {
            string dir = Path.Combine(OfflineKit.ExeDir, "Reports"), path = null;
            try { Directory.CreateDirectory(dir); path = Path.Combine(dir, name); File.WriteAllText(path, html, new UTF8Encoding(false)); }
            catch
            {
                dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Cantos PC Tuner reports");
                Directory.CreateDirectory(dir); path = Path.Combine(dir, name);
                File.WriteAllText(path, html, new UTF8Encoding(false));
            }
            return path;
        }

        public static string Build(List<Finding> findings, ScanState st, int score)
        {
            var sb = new StringBuilder();
            string os = "", cpu = "", ram = "", board = "";
            try
            {
                var o = Util.Wmi("SELECT Caption, BuildNumber, TotalVisibleMemorySize FROM Win32_OperatingSystem").FirstOrDefault();
                if (o != null) { os = Util.Prop(o, "Caption") + " (build " + Util.Prop(o, "BuildNumber") + ")"; ram = (Convert.ToDouble(o["TotalVisibleMemorySize"] ?? 0) / 1048576).ToString("0") + " GB"; }
                var c = Util.Wmi("SELECT Name FROM Win32_Processor").FirstOrDefault();
                if (c != null) cpu = Util.Prop(c, "Name").Trim();
                var b = Util.Wmi("SELECT Manufacturer, Product FROM Win32_BaseBoard").FirstOrDefault();
                if (b != null) board = (Util.Prop(b, "Manufacturer") + " " + Util.Prop(b, "Product")).Trim();
            }
            catch { }
            var boot = Health.LastBoot();

            sb.Append(Head(L.T("PC report:") + " " + Environment.MachineName));

            sb.Append("<h1>").Append(Tx("PC report:")).Append(" ").Append(H(Environment.MachineName)).Append("</h1><div class=\"sub\">")
              .Append(H(L.F("Made by Cantos PC Tuner {0} on {1}", Updater.CurrentText, DateTime.Now.ToString("f", L.Culture)))).Append(Util.IsAdmin ? "" : " " + Tx("(not as administrator: some checks were skipped)")).Append("</div>");

            sb.Append("<div class=\"card grid\">");
            sb.Append("<div><div class=\"k\">" + Tx("Health score") + "</div><div class=\"score\">").Append(score).Append("</div><div class=\"v\">").Append(Tx(Fixes.ScoreWord(score))).Append("</div></div>");
            Kv(sb, "Windows", os); Kv(sb, "Processor", cpu); Kv(sb, "Memory", ram); Kv(sb, "Motherboard", board);
            if (boot != null) Kv(sb, "Last start-up", L.F("{0} s (desktop after {1} s)", (boot.Item1 / 1000), (boot.Item2 / 1000)));
            try
            {
                foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
                    Kv(sb, L.F("Drive {0}", d.Name.TrimEnd('\\')), L.F("{0} free of {1}", Util.Size(d.TotalFreeSpace), Util.Size(d.TotalSize)));
            }
            catch { }
            sb.Append("</div>");

            sb.Append("<h2>" + Tx("Findings") + "</h2><table><tr><th></th><th>" + Tx("Area") + "</th><th>" + Tx("Finding") + "</th><th>" + Tx("Details") + "</th></tr>");
            var counted = new HashSet<Finding>(Ignored.Left(findings));
            foreach (var f in findings.OrderBy(f => !counted.Contains(f)).ThenByDescending(f => (int)f.Sev).ThenBy(f => f.Area))
                sb.Append("<tr><td><span class=\"tag ").Append(counted.Contains(f) ? SevClass(f.Sev) : "").Append("\">").Append(Tx(counted.Contains(f) ? SevWord(f.Sev) : "Ignored")).Append("</span></td><td>").Append(Tx(f.Area))
                  .Append("</td><td>").Append(Tx(f.Title)).Append("</td><td>").Append(Tx(f.Detail)).Append("</td></tr>");
            sb.Append("</table>");

            if (st.Keys != null && st.Keys.Count > 0)
            {
                sb.Append("<h2>" + Tx("Main drivers and firmware") + "</h2><table><tr><th></th><th>" + Tx("Component") + "</th><th>" + Tx("Device") + "</th><th>" + Tx("Version") + "</th><th>" + Tx("Date") + "</th><th>" + Tx("What to do") + "</th></tr>");
                foreach (var k in st.Keys)
                    sb.Append("<tr><td><span class=\"tag ").Append(SevClass(k.Sev)).Append("\">").Append(Tx(SevWord(k.Sev))).Append("</span></td><td>").Append(Tx(k.Kind)).Append("</td><td>").Append(H(k.Name))
                      .Append("</td><td>").Append(H(k.Version)).Append("</td><td>").Append(k.Date.HasValue ? k.Date.Value.ToString("yyyy-MM-dd") : "").Append("</td><td>").Append(Tx(k.Advice)).Append("</td></tr>");
                sb.Append("</table>");
            }
            if (st.Devices != null && st.Devices.Count > 0)
            {
                sb.Append("<h2>" + Tx("Devices with a problem") + "</h2><table><tr><th>" + Tx("Device") + "</th><th>" + Tx("Problem") + "</th><th>" + Tx("Hardware ID") + "</th></tr>");
                foreach (var d in st.Devices) sb.Append("<tr><td>").Append(H(d.Name)).Append("</td><td>").Append(Tx(d.Problem)).Append("</td><td>").Append(H(d.HardwareId)).Append("</td></tr>");
                sb.Append("</table>");
            }
            if (st.Updates != null && st.Updates.Count > 0)
            {
                sb.Append("<h2>" + Tx("App updates") + "</h2><table><tr><th>" + Tx("App") + "</th><th>" + Tx("Installed") + "</th><th>" + Tx("Available") + "</th></tr>");
                foreach (var u in st.Updates) sb.Append("<tr><td>").Append(H(u.Name)).Append("</td><td>").Append(H(u.Version)).Append("</td><td>").Append(H(u.Available)).Append("</td></tr>");
                sb.Append("</table>");
            }
            if (st.Runtimes != null)
            {
                var miss = st.Runtimes.Where(r => !r.Installed).ToList();
                if (miss.Count > 0)
                {
                    sb.Append("<h2>" + Tx("Runtimes not installed") + "</h2><table><tr><th>" + Tx("Component") + "</th><th>" + Tx("Why") + "</th></tr>");
                    foreach (var r in miss) sb.Append("<tr><td>").Append(H(r.Name)).Append(r.Important ? " <span class=\"tag warn\">" + Tx("important") + "</span>" : "").Append("</td><td>").Append(Tx(r.Why)).Append("</td></tr>");
                    sb.Append("</table>");
                }
            }
            if (st.Startup != null && st.Startup.Count > 0)
            {
                sb.Append("<h2>" + Tx("Start-up apps") + "</h2><table><tr><th>" + Tx("App") + "</th><th>" + Tx("Publisher") + "</th><th>" + Tx("On") + "</th></tr>");
                foreach (var i in st.Startup.OrderByDescending(i => i.Enabled)) sb.Append("<tr><td>").Append(H(i.Name)).Append("</td><td>").Append(H(i.Publisher)).Append("</td><td>").Append(Tx(i.Enabled ? "Yes" : "No")).Append("</td></tr>");
                sb.Append("</table>");
            }
            if (st.Targets != null)
            {
                var j = st.Targets.Where(t => t.Bytes > 10L * 1024 * 1024).OrderByDescending(t => t.Bytes).ToList();
                if (j.Count > 0)
                {
                    sb.Append("<h2>" + Tx("Junk found") + "</h2><table><tr><th>" + Tx("What") + "</th><th>" + Tx("Size") + "</th><th>" + Tx("Cleaned by default") + "</th></tr>");
                    foreach (var t in j) sb.Append("<tr><td>").Append(H(L.T(t.Group) + " — " + L.T(t.Name))).Append("</td><td>").Append(H(Util.Size(t.Bytes))).Append("</td><td>").Append(Tx(t.DefaultOn ? "Yes" : "No")).Append("</td></tr>");
                    sb.Append("</table>");
                }
            }
            var hist = History.Load().Take(25).ToList();
            if (hist.Count > 0)
            {
                sb.Append("<h2>" + Tx("Recent changes made with Cantos PC Tuner") + "</h2><table><tr><th>" + Tx("When") + "</th><th>" + Tx("Change") + "</th><th>" + Tx("Details") + "</th></tr>");
                foreach (var h in hist) sb.Append("<tr><td>").Append(H(h.When.ToString("g", L.Culture))).Append("</td><td>").Append(Tx(h.Title)).Append(h.Undone ? " <span class=\"tag info\">" + Tx("undone") + "</span>" : "").Append("</td><td>").Append(Tx(h.Detail)).Append("</td></tr>");
                sb.Append("</table>");
            }
            try { sb.Append(Peer.Now(MyParts.With(ThisPc.Read())).Block()); } catch (Exception ex) { Util.Log("Report: " + ex.Message); }   // for "Compare with a saved report" on another PC
            sb.Append("</main></body></html>");
            return sb.ToString();
        }

        static string Tx(string s) { return H(L.T(s)); }

        static void Kv(StringBuilder sb, string k, string v)
        {
            if (string.IsNullOrWhiteSpace(v)) return;
            sb.Append("<div><div class=\"k\">").Append(Tx(k)).Append("</div><div class=\"v\">").Append(H(v)).Append("</div></div>");
        }
    }
}
