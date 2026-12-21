using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // Security check-up and browser extensions. Everything here only reads; the Action buttons open the
    // Windows (or browser) page where the setting is changed.
    class SecurityPage : Page
    {
        readonly TabStrip tabs;
        readonly DataGridView gChk, gExt, gUse;
        List<Finding> checks;
        List<BrowserExt> exts;
        List<DeviceUse> uses;

        public SecurityPage() : base("Security", "Check Windows' protections, old programs with security holes, and the extensions in your browsers")
        {
            tabs = new TabStrip(Body);

            // ---- Check-up ----
            var p0 = new Panel { BackColor = Theme.Bg };
            var bar0 = Ui.Toolbar();
            Act(bar0, "Check again", LoadChecks, true, "Checking security…");
            bar0.Controls.Add(Ui.Btn("Quick virus scan", (s, e) => OpenScan()));
            bar0.Controls.Add(Ui.Btn("Open Windows Security", (s, e) => Util.Open("windowsdefender:")));
            gChk = Ui.Grid();
            gChk.MultiSelect = false;
            var dot = Ui.Col(gChk, "", 4);
            dot.AutoSizeMode = DataGridViewAutoSizeColumnMode.None; dot.Width = Ui.S(34); dot.SortMode = DataGridViewColumnSortMode.NotSortable;
            dot.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            dot.DefaultCellStyle.Font = new Font("Segoe UI", 12f);
            Ui.Tr(Ui.Col(gChk, "Area", L.Es ? 21 : 15));
            Ui.Tr(Ui.Col(gChk, "Result", 34));
            Ui.Tr(Ui.Col(gChk, "What to do / details", L.Es ? 58 : 62));
            var act = Ui.Tr(Ui.Col(gChk, "Action", L.Es ? 15 : 12));
            act.DefaultCellStyle.Font = Theme.Bold; act.DefaultCellStyle.ForeColor = Theme.Accent; act.DefaultCellStyle.SelectionForeColor = Theme.Accent;
            act.SortMode = DataGridViewColumnSortMode.NotSortable;
            gChk.RowTemplate.Height = Ui.S(34);
            gChk.CellClick += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex != act.Index) return;
                var f = gChk.Rows[e.RowIndex].Tag as Finding;
                if (f != null) Do(f);
            };
            gChk.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex == act.Index) return;
                var f = gChk.Rows[e.RowIndex].Tag as Finding;
                if (f != null && f.Page != null) Main.Open(f);
            };
            gChk.CellMouseEnter += (s, e) =>
                gChk.Cursor = e.RowIndex >= 0 && e.ColumnIndex == act.Index && !string.IsNullOrEmpty(gChk.Rows[e.RowIndex].Cells[act.Index].Value as string) ? Cursors.Hand : Cursors.Default;
            var hint0 = Ui.Hint("These checks only read Windows' settings and change nothing. An Action opens the Windows page where you can change that setting yourself.");
            Ui.Layout(p0, gChk, bar0, hint0);
            tabs.Add("Check-up", p0);

            // ---- Browser extensions ----
            var p1 = new Panel { BackColor = Theme.Bg };
            var bar1 = Ui.Toolbar();
            Act(bar1, "Open in browser", OpenExt, true, "Opening…");
            Act(bar1, "Refresh", LoadExts, false, "Reading browser extensions…");
            gExt = Ui.Grid();
            Ui.Filter(bar1, gExt);
            gExt.MultiSelect = false;
            var d1 = Ui.Col(gExt, "", 4);
            d1.AutoSizeMode = DataGridViewAutoSizeColumnMode.None; d1.Width = Ui.S(34); d1.SortMode = DataGridViewColumnSortMode.NotSortable;
            d1.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            d1.DefaultCellStyle.Font = new Font("Segoe UI", 12f);
            Ui.Col(gExt, "Extension", 28);
            Ui.Col(gExt, "Browser", 26);
            Ui.Tr(Ui.Col(gExt, "Where it's from", 32));
            Ui.Tip(Ui.Tr(Ui.Col(gExt, "Can read", 14)), "Which websites the extension can see and change. All websites is normal for ad blockers and password managers, and a lot of trust for anything else.");
            Ui.Tr(Ui.Col(gExt, "Status", 8));
            Ui.Col(gExt, "Version", 10);
            Lookup.Attach(gExt, 1, -1, L.T("browser extension"));
            gExt.CellDoubleClick += async (s, e) => { if (e.RowIndex >= 0) await Run("Opening…", OpenExt); };
            var hint1 = Ui.Hint("Extensions that aren't from the browser's own store, or that another program added, are the ones adware and data thieves use. \"All websites\" means it can read and change every page you visit. Remove one in the browser: select it and press Open in browser.");
            Ui.Layout(p1, gExt, bar1, hint1);
            tabs.Add("Browser extensions", p1);

            // ---- Camera, microphone and location ----
            var p2 = new Panel { BackColor = Theme.Bg };
            var bar2 = Ui.Toolbar();
            Act(bar2, "Refresh", LoadUses, false, "Reading which apps used them…");
            bar2.Controls.Add(Ui.Btn("Open privacy settings", (s, e) =>
            {
                var u = Ui.Selected<DeviceUse>(gUse).FirstOrDefault();
                Util.Open(Privacy.Settings(u == null ? "webcam" : u.Capability));
            }, true));
            bar2.Controls.Add(Ui.Btn("Open file location", (s, e) =>
            {
                var u = Ui.Selected<DeviceUse>(gUse).FirstOrDefault();
                if (u == null || u.Path == null || !System.IO.File.Exists(u.Path)) { SetStatus("Select a desktop program in the list first (Store apps have no file to show)."); return; }
                Util.ShowInExplorer(u.Path);
            }));
            gUse = Ui.Grid();
            Ui.Filter(bar2, gUse);
            gUse.MultiSelect = false;
            Ui.Col(gUse, "App", 30);
            Ui.Tr(Ui.Col(gUse, "Used", 13));
            var lu = Ui.Tr(Ui.Col(gUse, "Last used", 16)); lu.SortMode = DataGridViewColumnSortMode.NotSortable;
            Ui.Tip(Ui.Tr(Ui.Col(gUse, "Allowed", 10)), "Whether Windows still lets it use the camera, microphone or location (Open privacy settings to change it).");
            Ui.Col(gUse, "Program file", 40);
            Lookup.Attach(gUse, 0, 4, null);
            var hint2 = Ui.Hint("Windows records every app that turns on the camera or microphone or asks where you are. Something you don't recognise, or \"In use now\" when you aren't on a call, is worth a look: block it in the privacy settings.");
            Ui.Layout(p2, gUse, bar2, hint2);
            tabs.Add("Camera & microphone", p2);

            tabs.Changed += i =>
            {
                if (Busy) return;
                if (i == 1 && exts == null) { var t = Run("Reading browser extensions…", LoadExts); }
                if (i == 2 && uses == null) { var t = Run("Reading which apps used them…", LoadUses); }
            };
        }

        public override void ShowTab(int i) { tabs.Select(i); }

        protected override void OnFirstShow()
        {
            var t = Run("Checking security…", LoadChecks);
        }

        // ---------- Check-up ----------

        async Task LoadChecks()
        {
            var progs = Main.State.Programs;
            checks = await Task.Run(() => Security.Checks(progs, true));
            gChk.Rows.Clear();
            foreach (var f in checks.OrderByDescending(f => (int)f.Sev).ThenBy(f => f.Fix == null))
            {
                string action = f.Fix != null ? f.FixText : f.Page != null ? "Open ›" : "";
                int i = gChk.Rows.Add("●", f.Area, f.Title, f.Detail, action);
                var row = gChk.Rows[i];
                row.Tag = f;
                row.Cells[0].Style.ForeColor = row.Cells[0].Style.SelectionForeColor = Theme.For(f.Sev);
                row.Cells[0].ToolTipText = L.T(f.Sev == Sev.Bad ? "Needs fixing" : f.Sev == Sev.Warn ? "Should be looked at" : f.Sev == Sev.Info ? "Good to know" : "All good");
                row.Cells[3].ToolTipText = L.T(f.Detail);
                if (f.Fix == null && f.Page == null)
                {
                    row.Cells[4].Style.Font = Theme.Base;
                    row.Cells[4].Style.ForeColor = row.Cells[4].Style.SelectionForeColor = Theme.Muted;
                }
            }
            if (gChk.Rows.Count > 0) gChk.ClearSelection();
            int bad = checks.Count(f => f.Sev >= Sev.Warn), info = checks.Count(f => f.Sev == Sev.Info);
            SetStatus(bad == 0 ? L.F("{0} checked: nothing needs fixing.", Util.Plural(checks.Count, "thing", "things")) + (info > 0 ? " " + L.F("{0} worth knowing.", Util.Plural(info, "note", "notes")) : "")
                               : L.F("{0} checked: {1} to look at (top of the list).", Util.Plural(checks.Count, "thing", "things"), bad));
        }

        void OpenScan()
        {
            DefenderDialog.Open(this);
            if (!Busy) { var t = Run("Checking security…", LoadChecks); }   // the "last virus scan" line
        }

        void Do(Finding f)
        {
            if (f.Fix == "sec:scan") OpenScan();
            else if (f.Fix != null && f.Fix.StartsWith("sec:")) Security.OpenFix(f.Fix.Substring(4));
            else if (f.Fix != null && f.Fix.StartsWith("url:")) Util.Open(f.Fix.Substring(4));
            else if (f.Page != null) Main.Open(f);
        }

        // ---------- Browser extensions ----------

        async Task LoadExts()
        {
            exts = await Task.Run(() => Extensions.List());
            gExt.Rows.Clear();
            foreach (var x in exts.OrderByDescending(x => (int)x.Sev).ThenBy(x => x.Browser).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                string browser = x.Browser + (exts.Any(o => o.Browser == x.Browser && o.Profile != x.Profile) ? " (" + x.Profile + ")" : "");
                int i = gExt.Rows.Add("●", x.Name, browser, x.From, x.Reach, x.Enabled ? "On" : "Off", x.Version);
                var row = gExt.Rows[i];
                row.Tag = x;
                row.Cells[0].Style.ForeColor = row.Cells[0].Style.SelectionForeColor = Theme.For(x.Sev);
                row.Cells[0].ToolTipText = L.T(x.Sev == Sev.Good ? "From the official store" : x.Sev == Sev.Info ? "Good to know" : "Check that you added this yourself");
                row.Cells[1].ToolTipText = x.Id;
                if (x.Reach == "All websites") row.Cells[4].Style.ForeColor = Theme.Warn;
                if (!x.Enabled) foreach (int c in new[] { 1, 2, 5 }) row.Cells[c].Style.ForeColor = Theme.Muted;
            }
            if (gExt.Rows.Count > 0) gExt.ClearSelection();
            Ui.Empty(gExt, "No extensions found in Chrome, Edge, Brave, Vivaldi or Firefox.", false);
            int browsers = exts.Select(x => x.Browser).Distinct().Count(), odd = exts.Count(x => x.Sev == Sev.Warn);
            if (exts.Count == 0) SetStatus("No extensions found in Chrome, Edge, Brave, Vivaldi or Firefox.");
            else SetStatus(L.F("{0} in {1}.", Util.Plural(exts.Count, "extension", "extensions"), Util.Plural(browsers, "browser", "browsers")) + " " +
                           (odd == 0 ? L.T("All of them come from an official store.") : L.F("{0} to check (top of the list).", Util.Plural(odd, "isn't from an official store", "aren't from an official store"))));
        }

        // ---------- Camera, microphone and location ----------

        async Task LoadUses()
        {
            uses = await Task.Run(() => Privacy.List());
            gUse.Rows.Clear();
            var now = DateTime.Now;
            foreach (var u in uses)
            {
                int i = gUse.Rows.Add(u.App, u.What, Privacy.When(u, now), u.Allowed == "Deny" ? "No" : "Yes", u.Path ?? L.T("Store app"));
                var row = gUse.Rows[i];
                row.Tag = u;
                if (u.InUse) row.Cells[2].Style.ForeColor = Theme.Warn;
                if (u.Allowed == "Deny") row.DefaultCellStyle.ForeColor = Theme.Muted;
                row.Cells[4].ToolTipText = u.Path ?? "";
            }
            if (gUse.Rows.Count > 0) gUse.ClearSelection();
            int live = uses.Count(u => u.InUse), week = uses.Count(u => u.Last.HasValue && u.Last.Value > now.AddDays(-7));
            SetStatus(uses.Count == 0 ? "No app has used the camera, microphone or location." :
                (live > 0 ? L.F("{0} right now.", Util.Plural(live, "app is using one", "apps are using one")) + " " : "") +
                L.F("{0} in the last 7 days.", Util.Plural(week, "use", "uses")));
        }

        async Task OpenExt()
        {
            var x = Ui.Selected<BrowserExt>(gExt).FirstOrDefault();
            if (x == null) { SetStatus("Pick an extension in the list first."); return; }
            string err = await Task.Run(() => Extensions.Open(x));
            if (err != null) Tell(err);
            else SetStatus(L.F("Opened {0} in {1}. Remove or turn it off there.", x.Name, x.Browser));
        }
    }
}
