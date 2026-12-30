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

        [DllImport("nvml.dll")] static extern int nvmlDeviceGetClockInfo(IntPtr card, int kind, out uint mhz);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetMaxClockInfo(IntPtr card, int kind, out uint mhz);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetPowerUsage(IntPtr card, out uint milliwatts);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetEnforcedPowerLimit(IntPtr card, out uint milliwatts);

        static readonly object gate = new object();
        static Dictionary<string, IntPtr> cards;

        // Percent, or null: not an NVIDIA card, or two of the same (then it isn't known which one is meant).
        public static double? Busy(string name) { return Ask(name, card => { Use u; return nvmlDeviceGetUtilizationRates(card, out u) != 0 ? (double?)null : u.Gpu; }); }

        // How much of what the card can do is really asked of it. A card with little to do runs slowly to save power, and is "85% busy"
        // at half its speed. busy: percent, from Windows or the driver. null: the driver doesn't say.
        public static double? Effort(string name, double? busy)
        {
            if (!busy.HasValue) return null; return Ask(name, card => { uint now, max, watts, limit; if (nvmlDeviceGetClockInfo(card, 0, out now) != 0 || nvmlDeviceGetMaxClockInfo(card, 0, out max) != 0) return null; if (nvmlDeviceGetPowerUsage(card, out watts) != 0 || nvmlDeviceGetEnforcedPowerLimit(card, out limit) != 0) watts = limit = 0; return Effort(busy.Value, now, max, watts, limit); });
        }
        // The highest speed in the driver's list is never reached under load: about 87% of it is. Whichever says more counts, speed or power.
        internal static double Effort(double busy, double mhz, double max, double watts, double limit) { double a = max > 0 && mhz > 0 ? busy * Math.Min(1, mhz / (max * 0.87)) : busy; return Math.Min(100, Math.Max(a, limit > 0 ? 100 * watts / limit : 0)); }

        static double? Ask(string name, Func<IntPtr, double?> what)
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
                    IntPtr card; return cards.TryGetValue(name.Trim(), out card) && card != IntPtr.Zero ? what(card) : null;
                }
                catch (DllNotFoundException) { cards = new Dictionary<string, IntPtr>(); return null; }
                catch (EntryPointNotFoundException) { cards = new Dictionary<string, IntPtr>(); return null; }
            }
        }
    }
}
