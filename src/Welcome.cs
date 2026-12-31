using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PCTuner
{
    // The "downloaded from the internet" mark (Mark of the Web): a Zone.Identifier stream Windows adds to
    // downloads and to files unzipped from them. It's why Windows asks "Windows protected your PC" every time.
    // Removing it is what Properties → Unblock does.
    static class Motw
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetFileAttributesW(string path);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool DeleteFileW(string path);

        public static bool Marked(string file) { return GetFileAttributesW(file + ":Zone.Identifier") != 0xFFFFFFFF; }

        // Returns null or an error.
        public static string Clear(string file)
        {
            if (!Marked(file)) return null;
            if (DeleteFileW(file + ":Zone.Identifier")) return null;
            string err = new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message;
            return Marked(file) ? err : null;
        }
    }

    // Shown once, the first time Cantos PC Tuner opens on a PC (and from Settings → Show the welcome note again).
    class WelcomeDialog : Form
    {
        public bool OpenSettings;
        readonly CheckBox simple;
        public bool Simple { get { return simple.Checked; } }

        public WelcomeDialog()
        {
            Text = L.T("Welcome to Cantos PC Tuner"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Padding = new Padding(Ui.S(24), Ui.S(18), Ui.S(24), Ui.S(12));
            int w = Ui.S(580);

            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Theme.Bg };
            Say(flow, "Welcome to Cantos PC Tuner", Theme.Head, Theme.Text, 0, w);
            Say(flow, "It scans the PC, cleans junk, removes programs and Windows apps, checks drivers and runs Windows' own repair tools. It asks before every change, lists each one in History (most can be undone) and can make a restore point first.", Theme.Base, Theme.Text, 6, w);

            Say(flow, "If Windows or your antivirus warned you", Theme.Bold, Theme.Text, 16, w);
            Say(flow, "Cantos PC Tuner is free and open source, but it isn't code-signed yet. Windows shows \"Windows protected your PC\" for new programs like that, and some antivirus programs are wary of any PC cleaner. That's expected.", Theme.Base, Theme.Muted, 4, w);
            Say(flow, L.F("If your antivirus put it in quarantine, you can restore it there and allow it, but only if you downloaded it from the official page: github.com/{0}.", Updater.Repo),
                Theme.Base, Theme.Muted, 6, w);

            string exe = Application.ExecutablePath;
            if (Motw.Marked(exe))
            {
                Say(flow, "This copy is still marked as downloaded from the internet, so Windows warns again each time it opens.", Theme.Base, Theme.Warn, 10, w);
                Button unblock = null;
                unblock = Ui.Btn("Stop the warning for this copy", (s, e) =>
                {
                    string err = Motw.Clear(exe);
                    if (err == null)
                    {
                        unblock.Enabled = false;
                        unblock.Text = L.T("✓ Done: no more warning for this copy");
                        Util.Log("Removed the downloaded-from-the-internet mark from " + exe);
                    }
                    else MessageBox.Show(this, L.F("Couldn't remove the mark:\n{0}\n\nRight-click CantosPCTuner.exe → Properties → tick Unblock → OK does the same.", err), "Cantos PC Tuner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                });
                unblock.Margin = new Padding(0, Ui.S(6), 0, 0);
                flow.Controls.Add(unblock);
            }

            Say(flow, "Weekly maintenance, a restore point before big changes and more are in Settings.", Theme.Base, Theme.Text, 16, w);
            simple = Ui.Chk("Simple mode: a few big buttons, and the tools that change Windows deeply hidden");
            simple.Margin = new Padding(0, Ui.S(12), 0, 0);
            simple.Checked = Settings.Simple;
            simple.MaximumSize = new Size(w, 0);
            flow.Controls.Add(simple);
            Say(flow, "For a first time or a shared PC. Switch it any time in Settings → Look.", Theme.Base, Theme.Muted, 0, w);
            flow.Controls[flow.Controls.Count - 1].Margin = new Padding(Ui.S(18), 0, 0, 0);

            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(52), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(10), 0, 0) };
            var ok = Ui.Btn("Start", (s, e) => Close(), true);
            var set = Ui.Btn("Open Settings", (s, e) => { OpenSettings = true; Close(); });
            bar.Controls.Add(ok); bar.Controls.Add(set);
            Controls.Add(flow); Controls.Add(bar);
            AcceptButton = ok;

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
