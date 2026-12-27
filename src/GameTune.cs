using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    class TuneLine { public string Name, Value, Why; }   // Name and Why in English; Value already in the app's language

    // "Suggested settings": where to put the settings of a game on this PC, worked out from what its maker asks for. A place to
    // start: the settings that cost the most and show the least go down first.
    static class GameTune
    {
        static readonly string[] steps = { "Low", "Medium", "High", "Very high" };
        static string Step(int i) { return L.T(steps[Math.Max(0, Math.Min(3, i))]); }

        // How much of the graphics card the game's recommendation takes at this screen: 1 = just right. 0: not known.
        internal static double Room(GameInfo g, GamePower w)
        {
            if (g == null || !w.CardKnown || w.CardI <= 0) return 0; var n = g.Rec != null && g.Rec.CardI > 0 ? g.Rec : g.Min; if (n == null || n.CardI <= 0) return new[] { g.Min, g.Rec }.Where(x => x != null).All(x => x.Vram <= 2 && x.Ram <= 4 && x.ArcI <= 0 && string.IsNullOrEmpty(x.Gpu)) && g.Known ? 3 : 0; double need = n.CardI * (n == g.Rec ? 1 : 1.8), lines = n.Lines > 0 ? n.Lines : 1080;
            return w.CardI / (need * Math.Pow(Math.Max(0.5, w.Screen * 1080 * 1920 / (lines * lines * 16 / 9)), 0.8));
        }

        public static List<TuneLine> For(GameInfo g, GamePower w, int hz, out string head)
        {
            var l = new List<TuneLine>(); Action<string, string, string> add = (n, v, why) => l.Add(new TuneLine { Name = n, Value = v, Why = why }); double r = Room(g, w); head = ""; if (r <= 0) return l; string card = w.CardName ?? ""; bool rtx = card.Contains("RTX"), arc = w.Arc, rx9 = Regex.IsMatch(card, @"RX 9\d{3}"); bool sharp = w.Screen > 1.2;
            int p = r >= 1.6 ? 3 : r >= 0.95 ? 2 : r >= 0.65 ? 1 : 0; double cpu = g.Rec != null && g.Rec.Chip > 0 && w.Chip > 0 ? w.Chip / g.Rec.Chip : g.Min != null && g.Min.Chip > 0 && w.Chip > 0 ? w.Chip / (g.Min.Chip * 1.4) : 1; var below = WillItRun.Judge(g, w).Level == Plays.Below;
            head = below ? L.T("This PC is below what the maker asks for. Start with everything on Low, and buy it only where you can give it back.") : L.F(p == 3 ? "This PC has plenty for {0}." : p == 2 ? "This PC is well suited for {0}." : p == 1 ? "{0} runs, with some settings lower." : "{0} runs with low settings.", g.Name); if (below) p = 0;
            add("Overall (preset)", Step(p), "Pick this first; then change the ones below."); string up = rtx ? "DLSS" : arc ? "XeSS" : rx9 ? "FSR 4" : "FSR";
            add("Upscaling", r >= 1.3 ? L.T("Off, or only for smoother edges") : up + ": " + L.T(r >= 0.8 ? "Quality" : r >= 0.55 ? "Balanced" : "Performance"), "The game draws a smaller picture and makes it sharp again. The setting with the most effect: on “Quality” you hardly see it.");
            int gb = w.CardGb; if (gb > 0) add("Textures", Step(gb >= 12 ? 3 : gb >= 8 ? (sharp ? 1 : 2) : gb >= 6 ? 1 : 0), "They need memory on the graphics card, not speed. Too high, and the game stutters when you turn around.");
            add("Shadows", Step(Math.Min(p, 2) - (p > 0 ? 1 : 0)), "They cost a lot and you hardly notice a step less."); add("Reflections and lighting", Step(p - (r < 1.2 ? 1 : 0)), "The next ones to lower when it isn't smooth.");
            add("Crowds, view distance, physics", Step(cpu >= 1.25 ? 3 : cpu >= 0.95 ? 2 : cpu >= 0.75 ? 1 : 0), "This is work for the processor, not for the graphics card.");
            add("Ray tracing", g.Rays ? L.T("Can't be turned off here; keep it on the lowest step") : !w.Rays ? L.T("Off: this card can't do it well") : r >= 1.7 && !card.Contains("RTX 20") && !card.Contains("RTX 3050") ? L.T("On, on a middle step") : L.T("Off"), "It costs a third to half of the pictures a second.");
            if (Regex.IsMatch(card, @"RTX [45]0\d0|RX [79]\d{3}")) add("Frame generation", L.T("Only when it already runs at 50 or more"), "It puts pictures in between. That looks smoother, but the mouse feels slower when the game is slow to begin with.");
            add("Limit (pictures a second)", hz > 60 ? L.F("{0}, with G-Sync or FreeSync on", hz - 3) : "60", "More than the screen can show only makes the card warm and loud."); if (Regex.IsMatch(card, @"RTX|GTX (?:9|1[06])\d0")) add("NVIDIA Reflex", L.T("On"), "The mouse reacts quicker, and it costs nothing.");
            add("Motion blur, film grain", L.T("Off"), "Only a matter of taste; without them the picture is clearer."); return l;
        }

        internal static string AsText(GameInfo g, List<TuneLine> l, string head) { return g.Name + "\r\n" + head + "\r\n" + string.Join("\r\n", l.Select(x => "- " + L.T(x.Name) + ": " + x.Value)); }
    }

    class GameTuneDialog : PartsDialog
    {
        class Pick { public GameInfo Info; public string Text; public override string ToString() { return Text; } }
        readonly ComboBox pick; readonly TextBox find; readonly Label says; readonly FlowLayoutPanel list; readonly GamePower power; readonly GameList games; readonly int hz; readonly List<Game> mine; bool filling; internal List<TuneLine> Lines = new List<TuneLine>();
        // mine: the games on this PC. first: the one to start with, by its name.
        public static void Open(IWin32Window owner, PcFacts f, PartList p, List<Game> mine, string first = null) { using (var d = new GameTuneDialog(f, p, mine, first)) d.ShowDialog(owner); }

        internal GameTuneDialog(PcFacts f, PartList p, List<Game> mine, string first = null) : base("Suggested settings", 780, new Adviser(f, p, "games"), p)
        {
            this.mine = mine ?? new List<Game>(); games = GameList.Newest(p, false); power = a.PowerFor(null); hz = f.Screens.Select(s => Math.Max(s.Hz, s.MaxHz)).DefaultIfEmpty(60).Max(); var top = Part("Which game?", "Works out where to put a game's settings on this PC, from what its maker asks for. A place to start: change one thing at a time and look whether it's smooth.");
            find = new TextBox { Width = Ui.S(170), BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.Sub, MaxLength = 60, Margin = new Padding(0, Ui.S(4), Ui.S(10), 0), AccessibleName = L.T("Search for a game") }; pick = Ui.Combo(330); pick.AccessibleName = L.T("Which game?"); pick.MaxDropDownItems = 18; Row(top, Word("Search for a game"), find, pick); says = Says(top); list = Part(null, null);
            find.TextChanged += (s, e) => Fill(null); pick.SelectedIndexChanged += (s, e) => { if (!filling) Again(); }; foot.Controls.Add(Ui.Btn("Copy as text", (s, e) => { var g = Now; if (g != null) Lookup.Copy(GameTune.AsText(g, Lines, says.Text)); })); Fill(first); Ready();
        }

        internal GameInfo Now { get { var x = pick.SelectedItem as Pick; return x == null ? null : x.Info; } }
        internal string Answer { get { return says.Text; } }
        internal void Look(string s) { find.Text = s; }

        void Fill(string first)
        {
            filling = true; pick.Items.Clear(); var own = mine.Select(m => games.Find(m.Name, m.Launcher == "Steam" ? m.Id : null)).Where(g => g != null).Distinct().ToList(); string w = find.Text.Trim(); var l = w.Length > 0 ? games.Search(w) : own.Concat(games.Games.Where(g => !own.Contains(g)).OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)).ToList();
            foreach (var g in l) pick.Items.Add(new Pick { Info = g, Text = g.Name + (own.Contains(g) ? "  (" + L.T("on this PC") + ")" : "") }); var want = first == null ? null : games.Find(first); int at = want == null ? 0 : l.IndexOf(want); if (l.Count > 0) pick.SelectedIndex = Math.Max(0, at); filling = false; Again(first != null && want == null ? first : null);
        }

        void Again(string unknown = null)
        {
            string head; var g = Now; Lines = g == null || unknown != null ? new List<TuneLine>() : GameTune.For(g, power, hz, out head); if (g != null && unknown == null) GameTune.For(g, power, hz, out head); else head = ""; table.SuspendLayout(); list.SuspendLayout(); Empty(list);
            Tell(says, Sev.Info, unknown != null ? L.F("“{0}” isn't in the list. “Will my games run?” can look it up in Steam's shop; after that it's here too.", unknown) : g == null ? L.T("Not in the list.") : Lines.Count == 0 ? L.T("This can't be worked out: the graphics card or what the game asks for isn't known.") : head);
            foreach (var x in Lines) { var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, x == Lines[0] ? 0 : Ui.S(10), 0, 0) }; t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(240))); t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Inside - Ui.S(240))); t.Controls.Add(Line(L.T(x.Name), Theme.Base, Theme.Muted, 0, 1, Ui.S(230)), 0, 0); t.Controls.Add(Line(x.Value, Theme.Bold, Theme.Text, 0, 1, Inside - Ui.S(250)), 1, 0); t.Controls.Add(Line(L.T(x.Why), Theme.Base, Theme.Text, 0, 1, Inside - Ui.S(250)), 1, 1); list.Controls.Add(t); }
            if (Lines.Count == 0) list.Controls.Add(Line(L.T("Nothing to show."), Theme.Base, Theme.Muted, 0, 0, Inside)); else list.Controls.Add(Line(L.F("This PC: {0}.", power.Say()), Theme.Base, Theme.Muted, 0, 14, Inside)); list.ResumeLayout(true); table.ResumeLayout(true);
        }
    }
}
