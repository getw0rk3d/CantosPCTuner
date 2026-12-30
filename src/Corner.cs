using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // The small counter in the corner of the screen, over the game: pictures per second, temperature and load. It's an ordinary window
    // that the mouse goes through. Nothing is put into the game, so its anti-cheat has nothing to complain about. That's
    // also why it can't be seen over a game that has the screen all to itself ("exclusive full screen").
    class Corner : Form
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        internal static readonly string[][] Places = { new[] { "tl", "Top left" }, new[] { "tr", "Top right" }, new[] { "bl", "Bottom left" }, new[] { "br", "Bottom right" } };
        internal static readonly string[][] Parts = { new[] { "fps", "Pictures per second (FPS)" }, new[] { "temp", "Temperature of the graphics card" }, new[] { "gpu", "How busy the graphics card is" }, new[] { "cpu", "How busy the processor is" }, new[] { "ram", "How full the memory is" } };
        internal static string Place { get { string v = Settings.Get("cornerAt"); return Places.Any(p => p[0] == v) ? v : "tl"; } set { Settings.Set("cornerAt", value); } }
        internal static int Large { get { int v; return int.TryParse(Settings.Get("cornerSize"), out v) && v >= 0 && v <= 2 ? v : 1; } set { Settings.Set("cornerSize", value.ToString()); } }
        internal static List<string> Shown_ { get { string v = Settings.Get("cornerParts"); return v == null ? new List<string> { "fps", "temp", "gpu" } : v.Split(',').Where(x => Parts.Any(p => p[0] == x)).ToList(); } set { Settings.Set("cornerParts", string.Join(",", value)); } }

        // ---- On and off ----

        static Corner one; static LiveMeter meter; static System.Windows.Forms.Timer clock; static bool busy;
        internal static Func<LiveNow> Meter;                     // the self-test puts stand-ins here
        internal static bool On { get { return one != null; } }
        internal static Corner Form_ { get { return one; } }
        internal static event Action Changed;

        // null, or why the pictures can't be counted.
        internal static string Begin()
        {
            if (one != null) return null; string no = Power.Armed ? Fps.Hold("corner") : "test"; one = new Corner(); one.Set(new LiveNow { At = DateTime.Now }); one.FormClosed += (s, e) => End(); one.Show();
            clock = new System.Windows.Forms.Timer { Interval = 1000 }; clock.Tick += (s, e) => Beat(); clock.Start(); var c = Changed; if (c != null) c(); return no;
        }
        internal static void End()
        {
            var o = one; if (o == null) return; one = null; clock.Dispose(); clock = null; if (!o.IsDisposed) o.Close(); var m = meter; meter = null; Task.Run(() => { Fps.Free("corner"); if (m != null) lock (m) m.Dispose(); }); var c = Changed; if (c != null) c();
        }
        static async void Beat()
        {
            if (busy || one == null) return; busy = true; try
            {
                var now = await Task.Run(() => { try { if (Meter != null) return Meter(); var m = meter ?? (meter = new LiveMeter()); LiveNow n; lock (m) n = m.Read(); if (Fps.On) n.Fps = Fps.Front(); return n; } catch (Exception ex) { Util.Log("Corner: " + ex.Message); return null; } });
                if (one != null && now != null) { one.Set(now); one.Follow(); }
            }
            finally { busy = false; }
        }
        internal static void Redo() { if (one != null) { one.Set(one.last); one.Follow(); } }

        // ---- The window ----

        class Line { public string Word, Value, Widest; public bool Big, Warn; }
        List<Line> lines = new List<Line>(); LiveNow last; Font small, big; Screen on;

        protected override bool ShowWithoutActivation { get { return true; } }
        // No focus, not in Alt+Tab, the mouse goes through it, on top.
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08000000 | 0x80 | 0x20 | 0x80000 | (Program.Testing ? 0 : 0x8); return c; } }

        internal Corner()
        {
            Text = L.T("Small counter in the corner"); AccessibleName = Text; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(16, 18, 22); ForeColor = Color.White; Opacity = 0.78; DoubleBuffered = true; on = Screen.PrimaryScreen;
        }

        internal void Set(LiveNow n)
        {
            last = n; float k = Large == 0 ? 9f : Large == 1 ? 11.5f : 15f; if (small == null || Math.Abs(small.Size - k) > 0.1) { if (small != null) { small.Dispose(); big.Dispose(); } small = new Font("Segoe UI Semibold", k); big = new Font("Segoe UI Semibold", k * 1.9f); }
            var want = Shown_; var l = new List<Line>(); Func<double?, string> pc = v => v.HasValue ? LiveDialog.Percent(v.Value) : "—";
            if (want.Contains("fps")) l.Add(new Line { Word = "FPS", Value = n.Fps.HasValue ? n.Fps.Value.ToString("0", L.Culture) : "—", Widest = "888", Big = true });
            if (want.Contains("temp") && (n.Temp.HasValue || !want.Contains("gpu"))) l.Add(new Line { Word = "GPU", Value = n.Temp.HasValue ? n.Temp.Value.ToString("0", L.Culture) + " °C" : "—", Widest = "100 °C", Warn = n.Temp >= LiveDialog.HotGpu });
            if (want.Contains("gpu")) l.Add(new Line { Word = "GPU", Value = pc(n.Gpu), Widest = "100%" });
            if (want.Contains("cpu")) l.Add(new Line { Word = "CPU", Value = pc(n.Cpu), Widest = "100%", Warn = n.Cpu >= 95 });
            if (want.Contains("ram")) l.Add(new Line { Word = "RAM", Value = pc(n.Mem), Widest = "100%", Warn = n.Mem >= 90 });
            lines = l; int w = 0, h = Ui.S(6); foreach (var x in l) { var f = x.Big ? big : small; w = Math.Max(w, Wide(x.Word, small) + Ui.S(12) + Math.Max(Wide(x.Widest, f), Wide(x.Value, f))); h += High(f); } if (l.Count == 0) { w = Ui.S(20); h = Ui.S(14); }
            var size = new Size(w + Ui.S(20), h + Ui.S(6)); if (Size != size) { Size = size; Put(); } AccessibleDescription = string.Join(", ", l.Select(x => x.Word + " " + x.Value)); Invalidate();
        }
        static int Wide(string t, Font f) { return TextRenderer.MeasureText(t, f, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width; }
        static int High(Font f) { return (int)Math.Ceiling(f.GetHeight(96f * Ui.S(100) / 100f) * (f.Size > 16 ? 0.95 : 1.05)); }
        internal string Says { get { return AccessibleDescription; } }

        // Goes to the screen the game is on.
        internal void Follow() { var h = GetForegroundWindow(); var s = h == IntPtr.Zero ? null : Screen.FromHandle(h); if (s != null && !Program.Testing) on = s; Put(); }
        void Put() { var a = on.Bounds; string p = Place; int gap = Ui.S(10); var at = new Point(p[1] == 'l' ? a.Left + gap : a.Right - gap - Width, p[0] == 't' ? a.Top + gap : a.Bottom - gap - Height); if (Program.Testing) at.Offset(-30000, 0); if (Location != at) Location = at; }

        protected override void OnPaint(PaintEventArgs e)
        {
            int y = Ui.S(6); foreach (var x in lines)
            {
                var f = x.Big ? big : small; int h = High(f), sh = High(small); TextRenderer.DrawText(e.Graphics, x.Word, small, new Rectangle(Ui.S(10), y + (h - sh) / 2, Width, sh), Color.FromArgb(170, 176, 186), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(e.Graphics, x.Value, f, new Rectangle(0, y, Width - Ui.S(10), h), x.Warn ? Color.FromArgb(255, 176, 64) : x.Big ? Color.FromArgb(120, 226, 140) : Color.White, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.Right | TextFormatFlags.VerticalCenter); y += h;
            }
        }
        protected override void Dispose(bool all) { if (all && small != null) { small.Dispose(); big.Dispose(); small = big = null; } base.Dispose(all); }
    }

    class CornerDialog : CardDialog
    {
        readonly Button key; readonly Label says; internal readonly ComboBox Where, How; internal readonly List<CheckBox> Ticks = new List<CheckBox>(); readonly Action changed;
        public static void Open(IWin32Window owner) { using (var d = new CornerDialog()) d.ShowDialog(owner); }

        internal CornerDialog() : base("Small counter in the corner", 640)
        {
            var p = Part("Over the game, in a corner", L.T("Shows how fast the game runs and how warm the graphics card gets while you play. The mouse goes through it, and nothing is put into the game."));
            Where = Ui.Combo(170); Where.Items.AddRange(Corner.Places.Select(x => L.T(x[1])).ToArray()); Where.SelectedIndex = Array.FindIndex(Corner.Places, x => x[0] == Corner.Place); Where.AccessibleName = L.T("Which corner"); Where.SelectedIndexChanged += (s, e) => { Corner.Place = Corner.Places[Where.SelectedIndex][0]; Corner.Redo(); };
            How = Ui.Combo(130); How.Items.AddRange(new object[] { L.T("Small"), L.T("Medium"), L.T("Large") }); How.SelectedIndex = Corner.Large; How.AccessibleName = L.T("How large"); How.SelectedIndexChanged += (s, e) => { Corner.Large = How.SelectedIndex; Corner.Redo(); };
            Row(p, Word(L.T("Which corner")), Where, Word(L.T("How large")), How); var on = Corner.Shown_;
            foreach (var x in Corner.Parts) { string id = x[0]; var c = Tick(x[1], on.Contains(id)); c.Tag = id; c.Margin = new Padding(0, Ui.S(8), 0, 0); c.CheckedChanged += (s, e) => { Corner.Shown_ = Ticks.Where(t => t.Checked).Select(t => (string)t.Tag).ToList(); Corner.Redo(); }; Ticks.Add(c); p.Controls.Add(c); }
            key = Ui.Btn("Show the counter", (s, e) => Press(), true); Row(p, key); says = Says(p);
            var q = Part("If you don't see it in the game", L.T("Set the game to “borderless” or “windowed full screen” in its own picture settings. In plain “full screen” some older games keep everything else off the screen. It stays there until you take it away or close Cantos PC Tuner.")); if (q == null) return;
            Ready(); changed = () => Later(Fill); Corner.Changed += changed; FormClosed += (s, e) => Corner.Changed -= changed; Fill();
            if (!Corner.On && !Util.IsAdmin) Tell(says, Sev.Info, L.T("Counting the pictures per second needs administrator rights: use “Restart as administrator” at the bottom left first. The rest works without."));
        }

        void Fill() { key.Text = L.T(Corner.On ? "Take it away" : "Show the counter"); }
        internal void Press()
        {
            if (Corner.On) { Corner.End(); Fill(); Tell(says, Sev.Info, L.T("It's gone.")); return; } string no = Corner.Begin(); Fill();
            Tell(says, no == null || no == "test" ? Sev.Good : Sev.Info, no == "administrator" ? L.T("It's there now, without the pictures per second: those need administrator rights.") : no == null || no == "test" ? L.T("It's there now. Start your game.") : L.T("It's there now, but Windows doesn't let the pictures be counted. Close other programs that show them, and try again."));
        }
        internal string Answer { get { return says.Text; } }
    }
}
