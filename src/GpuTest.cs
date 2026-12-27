using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    class GpuCard { public string Name; public long Memory; public int Index; public bool Software; }

    // One run on the graphics card, second by second.
    class GpuRun
    {
        public double Speed, Best, Last;        // millions of drawn dots per second: now, the best 5 seconds, the last 5 seconds
        public double? Hottest;
        public int Checks, Wrong;               // answers compared, and how many were different
        public double Seconds;
        public string Problem; public bool Lost, TooHot;
        internal readonly List<double> All = new List<double>();
    }

    // Draws a heavy picture over and over with Direct3D 11, the way games do, and does whole-number sums on the card whose answer
    // is known: a different answer means the card makes mistakes. Direct3D is called directly, so nothing has to be installed.
    class Gpu3D : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct SwapDesc { public int Width, Height, RateNum, RateDen, Format, Scan, Scaling, Samples, Quality, Usage, Count; public IntPtr Window; public int Windowed, Effect, Flags; }
        [StructLayout(LayoutKind.Sequential)]
        struct TexDesc { public int Width, Height, Mips, Array, Format, Samples, Quality, Usage, Bind, Cpu, Misc; }
        [StructLayout(LayoutKind.Sequential)] struct BufDesc { public int Bytes, Usage, Bind, Cpu, Misc, Stride; }
        [StructLayout(LayoutKind.Sequential)] struct View { public float X, Y, W, H, Near, Far; }
        [StructLayout(LayoutKind.Sequential)] struct Mapped { public IntPtr Data; public int Row, Depth; }
        [StructLayout(LayoutKind.Sequential)] struct QueryDesc { public int Kind, Misc; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct AdapterDesc { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name; public uint Vendor, Device, Sub, Rev; public UIntPtr Video, System, Shared; public uint LuidLow; public int LuidHigh; public uint Flags; }

        [DllImport("d3d11.dll")] static extern int D3D11CreateDeviceAndSwapChain(IntPtr adapter, int kind, IntPtr software, uint flags, int[] levels, int count, int sdk, ref SwapDesc desc, out IntPtr swap, out IntPtr device, out int level, out IntPtr context);
        [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid iid, out IntPtr factory);
        [DllImport("d3dcompiler_47.dll")] static extern int D3DCompile(byte[] text, IntPtr length, string name, IntPtr defines, IntPtr include, string entry, string target, uint flags, uint more, out IntPtr code, out IntPtr errors);

        // Methods of the Direct3D objects, called by their place in the object's table.
        delegate int DGet(IntPtr o, int i, out IntPtr r);
        delegate int DDesc(IntPtr o, out AdapterDesc d);
        delegate int DBuffer(IntPtr o, int i, ref Guid iid, out IntPtr r);
        delegate int DView(IntPtr o, IntPtr res, IntPtr desc, out IntPtr r);
        delegate int DShader(IntPtr o, IntPtr code, IntPtr size, IntPtr link, out IntPtr r);
        delegate int DTex(IntPtr o, ref TexDesc d, IntPtr data, out IntPtr r);
        delegate int DBuf(IntPtr o, ref BufDesc d, IntPtr data, out IntPtr r);
        delegate int DQuery(IntPtr o, ref QueryDesc d, out IntPtr r);
        delegate void DTargets(IntPtr o, int n, ref IntPtr v, IntPtr depth);
        delegate void DViews(IntPtr o, int n, ref View v);
        delegate void DSet(IntPtr o, IntPtr shader, IntPtr classes, int n);
        delegate void DSlots(IntPtr o, int start, int n, ref IntPtr v);
        delegate void DOne(IntPtr o, int v);
        delegate void DDraw(IntPtr o, int n, int start);
        delegate void DUpdate(IntPtr o, IntPtr res, int sub, IntPtr box, IntPtr data, int row, int depth);
        delegate void DCopy(IntPtr o, IntPtr to, IntPtr from);
        delegate int DMap(IntPtr o, IntPtr res, int sub, int kind, int flags, out Mapped m);
        delegate void DUnmap(IntPtr o, IntPtr res, int sub);
        delegate int DPresent(IntPtr o, int sync, int flags);
        delegate void DEnd(IntPtr o, IntPtr q);
        delegate int DData(IntPtr o, IntPtr q, out int v, int size, int flags);
        delegate IntPtr DPtr(IntPtr o);
        delegate int DInt(IntPtr o);

        static T Fn<T>(IntPtr o, int slot) where T : class { return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), slot * IntPtr.Size), typeof(T)); }
        static void Ok(int hr, string what) { if (hr < 0) throw new COMException(what + ": 0x" + hr.ToString("X8"), hr); }

        internal const int W = 1920, H = 1080, Sums = 128;

        // The picture: a turning shape made of folded space, 60 steps per dot. The second part are the sums: exact on every card.
        const string Shaders = @"
cbuffer C : register(b0) { float t; float steps; uint seed; float pad; };
Texture2D<float4> pic : register(t0);
struct V { float4 p : SV_Position; };
V vs(uint i : SV_VertexID) { V o; float2 u = float2((i << 1) & 2, i & 2); o.p = float4(u * float2(2, -2) + float2(-1, 1), 0, 1); return o; }
float2x2 rot(float a) { float s = sin(a), c = cos(a); return float2x2(c, -s, s, c); }
float map(float3 p) {
  p.xz = mul(p.xz, rot(t * 0.31)); p.xy = mul(p.xy, rot(t * 0.17)); float s = 1;
  [loop] for (int i = 0; i < 8; i++) { p = abs(p) - float3(1.05, 0.95, 0.9) * 0.62; p.xy = mul(p.xy, rot(0.53)); p.yz = mul(p.yz, rot(0.37 + 0.05 * sin(t * 0.2))); p *= 1.42; s *= 1.42; }
  return (length(p) - 0.9) / s;
}
float4 ps(V v) : SV_Target {
  float2 u = (v.p.xy * 2 - float2(1920, 1080)) / 1080; float3 o = float3(0, 0, -3.4), d = normalize(float3(u, 1.6)); float k = 0, glow = 0;
  [loop] for (int i = 0; i < (int)steps; i++) { float h = map(o + d * k); k += max(h, 0.004) * 0.8; glow += exp(-abs(h) * 22); if (k > 9) k = 9; }
  float3 c = 0.5 + 0.5 * cos(float3(0.2, 0.9, 1.9) + glow * 0.09 + k * 0.5 + t * 0.2);
  return float4(c * saturate(glow * 0.05) + float3(0.02, 0.025, 0.04), 1);
}
float4 show(V v) : SV_Target { uint w, h; pic.GetDimensions(w, h); return pic.Load(int3(v.p.xy * float2(w, h) / float2(steps, pad), 0)); }
uint sums(V v) : SV_Target {
  uint x = (uint)v.p.x + (uint)v.p.y * 4096u + seed; float f = 1.0; 
  [loop] for (uint i = 0; i < 4000; i++) { x ^= x << 13; x ^= x >> 17; x ^= x << 5; x = x * 1664525u + 1013904223u + (i & x); }
  return x;
}";

        IntPtr swap, device, ctx, back, picTex, picRtv, picSrv, sumTex, sumRtv, sumRead, constants, query, query2, vs, ps, show, sums;
        bool ahead;   // a picture is still being drawn while the next one is handed over
        readonly int width, height;
        DTargets targets; DViews views; DSet setPs; DDraw draw; DUpdate update; DSlots psRes; DPresent present; DEnd end; DData data; DMap map; DUnmap unmap; DCopy copy;
        public readonly bool Software;

        // The cards Windows lists. The software one ("Microsoft Basic Render Driver") only counts when there's nothing else.
        public static List<GpuCard> Cards()
        {
            var l = new List<GpuCard>(); IntPtr f = IntPtr.Zero;
            try
            {
                var iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); if (CreateDXGIFactory1(ref iid, out f) < 0) return l;
                var next = Fn<DGet>(f, 12); IntPtr a;
                for (int i = 0; i < 8 && next(f, i, out a) >= 0; i++)
                {
                    AdapterDesc d; if (Fn<DDesc>(a, 10)(a, out d) >= 0) l.Add(new GpuCard { Name = d.Name.Trim(), Memory = (long)d.Video.ToUInt64(), Index = i, Software = (d.Flags & 2) != 0 });
                    Marshal.Release(a);
                }
            }
            catch (Exception ex) { Util.Log("Graphics card test: " + ex.Message); }
            finally { if (f != IntPtr.Zero) Marshal.Release(f); }
            return l.Where(c => !c.Software).OrderByDescending(c => c.Memory).ToList();
        }

        // card: null is Windows' own software drawing, for the self-test on a PC without a graphics card.
        public Gpu3D(IntPtr window, int width, int height, GpuCard card)
        {
            this.width = Math.Max(16, width); this.height = Math.Max(16, height); Software = card == null;
            IntPtr f = IntPtr.Zero, a = IntPtr.Zero;
            try
            {
                if (card != null) { var iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); Ok(CreateDXGIFactory1(ref iid, out f), "factory"); Ok(Fn<DGet>(f, 12)(f, card.Index, out a), "card"); }
                var d = new SwapDesc { Width = this.width, Height = this.height, Format = 28, Samples = 1, Usage = 0x20, Count = 1, Window = window, Windowed = 1 };
                int level; Ok(D3D11CreateDeviceAndSwapChain(a, card == null ? 5 : 0, IntPtr.Zero, 0, new[] { 0xb000, 0xa100, 0xa000 }, 3, 7, ref d, out swap, out device, out level, out ctx), "Direct3D 11");
                Build();
            }
            catch { Dispose(); throw; }
            finally { if (a != IntPtr.Zero) Marshal.Release(a); if (f != IntPtr.Zero) Marshal.Release(f); }
        }

        static byte[] Compile(string entry, string target)
        {
            var text = Encoding.ASCII.GetBytes(Shaders); IntPtr code, err;
            int hr = D3DCompile(text, (IntPtr)text.Length, null, IntPtr.Zero, IntPtr.Zero, entry, target, 1u << 15, 0, out code, out err);
            string say = err == IntPtr.Zero ? "" : Marshal.PtrToStringAnsi(Fn<DPtr>(err, 3)(err)); if (err != IntPtr.Zero) Marshal.Release(err);
            if (hr < 0) throw new COMException(entry + ": " + say, hr);
            var b = new byte[(int)Fn<DPtr>(code, 4)(code)]; Marshal.Copy(Fn<DPtr>(code, 3)(code), b, 0, b.Length); Marshal.Release(code); return b;
        }

        IntPtr Shader(string entry, string target, int slot)
        {
            var b = Compile(entry, target); var h = GCHandle.Alloc(b, GCHandleType.Pinned); IntPtr s;
            try { Ok(Fn<DShader>(device, slot)(device, h.AddrOfPinnedObject(), (IntPtr)b.Length, IntPtr.Zero, out s), entry); } finally { h.Free(); }
            return s;
        }

        IntPtr Texture(int w, int h, int format, int usage, int bind, int cpu) { var d = new TexDesc { Width = w, Height = h, Mips = 1, Array = 1, Format = format, Samples = 1, Usage = usage, Bind = bind, Cpu = cpu }; IntPtr t; Ok(Fn<DTex>(device, 5)(device, ref d, IntPtr.Zero, out t), "texture"); return t; }

        void Build()
        {
            var iid = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); IntPtr buf; Ok(Fn<DBuffer>(swap, 9)(swap, 0, ref iid, out buf), "window");
            var rtv = Fn<DView>(device, 9); int hr = rtv(device, buf, IntPtr.Zero, out back); Marshal.Release(buf); Ok(hr, "window");
            picTex = Texture(W, H, 28, 0, 0x28, 0); Ok(rtv(device, picTex, IntPtr.Zero, out picRtv), "picture"); Ok(Fn<DView>(device, 7)(device, picTex, IntPtr.Zero, out picSrv), "picture");
            sumTex = Texture(Sums, Sums, 42, 0, 0x20, 0); Ok(rtv(device, sumTex, IntPtr.Zero, out sumRtv), "sums"); sumRead = Texture(Sums, Sums, 42, 3, 0, 0x20000);
            var bd = new BufDesc { Bytes = 16, Bind = 4 }; Ok(Fn<DBuf>(device, 3)(device, ref bd, IntPtr.Zero, out constants), "constants");
            var qd = new QueryDesc { Kind = 0 }; Ok(Fn<DQuery>(device, 24)(device, ref qd, out query), "query"); Ok(Fn<DQuery>(device, 24)(device, ref qd, out query2), "query");
            vs = Shader("vs", "vs_4_0", 12); ps = Shader("ps", "ps_4_0", 15); show = Shader("show", "ps_4_0", 15); sums = Shader("sums", "ps_4_0", 15);
            targets = Fn<DTargets>(ctx, 33); views = Fn<DViews>(ctx, 44); setPs = Fn<DSet>(ctx, 9); draw = Fn<DDraw>(ctx, 13); update = Fn<DUpdate>(ctx, 48); psRes = Fn<DSlots>(ctx, 8); present = Fn<DPresent>(swap, 8);
            end = Fn<DEnd>(ctx, 28); data = Fn<DData>(ctx, 29); map = Fn<DMap>(ctx, 14); unmap = Fn<DUnmap>(ctx, 15); copy = Fn<DCopy>(ctx, 47);
            Fn<DSet>(ctx, 11)(ctx, vs, IntPtr.Zero, 0); Fn<DOne>(ctx, 24)(ctx, 4); Fn<DSlots>(ctx, 16)(ctx, 0, 1, ref constants);
        }

        void Constants(float a, float b, uint c, float d)
        {
            IntPtr p = Marshal.AllocHGlobal(16);
            Marshal.Copy(new[] { a, b }, 0, p, 2); Marshal.WriteInt32(p, 8, unchecked((int)c)); Marshal.Copy(new[] { d }, 0, p + 12, 1);
            update(ctx, constants, 0, IntPtr.Zero, p, 0, 0); Marshal.FreeHGlobal(p);
        }

        void Pass(IntPtr rtv, int w, int h, IntPtr shader) { var v = new View { W = w, H = h, Far = 1 }; targets(ctx, 1, ref rtv, IntPtr.Zero); views(ctx, 1, ref v); setPs(ctx, shader, IntPtr.Zero, 0); draw(ctx, 3, 0); }

        // Waits until the card has done everything it was given. false: it doesn't answer any more.
        bool Wait(CancellationToken stop) { end(ctx, query); ahead = false; return Wait(query); }

        bool Wait(IntPtr q)
        {
            var sw = Stopwatch.StartNew(); int v = 0, hr;
            while ((hr = data(ctx, q, out v, 4, 0)) == 1) { if (sw.ElapsedMilliseconds > 8000) return false; if (sw.ElapsedMilliseconds > 2) Thread.Sleep(1); else Thread.SpinWait(200); }
            return hr >= 0;
        }

        // Draws the picture n times in full size and shows it once, always one picture ahead, so the card never waits. Returns the
        // seconds it took; under 0 when the card was lost.
        public double Frame(double time, int n, int steps, CancellationToken stop)
        {
            var sw = Stopwatch.StartNew(); IntPtr none = IntPtr.Zero; psRes(ctx, 0, 1, ref none);
            for (int i = 0; i < n; i++) { Constants((float)(time + i * 0.001), steps, 0, 0); Pass(picRtv, W, H, ps); }
            Constants(0, width, 0, height); targets(ctx, 1, ref back, IntPtr.Zero); psRes(ctx, 0, 1, ref picSrv); Pass(back, width, height, show); psRes(ctx, 0, 1, ref none);
            end(ctx, query2); int hr = present(swap, 0, 0); if (hr < 0) return -1;
            if (ahead && !Wait(query)) return -1;
            var q = query; query = query2; query2 = q; ahead = true;   // query is now the newest one
            return sw.Elapsed.TotalSeconds;
        }

        // The sums' answer as one number. null: the card was lost.
        public ulong? Answer(uint seed, CancellationToken stop)
        {
            Constants(0, 0, seed, 0); Pass(sumRtv, Sums, Sums, sums); copy(ctx, sumRead, sumTex);
            if (!Wait(stop)) return null;
            Mapped m; if (map(ctx, sumRead, 0, 1, 0, out m) < 0) return null;
            var row = new int[Sums]; ulong h = 14695981039346656037;
            for (int y = 0; y < Sums; y++) { Marshal.Copy(m.Data + y * m.Row, row, 0, Sums); foreach (int v in row) unchecked { h = (h ^ (uint)v) * 1099511628211; } }
            unmap(ctx, sumRead, 0); return h;
        }

        // The big picture as it is in the card's memory, for the self-test.
        internal Bitmap Shot()
        {
            IntPtr t = Texture(W, H, 28, 3, 0, 0x20000);
            try
            {
                copy(ctx, t, picTex); Mapped m; if (!Wait(CancellationToken.None) || map(ctx, t, 0, 1, 0, out m) < 0) return null;
                var b = new Bitmap(W, H, System.Drawing.Imaging.PixelFormat.Format32bppRgb); var d = b.LockBits(new Rectangle(0, 0, W, H), System.Drawing.Imaging.ImageLockMode.WriteOnly, b.PixelFormat); var row = new byte[W * 4];
                for (int y = 0; y < H; y++) { Marshal.Copy(m.Data + y * m.Row, row, 0, row.Length); for (int x = 0; x < row.Length; x += 4) { byte r = row[x]; row[x] = row[x + 2]; row[x + 2] = r; } Marshal.Copy(row, 0, d.Scan0 + y * d.Stride, row.Length); }
                b.UnlockBits(d); unmap(ctx, t, 0); return b;
            }
            finally { Marshal.Release(t); }
        }

        // The same sums on the processor.
        internal static ulong Expected(uint seed)
        {
            ulong h = 14695981039346656037;
            unchecked
            {
                for (uint y = 0; y < Sums; y++) for (uint x0 = 0; x0 < Sums; x0++)
                {
                    uint x = x0 + y * 4096u + seed;
                    for (uint i = 0; i < 4000; i++) { x ^= x << 13; x ^= x >> 17; x ^= x << 5; x = x * 1664525u + 1013904223u + (i & x); }
                    h = (h ^ x) * 1099511628211;
                }
            }
            return h;
        }

        public void Dispose()
        {
            foreach (var p in new[] { query, query2, constants, vs, ps, show, sums, sumRead, sumRtv, sumTex, picSrv, picRtv, picTex, back, swap, ctx, device }) if (p != IntPtr.Zero) Marshal.Release(p);
            query = query2 = constants = vs = ps = show = sums = sumRead = sumRtv = sumTex = picSrv = picRtv = picTex = back = swap = ctx = device = IntPtr.Zero;
        }
    }

    static class GpuBench
    {
        internal const double PerPoint = 2.0;      // millions of dots per second for one point: set with a known card, see Known
        internal const string Known = "NVIDIA GeForce RTX 4070 Super";
        const double Hot = 95;                      // cards slow down before this; past it the test stops by itself

        internal static Func<double?> Heat = null;  // the self-test's temperature

        // seconds: how long. tell: called about once a second. Stops by itself when the card gets too hot, is lost, or on battery-low.
        public static GpuRun Run(IntPtr window, int w, int h, GpuCard card, double seconds, Func<double?> heat, Action<GpuRun> tell, CancellationToken stop)
        {
            var r = new GpuRun();
            try
            {
                using (var g = new Gpu3D(window, w, h, card))
                {
                    const uint seed = 77; ulong right = Gpu3D.Expected(seed); int steps = card == null ? 4 : 60, n = 1;
                    var clock = Stopwatch.StartNew(); double told = 0, dots = 0, busy = 0; int warm = 0;
                    while (!stop.IsCancellationRequested && clock.Elapsed.TotalSeconds < seconds)
                    {
                        double t = g.Frame(clock.Elapsed.TotalSeconds, n, steps, stop);
                        if (t < 0) { r.Lost = true; break; }
                        if (++warm > 2) { dots += (double)Gpu3D.W * Gpu3D.H * n * steps / 60; busy += t; }   // the first ones only fill the queue
                        // About 25 ms at a time: the card is always busy, and Windows still gets its turn to draw the desktop.
                        n = Math.Max(1, Math.Min(400, (int)Math.Round(n * Math.Max(0.5, Math.Min(2, 0.025 / Math.Max(t, 0.0005))))));
                        double now = clock.Elapsed.TotalSeconds; if (now - told < 1) continue;
                        var a = g.Answer(seed, stop); if (a == null) { r.Lost = true; break; }
                        r.Checks++; if (a.Value != right) r.Wrong++;
                        warm = 0; if (busy <= 0) { told = clock.Elapsed.TotalSeconds; continue; }
                        r.Speed = dots / busy / 1e6; r.All.Add(r.Speed); r.Seconds = now; dots = busy = 0; told = clock.Elapsed.TotalSeconds;
                        r.Best = Means(r.All).Max(); r.Last = Means(r.All).Last();
                        double? c = heat == null ? null : heat(); if (c.HasValue && (!r.Hottest.HasValue || c > r.Hottest)) r.Hottest = c;
                        if (tell != null) tell(r);
                        if (c > Hot) { r.TooHot = true; break; }
                        if (r.Wrong > 0 && r.Checks > 20) break;
                    }
                }
            }
            catch (Exception ex) { Util.Log("Graphics card test: " + ex); r.Problem = ex is DllNotFoundException ? L.T("This Windows has no Direct3D 11.") : ex.Message; }
            return r;
        }

        // Averages over 5 seconds, so one slow moment doesn't count.
        internal static List<double> Means(List<double> v)
        {
            if (v.Count <= 5) return new List<double> { v.Count == 0 ? 0 : v.Average() };
            var l = new List<double>(); for (int i = 0; i + 5 <= v.Count; i++) l.Add(v.Skip(i).Take(5).Average()); return l;
        }

        internal static int Points(double speed) { return (int)(Math.Round(speed / PerPoint / 10) * 10); }

        internal static string Judge(GpuRun r, bool stress, out Sev sev)
        {
            if (r.Problem != null) { sev = Sev.Warn; return L.F("The graphics card can't run this test: {0}", r.Problem); }
            string heat = r.Hottest.HasValue ? " " + L.F("Warmest: {0}.", LiveDialog.Degrees(r.Hottest.Value)) : "";
            if (r.Lost) { sev = Sev.Bad; return L.T("The graphics card stopped answering and its driver started again. Overclocking, heat or a weak power supply can do that. Take any overclock off, and install the newest driver.") + heat; }
            if (r.Wrong > 0) { sev = Sev.Bad; return L.F("The card gave {0} wrong answers out of {1}. It makes mistakes: take any overclock off and check that its fans turn. If it still happens, the card is failing.", r.Wrong, r.Checks) + heat; }
            if (r.TooHot) { sev = Sev.Bad; return L.F("Stopped: the card reached {0}. Clean the fans and the dust out, and give the case more air.", LiveDialog.Degrees(r.Hottest.Value)); }
            if (r.Checks == 0) { sev = Sev.Info; return L.T("Stopped."); }
            if (!stress) { sev = Sev.Good; return L.F("{0} points.", Points(r.Best).ToString("N0", L.Culture)) + heat; }
            double keeps = r.Best > 0 ? r.Last / r.Best : 1;
            string time = r.Seconds >= 90 ? Util.Plural((int)Math.Round(r.Seconds / 60), "minute", "minutes") : Util.Plural((int)Math.Round(r.Seconds), "second", "seconds");
            if (keeps < 0.85) { sev = Sev.Warn; return L.F("It slowed down to {0} of its speed after {1}, which is what heat does. Clean the fans, and give the case more air.", LiveDialog.Percent(keeps * 100), time) + heat; }
            sev = Sev.Good; return L.F("It kept {0} of its speed for {1}, without a single mistake in {2} checks.", LiveDialog.Percent(Math.Min(1, keeps) * 100), time, r.Checks) + heat;
        }

        // ---- The best result so far ----
        static string FilePath { get { return Path.Combine(Util.AppDir, "graphics.txt"); } }
        internal static Dictionary<string, double> Load()
        {
            var d = new Dictionary<string, double>();
            try { if (File.Exists(FilePath)) foreach (var l in File.ReadAllLines(FilePath, Encoding.UTF8)) { var f = l.Split('\t'); double v; if (f.Length == 2 && double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) d[f[0]] = v; } } catch (Exception ex) { Util.Log("Graphics card test: " + ex.Message); }
            return d;
        }
        internal static void Keep(string card, double speed)
        {
            try { var d = Load(); double was; if (d.TryGetValue(card, out was) && was >= speed) return; d[card] = speed; Directory.CreateDirectory(Util.AppDir); File.WriteAllLines(FilePath, d.Select(k => k.Key.Replace('\t', ' ') + "\t" + k.Value.ToString("0.###", CultureInfo.InvariantCulture)), new UTF8Encoding(false)); } catch (Exception ex) { Util.Log("Graphics card test: " + ex.Message); }
        }
    }

    // Repair, This PC and Gaming → Graphics card test.
    class GpuDialog : CardDialog
    {
        static readonly int[] Minutes = { 1, 5, 10, 15 };
        readonly ComboBox which, length;
        readonly Button test, start;
        readonly Panel view;
        readonly Label says, now;
        readonly List<GpuCard> cards;
        CancellationTokenSource stop;

        internal delegate GpuRun Runner(IntPtr window, int w, int h, GpuCard card, double seconds, Func<double?> heat, Action<GpuRun> tell, CancellationToken stop);
        internal static Runner Bench = GpuBench.Run;             // the self-test's stand-in
        internal static Func<int, double> Seconds = m => m * 60;

        public static void Open(IWin32Window owner) { using (var d = new GpuDialog(Gpu3D.Cards())) d.ShowDialog(owner); }

        internal GpuDialog(List<GpuCard> cards) : base("Graphics card test", 760)
        {
            this.cards = cards;
            var a = Part("How fast is the graphics card, and does it stay cool?", cards.Count == 0 ? "Windows lists no graphics card with a driver of its own. Check Drivers first." : "Draws a heavy picture the way games do, and checks sums that must always come out the same. The fans get loud: that's normal. Save your work first, and close games. It stops by itself when the card gets too hot.");
            which = Ui.Combo(300); which.AccessibleName = L.T("Graphics card"); foreach (var c in cards) which.Items.Add(c.Name); if (cards.Count > 0) which.SelectedIndex = 0; which.Visible = cards.Count > 0;
            which.SelectedIndexChanged += (s, e) => Before();
            Row(a, which);
            test = Ui.Btn("Test the speed", async (s, e) => await Go(false), true); start = Ui.Btn("Start the stress test", async (s, e) => await Go(true));
            length = Ui.Combo(120); length.AccessibleName = L.T("How long"); foreach (int m in Minutes) length.Items.Add(Util.Plural(m, "minute", "minutes")); length.SelectedIndex = 1;
            test.Enabled = start.Enabled = cards.Count > 0;
            Row(a, test, start, Word("For"), length);
            says = Says(a); now = Ui.Lbl("", Theme.Base, Theme.Muted); now.MaximumSize = new Size(Inside, 0); now.Margin = new Padding(0, Ui.S(6), 0, 0); a.Controls.Add(now);
            view = new Panel { Size = new Size(Ui.S(690), Ui.S(330)), BackColor = Color.Black, Margin = new Padding(0, Ui.S(10), 0, 0), Visible = false, AccessibleName = L.T("The test picture") }; a.Controls.Add(view);
            var note = Ui.Lbl("", Theme.Base, Theme.Muted); note.Text = L.F("1,000 points = an {0}. Results stay on this PC.", GpuBench.Known); note.MaximumSize = new Size(Inside, 0); note.Margin = new Padding(0, Ui.S(8), 0, 0); a.Controls.Add(note);
            Ready(); Before();
            FormClosing += (s, e) => { if (stop == null) return; stop.Cancel(); e.Cancel = true; leave = true; };   // the card has to finish first: it draws into this window
        }
        bool leave;

        internal string Verdict { get { return says.Text; } }
        GpuCard Card { get { return which.SelectedIndex >= 0 && which.SelectedIndex < cards.Count ? cards[which.SelectedIndex] : null; } }
        void Before() { var c = Card; double v; now.Text = c != null && GpuBench.Load().TryGetValue(c.Name, out v) ? L.F("Your best so far: {0} points.", GpuBench.Points(v).ToString("N0", L.Culture)) : ""; }

        internal async Task Go(bool stress)
        {
            if (stop != null) { stop.Cancel(); return; }
            var card = Card; if (card == null) return;
            var c = stop = new CancellationTokenSource(); var mine = stress ? start : test; double secs = stress ? Seconds(Minutes[length.SelectedIndex]) : Math.Min(12, Seconds(1));
            foreach (var b in new Control[] { test, start, which, length }) b.Enabled = b == mine; mine.Text = L.T("Stop"); view.Visible = true; view.CreateControl(); IntPtr hwnd = view.Handle; int w = view.Width, h = view.Height;
            Tell(says, Sev.Info, L.T(stress ? "Working as hard as it can…" : "Measuring…"));
            LiveMeter meter = null; LiveNow last = null;
            Func<double?> heat = GpuBench.Heat ?? (() => { if (meter == null) return null; last = meter.Read(); return last.Temp; });
            var r = await Task.Run(() =>
            {
                try { if (GpuBench.Heat == null) { meter = new LiveMeter(); var g = meter.Gpus.FirstOrDefault(x => x.Name == card.Name); if (g != null) meter.Gpu = g; } } catch (Exception ex) { Util.Log("Graphics card test: temperature: " + ex.Message); }
                try { return Bench(hwnd, w, h, card, secs, heat, x => { double t = x.Seconds, sp = x.Speed; var hot = last == null ? null : last.Temp; Later(() => now.Text = L.F("{0} of {1} seconds", t.ToString("0", L.Culture), secs.ToString("0", L.Culture)) + "  ·  " + L.F("{0} points.", GpuBench.Points(sp).ToString("N0", L.Culture)).TrimEnd('.') + (hot.HasValue ? "  ·  " + LiveDialog.Degrees(hot.Value) : "")); }, c.Token); }
                finally { if (meter != null) meter.Dispose(); }
            });
            c.Dispose(); stop = null; if (IsDisposed) return;
            if (leave) { Close(); return; }
            foreach (var b in new Control[] { test, start, which, length }) b.Enabled = true; mine.Text = L.T(stress ? "Start the stress test" : "Test the speed"); view.Visible = false;
            Sev sev; string text = GpuBench.Judge(r, stress, out sev);
            if (r.Problem == null && !r.Lost && r.Wrong == 0 && r.All.Count > 3) { Before(); string best = now.Text; GpuBench.Keep(card.Name, r.Best); if (r.Hottest.HasValue && r.All.Count > 45) Warmth.Note(card.Name, "test", r.Hottest.Value, DateTime.Now); now.Text = best; } else now.Text = "";
            Tell(says, sev, text);
        }
    }
}
