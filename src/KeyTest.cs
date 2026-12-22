using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PCTuner
{
    // One key or mouse button: is it down now, how often was it pressed, and did it ever press itself twice?
    class Pressed
    {
        // Faster than a finger lets go and presses again. Windows counts time in steps of about 16 ms.
        public const int TooFast = 31;
        public int Count, Twice;
        public bool Down;
        int up; bool wasUp;

        // Returns true when this press came by itself, right after the one before.
        public bool Press(int time)
        {
            if (Down) return false;            // Windows repeats a key that's held
            bool self = wasUp && unchecked(time - up) >= 0 && unchecked(time - up) <= TooFast;
            Down = true; Count++; if (self) Twice++;
            return self;
        }
        public void Release(int time) { Down = false; if (Count == 0) Count = 1; up = time; wasUp = true; }   // Print Screen only says when it's let go
        public void Clear() { Count = Twice = 0; Down = wasUp = false; }
        public void Forget() { Down = false; wasUp = false; }
    }

    // The keyboard, drawn. It only sees keys while its own window is in front: no key is written down or kept.
    class KeyBoard : Control
    {
        internal class Key : Pressed { public int Code; public string Name; public float X, Y, W, H; public bool Letter; }   // Code: scan code, + 0x100 for the second key of a pair

        readonly List<Key> keys = new List<Key>();
        readonly Dictionary<int, Key> byCode = new Dictionary<int, Key>();
        public readonly List<string> Others = new List<string>();   // keys that aren't in the picture: volume, play…
        public int Most;                                            // most keys down at once
        public bool Iso { get; private set; }                       // the European shape: a tall Enter and a key beside the left Shift
        public event Action Changed; public event Action HeldEsc;
        public Key LastTwice { get; private set; }
        int escSince; bool escDown, escSaid;

        [DllImport("user32.dll")] static extern uint MapVirtualKeyW(uint code, uint type);
        [DllImport("user32.dll")] static extern int GetMessageTime();

        internal KeyBoard(bool? iso = null)
        {
            DoubleBuffered = true; ResizeRedraw = true; SetStyle(ControlStyles.Selectable, true); TabStop = true; ImeMode = ImeMode.Disable;
            BackColor = Theme.Bg;
            // On a US keyboard both of these are a backslash; anywhere else the key beside the left Shift is one of its own.
            Build(iso ?? !(Sign(0x56) == "\\" && Sign(0x2B) == "\\"));
        }

        // What Windows' keyboard language types with this key.
        static string Sign(int scan)
        {
            uint vk = MapVirtualKeyW((uint)scan, 3), c = vk == 0 ? 0 : MapVirtualKeyW(vk, 2) & 0x7FFF;
            return c > 32 ? ((char)c).ToString() : "";
        }

        void Build(bool iso)
        {
            var old = keys.ToDictionary(k => k.Code);
            keys.Clear(); byCode.Clear(); Iso = iso;
            float x = 0, y = 0;
            Action<int, string, float, float> add = (code, name, w, h) =>
            {
                Key was; old.TryGetValue(code, out was);
                var k = was ?? new Key { Code = code };
                k.Name = name ?? Sign(code); k.Letter = name == null; k.X = x; k.Y = y; k.W = w; k.H = h;
                keys.Add(k); byCode[code] = k; x += w;
            };
            Action<int, int> run = (from, to) => { for (int c = from; c <= to; c++) add(c, null, 1, 1); };
            Action<string> each = s => { foreach (var p in s.Split(' ')) { var f = p.Split(':'); add(Convert.ToInt32(f[0], 16), f[1].Replace('_', ' '), 1, 1); } };

            add(1, "Esc", 1, 1); x = 2;
            each("3B:F1 3C:F2 3D:F3 3E:F4"); x += 0.5f; each("3F:F5 40:F6 41:F7 42:F8"); x += 0.5f; each("43:F9 44:F10 57:F11 58:F12"); x = 15.25f; each("137:PrtSc 46:ScrLk 45:Pause");
            y = 1.3f; x = 0;
            add(0x29, null, 1, 1); run(2, 0xD); add(0xE, "Backspace", 2, 1); x = 15.25f; each("152:Ins 147:Home 149:PgUp"); x = 18.5f; each("145:Num 135:/ 37:* 4A:-");
            y++; x = 0;
            add(0xF, "Tab", 1.5f, 1); run(0x10, 0x1B);
            if (iso) { x = 13.75f; add(0x1C, "Enter", 1.25f, 2); } else add(0x2B, null, 1.5f, 1);
            x = 15.25f; each("153:Del 14F:End 151:PgDn"); x = 18.5f; each("47:7 48:8 49:9"); add(0x4E, "+", 1, 2);
            y++; x = 0;
            add(0x3A, "Caps", 1.75f, 1); run(0x1E, 0x28); if (iso) add(0x2B, null, 1, 1); else add(0x1C, "Enter", 2.25f, 1);
            x = 18.5f; each("4B:4 4C:5 4D:6");
            y++; x = 0;
            add(0x2A, "Shift", iso ? 1.25f : 2.25f, 1); if (iso) add(0x56, null, 1, 1); run(0x2C, 0x35); add(0x36, "Shift", 2.75f, 1);
            x = 16.25f; each("148:↑"); x = 18.5f; each("4F:1 50:2 51:3"); add(0x11C, "Enter", 1, 2);
            y++; x = 0;
            add(0x1D, "Ctrl", 1.25f, 1); add(0x15B, "Win", 1.25f, 1); add(0x38, "Alt", 1.25f, 1); add(0x39, "Space", 6.25f, 1);
            add(0x138, "Alt", 1.25f, 1); add(0x15C, "Win", 1.25f, 1); add(0x15D, "Menu", 1.25f, 1); add(0x11D, "Ctrl", 1.25f, 1);
            x = 15.25f; each("14B:← 150:↓ 14D:→"); x = 18.5f; add(0x52, "0", 2, 1); each("53:.");
        }
        const float Wide = 22.5f, High = 6.3f;

        public int Total { get { return keys.Count; } }
        public int Seen { get { return keys.Count(k => k.Count > 0); } }
        public int Doubles { get { return keys.Sum(k => k.Twice); } }
        internal Key Find(int code) { Key k; return byCode.TryGetValue(code, out k) ? k : null; }

        // ---- Keys ----

        // Every key belongs to the picture: Tab, Enter, Esc and Alt don't move or close the window.
        public override bool PreProcessMessage(ref Message m) { return m.Msg >= 0x100 && m.Msg <= 0x109 ? false : base.PreProcessMessage(ref m); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg >= 0x100 && m.Msg <= 0x109)
            {
                if (m.Msg == 0x100 || m.Msg == 0x101 || m.Msg == 0x104 || m.Msg == 0x105)
                {
                    long l = m.LParam.ToInt64();
                    Hit((int)m.WParam.ToInt64(), (int)(l >> 16) & 0xFF, (l & 1 << 24) != 0, m.Msg == 0x100 || m.Msg == 0x104, GetMessageTime());
                    int vk = (int)m.WParam.ToInt64();
                    if (vk >= 0xA6 && vk <= 0xB7) { base.WndProc(ref m); return; }   // volume and play keys keep doing their job
                }
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        // Pause and Num Lock share a code, and Print Screen has two: those go by name.
        internal static int CodeOf(int vk, int scan, bool second)
        {
            if (vk == 0x13 || vk == 0x03) return 0x45;
            if (vk == 0x90) return 0x145;
            if (vk == 0x2C) return 0x137;
            if (scan == 0x36) return 0x36;
            return scan + (second ? 0x100 : 0);
        }

        internal void Hit(int vk, int scan, bool second, bool down, int time)
        {
            int code = CodeOf(vk, scan, second);
            Key k = Find(code);
            if (k == null && code == 0x56) { Build(true); k = Find(code); }   // this keyboard has the extra key after all
            if (k == null)
            {
                string n = Other(vk);
                if (down && n != null && !Others.Contains(n)) Others.Add(n);
            }
            else if (down)
            {
                // Where the right Alt is AltGr, Windows presses the left Ctrl along with it: that one wasn't you.
                if (code == 0x138 && !k.Down) { var ctrl = Find(0x1D); if (ctrl.Down && ctrl.Count == 1 && ctrlAt == time) ctrl.Clear(); else if (ctrl.Down && ctrlAt == time) { ctrl.Forget(); ctrl.Count--; } }
                if (code == 0x1D && !k.Down) ctrlAt = time;
                if (k.Press(time)) LastTwice = k;
                Most = Math.Max(Most, keys.Count(x => x.Down));
            }
            else k.Release(time);

            if (code == 1)
            {
                if (down && !escDown) { escDown = true; escSaid = false; escSince = time; }
                else if (down && !escSaid && unchecked(time - escSince) >= 1500) { escSaid = true; if (HeldEsc != null) HeldEsc(); }
                else if (!down) escDown = false;
            }
            Invalidate(); if (Changed != null) Changed();
        }
        int ctrlAt = -1;

        static string Other(int vk)
        {
            switch (vk)
            {
                case 0: case 0xFF: case 0xE5: return null;   // Fn and keys that only the keyboard itself knows
                case 0xAD: return L.T("Mute"); case 0xAE: return L.T("Volume down"); case 0xAF: return L.T("Volume up");
                case 0xB0: return L.T("Next song"); case 0xB1: return L.T("Previous song"); case 0xB2: return L.T("Stop"); case 0xB3: return L.T("Play or pause");
                case 0xB4: return L.T("Mail"); case 0xB6: case 0xB7: return L.T("Open an app"); case 0x5F: return L.T("Sleep");
                case 0xA6: return L.T("Back"); case 0xA7: return L.T("Forward"); case 0xAC: return L.T("Home page"); case 0xAA: return L.T("Search");
                default: return vk >= 0x7C && vk <= 0x87 ? "F" + (vk - 0x6F) : L.F("key number {0}", vk);
            }
        }

        public void Restart() { foreach (var k in keys) k.Clear(); Others.Clear(); Most = 0; LastTwice = null; escDown = false; Invalidate(); if (Changed != null) Changed(); }
        protected override void OnLostFocus(EventArgs e) { foreach (var k in keys) k.Forget(); escDown = false; Invalidate(); base.OnLostFocus(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); }

        // ---- Drawing ----

        internal static Color Mix(Color a, Color b, double part)
        {
            Func<int, int, int> m = (x, y) => (int)Math.Round(x + (y - x) * part);
            return Color.FromArgb(m(a.R, b.R), m(a.G, b.G), m(a.B, b.B));
        }

        // Down now: the accent colour. Worked: green. Pressed itself twice: orange. Not yet: plain.
        internal static void Draw(Graphics g, RectangleF r, Pressed p, string text, Font f, float round)
        {
            Color back = p.Down ? Theme.Accent : p.Twice > 0 ? Mix(Theme.Panel, Theme.Warn, 0.35) : p.Count > 0 ? Mix(Theme.Panel, Theme.Good, 0.35) : Theme.Panel2;
            Color line = p.Down ? Theme.Accent : p.Twice > 0 ? Theme.Warn : p.Count > 0 ? Theme.Good : Theme.Border;
            using (var path = Rounded(r, round)) using (var b = new SolidBrush(back)) using (var pen = new Pen(line)) { g.FillPath(b, path); g.DrawPath(pen, path); }
            if (string.IsNullOrEmpty(text)) return;
            var color = p.Down ? Color.White : p.Count > 0 ? Theme.Text : Theme.Muted;
            TextRenderer.DrawText(g, text, f, Rectangle.Round(r), color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        }

        static GraphicsPath Rounded(RectangleF r, float d)
        {
            var p = new GraphicsPath(); d = Math.Max(1, d * 2);
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure();
            return p;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = Math.Min((Width - 2) / Wide, (Height - 2) / High); if (u < 6) return;
            float left = (Width - u * Wide) / 2, gap = Math.Max(2, u * 0.08f);
            using (var big = new Font("Segoe UI", u * 0.34f, GraphicsUnit.Pixel)) using (var small = new Font("Segoe UI", Math.Max(7, u * 0.25f), GraphicsUnit.Pixel))
                foreach (var k in keys)
                {
                    string name = k.Letter || k.Name.Length <= 1 ? k.Name : L.T(k.Name);
                    var r = new RectangleF(left + k.X * u, 1 + k.Y * u, k.W * u - gap, k.H * u - gap);
                    Font f = name.Length <= 2 ? big : small;
                    if (f == small && TextRenderer.MeasureText(g, name, small, Size.Empty, TextFormatFlags.NoPadding).Width > r.Width - 2)
                        using (var tiny = new Font("Segoe UI", Math.Max(6, small.Size * 0.8f), GraphicsUnit.Pixel)) Draw(g, r, k, name, tiny, u * 0.1f);
                    else Draw(g, r, k, name, f, u * 0.1f);
                }
        }
    }

    // The mouse, drawn: its buttons light up when they're clicked anywhere on it.
    class MousePad : Control
    {
        public readonly Pressed Left1 = new Pressed(), Right1 = new Pressed(), Middle = new Pressed(), Back = new Pressed(), Forward = new Pressed(), Up = new Pressed(), Downward = new Pressed();
        public event Action Changed;
        public string LastTwice { get; private set; }
        [DllImport("user32.dll")] static extern int GetMessageTime();

        public MousePad() { DoubleBuffered = true; ResizeRedraw = true; BackColor = Theme.Panel; SetStyle(ControlStyles.Selectable, false); }

        IEnumerable<Pressed> All { get { return new[] { Left1, Right1, Middle, Back, Forward, Up, Downward }; } }
        public int Doubles { get { return All.Sum(p => p.Twice); } }
        public int Seen { get { return All.Count(p => p.Count > 0); } }

        internal Pressed Of(MouseButtons b)
        {
            // Windows swaps the messages when someone uses the mouse left-handed: the picture shows the real button.
            bool swap = SystemInformation.MouseButtonsSwapped;
            return b == MouseButtons.Left ? (swap ? Right1 : Left1) : b == MouseButtons.Right ? (swap ? Left1 : Right1) : b == MouseButtons.Middle ? Middle : b == MouseButtons.XButton1 ? Back : b == MouseButtons.XButton2 ? Forward : null;
        }

        internal void Press(MouseButtons b, bool down, int time)
        {
            var p = Of(b); if (p == null) return;
            if (!down) p.Release(time);
            else if (p.Press(time)) LastTwice = p == Left1 ? "left" : p == Right1 ? "right" : p == Middle ? "wheel" : "side";
            Tell();
        }
        public void Wheel(int delta) { if (delta == 0) return; (delta > 0 ? Up : Downward).Count++; Tell(); }
        void Tell() { Invalidate(); if (Changed != null) Changed(); }
        public void Restart() { foreach (var p in All) p.Clear(); LastTwice = null; Tell(); }

        protected override void OnMouseDown(MouseEventArgs e) { Press(e.Button, true, GetMessageTime()); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { Press(e.Button, false, GetMessageTime()); base.OnMouseUp(e); }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (MouseButtons == MouseButtons.None) { foreach (var p in All) if (p.Down) p.Forget(); Invalidate(); } }
        protected override void OnMouseWheel(MouseEventArgs e) { Wheel(e.Delta); var h = e as HandledMouseEventArgs; if (h != null) h.Handled = true; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            float h = Height - Ui.S(12), w = h * 0.72f, x = Ui.S(34), y = Ui.S(6), gap = Ui.S(3), top = h * 0.5f, wheel = w * 0.22f;
            if (h < 20) return;
            var none = new Pressed();
            using (var f = new Font("Segoe UI", Math.Max(8, h * 0.11f), GraphicsUnit.Pixel))
            {
                KeyBoard.Draw(g, new RectangleF(x, y, (w - wheel) / 2 - gap, top), Left1, "", f, h * 0.09f);
                KeyBoard.Draw(g, new RectangleF(x + (w + wheel) / 2 + gap, y, (w - wheel) / 2 - gap, top), Right1, "", f, h * 0.09f);
                float wx = x + (w - wheel) / 2, wh = top / 3;
                KeyBoard.Draw(g, new RectangleF(wx, y, wheel, wh - gap), Up, "↑", f, 2);
                KeyBoard.Draw(g, new RectangleF(wx, y + wh, wheel, wh - gap), Middle, "", f, 2);
                KeyBoard.Draw(g, new RectangleF(wx, y + wh * 2, wheel, wh), Downward, "↓", f, 2);
                KeyBoard.Draw(g, new RectangleF(x, y + top + gap, w, h - top - gap), none, "", f, h * 0.16f);
                KeyBoard.Draw(g, new RectangleF(x - Ui.S(18), y + top * 0.72f, Ui.S(15), h * 0.2f), Forward, "", f, 2);
                KeyBoard.Draw(g, new RectangleF(x - Ui.S(18), y + top * 0.72f + h * 0.22f, Ui.S(15), h * 0.2f), Back, "", f, 2);
            }
        }
    }

    // Repair → Keyboard and mouse test.
    class KeysDialog : Form
    {
        internal readonly KeyBoard Board;
        internal readonly MousePad Pad;
        readonly Label says, mouse;

        public static void Open(IWin32Window owner) { using (var d = new KeysDialog()) d.ShowDialog(owner); }

        internal KeysDialog(bool? iso = null)
        {
            Text = L.T("Keyboard and mouse test"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Ui.S(940), Ui.S(560)); MinimumSize = new Size(Ui.S(640), Ui.S(440));

            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Bg, Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), 0) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.Controls.Add(Wide("Press every key once. Blue: it's down now. Green: it works. Orange: it pressed itself twice. A key that stays plain didn't reach Windows, or your keyboard doesn't have it (Fn never shows). Nothing you press is saved.", Theme.Base, Theme.Muted, 4, 6));
            says = Wide("", Theme.Bold, Theme.Text, 0, 8); t.Controls.Add(says);
            Board = new KeyBoard(iso) { Dock = DockStyle.Fill, Margin = new Padding(0), AccessibleName = L.T("Your keyboard: the keys that work turn green") }; t.Controls.Add(Board);

            var m = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(8), 0, 0), Height = Ui.S(128) };
            m.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(170))); m.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); m.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Pad = new MousePad { Dock = DockStyle.Fill, Margin = new Padding(0), AccessibleName = L.T("Your mouse: click it with every button") }; m.Controls.Add(Pad, 0, 0);
            mouse = Wide("", Theme.Base, Theme.Text, 12, 0); mouse.BackColor = Theme.Panel; m.Controls.Add(mouse, 1, 0);
            t.Controls.Add(m);
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); t.RowStyles.Add(new RowStyle(SizeType.Absolute, Ui.S(136)));
            Controls.Add(t);

            var foot = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), 0) };
            var close = Ui.Btn("Close", (s, e) => Close());
            var again = Ui.Btn("Start over", (s, e) => { Board.Restart(); Pad.Restart(); });
            foreach (var b in new[] { close, again })
            {
                b.TabStop = false; foot.Controls.Add(b);
                b.GotFocus += (s, e) => { if (IsHandleCreated) BeginInvoke((Action)(() => Board.Focus())); };   // the keys keep going to the picture
            }
            Controls.Add(foot);

            Board.Changed += Tell; Pad.Changed += Tell;
            Board.HeldEsc += Close;
            Board.MouseWheel += (s, e) => Pad.Wheel(e.Delta);   // with "scroll inactive windows" off, the wheel goes to the keyboard
            Activated += (s, e) => Board.Focus();
            Shown += (s, e) => Board.Focus();
            Tell();
        }

        static Label Wide(string text, Font f, Color c, int top, int bottom)
        {
            var l = Ui.Lbl(text, f, c); l.Margin = new Padding(0, Ui.S(top), 0, Ui.S(bottom)); l.Dock = DockStyle.Fill;
            return l;
        }

        internal string Says { get { return says.Text; } }
        internal string MouseSays { get { return mouse.Text; } }

        void Tell()
        {
            int seen = Board.Seen, all = Board.Total;
            string s = seen == all ? L.T("Every key works.") : L.F("{0} of {1} keys.", seen, all);
            if (Board.Most > 1) s += " " + L.F("Most at the same time: {0}.", Board.Most);
            if (Board.Others.Count > 0) s += " " + L.F("Also: {0}.", string.Join(", ", Board.Others.Take(8)));
            var k = Board.LastTwice;
            if (k != null)
                s = L.F("{0} pressed itself twice ({1}). If it keeps doing that, clean under the key; if that doesn't help, it's worn out.", k.Letter || k.Name.Length <= 1 ? k.Name : L.T(k.Name), L.Plural(Board.Doubles, "time", "times")) + " " + s;
            says.Text = s + " " + L.T("To close with the keyboard, hold Esc.");
            says.ForeColor = k != null ? Theme.Warn : seen == all ? Theme.Good : Theme.Text;

            string m = L.T("Click the mouse in the picture with every button, and turn the wheel both ways. Click slowly: a button that clicks twice by itself turns orange.");
            if (Pad.LastTwice != null)
                m = L.F(Pad.LastTwice == "left" ? "The left button clicked twice by itself ({0}). That's how a worn button starts: files open when you only wanted to select them."
                      : Pad.LastTwice == "right" ? "The right button clicked twice by itself ({0}). That's how a worn button starts."
                      : Pad.LastTwice == "wheel" ? "The wheel button clicked twice by itself ({0}). That's how a worn button starts."
                      : "A side button clicked twice by itself ({0}). That's how a worn button starts.", L.Plural(Pad.Doubles, "time", "times"));
            else if (Pad.Left1.Count > 0 && Pad.Right1.Count > 0 && Pad.Middle.Count > 0 && Pad.Up.Count > 0 && Pad.Downward.Count > 0)
                m = L.T("Both buttons and the wheel work.") + (Pad.Back.Count + Pad.Forward.Count == 0 ? " " + L.T("Side buttons too, if your mouse has them?") : Pad.Back.Count > 0 && Pad.Forward.Count > 0 ? " " + L.T("The side buttons too.") : "");
            mouse.Text = m; mouse.ForeColor = Pad.LastTwice != null ? Theme.Warn : Theme.Text;
        }
    }
}
