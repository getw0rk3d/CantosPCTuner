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
using Microsoft.Win32;

namespace PCTuner
{
    // Help for somebody else, without taking over their PC: they save one file, the helper opens it here and sees what's wrong and
    // what to tell them. Names, folders, e-mail and network addresses are taken out before the file is written. It's an ordinary
    // web page, so its owner can read all of it first.
    class HelpFile
    {
        public class Point { public Sev Sev; public string Title = "", Detail = "", Page = "", Fix = ""; }
        public string Problem = "", Made = "", App = ""; public readonly Dictionary<string, string> Facts = new Dictionary<string, string>(); public readonly Dictionary<string, double> Num = new Dictionary<string, double>(); public readonly List<Point> Points = new List<Point>(); public readonly List<string> Starts = new List<string>(), Crashed = new List<string>();
        const string Start = "<script type=\"application/json\" id=\"cantos-help\">", End = "</script>";
        internal static readonly string[] FactKeys = { "windows", "cpu", "gpu", "board", "drive", "driveKind", "ramType", "bios", "gpuDriver" }, NumKeys = { "score", "ram", "vram", "sizeC", "freeC", "boot", "days", "startup", "blue", "off", "gpuReset", "crashes", "restart" };

        // ---------- Taking out what's private ----------

        static readonly string[] Common = { "user", "users", "admin", "administrator", "owner", "usuario", "windows", "public", "default", "guest", "pc", "home", "workgroup", "hp", "dell", "lenovo", "asus", "acer", "microsoft", "game", "games" };
        // Names that stand for a person or this PC: its own name, the accounts and their folders, and who Windows is registered to.
        internal static List<string> Names()
        {
            var l = new List<string> { Environment.UserName, Environment.MachineName, Environment.UserDomainName, Path.GetFileName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)) };
            try { string users = Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)); if (users != null) l.AddRange(Directory.GetDirectories(users).Select(Path.GetFileName)); } catch (Exception) { }
            foreach (var k in new[] { @"SOFTWARE\Microsoft\Windows NT\CurrentVersion" }) try { using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)) using (var o = b.OpenSubKey(k)) if (o != null) { l.Add(o.GetValue("RegisteredOwner") as string); l.Add(o.GetValue("RegisteredOrganization") as string); } } catch (Exception) { }
            return l;
        }

        public static string Scrub(string text, IEnumerable<string> names)
        {
            if (string.IsNullOrEmpty(text)) return ""; string s = text; var o = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
            s = Regex.Replace(s, @"(?<![\w.+-])[\w.+-]+@[\w-]+(\.[\w-]+)+", L.T("(e-mail)"), o); s = Regex.Replace(s, @"([a-z]:\\(?:Users|Usuarios)\\)[^\\/:*?""<>|\r\n]+", "$1…", o); s = Regex.Replace(s, @"\\\\[^\\\s]+\\[^\s,;""]+", L.T("(network folder)"), o);
            s = Regex.Replace(s, @"\b(?:[0-9a-f]{2}[:-]){5}[0-9a-f]{2}\b", L.T("(address)"), o); s = Regex.Replace(s, @"\b(?:10|127|169\.254|172\.(?:1[6-9]|2\d|3[01])|192\.168)(?:\.\d{1,3}){2,3}\b", L.T("(address)"), o); s = Regex.Replace(s, @"\b[0-9a-f]{1,4}(?::[0-9a-f]{0,4}){3,7}\b", m => m.Value.Contains("::") || m.Value.Count(c => c == ':') >= 5 ? L.T("(address)") : m.Value, o);
            s = Regex.Replace(s, @"\bS-1-5-21-[\d-]+", L.T("(account)"), o); s = Regex.Replace(s, @"\b(serial(?: number)?|n[uú]mero de serie|s/n)\s*[:=]?\s*[A-Z0-9-]{6,}", "$1 …", o);
            foreach (var n in names.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(x => x.Length)) if (n.Length >= 3 && !Common.Contains(n.ToLowerInvariant())) s = Regex.Replace(s, @"(?<![\p{L}\p{N}])" + Regex.Escape(n) + @"(?![\p{L}\p{N}])", "…", o); return s;
        }

        // ---------- Writing it ----------

        public static HelpFile Of(string problem, PcFacts f, List<Finding> findings, List<StartupItem> startup, List<CrashEvent> crashes, IEnumerable<string> names, double boot, double days, bool restart)
        {
            var h = new HelpFile { Made = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), App = Updater.CurrentText }; var known = names.ToList(); Func<string, string> clean = s => Scrub(s, known).Trim(); h.Problem = clean(problem); if (h.Problem.Length > 1500) h.Problem = h.Problem.Substring(0, 1500);
            var p = Peer.Mine(f, null, new List<SpeedMark>(), new Dictionary<string, double>()); foreach (var k in FactKeys) { string v = clean(p.Word(k)); if (v.Length > 0) h.Facts[k] = v; } foreach (var k in new[] { "ram", "vram" }) if (p.Num(k) > 0) h.Num[k] = p.Num(k);
            Action<string, double> num = (k, v) => { if (v > 0) h.Num[k] = Math.Round(v, 1); }; num("score", Fixes.Score(findings)); num("sizeC", f.SizeC / 1073741824.0); num("freeC", f.FreeC / 1073741824.0); num("boot", boot); num("days", days); num("restart", restart ? 1 : 0); num("blue", crashes.Count(c => c.Kind == "bluescreen")); num("off", crashes.Count(c => c.Kind == "poweroff")); num("gpuReset", crashes.Count(c => c.Kind == "gpu"));
            foreach (var x in Ignored.Left(findings).Where(x => x.Sev >= Sev.Info).OrderByDescending(x => (int)x.Sev).Take(60)) h.Points.Add(new Point { Sev = x.Sev, Title = clean(L.T(x.Title)), Detail = clean(L.T(x.Detail)), Page = x.Page ?? "", Fix = x.Fix != null ? L.T(x.FixText) : "" });
            var on = (startup ?? new List<StartupItem>()).Where(s => s.Enabled).Select(s => clean(s.Name)).Where(s => s.Length > 0).Distinct().ToList(); num("startup", on.Count); h.Starts.AddRange(on.Take(60)); var apps = Crashes.ByApp(crashes); num("crashes", apps.Sum(a => a.Crashes + a.Hangs)); h.Crashed.AddRange(apps.Take(12).Select(a => clean(a.Name) + ": " + string.Join(", ", new[] { a.Crashes > 0 ? Util.Plural(a.Crashes, "crash", "crashes") : null, a.Hangs > 0 ? Util.Plural(a.Hangs, "freeze", "freezes") : null }.Where(t => t != null)))); return h;
        }

        public string Html()
        {
            Func<string, string> e = WebUtility.HtmlEncode; var b = new StringBuilder(HtmlReport.Head(L.T("Help for a PC"))); b.Append("<h1>" + e(L.T("Help for a PC")) + "</h1><div class=\"sub\">" + e(L.F("Made by Cantos PC Tuner {0} on {1}. Names, folders, e-mail and network addresses were taken out.", App, Made)) + "</div>");
            if (Problem.Length > 0) b.Append("<div class=\"card\"><div class=\"k\">" + e(L.T("The problem")) + "</div><div class=\"v\">" + e(Problem).Replace("\n", "<br>") + "</div></div>"); b.Append("<div class=\"card\">" + e(L.T("To the helper: open this file in Cantos PC Tuner (All tools → Get help from somebody → I'm helping). It shows what to do first and writes the answer for you.")) + "</div>");
            b.Append("<div class=\"card grid\">"); foreach (var l in Lines()) b.Append("<div><div class=\"k\">" + e(l.Item1) + "</div><div class=\"v\">" + e(l.Item2) + "</div></div>"); b.Append("</div><h2>" + e(L.T("What the check found")) + "</h2><table>"); foreach (var p in Points) b.Append("<tr><td><span class=\"tag " + (p.Sev == Sev.Bad ? "bad" : p.Sev == Sev.Warn ? "warn" : "info") + "\">" + e(L.T(p.Sev == Sev.Bad ? "Fix this" : p.Sev == Sev.Warn ? "Look at this" : "Good to know")) + "</span></td><td><b>" + e(p.Title) + "</b><br>" + e(p.Detail) + "</td></tr>"); b.Append("</table>");
            if (Crashed.Count > 0) b.Append("<h2>" + e(L.T("Crashes and freezes")) + "</h2><div class=\"card\">" + string.Join("<br>", Crashed.Select(e)) + "</div>"); if (Starts.Count > 0) b.Append("<h2>" + e(L.T("Start-up apps")) + "</h2><div class=\"card\">" + e(string.Join(", ", Starts)) + "</div>");
            var d = new Dictionary<string, object> { { "problem", Problem }, { "made", Made }, { "app", App }, { "facts", Facts }, { "num", Num }, { "points", Points.Select(p => new Dictionary<string, object> { { "s", (int)p.Sev }, { "t", p.Title }, { "d", p.Detail }, { "p", p.Page }, { "f", p.Fix } }).ToList() }, { "starts", Starts }, { "crashed", Crashed } };
            return b.Append(Start + new JavaScriptSerializer { MaxJsonLength = 20000000 }.Serialize(d).Replace("<", "\\u003c") + End + "</main></body></html>").ToString();
        }

        // ---------- Reading one ----------

        static string Clean(object o, int most) { string s = o as string ?? ""; s = Regex.Replace(s, @"[^\S\n]+|[\p{C}-[\n]]+", " ").Trim(); return s.Length > most ? s.Substring(0, most) : s; }

        // The file comes from somebody else: only known words are taken, as plain text and numbers. Null: it's not such a file.
        public static HelpFile Read(string html)
        {
            if (string.IsNullOrEmpty(html) || html.Length > 5000000) return null; int a = html.LastIndexOf(Start, StringComparison.Ordinal); if (a < 0) return null; a += Start.Length; int z = html.IndexOf(End, a, StringComparison.Ordinal); if (z < 0) return null;
            Dictionary<string, object> d; try { d = new JavaScriptSerializer { RecursionLimit = 8, MaxJsonLength = 5000000 }.DeserializeObject(html.Substring(a, z - a)) as Dictionary<string, object>; } catch (Exception) { return null; } if (d == null) return null; Func<Dictionary<string, object>, string, object> of = (x, k) => { object v; return x.TryGetValue(k, out v) ? v : null; };
            var h = new HelpFile { Problem = Clean(of(d, "problem"), 1500), Made = Clean(of(d, "made"), 20), App = Clean(of(d, "app"), 20) }; var f = of(d, "facts") as Dictionary<string, object>; if (f != null) foreach (var k in FactKeys) { string v = Clean(of(f, k), 140); if (v.Length > 0) h.Facts[k] = v; }
            var n = of(d, "num") as Dictionary<string, object>; if (n != null) foreach (var k in NumKeys) { object v = of(n, k); double x; if (v != null && !(v is string) && !(v is IEnumerable) && double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out x) && x > 0 && x < 1e7) h.Num[k] = x; }
            foreach (var o in (of(d, "points") as object[] ?? new object[0]).OfType<Dictionary<string, object>>().Take(80)) { int s; int.TryParse(Convert.ToString(of(o, "s"), CultureInfo.InvariantCulture), out s); var p = new Point { Sev = (Sev)Math.Max(1, Math.Min(3, s)), Title = Clean(of(o, "t"), 200), Detail = Clean(of(o, "d"), 600), Page = Clean(of(o, "p"), 40), Fix = Clean(of(o, "f"), 60) }; if (p.Title.Length > 0) h.Points.Add(p); }
            h.Starts.AddRange((of(d, "starts") as object[] ?? new object[0]).Select(x => Clean(x, 80)).Where(x => x.Length > 0).Take(80)); h.Crashed.AddRange((of(d, "crashed") as object[] ?? new object[0]).Select(x => Clean(x, 120)).Where(x => x.Length > 0).Take(20)); return h.Facts.Count == 0 && h.Points.Count == 0 ? null : h;
        }

        double N(string k) { double v; return Num.TryGetValue(k, out v) ? v : 0; }
        string W(string k) { string v; return Facts.TryGetValue(k, out v) ? v : ""; }

        // The PC in a few lines.
        public List<Tuple<string, string>> Lines()
        {
            var l = new List<Tuple<string, string>>(); Action<string, string> add = (k, v) => { if (v.Length > 0) l.Add(Tuple.Create(L.T(k), v)); }; Func<double, string> n = v => v.ToString("N0", L.Culture); add("Health score", N("score") > 0 ? n(N("score")) : ""); add("Windows", W("windows")); add("Processor", W("cpu")); add("Graphics card", W("gpu") + (N("vram") > 0 ? " (" + n(N("vram")) + " GB)" : "")); add("Memory", N("ram") > 0 ? n(N("ram")) + " GB " + W("ramType") : ""); add("Windows drive", (W("driveKind") + (N("sizeC") > 0 ? ", " + L.F("{0} free of {1}", n(N("freeC")) + " GB", n(N("sizeC")) + " GB") : "")).Trim(',', ' '));
            add("Motherboard", W("board")); add("Last start-up", N("boot") > 0 ? n(N("boot")) + " s" : ""); add("Since the last restart", N("days") >= 1 ? Util.Plural((int)N("days"), "day", "days") : ""); add("Start-up apps", N("startup") > 0 ? n(N("startup")) : ""); return l;
        }

        // Where it is in the program, in words somebody can be told over the phone.
        internal static string Place(Point p)
        {
            if (p.Fix.Length > 0) return L.F("Overview: press “{0}” next to it", p.Fix); string k = p.Page.Split(':')[0]; var names = new Dictionary<string, string> { { "overview", "Overview" }, { "cleaner", "Cleaner" }, { "programs", "Programs" }, { "startup", "Start-up apps" }, { "tidy", "Windows tidy-up" }, { "drivers", "Drivers" }, { "security", "Security" }, { "disk", "Disk space" }, { "repair", "Repair" }, { "gaming", "Gaming" }, { "thispc", "This PC" }, { "settings", "Settings" }, { "history", "History" } }; string n;
            if (names.TryGetValue(k, out n)) return L.F("Page: {0}", L.T(n)); return p.Page == "dialog:crashes" ? L.T("Repair → Crashes and freezes") : p.Page == "dialog:backup" ? L.T("Repair → Back up my files") : p.Page == "dialog:changes" ? L.T("Overview: What changed?") : p.Page == "dialog:sleep" ? L.T("Repair → Sleep and wake") : "";
        }

        // What to tell them, the most important first: what the check found, and what the numbers say besides.
        public List<Point> Steps()
        {
            var l = new List<Point>(); Action<Sev, string, string, string> add = (s, t, d, p) => l.Add(new Point { Sev = s, Title = L.T(t), Detail = d, Page = p });
            if (Points.Any(p => p.Sev == Sev.Bad && p.Page == "disk:3")) add(Sev.Bad, "First of all: copy the important files to another drive", L.T("A drive is failing. Everything else can wait until the files are safe."), "dialog:backup");
            if (N("sizeC") > 0 && N("freeC") / N("sizeC") < 0.1 && !Points.Any(p => p.Sev >= Sev.Warn && p.Page.StartsWith("disk"))) add(Sev.Warn, "Make room on the Windows drive", L.F("Only {0} are free. Windows gets slow and updates fail without room.", N("freeC").ToString("N0", L.Culture) + " GB"), "cleaner");
            if (N("restart") > 0 || N("days") >= 7) add(Sev.Warn, "Restart the PC", N("restart") > 0 ? L.T("Windows waits for a restart to finish something. Choose Restart, not Shut down.") : L.F("It has been on for {0}. Choose Restart, not Shut down: that alone solves a lot.", Util.Plural((int)N("days"), "day", "days")), "");
            l.AddRange(Points.Where(p => p.Sev >= Sev.Warn));
            if (N("blue") >= 2) add(Sev.Warn, "Several blue screens lately", L.F("{0} in 30 days. The crash list says what each one points to.", N("blue").ToString("N0", L.Culture)), "dialog:crashes"); if (N("off") >= 3) add(Sev.Warn, "It went off suddenly several times", L.T("Heat, the power supply or the plug. Ask whether it happens while playing."), "dialog:crashes");
            if (W("driveKind") == "HDD") add(Sev.Info, "Windows is on a hard drive, not an SSD", L.T("Nothing makes an old PC faster than an SSD. Show them This PC → What can I upgrade?"), "thispc:1"); if (N("ram") > 0 && N("ram") < 7) add(Sev.Info, "Very little memory", L.F("{0} GB is too little for Windows 11 and a browser. Show them This PC → What can I upgrade?", N("ram").ToString("N0", L.Culture)), "thispc:1"); if (N("startup") > 15) add(Sev.Info, "A lot starts with Windows", L.F("{0} start-up apps are on. Turn off what isn't needed.", N("startup").ToString("N0", L.Culture)), "startup:0");
            return l.OrderByDescending(p => (int)p.Sev).ToList();
        }

        // Ready to send: a friendly list they can follow one by one.
        public string Message(List<Point> steps)
        {
            var b = new StringBuilder(L.T("Hi! I looked at the file from your PC.") + " "); if (steps.Count == 0) return b.Append(L.T("I found nothing wrong in it. Tell me once more what happens, and when.")).ToString(); b.Append(L.T("Do these one after another in Cantos PC Tuner, then tell me if it's better:")).Append("\r\n"); int i = 0;
            foreach (var s in steps) { string w = Place(s); b.Append("\r\n" + ++i + ". " + s.Title + (s.Detail.Length > 0 ? "\r\n   " + s.Detail.Replace("\n", " ") : "") + (w.Length > 0 ? "\r\n   → " + w : "") + "\r\n"); } return b.ToString();
        }
    }

    // Get help from somebody / I'm helping somebody.
    class HelpDialog : CardDialog
    {
        readonly OverviewPage page; readonly Func<PcFacts> facts; readonly TextBox box; readonly Label says, says2; readonly Button save, look, show; internal string Saved;
        internal static Func<IWin32Window, string, string> Where = (o, name) => { using (var d = new SaveFileDialog { FileName = name, Filter = L.T("Web page") + "|*.html", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Title = L.T("Where should the file go?") }) return d.ShowDialog(o) == DialogResult.OK ? d.FileName : null; };
        internal static Func<IWin32Window, string> Pick = o => { using (var d = new OpenFileDialog { CheckFileExists = true, Title = L.T("Open the file they sent"), Filter = L.T("Web page") + "|*.html;*.htm" }) return d.ShowDialog(o) == DialogResult.OK ? d.FileName : null; };
        public static void Open(MainForm m) { using (var d = new HelpDialog(m.Get<OverviewPage>("overview"), () => MyParts.With(ThisPc.Read()))) d.ShowDialog(m); }

        internal HelpDialog(OverviewPage page, Func<PcFacts> facts) : base("Get help from somebody", 680)
        {
            this.page = page; this.facts = facts; var p = Part("I need help", "Save one file and send it to somebody who knows computers. It holds what's in this PC, what the check found, and what crashed. Your name, your folders, e-mail and network addresses are left out, and nothing is sent by itself."); p.Controls.Add(Word("What's the problem? Write it the way you'd tell a friend."));
            box = new TextBox { Multiline = true, Width = Inside, Height = Ui.S(74), BackColor = Theme.Panel2, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, ScrollBars = ScrollBars.None, MaxLength = 1500, Margin = new Padding(0, Ui.S(4), 0, 0), AccessibleName = L.T("What's the problem?") }; p.Controls.Add(box);
            save = Ui.Btn("Save the file…", async (s, e) => await Save(), true); look = Ui.Btn("Read it first", (s, e) => Util.Open(Saved)); show = Ui.Btn("Show it in its folder", (s, e) => Util.ShowInExplorer(Saved)); look.Enabled = show.Enabled = false; Row(p, save, look, show); says = Says(p);
            var q = Part("I'm helping", "Open the file they sent you. You see their PC, what to do first, and a ready answer to send back."); Row(q, Ui.Btn("Open their file…", (s, e) => { string at = Pick(this); if (at != null) Load_(at); })); says2 = Says(q);
            AllowDrop = true; DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; DragDrop += (s, e) => { var g = e.Data.GetData(DataFormats.FileDrop) as string[]; if (g != null && g.Length > 0) Load_(g[0]); }; Ready();
        }

        internal async Task Save()
        {
            string at = Where(this, L.T("Help for my PC") + " " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".html"); if (at == null) return; save.Enabled = false; Tell(says, Sev.Info, L.T(page.Scanned ? "Writing the file…" : "Checking this PC first. That takes about a minute…"));
            try
            {
                if (!page.Scanned) await page.Ready(); var list = page.Findings.ToList(); string text = box.Text;
                string html = await Task.Run(() => { var f = facts(); var boot = Health.LastBoot(); return HelpFile.Of(text, f, list, StartupMgr.List(), Crashes.Read(30), HelpFile.Names(), boot == null ? 0 : boot.Item1 / 1000, Slow.DaysOn(), Slow.RestartWaits()).Html(); });
                File.WriteAllText(at, html, new UTF8Encoding(false)); Saved = at; if (closing) return; look.Enabled = show.Enabled = true; Tell(says, Sev.Good, L.F("Saved: {0}. Read it first if you like, then send it as an attachment.", Path.GetFileName(at)));
            }
            catch (Exception ex) { Util.Log("Help file: " + ex); if (!closing) Tell(says, Sev.Bad, L.F("That didn't work: {0}", ex.Message)); }
            finally { if (!closing) save.Enabled = true; }
        }

        internal HelpFile Load_(string path)
        {
            HelpFile h = null; try { if (new FileInfo(path).Length < 5000000) h = HelpFile.Read(File.ReadAllText(path, Encoding.UTF8)); } catch (Exception ex) { Util.Log("Help file: " + ex.Message); }
            if (h == null) { Tell(says2, Sev.Warn, L.T("That's not a file from “Get help from somebody”. A saved report can be opened with “Compare with a saved report”.")); return null; } Tell(says2, Sev.Info, ""); if (!Program.Testing) HelpViewDialog.Open(this, h); return h;
        }
        internal TextBox Box { get { return box; } } internal string Answer { get { return says.Text; } } internal string Answer2 { get { return says2.Text; } }
    }

    // What the helper sees.
    class HelpViewDialog : ListDialog
    {
        readonly HelpFile file; readonly List<HelpFile.Point> steps;
        public static void Open(IWin32Window owner, HelpFile h) { using (var d = new HelpViewDialog(h)) d.ShowDialog(owner); }

        internal HelpViewDialog(HelpFile h) : base("Helping somebody", 900, 720, L.F("Their PC, as of {0}. Untick what you don't want to tell them, then copy the answer.", h.Made), "“Copy the answer” writes a message with the ticked steps, each with the page and button in this program. Paste it into an e-mail or a chat.", Head(h))
        {
            file = h; steps = h.Steps(); Ui.CheckCol(grid); Ui.Col(grid, "What to do", 40); Ui.Col(grid, "Why", 60); Ui.Wrap(grid, 1, 2); foreach (var s in steps) { int i = grid.Rows.Add(s.Sev >= Sev.Warn, s.Title, s.Detail + (HelpFile.Place(s).Length > 0 ? "\n→ " + HelpFile.Place(s) : "")); grid.Rows[i].Tag = s; grid.Rows[i].Cells[1].Style.ForeColor = Theme.For(s.Sev); } foreach (DataGridViewColumn c in grid.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
            Ui.Empty(grid, "Nothing wrong found in this file.", false); foot.Controls.Add(Ui.Btn("Copy the answer", (s, e) => { Lookup.Copy(Text_()); Tell(Sev.Good, L.T("Copied. Paste it into your answer.")); }, true)); if (h.Crashed.Count + h.Starts.Count > 0) foot.Controls.Add(Ui.Btn("Crashes and start-up apps", (s, e) => MessageBox.Show(this, More(), L.T("Crashes and start-up apps"))));
            Tell(steps.Any(s => s.Sev == Sev.Bad) ? Sev.Bad : steps.Any(s => s.Sev == Sev.Warn) ? Sev.Warn : Sev.Good, steps.Count == 0 ? L.T("Nothing wrong found.") : L.F("{0} to do, the most important first", Util.Plural(steps.Count, "thing", "things")));
        }

        static Control Head(HelpFile h) { var l = Ui.Lbl("", Theme.Base, Theme.Text); l.Dock = DockStyle.Fill; l.Margin = new Padding(0, 0, 0, Ui.S(8)); l.Text = (h.Problem.Length > 0 ? "“" + (h.Problem.Length > 400 ? h.Problem.Substring(0, 400) + "…" : h.Problem) + "”\n\n" : "") + string.Join("  ·  ", h.Lines().Select(x => x.Item1 + ": " + x.Item2)); return l; }
        internal string Text_() { return file.Message(grid.Rows.Cast<DataGridViewRow>().Where(r => r.Cells[0].Value is bool && (bool)r.Cells[0].Value).Select(r => (HelpFile.Point)r.Tag).ToList()); }
        string More() { return (file.Crashed.Count > 0 ? L.T("Crashes and freezes") + ":\n" + string.Join("\n", file.Crashed) + "\n\n" : "") + (file.Starts.Count > 0 ? L.T("Start-up apps") + ":\n" + string.Join(", ", file.Starts) : ""); }
    }
}
