using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace PCTuner
{
    // How busy an NVIDIA card is, from its own driver. Windows' counter misses part of the work when a program hands it over in
    // big pieces. No administrator needed; without an NVIDIA driver this says nothing.
    static class Nvidia
    {
        [StructLayout(LayoutKind.Sequential)] struct Use { public uint Gpu, Memory; }
        [DllImport("nvml.dll")] static extern int nvmlInit_v2();
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetCount_v2(out uint n);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint i, out IntPtr card);
        [DllImport("nvml.dll", CharSet = CharSet.Ansi)] static extern int nvmlDeviceGetName(IntPtr card, StringBuilder name, uint size);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr card, out Use u);

        static readonly object gate = new object();
        static Dictionary<string, IntPtr> cards;

        // Percent, or null: not an NVIDIA card, or two of the same (then it isn't known which one is meant).
        public static double? Busy(string name)
        {
            if (string.IsNullOrEmpty(name) || name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) < 0) return null;
            lock (gate)
            {
                try
                {
                    if (cards == null)
                    {
                        cards = new Dictionary<string, IntPtr>(StringComparer.OrdinalIgnoreCase); uint n;
                        if (nvmlInit_v2() != 0 || nvmlDeviceGetCount_v2(out n) != 0) return null;
                        for (uint i = 0; i < n; i++)
                        {
                            IntPtr h; var s = new StringBuilder(96); if (nvmlDeviceGetHandleByIndex_v2(i, out h) != 0 || nvmlDeviceGetName(h, s, 96) != 0) continue;
                            string key = s.ToString().Trim(); cards[key] = cards.ContainsKey(key) ? IntPtr.Zero : h;
                        }
                    }
                    IntPtr card; Use u;
                    if (!cards.TryGetValue(name.Trim(), out card) || card == IntPtr.Zero || nvmlDeviceGetUtilizationRates(card, out u) != 0) return null;
                    return u.Gpu;
                }
                catch (DllNotFoundException) { cards = new Dictionary<string, IntPtr>(); return null; }
                catch (EntryPointNotFoundException) { cards = new Dictionary<string, IntPtr>(); return null; }
            }
        }
    }
}
