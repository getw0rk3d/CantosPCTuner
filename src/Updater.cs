using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace PCTuner
{
    // Checks GitHub for a newer release and replaces this copy of the program with it.
    static class Updater
    {
        public const string Repo = "getw0rk3d/CantosPCTuner";
        public static readonly Version Current = typeof(Updater).Assembly.GetName().Version;
        public static string CurrentText { get { return Current.Major + "." + Current.Minor + "." + Current.Build; } }

        public class Release { public Version Version; public string Tag, ZipUrl, Notes, Sha256, Page; }

        static string Get(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var rq = (HttpWebRequest)WebRequest.Create(url);
            rq.UserAgent = "CantosPCTuner/" + CurrentText; rq.Accept = "application/vnd.github+json"; rq.Timeout = 15000;
            using (var rs = rq.GetResponse())
            using (var sr = new StreamReader(rs.GetResponseStream()))
                return sr.ReadToEnd();
        }

        // The newest release, or null without internet.
        public static Release Latest()
        {
            if (!Net.Online()) return null;
            var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(Get("https://api.github.com/repos/" + Repo + "/releases/latest"));
            string tag = d.ContainsKey("tag_name") ? d["tag_name"] as string : null;
            Version v;
            if (tag == null || !Version.TryParse(tag.TrimStart('v', 'V'), out v)) return null;
            var r = new Release { Version = v, Tag = tag, Notes = d.ContainsKey("body") ? d["body"] as string : "", Page = d.ContainsKey("html_url") ? d["html_url"] as string : null };
            var assets = d.ContainsKey("assets") ? d["assets"] as IEnumerable : null;
            if (assets != null)
                foreach (var a in assets.OfType<Dictionary<string, object>>())
                    if (string.Equals(a["name"] as string, "CantosPCTuner.zip", StringComparison.OrdinalIgnoreCase)) r.ZipUrl = a["browser_download_url"] as string;
            var m = Regex.Match(r.Notes ?? "", @"\b([0-9A-Fa-f]{64})\b");
            if (m.Success) r.Sha256 = m.Groups[1].Value.ToUpperInvariant();
            return r;
        }

        public static bool IsNewer(Release r)
        {
            if (r == null) return false;
            var a = new Version(r.Version.Major, r.Version.Minor, Math.Max(0, r.Version.Build));
            var b = new Version(Current.Major, Current.Minor, Math.Max(0, Current.Build));
            return a > b;
        }

        // winget starts the program through a link in a folder of its own. Reports, the Offline folder and updates belong
        // beside the real file: its path, or null when this is the real one.
        internal static string Real(string exe)
        {
            try { if ((File.GetAttributes(exe) & FileAttributes.ReparsePoint) == 0) return null; string to = Final(exe); return to == null || string.Equals(to, exe, StringComparison.OrdinalIgnoreCase) || !File.Exists(to) ? null : to; }
            catch (Exception ex) { Util.Log("The link to the program can't be read: " + ex.Message); return null; }
        }

        internal static string Final(string path)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                var b = new System.Text.StringBuilder(2048); uint n = GetFinalPathNameByHandleW(f.SafeFileHandle, b, 2048, 0);
                string s = n == 0 || n >= 2048 ? null : b.ToString(); return s == null || s.StartsWith(@"\\?\UNC\") ? null : s.StartsWith(@"\\?\") ? s.Substring(4) : s;
            }
        }
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        static extern uint GetFinalPathNameByHandleW(Microsoft.Win32.SafeHandles.SafeFileHandle h, System.Text.StringBuilder path, uint size, uint flags);

        // A copy that winget installed is updated by winget too: it refuses to touch a file that something else changed.
        internal static bool FromWinget(string exe) { return exe.IndexOf(@"\WinGet\Packages\", StringComparison.OrdinalIgnoreCase) >= 0; }
        internal const string WingetLine = "winget upgrade --id getw0rk3d.CantosPCTuner -e";

        // Downloads the release and swaps this program's file for the new one. Returns null or an error.
        public static string Install(Release r)
        {
            if (r.ZipUrl == null) return "The release has no CantosPCTuner.zip.";
            string exe = Application.ExecutablePath, dir = Path.GetDirectoryName(exe);
            string tmp = Path.Combine(Path.GetTempPath(), "CantosPCTuner-update-" + DateTime.Now.Ticks);
            Directory.CreateDirectory(tmp);
            try
            {
                string zip = Path.Combine(tmp, "CantosPCTuner.zip");
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                using (var wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "CantosPCTuner/" + CurrentText);
                    wc.DownloadFile(r.ZipUrl, zip);
                }
                if (r.Sha256 != null)
                {
                    string got;
                    using (var s = File.OpenRead(zip)) using (var h = SHA256.Create()) got = BitConverter.ToString(h.ComputeHash(s)).Replace("-", "");
                    if (got != r.Sha256) return "The download doesn't match the release's checksum. Try again later.";
                }
                string fresh = Path.Combine(tmp, "CantosPCTuner.exe"), readme = Path.Combine(tmp, "README.md");
                using (var z = ZipFile.OpenRead(zip))
                {
                    var e = z.Entries.FirstOrDefault(x => x.Name.Equals("CantosPCTuner.exe", StringComparison.OrdinalIgnoreCase));
                    if (e == null) return "The download has no CantosPCTuner.exe.";
                    e.ExtractToFile(fresh, true);
                    var rm = z.Entries.FirstOrDefault(x => x.Name.Equals("README.md", StringComparison.OrdinalIgnoreCase));
                    if (rm != null) rm.ExtractToFile(readme, true);
                }
                // A running program can be renamed but not overwritten: move this one aside, put the new one in its place.
                string old = exe + ".old";
                try { if (File.Exists(old)) File.Delete(old); } catch { }
                try { File.Move(exe, old); }
                catch (Exception ex) { return L.F("Can't replace the program in {0} ({1}). Download the new version from GitHub instead.", dir, ex.Message); }
                try { File.Copy(fresh, exe, true); }
                catch (Exception ex) { try { File.Move(old, exe); } catch { } return ex.Message; }
                try { if (File.Exists(readme)) File.Copy(readme, Path.Combine(dir, "README.md"), true); } catch { }
                History.Add("Cantos PC Tuner", L.F("Updated from {0} to {1}", CurrentText, r.Tag), exe, "", "", "Older versions are on the GitHub Releases page.");
                return null;
            }
            catch (Exception ex) { return ex.Message; }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }

        // Removes the copy left over from the last update (it was still running then).
        public static void CleanupOld()
        {
            string old = Application.ExecutablePath + ".old";
            if (!File.Exists(old)) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                for (int i = 0; i < 10; i++)
                {
                    try { File.Delete(old); return; } catch { Thread.Sleep(1000); }
                }
            });
        }
    }
}
