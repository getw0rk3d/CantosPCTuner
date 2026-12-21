using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // Overview → What changed?: what was added to this PC, removed or switched since an earlier day. Once a day the app
    // writes down the names of the programs, start-up apps, services and scheduled tasks (Microsoft's own left out) and
    // compares them later. Only names, versions and the program's file are kept, never a full command line: those can
    // hold keys or tokens. The lists stay on this PC.
    static class Changes
    {
        public const int KeepDays = 60;
        public static readonly string[] Kinds = { "Start-up app", "Service", "Scheduled task", "Program" };

        public class Entry { public string Kind, Key, Name, State = "", File = "", Company = ""; }

        // One day's lists. Kinds that couldn't be read are missing from Read, so they're never taken for "removed".
        public class Snap
        {
            public DateTime When;
            public bool Admin;
            public HashSet<string> Read = new HashSet<string>();
            public List<Entry> Items = new List<Entry>();
        }

        public class Change { public string What, Kind, Name, Detail, File; public int Order; }

        static string Dir { get { return Path.Combine(Util.AppDir, "Lists"); } }

        static readonly Regex Moving = new Regex(@"\{[0-9A-Fa-f-]{36}\}|S-1-[0-9-]{10,}|_[0-9a-f]{4,8}$|\d+(\.\d+){2,}", RegexOptions.None);

        // A name that stays the same when only the version, account or a random part in it changes
        // ("GoogleUpdaterService140.0.7272.0" → "GoogleUpdaterService").
        public static string Steady(string name) { return Moving.Replace(name ?? "", "").Trim(' ', '-', '_'); }

        // ---- Reading this PC ----

        public static Snap Take(ScanState st = null)
        {
            var s = new Snap { When = DateTime.Now, Admin = Util.IsAdmin };
            var parts = new Dictionary<string, Func<List<Entry>>>
            {
                { "Program", () => ((st != null ? st.Programs : null) ?? Programs.List()).Select(p => new Entry { Kind = "Program", Key = p.RegPath ?? p.Name, Name = p.Name, State = p.Version ?? "", File = p.InstallLocation ?? "", Company = p.Publisher ?? "" }).ToList() },
                { "Start-up app", () => ((st != null ? st.Startup : null) ?? StartupMgr.List()).Select(i => new Entry { Kind = "Start-up app", Key = i.Kind + "|" + i.Where + "|" + Steady(i.Name), Name = i.Name, State = i.Enabled ? "On" : "Off", File = i.FilePath ?? Util.ExeFromCommand(i.Command) ?? "", Company = i.Publisher ?? "" }).ToList() },
                { "Service", () => Background.Services().Select(x => new Entry { Kind = "Service", Key = Steady(x.Name), Name = x.Display, State = x.ModeText, File = Util.ExeFromCommand(x.Command) ?? "", Company = x.Company ?? "" }).ToList() },
                { "Scheduled task", () => Background.Tasks().Select(x => new Entry { Kind = "Scheduled task", Key = Steady(x.Path), Name = x.Name, State = x.Enabled ? "On" : "Off", File = Util.ExeFromCommand(Environment.ExpandEnvironmentVariables(x.Command ?? "")) ?? "", Company = x.Company ?? "" }).ToList() }
            };
            Task.WaitAll(parts.Select(kv => Task.Run(() =>
            {
                try
                {
                    var l = kv.Value();
                    lock (s) { s.Items.AddRange(l.Where(e => !string.IsNullOrEmpty(e.Name))); if (l.Count > 0) s.Read.Add(kv.Key); }
                }
                catch (Exception ex) { Util.Log("What changed: reading the " + kv.Key + " list failed: " + ex.Message); }
            })).ToArray());
            return s;
        }

        // ---- Keeping them ----

        public static string Text(Snap s)
        {
            var sb = new StringBuilder("list\t1\t" + s.When.ToString("o", CultureInfo.InvariantCulture) + "\t" + (s.Admin ? "1" : "0") + "\t" + Uri.EscapeDataString(string.Join("|", s.Read.OrderBy(x => x))) + "\n");
            foreach (var e in s.Items)
                sb.Append(string.Join("\t", new[] { e.Kind, e.Key, e.Name, e.State, e.File, e.Company }.Select(x => Uri.EscapeDataString(x ?? "")))).Append('\n');
            return sb.ToString();
        }

        public static Snap Parse(string text)
        {
            var lines = (text ?? "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0) return null;
            var h = lines[0].TrimEnd('\r').Split('\t');
            DateTime when;
            if (h.Length < 5 || h[0] != "list" || h[1] != "1" || !DateTime.TryParse(h[2], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out when)) return null;
            var s = new Snap { When = when, Admin = h[3] == "1" };
            foreach (var k in Uri.UnescapeDataString(h[4]).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries)) s.Read.Add(k);
            foreach (var l in lines.Skip(1))
            {
                var f = l.TrimEnd('\r').Split('\t');
                if (f.Length < 6) continue;
                for (int i = 0; i < f.Length; i++) try { f[i] = Uri.UnescapeDataString(f[i]); } catch { }
                s.Items.Add(new Entry { Kind = f[0], Key = f[1], Name = f[2], State = f[3], File = f[4], Company = f[5] });
            }
            return s;
        }

        static string FileOf(DateTime day) { return Path.Combine(Dir, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".txt"); }

        // The days there's a list for, newest first.
        public static List<DateTime> Days()
        {
            var l = new List<DateTime>();
            try
            {
                if (Directory.Exists(Dir))
                    foreach (var f in Directory.GetFiles(Dir, "*.txt"))
                    {
                        DateTime d;
                        if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) l.Add(d);
                    }
            }
            catch { }
            return l.OrderByDescending(d => d).ToList();
        }

        public static Snap Load(DateTime day) { try { return Parse(File.ReadAllText(FileOf(day), Encoding.UTF8)); } catch { return null; } }

        // Writes today's list the first time each day, and drops the ones older than 60 days.
        public static void Remember(ScanState st = null)
        {
            try
            {
                string f = FileOf(DateTime.Today);
                if (File.Exists(f)) return;
                var s = Take(st);
                if (s.Read.Count == 0) return;
                Directory.CreateDirectory(Dir);
                File.WriteAllText(f, Text(s), new UTF8Encoding(false));
                foreach (var d in Days().Where(d => d < DateTime.Today.AddDays(-KeepDays))) File.Delete(FileOf(d));
            }
            catch (Exception ex) { Util.Log("What changed: " + ex.Message); }
        }

        // The day to compare with at first: about a week ago, or the oldest there is. Never today's own list.
        public static DateTime? Default(List<DateTime> days, DateTime today)
        {
            var old = days.Where(d => d < today).ToList();
            if (old.Count == 0) return null;
            var week = old.Where(d => d <= today.AddDays(-7)).ToList();
            return week.Count > 0 ? week.Max() : old.Min();
        }

        // ---- Comparing ----

        public static List<Change> Diff(Snap a, Snap b)
        {
            var l = new List<Change>();
            foreach (var kind in Kinds)
            {
                if (!a.Read.Contains(kind) || !b.Read.Contains(kind)) continue;
                // Without administrator Windows hides some tasks: they'd look new the first time it runs with it.
                if (kind == "Scheduled task" && a.Admin != b.Admin) continue;
                var was = ByKey(a, kind); var now = ByKey(b, kind);
                var fresh = now.Where(kv => !was.ContainsKey(kv.Key)).Select(kv => kv.Value).ToList();
                var gone = was.Where(kv => !now.ContainsKey(kv.Key)).Select(kv => kv.Value).ToList();
                // An update can give a program a new key: the same name on both sides is an update, not a new program.
                foreach (var f in fresh.ToList())
                {
                    string name = kind == "Program" ? Programs.CleanName(f.Name) : Steady(f.Name);
                    var o = gone.FirstOrDefault(g => string.Equals(kind == "Program" ? Programs.CleanName(g.Name) : Steady(g.Name), name, StringComparison.OrdinalIgnoreCase));
                    if (o == null) continue;
                    fresh.Remove(f); gone.Remove(o);
                    Switched(l, kind, o, f);
                }
                foreach (var kv in now) { Entry o; if (was.TryGetValue(kv.Key, out o)) Switched(l, kind, o, kv.Value); }
                foreach (var f in fresh) l.Add(new Change { What = "New", Kind = kind, Name = f.Name, File = f.File, Order = 0, Detail = Join(kind == "Program" ? f.State : L.T(f.State), f.Company, kind == "Program" ? "" : f.File) });
                foreach (var g in gone) l.Add(new Change { What = "Removed", Kind = kind, Name = g.Name, File = g.File, Order = 2, Detail = Join(kind == "Program" ? g.State : "", g.Company) });
            }
            return Sorted(l);
        }

        static List<Change> Sorted(List<Change> l) { return l.OrderBy(c => c.Order).ThenBy(c => Array.IndexOf(Kinds, c.Kind)).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList(); }

        static Dictionary<string, Entry> ByKey(Snap s, string kind)
        {
            var d = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in s.Items.Where(e => e.Kind == kind)) if (!d.ContainsKey(e.Key)) d[e.Key] = e;
            return d;
        }

        static void Switched(List<Change> l, string kind, Entry was, Entry now)
        {
            if (was.State == now.State || was.State.Length == 0 || now.State.Length == 0) return;
            string what = kind == "Program" ? "Updated" : now.State == "On" ? "Turned on" : now.State == "Off" ? "Turned off" : "Changed";
            l.Add(new Change { What = what, Kind = kind, Name = now.Name, File = now.File, Order = kind == "Program" ? 3 : 1, Detail = Join(kind == "Program" ? was.State + " → " + now.State : L.T(was.State) + " → " + L.T(now.State), now.Company) });
        }

        static string Join(params string[] parts) { return string.Join(" · ", parts.Where(p => !string.IsNullOrEmpty(p))); }

        // The first time there's nothing to compare with: what Windows itself dates, the programs of the last 7 days.
        public static List<Change> Recent(List<InstalledProgram> progs, DateTime now)
        {
            var l = new List<Change>();
            foreach (var p in progs)
            {
                var d = p.KeyTime ?? p.Installed;
                if (!d.HasValue || d.Value < now.AddDays(-7) || d.Value > now.AddDays(1)) continue;
                l.Add(new Change { What = "New or updated", Kind = "Program", Name = p.Name, File = p.InstallLocation ?? "", Order = 0, Detail = Join(d.Value.ToString("d", L.Culture), p.Version, p.Publisher) });
            }
            return Sorted(l);
        }

        public static string PageOf(string kind) { return kind == "Program" ? "programs" : kind == "Service" ? "startup:1" : kind == "Scheduled task" ? "startup:2" : "startup"; }

        // "2 new start-up apps, 1 new service": only what starts by itself, for the Overview.
        public static string Summary(List<Change> l)
        {
            var parts = new List<string>();
            foreach (var k in new[] { Tuple.Create("Start-up app", "new start-up app", "new start-up apps"), Tuple.Create("Service", "new service", "new services"), Tuple.Create("Scheduled task", "new scheduled task", "new scheduled tasks") })
            {
                int n = l.Count(c => c.What == "New" && c.Kind == k.Item1);
                if (n > 0) parts.Add(Util.Plural(n, k.Item2, k.Item3));
            }
            return parts.Count == 0 ? null : string.Join(", ", parts);
        }
    }

    class ChangesDialog : Form
    {
        readonly DataGridView grid;
        readonly Label summary;
        readonly ComboBox since;
        readonly Button open;
        List<DateTime> days = new List<DateTime>();
        Changes.Snap now;
        List<InstalledProgram> progs;
        bool filling;
        public Finding Chosen;

        // Returns the row to open on its page, or null.
        public static Finding Open(IWin32Window owner) { using (var d = new ChangesDialog()) { d.ShowDialog(owner); return d.Chosen; } }

        readonly Changes.Snap sampleOld, sampleNow;
        internal ChangesDialog(Changes.Snap old, Changes.Snap cur) : this() { sampleOld = old; sampleNow = cur; }   // the screenshot test's made-up lists

        internal ChangesDialog()
        {
            Text = L.T("What changed?"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Ui.S(940), Ui.S(600)); MinimumSize = new Size(Ui.S(680), Ui.S(420));
            Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), 0);

            var top = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, BackColor = Theme.Bg };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.Controls.Add(new Label { UseMnemonic = false, Text = L.T("What was added to this PC, removed or switched since an earlier day. Handy when it got slower or something new shows up. Microsoft's own services and tasks are left out."),
                                         ForeColor = Theme.Muted, AutoSize = true, MaximumSize = new Size(Ui.S(900), 0), Margin = new Padding(0, Ui.S(4), 0, Ui.S(8)) });
            var row = new FlowLayoutPanel { AutoSize = true, BackColor = Theme.Bg, Margin = new Padding(0, 0, 0, Ui.S(6)), WrapContents = false };
            var lbl = Ui.Lbl("Since", Theme.Base, Theme.Text); lbl.Margin = new Padding(0, Ui.S(7), Ui.S(8), 0);
            since = Ui.Combo(230);
            row.Controls.Add(lbl); row.Controls.Add(since);
            top.Controls.Add(row);
            summary = new Label { UseMnemonic = false, Font = Theme.Bold, AutoSize = true, MaximumSize = new Size(Ui.S(900), 0), Margin = new Padding(0, 0, 0, Ui.S(8)) };
            top.Controls.Add(summary);

            grid = Ui.Grid();
            grid.MultiSelect = false;
            Ui.Tr(Ui.Col(grid, "Change", 13));
            Ui.Tr(Ui.Col(grid, "Kind", 14));
            Ui.Col(grid, "Name", 30);
            Ui.Col(grid, "Details", 43);
            Ui.Wrap(grid, 2, 3);
            Lookup.Attach(grid, r => { var c = r.Tag as Changes.Change; return c == null ? null : new Lookup.Item { Name = c.Name, Path = string.IsNullOrEmpty(c.File) ? null : c.File, Hint = L.T(c.Kind) }; });
            grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) Act(); };

            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), 0, 0) };
            var close = Ui.Btn("Close", (s, e) => Close());
            open = Ui.Btn("Open its page", (s, e) => Act(), true);
            open.Enabled = false;
            grid.SelectionChanged += (s, e) => { var c = Sel(); open.Enabled = c != null && c.What != "Removed"; };
            bar.Controls.Add(close); bar.Controls.Add(open);
            CancelButton = close;
            Ui.Layout(this, grid, top, bar);
            since.SelectedIndexChanged += (s, e) => { if (!filling) Fill(); };
            Load += async (s, e) => await Reload();
        }

        Changes.Change Sel() { return grid.SelectedRows.Count > 0 ? grid.SelectedRows[0].Tag as Changes.Change : null; }

        void Act()
        {
            var c = Sel();
            if (c == null || c.What == "Removed") return;
            Chosen = new Finding(Sev.Info, "System", c.Name, "", Changes.PageOf(c.Kind)).About(c.Name);
            Close();
        }

        internal async Task Reload()
        {
            summary.Text = L.T("Reading this PC's programs, start-up apps, services and tasks…");
            summary.ForeColor = Theme.Text;
            Ui.Empty(grid, null);
            since.Enabled = false;
            await Task.Run(() =>
            {
                if (sampleNow != null) { now = sampleNow; days = new List<DateTime> { sampleOld.When.Date }; return; }
                days = Changes.Days().Where(d => d < DateTime.Today).ToList();
                var st = new ScanState { Programs = Programs.List() };
                progs = st.Programs;
                now = Changes.Take(st);
                Changes.Remember(st);
            });
            if (IsDisposed) return;
            filling = true;
            since.Items.Clear();
            foreach (var d in days) since.Items.Add(d.ToString("D", L.Culture));
            var def = Changes.Default(days, DateTime.Today);
            if (def.HasValue) since.SelectedIndex = days.IndexOf(def.Value);
            else { since.Items.Add(L.T("the last 7 days")); since.SelectedIndex = 0; }
            since.Enabled = days.Count > 0;
            filling = false;
            Fill();
        }

        void Fill()
        {
            bool first = days.Count == 0;
            List<Changes.Change> l;
            string note = "";
            if (first) l = Changes.Recent(progs ?? new List<InstalledProgram>(), DateTime.Now);
            else
            {
                var old = sampleOld ?? Changes.Load(days[Math.Max(0, since.SelectedIndex)]);
                if (old == null) { summary.Text = L.T("That day's list couldn't be read. Pick another day."); summary.ForeColor = Theme.Warn; grid.Rows.Clear(); return; }
                l = Changes.Diff(old, now);
                if (old.Admin != now.Admin) note = " " + L.T("Scheduled tasks are left out: one of the two lists was made without administrator, and Windows hides some tasks then.");
            }
            grid.Rows.Clear();
            foreach (var c in l)
            {
                int i = grid.Rows.Add(c.What, c.Kind, c.Name, c.Detail);
                grid.Rows[i].Tag = c;
                grid.Rows[i].Cells[0].Style.ForeColor = c.What == "New" ? (c.Kind == "Program" ? Theme.Accent : Theme.Warn) : c.What == "Removed" ? Theme.Muted : Theme.Text;
            }
            if (grid.Rows.Count > 0) grid.ClearSelection();
            Ui.Empty(grid, first ? "No programs were installed or updated in the last 7 days." : "Nothing changed since that day.");
            if (first) summary.Text = L.F("{0} in the last 7 days. This is the first look: from tomorrow on, new start-up apps, services and tasks show here too.", Util.Plural(l.Count, "program installed or updated", "programs installed or updated"));
            else
            {
                int fresh = l.Count(c => c.What == "New"), gone = l.Count(c => c.What == "Removed");
                summary.Text = L.F("{0} new, {1} removed, {2} updated or switched.", fresh, gone, l.Count - fresh - gone) + note;
            }
            summary.ForeColor = Theme.Text;
        }
    }
}
