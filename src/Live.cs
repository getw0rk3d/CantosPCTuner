using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // One look at the whole PC. A null is something this PC doesn't report.
    class LiveNow
    {
        public DateTime At;
        public double? Cpu, Mem, Gpu, Temp, Disk, Ssd;   // percent, and °C
        public double? Effort;                      // how much of what the graphics card can do is asked of it, in percent (Nvidia.cs); null: not told
        public double? Ghz, Watts;                  // the processor's speed now, and what the whole chip uses
        public double? Down, Up;                    // bits per second
        public double? Fps;                         // pictures per second of the program in front, for the Mini view
        public long MemUsed, MemTotal, GpuUsed, GpuTotal;
        public string Drive; public double DriveBytes;
    }

    // A graphics card Windows lists, with memory of its own or built into the processor (the software one is left out).
    class LiveGpu { public string Name, Luid; public uint Low; public int High; public long Memory; }

    // Reads it all without administrator or a driver: processor and memory from Windows, the drives and the graphics card from
    // the counters Task Manager uses, and the graphics card's temperature from its own driver, through Windows.
    class LiveMeter : IDisposable
    {
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhOpenQuery(string source, IntPtr user, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr buffer);

        [StructLayout(LayoutKind.Sequential)] struct AdapterInfo { public uint Handle, LuidLow; public int LuidHigh; public uint Sources; public int Precise; }
        [StructLayout(LayoutKind.Sequential)] struct EnumAdapters { public uint Count; public IntPtr List; }
        [StructLayout(LayoutKind.Sequential)] struct OpenLuid { public uint Low; public int High; public uint Handle; }
        [StructLayout(LayoutKind.Sequential)] struct AdapterQuery { public uint Handle; public int Type; public IntPtr Data; public uint Size; }
        [StructLayout(LayoutKind.Sequential)] struct CloseAdapter { public uint Handle; }
        // D3DKMT_ADAPTER_PERFDATA: power in tenths of a percent, temperature in tenths of a degree.
        [StructLayout(LayoutKind.Sequential)] struct PerfData { public uint Index; public ulong MemHz, MaxHz, MaxHzOc, MemBytes, PcieBytes; public uint FanRpm, Power, Temperature; public byte State; }
        [DllImport("gdi32.dll")] static extern int D3DKMTEnumAdapters2(ref EnumAdapters e);
        [DllImport("gdi32.dll")] static extern int D3DKMTOpenAdapterFromLuid(ref OpenLuid o);
        [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref AdapterQuery q);
        [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref CloseAdapter c);
        const int SegmentSize = 3, RegistryInfo = 8, AdapterType = 15, AdapterPerf = 62;

        IntPtr query, engines, gpuMemory, diskIdle, diskBytes, faster, normal, power;
        long idle0, busy0;
        bool first = true;
        string netId; long down0, up0; DateTime netAt, netLooked;
        NetworkInterface net;
        readonly object gate = new object();

        public readonly List<LiveGpu> Gpus;
        public LiveGpu Gpu;   // the one shown
        public readonly List<DriveHeat.Drive> Ssds;   // the NVMe drives that tell their temperature
        public DriveHeat.Drive Hot;                   // the warmest of them at the last look
        public double Normal;                         // the processor's normal speed in GHz, which it can always keep; 0 = not told

        public LiveMeter()
        {
            try { Gpus = FindGpus(); } catch (Exception ex) { Util.Log("Live: graphics cards: " + ex.Message); Gpus = new List<LiveGpu>(); }
            Gpu = Gpus.OrderByDescending(g => g.Memory).FirstOrDefault();
            Ssds = DriveHeat.Fast();
            Hot = Ssds.FirstOrDefault();
            try
            {
                if (PdhOpenQuery(null, IntPtr.Zero, out query) != 0) { query = IntPtr.Zero; return; }
                PdhAddEnglishCounter(query, @"\PhysicalDisk(*)\% Idle Time", IntPtr.Zero, out diskIdle);
                PdhAddEnglishCounter(query, @"\PhysicalDisk(*)\Disk Bytes/sec", IntPtr.Zero, out diskBytes);
                PdhAddEnglishCounter(query, @"\Processor Information(_Total)\% Processor Performance", IntPtr.Zero, out faster);
                PdhAddEnglishCounter(query, @"\Processor Information(_Total)\Processor Frequency", IntPtr.Zero, out normal);
                PdhAddEnglishCounter(query, @"\Energy Meter(*)\Power", IntPtr.Zero, out power);   // not every PC has it
                if (Gpus.Count > 0)
                {
                    PdhAddEnglishCounter(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out engines);
                    PdhAddEnglishCounter(query, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out gpuMemory);
                }
            }
            catch (Exception ex) { Util.Log("Live: counters: " + ex.Message); }
        }

        public void Dispose() { lock (gate) { if (query != IntPtr.Zero) PdhCloseQuery(query); query = IntPtr.Zero; } }

        // The processor's idle and total time so far, and how busy it has been since then in percent (-1: not known).
        internal static long[] Times() { long i, k, u; return GetSystemTimes(out i, out k, out u) ? new[] { i, k + u } : null; }
        internal static double Spent(long[] from)
        {
            var t = Times(); if (t == null || from == null) return -1;
            return t[1] <= from[1] ? -1 : Pct(100.0 * (1 - (double)(t[0] - from[0]) / (t[1] - from[1])));
        }

        // Everything but memory is measured between two looks, so the first one leaves those empty.
        public LiveNow Read()
        {
            lock (gate)
            {
                var n = new LiveNow { At = DateTime.Now };
                long idle, kernel, user;
                if (GetSystemTimes(out idle, out kernel, out user))
                {
                    long all = kernel + user;   // the kernel time includes the idle time
                    if (!first && all > busy0) n.Cpu = Pct(100.0 * (1 - (double)(idle - idle0) / (all - busy0)));
                    idle0 = idle; busy0 = all;
                }
                var m = Running.Memory();
                if (m[0] > 0) { n.MemTotal = m[0]; n.MemUsed = m[1]; n.Mem = Pct(100.0 * m[1] / m[0]); }
                if (query != IntPtr.Zero && PdhCollectQueryData(query) == 0 && !first)
                {
                    var idles = Values(diskIdle);
                    string busiest = Busiest(idles);
                    if (busiest != null)
                    {
                        n.Drive = Letters(busiest); n.Disk = Pct(100 - idles[busiest]);
                        double b; if (Values(diskBytes).TryGetValue(busiest, out b)) n.DriveBytes = b;
                    }
                    double mhz = Values(normal).Values.FirstOrDefault(), pct = Values(faster).Values.FirstOrDefault();
                    if (mhz > 0 && pct > 0) { Normal = mhz / 1000; n.Ghz = mhz / 1000 * pct / 100; }
                    n.Watts = Chip(Values(power));
                    var g = Gpu;
                    if (g != null)
                    {
                        var use = Values(engines);
                        if (use.Count > 0) n.Gpu = GpuUse(use, g.Luid);   // no counters at all: not known, which isn't 0%
                        double? own = Nvidia.Busy(g.Name); if (own.HasValue && !(n.Gpu > own)) n.Gpu = own; n.Effort = Nvidia.Effort(g.Name, n.Gpu);
                        double used = Values(gpuMemory).Where(k => k.Key.IndexOf(g.Luid, StringComparison.OrdinalIgnoreCase) >= 0).Sum(k => k.Value);
                        n.GpuUsed = (long)used; n.GpuTotal = g.Memory;
                    }
                }
                if (Gpu != null) n.Temp = Temperature(Gpu);
                foreach (var s in Ssds)
                {
                    double? t = DriveHeat.Read(s.Number);
                    if (t.HasValue && (!n.Ssd.HasValue || t > n.Ssd)) { n.Ssd = t; Hot = s; }
                }
                Network(n);
                first = false;
                return n;
            }
        }

        static double Pct(double v) { return Math.Max(0, Math.Min(100, v)); }

        // The whole processor chip in watts ("RAPL_Package0_PKG", counted in thousandths); a PC can have more than one.
        internal static double? Chip(Dictionary<string, double> meters)
        {
            var l = meters.Where(k => k.Key.EndsWith("_PKG", StringComparison.OrdinalIgnoreCase) && k.Value > 0).ToList();
            return l.Count == 0 ? (double?)null : l.Sum(k => k.Value) / 1000;
        }

        static Dictionary<string, double> Values(IntPtr counter)
        {
            var d = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            if (counter == IntPtr.Zero) return d;
            for (int tries = 0; tries < 3; tries++)
            {
                uint size = 0, count;
                if (PdhGetFormattedCounterArray(counter, 0x200 /* PDH_FMT_DOUBLE */, ref size, out count, IntPtr.Zero) != 0x800007D2 /* PDH_MORE_DATA */ || size == 0) return d;
                IntPtr buf = Marshal.AllocHGlobal((int)size);
                try
                {
                    uint r = PdhGetFormattedCounterArray(counter, 0x200, ref size, out count, buf);
                    if (r == 0x800007D2) continue;   // it grew in between
                    if (r != 0) return d;
                    for (int i = 0; i < count; i++)
                    {
                        IntPtr e = buf + i * 24;   // name, status, value (x64)
                        int status = Marshal.ReadInt32(e, 8);
                        if (status != 0 && status != 1) continue;
                        string name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(e)) ?? "";
                        double was; d.TryGetValue(name, out was);
                        d[name] = was + BitConverter.Int64BitsToDouble(Marshal.ReadInt64(e, 16));
                    }
                    return d;
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            return d;
        }

        // "1 C: D:" → the drive that's busiest now (the least idle one), never the total.
        internal static string Busiest(Dictionary<string, double> idle)
        {
            return idle.Where(k => k.Key != "_Total").OrderBy(k => k.Value).ThenByDescending(k => k.Key.Contains(Util.WinDrive)).Select(k => k.Key).FirstOrDefault();
        }

        internal static string Letters(string instance)
        {
            string l = string.Join(" ", Regex.Matches(instance, @"[A-Za-z]:").Cast<Match>().Select(m => m.Value.ToUpperInvariant()));
            return l.Length > 0 ? l : L.F("Drive {0}", instance.Trim());
        }

        // A graphics card has several engines (3D, copy, video…), each used by many programs. Like Task Manager: add up the
        // programs on each engine, then take the busiest engine.
        internal static double GpuUse(Dictionary<string, double> engines, string luid)
        {
            var sums = new Dictionary<string, double>();
            foreach (var k in engines)
            {
                int at = k.Key.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
                if (at < 0 || k.Key.IndexOf(luid, StringComparison.OrdinalIgnoreCase) < 0) continue;
                string engine = k.Key.Substring(at).ToLowerInvariant();
                double was; sums.TryGetValue(engine, out was);
                sums[engine] = was + k.Value;
            }
            return sums.Count == 0 ? 0 : Pct(sums.Values.Max());
        }

        static int Ask(uint adapter, int type, IntPtr data, int size)
        {
            for (int i = 0; i < size; i++) Marshal.WriteByte(data, i, 0);
            var q = new AdapterQuery { Handle = adapter, Type = type, Data = data, Size = (uint)size };
            return D3DKMTQueryAdapterInfo(ref q);
        }

        static List<LiveGpu> FindGpus()
        {
            var list = new List<LiveGpu>();
            var e = new EnumAdapters();
            if (D3DKMTEnumAdapters2(ref e) != 0 || e.Count == 0) return list;
            int each = Marshal.SizeOf(typeof(AdapterInfo));
            e.List = Marshal.AllocHGlobal(each * (int)e.Count);
            IntPtr buf = Marshal.AllocHGlobal(4160);
            try
            {
                if (D3DKMTEnumAdapters2(ref e) != 0) return list;
                for (int i = 0; i < e.Count; i++)
                {
                    var a = (AdapterInfo)Marshal.PtrToStructure(e.List + i * each, typeof(AdapterInfo));
                    var g = new LiveGpu { Low = a.LuidLow, High = a.LuidHigh, Luid = "luid_0x" + a.LuidHigh.ToString("X8") + "_0x" + a.LuidLow.ToString("X8") };
                    bool software = Ask(a.Handle, AdapterType, buf, 4) == 0 && (Marshal.ReadInt32(buf) & 4) != 0;
                    if (Ask(a.Handle, SegmentSize, buf, 24) == 0) g.Memory = Marshal.ReadInt64(buf);
                    if (Ask(a.Handle, RegistryInfo, buf, 2080) == 0) g.Name = (Marshal.PtrToStringUni(buf) ?? "").Trim();
                    var c = new CloseAdapter { Handle = a.Handle };
                    D3DKMTCloseAdapter(ref c);
                    // The same card can be listed more than once.
                    if (!software && !string.IsNullOrEmpty(g.Name) && list.All(x => x.Luid != g.Luid)) list.Add(g);
                }
            }
            finally { Marshal.FreeHGlobal(buf); Marshal.FreeHGlobal(e.List); }
            return list;
        }

        static double? Temperature(LiveGpu g)
        {
            var o = new OpenLuid { Low = g.Low, High = g.High };
            if (D3DKMTOpenAdapterFromLuid(ref o) != 0) return null;
            int size = Marshal.SizeOf(typeof(PerfData));
            IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                if (Ask(o.Handle, AdapterPerf, buf, size) != 0) return null;
                double t = ((PerfData)Marshal.PtrToStructure(buf, typeof(PerfData))).Temperature / 10.0;
                return t > 0 && t < 150 ? (double?)t : null;   // 0: the driver doesn't say
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
                var c = new CloseAdapter { Handle = o.Handle };
                D3DKMTCloseAdapter(ref c);
            }
        }

        // The connection that leads to the internet; looked up again now and then, since Wi-Fi and cable can take turns.
        void Network(LiveNow n)
        {
            try
            {
                if (net == null || (n.At - netLooked).TotalSeconds > 10 || n.At < netLooked)
                {
                    net = NetCheck.Way(); netLooked = n.At;
                    if (net != null && net.Id != netId) { netId = net.Id; netAt = DateTime.MinValue; }
                }
                if (net == null) { netId = null; return; }
                var s = net.GetIPv4Statistics();   // all of its traffic, IPv6 too
                double secs = (n.At - netAt).TotalSeconds;
                if (netAt != DateTime.MinValue && secs > 0.2 && s.BytesReceived >= down0 && s.BytesSent >= up0)
                {
                    n.Down = (s.BytesReceived - down0) * 8 / secs;
                    n.Up = (s.BytesSent - up0) * 8 / secs;
                }
                down0 = s.BytesReceived; up0 = s.BytesSent; netAt = n.At;
            }
            catch { net = null; netAt = DateTime.MinValue; }
        }
    }

    // One row of the window: a name, the number now, a line of details and its graph.
    class LiveRow : Control
    {
        public string Head = "", Value = "—", Detail = "";
        public Color ValueColor = Theme.Text;
        public Func<LiveNow, double?> Pick, Pick2;   // Pick2: a second, thinner line (uploads)
        public bool Fits;                            // the graph's top follows the highest value (internet), instead of 100
        public double Least = 1e6;                   // the lowest top it may get (1 Mbps)
        public Func<double, string> TopText;
        List<LiveNow> data = new List<LiveNow>();
        DateTime to; double seconds = 60;

        public LiveRow(string head)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Head = L.T(head); BackColor = Theme.Panel; Font = Theme.Base; Dock = DockStyle.Fill; Margin = new Padding(0, 0, 0, Ui.S(8));
            AccessibleRole = AccessibleRole.Graphic; AccessibleName = Head;
        }

        public void Set(List<LiveNow> samples, DateTime end, double span)
        {
            data = samples; to = end; seconds = span;
            AccessibleDescription = Value + ". " + Detail;
            Invalidate();
        }

        // 1, 2 or 5 followed by zeros: a graph's top that doesn't jump about.
        internal static double Nice(double v, double least)
        {
            double top = least;
            foreach (double step in Steps(least)) { top = step; if (step >= v) break; }
            return top;
        }

        static IEnumerable<double> Steps(double from)
        {
            for (double d = from; d < 1e15; d *= 10) { yield return d; yield return d * 2; yield return d * 5; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int pad = Ui.S(12), left = Math.Min(Ui.S(300), Width * 2 / 5), line = Font.Height + Ui.S(3);
            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.Left | TextFormatFlags.Top;
            int y = Math.Max(Ui.S(4), (Height - line * 2 - Theme.Bold.Height - Ui.S(8)) / 2);
            TextRenderer.DrawText(g, Head, Font, new Rectangle(pad, y, left - pad, line), Theme.Muted, flags);
            TextRenderer.DrawText(g, Value, Theme.Bold, new Rectangle(pad, y + line, left - pad, Theme.Bold.Height + Ui.S(4)), ValueColor, flags);
            TextRenderer.DrawText(g, Detail, Font, new Rectangle(pad, y + line + Theme.Bold.Height + Ui.S(5), left - pad, line), Theme.Muted, flags);

            int scale = TopText == null ? 0 : TextRenderer.MeasureText(g, "500 Mbps", Font).Width;   // the scale has its own strip, so no line runs through it
            var box = new Rectangle(left + pad, Ui.S(8), Width - left - pad * 2 - scale, Height - Ui.S(16));
            if (box.Width < Ui.S(40) || box.Height < Ui.S(20)) return;
            using (var b = new SolidBrush(Theme.PanelAlt)) g.FillRectangle(b, box);
            using (var p = new Pen(Theme.Border)) { g.DrawLine(p, box.Left, box.Top + box.Height / 2, box.Right, box.Top + box.Height / 2); g.DrawRectangle(p, box); }
            double top = 100;
            if (Fits)
            {
                double high = 0;
                foreach (var n in data) if ((to - n.At).TotalSeconds <= seconds) high = Math.Max(high, Math.Max(Pick(n) ?? 0, Pick2 == null ? 0 : Pick2(n) ?? 0));
                top = Nice(high, Least);
            }
            g.SetClip(box);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Draw(g, box, Pick, top, Theme.Accent, Ui.S(2), true);
            if (Pick2 != null) Draw(g, box, Pick2, top, Theme.Muted, Math.Max(1, Ui.S(1)), false);
            g.SmoothingMode = SmoothingMode.Default;
            g.ResetClip();
            if (TopText != null)
                TextRenderer.DrawText(g, TopText(top), Font, new Rectangle(box.Right + Ui.S(6), box.Top - Ui.S(3), scale + pad - Ui.S(8), line), Theme.Muted, TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.Top);
        }

        // The line, broken where nothing was measured (the PC slept, the connection was gone).
        void Draw(Graphics g, Rectangle box, Func<LiveNow, double?> pick, double top, Color color, float width, bool fill)
        {
            var run = new List<PointF>();
            DateTime last = DateTime.MinValue;
            using (var pen = new Pen(color, width) { LineJoin = LineJoin.Round })
            using (var soft = new SolidBrush(Color.FromArgb(Theme.Light ? 38 : 60, color)))
            {
                Action flush = () =>
                {
                    if (run.Count > 1)
                    {
                        if (fill)
                        {
                            var area = new List<PointF>(run);
                            area.Add(new PointF(run[run.Count - 1].X, box.Bottom)); area.Add(new PointF(run[0].X, box.Bottom));
                            g.FillPolygon(soft, area.ToArray());
                        }
                        g.DrawLines(pen, run.ToArray());
                    }
                    run.Clear();
                };
                foreach (var n in data)
                {
                    double ago = (to - n.At).TotalSeconds;
                    if (ago > seconds + 3) continue;
                    double? v = pick(n);
                    if (!v.HasValue || (last != DateTime.MinValue && (n.At - last).TotalSeconds > 4)) flush();
                    last = n.At;
                    if (!v.HasValue) continue;
                    var at = new PointF((float)(box.Right - ago / seconds * box.Width), (float)(box.Bottom - 1 - Math.Min(1, v.Value / top) * (box.Height - Ui.S(3))));
                    // Two hours are more looks than pixels: each pixel keeps its highest one, so a short peak still shows.
                    if (seconds > box.Width && run.Count > 1 && (int)run[run.Count - 1].X == (int)at.X) { if (at.Y < run[run.Count - 1].Y) run[run.Count - 1] = new PointF(run[run.Count - 1].X, at.Y); }
                    else run.Add(at);
                }
                flush();
            }
        }
    }

    // Start-up apps → Running now, This PC and Gaming → Live graphs. Its own window, so it can stay beside a game or on another screen.
    class LiveDialog : Form
    {
        static readonly int[] Spans = { 60, 300, 1800, 7200 };
        const int Keep = 7230;
        internal const double HotGpu = 85;
        static LiveDialog open;

        readonly LiveMeter meter;
        readonly LiveRow cpu, mem, gpu, temp, disk, ssd, web;
        readonly TableLayoutPanel rows;
        readonly ComboBox span, card;
        readonly CheckBox top;
        readonly Label note;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 1000 };
        List<LiveNow> data = new List<LiveNow>();
        double? hiCpu, hiGpu, hiTemp, hiSsd, hiDown, hiUp;   // since the window opened, or Start over
        bool busy, tempSeen, ssdSeen;

        public static void Open()
        {
            if (open == null || open.IsDisposed) { open = new LiveDialog(null, null); open.Show(); return; }
            if (open.mini != null) open.Big();
            if (open.WindowState == FormWindowState.Minimized) open.WindowState = FormWindowState.Normal;
            open.Activate();
        }
        internal static void Strip() { Open(); if (open.mini == null) open.Small(); }   // from the icon by the clock

        // The strip instead of the window, and back.
        LiveMini mini;
        internal LiveMini Mini { get { return mini; } }
        internal void Small()
        {
            if (mini != null) return;
            if (Power.Armed) Task.Run(() => Fps.Hold("mini"));   // needs administrator; without it there's no FPS part
            mini = new LiveMini(Big); if (data.Count > 0) mini.Set(data[data.Count - 1], GpuName != null, tempSeen);
            var m = mini; m.FormClosed += (s, e) => { if (mini == m && e.CloseReason == CloseReason.UserClosing) Big(); };
            mini.Show(); Hide();
        }
        protected override void OnFormClosed(FormClosedEventArgs e) { var m = mini; mini = null; if (m != null) { m.Close(); Task.Run(() => Fps.Free("mini")); } base.OnFormClosed(e); }
        internal void Big()
        {
            var m = mini; mini = null; if (IsDisposed) return;
            Show(); Fill(); if (m != null) m.Close(); Task.Run(() => Fps.Free("mini"));
        }

        // sample: the picture test's made-up minutes; nothing is measured then.
        internal LiveDialog(List<LiveNow> sample, string sampleGpu)
        {
            Text = L.T("Live graphs"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            StartPosition = FormStartPosition.CenterScreen;
            var room = Ui.Room(this).Size;
            ClientSize = new Size(Ui.S(820), Math.Min(Ui.S(700), room.Height - Ui.S(60))); MinimumSize = new Size(Ui.S(800), Math.Min(Ui.S(700), room.Height - Ui.S(20)));
            meter = sample == null ? new LiveMeter() : null;

            cpu = new LiveRow("Processor") { Pick = n => n.Cpu, TopText = Percent };
            mem = new LiveRow("Memory") { Pick = n => n.Mem, TopText = Percent };
            gpu = new LiveRow("Graphics card") { Pick = n => n.Gpu, TopText = Percent };
            temp = new LiveRow("Graphics card temperature") { Pick = n => n.Temp, TopText = v => v.ToString("0") + " °C" };
            disk = new LiveRow("Busiest drive") { Pick = n => n.Disk, TopText = Percent };
            ssd = new LiveRow("SSD temperature") { Pick = n => n.Ssd, TopText = v => v.ToString("0") + " °C" };
            web = new LiveRow("Internet") { Pick = n => n.Down, Pick2 = n => n.Up, Fits = true, TopText = Speed };
            rows = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Bg, Padding = new Padding(Ui.S(16), Ui.S(14), Ui.S(16), 0) };
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(rows);

            note = new Label { UseMnemonic = false, Dock = DockStyle.Bottom, AutoSize = false, Height = Ui.S(44), ForeColor = Theme.Muted, Padding = new Padding(Ui.S(16), 0, Ui.S(16), 0),
                               Text = L.T("The highest values are kept while this window is open, also when it's minimized: play for a while, then look. Windows doesn't tell programs the processor's temperature.") };
            note.Resize += (s, e) => { int h = TextRenderer.MeasureText(note.Text, note.Font, new Size(Math.Max(50, note.Width - note.Padding.Horizontal), 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + Ui.S(8); if (note.Height != h) note.Height = h; };
            Controls.Add(note);
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), 0) };
            bar.Controls.Add(Ui.Btn("Close", (s, e) => Close()));
            bar.Controls.Add(Ui.Btn("Start over", (s, e) => { data = new List<LiveNow>(); hiCpu = hiGpu = hiTemp = hiSsd = hiDown = hiUp = null; Fill(); }));
            bar.Controls.Add(Ui.Btn("Save the numbers", (s, e) => Save()));
            bar.Controls.Add(Ui.Btn("Mini view", (s, e) => Small()));
            span = Ui.Combo(130);
            foreach (int s in Spans) span.Items.Add(s == 60 ? L.T("1 minute") : s < 3600 ? L.F("{0} minutes", s / 60) : L.F("{0} hours", s / 3600));
            span.AccessibleName = L.T("How much time the graphs show");
            span.SelectedIndex = Math.Max(0, Array.IndexOf(Spans, Settings.LiveSpan));
            span.SelectedIndexChanged += (s, e) => { if (!Program.Testing) Settings.LiveSpan = Spans[span.SelectedIndex]; Fill(); };
            bar.Controls.Add(span);
            card = Ui.Combo(220);
            card.AccessibleName = L.T("Which graphics card");
            if (meter != null) foreach (var g in meter.Gpus) card.Items.Add(g.Name);
            card.Visible = card.Items.Count > 1;   // a laptop's built-in and gaming cards
            if (card.Visible)
            {
                MinimumSize = new Size(Ui.S(960), MinimumSize.Height); Width = Math.Max(Width, Ui.S(980));   // room for one more list in the bar
                card.SelectedIndex = meter.Gpus.IndexOf(meter.Gpu);
                card.SelectedIndexChanged += (s, e) =>
                {
                    meter.Gpu = meter.Gpus[card.SelectedIndex];
                    foreach (var n in data) { n.Gpu = null; n.Temp = null; }   // the other card's
                    hiGpu = hiTemp = null; tempSeen = false; Rows(); Fill();
                };
            }
            bar.Controls.Add(card);
            top = Ui.Chk("Keep on top", Settings.LiveTop);
            top.Margin = new Padding(Ui.S(4), Ui.S(9), Ui.S(12), 0);
            Ui.TipOn(top, "Stays above other windows. Over a game, that works when the game runs in a window or borderless, not in exclusive full screen.");
            top.CheckedChanged += (s, e) => { TopMost = top.Checked; if (!Program.Testing) Settings.LiveTop = top.Checked; };
            TopMost = top.Checked && !Program.Testing;
            bar.Controls.Add(top);
            Controls.Add(bar);
            rows.BringToFront();

            gpuName = sample != null ? sampleGpu : null;
            ssdName = sample != null ? "WD_BLACK SN850 2TB" : null;
            if (sample != null) { foreach (var n in sample) Take(n); Rows(); Fill(); return; }
            Rows(); Fill();
            tick.Tick += async (s, e) => await Tick();
            FormClosed += (s, e) => { tick.Stop(); tick.Dispose(); meter.Dispose(); };
            tick.Start();
            var t = Tick();
        }

        readonly string gpuName, ssdName;
        string GpuName { get { return meter == null ? gpuName : meter.Gpu == null ? null : meter.Gpu.Name; } }

        // Rows this PC has nothing for (no graphics card with a driver, no temperature) aren't there at all.
        void Rows()
        {
            var want = new List<LiveRow> { cpu, mem };
            if (GpuName != null) { want.Add(gpu); if (tempSeen) want.Add(temp); }
            want.Add(disk); if (ssdSeen) want.Add(ssd);
            want.Add(web);
            if (rows.Controls.Cast<Control>().SequenceEqual(want)) return;
            rows.SuspendLayout();
            rows.Controls.Clear(); rows.RowStyles.Clear(); rows.RowCount = want.Count;
            for (int i = 0; i < want.Count; i++) { rows.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / want.Count)); rows.Controls.Add(want[i], 0, i); }
            rows.ResumeLayout();
        }

        void Take(LiveNow n)
        {
            data.Add(n);
            if (data.Count > Keep) data.RemoveRange(0, data.Count - Keep);
            if (n.Temp.HasValue) tempSeen = true;
            if (n.Ssd.HasValue) ssdSeen = true;
            hiCpu = Higher(hiCpu, n.Cpu); hiGpu = Higher(hiGpu, n.Gpu); hiTemp = Higher(hiTemp, n.Temp); hiSsd = Higher(hiSsd, n.Ssd); hiDown = Higher(hiDown, n.Down); hiUp = Higher(hiUp, n.Up);
        }

        // Everything measured since the window opened, a line per second, for a spreadsheet.
        void Save()
        {
            var all = data.ToList();
            if (all.Count < 2) return;
            SaveList.Write(this, L.T("Live graphs"), region => Table(all, region, GpuName != null, tempSeen, ssdSeen), all.Count);
        }

        internal static string Table(List<LiveNow> all, System.Globalization.CultureInfo region, bool card, bool warmth, bool drives)
        {
            string sep = SaveList.Separator(region), last = null;
            var cols = new List<KeyValuePair<string, Func<LiveNow, string>>>();
            Action<string, Func<LiveNow, double?>, string> add = (head, pick, form) => cols.Add(new KeyValuePair<string, Func<LiveNow, string>>(head, n => { double? v = pick(n); return v.HasValue ? v.Value.ToString(form, region) : ""; }));
            cols.Add(new KeyValuePair<string, Func<LiveNow, string>>(L.T("Time"), n => n.At.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)));
            add(L.T("Processor") + " (%)", n => n.Cpu, "0");
            if (all.Any(n => n.Ghz.HasValue)) add(L.T("Processor") + " (GHz)", n => n.Ghz, "0.0");
            if (all.Any(n => n.Watts.HasValue)) add(L.T("Processor") + " (W)", n => n.Watts, "0");
            add(L.T("Memory") + " (%)", n => n.Mem, "0");
            if (card) { add(L.T("Graphics card") + " (%)", n => n.Gpu, "0"); add(L.T("Graphics card memory") + " (MB)", n => n.Gpu.HasValue ? (double?)(n.GpuUsed / 1048576.0) : null, "0"); }
            if (warmth) add(L.T("Graphics card temperature") + " (°C)", n => n.Temp, "0");
            cols.Add(new KeyValuePair<string, Func<LiveNow, string>>(L.T("Busiest drive"), n => n.Drive ?? ""));
            add(L.T("Busiest drive") + " (%)", n => n.Disk, "0"); add(L.T("Busiest drive") + " (MB/s)", n => n.Disk.HasValue ? (double?)(n.DriveBytes / 1048576.0) : null, "0.#");
            if (drives) add(L.T("SSD temperature") + " (°C)", n => n.Ssd, "0");
            add(L.T("Download") + " (Mbps)", n => n.Down / 1e6, "0.##"); add(L.T("Upload") + " (Mbps)", n => n.Up / 1e6, "0.##");
            var sb = new System.Text.StringBuilder(string.Join(sep, cols.Select(c => SaveList.Quote(c.Key, sep)))).Append("\r\n");
            foreach (var n in all)
            {
                string line = string.Join(sep, cols.Select(c => SaveList.Quote(c.Value(n), sep)));
                if (line != last) sb.Append(line).Append("\r\n");
                last = line;
            }
            return sb.ToString();
        }

        static double? Higher(double? a, double? b) { return !a.HasValue || b > a ? b : a; }

        async Task Tick()
        {
            if (busy) return;
            busy = true;
            try
            {
                var asked = meter.Gpu;
                var n = await Task.Run(() => meter.Read());
                if (IsDisposed) return;
                if (asked != meter.Gpu) { n.Gpu = null; n.Temp = null; }
                Take(n); Rows();
                if (mini != null) { if (Fps.On) n.Fps = Fps.Front(); mini.Set(n, GpuName != null, tempSeen); }
                else if (WindowState != FormWindowState.Minimized) Fill();
            }
            catch (Exception ex) { Util.Log("Live graphs: " + ex.Message); }
            finally { busy = false; }
        }

        void Fill()
        {
            var n = data.Count > 0 ? data[data.Count - 1] : new LiveNow { At = DateTime.Now };
            Say(cpu, n.Cpu.HasValue ? Percent(n.Cpu.Value) + (n.Ghz.HasValue ? "   " + StressRun.Ghz(n.Ghz.Value) : "") : null, Highest(hiCpu, Percent) + (n.Watts.HasValue ? " · " + n.Watts.Value.ToString("0", L.Culture) + " W" : ""), n.Cpu >= 90);
            Say(mem, n.Mem.HasValue ? Percent(n.Mem.Value) : null, n.MemTotal > 0 ? L.F("{0} of {1}", Util.Size(n.MemUsed), Util.Size(n.MemTotal)) : "", n.Mem >= 90);
            Say(gpu, n.Gpu.HasValue ? Percent(n.Gpu.Value) + (n.GpuTotal > 0 ? "   " + L.F("{0} of {1}", Util.Size(n.GpuUsed), Util.Size(n.GpuTotal)) : "") : null,
                (hiGpu.HasValue ? Highest(hiGpu, Percent) + " · " : "") + GpuName, false);   // a busy graphics card is what a game should do
            Say(temp, n.Temp.HasValue ? Degrees(n.Temp.Value) : null, Highest(hiTemp, Degrees) + (hiTemp >= HotGpu ? " · " + L.T("hot: check its fans and dust") : ""), n.Temp >= HotGpu);
            Say(disk, n.Disk.HasValue ? n.Drive + "  " + Percent(n.Disk.Value) : null, n.Disk.HasValue ? new Rate(n.DriveBytes).ToString() : "", n.Disk >= 90);
            double warn = meter != null && meter.Hot != null ? meter.Hot.Warn : 80;
            Say(ssd, n.Ssd.HasValue ? Degrees(n.Ssd.Value) : null, (hiSsd.HasValue ? Highest(hiSsd, Degrees) + " · " : "") + (hiSsd >= warn ? L.T("too hot: it slows down") : meter != null && meter.Hot != null ? meter.Hot.Name : ssdName), n.Ssd >= warn);
            Say(web, n.Down.HasValue ? "↓ " + Speed(n.Down.Value) + "   ↑ " + Speed(n.Up ?? 0) : null, n.Down.HasValue ? L.F("Highest {0}", "↓ " + Speed(hiDown ?? 0) + "  ↑ " + Speed(hiUp ?? 0)) : L.T(data.Count > 2 ? "No connection" : ""), false);
            double secs = Spans[Math.Max(0, span.SelectedIndex)];
            foreach (var r in new[] { cpu, mem, gpu, temp, disk, ssd, web }) r.Set(data, n.At, secs);
        }

        static string Highest(double? high, Func<double, string> show) { return high.HasValue ? L.F("Highest {0}", show(high.Value)) : ""; }

        static void Say(LiveRow r, string value, string detail, bool? warn) { r.Value = value ?? "—"; r.Detail = detail ?? ""; r.ValueColor = value != null && warn == true ? Theme.Warn : Theme.Text; }

        internal static string Percent(double v) { return v.ToString("0", L.Culture) + "%"; }
        internal static string Degrees(double v) { return v.ToString("0", L.Culture) + " °C"; }

        // Internet speeds in the unit plans are sold in.
        internal static string Speed(double bits)
        {
            double m = bits / 1e6;
            return m >= 1000 ? (m / 1000).ToString("0.#", L.Culture) + " Gbps" : (m > 0 && m < 0.1 ? 0.1 : m).ToString(m < 10 ? "0.#" : "0", L.Culture) + " Mbps";
        }

        internal IEnumerable<LiveRow> Visibles { get { return rows.Controls.Cast<LiveRow>(); } }   // the self-test reads it
    }

    // Live graphs → Mini view: the numbers in one strip above everything else, for beside a game. It never takes the keyboard
    // away from the game, it's dragged with the mouse, and a double-click or its × brings the big window back.
    class LiveMini : Form
    {
        class Part { public string Word, Value, Widest; public bool Warn; }
        List<Part> parts = new List<Part>();
        readonly Action back;
        Point grip; bool held, over;
        Rectangle x;

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08000000 | 0x80 | (Program.Testing ? 0 : 0x8); return c; } }   // no focus, not in Alt+Tab, on top

        internal LiveMini(Action big)
        {
            back = big;
            Text = L.T("Mini view"); AccessibleName = Text; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Panel; ForeColor = Theme.Text; Font = Theme.Bold; Opacity = 0.88; DoubleBuffered = true;
            Set(new LiveNow { At = DateTime.Now }, false, false);
            var p = Settings.LiveMiniAt; Location = p.HasValue ? p.Value : new Point(int.MinValue, 0); Stay();
            MouseDown += (s, e) => { if (e.Button != MouseButtons.Left) return; if (x.Contains(e.Location)) { back(); return; } grip = e.Location; held = true; };
            MouseMove += (s, e) => { bool on = x.Contains(e.Location); if (on != over) { over = on; Invalidate(); } Cursor = on ? Cursors.Hand : Cursors.SizeAll; if (held) Location = new Point(Left + e.X - grip.X, Top + e.Y - grip.Y); };
            MouseUp += (s, e) => { if (!held) return; held = false; Stay(); if (!Program.Testing) Settings.LiveMiniAt = Location; };
            MouseLeave += (s, e) => { over = false; Invalidate(); };
            MouseDoubleClick += (s, e) => { if (e.Button == MouseButtons.Left && !x.Contains(e.Location)) back(); };
        }

        // Whole on a screen that's there: the one it was on may be gone.
        internal void Stay()
        {
            bool there = Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(new Rectangle(Left, Top, Width, Height)));
            var a = there ? Screen.FromRectangle(Bounds).Bounds : Screen.PrimaryScreen.WorkingArea;
            Location = there ? new Point(Math.Max(a.Left, Math.Min(a.Right - Width, Left)), Math.Max(a.Top, Math.Min(a.Bottom - Height, Top))) : new Point(a.Right - Width - Ui.S(12), a.Top + Ui.S(12));
        }

        internal void Set(LiveNow n, bool card, bool warmth)
        {
            var l = new List<Part>(); if (Fps.On || n.Fps.HasValue) l.Add(new Part { Word = "FPS", Value = n.Fps.HasValue ? n.Fps.Value.ToString("0", L.Culture) : "—", Widest = "888" });
            Func<double?, string> pc = v => v.HasValue ? LiveDialog.Percent(v.Value) : "—";
            l.Add(new Part { Word = "CPU", Value = pc(n.Cpu), Widest = "100%", Warn = n.Cpu >= 95 });
            if (card) l.Add(new Part { Word = "GPU", Value = pc(n.Gpu) + (warmth ? "  " + (n.Temp.HasValue ? n.Temp.Value.ToString("0", L.Culture) + "°" : "—") : ""), Widest = warmth ? "100%  100°" : "100%", Warn = n.Temp >= LiveDialog.HotGpu });
            l.Add(new Part { Word = "RAM", Value = pc(n.Mem), Widest = "100%", Warn = n.Mem >= 90 });
            l.Add(new Part { Word = "↓", Value = n.Down.HasValue ? LiveDialog.Speed(n.Down.Value) : "—", Widest = "888 Mbps" });
            parts = l;
            int w = Ui.S(10) + parts.Sum(p => Wide(p.Word) + Ui.S(5) + Math.Max(Wide(p.Widest), Wide(p.Value)) + Ui.S(14)) + Ui.S(22), h = Ui.S(30);
            if (Width != w || Height != h) { int right = Right; bool edge = IsHandleCreated && Math.Abs(Screen.FromControl(this).Bounds.Right - right) <= Ui.S(16); Size = new Size(w, h); if (edge) Left = right - w; }
            AccessibleDescription = string.Join(", ", parts.Select(p => p.Word + " " + p.Value));
            Invalidate();
        }
        internal string Says { get { return AccessibleDescription; } }
        int Wide(string s) { return TextRenderer.MeasureText(s, Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var f = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine; int at = Ui.S(10);
            foreach (var p in parts)
            {
                TextRenderer.DrawText(g, p.Word, Font, new Rectangle(at, 0, Width, Height), Theme.Muted, f); at += Wide(p.Word) + Ui.S(5);
                TextRenderer.DrawText(g, p.Value, Font, new Rectangle(at, 0, Width, Height), p.Warn ? Theme.Warn : Theme.Text, f); at += Math.Max(Wide(p.Widest), Wide(p.Value)) + Ui.S(14);
            }
            x = new Rectangle(Width - Ui.S(26), 0, Ui.S(26), Height);
            TextRenderer.DrawText(g, "×", Theme.Sub, x, over ? Theme.Text : Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            using (var pen = new Pen(Theme.Border)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }
}
