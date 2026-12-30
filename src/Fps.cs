using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace PCTuner
{
    // How many pictures per second the program in front shows. Windows notes every picture a program hands over (DirectX's own
    // events, the way Task Manager-like tools count them); nothing is put into the game, so anti-cheat programs don't mind.
    // Windows only gives these to administrators.
    static class Fps
    {
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int StartTraceW(out ulong session, string name, IntPtr props);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int ControlTraceW(ulong session, string name, IntPtr props, uint what);
        [DllImport("advapi32.dll")] static extern int EnableTraceEx2(ulong session, ref Guid provider, uint what, byte level, ulong any, ulong all, uint timeout, IntPtr parameters);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern ulong OpenTraceW(IntPtr logfile);
        [DllImport("advapi32.dll")] static extern int ProcessTrace(ulong[] traces, uint n, IntPtr from, IntPtr to);
        [DllImport("advapi32.dll")] static extern int CloseTrace(ulong trace);
        internal delegate void EventBack(IntPtr record);

        const string Name = "CantosPCTuner-FPS";
        internal static readonly Guid Dxgi = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9"), D3d9 = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9"), Kernel = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D");
        static readonly ushort[] Presents = { 42, 1, 184 };   // DXGI, Direct3D 9, and what Windows' graphics part sees of the others (Vulkan, OpenGL)

        static readonly object gate = new object();
        static ulong session, trace; static Thread reader; static EventBack back;
        static readonly Dictionary<int, Queue<long>[]> seen = new Dictionary<int, Queue<long>[]>();
        public static bool On { get { return session != 0; } }

        // ---- Counting ----

        internal static Action<int, int, long> Also;   // the recording of a game takes every picture, not only the last second (Session.cs)

        internal static void Note(int pid, int kind, long at)
        {
            var also = Also; if (also != null) also(pid, kind, at);
            lock (seen)
            {
                Queue<long>[] q; if (!seen.TryGetValue(pid, out q)) seen[pid] = q = new[] { new Queue<long>(), new Queue<long>(), new Queue<long>() };
                q[kind].Enqueue(at); while (q[kind].Count > 2 && at - q[kind].Peek() > 10000000) q[kind].Dequeue();   // one second of them
            }
        }

        // now: 100 ns steps, like the events' times. null: this program shows no pictures of its own.
        internal static double? Of(int pid, long now)
        {
            lock (seen)
            {
                Queue<long>[] q; if (!seen.TryGetValue(pid, out q)) return null;
                foreach (var k in q)
                {
                    if (k.Count < 3) continue; long first = k.Peek(), last = k.Last(); if (now - last > 30000000 || last <= first) continue;   // Windows hands them over about once a second
                    return (k.Count - 1) * 1e7 / (last - first);
                }
                return null;
            }
        }
        internal static void Clear() { lock (seen) seen.Clear(); }

        public static double? Front() { int pid = Boost.Front(); return pid == 0 ? null : Of(pid, DateTime.UtcNow.ToFileTimeUtc()); }

        // ---- Listening ----

        static IntPtr Props()
        {
            var p = Marshal.AllocHGlobal(1024); for (int i = 0; i < 1024; i += 8) Marshal.WriteInt64(p, i, 0);
            Marshal.WriteInt32(p, 0, 1024); Marshal.WriteInt32(p, 40, 2); Marshal.WriteInt32(p, 44, 0x20000);   // size, the system's clock, "this is a trace"
            Marshal.WriteInt32(p, 48, 64); Marshal.WriteInt32(p, 52, 8); Marshal.WriteInt32(p, 56, 32); Marshal.WriteInt32(p, 64, 0x100); Marshal.WriteInt32(p, 68, 1); Marshal.WriteInt32(p, 116, 120); return p;
        }

        static void Listen(Guid provider, ushort id, ulong keyword)
        {
            // Only that one event: a game makes thousands of others every second.
            IntPtr f = Marshal.AllocHGlobal(8), d = Marshal.AllocHGlobal(16), p = Marshal.AllocHGlobal(48);
            try
            {
                Marshal.WriteInt16(f, 0, 1); Marshal.WriteInt16(f, 2, 1); Marshal.WriteInt16(f, 4, (short)id);
                Marshal.WriteInt64(d, 0, f.ToInt64()); Marshal.WriteInt32(d, 8, 6); Marshal.WriteInt32(d, 12, unchecked((int)0x80000200));
                for (int i = 0; i < 48; i += 8) Marshal.WriteInt64(p, i, 0); Marshal.WriteInt32(p, 0, 2); Marshal.WriteInt64(p, 32, d.ToInt64()); Marshal.WriteInt32(p, 40, 1);
                int rc = EnableTraceEx2(session, ref provider, 1, 4, keyword, 0, 0, p); if (rc != 0) Util.Log("FPS: " + provider + " says " + rc);
            }
            finally { Marshal.FreeHGlobal(f); Marshal.FreeHGlobal(d); Marshal.FreeHGlobal(p); }
        }

        static void Got(IntPtr r)
        {
            try { Take(Marshal.ReadInt32(r, 12), (Guid)Marshal.PtrToStructure(r + 24, typeof(Guid)), (ushort)Marshal.ReadInt16(r, 40), Marshal.ReadInt64(r, 16)); } catch (Exception ex) { Util.Log("FPS: " + ex.Message); }
        }
        internal static Action<int, Guid, ushort, long> Take = (pid, provider, id, at) => { int k = provider == Dxgi ? 0 : provider == D3d9 ? 1 : provider == Kernel ? 2 : -1; if (k >= 0 && id == Presents[k]) Note(pid, k, at); };

        // file: a saved trace instead of what happens now (how the reading is tested).
        internal static ulong Open(string file, out EventBack keep)
        {
            const int size = 448; var log = Marshal.AllocHGlobal(size); for (int i = 0; i < size; i += 8) Marshal.WriteInt64(log, i, 0);
            IntPtr name = Marshal.StringToHGlobalUni(file ?? Name); keep = Got;
            try
            {
                Marshal.WriteIntPtr(log, file != null ? 0 : 8, name); Marshal.WriteInt32(log, 28, file != null ? 0x10000000 : 0x10000100);   // event records, live
                Marshal.WriteIntPtr(log, 424, Marshal.GetFunctionPointerForDelegate(keep)); return OpenTraceW(log);
            }
            finally { Marshal.FreeHGlobal(name); Marshal.FreeHGlobal(log); }
        }
        internal static int Read(string file) { EventBack keep; ulong t = Open(file, out keep); if (t == ulong.MaxValue) return Marshal.GetLastWin32Error() | 1; int rc = ProcessTrace(new[] { t }, 1, IntPtr.Zero, IntPtr.Zero); CloseTrace(t); GC.KeepAlive(keep); return rc; }

        // null, or why not.
        internal static Func<string> Start = () =>
        {
            lock (gate)
            {
                if (session != 0) return null; if (!Util.IsAdmin) return "administrator";
                var p = Props();
                try
                {
                    ControlTraceW(0, Name, p, 1);   // one left behind when the program was ended the hard way
                    Marshal.FreeHGlobal(p); p = Props(); int rc = StartTraceW(out session, Name, p); if (rc != 0) { session = 0; Util.Log("FPS: Windows says " + rc); return "error " + rc; }
                }
                finally { Marshal.FreeHGlobal(p); }
                Clear(); Listen(Dxgi, Presents[0], ulong.MaxValue); Listen(D3d9, Presents[1], ulong.MaxValue); Listen(Kernel, Presents[2], 0x8000001);
                trace = Open(null, out back); if (trace == ulong.MaxValue) { trace = 0; Stop(); return "error"; }
                var t = trace; reader = new Thread(() => ProcessTrace(new[] { t }, 1, IntPtr.Zero, IntPtr.Zero)) { IsBackground = true, Name = "FPS" }; reader.Start(); return null;
            }
        };

        // Several windows can want it at once: it listens until the last one has let go.
        static readonly HashSet<string> users = new HashSet<string>();
        internal static string Hold(string who) { lock (users) { string no = Start(); if (no == null) users.Add(who); return no; } }
        internal static void Free(string who) { lock (users) { if (users.Remove(who) && users.Count == 0) Stop(); } }

        public static void Stop()
        {
            lock (gate)
            {
                if (session == 0) return; var p = Props(); try { ControlTraceW(session, null, p, 1); } finally { Marshal.FreeHGlobal(p); } session = 0;
                if (trace != 0) CloseTrace(trace); trace = 0; if (reader != null) reader.Join(2000); reader = null; Clear();
            }
        }
    }
}
