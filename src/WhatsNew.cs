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
        internal const string For = "2.7";
        internal static readonly string[][] Items =
        {
            new[] { "Easier to read in the dark", "Text on switched-off buttons, in search boxes and in drop-downs was black on dark. Everything is light now, in every window." },
            new[] { "More colors", "In Settings, under Look: black, midnight, forest and plum for the dark theme, paper and mist for the light one, and seven colors for the buttons." },
            new[] { "Game boost, and FPS in the strip", "On the Gaming page: closes the apps you choose while you play and opens them again after. As administrator, Mini view also shows the game's FPS." },
            new[] { "Internet speed, Wi-Fi and game servers", "On the Repair page: how fast your internet is and whether it stays quick when it's busy, which Wi-Fi channel is the quietest, and which game region answers fastest." },
            new[] { "Test a controller, webcam, graphics card and monitor", "On the Repair page: finds a drifting stick, a dark webcam, a graphics card that overheats or makes mistakes, and shadows behind moving things." },
            new[] { "Similar photos, and Sort my Downloads", "On the Repair page: finds photos that look alike and keeps the best, and puts loose downloads into folders by type. One click puts them back." },
            new[] { "Older versions of a file", "On the Repair page: saved over something? Gets an earlier copy from your backup." },
            new[] { "Delete for good, and Get this PC ready to sell", "On the Repair page: deletes files so nobody can bring them back, and shows the steps before you sell or give away a PC." },
            new[] { "Icon by the clock, and alerts", "In Settings: a small menu always at hand, and a notification when a new device joins your network or a drive is almost full. Both are off until you turn them on." },
            new[] { "Before and after", "On the History page: compares two scans, so you see what cleaning and tidying did for this PC." }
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
