using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    class DriversPage : Page
    {
        readonly TabStrip tabs;
        readonly DataGridView gKeys, gDev, gAll, gWu, gHist, gPkg, gRt;
        readonly ConsoleBox cWu, cPkg, cRt;
        readonly CheckBox showMs, showDefender;
        readonly ComboBox pauseFor;
        readonly Label pauseNote;
        List<WuHistoryEntry> hist;
        List<DriverInfo> drivers;
        List<WuUpdate> wu;
        List<DriverPackage> pkgs;
        List<RuntimeComponent> rts;

        public DriversPage() : base("Drivers", "What's missing or out of date: drivers, Windows updates, and the runtimes apps and games need")
        {
            tabs = new TabStrip(Body);

            // --- Overview: key components + problem devices ---
            var p0 = new Panel { BackColor = Theme.Bg };
            var bar0 = Ui.Toolbar();
            Act(bar0, "Refresh", LoadMain, false, "Checking devices and drivers…");
            bar0.Controls.Add(Ui.Btn("Open maker's page", (s, e) =>
            {
                var k = Ui.One<KeyComponent>(gKeys);
                if (k != null && k.Link != null) Util.Open(k.Link); else SetStatus("Select a component in the top list first.");
            }, true));
            bar0.Controls.Add(Ui.Btn("Search driver for device", (s, e) =>
            {
                var d = Ui.One<DeviceIssue>(gDev);
                if (d == null) { SetStatus("Select a device in the bottom list first."); return; }
                Util.Open("https://www.bing.com/search?q=" + Uri.EscapeDataString(d.HardwareId + " driver"));
            }));
            bar0.Controls.Add(Ui.Btn("More driver tools ›", (s, e) => tabs.Select(6)));

            gKeys = Ui.Grid();
            var dot = Ui.Col(gKeys, "", 4); dot.AutoSizeMode = DataGridViewAutoSizeColumnMode.None; dot.Width = Ui.S(30);
            dot.DefaultCellStyle.Font = new Font("Segoe UI", 12f); dot.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            Ui.Tr(Ui.Col(gKeys, "Component", 13));
            Ui.Col(gKeys, "Device", 28);
            Ui.Col(gKeys, "Driver / BIOS", 18);
            Ui.Col(gKeys, "Date", 9, "yyyy-MM-dd");
            Ui.Tr(Ui.Col(gKeys, "What to do", 52));
            Lookup.Attach(gKeys, 2, -1, L.T("driver"));
            gKeys.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) { var k = gKeys.Rows[e.RowIndex].Tag as KeyComponent; if (k != null && k.Link != null) Util.Open(k.Link); } };
            var keysWrap = new Panel { Dock = DockStyle.Top, Height = Ui.S(290), BackColor = Theme.Bg, Padding = new Padding(0, 0, 0, Ui.S(10)) };
            keysWrap.Controls.Add(gKeys);
            var devTitle = Ui.Lbl("Devices with a problem or a missing driver", Theme.Bold, Theme.Muted);
            devTitle.Dock = DockStyle.Top; Ui.Grow(devTitle, 24);
            gDev = Ui.Grid();
            Ui.Col(gDev, "Device", 28);
            Ui.Tr(Ui.Col(gDev, "Type", 10));
            Ui.Tr(Ui.Col(gDev, "Problem", 34));
            Ui.Col(gDev, "Hardware ID (search this to find the driver)", 34);
            Lookup.Attach(gDev, r => string.IsNullOrEmpty(Lookup.Cell(r, 1)) ? null : new Lookup.Item { Name = Lookup.Clean(Lookup.Cell(r, 3)) ?? Lookup.Cell(r, 0), Hint = L.T("driver") });   // the hardware ID finds the right driver
            Ui.Layout(p0, gDev, bar0, keysWrap, devTitle);
            p0.Layout += (s, e) => { int all = p0.ClientSize.Height - bar0.Height - Ui.S(24), h = Math.Max(Ui.S(120), Math.Min(Ui.S(430), all * 6 / 10)); if (all > 0 && keysWrap.Height != h) keysWrap.Height = h; };   // both lists keep room
            tabs.Add("Overview", p0);

            // --- All drivers ---
            var p1 = new Panel { BackColor = Theme.Bg };
            var bar1 = Ui.Toolbar();
            showMs = Ui.Chk("Show Microsoft's built-in drivers");
            showMs.CheckedChanged += (s, e) => FillAll();
            bar1.Controls.Add(showMs);
            gAll = Ui.Grid();
            Ui.Filter(bar1, gAll);
            Ui.Col(gAll, "Device", 30);
            Ui.Tr(Ui.Col(gAll, "Type", 10));
            Ui.Col(gAll, "Maker", 14);
            Ui.Col(gAll, "Version", 13);
            Ui.Col(gAll, "Date", 9, "yyyy-MM-dd");
            Ui.Tr(Ui.Col(gAll, "Note", 34)); ((WordGrid)gAll).Spare("Type");
            Lookup.Attach(gAll, 0, -1, L.T("driver"));
            Ui.Layout(p1, gAll, bar1);
            tabs.Add("All drivers", p1);

            // --- Windows Update ---
            var p2 = new Panel { BackColor = Theme.Bg };
            var bar2 = Ui.Toolbar();
            Act(bar2, "Check Windows Update", LoadWu, false, "Asking Windows Update (can take a minute)…");
            Act(bar2, "Install selected", InstallWu, true, "Installing updates…");
            bar2.Controls.Add(Ui.Btn("Open Windows Update", (s, e) => Util.Open("ms-settings:windowsupdate")));
            bar2.Controls.Add(Ui.Btn("Optional driver updates", (s, e) => Util.Open("ms-settings:windowsupdate-optionalupdates")));
            gWu = Ui.Grid();
            Ui.CheckCol(gWu);
            Ui.Col(gWu, "Update", 56);
            Ui.Tr(Ui.Col(gWu, "Kind", 10));
            Lookup.Attach(gWu, r => { string t = Lookup.Cell(r, 1); var kb = t == null ? null : System.Text.RegularExpressions.Regex.Match(t, @"KB\d{6,8}"); return t == null || r.Cells[0].ReadOnly ? null : new Lookup.Item { Name = kb.Success ? kb.Value : t }; });
            Ui.Col(gWu, "Details", 30);
            var mb = Ui.Col(gWu, "MB", 6); mb.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            cWu = new ConsoleBox(160, true);
            Ui.Layout(p2, gWu, bar2, cWu);
            tabs.Add("Windows Update", p2);

            // --- Update history: what Windows installed, removing one, pausing ---
            var p2b = new Panel { BackColor = Theme.Bg };
            var bar2b = Ui.Toolbar();
            Act(bar2b, "Refresh", LoadHist, false, "Reading Windows Update's history…");
            Ui.Advanced(Act(bar2b, "Uninstall selected update", UninstallUpdate, true, "Removing the update (can take several minutes)…"));
            pauseFor = Ui.Combo(110);
            foreach (var w in new[] { "1 week", "2 weeks", "5 weeks" }) pauseFor.Items.Add(L.T(w));
            pauseFor.SelectedIndex = 0;
            bar2b.Controls.Add(Ui.Advanced(pauseFor));
            Ui.Advanced(Act(bar2b, "Pause updates", PauseUpdates, false, "Pausing updates…"));
            Ui.Advanced(Act(bar2b, "Resume updates", ResumeUpdates, false, "Resuming updates…"));
            bar2b.Controls.Add(Ui.Btn("Open in Settings", (s, e) => Util.Open("ms-settings:windowsupdate-history")));
            showDefender = Ui.Chk("Show daily Defender updates");
            showDefender.CheckedChanged += (s, e) => FillHist();
            bar2b.Controls.Add(showDefender);
            pauseNote = Ui.Lbl("", Theme.Base, Theme.Muted);
            pauseNote.Dock = DockStyle.Top; Ui.Grow(pauseNote, 24);
            gHist = Ui.Grid();
            Ui.Filter(bar2b, gHist);
            Ui.Col(gHist, "Date", 13, "yyyy-MM-dd HH:mm");
            Ui.Col(gHist, "Update", 52);
            Ui.Tip(Ui.Col(gHist, "KB", 10), "Microsoft's number for the update. Search it to read what the update changed.");
            Ui.Tr(Ui.Col(gHist, "Kind", 13));
            Ui.Tr(Ui.Col(gHist, "Result", 15));
            Lookup.Attach(gHist, r => r.Cells[0].Value == null ? null : new Lookup.Item { Name = Lookup.Clean(Lookup.Cell(r, 2)) ?? Lookup.Cell(r, 1) });
            Ui.Layout(p2b, gHist, bar2b, pauseNote);
            tabs.Add("Update history", p2b);

            // --- Old driver packages ---
            var p3 = new Panel { BackColor = Theme.Bg };
            var bar3 = Ui.Toolbar();
            Act(bar3, "Scan", LoadPkgs, false, "Reading the driver store…");
            Act(bar3, "Remove ticked", RemovePkgs, true, "Removing old drivers…");
            gPkg = Ui.Grid();
            Ui.CheckCol(gPkg);
            Ui.Col(gPkg, "Driver", 18);
            Ui.Col(gPkg, "Maker", 16);
            Ui.Tr(Ui.Col(gPkg, "Type", 14));
            Ui.Col(gPkg, "Version", 13);
            Ui.Col(gPkg, "Date", 9, "yyyy-MM-dd");
            var psz = Ui.Col(gPkg, "Size", 8); psz.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            Ui.Col(gPkg, "Package", 8);
            Ui.Tr(Ui.Col(gPkg, "Status", 18)); ((WordGrid)gPkg).Spare("Type", "Package");
            Lookup.Attach(gPkg, 1, -1, L.T("driver"));
            cPkg = new ConsoleBox(130, true);
            var note3 = Ui.Lbl("Only old versions that no device uses are ticked. Windows refuses to delete a driver that is in use, so this is safe.", Theme.Base, Theme.Muted);
            note3.Dock = DockStyle.Top; Ui.Grow(note3, 24);
            Ui.Layout(p3, gPkg, bar3, note3, cPkg);
            tabs.Add("Old driver packages", p3);

            // --- Missing components ---
            var p4 = new Panel { BackColor = Theme.Bg };
            var bar4 = Ui.Toolbar();
            Act(bar4, "Check", LoadRt, false, "Checking runtimes…");
            Act(bar4, "Install ticked", InstallRt, true, "Installing…");
            Act(bar4, "Save installers for offline use", SaveRt, false, "Saving installers…");
            bar4.Controls.Add(Ui.Btn("Open offline folder", (s, e) =>
            {
                if (Directory.Exists(OfflineKit.Root)) Util.Open(OfflineKit.Root); else SetStatus("Nothing saved yet. Press \"Save installers for offline use\" on a PC with internet.");
            }));
            gRt = Ui.Grid();
            Ui.CheckCol(gRt);
            Ui.Tr(Ui.Col(gRt, "Component", 26));
            Ui.Tr(Ui.Col(gRt, "Status", 10));
            Ui.Col(gRt, "Installed version", 20);
            Ui.Tr(Ui.Col(gRt, "Offline copy", 10));
            Ui.Tr(Ui.Col(gRt, "Why", 38));
            Lookup.Attach(gRt, 1, -1, null);
            var note4 = Ui.Lbl("No internet? Installers saved next to this program (Offline folder, for example on a flash drive) are used instead.", Theme.Base, Theme.Muted);
            note4.Dock = DockStyle.Top; Ui.Grow(note4, 24);
            cRt = new ConsoleBox(150, true);
            Ui.Layout(p4, gRt, bar4, note4, cRt);
            tabs.Add("Missing components", p4);

            // --- Driver tools ---
            var cards = new FlowLayoutPanel { BackColor = Theme.Bg, AutoScroll = true, WrapContents = true, Padding = new Padding(0, Ui.S(4), 0, 0) };
            Ui.DarkScroll(cards);
            cards.Controls.Add(Card("Back up drivers", "Saves every driver this PC uses (not Windows' built-in ones) to a folder, for example the flash drive. Use it before resetting Windows.", "Back up…", BackupDrivers, "Backing up drivers…", true));
            cards.Controls.Add(Card("Install drivers from a folder", "Adds drivers from a backup or an unzipped download. Works without internet. Windows only uses a driver that fits a device.", "Install…", AddDrivers, "Installing drivers from the folder…", true));
            cards.Controls.Add(Card("Scan for hardware changes", "Makes Windows look for new or reconnected devices and set them up.", "Scan", async () =>
            {
                var r = await Task.Run(() => Util.Run(Util.Sys("pnputil.exe"), "/scan-devices", 120000));
                await LoadMain();
                SetStatus(L.F("Rescanned hardware. {0}", (r.Out.Trim().Split('\n').LastOrDefault() ?? "")));
            }, "Scanning for hardware changes…", false));
            cards.Controls.Add(Card("Offline drivers folder", "Drivers kept next to this program (Offline\\Drivers) for PCs without internet. Put unzipped drivers here.", "Open", () =>
            {
                try { Directory.CreateDirectory(OfflineKit.DriversDir); Util.Open(OfflineKit.DriversDir); } catch (Exception ex) { SetStatus(L.F("Can't open it: {0}", ex.Message)); }
                return Task.FromResult(0);
            }, null, false));
            cards.Controls.Add(Card("Optional driver updates", "Drivers Windows Update offers but doesn't install by itself. Useful when a device is missing a driver.", "Open", () => { Util.Open("ms-settings:windowsupdate-optionalupdates"); return Task.FromResult(0); }, null, false));
            cards.Controls.Add(Card("Device Manager", "Every device and its driver. Right-click a device to update, roll back or uninstall its driver.", "Open", () => { Util.Open("devmgmt.msc"); return Task.FromResult(0); }, null, false));
            Ui.EvenCards(cards);
            tabs.Add("Driver tools", cards, true);

            tabs.Changed += i =>
            {
                if (Busy) return;
                if (i == 2 && wu == null) { var t = Run("Asking Windows Update (can take a minute)…", LoadWu); }
                if (i == 3 && hist == null) { var t = Run("Reading Windows Update's history…", LoadHist); }
                if (i == 4 && pkgs == null) { var t = Run("Reading the driver store…", LoadPkgs); }
                if (i == 5 && rts == null) { var t = Run("Checking runtimes…", LoadRt); }
            };
        }

        public override void ShowTab(int i) { tabs.Select(i); }

        Control Card(string title, string desc, string button, Func<Task> work, string busy, bool admin)
        {
            var p = new Panel { Width = Ui.S(330), Height = Ui.S(140), BackColor = Theme.Panel, Margin = new Padding(0, 0, Ui.S(12), Ui.S(12)) };
            var name = Ui.Lbl(title, Theme.Bold, Theme.Text); name.Location = new Point(Ui.S(14), Ui.S(10));
            var d = new Label { UseMnemonic = false, Text = L.T(desc), Font = Theme.Base, ForeColor = Theme.Muted, Location = new Point(Ui.S(14), Ui.S(34)), Size = new Size(Ui.S(302), Ui.S(58)), BackColor = Color.Transparent };
            int grow = Ui.Extra(d.Text, d.Font, d.Width, d.Height);   // long texts (and Spanish) get the room they need
            d.Height += grow; p.Height += grow;
            Button b;
            if (busy != null) b = Act(p, button, work, true, busy);
            else { b = Ui.Btn(button, async (s, e) => await work()); p.Controls.Add(b); }
            b.Location = new Point(Ui.S(14), Ui.S(96) + grow); b.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            if (admin && !Util.IsAdmin) { var a = Ui.Lbl("needs administrator", Theme.Base, Theme.Warn); a.Location = new Point(Ui.S(130), Ui.S(104) + grow); a.Anchor = AnchorStyles.Left | AnchorStyles.Bottom; p.Controls.Add(a); }
            p.Controls.Add(name); p.Controls.Add(d);
            Finder.Name(p, title, desc);
            return p;
        }

        protected override void OnFirstShow()
        {
            var st = Main.State;
            if (st.Wu != null) { wu = st.Wu; FillWu(); }
            if (st.Packages != null) { pkgs = st.Packages; FillPkgs(); }
            if (st.Runtimes != null) { rts = st.Runtimes; FillRt(); }
            if (st.Keys != null && st.Devices != null && st.Drivers != null)
            {
                drivers = st.Drivers; FillMain(st.Keys, st.Devices); FillAll();
            }
            else { var t = Run("Checking devices and drivers…", LoadMain); }
        }

        async Task LoadMain()
        {
            List<KeyComponent> keys = null; List<DeviceIssue> dev = null;
            await Task.Run(() =>
            {
                dev = Drivers.ProblemDevices();
                drivers = Drivers.InstalledDrivers();
                keys = Drivers.KeyComponents(drivers);
            });
            Main.State.Devices = dev; Main.State.Drivers = drivers; Main.State.Keys = keys;
            FillMain(keys, dev);
            FillAll();
           
            int bad = dev.Count(d => d.Sev == Sev.Bad);
            SetStatus(NoList ? Util.NoWmiText : bad == 0 ? "No missing or broken drivers. Double-click a component to open its driver page." : L.F("{0} a driver — see the bottom list.", Util.Plural(bad, "device needs", "devices need")));
        }

        bool NoList { get { return drivers == null || drivers.Count == 0; } }   // Windows itself brings hundreds

        void FillMain(List<KeyComponent> keys, List<DeviceIssue> dev)
        {
            gKeys.Rows.Clear();
            foreach (var k in keys)
            {
                int i = gKeys.Rows.Add("●", k.Kind, k.Name, k.Version, k.Date.HasValue ? (object)k.Date.Value : null, k.Advice);
                gKeys.Rows[i].Tag = k;
                gKeys.Rows[i].Cells[0].Style.ForeColor = Theme.For(k.Sev);
                gKeys.Rows[i].Cells[0].Style.SelectionForeColor = Theme.For(k.Sev);
            }
            gDev.Rows.Clear();
            foreach (var d in dev)
            {
                int i = gDev.Rows.Add(d.Name, d.Class, d.Problem, d.HardwareId);
                gDev.Rows[i].Tag = d;
                gDev.Rows[i].Cells[2].Style.ForeColor = Theme.For(d.Sev);
            }
            Ui.Empty(gDev, NoList ? Util.NoWmiText : "Every device has a working driver.", !NoList);
        }

        void FillAll()
        {
            if (drivers == null) return;
            gAll.Rows.Clear();
            foreach (var d in drivers.Where(d => showMs.Checked || !d.Microsoft))
            {
                int i = gAll.Rows.Add(d.Device, d.Class, d.Provider, d.Version, d.Date.HasValue ? (object)d.Date.Value : null, d.Note);
                gAll.Rows[i].Tag = d;
                if (d.Note.StartsWith("Over")) gAll.Rows[i].Cells[5].Style.ForeColor = Theme.Warn;
                else if (d.Note.StartsWith("Placeholder")) gAll.Rows[i].Cells[5].Style.ForeColor = Theme.Muted;
            }
        }

        // ---- Windows Update ----

        async Task LoadWu()
        {
            if (!await Task.Run(() => Net.Online()))
            {
                SetStatus(L.F("{0}. Windows Update needs internet. To add drivers offline, use Overview → Install drivers from a folder.", Net.NoInternet));
                return;
            }
            wu = await Task.Run(() => Drivers.WindowsUpdates());
            Main.State.Wu = wu;
            FillWu();
            SetStatus(wu.Count == 0 ? "Windows Update has nothing waiting." : L.F("{0} waiting ({1} drivers).", Util.Plural(wu.Count, "update is", "updates are"), wu.Count(w => w.IsDriver)));
        }

        void FillWu()
        {
            gWu.Rows.Clear();
            foreach (var w in wu.OrderByDescending(w => w.IsDriver))
            {
                int i = gWu.Rows.Add(true, w.Title, w.IsDriver ? "Driver" : "Windows", w.Detail, w.SizeMB.ToString());
                gWu.Rows[i].Tag = w;
            }
            Ui.Empty(gWu, "Nothing waiting: Windows and its drivers are up to date.");
        }

        async Task InstallWu()
        {
            gWu.EndEdit();
            var sel = Ui.Checked<WuUpdate>(gWu, 0);
            if (sel.Count == 0) { SetStatus("Nothing is ticked."); return; }
            if (!Util.IsAdmin) { Tell("Installing updates needs administrator rights. Use \"Restart as administrator\" at the bottom left."); return; }
            if (!Ask(L.F("Download and install {0}?\n\nThis can take a while. Keep the PC on.", Util.Plural(sel.Count, "update", "updates")))) return;
            string script = Drivers.InstallScript(sel);
            int code = await Task.Run(() => Util.RunStream(Util.PowerShellExe, Util.PsArgs(script), new UTF8Encoding(false), (l, p) => cWu.Line(l, p), CancellationToken.None));
            Util.Log("Windows Update install of " + sel.Count + " updates -> exit " + code);
            await LoadWu();
        }

        // ---- Update history ----

        async Task LoadHist()
        {
            hist = await Task.Run(() => WinUpdate.History());
            FillHist();
            int failed = hist.Count(h => h.Failed && h.Date > DateTime.Now.AddDays(-30) && !hist.Any(o => o.Title == h.Title && o.Date > h.Date && !o.Failed));
            SetStatus(hist.Count == 0 ? "Windows Update's history is empty." :
                failed > 0 ? L.F("{0} in the last 30 days and didn't succeed later.", Util.Plural(failed, "update failed", "updates failed")) :
                L.F(Settings.Simple ? "{0} in the history." : "{0} in the history. Select one and press Uninstall if it caused a problem.", Util.Plural(hist.Count, "update", "updates")));
        }

        void FillHist()
        {
            var until = WinUpdate.PausedUntil();
            pauseNote.Text = until.HasValue ? L.F("Windows updates are paused until {0}.", Security.Date(until.Value)) : L.T("Windows updates aren't paused. Pausing is for when a new update causes a problem; Windows allows up to 5 weeks.");
            pauseNote.ForeColor = until.HasValue ? Theme.Warn : Theme.Muted;
            if (hist == null) return;
            gHist.Rows.Clear();
            foreach (var h in hist.Where(h => showDefender.Checked || h.Kind != "Defender"))
            {
                int i = gHist.Rows.Add(h.Date, h.Title, h.Kb, h.Kind, h.Result);
                var r = gHist.Rows[i];
                r.Tag = h;
                if (h.Failed || h.Result == "Removal failed") r.Cells[4].Style.ForeColor = Theme.Bad;
                else if (h.Removal) r.DefaultCellStyle.ForeColor = Theme.Muted;
            }
            Ui.Empty(gHist, "Nothing here yet.", false);
        }

        async Task UninstallUpdate()
        {
            var h = Ui.One<WuHistoryEntry>(gHist);
            if (h == null) { SetStatus("Select an update in the list first."); return; }
            if (!Util.IsAdmin) { Tell("Removing updates needs administrator rights. Use \"Restart as administrator\" at the bottom left."); return; }
            if (h.Removal || h.Failed) { SetStatus("That update isn't installed."); return; }
            if (h.Kb.Length == 0 || h.Kind == "Defender" || h.Kind == "Driver")
            {
                Tell(h.Kind == "Driver" ? "Driver updates are rolled back in Device Manager: right-click the device → Properties → Driver → Roll Back Driver." : "This update can't be removed here. Settings → Windows Update → Update history lists what Windows lets you remove.");
                return;
            }
            if (!Ask(L.F("Uninstall {0}?\n\n{1}\n\nOnly do this if the update caused a problem. Windows installs it again later unless you pause updates, so pause them afterwards.", h.Kb, h.Title))) return;
            var r = await Task.Run(() => WinUpdate.Uninstall(h.Kb));
            if (r.Ok) PCTuner.History.Add("Windows Update", L.F("Uninstalled {0}", h.Kb), h.Title, "", "", "Windows Update installs it again; or install it from Microsoft Update Catalog.");
            if (r.UseSettings) Util.Open("ms-settings:windowsupdate-history");
            Tell(r.Message);
            await LoadHist();
        }

        async Task PauseUpdates()
        {
            if (!Util.IsAdmin) { Tell("Pausing updates needs administrator rights. Use \"Restart as administrator\" at the bottom left."); return; }
            int days = new[] { 7, 14, 35 }[Math.Max(0, pauseFor.SelectedIndex)];
            string err = await Task.Run(() => WinUpdate.Pause(days));
            FillHist();
            SetStatus(err ?? L.F("Paused. Windows won't install updates until {0}. Undo is in History.", Security.Date(DateTime.Now.AddDays(days))));
        }

        async Task ResumeUpdates()
        {
            if (!Util.IsAdmin) { Tell("Resuming updates needs administrator rights. Use \"Restart as administrator\" at the bottom left."); return; }
            if (!WinUpdate.PausedUntil().HasValue) { SetStatus("Windows updates aren't paused."); return; }
            string err = await Task.Run(() => WinUpdate.Resume());
            FillHist();
            SetStatus(err ?? L.T("Resumed. Windows Update checks again on its own; Check Windows Update looks now."));
        }

        // ---- Driver store ----

        async Task LoadPkgs()
        {
            if (drivers == null) drivers = await Task.Run(() => Drivers.InstalledDrivers());
            var d = drivers;
            pkgs = await Task.Run(() => Drivers.DriverStore(d, CancellationToken.None));
            Main.State.Packages = pkgs;
            FillPkgs();
            var old = pkgs.Where(p => p.Old).ToList();
            SetStatus(pkgs.Count == 0 ? L.T("Windows didn't give the list of driver packages.") : old.Count == 0 ? L.F("No old driver versions found ({0} driver packages).", pkgs.Count) : L.F("{0} can go, freeing about {1}.", Util.Plural(old.Count, "old driver version", "old driver versions"), Util.Size(old.Where(p => p.Bytes > 0).Sum(p => p.Bytes))));
        }

        void FillPkgs()
        {
            gPkg.Rows.Clear();
            foreach (var p in pkgs)
            {
                string status = p.Old ? "Old version — not used" : p.InUse ? "In use" : "Kept (only/newest version)";
                int i = gPkg.Rows.Add(p.Old, p.Original, p.Provider, p.Class, p.Version, p.Date.HasValue ? (object)p.Date.Value : null, new Sz(p.Bytes), p.Published, status);
                var r = gPkg.Rows[i];
                r.Tag = p;
                if (p.InUse) { r.Cells[0].ReadOnly = true; r.DefaultCellStyle.ForeColor = Theme.Muted; }
                else if (p.Old) r.Cells[8].Style.ForeColor = Theme.Warn;
            }
        }

        async Task RemovePkgs()
        {
            gPkg.EndEdit();
            var sel = Ui.Checked<DriverPackage>(gPkg, 0).Where(p => !p.InUse && Drivers.ValidOem(p.Published)).ToList();
            if (sel.Count == 0) { SetStatus("Nothing is ticked."); return; }
            if (!Util.IsAdmin) { Tell("Removing drivers needs administrator rights. Use \"Restart as administrator\" at the bottom left."); return; }
            var notOld = sel.Where(p => !p.Old).ToList();
            if (!Ask(L.F("Remove {0} from the driver store?", Util.Plural(sel.Count, "driver package", "driver packages")) +
                     (notOld.Count > 0 ? "\n\n" + L.F("Careful: {0} of them are not older copies — only remove those if you know the device is gone for good.", notOld.Count) : "") +
                     "\n\n" + L.T("Windows refuses to remove any driver that is still in use."))) return;
            if (!await RestorePointFirst()) return;
            SetStatus("Removing driver packages…");
            foreach (var p in sel)
            {
                var pp = p;
                var r = await Task.Run(() => Util.Run(Util.Sys("pnputil.exe"), "/delete-driver " + pp.Published, 120000));
                cPkg.Line(p.Published + " (" + p.Original + " " + p.Version + "): " + (r.Code == 0 ? "removed" : L.F("kept — {0}", (r.Out + r.Err).Trim().Split('\n').Last().Trim())));
                Util.Log("pnputil /delete-driver " + p.Published + " -> " + r.Code);
            }
            History.Add("Drivers", L.F("Removed {0}", Util.Plural(sel.Count, "old driver package", "old driver packages")), string.Join(", ", sel.Select(p => p.Original + " " + p.Version).Take(8)), "", "", "Old versions aren't used; Windows Update or the maker's installer brings drivers back if ever needed.");
            await LoadPkgs();
        }

        // ---- Runtimes ----

        async Task LoadRt()
        {
            var progs = Main.State.Programs;
            rts = await Task.Run(() => Drivers.Runtimes(progs));
            Main.State.Runtimes = rts;
            FillRt();
            int miss = rts.Count(r => !r.Installed);
            SetStatus(miss == 0 ? "Everything is installed." : L.F("{0} installed. The important ones are ticked.", Util.Plural(miss, "component isn't", "components aren't")));
        }

        void FillRt()
        {
            gRt.Rows.Clear();
            foreach (var r in rts.OrderBy(r => r.Installed).ThenByDescending(r => r.Important))
            {
                string saved = OfflineKit.Saved(r) != null ? "Saved ✓" : OfflineKit.CanSave(r) ? "—" : "Needs Windows files";
                int i = gRt.Rows.Add(!r.Installed && r.Important, r.Name, r.Installed ? "Installed" : (r.Important ? "MISSING" : "Not installed"), r.Detail ?? "", saved, L.T(r.Why) + (r.Important ? "" : L.T(" (optional)")));
                var row = gRt.Rows[i];
                row.Tag = r;
                row.Cells[2].Style.ForeColor = r.Installed ? Theme.Good : r.Important ? Theme.Bad : Theme.Warn;
                row.Cells[4].Style.ForeColor = saved.StartsWith("Saved") ? Theme.Good : Theme.Muted;
                if (r.Installed) { row.Cells[0].ReadOnly = true; row.Cells[0].Value = false; }
            }
        }

        async Task InstallRt()
        {
            gRt.EndEdit();
            var sel = Ui.Checked<RuntimeComponent>(gRt, 0).Where(r => !r.Installed).ToList();
            if (sel.Count == 0) { SetStatus("Nothing is ticked."); return; }
            if (!Util.IsAdmin) { Tell("Installing needs administrator rights. Use \"Restart as administrator\" at the bottom left."); return; }
            bool online = await Task.Run(() => Net.Online());
            bool hasWinget = online && await Task.Run(() => OfflineKit.HasWinget);
            if (!Ask(L.F("Install {0}?", string.Join(", ", sel.Select(r => r.Name))) + "\n\n" +
                     L.T(online ? "They come from Microsoft: downloaded now, or from the saved Offline folder." : "They come from Microsoft. There's no internet, so only the copies saved in the Offline folder can be used."))) return;
            int ok = 0;
            Action<string, bool> line = (l, p) => cRt.Line(l, p);
            foreach (var r in sel)
            {
                var rr = r;
                cRt.Line("── " + r.Name);
                SetStatus(L.F("Installing {0}…", r.Name));
                string saved = OfflineKit.Saved(r);
                int code;
                if (r.Special == "netfx3")
                {
                    if (online) code = await Task.Run(() => Util.RunStream(Util.Sys("dism.exe"), "/Online /Enable-Feature /FeatureName:NetFx3 /All /NoRestart", null, line, CancellationToken.None));
                    else if (saved != null) code = await Task.Run(() => OfflineKit.Install(rr, saved, line, CancellationToken.None));
                    else { cRt.Line(L.F("✗ Skipped: .NET 3.5 needs internet, or its files from a Windows ISO (sources\\sxs) copied to {0}", OfflineKit.NetFx3Dir)); continue; }
                }
                else if (saved != null && (!online || !hasWinget || r.Special == "directx"))
                    code = await Task.Run(() => OfflineKit.Install(rr, saved, line, CancellationToken.None));
                else if (!online)
                {
                    cRt.Line("✗ Skipped: no internet and no saved installer. On a PC with internet, press \"Save installers for offline use\" with this program on the flash drive.");
                    continue;
                }
                else if (r.Special == "directx")
                {
                    // winget's DirectX package is the app-only version; the full runtime comes straight from Microsoft.
                    string tmp = Path.Combine(Path.GetTempPath(), "CantosPCTuner-download");
                    code = await Task.Run(() => OfflineKit.Save(rr, line, CancellationToken.None, tmp));
                    saved = OfflineKit.Saved(rr, tmp);
                    if (code == 0 && saved != null) code = await Task.Run(() => OfflineKit.Install(rr, saved, line, CancellationToken.None));
                    try { Directory.Delete(tmp, true); } catch { }
                }
                else if (hasWinget)
                {
                    var id = r.WingetId;
                    code = await Task.Run(() => Util.RunStream("winget.exe", Winget.InstallArgs(id), new UTF8Encoding(false), line, CancellationToken.None));
                }
                else
                {
                    cRt.Line("✗ Skipped: winget isn't on this PC (install \"App Installer\" from the Microsoft Store), and there's no saved installer.");
                    continue;
                }
                bool good = OfflineKit.Success(code);
                if (good) ok++;
                cRt.Line(good ? L.T(code == 3010 || code == 1641 ? "✓ Done (restart to finish)" : "✓ Done") : L.F("✗ Finished with code {0}", code));
                Util.Log("Install " + r.Name + " -> " + code);
                if (good) History.Add("Drivers", L.F("Installed {0}", r.Name), saved != null ? "From the Offline folder" : "From Microsoft", "", "", "Uninstall it in Programs if you don't want it.");
            }
            await LoadRt();
            SetStatus(L.F("Installed {0} of {1}.", ok, sel.Count) + (ok < sel.Count ? " " + L.T("See the log below for the others.") : ""));
        }

        async Task SaveRt()
        {
            if (rts == null) await LoadRt();
            var list = rts.Where(OfflineKit.CanSave).ToList();
            if (!await Task.Run(() => Net.Online())) { Tell(L.F("{0}. Saving installers needs internet. Do this on a PC that's online, with Cantos PC Tuner on the flash drive.", Net.NoInternet)); return; }
            if (!await Task.Run(() => OfflineKit.HasWinget)) { Tell("winget isn't on this PC, so the installers can't be downloaded here. Install \"App Installer\" from the Microsoft Store, or use another PC."); return; }
            string err = await Task.Run(() => OfflineKit.CheckWritable());
            if (err != null) { Tell(L.F("Can't save next to the program:\n{0}\n\n{1}\n\nCopy Cantos PC Tuner to a flash drive or a folder you own and run it from there.", OfflineKit.RuntimesDir, err)); return; }
            if (!Ask(L.F("Save all {0} runtime installers (about 500 MB) to\n{1} ?\n\nThey're the official Microsoft installers. Afterwards, Install ticked works on any PC without internet when Cantos PC Tuner runs from this folder or flash drive.\n\n.NET 3.5 can't be downloaded. Copy the sources\\sxs folder of a Windows ISO into {2} for that one.",
                         list.Count, OfflineKit.RuntimesDir, OfflineKit.NetFx3Dir))) return;
            int ok = 0, n = 0;
            Action<string, bool> line = (l, p) => cRt.Line(l, p);
            foreach (var r in list)
            {
                n++;
                var rr = r;
                SetStatus(L.F("Saving {0} ({1} of {2})…", r.Name, n, list.Count));
                cRt.Line("── " + r.Name);
                int code = await Task.Run(() => OfflineKit.Save(rr, line, CancellationToken.None));
                cRt.Line(code == 0 ? "✓ Saved" : L.F("✗ Couldn't save (code {0})", code));
                if (code == 0) ok++;
            }
            Util.Log("Saved " + ok + " of " + list.Count + " offline installers to " + OfflineKit.RuntimesDir);
            FillRt();
            SetStatus(L.F("Saved {0} of {1} installers to {2}.", ok, list.Count, OfflineKit.RuntimesDir));
        }

        // ---- Drivers to and from a folder (works without internet) ----

        string PickFolder(string description, string start)
        {
            using (var dlg = new FolderBrowserDialog { Description = L.T(description), ShowNewFolderButton = true })
            {
                try { Directory.CreateDirectory(start); dlg.SelectedPath = start; } catch { dlg.SelectedPath = OfflineKit.ExeDir; }
                return dlg.ShowDialog(FindForm()) == DialogResult.OK ? dlg.SelectedPath : null;
            }
        }

        static string PnpSummary(ProcResult r)
        {
            var lines = (r.Out + "\n" + r.Err).Replace("\r", "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            var sum = lines.Where(l => Regex.IsMatch(l, @"^(Total|Added|Exported|Installed|Failed|Driver package|Driver packages)\b", RegexOptions.IgnoreCase) && l.Contains(":")).ToList();
            return sum.Count > 0 ? string.Join("\n", sum) : string.Join("\n", lines.Skip(Math.Max(0, lines.Count - 6)));
        }

        async Task AddDrivers()
        {
            if (!Util.IsAdmin) { Tell("Installing drivers needs administrator rights. Use \"Restart as administrator\" at the bottom left."); return; }
            string dir = PickFolder("Pick the folder with the drivers (.inf files). Sub-folders are searched too — for example a driver backup, or a maker's driver unzipped onto the flash drive.", OfflineKit.DriversDir);
            if (dir == null) return;
            int infs = await Task.Run(() => { try { return Directory.GetFiles(dir, "*.inf", SearchOption.AllDirectories).Length; } catch { return 0; } });
            if (infs == 0) { Tell(L.F("There are no driver files (.inf) in\n{0}\n\nIf the maker's driver is a .zip, unzip it first. If it's an .exe installer, just run it.", dir)); return; }
            if (!Ask(L.F("Add the {0} in\n{1}\nto Windows?\n\nWindows only installs a driver on a device it fits, and only if it's newer or better than the current one.", Util.Plural(infs, "driver", "drivers"), dir))) return;
            if (!await RestorePointFirst()) return;
            SetStatus("Adding drivers…");
            var r = await Task.Run(() => Util.Run(Util.Sys("pnputil.exe"), "/add-driver \""+ Path.Combine(dir, "*.inf") + "\" /subdirs /install", 1800000));
            History.Add("Drivers", "Added drivers from a folder", L.F("{0} (code {1})", dir, r.Code), "", "", "Roll a driver back in Device Manager → the device → Driver → Roll Back Driver.");
            await LoadMain();
            using (var d = new TextDialog("Install drivers from a folder", L.F("Folder: {0}", dir) + "\n\n" + PnpSummary(r) + "\n\n" +
                   (r.Code == 3010 ? L.T("Restart the PC to finish.") + "\n\n" : "") + L.T("Full output:") + "\n" + (r.Out + r.Err).Trim()))
                d.ShowDialog(FindForm());
        }

        async Task BackupDrivers()
        {
            if (!Util.IsAdmin) { Tell("Backing up drivers needs administrator rights. Use \"Restart as administrator\" at the bottom left."); return; }
            string dir = PickFolder("Pick where to save this PC's drivers (for example the flash drive). A folder named after this PC and today's date is made inside it.", OfflineKit.DriversDir);
            if (dir == null) return;
            string target = Path.Combine(dir, Environment.MachineName + " " + DateTime.Now.ToString("yyyy-MM-dd HHmm"));
            Directory.CreateDirectory(target);
            var r = await Task.Run(() => Util.Run(Util.Sys("pnputil.exe"), "/export-driver * \"" + target + "\"", 1800000));
            History.Add("Drivers", "Backed up drivers", L.F("{0} (code {1})", target, r.Code), "", "", "A backup changes nothing on the PC.");
            long size = await Task.Run(() => Fs.DirSize(target, CancellationToken.None));
            SetStatus(L.F("Saved drivers to {0} ({1}).", target, Util.Size(size)));
            using (var d = new TextDialog("Back up drivers", L.F("Saved to: {0}  ({1})", target, Util.Size(size)) + "\n\n" + PnpSummary(r) + "\n\n" +
                   L.T("To put them back (for example after resetting Windows, or on the same model of PC), use Install drivers from a folder and pick this folder.") + "\n\n" + L.T("Full output:") + "\n" + (r.Out + r.Err).Trim()))
                d.ShowDialog(FindForm());
        }
    }
}
