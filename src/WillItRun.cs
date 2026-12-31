using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // What counts for a game: this PC as it is, or with other parts in it.
    class GamePower
    {
        public string CardName, ChipName; public double CardI, Chip; public int CardGb, Cores; public double Ram; public bool Arc, Rays, Blind, CardKnown = true;   // Blind: Windows doesn't say which card there is at all
        public double Screen = 1;   // the points of the screen, in full HD screens
        public string Say() { return string.Join("; ", new[] { ChipName, CardName == null ? null : CardName + (CardGb > 0 && CardName.IndexOf(" GB", StringComparison.Ordinal) < 0 ? " (" + CardGb + " GB)" : ""), L.F("{0} GB of memory", Math.Round(Ram).ToString("0", CultureInfo.InvariantCulture)) }.Where(x => !string.IsNullOrEmpty(x))); }
    }

    enum Plays { Unknown, Below, Low, Well }

    class GameVerdict { public Plays Level; public bool Only; public List<string> Short = new List<string>(); }   // Only: the maker names one set of requirements. Short: the parts that hold it back, in English

    static class WillItRun
    {
        const double Near = 0.9;   // the numbers are rough, so a little less still counts as enough

        // The parts that are weaker than what's asked for. screen: also count the points of the screen in.
        static List<string> Weak(Need n, GamePower w, bool screen, out bool unknown)
        {
            var l = new List<string>(); unknown = w.Blind;
            if (n.Chip > 0 && w.Chip > 0 ? w.Chip < n.Chip * Near : n.Cores > 0 && w.Cores > 0 && w.Cores < n.Cores) l.Add("Processor");
            double more = screen ? Math.Pow(w.Screen * 1080.0 * 1920 / ((n.Lines > 0 ? n.Lines : 1080) * (n.Lines > 0 ? n.Lines * 16.0 / 9 : 1920)), 0.8) : 1;
            if (n.CardI > 0 || n.ArcI > 0)
            {
                if (!w.CardKnown) unknown = true;
                else if (!(n.CardI > 0 && w.CardI >= n.CardI * more * Near || w.Arc && n.ArcI > 0 && w.CardI >= n.ArcI * more * Near)) l.Add("Graphics card");
            }
            if (n.Vram > 0 && w.CardGb > 0 && w.CardGb < n.Vram && !l.Contains("Graphics card")) l.Add("Graphics card");
            if (n.Ram > 0 && w.Ram > 0 && w.Ram < n.Ram * 0.93) l.Add("Memory");
            return l;
        }

        public static GameVerdict Judge(GameInfo g, GamePower w)
        {
            var v = new GameVerdict(); if (g == null || !g.Known) return v; bool u1 = false, u2 = false;
            var least = g.Min == null ? new List<string>() : Weak(g.Min, w, false, out u1); if (g.Rays && w.CardKnown && !w.Rays && !least.Contains("Graphics card")) least.Add("Graphics card");
            if (least.Count > 0) { v.Level = Plays.Below; v.Short = least; return v; }
            if (g.Rec == null || g.Min == null) { v.Only = true; if (g.Min == null) { v.Short = Weak(g.Rec, w, true, out u2); v.Level = u2 ? Plays.Unknown : v.Short.Count == 0 ? Plays.Well : Plays.Low; v.Only = false; } else v.Level = u1 ? Plays.Unknown : Plays.Well; return v; }
            v.Short = Weak(g.Rec, w, true, out u2); v.Level = u1 || u2 ? Plays.Unknown : v.Short.Count == 0 ? Plays.Well : Plays.Low; return v;
        }

        public static string Name(GameVerdict v) { return L.T(v.Level == Plays.Well ? (v.Only ? "Should run" : "Runs well") : v.Level == Plays.Low ? "With lower settings" : v.Level == Plays.Below ? "Below the minimum" : "Can't compare"); }
        public static Color Shade(Plays p) { return p == Plays.Well ? Theme.Good : p == Plays.Low ? Theme.Info : p == Plays.Below ? Theme.Warn : Theme.Muted; }

        // "7 run well, 4 with lower settings, 1 is below the minimum."
        public static string Count(IEnumerable<GameVerdict> all)
        {
            var l = all.ToList(); int a = l.Count(v => v.Level == Plays.Well), b = l.Count(v => v.Level == Plays.Low), c = l.Count(v => v.Level == Plays.Below); var s = new List<string>();
            if (a > 0) s.Add(L.F(a == 1 ? "{0} runs well" : "{0} run well", a)); if (b > 0) s.Add(L.F(b == 1 ? "{0} runs with lower settings" : "{0} run with lower settings", b)); if (c > 0) s.Add(L.F(c == 1 ? "{0} is below the minimum" : "{0} are below the minimum", c));
            return s.Count == 0 ? L.T("nothing to compare") : string.Join(", ", s);
        }
    }

    partial class Adviser
    {
        // This PC for a game, or with these parts in it.
        internal GamePower PowerFor(List<Found> with)
        {
            var n = With(with ?? new List<Found>());
            var w = new GamePower { Chip = n.Cpu.Core > 0 ? n.Cpu.Game : 0, Cores = n.Cpu.Core > 0 ? n.Cpu.Cores : 0, ChipName = Short(n.Cpu.Name ?? ""), CardI = n.CardI, Ram = RamWith(n) };
            if (n.NewCard != null) { w.CardName = n.Card.Name; w.CardGb = n.Card.Gb; } else { w.CardName = CardName; w.CardGb = ownCard && Card != null ? Vram() : 0; w.CardKnown = CardName != null && !unknownCard; w.Blind = CardName == null && (NoDriver || f.Gpus.All(g => ThisPc.Clean(g.Name).Length == 0)); }
            string c = w.CardName ?? ""; w.Arc = Regex.IsMatch(c, @"\bArc\b"); w.Rays = w.Arc || Regex.IsMatch(c, @"RTX|RX [679]\d{3}|Radeon 8\d0M|Radeon 7\d0M");
            var s = f.Screens.OrderByDescending(x => (long)x.W * x.H).FirstOrDefault(); if (s != null && s.W > 0 && s.H > 0) w.Screen = Math.Max(0.5, s.W * (double)s.H / (1920 * 1080)); return w;
        }

        // How much memory there is then, in GB.
        double RamWith(Plan n)
        {
            if (n.NewMemory != null && n.NewMemory.Gb > 0) { bool beside; return GbWith(n.NewMemory, n.NewBoard != null || n.NewMemory.Ddr != Ddr, out beside); }
            double now = f.Ram.Sum(r => r.Bytes) / GiB; return now > 0 ? now : f.RamVisible / GiB;
        }

        int Vram() { long v = f.Gpus.Where(g => p.CardIn(g.Name, g.Vram) == Card).Select(g => g.Vram).DefaultIfEmpty(0).Max(); return v > 0 ? (int)Math.Round(v / GiB) : Card.Gb; }

        // Whether games can be put on an SSD: true as soon as there's one.
        internal bool? HasSsd { get { return f.Drives.Count == 0 || f.Drives.All(d => d.Media != 3 && d.Media != 4) ? (bool?)null : f.Drives.Any(d => d.Media == 4); } }
    }

    // "Will my games run?": the games on this PC, or any from the list, with this PC as it is and with another part in it.
    class GamesDialog : ListDialog
    {
        class Choice { public string Text, Name; public List<Found> With; public override string ToString() { return Text; } }
        class Row { public string Name, SteamId; public GameInfo Info; public GameVerdict Now, Then; }

        readonly Adviser a; readonly PartList p; readonly TextBox box; readonly ComboBox which, part; readonly Label detail; readonly Button ask; readonly DataGridViewTextBoxColumn then;
        List<Game> mine = new List<Game>(); GameList games; GamePower now, with; bool filling, busy; readonly string want; bool? secure;
        internal static Func<List<Game>> Mine = () => Games.All();                      // the self-test puts stand-ins here
        internal static Func<long> Room = () => DriveInfo.GetDrives().Where(d => { try { return d.IsReady && d.DriveType == DriveType.Fixed; } catch (Exception) { return false; } }).Select(d => d.AvailableFreeSpace).DefaultIfEmpty(0).Max();
        internal static Func<bool?> Secured = () => { int? on = Util.RegVal(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled") as int?; return on == null ? (bool?)null : on == 1; };
        internal static int Pause = 400;   // between two questions to Steam

        // first: the kind of part to compare with ("graphics", "processor", "memory", "board"), or null.
        public static void Open(IWin32Window owner, PcFacts f, PartList p, string first = null) { using (var d = new GamesDialog(f, p, first, true)) d.ShowDialog(owner); }

        internal GamesDialog(PcFacts f, PartList p, string first, bool start) : base("Will my games run?", 920, 740,
            "Compares what each game's maker asks for with this PC, and with a part you might buy. The speed of the parts is a rough number of our own, so close calls can go either way.", null, null)
        {
            this.p = p; want = first; a = new Adviser(f, p, "games"); now = a.PowerFor(null);
            box = new TextBox { Width = Ui.S(170), BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.Sub, MaxLength = 80, Margin = new Padding(0, Ui.S(4), Ui.S(12), 0), AccessibleName = L.T("Search for a game") };
            which = Ui.Combo(170); which.Items.AddRange(new object[] { L.T("Games on this PC"), L.T("All games in the list") }); which.AccessibleName = L.T("Which games"); which.Margin = new Padding(0, Ui.S(4), Ui.S(12), 0); Fit(which);
            part = Ui.Combo(250); part.AccessibleName = L.T("Compare with"); part.Margin = new Padding(0, Ui.S(4), 0, 0); Choices(); part.DropDownWidth = Math.Max(part.Width, part.Items.Cast<object>().Max(x => TextRenderer.MeasureText(x.ToString(), part.Font).Width) + Ui.S(30));
            var top = Strip(Word(L.T("Search for a game")), box, which, Word(L.T("Compare with")), part); body.Controls.Add(top); body.Controls.SetChildIndex(top, 1);
            Ui.Col(grid, "Game", 36); Ui.Col(grid, "This PC now", 20); then = Ui.Col(grid, "With the new part", 22); Ui.Tip(Ui.Col(grid, "What holds it back", 22), "The part that's weaker than what the maker recommends, or than the minimum when the game is below it.");
            var hold = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Panel, AutoScroll = true, Margin = new Padding(0, Ui.S(8), 0, 0), Padding = new Padding(Ui.S(12), Ui.S(8), Ui.S(8), Ui.S(8)) }; Ui.DarkScroll(hold);
            detail = new Label { UseMnemonic = false, AutoSize = true, Font = Theme.Base, ForeColor = Theme.Text, BackColor = Theme.Panel, Location = new Point(Ui.S(12), Ui.S(8)) }; hold.Controls.Add(detail); hold.Resize += (s, e) => detail.MaximumSize = new Size(Math.Max(Ui.S(200), hold.ClientSize.Width - Ui.S(24) - SystemInformation.VerticalScrollBarWidth), 0);
            body.Controls.Add(hold); body.RowStyles.Clear(); body.RowCount = body.Controls.Count;
            for (int i = 0; i < body.Controls.Count; i++) { var c = body.Controls[i]; body.SetCellPosition(c, new TableLayoutPanelCellPosition(0, i)); body.RowStyles.Add(c == grid ? new RowStyle(SizeType.Percent, 100) : c == hold ? new RowStyle(SizeType.Absolute, Ui.S(164)) : new RowStyle(SizeType.AutoSize)); }
            ask = Ui.Btn("Ask Steam", async (s, e) => await AskSteam()); Ui.TipOn(ask, L.T("Looks the game up in Steam's shop, for games that aren't in the list. Steam sees the game's name, and nothing about this PC. The answer stays on this PC.")); foot.Controls.Add(ask); ask.Visible = false;
            box.TextChanged += (s, e) => Fill(); which.SelectedIndexChanged += (s, e) => { if (!filling) Fill(); }; part.SelectedIndexChanged += (s, e) => { if (!filling) Fill(); }; grid.SelectionChanged += (s, e) => { if (!filling) Details(); };
            if (start) Shown += async (s, e) => { box.Focus(); await Load(Settings.CheckUpdates); };
        }

        static void Fit(ComboBox c) { c.Width = Math.Max(c.Width, c.Items.Cast<object>().Max(x => TextRenderer.MeasureText(x.ToString(), c.Font).Width) + Ui.S(30)); if (c.Items.Count > 0 && c.SelectedIndex < 0) c.SelectedIndex = 0; }

        void Choices()
        {
            var l = new List<Choice> { new Choice { Text = L.T("Nothing, only this PC") } }; int pick = 0; string[] keys = { "graphics", "processor", "memory", "board" };
            var shop = Shop.Load().Where(x => x.On).SelectMany(x => Ad.Read(x.Text, p).Take(1)).Where(x => keys.Contains(x.Key)).ToList(); if (shop.Count > 0) { l.Add(new Choice { Text = L.T("My shopping list"), Name = L.T("My shopping list"), With = shop }); pick = 1; }
            var all = a.All();
            foreach (var k in keys)
            {
                var u = all.FirstOrDefault(x => x.Key == k); if (u == null) continue; bool first = true;
                foreach (var o in u.Offers.Where(x => x.FitSev != Sev.Bad && x.Buy != null))
                {
                    var got = o.Buy.SelectMany(b => Ad.Read(b, p).Take(1)).Where(x => keys.Contains(x.Key)).ToList(); if (got.Count == 0) continue;
                    var c = got.FirstOrDefault(x => x.Card != null); var h = got.FirstOrDefault(x => x.Chip != null); l.Add(new Choice { Text = o.Title, With = got, Name = c != null ? c.Card.Name : h != null ? h.Chip.Name : k == "memory" ? L.F("{0} GB of memory", Math.Round(a.PowerFor(got).Ram)) : o.Title }); if (first && (want == k || want == null && pick == 0 && k == "graphics" && (u.Worth == Worth.Best || u.Worth == Worth.Good))) pick = l.Count - 1; first = false;
                }
            }
            part.Items.AddRange(l.Cast<object>().ToArray()); part.SelectedIndex = pick;
        }

        internal new async Task Load(bool online)
        {
            Tell(Sev.Info, L.T("Looking for games…")); bar.Style = ProgressBarStyle.Marquee; bar.Visible = true; busy = true;
            var t = Task.Run(() => { try { return Mine(); } catch (Exception ex) { Util.Log("Games: " + ex.Message); return new List<Game>(); } }); var g = Task.Run(() => GameList.Newest(p, online)); var s = Task.Run(Secured);
            mine = await t; games = await g; secure = await s; if (closing || IsDisposed) return;
            bar.Visible = false; busy = false; filling = true; if (!mine.Any()) which.SelectedIndex = 1; filling = false; Fill();
        }

        internal void Fill()
        {
            if (games == null) return;
            var c = (Choice)part.SelectedItem; with = c.With == null ? null : a.PowerFor(c.With); string words = box.Text.Trim(); List<Row> l;
            var own = mine.GroupBy(m => GameList.Key(m.Name)).Select(q => q.First()).Select(m => new Row { Name = m.Name, SteamId = m.Launcher == "Steam" ? m.Id : null, Info = games.Find(m.Name, m.Launcher == "Steam" ? m.Id : null) }).ToList();
            if (words.Length > 0) { l = games.Search(words).Select(g => new Row { Name = g.Name, Info = g }).ToList(); string k = GameList.Key(words); if (k.Length > 0) l.AddRange(own.Where(r => r.Info == null && GameList.Key(r.Name).Contains(k))); }
            else l = which.SelectedIndex == 0 ? own : games.Games.Select(g => new Row { Name = g.Name, Info = g }).ToList();
            foreach (var r in l) { r.Now = WillItRun.Judge(r.Info, now); r.Then = with == null ? null : WillItRun.Judge(r.Info, with); }
            var keep = Picked<Row>(); filling = true; grid.Rows.Clear(); then.Visible = with != null; then.HeaderText = c.With == null ? "" : L.F("With: {0}", c.Name);
            foreach (var r in l.OrderBy(x => x.Info == null).ThenBy(x => Regex.Replace(x.Name, "^The ", ""), StringComparer.CurrentCultureIgnoreCase))
            {
                int i = grid.Rows.Add(r.Name, r.Info == null ? L.T("Not in the list") : WillItRun.Name(r.Now), r.Then == null || r.Info == null ? "" : WillItRun.Name(r.Then), string.Join(", ", r.Now.Short.Select(x => L.T(x)))); var row = grid.Rows[i]; row.Tag = r;
                Tint(row.Cells[1], WillItRun.Shade(r.Now.Level)); if (r.Then != null) Tint(row.Cells[2], WillItRun.Shade(r.Then.Level));
                if (keep != null && keep.Name == r.Name) row.Selected = true;
            }
            if (grid.SelectedRows.Count == 0 && grid.Rows.Count > 0) grid.Rows[0].Selected = true; filling = false;
            Ui.Empty(grid, words.Length > 0 ? "Not in the list. Press “Ask Steam” to look it up in Steam's shop." : "No games were found on this PC. Type the name of one, or pick “All games in the list”.", false);
            var known = l.Where(r => r.Info != null).ToList(); int other = l.Count - known.Count;
            Tell(Sev.Info, known.Count == 0 ? (words.Length > 0 ? L.F("“{0}” isn't in the list.", words) : "") : L.F("Of {0}: {1}.", Util.Plural(known.Count, "game", "games"), WillItRun.Count(known.Select(r => r.Now))) + (with == null ? "" : " " + L.F("With {0}: {1}.", c.Name, WillItRun.Count(known.Select(r => r.Then)))));
            var todo = Todo(); ask.Visible = todo.Count > 0 || words.Length > 1 && l.Count == 0; ask.Text = todo.Count > 0 ? L.F(todo.Count == 1 ? "Ask Steam about 1 more game" : "Ask Steam about {0} more games", todo.Count) : L.T("Ask Steam");
            Details();
        }

        static void Tint(DataGridViewCell c, Color s) { c.Style.ForeColor = c.Style.SelectionForeColor = s; }
        static readonly HashSet<string> silent = new HashSet<string>();   // asked before, without an answer that helps
        List<Row> Todo() { return grid.Rows.Cast<DataGridViewRow>().Select(r => (Row)r.Tag).Where(r => r.Info == null && !silent.Contains(GameList.Key(r.Name))).Take(40).ToList(); }

        void Details()
        {
            var r = Picked<Row>(); if (r == null) { detail.Text = ""; return; } var g = r.Info;
            if (g == null) { detail.Text = r.Name + "\n" + L.T(silent.Contains(GameList.Key(r.Name)) ? "Steam doesn't have it either, or its page doesn't name parts that can be compared. The game's own website says what it needs." : "This game isn't in the list. Press “Ask Steam” to look it up in Steam's shop."); return; }
            var s = new List<string>();
            if (g.Min != null) s.Add(L.F(g.Rec == null ? "It asks for: {0}." : "At least: {0}.", g.Min.Say())); if (g.Rec != null) s.Add(L.F(g.Rec.Lines > 1080 ? "Recommended, for a sharper screen than full HD: {0}." : "Recommended: {0}.", g.Rec.Say())); s.Add(L.F("This PC: {0}.", now.Say()));
            string why = Because(r.Now, L.T("This PC now")); if (why != null) s.Add(why); if (r.Then != null) { why = Because(r.Then, L.F("With {0}", ((Choice)part.SelectedItem).Name)); if (why != null) s.Add(why); }
            if (g.Rec != null && now.Screen > 1.2) s.Add(L.T("Your screen has more points than full HD, so the graphics card has to do more. That's counted in."));
            if (g.Rays && !now.Rays && now.CardKnown) s.Add(L.T("It only starts on a graphics card that can do ray tracing."));
            if (g.Ssd && a.HasSsd == false) s.Add(L.T("It has to be on an SSD, and this PC has none."));
            if (g.Secure && secure != true) s.Add(L.T("It needs Secure Boot turned on in the BIOS, and that's off here or this PC doesn't have it. “Will this game start here?” in All tools says how to turn it on."));
            if (g.Gb > 0) { long room = Room(); bool there = mine.Any(m => games.Find(m.Name, m.Launcher == "Steam" ? m.Id : null) == g); s.Add(there || room >= (long)g.Gb << 30 ? L.F("It takes about {0} GB.", g.Gb) : L.F("It takes about {0} GB, and the most free space on one drive here is {1}.", g.Gb, Util.Size(room))); }
            detail.Text = string.Join("\n", s);
        }

        static string Because(GameVerdict v, string what)
        {
            if (v.Level == Plays.Unknown) return L.F("{0}: the graphics card isn't in the parts list, so it can't be compared.", what);
            if (v.Short.Count == 0) return L.F(v.Only ? "{0}: it has what the maker asks for." : "{0}: it has what the maker recommends.", what);
            string parts = string.Join(", ", v.Short.Select(x => L.T(x))); return L.F(v.Level == Plays.Below ? "{0}: below the minimum ({1}). It may not start, or run badly." : "{0}: between the minimum and what's recommended ({1}). Lower the settings in the game.", what, parts);
        }

        // Only when the button is pressed: the game's name goes to Steam's shop, nothing about the PC.
        internal async Task AskSteam()
        {
            if (busy || games == null) return; string words = box.Text.Trim(); var todo = Todo(); if (todo.Count == 0 && words.Length > 1) todo.Add(new Row { Name = words }); if (todo.Count == 0) return;
            busy = true; ask.Enabled = false; bar.Style = ProgressBarStyle.Continuous; bar.Maximum = todo.Count; bar.Value = 0; bar.Visible = true; int got = 0, failed = 0; string last = null;
            foreach (var r in todo)
            {
                Tell(Sev.Info, L.F("Asking Steam about {0}…", r.Name)); GameInfo g = null; bool answered = true;
                await Task.Run(() => { try { int id; if (r.SteamId == null || !int.TryParse(r.SteamId, NumberStyles.None, CultureInfo.InvariantCulture, out id)) { id = GameList.FindId(r.Name); if (id > 0) Thread.Sleep(Pause); } if (id > 0) g = games.Ask(id, p); } catch (Exception ex) { answered = false; Util.Log("Steam's shop: " + ex.Message); } });
                if (closing || IsDisposed) return; bar.Value++;
                if (g != null) { got++; last = g.Name; if (g != games.Find(r.Name, r.SteamId) && GameList.Key(r.Name).Length > 0 && r.Name != words) games.Alias(r.Name, g); } else if (answered) silent.Add(GameList.Key(r.Name)); else { failed++; if (failed == 2) break; }
                if (r != todo[todo.Count - 1]) await Task.Delay(Pause); if (closing || IsDisposed) return;
            }
            busy = false; ask.Enabled = true; bar.Visible = false;
            if (words.Length > 0 && last != null && games.Search(words).Count == 0) box.Text = last; else Fill();
            if (failed > 0) Tell(Sev.Warn, L.T("Steam didn't answer. Is the internet working?")); else if (got == 0) Tell(Sev.Info, L.T("Steam has nothing about it that can be compared."));
        }

        internal TextBox Box { get { return box; } } internal ComboBox Part { get { return part; } } internal ComboBox Which { get { return which; } } internal Button Ask { get { return ask; } } internal string Text2 { get { return detail.Text; } } internal string With { get { return then.HeaderText; } }
    }
}
