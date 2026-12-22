using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace PCTuner
{
    // A drive's own temperature, asked the documented way (IOCTL_STORAGE_QUERY_PROPERTY). Only the property is read: the
    // drive is opened without any rights to its contents, so it needs no administrator.
    static class DriveHeat
    {
        internal class Drive { public int Number, Bus; public string Name; public double Warn; }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] input, int inSize, byte[] output, int outSize, out int got, IntPtr overlapped);
        const uint QueryProperty = 0x2D1400;
        const int DeviceProperty = 0, SeekProperty = 7, DeviceTemperature = 52, NVMe = 17;

        static byte[] Ask(int drive, int property)
        {
            using (var h = CreateFileW(@"\\.\PhysicalDrive" + drive, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) return null;
                var q = new byte[12]; BitConverter.GetBytes(property).CopyTo(q, 0);
                var o = new byte[1024]; int got;
                return DeviceIoControl(h, QueryProperty, q, q.Length, o, o.Length, out got, IntPtr.Zero) && got > 0 ? o : null;
            }
        }

        // The hottest sensor and the drive's own warning temperature. -32768 stands for "not reported".
        internal static double? Hottest(byte[] o, out double warn)
        {
            warn = 0;
            if (o == null || o.Length < 40) return null;
            short w = BitConverter.ToInt16(o, 10); if (w >= 50 && w <= 120) warn = w;
            double? high = null;
            int n = Math.Min((int)BitConverter.ToUInt16(o, 12), (o.Length - 24) / 16);
            for (int i = 0; i < n; i++)
            {
                short t = BitConverter.ToInt16(o, 24 + i * 16 + 2);
                if (t > -20 && t < 130 && t != 0 && (!high.HasValue || t > high)) high = t;   // some drives answer 0 for "I don't know"
            }
            return high;
        }

        public static double? Read(int drive) { double w; return Read(drive, out w); }
        public static double? Read(int drive, out double warn)
        {
            warn = 0;
            try { return Hottest(Ask(drive, DeviceTemperature), out warn); } catch { return null; }
        }

        // The number of the drive a letter is on ("C:\"), or -1.
        internal static int NumberOf(string root)
        {
            try
            {
                using (var h = CreateFileW(@"\\.\" + root.TrimEnd('\\'), 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                {
                    if (h.IsInvalid) return -1;
                    var o = new byte[12]; int got;
                    return DeviceIoControl(h, 0x2D1080, null, 0, o, o.Length, out got, IntPtr.Zero) && got >= 8 ? BitConverter.ToInt32(o, 4) : -1;
                }
            }
            catch { return -1; }
        }

        // "NVMe SSD", "SSD", "Hard disk", "USB drive", "Memory card" or "" (a virtual drive, or one that doesn't say).
        public static string KindOf(string root)
        {
            try
            {
                int n = NumberOf(root); if (n < 0) return "";
                var d = Ask(n, DeviceProperty); if (d == null) return "";
                return Kind(BitConverter.ToInt32(d, 28), Ask(n, SeekProperty));
            }
            catch { return ""; }
        }

        internal static string Kind(int bus, byte[] seek)
        {
            if (bus == 7) return "USB drive";
            if (bus == 12 || bus == 13) return "Memory card";
            if (bus == 14 || bus == 15) return "";
            if (bus == NVMe) return "NVMe SSD";
            return seek == null || seek.Length < 9 ? "" : seek[8] != 0 ? "Hard disk" : "SSD";   // whether it has to move a head to read
        }

        static string Text(byte[] o, int at)
        {
            int off = BitConverter.ToInt32(o, at);
            if (off <= 0 || off >= o.Length) return "";
            int end = Array.IndexOf(o, (byte)0, off); if (end < 0) end = o.Length;
            return Encoding.ASCII.GetString(o, off, end - off).Trim();
        }

        // The NVMe drives that tell their temperature. Hard disks are left alone: asking one every second would keep it
        // awake, and they take up to half a second to answer.
        public static List<Drive> Fast()
        {
            var l = new List<Drive>();
            for (int i = 0; i < 32; i++)
                try
                {
                    var o = Ask(i, DeviceProperty);
                    if (o == null || BitConverter.ToInt32(o, 28) != NVMe) continue;
                    double warn; if (!Read(i, out warn).HasValue) continue;
                    string name = (Text(o, 12) + " " + Text(o, 16)).Trim();
                    l.Add(new Drive { Number = i, Bus = NVMe, Name = name, Warn = warn > 0 ? warn : 80 });
                }
                catch { }
            return l;
        }
    }
}
