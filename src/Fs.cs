using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

namespace PCTuner
{
    class CleanResult { public long Freed; public int Deleted, Skipped; }

    // Fast file walking and careful deleting. Never follows junctions or symbolic links.
    static class Fs
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FindData
        {
            public uint Attrs;
            public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
            public uint SizeHigh, SizeLow, Reserved0, Reserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string AltName;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr FindFirstFileExW(string name, int level, out FindData data, int op, IntPtr filter, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool FindNextFileW(IntPtr h, out FindData data);
        [DllImport("kernel32.dll")]
        static extern bool FindClose(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool DeleteFileW(string p);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool RemoveDirectoryW(string p);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SetFileAttributesW(string p, uint a);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool MoveFileExW(string from, string to, int flags);

        static readonly IntPtr Invalid = new IntPtr(-1);

        public delegate void FileVisitor(string dir, string name, long size, DateTime writtenUtc);
        public delegate bool DirVisitor(string dir, DateTime writtenUtc);

        public static string Long(string p)
        {
            if (p.StartsWith(@"\\?\")) return p;
            if (p.StartsWith(@"\\")) return @"\\?\UNC\" + p.Substring(2);
            return @"\\?\" + p;
        }

        static DateTime Time(System.Runtime.InteropServices.ComTypes.FILETIME f)
        {
            long ft = ((long)(uint)f.dwHighDateTime << 32) | (uint)f.dwLowDateTime;
            try { return ft > 0 ? DateTime.FromFileTimeUtc(ft) : DateTime.MinValue; }
            catch { return DateTime.MinValue; }
        }

        public static void Walk(string root, FileVisitor onFile, DirVisitor onDir, CancellationToken ct, bool recursive = true)
        {
            var stack = new Stack<string>();
            stack.Push(root.TrimEnd('\\'));
            while (stack.Count > 0)
            {
                if (ct.IsCancellationRequested) return;
                string dir = stack.Pop();
                FindData d;
                IntPtr h = FindFirstFileExW(Long(dir) + @"\*", 1, out d, 0, IntPtr.Zero, 2);
                if (h == Invalid) continue;
                try
                {
                    do
                    {
                        string n = d.Name;
                        if (n == "." || n == "..") continue;
                        if ((d.Attrs & 0x10) != 0)
                        {
                            if ((d.Attrs & 0x400) != 0 || !recursive) continue;
                            string sub = dir + "\\" + n;
                            if (onDir == null || onDir(sub, Time(d.Written))) stack.Push(sub);
                        }
                        else if (onFile != null)
                        {
                            onFile(dir, n, ((long)d.SizeHigh << 32) | d.SizeLow, Time(d.Written));
                        }
                    } while (FindNextFileW(h, out d));
                }
                finally { FindClose(h); }
            }
        }

        // One thing in a folder, with what a backup has to know about it.
        public struct Entry
        {
            public string Name; public long Size; public DateTime Written; public uint Attrs, Tag;
            public bool IsDir { get { return (Attrs & 0x10) != 0; } }
            // A link to another place. OneDrive marks its files and folders in the same way, but those are the real thing.
            public bool IsLink { get { return (Attrs & 0x400) != 0 && (Tag & 0x20000000) != 0; } }
            public bool IsSystem { get { return (Attrs & 4) != 0; } }
            // Shown here, but its content is only online: opening it would download it.
            public bool OnlyOnline { get { return (Attrs & (0x400000 | 0x40000 | 0x1000)) != 0; } }
        }

        // Lists one folder, everything in it. Returns 0, or Windows' error when it can't be read to the end.
        public static int Each(string dir, Action<Entry> on)
        {
            FindData d;
            IntPtr h = FindFirstFileExW(Long(dir.TrimEnd('\\')) + @"\*", 1, out d, 0, IntPtr.Zero, 2);
            if (h == Invalid) return Marshal.GetLastWin32Error();
            try
            {
                do
                {
                    if (d.Name != "." && d.Name != "..")
                        on(new Entry { Name = d.Name, Size = ((long)d.SizeHigh << 32) | d.SizeLow, Written = Time(d.Written), Attrs = d.Attrs, Tag = d.Reserved0 });
                } while (FindNextFileW(h, out d));
                int e = Marshal.GetLastWin32Error();
                return e == 18 ? 0 : e;   // 18: no more files
            }
            finally { FindClose(h); }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetFileAttributesW(string p);
        public static bool FileThere(string path) { uint a = GetFileAttributesW(Long(path)); return a != 0xFFFFFFFF && (a & 0x10) == 0; }

        // Gives a file another name on the same drive. replace: also over a read-only one. Returns null, or what went wrong.
        public static string Move(string from, string to, bool replace)
        {
            string a = Long(from), b = Long(to);
            if (MoveFileExW(a, b, replace ? 1 : 0)) return null;
            int e = Marshal.GetLastWin32Error();
            if (replace && e == 5 && SetFileAttributesW(b, 0x80)) { if (MoveFileExW(a, b, 1)) return null; e = Marshal.GetLastWin32Error(); }
            return new System.ComponentModel.Win32Exception(e).Message.Trim();
        }

        public static long DirSize(string dir, CancellationToken ct)
        {
            long s = 0;
            if (!Directory.Exists(dir)) return 0;
            Walk(dir, (a, b, size, w) => { s += size; }, null, ct);
            return s;
        }

        public static bool IsLink(string path)
        {
            try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
            catch { return true; }
        }

        // Deletes the files inside root (root itself stays). match(name, writtenUtc) picks files;
        // dirCutoff keeps sub-folders that were changed after it.
        public static void DeleteContents(string root, Func<string, DateTime, bool> match, CleanResult r, CancellationToken ct, bool recursive, DateTime dirCutoff)
        {
            if (TooBroad(root) || !Directory.Exists(root) || IsLink(root)) return;
            var dirs = new List<string>();
            var times = new List<DateTime>();
            Walk(root, (dir, name, size, w) =>
            {
                if (match != null && !match(name, w)) return;
                string p = Long(dir + "\\" + name);
                if (DeleteFileW(p) || (SetFileAttributesW(p, 0x80) && DeleteFileW(p))) { r.Freed += size; r.Deleted++; }
                else r.Skipped++;
            }, (sub, w) => { dirs.Add(sub); times.Add(w); return true; }, ct, recursive);
            for (int i = dirs.Count - 1; i >= 0; i--)
                if (times[i] <= dirCutoff) RemoveDirectoryW(Long(dirs[i]));
        }

        // Deletes a folder with everything in it. Links inside are removed themselves, never followed.
        public static void DeleteTree(string dir)
        {
            if (IsProtected(dir) || IsLink(dir)) return;
            Tree(dir.TrimEnd('\\'));
        }

        static void Tree(string dir)
        {
            FindData d;
            IntPtr h = FindFirstFileExW(Long(dir) + @"\*", 1, out d, 0, IntPtr.Zero, 2);
            if (h != Invalid)
                try
                {
                    do
                    {
                        if (d.Name == "." || d.Name == "..") continue;
                        string p = dir + "\\" + d.Name;
                        if ((d.Attrs & 0x10) == 0) DeleteFile(p);
                        else if ((d.Attrs & 0x400) != 0) RemoveDirectoryW(Long(p));   // a link: only the link goes
                        else Tree(p);
                    } while (FindNextFileW(h, out d));
                }
                finally { FindClose(h); }
            if (!RemoveDirectoryW(Long(dir)) && SetFileAttributesW(Long(dir), 0x80)) RemoveDirectoryW(Long(dir));
        }

        public static bool DeleteFile(string path)
        {
            string p = Long(path);
            return DeleteFileW(p) || (SetFileAttributesW(p, 0x80) && DeleteFileW(p));
        }

        // ---- Recycle Bin ----
        [StructLayout(LayoutKind.Sequential)]
        struct RBInfo { public int cbSize; public long Size; public long Items; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHQueryRecycleBinW(string root, ref RBInfo info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHEmptyRecycleBinW(IntPtr hwnd, string root, uint flags);

        public static void RecycleBinInfo(out long bytes, out long items)
        {
            var i = new RBInfo { cbSize = Marshal.SizeOf(typeof(RBInfo)) };
            int hr = SHQueryRecycleBinW(null, ref i);
            bytes = hr == 0 ? i.Size : 0;
            items = hr == 0 ? i.Items : 0;
        }

        public static bool EmptyRecycleBin()
        {
            int hr = SHEmptyRecycleBinW(IntPtr.Zero, null, 1 | 2 | 4);
            return hr == 0 || hr == unchecked((int)0x8000FFFF);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FileOp
        {
            public IntPtr hwnd; public uint wFunc; public string pFrom; public string pTo;
            public ushort fFlags; public bool fAnyOperationsAborted; public IntPtr hNameMappings; public string lpszProgressTitle;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHFileOperationW(ref FileOp op);

        // Moves a file or folder to the Recycle Bin (asks before deleting for good if it is too big for the bin).
        public static bool ToRecycleBin(string path)
        {
            if (IsProtected(path)) return false;
            bool ok = false;
            Util.Sta(() =>
            {
                var op = new FileOp { wFunc = 3, pFrom = path.TrimEnd('\\') + "\0\0", fFlags = (ushort)(0x40 | 0x10 | 0x400 | 0x4000) };
                ok = SHFileOperationW(ref op) == 0 && !op.fAnyOperationsAborted;
            });
            return ok && !File.Exists(path) && !Directory.Exists(path);
        }

        // Marks what is left of a file or folder for deletion at the next restart. Returns how many items.
        public static int DeleteAtRestart(string path)
        {
            int n = 0;
            if (IsProtected(path)) return 0;
            if (File.Exists(path)) return MoveFileExW(path, null, 4) ? 1 : 0;
            if (!Directory.Exists(path)) return 0;
            var dirs = new List<string> { path.TrimEnd('\\') };
            Walk(path, (d, name, s, w) => { if (MoveFileExW(d + "\\" + name, null, 4)) n++; }, (sub, w) => { dirs.Add(sub); return true; }, CancellationToken.None);
            for (int i = dirs.Count - 1; i >= 0; i--) if (MoveFileExW(dirs[i], null, 4)) n++;
            return n;
        }

        public static Regex Wild(string pattern)
        {
            return new Regex("^" + Regex.Escape(pattern).Replace(@"\*", ".*").Replace(@"\?", ".") + "$", RegexOptions.IgnoreCase);
        }

        static string Norm(string p)
        {
            try { return Path.GetFullPath(p).TrimEnd('\\'); } catch { return null; }
        }

        static List<string> broad, guarded;

        static void Init()
        {
            if (guarded != null) return;
            var b = new List<string>();
            foreach (Environment.SpecialFolder f in new[] {
                Environment.SpecialFolder.Windows, Environment.SpecialFolder.System, Environment.SpecialFolder.SystemX86,
                Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.CommonProgramFiles, Environment.SpecialFolder.CommonProgramFilesX86,
                Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.UserProfile,
                Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolder.Desktop, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments,
                Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos,
                Environment.SpecialFolder.CommonDesktopDirectory, Environment.SpecialFolder.CommonDocuments })
            {
                string s = Environment.GetFolderPath(f);
                if (!string.IsNullOrEmpty(s)) b.Add(s.TrimEnd('\\'));
            }
            b.Add(Path.Combine(Util.U, "Downloads"));
            b.Add(Util.L + "Low");
            b.Add(Path.GetDirectoryName(Util.U));
            broad = b;

            var g = new List<string>(b);
            foreach (Environment.SpecialFolder f in new[] {
                Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonStartMenu,
                Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.Startup, Environment.SpecialFolder.CommonStartup,
                Environment.SpecialFolder.Fonts, Environment.SpecialFolder.Favorites, Environment.SpecialFolder.SendTo })
            {
                string s = Environment.GetFolderPath(f);
                if (!string.IsNullOrEmpty(s)) g.Add(s.TrimEnd('\\'));
            }
            g.Add(Path.Combine(Util.L, "Programs"));
            g.Add(Path.Combine(Util.L, "Microsoft"));
            g.Add(Path.Combine(Util.R, "Microsoft"));
            g.Add(Path.Combine(Util.PD, "Microsoft"));
            g.Add(Path.Combine(Util.L, "Packages"));
            g.Add(Path.Combine(Util.L, "Temp"));
            g.Add(Path.Combine(Util.PF, "WindowsApps"));
            g.Add(Path.Combine(Util.PF, "Windows Defender"));
            g.Add(Path.Combine(Util.PD, "Packages"));
            guarded = g;
        }

        static bool HitsList(string p, List<string> list)
        {
            foreach (var q in list)
                if (p.Equals(q, StringComparison.OrdinalIgnoreCase) || q.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // True for folders whose contents must never be emptied wholesale (drive roots, Windows, Program Files, your profile...).
        public static bool TooBroad(string path)
        {
            Init();
            string p = Norm(path);
            if (p == null || p.Length <= 3) return true;
            return HitsList(p, broad);
        }

        // True for files or folders that must never be deleted themselves: system folders, their parents,
        // and anything inside Windows.
        public static bool IsProtected(string path)
        {
            Init();
            string p = Norm(path);
            if (p == null || p.Length <= 3) return true;
            if (HitsList(p, guarded)) return true;
            if (p.StartsWith(Util.W.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
