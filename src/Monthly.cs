using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // "This month on my PC": what changed in the last 30 days, from what the app and Windows wrote down anyway. Nothing new is recorded.
    static class Monthly
    {
        internal static Func<int, List<CrashEvent>> Crashed = days => Crashes.Read(days); internal static Func<DateTime?> Copied = () => MyBackup.Last;

        // The number at the start and at the end of the time, when both are there.
        static bool Two(List<Snap> l, string key, out double a, out double b) { var v = l.Where(s => s.Of.ContainsKey(key)).ToList(); a = b = 0; if (v.Count < 2 || (v[v.Count - 1].When - v[0].When).TotalDays < 3) return false; a = v[0].Of[key]; b = v[v.Count - 1].Of[key]; return true; }

        public static List<Finding> Build(DateTime now, List<HistoryEntry> made, List<Snap> snaps, List<CrashEvent> crashes, DateTime? backup, List<Tuple<string, double>> prices)
        {
            var l = new List<Finding>(); Action<Sev, string, string> say = (s, t, d) => l.Add(new Finding(s, "Month", t, d, null)); var from = now.AddDays(-30); snaps = snaps.Where(s => s.When >= from && s.When <= now).OrderBy(s => s.When).ToList(); made = made.Where(h => h.When >= from && h.When <= now && !h.Undone).ToList(); double a, b;
            if (Two(snaps, "score", out a, out b)) say(b >= a ? Sev.Good : Sev.Info, b == a ? L.F("The health score stayed at {0}", b) : L.F(b > a ? "The health score went up from {0} to {1}" : "The health score went down from {0} to {1}", a, b), b < a ? L.T("The Overview shows what's new on the list.") : "");
            if (Two(snaps, "free", out a, out b)) { double d = b - a; if (Math.Abs(d) > 1e9) { int days = (int)Math.Max(3, (snaps[snaps.Count - 1].When - snaps[0].When).TotalDays); double left = d < 0 ? b / (-d / days) : -1; say(d < 0 && left < 60 ? Sev.Warn : Sev.Info, L.F(d < 0 ? "Drive {0} has {1} less room" : "Drive {0} has {1} more room", Util.W.Substring(0, 2), Util.Size((long)Math.Abs(d))), left > 0 && left < 365 ? L.F("At this pace it's full in about {0}.", left < 60 ? Util.Plural((int)Math.Max(1, left), "day", "days") : Util.Plural((int)(left / 30), "month", "months")) : ""); } else say(Sev.Good, L.F("Drive {0} has about as much room as before", Util.W.Substring(0, 2)), L.F("{0} free.", Util.Size((long)b))); }
            if (Two(snaps, "boot", out a, out b) && Math.Abs(b - a) > 4000) say(b > a ? Sev.Info : Sev.Good, L.F(b > a ? "Starting takes {0} s longer" : "Starting takes {0} s less", Math.Round(Math.Abs(b - a) / 1000)), b > a ? L.T("Start-up apps shows what came along.") : ""); if (Two(snaps, "programs", out a, out b) && a != b) say(Sev.Info, L.F("{0} on this PC", b > a ? Util.Plural((int)(b - a), "more program", "more programs") : Util.Plural((int)(a - b), "program less", "programs less")), "");
            int stop = crashes.Count(c => c.Kind == "bluescreen"), off = crashes.Count(c => c.Kind == "poweroff"), apps = crashes.Count(c => c.Kind == "crash" || c.Kind == "hang"); if (stop > 0) say(Sev.Bad, Util.Plural(stop, "blue screen", "blue screens"), L.T("“Crashes and freezes” under Repair explains them.")); if (off > 0) say(Sev.Warn, L.F("The PC went off without shutting down {0}", Util.Plural(off, "time", "times")), L.T("A power cut, the button held down, or a crash without a picture."));
            if (apps > 0) { var top = crashes.Where(c => c.Kind == "crash" || c.Kind == "hang").GroupBy(c => c.App).OrderByDescending(g => g.Count()).First(); say(top.Count() >= 5 ? Sev.Warn : Sev.Info, L.F("Programs crashed or froze {0}", Util.Plural(apps, "time", "times")), L.F("Most often: {0} ({1}).", top.Key, top.Count())); } else if (stop + off == 0) say(Sev.Good, L.T("No crashes"), "");
            var groups = made.Where(h => h.Area != "Settings").GroupBy(h => h.Area).OrderByDescending(g => g.Count()).ToList(); if (made.Count > 0) say(Sev.Info, L.F("{0} with this app", Util.Plural(made.Count, "change was made", "changes were made")), string.Join(", ", groups.Take(5).Select(g => L.T(g.Key) + ": " + g.Count())));
            if (backup.HasValue) { int d = (int)(now - backup.Value).TotalDays; say(d > 30 ? Sev.Warn : Sev.Good, d < 1 ? L.T("Your files were backed up today") : L.F("Your files were backed up {0} ago", Util.Plural(d, "day", "days")), d > 30 ? L.T("Plug the drive in and press “Back up my files”.") : ""); } else say(Sev.Info, L.T("No backup made with this app yet"), L.T("“Back up my files” under Repair copies them to a USB drive."));
            foreach (var p in prices.Where(p => Math.Abs(p.Item2) >= 5).OrderBy(p => p.Item2).Take(4)) say(p.Item2 < 0 ? Sev.Good : Sev.Info, L.F(p.Item2 < 0 ? "{0} got {1}% cheaper" : "{0} got {1}% more expensive", p.Item1, Math.Round(Math.Abs(p.Item2))), L.T("It's on your shopping list.")); return l;
        }

        // How prices of the parts on the shopping list moved, in percent.
        internal static List<Tuple<string, double>> Prices(DateTime now)
        {
            var r = new List<Tuple<string, double>>(); try { var log = PriceLog.Load(); foreach (var x in Shop.Load()) { List<PricePoint> pts; if (!log.TryGetValue(x.Text, out pts)) continue; pts = pts.Where(q => q.Day >= now.AddDays(-32)).ToList(); if (pts.Count < 2) continue; double a = pts[0].Lo + pts[0].Hi, b = pts[pts.Count - 1].Lo + pts[pts.Count - 1].Hi; if (a > 0) r.Add(Tuple.Create(x.Text, (b / a - 1) * 100)); } } catch (Exception ex) { Util.Log("This month: prices: " + ex.Message); } return r;
        }

        public static List<Finding> Now() { var now = DateTime.Now; List<CrashEvent> c; try { c = Crashed(30); } catch (Exception ex) { Util.Log("This month: crashes: " + ex.Message); c = new List<CrashEvent>(); } return Build(now, History.Load(), Compare.Load(), c, Copied(), Prices(now)); }

        // ---- Once a month, when somebody wants that ----

        public static bool On { get { return Settings.Bool("monthly", false); } set { Settings.SetBool("monthly", value); } }
        internal static bool Due(DateTime now) { string k = now.ToString("yyyy-MM"); if (!On || Settings.Get("monthlyTold") == k) return false; Settings.Set("monthlyTold", k); return true; }

        // A word in the corner, with the one thing that matters most.
        internal static void Tell(int minutes) { try { var l = Now(); var top = l.OrderByDescending(f => (int)f.Sev).FirstOrDefault(); if (top == null) return; AutoClean.Notify(L.T("Your PC this month"), top.Title + ". " + L.T("Click to see the whole month."), minutes > 0 ? minutes : 40, "--page tool:monthly"); } catch (Exception ex) { Util.Log("This month: " + ex.Message); } }

        static string H(string s) { return WebUtility.HtmlEncode(s ?? ""); }
        internal static string Html(List<Finding> l, DateTime now) { var sb = new StringBuilder(HtmlReport.Head(L.T("This month on my PC"))); sb.Append("<h1>" + H(L.T("This month on my PC")) + "</h1><div class=\"sub\">" + H(now.AddDays(-30).ToString("D", L.Culture) + " – " + now.ToString("D", L.Culture)) + "</div>"); foreach (var f in l) sb.Append("<div class=\"card\"><b>" + H(f.Title) + "</b><br>" + H(f.Detail) + "</div>"); return sb.Append("</main></body></html>").ToString(); }
    }

    // A window with a question, an answer in a line, and a list of findings under it.
    class FindingsDialog : CardDialog
    {
        protected readonly FlowLayoutPanel head, list; protected readonly Label says; internal List<Finding> All = new List<Finding>();
        protected FindingsDialog(string title, int width, string question, string text) : base(title, width) { head = Part(question, text); says = Says(head); list = Part(null, null); list.Visible = false; }
        internal string Answer { get { return says.Text; } }

        // under: something to put under a finding, like a chart.
        protected void Fill(List<Finding> l, Func<Finding, Control> under = null)
        {
            All = l; table.SuspendLayout(); list.SuspendLayout(); var old = list.Controls.Cast<Control>().ToList(); list.Controls.Clear(); foreach (var c in old) c.Dispose();
            foreach (var f in l) { list.Controls.Add(new Label { UseMnemonic = false, AutoSize = true, MaximumSize = new Size(Inside, 0), Font = Theme.Bold, ForeColor = f.Sev == Sev.Info ? Theme.Text : Theme.For(f.Sev), BackColor = Theme.Panel, Text = f.Title, Margin = new Padding(0, f == l[0] ? 0 : Ui.S(10), 0, 0) }); if (!string.IsNullOrEmpty(f.Detail)) list.Controls.Add(new Label { UseMnemonic = false, AutoSize = true, MaximumSize = new Size(Inside, 0), Font = Theme.Base, ForeColor = Theme.Text, BackColor = Theme.Panel, Text = f.Detail, Margin = new Padding(0, Ui.S(2), 0, 0) }); var more = under == null ? null : under(f); if (more != null) list.Controls.Add(more); }
            list.Visible = l.Count > 0; list.ResumeLayout(true); table.ResumeLayout(true);
        }
        internal static string AsText(string title, List<Finding> l) { return title + "\r\n" + string.Join("\r\n", l.Select(f => "- " + f.Title + (string.IsNullOrEmpty(f.Detail) ? "" : ". " + f.Detail))); }
    }

    class MonthlyDialog : FindingsDialog
    {
        internal static Func<List<Finding>> Source = Monthly.Now;
        public static void Open(IWin32Window owner) { using (var d = new MonthlyDialog()) d.ShowDialog(owner); }

        internal MonthlyDialog() : base("This month on my PC", 700, "The last 30 days", "Put together from what this app and Windows write down anyway. It stays on this PC.")
        {
            var t = Tick("Tell me once a month", Monthly.On); t.CheckedChanged += (s, e) => { Monthly.On = t.Checked; if (t.Checked) Settings.Set("monthlyTold", DateTime.Now.ToString("yyyy-MM")); }; Ui.TipOn(t, L.T("A small message in the corner, the first time the weekly maintenance or the hourly check runs in a new month. One of those has to be on in Settings.")); head.Controls.Add(t);
            foot.Controls.Add(Ui.Btn("Print or save", (s, e) => Print())); foot.Controls.Add(Ui.Btn("Copy as text", (s, e) => { if (All.Count > 0) Lookup.Copy(AsText(L.T("This month on my PC"), All)); })); Tell(says, Sev.Info, L.T("Adding it up…")); Shown += async (s, e) => await Look(); Ready();
        }
        internal async Task Look() { var l = await Task.Run(Source); if (closing || IsDisposed) return; int bad = l.Count(f => f.Sev >= Sev.Warn); Tell(says, bad > 0 ? Sev.Warn : Sev.Good, bad > 0 ? L.F("{0} to look at.", Util.Plural(bad, "thing", "things")) : L.T("A quiet month.")); Fill(l.OrderByDescending(f => f.Sev >= Sev.Warn ? (int)f.Sev : 0).ToList()); }
        internal string Print() { var now = DateTime.Now; string path = HtmlReport.Keep(Monthly.Html(All, now), L.T("This month on my PC") + " " + now.ToString("yyyy-MM") + ".html"); Tell(says, Sev.Good, L.F("Saved, and open in your browser: {0}", path)); if (Power.Armed) Util.Open(path); return path; }
    }

    // ---- Warmer than before? ----

    // "Dust reminder": the graphics card's and the drives' temperatures, noted now and then, compared over months. Fans full of
    // dust show as a slow climb long before anything slows down.
    class HeatPoint { public DateTime When; public string Name, Kind; public double C; }   // Kind: "idle", "game", "test"

    static class Warmth
    {
        static readonly object gate = new object(); static string FilePath { get { return Path.Combine(Util.AppDir, "warmth.txt"); } }
        public static DateTime? Cleaned { get { return Settings.Time("dustCleaned"); } set { Settings.SetTime("dustCleaned", value); } }
        public static int Every { get { return Settings.Int("dustEvery", 0); } set { Settings.SetInt("dustEvery", value); } }   // months; 0: no reminder

        internal static HeatPoint Parse(string line) { var p = line.Split('\t'); DateTime t; double c; return p.Length == 4 && DateTime.TryParse(p[0], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out t) && double.TryParse(p[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out c) && c > 0 && c < 125 ? new HeatPoint { When = t, Name = p[1], Kind = p[2], C = c } : null; }
        public static List<HeatPoint> Load() { lock (gate) try { return File.Exists(FilePath) ? File.ReadAllLines(FilePath, Encoding.UTF8).Select(Parse).Where(x => x != null).OrderBy(x => x.When).ToList() : new List<HeatPoint>(); } catch (IOException) { return new List<HeatPoint>(); } }
        // One a day for each kind is enough.
        public static void Note(string name, string kind, double c, DateTime when) { if (string.IsNullOrEmpty(name) || c <= 0 || c >= 125) return; lock (gate) try { var l = Load(); if (kind == "idle" && l.Any(x => x.Name == name && x.Kind == kind && x.When.Date == when.Date)) return; l.Add(new HeatPoint { When = when, Name = name.Replace('\t', ' '), Kind = kind, C = c }); Directory.CreateDirectory(Util.AppDir); File.WriteAllLines(FilePath, l.Skip(Math.Max(0, l.Count - 1500)).Select(x => x.When.ToString("o", System.Globalization.CultureInfo.InvariantCulture) + "\t" + x.Name + "\t" + x.Kind + "\t" + x.C.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)), new UTF8Encoding(false)); } catch (Exception ex) { Util.Log("Temperatures: " + ex.Message); } }

        // After a scan. Only while the card has nothing to do, so the numbers can be compared.
        internal static void Look() { try { using (var m = new LiveMeter()) { m.Read(); System.Threading.Thread.Sleep(700); var n = m.Read(); if (m.Gpu != null && n.Temp.HasValue && n.Gpu.HasValue && n.Gpu < 15) Note(m.Gpu.Name, "idle", n.Temp.Value, DateTime.Now); foreach (var d in m.Ssds) { double? t = DriveHeat.Read(d.Number); if (t.HasValue) Note(d.Name, "idle", t.Value, DateTime.Now); } } } catch (Exception ex) { Util.Log("Temperatures: " + ex.Message); } }

        static double Mid(List<HeatPoint> l) { var s = l.Select(x => x.C).OrderBy(x => x).ToList(); return s[s.Count / 2]; }

        // The newest five against those from at least six weeks before. Since the last cleaning, if there was one.
        public static List<Finding> Judge(List<HeatPoint> all, DateTime now, DateTime? cleaned, int every)
        {
            var l = new List<Finding>(); foreach (var g in all.GroupBy(x => new { x.Name, x.Kind }).OrderBy(g => g.Key.Kind == "idle"))
            {
                var v = g.OrderBy(x => x.When).ToList(); string kind = g.Key.Kind == "idle" ? L.T("doing nothing") : g.Key.Kind == "game" ? L.T("in games") : L.T("in the test"); var late = v.Where(x => x.When > now.AddDays(-30)).Reverse().Take(5).ToList(); if (late.Count == 0) continue; var early = v.Where(x => x.When < late.Min(q => q.When).AddDays(-42) && (!cleaned.HasValue || x.When > cleaned.Value.AddDays(-1))).Take(12).ToList(); double c = Mid(late);
                if (early.Count < 2) { if (!l.Any(f => f.Item == g.Key.Name)) l.Add(new Finding(Sev.Info, "Temperature", L.F("{0}: {1} {2}", g.Key.Name, LiveDialog.Degrees(c), kind), L.T("There's nothing older to compare with yet. It gets noted with each scan of the Overview."), null).About(g.Key.Name)); continue; } double up = c - Mid(early); int need = g.Key.Kind == "idle" ? 9 : 7;
                l.Add(up >= need ? new Finding(Sev.Warn, "Temperature", L.F("{0} gets warmer: {1} more than in {2} ({3})", g.Key.Name, L.Es ? Math.Round(up) + " °C" : Math.Round(up) + " °C", early[0].When.ToString("MMMM yyyy", L.Culture), kind), L.T("That's typical for dust. Turn the PC off, and blow out the fans and filters with canned air; hold the fan blades still while you do. A hot summer can also be the reason."), "tools").About(g.Key.Name) : new Finding(Sev.Good, "Temperature", L.F("{0}: {1} {2}", g.Key.Name, LiveDialog.Degrees(c), kind), up <= -need ? L.F("{0} °C cooler than before.", Math.Round(-up)) : L.T("About the same as before."), null).About(g.Key.Name));
            }
            if (every > 0) { var since = cleaned; int months = since.HasValue ? (int)((now - since.Value).TotalDays / 30.4) : -1; if (months < 0 || months >= every) l.Insert(0, new Finding(Sev.Info, "Temperature", L.T("Time to clean the dust out of the PC"), months < 0 ? L.T("You asked to be reminded. Press “I cleaned it today” afterwards.") : L.F("The last time was {0} ago.", Util.Plural(months, "month", "months")), null)); } return l;
        }

        // For the Overview: only what needs a look.
        public static List<Finding> ForOverview(DateTime now) { return Judge(Load(), now, Cleaned, Every).Where(f => f.Sev == Sev.Warn || f.Item == null).Select(f => { f.Page = "tool:warmth"; return f; }).ToList(); }
    }

    class WarmthDialog : FindingsDialog
    {
        internal static Func<List<HeatPoint>> Source = Warmth.Load; readonly ComboBox every;
        public static void Open(IWin32Window owner) { using (var d = new WarmthDialog()) d.ShowDialog(owner); }

        internal WarmthDialog() : base("Is my PC getting warmer?", 700, "Dust in the fans shows here first", "Each full scan notes how warm the graphics card and the fast drives are, and so do “Record a game” and the graphics card test. Here you see how that changes over the months.")
        {
            every = Ui.Combo(220); foreach (int m in new[] { 0, 3, 6, 12 }) every.Items.Add(m == 0 ? L.T("Don't remind me to clean it") : L.F("Remind me every {0} months", m)); every.AccessibleName = L.T("Reminder"); every.SelectedIndex = Math.Max(0, Array.IndexOf(new[] { 0, 3, 6, 12 }, Warmth.Every)); every.SelectedIndexChanged += (s, e) => { Warmth.Every = new[] { 0, 3, 6, 12 }[every.SelectedIndex]; Look(); };
            Row(head, every, Ui.Btn("I cleaned it today", (s, e) => { Warmth.Cleaned = DateTime.Now; Look(); Tell(says, Sev.Good, L.T("Noted. From now on it's compared with the time after today.")); })); Look(); Ready();
        }

        internal void Look()
        {
            var all = Source(); var l = Warmth.Judge(all, DateTime.Now, Warmth.Cleaned, Warmth.Every); int bad = l.Count(f => f.Sev == Sev.Warn); Tell(says, bad > 0 ? Sev.Warn : l.Count == 0 ? Sev.Info : Sev.Good, bad > 0 ? L.T("Something gets warmer than it used to.") : l.Count == 0 ? L.T("Nothing noted yet. Run a full scan on the Overview; it takes a few weeks to say more.") : L.T("Nothing gets warmer than it should.")); var drawn = new HashSet<string>();
            Fill(l, f => { if (f.Item == null || !drawn.Add(f.Item)) return null; var v = all.Where(x => x.Name == f.Item).GroupBy(x => x.Kind).OrderByDescending(g => g.Count()).First().OrderBy(x => x.When).Select(x => (double?)x.C).ToList(); return v.Count < 6 ? null : new PlayLine(v, 100, Theme.Accent, Inside - Ui.S(10), Ui.S(60)) { AccessibleName = f.Item, Margin = new Padding(0, Ui.S(6), 0, 0) }; });
        }
    }
}
