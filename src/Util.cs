using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCTuner
{
    enum Sev { Good = 0, Info = 1, Warn = 2, Bad = 3 }

    class Finding
    {
        public Sev Sev;
        public string Area, Title, Detail, Page;
        public string Item;           // the program, device, drive or setting it's about: Open selects that row on the page
        public string Fix, FixText;   // a one-click fix the Overview can run (see OverviewPage.DoFix)
        public bool AlwaysAlert;      // the weekly check says it every week (protection turned off), not just when new
        public Finding(Sev sev, string area, string title, string detail, string page)
        {
            Sev = sev; Area = area; Title = title; Detail = detail ?? ""; Page = page;
        }
        public Finding WithFix(string fix, string text) { Fix = fix; FixText = text; return this; }
        public Finding Always() { AlwaysAlert = true; return this; }
        public Finding About(string item) { Item = item; return this; }
    }

    class ProcResult
    {
        public int Code;
        public string Out = "", Err = "";
        public bool TimedOut;
    }

    // A byte count that sorts as a number and shows as "1.2 GB".
    class Sz : IComparable
    {
        public readonly long V;
        public Sz(long v) { V = v; }
        public int CompareTo(object o) { var s = o as Sz; return s == null ? 1 : V.CompareTo(s.V); }
        public override string ToString() { return V < 0 ? "—" : Util.Size(V); }
    }

    // Bytes per second, shown like Task Manager's Disk column ("0 MB/s", "0.1 MB/s", "12.4 MB/s"); sorts by the number.
    class Rate : IComparable
    {
        public readonly double V;
        public Rate(double v) { V = v; }
        public int CompareTo(object o) { var r = o as Rate; return r == null ? 1 : V.CompareTo(r.V); }
        public override string ToString()
        {
            double mb = V / 1048576;
            return L.F("{0} MB/s", V <= 0 ? "0" : mb < 0.1 ? (0.1).ToString("0.0", L.Culture) : mb.ToString(mb < 100 ? "0.0" : "0", L.Culture));
        }
    }

    // A grid cell that shows text but sorts by a number (start-up impact: High > Medium > Low).
    class Rank : IComparable
    {
        public readonly int V; readonly string text;
        public Rank(int v, string t) { V = v; text = t; }
        public int CompareTo(object o) { var r = o as Rank; return r == null ? 1 : V.CompareTo(r.V); }
        public override string ToString() { return text; }
    }

    static class Util
    {
        public static readonly bool IsAdmin = CheckAdmin();
        public static readonly string L = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        public static readonly string R = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        public static readonly string U = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        public static readonly string W = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        public static readonly string PD = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        public static readonly string PF = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        public static readonly string PF86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        // CANTOSPCTUNER_DATA moves history, backups and logs elsewhere (used by --selftest).
        public static readonly string AppDir = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CANTOSPCTUNER_DATA")) ? Environment.GetEnvironmentVariable("CANTOSPCTUNER_DATA") : Path.Combine(L, "CantosPCTuner");
        public static readonly string LogFile = Path.Combine(AppDir, "actions.log");
        static readonly object logLock = new object();

        static bool CheckAdmin()
        {
            try { using (var id = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator); }
            catch { return false; }
        }

        public static void Log(string msg)
        {
            try
            {
                lock (logLock)
                {
                    Directory.CreateDirectory(AppDir);
                    File.AppendAllText(LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine);
                }
            }
            catch { }
        }

        public static string Size(long b)
        {
            if (b < 0) return "?";
            if (b < 1024) return b + " B";
            double v = b; string[] u = { "KB", "MB", "GB", "TB" }; int i = -1;
            do { v /= 1024; i++; } while (v >= 1024 && i < u.Length - 1);
            return v.ToString(v >= 100 ? "0" : v >= 10 ? "0.0" : "0.00") + " " + u[i];
        }

        public static string Sys(string exe) { return Path.Combine(W, "System32", exe); }

        public static ProcResult Run(string file, string args, int timeoutMs = 120000, Encoding enc = null)
        {
            var r = new ProcResult();
            try
            {
                var psi = new ProcessStartInfo(file, args)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                if (enc != null) { psi.StandardOutputEncoding = enc; psi.StandardErrorEncoding = enc; }
                using (var p = Process.Start(psi))
                {
                    var o = p.StandardOutput.ReadToEndAsync();
                    var e = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(timeoutMs)) { r.TimedOut = true; try { p.Kill(); } catch { } }
                    else p.WaitForExit();
                    try { if (o.Wait(5000)) r.Out = o.Result; if (e.Wait(5000)) r.Err = e.Result; } catch { }
                    r.Code = r.TimedOut ? -1 : p.ExitCode;
                }
            }
            catch (Exception ex) { r.Code = -1; r.Err = ex.Message; }
            return r;
        }

        public static string PowerShellExe { get { return Sys(@"WindowsPowerShell\v1.0\powershell.exe"); } }

        public static string PsArgs(string script)
        {
            string full = "[Console]::OutputEncoding=[Text.Encoding]::UTF8;$ProgressPreference='SilentlyContinue';" + script;
            return "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(full));
        }

        public static ProcResult PS(string script, int timeoutMs = 120000)
        {
            var r = Run(PowerShellExe, PsArgs(script), timeoutMs, new UTF8Encoding(false));
            r.Out = r.Out.TrimStart('﻿');
            return r;
        }

        // Runs a program and hands each output line to onLine. progress=true means the
        // line was ended by a lone \r (a progress bar redrawing itself).
        public static int RunStream(string file, string args, Encoding enc, Action<string, bool> onLine, CancellationToken ct)
        {
            var psi = new ProcessStartInfo(file, args)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            if (enc != null) { psi.StandardOutputEncoding = enc; psi.StandardErrorEncoding = enc; }
            using (var p = Process.Start(psi))
            {
                var err = Task.Run(() => Pump(p.StandardError, onLine));
                using (ct.Register(() => { try { if (!p.HasExited) p.Kill(); } catch { } }))
                {
                    Pump(p.StandardOutput, onLine);
                    p.WaitForExit();
                    err.Wait(3000);
                }
                return ct.IsCancellationRequested ? -2 : p.ExitCode;
            }
        }

        static void Pump(StreamReader sr, Action<string, bool> onLine)
        {
            var buf = new char[4096];
            var sb = new StringBuilder();
            bool cr = false;
            int n;
            while ((n = sr.Read(buf, 0, buf.Length)) > 0)
            {
                for (int i = 0; i < n; i++)
                {
                    char c = buf[i];
                    if (c == '\0' || c == '﻿') continue;
                    if (c == '\r') { cr = true; continue; }
                    if (c == '\n') { onLine(sb.ToString(), false); sb.Clear(); cr = false; continue; }
                    if (cr)
                    {
                        if (sb.ToString().Trim().Length > 0) onLine(sb.ToString(), true);
                        sb.Clear(); cr = false;
                    }
                    sb.Append(c);
                }
            }
            if (sb.Length > 0) onLine(sb.ToString(), false);
        }

        // Runs an action on a short-lived STA thread (shell APIs want one).
        public static void Sta(Action a)
        {
            Exception err = null;
            var t = new Thread(() => { try { a(); } catch (Exception ex) { err = ex; } });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
            t.Join();
            if (err != null) throw err;
        }

        public static void Open(string target)
        {
            try
            {
                // Web links go through Explorer so the browser does not start as administrator.
                if (target.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                    Process.Start(Path.Combine(W, "explorer.exe"), "\"" + target + "\"");
                else
                {
                    // "perfmon.exe /rel": Windows takes the whole text as a file name, so split off the arguments.
                    string exe, args;
                    SplitCommand(target, out exe, out args);
                    var psi = args.Length > 0 && exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !File.Exists(target)
                        ? new ProcessStartInfo(exe, args) : new ProcessStartInfo(target);
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                }
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Cantos PC Tuner"); }
        }

        public static void ShowInExplorer(string path)
        {
            try
            {
                if (File.Exists(path)) Process.Start(Path.Combine(W, "explorer.exe"), "/select,\"" + path + "\"");
                else if (Directory.Exists(path)) Process.Start(Path.Combine(W, "explorer.exe"), "\"" + path + "\"");
            }
            catch { }
        }

        public static string RegStr(RegistryKey k, string name)
        {
            try { object v = k.GetValue(name); return v == null ? null : v.ToString(); }
            catch { return null; }
        }

        public static object RegVal(RegistryHive hive, RegistryView view, string path, string name)
        {
            try
            {
                using (var b = RegistryKey.OpenBaseKey(hive, view))
                using (var k = b.OpenSubKey(path))
                    return k == null ? null : k.GetValue(name);
            }
            catch { return null; }
        }

        public static bool KeyExists(RegistryHive hive, RegistryView view, string path)
        {
            try
            {
                using (var b = RegistryKey.OpenBaseKey(hive, view))
                using (var k = b.OpenSubKey(path))
                    return k != null;
            }
            catch { return false; }
        }

        public static List<ManagementBaseObject> Wmi(string query, string scope = @"root\cimv2")
        {
            var list = new List<ManagementBaseObject>();
            try
            {
                using (var s = new ManagementObjectSearcher(scope, query))
                    foreach (ManagementBaseObject o in s.Get()) list.Add(o);
            }
            catch (Exception ex) { Log("WMI failed (" + query + "): " + ex.Message); }
            return list;
        }

        public static string Prop(ManagementBaseObject o, string name)
        {
            try { object v = o[name]; return v == null ? null : v.ToString(); }
            catch { return null; }
        }

        public static DateTime? CimDate(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            try { return ManagementDateTimeConverter.ToDateTime(s); }
            catch { return null; }
        }

        public static void SplitCommand(string cmd, out string exe, out string args)
        {
            cmd = (cmd ?? "").Trim();
            if (cmd.StartsWith("\""))
            {
                int q = cmd.IndexOf('"', 1);
                if (q > 0) { exe = cmd.Substring(1, q - 1); args = cmd.Substring(q + 1).Trim(); return; }
            }
            foreach (var ext in new[] { ".exe", ".cmd", ".bat" })
            {
                int i = cmd.IndexOf(ext + " ", StringComparison.OrdinalIgnoreCase);
                if (i < 0 && cmd.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) i = cmd.Length - ext.Length;
                if (i > 0) { exe = cmd.Substring(0, i + ext.Length); args = cmd.Substring(i + ext.Length).Trim(); return; }
            }
            int sp = cmd.IndexOf(' ');
            if (sp > 0 && !File.Exists(cmd)) { exe = cmd.Substring(0, sp); args = cmd.Substring(sp + 1).Trim(); return; }
            exe = cmd; args = "";
        }

        public static string ExeFromCommand(string cmd)
        {
            if (string.IsNullOrWhiteSpace(cmd)) return null;
            string exe, args;
            SplitCommand(Environment.ExpandEnvironmentVariables(cmd), out exe, out args);
            return exe;
        }

        public static string Company(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                    return (FileVersionInfo.GetVersionInfo(path).CompanyName ?? "").Trim();
            }
            catch { }
            return "";
        }

        public static string Span(TimeSpan t)
        {
            if (t.TotalDays >= 1) return PCTuner.L.F((int)t.TotalDays == 1 ? "{0} day {1} h" : "{0} days {1} h", (int)t.TotalDays, t.Hours);
            if (t.TotalHours >= 1) return PCTuner.L.F("{0} h {1} min", (int)t.TotalHours, t.Minutes);
            return PCTuner.L.F("{0} min", Math.Max(1, (int)t.TotalMinutes));
        }

        public static string Plural(int n, string one, string many) { return PCTuner.L.Plural(n, one, many); }
    }
}
