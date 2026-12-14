using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace PCTuner
{
    // Windows' Prefetch folder: one file per program it has run (however it was started: from Start, by a launcher
    // or by another program), with its full path and its last 8 run times. Administrator only. Windows 10/11 compress
    // the files ("MAM"); ntdll unpacks them. Anything that doesn't look exactly right is skipped, so a bad read means
    // "no date" (as without administrator), never a wrong one.
    static class Prefetch
    {
        const ushort XpressHuff = 4;   // COMPRESSION_FORMAT_XPRESS_HUFF
        [DllImport("ntdll.dll")] static extern uint RtlGetCompressionWorkSpaceSize(ushort fmt, out uint ws, out uint fragWs);
        [DllImport("ntdll.dll")] static extern uint RtlDecompressBufferEx(ushort fmt, byte[] outBuf, int outSize, byte[] inBuf, int inSize, out int finalSize, byte[] ws);
        [DllImport("ntdll.dll")] static extern uint RtlCompressBuffer(ushort fmt, byte[] inBuf, int inSize, byte[] outBuf, int outSize, int chunk, out int finalSize, byte[] ws);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool GetVolumeInformation(string root, StringBuilder name, int nameSize, out uint serial, out uint maxLen, out uint flags, StringBuilder fs, int fsSize);

        public class Entry { public string Exe, Path; public DateTime Last; }

        // Files that run when a program is installed, updated or crashes, not when it's used: setups, redistributables,
        // anti-cheat installers, updaters, crash reporters.
        static readonly Regex Chores = new Regex(@"setup|install|unins|redist|prereq|crash|report|anticheat|battleye|update|dxsetup|dotnetfx|cleanup|touchup", RegexOptions.IgnoreCase);
        public static bool Chore(string exe) { return Chores.IsMatch(exe ?? ""); }

        public static string Folder { get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Prefetch"); } }

        // Every program Windows remembers running, newest run per file. Empty without administrator.
        public static List<Entry> Read()
        {
            var l = new List<Entry>();
            if (!Util.IsAdmin) return l;
            var drives = Drives();
            try
            {
                foreach (var f in Directory.GetFiles(Folder, "*.pf"))
                {
                    try
                    {
                        var e = Parse(Unpack(File.ReadAllBytes(f)), drives);
                        if (e != null) l.Add(e);
                    }
                    catch { }
                }
            }
            catch (Exception ex) { Util.Log("Prefetch: " + ex.Message); }
            return l;
        }

        // Volume serial (8 hex digits) → drive letter, for the fixed drives.
        public static Dictionary<string, string> Drives()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var di in DriveInfo.GetDrives())
            {
                try
                {
                    if (di.DriveType != DriveType.Fixed || !di.IsReady) continue;
                    uint serial, max, flags;
                    if (GetVolumeInformation(di.RootDirectory.FullName, null, 0, out serial, out max, out flags, null, 0)) d[serial.ToString("x8")] = di.Name.Substring(0, 2);
                }
                catch { }
            }
            return d;
        }

        static uint U32(byte[] b, int o) { return BitConverter.ToUInt32(b, o); }

        // "MAM" + format + the size unpacked (+ a checksum when the 0x80 bit is set), then the packed data.
        // Older Windows wrote the plain "SCCA" file: returned as it is.
        public static byte[] Unpack(byte[] file)
        {
            if (file == null || file.Length < 8) return null;
            if (file[0] != 'M' || file[1] != 'A' || file[2] != 'M') return file;
            if ((file[3] & 0x0F) != XpressHuff) return null;
            int size = (int)U32(file, 4), start = (file[3] & 0x80) != 0 ? 12 : 8;
            if (size <= 0 || size > 64 * 1048576 || file.Length <= start) return null;
            uint ws, frag;
            if (RtlGetCompressionWorkSpaceSize(XpressHuff, out ws, out frag) != 0) return null;
            var outBuf = new byte[size];
            var inBuf = new byte[file.Length - start];
            Buffer.BlockCopy(file, start, inBuf, 0, inBuf.Length);
            int got;
            if (RtlDecompressBufferEx(XpressHuff, outBuf, size, inBuf, inBuf.Length, out got, new byte[ws]) != 0 || got != size) return null;
            return outBuf;
        }

        // For the self-test: packs a file the way Windows does.
        public static byte[] Pack(byte[] raw)
        {
            uint ws, frag;
            RtlGetCompressionWorkSpaceSize(XpressHuff | 0x0100, out ws, out frag);
            var outBuf = new byte[raw.Length + 4096];
            int got;
            if (RtlCompressBuffer(XpressHuff | 0x0100, raw, raw.Length, outBuf, outBuf.Length, 4096, out got, new byte[ws]) != 0) return null;
            var file = new byte[8 + got];
            file[0] = (byte)'M'; file[1] = (byte)'A'; file[2] = (byte)'M'; file[3] = (byte)XpressHuff;
            Buffer.BlockCopy(BitConverter.GetBytes(raw.Length), 0, file, 4, 4);
            Buffer.BlockCopy(outBuf, 0, file, 8, got);
            return file;
        }

        static readonly Regex Volume = new Regex(@"^\\VOLUME\{[0-9a-fA-F]+-([0-9a-fA-F]{8})\}(\\.+)$");

        // The unpacked file: version (26 = Windows 8, 30/31 = Windows 10/11), "SCCA", the program's file name (at 0x10,
        // up to 29 letters), where the list of files it used starts (0x64) and how long it is (0x68), and its last 8 run
        // times (0x80). The program's own path is the listed file with its name.
        public static Entry Parse(byte[] b, Dictionary<string, string> drives)
        {
            if (b == null || b.Length < 0xC0 || b[4] != 'S' || b[5] != 'C' || b[6] != 'C' || b[7] != 'A') return null;
            uint ver = U32(b, 0);
            if (ver != 26 && ver != 30 && ver != 31) return null;
            string exe = Encoding.Unicode.GetString(b, 0x10, 60);
            int z = exe.IndexOf('\0');
            if (z >= 0) exe = exe.Substring(0, z);
            if (exe.Length == 0) return null;
            int off = (int)U32(b, 0x64), size = (int)U32(b, 0x68);
            if (off <= 0 || size <= 0 || (long)off + size > b.Length) return null;
            DateTime last = DateTime.MinValue, now = DateTime.Now.AddDays(1), oldest = new DateTime(2012, 1, 1);
            for (int i = 0; i < 8; i++)
            {
                long ft = BitConverter.ToInt64(b, 0x80 + i * 8);
                if (ft <= 0) continue;
                DateTime t;
                try { t = DateTime.FromFileTime(ft); } catch { continue; }
                if (t > oldest && t < now && t > last) last = t;
            }
            if (last == DateTime.MinValue) return null;
            foreach (var name in Encoding.Unicode.GetString(b, off, size).Split('\0'))
            {
                int slash = name.LastIndexOf('\\');
                if (slash < 0) continue;
                string file = name.Substring(slash + 1);
                bool same = file.Equals(exe, StringComparison.OrdinalIgnoreCase) || (exe.Length >= 29 && file.StartsWith(exe, StringComparison.OrdinalIgnoreCase));
                if (!same) continue;
                var m = Volume.Match(name);
                string drive;
                if (!m.Success || !drives.TryGetValue(m.Groups[1].Value, out drive)) return null;   // a drive that isn't here now
                return new Entry { Exe = exe, Path = drive + m.Groups[2].Value, Last = last };
            }
            return null;
        }
    }
}
