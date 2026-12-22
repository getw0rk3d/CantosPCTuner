using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PCTuner
{
    // What a game controller says at one moment. Sticks go from -1 to 1 (up is 1), triggers from 0 to 1.
    class PadState
    {
        public string Id, Name;
        public bool Xbox;                    // speaks Windows' own controller language: it can shake, and tells its battery
        public HashSet<string> Down = new HashSet<string>();
        public double Lx, Ly, Rx, Ry, Lt, Rt;
        public int Buttons;                  // how many buttons it has, for one that isn't an Xbox one
        public string Battery;
    }

    static class Pads
    {
        [StructLayout(LayoutKind.Sequential)] struct XState { public uint Packet; public ushort Buttons; public byte Lt, Rt; public short Lx, Ly, Rx, Ry; }
        [StructLayout(LayoutKind.Sequential)] struct XShake { public ushort Low, High; }
        [StructLayout(LayoutKind.Sequential)] struct XBattery { public byte Type, Level; }
        [DllImport("xinput1_4.dll")] static extern uint XInputGetState(uint index, out XState s);
        [DllImport("xinput1_4.dll")] static extern uint XInputSetState(uint index, ref XShake s);
        [DllImport("xinput1_4.dll")] static extern uint XInputGetBatteryInformation(uint index, byte kind, out XBattery b);

        [StructLayout(LayoutKind.Sequential)] struct JoyInfo { public uint Size, Flags, X, Y, Z, R, U, V, Buttons, Number, Pov, Reserved1, Reserved2; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct JoyCaps
        {
            public ushort Maker, Product; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            public uint Xmin, Xmax, Ymin, Ymax, Zmin, Zmax, Buttons, PeriodMin, PeriodMax, Rmin, Rmax, Umin, Umax, Vmin, Vmax, Caps, MaxAxes, Axes, MaxButtons;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Key; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Driver;
        }
        [DllImport("winmm.dll")] static extern uint joyGetPosEx(uint id, ref JoyInfo i);
        [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "joyGetDevCapsW")] static extern uint joyGetDevCaps(UIntPtr id, out JoyCaps c, uint size);

        internal static readonly string[] Names = { "Up", "Down", "Left", "Right", "Start", "Back", "L3", "R3", "LB", "RB", "", "", "A", "B", "X", "Y" };

        internal static Func<List<PadState>> Reader = Read;               // the self-test's controller
        internal static Action<string, double, double> Shaker = Shake;
        static bool noXbox;
        static readonly DateTime[] looked = new DateTime[4];              // asking for one that isn't there is slow: every 2 seconds is enough
        static readonly Dictionary<uint, JoyCaps> caps = new Dictionary<uint, JoyCaps>();

        static double Part(short v) { return Math.Max(-1, v / 32767.0); }
        static double Part(uint v, uint min, uint max) { return max > min ? Math.Max(-1, Math.Min(1, ((double)v - min) / (max - min) * 2 - 1)) : 0; }

        static List<PadState> Read()
        {
            var l = new List<PadState>();
            for (uint i = 0; i < 4 && !noXbox; i++)
            {
                if (looked[i] > DateTime.UtcNow) continue;
                try
                {
                    XState s;
                    if (XInputGetState(i, out s) != 0) { looked[i] = DateTime.UtcNow.AddSeconds(2); continue; }
                    var p = new PadState { Id = "x" + i, Name = L.F("Controller {0}", i + 1), Xbox = true, Lx = Part(s.Lx), Ly = Part(s.Ly), Rx = Part(s.Rx), Ry = Part(s.Ry), Lt = s.Lt / 255.0, Rt = s.Rt / 255.0 };
                    for (int b = 0; b < 16; b++) if ((s.Buttons >> b & 1) != 0 && Names[b].Length > 0) p.Down.Add(Names[b]);
                    XBattery bat;
                    if (XInputGetBatteryInformation(i, 0, out bat) == 0) p.Battery = bat.Type == 1 ? L.T("with a cable") : bat.Type == 2 || bat.Type == 3 ? L.T(new[] { "battery empty", "battery low", "battery half full", "battery full" }[Math.Min((byte)3, bat.Level)]) : null;
                    l.Add(p);
                }
                catch (DllNotFoundException) { noXbox = true; }
                catch (EntryPointNotFoundException) { noXbox = true; }
            }
            if (l.Count > 0) return l;   // the older way lists the same ones again
            for (uint i = 0; i < 16; i++)
            {
                var j = new JoyInfo { Flags = 0xFF }; j.Size = (uint)Marshal.SizeOf(j);
                if (joyGetPosEx(i, ref j) != 0) { caps.Remove(i); continue; }
                JoyCaps c;
                if (!caps.TryGetValue(i, out c)) { if (joyGetDevCaps((UIntPtr)i, out c, (uint)Marshal.SizeOf(typeof(JoyCaps))) != 0) continue; caps[i] = c; }
                l.Add(FromJoy(i, c.Buttons, Part(j.X, c.Xmin, c.Xmax), -Part(j.Y, c.Ymin, c.Ymax), Part(j.Z, c.Zmin, c.Zmax), -Part(j.R, c.Rmin, c.Rmax), j.Buttons, j.Pov));
            }
            return l;
        }

        // A PlayStation, Switch or other controller. The four arrows come as one direction in hundredths of a degree.
        internal static PadState FromJoy(uint id, uint buttons, double lx, double ly, double rx, double ry, uint down, uint pov)
        {
            var p = new PadState { Id = "j" + id, Name = L.F("Controller {0}", id + 1), Lx = lx, Ly = ly, Rx = rx, Ry = ry, Buttons = (int)Math.Min(32, buttons) };
            for (int b = 0; b < p.Buttons; b++) if ((down >> b & 1) != 0) p.Down.Add((b + 1).ToString());
            if (pov != 0xFFFF && pov < 36000)
            {
                if (pov > 29000 || pov < 7000) p.Down.Add("Up"); if (pov > 2000 && pov < 16000) p.Down.Add("Right");
                if (pov > 11000 && pov < 25000) p.Down.Add("Down"); if (pov > 20000 && pov < 34000) p.Down.Add("Left");
            }
            return p;
        }

        static void Shake(string id, double low, double high)
        {
            if (id == null || id[0] != 'x') return;
            var s = new XShake { Low = (ushort)(low * 65535), High = (ushort)(high * 65535) };
            try { XInputSetState((uint)(id[1] - '0'), ref s); } catch (Exception ex) { Util.Log("Controller: " + ex.Message); }
        }

        // ---- A stick that drifts ----

        // Where the sticks rest, from samples taken with nobody touching them. Games ignore about the first quarter of a stick's
        // way; a stick resting further out moves things by itself.
        internal static string Drift(List<PadState> rest, out Sev sev)
        {
            sev = Sev.Good;
            if (rest.Count < 5) { sev = Sev.Warn; return L.T("The controller stopped answering. Is it still connected?"); }
            Func<Func<PadState, double>, Func<PadState, double>, double> off = (x, y) => { double a = rest.Average(x), b = rest.Average(y); return Math.Sqrt(a * a + b * b); };
            Func<Func<PadState, double>, double> move = x => rest.Max(x) - rest.Min(x);
            double left = off(p => p.Lx, p => p.Ly), right = off(p => p.Rx, p => p.Ry);
            if (Math.Max(Math.Max(move(p => p.Lx), move(p => p.Ly)), Math.Max(move(p => p.Rx), move(p => p.Ry))) > 0.3) { sev = Sev.Info; return L.T("A stick moved during the check. Put the controller down and try again."); }
            Func<double, string> pct = v => LiveDialog.Percent(v * 100);
            string worst = left >= right ? L.T("The left stick") : L.T("The right stick"); double most = Math.Max(left, right);
            if (most > 0.24) { sev = Sev.Bad; return L.F("{0} drifts: at rest it stands {1} from the middle, so games move by themselves. Cleaning around the stick helps sometimes; otherwise it needs a repair, or a larger dead zone in the game's settings.", worst, pct(most)); }
            if (most > 0.12) { sev = Sev.Warn; return L.F("{0} rests {1} from the middle. Most games ignore that. If one doesn't, make the dead zone in its settings a bit larger.", worst, pct(most)); }
            return L.F("Both sticks come back to the middle (left {0}, right {1} off). No drift.", pct(left), pct(right));
        }
    }

    // The controller as a drawing: what's pressed lights up, and what worked once keeps a green edge.
    class PadView : Control
    {
        internal readonly HashSet<string> Seen = new HashSet<string>();
        readonly double[] reach = new double[32], reachR = new double[32];   // how far each stick got, in 32 directions
        PadState now;

        public PadView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel; Font = Theme.Bold; AccessibleRole = AccessibleRole.Graphic; AccessibleName = L.T("Controller test");
        }

        public void Restart() { Seen.Clear(); Array.Clear(reach, 0, 32); Array.Clear(reachR, 0, 32); Invalidate(); }

        public void Show(PadState p)
        {
            now = p;
            if (p != null)
            {
                foreach (var b in p.Down) Seen.Add(b);
                if (p.Lt > 0.9) Seen.Add("LT"); if (p.Rt > 0.9) Seen.Add("RT");
                Mark(reach, p.Lx, p.Ly); Mark(reachR, p.Rx, p.Ry);
            }
            AccessibleDescription = p == null ? "" : string.Join(", ", p.Down);
            Invalidate();
        }

        static void Mark(double[] r, double x, double y)
        {
            double d = Math.Sqrt(x * x + y * y); if (d < 0.2) return;
            int i = (int)Math.Round((Math.Atan2(y, x) + Math.PI) / (2 * Math.PI) * 32) % 32; r[i] = Math.Max(r[i], Math.Min(1, d));
        }

        // How far the stick reaches all around; under 0 until it was turned in a full circle.
        internal static double Around(double[] r) { return r.Any(v => v < 0.2) ? -1 : r.Min(); }
        internal double LeftReach { get { return Around(reach); } }
        internal double RightReach { get { return Around(reachR); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = Math.Min(Width / 560f, Height / 250f); g.TranslateTransform((Width - 560 * k) / 2, 0); g.ScaleTransform(k, k);
            var p = now ?? new PadState { Xbox = true };
            using (var small = new Font(Font.FontFamily, 12f, GraphicsUnit.Pixel)) using (var edge = new Pen(Theme.Border, 2)) using (var body = new SolidBrush(Theme.PanelAlt))
            {
                using (var path = new GraphicsPath())
                {
                    path.AddClosedCurve(new[] { new PointF(120, 45), new PointF(280, 52), new PointF(440, 45), new PointF(500, 110), new PointF(528, 215), new PointF(470, 235), new PointF(390, 190), new PointF(280, 184), new PointF(170, 190), new PointF(90, 235), new PointF(32, 215), new PointF(60, 110) }, 0.35f);
                    g.FillPath(body, path); g.DrawPath(edge, path);
                }
                Trigger(g, small, "LT", p.Lt, 96, 4); Trigger(g, small, "RT", p.Rt, 384, 4);
                Stick(g, small, p.Lx, p.Ly, reach, 132, 108, "L3", p); Stick(g, small, p.Rx, p.Ry, reachR, 350, 160, "R3", p);
                Spot(g, small, p, "Up", "▲", 210, 136, 12); Spot(g, small, p, "Down", "▼", 210, 184, 12); Spot(g, small, p, "Left", "◀", 186, 160, 12); Spot(g, small, p, "Right", "▶", 234, 160, 12);
                if (p.Xbox)
                {
                    Spot(g, small, p, "LB", "LB", 132, 48, 14); Spot(g, small, p, "RB", "RB", 428, 48, 14);
                    Spot(g, small, p, "Back", "⧉", 246, 100, 12); Spot(g, small, p, "Start", "☰", 314, 100, 12);
                    Spot(g, small, p, "Y", "Y", 428, 80, 15); Spot(g, small, p, "A", "A", 428, 140, 15); Spot(g, small, p, "X", "X", 398, 110, 15); Spot(g, small, p, "B", "B", 458, 110, 15);
                }
                else for (int i = 0; i < p.Buttons; i++) Spot(g, small, p, (i + 1).ToString(), (i + 1).ToString(), 246 + i % 8 * 30, 66 + i / 8 * 28, 12);
            }
        }

        void Spot(Graphics g, Font f, PadState p, string id, string text, float x, float y, float r)
        {
            bool on = p.Down.Contains(id);
            using (var b = new SolidBrush(on ? Theme.Accent : Theme.Panel2)) g.FillEllipse(b, x - r, y - r, 2 * r, 2 * r);
            using (var n = new Pen(Seen.Contains(id) ? Theme.Good : Theme.Border, 2)) g.DrawEllipse(n, x - r, y - r, 2 * r, 2 * r);
            Middle(g, f, text, x, y, on ? Color.White : Theme.Text);
        }

        static void Middle(Graphics g, Font f, string text, float x, float y, Color c)
        {
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) using (var b = new SolidBrush(c)) g.DrawString(text, f, b, x, y + 0.5f, sf);
        }

        void Trigger(Graphics g, Font f, string id, double v, float x, float y)
        {
            using (var b = new SolidBrush(Theme.Panel2)) g.FillRectangle(b, x, y, 80, 18);
            using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, x, y, (float)(80 * v), 18);
            using (var n = new Pen(Seen.Contains(id) ? Theme.Good : Theme.Border, 2)) g.DrawRectangle(n, x, y, 80, 18);
            Middle(g, f, id + " " + LiveDialog.Percent(v * 100), x + 40, y + 9, v > 0.5 ? Color.White : Theme.Text);
        }

        void Stick(Graphics g, Font f, double x, double y, double[] far, float cx, float cy, string id, PadState p)
        {
            const float R = 34;
            using (var b = new SolidBrush(Theme.Panel2)) g.FillEllipse(b, cx - R, cy - R, 2 * R, 2 * R);
            using (var n = new Pen(Theme.Border, 2)) g.DrawEllipse(n, cx - R, cy - R, 2 * R, 2 * R);
            for (int i = 0; i < 32; i++)   // how far it got, all around
            {
                if (far[i] < 0.2) continue;
                double a = i * 2 * Math.PI / 32 - Math.PI; float d = (float)(R * far[i]);
                using (var n = new Pen(far[i] > 0.93 ? Theme.Good : Theme.Warn, 3)) g.DrawArc(n, cx - d, cy - d, 2 * d, 2 * d, (float)(-a * 180 / Math.PI) - 5, 10);
            }
            bool on = p.Down.Contains(id); float px = cx + (float)(x * (R - 10)), py = cy - (float)(y * (R - 10));
            using (var b = new SolidBrush(on ? Theme.Accent : Theme.Muted)) g.FillEllipse(b, px - 11, py - 11, 22, 22);
            if (Seen.Contains(id)) using (var n = new Pen(Theme.Good, 2)) g.DrawEllipse(n, px - 11, py - 11, 22, 22);
        }
    }

    // Repair → Controller test: every button, the triggers, how far the sticks go, and whether they drift.
    class PadDialog : CardDialog
    {
        readonly PadView view = new PadView();
        readonly ComboBox which;
        readonly Label says, name;
        readonly Button rest, shake;
        readonly Timer tick = new Timer { Interval = 15 };
        List<PadState> resting; DateTime until; List<string> ids = new List<string>();
        Timer calm;
        internal static double RestSeconds = 3;

        public static void Open(IWin32Window owner) { using (var d = new PadDialog()) d.ShowDialog(owner); }

        internal PadDialog() : base("Controller test", 680)
        {
            var a = Part("Press every button once", "Buttons light up while you hold them and keep a green edge after. Pull both triggers all the way, and turn each stick once around its edge: the ring turns green where it goes all the way.");
            name = Word(""); name.Font = Theme.Bold;
            which = Ui.Combo(220); which.AccessibleName = L.T("Controller"); which.Visible = false; which.SelectedIndexChanged += (s, e) => view.Restart();
            Row(a, name, which);
            view.Size = new Size(Ui.S(610), Ui.S(270)); view.Margin = new Padding(0, Ui.S(8), 0, 0); a.Controls.Add(view);
            var b = Part("Does a stick drift?", "Drift is when a stick you don't touch still says it moves: the camera turns or your character walks by itself. Put the controller down, then press the button.");
            rest = Ui.Btn("Check for drift", (s, e) => Rest(), true); shake = Ui.Btn("Shake it", (s, e) => Shake());
            Row(b, rest, shake, Ui.Btn("Start over", (s, e) => { view.Restart(); says.Visible = false; }));
            says = Says(b);
            Ready();
            tick.Tick += (s, e) => Look(); tick.Start(); Look();
            FormClosed += (s, e) => { tick.Dispose(); Still(); };
        }

        internal string Verdict { get { return says.Text; } }
        internal string Named { get { return name.Text; } }
        internal PadView View { get { return view; } }
        internal bool CanShake { get { return shake.Enabled; } }

        PadState Now(List<PadState> all) { int i = Math.Max(0, which.SelectedIndex); return i < all.Count ? all[i] : null; }

        internal void Look()
        {
            List<PadState> all; try { all = Pads.Reader(); } catch (Exception ex) { tick.Stop(); Util.Log("Controller: " + ex); Tell(says, Sev.Warn, ex.Message); return; }
            var have = all.Select(p => p.Id).ToList();
            if (!have.SequenceEqual(ids))
            {
                int keep = Math.Max(0, which.SelectedIndex); ids = have;
                which.Items.Clear(); foreach (var p in all) which.Items.Add(p.Name);
                if (all.Count > 0) which.SelectedIndex = Math.Min(keep, all.Count - 1);
                which.Visible = all.Count > 1;
            }
            var now = Now(all);
            name.Text = now == null ? L.T("No controller found. Connect one with a cable or Bluetooth: it shows up here by itself.") : (all.Count > 1 ? "" : now.Name) + (now.Battery != null ? (all.Count > 1 ? "" : ", ") + now.Battery : "");
            rest.Enabled = now != null && resting == null; shake.Enabled = now != null && now.Xbox && calm == null;
            view.Show(now);
            if (resting == null) return;
            if (now != null) resting.Add(now);
            if (DateTime.UtcNow < until) return;
            Sev sev; string text = Pads.Drift(resting, out sev); resting = null;
            double l = view.LeftReach, r = view.RightReach;
            if (sev == Sev.Good && (l > 0 && l < 0.85 || r > 0 && r < 0.85)) { sev = Sev.Warn; text += " " + L.F("But a stick doesn't reach its edge everywhere (left {0}, right {1}).", l < 0 ? "—" : LiveDialog.Percent(l * 100), r < 0 ? "—" : LiveDialog.Percent(r * 100)); }
            Tell(says, sev, text);
        }

        void Rest() { resting = new List<PadState>(); until = DateTime.UtcNow.AddSeconds(RestSeconds); Tell(says, Sev.Info, L.T("Don't touch the sticks for 3 seconds…")); }
        internal void Check() { Rest(); }

        void Shake()
        {
            var now = Now(Pads.Reader()); if (now == null) return;
            string id = now.Id; Pads.Shaker(id, 0.8, 0.8); Tell(says, Sev.Info, L.T("It shakes for half a second. Felt nothing? Vibration may be off on the controller, or its motors are broken."));
            calm = new Timer { Interval = 600 }; calm.Tick += (s, e) => { Still(); Pads.Shaker(id, 0, 0); }; calm.Start(); shaken = id;
        }
        string shaken;
        void Still() { if (calm == null) return; calm.Dispose(); calm = null; Pads.Shaker(shaken, 0, 0); }
    }
}
