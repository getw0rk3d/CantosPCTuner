using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;

namespace PCTuner
{
    class BinItem
    {
        public string From;        // where it was before it was deleted
        public DateTime Deleted;   // local time
        public long Bytes;
        public bool Folder;
    }

    // What's in this account's Recycle Bin, read from Windows' own notes ($I files), without changing anything.
    //
    // 1.9.1: Leftover folders and the uninstaller say "restore it from the Recycle Bin", but the Cleaner ticked the
    // Recycle Bin by default and emptied it the same evening. So the bin isn't ticked any more, and before it's emptied
    // the Cleaner says which program folders are still in it.
    static class RecycleBin
    {
        public const int KeepDays = 30;

        static List<string> Dirs()
        {
            var list = new List<string>();
            string sid;
            using (var me = WindowsIdentity.GetCurrent()) sid = me.User.Value;
            foreach (var d in DriveInfo.GetDrives())
                try
                {
                    if (!d.IsReady || (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable)) continue;
                    string p = Path.Combine(d.RootDirectory.FullName, "$Recycle.Bin", sid);
                    if (Directory.Exists(p)) list.Add(p);
                }
                catch { }
            return list;
        }

        // Each deleted item is a pair: $R<name> is the file or folder itself, $I<name> the note about it.
        public static List<BinItem> Read(IEnumerable<string> binDirs = null)
        {
            var list = new List<BinItem>();
            foreach (var dir in binDirs ?? Dirs())
            {
                string[] notes;
                try { notes = Directory.GetFiles(dir, "$I*"); }
                catch (Exception ex) { Util.Log("Recycle Bin: couldn't read a drive's bin: " + ex.Message); continue; }
                foreach (var note in notes)
                    try
                    {
                        string item = Path.Combine(dir, "$R" + Path.GetFileName(note).Substring(2));
                        bool folder = Directory.Exists(item);
                        if (!folder && !File.Exists(item)) continue;   // restored or already gone: only the note is left
                        var b = Parse(File.ReadAllBytes(note));
                        if (b == null) continue;
                        b.Folder = folder;
                        list.Add(b);
                    }
                    catch { }
            }
            return list;
        }

        // Version (8 bytes), size (8), deleted (FILETIME, 8), then the path: 520 bytes in version 1 (Windows 7 and 8),
        // its length and the text in version 2 (Windows 10 and 11). Null for anything else.
        public static BinItem Parse(byte[] b)
        {
            if (b == null || b.Length < 28) return null;
            long version = BitConverter.ToInt64(b, 0), when = BitConverter.ToInt64(b, 16);
            int at, bytes;
            if (version == 1) { at = 24; bytes = b.Length - 24; }
            else if (version == 2)
            {
                int chars = BitConverter.ToInt32(b, 24);
                at = 28;
                if (chars <= 0 || chars > (b.Length - 28) / 2) return null;
                bytes = chars * 2;
            }
            else return null;
            string path = Encoding.Unicode.GetString(b, at, bytes & ~1);
            int end = path.IndexOf('\0');
            if (end >= 0) path = path.Substring(0, end);
            if (path.Length == 0 || when <= 0) return null;
            try { return new BinItem { From = path, Bytes = BitConverter.ToInt64(b, 8), Deleted = DateTime.FromFileTimeUtc(when).ToLocalTime() }; }
            catch (ArgumentOutOfRangeException) { return null; }
        }

        // The folders a program may still need back: deleted in the last month from Program Files, ProgramData or AppData
        // (temporary folders aside), the biggest first.
        public static List<BinItem> ProgramFolders(List<BinItem> items, DateTime now)
        {
            var roots = Orphans.Roots().Select(r => r[0]).Where(r => !string.IsNullOrEmpty(r)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            string temp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
            return items.Where(i => i.Folder && i.Deleted > now.AddDays(-KeepDays)
                                    && roots.Any(r => Programs.Under(i.From, r)) && !Programs.Under(i.From, temp) && !i.From.Equals(temp, StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(i => i.Bytes).ToList();
        }

        public static List<BinItem> ProgramFolders() { return ProgramFolders(Read(), DateTime.Now); }

        // The question before the Cleaner empties a bin that still holds them.
        public static string Question(List<BinItem> folders)
        {
            return L.F("The Recycle Bin still holds {0} deleted in the last 30 days ({1}):\n\n{2}\n\nIf a program stops working, you can restore its folder from the Recycle Bin. Once it's emptied, you can't.\n\nYes: empty the Recycle Bin too.\nNo: keep the Recycle Bin and clean the rest.",
                Util.Plural(folders.Count, "program folder", "program folders"), Util.Size(folders.Sum(f => f.Bytes)),
                string.Join("\n", folders.Take(8).Select(f => f.From)) + (folders.Count > 8 ? "\n…" : ""));
        }
    }
}
