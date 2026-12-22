using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // Sounds made here, not read from files: a short chime on the left, the right or both sides.
    static class Tone
    {
        public const int Rate = 44100;

        // A 16-bit WAV file in memory. Two values per moment when stereo: left, then right.
        internal static byte[] Wav(short[] samples, int channels)
        {
            var o = new byte[44 + samples.Length * 2];
            Action<int, string> text = (at, s) => Encoding.ASCII.GetBytes(s).CopyTo(o, at);
            Action<int, int> i32 = (at, v) => BitConverter.GetBytes(v).CopyTo(o, at);
            Action<int, int> i16 = (at, v) => BitConverter.GetBytes((short)v).CopyTo(o, at);
            text(0, "RIFF"); i32(4, 36 + samples.Length * 2); text(8, "WAVEfmt "); i32(16, 16); i16(20, 1); i16(22, channels);
            i32(24, Rate); i32(28, Rate * channels * 2); i16(32, channels * 2); i16(34, 16); text(36, "data"); i32(40, samples.Length * 2);
            Buffer.BlockCopy(samples, 0, o, 44, samples.Length * 2);
            return o;
        }

        // Two soft notes, each fading in and out so nothing clicks. volume: 0 to 1, kept low because a headset's own effects can
        // make it 5 times as loud (measured with a DTS surround effect).
        internal static short[] Chime(bool left, bool right, double volume = 0.12)
        {
            double[] notes = { 523.25, 659.25 }; int each = Rate * 45 / 100;
            var s = new short[notes.Length * each * 2];
            for (int n = 0; n < notes.Length; n++)
                for (int i = 0; i < each; i++)
                {
                    double t = i / (double)Rate, edge = Math.Min(1, Math.Min(i, each - 1 - i) / (Rate * 0.03));
                    short v = (short)(Math.Sin(2 * Math.PI * notes[n] * t) * edge * volume * short.MaxValue);
                    int at = (n * each + i) * 2;
                    if (left) s[at] = v;
                    if (right) s[at + 1] = v;
                }
            return s;
        }

        // Plays it to the end. Null, or what went wrong.
        internal static string Play(byte[] wav)
        {
            try { using (var p = new SoundPlayer(new MemoryStream(wav))) p.PlaySync(); return null; }
            catch (Exception ex) { return ex.GetBaseException().Message; }
        }
    }

    // The microphone Windows uses, through Windows' own recorder functions. What's recorded stays in memory.
    static class Mic
    {
        [StructLayout(LayoutKind.Sequential, Pack = 2)] struct Format { public short Tag, Channels; public int Rate, Bytes; public short Block, Bits, Extra; }
        [StructLayout(LayoutKind.Sequential)] struct Header { public IntPtr Data; public int Length, Recorded; public IntPtr User; public int Flags, Loops; public IntPtr Next, Reserved; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Caps { public short Maker, Product; public int Version; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; public int Formats; public short Channels, Reserved; }

        [DllImport("winmm.dll")] static extern int waveInGetNumDevs();
        [DllImport("winmm.dll")] static extern int waveOutGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int waveInGetDevCapsW(IntPtr id, out Caps caps, int size);
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int waveOutGetDevCapsW(IntPtr id, out OutCaps caps, int size);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct OutCaps { public short Maker, Product; public int Version; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; public int Formats; public short Channels, Reserved; public int Support; }
        [DllImport("winmm.dll")] static extern int waveInMessage(IntPtr id, int message, out int a, out int b);
        [DllImport("winmm.dll")] static extern int waveOutMessage(IntPtr id, int message, out int a, out int b);
        [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, int id, ref Format f, IntPtr callback, IntPtr instance, int flags);
        [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr h, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInReset(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInClose(IntPtr h);
        const int Preferred = 0x2000 + 21;   // DRVM_MAPPER_PREFERRED_GET: which device the default one is
        static readonly IntPtr Mapper = new IntPtr(-1);

        public static bool Any { get { return waveInGetNumDevs() > 0; } }
        public static bool AnySpeaker { get { return waveOutGetNumDevs() > 0; } }

        // winmm cuts a name at 31 letters ("Speakers (Some Wireless Headset"): the whole one is in the registry.
        internal static string Whole(string cut, IEnumerable<string> names) { cut = (cut ?? "").Trim(); return cut.Length < 30 ? cut : names.FirstOrDefault(n => n.StartsWith(cut, StringComparison.OrdinalIgnoreCase)) ?? cut + "…"; }

        static IEnumerable<string> Names(string side)
        {
            var l = new List<string>();
            try
            {
                using (var root = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\" + side))
                    if (root != null) foreach (var id in root.GetSubKeyNames())
                            using (var p = root.OpenSubKey(id + @"\Properties"))
                                if (p != null) l.Add(p.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2") + " (" + p.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6") + ")");
            }
            catch { }
            return l;
        }

        public static string Name { get { int id, f; Caps c; if (!Any) return ""; if (waveInMessage(Mapper, Preferred, out id, out f) != 0 || id < 0) id = 0; return waveInGetDevCapsW((IntPtr)id, out c, Marshal.SizeOf(typeof(Caps))) == 0 ? Whole(c.Name, Names("Capture")) : ""; } }
        public static string Speaker { get { int id, f; OutCaps c; if (!AnySpeaker) return ""; if (waveOutMessage(Mapper, Preferred, out id, out f) != 0 || id < 0) id = 0; return waveOutGetDevCapsW((IntPtr)id, out c, Marshal.SizeOf(typeof(OutCaps))) == 0 ? Whole(c.Name, Names("Render")) : ""; } }

        // Records for some seconds (one channel). level: 0 to 1, about ten times a second. Null and why when it can't.
        internal static short[] Record(double seconds, Action<double> level, CancellationToken stop, out string error)
        {
            error = null;
            var f = new Format { Tag = 1, Channels = 1, Rate = Tone.Rate, Bytes = Tone.Rate * 2, Block = 2, Bits = 16 };
            IntPtr h; int r = waveInOpen(out h, -1, ref f, IntPtr.Zero, IntPtr.Zero, 0);
            if (r != 0) { error = r == 2 || r == 6 ? L.T("There's no microphone.") : r == 4 ? L.T("Another program is using the microphone.") : L.F("Windows couldn't open the microphone (error {0}).", r); return null; }
            const int Count = 6; int bytes = Tone.Rate * 2 / 10, size = Marshal.SizeOf(typeof(Header));   // a tenth of a second each
            var heads = new IntPtr[Count]; var data = new IntPtr[Count];
            var got = new List<short>();
            try
            {
                for (int i = 0; i < Count; i++)
                {
                    data[i] = Marshal.AllocHGlobal(bytes); heads[i] = Marshal.AllocHGlobal(size);
                    Marshal.StructureToPtr(new Header { Data = data[i], Length = bytes }, heads[i], false);
                    if ((r = waveInPrepareHeader(h, heads[i], size)) != 0 || (r = waveInAddBuffer(h, heads[i], size)) != 0) { error = L.F("Windows couldn't open the microphone (error {0}).", r); return null; }
                }
                if ((r = waveInStart(h)) != 0) { error = L.F("Windows couldn't open the microphone (error {0}).", r); return null; }
                int want = (int)(seconds * Tone.Rate), next = 0; var quiet = DateTime.Now;
                while (got.Count < want && !stop.IsCancellationRequested)
                {
                    var head = (Header)Marshal.PtrToStructure(heads[next], typeof(Header));
                    if ((head.Flags & 1 /* WHDR_DONE */) == 0)
                    {
                        if ((DateTime.Now - quiet).TotalSeconds > 4) { error = L.T("The microphone sends nothing. Is it plugged in?"); return null; }
                        Thread.Sleep(15); continue;
                    }
                    quiet = DateTime.Now;
                    var part = new short[head.Recorded / 2]; Marshal.Copy(data[next], part, 0, part.Length);
                    got.AddRange(part);
                    if (level != null) level(Peak(part));
                    if (waveInAddBuffer(h, heads[next], size) != 0) break;
                    next = (next + 1) % Count;
                }
                return got.ToArray();
            }
            finally
            {
                waveInReset(h);   // gives every buffer back before the memory goes
                for (int i = 0; i < Count; i++) if (heads[i] != IntPtr.Zero) { waveInUnprepareHeader(h, heads[i], size); Marshal.FreeHGlobal(heads[i]); }
                waveInClose(h);
                foreach (var d in data) if (d != IntPtr.Zero) Marshal.FreeHGlobal(d);
            }
        }

        internal static double Peak(short[] s) { int p = 0; foreach (short v in s) p = Math.Max(p, Math.Abs((int)v)); return p / 32768.0; }

        // What a recording says about the microphone.
        internal static TroubleResult Judge(short[] s)
        {
            // The first moments often hold a click from switching on.
            var rest = s.Length > Tone.Rate ? s.Skip(Tone.Rate / 4).ToArray() : s;
            double p = Peak(rest); int loud = rest.Count(v => Math.Abs((int)v) >= 32700);
            if (p < 0.0005) return   // a muted headset still sends a faint hiss
                new TroubleResult(Sev.Bad, L.T("Only silence. It's switched off (some have a button or a switch), or Windows doesn't let programs use it: press Microphone settings."));
            if (p < 0.012) return new TroubleResult(Sev.Warn, L.T("Almost nothing was heard. Did you speak? If so, this isn't the microphone you spoke into, or its volume is too low: press Microphone settings."));
            if (loud > rest.Length / 500) return new TroubleResult(Sev.Warn, L.T("It hears you, but it's too loud and will crackle: turn its volume down in Microphone settings, or move back a little."));
            return new TroubleResult(Sev.Good, L.T("It hears you. Press Play it back to hear how you sound."));
        }
    }

    // One color at a time over the whole screen, then two patterns.
    class ScreenTest : Form
    {
        internal static readonly string[] Steps = { "White", "Black", "Red", "Green", "Blue", "Gray", "Shades", "Lines" };
        int step;
        bool hint = true;
        internal int Step { get { return step; } }

        internal ScreenTest(Rectangle screen)
        {
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; Bounds = screen;
            ShowInTaskbar = false; TopMost = !Program.Testing; KeyPreview = true; DoubleBuffered = true; Text = L.T("Screen test");
            bool hidden = false;   // a pointer would hide the spot under it
            Shown += (s, e) => { hidden = true; Cursor.Hide(); };
            FormClosed += (s, e) => { if (hidden) Cursor.Show(); };
            MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) Go(1); else if (e.Button == MouseButtons.Right) Go(-1); };
            var t = new System.Windows.Forms.Timer { Interval = 6000 };
            t.Tick += (s, e) => { t.Stop(); hint = false; Invalidate(); };   // nothing in the way after that
            t.Start(); FormClosed += (s, e) => t.Dispose();
        }

        internal void Go(int by)
        {
            step += by;
            if (step < 0) step = 0;
            if (step >= Steps.Length) { Close(); return; }
            Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (k == Keys.Escape) { Close(); return true; }
            if (k == Keys.Left || k == Keys.Back || k == Keys.Up) { Go(-1); return true; }
            if (k == Keys.Space || k == Keys.Enter || k == Keys.Right || k == Keys.Down) { Go(1); return true; }
            return base.ProcessCmdKey(ref m, k);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var r = ClientRectangle; string s = Steps[step];
            Color c = s == "White" ? Color.White : s == "Black" ? Color.Black : s == "Red" ? Color.FromArgb(255, 0, 0) : s == "Green" ? Color.FromArgb(0, 255, 0) : s == "Blue" ? Color.FromArgb(0, 0, 255) : Color.FromArgb(128, 128, 128);
            g.Clear(c);
            if (s == "Shades")   // smooth from black to white, for each color: bands show a weak panel or a wrong color setting
                for (int i = 0; i < 4; i++)
                {
                    var box = new Rectangle(0, r.Height * i / 4, r.Width, r.Height * (i + 1) / 4 - r.Height * i / 4);
                    for (int x = 0; x < 256; x++)
                    {
                        int a = r.Width * x / 256, b = r.Width * (x + 1) / 256;
                        using (var br = new SolidBrush(i == 0 ? Color.FromArgb(x, x, x) : i == 1 ? Color.FromArgb(x, 0, 0) : i == 2 ? Color.FromArgb(0, x, 0) : Color.FromArgb(0, 0, x))) g.FillRectangle(br, a, box.Y, b - a, box.Height);
                    }
                }
            else if (s == "Lines")   // one pixel on, one off: blurry when the resolution isn't the screen's own
            {
                g.Clear(Color.Black);
                using (var fine = new HatchBrush(HatchStyle.Percent50, Color.White, Color.Black)) g.FillRectangle(fine, r.Width / 2, 0, r.Width - r.Width / 2, r.Height);
                for (int x = 0; x < r.Width / 2; x += 2) g.DrawLine(Pens.White, x, 0, x, r.Height);
                g.DrawRectangle(Pens.Red, 0, 0, r.Width - 1, r.Height - 1);
            }
            if (!hint) return;
            string text = L.F("{0} of {1}: {2}", step + 1, Steps.Length, L.T(s == "Shades" ? "smooth steps without bands" : s == "Lines" ? "sharp lines, and a red edge all around" : "dots that stay dark or lit, stains and lines")) + "\n" +
                          L.T("Click or Space: next.  Right-click: back.  Esc: stop.");
            using (var f = new Font("Segoe UI Semibold", 13f))
            {
                var size = g.MeasureString(text, f); var box = new RectangleF(r.Width / 2f - size.Width / 2 - 18, r.Height - size.Height - 70, size.Width + 36, size.Height + 24);
                using (var b = new SolidBrush(Color.FromArgb(24, 26, 32))) g.FillRectangle(b, box);
                g.DrawString(text, f, Brushes.White, box.X + 18, box.Y + 12);
            }
        }
    }

    class LevelBar : Control
    {
        double level, top;
        public LevelBar() { DoubleBuffered = true; }
        public void Show(double v) { level = v; top = Math.Max(v, top * 0.94); Invalidate(); }
        public void Clear() { level = top = 0; Invalidate(); }

        // Speech is quiet as a plain number: drawn on a loudness scale, from -54 dB to 0.
        internal static double Part(double v) { return v <= 0 ? 0 : Math.Max(0, Math.Min(1, 1 + 20 * Math.Log10(v) / 54)); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Panel2);
            int w = (int)(Part(level) * Width), t = (int)(Part(top) * Width);
            using (var b = new SolidBrush(level >= 0.98 ? Theme.Bad : Theme.Good)) e.Graphics.FillRectangle(b, 0, 0, w, Height);
            if (t > 0) using (var b = new SolidBrush(Theme.Text)) e.Graphics.FillRectangle(b, Math.Min(Width - Ui.S(2), t), 0, Ui.S(2), Height);
        }
    }

    // Repair and This PC → Test screen, sound and mic: for a new or used PC, or before a call.
    class TryOutDialog : Form
    {
        readonly TableLayoutPanel table;
        readonly Panel all;
        readonly Label sound, mic;
        readonly LevelBar bar;
        readonly List<Button> speakers = new List<Button>();
        readonly Button record, play;
        readonly List<Label> texts = new List<Label>();
        CancellationTokenSource stop;
        short[] recorded;
        bool busy;

        public static void Open(IWin32Window owner) { using (var d = new TryOutDialog(Mic.Speaker, Mic.Name)) d.ShowDialog(owner); }

        // The names of the speakers and the microphone; empty when there's none.
        internal TryOutDialog(string speaker, string microphone)
        {
            Text = L.T("Test screen, sound and mic"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            table = new TableLayoutPanel { ColumnCount = 1, BackColor = Theme.Bg, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Location = new Point(0, 0), Padding = new Padding(Ui.S(16), Ui.S(14), Ui.S(16), 0) };

            var a = Part("Screen", "Fills the screen with one color after another. Look for dots that stay dark or lit, stains and lines. With more than one screen, drag this window to the one to test.");
            var ra = Row(a);
            ra.Controls.Add(Ui.Btn("Test this screen", (s, e) => { using (var t = new ScreenTest(Screen.FromControl(this).Bounds)) t.ShowDialog(this); }, true));
            ra.Controls.Add(Ui.Btn("Monitor motion test", (s, e) => MotionTest.Open(this)));

            var b = Part("Speakers or headphones", speaker.Length > 0 ? L.F("Plays on: {0}. Two soft notes: check that they come from the side you pressed.", speaker) : L.T("This PC has no speakers or headphones connected."));
            var row = Row(b);
            foreach (var side in new[] { "Left", "Right", "Both sides" })
            {
                string which = side;
                var x = Ui.Btn(side, async (s, e) => await Speak(which)); x.Enabled = speaker.Length > 0;
                speakers.Add(x); row.Controls.Add(x);
            }
            row.Controls.Add(Ui.Btn("Sound settings", (s, e) => Util.Open("ms-settings:sound")));
            sound = Says(b);

            var c = Part("Microphone", microphone.Length > 0 ? L.F("Records with: {0}. Speak for 5 seconds. The recording stays in memory only and is gone when you close this window.", microphone) : L.T("This PC has no microphone connected."));
            bar = new LevelBar { Height = Ui.S(12), Width = Ui.S(400), Margin = new Padding(0, Ui.S(10), 0, 0), AccessibleName = L.T("How loud the microphone hears you") };
            c.Controls.Add(bar);
            row = Row(c);
            record = Ui.Btn("Record 5 seconds", async (s, e) => await Listen(), true); record.Enabled = microphone.Length > 0;
            play = Ui.Btn("Play it back", async (s, e) => await Back()); play.Enabled = false;
            row.Controls.Add(record); row.Controls.Add(play); row.Controls.Add(Ui.Btn("Microphone settings", (s, e) => Util.Open(Blocked() ? "ms-settings:privacy-microphone" : "ms-settings:sound")));
            mic = Says(c);

            all = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg }; all.Controls.Add(table); Controls.Add(all);
            var foot = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), 0) };
            var close = Ui.Btn("Close", (s, e) => Close());
            foot.Controls.Add(close); foot.Controls.Add(Ui.Btn("Keyboard and mouse", (s, e) => KeysDialog.Open(this))); foot.Controls.Add(Ui.Btn("Controller", (s, e) => PadDialog.Open(this))); foot.Controls.Add(Ui.Btn("Webcam", (s, e) => CamDialog.Open(this))); Controls.Add(foot); CancelButton = close;
            FormClosing += (s, e) => { if (stop != null) stop.Cancel(); recorded = null; };
            Fit(foot.Height);
            table.SizeChanged += (s, e) => Fit(foot.Height);
        }

        void Fit(int foot) { Ui.FitText(this, all, Ui.S(640), table.Height, foot); }

        FlowLayoutPanel Part(string title, string text)
        {
            var p = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), Ui.S(14)), Margin = new Padding(0, 0, 0, Ui.S(10)),
                                          MinimumSize = new Size(Ui.S(608), 0), MaximumSize = new Size(Ui.S(608), 0) };
            var h = Ui.Lbl(title, Theme.Head, Theme.Text); h.Margin = Padding.Empty; p.Controls.Add(h);
            var l = Ui.Lbl(text, Theme.Base, Theme.Muted); l.MaximumSize = new Size(Ui.S(570), 0); l.Margin = new Padding(0, Ui.S(4), 0, 0);
            p.Controls.Add(l); table.Controls.Add(p);
            return p;
        }

        static FlowLayoutPanel Row(Control parent)
        {
            var r = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, MaximumSize = new Size(Ui.S(576), 0), BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(10), 0, 0) };
            parent.Controls.Add(r); return r;
        }

        static Label Says(Control parent)
        {
            var l = Ui.Lbl("", Theme.Bold, Theme.Text); l.MaximumSize = new Size(Ui.S(570), 0); l.Margin = new Padding(0, Ui.S(8), 0, 0); l.Visible = false;
            parent.Controls.Add(l); return l;
        }

        static void Tell(Label l, Sev sev, string text) { l.Text = text; l.ForeColor = sev == Sev.Info ? Theme.Text : Theme.For(sev); l.Visible = true; l.Parent.PerformLayout(); l.Parent.Parent.PerformLayout(); }

        internal string SoundSays { get { return sound.Text; } }
        internal string MicSays { get { return mic.Text; } }
        internal bool CanPlay { get { return play.Enabled; } }

        // Windows' switch for desktop programs' microphone use, or the one for the whole PC.
        static bool Blocked()
        {
            const string key = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";
            foreach (var k in new[] { key, key + @"\NonPackaged" })
                foreach (var h in new[] { Microsoft.Win32.RegistryHive.CurrentUser, Microsoft.Win32.RegistryHive.LocalMachine })
                    if ("Deny".Equals(Util.RegVal(h, Microsoft.Win32.RegistryView.Registry64, k, "Value") as string, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        void Lock(bool on, bool canSpeak)
        {
            busy = on;
            foreach (var b in speakers) b.Enabled = !on && canSpeak;
            record.Enabled = !on && Mic.Any; play.Enabled = !on && recorded != null && recorded.Length > 0;
        }

        internal static Func<byte[], string> Player = Tone.Play;    // the self-test's stand-ins
        internal static Func<double, Action<double>, CancellationToken, Tuple<short[], string>> Recorder = (s, l, c) => { string e; var r = Mic.Record(s, l, c, out e); return Tuple.Create(r, e); };

        internal async Task Speak(string side)
        {
            if (busy) return;
            Lock(true, true);
            Tell(sound, Sev.Info, side == "Left" ? L.T("Playing on the left…") : side == "Right" ? L.T("Playing on the right…") : L.T("Playing on both sides…"));
            string err = await Task.Run(() => Player(Tone.Wav(Tone.Chime(side != "Right", side != "Left"), 2)));
            if (IsDisposed) return;
            Lock(false, true);
            if (err != null) Tell(sound, Sev.Warn, L.F("Windows couldn't play it: {0}", err));
            else Tell(sound, Sev.Info, side == "Left" ? L.T("That was the left side. Nothing heard? Check the volume and Sound settings. Only on the right? The cables or headphones are swapped. On both? A surround effect (DTS, Dolby, Windows Sonic) mixes the sides: turn it off to test each one.")
                                     : side == "Right" ? L.T("That was the right side. Nothing heard? Check the volume and Sound settings. Only on the left? The cables or headphones are swapped. On both? A surround effect (DTS, Dolby, Windows Sonic) mixes the sides: turn it off to test each one.")
                                     : L.T("That was both sides. Heard nothing? Check the volume and Sound settings."));
        }

        internal async Task Listen()
        {
            if (busy) return;
            bool canSpeak = speakers[0].Enabled;
            Lock(true, canSpeak); recorded = null; bar.Clear();
            Tell(mic, Sev.Info, L.T("Speak now…"));
            stop = new CancellationTokenSource(); var token = stop.Token;
            Action<double> level = v => { try { if (!IsDisposed && IsHandleCreated) BeginInvoke((Action)(() => bar.Show(v))); } catch { } };
            var r = await Task.Run(() => Recorder(5, level, token));
            if (IsDisposed || token.IsCancellationRequested) return;
            recorded = r.Item1; bar.Clear();
            Lock(false, canSpeak);
            if (r.Item1 == null || r.Item1.Length == 0) { Tell(mic, Sev.Warn, r.Item2 ?? L.T("The microphone sends nothing. Is it plugged in?")); return; }
            var j = Mic.Judge(r.Item1);
            Tell(mic, j.Sev, j.Text);
        }

        internal async Task Back()
        {
            var r = recorded;
            if (busy || r == null) return;
            bool canSpeak = speakers[0].Enabled;
            Lock(true, canSpeak);
            string err = await Task.Run(() => Player(Tone.Wav(r, 1)));
            if (IsDisposed) return;
            Lock(false, canSpeak);
            if (err != null) Tell(mic, Sev.Warn, L.F("Windows couldn't play it: {0}", err));
        }
    }
}
