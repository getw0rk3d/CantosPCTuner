using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace PCTuner
{
    // Is there a working internet connection? Uses the same test page Windows uses. Cached for 30 s.
    static class Net
    {
        static readonly object gate = new object();
        static DateTime at = DateTime.MinValue;
        static bool last;

        public static string NoInternet { get { return L.T("No internet connection"); } }

        public static bool Online()
        {
            // Test aid: set CANTOSPCTUNER_OFFLINE=1 to act as if there's no internet.
            if (Environment.GetEnvironmentVariable("CANTOSPCTUNER_OFFLINE") == "1") return false;
            lock (gate)
            {
                if ((DateTime.UtcNow - at).TotalSeconds < 30) return last;
                last = Probe();
                at = DateTime.UtcNow;
                return last;
            }
        }

        static bool Probe()
        {
            try
            {
                if (!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable()) return false;
                var rq = (HttpWebRequest)WebRequest.Create("http://www.msftconnecttest.com/connecttest.txt");
                rq.Timeout = 6000; rq.ReadWriteTimeout = 6000; rq.UserAgent = "CantosPCTuner";
                using (var rs = (HttpWebResponse)rq.GetResponse())
                using (var sr = new StreamReader(rs.GetResponseStream()))
                    return sr.ReadToEnd().StartsWith("Microsoft Connect Test");
            }
            catch { return false; }
        }
    }

    // Installers saved next to the program (for example on a flash drive), so runtimes can be
    // installed on PCs without internet. Layout:  <program folder>\Offline\Runtimes\<id>\<installer>
    static class OfflineKit
    {
        public static readonly string ExeDir = Path.GetDirectoryName(Application.ExecutablePath);
        public static string Root { get { return Path.Combine(ExeDir, "Offline"); } }
        public static string RuntimesDir { get { return Path.Combine(Root, "Runtimes"); } }
        public static string NetFx3Dir { get { return Path.Combine(Root, "NetFx3"); } }
        public static string DriversDir { get { return Path.Combine(Root, "Drivers"); } }

        // The full (offline) DirectX June 2010 redistributable from Microsoft.
        const string DirectXUrl = "https://download.microsoft.com/download/8/4/A/84A35BF1-DAFE-4AE8-82AF-AD2AE20B6B14/directx_Jun2010_redist.exe";

        static bool? winget;
        public static bool HasWinget { get { if (!winget.HasValue) winget = Winget.Available(); return winget.Value; } }

        public static bool CanSave(RuntimeComponent r) { return r.Special != "netfx3"; }

        static string Folder(RuntimeComponent r, string root = null)
        {
            return Path.Combine(root ?? RuntimesDir, Regex.Replace(r.Special ?? r.WingetId ?? r.Name, @"[^\w.\-+]", "_"));
        }

        // The saved installer for this component (or, for .NET 3.5, the folder with its files), or null.
        public static string Saved(RuntimeComponent r, string root = null)
        {
            try
            {
                if (r.Special == "netfx3")
                {
                    if (!Directory.Exists(NetFx3Dir)) return null;
                    var cab = Directory.GetFiles(NetFx3Dir, "*netfx3*.cab", SearchOption.AllDirectories).FirstOrDefault();
                    return cab != null ? Path.GetDirectoryName(cab) : null;
                }
                string d = Folder(r, root);
                if (!Directory.Exists(d)) return null;
                return Directory.GetFiles(d)
                    .Where(f => f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault();
            }
            catch { return null; }
        }

        // Can we write next to the program? (Not when it runs from a read-only place.)
        public static string CheckWritable()
        {
            try
            {
                Directory.CreateDirectory(RuntimesDir);
                string t = Path.Combine(RuntimesDir, ".write-test");
                File.WriteAllText(t, "ok");
                File.Delete(t);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        // ---- Saving installers (on a PC with internet) ----

        public static int Save(RuntimeComponent r, Action<string, bool> line, CancellationToken ct, string root = null)
        {
            string d = Folder(r, root), tmp = d + ".download";
            try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
            Directory.CreateDirectory(tmp);
            int code;
            if (r.Special == "directx")
                code = DownloadFile(DirectXUrl, Path.Combine(tmp, "directx_Jun2010_redist.exe"), line, ct);
            else
            {
                code = Util.RunStream("winget.exe", "download --id \"" + r.WingetId + "\" -e -s winget -d \"" + tmp + "\" --accept-package-agreements --accept-source-agreements --disable-interactivity",
                                      new UTF8Encoding(false), line, ct);
                var yaml = Directory.GetFiles(tmp, "*.yaml").FirstOrDefault();
                if (code == 0) File.WriteAllText(Path.Combine(tmp, "switches.txt"), yaml != null ? SwitchesFromManifest(File.ReadAllLines(yaml)) : "");
            }
            if (code == 0 && Directory.GetFiles(tmp).Any(f => f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)))
            {
                // Replace the old copy only once the new one is complete.
                if (Directory.Exists(d)) Directory.Delete(d, true);
                Directory.Move(tmp, d);
                return 0;
            }
            try { Directory.Delete(tmp, true); } catch { }
            return code == 0 ? -5 : code;
        }

        static int DownloadFile(string url, string path, Action<string, bool> line, CancellationToken ct)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                line(L.F("Downloading {0}", url), false);
                var rq = (HttpWebRequest)WebRequest.Create(url);
                rq.UserAgent = "CantosPCTuner"; rq.Timeout = 30000; rq.ReadWriteTimeout = 60000;
                using (var rs = (HttpWebResponse)rq.GetResponse())
                using (var src = rs.GetResponseStream())
                using (var dst = File.Create(path))
                {
                    long total = rs.ContentLength, got = 0;
                    var buf = new byte[1 << 16];
                    int n, lastPct = -1;
                    while ((n = src.Read(buf, 0, buf.Length)) > 0)
                    {
                        if (ct.IsCancellationRequested) return -1;
                        dst.Write(buf, 0, n);
                        got += n;
                        int pct = total > 0 ? (int)(got * 100 / total) : -1;
                        if (pct != lastPct) { lastPct = pct; line("  " + Util.Size(got) + (total > 0 ? L.F(" of {0}  ({1}%)", Util.Size(total), pct) : ""), true); }
                    }
                }
                line(L.F("Saved {0}", Path.GetFileName(path)), false);
                return 0;
            }
            catch (Exception ex) { line(L.F("✗ Download failed: {0}", ex.Message), false); return -1; }
        }

        // The quiet-install switches winget would use, read from the manifest saved next to the installer.
        static string SwitchesFromManifest(string[] lines)
        {
            string type = null, silent = null, custom = null;
            foreach (var l in lines)
            {
                var m = Regex.Match(l, @"^(?:- )?\s{0,2}InstallerType:\s*(\S+)");
                if (m.Success && type == null) type = m.Groups[1].Value.ToLowerInvariant();
                m = Regex.Match(l, @"^\s{2,6}Silent:\s*(.+)$");
                if (m.Success && silent == null) silent = Unquote(m.Groups[1].Value);
                m = Regex.Match(l, @"^\s{2,6}Custom:\s*(.+)$");
                if (m.Success && custom == null) custom = Unquote(m.Groups[1].Value);
            }
            string s = silent;
            if (s == null)
            {
                switch (type)
                {
                    case "burn": case "wix": s = "/quiet /norestart"; break;
                    case "inno": s = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART"; break;
                    case "nullsoft": s = "/S"; break;
                    default: s = ""; break;
                }
            }
            return (s + (custom != null ? " " + custom : "")).Trim();
        }

        static string Unquote(string v)
        {
            v = v.Trim();
            if (v.Length >= 2 && v[0] == '\'' && v[v.Length - 1] == '\'') return v.Substring(1, v.Length - 2).Replace("''", "'");
            if (v.Length >= 2 && v[0] == '"' && v[v.Length - 1] == '"') return v.Substring(1, v.Length - 2).Replace("\\\"", "\"").Replace("\\\\", "\\");
            return v;
        }

        // ---- Installing (works with or without internet) ----

        public static bool Success(int code) { return code == 0 || code == 3010 || code == 1641 || code == 1638; }

        public static int Install(RuntimeComponent r, string file, Action<string, bool> line, CancellationToken ct)
        {
            if (r.Special == "netfx3")
            {
                line(L.F("Installing .NET 3.5 from {0}", file), false);
                return Util.RunStream(Util.Sys("dism.exe"), "/Online /Enable-Feature /FeatureName:NetFx3 /All /LimitAccess /Source:\"" + file + "\" /NoRestart", null, line, ct);
            }
            string why;
            if (!SignedByMicrosoft(file, out why)) { line(L.F("✗ Not installed. {0} {1}.", Path.GetFileName(file), why), false); return -3; }
            if (r.Special == "directx")
            {
                string tmp = Path.Combine(Util.IsAdmin ? Path.Combine(Util.W, "Temp") : Path.GetTempPath(), "CantosPCTuner-dx-" + DateTime.Now.Ticks);
                Directory.CreateDirectory(tmp);
                try
                {
                    line("Unpacking DirectX…", false);
                    var x = Util.Run(file, "/Q /T:\"" + tmp + "\"", 600000);
                    string setup = Path.Combine(tmp, "DXSETUP.exe");
                    if (!File.Exists(setup)) { line(L.F("✗ Couldn't unpack the DirectX installer (code {0}).", x.Code), false); return x.Code == 0 ? -4 : x.Code; }
                    line("Installing DirectX (a minute or two)…", false);
                    return Util.Run(setup, "/silent", 900000).Code;
                }
                finally { try { Directory.Delete(tmp, true); } catch { } }
            }
            if (file.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
                return Util.RunStream(Util.Sys("msiexec.exe"), "/i \"" + file + "\" /qn /norestart", null, line, ct);
            string sw = "";
            try { string p = Path.Combine(Path.GetDirectoryName(file), "switches.txt"); if (File.Exists(p)) sw = File.ReadAllText(p).Trim(); } catch { }
            line(L.F("Running {0}{1}", Path.GetFileName(file), (sw.Length > 0 ? " " + sw : "")), false);
            return Util.Run(file, sw, 1800000).Code;
        }

        // ---- Signature check: only Microsoft-signed installers are run (works without internet) ----

        public static bool SignedByMicrosoft(string file, out string why)
        {
            int rc = Verify(file);
            if (rc != 0) { why = L.F("has no valid digital signature (0x{0})", rc.ToString("X8")); return false; }
            string subject = "";
            try { subject = X509Certificate.CreateFromSignedFile(file).Subject; } catch { }
            if (subject.IndexOf("O=Microsoft Corporation", StringComparison.OrdinalIgnoreCase) < 0) { why = "isn't signed by Microsoft"; return false; }
            why = "";
            return true;
        }

        // Any valid signature (any maker). Offline, no revocation check.
        public static bool HasValidSignature(string file) { try { return Verify(file) == 0; } catch { return false; } }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WintrustFileInfo { public uint cbStruct; public string pcwszFilePath; public IntPtr hFile; public IntPtr pgKnownSubject; }

        [StructLayout(LayoutKind.Sequential)]
        struct WintrustData
        {
            public uint cbStruct; public IntPtr pPolicyCallbackData; public IntPtr pSIPClientData;
            public uint dwUIChoice; public uint fdwRevocationChecks; public uint dwUnionChoice; public IntPtr pFile;
            public uint dwStateAction; public IntPtr hWVTStateData; public IntPtr pwszURLReference;
            public uint dwProvFlags; public uint dwUIContext; public IntPtr pSignatureSettings;
        }

        [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
        static extern int WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid action, ref WintrustData data);

        static int Verify(string file)
        {
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2
            var fi = new WintrustFileInfo { cbStruct = (uint)Marshal.SizeOf(typeof(WintrustFileInfo)), pcwszFilePath = file };
            IntPtr pfi = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WintrustFileInfo)));
            try
            {
                Marshal.StructureToPtr(fi, pfi, false);
                var d = new WintrustData
                {
                    cbStruct = (uint)Marshal.SizeOf(typeof(WintrustData)),
                    dwUIChoice = 2,              // no UI
                    fdwRevocationChecks = 0,     // no revocation check, so it works offline
                    dwUnionChoice = 1,           // a file
                    pFile = pfi,
                    dwStateAction = 1,           // verify
                    dwProvFlags = 0x10 | 0x1000  // no revocation, cache-only URL retrieval
                };
                int rc = WinVerifyTrust(IntPtr.Zero, action, ref d);
                d.dwStateAction = 2;             // close
                WinVerifyTrust(IntPtr.Zero, action, ref d);
                return rc;
            }
            finally
            {
                Marshal.DestroyStructure(pfi, typeof(WintrustFileInfo));
                Marshal.FreeHGlobal(pfi);
            }
        }
    }
}
