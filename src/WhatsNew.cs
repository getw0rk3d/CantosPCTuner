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
        internal const string For = "3.2";
        internal static readonly string[][] Items =
        {
            new[] { "What's wrong?", "Say it in your own words, answer a few questions, and you're at the tool that helps. Simple mode now shows a few big buttons, with everything else one click away." },
            new[] { "For your money", "“Upgrade or buy new?” gives one clear answer with the cost of both. Your old parts get a fair used price and a text for the ad." },
            new[] { "For your games", "“Will this game start here?” knows what online games ask for, like Secure Boot. A small counter in the corner shows pictures per second while you play, and “Check my screens” finds screens that run too slow. “Best settings” measures while you play and finds what suits your PC: smooth, but not too hot. “Faster PC” lists what starts, runs or is switched on without games needing it, and turns off what you tick." },
            new[] { "When it's serious", "Steps for repairing Windows without losing anything, for updating the BIOS of your board, and for the day somebody scammed you." },
            new[] { "Every day", "Find a lost file, see which program opens what, and clear out empty folders. Five new guides show how to put in a processor, a cooler, fans, a board, or a whole PC." }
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
