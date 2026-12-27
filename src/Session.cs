using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Windows.Forms;

namespace PCTuner
{
    // One second of a recording. A value that couldn't be read is null.
    class PlayTick { public double? Fps, Cpu, Gpu, Temp, Mem; }

    // A recorded game: a line for every second, and how long each picture took.
    class PlaySession
    {
        public string Game = "", File_; public DateTime Start; public List<PlayTick> Ticks = new List<PlayTick>(); public int[] Frames = new int[Steps + 1]; public int Hz;   // Frames: how many pictures took 0.0, 0.1, 0.2… milliseconds
        internal const int Steps = 3000;

        public void Frame(double ms) { if (ms <= 0 || ms >= 1000) return; Frames[Math.Min(Steps, (int)Math.Round(ms * 10))]++; }   // over a second: a loading screen, or the game wasn't in front
        public long Count { get { return Frames.Sum(x => (long)x); } }
        static double Avg(IEnumerable<double?> l) { var v = l.Where(x => x.HasValue).Select(x => x.Value).ToList(); return v.Count == 0 ? -1 : v.Average(); }
        static double Max(IEnumerable<double?> l) { var v = l.Where(x => x.HasValue).Select(x => x.Value).ToList(); return v.Count == 0 ? -1 : v.Max(); }
        public double Fps { get { long n = Count; if (n < 60) return Avg(Ticks.Select(t => t.Fps)); double ms = 0; for (int i = 0; i <= Steps; i++) ms += Frames[i] * i / 10.0; return ms <= 0 ? -1 : n * 1000 / ms; } }

        // "1% low": as fast as the slowest picture of a hundred. That's what one feels as a stutter.
        public double Low { get { long n = Count, left = Math.Max(1, n / 100); if (n < 300) return -1; for (int i = Steps; i > 0; i--) { left -= Frames[i]; if (left <= 0) return 10000.0 / i; } return -1; } }
        public double Cpu { get { return Avg(Ticks.Select(t => t.Cpu)); } }
        public double Gpu { get { return Avg(Ticks.Select(t => t.Gpu)); } }
        public double Temp { get { return Max(Ticks.Select(t => t.Temp)); } }
        public double Mem { get { return Max(Ticks.Select(t => t.Mem)); } }
        public TimeSpan Time { get { return TimeSpan.FromSeconds(Ticks.Count); } }

        // What held the game back, and what to do about it.
        public List<Finding> Judge()
        {
            var l = new List<Finding>(); Action<Sev, string, string> say = (s, t, d) => l.Add(new Finding(s, "Game", t, d, null)); double fps = Fps, low = Low, gpu = Gpu; if (Ticks.Count < 20) { say(Sev.Info, L.T("Too short to say much"), L.T("Play for at least a few minutes: loading screens and menus count differently.")); return l; }
            bool capped = fps > 0 && gpu >= 0 && gpu < 90 && new[] { 30, 60, Hz, Hz - 3, Hz / 2 }.Where(x => x >= 28).Any(x => Math.Abs(fps - x) <= Math.Max(1.5, x * 0.025));
            if (gpu >= 90) say(Sev.Info, L.T("The graphics card held it back"), L.F("It worked at {0}% on average: it couldn't do more. That's normal and good in a demanding game. For more pictures a second, lower the settings for shadows and lighting, or use DLSS or FSR.", Math.Round(gpu)));
            else if (capped) say(Sev.Good, L.T("Something limits it on purpose, and that's fine"), L.F("It stayed at about {0} pictures a second while the graphics card had room to spare. That's V-Sync, a limit in the game, or your screen's {1} Hz.", Math.Round(fps), Hz > 0 ? Hz : 60));
            else if (gpu >= 0 && gpu < 80 && fps > 0) say(Sev.Info, L.T("The processor or the game itself held it back"), L.F("The graphics card only worked at {0}%. Lower settings for crowds, view distance and physics help; a sharper picture costs nothing then. Close other programs while you play.", Math.Round(gpu)));
            else if (gpu >= 0) say(Sev.Good, L.T("Graphics card and processor go well together"), L.F("The graphics card worked at {0}% on average.", Math.Round(gpu)));
            if (Mem >= 93) say(Sev.Warn, L.T("The memory was nearly full"), L.F("At most {0}% was used. Then Windows moves things to the drive, which stutters. Close the browser before you play, or add memory.", Math.Round(Mem)));
            if (Temp >= 88) say(Sev.Warn, L.F("The graphics card got hot: {0} °C", Math.Round(Temp)), L.T("It slows itself down at that point. Clean the dust from its fans, and look whether the case lets air in and out.")); else if (Temp > 0) say(Sev.Good, L.F("The graphics card stayed at {0} °C or less", Math.Round(Temp)), "");
            if (low > 0 && fps > 0) { if (low < fps * 0.45) say(Sev.Warn, L.T("It stuttered"), L.F("One picture in a hundred was as slow as {0} a second, against {1} on average. Common reasons: the game is still preparing its shaders (it gets better after an hour), it's on a hard disk, or the memory is full.", Math.Round(low), Math.Round(fps))); else say(Sev.Good, L.T("It ran evenly"), L.F("Even the slowest pictures came at {0} a second.", Math.Round(low))); }
            if (fps < 0) say(Sev.Info, L.T("Pictures a second weren't counted"), L.T("Windows only gives them to administrators. Press “Restart as administrator” at the bottom left before you record.")); return l;
        }

        // ---- Kept as small text files, the newest 30 ----

        internal static string Dir { get { return Path.Combine(Util.AppDir, "sessions"); } }
        static string N(double? v) { return v.HasValue ? v.Value.ToString("0.#", CultureInfo.InvariantCulture) : ""; }
        internal string Text() { var sb = new StringBuilder("1\n" + Game.Replace("\n", " ") + "\n" + Start.ToString("o", CultureInfo.InvariantCulture) + "\n" + Hz + "\n"); sb.Append(string.Join(" ", Frames.Select((n, i) => new { n, i }).Where(x => x.n > 0).Select(x => x.i + ":" + x.n))).Append('\n'); foreach (var t in Ticks) sb.Append(N(t.Fps) + ";" + N(t.Cpu) + ";" + N(t.Gpu) + ";" + N(t.Temp) + ";" + N(t.Mem) + "\n"); return sb.ToString(); }
        internal static PlaySession Read(string text)
        {
            var l = (text ?? "").Replace("\r", "").Split('\n'); DateTime at; int hz; if (l.Length < 5 || l[0] != "1" || !DateTime.TryParse(l[2], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out at) || !int.TryParse(l[3], out hz)) return null; var s = new PlaySession { Game = l[1], Start = at, Hz = hz };
            foreach (var f in l[4].Split(' ')) { var p = f.Split(':'); int i, n; if (p.Length == 2 && int.TryParse(p[0], out i) && int.TryParse(p[1], out n) && i >= 0 && i <= Steps && n > 0) s.Frames[i] = n; }
            foreach (var x in l.Skip(5).Where(x => x.Length > 0)) { var v = x.Split(';').Select(q => { double d; return double.TryParse(q, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : (double?)null; }).ToArray(); if (v.Length == 5) s.Ticks.Add(new PlayTick { Fps = v[0], Cpu = v[1], Gpu = v[2], Temp = v[3], Mem = v[4] }); }
            return s;
        }
        internal void Save() { Directory.CreateDirectory(Dir); File_ = Path.Combine(Dir, Start.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".txt"); File.WriteAllText(File_, Text(), new UTF8Encoding(false)); foreach (var old in new DirectoryInfo(Dir).GetFiles("*.txt").OrderByDescending(f => f.Name).Skip(30)) try { old.Delete(); } catch (IOException) { } }
        internal static List<PlaySession> All() { var l = new List<PlaySession>(); if (Directory.Exists(Dir)) foreach (var f in new DirectoryInfo(Dir).GetFiles("*.txt").OrderByDescending(f => f.Name).Take(30)) try { if (f.Length > 4 * 1048576) continue; var s = Read(File.ReadAllText(f.FullName, Encoding.UTF8)); if (s != null) { s.File_ = f.FullName; l.Add(s); } } catch (IOException) { } return l; }

        static string One(double v, string unit = "") { return v < 0 ? "–" : Math.Round(v).ToString("0", L.Culture) + unit; }
        internal List<KeyValuePair<string, string>> Facts() { return new List<KeyValuePair<string, string>> { F("Played", Span(Time)), F("Pictures a second, on average", One(Fps)), F("The slowest 1% of them", One(Low)), F("Graphics card, on average", One(Gpu, "%")), F("Processor, on average", One(Cpu, "%")), F("Graphics card, warmest", One(Temp, " °C")), F("Memory, at most", One(Mem, "%")) }; }
        static KeyValuePair<string, string> F(string k, string v) { return new KeyValuePair<string, string>(k, v); }
        internal static string Span(TimeSpan t) { return t.TotalMinutes < 1 ? Util.Plural((int)t.TotalSeconds, "second", "seconds") : t.TotalHours < 1 ? Util.Plural((int)t.TotalMinutes, "minute", "minutes") : (int)t.TotalHours + " h " + t.Minutes + " min"; }
        internal string AsText() { return Game + ", " + Start.ToString("g", L.Culture) + "\r\n" + string.Join("\r\n", Facts().Select(x => L.T(x.Key) + ": " + x.Value)) + "\r\n" + string.Join("\r\n", Judge().Select(x => "- " + x.Title + (x.Detail.Length > 0 ? ". " + x.Detail : ""))); }

        // Against the last time the same game was recorded.
        internal string Against(PlaySession o) { if (o == null || Fps <= 0 || o.Fps <= 0) return ""; int p = (int)Math.Round((Fps / o.Fps - 1) * 100); return Math.Abs(p) < 3 ? L.F("About as fast as on {0}.", o.Start.ToString("d", L.Culture)) : L.F(p > 0 ? "{0}% faster than on {1}." : "{0}% slower than on {1}.", Math.Abs(p), o.Start.ToString("d", L.Culture)); }
    }

    // Does the recording. It waits until a game is in front, notes one line every second while it is, and ends when the game is
    // closed or somebody presses Stop. Nothing is put into the game: the pictures are counted by Windows (Fps.cs).
    static class Recorder
    {
        internal static Func<LiveNow> Meter; internal static Func<int> Front = () => Boost.Front(); internal static Func<int, string> FileOf = Running.PathOf; internal static Func<List<string>> Places = () => new List<string>(); internal static Func<int, bool> Alive = pid => { try { using (var p = System.Diagnostics.Process.GetProcessById(pid)) return !p.HasExited; } catch (ArgumentException) { return false; } catch (Exception) { return true; } };   // the self-test puts stand-ins here
        static readonly object gate = new object(); static LiveMeter own; static System.Threading.Timer timer; static int pid, maybe, seen, gone; static bool busy; static Dictionary<int, long[]> last = new Dictionary<int, long[]>(); static int[][] hist;
        public static PlaySession Now { get; private set; }
        public static bool On { get { return timer != null || Testing; } }
        internal static bool Testing; public static string Problem { get; private set; }
        public static event Action<PlaySession> Done;
        public static bool Playing { get { return pid != 0; } }
        const int Longest = 4 * 3600;

        public static void Start()
        {
            lock (gate) { if (On) return; Ready(); own = new LiveMeter(); Meter = () => own.Read(); Problem = Fps.Start(); Fps.Also = Frame; timer = new System.Threading.Timer(x => Tick(), null, 1000, 1000); }
        }
        internal static void Ready() { pid = maybe = seen = gone = 0; last.Clear(); hist = new[] { new int[PlaySession.Steps + 1], new int[PlaySession.Steps + 1], new int[PlaySession.Steps + 1] }; Now = new PlaySession { Start = DateTime.Now }; }

        // Every picture of the game, in steps of 100 nanoseconds.
        internal static void Frame(int p, int kind, long at)
        {
            if (p != pid || p == 0) return; lock (hist) { long[] t; if (!last.TryGetValue(p, out t)) last[p] = t = new long[3]; long was = t[kind]; t[kind] = at; double ms = (at - was) / 10000.0; if (was != 0 && ms > 0 && ms < 1000) hist[kind][Math.Min(PlaySession.Steps, (int)Math.Round(ms * 10))]++; }
        }

        static readonly System.Text.RegularExpressions.Regex other = new System.Text.RegularExpressions.Regex(@"\\(?:explorer|dwm|searchhost|startmenuexperiencehost|shellexperiencehost|chrome|msedge|firefox|brave|opera|vivaldi|discord|obs64|obs32|steam|steamwebhelper|epicgameslauncher|battle\.net|vlc|spotify|code|devenv|windowsterminal|taskmgr|teams|ms-teams|slack|telegram|whatsapp|zoom|applicationframehost|photos|video\.ui|powerpnt|winword|excel|acrobat|acrord32)\.exe$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        internal static bool LooksLikeGame(string path, double? fps, List<string> places) { return !string.IsNullOrEmpty(path) && !other.IsMatch(path) && !path.Equals(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) && (Boost.IsGame(path, places) || fps >= 20 && !path.StartsWith(Util.W, StringComparison.OrdinalIgnoreCase)); }

        internal static void Tick()
        {
            if (busy) return; busy = true;
            try
            {
                var n = Meter(); int front = Front(); if (front != 0 && Fps.On) n.Fps = Fps.Of(front, DateTime.UtcNow.ToFileTimeUtc());
                if (pid == 0)
                {
                    string path = front == 0 ? null : FileOf(front); if (!LooksLikeGame(path, n.Fps, Places())) { maybe = seen = 0; return; } if (front != maybe) { maybe = front; seen = 0; } if (++seen < 3) return;   // three seconds in front
                    lock (hist) { last.Clear(); foreach (var h in hist) Array.Clear(h, 0, h.Length); } Now.Game = NameOf(path); Now.Start = DateTime.Now; pid = front; return;
                }
                if (front == pid) { gone = 0; Now.Ticks.Add(new PlayTick { Fps = n.Fps, Cpu = n.Cpu, Gpu = n.Gpu, Temp = n.Temp, Mem = n.Mem }); if (Now.Ticks.Count >= Longest) Finish(); }
                else if (!Alive(pid)) { if (++gone >= 3) Finish(); }
            }
            catch (Exception ex) { Util.Log("Recording: " + ex.Message); }
            finally { busy = false; }
        }

        // The name people know: the folder in the launcher's library, else the program's own name.
        internal static string NameOf(string path)
        {
            var m = System.Text.RegularExpressions.Regex.Match(path, @"\\(?:steamapps\\common|XboxGames|Epic Games|GOG Galaxy\\Games|Ubisoft Game Launcher\\games|EA Games|Riot Games)\\([^\\]+)\\", System.Text.RegularExpressions.RegexOptions.IgnoreCase); if (m.Success) return m.Groups[1].Value;
            try { string d = System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileDescription; if (!string.IsNullOrWhiteSpace(d) && d.Length < 60) return d.Trim(); } catch (Exception) { } return Path.GetFileNameWithoutExtension(path);
        }

        internal static PlaySession Finish()
        {
            PlaySession s; lock (gate)
            {
                s = Now; if (timer != null) { timer.Dispose(); timer = null; Fps.Also = null; Fps.Stop(); if (own != null) own.Dispose(); own = null; } if (s == null) return null;
                lock (hist) { var best = hist.OrderByDescending(h => h.Sum(x => (long)x)).First(); s.Frames = (int[])best.Clone(); } Now = null; pid = 0; if (s.Hz == 0) try { s.Hz = Screens(); } catch (Exception) { }
                if (s.Ticks.Count < 5) s = null; else try { s.Save(); Warm(s); } catch (Exception ex) { Util.Log("Recording: can't be saved: " + ex.Message); }
            }
            if (Done != null) Done(s); return s;
        }
        // For "Is my PC getting warmer?": the card's temperature after ten minutes and more, while it had work to do.
        static void Warm(PlaySession s) { if (Testing || s.Ticks.Count < 600) return; var t = s.Ticks.Skip(300).Where(x => x.Temp.HasValue && x.Gpu > 85).Select(x => x.Temp.Value).OrderBy(x => x).ToList(); if (t.Count < 200) return; using (var m = new LiveMeter()) if (m.Gpu != null) Warmth.Note(m.Gpu.Name, "game", t[t.Count / 2], s.Start); }
        internal static Func<int> Screens = () => { var l = ThisPc.ScreensNow(); return l.Count == 0 ? 60 : l.Max(x => x.Hz); };
    }

    // "Record a game"
    class SessionDialog : CardDialog
    {
        readonly Label says; readonly Button go, copy, print, remove; readonly ComboBox pick; readonly FlowLayoutPanel body; readonly Timer tick = new Timer { Interval = 1000 }; List<PlaySession> all = new List<PlaySession>(); Action<PlaySession> done;
        public static void Open(IWin32Window owner) { using (var d = new SessionDialog()) d.ShowDialog(owner); }

        internal SessionDialog() : base("Record a game", 780)
        {
            var top = Part("How does the game run?", "Press Start, then play. It notes every second how many pictures come, how hard the parts work and how warm they get, and says afterwards what held the game back. You can close this window; it goes on until the game is closed. Nothing is put into the game.");
            go = Ui.Btn("Start", (s, e) => Press(), true); Row(top, go); says = Says(top); pick = Ui.Combo(420); pick.AccessibleName = L.T("Recordings"); pick.Margin = new Padding(0, Ui.S(10), 0, 0); top.Controls.Add(pick); body = Part(null, null);
            pick.SelectedIndexChanged += (s, e) => Show_(); copy = Ui.Btn("Copy as text", (s, e) => { if (Now != null) Lookup.Copy(Now.AsText()); }); print = Ui.Btn("Print or save", (s, e) => Print()); remove = Ui.Btn("Delete this recording", (s, e) => { var x = Now; if (x == null) return; try { if (x.File_ != null) File.Delete(x.File_); } catch (IOException) { } Load_(null); }); foreach (var b in new[] { print, copy, remove }) foot.Controls.Add(b);
            done = s => Later(() => { Load_(s); State(); if (s == null) Tell(says, Sev.Info, L.T("Nothing was recorded: no game was in front for long enough.")); }); Recorder.Done += done; tick.Tick += (s, e) => State(); FormClosed += (s, e) => { tick.Dispose(); Recorder.Done -= done; }; Load_(null); State(); tick.Start(); Ready();
        }

        internal PlaySession Now { get { int i = pick.SelectedIndex; return i >= 0 && i < all.Count ? all[i] : null; } }
        internal string Answer { get { return says.Text; } }

        void Press()
        {
            if (Recorder.On) { Recorder.Finish(); return; } go.Enabled = false; Tell(says, Sev.Info, L.T("Getting ready…")); System.Threading.Tasks.Task.Run(() => { try { Recorder.Places = () => Boost.GamePlaces(); Recorder.Start(); } catch (Exception ex) { Util.Log("Recording: " + ex.Message); } Later(() => { go.Enabled = true; State(); }); });
        }

        void State()
        {
            go.Text = L.T(Recorder.On ? "Stop" : "Start"); var n = Recorder.Now; if (!Recorder.On || n == null) { if (says.Text.Length == 0 && !Util.IsAdmin) Tell(says, Sev.Info, L.T("Without administrator rights the pictures a second can't be counted; the rest works.")); return; }
            if (!Recorder.Playing) Tell(says, Sev.Info, L.T("Waiting for a game. Start it, or switch to it.") + (Recorder.Problem == null ? "" : " " + L.T("Without administrator rights the pictures a second can't be counted; the rest works.")));
            else { var t = n.Ticks.LastOrDefault(); Tell(says, Sev.Good, L.F("Recording {0}: {1}.", n.Game, PlaySession.Span(n.Time)) + (t != null && t.Fps.HasValue ? " " + L.F("{0} pictures a second.", Math.Round(t.Fps.Value)) : "")); }
        }

        void Load_(PlaySession first)
        {
            all = PlaySession.All(); pick.Items.Clear(); foreach (var s in all) pick.Items.Add(s.Game + ", " + s.Start.ToString("g", L.Culture)); pick.Visible = all.Count > 0; if (all.Count > 0) pick.SelectedIndex = Math.Max(0, first == null ? 0 : all.FindIndex(x => x.File_ == first.File_)); else Show_();
        }

        void Show_()
        {
            var s = Now; copy.Enabled = print.Enabled = remove.Enabled = s != null; table.SuspendLayout(); body.SuspendLayout(); var old = body.Controls.Cast<Control>().ToList(); body.Controls.Clear(); foreach (var x in old) x.Dispose(); Func<string, Font, Color, int, int, Label> line = (t, f, c, left, top) => new Label { UseMnemonic = false, Text = t, Font = f, ForeColor = c, AutoSize = true, MaximumSize = new Size(Inside - Ui.S(left), 0), BackColor = Theme.Panel, Margin = new Padding(Ui.S(left), Ui.S(top), 0, 0) };
            if (s == null) body.Controls.Add(line(L.T("No recording yet."), Theme.Base, Theme.Muted, 0, 0));
            else
            {
                body.Controls.Add(line(s.Game, Theme.Head, Theme.Text, 0, 0)); string than = s.Against(all.Where(x => x.Game == s.Game && x.Start < s.Start).OrderByDescending(x => x.Start).FirstOrDefault()); if (than.Length > 0) body.Controls.Add(line(than, Theme.Bold, than.IndexOf('%') >= 0 ? Theme.Info : Theme.Text, 0, 4));
                var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(6), 0, 0) }; t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(300))); t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Inside - Ui.S(300))); int r = 0; foreach (var f in s.Facts()) { t.Controls.Add(line(L.T(f.Key), Theme.Base, Theme.Muted, 0, 3), 0, r); t.Controls.Add(line(f.Value, Theme.Bold, Theme.Text, 0, 3), 1, r++); } body.Controls.Add(t);
                foreach (var k in new[] { new { n = "Pictures a second", v = s.Ticks.Select(x => x.Fps).ToList(), top = 0.0, c = Theme.Accent }, new { n = "Graphics card (%)", v = s.Ticks.Select(x => x.Gpu).ToList(), top = 100.0, c = Theme.Good }, new { n = "Processor (%)", v = s.Ticks.Select(x => x.Cpu).ToList(), top = 100.0, c = Theme.Warn } }) if (k.v.Count(x => x.HasValue) > 5) { body.Controls.Add(line(L.T(k.n), Theme.Base, Theme.Muted, 0, 10)); body.Controls.Add(new PlayLine(k.v, k.top, k.c, Inside - Ui.S(10), Ui.S(56)) { AccessibleName = L.T(k.n) }); }
                foreach (var f in s.Judge()) { body.Controls.Add(line(f.Title, Theme.Bold, Theme.For(f.Sev), 0, 10)); if (f.Detail.Length > 0) body.Controls.Add(line(f.Detail, Theme.Base, Theme.Text, 0, 2)); }
            }
            body.ResumeLayout(true); table.ResumeLayout(true);
        }

        static string H(string s) { return WebUtility.HtmlEncode(s ?? ""); }
        internal static string Html(PlaySession s)
        {
            var sb = new StringBuilder(HtmlReport.Head(s.Game)); sb.Append("<h1>" + H(s.Game) + "</h1><div class=\"sub\">" + H(s.Start.ToString("f", L.Culture)) + "</div><table>"); foreach (var f in s.Facts()) sb.Append("<tr><td>" + H(L.T(f.Key)) + "</td><td><b>" + H(f.Value) + "</b></td></tr>"); sb.Append("</table>");
            var v = s.Ticks.Select(t => t.Fps).ToList(); if (v.Count(x => x.HasValue) > 5) using (var b = PlayLine.Picture(v, 0, 900, 160)) using (var m = new MemoryStream()) { b.Save(m, System.Drawing.Imaging.ImageFormat.Png); sb.Append("<h2>" + H(L.T("Pictures a second")) + "</h2><img style=\"max-width:100%\" alt=\"\" src=\"data:image/png;base64," + Convert.ToBase64String(m.ToArray()) + "\">"); }
            sb.Append("<h2>" + H(L.T("What held it back")) + "</h2>"); foreach (var f in s.Judge()) sb.Append("<p><b>" + H(f.Title) + "</b><br>" + H(f.Detail) + "</p>"); return sb.Append("</main></body></html>").ToString();
        }
        internal string Print() { var s = Now; if (s == null) return null; string n = string.Concat((s.Game + " " + s.Start.ToString("yyyy-MM-dd HHmm")).Where(c => Array.IndexOf(Path.GetInvalidFileNameChars(), c) < 0)) + ".html", path = HtmlReport.Keep(Html(s), n); Tell(says, Sev.Good, L.F("Saved, and open in your browser: {0}", path)); if (Power.Armed) Util.Open(path); return path; }
    }

    // A line for one value over the whole recording: the average of each stretch, and a lighter band from its lowest to its highest.
    class PlayLine : Control
    {
        readonly List<double?> v; readonly double top; readonly Color c;
        public PlayLine(List<double?> values, double top, Color color, int w, int h) { v = values; this.top = top; c = color; Size = new Size(w, h); DoubleBuffered = true; BackColor = Theme.Panel; AccessibleRole = AccessibleRole.Chart; Margin = new Padding(0, Ui.S(2), 0, 0); }
        protected override void OnPaint(PaintEventArgs e) { Draw(e.Graphics, v, top, Width, Height, c, Theme.Border, Theme.Muted, Theme.Base); }
        internal static Bitmap Picture(List<double?> v, double top, int w, int h) { var b = new Bitmap(w, h); using (var g = Graphics.FromImage(b)) using (var f = new Font("Segoe UI", 9f)) { g.Clear(Color.White); Draw(g, v, top, w, h, Color.FromArgb(11, 91, 181), Color.FromArgb(200, 205, 214), Color.FromArgb(92, 98, 112), f); } return b; }
        static void Draw(Graphics g, List<double?> v, double top, int w, int h, Color c, Color line, Color text, Font f)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; double most = top > 0 ? top : Math.Max(30, v.Where(x => x.HasValue).Select(x => x.Value).DefaultIfEmpty(0).Max() * 1.05); int left = Ui.S(34), wide = Math.Max(1, w - left - 2), n = Math.Min(wide / 2, v.Count); if (n < 2) return;
            using (var p = new Pen(line)) { g.DrawLine(p, left, h - 1, w, h - 1); g.DrawLine(p, left, 1, w, 1); } using (var b = new SolidBrush(text)) { g.DrawString(Math.Round(most).ToString("0"), f, b, 0, 0); g.DrawString("0", f, b, 0, h - f.Height); }
            var mid = new List<PointF>(); using (var band = new SolidBrush(Color.FromArgb(70, c))) for (int i = 0; i < n; i++) { int a = (int)((long)i * v.Count / n), z = Math.Max(a + 1, (int)((long)(i + 1) * v.Count / n)); var part = v.Skip(a).Take(z - a).Where(x => x.HasValue).Select(x => x.Value).ToList(); if (part.Count == 0) continue; Func<double, float> y = q => (float)(1 + (h - 2) * (1 - Math.Min(1, q / most))); float x_ = left + (float)(i + 0.5) * wide / n; g.FillRectangle(band, x_ - wide / (2f * n), y(part.Max()), Math.Max(1f, wide / (float)n), Math.Max(1f, y(part.Min()) - y(part.Max()))); mid.Add(new PointF(x_, y(part.Average()))); }
            if (mid.Count > 1) using (var p = new Pen(c, Math.Max(1.5f, Ui.S(2) * 0.8f))) g.DrawLines(p, mid.ToArray());
        }
    }
}
