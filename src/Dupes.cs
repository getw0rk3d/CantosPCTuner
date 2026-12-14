using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;

namespace PCTuner
{
    class DupFile
    {
        public string Path;
        public long Size;
        public DateTime Written;
        public int Group;          // duplicates: the set they belong to (0 = an old download)
        public bool Keep;          // the copy that stays
        public string KeepPath;    // for a duplicate: the copy that stays
    }

    // Disk space → Duplicates & old downloads. Duplicates are files with exactly the same content (same size,
    // then the same SHA-256). One copy of each always stays. Only the user's own folders are looked at.
    static class Dupes
    {
        public static readonly string[] OldTypes = { ".exe", ".msi", ".msix", ".msixbundle", ".appx", ".zip", ".7z", ".rar", ".iso", ".img", ".cab", ".tar", ".gz" };

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out string path);

        public static string Downloads
        {
            get
            {
                string p;
                try { if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out p) == 0 && Directory.Exists(p)) return p; } catch { }
                p = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                return Directory.Exists(p) ? p : null;
            }
        }

        // Downloads, Desktop, Documents, Pictures, Videos and Music (the ones that exist, no folder twice).
        public static List<string> UserFolders()
        {
            var l = new List<string> { Downloads,
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
                Environment.GetFolderPath(Environment.SpecialFolder.MyMusic) };
            var res = new List<string>();
            foreach (var f in l.Where(f => !string.IsNullOrEmpty(f) && Directory.Exists(f)).Select(f => f.TrimEnd('\\')))
                if (!res.Any(r => f.Equals(r, StringComparison.OrdinalIgnoreCase) || f.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase))) res.Add(f);
            return res;
        }

        // Files under root, skipping links, hidden system files and cloud files that aren't on the PC
        // (opening those would download them).
        public static IEnumerable<FileInfo> Files(string root, CancellationToken ct)
        {
            var stack = new Stack<DirectoryInfo>();
            stack.Push(new DirectoryInfo(root));
            while (stack.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                var d = stack.Pop();
                FileSystemInfo[] items;
                try { items = d.GetFileSystemInfos(); } catch { continue; }
                foreach (var i in items)
                {
                    var a = i.Attributes;
                    if ((a & FileAttributes.ReparsePoint) != 0) continue;
                    if ((a & FileAttributes.Hidden) != 0 && (a & FileAttributes.System) != 0) continue;
                    if (i is DirectoryInfo) { stack.Push((DirectoryInfo)i); continue; }
                    const FileAttributes cloud = FileAttributes.Offline | (FileAttributes)0x40000 | (FileAttributes)0x400000;   // offline, recall on open, recall on data access
                    if ((a & cloud) != 0) continue;
                    yield return (FileInfo)i;
                }
            }
        }

        // Installers, archives and disk images in Downloads that haven't changed for `days` days.
        public static List<DupFile> OldDownloads(string downloads, int days, CancellationToken ct)
        {
            var res = new List<DupFile>();
            if (downloads == null || !Directory.Exists(downloads)) return res;
            var cutoff = DateTime.Now.AddDays(-days);
            foreach (var f in Files(downloads, ct))
            {
                if (!OldTypes.Contains(f.Extension.ToLowerInvariant())) continue;
                DateTime w;
                try { w = f.LastWriteTime; } catch { continue; }
                if (w < cutoff) res.Add(new DupFile { Path = f.FullName, Size = f.Length, Written = w });
            }
            return res.OrderByDescending(f => f.Size).ToList();
        }

        // Sets of identical files (at least minSize bytes). In each set the copy to keep comes first.
        public static List<List<DupFile>> Find(IEnumerable<string> roots, long minSize, CancellationToken ct, Action<string> progress)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var all = new List<FileInfo>();
            foreach (var r in roots)
                foreach (var f in Files(r, ct))
                {
                    long len;
                    try { len = f.Length; } catch { continue; }
                    if (len >= minSize && seen.Add(f.FullName)) all.Add(f);
                    if (all.Count % 2000 == 0 && progress != null) progress(L.F("Looking at your files… {0} so far", all.Count.ToString("N0")));
                }
            var sets = new List<List<DupFile>>();
            var bySize = all.GroupBy(f => f.Length).Where(g => g.Count() > 1).ToList();
            int done = 0;
            foreach (var g in bySize)
            {
                ct.ThrowIfCancellationRequested();
                if (progress != null && ++done % 50 == 0) progress(L.F("Comparing files with the same size… {0} of {1}", done, bySize.Count));
                // A quick look at the first 64 KB, then the whole file for those that still match.
                foreach (var q in g.GroupBy(f => Hash(f.FullName, 65536)).Where(q => q.Key != null && q.Count() > 1))
                    foreach (var full in q.GroupBy(f => g.Key <= 65536 ? q.Key : Hash(f.FullName, -1)).Where(x => x.Key != null && x.Count() > 1))
                    {
                        var list = full.Select(f => new DupFile { Path = f.FullName, Size = f.Length, Written = Safe(() => f.LastWriteTime) }).ToList();
                        var keep = Keeper(list, full.ToList());
                        list.Remove(keep); list.Insert(0, keep);
                        keep.Keep = true;
                        foreach (var d in list.Skip(1)) d.KeepPath = keep.Path;
                        sets.Add(list);
                    }
            }
            int n = 0;
            foreach (var s in sets.OrderByDescending(s => s[0].Size * (s.Count - 1))) { n++; foreach (var d in s) d.Group = n; }
            return sets.OrderBy(s => s[0].Group).ToList();
        }

        // Keeps the copy outside Downloads if there is one, then the oldest, then the one with the shortest path.
        static DupFile Keeper(List<DupFile> list, List<FileInfo> infos)
        {
            string dl = Downloads;
            return list.OrderBy(d => dl != null && d.Path.StartsWith(dl + "\\", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                       .ThenBy(d => Safe(() => infos.First(i => i.FullName == d.Path).CreationTime))
                       .ThenBy(d => d.Path.Length).First();
        }

        static DateTime Safe(Func<DateTime> f) { try { return f(); } catch { return DateTime.MinValue; } }

        // SHA-256 of the first `bytes` bytes (or the whole file when bytes < 0); null when it can't be read.
        public static string Hash(string path, long bytes)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20))
                using (var sha = new SHA256Cng())
                {
                    var buf = new byte[1 << 20];
                    long left = bytes < 0 ? long.MaxValue : bytes;
                    int n;
                    while (left > 0 && (n = fs.Read(buf, 0, (int)Math.Min(buf.Length, left))) > 0)
                    {
                        sha.TransformBlock(buf, 0, n, null, 0);
                        left -= n;
                    }
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    return Convert.ToBase64String(sha.Hash);
                }
            }
            catch { return null; }
        }
    }
}
