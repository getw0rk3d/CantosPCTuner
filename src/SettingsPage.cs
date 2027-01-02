using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // Settings → saved per PC (Settings.cs). Every change is saved straight away.
    class SettingsPage : Page
    {
        readonly TabStrip tabs; readonly List<FlowLayoutPanel> flows = new List<FlowLayoutPanel>(); FlowLayoutPanel flow;   // flow: the tab the next sections go on
        readonly List<Label> wraps = new List<Label>();
        CheckBox trayOn, trayStart; ComboBox darks, lights, accents, size;
        readonly CheckBox weeklyOn, watchOn, alertNet, alertDrive, alertParts, wClean, wBackup, wApps, wCheck, restoreFirst, remember, checkUpdates, simple, details;
        readonly ComboBox day, hour;
        readonly Label weeklyNote, weeklyLast, themeNote;
        readonly RadioButton tAuto, tLight, tDark, lAuto, lEn, lEs;
        readonly List<RadioButton> engines = new List<RadioButton>();
        readonly Button restartBtn, putIn, takeOut; readonly Label insNote;
        bool loading;

        public SettingsPage() : base("Settings", "How Cantos PC Tuner works on this PC. Changes are saved straight away.")
        {
            tabs = new TabStrip(Body);
            foreach (string name in new[] { "Look", "Automatic", "Safety and choices", "This program" })
            {
                var f = new FlowLayoutPanel { AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Theme.Bg }; Ui.DarkScroll(f);
                flows.Add(f); tabs.Add(name, f); f.Resize += (s, e) => Relayout();
            }
            tabs.BringToFront(); foreach (var f in flows) f.BringToFront();   // the row of tabs stands above them

            // ---- Weekly maintenance ----
            flow = flows[1];
            var w = Section("Weekly maintenance", "Runs on its own once a week, as a Windows scheduled task. If the PC is off then, it runs the next time it's on. Every run is listed in History.");
            weeklyOn = Check(w, "Run weekly maintenance", null);
            var when = Row(w);
            when.Controls.Add(Word("Every"));
            day = Ui.Combo(140);
            foreach (DayOfWeek d in Enum.GetValues(typeof(DayOfWeek))) day.Items.Add(L.Day(d));
            when.Controls.Add(day);
            when.Controls.Add(Word("at"));
            hour = Ui.Combo(120);
            for (int h = 0; h < 24; h++) hour.Items.Add(DateTime.Today.AddHours(h).ToString("t", L.Culture));
            when.Controls.Add(hour);
            var what = Ui.Lbl("What it does", Theme.Bold, Theme.Text);
            what.Margin = new Padding(0, Ui.S(12), 0, 0);
            w.Controls.Add(what);
            wClean = Check(w, "Clean junk", "What's ticked on the Cleaner page. It never empties the Recycle Bin.");
            wBackup = Check(w, "Back up my files", "Copies what's new or changed to the drive you used last in Repair → Back up my files, when it's connected.");
            wApps = Check(w, "Update apps", "Through winget, like Programs → App updates. Apps that are open may not update. Makes a restore point first if that's on under Safety.");
            wCheck = Check(w, "Check the PC's health", "Runs the full scan. A Windows notification appears only when something needs you: a serious problem, or the health score dropping by 10 or more.");
            weeklyNote = Wrap("", Theme.Base, Theme.Text, 12, 0);
            weeklyLast = Wrap("", Theme.Base, Theme.Muted, 2, 0);
            w.Controls.Add(weeklyNote); w.Controls.Add(weeklyLast);

            weeklyOn.CheckedChanged += async (s, e) => { if (!loading) await Run(weeklyOn.Checked ? "Turning on weekly maintenance…" : "Turning off weekly maintenance…", SetWeekly); };
            day.SelectedIndexChanged += async (s, e) => { if (!loading) { Settings.WeeklyDay = (DayOfWeek)day.SelectedIndex; await Reschedule(); } };
            hour.SelectedIndexChanged += async (s, e) => { if (!loading) { Settings.WeeklyHour = hour.SelectedIndex; await Reschedule(); } };
            wClean.CheckedChanged += (s, e) => { if (!loading) { Settings.WeeklyClean = wClean.Checked; Saved(); } };
            wBackup.CheckedChanged += (s, e) =>
            {
                if (loading) return;
                Settings.WeeklyBackup = wBackup.Checked; Saved();
                if (wBackup.Checked && Settings.Get("backupId") == null) SetStatus("Saved. Make the first backup yourself in Repair → Back up my files, so it knows what to copy and where.");
            };
            wApps.CheckedChanged += (s, e) => { if (!loading) { Settings.WeeklyApps = wApps.Checked; Saved(); } };
            wCheck.CheckedChanged += (s, e) => { if (!loading) { Settings.WeeklyCheck = wCheck.Checked; Saved(); } };
            Guard(weeklyOn); Guard(day); Guard(hour);

            // ---- Alerts ----
            var sw = Section("Alerts", "A Windows notification when something happens, also while this program is closed. All of them are off unless you turn them on.");
            watchOn = Check(sw, "Tell me when a program adds itself to start-up",
                "Looks once, a minute after you sign in, and closes again: nothing keeps running. You get a Windows notification when a program was added, or when one you turned off is back on.");
            watchOn.CheckedChanged += async (s, e) => { if (!loading) await Run(watchOn.Checked ? "Turning on the start-up watch…" : "Turning off the start-up watch…", SetWatch); };
            Guard(watchOn);
            alertNet = Check(sw, "Tell me when a new device joins my home network",
                "Looks once an hour, for about 20 seconds, and closes again. It works in networks you opened in Repair → Who's on my network before, and nowhere else.");
            alertDrive = Check(sw, "Tell me when a drive is almost full",
                "Looks once an hour, and says it once a week at most. The Windows drive counts as almost full when less than a tenth of it is free, or less than 10 GB.");
            alertNet.CheckedChanged += async (s, e) => { if (!loading) await Run("Saving…", () => SetAlert(alertNet, "network")); };
            alertDrive.CheckedChanged += async (s, e) => { if (!loading) await Run("Saving…", () => SetAlert(alertDrive, "drives")); };
            alertParts = Check(sw, "Tell me when there's a better part for this PC",
                "Looks once a day whether the parts list on GitHub has something new. You're told when a new part fits this PC and is worth it, or when a part on your shopping list got at least a tenth cheaper. Nothing about this PC is sent.");
            alertParts.CheckedChanged += async (s, e) => { if (!loading) await Run("Saving…", () => SetAlert(alertParts, "parts")); };
            Guard(alertNet); Guard(alertDrive); Guard(alertParts);

            // ---- Icon by the clock ----
            var st = Section("Icon by the clock", null);
            trayOn = Check(st, "Show an icon by the clock", "Right-click it to clean, to see the live numbers, to close background apps before a game or to turn the PC off later. Game boost then also works while this window is closed. It uses about 40 MB of memory.");
            trayStart = Check(st, "Also when Windows starts", "Otherwise it's there after you open Cantos PC Tuner, until you restart.");
            foreach (var c in new[] { trayOn, trayStart }) c.CheckedChanged += (s, e) =>
            {
                if (loading) return; string err = Tray.Set(trayOn.Checked, trayStart.Checked); loading = true; trayStart.Enabled = trayOn.Checked; if (!trayOn.Checked) trayStart.Checked = false; loading = false; SetStatus(err ?? L.T("Saved."));
            };

            // ---- Look ----
            flow = flows[0];
            var look = Section("Look", null);
            var themes = Row(look);
            tAuto = Radio(themes, Theme.WindowsLight() ? "Follow Windows (light now)" : "Follow Windows (dark now)");
            tLight = Radio(themes, "Light");
            tDark = Radio(themes, "Dark");
            var shades = Row(look); Action<string, ComboBox, string[], string[], string> pick = (word, c, keys, names, key) =>
            {
                var lab = Ui.Lbl(word, Theme.Base, Theme.Text); lab.Margin = new Padding(0, Ui.S(8), Ui.S(8), 0); shades.Controls.Add(lab); foreach (var n in names) c.Items.Add(L.T(n)); c.Margin = new Padding(0, Ui.S(2), Ui.S(18), 0); c.AccessibleName = L.T(word); shades.Controls.Add(c);
                c.SelectedIndexChanged += (s, e) => { if (loading) return; Settings.Set(key, keys[c.SelectedIndex]); ThemeNote(); SetStatus("Saved."); };
            };
            pick("Dark look", darks = Ui.Combo(190), Theme.DarkStyles, new[] { "Standard", "Black (for OLED screens)", "Midnight blue", "Forest", "Plum" }, "styleDark"); pick("Light look", lights = Ui.Combo(130), Theme.LightStyles, new[] { "Standard", "Paper", "Mist" }, "styleLight"); pick("Buttons and marks", accents = Ui.Combo(120), Theme.Accents, new[] { "Blue", "Teal", "Green", "Purple", "Pink", "Orange", "Red" }, "accent");
            var sizes = Row(look); var sl = Ui.Lbl("Text size", Theme.Base, Theme.Text); sl.Margin = new Padding(0, Ui.S(8), Ui.S(8), 0); sizes.Controls.Add(sl); size = Ui.Combo(260); foreach (int n in Dpi.Sizes) size.Items.Add(n == 0 ? L.F("Same as Windows ({0} now)", LiveDialog.Percent(Dpi.WindowsSize())) : LiveDialog.Percent(n)); size.AccessibleName = L.T("Text size"); size.Margin = new Padding(0, Ui.S(2), Ui.S(18), 0); sizes.Controls.Add(size);
            Ui.TipOn(size, L.T("Makes the text and everything around it bigger, as far as it fits on this screen.")); size.SelectedIndexChanged += (s, e) => { if (loading) return; Settings.SetInt("textSize", Dpi.Sizes[size.SelectedIndex]); ThemeNote(); SetStatus("Saved."); };
            var lang = Ui.Lbl("Language", Theme.Bold, Theme.Text);
            lang.Margin = new Padding(0, Ui.S(12), 0, 0);
            look.Controls.Add(lang);
            var langs = Row(look);
            lAuto = Radio(langs, L.WindowsSpanish ? "Same as Windows (Spanish now)" : "Same as Windows (English now)");
            lEn = Radio(langs, ""); lEn.Text = "English";      // each language in its own words
            lEs = Radio(langs, ""); lEs.Text = "Español";
            foreach (var r in new[] { lAuto, lEn, lEs }) r.CheckedChanged += (s, e) => { var rb = (RadioButton)s; if (!loading && rb.Checked) SetLanguage(); };
            simple = Check(look, "Simple mode",
                "Shows a few big buttons on the Overview and the main pages in the sidebar, and hides the tools that change Windows deeply: Force remove, background services, scheduled tasks, the right-click menu editor, uninstalling or pausing Windows updates, Driver tools, Unlock & delete, and the network, DNS and update clean-up repairs. Everything else stays. Changes at once.");
            simple.CheckedChanged += (s, e) =>
            {
                if (loading) return;
                Settings.Simple = simple.Checked;
                Main.SimpleChanged();
                SetStatus(simple.Checked ? "Saved. Simple mode is on: advanced tools are hidden." : "Saved. All tools are shown.");
            };
            details = Check(look, "Details panel beside lists",
                "Shows everything about the selected row: the full name and path, what each column means, what the file says about itself, and buttons to search for it online or open its folder. It steps aside when the window is too narrow.");
            details.CheckedChanged += (s, e) =>
            {
                if (loading) return;
                Settings.Details = details.Checked;
                DetailsPane.ApplyAll();
                SetStatus(details.Checked ? "Saved. The details panel shows beside lists." : "Saved. Lists use the full width.");
            };
            themeNote = Wrap("", Theme.Base, Theme.Muted, 4, 0);
            look.Controls.Add(themeNote);
            restartBtn = Ui.Btn("Restart Cantos PC Tuner now", (s, e) => Main.Restart());
            restartBtn.Margin = new Padding(0, Ui.S(8), 0, 0);
            restartBtn.Visible = false;
            look.Controls.Add(restartBtn);
            foreach (var r in new[] { tAuto, tLight, tDark }) r.CheckedChanged += (s, e) => { var rb = (RadioButton)s; if (!loading && rb.Checked) SetTheme(); };

            // ---- Safety ----
            flow = flows[2];
            var safe = Section("Safety", null);
            restoreFirst = Check(safe, "Make a restore point before big changes",
                L.T("Before uninstalling programs, removing Windows apps or old drivers, installing drivers from a folder, applying tidy-ups, resetting the network and weekly app updates. Changes in a row share one restore point (a new one at most every 30 minutes). It can take a minute.") +
                (Util.IsAdmin ? "" : " " + L.T("It only works when Cantos PC Tuner runs as administrator.")));
            restoreFirst.CheckedChanged += (s, e) => { if (!loading) { Settings.RestorePointFirst = restoreFirst.Checked; Saved(); } };

            // ---- Your choices ----
            var ch = Section("Your choices", null);
            remember = Check(ch, "Remember my choices",
                "Keeps what you tick on the Cleaner page, the Tune up steps and the Windows apps you chose to keep. Tune up, Clean now and weekly maintenance then clean what's ticked on the Cleaner page.");
            remember.CheckedChanged += (s, e) =>
            {
                if (loading) return;
                Settings.RememberChoices = remember.Checked;
                SetStatus(remember.Checked ? "Saved. Your ticks are remembered from now on." : "Saved. Your ticks won't be remembered, and the recommended ones are used.");
            };
            var forget = Ui.Btn("Forget my choices", (s, e) => Forget());
            forget.Margin = new Padding(Ui.S(20), Ui.S(8), 0, 0);
            ch.Controls.Add(forget);

            // ---- Search online ----
            var so = Section("Search online", "Right-click a row in any list and pick Search online to find out what it is. Only its name goes to the search engine, never the folder it's in.");
            var er = Row(so);
            foreach (var e in Lookup.Engines)
            {
                var rb = Radio(er, ""); rb.Text = e[1]; rb.Tag = e[0];   // brand names stay as they are
                rb.CheckedChanged += (s, ev) => { var r = (RadioButton)s; if (!loading && r.Checked) { Settings.SearchEngine = (string)r.Tag; SetStatus(L.F("Saved. Search online uses {0}.", r.Text)); } };
                engines.Add(rb);
            }

            // ---- Updates ----
            flow = flows[3];
            var up = Section("Updates", null);
            checkUpdates = Check(up, "Check for a new version when Cantos PC Tuner opens",
                "It only asks GitHub which version is the newest; nothing about your PC is sent. When there's a new one, an Update button appears at the bottom left.");
            checkUpdates.CheckedChanged += (s, e) => { if (!loading) { Settings.CheckUpdates = checkUpdates.Checked; Saved(); } };
            var now = Ui.Btn("Check now", async (s, e) => await Main.CheckForUpdates());
            now.Margin = new Padding(Ui.S(20), Ui.S(8), 0, 0);
            up.Controls.Add(now);

            // ---- In the Start menu and Windows' list of apps ----
            var ins = Section("Install on this PC", "Not needed: the program works from any folder. Installed, it's in the Start menu and in Windows' list of apps, and it can be removed there like any other program.");
            var ir = Row(ins); putIn = Ui.Btn("Install…", (s, e) => Installer.Elevate(Application.ExecutablePath, "--install")); takeOut = Ui.Btn("Remove from this PC…", (s, e) => { if (Installer.Elevate(Installer.Exe, "--uninstall") && Installer.Here) Main.Close(); });
            ir.Controls.Add(putIn); ir.Controls.Add(takeOut); insNote = Wrap("", Theme.Base, Theme.Text, 8, 0); ins.Controls.Add(insNote);

            // ---- Another PC ----
            flow = flows[2];
            var copy = Section("Copy my setup", "Takes these settings and your Windows tidy-up and Gaming switches to another PC, in one small file. The file has no names, passwords or anything else about you or this PC. For your programs, use Programs → Set up a PC → Save this PC's apps.");
            var cr = Row(copy);
            Act(cr, "Save my setup…", SaveSetup, false, "Reading settings…");
            Act(cr, "Load a saved setup…", LoadSetup, false, "Reading settings…");

            // ---- Data + about ----
            flow = flows[3];
            var data = Section("This PC's data", L.F("Settings, History, the backups that Undo uses and the action log are kept on this PC in {0}. Nothing of it is sent anywhere, unless you send a report yourself.", Util.AppDir));
            var dr = Row(data);
            dr.Controls.Add(Ui.Btn("Open the folder", (s, e) => { try { Directory.CreateDirectory(Util.AppDir); } catch { } Util.Open(Util.AppDir); }));
            dr.Controls.Add(Ui.Btn("Show the welcome note again", (s, e) => Main.ShowWelcome()));

            var about = Section("About", L.F("Cantos PC Tuner {0}. Free and open source under the MIT license.", Updater.CurrentText));
            var links = Row(about);
            links.Controls.Add(Ui.Btn("What's new", (s, e) => Main.ShowWhatsNew()));
            links.Controls.Add(Ui.Btn("Report a problem", (s, e) => ReportDialog.Open(this)));
            links.Controls.Add(Ui.Btn("How every tool works", (s, e) => Util.Open(HelpText.Site)));
            Link(links, "Website and source code", "https://github.com/" + Updater.Repo);
            Link(links, "Privacy", "https://github.com/" + Updater.Repo + "#privacy");
            Link(links, "Code signing policy", "https://github.com/" + Updater.Repo + "#code-signing-policy");
            Link(links, "Removing it", "https://github.com/" + Updater.Repo + "#removing-it");

        }

        protected override void OnFirstShow() { Relayout(); LoadValues(); }
        protected override void OnShowAgain() { if (!Busy) LoadValues(); }

        // ---- Values ----

        void LoadValues()
        {
            Settings.Reload();
            loading = true;
            day.SelectedIndex = (int)Settings.WeeklyDay;
            hour.SelectedIndex = Settings.WeeklyHour;
            wClean.Checked = Settings.WeeklyClean; wBackup.Checked = Settings.WeeklyBackup; wApps.Checked = Settings.WeeklyApps; wCheck.Checked = Settings.WeeklyCheck;
            string mode = Settings.ThemeMode;
            darks.SelectedIndex = Array.IndexOf(Theme.DarkStyles, Theme.Style(false)); lights.SelectedIndex = Array.IndexOf(Theme.LightStyles, Theme.Style(true)); accents.SelectedIndex = Array.IndexOf(Theme.Accents, Theme.AccentName);
            size.SelectedIndex = Math.Max(0, Array.IndexOf(Dpi.Sizes, Settings.Int("textSize", 0))); trayOn.Checked = Tray.On; trayStart.Checked = Tray.AtStart; trayStart.Enabled = Tray.On;
            tAuto.Checked = mode == "auto"; tLight.Checked = mode == "light"; tDark.Checked = mode == "dark";
            string lm = Settings.Language;
            lAuto.Checked = lm == "auto"; lEn.Checked = lm == "en"; lEs.Checked = lm == "es";
            restoreFirst.Checked = Settings.RestorePointFirst;
            remember.Checked = Settings.RememberChoices;
            checkUpdates.Checked = Settings.CheckUpdates;
            simple.Checked = Settings.Simple;
            var there = Installer.Installed; putIn.Visible = !Installer.Here; putIn.Text = L.T(there == null ? "Install…" : "Update the installed copy…"); takeOut.Visible = there != null; insNote.Text = there == null ? L.T("Not installed. You're using it from the folder you put it in.") : Installer.Here ? L.F("Version {0} is installed, and this is it.", there.ToString(3)) : L.F("Version {0} is installed. This window is another copy.", there.ToString(3));
            alertNet.Checked = Watch.Network; alertDrive.Checked = Watch.Drives; alertParts.Checked = Watch.Parts;
            details.Checked = Settings.Details;
            foreach (var rb in engines) rb.Checked = (string)rb.Tag == Settings.SearchEngine;
            loading = false;
            ThemeNote();
            WeeklyText(null);
            var t = Run("Reading weekly maintenance…", async () =>
            {
                bool watch = false;
                bool on = await Task.Run(() => { watch = StartWatch.IsOn(); return AutoClean.IsOn(); });
                loading = true; weeklyOn.Checked = on; watchOn.Checked = watch; loading = false;
                WeeklyText(on);
                SetStatus("");
            });
        }

        void Saved() { WeeklyText(weeklyOn.Checked); SetStatus("Saved."); }

        void WeeklyText(bool? on)
        {
            weeklyNote.Text = on == null ? "" : on.Value
                ? L.F("On: {0}.", AutoClean.When()) + " " + AutoClean.Doing()
                : L.T("Off. Tick \"Run weekly maintenance\" to turn it on.");
            weeklyNote.ForeColor = on == true && !(Settings.WeeklyClean || Settings.WeeklyBackup || Settings.WeeklyApps || Settings.WeeklyCheck) ? Theme.Warn : Theme.Text;
            var last = Settings.Time("weeklyLastRun");
            weeklyLast.Text = last.HasValue ? L.F("Last run: {0}, {1}.", last.Value.ToString("ddd d MMM", L.Culture), last.Value.ToString("t", L.Culture)) + " " + Settings.Get("weeklyLastSummary", "") : L.T("It hasn't run on this PC yet.");
        }

        async Task SetWeekly()
        {
            bool want = weeklyOn.Checked;
            string err = await Task.Run(() => want ? AutoClean.Enable() : AutoClean.Disable());
            if (err != null)
            {
                loading = true; weeklyOn.Checked = !want; loading = false;
                Tell(L.F("Couldn't change weekly maintenance:\n\n{0}", err));
            }
            WeeklyText(weeklyOn.Checked);
            if (err == null) SetStatus(want ? "Weekly maintenance is on." : "Weekly maintenance is off.");
        }

        async Task SetWatch()
        {
            bool want = watchOn.Checked;
            string err = await Task.Run(() => StartWatch.Switch(want));
            if (err != null)
            {
                loading = true; watchOn.Checked = !want; loading = false;
                Tell(L.F("Couldn't change the start-up watch:\n\n{0}", err));
                return;
            }
            SetStatus(want ? "On: you'll be told when a program adds itself to start-up." : "The start-up watch is off.");
        }

        async Task SetAlert(CheckBox c, string what)
        {
            bool want = c.Checked;
            string err = await Task.Run(() => Watch.Set(what, want));
            if (err != null) { loading = true; c.Checked = !want; loading = false; Tell(L.F("Couldn't change the alert:\n\n{0}", err)); return; }
            bool known = what != "network" || !want || NetDevices.Load().Count > 0;
            SetStatus(!want ? "Saved. The alert is off." : known ? "Saved. The alert is on." : "Saved. Now open Repair → Who's on my network once, so it knows who belongs there.");
        }

        // A new day or hour: the scheduled task moves too (when it's on).
        async Task Reschedule()
        {
            if (!weeklyOn.Checked) { Saved(); return; }
            await Run("Moving weekly maintenance…", async () =>
            {
                string err = await Task.Run(() => AutoClean.Enable());
                if (err != null) Tell(L.F("Couldn't move weekly maintenance:\n\n{0}", err));
                WeeklyText(true);
                if (err == null) SetStatus(L.F("Saved. Weekly maintenance runs {0}.", AutoClean.When()));
            });
        }

        void SetTheme()
        {
            Settings.ThemeMode = tLight.Checked ? "light" : tDark.Checked ? "dark" : "auto";
            ThemeNote();
            SetStatus("Saved.");
        }

        void SetLanguage()
        {
            Settings.Language = lEn.Checked ? "en" : lEs.Checked ? "es" : "auto";
            ThemeNote();
            SetStatus("Saved.");
        }

        // The look and the language change the next time the program opens: say so, and offer to restart now.
        void ThemeNote()
        {
            string mode = Settings.ThemeMode;
            bool wantLight = mode == "light" || (mode == "auto" && Theme.WindowsLight());
            bool themeForced = Environment.GetEnvironmentVariable("CANTOSPCTUNER_THEME") != null;
            var want = Theme.Colors(themeForced ? Theme.Light : wantLight, Theme.Style(themeForced ? Theme.Light : wantLight), Theme.AccentName);
            bool themeDiffers = wantLight != Theme.Light && !themeForced || want[0] != Theme.Bg || want[9] != Theme.Accent;
            string lm = Settings.Language;
            bool wantEs = lm == "es" || (lm == "auto" && L.WindowsSpanish);
            string forcedLang = Environment.GetEnvironmentVariable("CANTOSPCTUNER_LANG");
            bool langForced = forcedLang == "en" || forcedLang == "es";
            bool langDiffers = wantEs != L.Es && !langForced;
            bool sizeDiffers = Math.Abs(Dpi.Fitting(Settings.Int("textSize", 0), Dpi.System, Screen.FromControl(this).WorkingArea.Size) - Dpi.Extra) > 0.01f;
            var notes = new List<string>();
            if (themeForced) notes.Add(L.T("CANTOSPCTUNER_THEME is set, so it decides the look for now."));
            if (langForced) notes.Add(L.T("CANTOSPCTUNER_LANG is set, so it decides the language for now."));
            if (themeDiffers && langDiffers) notes.Add(L.T("The new look and language show the next time Cantos PC Tuner opens."));
            else if (themeDiffers) notes.Add(L.T("The new look shows the next time Cantos PC Tuner opens."));
            else if (langDiffers) notes.Add(wantEs ? "El español se verá la próxima vez que abras Cantos PC Tuner." : "English shows the next time Cantos PC Tuner opens.");
            if (sizeDiffers) notes.Add(L.T("The new text size shows the next time Cantos PC Tuner opens."));
            themeNote.Text = string.Join("\n", notes);
            themeNote.Visible = themeNote.Text.Length > 0;
            restartBtn.Visible = themeDiffers || langDiffers || sizeDiffers;
        }

        async Task SaveSetup()
        {
            string text = await Task.Run(() => MySetup.Write(t => t.IsOn(), DateTime.Now)), err, file = SaveSetup(this, text, out err);
            if (err != null) Tell(L.F("The file couldn't be saved:\n\n{0}", err));
            SetStatus(file == null ? "" : L.F("Saved to {0}. On the other PC: Settings → Safety and choices → Copy my setup → Load a saved setup.", file));
        }

        // Asks where, and writes it. null: not saved, and err says why unless the person changed their mind.
        internal static string SaveSetup(IWin32Window owner, string text, out string err)
        {
            err = null; string file;
            using (var d = new SaveFileDialog { Title = L.T("Save my setup"), Filter = L.T("Saved setup") + " (*.json)|*.json", FileName = L.F("My PC setup {0}", DateTime.Now.ToString("yyyy-MM-dd")) + ".json",
                                                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) })
            {
                if (d.ShowDialog(owner) != DialogResult.OK) return null;
                file = d.FileName;
            }
            try { File.WriteAllText(file, text, new System.Text.UTF8Encoding(false)); }
            catch (Exception ex) { err = ex.Message; return null; }
            return file;
        }

        async Task LoadSetup()
        {
            string file;
            using (var d = new OpenFileDialog { Title = L.T("Load a saved setup"), Filter = L.T("Saved setup") + " (*.json)|*.json", CheckFileExists = true,
                                                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) })
            {
                if (d.ShowDialog(this) != DialogResult.OK) { SetStatus(""); return; }
                file = d.FileName;
            }
            MySetup.Saved got;
            try { got = await Task.Run(() => { if (new FileInfo(file).Length > 1000000) throw new FormatException(L.T("This isn't a setup saved by Cantos PC Tuner.")); return MySetup.Parse(File.ReadAllText(file)); }); }
            catch (Exception ex) { Tell(L.F("That file couldn't be read:\n\n{0}", ex.Message)); return; }
            bool changed;
            using (var d = new MySetupDialog(got, t => t.IsOn(), Util.IsAdmin, RestorePointFirst)) { d.ShowDialog(this); changed = d.Changed; }
            SetStatus("");
            if (changed) SetupLoaded();
        }

        // The new settings count at once: this page, simple mode, the details panel and the Cleaner's ticks.
        internal void SetupLoaded()
        {
            LoadValues();
            Main.SimpleChanged();
            DetailsPane.ApplyAll();
            var mine = Settings.CleanerChoices;
            if (Main.State.Targets != null)
                foreach (var t in Main.State.Targets)
                {
                    bool on; if (t.Special == "recycle" || t.Special == "windowsold") continue;
                    t.Checked = !t.Blocked && (mine != null && mine.TryGetValue(Settings.CleanKey(t), out on) ? on : t.DefaultOn);
                }
        }

        // Test aid (--snapshot): shows the bottom of the page.
        public void ScrollToEnd() { tabs.Select(flows.Count - 1); var f = flows[flows.Count - 1]; f.AutoScrollPosition = new Point(0, f.DisplayRectangle.Height); }
        public override void ShowTab(int i) { tabs.Select(i); }

        void Forget()
        {
            if (!Ask("Forget your choices?\n\nThe Cleaner, the Tune up steps and \"Tick recommended\" for Windows apps go back to the recommended choices.")) return;
            Settings.ForgetChoices();
            if (Main.State.Targets != null) foreach (var t in Main.State.Targets) t.Checked = t.DefaultOn && !t.Blocked;
            SetStatus("Forgotten. Everything is back to the recommended choices.");
        }

        // ---- Building blocks ----

        FlowLayoutPanel Section(string title, string sub)
        {
            var p = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = Theme.Panel, Padding = new Padding(Ui.S(18), Ui.S(14), Ui.S(18), Ui.S(16)), Margin = new Padding(0, 0, 0, Ui.S(12))
            };
            p.Controls.Add(Ui.Lbl(title, Theme.Head, Theme.Text));
            if (sub != null) p.Controls.Add(Wrap(sub, Theme.Base, Theme.Muted, 4, 2));

            flow.Controls.Add(p);
            Finder.Name(p, title, sub);
            return p;
        }

        Label Wrap(string text, Font f, Color c, int top, int bottom, int left = 0)
        {
            var l = Ui.Lbl(text, f, c);
            l.Margin = new Padding(Ui.S(left), Ui.S(top), 0, Ui.S(bottom));
            wraps.Add(l);
            return l;
        }

        static Label Word(string text)
        {
            var l = Ui.Lbl(text, Theme.Sub, Theme.Text);
            l.Margin = new Padding(0, Ui.S(6), Ui.S(8), 0);
            return l;
        }

        CheckBox Check(Control parent, string text, string desc)
        {
            var c = Ui.Chk(text);
            c.BackColor = Theme.Panel; c.Font = Theme.Bold; c.Margin = new Padding(0, Ui.S(10), 0, 0);
            parent.Controls.Add(c);
            if (desc != null) parent.Controls.Add(Wrap(desc, Theme.Base, Theme.Muted, 0, 0, 20));
            return c;
        }

        static FlowLayoutPanel Row(Control parent)
        {
            var r = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = true, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(8), 0, 0) };
            parent.Controls.Add(r);
            return r;
        }

        static RadioButton Radio(Control parent, string text)
        {
            var r = new ThemedRadio { Text = L.T(text), UseMnemonic = false, AutoSize = true, Font = Theme.Base, ForeColor = Theme.Text, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(4), Ui.S(18), 0) };
            parent.Controls.Add(r);
            return r;
        }

        static void Link(Control parent, string text, string url)
        {
            var l = new LinkLabel { Text = L.T(text), AutoSize = true, Font = Theme.Base, LinkColor = Theme.Accent, ActiveLinkColor = Theme.AccentHover, VisitedLinkColor = Theme.Accent, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(4), Ui.S(18), 0) };
            l.LinkClicked += (s, e) => Util.Open(url);
            parent.Controls.Add(l);
        }

        // Sections are as wide as the page allows (up to a readable width); long text wraps inside them.
        void Relayout()
        {
            foreach (var f in flows)
            {
                int w = Math.Max(Ui.S(480), Math.Min(Ui.S(900), f.Width - SystemInformation.VerticalScrollBarWidth - Ui.S(6))); if (f.Controls.Count == 0 || f.Controls[0].MaximumSize.Width == w) continue;
                f.SuspendLayout();
                foreach (Control s in f.Controls) { s.MinimumSize = new Size(w, 0); s.MaximumSize = new Size(w, 0); }
                foreach (var l in wraps.Where(l => l.Parent != null && l.Parent.Parent == f)) {
                    int room = Math.Max(Ui.S(200), w - Ui.S(40) - l.Margin.Left); l.MaximumSize = new Size(room, 0); if (l.Text.IndexOf('\\') >= 0) { if (!(l.Tag is string)) l.Tag = l.Text; l.Text = Words.Fit((string)l.Tag, l.Font, room); }   // the data folder
                }
                f.ResumeLayout(); if (IsHandleCreated) { var again = f; BeginInvoke((Action)(() => { if (!again.IsDisposed) again.PerformLayout(); })); }   // otherwise the bar for scrolling sideways stays from before
            }
        }
    }
}
