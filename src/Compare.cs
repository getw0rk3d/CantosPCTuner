using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // The numbers of one full scan of the Overview. A number that wasn't measured is left out.
    class Snap
    {
        public DateTime When; public readonly Dictionary<string, double> Of = new Dictionary<string, double>();
        internal string Line { get { return When.ToString("o", CultureInfo.InvariantCulture) + "\t" + string.Join("\t", Of.Select(k => k.Key + "=" + k.Value.ToString("R", CultureInfo.InvariantCulture))); } }
        internal static Snap Parse(string line)
        {
            var f = line.Split('\t'); DateTime t; if (!DateTime.TryParse(f[0], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t)) return null; var s = new Snap { When = t }; double v;
            foreach (var x in f.Skip(1)) { int i = x.IndexOf('='); if (i > 0 && double.TryParse(x.Substring(i + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) s.Of[x.Substring(0, i)] = v; } return s.Of.Count == 0 ? null : s;
        }
    }

    // History → Before and after: what the changes did, in numbers. Every full scan leaves a line, so there's nothing to prepare.
    static class Compare
    {
        internal class Row { public string What, Before, After, Change; public int Better; }   // Better: 1 better, -1 worse, 0 the same or not to say
        static string FilePath { get { return Path.Combine(Util.AppDir, "compare.txt"); } }

        internal static List<Snap> Load() { try { return File.Exists(FilePath) ? File.ReadAllLines(FilePath, Encoding.UTF8).Select(Snap.Parse).Where(s => s != null).OrderBy(s => s.When).ToList() : new List<Snap>(); } catch (IOException) { return new List<Snap>(); } }
        internal static void Keep(Snap s) { try { var l = Load(); l.Add(s); Directory.CreateDirectory(Util.AppDir); File.WriteAllLines(FilePath, l.Skip(Math.Max(0, l.Count - 200)).Select(x => x.Line), Encoding.UTF8); } catch (Exception ex) { Util.Log("Before and after: " + ex.Message); } }

        internal static Snap Take(ScanState st, List<Finding> findings, int score)
        {
            var s = new Snap { When = DateTime.Now }; s.Of["score"] = score; s.Of["fix"] = Ignored.Left(findings).Count(f => f.Sev >= Sev.Warn);
            if (st.Targets != null) s.Of["junk"] = Fixes.AutoTargets(st.Targets).Where(t => t.Bytes > 0).Sum(t => t.Bytes); if (st.Startup != null) s.Of["start"] = st.Startup.Count(i => i.Enabled); if (st.Programs != null) s.Of["programs"] = st.Programs.Count; if (st.Updates != null) s.Of["updates"] = st.Updates.Count;
            try { s.Of["free"] = new DriveInfo(Util.W.Substring(0, 3)).AvailableFreeSpace; } catch (IOException) { } var b = Health.LastBoot(); if (b != null) { s.Of["boot"] = b.Item1; s.Of["bootAt"] = b.Item3.ToUniversalTime().Ticks; } return s;
        }

        // up: more is better. least: a smaller difference isn't worth a word.
        internal static List<Row> Rows(Snap a, Snap b, List<SpeedMark> speed, List<WebMark> web)
        {
            var l = new List<Row>(); Func<double, string> count = v => v.ToString("N0", L.Culture), size = v => Util.Size((long)v), secs = v => L.F("{0} s", (v / 1000).ToString("0.#", L.Culture));
            Action<string, double?, double?, Func<double, string>, bool, double> add = (what, x, y, show, up, least) =>
            {
                if (!x.HasValue && !y.HasValue) return; double d = x.HasValue && y.HasValue ? y.Value - x.Value : 0; bool same = Math.Abs(d) < least; string change = !x.HasValue || !y.HasValue ? "" : same ? L.T("the same") : (d > 0 ? "+" : "−") + show(Math.Abs(d));
                l.Add(new Row { What = L.T(what), Before = x.HasValue ? show(x.Value) : "—", After = y.HasValue ? show(y.Value) : "—", Change = change, Better = change.Length == 0 || same ? 0 : d > 0 == up ? 1 : -1 });
            };
            Func<Snap, string, double?> of = (s, k) => { double v; return s.Of.TryGetValue(k, out v) ? v : (double?)null; }; double? oldBoot = of(a, "boot"), newBoot = of(b, "boot"); bool restarted = of(a, "bootAt") != of(b, "bootAt");
            add("Health score", of(a, "score"), of(b, "score"), count, true, 1); add("Things to look at", of(a, "fix"), of(b, "fix"), count, false, 1); add("Free on the Windows drive", of(a, "free"), of(b, "free"), size, true, 50 << 20); add("Junk to clean", of(a, "junk"), of(b, "junk"), size, false, 50 << 20);
            add("Start-up apps that are on", of(a, "start"), of(b, "start"), count, false, 1); add("Time to start Windows", oldBoot, restarted ? newBoot : null, secs, false, 1000); add("Programs", of(a, "programs"), of(b, "programs"), count, false, 1); add("Apps with updates", of(a, "updates"), of(b, "updates"), count, false, 1);
            var s1 = speed.LastOrDefault(m => m.When <= a.When); var s2 = speed.LastOrDefault(m => m.When > a.When && m.When <= b.When.AddDays(1)); if (s1 == null) { s1 = speed.FirstOrDefault(m => m.When > a.When && m.When <= b.When); if (s1 == s2) s1 = null; } bool drive = s1 == null || s2 == null || s1.Drive == s2.Drive; Func<SpeedMark, Func<SpeedMark, double?>, double?> sp = (m, f) => m == null ? null : f(m);
            if (s1 != null || s2 != null) { add("Processor speed (points)", sp(s1, m => m.All), sp(s2, m => m.All), count, true, 50); add("Memory speed (GB/s)", sp(s1, m => m.Memory), sp(s2, m => m.Memory), v => v.ToString("0.#", L.Culture), true, 2); if (drive) add("Drive speed, reading (MB/s)", sp(s1, m => m.Read), sp(s2, m => m.Read), count, true, 100); }
            var w1 = web.LastOrDefault(m => m.When <= a.When); var w2 = web.LastOrDefault(m => m.When > a.When && m.When <= b.When.AddDays(1)); if (w1 != null || w2 != null) { Func<double, string> net = v => L.F("{0} Mbps", v.ToString("0", L.Culture)); add("Internet, download", w1 == null ? (double?)null : w1.Down, w2 == null ? (double?)null : w2.Down, net, true, 10); add("Internet, upload", w1 == null ? (double?)null : w1.Up, w2 == null ? (double?)null : w2.Up, net, true, 5); }
            return l;
        }

        internal static List<HistoryEntry> Between(Snap a, Snap b) { return History.Load().Where(h => h.When >= a.When && h.When <= b.When && !h.Undone).OrderBy(h => h.When).ToList(); }

        static string H(string s) { return WebUtility.HtmlEncode(s ?? ""); }
        internal static string Html(Snap a, Snap b, List<Row> rows, List<HistoryEntry> made)
        {
            var sb = new StringBuilder(HtmlReport.Head(L.T("Before and after:") + " " + Environment.MachineName)); sb.Append("<h1>" + H(L.T("Before and after:") + " " + Environment.MachineName) + "</h1><div class=\"sub\">" + H(L.F("Made by Cantos PC Tuner {0} on {1}", Updater.CurrentText, DateTime.Now.ToString("f", L.Culture))) + "</div>");
            sb.Append("<table style=\"margin-top:18px\"><tr><th></th><th>" + H(L.T("Before")) + "<br>" + H(a.When.ToString("g", L.Culture)) + "</th><th>" + H(L.T("After")) + "<br>" + H(b.When.ToString("g", L.Culture)) + "</th><th>" + H(L.T("Difference")) + "</th></tr>");
            foreach (var r in rows) sb.Append("<tr><td>" + H(r.What) + "</td><td>" + H(r.Before) + "</td><td><b>" + H(r.After) + "</b></td><td>" + (r.Change.Length == 0 ? "" : "<span class=\"tag " + (r.Better > 0 ? "good" : r.Better < 0 ? "warn" : "info") + "\">" + H(r.Change) + "</span>") + "</td></tr>"); sb.Append("</table>");
            if (made.Count > 0) { sb.Append("<h2>" + H(L.T("What was changed in between")) + "</h2><table><tr><th>" + H(L.T("When")) + "</th><th>" + H(L.T("Change")) + "</th></tr>"); foreach (var h in made.Take(200)) sb.Append("<tr><td>" + H(h.When.ToString("g", L.Culture)) + "</td><td>" + H(L.T(h.Title)) + "</td></tr>"); sb.Append("</table>"); } return sb.Append("</main></body></html>").ToString();
        }
    }

    class CompareDialog : ListDialog
    {
        readonly ComboBox from, to; readonly Button save; readonly List<Snap> all; readonly List<SpeedMark> speed = Speed.Load(); readonly List<WebMark> web = WebSpeed.Load(); bool filling;
        public static void Open(IWin32Window owner) { using (var d = new CompareDialog(Compare.Load())) d.ShowDialog(owner); }
        internal CompareDialog(List<Snap> all) : this(all, Ui.Combo(230), Ui.Combo(230)) { }
        CompareDialog(List<Snap> all, ComboBox from, ComboBox to) : base("Before and after", 760, 560, "What cleaning, tidying and updating did for this PC, in numbers. Every full scan on the Overview is kept, so you can compare any two of them.",
            "Speeds come from the tests under Repair → Test this PC and from Internet speed: run them before and after to see them here. The start-up time needs a restart in between, and the program running as administrator.", Strip(Word("Before"), from, Word("After"), to))
        {
            this.all = all; this.from = from; this.to = to; from.AccessibleName = L.T("Before"); to.AccessibleName = L.T("After"); Ui.Col(grid, "What", 36); foreach (var h in new[] { "Before", "After", "Difference" }) Ui.Col(grid, h, 20); foreach (DataGridViewColumn c in grid.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
            foreach (var s in all) { string t = s.When.ToString("g", L.Culture) + "  (" + s.Of["score"].ToString("0", L.Culture) + ")"; from.Items.Add(t); to.Items.Add(t); } save = Ui.Btn("Save as a report", (s, e) => Save(), true); foot.Controls.Add(save); save.Enabled = all.Count > 1;
            if (all.Count < 2) { from.Enabled = to.Enabled = false; Tell(Sev.Info, L.T(all.Count == 0 ? "There's no scan yet. Open the Overview: every full scan is kept from now on." : "One scan so far. Change something, press Scan again on the Overview, and compare here.")); return; }
            filling = true; to.SelectedIndex = all.Count - 1; int i = all.FindLastIndex(all.Count - 2, s => (all[all.Count - 1].When - s.When).TotalMinutes > 3); from.SelectedIndex = Math.Max(0, i); filling = false; from.SelectedIndexChanged += (s, e) => Fill(); to.SelectedIndexChanged += (s, e) => Fill(); Fill();
        }

        void Fill()
        {
            if (filling) return; grid.Rows.Clear(); var a = all[from.SelectedIndex]; var b = all[to.SelectedIndex]; save.Enabled = b.When > a.When; if (b.When <= a.When) { Tell(Sev.Warn, L.T("Choose a scan for \"After\" that's newer than the one for \"Before\".")); return; } var rows = Compare.Rows(a, b, speed, web);
            foreach (var r in rows) { int i = grid.Rows.Add(r.What, r.Before, r.After, r.Change); var c = grid.Rows[i].Cells[3].Style; c.ForeColor = c.SelectionForeColor = r.Better > 0 ? Theme.Good : r.Better < 0 ? Theme.Warn : Theme.Muted; if (r.Better != 0) c.Font = Theme.Bold; } grid.ClearSelection();
            int up = rows.Count(r => r.Better > 0), down = rows.Count(r => r.Better < 0), made = Compare.Between(a, b).Count; Tell(up > down ? Sev.Good : Sev.Info, L.F("{0} better, {1} worse.", up, down) + " " + L.F("{0} in between.", L.Plural(made, "change", "changes")));
        }

        void Save()
        {
            var a = all[from.SelectedIndex]; var b = all[to.SelectedIndex]; string path = HtmlReport.Keep(Compare.Html(a, b, Compare.Rows(a, b, speed, web), Compare.Between(a, b)), Environment.MachineName + " " + L.T("before and after") + " " + DateTime.Now.ToString("yyyy-MM-dd HHmm") + ".html"); Tell(Sev.Good, L.F("Report saved: {0}", path)); if (Power.Armed) Util.Open(path);
        }
    }
}
