using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCTuner
{
    // What a game was played with: the driver, Windows, the game's own version and its settings. Kept in every recording, so that two of
    // them can be compared, and so that "it's slower since the update" can be told.
    static class PlayWith
    {
        internal static Func<string, Dictionary<string, string>> Read = Look; internal static Func<string, Dictionary<string, string>> Sets = Settings_;   // the self-test puts stand-ins here

        internal static Dictionary<string, string> Windows()
        {
            var d = new Dictionary<string, string>(); Action<string, string> add = (k, v) => { v = PlaySession.Plain(v); if (v.Length > 0) d[k] = v; };
            const string cv = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion"; string build = Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry64, cv, "CurrentBuild") as string; object ubr = Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry64, cv, "UBR"); if (build != null) add("windows", build + (ubr is int ? "." + ubr : ""));
            return d;
        }
        static Dictionary<string, string> Look(string path)
        {
            var d = Windows(); Action<string, string> add = (k, v) => { v = PlaySession.Plain(v); if (v.Length > 0) d[k] = v; };
            try { var card = Util.Wmi("SELECT Name, DriverVersion FROM Win32_VideoController").Select(o => new { n = Util.Prop(o, "Name") ?? "", v = Util.Prop(o, "DriverVersion") ?? "" }).OrderByDescending(x => Regex.IsMatch(x.n, @"NVIDIA|GeForce") ? 3 : Regex.IsMatch(x.n, @"Radeon RX|Arc") ? 2 : Regex.IsMatch(x.n, @"AMD|Radeon|Intel") ? 1 : 0).FirstOrDefault(); if (card != null) { add("card", card.n); add("driver", Driver(card.n, card.v)); } } catch (Exception ex) { Util.Log("Recording: " + ex.Message); }
            add("game", Version_(path)); return d;
        }
        // NVIDIA's own number, 581.29, is in the last five digits of Windows' one: 32.0.15.8129.
        internal static string Driver(string card, string v) { string n = (v ?? "").Replace(".", ""); return Regex.IsMatch(card ?? "", "NVIDIA|GeForce") && n.Length >= 5 ? n.Substring(n.Length - 5, 3) + "." + n.Substring(n.Length - 2) : v ?? ""; }

        // Steam knows a game's version as a number. For the others: the day its program was last changed, since that's what an update does.
        internal static string Version_(string path)
        {
            try
            {
                var m = Regex.Match(path ?? "", @"^(.*\\steamapps)\\common\\([^\\]+)\\", RegexOptions.IgnoreCase); if (m.Success) foreach (var f in Directory.GetFiles(m.Groups[1].Value, "appmanifest_*.acf")) { string t = File.ReadAllText(f); var dir = Regex.Match(t, "\"installdir\"\\s*\"([^\"]*)\""); if (!dir.Success || !dir.Groups[1].Value.Equals(m.Groups[2].Value, StringComparison.OrdinalIgnoreCase)) continue; var b = Regex.Match(t, "\"buildid\"\\s*\"(\\d+)\""); if (b.Success) return b.Groups[1].Value; }
                return File.GetLastWriteTime(path).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
            catch (Exception) { return ""; }
        }

        // The folder a game was put in, from where its program is.
        internal static string Folder(string path)
        {
            var m = Regex.Match(path ?? "", @"^.*?\\(?:steamapps\\common|XboxGames|Epic Games|GOG Galaxy\\Games|Ubisoft Game Launcher\\games|EA Games|Riot Games)\\[^\\]+", RegexOptions.IgnoreCase); return m.Success ? m.Value : string.IsNullOrEmpty(path) ? null : Path.GetDirectoryName(path);
        }
        static Dictionary<string, string> Settings_(string path)
        {
            var d = new Dictionary<string, string>(); try { string file = GameFile.Find(Folder(path)); var f = file == null ? null : GameFile.Read(file); if (f == null) return d; d["set"] = string.Join(",", BestSet.Said(f).Select(k => k.Key + "=" + k.Value)); d["cap"] = f.Cap.ToString(CultureInfo.InvariantCulture); } catch (Exception ex) { Util.Log("Recording: " + ex.Message); } return d;
        }

        static readonly string[] keys = { "driver", "windows", "game", "card", "set" };
        internal static string Word(string key) { return L.T(key == "driver" ? "Graphics driver" : key == "windows" ? "Windows" : key == "game" ? "The game's version" : key == "card" ? "Graphics card" : "Settings"); }
        internal static string Of(PlaySession s, string key) { string v; return s.With.TryGetValue(key, out v) ? v : null; }

        // What was different between two recordings, as "Graphics driver: 576.80 → 581.29". Only what both know.
        internal static List<KeyValuePair<string, string>> Changes(PlaySession old, PlaySession now)
        {
            var l = new List<KeyValuePair<string, string>>(); foreach (var k in keys) { string a = Of(old, k), b = Of(now, k); if (a == null || b == null || a == b) continue; if (k != "set") { l.Add(new KeyValuePair<string, string>(k, a + " → " + b)); continue; } Func<string, Dictionary<string, string>> read = t => t.Split(',').Select(x => x.Split('=')).Where(x => x.Length == 2).GroupBy(x => x[0]).ToDictionary(g => g.Key, g => g.First()[1]); var x_ = read(a); var y = read(b); foreach (var q in y.Where(q => x_.ContainsKey(q.Key) && x_[q.Key] != q.Value)) l.Add(new KeyValuePair<string, string>("set", BestSet.SaidName(q.Key) + ": " + BestSet.SaidValue(q.Key, x_[q.Key]) + " → " + BestSet.SaidValue(q.Key, q.Value))); }
            if (old.Hz > 0 && now.Hz > 0 && Math.Abs(old.Hz - now.Hz) > 1) l.Add(new KeyValuePair<string, string>("hz", old.Hz + " Hz → " + now.Hz + " Hz")); return l;
        }

        // ---- "Did an update make it slower?" ----

        // How fast it was in the game itself, without its menus, and in its slower moments.
        internal static double[] Pace(PlaySession s) { string c; int own; int cap = s.With.TryGetValue("cap", out c) && int.TryParse(c, out own) ? BestSet.Top(own, s.Hz) : 0; var v = s.Within(cap).Where(x => x.Fps.HasValue).Select(x => x.Fps.Value).OrderBy(x => x).ToList(); return v.Count < 120 ? null : new[] { v.Average(), v[v.Count / 10] }; }

        // before: older recordings, any game. Only those count that were played with the same settings on the same screen and card. null: nothing to say.
        internal static Finding Slower(PlaySession s, IEnumerable<PlaySession> before)
        {
            if (s == null || !s.Clean || s.With.Count == 0) return null; var now = Pace(s); if (now == null) return null; Func<string, string, bool> same = (a, b) => (a ?? "") == (b ?? "");
            var old = before.Where(x => x.Game == s.Game && x.Start < s.Start && x.Clean && x.With.Count > 0 && x.Hz == s.Hz && same(Of(x, "set"), Of(s, "set")) && same(Of(x, "card"), Of(s, "card"))).OrderByDescending(x => x.Start).Take(10).Select(x => new { x, p = Pace(x) }).Where(x => x.p != null).ToList(); if (old.Count == 0) return null;
            var keysOf = new[] { "driver", "windows", "game" }; Func<PlaySession, string> with = x => string.Join("|", keysOf.Select(k => Of(x, k) ?? "")); string mine = with(s); var other = old.Where(x => with(x.x) != mine).ToList(); if (other.Count == 0) return null; var last = other[0].x; string then = with(last); var those = other.Where(x => with(x.x) == then).ToList();   // the ones right before the change
            double fps = those.Select(x => x.p[0]).OrderBy(x => x).ElementAt(those.Count / 2), slow = those.Select(x => x.p[1]).OrderBy(x => x).ElementAt(those.Count / 2); bool worse = now[0] < fps * 0.92 && now[0] < those.Min(x => x.p[0]) || now[1] < slow * 0.82 && now[1] < those.Min(x => x.p[1]), better = now[0] > fps * 1.08 && now[0] > those.Max(x => x.p[0]); if (!worse && !better) return null;
            var what = Changes(last, s).Where(c => keysOf.Contains(c.Key)).ToList(); if (what.Count == 0) return null; string names = string.Join(L.T(" and "), what.Select(c => c.Key == "driver" ? L.T("the graphics driver") : c.Key == "windows" ? L.T("Windows") : L.T("the game itself"))), list = string.Join("; ", what.Select(c => Word(c.Key) + ": " + c.Value)) + ".";
            bool avg = now[0] < fps * 0.92; string facts = worse && !avg ? L.F("In its slower moments it now makes {0} pictures a second, before it was {1}.", Math.Round(now[1]), Math.Round(slow)) : L.F("It now makes {0} pictures a second, before it was {1}.", Math.Round(now[0]), Math.Round(fps)); int sure = old.Count(x => with(x.x) == mine);
            if (better) return new Finding(Sev.Good, "Game", L.F("Faster since an update of {0}", names), facts + " " + list, null);
            return new Finding(Sev.Warn, "Game", L.F("Slower since an update of {0}", names), facts + " " + list + " " + (sure == 0 ? L.T("One match can be a coincidence, so play one more before you change anything.") + " " : "") + (what[0].Key == "driver" ? L.T("If it stays like this, go back to the driver before: Device Manager, right-click the graphics card, Properties, Driver, Roll Back Driver.") : what[0].Key == "windows" ? L.T("If it stays like this, take the last Windows update off again under “Pause or undo updates”, or wait for the next one.") : L.T("Other players usually have the same then, and the maker mends it with the next update.")), what[0].Key);
        }
    }

    // For the check-up on Gaming: games that got slower since an update, from the newest recording of each.
    static class SlowerNow
    {
        internal static List<Finding> Look(List<PlaySession> all, DateTime now)
        {
            var l = new List<Finding>(); foreach (var g in all.Where(s => s.Clean).GroupBy(s => s.Game)) { var s = g.OrderByDescending(x => x.Start).First(); if (s.Start < now.AddDays(-21)) continue; var f = PlayWith.Slower(s, all); if (f != null && f.Sev == Sev.Warn) l.Add(new Finding(f.Sev, "Gaming", s.Game + ": " + f.Title, f.Detail, null).WithFix("recording", "Show me")); } return l;
        }
    }

    // "Compare two recordings"
    class TwoRunsDialog : CardDialog
    {
        internal readonly ComboBox One, Two; readonly FlowLayoutPanel body; readonly List<PlaySession> all; readonly Label says;
        public static void Open(IWin32Window owner, List<PlaySession> all, PlaySession first) { using (var d = new TwoRunsDialog(all, first)) d.ShowDialog(owner); }

        // first: the newer one of the two; the other is the last one of the same game before it.
        internal TwoRunsDialog(List<PlaySession> all, PlaySession first) : base("Compare two recordings", 780)
        {
            this.all = all.OrderByDescending(s => s.Start).ToList(); var top = Part("Which two?", "Before and after a change, for example: another driver, other settings, a new part. It only means something for the same game and the same place in it."); One = Ui.Combo(420); Two = Ui.Combo(420); One.AccessibleName = L.T("Before"); Two.AccessibleName = L.T("After"); foreach (var c in new[] { One, Two }) foreach (var s in this.all) c.Items.Add(s.Game + ", " + s.Start.ToString("g", L.Culture));
            Row(top, Word("Before"), One); Row(top, Word("After"), Two); says = Says(top); body = Part(null, null); int b = Math.Max(0, first == null ? 0 : this.all.IndexOf(first)), a = this.all.FindIndex(b + 1, x => x.Game == this.all[b].Game); if (a < 0) a = b + 1 < this.all.Count ? b + 1 : b; Two.SelectedIndex = b; One.SelectedIndex = a; One.SelectedIndexChanged += (s, e) => Show_(); Two.SelectedIndexChanged += (s, e) => Show_();
            foot.Controls.Add(Ui.Btn("Print or save", (s, e) => Print())); foot.Controls.Add(Ui.Btn("Copy as text", (s, e) => Lookup.Copy(AsText(A, B)))); Show_(); Ready();
        }
        internal PlaySession A { get { return all[One.SelectedIndex]; } }
        internal PlaySession B { get { return all[Two.SelectedIndex]; } }
        internal string Answer { get { return says.Text; } }

        // One line of the table. Good: more is better (1), less is better (-1), neither (0).
        internal class Line { public string Name, Before, After, Shift; public int Good; }
        internal static List<Line> Lines(PlaySession a, PlaySession b)
        {
            var l = new List<Line>(); Action<string, double, double, string, int, bool> add = (name, x, y, unit, dir, percent) => { if (x < 0 && y < 0) return; Func<double, string> n = v => v < 0 ? "–" : Math.Round(v).ToString("0", L.Culture) + unit; double by = y - x; string shift = x < 0 || y < 0 ? "" : percent ? (x > 0 ? Sign(Math.Round((y / x - 1) * 100)) + "%" : "") : Sign(Math.Round(by)) + unit; bool much = x > 0 && y >= 0 && (percent ? Math.Abs(y / x - 1) >= 0.03 : Math.Abs(by) >= 3); l.Add(new Line { Name = name, Before = n(x), After = n(y), Shift = shift, Good = !much || dir == 0 ? 0 : by * dir > 0 ? 1 : -1 }); };
            add("Pictures a second, on average", a.Fps, b.Fps, "", 1, true); add("The slowest 1% of them", a.Low, b.Low, "", 1, true); add("Graphics card, on average", a.Gpu, b.Gpu, "%", 0, false); add("Processor, on average", a.Cpu, b.Cpu, "%", 0, false); add("Graphics card, warmest", a.Temp, b.Temp, " °C", -1, false); add("Memory, at most", a.Mem, b.Mem, "%", -1, false);
            if (a.Clean && b.Clean) { double x = Per(a), y = Per(b); if (x >= 0 && y >= 0) l.Add(new Line { Name = "Dips in ten minutes", Before = x.ToString("0.#", L.Culture), After = y.ToString("0.#", L.Culture), Shift = (y - x > 0 ? "+" : "") + (y - x).ToString("0.#", L.Culture), Good = Math.Abs(y - x) < 1 ? 0 : y < x ? 1 : -1 }); } return l;
        }
        static string Sign(double v) { return (v > 0 ? "+" : "") + v.ToString("0", L.Culture); }
        static double Per(PlaySession s) { return s.Ticks.Count < 60 ? -1 : Dips.Find(s).Count * 600.0 / s.Ticks.Count; }

        // The answer in a line.
        internal static Finding Verdict(PlaySession a, PlaySession b)
        {
            if (a == b) return new Finding(Sev.Info, "Game", L.T("That's the same recording twice. Pick another one."), "", null); if (a.Game != b.Game) return new Finding(Sev.Warn, "Game", L.T("Two different games: the numbers can't be compared."), "", null); if (a.Fps <= 0 || b.Fps <= 0) return new Finding(Sev.Info, "Game", L.T("In one of them the pictures weren't counted."), "", null);
            if (a.Limited && b.Limited && Math.Abs(a.Fps / b.Fps - 1) < 0.05) return new Finding(Sev.Info, "Game", L.T("Both ran at their limit, so there's no difference to see. Look at the slowest 1% and at how hard the graphics card worked."), "", null); int p = (int)Math.Round((b.Fps / a.Fps - 1) * 100);
            return Math.Abs(p) < 3 ? new Finding(Sev.Good, "Game", L.T("About the same."), "", null) : new Finding(p > 0 ? Sev.Good : Sev.Warn, "Game", L.F(p > 0 ? "The second one was {0}% faster." : "The second one was {0}% slower.", Math.Abs(p)), "", null);
        }
        internal static List<string> Different(PlaySession a, PlaySession b) { return PlayWith.Changes(a, b).Select(c => (c.Key == "hz" ? L.T("Screen") + ": " : c.Key == "set" ? "" : PlayWith.Word(c.Key) + ": ") + c.Value).ToList(); }
        const string Unknown = "What was different can only be told for recordings made with 3.3 or newer.";

        void Show_()
        {
            table.SuspendLayout(); body.SuspendLayout(); var old = body.Controls.Cast<Control>().ToList(); body.Controls.Clear(); foreach (var x in old) x.Dispose(); PlaySession a = A, b = B; var v = Verdict(a, b); Tell(says, v.Sev, v.Title);
            Func<string, Font, Color, int, Label> line = (t, f, c, top) => new Label { UseMnemonic = false, Text = t, Font = f, ForeColor = c, AutoSize = true, MaximumSize = new Size(Inside, 0), BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(top), 0, 0) };
            if (a != b)
            {
                var t = new TableLayoutPanel { ColumnCount = 4, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = Padding.Empty }; foreach (int w in new[] { 300, 110, 110, 110 }) t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(w))); int r = 0; t.Controls.Add(line("", Theme.Base, Theme.Muted, 0), 0, 0); t.Controls.Add(line(L.T("Before"), Theme.Base, Theme.Muted, 0), 1, 0); t.Controls.Add(line(L.T("After"), Theme.Base, Theme.Muted, 0), 2, r++);
                foreach (var x in Lines(a, b)) { t.Controls.Add(line(L.T(x.Name), Theme.Base, Theme.Muted, 3), 0, r); t.Controls.Add(line(x.Before, Theme.Bold, Theme.Text, 3), 1, r); t.Controls.Add(line(x.After, Theme.Bold, Theme.Text, 3), 2, r); t.Controls.Add(line(x.Shift, Theme.Bold, x.Good == 0 ? Theme.Muted : Theme.For(x.Good > 0 ? Sev.Good : Sev.Warn), 3), 3, r++); } body.Controls.Add(t);
                foreach (var k in new[] { new { s = a, n = "Before", c = Theme.Muted }, new { s = b, n = "After", c = Theme.Accent } }) if (k.s.Ticks.Count(x => x.Fps.HasValue) > 5) { body.Controls.Add(line(L.T(k.n) + ": " + L.T("Pictures a second"), Theme.Base, Theme.Muted, 10)); body.Controls.Add(new PlayLine(k.s.Ticks.Select(x => x.Fps).ToList(), Top(a, b), k.c, Inside - Ui.S(10), Ui.S(64), Dips.Find(k.s), k.s.Marks) { AccessibleName = L.T(k.n) + ": " + L.T("Pictures a second") }); }
                body.Controls.Add(line(L.T("What was different"), Theme.Bold, Theme.Text, 12)); var d = Different(a, b); foreach (var x in d.Count > 0 ? d : new List<string> { L.T(a.With.Count == 0 || b.With.Count == 0 ? Unknown : "Nothing that's kept: the driver, Windows, the game and its settings were the same.") }) body.Controls.Add(line(x, Theme.Base, Theme.Text, 3));
            }
            body.Visible = a != b; body.ResumeLayout(true); table.ResumeLayout(true);
        }
        static double Top(PlaySession a, PlaySession b) { return Math.Max(30, new[] { a, b }.SelectMany(s => s.Ticks).Where(x => x.Fps.HasValue).Select(x => x.Fps.Value).DefaultIfEmpty(0).Max() * 1.05); }   // the same height for both, or they can't be compared

        internal static string AsText(PlaySession a, PlaySession b) { return L.T("Compare two recordings") + "\r\n1: " + a.Game + ", " + a.Start.ToString("g", L.Culture) + "\r\n2: " + b.Game + ", " + b.Start.ToString("g", L.Culture) + "\r\n" + Verdict(a, b).Title + "\r\n" + string.Join("\r\n", Lines(a, b).Select(x => "- " + L.T(x.Name) + ": " + x.Before + " → " + x.After + (x.Shift.Length > 0 ? " (" + x.Shift + ")" : ""))) + string.Concat(Different(a, b).Select(x => "\r\n- " + x)); }
        static string H(string s) { return WebUtility.HtmlEncode(s ?? ""); }
        internal static string Html(PlaySession a, PlaySession b)
        {
            var sb = new StringBuilder(HtmlReport.Head(L.T("Compare two recordings"))); sb.Append("<h1>" + H(L.T("Compare two recordings")) + "</h1><div class=\"sub\">" + H(a.Game + ", " + a.Start.ToString("g", L.Culture)) + " → " + H(b.Game + ", " + b.Start.ToString("g", L.Culture)) + "</div><p><b>" + H(Verdict(a, b).Title) + "</b></p><table><tr><td></td><td>" + H(L.T("Before")) + "</td><td>" + H(L.T("After")) + "</td><td></td></tr>"); foreach (var x in Lines(a, b)) sb.Append("<tr><td>" + H(L.T(x.Name)) + "</td><td><b>" + H(x.Before) + "</b></td><td><b>" + H(x.After) + "</b></td><td>" + H(x.Shift) + "</td></tr>"); sb.Append("</table>");
            foreach (var s in new[] { a, b }) if (s.Ticks.Count(x => x.Fps.HasValue) > 5) using (var p = PlayLine.Picture(s.Ticks.Select(t => t.Fps).ToList(), Top(a, b), 900, 160, Dips.Find(s), s.Marks)) using (var m = new MemoryStream()) { p.Save(m, System.Drawing.Imaging.ImageFormat.Png); sb.Append("<h2>" + H(L.T(s == a ? "Before" : "After") + ": " + L.T("Pictures a second")) + "</h2><img style=\"max-width:100%\" alt=\"\" src=\"data:image/png;base64," + Convert.ToBase64String(m.ToArray()) + "\">"); }
            var d = Different(a, b); if (d.Count > 0) sb.Append("<h2>" + H(L.T("What was different")) + "</h2>" + string.Concat(d.Select(x => "<p>" + H(x) + "</p>"))); return sb.Append("</main></body></html>").ToString();
        }
        internal string Print() { string path = HtmlReport.Keep(Html(A, B), "Compare " + B.Start.ToString("yyyy-MM-dd HHmm") + ".html"); Tell(says, Sev.Good, L.F("Saved, and open in your browser: {0}", path)); if (Power.Armed) Util.Open(path); return path; }
    }
}
