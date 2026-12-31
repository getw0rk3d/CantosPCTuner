using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace PCTuner
{
    class TuneLine { public string Name, Value, Why; }   // Name and Why in English; Value already in the app's language

    // The start for "Best settings": where to put the settings of a game on this PC, worked out from what its maker asks for. A place to
    // start: the settings that cost the most and show the least go down first.
    static class GameTune
    {
        static readonly string[] steps = { "Low", "Medium", "High", "Very high" };
        internal static string Step(int i) { return L.T(steps[Math.Max(0, Math.Min(3, i))]); }

        // How much of the graphics card the game's recommendation takes at this screen: 1 = just right. 0: not known.
        internal static double Room(GameInfo g, GamePower w)
        {
            if (g == null || !w.CardKnown || w.CardI <= 0) return 0; var n = g.Rec != null && g.Rec.CardI > 0 ? g.Rec : g.Min; if (n == null || n.CardI <= 0) return new[] { g.Min, g.Rec }.Where(x => x != null).All(x => x.Vram <= 2 && x.Ram <= 4 && x.ArcI <= 0 && string.IsNullOrEmpty(x.Gpu)) && g.Known ? 3 : 0; double need = n.CardI * (n == g.Rec ? 1 : 1.8), lines = n.Lines > 0 ? n.Lines : 1080;
            return w.CardI / (need * Math.Pow(Math.Max(0.5, w.Screen * 1080 * 1920 / (lines * lines * 16 / 9)), 0.8));
        }

        // more: how much faster or slower the card turned out to be than expected, from recordings (BestSet.cs); chip: the same for the processor; less: steps to take off the textures.
        public static List<TuneLine> For(GameInfo g, GamePower w, int hz, out string head, double more = 1, double chip = 1, int less = 0)
        {
            var l = new List<TuneLine>(); Action<string, string, string> add = (n, v, why) => l.Add(new TuneLine { Name = n, Value = v, Why = why }); double r = Room(g, w) * more; head = ""; if (r <= 0) return l; string card = w.CardName ?? ""; bool rtx = card.Contains("RTX"), arc = w.Arc, rx9 = Regex.IsMatch(card, @"RX 9\d{3}"); bool sharp = w.Screen > 1.2;
            int p = r >= 1.6 ? 3 : r >= 0.95 ? 2 : r >= 0.65 ? 1 : 0; double cpu = g.Rec != null && g.Rec.Chip > 0 && w.Chip > 0 ? w.Chip / g.Rec.Chip : g.Min != null && g.Min.Chip > 0 && w.Chip > 0 ? w.Chip / (g.Min.Chip * 1.4) : 1; cpu *= chip; var below = WillItRun.Judge(g, w).Level == Plays.Below;
            head = below ? L.T("This PC is below what the maker asks for. Start with everything on Low, and buy it only where you can give it back.") : L.F(p == 3 ? "This PC has plenty for {0}." : p == 2 ? "This PC is well suited for {0}." : p == 1 ? "{0} runs, with some settings lower." : "{0} runs with low settings.", g.Name); if (below) p = 0;
            add("Overall (preset)", Step(p), "Pick this first; then change the ones below."); string up = rtx ? "DLSS" : arc ? "XeSS" : rx9 ? "FSR 4" : "FSR";
            add("Upscaling", r >= 1.3 ? L.T("Off, or only for smoother edges") : up + ": " + L.T(r >= 0.8 ? "Quality" : r >= 0.55 ? "Balanced" : "Performance"), "The game draws a smaller picture and makes it sharp again. The setting with the most effect: on “Quality” you hardly see it.");
            int gb = w.CardGb; if (gb > 0) add("Textures", Step((gb >= 12 ? 3 : gb >= 8 ? (sharp ? 1 : 2) : gb >= 6 ? 1 : 0) - less), "They need memory on the graphics card, not speed. Too high, and the game stutters when you turn around.");
            add("Shadows", Step(Math.Min(p, 2) - (p > 0 ? 1 : 0)), "They cost a lot and you hardly notice a step less."); add("Reflections and lighting", Step(p - (r < 1.2 ? 1 : 0)), "The next ones to lower when it isn't smooth.");
            add("Crowds, view distance, physics", Step(cpu >= 1.25 ? 3 : cpu >= 0.95 ? 2 : cpu >= 0.75 ? 1 : 0), "This is work for the processor, not for the graphics card.");
            add("Ray tracing", g.Rays ? L.T("Can't be turned off here; keep it on the lowest step") : !w.Rays ? L.T("Off: this card can't do it well") : r >= 1.7 && !card.Contains("RTX 20") && !card.Contains("RTX 3050") ? L.T("On, on a middle step") : L.T("Off"), "It costs a third to half of the pictures a second.");
            if (Regex.IsMatch(card, @"RTX [45]0\d0|RX [79]\d{3}")) add("Frame generation", L.T("Only when it already runs at 50 or more"), "It puts pictures in between. That looks smoother, but the mouse feels slower when the game is slow to begin with.");
            add("Limit (pictures a second)", hz > 60 ? L.F("{0}, with G-Sync or FreeSync on", hz - 3) : "60", "More than the screen can show only makes the card warm and loud."); if (Regex.IsMatch(card, @"RTX|GTX (?:9|1[06])\d0")) add("NVIDIA Reflex", L.T("On"), "The mouse reacts quicker, and it costs nothing.");
            add("Motion blur, film grain", L.T("Off"), "Only a matter of taste; without them the picture is clearer."); return l;
        }

        internal static string AsText(GameInfo g, List<TuneLine> l, string head) { return g.Name + "\r\n" + head + "\r\n" + string.Join("\r\n", l.Select(x => "- " + L.T(x.Name) + ": " + x.Value)); }
    }

    // After a game's settings were changed: its next match is measured by itself, and once more when that wasn't enough. It goes on when the window is closed.
    static class NextMatch
    {
        static Func<string, bool> same; static Func<int> cap; static int hz, tries; const int Most = 6;
        public static string Game { get; private set; }   // null: nothing to wait for
        public static void For(string game, Func<string, bool> same_, Func<int> cap_, int hz_) { same = same_; cap = cap_; hz = hz_; tries = 0; Game = game; Recorder.Before = Ended; }
        public static void Drop() { Game = null; }
        internal static void Ended(PlaySession s, bool byPlayer)
        {
            string g = Game; if (g == null) return; if (byPlayer || ++tries > Most || Enough(g)) { Drop(); return; } GameTuneDialog.Go();
        }
        static bool Enough(string g) { int skip, limit = cap(); var run = BestSet.Newest(GameTuneDialog.Sessions(), BestSet.Get(g), same, limit, hz, out skip); return BestSet.Look(run, hz, 0, false, limit, skip).Way != Way.NotYet; }
    }

    // "Set it for me" while the game is open: it writes its settings once more when it's closed, so they're set right after that. It goes
    // on when the page is left, but not when the app is closed.
    static class SetLater
    {
        static List<BestChange> what; static string path, folder; static int goal; static Timer tick; static bool busy; internal static int Every = 5000, Rest = 3000;
        public static string Game { get; private set; }   // null: nothing to wait for
        public static event Action<string, string> Done;   // the game, and null or why it couldn't be set
        public static void For(string game, string at, string dir, List<BestChange> l, int wish) { Drop(); Game = game; path = at; folder = dir; what = l; goal = wish; tick = new Timer { Interval = Every }; tick.Tick += (s, e) => Look(); tick.Start(); }
        public static void Drop() { Game = null; if (tick != null) { tick.Stop(); tick.Dispose(); tick = null; } }
        static async void Look()
        {
            if (busy || Game == null) return; busy = true; string game = Game, err = null, at = path, dir = folder; var l = what; bool over = false, mode = Deeper(l); int wish = goal;
            try { over = await Task.Run(() => { if (BestSet.Runs(dir)) return false; Thread.Sleep(Rest); if (BestSet.Runs(dir) || Game != game || what != l) return false; err = Now(at, dir, game, l); return true; }); } catch (Exception ex) { err = ex.Message; over = true; } finally { busy = false; }
            if (!over || Game != game || what != l) return; Drop(); if (err == null) Noted(game, wish, mode); if (Done != null) Done(game, err);
        }
        // The same goal, starting from what the game wrote when it was closed.
        static string Now(string at, string dir, string game, List<BestChange> l)
        {
            var f = GameFile.Read(at); if (f == null) return L.T("The game's settings can't be read any more."); string v; var left = l.Where(c => !f.Raw.TryGetValue(c.Key, out v) || v != c.New).Select(c => new BestChange { Key = c.Key, Name = c.Name, Why = c.Why, From = c.From, To = c.To, New = c.New, Old = f.Raw.TryGetValue(c.Key, out v) ? v : c.Old }).ToList(); return left.Count == 0 ? null : BestSet.Apply(at, dir, game, left);
        }
        internal static bool Deeper(List<BestChange> l) { return l.Any(c => c.Key == BestSet.ModeKey && c.New != "es31"); }
        internal static void Noted(string game, int wish, bool mode) { var n = BestSet.Get(game); n.Set = DateTime.Now; n.First = mode; n.At = wish; BestSet.Put(game, n); }
    }

    // "Best settings": the settings of one game on this PC. A start from what the maker asks for; then the game is played while it's
    // measured, and it says which step to take. Where the game's own settings file can be read, it can take the step too.
    class GameTuneDialog : PartsDialog
    {
        class Pick { public GameInfo Info; public Game Game; public bool Listed; public string Text; public override string ToString() { return Text; } }
        internal static Func<List<PlaySession>> Sessions = PlaySession.All; internal static Func<bool> Admin = () => Util.IsAdmin; internal static Action Go = () => { Recorder.Places = () => Boost.GamePlaces(); Recorder.Start(); };   // the self-test puts stand-ins here
        internal readonly ComboBox pick, Wish; readonly TextBox find; readonly Label says, more, state, done, hint; readonly FlowLayoutPanel list; internal readonly Button Measure, Set, Mark, Back; readonly GamePower power; readonly GameList games; readonly int hz; readonly List<Game> mine; readonly Timer tick = new Timer { Interval = 1000 }; readonly Action<PlaySession> ended; readonly Action<string, string> later;
        bool filling; List<PlaySession> all; string path; int round; internal List<TuneLine> Lines = new List<TuneLine>(); internal List<BestChange> Changes = new List<BestChange>(); internal BestLook Result = new BestLook(); BestSet.Note next;
        // mine: the games on this PC. first: the one to start with, by its name.
        public static void Open(IWin32Window owner, PcFacts f, PartList p, List<Game> mine, string first = null) { using (var d = new GameTuneDialog(f, p, mine, first)) d.ShowDialog(owner); }

        internal GameTuneDialog(PcFacts f, PartList p, List<Game> mine, string first = null, int wide = 780) : base("Best settings", wide, new Adviser(f, p, "games"), p)
        {
            this.mine = mine ?? new List<Game>(); games = GameList.Newest(p, false); power = a.PowerFor(null); hz = f.Screens.Select(s => Math.Max(s.Hz, s.MaxHz)).DefaultIfEmpty(60).Max(); all = Sessions();
            var top = Part("Which game?", "Finds the settings that use your PC well: smooth and nice to look at, without getting too hot. You play, it measures and says what to change, until it's just right. Nothing is overclocked, and nothing goes beyond what the game's own menu offers.");
            find = new TextBox { Width = Ui.S(170), BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.Sub, MaxLength = 60, Margin = new Padding(0, Ui.S(4), Ui.S(10), 0), AccessibleName = L.T("Search for a game") }; pick = Ui.Combo(330); pick.AccessibleName = L.T("Which game?"); pick.MaxDropDownItems = 18; Row(top, Word("Search for a game"), find, pick);
            Wish = Ui.Combo(410); Wish.AccessibleName = L.T("What matters to you?"); for (int i = 0; i < 3; i++) Wish.Items.Add(L.F("{0} ({1} pictures a second)", L.T(BestSet.Wishes[i]), BestSet.Target(hz < 30 ? 60 : hz, i))); Row(top, Word("What matters to you?"), Wish);
            Set = Ui.Btn("Set it for me", async (s, e) => await SetIt(), true); Mark = Ui.Btn("I've set it like this", (s, e) => Marked()); Back = Ui.Btn("Put the old settings back", async (s, e) => await PutBack()); var screen = Ui.Btn("Set my screen too", (s, e) => ScreensDialog.Open(this)); Ui.TipOn(screen, L.T("The sharpest picture and the highest refresh rate your screen can do, and whether HDR is worth it on it.")); Row(top, Set, Mark, Back, screen); hint = Says(top); done = Says(top);   // right under the goal, so that they're seen in a small window too
            var how = Part("How it runs here", null); says = Says(how); more = Line("", Theme.Base, Theme.Text, 0, 4, Inside); how.Controls.Add(more); Measure = Ui.Btn("Measure while I play", (s, e) => Press(), true); Row(how, Measure); state = Says(how);
            var part = Part("The settings", null); list = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = Padding.Empty, MaximumSize = new Size(Inside, 0) }; part.Controls.Add(list);
            find.TextChanged += (s, e) => { if (!filling) Fill(null); }; pick.SelectedIndexChanged += (s, e) => { if (!filling) { Tell(done, Sev.Info, ""); Again(); } }; Wish.SelectedIndexChanged += (s, e) => { if (filling || Name_ == null) return; var n = BestSet.Get(Name_); n.Wish = Wish.SelectedIndex; BestSet.Put(Name_, n); if (SetLater.Game == Name_) SetLater.Drop(); Tell(done, Sev.Info, ""); Again(); };
            foot.Controls.Add(Ui.Btn("Copy as text", (s, e) => { if (Name_ != null) Lookup.Copy(AsText()); })); ended = s => Later(() => Over(s)); Recorder.Done += ended; later = (g, err) => Later(() => { if (g == Name_) WasSet(err); }); SetLater.Done += later; tick.Tick += (s, e) => Doing(); Action off = () => { tick.Dispose(); Recorder.Done -= ended; SetLater.Done -= later; }; FormClosed += (s, e) => off(); Disposed += (s, e) => off();
            Fill(first ?? all.OrderByDescending(s => s.Start).Select(s => s.Game).FirstOrDefault()); Doing(); tick.Start(); Ready();
        }

        internal GameInfo Now { get { var x = pick.SelectedItem as Pick; return x == null ? null : x.Info; } }
        internal string Name_ { get { var g = Now; return g == null ? null : g.Name; } }
        internal string Answer { get { return says.Text + " " + more.Text; } }
        internal string Told { get { return done.Text; } }
        internal string Hint { get { return hint.Text; } }
        internal string Lead = "";
        internal void Look(string s) { find.Text = s; }
        internal bool Working { get { return !Set.Enabled || !Back.Enabled; } }
        // Its tab is opened again, maybe for another game.
        internal void Fresh(string game = null) { all = Sessions(); if (game != null && game != Name_) { filling = true; find.Text = ""; filling = false; Fill(game); } else Again(); Doing(); }
        internal string AsText() { return Name_ + "\r\n" + says.Text + ". " + more.Text + "\r\n" + string.Join("\r\n", Lines.Select(x => "- " + L.T(x.Name) + ": " + x.Value)); }

        // The games on this PC first, also those the list doesn't know; then all others.
        void Fill(string first)
        {
            filling = true; pick.Items.Clear(); string w = find.Text.Trim(), k = GameList.Key(w); var own = new List<Pick>();
            foreach (var m in mine) { var g = games.Find(m.Name, m.Launcher == "Steam" ? m.Id : null); if (own.Any(o => g != null ? o.Info == g : GameList.Key(o.Info.Name) == GameList.Key(m.Name))) continue; own.Add(new Pick { Info = g ?? new GameInfo { Name = m.Name }, Game = m, Listed = g != null }); }
            foreach (var n in all.Select(s => s.Game).Distinct()) { var g = games.Find(n); if (!own.Any(o => g != null ? o.Info == g : GameList.Key(o.Info.Name) == GameList.Key(n))) own.Add(new Pick { Info = g ?? new GameInfo { Name = n }, Listed = g != null }); }
            foreach (var o in own) o.Text = o.Info.Name + "  (" + L.T("on this PC") + ")"; var known = w.Length > 0 ? games.Search(w) : games.Games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            var l = own.Where(o => w.Length == 0 || known.Contains(o.Info) || k.Length > 0 && GameList.Key(o.Info.Name).Contains(k)).OrderBy(o => o.Info.Name, StringComparer.CurrentCultureIgnoreCase).Concat(known.Where(g => !own.Any(o => o.Info == g)).Select(g => new Pick { Info = g, Listed = true, Text = g.Name })).ToList(); foreach (var o in l) pick.Items.Add(o);
            var want = first == null ? null : games.Find(first); int at = first == null ? 0 : l.FindIndex(o => want != null ? o.Info == want : GameList.Key(o.Info.Name) == GameList.Key(first)); if (l.Count > 0) pick.SelectedIndex = Math.Max(0, at); filling = false; Again();
        }

        bool Same(string recorded, Pick x) { return x.Listed && games.Find(recorded) == x.Info || GameList.Key(recorded) == GameList.Key(x.Info.Name); }
        // Games played against others: there, smooth counts more than pretty.
        bool Online(string name) { string k = GameList.Key(name); return games.Guards.Any(g => GameList.Key(g.Name) == k || g.Also.Any(q => GameList.Key(q) == k)); }

        void Again()
        {
            int me = ++round; var x = pick.SelectedItem as Pick; if (x == null) { path = null; Result = new BestLook(); Show_(x, null, null, 0); return; } var n = BestSet.Get(x.Info.Name); int w = n.Wish >= 0 ? n.Wish : Online(x.Info.Name) ? 0 : 1; filling = true; Wish.SelectedIndex = w; filling = false;
            path = x.Game == null ? null : GameFile.Find(x.Game.Folder); var own = path == null ? null : GameFile.Read(path); int cap = own == null ? 0 : own.Cap, skip; var run = BestSet.Newest(all, n, g => Same(g, x), cap, hz, out skip); Result = BestSet.Look(run, hz, w, false, cap, skip); Show_(x, n, run, w); if (run == null) return;
            string folder = x.Game == null ? null : x.Game.Folder; Task.Run(() => { bool bad = false; try { bad = BestSet.Crashed(run, folder); } catch (Exception ex) { Util.Log("Best settings: " + ex.Message); } if (bad) Later(() => { if (me != round) return; Result = BestSet.Look(run, hz, w, true, cap); Show_(x, n, run, w); }); });
        }

        void Show_(Pick x, BestSet.Note n, PlaySession run, int w)
        {
            table.SuspendLayout(); list.SuspendLayout(); Empty(list); Lines = new List<TuneLine>(); Changes = new List<BestChange>(); next = null; var fresh = new HashSet<string>(); string head = "", lead = ""; bool act = Result.Way != Way.NotYet && Result.Way != Way.Right && Result.Way != Way.Memory && Result.Way != Way.Crashed; var f = path == null ? null : GameFile.Read(path); if (f != null && f.Level.Count == 0 && !f.CanRes) f = null;
            if (x != null && f != null)
            {
                string pc = hz + " " + power.CardName, kept = BestSet.Kept(x.Info.Name, w, pc); int deep = BestSet.DeepFor(power, w); bool was = false; double chip = run == null ? 0 : run.Cpu; if (Result.Way == Way.Crashed && run != null) BestSet.Keep(x.Info.Name, w, pc, null);
                if (Result.Way == Way.NotYet) { Changes = BestSet.Start(f, w, n, kept, power, hz, chip, out was); Result.Ready = Changes.Count > 0; }
                else
                {
                    Changes = BestSet.Plan(f, Result, power.CardGb, hz, chip, run == null ? 0 : run.Card, deep, power.Rays, BestSet.Deep(power) > 0);
                    if (kept != null && n.At != w && Changes.Count > 0 && (Result.Way == Way.Up || Result.Way == Way.Down)) { var old = BestSet.Again(f, kept); double shift = BestSet.Shift(f, old); if (old.Count > 0 && (BestSet.Switches(old) || (Result.Way == Way.Up ? shift > 0 : shift < 0))) { Changes = old; was = true; } }   // rather what was right than a guess
                }
                var also = BestSet.Also(f, Result); foreach (var q in also) { Lines.Add(q); fresh.Add(q.Name); } if (Result.Way == Way.Up && Changes.Count + also.Count == 0) Result.Way = Way.Right; Result.End = act && Result.Way != Way.Right && Changes.Count + also.Count == 0; foreach (var c in Changes) { Lines.Add(new TuneLine { Name = c.Name, Value = c.From + " → " + c.To, Why = c.Why }); fresh.Add(c.Name); } Lines.AddRange(BestSet.Now(f).Where(q => !fresh.Contains(q.Name)));
                lead = L.F("This is how {0} is set now, from its own settings file.", x.Info.Name) + (Changes.Count > 0 ? " " + L.T("With an arrow: what should change.") : "");
                if (was) lead += " " + L.T(Changes.Count > 0 ? "What the arrows lead to was just right for this goal the last time." : "That was just right for this goal the last time.");
                else if (Result.Ready && w == 0 && n.At < 0 && f.Fort && !f.Light) lead += " " + L.F("You can also measure first: maybe {0} is fast enough too.", BestSet.Mode(f.Raw[BestSet.ModeKey])); else if (Result.Way == Way.NotYet && !Result.Early && !Result.Ready && n.At != w) lead += " " + L.T("What should change for this goal shows after a measured match.");
                if (Result.Way == Way.Right && run != null && File.GetLastWriteTime(path) <= run.Start + run.Time + TimeSpan.FromMinutes(2)) BestSet.Keep(x.Info.Name, w, pc, f);
                if (f.Fort && f.Light && !BestSet.Switches(Changes)) lead += " " + L.T("Its “Performance” mode has only these settings.") + (deep == 0 && BestSet.Deep(power) > 0 ? " " + L.T(BestSet.Deep(power) > 1 ? "For shadows, light and reflections, pick “A balance of both” or “As beautiful as possible”." : "For shadows, light and reflections, pick “As beautiful as possible”.") : ""); var lost = BestSet.Lost(f); if (lost.Count > 0) lead += " " + L.F("Changed back since you set it here: {0}. If that wasn't you, set it in the game's own menu.", string.Join(", ", lost.Select(q => L.T(q))));
            }
            else if (x != null)
            {
                bool marked = n.Set > DateTime.MinValue; var now = GameTune.For(x.Info, power, hz, out head, n.More, n.Chip, n.Less); string h; Func<bool> arrows = () => { Lines = GameTune.For(x.Info, power, hz, out h, next.More, next.Chip, next.Less); bool any = false; foreach (var q in Lines) { var old = now.FirstOrDefault(y => y.Name == q.Name); if (old != null && old.Value == q.Value) continue; any = true; if (old != null) q.Value = old.Value + " → " + q.Value; fresh.Add(q.Name); } return any; };
                if (act && marked && now.Count > 0) { next = BestSet.Next(x.Info, power, hz, n, Result); if (next == null) { if (Result.Way == Way.Up) Result.Way = Way.Right; else Result.End = true; Lines = now; lead = L.T("This is what you set the last time."); } else { arrows(); lead = L.T("Set this in the game's own menu. With an arrow: what changed since the last time."); } }
                else if (act) { Lines = BestSet.Words(Result); foreach (var q in Lines) fresh.Add(q.Name); lead = L.T("Change this in the game's own menu, then play and measure again."); }
                else if (Result.Way == Way.Crashed) lead = L.T("Put back what you changed last, in the game's own menu.");
                else if (marked && now.Count > 0)
                {
                    next = Result.Way == Way.NotYet ? BestSet.Lean(n, w, hz) : null; if (next != null && arrows()) lead = L.T("Set this in the game's own menu. With an arrow: what changes for this goal."); else { next = null; fresh.Clear(); Lines = now; lead = L.T("This is what you set the last time."); }
                }
                else if (Result.Way != Way.NotYet) lead = L.T("There's nothing to change.");
                else { next = now.Count > 0 ? BestSet.Lean(n, w, hz) : null; Lines = next == null ? now : GameTune.For(x.Info, power, hz, out h, next.More, next.Chip, next.Less); lead = now.Count > 0 ? head + " " + L.T("Set this in the game's own menu: a start, worked out from what its maker asks for.") : L.T("There's no start for this game: the graphics card or what the game asks for isn't known. Play it as it is and measure; then it says what to change."); }
            }
            Tell(says, Result.Sev, x == null ? L.T("Not in the list.") : Result.Title); more.Text = x == null ? "" : (Result.Early || Result.Ready ? "" : Result.Way == Way.NotYet && n.Set > DateTime.MinValue ? L.T("The settings changed since the last recording.") + " " : Result.Way == Way.NotYet && all.Any(s => !s.Clean && Same(s.Game, x)) ? L.T("A recording from an older version can't be used for this.") + " " : "") + Result.Say(); more.Visible = more.Text.Length > 0;
            var last = f == null || n.At < 0 ? null : BestSet.Last(path); bool waits = x != null && SetLater.Game == x.Info.Name; Set.Visible = Changes.Count > 0 && !waits; Tell(hint, waits ? Sev.Good : Sev.Warn, waits ? L.F("It's set as soon as you close {0}. Leave Cantos PC Tuner open.", x.Info.Name) : Changes.Count > 0 ? L.F("Not set yet. “Set it for me” changes {0}.", Util.Plural(Changes.Count, "setting", "settings")) : ""); Back.Visible = last != null && last.When > n.Set.AddSeconds(-30);   // one step: pressed again and again it would end long before the good ones
            Lead = lead; Mark.Visible = x != null && f == null && Lines.Count > 0 && (next != null || !act && Result.Way == Way.NotYet && n.Set == DateTime.MinValue); if (lead.Length > 0) list.Controls.Add(Line(lead, Theme.Base, Theme.Muted, 0, 8, Inside));
            foreach (var q in Lines) { bool hot = fresh.Contains(q.Name); var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(10), 0, 0) }; t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(240))); t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Inside - Ui.S(240))); t.Controls.Add(Line(L.T(q.Name), hot ? Theme.Bold : Theme.Base, hot ? Theme.Text : Theme.Muted, 0, 1, Ui.S(230)), 0, 0); t.Controls.Add(Line(q.Value, Theme.Bold, hot ? Theme.For(Sev.Good) : Theme.Text, 0, 1, Inside - Ui.S(250)), 1, 0); t.Controls.Add(Line(L.T(q.Why), Theme.Base, Theme.Text, 0, 1, Inside - Ui.S(250)), 1, 1); list.Controls.Add(t); }
            if (Lines.Count == 0 && lead.Length == 0) list.Controls.Add(Line(L.T("Nothing to show."), Theme.Base, Theme.Muted, 0, 8, Inside)); else if (Lines.Count > 0) list.Controls.Add(Line(L.F("This PC: {0}.", power.Say()), Theme.Base, Theme.Muted, 0, 14, Inside)); list.ResumeLayout(true); table.ResumeLayout(true);
        }

        void Doing()
        {
            string word = L.T(Recorder.On ? "Stop" : "Measure while I play"); if (Measure.Text != word) Measure.Text = word; Sev how; string t = SessionDialog.Doing(out how); if (t != null) Tell(state, how, t); else if (!Util.IsAdmin) Tell(state, Sev.Info, L.T("Counting the pictures per second needs administrator rights: use “Restart as administrator” at the bottom left first.")); else if (state.ForeColor == Theme.For(Sev.Good)) Tell(state, Sev.Info, "");
        }
        void Press()
        {
            if (Recorder.On) { Recorder.Finish(); return; } Begin();
        }
        void Begin() { Measure.Enabled = false; Tell(state, Sev.Info, L.T("Getting ready…")); Task.Run(() => { try { Go(); } catch (Exception ex) { Util.Log("Recording: " + ex.Message); } Later(() => { Measure.Enabled = true; Doing(); }); }); }

        // A recording ended: the player pressed Stop, or the game was closed.
        internal void Over(PlaySession s)
        {
            all = Sessions(); Tell(done, Sev.Info, ""); Doing(); Again(); bool more = NextMatch.Game != null; if (s == null && !more) Tell(state, Sev.Info, L.T("Nothing was recorded: no game was in front for long enough."));
            if (more && NextMatch.Game == Name_) Tell(done, Sev.Good, L.T("That wasn't enough yet, so your next match is measured too. Just play, and leave Cantos PC Tuner open."));
        }
        // After the settings were changed here. Without administrator rights the pictures can't be counted, so there it's left to the player.
        bool MeasureNext()
        {
            if (!Admin()) return false; var x = (Pick)pick.SelectedItem; string at = path; NextMatch.For(x.Info.Name, g => Same(g, x), () => { var own = at == null ? null : GameFile.Read(at); return own == null ? 0 : own.Cap; }, hz); if (!Recorder.On) Begin(); return true;
        }

        internal async Task SetIt()
        {
            var x = pick.SelectedItem as Pick; if (x == null || x.Game == null || path == null || Changes.Count == 0) return; var l = Changes; string at = path, folder = x.Game.Folder, name = x.Info.Name; int goal = Wish.SelectedIndex; bool open = false; Set.Enabled = false; string err = await Task.Run(() => (open = BestSet.Runs(folder)) ? null : BestSet.Apply(at, folder, name, l)); if (closing || IsDisposed) return; Set.Enabled = true;
            if (open) { SetLater.For(name, at, folder, l, goal); Tell(done, Sev.Info, ""); Again(); return; } if (err == null) SetLater.Noted(name, goal, SetLater.Deeper(l)); WasSet(err);
        }
        void WasSet(string err)
        {
            bool mode = err == null && BestSet.Get(Name_).First; Again(); /* also when it was refused: what the game changed shows in the list */ Tell(done, err == null ? Sev.Good : Sev.Warn, err ?? L.T(MeasureNext() ? (mode ? "Done. Your next matches are measured by themselves: play two of them, and leave Cantos PC Tuner open. The first start takes longer, and the first ten minutes don't count: the game can stutter while it gets everything ready." : "Done. Your next match is measured by itself: just play, and leave Cantos PC Tuner open. When you close the game, it says here whether this was the right step.") : mode ? "Done. The first start takes longer, and the first match can stutter: the game gets everything ready for the new mode. Play one match, and measure the second one." : "Done. Now press “Measure while I play” and play: it checks whether this was the right step."));
        }
        internal async Task PutBack()
        {
            var x = pick.SelectedItem as Pick; if (x == null || path == null) return; string at = path; Back.Enabled = false; string err = await Task.Run(() => { var e = BestSet.Last(at); return e == null ? L.T("There's nothing to put back.") : History.Undo(e); }); if (closing || IsDisposed) return; Back.Enabled = true;
            if (err == null) { NextMatch.Drop(); SetLater.Drop(); var n = BestSet.Get(x.Info.Name); n.Set = DateTime.Now; n.First = false; n.At = -1; BestSet.Put(x.Info.Name, n); Again(); } Tell(done, err == null ? Sev.Good : Sev.Warn, err ?? L.T("The old settings are back. Even older ones are under History."));
        }
        internal void Marked() { if (Name_ == null) return; var n = next ?? BestSet.Get(Name_); n.Set = DateTime.Now; n.At = Wish.SelectedIndex; BestSet.Put(Name_, n); Again(); Tell(done, Sev.Good, L.T(MeasureNext() ? "Noted. Your next match is measured by itself: just play, and leave Cantos PC Tuner open. When you close the game, it says here whether this was the right step." : "Noted. Now press “Measure while I play” and play: it checks whether this was the right step.")); }
    }
}
