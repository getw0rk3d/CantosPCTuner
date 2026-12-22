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
        internal const string For = "2.8";
        internal static readonly string[][] Items =
        {
            new[] { "What can I upgrade?", "On the This PC page: goes through your PC part by part (memory, drives, graphics card, processor, motherboard and more), says which one is worth changing and shows what fits." },
            new[] { "What you'd notice", "Every suggestion says what would change for you, what to check before you buy and how it's done. Tell it what you use the PC for: everyday things, games or heavy work." },
            new[] { "Check a part you found", "Type a name from an ad, or paste the whole ad: it says whether the part fits this PC, how much faster it is than yours and what to look at before you pay." },
            new[] { "My shopping list", "Put parts on a list and it checks whether they go together: the board with the processor and the memory, and whether the power supply is strong enough. Then print it or save it." },
            new[] { "It shows you the way", "“Why is it slow?” and the Gaming check-up now tell you when a part is the reason, and open what fits." },
            new[] { "Free speed first", "When memory runs slower than it could, a screen shows fewer pictures than it can or a cable holds the internet back, it says so. Fixing that costs nothing or very little." },
            new[] { "Always the newest parts", "The list of parts is updated online: each time you check, the newest one is used. Nothing about your PC is sent." }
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
