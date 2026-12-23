using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace PCTuner
{
    // Settings → Copy my setup: this program's settings and the Windows tidy-up and Gaming switches in one small file, to
    // load on another PC. The file has only on/off choices and the names of the Cleaner's lists: nothing about the person or the PC.
    static class MySetup
    {
        internal class Saved { public Dictionary<string, string> Settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); public Dictionary<string, bool> Switches = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase); public string Made = ""; }

        // One thing that's different on this PC.
        internal class Change
        {
            public string Kind, Name, Now, Want, Note = "";   // Kind: "Windows tidy-up", "Gaming" or "This program"
            public bool Tick = true, Blocked;                 // Tick: ticked at first. Blocked: can't be done here now
            public Tweak Switch; public bool On;
            public string[] Keys;                             // the settings it stands for
        }

        class Item
        {
            public string Name; public string[] Keys; public Func<string, bool> Valid; public Func<string, string> Show; public string Default;
        }

        static readonly Func<string, bool> YesNo = v => v == "0" || v == "1";
        static readonly Func<string, string> OnOff = v => L.T(v == "1" ? "On" : "Off");
        static Func<string, bool> Between(int a, int b) { return v => { int n; return int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n >= a && n <= b; }; }
        static Func<string, bool> OneOf(params string[] all) { return v => all.Contains(v); }
        static bool Table(string v) { return v.Length < 60000 && v.Split('\n').All(l => l.Length == 0 || l.EndsWith("=0") || l.EndsWith("=1")); }
        static string Count(string v) { return v.Length == 0 ? L.T("the recommended ones") : L.F("{0} chosen", v.Split('\n').Count(l => l.EndsWith("=1"))); }

        // The only settings a file can carry. Anything else in it is ignored, and so is a value that makes no sense.
        static readonly Item[] Items =
        {
            new Item { Name = "Look", Keys = new[] { "theme" }, Valid = OneOf("auto", "light", "dark"), Default = "auto", Show = v => L.T(v == "light" ? "Light" : v == "dark" ? "Dark" : "Same as Windows") },
            new Item { Name = "Language", Keys = new[] { "language" }, Valid = OneOf("auto", "en", "es"), Default = "auto", Show = v => v == "en" ? "English" : v == "es" ? "Español" : L.T("Same as Windows") },
            new Item { Name = "Simple mode", Keys = new[] { "simple" }, Valid = YesNo, Default = "0", Show = OnOff },
            new Item { Name = "Details panel beside lists", Keys = new[] { "details" }, Valid = YesNo, Default = "1", Show = OnOff },
            new Item { Name = "Make a restore point before big changes", Keys = new[] { "restorePointFirst" }, Valid = YesNo, Default = "1", Show = OnOff },
            new Item { Name = "Remember my choices", Keys = new[] { "rememberChoices" }, Valid = YesNo, Default = "1", Show = OnOff },
            new Item { Name = "Check for a new version when Cantos PC Tuner opens", Keys = new[] { "checkUpdates" }, Valid = YesNo, Default = "1", Show = OnOff },
            new Item { Name = "Search online", Keys = new[] { "searchEngine" }, Valid = v => Lookup.Engines.Any(e => e[0] == v), Default = "google", Show = v => Lookup.Engines.First(e => e[0] == v)[1] },
            new Item { Name = "Weekly maintenance: clean junk", Keys = new[] { "weeklyClean" }, Valid = YesNo, Default = "1", Show = OnOff },
            new Item { Name = "Weekly maintenance: update apps", Keys = new[] { "weeklyApps" }, Valid = YesNo, Default = "0", Show = OnOff },
            new Item { Name = "Weekly maintenance: check the PC's health", Keys = new[] { "weeklyCheck" }, Valid = YesNo, Default = "1", Show = OnOff },
            new Item { Name = "What's ticked on the Cleaner page", Keys = new[] { "cleanerChoices" }, Valid = Table, Default = "", Show = Count },
            new Item { Name = "My tools on the Overview", Keys = new[] { "myTools" }, Valid = v => v.Length < 1000 && Regex.IsMatch(v, "^[a-z0-9|-]*$"), Default = string.Join("|", MyTools.First), Show = v => L.F("{0} chosen", v.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Length) },
            new Item { Name = "Tune up steps", Keys = new[] { "tuneUpSteps" }, Valid = Table, Default = "", Show = Count },
            new Item { Name = "Windows apps to keep", Keys = new[] { "keptApps" }, Valid = Table, Default = "", Show = v => Count(v.Length == 0 ? "x=0" : v) },
        };

        // These depend on the PC itself (a laptop's battery, the graphics card), so they aren't ticked for you.
        static readonly string[] OwnPc = { "hibernate", "power-high", "hags" };

        // ---------- Saving ----------

        // read: a switch's state, or null when this PC doesn't have it.
        internal static string Write(Func<Tweak, bool?> read, DateTime when)
        {
            var settings = new Dictionary<string, object>(); var switches = new Dictionary<string, object>();
            foreach (var i in Items) foreach (var k in i.Keys) { string v = Settings.Get(k); if (v != null && i.Valid(v)) settings[k] = k == "cleanerChoices" ? Neutral(Clean(k, v)) : v; }
            foreach (var t in Tweaks.All.Where(t => !t.Hidden)) { bool? on = null; try { on = read(t); } catch { } if (on.HasValue) switches[t.Id] = on.Value; }
            var d = new Dictionary<string, object> { { "CantosPCTunerSetup", 1 }, { "made", when.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }, { "settings", settings }, { "switches", switches } };
            return new JavaScriptSerializer().Serialize(d);
        }

        // The Recycle Bin and the previous Windows are never ticked through a file: those stay a choice made on the Cleaner page.
        static bool Own(string line) { return line.StartsWith("Windows|Recycle Bin=", StringComparison.OrdinalIgnoreCase) || line.StartsWith("Windows|Previous Windows installation=", StringComparison.OrdinalIgnoreCase); }
        static string Clean(string key, string v) { return key != "cleanerChoices" ? v : string.Join("\n", v.Split('\n').Where(l => l.Length > 0 && !Own(l))); }

        // A browser's cache has its name in the program's language ("Google Chrome: caché"): in the file it's always English.
        internal static string Neutral(string v) { return Regex.Replace(v, @"(?m)^Browsers\|(.+): caché=([01])$", "Browsers|$1 — cache=$2"); }
        internal static string Local(string v, bool spanish) { return !spanish ? Neutral(v) : Regex.Replace(v, @"(?m)^Browsers\|(?!(?:Opera|Opera GX|Firefox) — )(.+) — cache=([01])$", "Browsers|$1: caché=$2"); }

        // ---------- Loading ----------

        internal static Saved Parse(string json)
        {
            Dictionary<string, object> d = null;
            try { d = new JavaScriptSerializer { MaxJsonLength = 1000000 }.Deserialize<Dictionary<string, object>>(json); } catch { }
            object v, s, w;
            if (d == null || !d.TryGetValue("CantosPCTunerSetup", out v)) throw new FormatException(L.T("This isn't a setup saved by Cantos PC Tuner."));
            if (!(v is int) || (int)v != 1) throw new FormatException(L.T("This setup was saved by a newer Cantos PC Tuner. Update this one first."));
            var f = new Saved { Made = d.TryGetValue("made", out v) ? v as string ?? "" : "" };
            if (d.TryGetValue("settings", out s) && s is Dictionary<string, object>)
                foreach (var kv in (Dictionary<string, object>)s)
                {
                    var i = Items.FirstOrDefault(x => x.Keys.Contains(kv.Key)); var text = kv.Value as string;
                    if (i != null && text != null && i.Valid(text)) f.Settings[kv.Key] = kv.Key == "cleanerChoices" ? Local(Clean(kv.Key, text), L.Es) : text;
                }
            if (d.TryGetValue("switches", out w) && w is Dictionary<string, object>)
                foreach (var kv in (Dictionary<string, object>)w)
                {
                    var t = Tweaks.Get(kv.Key);
                    if (kv.Value is bool && (t == null ? Regex.IsMatch(kv.Key, "^[a-z0-9-]{1,40}$") : !t.Hidden)) f.Switches[kv.Key] = (bool)kv.Value;
                }
            return f;
        }

        // What's different here. same: how many things are already like in the file.
        internal static List<Change> Plan(Saved f, Func<Tweak, bool?> read, bool admin, out int same)
        {
            var l = new List<Change>(); same = 0;
            foreach (var kv in f.Switches)
            {
                var t = Tweaks.Get(kv.Key); bool? now = null;
                if (t != null) try { now = read(t); } catch { }
                if (now == kv.Value) { same++; continue; }
                if (t == null || now == null) { if (kv.Value) l.Add(new Change { Kind = t != null && t.Gaming ? "Gaming" : "Windows tidy-up", Name = t == null ? kv.Key : L.T(t.Name), Now = "—", Want = L.T("On"), Tick = false, Blocked = true, Note = "Not on this PC" }); continue; }
                bool needs = t.Admin && !admin, own = OwnPc.Contains(t.Id), gone = t.Id == "recall" && kv.Value;   // gone: Undo can't bring everything back
                l.Add(new Change { Kind = t.Gaming ? "Gaming" : "Windows tidy-up", Name = L.T(t.Name), Now = L.T(now.Value ? "On" : "Off"), Want = L.T(kv.Value ? "On" : "Off"), Switch = t, On = kv.Value,
                                   Blocked = needs, Tick = !needs && !own && !gone, Note = needs ? "Needs administrator" : gone ? "Deletes the pictures Recall took; Undo can't bring those back" : own ? "Depends on the PC: tick it only if it suits this one" : t.AfterText });
            }
            l = l.OrderBy(c => c.Kind == "Gaming" ? 1 : 0).ThenBy(c => c.Blocked).ToList();
            foreach (var i in Items)
                foreach (var k in i.Keys)
                {
                    string want; if (!f.Settings.TryGetValue(k, out want)) continue;
                    string now = Settings.Get(k); if (now == null || !i.Valid(now)) now = i.Default;
                    if (Norm(Clean(k, now)) == Norm(want)) { same++; continue; }
                    l.Add(new Change { Kind = "This program", Name = L.T(i.Name), Now = i.Show(now), Want = i.Show(want), Keys = new[] { k }, Note = i.Default.Length == 0 ? Differ(k, Clean(k, now), want) : k == "theme" || k == "language" ? "The next time it opens" : "Right away" });
                }
            return l;
        }

        // Which ticks of a list differ: "Also: Thumbnail cache. Not: Crash dumps."
        static string Differ(string key, string now, string want)
        {
            Func<string, Dictionary<string, bool>> read = v => v.Split('\n').Where(l => l.LastIndexOf('=') > 0).GroupBy(l => l.Substring(0, l.LastIndexOf('=')), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Last().EndsWith("=1"), StringComparer.OrdinalIgnoreCase);
            var a = read(now); var b = read(want); bool x;
            Func<string, string> name = n => key == "tuneUpSteps" ? L.T(n == "restore" ? "Restore point" : n == "clean" ? "Clean junk" : n == "update" ? "Update apps" : n == "drivers" ? "Remove old drivers" : n == "tidy" ? "Windows tidy-up" : n) : L.T(n.Substring(n.IndexOf('|') + 1));
            Func<List<string>, string> list = l => string.Join(", ", l.Take(5).Select(name)) + (l.Count > 5 ? "…" : "");
            var on = b.Where(kv => kv.Value && !(a.TryGetValue(kv.Key, out x) && x)).Select(kv => kv.Key).ToList();
            var off = b.Where(kv => !kv.Value && (!a.TryGetValue(kv.Key, out x) || x)).Select(kv => kv.Key).Concat(key == "keptApps" ? a.Where(kv => kv.Value && !b.ContainsKey(kv.Key)).Select(kv => kv.Key) : new string[0]).ToList();
            return ((on.Count > 0 ? L.F("Ticks: {0}.", list(on)) + " " : "") + (off.Count > 0 ? L.F("Unticks: {0}.", list(off)) : "")).Trim();
        }

        static string Norm(string v) { v = Neutral(v); return v.IndexOf('\n') < 0 && v.IndexOf('=') < 0 ? v : string.Join("\n", v.Split('\n').Where(x => x.Length > 0).OrderBy(x => x, StringComparer.OrdinalIgnoreCase)); }

        // Makes the ticked changes. set: switches one (null = done, else what went wrong). Returns what couldn't be done.
        internal static List<string> Apply(Saved f, List<Change> chosen, Func<Tweak, bool, string> set)
        {
            var failed = new List<string>(); var done = new List<string>(); var before = new List<string>();
            foreach (var c in chosen.Where(c => !c.Blocked))
            {
                if (c.Switch != null)
                {
                    string err; try { err = set(c.Switch, c.On); } catch (Exception ex) { err = ex.Message; }
                    if (err != null) failed.Add(c.Name + ": " + L.T(err));
                    continue;
                }
                foreach (var k in c.Keys)
                {
                    string old = Settings.Get(k);
                    before.Add(k + "=" + (old == null ? "" : "+" + Uri.EscapeDataString(old)));
                    string v = f.Settings[k];
                    if (k == "cleanerChoices" && old != null) v = string.Join("\n", v.Split('\n').Concat(old.Split('\n').Where(Own)).Where(l => l.Length > 0));   // this PC's own two stay as they are
                    Settings.Set(k, v.Length == 0 && k != "myTools" ? null : v); if (k == "myTools") MyTools.Again();
                }
                done.Add(c.Name + ": " + c.Now + " → " + c.Want);
            }
            // The switches each have their own line in History; this program's settings share one.
            if (done.Count > 0) History.Add("Settings", L.F("Loaded {0} from a saved setup", Util.Plural(done.Count, "setting", "settings")), string.Join("\n", done), "setup", string.Join("\n", before));
            return failed;
        }

        // History → Undo: every setting exactly as it was, also when it had never been set.
        public static string Undo(string data)
        {
            foreach (var line in data.Split('\n'))
            {
                int i = line.IndexOf('='); if (i < 1) return "Bad history entry.";
                string k = line.Substring(0, i), v = line.Substring(i + 1);
                if (!Items.Any(x => x.Keys.Contains(k))) return "Bad history entry.";
                Settings.Set(k, v.StartsWith("+") ? Uri.UnescapeDataString(v.Substring(1)) : null); if (k == "myTools") MyTools.Again();
            }
            return null;
        }
    }

    class MySetupDialog : Form
    {
        readonly DataGridView grid;
        readonly Label verdict;
        readonly Button apply;
        readonly MySetup.Saved file;
        readonly Func<Task<bool>> first;
        readonly Func<Tweak, bool?> read;
        readonly bool admin;
        bool working;

        public bool Changed { get; private set; }
        internal static Func<Tweak, bool, string> Setter = (t, on) => Tweaks.Set(t, on);   // the self-test's stand-in

        // first: asks for a restore point when that's on; false = the person stopped.
        internal MySetupDialog(MySetup.Saved f, Func<Tweak, bool?> read, bool admin, Func<Task<bool>> first)
        {
            file = f; this.first = first; this.read = read; this.admin = admin;
            Text = L.T("Load a saved setup"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Ui.S(940), Ui.S(560)); MinimumSize = new Size(Ui.S(840), Ui.S(400));
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Bg, Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), 0) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.Controls.Add(new Label { UseMnemonic = false, Text = L.T("What's different between this PC and the saved setup. Ticked ones change when you press Change ticked. Every change can be undone in History."),
                                       ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(0, Ui.S(4), 0, Ui.S(8)) }, 0, 0);
            verdict = new Label { UseMnemonic = false, Font = Theme.Bold, AutoSize = true, Margin = new Padding(0, 0, 0, Ui.S(10)) };
            t.Controls.Add(verdict, 0, 1);
            grid = Ui.Grid();
            Ui.CheckCol(grid);
            Ui.Tr(Ui.Col(grid, "Group", 19)); Ui.Col(grid, "Setting", 31); Ui.Col(grid, "Now", 14); Ui.Col(grid, "Saved", 14); Ui.Tr(Ui.Col(grid, "Takes effect", 22));
            Ui.Wrap(grid, 2, 5);
            t.Controls.Add(grid, 0, 2);
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Resize += (s, e) => { foreach (Control c in t.Controls) if (c is Label) c.MaximumSize = new Size(Math.Max(100, t.ClientSize.Width - t.Padding.Horizontal), 0); };
            Controls.Add(t);
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), 0) };
            var close = Ui.Btn("Close", (s, e) => Close());
            apply = Ui.Btn("Change ticked", async (s, e) => await Apply(), true);
            bar.Controls.Add(close); bar.Controls.Add(apply);
            Controls.Add(bar);
            CancelButton = close;
            FormClosing += (s, e) => { if (working) e.Cancel = true; };
            Load += (s, e) => Fill(null);
        }

        internal string Says { get { return verdict.Text; } }
        internal DataGridView List { get { return grid; } }

        void Fill(string after)
        {
            int same; var l = MySetup.Plan(file, read, admin, out same);
            grid.Rows.Clear();
            foreach (var c in l)
            {
                int i = grid.Rows.Add(c.Tick && after == null, c.Kind, c.Name, c.Now, c.Want, c.Note);
                var r = grid.Rows[i]; r.Tag = c;
                if (c.Blocked) { r.Cells[0].ReadOnly = true; r.DefaultCellStyle.ForeColor = Theme.Muted; }
            }
            grid.ClearSelection();
            apply.Enabled = l.Any(c => !c.Blocked);
            Ui.Empty(grid, "This PC is already set up the same way.");
            verdict.ForeColor = Theme.Text;
            int needs = l.Count(c => c.Note == "Needs administrator");
            verdict.Text = after ?? (l.Count == 0 ? L.T("This PC is already set up the same way.")
                : L.F("{0} different, {1} already the same.", l.Count, same) + (needs > 0 ? " " + L.F("{0} need administrator: close this, press Restart as administrator at the bottom left, and load the file again.", needs) : ""));
        }

        internal async Task Apply()
        {
            if (working) return;
            var chosen = Ui.Checked<MySetup.Change>(grid, 0);
            if (chosen.Count == 0) { verdict.Text = L.T("Tick what to change first."); verdict.ForeColor = Theme.Warn; return; }
            working = true; apply.Enabled = false;
            try
            {
                if (chosen.Any(c => c.Switch != null) && first != null && !await first()) { apply.Enabled = true; return; }
                verdict.Text = L.T("Applying…"); verdict.ForeColor = Theme.Text;
                var failed = await Task.Run(() => MySetup.Apply(file, chosen, Setter));
                if (IsDisposed) return;
                Changed = true;
                string more = chosen.Any(c => c.Switch != null && c.Switch.After == "restart") ? L.T("Restart the PC to finish.") : chosen.Any(c => c.Switch != null && c.Switch.After == "signout") ? L.T("Sign out and back in to see everything.")
                            : chosen.Any(c => c.Switch != null && c.Switch.After == "explorer") ? L.T("Press Restart Explorer on the Windows tidy-up page to see the taskbar and search changes.") : "";
                Fill((L.F("Changed {0} of {1}.", chosen.Count - failed.Count, chosen.Count) + " " + more).Trim() + (failed.Count > 0 ? "\n" + string.Join("\n", failed.Take(4)) : ""));
                verdict.ForeColor = failed.Count > 0 ? Theme.Warn : Theme.Good;
            }
            finally { working = false; }
        }
    }
}
