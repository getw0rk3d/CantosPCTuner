using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace PCTuner
{
    // One PC in a handful of facts, written into a saved report so another PC can read them ("Compare with a saved report").
    // No serial numbers, no names of people, no list of programs.
    class Peer
    {
        public readonly Dictionary<string, object> Of = new Dictionary<string, object>(); public string Name = "", Made = "";
        const string Start = "<script type=\"application/json\" id=\"cantos-pc-tuner\">", End = "</script>";
        internal static readonly string[] Numbers = { "score", "fix", "cores", "threads", "vram", "ram", "mts", "hz", "startup", "programs", "updates", "boot", "one", "all", "memory", "read", "write", "small", "games" }, Words = { "cpu", "gpu", "ramType", "drive", "driveKind", "board", "power", "windows", "installed", "bios", "gpuDriver", "made", "app", "name" };

        public string Word(string k) { object v; return Of.TryGetValue(k, out v) && v is string ? (string)v : ""; }
        public double Num(string k) { object v; return Of.TryGetValue(k, out v) && v is double ? (double)v : 0; }
        void Put(string k, double? v) { if (v.HasValue && v.Value > 0) Of[k] = Math.Round(v.Value, 2); }
        void Put(string k, string v) { if (!string.IsNullOrWhiteSpace(v)) Of[k] = v.Trim(); }

        // This PC.
        public static Peer Mine(PcFacts f, Snap last, List<SpeedMark> speed, Dictionary<string, double> cards)
        {
            var p = new Peer { Name = Environment.MachineName }; p.Put("name", p.Name); p.Put("made", DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)); p.Put("app", Updater.CurrentText); p.Put("cpu", PcFacts_(f.Cpu)); p.Put("cores", f.Cores); p.Put("threads", f.Threads); var g = f.Gpus.OrderByDescending(x => x.Vram).FirstOrDefault(); if (g != null) { p.Put("gpu", g.Name); p.Put("vram", Math.Round(g.Vram / 1073741824.0)); if (g.DriverDate.HasValue) p.Put("gpuDriver", g.DriverDate.Value.ToString("yyyy-MM", CultureInfo.InvariantCulture)); }
            p.Put("ram", Math.Round((f.Ram.Count > 0 ? f.Ram.Sum(r => r.Bytes) : f.RamVisible) / 1073741824.0)); if (f.Ram.Count > 0) { int t = f.Ram[0].Type; p.Put("ramType", t == 34 ? "DDR5" : t == 26 ? "DDR4" : t == 24 ? "DDR3" : t == 35 ? "LPDDR5" : t == 30 ? "LPDDR4" : ""); p.Put("mts", f.Ram.Min(r => r.Speed)); }
            var d = f.Drives.FirstOrDefault(x => x.Windows) ?? f.Drives.FirstOrDefault(); if (d != null) { p.Put("drive", d.Name + " (" + Util.Size(d.Bytes) + ")"); p.Put("driveKind", d.Media == 3 ? "HDD" : d.Bus == "NVMe" ? "NVMe SSD" : "SATA SSD"); } p.Put("board", ((f.BoardMaker ?? "") + " " + (f.Board ?? "")).Trim()); if (f.Mine != null) p.Put("power", f.Mine["power"]); p.Put("windows", (f.Windows + " " + f.WinVersion).Trim()); if (f.Installed.HasValue) p.Put("installed", f.Installed.Value.ToString("yyyy-MM", CultureInfo.InvariantCulture)); if (f.BiosDate.HasValue) p.Put("bios", f.BiosDate.Value.ToString("yyyy-MM", CultureInfo.InvariantCulture)); var s = f.Screens.OrderByDescending(x => x.Hz).FirstOrDefault(); if (s != null) p.Put("hz", s.Hz);
            if (last != null) { double v; Func<string, double?> of = k => last.Of.TryGetValue(k, out v) ? v : (double?)null; p.Put("score", of("score")); p.Put("fix", of("fix")); p.Put("startup", of("start")); p.Put("programs", of("programs")); p.Put("updates", of("updates")); p.Put("boot", of("boot") / 1000); }
            Func<Func<SpeedMark, double?>, double?> newest = q => speed.Where(m => !m.Battery && q(m).HasValue).OrderByDescending(m => m.When).Select(q).FirstOrDefault(); p.Put("one", newest(m => m.One)); p.Put("all", newest(m => m.All)); p.Put("memory", newest(m => m.Memory)); p.Put("read", newest(m => m.Read)); p.Put("write", newest(m => m.Write)); p.Put("small", newest(m => m.Small)); double c; if (g != null && cards.TryGetValue(g.Name ?? "", out c)) p.Put("games", GpuBench.Points(c)); return p;
        }
        static string PcFacts_(string cpu) { return Regex.Replace(cpu ?? "", @"\((?:R|TM)\)|\bCPU\b|@.*$|\d+-Core Processor|\bProcessor\b", " ", RegexOptions.IgnoreCase).Replace("  ", " ").Trim(); }
        internal static Peer Now(PcFacts f) { return Mine(f, Compare.Load().LastOrDefault(), Speed.Load(), GpuBench.Load()); }

        // For HtmlReport. "<" can't be inside, so nothing ends the block early.
        public string Block() { return Start + new JavaScriptSerializer().Serialize(Of).Replace("<", "\\u003c") + End; }

        // From a saved report. Only known words are taken, and only as plain text or numbers. One from before 3.1 has no block: then
        // the four parts at its top are read. Null: it's not such a report.
        public static Peer Read(string html)
        {
            if (string.IsNullOrEmpty(html) || html.Length > 20000000) return null; var p = new Peer(); int a = html.LastIndexOf(Start, StringComparison.Ordinal);
            if (a >= 0)
            {
                a += Start.Length; int b = html.IndexOf(End, a, StringComparison.Ordinal); if (b < 0 || b - a > 200000) return null; Dictionary<string, object> d; try { d = new JavaScriptSerializer { RecursionLimit = 5 }.DeserializeObject(html.Substring(a, b - a)) as Dictionary<string, object>; } catch (Exception) { return null; } if (d == null) return null;
                foreach (var k in d) { if (Numbers.Contains(k.Key)) { double v; if (k.Value != null && !(k.Value is string) && !(k.Value is IEnumerable) && double.TryParse(Convert.ToString(k.Value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0 && v < 1e9) p.Of[k.Key] = v; } else if (Words.Contains(k.Key) && k.Value is string) p.Put(k.Key, Clean((string)k.Value)); }
            }
            else
            {
                if (html.IndexOf("Cantos PC Tuner", StringComparison.Ordinal) < 0) return null; Func<string, string> of = k => { var m = Regex.Match(html, "<div class=\"k\">(?:" + k + ")</div><div class=\"v\">([^<]{1,200})</div>"); return m.Success ? Clean(WebUtility.HtmlDecode(m.Groups[1].Value)) : null; };
                p.Put("cpu", PcFacts_(of("Processor|Procesador"))); p.Put("board", of("Motherboard|Placa base")); p.Put("windows", of("Windows")); double v; var ram = Regex.Match(of("Memory|Memoria") ?? "", @"\d+"); if (ram.Success && double.TryParse(ram.Value, out v)) p.Put("ram", v); var sc = Regex.Match(html, "<div class=\"score\">(\\d{1,3})</div>"); if (sc.Success) p.Put("score", double.Parse(sc.Groups[1].Value)); var n = Regex.Match(html, "<h1>[^<:]{1,40}:\\s*([^<]{1,64})</h1>"); if (n.Success) p.Put("name", Clean(WebUtility.HtmlDecode(n.Groups[1].Value)));
            }
            p.Name = p.Word("name"); p.Made = p.Word("made"); return p.Word("cpu").Length == 0 && p.Num("ram") == 0 ? null : p;
        }
        static string Clean(string s) { s = Regex.Replace(s ?? "", @"[\p{C}\s]+", " ").Trim(); return s.Length > 140 ? s.Substring(0, 140) : s; }

        internal Rig Rig(PartList list, out bool card, out bool chip)
        {
            string kind = Word("driveKind"); var u = UsedPc.Look(string.Join(", ", new[] { Word("cpu"), Word("gpu") + (Num("vram") > 0 ? " " + Num("vram") + "GB" : ""), Num("ram") > 0 ? Num("ram") + "GB " + Word("ramType") + " RAM" : "" }.Where(x => x.Trim().Length > 0)), list, "games"); u.Rig.Drive = kind == "HDD" ? 1 : kind.StartsWith("NVMe") ? 4 : kind.Length > 0 ? 3 : 0; u.Rig.Gb = Num("ram"); card = u.Parts.Any(x => x.Key == "graphics" && x.Card != null); chip = u.Rig.Work > 0; return u.Rig;
        }

        internal class Row { public string What, Mine, Other; public int Better; }   // Better: 1 mine, -1 the other, 0 the same or not to say

        public static List<Row> Rows(Peer a, Peer b)
        {
            var l = new List<Row>(); Action<string, string> word = (k, what) => { string x = a.Word(k), y = b.Word(k); if (x.Length + y.Length > 0) l.Add(new Row { What = L.T(what), Mine = x, Other = y }); };
            Action<string, string, Func<double, string>, int, double> num = (k, what, show, up, least) => { double x = a.Num(k), y = b.Num(k); if (x <= 0 && y <= 0) return; int better = x <= 0 || y <= 0 || up == 0 || Math.Abs(x - y) <= least * Math.Max(x, y) ? 0 : x > y == up > 0 ? 1 : -1; l.Add(new Row { What = L.T(what), Mine = x > 0 ? show(x) : "", Other = y > 0 ? show(y) : "", Better = better }); }; Func<double, string> plain = v => v.ToString("N0", L.Culture), gb = v => v.ToString("N0", L.Culture) + " GB", secs = v => L.F("{0} s", v.ToString("0", L.Culture));
            num("score", "Health score", plain, 1, 0.02); word("cpu", "Processor"); num("one", "Speed test: one core", plain, 1, 0.05); num("all", "Speed test: all cores", plain, 1, 0.05); word("gpu", "Graphics card"); num("vram", "Its own memory", gb, 1, 0); num("games", "Graphics card test", plain, 1, 0.05); num("ram", "Memory", gb, 1, 0); num("mts", "Memory speed", v => plain(v) + " MT/s", a.Word("ramType") == b.Word("ramType") ? 1 : 0, 0.02); num("memory", "Speed test: memory", v => v.ToString("0.#", L.Culture) + " GB/s", 1, 0.08); word("drive", "Windows drive"); num("read", "Speed test: reading", v => plain(v) + " MB/s", 1, 0.1); num("write", "Speed test: writing", v => plain(v) + " MB/s", 1, 0.1); num("small", "Speed test: small files", v => L.F("{0} a second", plain(v)), 1, 0.1);
            num("boot", "Start-up time", secs, -1, 0.1); num("startup", "Start-up apps", plain, -1, 0.15); num("programs", "Programs", plain, 0, 0); num("updates", "App updates waiting", plain, -1, 0); num("hz", "Screen", v => plain(v) + " Hz", 1, 0.02); word("board", "Motherboard"); word("power", "Power supply"); word("windows", "Windows"); word("installed", "Windows installed"); word("bios", "BIOS from"); word("gpuDriver", "Graphics driver from"); return l;
        }

        // What the difference comes down to, in a few lines.
        public static List<Finding> Say(Peer a, Peer b, PartList list)
        {
            var l = new List<Finding>(); Action<Sev, string, string> say = (s, t, d) => l.Add(new Finding(s, "Compare", t, d, null)); bool ca, cb, pa, pb; Rig x = a.Rig(list, out ca, out pa), y = b.Rig(list, out cb, out pb);
            foreach (var g in UsedPc.Against(y, x, "games").Where(g => pa && pb && (g.Kind != "games" || ca && cb))) { string n = L.T(Pace.Name(g.Kind)); say(Sev.Info, g.Pct == 0 ? L.F("{0}: both about the same", n) : L.F(g.Pct > 0 ? "{0}: this PC {1}" : "{0}: the other PC {1}", n, Pace.Say(g.Pct > 0 ? g.Ratio : 1 / g.Ratio)), ""); }
            // The same processor or drive, and yet slower: that's something to look at.
            Func<string, string> bare = s => Regex.Replace(s.ToLowerInvariant(), "[^a-z0-9]", ""); bool same = bare(a.Word("cpu")) == bare(b.Word("cpu")) && a.Word("cpu").Length > 0; if (same && a.Num("all") > 0 && b.Num("all") > 0 && Math.Abs(a.Num("all") / b.Num("all") - 1) > 0.12) { bool slow = a.Num("all") < b.Num("all"); say(slow ? Sev.Warn : Sev.Info, L.T(slow ? "The same processor, but slower in this PC" : "The same processor, but slower in the other PC"), L.T("Heat, a power plan or other programs can do that. “Is my PC as fast as it should be?” finds out which.")); }
            if (a.Num("startup") > b.Num("startup") + 5 && b.Num("startup") > 0) say(Sev.Info, L.F("{0} more start-up apps here", a.Num("startup") - b.Num("startup")), L.T("Turn off what you don't need under Start-up apps.")); if (a.Num("boot") > b.Num("boot") * 1.4 && b.Num("boot") > 0) say(Sev.Info, L.F("This PC takes {0} s longer to start", Math.Round(a.Num("boot") - b.Num("boot"))), a.Word("driveKind") == "HDD" ? L.T("An SSD changes that more than anything else.") : ""); return l;
        }
    }

    class PeerDialog : ListDialog
    {
        readonly Label more; readonly Button pick; Peer mine; readonly PartList list; PcFacts facts; internal static Func<IWin32Window, string> Ask = o => { using (var d = new OpenFileDialog { CheckFileExists = true, Title = L.T("Pick a saved report"), Filter = L.T("Reports") + "|*.html;*.htm" }) { string at = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Reports"); if (Directory.Exists(at)) d.InitialDirectory = at; return d.ShowDialog(o) == DialogResult.OK ? d.FileName : null; } };
        public static void Open(IWin32Window owner, PcFacts f, PartList p) { using (var d = new PeerDialog(f, p)) d.ShowDialog(owner); }

        internal PeerDialog(PcFacts f, PartList p) : this(f, p, Ui.Lbl("", Theme.Base, Theme.Text)) { }
        PeerDialog(PcFacts f, PartList p, Label more) : base("Compare with a saved report", 860, 680, "A friend's PC, your old one, or this one a year ago: press “Save report” on the Overview there, bring the file here, and see both next to each other. The report holds the parts, the speeds and the scores; no serial numbers.", "Green is better, orange is behind. Empty means the other report doesn't say it: run the speed test and a scan there before saving it.", more)
        {
            facts = f; list = p; this.more = more; more.Dock = DockStyle.Fill; more.MaximumSize = Size.Empty; more.Margin = new Padding(0, 0, 0, Ui.S(4)); Ui.Col(grid, "What", 26); Ui.Col(grid, "This PC", 37); Ui.Col(grid, "The other PC", 37); Ui.Wrap(grid, 1, 2); foreach (DataGridViewColumn c in grid.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable; pick = Ui.Btn("Pick a report…", (s, e) => { string at = Ask(this); if (at != null) Load_(at); }, true); foot.Controls.Add(pick); foot.Controls.Add(Ui.Btn("Copy as text", (s, e) => { if (grid.Rows.Count > 0) Lookup.Copy(AsText()); }));
            AllowDrop = true; DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; DragDrop += (s, e) => { var g = (string[])e.Data.GetData(DataFormats.FileDrop); if (g.Length > 0) Load_(g[0]); }; Ui.Empty(grid, "Pick a report, or drop it here.", false);
        }
        internal string Answer { get { return says.Text; } }
        internal string More { get { return more.Text; } }

        internal void Load_(string path)
        {
            Peer other = null; try { if (new FileInfo(path).Length < 20000000) other = Peer.Read(File.ReadAllText(path, Encoding.UTF8)); } catch (Exception ex) { Util.Log("Compare a report: " + ex.Message); } grid.Rows.Clear(); more.Text = ""; if (other == null) { Tell(Sev.Warn, L.T("That's not a report of this app. Use “Save report” on the Overview of the other PC.")); return; }
            if (mine == null) mine = Peer.Now(facts); var rows = Peer.Rows(mine, other); foreach (var r in rows) { int i = grid.Rows.Add(r.What, r.Mine, r.Other); if (r.Better == 0) continue; var good = grid.Rows[i].Cells[r.Better > 0 ? 1 : 2].Style; var bad = grid.Rows[i].Cells[r.Better > 0 ? 2 : 1].Style; good.ForeColor = good.SelectionForeColor = Theme.Good; bad.ForeColor = bad.SelectionForeColor = Theme.Warn; } grid.ClearSelection();
            string who = other.Name.Length > 0 ? other.Name : L.T("The other PC"); int up = rows.Count(r => r.Better > 0), down = rows.Count(r => r.Better < 0); Tell(Sev.Info, L.F("Against {0}: better in {1}, behind in {2}.", who + (other.Made.Length > 0 ? " (" + other.Made + ")" : ""), up, down)); more.Text = string.Join("\n", Peer.Say(mine, other, list).Select(f => f.Title + (f.Detail.Length > 0 ? ". " + f.Detail : "")));
        }
        string AsText() { return says.Text + "\r\n" + more.Text.Replace("\n", "\r\n") + "\r\n\r\n" + string.Join("\r\n", grid.Rows.Cast<DataGridViewRow>().Select(r => string.Join("\t", r.Cells.Cast<DataGridViewCell>().Select(c => Convert.ToString(c.Value))))); }
    }
}
