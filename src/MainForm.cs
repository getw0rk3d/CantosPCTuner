using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace PCTuner
{
    class MainForm : Form
    {
        public readonly ScanState State = new ScanState();
        readonly Panel content;
        readonly Panel navHost;
        readonly Dictionary<string, Page> pages = new Dictionary<string, Page>();
        readonly Dictionary<string, NavItem> nav = new Dictionary<string, NavItem>();
        public readonly List<string> Keys = new List<string>();
        public string Current;

        public MainForm()
        {
            using (var g = CreateGraphics()) Ui.Scale = g.DpiX / 96f;
            Text = "Cantos PC Tuner" + (Util.IsAdmin ? "" : "  —  limited mode (not running as administrator)");
            BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            AutoScaleMode = AutoScaleMode.None;
            Size = new Size(Ui.S(1340), Ui.S(860));
            MinimumSize = new Size(Ui.S(1040), Ui.S(660));
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            content = new Panel { BackColor = Theme.Bg };
            var side = new Panel { Dock = DockStyle.Left, Width = Ui.S(226), BackColor = Theme.Side, Padding = new Padding(Ui.S(12), Ui.S(18), Ui.S(12), Ui.S(12)) };
            navHost = new Panel { BackColor = Theme.Side };

            var brand = new Panel { Dock = DockStyle.Top, Height = Ui.S(78), BackColor = Theme.Side };
            var b1 = Ui.Lbl("Cantos PC Tuner", Theme.Brand, Theme.Text); b1.Location = new Point(Ui.S(8), 0);
            var b2 = Ui.Lbl("Clean · Fix · Speed up", Theme.Base, Theme.Muted); b2.Location = new Point(Ui.S(10), Ui.S(32));
            brand.Controls.Add(b1); brand.Controls.Add(b2);

            var foot = new Panel { Dock = DockStyle.Bottom, Height = Ui.S(Util.IsAdmin ? 64 : 112), BackColor = Theme.Side };
            var adm = Ui.Lbl(Util.IsAdmin ? "● Running as administrator" : "● Limited mode", Theme.Base, Util.IsAdmin ? Theme.Good : Theme.Warn);
            adm.Location = new Point(Ui.S(8), Ui.S(4));
            foot.Controls.Add(adm);
            var logLink = new LinkLabel { Text = "Open the action log", AutoSize = true, LinkColor = Theme.Muted, ActiveLinkColor = Theme.Text, Location = new Point(Ui.S(8), Ui.S(30)), Font = Theme.Base };
            logLink.Click += (s, e) => { if (System.IO.File.Exists(Util.LogFile)) Util.Open(Util.LogFile); else MessageBox.Show(this, "Nothing has been changed yet.", "Cantos PC Tuner"); };
            foot.Controls.Add(logLink);
            if (!Util.IsAdmin)
            {
                var up = Ui.Btn("Restart as administrator", (s, e) =>
                {
                    try { Process.Start(new ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = true, Verb = "runas" }); Application.Exit(); }
                    catch { }
                }, true);
                up.Location = new Point(Ui.S(6), Ui.S(58));
                foot.Controls.Add(up);
            }

            Ui.Layout(side, navHost, brand, foot);
            Ui.Layout(this, content, side);

            AddPage("overview", "", "Overview", new OverviewPage());
            AddPage("cleaner", "", "Cleaner", new CleanerPage());
            AddPage("programs", "", "Programs", new ProgramsPage());
            AddPage("startup", "", "Start-up apps", new StartupPage());
            AddPage("drivers", "", "Drivers", new DriversPage());
            AddPage("disk", "", "Disk space", new DiskPage());
            AddPage("repair", "", "Repair", new RepairPage());

            Load += (s, e) => Go("overview");
        }

        void AddPage(string key, string glyph, string text, Page p)
        {
            p.Main = this;
            p.Visible = false;
            pages[key] = p;
            content.Controls.Add(p);
            var n = new NavItem(glyph, text) { Dock = DockStyle.Top };
            n.Click += (s, e) => Go(key);
            navHost.Controls.Add(n);
            n.BringToFront();
            nav[key] = n;
            Keys.Add(key);
        }

        // key may carry a tab: "drivers:2"
        public void Go(string key)
        {
            int tab = -1;
            int c = key.IndexOf(':');
            if (c > 0) { int.TryParse(key.Substring(c + 1), out tab); key = key.Substring(0, c); }
            Page p;
            if (!pages.TryGetValue(key, out p)) return;
            SuspendLayout();
            foreach (var kv in pages) kv.Value.Visible = kv.Key == key;
            foreach (var kv in nav) kv.Value.Selected = kv.Key == key;
            ResumeLayout();
            Current = key;
            p.Activate();
            if (tab >= 0) p.ShowTab(tab);
        }

        public T Get<T>(string key) where T : Page { return (T)pages[key]; }
    }
}
