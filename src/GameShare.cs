using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PCTuner
{
    // "Share my game settings": the graphics settings of one game as a text a friend can read, with a line at its end this program can
    // read. It fits into a chat message. What comes in is somebody else's text: only steps the game's own menu has are taken from it.
    class SharedSet
    {
        public string Game = "", Form = "", Card = "", Screen = "", Set = "";   // Set: the way BestSet keeps one, "pc;name=step;…"
        const string Mark = "[cantos-game:"; static readonly Regex Line = new Regex(@"\[cantos-game:([A-Za-z0-9+/=\s]{16,6000})\]"), One = new Regex(@"^[A-Za-z][\w.]{0,48}=-?\d{1,4}(\.\d{1,2})?$|^PreferredFeatureLevel=(es31|sm5|sm6)$");

        internal static string FormOf(GameFile f) { return f.Form != null ? f.Form.Id : f.Fort ? "fort" : "ue"; }
        static string Word(string s, int most) { s = Regex.Replace(s ?? "", @"[\p{C}\s]+", " ").Trim(); return s.Length > most ? s.Substring(0, most) : s; }
        static string Key(string s) { return Regex.Replace((s ?? "").ToLowerInvariant(), @"[^\p{L}\p{N}]", ""); }

        internal static SharedSet Of(string game, GameFile f, string card, string screen) { return new SharedSet { Game = Word(game, 80), Form = FormOf(f), Card = Word(card, 60), Screen = Word(screen, 40), Set = "friend;" + string.Join(";", BestSet.Said(f).Select(k => k.Key + "=" + k.Value)) }; }

        public string Text()
        {
            var b = new StringBuilder(L.F("My settings in {0}", Game)); string pc = string.Join(" · ", new[] { Card, Screen }.Where(x => x.Length > 0)); if (pc.Length > 0) b.Append(" (" + pc + ")"); b.Append("\r\n\r\n");
            foreach (var x in Set.Split(';').Skip(1).Select(x => x.Split(new[] { '=' }, 2)).Where(x => x.Length == 2)) b.Append(BestSet.SaidName(x[0]) + ": " + BestSet.SaidValue(x[0], x[1]) + "\r\n");
            b.Append("\r\n" + L.T("To use them: copy this whole message, then in Cantos PC Tuner: All tools → Share my game settings → Paste a friend's.") + "\r\n"); return b.Append(Mark + Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Join("\n", "1", Game, Form, Card, Screen, Set))) + "]").ToString();
        }

        // null: there are no settings in this text. Chats break long lines and may put spaces in: those don't matter.
        public static SharedSet Read(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > 200000) return null; var m = Line.Match(text); if (!m.Success) return null; string s; try { s = new UTF8Encoding(false, true).GetString(Convert.FromBase64String(Regex.Replace(m.Groups[1].Value, @"\s", ""))); } catch (FormatException) { return null; } catch (ArgumentException) { return null; }
            var p = s.Split('\n'); if (p.Length != 6 || p[0] != "1") return null; var r = new SharedSet { Game = Word(p[1], 80), Form = Word(p[2], 10), Card = Word(p[3], 60), Screen = Word(p[4], 40) }; var set = p[5].Split(';').Skip(1).Where(x => One.IsMatch(x)).Take(60).ToList(); r.Set = "friend;" + string.Join(";", set); return r.Game.Length == 0 || set.Count == 0 ? null : r;
        }

        // Whether it's for this game: those with a form of their own by that, the others by their name.
        internal bool For(string game, GameFile f) { return Form == FormOf(f) && (Form != "ue" || Key(Game) == Key(game)); }
    }

    class GameShareDialog : ListDialog
    {
        internal class Mine { public Game Game; public GameFile File; public override string ToString() { return Game.Name; } }
        readonly ComboBox games; readonly Button copy, save, paste, open, use; readonly DataGridViewCheckBoxColumn tick; readonly string first; internal SharedSet Theirs; internal List<BestChange> Changes = new List<BestChange>(); internal string Card = "", Screen = "";
        internal static Func<List<Game>> List_ = () => Games.List(); internal static Func<string> Clip = () => { try { return Clipboard.ContainsText() ? Clipboard.GetText() : ""; } catch (System.Runtime.InteropServices.ExternalException) { return ""; } }; internal static Func<string, bool> Put = s => { try { Clipboard.SetText(s); return true; } catch (System.Runtime.InteropServices.ExternalException) { return false; } };
        internal static Func<IWin32Window, string> Pick = o => { using (var d = new OpenFileDialog { CheckFileExists = true, Title = L.T("Open the file they sent"), Filter = L.T("Text") + "|*.txt" }) return d.ShowDialog(o) == DialogResult.OK ? d.FileName : null; };
        internal static Func<IWin32Window, string, string> Where = (o, name) => { using (var d = new SaveFileDialog { FileName = name, Filter = L.T("Text") + "|*.txt", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Title = L.T("Where should the file go?") }) return d.ShowDialog(o) == DialogResult.OK ? d.FileName : null; };
        public static void Open(IWin32Window owner) { Open(owner, null); }
        public static void Open(IWin32Window owner, string game) { using (var d = new GameShareDialog(game)) d.ShowDialog(owner); }

        internal GameShareDialog(string game = null) : this(game, Ui.Combo(300), Ui.Btn("Copy for a friend", null, true), Ui.Btn("Save as a file…", null)) { }
        GameShareDialog(string game, ComboBox games, Button copy, Button save) : base("Share my game settings", 900, 620, "Send a friend how you've set a game, or use theirs. It works with the games whose settings can be set here: Fortnite and others made with the Unreal Engine, Call of Duty, League of Legends, Halo Infinite and Rocket League.",
            "Only the graphics settings are shared, nothing about your account. Before anything changes, a copy of the game's file is kept: History puts it back.", Strip(Word("Game"), games, copy, save))
        {
            first = game; this.games = games; this.copy = copy; this.save = save; games.Margin = new Padding(0, Ui.S(4), Ui.S(12), 0); games.AccessibleName = L.T("Game"); tick = Ui.CheckCol(grid); Ui.Col(grid, "Setting", 24); Ui.Col(grid, "Yours", 16); Ui.Col(grid, "Your friend's", 16); Ui.Col(grid, "What it does", 44); Ui.Wrap(grid, 1, 4);
            use = Ui.Btn("Use the ticked ones", (s, e) => Use(), true); paste = Ui.Btn("Paste a friend's", (s, e) => Take(Clip())); open = Ui.Btn("Open a friend's file…", (s, e) => { string at = Pick(this); if (at != null) TakeFile(at); }); foreach (var b in new[] { use, paste, open }) foot.Controls.Add(b);
            copy.Click += (s, e) => { var m = Now; if (m != null) { bool ok = Put(Of(m).Text()); Tell(ok ? Sev.Good : Sev.Warn, L.T(ok ? "Copied. Paste it into a message to your friend (Ctrl+V)." : "Another program holds the clipboard. Try again.")); } };
            save.Click += (s, e) => { var m = Now; if (m == null) return; string at = Where(this, L.F("My settings in {0}", Regex.Replace(m.Game.Name, @"[\\/:*?""<>|]", "")) + ".txt"); if (at == null) return; try { File.WriteAllText(at, Of(m).Text(), new UTF8Encoding(true)); Tell(Sev.Good, L.F("Saved: {0}", Path.GetFileName(at))); } catch (Exception ex) { Tell(Sev.Bad, L.F("That didn't work: {0}", ex.Message)); } };
            games.SelectedIndexChanged += (s, e) => Show_(); Enable(); Shown += async (s, e) => await Fill();
        }
        internal Mine Now { get { return games.SelectedItem as Mine; } } internal ComboBox Games_ { get { return games; } }
        SharedSet Of(Mine m) { return SharedSet.Of(m.Game.Name, m.File, Card, Screen); }
        void Enable() { copy.Enabled = save.Enabled = Now != null; use.Enabled = Changes.Count > 0; paste.Enabled = open.Enabled = games.Items.Count > 0; }

        internal async System.Threading.Tasks.Task Fill()
        {
            Tell(Sev.Info, L.T("Looking for games…")); var l = new List<Mine>(); await System.Threading.Tasks.Task.Run(() =>
            {
                try { foreach (var g in List_()) { string at = GameFile.Find(g.Folder); var f = at == null ? null : GameFile.Read(at); if (f != null && !l.Any(x => x.File.Path == f.Path)) l.Add(new Mine { Game = g, File = f }); } var s = ThisPc.ScreensNow().OrderByDescending(x => x.Main).FirstOrDefault(); if (s != null) Screen = s.W + " × " + s.H + ", " + s.Hz + " Hz"; Card = TechCard.Of(GameTech.Cards()).Name ?? ""; } catch (Exception ex) { Util.Log("Share settings: " + ex.Message); }
            });
            if (closing || IsDisposed) return; foreach (var m in l.OrderBy(m => m.Game.Name, StringComparer.CurrentCultureIgnoreCase)) games.Items.Add(m); int i = games.Items.Cast<Mine>().ToList().FindIndex(m => m.Game.Name == first); if (games.Items.Count > 0) games.SelectedIndex = Math.Max(0, i); if (first != null && i < 0 && l.Count > 0) { Tell(Sev.Info, L.F("The settings of {0} can't be read here, so they can't be shared.", first)); return; }
            if (l.Count == 0) { Ui.Empty(grid, "None of your games keeps its settings in a way that can be read here."); Tell(Sev.Info, ""); } Enable();
        }

        // Without a friend's: what's set now. With one: the differences, ticked.
        void Show_()
        {
            var m = Now; Changes.Clear(); grid.Rows.Clear(); if (m == null) { Enable(); return; } m.File = GameFile.Read(m.File.Path) ?? m.File; bool two = Theirs != null && Theirs.For(m.Game.Name, m.File); tick.Visible = grid.Columns[3].Visible = two;
            if (!two) { foreach (var x in BestSet.Now(m.File)) { int i = grid.Rows.Add(false, L.T(x.Name), x.Value, "", L.T(x.Why)); grid.Rows[i].Tag = null; } Tell(Sev.Info, L.T("This is how it's set now.")); Enable(); return; }
            Changes = BestSet.Again(m.File, Theirs.Set); foreach (var c in Changes) { int i = grid.Rows.Add(true, L.T(c.Name), c.From, c.To, L.T(c.Why)); grid.Rows[i].Tag = c; }
            string card = Theirs.Card.Length > 0 && Card.Length > 0 && Theirs.Card != Card ? " " + L.F("They have a {0}, you have a {1}: if it isn't smooth afterwards, use Best settings or undo it in History.", Theirs.Card, Card) : ""; Tell(Changes.Count == 0 ? Sev.Good : Sev.Info, Changes.Count == 0 ? L.T("You have the same settings already.") : L.F("{0} different.", Util.Plural(Changes.Count, "setting is", "settings are")) + card); Enable();
        }

        internal void TakeFile(string path) { string s = null; try { if (new FileInfo(path).Length < 200000) s = File.ReadAllText(path); } catch (Exception ex) { Util.Log("Share settings: " + ex.Message); } Take(s); }
        internal void Take(string text)
        {
            var t = SharedSet.Read(text); if (t == null) { Tell(Sev.Warn, L.T("There are no settings in it. Copy your friend's whole message, down to its last line, and try again.")); return; }
            var m = games.Items.Cast<Mine>().OrderByDescending(x => x == Now).FirstOrDefault(x => t.For(x.Game.Name, x.File)); if (m == null) { Tell(Sev.Warn, L.F("These are for {0}. That game isn't on this PC, or was never started here.", t.Game)); return; } Theirs = t; if (m != Now) games.SelectedItem = m; else Show_();
        }

        internal void Use()
        {
            var m = Now; if (m == null) return; var l = Ui.Checked<BestChange>(grid, 0); if (l.Count == 0) { Tell(Sev.Info, L.T("Nothing is ticked.")); return; } string err = BestSet.Apply(m.File.Path, m.Game.Folder, m.Game.Name, l); if (err != null) { Tell(Sev.Warn, err); return; }
            Show_(); Tell(Sev.Good, L.F("Done: {0}. Start the game to see it. History can undo it.", Util.Plural(l.Count, "setting changed", "settings changed")));
        }
        internal Button UseButton { get { return use; } }
    }
}
