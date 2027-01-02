using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace PCTuner
{
    // A window made of cards, each with a title, a line of explanation, buttons and an answer. As tall as what's in it, or
    // as the screen allows, and then it scrolls.
    class CardDialog : Form
    {
        protected readonly TableLayoutPanel table;
        protected readonly Panel all;
        protected readonly FlowLayoutPanel foot;
        protected readonly Button close;
        readonly int wide;
        protected bool closing;

        protected CardDialog(string title, int width = 640)
        {
            wide = width;
            Text = L.T(title); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            table = new TableLayoutPanel { ColumnCount = 1, BackColor = Theme.Bg, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Location = new Point(0, 0), Padding = new Padding(Ui.S(16), Ui.S(14), Ui.S(16), 0) };
            all = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg }; all.Controls.Add(table); Controls.Add(all);
            foot = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), Ui.S(2)) };
            close = Ui.Btn("Close", (s, e) => Close());
            foot.Controls.Add(close); Controls.Add(foot); CancelButton = close;
            FormClosing += (s, e) => { if (!e.Cancel) closing = true; };
            Load += (s, e) => { HelpText.Mark(this, foot); Fit(); };
        }

        // At the end of the constructor, when every card is in place.
        protected void Ready()
        {
            Fit();
            EventHandler again = (s, e) => { if (closing) return; if (IsHandleCreated) BeginInvoke((Action)(() => { if (!closing) Fit(); })); else Fit(); }; table.SizeChanged += again; foot.Layout += (s, e) => { if (foot.Height != Low()) again(s, e); };
        }

        // How tall the buttons are: a second row when they need one.
        int Low() { return Math.Max(Ui.S(50), foot.GetPreferredSize(new Size(TopLevel ? Ui.S(wide) : Math.Max(1, foot.Width), 0)).Height); }
        void Fit() { int h = Low(); if (foot.Height != h) foot.Height = h; if (TopLevel) Ui.FitText(this, all, Ui.S(wide), table.Height, h); }

        // The same window as a tab of a page: it fills the tab, scrolls when it's longer, and has nothing to close.
        internal void Into(Control host)
        {
            TopLevel = false; FormBorderStyle = FormBorderStyle.None; CancelButton = null; close.Visible = false; table.Padding = new Padding(0, Ui.S(4), 0, 0); if (!all.AutoScroll) { all.AutoScroll = true; Ui.DarkScroll(all); }
            Dock = DockStyle.Fill; Disposed += (s, e) => closing = true; host.Controls.Add(this); Show();
        }
        internal static int WideFor(Control host, int least, int most) { int px = host.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - Ui.S(4); return Math.Max(least, Math.Min(most, px * 100 / Ui.S(100) + 32)); }
        protected int Inside { get { return Ui.S(wide - 70); } }

        protected FlowLayoutPanel Part(string title, string text)
        {
            var p = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), Ui.S(14)), Margin = new Padding(0, 0, 0, Ui.S(10)),
                                          MinimumSize = new Size(Ui.S(wide - 32), 0), MaximumSize = new Size(Ui.S(wide - 32), 0) };
            if (title != null) { var h = Ui.Lbl(title, Theme.Head, Theme.Text); h.Margin = Padding.Empty; p.Controls.Add(h); }
            if (text != null) { var l = Ui.Lbl(text, Theme.Base, Theme.Muted); l.MaximumSize = new Size(Inside, 0); l.Margin = new Padding(0, Ui.S(4), 0, 0); p.Controls.Add(l); }
            table.Controls.Add(p);
            return p;
        }

        protected FlowLayoutPanel Row(Control parent, params Control[] inside)
        {
            var r = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, MaximumSize = new Size(Inside, 0), BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(10), 0, 0) };
            r.Controls.AddRange(inside); parent.Controls.Add(r); return r;
        }

        protected static Label Word(string text) { var l = Ui.Lbl(text, Theme.Base, Theme.Text); l.Margin = new Padding(0, Ui.S(8), Ui.S(8), 0); return l; }
        protected static CheckBox Tick(string text, bool on) { var c = Ui.Chk(text, on); c.BackColor = Theme.Panel; c.Margin = new Padding(0, Ui.S(9), Ui.S(14), 0); return c; }

        protected Label Says(Control parent)
        {
            var l = Ui.Lbl("", Theme.Bold, Theme.Text); l.MaximumSize = new Size(Inside, 0); l.Margin = new Padding(0, Ui.S(8), 0, 0); l.Visible = false;
            parent.Controls.Add(l); return l;
        }

        protected static void Tell(Label l, Sev sev, string text) { l.Text = text; l.ForeColor = sev == Sev.Info ? Theme.Text : Theme.For(sev); l.Visible = text.Length > 0; }

        // Runs on the window's own thread, unless the window is gone by then.
        protected void Later(Action a) { try { if (!closing && IsHandleCreated) BeginInvoke((Action)(() => { if (!closing && !IsDisposed) a(); })); } catch (InvalidOperationException) { } }
    }

    // A window around one list: what it's for, the answer in a line, the list, and buttons.
    class ListDialog : Form
    {
        protected readonly DataGridView grid;
        protected readonly Label says;
        protected readonly ThinBar bar;
        protected readonly TableLayoutPanel body;
        protected readonly FlowLayoutPanel foot;
        protected readonly Button close;
        protected bool closing;

        protected ListDialog(string title, int width, int height, string intro, string hint, Control above = null)
        {
            Text = L.T(title); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            var fits = Screen.FromPoint(Cursor.Position).WorkingArea.Size; ClientSize = new Size(Math.Min(Ui.S(width), fits.Width - 30), Math.Min(Ui.S(height), fits.Height - 60)); MinimumSize = new Size(Ui.S(Math.Min(width, 700)), Ui.S(420));
            body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Bg, Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), 0) };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Action<Control, bool> add = (c, fill) => { body.Controls.Add(c); body.RowStyles.Add(fill ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize)); };
            add(Wide(intro, Theme.Base, Theme.Muted, 4, 6), false);
            if (above != null) add(above, false);
            says = Wide("", Theme.Bold, Theme.Text, 0, 8); add(says, false);
            grid = Ui.Grid(); grid.AccessibleName = Text; add(grid, true);
            bar = new ThinBar { Height = Ui.S(8), Dock = DockStyle.Top, Visible = false, Margin = new Padding(0, Ui.S(10), 0, 0) }; add(bar, false);
            if (hint != null) add(Wide(hint, Theme.Base, Theme.Muted, 8, 0), false);
            Controls.Add(body);
            foot = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), Ui.S(4)) };
            close = Ui.Btn("Close", (s, e) => Close()); foot.Controls.Add(close); Controls.Add(foot); CancelButton = close;
            FormClosing += (s, e) => { if (!e.Cancel) closing = true; };
            Load += (s, e) => HelpText.Mark(this, foot);
        }

        protected static Label Wide(string text, Font f, Color c, int top, int bottom) { var l = Ui.Lbl(text, f, c); l.Margin = new Padding(0, Ui.S(top), 0, Ui.S(bottom)); l.Dock = DockStyle.Fill; return l; }
        protected static FlowLayoutPanel Strip(params Control[] inside)
        {
            var r = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Dock = DockStyle.Fill, BackColor = Theme.Bg, Margin = new Padding(0, Ui.S(2), 0, Ui.S(8)) };
            r.Controls.AddRange(inside); return r;
        }
        protected static Label Word(string text) { var l = Ui.Lbl(text, Theme.Base, Theme.Text); l.Margin = new Padding(0, Ui.S(8), Ui.S(8), 0); return l; }
        protected void Tell(Sev sev, string text) { says.Text = text; says.ForeColor = sev == Sev.Info ? Theme.Text : Theme.For(sev); }
        protected T Picked<T>() where T : class { return Ui.One<T>(grid); }
        protected void Later(Action a) { try { if (!closing && IsHandleCreated) BeginInvoke((Action)(() => { if (!closing && !IsDisposed) a(); })); } catch (InvalidOperationException) { } }
        internal string Answer { get { return says.Text; } }
        internal DataGridView List { get { return grid; } }
    }
}
