using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace PCTuner
{
    // A big button for the simple Overview: a picture, what it's called and one line about what it does.
    class BigKey : ClickPanel
    {
        readonly string icon, text, desc;
        public readonly string Id;

        public BigKey(string id, string icon, string text, string desc, Action click)
        {
            Id = id; this.icon = icon; this.text = L.T(text); this.desc = L.T(desc); Spoken = () => this.text + ". " + this.desc;
            BackColor = Theme.Panel; Hoverable = true; Cursor = Cursors.Hand; DoubleBuffered = true; ResizeRedraw = true; Margin = new Padding(0, 0, Ui.S(12), Ui.S(12)); Height = Ui.S(92);
            Click += (s, e) => { var m = e as MouseEventArgs; if (m == null || m.Button == MouseButtons.Left) click(); };
        }
        internal string Words { get { return text; } }

        const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.Left | TextFormatFlags.Top;
        int Room(int width) { return width - Ui.S(72) - Ui.S(12); }
        // How tall it has to be at this width.
        internal int Need(int width) { int w = Room(width); return Ui.S(28) + TextRenderer.MeasureText(text, Theme.Head, new Size(w, 0), Wrap).Height + TextRenderer.MeasureText(desc, Theme.Base, new Size(w, 0), Wrap).Height + Ui.S(4); }

        protected override void OnPaint(PaintEventArgs e)
        {
            TextRenderer.DrawText(e.Graphics, icon, Theme.IconBig, new Rectangle(0, 0, Ui.S(72), Height), Theme.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            int w = Room(Width), h = TextRenderer.MeasureText(text, Theme.Head, new Size(w, 0), Wrap).Height, all = h + Ui.S(4) + TextRenderer.MeasureText(desc, Theme.Base, new Size(w, 0), Wrap).Height, y = Math.Max(Ui.S(8), (Height - all) / 2);
            TextRenderer.DrawText(e.Graphics, text, Theme.Head, new Rectangle(Ui.S(72), y, w, h), Theme.Text, Wrap); TextRenderer.DrawText(e.Graphics, desc, Theme.Base, new Rectangle(Ui.S(72), y + h + Ui.S(4), w, Height - y - h - Ui.S(6)), Theme.Muted, Wrap); base.OnPaint(e);
        }
    }

    // The Overview in Simple mode: how the PC is doing in one sentence, what needs somebody, and a few big buttons.
    // Everything else is one click away: the full list on this page, All tools, and More in the sidebar.
    class EasyPanel : Panel
    {
        readonly ScoreRing ring; readonly Label head, sub; readonly Panel top; readonly FlowLayoutPanel todo, keys, more; readonly Action<Finding> act; readonly List<Finding> shown = new List<Finding>(); int laid;

        public EasyPanel(Action<string> press, Action<Finding> act, EventHandler score)
        {
            this.act = act; Dock = DockStyle.Fill; BackColor = Theme.Bg; AutoScroll = true; Ui.DarkScroll(this);
            ring = new ScoreRing(score) { Location = new Point(0, Ui.S(4)) }; head = new Label { UseMnemonic = false, AutoSize = true, Font = Theme.Title, ForeColor = Theme.Text, BackColor = Theme.Bg }; sub = new Label { UseMnemonic = false, AutoSize = true, Font = Theme.Sub, ForeColor = Theme.Muted, BackColor = Theme.Bg };
            top = new Panel { BackColor = Theme.Bg, Location = Point.Empty }; top.Controls.Add(ring); top.Controls.Add(head); top.Controls.Add(sub); Controls.Add(top);
            todo = Flow(false); keys = Flow(true); more = Flow(true); Controls.Add(todo); Controls.Add(keys); Controls.Add(more);
            Action<string, string, string, string> key = (id, icon, text, desc) => keys.Controls.Add(new BigKey(id, icon, text, desc, () => press(id)));
            key("ask", "\uE9CE", "What's wrong?", "Say it in your own words, and get help step by step."); key("tuneup", "\uE945", "Clean and speed up", "Removes junk and stops what slows the PC down. You see the list first."); key("scan", "\uE72C", "Check this PC again", "Looks at everything once more. It changes nothing.");
            key("backup", "\uE74E", "Back up my files", "Copies your documents and pictures to a USB drive."); key("slow", "\uEC4A", "Why is it slow?", "Shows what holds the PC back right now."); key("net-check", "\uE774", "Internet check", "Slow or dropping? Shows in 5 seconds where it comes from.");
            key("suspect", "\uEA18", "Is this file or link safe?", "Look before you open it."); key("app-updates", "\uE896", "Update my programs", "New versions of what's on this PC, all in one go."); key("help-file", "\uE716", "Get help from somebody", "Saves a file about this PC for a friend who knows computers. Nothing private is in it.");
            more.Controls.Add(Ui.Btn("Show the full list", (s, e) => press("full"))); more.Controls.Add(Ui.Btn("All tools", (s, e) => press("tools"))); more.Controls.Add(Ui.Btn("Leave Simple mode", (s, e) => press("leave")));
            Say(null, false, 0, null); Resize += (s, e) => { if (ClientSize.Width != laid) Lay(); };
        }

        static FlowLayoutPanel Flow(bool side) { return new FlowLayoutPanel { FlowDirection = side ? FlowDirection.LeftToRight : FlowDirection.TopDown, WrapContents = side, AutoSize = false, BackColor = Theme.Bg, Margin = Padding.Empty }; }
        internal IEnumerable<BigKey> Keys { get { return keys.Controls.OfType<BigKey>(); } } internal string Head { get { return head.Text; } } internal List<Finding> Todo { get { return shown; } }

        // What the check says. list: null while nothing is known yet.
        public void Say(List<Finding> list, bool done, int score, string trend)
        {
            var left = list == null ? new List<Finding>() : Ignored.Left(list).Where(f => f.Sev >= Sev.Warn).OrderByDescending(f => (int)f.Sev).ThenBy(f => f.Fix == null).ToList(); ring.Set(done ? score : (int?)null, done ? Fixes.ScoreWord(score) : "Scanning…"); ring.Trend = done ? trend : null;
            head.Text = !done ? L.T("Looking at your PC…") : left.Count == 0 ? L.T("Your PC is fine") : L.F("{0} to look at", Util.Plural(left.Count, "thing", "things")); head.ForeColor = !done ? Theme.Muted : Theme.Text;
            sub.Text = L.T(!done ? "This takes about a minute. You can already use the buttons." : left.Count == 0 ? "Nothing needs you right now." : "The most important first. Nothing changes before you say yes."); var now = done ? left.Take(3).ToList() : new List<Finding>();
            if (!now.SequenceEqual(shown) || todo.Controls.Count != now.Count) { shown.Clear(); shown.AddRange(now); todo.SuspendLayout(); var old = todo.Controls.Cast<Control>().ToList(); todo.Controls.Clear(); foreach (var f in now) todo.Controls.Add(Row(f)); todo.ResumeLayout(); if (IsHandleCreated) BeginInvoke((Action)(() => { foreach (var c in old) c.Dispose(); })); else foreach (var c in old) c.Dispose(); }
            Lay();
        }

        Control Row(Finding f)
        {
            var p = new Panel { BackColor = Theme.Panel, Margin = new Padding(0, 0, 0, Ui.S(8)), Tag = f }; var c = Theme.For(f.Sev); p.Controls.Add(new Label { UseMnemonic = false, Text = Theme.Glyph(c), Font = Theme.IconSmall, ForeColor = c, AutoSize = true, BackColor = Theme.Panel, Location = new Point(Ui.S(14), Ui.S(13)), AccessibleRole = AccessibleRole.Graphic });
            p.Controls.Add(new Label { UseMnemonic = false, Text = L.T(f.Title), Font = Theme.Bold, ForeColor = Theme.Text, AutoSize = true, BackColor = Theme.Panel, Location = new Point(Ui.S(44), Ui.S(10)) }); p.Controls.Add(new Label { UseMnemonic = false, Text = L.T(f.Detail), Font = Theme.Base, ForeColor = Theme.Muted, AutoSize = true, BackColor = Theme.Panel });
            if (f.Fix != null || f.Page != null) { var b = Ui.Btn(f.Fix != null ? f.FixText : "Show me", (s, e) => act(f)); b.AccessibleName = b.Text + ": " + L.T(f.Title); p.Controls.Add(b); } return p;
        }

        // Everything by hand: three buttons next to each other, two in a narrow window, and rows as high as their text.
        void Lay()
        {
            int w = Math.Max(Ui.S(300), ClientSize.Width - Ui.S(4)); laid = ClientSize.Width; SuspendLayout(); var at = AutoScrollPosition; int left = ring.Right + Ui.S(16), y; head.MaximumSize = sub.MaximumSize = new Size(Math.Max(Ui.S(120), w - left), 0);
            int th = head.PreferredSize.Height + sub.PreferredSize.Height + Ui.S(4), high = Math.Max(ring.Bottom, th) + Ui.S(12); head.Location = new Point(left - Ui.S(4), Math.Max(0, (ring.Bottom + ring.Top - th) / 2)); sub.Location = new Point(left, head.Top + head.PreferredSize.Height + Ui.S(4)); top.SetBounds(at.X, at.Y, w, high); y = high;
            int sum = 0; foreach (Panel p in todo.Controls)
            {
                var t = p.Controls[1]; var d = p.Controls[2]; var b = p.Controls.Count > 3 ? p.Controls[3] : null; int bw = b == null ? 0 : b.PreferredSize.Width + Ui.S(24), room = Math.Max(Ui.S(140), w - Ui.S(56) - bw); t.MaximumSize = d.MaximumSize = new Size(room, 0); d.Location = new Point(Ui.S(44), t.Top + t.PreferredSize.Height + Ui.S(2)); int h = Math.Max(d.Top + (d.Text.Length > 0 ? d.PreferredSize.Height : 0) + Ui.S(12), Ui.S(50)); p.Size = new Size(w, h);
                if (b != null) b.Location = new Point(w - bw + Ui.S(10), (h - b.PreferredSize.Height) / 2); sum += h + p.Margin.Vertical;
            }
            todo.SetBounds(at.X, y + at.Y, w, sum); y += sum + (sum > 0 ? Ui.S(6) : 0);
            int cols = w >= Ui.S(860) ? 3 : w >= Ui.S(520) ? 2 : 1, kw = (w - Ui.S(12) * (cols - 1)) / cols, kh = Math.Max(Ui.S(84), Keys.Max(k => k.Need(kw))), n = 0; foreach (var k in Keys) { k.Size = new Size(kw, kh); k.Margin = new Padding(0, 0, ++n % cols == 0 ? 0 : Ui.S(12), Ui.S(12)); }
            int rows = (n + cols - 1) / cols; keys.SetBounds(at.X, y + at.Y, w + Ui.S(1), rows * (kh + Ui.S(12))); y += keys.Height + Ui.S(2); int mh = more.GetPreferredSize(new Size(w, 0)).Height; more.SetBounds(at.X, y + at.Y, w, mh); y += mh + Ui.S(8);
            AutoScrollMinSize = new Size(0, y); ResumeLayout(true); if (IsHandleCreated && DisplayRectangle.Height > Math.Max(y, ClientSize.Height)) AdjustFormScrollbars(true);   // it only grows by itself
        }
    }
}
