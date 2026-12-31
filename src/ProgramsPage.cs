using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    partial class ProgramsPage : Page
    {
        readonly TabStrip tabs;
        readonly DataGridView gInst, gUpd, gApps;
        readonly ConsoleBox cUpd, cApps;
        readonly CheckBox showSys, recent, unused;
        bool trackingOff;
        List<InstalledProgram> programs = new List<InstalledProgram>();
        List<AppUpdate> updates;
        List<StoreApp> apps;
        bool tickedRec;   // "Tick recommended" was pressed since the last removal

        public ProgramsPage() : base("Programs", "Uninstall programs completely, update apps, remove built-in Windows apps you don't use, and set up a new PC")
        {
            tabs = new TabStrip(Body);

            // --- Installed programs ---
            var pInst = new Panel { BackColor = Theme.Bg };
            var barI = Ui.Toolbar();
            Act(barI, "Uninstall", Uninstall, true, "Uninstalling…");
            Act(barI, "Uninstall ticked", UninstallTicked, false, "Uninstalling…");
            Ui.Advanced(Act(barI, "Force remove", ForceRemove, false, "Force removing…"));
            Act(barI, "Refresh", LoadInst, false, "Reading installed programs…");
            recent = Ui.Chk("Installed in the last 30 days");
            recent.CheckedChanged += (s, e) => { if (recent.Checked) unused.Checked = false; FillInst(); };
            barI.Controls.Add(recent);
            unused = Ui.Chk("Not opened in 6 months");
            unused.CheckedChanged += (s, e) => { if (unused.Checked) recent.Checked = false; FillInst(); UnusedSummary(); };
            barI.Controls.Add(unused);
            barI.Controls.Add(Ui.Btn("Open install folder", (s, e) =>
            {
                var p = Ui.One<InstalledProgram>(gInst);
                string loc = p == null ? null : Programs.ValidLocation(p.InstallLocation);
                if (loc != null) Util.ShowInExplorer(loc); else SetStatus("No install folder is recorded for that program.");
            }));
            gInst = Ui.Grid();
            barI.Controls.SetChildIndex(Ui.Filter(barI, gInst, "Search programs", 260), 0);
            Ui.CheckCol(gInst);
            Ui.Col(gInst, "Name", 30);
            Ui.Col(gInst, "Publisher", 18);
            Ui.Col(gInst, "Version", 12);
            var sz = Ui.Tip(Ui.Col(gInst, "Size", 10), "The size the program tells Windows. Some don't say (—)."); sz.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            Ui.Col(gInst, "Installed", 11, "yyyy-MM-dd");
            Ui.Tip(Ui.Col(gInst, "Last opened", 11, "yyyy-MM-dd"), "When Windows last saw it opened from Start, the taskbar or the desktop; for Steam and Battle.net games, when you last played them there. As administrator it also reads Windows' Prefetch record, which covers games from other launchers too. — means no record: it may be started another way (by a launcher, a service or another program), or not at all.");
            Ui.Tip(Ui.Tr(Ui.Col(gInst, "Type", 11)), "64-bit or 32-bit: installed for everyone on this PC. Your account: installed only for you."); ((WordGrid)gInst).Spare("Version", "Type");
            Lookup.Attach(gInst, r => { var p = r.Tag as InstalledProgram; return p == null ? null : new Lookup.Item { Name = p.Name, Path = Programs.ValidLocation(p.InstallLocation), Hint = Lookup.Clean(p.Publisher) }; });
            gInst.CellDoubleClick += async (s, e) => { if (e.RowIndex >= 0 && e.ColumnIndex > 0) await Run("Uninstalling…", Uninstall); };
            gInst.SelectionChanged += (s, e) =>
            {
                if (Busy) return;
                var p = Ui.One<InstalledProgram>(gInst);
                if (p == null) return;
                var with = Programs.Together(p, programs);
                string opened = !p.LastOpened.HasValue ? "" : p.PlayedIn != null ? " " + L.F("Last played {0} (from {1}).", p.LastOpened.Value.ToString("d", L.Culture), p.PlayedIn)
                              : " " + L.F("Last opened {0}.", p.LastOpened.Value.ToString("d", L.Culture));
                if (p.StartsItself) opened += " " + L.T("Part of it starts by itself with Windows.");
                else if (p.Launcher && !p.LastOpened.HasValue) opened += " " + L.T("A launcher opens it (Steam, Epic, Battle.net…): check when you last played it there.");
                SetStatus(with.Count == 0 ? (p.KeyTime.HasValue ? L.F("{0}: installed or last updated {1}.", p.Name, p.KeyTime.Value.ToString("g", L.Culture)) + opened : opened.Trim())
                    : L.F("Installed together with {0}. Installers sometimes add extra programs: remove any you didn't choose.", string.Join(", ", with.Take(5).Select(o => o.Name))));
            };
            Ui.Layout(pInst, gInst, barI);
            tabs.Add("Installed programs", pInst);

            // --- App updates ---
            var pUpd = new Panel { BackColor = Theme.Bg };
            var barU = Ui.Toolbar();
            Act(barU, "Check for updates", LoadUpdates, false, "Checking for app updates…");
            Act(barU, "Update selected", () => UpdateApps(false), true, "Updating apps…");
            Act(barU, "Update all", () => UpdateApps(true), false, "Updating apps…");
            barU.Controls.Add(Ui.Btn("Skip this version", (s, e) => SkipVersions()));
            gUpd = Ui.Grid();
            Ui.CheckCol(gUpd);
            Ui.Col(gUpd, "App", 28);
            Ui.Col(gUpd, "Package id", 24);
            Ui.Col(gUpd, "You have", 12);
            Ui.Col(gUpd, "Newest", 12);
            Ui.Col(gUpd, "Note", 34);   // already in the right language
            Lookup.Attach(gUpd, 1, -1, null);
            cUpd = new ConsoleBox(170, true);
            Ui.Layout(pUpd, gUpd, barU, cUpd);
            tabs.Add("App updates", pUpd);

            // --- Windows apps ---
            var pApps = new Panel { BackColor = Theme.Bg };
            var barA = Ui.Toolbar();
            Act(barA, "Refresh", LoadApps, false, "Reading Windows apps…");
            Act(barA, "Remove selected", RemoveApps, true, "Removing apps…");
            barA.Controls.Add(Ui.Btn("Tick recommended", (s, e) =>
            {
                var kept = Settings.KeptApps;
                Ui.ClearFilter(gApps);   // show everything it ticks
                foreach (DataGridViewRow r in gApps.Rows) { var a = r.Tag as StoreApp; if (a != null && !r.Cells[0].ReadOnly) r.Cells[0].Value = a.Recommend && !kept.Contains(a.Name); }
                tickedRec = true;
            }));
            showSys = Ui.Chk("Show system apps");
            showSys.CheckedChanged += (s, e) => FillApps();
            barA.Controls.Add(showSys);
            gApps = Ui.Grid();
            Ui.Filter(barA, gApps, skip: 2);
            Ui.CheckCol(gApps);
            Ui.Tr(Ui.Col(gApps, "App", 26));     // Windows' own names for its apps ("Calculator", "Calculadora")
            Ui.Col(gApps, "Advice", 40);
            Ui.Col(gApps, "Package", 28);
            Ui.Col(gApps, "Version", 12);
            Lookup.Attach(gApps, 1, -1, L.T("Windows app"));
            cApps = new ConsoleBox(150, true);
            Ui.Layout(pApps, gApps, barA, cApps);
            tabs.Add("Windows apps", pApps);
            tabs.Add("Set up a PC", BuildKit());
            tabs.Add("Leftover folders", BuildOrphans(), true);

            tabs.Changed += i =>
            {
                if (i == 1 && updates == null && !Busy) { var t = Run("Checking for app updates…", LoadUpdates); }
                if (i == 2 && apps == null && !Busy) { var t = Run("Reading Windows apps…", LoadApps); }
                if (i == 3 && !kitLoaded && !Busy) { var t = Run("Checking which apps are installed…", LoadKit); }
                if (i == OrphTab && orphans == null && !Busy) { var t = Run("Looking for leftover folders…", FindOrphans); }
            };
        }

        public override void ShowTab(int i) { tabs.Select(i); }

        protected override void OnFirstShow()
        {
            if (Main.State.Updates != null) { updates = Main.State.Updates; FillUpd(); }
            var t = Run("Reading installed programs…", LoadInst);
        }

        // ---------- Installed ----------

        async Task LoadInst()
        {
            programs = await Task.Run(() => Programs.List());
            await Task.Run(() =>
            {
                try { trackingOff = LastUse.TrackingOff(); LastUse.Fill(programs); }
                catch (Exception ex) { Util.Log("Last opened: " + ex.Message); }
            });
            Main.State.Programs = programs;
            FillInst();
            SetStatus(L.F("{0} installed. Pick one, then Uninstall (or double-click it).", Util.Plural(programs.Count, "program", "programs")) + " " + L.T("Tick several to remove them in a row."));
        }

        void FillInst()
        {
            var ticked = new HashSet<InstalledProgram>(Ui.Checked<InstalledProgram>(gInst, 0));   // ticks survive the two filters
            gInst.Rows.Clear();
            IEnumerable<InstalledProgram> shown = programs;
            if (recent.Checked)
                shown = shown.Where(p => (p.KeyTime ?? p.Installed ?? DateTime.MinValue) > DateTime.Now.AddDays(-30)).OrderByDescending(p => p.KeyTime ?? p.Installed);
            if (unused.Checked)
                shown = shown.Where(LastUse.NotIn6Months).OrderBy(p => p.LastOpened);
            foreach (var p in shown)
            {
                int i = gInst.Rows.Add(ticked.Contains(p), p.Name, p.Publisher, p.Version, new Sz(p.SizeBytes), p.Installed.HasValue ? (object)p.Installed.Value : null, p.LastOpened.HasValue ? (object)p.LastOpened.Value : null, p.Kind);
                gInst.Rows[i].Tag = p;
            }
        }

        public void ShowUnused(bool on) { unused.Checked = on; }   // --snapshot

        void UnusedSummary()
        {
            if (!unused.Checked || Busy) return;
            var old = programs.Where(LastUse.NotIn6Months).ToList();
            long bytes = old.Where(p => p.SizeBytes > 0).Sum(p => p.SizeBytes);
            SetStatus(trackingOff ? L.T("Windows isn't recording which programs you open, so dates stop at when that was turned off. Turn it on in Settings → Privacy & security → General: \"Let Windows improve Start and search results by tracking app launches\".")
                : old.Count == 0 ? L.T("Every program with a record was opened in the last 6 months.")
                : L.F("{0} not opened in 6 months (about {1}). Not listed: apps that start by themselves, games with no play date.", Util.Plural(old.Count, "program", "programs"), Util.Size(bytes)));
        }

        InstalledProgram Pick()
        {
            var p = Ui.One<InstalledProgram>(gInst);
            if (p == null) SetStatus("Pick a program in the list first.");
            return p;
        }

        async Task Uninstall()
        {
            var p = Pick();
            if (p == null) return;
            if (string.IsNullOrWhiteSpace(p.UninstallString))
            {
                if (Ask(L.F("{0} has no uninstaller. Force remove it instead?\n\nForce remove deletes its files, folders and registry entries after you review them.", p.Name))) await Leftovers(p, true);
                return;
            }
            if (!Ask(L.F("Uninstall {0}?\n\nIts own uninstaller opens first. When it's done, Cantos PC Tuner looks for leftover files, folders, registry entries and shortcuts so you can remove those too.", p.Name))) return;
            if (!await RestorePointFirst()) return;
            Process proc = null; string err = null;
            try { proc = Programs.StartUninstall(p); } catch (Exception ex) { err = ex.Message; }
            if (err != null)
            {
                if (Ask(L.F("The uninstaller didn't start:\n{0}\n\nForce remove {1} instead?", err, p.Name))) await Leftovers(p, true);
                return;
            }
            SetStatus(L.F("Waiting for {0}'s uninstaller to finish…", p.Name));
            if (proc != null) await Task.Run(() => { try { proc.WaitForExit(); } catch { } });
            History.Add("Programs", L.F("Uninstalled {0}", p.Name), p.Version ?? "", "", "", "Install it again from its maker to get it back.");
            MessageBox.Show(this, L.F("When {0}'s uninstaller has completely finished, press OK.\n\nCantos PC Tuner will then look for leftovers.", p.Name), "Cantos PC Tuner", MessageBoxButtons.OK, MessageBoxIcon.Information);
            if (Programs.StillInstalled(p) && !Ask(L.F("{0} still looks installed (the uninstall may have been cancelled or needs a restart).\n\nLook for leftovers anyway? You'll see everything before anything is removed.", p.Name)))
            {
                SetStatus(L.F("Left {0} alone.", p.Name));
                return;
            }
            await Leftovers(p, false);
            await LoadInst();
        }

        // Several programs, one after another: silently where the program allows it, otherwise its own uninstaller
        // opens. One restore point first and one combined leftovers list at the end.
        async Task UninstallTicked()
        {
            Ui.ClearFilter(gInst);   // every ticked program is in view before it asks
            var sel = Ui.Checked<InstalledProgram>(gInst, 0);
            if (sel.Count == 0) { SetStatus("Tick the programs to remove first (the boxes on the left)."); return; }
            string exe, args;
            int quiet = sel.Count(p => { var k = Programs.UninstallCommand(p, out exe, out args); return k != null && k != "manual"; });
            if (!Ask(L.F("Uninstall {0}?", Util.Plural(sel.Count, "program", "programs")) + "\n\n" + string.Join("\n", sel.Take(15).Select(p => "• " + p.Name)) + (sel.Count > 15 ? "\n• …" : "") + "\n\n" +
                     L.F("They're removed one after another. {0} can uninstall quietly, without any windows; for the others their own uninstaller opens for you to click through. Afterwards Cantos PC Tuner looks for leftovers of all of them.", quiet))) return;
            if (!await RestorePointFirst()) return;
            var gone = new List<InstalledProgram>();
            var report = new List<string>();
            int n = 0;
            foreach (var p in sel)
            {
                n++;
                string kind = Programs.UninstallCommand(p, out exe, out args);
                if (kind == null) { report.Add("✗ " + p.Name + ": " + L.T("it has no uninstaller (use Force remove)")); continue; }
                SetStatus(L.F("Uninstalling {0} of {1}: {2}…", n, sel.Count, p.Name) + (kind == "manual" ? " " + L.T("Its uninstaller is open: follow its steps.") : ""));
                string e1 = exe, a1 = args;
                string err = await Task.Run(() => Programs.RunUninstall(p, kind, e1, a1));
                if (err != null) { report.Add("✗ " + p.Name + ": " + err); continue; }
                if (kind == "manual" && Programs.StillInstalled(p))
                    MessageBox.Show(this, L.F("When {0}'s uninstaller has completely finished, press OK.", p.Name), "Cantos PC Tuner", MessageBoxButtons.OK, MessageBoxIcon.Information);
                if (Programs.StillInstalled(p)) { report.Add("• " + p.Name + ": " + L.T("still installed (cancelled, or it finishes after a restart)")); continue; }
                gone.Add(p);
                report.Add("✓ " + p.Name + (kind != "manual" ? " " + L.T("(quietly)") : ""));
                History.Add("Programs", L.F("Uninstalled {0}", p.Name), p.Version ?? "", "", "", "Install it again from its maker to get it back.");
            }
            SetStatus(L.F("Uninstalled {0} of {1}.", gone.Count, sel.Count));
            TextDialog.Show(this, L.T("Uninstall ticked"), string.Join("\n", report));
            if (gone.Count > 0) await Leftovers(gone, false);
            await LoadInst();
        }

        async Task ForceRemove()
        {
            var p = Pick();
            if (p == null) return;
            if (!Ask(L.F("Force remove {0}?\n\nThis skips the program's own uninstaller and removes its files, folders, registry entries, services, scheduled tasks and shortcuts directly. Use it when the normal uninstall fails or is missing.\n\nYou'll see the full list and can untick anything before it's removed. Files are kept for 30 days and registry keys are backed up, so History can put them back.", p.Name), "Force remove")) return;
            await Leftovers(p, true);
            await LoadInst();
        }

        Task Leftovers(InstalledProgram p, bool force) { return Leftovers(new List<InstalledProgram> { p }, force); }

        async Task Leftovers(List<InstalledProgram> ps, bool force)
        {
            string label = ps.Count == 1 ? ps[0].Name : Util.Plural(ps.Count, "program", "programs");
            SetStatus(L.F("Looking for everything {0} left behind…", label));
            // The other removed programs mustn't protect each other's folders.
            var all = programs.Where(x => ps.Count == 1 || !ps.Contains(x)).ToList();
            var items = await Task.Run(() =>
            {
                var found = new List<Leftover>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in ps)
                    foreach (var l in Programs.FindLeftovers(p, force || Programs.StillInstalled(p), all, CancellationToken.None))
                        if (seen.Add(l.Kind + "|" + l.Path + "|" + l.ValueName)) found.Add(l);
                return found;
            });
            if (items.Count == 0) { SetStatus(L.F("No leftovers found for {0} — it's clean.", label)); Tell(ps.Count == 1 ? L.F("No leftovers found. {0} is completely gone.", label) : L.T("No leftovers found. They're completely gone.")); return; }
            List<Leftover> sel; bool restore;
            using (var dlg = new LeftoverDialog(label, items, force))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) { SetStatus("Nothing removed."); return; }
                sel = dlg.Selected; restore = dlg.RestorePoint;
            }
            if (sel.Count == 0) { SetStatus("Nothing removed."); return; }

            var folders = sel.Where(x => x.Kind == "Folder").Select(x => x.Path).ToList();
            var procs = await Task.Run(() => Programs.ProcessesIn(folders));
            if (procs.Count > 0)
            {
                string names = string.Join("\n", procs.Select(x => Path.GetFileName(x.Item2)).Distinct().Take(12));
                if (MessageBox.Show(this, L.F("These are running from the folders being removed:\n\n{0}\n\nClose them now?", names), "Cantos PC Tuner", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    await Task.Run(() => Programs.Kill(procs));
            }
            if (restore)
            {
                SetStatus("Making a restore point (can take a minute)…");
                var rp = await Task.Run(() => Fixes.EnsureRestorePoint("Programs"));
                if (!rp.Ok && MessageBox.Show(this, L.F("A restore point couldn't be made:\n\n{0}\n\nRemove the items anyway?", rp.Message), L.T("Restore point"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                { SetStatus("Nothing removed."); return; }
            }
            SetStatus(L.F("Removing {0} items…", sel.Count));
            var log = new StringBuilder();
            var moved = new Held.Outcome();
            string backup = await Task.Run(() => Programs.RemoveLeftovers(sel, s => { lock (log) log.AppendLine(s); }, moved));
            bool regs = sel.Any(x => x.Kind == "Registry" || x.Kind == "Startup");
            History.Add("Programs", L.F(force ? "Force removed {0}" : "Removed leftovers of {0}", label), LeftoverDetail(sel.Count, moved),
                        moved.Ids.Count > 0 ? "held" : regs ? "reg-folder" : moved.Binned > 0 ? "recycle" : "", moved.Ids.Count > 0 ? Held.Data(regs ? backup : null, moved.Ids) : regs ? backup : "",
                        moved.Ids.Count > 0 ? L.T("Undo puts the files and folders back, and the registry keys.") + (sel.Any(x => x.Kind == "Service" || x.Kind == "Task") ? " " + L.T("Services and scheduled tasks stay removed.") : "")
                        : regs ? "Undo puts the registry keys back; restore files from the Recycle Bin." : moved.Binned > 0 ? "Restore files from the Recycle Bin." : "");
            SetStatus(L.F("{0}: removed {1} leftover items.", label, sel.Count));
            TextDialog.Show(this, L.F("Removed leftovers of {0}", label), log.ToString());
        }

        internal static string LeftoverDetail(int items, Held.Outcome moved)
        {
            return Util.Plural(items, "item", "items") + "." +
                (moved.Ids.Count > 0 ? " " + L.F("Files and folders are kept for {0} days (History → Removed folders).", Held.KeepDays) : "") +
                (moved.Binned > 0 ? " " + L.F("{0} went to the Recycle Bin.", Util.Plural(moved.Binned, "item", "items")) : "");
        }

        // ---------- Updates ----------

        async Task LoadUpdates()
        {
            if (!await Task.Run(() => Net.Online()))
            {
                SetStatus(L.F("{0}. App updates need internet; everything else in Cantos PC Tuner works offline.", Net.NoInternet));
                return;
            }
            updates = await Task.Run(() => Winget.ListUpdates());
            Main.State.Updates = updates;
            FillUpd();
            string left = Winget.LastSkipped.Count == 0 ? "" : " " + L.F("{0} left out: they update themselves or are already up to date (greyed, at the bottom).", Util.Plural(Winget.LastSkipped.Count, "app", "apps"));
            SetStatus((updates.Count == 0 ? L.T("All apps are up to date.") : L.F("{0} an update. Tick the ones you want, or Update all.", Util.Plural(updates.Count, "app has", "apps have"))) + left);
        }

        void FillUpd()
        {
            gUpd.Rows.Clear();
            foreach (var u in updates)
            {
                int i = gUpd.Rows.Add(true, u.Name, u.Id, u.Version, u.Available, "");
                gUpd.Rows[i].Tag = u;
                if (!Winget.ValidId(u.Id)) { gUpd.Rows[i].Cells[0].Value = false; gUpd.Rows[i].Cells[0].ReadOnly = true; gUpd.Rows[i].DefaultCellStyle.ForeColor = Theme.Muted; }
            }
            // Left out of the count, unticked; you can still tick one to try.
            foreach (var u in Winget.LastSkipped)
            {
                int i = gUpd.Rows.Add(false, u.Name, u.Id, u.Version, u.Available, u.Skip);
                gUpd.Rows[i].Tag = u;
                gUpd.Rows[i].DefaultCellStyle.ForeColor = Theme.Muted;
                if (!Winget.ValidId(u.Id)) gUpd.Rows[i].Cells[0].ReadOnly = true;
            }
            Ui.Empty(gUpd, "All apps are up to date.");
        }

        void SkipVersions()
        {
            var sel = Ui.Selected<AppUpdate>(gUpd).Where(u => u.Skip == null).ToList();
            if (sel.Count == 0) { SetStatus("Select an update in the list first (click its row)."); return; }
            foreach (var u in sel) Winget.SkipVersion(u);
            updates = updates.Where(u => !sel.Contains(u)).ToList();
            foreach (var u in sel) { u.Skip = L.T("You skipped this version"); u.SkipKind = "user"; Winget.LastSkipped.Add(u); }
            Main.State.Updates = updates;
            FillUpd();
            SetStatus(L.F("Skipped {0}. It shows again when a newer version comes out.", string.Join(", ", sel.Select(u => u.Name + " " + u.Available))));
        }

        async Task UpdateApps(bool all)
        {
            gUpd.EndEdit();
            if (updates == null) await LoadUpdates();
            if (updates == null) return;
            var list = (all ? updates : Ui.Checked<AppUpdate>(gUpd, 0)).Where(u => Winget.ValidId(u.Id)).ToList();   // Update all leaves out the greyed ones
            if (list.Count == 0) { SetStatus("Nothing to update."); return; }
            if (!Ask(L.F("Update {0}?\n\nClose them first — an app that's running may fail to update. Installers run silently; this can take a while.", Util.Plural(list.Count, "app", "apps")))) return;
            int ok = 0, n = 0;
            foreach (var u in list)
            {
                n++;
                SetStatus(L.F("Updating {0} ({1} of {2})…", u.Name, n, list.Count));
                cUpd.Line("── " + u.Name + ": " + u.Version + " → " + u.Available);
                var uu = u;
                var one = new StringBuilder();
                int code = await Task.Run(() => Util.RunStream("winget.exe", Winget.UpgradeArgs(uu), new UTF8Encoding(false), (l, prog) => { if (!prog) lock (one) one.AppendLine(l); cUpd.Line(l, prog); }, CancellationToken.None));
                cUpd.Line(code == 0 ? "✓ Done" : L.F("✗ Finished with code {0}", code));
                string why = Winget.NoteResult(uu, code, one.ToString());
                if (why != null) cUpd.Line("  " + why);
                if (code == 0) ok++;
                Util.Log("winget upgrade " + u.Id + " -> exit " + code);
            }
            History.Add("Programs", L.F("Updated {0} of {1}", ok, Util.Plural(list.Count, "app", "apps")), string.Join(", ", list.Select(u => u.Name).Take(12)), "", "", "Updates can't be rolled back here.");
            await LoadUpdates();
            SetStatus(L.F("Updated {0} of {1} apps.", ok, list.Count) + (updates.Count > 0 ? " " + L.F("Still waiting: {0} (see the log below).", updates.Count) : ""));
        }

        // ---------- Windows apps ----------

        async Task LoadApps()
        {
            apps = await Task.Run(() => StoreApps.List());
            FillApps();
            if (apps.Count == 0 && await Task.Run(() => Util.NoScripts)) { SetStatus(Util.NoScriptsText); return; }
            SetStatus(L.F("{0} safe to remove. Tick them (or Tick recommended), then Remove selected.", Util.Plural(apps.Count(a => a.Recommend), "app is", "apps are")));
        }

        void FillApps()
        {
            if (apps == null) return;
            var kept = Settings.KeptApps;
            gApps.Rows.Clear();
            foreach (var a in apps.Where(a => showSys.Checked || !a.System))
            {
                bool keptIt = a.Recommend && kept.Contains(a.Name);
                int i = gApps.Rows.Add(false, a.Display, keptIt ? L.F("{0} You chose to keep it.", a.Advice) : a.Advice, a.Name, a.Version);
                var r = gApps.Rows[i];
                r.Tag = a;
                if (keptIt) r.Cells[2].Style.ForeColor = Theme.Muted;
                else if (a.Recommend) r.Cells[2].Style.ForeColor = Theme.Good;
                else if (a.Keep) r.Cells[2].Style.ForeColor = Theme.Muted;
                if (a.NonRemovable) { r.Cells[0].ReadOnly = true; r.DefaultCellStyle.ForeColor = Theme.Muted; }
            }
        }

        async Task RemoveApps()
        {
            gApps.EndEdit();
            Ui.ClearFilter(gApps);   // every ticked app is in view before it asks
            var sel = Ui.Checked<StoreApp>(gApps, 0);
            if (sel.Count == 0) { SetStatus("Nothing is ticked."); return; }
            var keep = sel.Where(a => a.Keep).ToList();
            string warn = keep.Count > 0 ? L.F("\n\nCareful — you ticked apps that are usually kept:\n{0}", string.Join("\n", keep.Select(a => "• " + a.Display + ": " + a.Advice))) : "";
            if (!Ask(L.F("Remove {0}?", Util.Plural(sel.Count, "Windows app", "Windows apps")) + "\n\n" + string.Join(", ", sel.Select(a => a.Display)) + warn +
                     "\n\n" + L.T("Removed apps can be installed again from the Microsoft Store."))) return;
            if (!await RestorePointFirst()) return;
            // After "Tick recommended", recommended apps the user unticked are ones they want to keep:
            // next time "Tick recommended" leaves them alone. Removed apps drop off that list.
            Settings.SaveKeptApps(tickedRec ? apps.Where(a => a.Recommend && !a.NonRemovable && !sel.Contains(a) && (showSys.Checked || !a.System)).Select(a => a.Name) : new string[0], sel.Select(a => a.Name));
            tickedRec = false;
            foreach (var a in sel)
            {
                var aa = a;
                SetStatus(L.F("Removing {0}…", a.Display));
                cApps.Line("── " + a.Display + " (" + a.Name + ")");
                var r = await Task.Run(() => Util.PS(StoreApps.RemoveScript(aa), 300000));
                foreach (var l in (r.Out + r.Err).Split('\n').Select(x => x.TrimEnd('\r')).Where(x => x.Trim().Length > 0).Take(12)) cApps.Line(l);
                History.Add("Programs", L.F("Removed Windows app {0}", a.Display), a.Name, "", "", "Install it again from the Microsoft Store.");
            }
            await LoadApps();
        }
    }

    class LeftoverDialog : Form
    {
        readonly DataGridView grid;
        readonly CheckBox restore;
        public List<Leftover> Selected = new List<Leftover>();
        public bool RestorePoint { get { return restore.Checked; } }

        public LeftoverDialog(string name, List<Leftover> items, bool force)
        {
            Text = L.F("Leftovers of {0}", name);
            BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            Size = new Size(Ui.S(1060), Ui.S(600)); StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false; ShowInTaskbar = false; Padding = new Padding(Ui.S(16));

            var head = Ui.Lbl(L.F(force ? "Force remove: {0} items." : "Found after uninstalling: {0} items.", items.Count) + " " + L.T("Untick anything you want to keep. Files and folders are kept for 30 days and registry keys are backed up, so History can put them back."), Theme.Sub, Theme.Text);
            head.Dock = DockStyle.Top; Ui.Grow(head, 34);

            grid = Ui.Grid();
            Ui.CheckCol(grid);
            Ui.Tr(Ui.Col(grid, "Type", 10));
            Ui.Col(grid, "Location", 52);
            Ui.Tr(Ui.Col(grid, "Why it was matched", 34));
            var sz = Ui.Col(grid, "Size", 9); sz.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            Lookup.Attach(grid, r => { string loc = Lookup.Cell(r, 2); return loc == null ? null : new Lookup.Item { Name = loc.TrimEnd('\\').Substring(loc.TrimEnd('\\').LastIndexOf('\\') + 1), Path = Lookup.PathIn(loc) }; });
            foreach (var l in items.OrderBy(x => Order(x.Kind)))
            {
                int i = grid.Rows.Add(l.Checked, l.Kind, l.Path, l.Why, new Sz(l.Bytes));
                grid.Rows[i].Tag = l;
                if (!l.Checked) grid.Rows[i].DefaultCellStyle.ForeColor = Theme.Warn;
            }

            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(52), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(10), 0, 0) };
            var ok = Ui.Btn("Remove ticked items", (s, e) => { grid.EndEdit(); Selected = Ui.Checked<Leftover>(grid, 0); DialogResult = DialogResult.OK; Close(); }, true);
            var cancel = Ui.Btn("Cancel", (s, e) => { DialogResult = DialogResult.Cancel; Close(); });
            restore = Ui.Chk(Util.IsAdmin ? "Make a restore point first (slower, safest)" : "Restore point: needs administrator", Util.IsAdmin && (force || Settings.RestorePointFirst));
            restore.Enabled = Util.IsAdmin;
            restore.BackColor = Theme.Bg;
            bar.Controls.Add(ok); bar.Controls.Add(cancel); bar.Controls.Add(restore);
            Ui.Layout(this, grid, head, bar);
            CancelButton = cancel;
        }

        static int Order(string k)
        {
            switch (k) { case "Folder": return 0; case "Registry": return 1; case "Service": return 2; case "Task": return 3; case "Startup": return 4; default: return 5; }
        }
    }
}
