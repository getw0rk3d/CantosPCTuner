using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    static class Theme
    {
        // Follows Windows' "app mode" (Settings → Personalization → Colors). Read once at start.
        public static readonly bool Light = ReadLight();

        public static readonly Color Bg = Light ? Color.FromArgb(243, 244, 247) : Color.FromArgb(22, 23, 28);
        public static readonly Color Side = Light ? Color.FromArgb(231, 233, 238) : Color.FromArgb(15, 16, 20);
        public static readonly Color Panel = Light ? Color.FromArgb(255, 255, 255) : Color.FromArgb(30, 32, 39);
        public static readonly Color PanelAlt = Light ? Color.FromArgb(247, 248, 250) : Color.FromArgb(34, 36, 44);
        public static readonly Color Panel2 = Light ? Color.FromArgb(225, 228, 235) : Color.FromArgb(44, 46, 56);
        public static readonly Color Hover = Light ? Color.FromArgb(210, 215, 225) : Color.FromArgb(56, 59, 71);
        public static readonly Color Border = Light ? Color.FromArgb(222, 225, 231) : Color.FromArgb(46, 48, 58);
        public static readonly Color Text = Light ? Color.FromArgb(24, 26, 32) : Color.FromArgb(232, 234, 240);
        public static readonly Color Muted = Light ? Color.FromArgb(92, 98, 112) : Color.FromArgb(150, 155, 170);
        public static readonly Color Accent = Light ? Color.FromArgb(0, 99, 220) : Color.FromArgb(56, 132, 255);
        public static readonly Color AccentHover = Light ? Color.FromArgb(28, 122, 240) : Color.FromArgb(86, 152, 255);
        public static readonly Color Good = Light ? Color.FromArgb(14, 135, 64) : Color.FromArgb(64, 200, 110);
        public static readonly Color Info = Light ? Color.FromArgb(0, 105, 210) : Color.FromArgb(110, 170, 255);
        public static readonly Color Warn = Light ? Color.FromArgb(186, 104, 0) : Color.FromArgb(255, 180, 50);
        public static readonly Color Bad = Light ? Color.FromArgb(205, 35, 35) : Color.FromArgb(255, 95, 95);
        public static readonly Color Select = Light ? Color.FromArgb(204, 224, 255) : Color.FromArgb(38, 62, 110);
        public static readonly Color ConsoleBg = Light ? Color.FromArgb(250, 250, 252) : Color.FromArgb(12, 13, 16);
        public static readonly Color ConsoleText = Light ? Color.FromArgb(35, 38, 46) : Color.FromArgb(200, 205, 215);

        static bool ReadLight()
        {
            string force = Environment.GetEnvironmentVariable("CANTOSPCTUNER_THEME");
            if (force == "light") return true;
            if (force == "dark") return false;
            object v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0);
            return v is int && (int)v == 1;
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        // Dark title bar to match the dark theme (Windows 10 2004+ / 11).
        public static void TitleBar(Form f)
        {
            f.HandleCreated += (s, e) => { try { int on = Light ? 0 : 1; DwmSetWindowAttribute(f.Handle, 20, ref on, 4); } catch { } };
        }
        public static readonly Font Base = new Font("Segoe UI", 9.75f);
        public static readonly Font Bold = new Font("Segoe UI Semibold", 9.75f);
        public static readonly Font Title = new Font("Segoe UI Semibold", 20f);
        public static readonly Font Sub = new Font("Segoe UI", 10f);
        public static readonly Font Nav = new Font("Segoe UI", 10.5f);
        public static readonly Font Mono = new Font("Consolas", 9.5f);
        public static readonly Font Big = new Font("Segoe UI Semibold", 21f);
        public static readonly Font Brand = new Font("Segoe UI Semibold", 15f);
        public static readonly Font Icon = new Font(HasFont("Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets", 13f);

        static bool HasFont(string n) { using (var f = new Font(n, 10f)) return f.Name == n; }

        public static Color For(Sev s)
        {
            switch (s) { case Sev.Bad: return Bad; case Sev.Warn: return Warn; case Sev.Info: return Info; default: return Good; }
        }
    }

    static class Ui
    {
        public static float Scale = 1f;
        public static int S(int v) { return (int)Math.Round(v * Scale); }

        public static Button Btn(string text, EventHandler click, bool primary = false)
        {
            var b = new Button
            {
                Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, Font = Theme.Bold,
                Cursor = Cursors.Hand, UseVisualStyleBackColor = false
            };
            b.FlatAppearance.BorderSize = 0;
            Style(b, primary);
            b.Padding = new Padding(S(10), S(3), S(10), S(3));
            b.Margin = new Padding(0, 0, S(8), S(6));
            b.MinimumSize = new Size(0, S(34));
            if (click != null) b.Click += click;
            return b;
        }

        public static void Style(Button b, bool primary)
        {
            b.BackColor = primary ? Theme.Accent : Theme.Panel2;
            b.ForeColor = primary ? Color.White : Theme.Text;
            b.FlatAppearance.MouseOverBackColor = primary ? Theme.AccentHover : Theme.Hover;
            b.FlatAppearance.MouseDownBackColor = primary ? Theme.Accent : Theme.Panel;
        }

        public static FlowLayoutPanel Toolbar()
        {
            return new FlowLayoutPanel
            {
                Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true, BackColor = Theme.Bg, Padding = new Padding(0, S(2), 0, S(4))
            };
        }

        public static Label Lbl(string text, Font f, Color c)
        {
            return new Label { Text = text, Font = f, ForeColor = c, AutoSize = true, BackColor = Color.Transparent };
        }

        public static CheckBox Chk(string text, bool on = false)
        {
            return new CheckBox
            {
                Text = text, Checked = on, ForeColor = Theme.Text, AutoSize = true, Font = Theme.Base,
                Margin = new Padding(S(4), S(9), S(14), 0), BackColor = Theme.Bg
            };
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);

        public static TextBox SearchBox(string cue, int width)
        {
            var t = new TextBox
            {
                Width = S(width), BackColor = Theme.Panel2, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Sub, Margin = new Padding(0, S(5), S(10), S(6))
            };
            t.HandleCreated += (s, e) => SendMessage(t.Handle, 0x1501, (IntPtr)1, cue);
            return t;
        }

        public static DataGridView Grid()
        {
            var g = new DataGridView
            {
                Dock = DockStyle.Fill, BackgroundColor = Theme.Panel, BorderStyle = BorderStyle.None,
                GridColor = Theme.Border, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                EnableHeadersVisualStyles = false, ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                RowHeadersVisible = false, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = true, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                ColumnHeadersHeight = S(36), ShowCellToolTips = true
            };
            g.ColumnHeadersDefaultCellStyle.BackColor = Theme.Panel2;
            g.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Muted;
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.Panel2;
            g.ColumnHeadersDefaultCellStyle.Font = Theme.Bold;
            g.ColumnHeadersDefaultCellStyle.Padding = new Padding(S(4), 0, S(4), 0);
            g.DefaultCellStyle.BackColor = Theme.Panel;
            g.DefaultCellStyle.ForeColor = Theme.Text;
            g.DefaultCellStyle.SelectionBackColor = Theme.Select;
            g.DefaultCellStyle.SelectionForeColor = Theme.Text;
            g.DefaultCellStyle.Font = Theme.Base;
            g.DefaultCellStyle.Padding = new Padding(S(4), 0, S(4), 0);
            g.AlternatingRowsDefaultCellStyle.BackColor = Theme.PanelAlt;
            g.RowTemplate.Height = S(30);
            typeof(DataGridView).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(g, true, null);
            g.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (g.IsCurrentCellDirty && g.CurrentCell is DataGridViewCheckBoxCell) g.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            g.DataError += (s, e) => { e.ThrowException = false; };
            g.SortCompare += (s, e) =>
            {
                object a = e.CellValue1, b = e.CellValue2;
                bool an = a == null || a is DBNull, bn = b == null || b is DBNull;
                if (an || bn) e.SortResult = an && bn ? 0 : an ? -1 : 1;
                else if (a is string && b is string) e.SortResult = string.Compare((string)a, (string)b, StringComparison.CurrentCultureIgnoreCase);
                else if (a.GetType() == b.GetType() && a is IComparable) e.SortResult = ((IComparable)a).CompareTo(b);
                else e.SortResult = string.Compare(a.ToString(), b.ToString(), StringComparison.CurrentCultureIgnoreCase);
                e.Handled = true;
            };
            return g;
        }

        public static DataGridViewTextBoxColumn Col(DataGridView g, string header, float fill, string format = null)
        {
            var c = new DataGridViewTextBoxColumn
            {
                HeaderText = header, FillWeight = fill, ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.Automatic, MinimumWidth = S(40)
            };
            if (format != null) c.DefaultCellStyle.Format = format;
            g.Columns.Add(c);
            return c;
        }

        public static DataGridViewCheckBoxColumn CheckCol(DataGridView g)
        {
            var c = new DataGridViewCheckBoxColumn
            {
                HeaderText = "✓", Width = S(38), AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                ReadOnly = false, Resizable = DataGridViewTriState.False, SortMode = DataGridViewColumnSortMode.NotSortable
            };
            g.Columns.Add(c);
            g.ColumnHeaderMouseClick += (s, e) =>
            {
                if (e.ColumnIndex != c.Index) return;
                g.EndEdit();
                bool any = g.Rows.Cast<DataGridViewRow>().Any(r => !r.Cells[c.Index].ReadOnly && !(r.Cells[c.Index].Value is bool && (bool)r.Cells[c.Index].Value));
                foreach (DataGridViewRow r in g.Rows) if (!r.Cells[c.Index].ReadOnly) r.Cells[c.Index].Value = any;
            };
            return c;
        }

        public static List<T> Checked<T>(DataGridView g, int col) where T : class
        {
            var l = new List<T>();
            foreach (DataGridViewRow r in g.Rows)
            {
                object v = r.Cells[col].Value;
                if (v is bool && (bool)v && r.Tag is T) l.Add((T)r.Tag);
            }
            return l;
        }

        public static List<T> Selected<T>(DataGridView g) where T : class
        {
            var l = new List<T>();
            foreach (DataGridViewRow r in g.SelectedRows) if (r.Tag is T) l.Add((T)r.Tag);
            l.Reverse();
            return l;
        }

        // Puts `fill` in the middle and the edge controls around it; the first edge is the outermost.
        public static void Layout(Control host, Control fill, params Control[] edges)
        {
            fill.Dock = DockStyle.Fill;
            host.Controls.Add(fill);
            for (int i = edges.Length - 1; i >= 0; i--) host.Controls.Add(edges[i]);
        }

        public static Panel Spacer(int h) { return new Panel { Dock = DockStyle.Top, Height = S(h), BackColor = Theme.Bg }; }
    }

    abstract class Page : UserControl
    {
        public MainForm Main;
        public readonly string Title;
        protected readonly Panel Body;
        protected readonly FlowLayoutPanel Bar;
        readonly Label status;
        readonly ProgressBar spinner;
        readonly List<Control> actions = new List<Control>();
        bool shownOnce;
        string busyText;
        public bool Busy { get; private set; }

        protected Page(string title, string subtitle)
        {
            Title = title;
            Dock = DockStyle.Fill; BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Padding = new Padding(Ui.S(28), Ui.S(18), Ui.S(28), Ui.S(8));

            Body = new Panel { BackColor = Theme.Bg };
            var foot = new Panel { Dock = DockStyle.Bottom, Height = Ui.S(30), BackColor = Theme.Bg };
            var spinWrap = new Panel { Dock = DockStyle.Right, Width = Ui.S(150), Padding = new Padding(Ui.S(10), Ui.S(13), 0, 0), BackColor = Theme.Bg };
            spinner = new ProgressBar { Style = ProgressBarStyle.Marquee, Dock = DockStyle.Top, Height = Ui.S(5), Visible = false, MarqueeAnimationSpeed = 25 };
            spinWrap.Controls.Add(spinner);
            status = new Label { Dock = DockStyle.Fill, ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
            foot.Controls.Add(status); foot.Controls.Add(spinWrap);

            Bar = Ui.Toolbar();
            var head = new Panel { Dock = DockStyle.Top, Height = Ui.S(68), BackColor = Theme.Bg };
            var t = Ui.Lbl(title, Theme.Title, Theme.Text); t.Location = new Point(0, 0);
            var s = Ui.Lbl(subtitle, Theme.Sub, Theme.Muted); s.Location = new Point(Ui.S(2), Ui.S(40));
            head.Controls.Add(t); head.Controls.Add(s);

            Ui.Layout(this, Body, head, Bar, foot);
        }

        public void Activate()
        {
            if (shownOnce) { OnShowAgain(); return; }
            shownOnce = true;
            OnFirstShow();
        }

        protected virtual void OnFirstShow() { }
        protected virtual void OnShowAgain() { }

        public virtual void ShowTab(int i) { }

        protected Button Act(Control parent, string text, Func<Task> work, bool primary = false, string busy = null)
        {
            var b = Ui.Btn(text, null, primary);
            b.Click += async (s, e) => { await Run(busy ?? (text + "…"), work); };
            parent.Controls.Add(b);
            actions.Add(b);
            return b;
        }

        protected void Guard(Control c) { actions.Add(c); }

        public async Task Run(string text, Func<Task> work)
        {
            if (Busy) return;
            Busy = true;
            foreach (var a in actions) a.Enabled = false;
            spinner.Visible = true;
            busyText = text;
            status.Text = text;
            string err = null;
            try { await work(); }
            catch (Exception ex) { Util.Log("Error: " + ex); err = ex.Message; }
            Busy = false;
            foreach (var a in actions) a.Enabled = true;
            spinner.Visible = false;
            if (err != null)
            {
                status.Text = "Something went wrong: " + err;
                MessageBox.Show(this, err, "Cantos PC Tuner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else if (status.Text == busyText) status.Text = "Done.";
        }

        public void SetStatus(string s)
        {
            if (InvokeRequired) { BeginInvoke(new Action(() => SetStatus(s))); return; }
            status.Text = s;
        }

        public void Post(Action a)
        {
            if (IsHandleCreated) BeginInvoke(a); else a();
        }

        protected bool Ask(string text, string caption = "Cantos PC Tuner")
        {
            return MessageBox.Show(this, text, caption, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
        }

        protected void Tell(string text, string caption = "Cantos PC Tuner")
        {
            MessageBox.Show(this, text, caption, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    class TabStrip : FlowLayoutPanel
    {
        readonly List<Button> btns = new List<Button>();
        readonly List<Control> pages = new List<Control>();
        readonly Control host;
        public event Action<int> Changed;
        public int Index { get; private set; }

        public TabStrip(Control host)
        {
            this.host = host;
            Dock = DockStyle.Top; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            WrapContents = true; BackColor = Theme.Bg; Padding = new Padding(0, 0, 0, Ui.S(6));
            host.Controls.Add(this);
        }

        public void Add(string text, Control page)
        {
            int idx = btns.Count;
            page.Dock = DockStyle.Fill;
            page.Visible = idx == 0;
            host.Controls.Add(page);
            page.BringToFront();
            var b = Ui.Btn(text, (s, e) => Select(idx));
            b.Margin = new Padding(0, 0, Ui.S(4), Ui.S(4));
            btns.Add(b); pages.Add(page); Controls.Add(b);
            Ui.Style(b, idx == Index);
        }

        public void Select(int i)
        {
            Index = i;
            for (int j = 0; j < pages.Count; j++) { pages[j].Visible = j == i; Ui.Style(btns[j], j == i); }
            if (Changed != null) Changed(i);
        }
    }

    class ConsoleBox : RichTextBox
    {
        bool lastProgress;
        int progressStart;

        public ConsoleBox(int height = 180)
        {
            Dock = DockStyle.Bottom; Height = Ui.S(height);
            BackColor = Theme.ConsoleBg; ForeColor = Theme.ConsoleText;
            Font = Theme.Mono; ReadOnly = true; BorderStyle = BorderStyle.None; WordWrap = true;
            ScrollBars = RichTextBoxScrollBars.Vertical; DetectUrls = false;
        }

        public void Line(string s, bool progress = false)
        {
            if (InvokeRequired) { BeginInvoke(new Action(() => Line(s, progress))); return; }
            if (lastProgress && progressStart <= TextLength)
            {
                Select(progressStart, TextLength - progressStart);
                SelectedText = "";
            }
            if (TextLength > 300000) { Select(0, 150000); SelectedText = ""; }
            progressStart = TextLength;
            AppendText(progress ? s : s + "\n");
            lastProgress = progress;
            SelectionStart = TextLength;
            ScrollToCaret();
        }
    }

    class NavItem : Panel
    {
        readonly Label icon, text;
        bool selected, hover;

        public NavItem(string glyph, string label)
        {
            Height = Ui.S(44); Cursor = Cursors.Hand; BackColor = Theme.Side;
            Padding = new Padding(Ui.S(5), 0, 0, 0); Margin = new Padding(0);
            icon = new Label { Text = glyph, Font = Theme.Icon, Width = Ui.S(38), Dock = DockStyle.Left, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Theme.Muted, BackColor = Color.Transparent };
            text = new Label { Text = label, Font = Theme.Nav, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Theme.Muted, BackColor = Color.Transparent };
            Controls.Add(text); Controls.Add(icon);
            foreach (Control c in new Control[] { icon, text })
            {
                c.Click += (s, e) => OnClick(e);
                c.MouseEnter += (s, e) => { hover = true; Restyle(); };
                c.MouseLeave += (s, e) => { hover = false; Restyle(); };
            }
            MouseEnter += (s, e) => { hover = true; Restyle(); };
            MouseLeave += (s, e) => { hover = false; Restyle(); };
        }

        public bool Selected { get { return selected; } set { selected = value; Restyle(); } }

        void Restyle()
        {
            BackColor = selected ? Theme.Panel2 : hover ? Theme.Panel : Theme.Side;
            text.ForeColor = selected ? Theme.Text : hover ? Theme.Text : Theme.Muted;
            icon.ForeColor = selected ? Theme.Accent : text.ForeColor;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (selected) using (var b = new SolidBrush(Theme.Accent)) e.Graphics.FillRectangle(b, 0, Ui.S(10), Ui.S(3), Height - Ui.S(20));
        }
    }

    class Tile : Panel
    {
        readonly Label val, cap;

        public Tile(string caption, EventHandler click)
        {
            Size = new Size(Ui.S(186), Ui.S(88)); BackColor = Theme.Panel;
            Margin = new Padding(0, 0, Ui.S(12), Ui.S(12)); Cursor = Cursors.Hand;
            Padding = new Padding(Ui.S(14), Ui.S(8), Ui.S(10), Ui.S(8));
            val = new Label { Text = "…", Font = Theme.Big, ForeColor = Theme.Text, Dock = DockStyle.Top, Height = Ui.S(46), AutoSize = false, BackColor = Color.Transparent };
            cap = new Label { Text = caption, Font = Theme.Sub, ForeColor = Theme.Muted, Dock = DockStyle.Fill, BackColor = Color.Transparent };
            Controls.Add(cap); Controls.Add(val);
            foreach (Control c in new Control[] { this, val, cap }) c.Click += click;
        }

        public void Set(string v, Color c) { val.Text = v; val.ForeColor = c; }
    }

    // The health score: a ring that fills up to the score, with the number in the middle.
    class ScoreRing : Panel
    {
        int? score;
        string word = "Scanning…";

        public ScoreRing(EventHandler click)
        {
            Size = new Size(Ui.S(186), Ui.S(88)); BackColor = Theme.Panel;
            Margin = new Padding(0, 0, Ui.S(12), Ui.S(12)); Cursor = Cursors.Hand;
            DoubleBuffered = true; ResizeRedraw = true;
            Click += click;
        }

        public int? Score { get { return score; } }

        public void Set(int? s, string w) { score = s; word = w; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            int d = Height - Ui.S(18), th = Ui.S(7);
            var r = new Rectangle(Ui.S(12), (Height - d) / 2, d, d);
            Color c = score == null ? Theme.Muted : score >= 85 ? Theme.Good : score >= 70 ? Theme.Info : score >= 50 ? Theme.Warn : Theme.Bad;
            using (var back = new Pen(Theme.Panel2, th)) g.DrawEllipse(back, r);
            if (score != null && score > 0)
                using (var p = new Pen(c, th) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
                    g.DrawArc(p, r, -90, 360f * score.Value / 100f);
            var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using (var b = new SolidBrush(Theme.Text)) g.DrawString(score == null ? "…" : score.Value.ToString(), Theme.Brand, b, r, fmt);
            int x = r.Right + Ui.S(12);
            using (var b = new SolidBrush(c)) g.DrawString(word, Theme.Bold, b, x, Height / 2 - Ui.S(22));
            using (var b = new SolidBrush(Theme.Muted)) g.DrawString("health score", Theme.Sub, b, x, Height / 2 + Ui.S(1));
        }
    }

    class TextDialog : Form
    {
        public TextDialog(string title, string body)
        {
            Text = title; BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            Size = new Size(Ui.S(760), Ui.S(520)); StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false; ShowInTaskbar = false; Padding = new Padding(Ui.S(14));
            var box = new ConsoleBox { Dock = DockStyle.Fill, Text = body };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(48), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), 0, 0) };
            var ok = Ui.Btn("OK", (s, e) => Close(), true);
            bar.Controls.Add(ok);
            Controls.Add(box); Controls.Add(bar);
            AcceptButton = ok;
        }

        public static void Show(IWin32Window owner, string title, string body)
        {
            using (var d = new TextDialog(title, body)) d.ShowDialog(owner);
        }
    }
}
