using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace PCTuner
{
    // One program that's running now, with all its copies together (a browser runs dozens).
    class RunningApp
    {
        public string Key, Name, Path, Company, Kind, Exe;
        public int Count;
        public double Cpu;        // % of all processor cores since the last look
        public long Memory;       // private working set: Task Manager's Memory column
        public double Disk;       // bytes read + written per second since the last look (files, and for some apps the network too)
        public bool HasWindow, Windows, Self;
        public readonly List<int> Pids = new List<int>();
        public readonly List<long> Started = new List<long>();   // each copy's start time (FILETIME, UTC): a reused pid is never touched

        // "Can it be closed?" (English; the list translates it)
        public string Advice
        {
            get
            {
                if (Self) return "This is Cantos PC Tuner";
                if (Windows) return "No: part of Windows";
                if (Path == null) return "No: runs as a service";
                if (Kind == "Security") return "Leave it: security software";
                if (Kind == "Hardware" && !HasWindow) return "Leave it: hardware tool";
                if (HasWindow) return "Yes: open app, save first";
                if (Kind == "Updater") return "Yes: updater";
                return "Usually: background helper";
            }
        }

        public bool CanEnd { get { return !Self && !Windows && Path != null; } }
    }

    // Start-up apps → Running now: what's using the processor and memory this minute, read the way Task Manager
    // does (one NtQuerySystemInformation call: every process, no administrator needed, nothing opened but
    // a read-only handle for the program's path).
    class Running
    {
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int cls, IntPtr buf, int len, out int needed);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
        delegate bool EnumProc(IntPtr hwnd, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);

        public class Proc { public int Pid; public long Created, Cpu100ns, PrivateWs, IoRead, IoWrite; public string Image; }

        [StructLayout(LayoutKind.Sequential)]
        struct IoCounters { public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes; }
        [DllImport("kernel32.dll")] static extern bool GetProcessIoCounters(IntPtr h, out IoCounters c);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();

        // This program's own totals, the documented way (the self-test checks Snapshot's numbers against it).
        public static long[] OwnIo()
        {
            IoCounters c;
            return GetProcessIoCounters(GetCurrentProcess(), out c) ? new[] { (long)c.ReadBytes, (long)c.WriteBytes } : null;
        }

        // pid + start time → its file (pids are reused), and file → what it says about itself.
        readonly Dictionary<string, string> paths = new Dictionary<string, string>();
        static readonly Dictionary<string, string[]> about = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, long> lastCpu = new Dictionary<string, long>(), lastIo = new Dictionary<string, long>();
        DateTime lastAt = DateTime.MinValue;
        static readonly string WinDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
        static readonly int SelfPid = Process.GetCurrentProcess().Id;

        // Every process, straight from Windows (x64 layout of SYSTEM_PROCESS_INFORMATION).
        public static List<Proc> Snapshot()
        {
            var list = new List<Proc>();
            int len = 1 << 20;
            for (int tries = 0; tries < 6; tries++)
            {
                IntPtr buf = Marshal.AllocHGlobal(len);
                try
                {
                    int needed;
                    int st = NtQuerySystemInformation(5 /* SystemProcessInformation */, buf, len, out needed);
                    if (st == unchecked((int)0xC0000004)) { len = Math.Max(len * 2, needed + 65536); continue; }   // buffer too small
                    if (st != 0) return list;
                    int off = 0;
                    while (true)
                    {
                        IntPtr e = buf + off;
                        var p = new Proc
                        {
                            PrivateWs = Marshal.ReadInt64(e, 0x08),
                            Created = Marshal.ReadInt64(e, 0x20),
                            Cpu100ns = Marshal.ReadInt64(e, 0x28) + Marshal.ReadInt64(e, 0x30),
                            Pid = (int)Marshal.ReadInt64(e, 0x50),
                            IoRead = Marshal.ReadInt64(e, 0xE8),    // ReadTransferCount
                            IoWrite = Marshal.ReadInt64(e, 0xF0),   // WriteTransferCount
                        };
                        int nameLen = Marshal.ReadInt16(e, 0x38) & 0xFFFF;
                        IntPtr nameBuf = Marshal.ReadIntPtr(e, 0x40);
                        p.Image = nameBuf == IntPtr.Zero || nameLen == 0 ? (p.Pid == 0 ? "System Idle Process" : "") : Marshal.PtrToStringUni(nameBuf, nameLen / 2);
                        list.Add(p);
                        int next = Marshal.ReadInt32(e, 0);
                        if (next == 0) break;
                        off += next;
                    }
                    return list;
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            return list;
        }

        public static string PathOf(int pid)
        {
            IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024); int n = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null;
            }
            finally { CloseHandle(h); }
        }

        // Processes with a real window on the taskbar: those are "open apps".
        static HashSet<int> WindowPids()
        {
            var set = new HashSet<int>();
            EnumWindows((h, l) =>
            {
                if (!IsWindowVisible(h) || GetWindowTextLength(h) == 0 || GetWindow(h, 4 /* GW_OWNER */) != IntPtr.Zero) return true;
                if ((GetWindowLong(h, -20 /* GWL_EXSTYLE */) & 0x80 /* WS_EX_TOOLWINDOW */) != 0) return true;
                int pid; GetWindowThreadProcessId(h, out pid);
                set.Add(pid);
                return true;
            }, IntPtr.Zero);
            return set;
        }

        static string[] About(string path)
        {
            string[] a;
            lock (about)
                if (about.TryGetValue(path, out a)) return a;
            a = new[] { "", "" };
            try { var v = FileVersionInfo.GetVersionInfo(path); a = new[] { (v.FileDescription ?? "").Trim(), (v.CompanyName ?? "").Trim() }; } catch { }
            lock (about) about[path] = a;
            return a;
        }

        // One look: every running program, its copies together. The processor figure needs two looks,
        // so the first one shows 0 for everything.
        public List<RunningApp> Sample()
        {
            var procs = Snapshot();
            var now = DateTime.UtcNow;
            double span = lastAt == DateTime.MinValue ? 0 : (now - lastAt).TotalSeconds * 1e7 * Environment.ProcessorCount;
            var cpuNow = new Dictionary<string, long>();
            var ioNow = new Dictionary<string, long>();
            double secs = lastAt == DateTime.MinValue ? 0 : (now - lastAt).TotalSeconds;
            var wins = WindowPids();
            var groups = new Dictionary<string, RunningApp>(StringComparer.OrdinalIgnoreCase);
            var seenPaths = new HashSet<string>();
            foreach (var p in procs)
            {
                if (p.Pid == 0) continue;   // the idle time isn't a program
                string id = p.Pid + "@" + p.Created;
                seenPaths.Add(id);
                string path;
                if (!paths.TryGetValue(id, out path)) { path = PathOf(p.Pid); paths[id] = path; }
                cpuNow[id] = p.Cpu100ns;
                ioNow[id] = p.IoRead + p.IoWrite;
                long ioBefore;
                double disk = secs > 0 && lastIo.TryGetValue(id, out ioBefore) ? Math.Max(0, (p.IoRead + p.IoWrite - ioBefore) / secs) : 0;
                long before;
                double cpu = span > 0 && lastCpu.TryGetValue(id, out before) ? Math.Max(0, (p.Cpu100ns - before) / span * 100) : 0;
                string key = path ?? ("?" + p.Image);
                RunningApp a;
                if (!groups.TryGetValue(key, out a))
                {
                    string[] ab = path != null ? About(path) : new[] { "", "" };
                    string exe = path != null ? System.IO.Path.GetFileName(path) : p.Image;
                    a = new RunningApp
                    {
                        Key = key, Path = path, Exe = exe, Company = ab[1],
                        Name = ab[0].Length > 0 ? ab[0] : (exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe.Substring(0, exe.Length - 4) : exe),
                        // No path: the system itself, or a protected process (antivirus engines) that only administrators may look into.
                        Windows = path == null ? p.Pid == 4 || p.Image.Length == 0 || !p.Image.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || WindowsNames.Contains(p.Image)
                                               : path.StartsWith(WinDir, StringComparison.OrdinalIgnoreCase),
                    };
                    if (p.Pid == 4) a.Name = "System";
                    a.Kind = Background.KindOf(a.Name + " " + exe + " " + a.Company + " " + (path ?? ""));
                    groups[key] = a;
                }
                a.Count++;
                a.Pids.Add(p.Pid);
                a.Started.Add(p.Created);
                a.Cpu += cpu;
                a.Memory += p.PrivateWs;
                a.Disk += disk;
                if (wins.Contains(p.Pid)) a.HasWindow = true;
                if (p.Pid == SelfPid) a.Self = true;
            }
            foreach (var gone in paths.Keys.Where(k => !seenPaths.Contains(k)).ToList()) paths.Remove(gone);
            lastCpu = cpuNow;
            lastIo = ioNow;
            lastAt = now;
            return groups.Values.ToList();
        }

        // Windows' own processes that hide their file from programs without administrator.
        static readonly HashSet<string> WindowsNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "smss.exe", "csrss.exe", "wininit.exe", "services.exe", "lsass.exe", "winlogon.exe", "svchost.exe", "fontdrvhost.exe", "dwm.exe",
            "MsMpEng.exe", "NisSrv.exe", "SecurityHealthService.exe", "MpDefenderCoreService.exe", "LsaIso.exe", "sgrmbroker.exe", "spoolsv.exe", "audiodg.exe",
            "WUDFHost.exe", "dasHost.exe", "SearchIndexer.exe", "WmiPrvSE.exe", "conhost.exe", "MemCompression", "Registry", "Secure System", "System"
        };

        // The process with that pid, only if it's still the one that was listed (same start time).
        static Process Same(RunningApp a, int i)
        {
            Process p = null;
            try
            {
                p = Process.GetProcessById(a.Pids[i]);
                if (Math.Abs(p.StartTime.ToUniversalTime().ToFileTimeUtc() - a.Started[i]) < 10000000) return p;
            }
            catch { }
            if (p != null) p.Dispose();
            return null;
        }

        // Close: asks each window to close, like its X button (the app can still ask to save).
        public static int Close(RunningApp a)
        {
            int asked = 0;
            for (int i = 0; i < a.Pids.Count; i++)
                try { using (var p = Same(a, i)) if (p != null && p.MainWindowHandle != IntPtr.Zero && p.CloseMainWindow()) asked++; } catch { }
            return asked;
        }

        // End task: stops every copy at once. Never Windows' own processes or this program. Returns how many it couldn't stop.
        public static int End(RunningApp a)
        {
            if (!a.CanEnd) return a.Pids.Count;
            int failed = 0;
            for (int i = 0; i < a.Pids.Count; i++)
                try
                {
                    bool gone;
                    try { using (var q = Process.GetProcessById(a.Pids[i])) gone = q.HasExited; } catch (ArgumentException) { gone = true; } catch { gone = false; }
                    if (gone) continue;   // already closed
                    using (var p = Same(a, i))
                    {
                        if (p == null) { failed++; continue; }   // can't tell it's the same one: leave it
                        p.Kill(); p.WaitForExit(3000);
                    }
                }
                catch { failed++; }
            return failed;
        }

        // How full the memory is, for the summary line.
        [StructLayout(LayoutKind.Sequential)]
        class MemStatus { public int Length = 64, Load; public long Total, Avail, PageTotal, PageAvail, VirtTotal, VirtAvail, ExtAvail; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] MemStatus m);
        public static long[] Memory()
        {
            var m = new MemStatus();
            return GlobalMemoryStatusEx(m) ? new[] { m.Total, m.Total - m.Avail } : new[] { 0L, 0L };
        }
    }
}
