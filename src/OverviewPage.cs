using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    class OverviewPage : Page
    {
        readonly DataGridView grid;

        // The findings in the list, top to bottom (test aid: --snapshot opens a few of them).
        public List<Finding> Shown() { return grid.Rows.Cast<DataGridViewRow>().Select(r => r.Tag as Finding).Where(x => x != null).ToList(); }

        // For the snapshot: one finding selected (its text in full under the list), or none.
        public void SelectRow(int i) { grid.ClearSelection(); if (i >= 0 && i < grid.Rows.Count) grid.Rows[i].Selected = true; }
        readonly Tile tJunk, tUpd, tDrv, tStart;
        readonly ScoreRing ring;
        readonly List<Finding> findings = new List<Finding>();
        const int ActCol = 4;
        readonly Button ignoreBtn, bigBtn;
        readonly EasyPanel easy; readonly Control[] whole; bool full;   // full: the whole list is wanted although Simple mode is on
        public bool Scanned { get; private set; }

        public OverviewPage() : base("Overview", "A full check of this PC, and what to do about each thing it finds")
        {
            // Four buttons: the main one, then the rest. Cleaning and app updates are the tiles below.
            Act(Bar, "Tune up", TuneUp, true, "Tuning up…");
            Bar.Controls.Add(Ui.Btn("Why is it slow?", (s, e) => Press("slow")));
            Bar.Controls.Add(Ui.Btn("What changed?", (s, e) => Press("changes")));
            Act(Bar, "Scan again", Scan, false, "Scanning your PC…");
            Act(Bar, "Save report", SaveReport, false, "Writing the report…");

            ignoreBtn = Ui.Btn("Ignore this", (s, e) => ToggleIgnore());
            ignoreBtn.Enabled = false;
            Bar.Controls.Add(ignoreBtn);
            bigBtn = Ui.Btn("Back to the big buttons", (s, e) => { full = false; Simple(); }); bigBtn.Visible = false;
            Bar.Controls.Add(bigBtn);

            var mine = new ToolRow(() => Main);
            var tiles = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(4), 0, Ui.S(2)) };
            ring = new ScoreRing((s, e) => ScoreHistoryDialog.Open(this));
            tJunk = new Tile("junk you can clean", (s, e) => Main.Go("cleaner"));
            tUpd = new Tile("apps with updates", (s, e) => Main.Go("programs:1"));
            tDrv = new Tile("driver issues", (s, e) => Main.Go("drivers"));
            tStart = new Tile("start-up apps", (s, e) => Main.Go("startup"));
            tiles.Controls.Add(ring);
            foreach (var t in new[] { tJunk, tUpd, tDrv, tStart }) tiles.Controls.Add(t);
            // Keep all five boxes on one row on smaller screens: the four number boxes shrink a little.
            int shown = 4;
            Action fit = () =>
            {
                int avail = tiles.ClientSize.Width - tiles.Padding.Horizontal; bool low = Body.Height < Ui.S(520);
                int w = Math.Max(Ui.S(130), Math.Min(Ui.S(186), (avail - ring.Width - Ui.S(12) * 5) / 4));
                // In a low window only one row of boxes, so the list keeps its room: what the other boxes say is in the list too.
                int n = low ? Math.Max(1, (avail - ring.Width - Ui.S(12)) / (w + Ui.S(12))) : 4, i = 0;
                bool other = n != shown; foreach (var t in new[] { tJunk, tUpd, tDrv, tStart }) { if (t.Width != w) { t.Width = w; other = true; } t.Visible = i++ < n; }
                int hi = new[] { tJunk, tUpd, tDrv, tStart }.Where(t => t.Visible || !IsHandleCreated).Select(t => t.High(w)).DefaultIfEmpty(Ui.S(88)).Max(); foreach (Control t in tiles.Controls) if (t.Height != hi) { t.Height = hi; other = true; }
                mine.Low = low;
                if (other && IsHandleCreated) BeginInvoke((Action)(() => { if (!IsDisposed) { tiles.PerformLayout(); Body.PerformLayout(); } }));   // one row of boxes takes less room than the two that stood there while the window got narrower
                shown = n;
            };
            tiles.Resize += (s, e) => fit(); Body.Resize += (s, e) => fit();

            grid = Ui.Grid();
            var dot = Ui.Col(grid, "", 4);
            dot.AutoSizeMode = DataGridViewAutoSizeColumnMode.None; dot.Width = Ui.S(34); dot.SortMode = DataGridViewColumnSortMode.NotSortable;
            dot.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            dot.DefaultCellStyle.Font = new Font("Segoe UI", 12f);
            Ui.Tr(Ui.Col(grid, "Area", L.Es ? 15 : 11));   // "Controladores", "Almacenamiento"
            Ui.Tr(Ui.Col(grid, "Finding", 34));
            Ui.Tr(Ui.Col(grid, "What to do / details", 62));
            var act = Ui.Tr(Ui.Col(grid, "Action", L.Es ? 17 : 13));   // "Actualizar todo"
            act.DefaultCellStyle.Font = Theme.Bold;
            act.DefaultCellStyle.ForeColor = Theme.Accent;
            act.DefaultCellStyle.SelectionForeColor = Theme.Accent;
            act.SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.RowTemplate.Height = Ui.S(34);
            grid.CellClick += async (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex != ActCol) return;
                var f = grid.Rows[e.RowIndex].Tag as Finding;
                if (f == null) return;
                if (f.Fix != null) await Run(L.F("Fixing: {0}…", f.Title), () => DoFix(f));
                else if (f.Page != null) Main.Open(f);
            };
            grid.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex == ActCol) return;
                var f = grid.Rows[e.RowIndex].Tag as Finding;
                if (f != null && f.Page != null) Main.Open(f);
            };
            grid.CellMouseEnter += (s, e) =>
            {
                bool hand = e.RowIndex >= 0 && e.ColumnIndex == ActCol && !string.IsNullOrEmpty(grid.Rows[e.RowIndex].Cells[ActCol].Value as string);
                grid.Cursor = hand ? Cursors.Hand : Cursors.Default;
            };
            grid.MouseLeave += (s, e) => grid.Cursor = Cursors.Default;
            // Right-click: the same actions, and Ignore this.
            grid.CellMouseClick += (s, e) =>
            {
                if (e.Button != MouseButtons.Right || e.RowIndex < 0) return;
                var f = grid.Rows[e.RowIndex].Tag as Finding;
                if (f == null) return;
                if (!grid.Rows[e.RowIndex].Selected) { grid.ClearSelection(); grid.Rows[e.RowIndex].Selected = true; }
                var m = Menu(f);
                if (m == null) return;
                m.Items.Add(new ToolStripSeparator()); ((WordGrid)grid).More(m);
                m.Closed += (s2, e2) => { if (Lookup.Shown == m) Lookup.Shown = null; grid.BeginInvoke(new Action(m.Dispose)); };
                Lookup.Shown = m;
                m.Show(grid, grid.PointToClient(Cursor.Position));
            };
            var hint = Ui.Hint("Click an Action to fix it right here, or double-click a row to open the page for it. Fine with something? Right-click it and pick Ignore this. Every change is listed in History.");
            // The selected finding in full under the list (the column cuts long ones off); the tip again when none is.
            string tipText = hint.Text;
            grid.SelectionChanged += (s, e) =>
            {
                var sel = grid.SelectedRows.Count == 1 ? grid.SelectedRows[0].Tag as Finding : null;
                ignoreBtn.Enabled = Ignored.Can(sel);
                ignoreBtn.Text = L.T(Ignored.Is(sel) ? "Stop ignoring" : "Ignore this");
                bool full = sel != null && !string.IsNullOrEmpty(sel.Detail);
                string text = full ? L.T(sel.Title) + ": " + L.T(sel.Detail) : tipText;
                if (hint.Text == text) return;
                hint.Text = text;
                hint.ForeColor = full ? Theme.Text : Theme.Muted;
                Body.PerformLayout();
            };
            Ui.Layout(Body, grid, tiles, mine, hint);
            whole = new Control[] { grid, tiles, mine, hint };
            easy = new EasyPanel(Press, async f => { if (f.Fix != null && f.Sev != Sev.Good) await Run(L.F("Fixing: {0}…", f.Title), () => DoFix(f)); else Main.Open(f); }, (s, e) => ScoreHistoryDialog.Open(this)) { Visible = false };
            Body.Controls.Add(easy); Simple();
        }

        // Simple mode: a few big buttons instead of the list, until somebody asks for the list.
        internal bool Easy { get { return Settings.Simple && !full; } }
        internal EasyPanel EasyView { get { return easy; } }
        internal void Simple()
        {
            bool on = Easy; Body.SuspendLayout(); foreach (var c in whole) c.Visible = !on; easy.Visible = on; if (on) easy.BringToFront(); Body.ResumeLayout(true); Bar.Visible = !on; bigBtn.Visible = Settings.Simple && full; if (on) EasySay();
        }
        void EasySay() { if (easy != null && Easy) easy.Say(findings, Scanned, Scanned ? Fixes.Score(findings) : 0, ring.Trend); }

        // For the help file: makes sure this PC was checked, and waits for a check that's already running.
        internal async Task Ready() { if (!Scanned && !Busy) await Run("Scanning your PC…", Scan); while (!Scanned && Busy && !IsDisposed) await Task.Delay(200); if (!Scanned) throw new InvalidOperationException(L.T("The check didn't finish.")); }

        // What the buttons on top, the big buttons and "What's wrong?" start. The ones that change something ask first.
        internal async void Press(string what)
        {
            if (what == "ask") { AskDialog.Open(Main); return; } if (what == "tools") { ToolsDialog.Open(Main); return; } if (what == "full") { full = true; Simple(); return; }
            if (what == "leave") { Settings.Simple = false; Main.SimpleChanged(); SetStatus("Saved. All tools are shown."); return; }
            if (what == "changes") { var c = ChangesDialog.Open(this); if (c != null) Main.Open(c); return; }
            if (what == "slow")
            {
                var f = SlowDialog.Open(this);
                if (f == null) return;
                // The Overview's own finding for the same fix, when it has one, so its row says "Fixed just now" too.
                var same = f.Fix != null ? findings.FirstOrDefault(x => x.Fix == f.Fix) : null;
                if (f.Fix != null) await Run(L.F("Fixing: {0}…", f.Title), () => DoFix(same ?? f));
                else Main.Open(f);
                return;
            }
            if (what == "tuneup") { if (Main.Current != "overview") Main.Go("overview"); if (!Busy) await Run("Tuning up…", TuneUp); return; } if (what == "scan") { if (!Busy) await Run("Scanning your PC…", Scan); return; }
            var h = MyTools.Get(what); if (h != null) h.Open(Main);
        }

        protected override void OnFirstShow()
        {
            var t = Run("Scanning your PC…", Scan);
        }

        public List<Finding> Findings { get { return findings; } }

        internal ContextMenuStrip Menu(Finding f)
        {
            var m = Lookup.NewMenu();
            if (f.Fix != null && f.Sev != Sev.Good) Lookup.Add(m, L.T(f.FixText), async () => await Run(L.F("Fixing: {0}…", f.Title), () => DoFix(f)), true);
            if (f.Page != null) Lookup.Add(m, L.T("Open ›"), () => Main.Open(f), f.Fix == null);
            if (Ignored.Can(f)) Lookup.Add(m, L.T(Ignored.Is(f) ? "Stop ignoring" : "Ignore this"), ToggleIgnore, false);
            Lookup.Add(m, L.T("Copy text"), () => Lookup.Copy(L.T(f.Title) + ". " + L.T(f.Detail)), false);
            Lookup.Add(m, L.T("Save this list…"), () => SaveList.Ask(grid), false);
            return m;
        }

        internal void ToggleIgnore()
        {
            var f = grid.SelectedRows.Count == 1 ? grid.SelectedRows[0].Tag as Finding : null;
            if (!Ignored.Can(f)) return;
            bool on = !Ignored.Is(f);
            Ignored.Set(f, on);
            Refill();
            UpdateTiles(Main.State);
            SetStatus(on ? L.F("Ignored: {0}. It's at the bottom of the list and doesn't lower your score. It comes back if it gets worse.", L.T(f.Title)) : L.F("Back in the list: {0}.", L.T(f.Title)));
        }

        // New things that start by themselves since about a week ago, once today's list is written down.
        async Task WhatChanged(ScanState st)
        {
            string text = null; DateTime day = DateTime.Today;
            await Task.Run(() =>
            {
                try
                {
                    var d = Changes.Default(Changes.Days(), DateTime.Today);
                    Changes.Remember(st);
                    var now = Changes.Load(DateTime.Today); var old = d.HasValue ? Changes.Load(d.Value) : null;
                    if (now == null || old == null) return;
                    day = d.Value;
                    text = Changes.Summary(Changes.Diff(old, now));
                }
                catch (Exception ex) { Util.Log("What changed: " + ex.Message); }
            });
            if (text == null || IsDisposed || !Scanned || findings.Any(f => f.Page == "dialog:changes")) return;
            findings.Add(new Finding(Sev.Good, "Start-up", L.F("New since {0}: {1}", day.ToString("m", L.Culture), text), "They start by themselves or run in the background. Open shows which ones, so you can switch off what you don't need.", "dialog:changes"));
            Refill();
        }

        public async Task Scan()
        {
            Scanned = false;
            findings.Clear();
            grid.Rows.Clear();
            ring.Set(null, "Scanning…"); EasySay();
            foreach (var t in new[] { tJunk, tUpd, tDrv, tStart }) t.Set("…", Theme.Muted);
            var st = Main.State;
            var steps = Scanner.Steps();
            int done = 0;
            var ui = TaskScheduler.FromCurrentSynchronizationContext();
            var tasks = new List<Task>();
            foreach (var step in steps)
            {
                var s = step;
                tasks.Add(Task.Run(() => s.Run(st)).ContinueWith(t =>
                {
                    done++;
                    List<Finding> res = t.Exception == null ? t.Result
                        : new List<Finding> { new Finding(Sev.Info, s.Name, L.F("Couldn't check {0}", L.T(s.Name).ToLower()), t.Exception.GetBaseException().Message, null) };
                    if (t.Exception != null) Util.Log("Scan step " + s.Name + " failed: " + t.Exception.GetBaseException());
                    findings.AddRange(res);
                    Refill();
                    UpdateTiles(st);
                    SetStatus(L.F("Scanning… {0} of {1} checks finished ({2} done)", done, steps.Count, L.T(s.Name)));
                }, ui));
            }
            await Task.WhenAll(tasks);
            Scanned = true; if (HomePcs.On) { var mine = findings.ToList(); var t = Task.Run(() => HomePcs.Keep(mine)); }   // "All my PCs"
            UpdateTiles(st);
            int score = Fixes.Score(findings);
            var seen = findings.ToList();
            await Task.Run(() => { Scores.Add(score, "scan"); if (!Program.Testing) { Compare.Keep(Compare.Take(st, seen, score)); Warmth.Look(); } });   // for Before and after
            ring.Trend = Scores.Trend(Scores.Load()); EasySay();
            var count = Ignored.Left(findings);
            int bad = count.Count(f => f.Sev >= Sev.Warn), fixable = count.Count(f => f.Sev >= Sev.Info && f.Fix != null);
            var later = WhatChanged(st);
            SetStatus(L.F("Scan finished at {0} — {1}", DateTime.Now.ToString("t", L.Culture), bad == 0 ? L.T("everything looks good.") : L.F("{0} to look at (top of the list).", Util.Plural(bad, "thing", "things"))) +
                      (fixable > 0 ? " " + L.F("{0} a one-click fix, or press Tune up.", Util.Plural(fixable, "has", "have")) : ""));
        }

        void Refill()
        {
            grid.Rows.Clear();
            var left = new HashSet<Finding>(Ignored.Left(findings));
            foreach (var f in findings.OrderBy(f => !left.Contains(f)).ThenByDescending(f => (int)f.Sev).ThenBy(f => f.Fix == null).ThenBy(f => f.Area))
            {
                bool ignored = !left.Contains(f);
                string action = f.Fix != null && f.Sev != Sev.Good ? f.FixText : f.Page != null ? "Open ›" : "";
                int i = grid.Rows.Add("●", f.Area, f.Title, f.Detail, action);
                var row = grid.Rows[i];
                row.Tag = f;
                row.Cells[0].Style.ForeColor = Theme.For(f.Sev);
                row.Cells[0].Style.SelectionForeColor = Theme.For(f.Sev);
                row.Cells[0].ToolTipText = L.T(f.Sev == Sev.Bad ? "Needs fixing" : f.Sev == Sev.Warn ? "Should be looked at" : f.Sev == Sev.Info ? "Good to know" : "All good");
                row.Cells[3].ToolTipText = f.Detail;
                if (f.Fix == null || f.Sev == Sev.Good)
                {
                    row.Cells[ActCol].Style.Font = Theme.Base;
                    row.Cells[ActCol].Style.ForeColor = Theme.Muted;
                    row.Cells[ActCol].Style.SelectionForeColor = Theme.Muted;
                }
                if (f.Page != null) row.Cells[2].ToolTipText = L.T("Double-click to open");
                if (ignored)
                {
                    row.Cells[0].Value = "○";
                    row.Cells[0].ToolTipText = L.T("Ignored: it doesn't count in your score");
                    row.DefaultCellStyle.ForeColor = Theme.Muted;
                    foreach (int c in new[] { 0, ActCol }) { row.Cells[c].Style.ForeColor = row.Cells[c].Style.SelectionForeColor = Theme.Muted; row.Cells[c].Style.Font = c == 0 ? row.Cells[c].Style.Font : Theme.Base; }
                }
            }
            if (grid.Rows.Count > 0) grid.ClearSelection();
        }

        void UpdateTiles(ScanState st)
        {
            if (st.Targets != null)
            {
                long b = Fixes.AutoTargets(st.Targets).Where(t => t.Bytes > 0).Sum(t => t.Bytes);
                tJunk.Set(Util.Size(b), b > 1024L * 1024 * 1024 ? Theme.Warn : Theme.Text);
            }
            if (st.Updates != null) tUpd.Set(st.Updates.Count.ToString(), st.Updates.Count > 0 ? Theme.Warn : Theme.Good);
            if (st.Devices != null)
            {
                int n = st.Devices.Count(d => d.Sev == Sev.Bad) + (st.Wu != null ? st.Wu.Count(w => w.IsDriver) : 0) + (st.Keys != null ? st.Keys.Count(k => k.Sev == Sev.Warn) : 0);
                tDrv.Set(n.ToString(), n > 0 ? Theme.Warn : Theme.Good);
            }
            if (st.Startup != null)
            {
                int n = st.Startup.Count(i => i.Enabled);
                tStart.Set(n.ToString(), n > 12 ? Theme.Warn : Theme.Text);
            }
            if (Scanned)
            {
                // A check that couldn't run (offline, no winget, failed) shows a dash instead of dots.
                if (st.Targets == null) tJunk.Set("—", Theme.Muted);
                if (st.Updates == null) tUpd.Set("—", Theme.Muted);
                if (st.Devices == null) tDrv.Set("—", Theme.Muted);
                if (st.Startup == null) tStart.Set("—", Theme.Muted);
            }
            if (Scanned || findings.Count > 0)
            {
                int sc = Fixes.Score(findings);
                ring.Set(sc, Scanned ? Fixes.ScoreWord(sc) : "Scanning…");
            }
            EasySay();
        }

        // ---- One-click fixes ----

        async Task DoFix(Finding f)
        {
            string fix = f.Fix, err = null, done = null;
            var st = Main.State;
            if (fix == "restart")
            {
                if (!Ask("Restart the PC now?\n\nSave your work and close your apps first. The PC restarts 5 seconds after you press OK.", "Restart")) return;
                await Task.Run(() => Fixes.Restart());
                return;
            }
            if (fix.StartsWith("url:")) { Util.Open(fix.Substring(4)); return; }
            if (fix == "boot-history") { BootHistoryDialog.Open(this); return; }
            if (fix.StartsWith("sec:")) { Security.OpenFix(fix.Substring(4)); return; }
            if (fix.StartsWith("tweak:"))
            {
                var t = Tweaks.Get(fix.Substring(6));
                if (t == null) return;
                if (!Ask(L.F("{0}?\n\n{1}\n\nYou can undo it in History.", L.T(t.Name), L.T(t.Desc)))) return;
                if (!await RestorePointFirst()) return;
                err = await Task.Run(() => Tweaks.Set(t, true, "Overview"));
                done = t.Name + (t.After == "restart" ? " — restart the PC to finish" : t.After == "explorer" ? " — restart Explorer (Windows tidy-up page) to see it" : "");
            }
            else if (fix == "power-balanced")
            {
                err = await Task.Run(() => Tweaks.SetPowerPlan(Tweaks.BalancedGuid, "Balanced", "Overview"));
                done = "Switched to the Balanced power plan";
            }
            else if (fix == "restore-point")
            {
                var rp = await Task.Run(() => Fixes.RestorePoint("Overview"));
                if (!rp.Ok) err = rp.Message; else done = "Restore point created";
            }
            else if (fix == "clean")
            {
                if (st.Targets == null) return;
                var todo = Fixes.AutoTargets(st.Targets).Where(t => t.Bytes != 0).ToList();
                long sum = todo.Where(t => t.Bytes > 0).Sum(t => t.Bytes);
                if (!Ask(L.F("Clean about {0} of junk now?\n\nThe Cleaner's recommended items: temporary files, caches and logs. The Recycle Bin is left alone. Close browsers first for the best result.", Util.Size(sum)))) return;
                long freed = await Task.Run(() => Fixes.Clean(todo, SetStatus, "Overview"));
                done = L.F("Freed {0}", Util.Size(freed));
            }
            else if (fix == "update-apps")
            {
                if (st.Updates == null || st.Updates.Count == 0) return;
                var list = st.Updates.Where(u => Winget.ValidId(u.Id)).ToList();
                if (!Ask(L.F("Update {0} now?", Util.Plural(list.Count, "app", "apps")) + "\n\n" + string.Join(", ", list.Select(u => u.Name).Take(15)) + (list.Count > 15 ? "…" : "") +
                         "\n\n" + L.T("Close them first — an app that's running may fail to update. This can take a while."))) return;
                var log = new StringBuilder();
                int ok = await Task.Run(() => Fixes.UpdateApps(list, SetStatus, log, "Overview"));
                st.Updates = await Task.Run(() => { try { return Winget.ListUpdates(); } catch { return st.Updates; } });
                TextDialog.Show(this, "App updates", log.ToString());
                if (ok < list.Count) err = L.F("{0} of {1} didn't update (details in the window that just closed). Try those from Programs → App updates.", (list.Count - ok), list.Count);
                else done = L.F("Updated {0}", Util.Plural(ok, "app", "apps"));
            }
            else if (fix == "old-packages")
            {
                if (st.Packages == null) return;
                var old = st.Packages.Where(p => p.Old && !p.InUse).ToList();
                if (!Ask(L.F("Remove {0} ({1})?\n\nOnly older copies no device uses. Windows refuses to remove a driver that's in use.", Util.Plural(old.Count, "old driver version", "old driver versions"), Util.Size(old.Where(p => p.Bytes > 0).Sum(p => p.Bytes))))) return;
                if (!await RestorePointFirst()) return;
                var log = new StringBuilder();
                int ok = await Task.Run(() => Fixes.RemoveOldPackages(st.Packages, SetStatus, log, "Overview"));
                TextDialog.Show(this, "Old driver packages", log.ToString());
                done = L.F("Removed {0}", Util.Plural(ok, "old driver package", "old driver packages"));
            }
            else if (fix == "tidy")
            {
                var todo = await Task.Run(() => Fixes.TidyTodo());
                if (todo.Count == 0) return;
                if (!Ask(L.F("Apply {0}?\n\n{1}\n\nEach one can be undone in History. To pick them one by one, use the Windows tidy-up page.", Util.Plural(todo.Count, "recommended tidy-up", "recommended tidy-ups"), string.Join("\n", todo.Select(t => "• " + L.T(t.Name)))))) return;
                if (!await RestorePointFirst()) return;
                var errs = await Task.Run(() => Fixes.ApplyTidy(todo, "Overview"));
                if (errs.Count > 0) err = string.Join("\n", errs); else done = L.F("Applied {0}", Util.Plural(todo.Count, "tidy-up", "tidy-ups")) + (todo.Any(t => t.After == "explorer") ? " — " + L.T("restart Explorer (Windows tidy-up page) to see them all") : "");
            }
            else return;

            if (err != null) { Tell(L.F("That didn't work:\n\n{0}", err)); return; }
            f.Sev = Sev.Good;
            f.Detail = L.F("Fixed just now. {0}", (done ?? ""));
            f.Fix = null;
            Refill();
            UpdateTiles(st);
            SetStatus("✓ " + (done ?? L.T("Done")) + ". " + L.T("Undo it in History if you change your mind."));
        }

        // ---- Tune up ----

        async Task TuneUp()
        {
            if (!Scanned) await Scan();
            int before = Fixes.Score(findings);
            using (var d = new TuneUpDialog(Main.State, before))
            {
                d.ShowDialog(this);
                if (!d.Ran) return;
            }
            await Scan();
            int after = Fixes.Score(findings);
            SetStatus(L.F("Tune up finished. Health score {0} → {1}. Every change is in History.", before, after));
            if (Ask(L.F("Tune up finished.\n\nHealth score: {0} → {1} ({2}).\n\nSome things (like a restart waiting, or apps that need updates done by hand) are still in the list. Every change is in History.", before, after, L.T(Fixes.ScoreWord(after))) + "\n\n" + L.T("See what changed, before and after?"), "Tune up")) CompareDialog.Open(this);
        }

        // ---- Report ----

        async Task SaveReport()
        {
            if (!Scanned) await Scan();
            var list = findings.ToList();
            var st = Main.State;
            int score = Fixes.Score(list);
            string html = await Task.Run(() => HtmlReport.Build(list, st, score));
            string name = Environment.MachineName + " " + DateTime.Now.ToString("yyyy-MM-dd HHmm") + ".html";
            string path = HtmlReport.Keep(html, name);
            SetStatus(L.F("Report saved: {0}", path));
            Util.Open(path);
        }
    }
}
