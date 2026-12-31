using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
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
        readonly Button updateBtn;
        readonly LinkLabel versionLink;
        Updater.Release latest;
        // In Simple mode the sidebar shows the pages most people need, with the others behind "More pages".
        internal static readonly string[] Few = { "overview", "cleaner", "programs", "security", "repair", "thispc", "settings" };
        readonly NavItem more; bool all;
        void Sidebar()
        {
            if (more == null) return; bool few = Settings.Simple && !all && (Current == null || Few.Contains(Current)); navHost.SuspendLayout();
            foreach (var kv in nav) kv.Value.Visible = !few || Few.Contains(kv.Key); more.Visible = Settings.Simple; more.Words = L.T(few ? "More pages" : "Fewer pages");
            foreach (var k in Keys) nav[k].BringToFront(); more.BringToFront(); navHost.ResumeLayout(true);   // Windows puts an item that's shown for the first time somewhere else
        }
        internal NavItem MoreItem { get { return more; } } internal NavItem NavOf(string key) { return nav[key]; }

        readonly Finder finder;
        readonly FinderBox findBox;

        static string WindowFile { get { return Path.Combine(Util.AppDir, "window.txt"); } }

        public MainForm()
        {
            using (var g = CreateGraphics()) Dpi.Init((int)Math.Round(g.DpiX));
            Text = "Cantos PC Tuner" + (Util.IsAdmin ? "" : "  —  " + L.T("limited mode (not running as administrator)"));
            BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            AutoScaleMode = AutoScaleMode.None;
            FitToScreen();
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            content = new Panel { BackColor = Theme.Bg };
            var side = new Panel { Dock = DockStyle.Left, Width = Ui.S(226), BackColor = Theme.Side, Padding = new Padding(Ui.S(12), Ui.S(18), Ui.S(12), Ui.S(12)) };
            navHost = new Panel { BackColor = Theme.Side, AutoScroll = true };
            Ui.DarkScroll(navHost);
            // The pages stand a little closer in a low window, so all of them are in sight.
            navHost.Layout += (s, e) => { int n = nav.Values.Count(x => x.Visible) + (more != null && more.Visible ? 1 : 0); if (n == 0 || navHost.ClientSize.Height < Ui.S(60)) return; int h = Math.Max(Ui.S(24), Math.Min(Ui.S(44), navHost.ClientSize.Height / n)); foreach (Control c in navHost.Controls) if (c is NavItem && c.Height != h) c.Height = h; };

            var brand = new Panel { Dock = DockStyle.Top, Height = Ui.S(70), BackColor = Theme.Side };
            var b1 = Ui.Lbl("Cantos PC Tuner", Theme.Brand, Theme.Text); b1.Location = new Point(Ui.S(8), 0);
            var b2 = Ui.Lbl("Clean · Fix · Speed up", Theme.Base, Theme.Muted); b2.Location = new Point(Ui.S(10), Ui.S(32));
            brand.Controls.Add(b1); brand.Controls.Add(b2);

            var foot = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Theme.Side, Padding = new Padding(Ui.S(4), Ui.S(6), 0, 0) };
            updateBtn = Ui.Btn("Update available", async (s, e) => await DoUpdate(), true);
            updateBtn.Visible = false;
            updateBtn.Margin = new Padding(0, 0, 0, Ui.S(10));
            foot.Controls.Add(updateBtn);
            var adm = Ui.Lbl(Util.IsAdmin ? "● Running as administrator" : "● Limited mode", Theme.Base, Util.IsAdmin ? Theme.Good : Theme.Warn);
            adm.Margin = new Padding(0, 0, 0, Ui.S(6));
            foot.Controls.Add(adm);
            if (!Util.IsAdmin)
            {
                var up = Ui.Btn("Restart as administrator", (s, e) =>
                {
                    try { Process.Start(new ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = true, Verb = "runas" }); Application.Exit(); }
                    catch { }
                }, true);
                up.Margin = new Padding(0, 0, 0, Ui.S(8)); up.Padding = new Padding(Ui.S(1), Ui.S(3), Ui.S(1), Ui.S(3));   // the Spanish just fits the sidebar
                foot.Controls.Add(up);
            }
            versionLink = new LinkLabel { Text = L.F("v{0} · Check for updates", Updater.CurrentText), AutoSize = true, LinkColor = Theme.Muted, ActiveLinkColor = Theme.Text, Font = Theme.Base, Margin = new Padding(0, 0, 0, Ui.S(4)) };
            versionLink.Click += async (s, e) => await CheckUpdate(true);
            foot.Controls.Add(versionLink);

            finder = new Finder(this);
            findBox = new FinderBox(this, finder);
            Ui.Layout(side, navHost, brand, findBox, foot);
            Ui.Layout(this, content, side);

            AddPage("overview", "", "Overview", new OverviewPage());
            AddPage("cleaner", "", "Cleaner", new CleanerPage());
            AddPage("programs", "", "Programs", new ProgramsPage());
            AddPage("startup", "", "Start-up apps", new StartupPage());
            AddPage("tidy", "\uE771", "Windows tidy-up", new TidyPage());
            AddPage("drivers", "", "Drivers", new DriversPage());
            AddPage("security", "\uEA18", "Security", new SecurityPage());
            AddPage("disk", "", "Disk space", new DiskPage());
            AddPage("repair", "", "Repair", new RepairPage());
            AddPage("gaming", "\uE7FC", "Gaming", new GamingPage());
            AddPage("thispc", "\uE7F4", "This PC", new ThisPcPage());
            AddPage("settings", "", "Settings", new SettingsPage());
            AddPage("history","", "History", new HistoryPage());
            more = new NavItem("\uE712", L.T("More pages")) { Dock = DockStyle.Top, TabIndex = Keys.Count, Visible = false }; navHost.Controls.Add(more); more.BringToFront();
            more.Click += (s, e) => { all = !all; if (!all && !Few.Contains(Current)) Go("overview"); else Sidebar(); }; Sidebar();

            Load += (s, e) => Go(Program.FirstPage);
            var games = new System.Windows.Forms.Timer { Interval = 4000 }; games.Tick += (s, e) => { if (Power.Armed && !Tray.Running) Task.Run(() => { Boost.Tick(); ReadyToPlay.Tick(); }); }; games.Start(); Disposed += (s, e) => { games.Dispose(); PlayKey.Drop(); Phone.Stop(); };   // Game boost
            Shown += async (s, e) =>
            {
                if (Program.Testing) return;
                Updater.CleanupOld(); AutoClean.RefreshCopy(); Installer.Refresh(); if (Power.Armed) { Tray.Ensure(); PlayKey.Hold(); if (Phone.On) { var up = Task.Run(() => Phone.Start()); } }
                var purge = Task.Run(() => { try { Held.Purge(DateTime.Now); } catch (Exception ex) { Util.Log("Removed folders: " + ex.Message); } Mover.Heal(); });   // what has waited its 30 days
                bool firstRun = !Settings.WelcomeShown;
                if (firstRun) { Settings.WelcomeShown = true; ShowWelcome(); }
                if (WhatsNewDialog.Due(firstRun)) ShowWhatsNew();
                WeeklyNeeds();
                StartupNews();
                if (Settings.CheckUpdates) await CheckUpdate(false);
                if (Program.Wanted == "network" && !IsDisposed) NetDevicesDialog.Open(this); else if (Program.Wanted != null && Program.Wanted.StartsWith("thispc:")) Go(Program.Wanted); else if (Program.Wanted != null && Program.Wanted.StartsWith("tool:") && !IsDisposed) MyTools.Get(Program.Wanted.Substring(5)).Open(this);
            };
            FormClosing += (s, e) =>
            {
                if (e.CloseReason == CloseReason.UserClosing && NetWatchDialog.Running && !Program.Testing &&
                    MessageBox.Show(this, L.T("The internet watch is still running. Close everything?\n\nIts list is lost unless you save it first."), Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) { e.Cancel = true; return; }
                if (e.CloseReason == CloseReason.UserClosing && OffDialog.Waiting && !Program.Testing &&
                    MessageBox.Show(this, L.T("Turn off later is waiting. Close everything? Then the PC stays on."), Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) { e.Cancel = true; return; }
                SaveWindow();
            };
        }

        public void ShowWelcome()
        {
            bool settings;
            bool simple;
            using (var w = new WelcomeDialog()) { w.ShowDialog(this); settings = w.OpenSettings; simple = w.Simple; }
            if (simple != Settings.Simple) { Settings.Simple = simple; SimpleChanged(); Util.Log("Simple mode " + (simple ? "on" : "off") + " (welcome window)"); }
            if (settings) Go("settings");
        }

        public void ShowWhatsNew() { using (var w = new WhatsNewDialog()) w.ShowDialog(this); }

        public Task CheckForUpdates() { return CheckUpdate(true); }

        // What the last weekly maintenance found that needs the user (said once, in case the notification was missed).
        void WeeklyNeeds()
        {
            string needs = Settings.Get("weeklyNeeds");
            if (string.IsNullOrEmpty(needs)) return;
            Settings.Set("weeklyNeeds", null);
            var when = Settings.Time("weeklyLastRun");
            string at = when.HasValue ? " (" + L.Day(when.Value.DayOfWeek) + ", " + when.Value.ToString("t", L.Culture) + ")" : "";
            MessageBox.Show(this, L.F("Weekly maintenance{0} found something that needs you:", at) + "\n\n• " +
                needs.Replace("\n", "\n• ") + "\n\n" + L.T("The Overview page shows the details and the fixes."), "Cantos PC Tuner", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // What the start-up watch found, in case its notification was missed (the Start-up apps page says it by itself).
        void StartupNews()
        {
            string news = StartWatch.Pending();
            if (news == null || Program.FirstPage == "startup") return;
            if (MessageBox.Show(this, news + "\n\n" + L.T("Look at your start-up apps now?"), "Cantos PC Tuner", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes) Go("startup");
            else StartWatch.Seen();
        }

        // Opens a new copy and closes this one (Settings → Look).
        public void Restart()
        {
            if (pages.Values.Any(p => p.Busy) || NetWatchDialog.Running || OffDialog.Waiting) { MessageBox.Show(this, L.T("Wait until the current task finishes, then restart."), "Cantos PC Tuner"); return; }
            SaveWindow();
            try { Process.Start(new ProcessStartInfo(Application.ExecutablePath, Util.IsAdmin ? "" : "--no-elevate") { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(this, L.F("Couldn't restart: {0}", ex.Message), "Cantos PC Tuner"); return; }
            Application.Exit();
        }

        // ---- Window size: fit the screen it opens on, and remember the last size ----

        void FitToScreen()
        {
            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            MinimumSize = new Size(Math.Min(Ui.S(900), wa.Width), Math.Min(Ui.S(600), wa.Height));
            var want = new Size(Math.Min(Ui.S(1340), (int)(wa.Width * 0.92)), Math.Min(Ui.S(860), (int)(wa.Height * 0.92)));
            StartPosition = FormStartPosition.Manual;
            Size = want;
            Location = new Point(wa.Left + (wa.Width - want.Width) / 2, wa.Top + (wa.Height - want.Height) / 2);
            try
            {
                if (Program.Testing || !File.Exists(WindowFile)) return;
                var p = File.ReadAllText(WindowFile).Split(',').Select(x => int.Parse(x.Trim())).ToArray();
                var r = new Rectangle(p[0], p[1], p[2], p[3]);
                // Only reuse it if it's still mostly on a screen that exists now (monitors change, flash drives move).
                var scr = Screen.AllScreens.FirstOrDefault(sc => sc.WorkingArea.IntersectsWith(r));
                if (scr == null) return;
                var a = scr.WorkingArea;
                r.Width = Math.Max(MinimumSize.Width, Math.Min(r.Width, a.Width));
                r.Height = Math.Max(MinimumSize.Height, Math.Min(r.Height, a.Height));
                r.X = Math.Max(a.Left, Math.Min(r.X, a.Right - r.Width));
                r.Y = Math.Max(a.Top, Math.Min(r.Y, a.Bottom - r.Height));
                Bounds = r;
                if (p.Length > 4 && p[4] == 1) WindowState = FormWindowState.Maximized;
            }
            catch { }
        }

        void SaveWindow()
        {
            if (Program.Testing) return;
            try
            {
                var r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                Directory.CreateDirectory(Util.AppDir);
                File.WriteAllText(WindowFile, r.X + "," + r.Y + "," + r.Width + "," + r.Height + "," + (WindowState == FormWindowState.Maximized ? 1 : 0));
            }
            catch { }
        }

        // ---- Updates from GitHub ----

        async Task CheckUpdate(bool manual)
        {
            if (manual) versionLink.Text = L.T("Checking for updates…");
            Updater.Release r = null;
            string err = null;
            try { r = await Task.Run(() => Updater.Latest()); }
            catch (Exception ex) { err = ex.Message; }
            versionLink.Text = L.F("v{0} · Check for updates", Updater.CurrentText);
            if (r != null && Updater.IsNewer(r))
            {
                latest = r;
                updateBtn.Text = L.F("Update to {0}", r.Tag);
                updateBtn.Visible = true;
                if (manual) await DoUpdate();
            }
            else if (manual)
                MessageBox.Show(this, err != null ? L.F("Couldn't check for updates:\n{0}", err)
                    : r == null ? L.F("{0} (or GitHub didn't answer). Try again later.", Net.NoInternet)
                    : L.F("You have the newest version ({0}).", Updater.CurrentText), "Cantos PC Tuner", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        async Task DoUpdate()
        {
            if (latest == null) return;
            if (pages.Values.Any(p => p.Busy) || NetWatchDialog.Running || OffDialog.Waiting) { MessageBox.Show(this, L.T("Wait until the current task finishes, then update."), "Cantos PC Tuner"); return; }
            if (Updater.FromWinget(Application.ExecutablePath))
            {
                if (MessageBox.Show(this, L.F("Version {0} is out. This copy was installed with winget, so winget updates it too:\n\n{1}\n\nOK copies this line. Close Cantos PC Tuner, paste it in a terminal and press Enter. winget can be a few days behind the download page.", latest.Tag, Updater.WingetLine),
                        L.T("Update"), MessageBoxButtons.OKCancel, MessageBoxIcon.Information) == DialogResult.OK) try { Clipboard.SetText(Updater.WingetLine); } catch (Exception ex) { Util.Log("Copy failed: " + ex.Message); }
                return;
            }
            string notes = (latest.Notes ?? "").Trim();
            if (notes.Length > 900) notes = notes.Substring(0, 900) + "…";
            if (MessageBox.Show(this, L.F("Update Cantos PC Tuner from {0} to {1}?\n\n{2}\n\nIt downloads from GitHub, replaces this copy ({3}) and opens again.", Updater.CurrentText, latest.Tag, notes, Application.ExecutablePath),
                    "Update", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            updateBtn.Enabled = false; updateBtn.Text = L.T("Updating…");
            string err = await Task.Run(() => Updater.Install(latest));
            if (err == null)
            {
                Tray.Stop();   // the new version starts its own
                SaveWindow();
                try { Process.Start(new ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = true }); } catch { }
                Application.Exit();
                return;
            }
            updateBtn.Enabled = true; updateBtn.Text = L.F("Update to {0}", latest.Tag);
            if (MessageBox.Show(this, L.F("The update didn't finish:\n{0}\n\nOpen the download page instead?", err), L.T("Update"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                Util.Open(latest.Page ?? ("https://github.com/" + Updater.Repo + "/releases/latest"));
        }

        // ---- Pages ----

        void AddPage(string key, string glyph, string text, Page p)
        {
            p.Main = this;
            p.Visible = false;
            pages[key] = p;
            content.Controls.Add(p);
            var n = new NavItem(glyph, L.T(text)) { Dock = DockStyle.Top, TabIndex = Keys.Count };   // Tab and the arrow keys go top to bottom
            n.Click += (s, e) => Go(key);
            navHost.Controls.Add(n);
            n.BringToFront();
            nav[key] = n;
            Keys.Add(key);
        }

        // key may carry a tab: "drivers:2"
        // A finding's Open: its page at the tab it names, or the first tab (not whichever was open last),
        // with the row it's about selected.
        public void Open(Finding f)
        {
            if (f == null || f.Page == null) return;
            // Windows of their own, opened from Repair.
            if (f.Page == "dialog:changes") { var c = ChangesDialog.Open(this); if (c != null) Open(c); return; }
            if (f.Page == "dialog:sleep") { Go("repair"); SleepDialog.Open(this); return; }
            if (f.Page == "dialog:backup") { Go("repair"); BackupDialog.Open(this); return; }
            if (f.Page == "dialog:crashes") { Go("repair"); CrashesDialog.Open(this, f.Item); return; }
            if (f.Page.StartsWith("tool:")) { var h = MyTools.Get(f.Page.Substring(5)); if (h != null) h.Open(this); return; }
            Go(f.Page.Contains(":") ? f.Page : f.Page + ":0", f.Item);
        }

        // item: the row to select there once its list is filled (Overview → Open).
        public void Go(string key, string item = null)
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
            Current = key; Sidebar();
            p.Activate();
            if (tab >= 0) p.ShowTab(tab);
            if (item != null) p.Reveal(item);
        }

        // Opens a page and points out one thing on it, without pressing it.
        public void Point(string key, int tab, Control c) { finder.Open(new Finder.Spot { Key = key, Tab = tab, Target = c }); }

        public T Get<T>(string key) where T : Page { return (T)pages[key]; }
        public Page PageOf(string key) { return pages[key]; }

        // Ctrl+F: Find a tool, from anywhere in the window.
        protected override bool ProcessCmdKey(ref Message msg, System.Windows.Forms.Keys keyData)
        {
            if (keyData == (System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.F)) { findBox.Start(); return true; }
            // Ctrl+1 … Ctrl+9: the pages in the sidebar's order; Ctrl+0: Settings.
            var k = keyData & ~System.Windows.Forms.Keys.Control;
            if ((keyData & System.Windows.Forms.Keys.Modifiers) == System.Windows.Forms.Keys.Control)
            {
                int n = k >= System.Windows.Forms.Keys.D0 && k <= System.Windows.Forms.Keys.D9 ? k - System.Windows.Forms.Keys.D0
                      : k >= System.Windows.Forms.Keys.NumPad0 && k <= System.Windows.Forms.Keys.NumPad9 ? k - System.Windows.Forms.Keys.NumPad0 : -1;
                if (n == 0) { Go("settings"); return true; }
                if (n > 0 && n <= Keys.Count && Keys[n - 1] != "settings") { Go(Keys[n - 1]); return true; }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // Simple mode switched in Settings: tools appear or disappear at once; a hidden tab can't stay open.
        public void SimpleChanged()
        {
            Ui.ApplySimple(); all = false; Sidebar(); Get<OverviewPage>("overview").Simple();
            MyTools.Again();
            finder.Reset();
        }

        // Test aid (--snapshot): types into Find a tool and leaves the matches open, or opens the best match.
        public void FindTest(string text, bool open = false) { findBox.Box.Text = text; if (open) findBox.PickFirst(); }
        public Control FindList { get { return findBox.List; } }
        // Test aid (--snapshot): a shortcut key as if it were pressed.
        public bool KeyTest(System.Windows.Forms.Keys k) { var m = new Message(); return ProcessCmdKey(ref m, k); }
    }
}
