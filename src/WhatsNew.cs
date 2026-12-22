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
        internal const string For = "2.6";
        internal static readonly string[][] Items =
        {
            new[] { "Move a folder to another drive", "On the Repair page and in the Drive map: makes room by moving a game or a folder with videos to another drive. A link stays, so everything still works." },
            new[] { "Back up my files", "On the Repair page: copies your documents, pictures and other folders to a USB or second drive, by hand or every week. Later copies only take what's new or changed." },
            new[] { "Who's on my network", "On the Repair page: the phones, TVs and other devices in your home network. New ones are marked, and you can give each a name." },
            new[] { "Turn off later", "On the Repair page: turns the PC off, restarts it or puts it to sleep after some time, when a download is done or when a program closes." },
            new[] { "Speed and stress test", "On the Repair page: how fast the processor, the memory and the drive are, next to your earlier results, and whether the PC keeps its speed when everything is busy." },
            new[] { "New start-up apps", "In Settings: get a notification when a program adds itself to start-up, or when one you turned off is back on." },
            new[] { "Something not working?", "On the Repair page: no sound, stuck printing, Windows Update, the Store, search, the taskbar, Bluetooth, a wrong clock. Find it in the list and press Fix." },
            new[] { "Internet use", "On the Repair page: which programs use your internet and how much, from the last 5 minutes to the last 30 days." },
            new[] { "Test screen, sound, mic, keyboard and mouse", "On the Repair page: finds dead pixels, a silent speaker or microphone, dead keys, and keys or mouse buttons that press themselves twice." },
            new[] { "Copy my setup", "In Settings: takes your settings and your Windows tidy-up and Gaming switches to another PC in one small file." },
            new[] { "Live graphs: a strip for games", "Mini view shows the numbers in one small strip above your game. The graphs also have the processor's speed, the SSD's temperature, up to 2 hours, and Save the numbers." }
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
