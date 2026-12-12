using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // One click: restore point, clean, update apps, remove old drivers, recommended tidy-ups. You pick the steps first.
    class TuneUpDialog : Form
    {
        readonly ScanState st;
        readonly ConsoleBox box;
        readonly Button start, close;
        readonly Label progress;
        readonly CheckBox cRestore, cClean, cUpdate, cDrivers, cTidy;
        readonly List<CleanTarget> cleanList;
        readonly List<AppUpdate> updList;
        readonly List<DriverPackage> oldPkgs;
        List<Tweak> tidyList = new List<Tweak>();
        bool running;
        public bool Ran;

        public TuneUpDialog(ScanState state, int score)
        {
            st = state;
            Text = "Tune up"; BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            Size = new Size(Math.Min(Ui.S(780), wa.Width - 40), Math.Min(Ui.S(640), wa.Height - 40));
            StartPosition = FormStartPosition.CenterParent; MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
            Padding = new Padding(Ui.S(18));

            cleanList = st.Targets != null ? Fixes.AutoTargets(st.Targets).Where(t => t.Bytes != 0).ToList() : new List<CleanTarget>();
            long junk = cleanList.Where(t => t.Bytes > 0).Sum(t => t.Bytes);
            updList = st.Updates != null ? st.Updates.Where(u => Winget.ValidId(u.Id)).ToList() : new List<AppUpdate>();
            oldPkgs = st.Packages != null ? st.Packages.Where(p => p.Old && !p.InUse).ToList() : new List<DriverPackage>();

            var head = Ui.Lbl("Health score now: " + score + " (" + Fixes.ScoreWord(score) + "). Pick what to do, then press Start. Every change is listed in History.", Theme.Sub, Theme.Text);
            head.Dock = DockStyle.Top; head.AutoSize = false; head.Height = Ui.S(30);

            var list = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Theme.Bg, Padding = new Padding(0, 0, 0, Ui.S(8)) };
            cRestore = Step(list, "Create a restore point first", Util.IsAdmin ? "A safety net: System Restore can take the PC back to this moment." : "Needs administrator (use \"Restart as administrator\").", Util.IsAdmin, Util.IsAdmin);
            cClean = Step(list, "Clean junk (" + Util.Size(junk) + ")", cleanList.Count > 0 ? "The Cleaner's recommended items: temporary files, caches, logs. The Recycle Bin is left alone." : "Nothing to clean.", cleanList.Count > 0, cleanList.Count > 0);
            bool online = Net.Online();
            cUpdate = Step(list, "Update apps (" + updList.Count + ")", updList.Count > 0 ? string.Join(", ", updList.Select(u => u.Name).Take(6)) + (updList.Count > 6 ? "…" : "") + ". Close those apps first." : online ? "All apps are up to date." : Net.NoInternet + ".", updList.Count > 0 && online, updList.Count > 0 && online);
            cDrivers = Step(list, "Remove old driver versions (" + oldPkgs.Count + ")", !Util.IsAdmin ? "Needs administrator." : oldPkgs.Count > 0 ? "Older copies no device uses (" + Util.Size(oldPkgs.Where(p => p.Bytes > 0).Sum(p => p.Bytes)) + ")." : "None stored.", Util.IsAdmin && oldPkgs.Count > 0, Util.IsAdmin && oldPkgs.Count > 0);
            cTidy = Step(list, "Apply recommended Windows tidy-ups", "Reading…", false, false);

            progress = Ui.Lbl("", Theme.Base, Theme.Muted);
            progress.Dock = DockStyle.Top; progress.AutoSize = false; progress.Height = Ui.S(24); progress.AutoEllipsis = true;
            box = new ConsoleBox { Dock = DockStyle.Fill };

            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(10), 0, 0) };
            close = Ui.Btn("Close", (s, e) => Close());
            start = Ui.Btn("Start", async (s, e) => await Go(), true);
            bar.Controls.Add(close); bar.Controls.Add(start);
            Controls.Add(box); Controls.Add(progress); Controls.Add(list); Controls.Add(head); Controls.Add(bar);
            FormClosing += (s, e) => { if (running) { e.Cancel = true; progress.Text = "Wait for the current step to finish."; } };

            Shown += async (s, e) =>
            {
                tidyList = await Task.Run(() => Fixes.TidyTodo());
                cTidy.Enabled = tidyList.Count > 0; cTidy.Checked = tidyList.Count > 0;
                cTidy.Text = "Apply recommended Windows tidy-ups (" + tidyList.Count + ")";
                var sub = cTidy.Tag as Label;
                if (sub != null) sub.Text = tidyList.Count > 0 ? string.Join(", ", tidyList.Select(t => t.Name).Take(4)) + (tidyList.Count > 4 ? "…" : "") : "Already done.";
            };
        }

        static CheckBox Step(Control parent, string text, string sub, bool on, bool enabled)
        {
            var c = Ui.Chk(text, on);
            c.Font = Theme.Bold; c.Enabled = enabled; c.Margin = new Padding(0, Ui.S(6), 0, 0);
            var l = Ui.Lbl(sub, Theme.Base, Theme.Muted);
            l.Margin = new Padding(Ui.S(20), 0, 0, Ui.S(2));
            l.MaximumSize = new Size(Ui.S(700), 0);
            c.Tag = l;
            parent.Controls.Add(c); parent.Controls.Add(l);
            return c;
        }

        void Say(string s) { box.Line(s); }
        void Progress(string s) { if (InvokeRequired) BeginInvoke(new Action(() => progress.Text = s)); else progress.Text = s; }

        async Task Go()
        {
            var steps = new[] { cRestore, cClean, cUpdate, cDrivers, cTidy }.Where(c => c.Checked && c.Enabled).ToList();
            if (steps.Count == 0) { progress.Text = "Tick at least one step."; return; }
            running = true; Ran = true;
            start.Enabled = false; close.Enabled = false;
            foreach (var c in new[] { cRestore, cClean, cUpdate, cDrivers, cTidy }) c.Enabled = false;
            int n = 0;
            try
            {
                if (cRestore.Checked && steps.Contains(cRestore))
                {
                    Progress("Step " + (++n) + " of " + steps.Count + ": creating a restore point (can take a minute)…");
                    string msg = await Task.Run(() => Fixes.RestorePoint("Tune up"));
                    Say("Restore point: " + msg);
                    if (!msg.StartsWith("Restore point created") && !msg.StartsWith("Note:") &&
                        MessageBox.Show(this, "The restore point wasn't created:\n" + msg + "\n\nCarry on without it?", "Tune up", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    { Say("Stopped."); return; }
                }
                if (steps.Contains(cClean))
                {
                    Progress("Step " + (++n) + " of " + steps.Count + ": cleaning junk…");
                    long freed = await Task.Run(() => Fixes.Clean(cleanList, s => Progress("Step " + n + " of " + steps.Count + ": " + s), "Tune up"));
                    Say("✓ Cleaned junk: freed " + Util.Size(freed) + ".");
                }
                if (steps.Contains(cTidy))
                {
                    Progress("Step " + (++n) + " of " + steps.Count + ": applying tidy-ups…");
                    var errs = await Task.Run(() => Fixes.ApplyTidy(tidyList, "Tune up"));
                    Say("✓ Tidy-ups: " + (tidyList.Count - errs.Count) + " of " + tidyList.Count + " applied." + (errs.Count > 0 ? "\n  " + string.Join("\n  ", errs) : ""));
                    if (tidyList.Any(t => t.After == "explorer")) Say("  Some show after Explorer restarts or you sign out.");
                }
                if (steps.Contains(cDrivers))
                {
                    Progress("Step " + (++n) + " of " + steps.Count + ": removing old driver versions…");
                    var log = new StringBuilder();
                    int ok = await Task.Run(() => Fixes.RemoveOldPackages(oldPkgs, s => Progress("Step " + n + " of " + steps.Count + ": " + s), log, "Tune up"));
                    Say("✓ Old drivers: removed " + ok + " of " + oldPkgs.Count + ".");
                }
                if (steps.Contains(cUpdate))
                {
                    Progress("Step " + (++n) + " of " + steps.Count + ": updating apps…");
                    var log = new StringBuilder();
                    int ok = await Task.Run(() => Fixes.UpdateApps(updList, s => Progress("Step " + n + " of " + steps.Count + ": " + s), log, "Tune up"));
                    foreach (var l in log.ToString().Split('\n').Where(x => x.StartsWith("✓") || x.StartsWith("✗"))) Say("  " + l.TrimEnd('\r'));
                    Say((ok == updList.Count ? "✓" : "•") + " Apps: updated " + ok + " of " + updList.Count + ".");
                }
                Progress("Finished. Press Close to rescan and see the new health score.");
                Say("\nAll done. Press Close to rescan.");
            }
            catch (Exception ex) { Say("Stopped by an error: " + ex.Message); Util.Log("Tune up error: " + ex); }
            finally
            {
                running = false;
                close.Enabled = true;
                close.Text = "Close and rescan";
                AcceptButton = close;
            }
        }
    }
}
