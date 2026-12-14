using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace PCTuner
{
    class Locker
    {
        public int Pid;
        public string Name, Path, Service;
        public int Type;                  // Restart Manager: 1 window, 2 other window, 3 service, 4 Explorer, 5 console, 1000 critical
        public bool CanClose;             // an ordinary app: not Windows itself, a service or File Explorer
        public string Why;                // why it can't be closed from here
    }

    // Which programs hold a file open ("The action can't be completed because the file is open in …"),
    // through Windows' Restart Manager: the same thing installers use to ask you to close apps.
    static class Unlocker
    {
        [StructLayout(LayoutKind.Sequential)]
        struct RM_UNIQUE_PROCESS { public int dwProcessId; public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct RM_PROCESS_INFO
        {
            public RM_UNIQUE_PROCESS Process;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strAppName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string strServiceShortName;
            public int ApplicationType;
            public uint AppStatus;
            public uint TSSessionId;
            [MarshalAs(UnmanagedType.Bool)] public bool bRestartable;
        }

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        static extern int RmStartSession(out uint handle, int flags, StringBuilder key);
        [DllImport("rstrtmgr.dll")]
        static extern int RmEndSession(uint handle);
        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        static extern int RmRegisterResources(uint handle, uint nFiles, string[] files, uint nApps, RM_UNIQUE_PROCESS[] apps, uint nServices, string[] services);
        [DllImport("rstrtmgr.dll")]
        static extern int RmGetList(uint handle, out uint needed, ref uint count, [In, Out] RM_PROCESS_INFO[] info, ref uint rebootReasons);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr h);

        // The files to ask about: the file itself, or the files in a folder (up to 3000).
        public static List<string> FilesOf(string path)
        {
            if (File.Exists(path)) return new List<string> { path };
            var l = new List<string>();
            try { foreach (var f in Dupes.Files(path, System.Threading.CancellationToken.None)) { l.Add(f.FullName); if (l.Count >= 3000) break; } } catch { }
            return l;
        }

        // The programs holding any of these files open. Throws when Windows can't tell.
        public static List<Locker> Find(IList<string> files)
        {
            var res = new List<Locker>();
            if (files.Count == 0) return res;
            uint h;
            int rc = RmStartSession(out h, 0, new StringBuilder(64));
            if (rc != 0) throw new InvalidOperationException(L.F("Windows' Restart Manager didn't start (error {0}).", rc));
            try
            {
                for (int i = 0; i < files.Count; i += 500)
                {
                    var part = files.Skip(i).Take(500).ToArray();
                    rc = RmRegisterResources(h, (uint)part.Length, part, 0, null, 0, null);
                    if (rc != 0) throw new InvalidOperationException(L.F("Windows couldn't look at the file (error {0}).", rc));
                }
                uint needed, count = 0, reasons = 0;
                RM_PROCESS_INFO[] info = null;
                for (int tries = 0; tries < 5; tries++)
                {
                    rc = RmGetList(h, out needed, ref count, info, ref reasons);
                    if (rc == 0) break;
                    if (rc != 234) throw new InvalidOperationException(L.F("Windows couldn't list the programs using it (error {0}).", rc));   // 234: more data
                    count = needed;
                    info = new RM_PROCESS_INFO[needed];
                }
                if (rc != 0) return res;
                string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                for (int i = 0; i < count && info != null; i++)
                {
                    var p = info[i];
                    var l = new Locker { Pid = p.Process.dwProcessId, Name = p.strAppName, Service = p.strServiceShortName, Type = p.ApplicationType, Path = ImagePath(p.Process.dwProcessId) };
                    if (string.IsNullOrEmpty(l.Name)) l.Name = l.Path != null ? System.IO.Path.GetFileName(l.Path) : L.F("PID {0}", l.Pid);
                    bool inWindows = l.Path != null && l.Path.StartsWith(win + "\\", StringComparison.OrdinalIgnoreCase);
                    if (l.Pid == Process.GetCurrentProcess().Id) l.Why = "This is Cantos PC Tuner itself.";
                    else if (l.Type == 1000) l.Why = "Part of Windows: it can't be closed.";
                    else if (l.Type == 3 || !string.IsNullOrEmpty(l.Service)) l.Why = "A Windows service: delete at the next restart instead.";
                    else if (l.Type == 4) l.Why = "File Explorer: close the Explorer window showing it.";
                    else if (inWindows) l.Why = "Part of Windows: delete at the next restart instead.";
                    else l.CanClose = true;
                    res.Add(l);
                }
            }
            finally { RmEndSession(h); }
            return res;
        }

        static string ImagePath(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid);   // PROCESS_QUERY_LIMITED_INFORMATION
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024);
                int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString(0, size) : null;
            }
            finally { CloseHandle(h); }
        }

        // Asks each program to close (like clicking its X), then ends it if it's still running after a few seconds.
        public static string Close(Locker l)
        {
            try
            {
                var p = Process.GetProcessById(l.Pid);
                if (p.MainWindowHandle != IntPtr.Zero && p.CloseMainWindow() && p.WaitForExit(5000)) return null;
                p.Kill();
                return p.WaitForExit(5000) ? null : L.T("It didn't close.");
            }
            catch (ArgumentException) { return null; }   // already gone
            catch (Exception ex) { return ex.Message; }
        }
    }
}
