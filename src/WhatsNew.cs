using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace PCTuner
{
    // Shown once after an update (and from Settings → About): what the new version brings, in a few lines.
    class WhatsNewDialog : Form
    {
        // Rewritten for each version: { title, text }.
        internal const string For = "3.3";
        internal static readonly string[][] Items =
        {
            new[] { "Your recordings say more", "“Record a game” names the program behind a dip, tells you when a game got slower after an update, and compares two recordings. One key starts it while you play and marks a moment that felt bad." },
            new[] { "When a game starts", "Headset, HDR and silence come on by themselves and go back after the game. The numbers can be on your phone. “Best settings” now also sets Call of Duty, League of Legends, Halo Infinite and Rocket League." },
            new[] { "When something goes wrong", "“Why does this game crash?” and “What does this error mean?” answer in plain words. “Ready for the worst?” looks at backup, keys and rescue stick, with a page to print." },
            new[] { "Every day", "Your desktop icons go back to their place, a program stays off the internet, the PC stays awake until a download is done, and you see which of your settings Windows changed back." },
            new[] { "Your screen at its best", "“Check my screens” sets the sharpest picture and the highest refresh rate with one click, says whether HDR is worth it on yours, and lists what to pick with the buttons on the screen." },
            new[] { "Everything in sight", "Gaming and Settings have more tabs, and no word is cut off any more. In every list you pick rows by dragging, and dragging over the boxes ticks them." },
            new[] { "New parts", "Exact screens and laptops for your money, a button for the shops of your country, and steps for a quieter PC." },
            new[] { "On every PC", "It works the same whatever language and region Windows has. The advice knows more kinds of PC: handhelds, Macs, Snapdragon laptops, virtual PCs, and a graphics card without its driver." }
        };

        // True when this version's notes haven't been shown on this PC yet (never on a first run: the welcome note covers that).
        public static bool Due(bool firstRun)
        {
            string last = Settings.Get("lastVersion");
            if (last == Updater.CurrentText) return false;
            Settings.Set("lastVersion", Updater.CurrentText);
            return !firstRun && (Updater.CurrentText + ".").StartsWith(For + ".") && !((last ?? "") + ".").StartsWith(For + ".");
        }

        public WhatsNewDialog()
        {
            Text = L.T("What's new"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Padding = new Padding(Ui.S(24), Ui.S(18), Ui.S(24), Ui.S(12));
            int w = Ui.S(560);
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Theme.Bg };
            Say(flow, L.F("What's new in Cantos PC Tuner {0}", Updater.Current.Major + "." + Updater.Current.Minor), Theme.Head, Theme.Text, 0, w);
            foreach (var i in Items)
            {
                Say(flow, i[0], Theme.Bold, Theme.Accent, 14, w);
                Say(flow, i[1], Theme.Base, Theme.Text, 2, w);
            }
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(52), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(10), 0, 0) };
            var ok = Ui.Btn("OK", (s, e) => Close(), true);
            bar.Controls.Add(ok);
            bar.Controls.Add(Ui.Btn("All release notes", (s, e) => Util.Open("https://github.com/" + Updater.Repo + "/releases")));
            Controls.Add(flow); Controls.Add(bar);
            AcceptButton = ok; CancelButton = ok;
            int h = flow.GetPreferredSize(new Size(w, 0)).Height;
            Ui.FitText(this, flow, w + Padding.Horizontal + Ui.S(8), h, bar.Height + Padding.Vertical + Ui.S(8));
        }

        static void Say(Control parent, string text, Font f, Color c, int top, int w)
        {
            var l = Ui.Lbl(text, f, c);
            l.MaximumSize = new Size(w, 0);
            l.Margin = new Padding(0, Ui.S(top), 0, 0);
            parent.Controls.Add(l);
        }
    }
}
