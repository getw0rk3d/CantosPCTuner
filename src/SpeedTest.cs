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
using Microsoft.Win32.SafeHandles;

namespace PCTuner
{
    // One speed test. A null is something that wasn't measured (no room on the drive, stopped half-way).
    class SpeedMark
    {
        public DateTime When;
        public double? One, All;            // points: 1,000 = the processor in Speed.Known
        public double? Memory;              // GB copied per second
        public double? Read, Write, Small;  // MB per second; small pieces per second
        public string Drive = "", Kind = "";
        public bool Battery;
        public double Others;               // how much of the processor other programs used meanwhile, in percent (not saved)
    }

    // How fast this PC is, measured with work of its own: nothing is downloaded and nothing is sent.
    static class Speed
    {
        // What 1,000 points stand for, measured with this same work.
        public const string Known = "Intel Core i7-10700K (2020)";
        const double KnownOne = 389, KnownAll = 5050;   // pieces of work per second

        // ---- The work ----

        internal const int Numbers = 32768;   // 128 KB: fits in every processor's own memory, so the RAM's speed doesn't count here
        internal const ulong Right = 0xC06B1D7A44FBE7C6;

        // One piece of work: whole numbers, decimals, memory, and choices the processor has to guess. The same start always
        // gives the same answer on a healthy PC, which is how the stress test notices mistakes.
        internal static ulong Work(ulong start, uint[] t)
        {
            ulong x = start | 1, sum = 0; double a = 1.0, b = 0.5; int mask = t.Length - 1;
            for (int i = 0; i < t.Length; i++) { x ^= x << 13; x ^= x >> 7; x ^= x << 17; t[i] = (uint)x; }
            for (int r = 0; r < 12; r++)
            {
                uint h = (uint)(r + 1);
                for (int i = 0; i < t.Length; i++)
                {
                    uint v = t[(i + (int)(h & 1023)) & mask]; h = (h ^ v) * 16777619u; h ^= h >> 15;
                    a = a * 0.999 + (v & 255) * 0.001; b = Math.Sqrt(b * b + a) * 0.5;
                    if ((h & 3) == 0) sum += h; else if ((h & 5) == 5) sum ^= (ulong)h << 7; else t[i] = h;
                }
            }
            return sum ^ (ulong)BitConverter.DoubleToInt64Bits(a) ^ ((ulong)BitConverter.DoubleToInt64Bits(b) << 1);
        }

        // Pieces of work per second on this many threads.
        static double Rate(int threads, double seconds, CancellationToken stop)
        {
            long done = 0; bool end = false;
            var l = new List<Thread>();
            for (int n = 0; n < threads; n++)
            {
                var th = new Thread(() =>
                {
                    var t = new uint[Numbers];
                    while (!Volatile.Read(ref end)) { Work(7, t); Interlocked.Increment(ref done); }
                }) { IsBackground = true };
                th.Start(); l.Add(th);
            }
            Thread.Sleep(100);   // everything runs before the clock starts
            long from = Interlocked.Read(ref done); var w = Stopwatch.StartNew();
            while (w.Elapsed.TotalSeconds < seconds && !stop.IsCancellationRequested) Thread.Sleep(20);
            double rate = (Interlocked.Read(ref done) - from) / w.Elapsed.TotalSeconds;
            Volatile.Write(ref end, true);
            foreach (var th in l) th.Join();
            stop.ThrowIfCancellationRequested();
            return rate;
        }

        // The best of a few rounds: something else on the PC can only make a round slower.
        static double Best(int rounds, Func<double> one) { double best = 0; for (int i = 0; i < rounds; i++) best = Math.Max(best, one()); return best; }

        // GB copied per second, by up to 4 threads together (one alone can't fill the memory).
        static double Memory(double seconds, CancellationToken stop)
        {
            int threads = Math.Min(4, Environment.ProcessorCount); long bytes = 0;
            const int size = 32 << 20;
            var ready = new CountdownEvent(threads); var go = new ManualResetEventSlim();
            var l = new List<Thread>();
            for (int n = 0; n < threads; n++)
            {
                var th = new Thread(() =>
                {
                    byte[] a = null, b = null;
                    try { a = new byte[size]; b = new byte[size]; Buffer.BlockCopy(a, 0, b, 0, size); } catch (OutOfMemoryException) { }
                    ready.Signal(); go.Wait();
                    if (b == null) return;
                    var w = Stopwatch.StartNew();
                    while (w.Elapsed.TotalSeconds < seconds && !stop.IsCancellationRequested) { Buffer.BlockCopy(a, 0, b, 0, size); Interlocked.Add(ref bytes, size); }
                }) { IsBackground = true };
                th.Start(); l.Add(th);
            }
            ready.Wait();
            var t = Stopwatch.StartNew(); go.Set();
            foreach (var th in l) th.Join();
            stop.ThrowIfCancellationRequested();
            return bytes / 1e9 / t.Elapsed.TotalSeconds;
        }

        // ---- The drive ----

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(SafeFileHandle h, IntPtr buffer, int size, out int got, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteFile(SafeFileHandle h, IntPtr buffer, int size, out int got, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetFilePointerEx(SafeFileHandle h, long to, IntPtr now, int how);
        [DllImport("kernel32.dll")] static extern IntPtr VirtualAlloc(IntPtr at, IntPtr size, uint type, uint protect);
        [DllImport("kernel32.dll")] static extern bool VirtualFree(IntPtr at, IntPtr size, uint type);

        public const long Room = 3L << 30;    // what must be free: the test file is 1 GB
        const int Block = 8 << 20, Piece = 4096;

        // Where the test file goes: the temporary folder on its own drive, otherwise the top of the drive.
        internal static string FileOn(string root)
        {
            string temp = Path.GetTempPath();
            bool same = string.Equals(Path.GetPathRoot(temp), root, StringComparison.OrdinalIgnoreCase);
            return Path.Combine(same ? temp : root, "CantosPCTuner-speed-" + Process.GetCurrentProcess().Id + ".tmp");
        }

        // Writes one big file, reads it back and then reads small pieces all over it, past Windows' cache. Windows deletes the
        // file when it's closed, also if this program is ended. Slow drives stop after a few seconds instead of 1 GB.
        internal static void Drive(string root, SpeedMark m, Action<string> say, CancellationToken stop, long size = 1L << 30, double most = 6)
        {
            string file = FileOn(root);
            IntPtr buf = VirtualAlloc(IntPtr.Zero, (IntPtr)Block, 0x3000, 4);
            if (buf == IntPtr.Zero) throw new OutOfMemoryException();
            try
            {
                var some = new byte[Block]; new Random(5).NextBytes(some);   // drives can squeeze zeros, which would look too fast
                Marshal.Copy(some, 0, buf, Block);
                // Read and write, no sharing, always new, no cache, straight to the drive, gone when closed.
                using (var h = CreateFileW(file, 0xC0010000, 0, IntPtr.Zero, 2, 0x20000000 | 0x80000000 | 0x04000000, IntPtr.Zero))
                {
                    if (h.IsInvalid) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                    int got; long done = 0;
                    say(L.F("Writing to {0}…", root.TrimEnd('\\')));
                    var w = Stopwatch.StartNew();
                    while (done < size && w.Elapsed.TotalSeconds < most)
                    {
                        stop.ThrowIfCancellationRequested();
                        if (!WriteFile(h, buf, Block, out got, IntPtr.Zero)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                        done += got;
                    }
                    m.Write = done / 1e6 / w.Elapsed.TotalSeconds;
                    say(L.F("Reading from {0}…", root.TrimEnd('\\')));
                    SetFilePointerEx(h, 0, IntPtr.Zero, 0);
                    long read = 0; w.Restart();
                    while (read < done && w.Elapsed.TotalSeconds < most)
                    {
                        stop.ThrowIfCancellationRequested();
                        if (!ReadFile(h, buf, Block, out got, IntPtr.Zero)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                        if (got == 0) break;
                        read += got;
                    }
                    m.Read = read / 1e6 / w.Elapsed.TotalSeconds;
                    say(L.F("Reading small pieces from {0}…", root.TrimEnd('\\')));
                    var r = new Random(9); int n = 0, places = (int)(done / Piece); w.Restart();
                    while (w.Elapsed.TotalSeconds < 2)
                    {
                        stop.ThrowIfCancellationRequested();
                        SetFilePointerEx(h, (long)r.Next(places) * Piece, IntPtr.Zero, 0);
                        if (!ReadFile(h, buf, Piece, out got, IntPtr.Zero)) break;
                        n++;
                    }
                    m.Small = n / w.Elapsed.TotalSeconds;
                }
            }
            finally { VirtualFree(buf, IntPtr.Zero, 0x8000); }
        }

        // ---- The whole test ----

        public static bool OnBattery { get { return SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline; } }

        // Fills `m` as it goes, so what was measured before a problem is kept. Returns what went wrong with the drive, or null.
        public static string Run(string root, SpeedMark m, Action<string> say, CancellationToken stop)
        {
            m.When = DateTime.Now; m.Battery = OnBattery;
            say(L.T("Measuring one core…"));
            Rate(1, 0.3, stop);   // wakes the processor up
            var from = LiveMeter.Times();
            m.One = Best(3, () => Rate(1, 0.9, stop)) / KnownOne * 1000;
            m.Others = OthersOf(LiveMeter.Spent(from), Environment.ProcessorCount);
            say(L.T("Measuring all cores…"));
            m.All = Best(3, () => Rate(Environment.ProcessorCount, 0.9, stop)) / KnownAll * 1000;
            say(L.T("Measuring the memory…"));
            m.Memory = Best(2, () => Memory(0.8, stop));
            GC.Collect();   // the test's own memory goes back at once
            if (string.IsNullOrEmpty(root)) return null;
            m.Drive = root.TrimEnd('\\'); m.Kind = DriveHeat.KindOf(root);
            try
            {
                if (new DriveInfo(root).AvailableFreeSpace < Room) return L.F("{0} has less than {1} free, so it wasn't measured.", m.Drive, Util.Size(Room));
                Drive(root, m, say, stop);
                return null;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { Util.Log("Speed test: " + m.Drive + ": " + ex.Message); return L.F("{0} couldn't be measured: {1}", m.Drive, ex.Message); }
        }

        // One core was ours: what was busy beyond that belongs to other programs.
        internal static double OthersOf(double busy, int cores) { return Math.Max(0, busy - 100.0 / Math.Max(1, cores)); }

        public static List<string> Drives()
        {
            var l = new List<string>();
            foreach (var d in DriveInfo.GetDrives())
                try { if ((d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable) && d.IsReady && d.TotalSize > Room) l.Add(d.Name); } catch { }
            return l;
        }

        // ---- Earlier results ----

        static string FilePath { get { return Path.Combine(Util.AppDir, "speed.txt"); } }

        internal static string Line(SpeedMark m)
        {
            Func<double?, string> n = v => v.HasValue ? v.Value.ToString("0.###", CultureInfo.InvariantCulture) : "";
            return string.Join("\t", m.When.ToString("s", CultureInfo.InvariantCulture), n(m.One), n(m.All), n(m.Memory), n(m.Read), n(m.Write), n(m.Small), m.Drive, m.Kind, m.Battery ? "1" : "0");
        }

        internal static SpeedMark Parse(string line)
        {
            var f = (line ?? "").Split('\t'); DateTime t;
            if (f.Length < 10 || !DateTime.TryParseExact(f[0], "s", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return null;
            Func<string, double?> n = s => { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0 && v < 1e9 ? v : (double?)null; };
            return new SpeedMark { When = t, One = n(f[1]), All = n(f[2]), Memory = n(f[3]), Read = n(f[4]), Write = n(f[5]), Small = n(f[6]), Drive = f[7], Kind = f[8], Battery = f[9].Trim() == "1" };
        }

        public static List<SpeedMark> Load()
        {
            try { return File.Exists(FilePath) ? File.ReadAllLines(FilePath, Encoding.UTF8).Select(Parse).Where(m => m != null).OrderBy(m => m.When).ToList() : new List<SpeedMark>(); }
            catch (Exception ex) { Util.Log("Speed test: couldn't read earlier results: " + ex.Message); return new List<SpeedMark>(); }
        }

        public static void Save(SpeedMark m)
        {
            try
            {
                var l = Load(); l.Add(m);
                Directory.CreateDirectory(Util.AppDir);
                File.WriteAllLines(FilePath, l.Skip(Math.Max(0, l.Count - 200)).Select(Line), new UTF8Encoding(false));
            }
            catch (Exception ex) { Util.Log("Speed test: couldn't save: " + ex.Message); }
        }

        // ---- What it means ----

        internal class Row { public string What, Now = "—", Best = "—", Means = ""; public Sev Sev = Sev.Info; }

        // The best earlier result that can be compared: plugged in with plugged in, and the same drive.
        static Tuple<double, DateTime> Before(List<SpeedMark> old, SpeedMark m, Func<SpeedMark, double?> pick, bool drive)
        {
            var b = old.Where(o => o.When < m.When && o.Battery == m.Battery && pick(o).HasValue && (!drive || (o.Drive == m.Drive && o.Kind == m.Kind))).OrderByDescending(o => pick(o).Value).FirstOrDefault();
            return b == null ? null : Tuple.Create(pick(b).Value, b.When);
        }

        static Row Compare(string what, SpeedMark m, List<SpeedMark> old, Func<SpeedMark, double?> pick, bool drive, Func<double, string> show, Func<double, KeyValuePair<Sev, string>> means, double drop)
        {
            var r = new Row { What = what }; double? v = pick(m);
            if (!v.HasValue) return r;
            r.Now = show(v.Value);
            var word = means(v.Value); r.Sev = word.Key; r.Means = word.Value;
            var b = Before(old, m, pick, drive);
            if (b == null) return r;
            r.Best = show(b.Item1) + " (" + b.Item2.ToString("d MMM", L.Culture) + ")";
            double less = 1 - v.Value / b.Item1;
            if (less >= drop) { r.Sev = Sev.Warn; r.Means = L.F("{0} slower than your best. Close other programs and test again; still slow means something changed.", LiveDialog.Percent(less * 100)); }
            return r;
        }

        static string Points(double v) { return v.ToString("#,0", L.Culture); }
        static KeyValuePair<Sev, string> Say(Sev s, string text) { return new KeyValuePair<Sev, string>(s, text.Length == 0 ? "" : L.T(text)); }

        internal static List<Row> Rows(SpeedMark m, List<SpeedMark> old)
        {
            string d = m.Drive.Length > 0 ? m.Drive : Util.WinDrive;
            bool disk = m.Kind == "Hard disk", nvme = m.Kind == "NVMe SSD", ssd = nvme || m.Kind == "SSD", usb = m.Kind == "USB drive";
            Func<double, string> mb = v => L.F("{0} MB/s", v.ToString(v < 10 ? "0.0" : "#,0", L.Culture));
            return new List<Row>
            {
                Compare(L.T("Processor, one core"), m, old, x => x.One, false, Points, v =>
                    v >= 1200 ? Say(Sev.Good, "Very fast") : v >= 750 ? Say(Sev.Good, "Fast") : v >= 400 ? Say(Sev.Good, "Enough for everyday use") : Say(Sev.Info, "Slow: programs open and react slowly"), 0.15),
                Compare(L.T("Processor, all cores"), m, old, x => x.All, false, Points, v =>
                    v >= 1500 ? Say(Sev.Good, "Very fast") : v >= 600 ? Say(Sev.Good, "Fast") : v >= 200 ? Say(Sev.Good, "Enough for everyday use") : Say(Sev.Info, "Slow with several programs at once"), 0.15),
                Compare(L.T("Memory"), m, old, x => x.Memory, false, v => L.F("{0} GB/s", v.ToString("0.0", L.Culture)), v => Say(Sev.Info, ""), 0.25),
                Compare(L.F("Reading from {0}", d), m, old, x => x.Read, true, mb, v =>
                    nvme ? (v < 900 ? Say(Sev.Warn, "Slow for an NVMe SSD") : Say(Sev.Good, "Normal for an NVMe SSD")) :
                    ssd ? (v < 300 ? Say(Sev.Warn, "Slow for an SSD") : Say(Sev.Good, "Normal for an SSD")) :
                    disk ? (v < 60 ? Say(Sev.Warn, "Slow, also for a hard disk") : Say(Sev.Good, "Normal for a hard disk")) :
                    usb ? (v < 45 ? Say(Sev.Info, "The speed of an old USB 2 port. Try a USB 3 port (often blue)") : Say(Sev.Good, "Good for a USB drive")) : Say(Sev.Info, ""), 0.3),
                Compare(L.F("Writing to {0}", d), m, old, x => x.Write, true, mb, v =>
                    nvme ? (v < 400 ? Say(Sev.Warn, "Slow for an NVMe SSD") : Say(Sev.Good, "Normal for an NVMe SSD")) :
                    ssd ? (v < 150 ? Say(Sev.Warn, "Slow for an SSD") : Say(Sev.Good, "Normal for an SSD")) :
                    disk ? (v < 50 ? Say(Sev.Warn, "Slow, also for a hard disk") : Say(Sev.Good, "Normal for a hard disk")) : Say(Sev.Info, ""), 0.4),
                Compare(L.F("Small pieces from {0}", d), m, old, x => x.Small, true, v => L.F("{0} a second", v.ToString("#,0", L.Culture)), v =>
                    ssd ? (v < 2500 ? Say(Sev.Warn, "Slow for an SSD") : Say(Sev.Good, "Opens programs quickly")) :
                    disk ? Say(Sev.Info, "Slow, like every hard disk. An SSD makes the biggest difference") : Say(Sev.Info, ""), 0.4)
            };
        }
    }

    // Keeps every core busy, checks each answer, and does the same with part of the memory.
    class StressRun
    {
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
        readonly List<Thread> threads = new List<Thread>();
        long pieces, wrong, wrongMemory;
        bool end;

        public long Pieces { get { return Interlocked.Read(ref pieces); } }
        public long Wrong { get { return Interlocked.Read(ref wrong); } }
        public long WrongMemory { get { return Interlocked.Read(ref wrongMemory); } }

        // `spoil` makes some answers wrong on purpose (the self-test uses it).
        public void Start(int count, long memory, Func<ulong, ulong> spoil = null)
        {
            var table = new uint[Speed.Numbers];
            // What the right answer is: what this processor says most often, before it gets warm.
            ulong right = Enumerable.Range(0, 5).Select(_ => Speed.Work(7, table)).GroupBy(v => v).OrderByDescending(g => g.Count()).First().Key;
            if (right != Speed.Right) Util.Log("Stress test: this processor's answer is " + right.ToString("X") + ", expected " + Speed.Right.ToString("X"));
            int words = (int)Math.Min(int.MaxValue / 16, memory / Math.Max(1, count) / 8);
            for (int n = 0; n < count; n++)
            {
                int me = n;
                var th = new Thread(() => Loop(me, right, words, spoil)) { IsBackground = true, Priority = ThreadPriority.BelowNormal };   // the PC stays usable
                th.Start(); threads.Add(th);
            }
        }

        void Loop(int me, ulong right, int words, Func<ulong, ulong> spoil)
        {
            if (me == 0) SetThreadExecutionState(0x80000001);   // the PC doesn't fall asleep meanwhile; ends with this thread
            var t = new uint[Speed.Numbers]; ulong[] big = null; ulong round = (ulong)me + 1; int since = 0;
            try { if (words > 1 << 16) big = new ulong[words]; } catch (OutOfMemoryException) { }
            while (!Volatile.Read(ref end))
            {
                ulong v = Speed.Work(7, t);
                if (spoil != null) v = spoil(v);
                if (v != right) Interlocked.Increment(ref wrong);
                Interlocked.Increment(ref pieces);
                if (big == null || ++since < 40) continue;
                since = 0; round = round * 6364136223846793005UL + 1442695040888963407UL;
                for (int i = 0; i < big.Length; i++) big[i] = round ^ ((ulong)i * 0x9E3779B97F4A7C15UL);
                int bad = 0;
                for (int i = 0; i < big.Length; i++) if (big[i] != (round ^ ((ulong)i * 0x9E3779B97F4A7C15UL))) bad++;
                if (bad > 0) Interlocked.Add(ref wrongMemory, bad);
            }
            if (me == 0) SetThreadExecutionState(0x80000000);
        }

        public void Stop()
        {
            Volatile.Write(ref end, true);
            foreach (var th in threads) th.Join();
            threads.Clear();
            GC.Collect();
        }

        // A quarter of the free memory, 2 GB at most, so nothing else gets pushed out.
        public static long MemoryToUse() { var m = Running.Memory(); return m[0] <= 0 ? 0 : Math.Max(0, Math.Min(2L << 30, (m[0] - m[1]) / 4)); }

        // ---- The verdict ----

        internal class Verdict { public Sev Sev; public string Text; }

        static double? Middle(IEnumerable<double?> values)
        {
            var l = values.Where(v => v.HasValue).Select(v => v.Value).OrderBy(v => v).ToList();
            return l.Count == 0 ? (double?)null : l[l.Count / 2];
        }

        internal static string Ghz(double v) { return v.ToString("0.0", L.Culture) + "\u00A0GHz"; }   // never split over two lines
        internal static string Lasted(double seconds) { return seconds < 90 ? Util.Plural((int)Math.Round(seconds), "second", "seconds") : Util.Plural((int)Math.Round(seconds / 60), "minute", "minutes"); }

        // `looks`: one a second, with the processor's speed and power. `normal`: its normal speed, which it should always keep.
        internal static Verdict Judge(List<LiveNow> looks, double normal, long wrong, long wrongMemory, double seconds, bool battery)
        {
            if (wrong > 0)
                return new Verdict { Sev = Sev.Bad, Text = L.F("Failed: {0} came out wrong. That never happens on a healthy PC. Turn off any overclocking, undervolting or XMP memory profile in the BIOS and test again. Still wrong? The processor or the memory may be failing.", Util.Plural((int)Math.Min(int.MaxValue, wrong), "calculation", "calculations")) };
            if (wrongMemory > 0)
                return new Verdict { Sev = Sev.Bad, Text = L.T("Failed: the memory gave back something else than what was stored. Turn off any XMP memory profile or overclocking in the BIOS, and run Check memory (RAM) on the Repair page.") };
            if (seconds < 45)
                return new Verdict { Sev = Sev.Info, Text = L.F("Stopped after {0}: too short to say anything. Heat takes a few minutes to build up.", Lasted(seconds)) };
            DateTime start = looks.Count > 0 ? looks[0].At : DateTime.MinValue, last = looks.Count > 0 ? looks[looks.Count - 1].At : start;
            double tail = Math.Max(10, seconds * 0.2);
            double? first = Middle(looks.Where(n => (n.At - start).TotalSeconds >= 2 && (n.At - start).TotalSeconds <= 15).Select(n => n.Ghz));
            double? kept = Middle(looks.Where(n => (last - n.At).TotalSeconds <= tail).Select(n => n.Ghz));
            double? watts = looks.Max(n => n.Watts);
            string power = watts.HasValue ? " " + L.F("It used up to {0}.", watts.Value.ToString("0", L.Culture) + "\u00A0W") : "";
            if (!kept.HasValue || normal <= 0)
                return new Verdict { Sev = Sev.Good, Text = L.F("Passed: no mistakes in {0}. This PC doesn't tell its processor's speed, so whether it slowed down isn't known.", Lasted(seconds)) + power };
            if (kept < normal * 0.93)
                return new Verdict { Sev = Sev.Warn, Text = L.F("It slowed down to {0}, below its normal {1}.", Ghz(kept.Value), Ghz(normal)) + " " +
                    (battery ? L.T("The PC runs on battery, which does that. Plug it in and test again.")
                             : L.T("That's usually heat: clean the dust out of the fans and keep the air vents free. A power saving plan can do it too.")) + power };
            if (first.HasValue && first - kept >= 0.25 && kept < first * 0.93)
                return new Verdict { Sev = Sev.Good, Text = L.F("Passed: no mistakes in {0}. It started at {1} and then kept {2}, still at or above its normal {3}. A short sprint first is how processors work.", Lasted(seconds), Ghz(first.Value), Ghz(kept.Value), Ghz(normal)) + power };
            return new Verdict { Sev = Sev.Good, Text = L.F("Passed: it kept {0} for {1} and made no mistakes.", Ghz(kept.Value), Lasted(seconds)) + power };
        }

        // ---- Did the PC switch off during a test? ----

        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        static string Marker { get { return Path.Combine(Util.AppDir, "stress-running.txt"); } }

        // Written every few seconds, right through to the drive, and deleted when the test ends normally.
        public static void Alive()
        {
            try
            {
                Directory.CreateDirectory(Util.AppDir);
                var b = Encoding.ASCII.GetBytes(DateTime.UtcNow.ToString("s", CultureInfo.InvariantCulture));
                using (var f = new FileStream(Marker, FileMode.Create, FileAccess.Write, FileShare.Read)) { f.Write(b, 0, b.Length); f.Flush(true); }
            }
            catch { }
        }

        public static void Ended() { try { File.Delete(Marker); } catch { } }

        // The PC went off when it started again within 15 minutes of the last sign of life; otherwise only the app was closed.
        internal static bool WentOff(DateTime alive, DateTime boot) { return boot > alive && (boot - alive).TotalMinutes < 15; }

        // When it happened (local time), said once.
        public static DateTime? SwitchedOff()
        {
            try
            {
                if (!File.Exists(Marker)) return null;
                DateTime t; string s = File.ReadAllText(Marker).Trim();
                Ended();
                if (!DateTime.TryParseExact(s, "s", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out t)) return null;
                return WentOff(t, DateTime.UtcNow - TimeSpan.FromMilliseconds(GetTickCount64())) ? t.ToLocalTime() : (DateTime?)null;
            }
            catch { return null; }
        }
    }

    // Two tests in one window: how fast the PC is, and whether it keeps that up while everything is busy for minutes.
    class SpeedDialog : Form
    {
        static readonly int[] Minutes = { 1, 5, 10, 15 };

        readonly TableLayoutPanel table, marks, graphs;
        readonly Panel room;
        readonly FlowLayoutPanel foot;
        readonly ComboBox drives, length;
        readonly Button test, start, copy;
        readonly Label says, verdict, now;
        readonly LiveRow speed, power;
        readonly List<Control> cells = new List<Control>();
        CancellationTokenSource stop;
        SpeedMark mark;
        string left = "";
        bool closing;

        // Stand-ins for the self-test and the pictures.
        internal static Func<string, SpeedMark, Action<string>, CancellationToken, string> Tester = Speed.Run;
        internal static Func<int, int> Seconds = minutes => minutes * 60;

        public static void Open(IWin32Window owner) { using (var d = new SpeedDialog(Speed.Drives(), StressRun.SwitchedOff())) d.ShowDialog(owner); }

        internal SpeedDialog(List<string> letters, DateTime? wentOff)
        {
            Text = L.T("Speed and stress test"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            table = new TableLayoutPanel { ColumnCount = 1, BackColor = Theme.Bg, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Location = new Point(0, 0), Padding = new Padding(Ui.S(16), Ui.S(14), Ui.S(16), 0) };

            var a = Part("How fast is this PC?", "Measures the processor, the memory and a drive in about 20 seconds. Close games and other busy programs first. It writes a test file of 1 GB and deletes it again.");
            var row = Row(a);
            test = Ui.Btn("Test the speed", async (s, e) => await Test(), true);
            row.Controls.Add(test);
            row.Controls.Add(Word("Drive"));
            drives = Ui.Combo(90); drives.AccessibleName = L.T("Drive");
            foreach (var d in letters) drives.Items.Add(d.TrimEnd('\\'));
            string home = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).TrimEnd('\\');
            if (drives.Items.Count > 0) drives.SelectedIndex = Math.Max(0, drives.Items.IndexOf(home));
            drives.SelectedIndexChanged += (s, e) => ShowLast();
            row.Controls.Add(drives);
            copy = Ui.Btn("Copy the results", (s, e) => { try { Clipboard.SetText(AsText()); Say(says, Sev.Good, L.T("Copied.")); } catch (Exception ex) { Say(says, Sev.Warn, ex.Message); } });
            row.Controls.Add(copy);
            says = Says(a);
            marks = new TableLayoutPanel { ColumnCount = 4, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(10), 0, 0) };
            foreach (int w in new[] { 190, 132, 180, 206 }) marks.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(w)));
            a.Controls.Add(marks);
            var note = Ui.Lbl("", Theme.Base, Theme.Muted); note.Text = L.F("1,000 points = an {0}. Results stay on this PC.", Speed.Known);
            note.MaximumSize = new Size(Ui.S(708), 0); note.Margin = new Padding(0, Ui.S(8), 0, 0); a.Controls.Add(note);

            var b = Part("Does it stay fast when it's busy?", "Keeps every core and part of the memory at full work and checks every answer. Programs can't read the processor's temperature from Windows, so this looks at what heat does: a processor that gets too hot slows down. The fans will get loud. You can keep using the PC, and stop at any time.");
            row = Row(b);
            start = Ui.Btn("Start the stress test", async (s, e) => await Stress(), true);
            row.Controls.Add(start);
            row.Controls.Add(Word("For"));
            length = Ui.Combo(130); length.AccessibleName = L.T("How long");
            foreach (int m in Minutes) length.Items.Add(Util.Plural(m, "minute", "minutes"));
            length.SelectedIndex = 1;
            row.Controls.Add(length);
            now = Word(""); row.Controls.Add(now);
            graphs = new TableLayoutPanel { Visible = false, ColumnCount = 1, RowCount = 2, Width = Ui.S(708), Height = Ui.S(152), BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(10), 0, 0) };
            graphs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 2; i++) graphs.RowStyles.Add(new RowStyle(SizeType.Absolute, Ui.S(76)));
            speed = new LiveRow("Processor speed") { Pick = n => n.Ghz, Fits = true, Least = 1, TopText = v => v.ToString("0", L.Culture) + " GHz", BackColor = Theme.PanelAlt };
            power = new LiveRow("Processor power") { Pick = n => n.Watts, Fits = true, Least = 10, TopText = v => v.ToString("0", L.Culture) + " W", BackColor = Theme.PanelAlt };
            graphs.Controls.Add(speed, 0, 0); graphs.Controls.Add(power, 0, 1);
            b.Controls.Add(graphs);
            verdict = Says(b);
            if (wentOff.HasValue)
                Say(verdict, Sev.Bad, L.F("The PC switched off during the last stress test ({0}). That points to heat or a power supply that's too weak: clean the fans, and have it looked at if it happens again.", wentOff.Value.ToString("d MMM", L.Culture) + ", " + wentOff.Value.ToString("t", L.Culture)));
            else if (Speed.OnBattery) Say(verdict, Sev.Warn, L.T("The PC runs on battery. Plug it in first: on battery it's slower, and this empties it quickly."));

            room = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg };   // scrolls on a small screen
            room.Controls.Add(table); Ui.DarkScroll(room); Controls.Add(room);
            foot = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), 0) };
            var close = Ui.Btn("Close", (s, e) => Close());
            foot.Controls.Add(close); foot.Controls.Add(Ui.Btn("Graphics card test", (s, e) => GpuDialog.Open(this))); Controls.Add(foot); CancelButton = close; room.BringToFront();
            FormClosing += (s, e) => { closing = true; if (stop != null) stop.Cancel(); };
            ShowLast();
            Fit();
            // After the layout that changed it has finished: resizing in the middle of it leaves the rest where it was.
            table.SizeChanged += (s, e) => { if (IsHandleCreated && !closing) BeginInvoke((Action)Fit); else Fit(); };
            Load += (s, e) => Fit();
        }

        // As tall as what's in it, but never taller than the screen.
        void Fit()
        {
            if (closing) return;
            var screen = Ui.Room(this);
            int most = Math.Max(Ui.S(300), Math.Min(screen.Height, Tallest) - (Height - ClientSize.Height) - Ui.S(8)), want = table.Height + foot.Height;
            bool scroll = want > most;
            ClientSize = new Size(Ui.S(776) + (scroll ? SystemInformation.VerticalScrollBarWidth : 0), Math.Min(want, most));
            if (Visible && Left > -20000 && Bottom > screen.Bottom) Top = Math.Max(screen.Top, screen.Bottom - Height);
        }
        internal static int Tallest = int.MaxValue;   // the picture test's small screen

        FlowLayoutPanel Part(string title, string text)
        {
            var p = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), Ui.S(14)), Margin = new Padding(0, 0, 0, Ui.S(10)),
                                          MinimumSize = new Size(Ui.S(744), 0), MaximumSize = new Size(Ui.S(744), 0) };
            var h = Ui.Lbl(title, Theme.Head, Theme.Text); h.Margin = Padding.Empty; p.Controls.Add(h);
            var l = Ui.Lbl(text, Theme.Base, Theme.Muted); l.MaximumSize = new Size(Ui.S(708), 0); l.Margin = new Padding(0, Ui.S(4), 0, 0);
            p.Controls.Add(l); table.Controls.Add(p);
            return p;
        }

        static FlowLayoutPanel Row(Control parent)
        {
            var r = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, MaximumSize = new Size(Ui.S(708), 0), BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(10), 0, 0) };
            parent.Controls.Add(r); return r;
        }

        static Label Word(string text)
        {
            var l = Ui.Lbl(text, Theme.Base, Theme.Text); l.Margin = new Padding(Ui.S(10), Ui.S(8), Ui.S(4), 0); return l;
        }

        static Label Says(Control parent)
        {
            var l = Ui.Lbl("", Theme.Bold, Theme.Text); l.MaximumSize = new Size(Ui.S(708), 0); l.Margin = new Padding(0, Ui.S(8), 0, 0); l.Visible = false;
            parent.Controls.Add(l); return l;
        }

        static Color ColorOf(Sev s) { return s == Sev.Good ? Theme.Good : s == Sev.Warn ? Theme.Warn : s == Sev.Bad ? Theme.Bad : Theme.Text; }
        static void Say(Label l, Sev s, string text) { l.ForeColor = ColorOf(s); l.Text = text; l.Visible = text.Length > 0; }

        // ---- The speed test ----

        string Chosen { get { return drives.SelectedItem == null ? null : drives.SelectedItem + "\\"; } }

        // The newest result, with the drive part from the newest test of the chosen drive.
        void ShowLast()
        {
            var all = Speed.Load(); var last = all.LastOrDefault();
            if (last == null) { Table(new SpeedMark { Drive = (Chosen ?? Util.WinDrive).TrimEnd('\\') }, all); copy.Enabled = false; return; }
            string d = (Chosen ?? last.Drive).TrimEnd('\\');
            if (last.Drive != d)
            {
                var other = all.LastOrDefault(m => m.Drive == d) ?? new SpeedMark { Drive = d };
                last = new SpeedMark { When = last.When, One = last.One, All = last.All, Memory = last.Memory, Battery = last.Battery, Drive = d, Kind = other.Kind, Read = other.Read, Write = other.Write, Small = other.Small };
            }
            mark = last; Table(last, all);
            copy.Enabled = true;
            Say(says, Sev.Info, L.F("Last tested on {0}.", last.When.ToString("d MMM yyyy", L.Culture) + ", " + last.When.ToString("t", L.Culture)));
        }

        void Table(SpeedMark m, List<SpeedMark> old)
        {
            marks.SuspendLayout();
            foreach (var c in cells) { marks.Controls.Remove(c); c.Dispose(); }
            cells.Clear();
            int y = 0;
            Line(y++, new[] { L.T("Part"), L.T("Result"), L.T("Your best before"), L.T("What it means") }, Theme.Base, Theme.Muted, Theme.Muted);
            foreach (var r in Speed.Rows(m, old)) Line(y++, new[] { r.What, r.Now, r.Best, r.Means }, Theme.Bold, Theme.Text, r.Sev == Sev.Info ? Theme.Text : ColorOf(r.Sev));
            marks.ResumeLayout(true);
        }

        void Line(int y, string[] texts, Font result, Color color, Color meaning)
        {
            for (int x = 0; x < 4; x++)
            {
                var l = new Label { Text = texts[x], AutoSize = true, UseMnemonic = false, Font = x == 1 ? result : Theme.Base, ForeColor = x == 1 ? color : x == 3 ? meaning : x == 2 ? Theme.Muted : color, BackColor = Theme.Panel,
                                    Margin = new Padding(0, Ui.S(4), Ui.S(6), Ui.S(2)), MaximumSize = new Size((int)marks.ColumnStyles[x].Width - Ui.S(6), 0) };
                cells.Add(l); marks.Controls.Add(l, x, y);
            }
        }

        internal string AsText()
        {
            if (mark == null) return "";
            var sb = new StringBuilder(L.T("Speed and stress test")).Append(" · Cantos PC Tuner ").Append(Updater.CurrentText).Append(" · ").Append(mark.When.ToString("g", L.Culture)).Append("\r\n");
            foreach (var r in Speed.Rows(mark, Speed.Load())) sb.Append(r.What.TrimEnd(':')).Append(": ").Append(r.Now).Append(r.Means.Length > 0 ? " · " + r.Means : "").Append("\r\n");
            return sb.Append(L.F("1,000 points = an {0}. Results stay on this PC.", Speed.Known).Split('.')[0]).Append(".\r\n").ToString();
        }

        void Busy(bool on, Button mine, string label)
        {
            foreach (var c in new Control[] { test, start, drives, length, copy }) c.Enabled = !on || c == mine;
            mine.Text = on ? L.T("Stop") : L.T(label);
            if (!on) copy.Enabled = mark != null;
        }

        internal async Task Test()
        {
            if (stop != null) { stop.Cancel(); return; }
            stop = new CancellationTokenSource();
            Busy(true, test, null);
            var m = new SpeedMark(); string root = Chosen, problem = null; var token = stop.Token;
            try
            {
                Action<string> say = t => { try { BeginInvoke((Action)(() => { if (!closing && stop != null) Say(says, Sev.Info, t); })); } catch (InvalidOperationException) { } };
                problem = await Task.Run(() => Tester(root, m, say, token));
                if (closing) return;
                var old = Speed.Load();
                Speed.Save(m); mark = m; Table(m, old);
                string done = problem ?? L.T("Done."); bool busy = m.Others >= 15;
                if (busy) done += " " + L.F("Other programs used {0} of the processor, so the real speed may be higher.", LiveDialog.Percent(m.Others));
                if (m.Battery) done += " " + L.T("The PC runs on battery: plugged in it's faster.");
                Say(says, problem == null && !busy && !m.Battery ? Sev.Good : Sev.Warn, done);
            }
            catch (OperationCanceledException) { if (!closing) { Say(says, Sev.Info, L.T("Stopped.")); } }
            catch (Exception ex) { Util.Log("Speed test: " + ex); if (!closing) Say(says, Sev.Warn, ex.Message); }
            finally { stop.Dispose(); stop = null; if (!closing) Busy(false, test, "Test the speed"); }
        }

        // ---- The stress test ----

        internal async Task Stress()
        {
            if (stop != null) { stop.Cancel(); return; }
            stop = new CancellationTokenSource(); var token = stop.Token;
            Busy(true, start, null); Say(verdict, Sev.Info, ""); graphs.Visible = true;
            now.Text = L.T("Getting ready…");
            int total = Seconds(Minutes[Math.Max(0, length.SelectedIndex)]); bool battery = Speed.OnBattery;
            var run = new StressRun(); var looks = new List<LiveNow>(); LiveMeter meter = null;
            try
            {
                meter = await Task.Run(() => { var m = new LiveMeter(); m.Read(); return m; });
                if (token.IsCancellationRequested) { if (!closing) now.Text = ""; return; }
                Util.Log("Stress test: started, " + total + " seconds");
                StressRun.Alive();
                await Task.Run(() => run.Start(Environment.ProcessorCount, StressRun.MemoryToUse()));
                var w = Stopwatch.StartNew(); double said = 0;
                while (w.Elapsed.TotalSeconds < total && !token.IsCancellationRequested && run.Wrong == 0 && run.WrongMemory == 0)
                {
                    try { await Task.Delay(1000, token); } catch (OperationCanceledException) { break; }
                    var n = await Task.Run(() => { if (w.Elapsed.TotalSeconds - said >= 5) { said = w.Elapsed.TotalSeconds; StressRun.Alive(); } return meter.Read(); });
                    if (closing) break;
                    looks.Add(n); Show(looks, n, meter, Math.Max(0, total - w.Elapsed.TotalSeconds), total);
                }
                double seconds = w.Elapsed.TotalSeconds;
                await Task.Run(() => run.Stop());
                var v = StressRun.Judge(looks, meter.Normal, run.Wrong, run.WrongMemory, Math.Min(seconds, total), battery);
                Util.Log("Stress test: " + (int)seconds + " seconds, " + run.Pieces + " pieces of work: " + v.Text);
                if (closing) return;
                now.Text = left.Length > 0 ? left : ""; Say(verdict, v.Sev, v.Text);
            }
            catch (Exception ex) { Util.Log("Stress test: " + ex); if (!closing) { now.Text = ""; Say(verdict, Sev.Warn, ex.Message); } }
            finally
            {
                run.Stop(); StressRun.Ended();
                if (meter != null) meter.Dispose();
                stop.Dispose(); stop = null;
                if (!closing) Busy(false, start, "Start the stress test");
            }
        }

        // One look: the graphs, the time left, and the temperatures Windows does tell.
        internal void Show(List<LiveNow> looks, LiveNow n, LiveMeter meter, double togo, int total)
        {
            graphs.Visible = true;
            var hot = new List<string>();
            if (n.Temp.HasValue) hot.Add(L.F("graphics card {0}", LiveDialog.Degrees(n.Temp.Value)));
            if (n.Ssd.HasValue) hot.Add(L.F("SSD {0}", LiveDialog.Degrees(n.Ssd.Value)));
            left = hot.Count == 0 ? "" : L.F("Temperatures: {0}", string.Join(", ", hot));
            now.Text = L.F("{0} left", TimeSpan.FromSeconds(Math.Ceiling(togo)).ToString(@"m\:ss")) + (left.Length > 0 ? " · " + left : "");
            double span = Math.Min(total, Math.Max(60, (n.At - looks[0].At).TotalSeconds + 1));
            speed.Value = n.Ghz.HasValue ? StressRun.Ghz(n.Ghz.Value) : "—";
            speed.Detail = meter != null && meter.Normal > 0 ? L.F("Normal: {0}", StressRun.Ghz(meter.Normal)) : L.T("This PC doesn't tell it");
            double? most = looks.Max(x => x.Watts);
            power.Value = n.Watts.HasValue ? n.Watts.Value.ToString("0", L.Culture) + " W" : "—";
            power.Detail = most.HasValue ? L.F("Highest {0}", most.Value.ToString("0", L.Culture) + " W") : L.T("This PC doesn't tell it");
            speed.Set(looks, n.At, span); power.Set(looks, n.At, span);
        }

        internal string SaysNow { get { return says.Text; } }       // the self-test reads these
        internal string VerdictNow { get { return verdict.Text; } }
        internal string LeftNow { get { return now.Text; } }
        internal IEnumerable<string> Cells { get { return cells.Select(c => c.Text); } }
        internal void Pick(int minutes) { length.SelectedIndex = Array.IndexOf(Minutes, minutes); }
    }
}
