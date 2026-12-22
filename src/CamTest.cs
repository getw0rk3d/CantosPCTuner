using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // One picture from the webcam, 32 bits a pixel, top line first.
    class CamFrame { public int Width, Height; public byte[] Bits; }

    // Windows' own camera reader (Media Foundation). Pictures only pass through memory: nothing is saved or sent.
    static class Cam
    {
        [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAttr
        {
            void a1(); void a2(); void a3(); void a4();
            [PreserveSig] int GetUINT32([In] ref Guid key, out uint v);
            [PreserveSig] int GetUINT64([In] ref Guid key, out ulong v);
            void a7(); void a8(); void a9(); void a10();
            [PreserveSig] int GetAllocatedString([In] ref Guid key, [MarshalAs(UnmanagedType.LPWStr)] out string v, out uint length);
            void a12(); void a13(); void a14(); void a15(); void a16(); void a17(); void a18();
            [PreserveSig] int SetUINT32([In] ref Guid key, uint v);
            void a20(); void a21();
            [PreserveSig] int SetGUID([In] ref Guid key, [In] ref Guid v);
            void a23(); void a24(); void a25(); void a26(); void a27(); void a28(); void a29(); void a30();
        }

        [ComImport, Guid("7FEE9E9A-4A89-47a6-899C-B6A53A70FB67"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IActivate
        {
            void a1(); void a2(); void a3(); void a4(); void a5(); void a6(); void a7(); void a8(); void a9(); void a10(); void a11(); void a12(); void a13(); void a14(); void a15();
            void a16(); void a17(); void a18(); void a19(); void a20(); void a21(); void a22(); void a23(); void a24(); void a25(); void a26(); void a27(); void a28(); void a29(); void a30();
            [PreserveSig] int ActivateObject([In] ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
            [PreserveSig] int ShutdownObject();
            [PreserveSig] int DetachObject();
        }

        [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISample
        {
            void a1(); void a2(); void a3(); void a4(); void a5(); void a6(); void a7(); void a8(); void a9(); void a10(); void a11(); void a12(); void a13(); void a14(); void a15();
            void a16(); void a17(); void a18(); void a19(); void a20(); void a21(); void a22(); void a23(); void a24(); void a25(); void a26(); void a27(); void a28(); void a29(); void a30();
            void b1(); void b2(); void b3(); void b4(); void b5(); void b6(); void b7(); void b8();
            [PreserveSig] int ConvertToContiguousBuffer(out IBuffer b);
        }

        [ComImport, Guid("045FA593-8799-42b8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IBuffer
        {
            [PreserveSig] int Lock(out IntPtr data, out int max, out int length);
            [PreserveSig] int Unlock();
        }

        [ComImport, Guid("279a808d-aec7-40c8-9c6b-a6b492c78a66"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISource { }

        [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IReader
        {
            void a1();
            [PreserveSig] int SetStreamSelection(uint stream, [MarshalAs(UnmanagedType.Bool)] bool on);
            void a3();
            [PreserveSig] int GetCurrentMediaType(uint stream, out IAttr type);
            [PreserveSig] int SetCurrentMediaType(uint stream, IntPtr reserved, IAttr type);
            void a6();
            [PreserveSig] int ReadSample(uint stream, uint control, out uint actual, out uint flags, out long time, out ISample sample);
        }

        [DllImport("mfplat.dll")] static extern int MFStartup(uint version, uint flags);
        [DllImport("mfplat.dll")] static extern int MFShutdown();
        [DllImport("mfplat.dll")] static extern int MFCreateAttributes(out IAttr a, uint size);
        [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out IAttr a);
        [DllImport("mf.dll")] static extern int MFEnumDeviceSources(IAttr a, out IntPtr list, out uint count);
        [DllImport("mfreadwrite.dll")] static extern int MFCreateSourceReaderFromMediaSource(ISource s, IAttr a, out IReader r);
        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] static extern int MFCreateSourceReaderFromURL(string url, IAttr a, out IReader r);

        static Guid sourceType = new Guid("c60ac5fe-252a-478f-a0ef-bc8fa5f7cad3"), video = new Guid("8ac3587a-4ae7-42d8-99e0-0a6013eef90f"), friendly = new Guid("60d0e559-52f8-4fa2-bbce-acdb34a8ec01"),
                    convert = new Guid("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d"), major = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), subtype = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"),
                    isVideo = new Guid("73646976-0000-0010-8000-00AA00389B71"), rgb32 = new Guid("00000016-0000-0010-8000-00AA00389B71"), frameSize = new Guid("1652c33d-d6b2-4012-b834-72030849a37d"),
                    stride = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"), sourceId = new Guid("279a808d-aec7-40c8-9c6b-a6b492c78a66");
        const uint Version = 0x00020070, FirstVideo = 0xFFFFFFFC, AllStreams = 0xFFFFFFFE;

        static void Free(object o) { if (o != null) try { Marshal.ReleaseComObject(o); } catch { } }

        // Runs `each` for every camera until it says stop.
        static int Each(Func<IActivate, string, int, bool> each)
        {
            IAttr a; int hr = MFCreateAttributes(out a, 1); if (hr != 0) return hr;
            a.SetGUID(ref sourceType, ref video);
            IntPtr list; uint n; hr = MFEnumDeviceSources(a, out list, out n); Free(a); if (hr != 0) return hr;
            bool on = true;
            for (int i = 0; i < n; i++)
            {
                IntPtr p = Marshal.ReadIntPtr(list, i * IntPtr.Size); object o = Marshal.GetObjectForIUnknown(p); Marshal.Release(p);
                string name; uint len; if (((IAttr)o).GetAllocatedString(ref friendly, out name, out len) != 0) name = "";
                if (on) on = each((IActivate)o, name, i);
                Free(o);
            }
            Marshal.FreeCoTaskMem(list);
            return 0;
        }

        // The names of the cameras. Looking doesn't switch one on.
        public static List<string> Names()
        {
            var l = new List<string>();
            try
            {
                if (MFStartup(Version, 0) != 0) return l;
                try { Each((o, name, i) => { l.Add(name); return true; }); } finally { MFShutdown(); }
            }
            catch (Exception ex) { Util.Log("Webcam: " + ex.Message); }   // Windows N has no media parts
            return l;
        }

        // Switches the camera on and hands over pictures until told to stop. Returns null or what went wrong.
        public static string Watch(int index, Action<CamFrame> on, CancellationToken stop)
        {
            try
            {
                int hr = MFStartup(Version, 0); if (hr != 0) return Why(hr);
                try
                {
                    string err = L.T("The webcam isn't connected any more.");
                    hr = Each((act, name, i) =>
                    {
                        if (i != index) return true;
                        object src; int h = act.ActivateObject(ref sourceId, out src);
                        if (h != 0) { err = Why(h); return false; }
                        try { err = Pump(a => { IReader r; int x = MFCreateSourceReaderFromMediaSource((ISource)src, a, out r); return Tuple.Create(x, r); }, on, stop); }
                        finally { act.ShutdownObject(); Free(src); }   // the light goes off
                        return false;
                    });
                    return hr != 0 ? Why(hr) : err;
                }
                finally { MFShutdown(); }
            }
            catch (DllNotFoundException) { return L.T("This Windows has no media features. Install the Media Feature Pack under Settings → System → Optional features."); }
            catch (Exception ex) { Util.Log("Webcam: " + ex); return ex.Message; }
        }

        // The same reader on a video file: how the self-test checks it on a PC without a camera.
        internal static string WatchFile(string file, Action<CamFrame> on, CancellationToken stop)
        {
            int hr = MFStartup(Version, 0); if (hr != 0) return Why(hr);
            try { return Pump(a => { IReader r; int x = MFCreateSourceReaderFromURL(file, a, out r); return Tuple.Create(x, r); }, on, stop); }
            finally { MFShutdown(); }
        }

        static string Pump(Func<IAttr, Tuple<int, IReader>> make, Action<CamFrame> on, CancellationToken stop)
        {
            IAttr a = null, want = null; IReader r = null;
            try
            {
                int hr = MFCreateAttributes(out a, 1); if (hr != 0) return Why(hr);
                a.SetUINT32(ref convert, 1);
                var made = make(a); r = made.Item2; if (made.Item1 != 0) return Why(made.Item1);
                r.SetStreamSelection(AllStreams, false); r.SetStreamSelection(FirstVideo, true);
                hr = MFCreateMediaType(out want); if (hr != 0) return Why(hr);
                want.SetGUID(ref major, ref isVideo); want.SetGUID(ref subtype, ref rgb32);
                hr = r.SetCurrentMediaType(FirstVideo, IntPtr.Zero, want); if (hr != 0) return Why(hr);
                int w = 0, h = 0, line = 0; bool ask = true;
                while (!stop.IsCancellationRequested)
                {
                    uint actual, flags; long time; ISample s;
                    hr = r.ReadSample(FirstVideo, 0, out actual, out flags, out time, out s);
                    if (hr != 0) return Why(hr);
                    try
                    {
                        if ((flags & 0x20) != 0) ask = true;                 // the picture's size changed
                        if ((flags & 0x2) != 0) return null;                 // the end of a file
                        if ((flags & 0x1) != 0) return L.T("The webcam stopped. Was it unplugged?");
                        if (s == null) continue;
                        if (ask)
                        {
                            IAttr t; if (r.GetCurrentMediaType(FirstVideo, out t) != 0) return L.T("The webcam stopped. Was it unplugged?");
                            ulong size; uint st; t.GetUINT64(ref frameSize, out size); w = (int)(size >> 32); h = (int)(size & 0xFFFFFFFF);
                            line = t.GetUINT32(ref stride, out st) == 0 ? (int)st : w * 4; Free(t); ask = false;
                        }
                        IBuffer b; if (s.ConvertToContiguousBuffer(out b) != 0) continue;
                        IntPtr p; int max, len;
                        if (b.Lock(out p, out max, out len) == 0)
                        {
                            try
                            {
                                int step = Math.Abs(line);
                                if (w > 0 && h > 0 && step >= w * 4 && (long)step * h <= len)
                                {
                                    var f = new CamFrame { Width = w, Height = h, Bits = new byte[w * h * 4] };
                                    for (int y = 0; y < h; y++) Marshal.Copy(p + (line < 0 ? h - 1 - y : y) * step, f.Bits, y * w * 4, w * 4);
                                    on(f);
                                }
                            }
                            finally { b.Unlock(); }
                        }
                        Free(b);
                    }
                    finally { Free(s); }
                }
                return null;
            }
            finally { Free(want); Free(r); Free(a); }
        }

        internal static string Why(int hr)
        {
            switch ((uint)hr)
            {
                case 0x80070005: return L.T("Windows doesn't let programs use the webcam. Turn on \"Camera access\" and \"Let desktop apps access your camera\" in Camera settings.");
                case 0xC00D3EA3: case 0xC00D3704: case 0x80070020: return L.T("Another program is using the webcam. Close it (Teams, Zoom, Discord or a browser tab) and try again.");
                case 0xC00D36D5: case 0x8007001F: case 0xC00D4E22: return L.T("The webcam doesn't answer. Unplug it and plug it in again, or restart the PC.");
                case 0xC00D3E85: case 0xC00D36B4: return L.T("Windows can't read this webcam's pictures. A driver from its maker may help.");
            }
            return L.F("Windows couldn't start the webcam (error {0}).", "0x" + hr.ToString("X8"));
        }

        // How bright a picture is on average, from 0 to 255, and how much it differs from the one before.
        internal static double Light(CamFrame f)
        {
            long sum = 0; int n = 0;
            for (int i = 0; i + 2 < f.Bits.Length; i += 4 * 97) { sum += f.Bits[i] * 29 + f.Bits[i + 1] * 150 + f.Bits[i + 2] * 77; n++; }
            return n == 0 ? 0 : sum / 256.0 / n;
        }
        internal static double Change(CamFrame a, CamFrame b)
        {
            if (a == null || b == null || a.Bits.Length != b.Bits.Length) return 255;
            long sum = 0; int n = 0;
            for (int i = 0; i + 2 < a.Bits.Length; i += 4 * 97) { sum += Math.Abs(a.Bits[i + 1] - b.Bits[i + 1]); n++; }
            return n == 0 ? 0 : (double)sum / n;
        }

        // What to say about the pictures so far.
        internal static string Judge(int w, int h, double fps, double light, bool frozen, out Sev sev)
        {
            string size = w + " × " + h + (fps > 0 ? ", " + L.F("{0} pictures per second", fps.ToString("0", L.Culture)) : "") + ".";
            if (light < 6) { sev = Sev.Warn; return L.F("It works, but the picture is black: {0} Is its cover closed, or something in front of it?", size); }
            if (frozen) { sev = Sev.Warn; return L.F("The picture doesn't change: {0} Move in front of it. If nothing happens, unplug it and plug it in again.", size); }
            if (light < 45) { sev = Sev.Info; return L.F("It works, but it's dark: {0} A lamp in front of you helps more than one behind you.", size); }
            if (fps > 0 && fps < 14) { sev = Sev.Info; return L.F("It works, but slowly: {0} Webcams take fewer pictures in little light: turn on a lamp.", size); }
            sev = Sev.Good; return L.F("It works: {0}", size);
        }
    }

    // Test screen, sound and mic → Webcam.
    class CamDialog : CardDialog
    {
        readonly PictureBox view;
        readonly ComboBox which;
        readonly Button go;
        readonly Label says;
        CancellationTokenSource stop;
        CamFrame last; int count, same; DateTime since, told; bool waiting;

        internal static Func<List<string>> Finder = Cam.Names;                                                    // the self-test's stand-ins
        internal static Func<int, Action<CamFrame>, CancellationToken, string> Camera = Cam.Watch;

        public static void Open(IWin32Window owner) { using (var d = new CamDialog(Finder())) d.ShowDialog(owner); }

        internal CamDialog(List<string> names) : base("Webcam test", 700)
        {
            var a = Part("Is the webcam working?", names.Count > 0 ? "Shows what the webcam sees, like a mirror. Nothing is saved or sent. Press Stop, or close this window, and its light goes off." : "This PC has no webcam, or it's switched off. Some laptops have a key or a slider for it, and some monitors have one that only works with its USB cable plugged in.");
            which = Ui.Combo(300); which.AccessibleName = L.T("Webcam"); foreach (var n in names) which.Items.Add(n.Length > 0 ? n : L.T("Webcam")); if (names.Count > 0) which.SelectedIndex = 0; which.Visible = names.Count > 0;
            go = Ui.Btn("Start", async (s, e) => await Go(), true); go.Enabled = names.Count > 0;
            Row(a, which, go, Ui.Btn("Camera settings", (s, e) => Util.Open("ms-settings:privacy-webcam")));
            says = Says(a);
            view = new PictureBox { Size = new Size(Ui.S(630), Ui.S(354)), BackColor = Color.Black, SizeMode = PictureBoxSizeMode.Zoom, Visible = false, Margin = new Padding(0, Ui.S(10), 0, 0), AccessibleName = L.T("What the webcam sees") }; a.Controls.Add(view);
            Ready();
            FormClosing += (s, e) => { if (stop != null) stop.Cancel(); };
            FormClosed += (s, e) => { var old = view.Image; view.Image = null; if (old != null) old.Dispose(); last = null; };
        }

        internal string Verdict { get { return says.Text; } }
        internal bool Watching { get { return stop != null; } }
        internal bool HasPicture { get { return view.Image != null; } }

        internal async Task Go()
        {
            if (stop != null) { stop.Cancel(); return; }
            var c = stop = new CancellationTokenSource(); int i = which.SelectedIndex;
            go.Text = L.T("Stop"); which.Enabled = false; last = null; count = same = 0; since = told = DateTime.UtcNow; waiting = false;
            Tell(says, Sev.Info, L.T("Starting the webcam…"));
            string err = await Task.Run(() => Camera(i, Got, c.Token));
            c.Dispose(); stop = null;
            if (closing || IsDisposed) return;
            go.Text = L.T("Start"); which.Enabled = true;
            var old = view.Image; view.Image = null; view.Visible = false; if (old != null) old.Dispose();
            if (err != null) Tell(says, Sev.Warn, err);
        }

        // On the reader's thread. A picture is only drawn when the one before it was.
        void Got(CamFrame f)
        {
            count++; same = Cam.Change(last, f) < 0.02 ? same + 1 : 0; last = f;
            if (waiting) return;
            waiting = true; int n = count, still = same;
            try { if (closing || !IsHandleCreated) return; BeginInvoke((Action)(() => { waiting = false; if (!closing && stop != null) Draw(f, n, still); })); } catch (InvalidOperationException) { }
        }

        void Draw(CamFrame f, int n, int still)
        {
            var bmp = new Bitmap(f.Width, f.Height, PixelFormat.Format32bppRgb);
            var d = bmp.LockBits(new Rectangle(0, 0, f.Width, f.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            for (int y = 0; y < f.Height; y++) Marshal.Copy(f.Bits, y * f.Width * 4, d.Scan0 + y * d.Stride, f.Width * 4);
            bmp.UnlockBits(d); bmp.RotateFlip(RotateFlipType.RotateNoneFlipX);
            var old = view.Image; view.Image = bmp; if (old != null) old.Dispose();
            if (!view.Visible) { view.Visible = true; since = DateTime.UtcNow; count = 0; return; }
            double secs = (DateTime.UtcNow - since).TotalSeconds;
            if (secs < 1.5 || (DateTime.UtcNow - told).TotalSeconds < 1) return;
            told = DateTime.UtcNow; Sev sev; string text = Cam.Judge(f.Width, f.Height, n / secs, Cam.Light(f), still > 40, out sev); Tell(says, sev, text);
        }
    }
}
