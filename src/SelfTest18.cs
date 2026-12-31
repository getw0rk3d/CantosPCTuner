using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // The checks for the second half of 3.3: rows picked by dragging, columns by need, tidy tabs, a screen set to its best, and
    // the hints about HDR and the network. No screen is switched and no setting is changed: everything goes to stand-ins.
    static partial class SelfTest
    {
        // The main window is really shown here: as a test, so that no welcome or news waits for a click and no window size is saved.
        static void FifthG() { bool was = Program.Testing; Program.Testing = true; try { Fifth((p, pcs) => { ListChecks33(); PickChecks33(); TabChecks33(); ScreenBestChecks(); HintChecks33(); SeveralChecks33(); WindowChecks33b(p, pcs); }); } finally { Program.Testing = was; } }

        [DllImport("user32.dll", EntryPoint = "SendMessageW")] static extern IntPtr Send18(IntPtr h, int m, IntPtr w, IntPtr l);
        // The mouse as Windows reports it: pressed at the first point, moved over the others, let go at the last.
        static void Drag18(Control c, params Point[] at)
        {
            Func<Point, IntPtr> pt = p => (IntPtr)((p.Y << 16) | (p.X & 0xFFFF)); Send18(c.Handle, 0x201, (IntPtr)1, pt(at[0]));
            foreach (var p in at.Skip(1)) Send18(c.Handle, 0x200, (IntPtr)1, pt(p)); Send18(c.Handle, 0x202, IntPtr.Zero, pt(at[at.Length - 1])); Application.DoEvents();
        }

        static WordGrid List18(Form f, bool boxes, int rows, params string[] titles)
        {
            var g = (WordGrid)Ui.Grid(); g.Dock = DockStyle.Fill; if (boxes) g.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "", Width = Ui.S(34), AutoSizeMode = DataGridViewAutoSizeColumnMode.None });
            foreach (var t in titles) Ui.Col(g, t, 30); if (boxes) { g.ReadOnly = false; foreach (var c in g.Columns.OfType<DataGridViewTextBoxColumn>()) c.ReadOnly = true; } f.Controls.Add(g);
            for (int i = 0; i < rows; i++) g.Rows.Add((boxes ? new object[] { false } : new object[0]).Concat(titles.Select(t => (object)(t + " " + (i + 1)))).ToArray()); return g;
        }

        static void ListChecks33()
        {
            var bad = new List<string>(); Action<string, bool> must = (n, ok) => { if (!ok) bad.Add(n); };
            using (var f = new Form { ClientSize = new Size(Ui.S(640), Ui.S(300)) })
            {
                var g = List18(f, false, 3, "Name", "What it does", "Where it's from"); g.Rows[1].Cells[1].Value = "Keeps the Zqxw drivers up to date, looks for new ones once a day and says so by the clock when there's something to do"; g.Rows[2].Cells[2].Value = @"C:\Program Files\Zqxw Industries International\Updater Service Component\bin\x64\updater.exe";
                Off(f); Finish(Task.Delay(80)); must("every word is in sight: " + string.Join("; ", CutCells(g)), CutCells(g).Count == 0); must("the row got higher", g.Rows[1].Height > g.Rows[0].Height + 8); must("the longest text gets the most room", g.Columns[1].Width > g.Columns[0].Width);
                f.ClientSize = new Size(Ui.S(400), Ui.S(300)); Finish(Task.Delay(80)); must("also when it's narrow: " + string.Join("; ", CutCells(g)), CutCells(g).Count == 0);
                g.Spare("Where it's from"); f.ClientSize = new Size(Ui.S(230), Ui.S(300)); Finish(Task.Delay(80)); must("a spare column leaves", !g.Columns[2].Visible && WordGrid.Shows(g.Columns[2])); must("copied all the same", Has18(() => { g.ClearSelection(); g.Rows[2].Selected = true; return g.Rows_(); }, "updater.exe"));
                f.ClientSize = new Size(Ui.S(900), Ui.S(300)); Finish(Task.Delay(80)); must("and comes back", g.Columns[2].Visible); f.Close();
            }
            string path = @"C:\Users\Somebody\AppData\Local\Zqxw\Component"; must("a long path breaks after its slashes", Words.Fit(path, Theme.Base, Ui.S(150)).Split('\n').Where((x, i) => i > 0).All(x => x.Length > 0) && Words.Fit(path, Theme.Base, Ui.S(150)).Split('\n')[0].EndsWith("\\") && Words.Fit(path, Theme.Base, Ui.S(150)).Replace("\n", "") == path && Words.Fit("short", Theme.Base, Ui.S(150)) == "short");
            Check("247. Lists: every column gets the room its words need, and what doesn't fit goes on in the next line" + (bad.Count == 0 ? "" : ": " + string.Join(" | ", bad)), bad.Count == 0);
        }
        static bool Has18(Func<string> s, string part) { return (s() ?? "").Contains(part); }

        static void PickChecks33()
        {
            var bad = new List<string>(); Action<string, bool> must = (n, ok) => { if (!ok) bad.Add(n); };
            using (var f = new Form { ClientSize = new Size(Ui.S(640), Ui.S(500)) })
            {
                var g = List18(f, true, 8, "Name", "What"); Off(f); Finish(Task.Delay(80)); Func<int, int, Point> mid = (r, c) => { var x = g.GetCellDisplayRectangle(c, r, false); return new Point(x.X + x.Width / 2, x.Y + x.Height / 2); };
                Func<string> picked = () => string.Join(",", g.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Index).OrderBy(i => i)), ticked = () => string.Join(",", g.Rows.Cast<DataGridViewRow>().Where(r => true.Equals(r.Cells[0].Value)).Select(r => r.Index)); Action none = () => { foreach (DataGridViewRow r in g.Rows) r.Cells[0].Value = false; g.ClearSelection(); };
                none(); Drag18(g, mid(1, 1), mid(2, 1), mid(3, 1), mid(4, 1)); must("dragged over four rows: " + picked(), picked() == "1,2,3,4" && ticked() == "");
                none(); Drag18(g, mid(2, 0), mid(3, 0), mid(5, 0)); must("dragged over the boxes: " + ticked(), ticked() == "2,3,4,5"); Drag18(g, mid(3, 0), mid(4, 0)); must("dragged over ticked ones: " + ticked(), ticked() == "2,5");
                none(); Drag18(g, mid(2, 0), mid(5, 0), mid(3, 0)); must("back again: " + ticked(), ticked() == "2,3");
                none(); Drag18(g, mid(1, 0)); must("one click, one tick: " + ticked(), ticked() == "1"); none(); foreach (int i in new[] { 0, 3, 6 }) g.Rows[i].Selected = true; Drag18(g, mid(3, 0)); must("one box of three picked rows: " + ticked() + " / " + picked(), ticked() == "0,3,6" && picked() == "0,3,6");
                must("a tick taken off all of them", g.TickPicked(false) == 3 && ticked() == ""); int under = g.GetRowDisplayRectangle(7, true).Bottom; none(); Drag18(g, new Point(Ui.S(200), under + Ui.S(40)), new Point(Ui.S(200), under + 5), mid(6, 1), mid(5, 1)); must("dragged up from the empty space: " + picked(), picked() == "5,6,7");
                using (var m = new ContextMenuStrip()) { g.More(m); must("the menu for three rows: " + string.Join(", ", m.Items.Cast<ToolStripItem>().Select(i => i.Text)), m.Items.Cast<ToolStripItem>().Any(i => i.Text == L.F("Tick the {0} selected", 3)) && m.Items.Cast<ToolStripItem>().Any(i => i.Text == L.F("Copy the {0} selected rows", 3))); }
                must("copied as three lines", g.Rows_().Split('\n').Length == 3 && g.Rows_().Contains("Name 6")); f.Close();
            }
            Check("248. Picking by dragging: rows, tick boxes, up from the empty space, and one click for all the picked rows" + (bad.Count == 0 ? "" : ": " + string.Join(" | ", bad)), bad.Count == 0);
        }

        static void TabChecks33()
        {
            var bad = new List<string>(); Action<string, bool> must = (n, ok) => { if (!ok) bad.Add(n); }; string was = Program.FirstPage; bool simple = Settings.Simple; Program.FirstPage = "settings"; Settings.Set("simple", null);
            try
            {
                using (var m = new MainForm { StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), ShowInTaskbar = false })
                {
                    m.Show(); m.Go("settings"); Finish(Task.Delay(300)); foreach (var size in new[] { new Size(1180, 760), new Size(900, 600) })
                    {
                        m.Size = new Size(Ui.S(size.Width), Ui.S(size.Height)); Finish(Task.Delay(120)); var pg = m.Get<SettingsPage>("settings"); var strip = Inner(pg).OfType<TabStrip>().First(); must("four tabs", strip.Buttons.Count == 4);
                        for (int i = 0; i < 4; i++) { pg.ShowTab(i); Finish(Task.Delay(120)); string at = size.Width + " " + strip.Buttons[i].Text; foreach (var x in Cut(pg)) bad.Add(at + ": " + x); }
                    }
                    must("every page of the menu is in sight: " + string.Join(", ", Inner(m).OfType<NavItem>().Where(n => n.Visible && !n.Parent.ClientRectangle.Contains(n.Bounds)).Select(n => n.Text)), Inner(m).OfType<NavItem>().Where(n => n.Visible).All(n => n.Parent.ClientRectangle.Contains(n.Bounds)));
                    var many = m.Keys.Select(k => m.Get<Page>(k)).SelectMany(x => Inner(x).OfType<DataGridView>()).ToList(); must("every list lets you pick several rows (" + many.Count + " lists)", many.Count > 12 && many.All(g => g.MultiSelect && g is WordGrid));
                    var find = new Finder(m); foreach (string word in new[] { "Device Manager", "System Information", "Clear its shader cache" }) must("found inside a “More” button: " + word, find.Search(L.T(word)).Any(s => s.Text == L.T(word))); m.Close();
                }
            }
            finally { Program.FirstPage = was; Settings.Simple = simple; }
            Check("249. Tidy pages: the settings on four tabs, nothing cut off or covered, all lists allow several rows, and “More” menus are searched too" + (bad.Count == 0 ? "" : ": " + string.Join(" | ", bad.Take(12))), bad.Count == 0);
        }

        static ScreenNow Screen18(Action<ScreenNow> set = null)
        {
            var s = new ScreenNow { Name = "Zqxw", Device = @"\\.\DISPLAY9", Main = true, Chip = "NVIDIA GeForce RTX 4070", W = 2560, H = 1440, Hz = 165, BestW = 2560, BestH = 1440, BestHz = 165, Says = 165, Low = 48, Link = 10, Inches = 27, Scale = 100, HdrCan = true, HdrOn = false, Nits = 300 }; if (set != null) set(s); return s;
        }

        static void ScreenBestChecks()
        {
            var bad = new List<string>(); Action<string, bool> must = (n, ok) => { if (!ok) bad.Add(n); }; var modes = new List<int[]> { new[] { 1920, 1080, 60 }, new[] { 1920, 1080, 144 }, new[] { 2560, 1440, 60 }, new[] { 2560, 1440, 165 }, new[] { 3840, 2160, 60 } };
            Func<ScreenNow, bool?, string> plan = (s, vrr) => string.Join(",", ScreenBest.Plan(s, modes, vrr).Select(x => x.Key + (x.On ? "" : "?")));
            must("at its best already", plan(Screen18(), true) == ""); must("60 Hz: " + plan(Screen18(s => s.Hz = 60), true), plan(Screen18(s => s.Hz = 60), true) == "rate"); must("not sharp, slow and HDR on", plan(Screen18(s => { s.W = 1920; s.H = 1080; s.Hz = 60; s.BestHz = 144; s.HdrOn = true; }), null) == "size,rate,vrr,hdr");
            must("sharper but slower isn't ticked", plan(Screen18(s => { s.W = 1920; s.H = 1080; s.Hz = s.BestHz = 144; s.BestW = 3840; s.BestH = 2160; }), true) == "size?"); must("HDR stays where it's worth it", plan(Screen18(s => { s.HdrOn = true; s.Nits = 1000; }), true) == ""); must("a screen that can't follow a game", plan(Screen18(s => { s.Low = 0; }), false) == "" && !plan(Screen18(s => { s.Says = 75; s.Hz = s.BestHz = 60; }), false).Contains("vrr"));
            must("a wireless screen is left alone", plan(Screen18(s => { s.Hz = 30; s.Link = 17; }), false) == "");
            must("is HDR worth it", ScreenBest.HdrWorth(Screen18()) == ScreenBest.Worth.No && ScreenBest.HdrWorth(Screen18(s => s.Nits = 450)) == ScreenBest.Worth.Little && ScreenBest.HdrWorth(Screen18(s => s.Nits = 1015)) == ScreenBest.Worth.Yes && ScreenBest.HdrWorth(Screen18(s => { s.Nits = 250; s.Name = "Odyssey OLED G6"; })) == ScreenBest.Worth.Yes && ScreenBest.HdrWorth(Screen18(s => s.Nits = 0)) == ScreenBest.Worth.Unknown);
            var e = new byte[256]; e[1] = 0xFF; e[54 + 3] = 0xFD; e[54 + 5] = 48; e[54 + 6] = 165; e[128] = 2; e[130] = 16; e[132] = 0x41; e[134] = 0xE5; e[135] = 6; e[136] = 5; e[137] = 1; e[138] = 96; var ed = new ScreenNow(); ScreenCheck.Edid(e, ed); must("what the screen says about itself: " + ed.Nits + ", " + ed.Low, Math.Abs(ed.Nits - 400) < 1 && ed.Low == 48 && ed.Says == 165); e[130] = 127; e[132] = 0; ScreenCheck.Edid(e, new ScreenNow());
            must("the buttons on the screen", ScreenBest.ByHand(Screen18(), new List<string> { "NVIDIA GeForce RTX 4070" }).Any(b => b[1].Contains("NVIDIA")) && ScreenBest.ByHand(Screen18(s => s.Inches = 55), new List<string>()).Count > 5 && ScreenBest.ByHand(Screen18(s => s.Says = 60), new List<string>()).Count < ScreenBest.ByHand(Screen18(), new List<string>()).Count);
            must("a slow screen in “Faster PC” opens this too", Faster.Judge(new FastInput { Game = new GameInput { Screens = { new ScreenFacts { Name = "Zqxw", W = 2560, H = 1440, Hz = 60, MaxHz = 165 } } } }).Any(f => f.Link == "tool:screens"));
            must("no screen is ever switched in a test", ScreenBest.Put(@"\\.\DISPLAY9", 800, 600, 60, false) == -99 && !ScreenBest.Hdr(false, @"\\.\DISPLAY9"));

            // The window: a yes keeps it, no answer takes it back, and History undoes it.
            var m = ScreenBest.Modes; var put = ScreenBest.Put; var back = ScreenBest.Back; var hdr = ScreenBest.Hdr; var sure = ScreenBest.Sure; int wait = ScreenBest.Wait; string dx = Gaming.DxRoot; var log = new List<string>(); bool yes = true; int takes = 0; var now = Screen18(s => { s.Hz = 60; s.HdrOn = true; });
            string hist = History.FilePath, saved = File.Exists(hist) ? File.ReadAllText(hist) : null;
            try
            {
                Gaming.DxRoot = Key + "\\Dx" + System.Diagnostics.Process.GetCurrentProcess().Id; ScreenBest.Wait = 1; ScreenBest.Modes = d => modes; ScreenBest.Back = () => log.Add("back"); ScreenBest.Hdr = (on, d) => { log.Add("hdr " + on); now.HdrOn = on; return true; }; ScreenBest.Sure = (n, d) => { log.Add("asked"); return yes; };
                ScreenBest.Put = (d, w, h, hz, keep) => { log.Add(w + "x" + h + "@" + hz + (keep ? " kept" : " tried")); if (takes == 0 && keep) now.Hz = hz; return takes; };
                using (var d = new ScreensDialog(() => new List<ScreenNow> { now }, () => new List<string> { "NVIDIA GeForce RTX 4070" }, false))
                {
                    Off(d); Until(() => d.Plans.Count == 1, 8000); must("the ticks", d.Plans.Values.First().Count == 3 && d.Sets.Count == 1); yes = false; foreach (var s in d.Plans.Values.First().Where(s => s.Key != "rate")) s.On = false; Clicked(d, () => d.Set(d.Plans.Keys.First(), modes)); must("no answer: " + string.Join(", ", log), string.Join(",", log) == "2560x1440@165 tried,asked,back" && d.Told == L.T("The old picture is back.") && now.Hz == 60);
                    log.Clear(); takes = -2; foreach (var s in d.Plans.Values.First().Where(s => s.Key != "rate")) s.On = false; Clicked(d, () => d.Set(d.Plans.Keys.First(), modes)); must("the screen refuses: " + string.Join(", ", log), string.Join(",", log) == "2560x1440@165 tried,back" && d.Told.Contains("165")); takes = 0; yes = true; log.Clear();
                    Clicked(d, () => d.Set(d.Plans.Keys.First(), modes)); must("a yes: " + string.Join(", ", log), string.Join(",", log) == "2560x1440@165 tried,asked,2560x1440@165 kept,hdr False" && now.Hz == 165 && Gaming.Flag(Gaming.Dx, ScreenBest.VrrFlag) == true && d.Plans.Values.First().Count == 0); d.Close();
                }
                var entry = History.Load().FirstOrDefault(i => i.UndoKind == "screen"); log.Clear(); must("in History", entry != null && entry.CanUndo); if (entry != null) must("undone: " + History.Undo(entry) + string.Join(", ", log), now.Hz == 60 && now.HdrOn == true && Gaming.Flag(Gaming.Dx, ScreenBest.VrrFlag) == null);
                int secs = KeepScreenDialog.Seconds; KeepScreenDialog.Seconds = 2; try { using (var k = new KeepScreenDialog("Zqxw")) { Off(k); must("goes back by itself", Until(() => !k.Visible, 6000) && !k.Keep); } } finally { KeepScreenDialog.Seconds = secs; }
            }
            finally { ScreenBest.Modes = m; ScreenBest.Put = put; ScreenBest.Back = back; ScreenBest.Hdr = hdr; ScreenBest.Sure = sure; ScreenBest.Wait = wait; Gaming.DxRoot = dx; if (saved == null) File.Delete(hist); else File.WriteAllText(hist, saved); }
            Check("250. A screen set to its best: what would be better, a try that goes back without an answer, and undo in History" + (bad.Count == 0 ? "" : ": " + string.Join(" | ", bad)), bad.Count == 0);
        }

        static void HintChecks33()
        {
            var bad = new List<string>(); Action<string, bool> must = (n, ok) => { if (!ok) bad.Add(n); }; var kind = Phone.Kind; var adr = Phone.Address; var may = Phone.May; int port = Phone.Wanted; var read = Phone.Read; string on = Settings.Get("phoneOn"), key = Settings.Get("phoneKey"); var screens = ReadyToPlay.Screens; var hdr = ReadyToPlay.HdrNow; var sounds = ReadyToPlay.Sounds;
            try
            {
                Phone.Address = () => System.Net.IPAddress.Loopback; Phone.May = () => true; Phone.Wanted = 0; Phone.Read = () => new LiveNow(); int now = 0; Phone.Kind = h => new[] { now, 1 };
                using (var d = new PhoneDialog()) { Off(d); must("nothing while it's off", d.Hint == ""); Clicked(d, async () => { d.Show_.Checked = true; await Task.Delay(300); }); must("a public network is told: " + d.Hint, Until(() => d.Hint.Length > 0, 4000)); now = 1; Clicked(d, () => d.Net()); must("a private one isn't", d.Hint == ""); Phone.Kind = h => null; Clicked(d, () => d.Net()); must("not known", d.Hint == ""); d.Close(); }
                ReadyToPlay.Sounds = m => new List<KeyValuePair<string, string>>(); ReadyToPlay.HdrNow = () => false; ReadyToPlay.Screens = () => new List<ScreenNow> { Screen18(), Screen18(s => { s.Name = "Zqxw OLED"; s.Nits = 1000; }), Screen18(s => s.HdrCan = false) };
                using (var d = new ReadyDialog()) { Off(d); must("each screen that can do HDR: " + d.Worth, Until(() => d.Worth.Length > 0, 4000) && d.Worth.Split('\n').Length == 2 && d.Worth.Contains(L.T("Better leave HDR off on this screen")) && d.Worth.Contains(L.T("HDR is worth it on this screen"))); d.Close(); }
            }
            finally { Phone.Stop(); Phone.Kind = kind; Phone.Address = adr; Phone.May = may; Phone.Wanted = port; Phone.Read = read; Settings.Set("phoneOn", on); Settings.Set("phoneKey", key); ReadyToPlay.Screens = screens; ReadyToPlay.HdrNow = hdr; ReadyToPlay.Sounds = sounds; }
            Check("251. Hints: whether HDR is worth it on each screen, and a network that Windows treats as public" + (bad.Count == 0 ? "" : ": " + string.Join(" | ", bad)), bad.Count == 0);
        }

        // Several rows picked by dragging: one question that names them all, and only those are touched.
        static void SeveralChecks33()
        {
            var bad = new List<string>(); Action<string, bool> must = (n, ok) => { if (!ok) bad.Add(n); }; string was = Program.FirstPage, hist = History.FilePath, saved = File.Exists(hist) ? File.ReadAllText(hist) : null, dx = Gaming.DxRoot; var put = ScreenBest.Put; var asked = new List<string>(); bool yes = false; Program.FirstPage = "settings"; var order = new List<int>();
            try
            {
                Gaming.DxRoot = Key + "\\Dx" + System.Diagnostics.Process.GetCurrentProcess().Id; ScreenBest.Put = (d, w, h, hz, keep) => { order.Add(hz); return hz == 61 ? -1 : 0; }; if (File.Exists(hist)) File.Delete(hist); Page.Answers = q => { asked.Add(q); return yes; };
                for (int i = 0; i < 4; i++) { History.Add("Screen", "Zqxw " + i, "x", "screen", "mode|Z|1|1|" + (60 + i)); System.Threading.Thread.Sleep(15); } History.Add("Screen", "Zqxw plain", "x");
                using (var m = new MainForm { StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), ShowInTaskbar = false })
                {
                    m.Show(); m.Go("history"); Finish(Task.Delay(200)); var pg = m.Get<HistoryPage>("history"); var g = Inner(pg).OfType<DataGridView>().First(); Action pick = () => { g.ClearSelection(); foreach (DataGridViewRow r in g.Rows) { var h = (HistoryEntry)r.Tag; r.Selected = h.Title != "Zqxw 0"; } };
                    pick(); Clicked(m, pg.Undo); must("one question for three: " + string.Join(" / ", asked), asked.Count == 1 && asked[0].Contains("3") && asked[0].Contains("Zqxw 3") && !asked[0].Contains("Zqxw 0") && order.Count == 0); yes = true; asked.Clear(); pick(); Clicked(m, pg.Undo);
                    must("the newest first, and what didn't work is told: " + string.Join(",", order) + " / " + string.Join(" / ", asked), string.Join(",", order) == "63,62,61" && asked.Count == 2 && asked[1].Contains("Zqxw 1")); must("the others are undone", History.Load().Count(h => h.Undone) == 2); m.Close();
                }
            }
            finally { Page.Answers = null; ScreenBest.Put = put; Gaming.DxRoot = dx; Program.FirstPage = was; if (saved == null) { if (File.Exists(hist)) File.Delete(hist); } else File.WriteAllText(hist, saved); }
            Check("252. Several picked changes are undone after one question, the newest first" + (bad.Count == 0 ? "" : ": " + string.Join(" | ", bad)), bad.Count == 0);
        }

        // The windows no other check looks at in a small size.
        static void WindowChecks33b(PartList p, Dictionary<string, PcFacts> pcs)
        {
            var bad = new List<string>(); var a = new Adviser(pcs["2019"], p, "games"); var one = Screen18(s => { s.W = 1920; s.H = 1080; s.Hz = 60; s.HdrOn = true; }); var modes = ScreenBest.Modes; ScreenBest.Modes = d => new List<int[]> { new[] { 1920, 1080, 60 }, new[] { 2560, 1440, 165 } }; var mine = GamesDialog.Mine; GamesDialog.Mine = () => new List<Game> { new Game { Name = "Cyberpunk 2077", Launcher = "Epic" } };
            var wins = new Dictionary<string, Func<Form>>
            {
                { "my parts", () => new MyPartsDialog(pcs["2019"], p) }, { "games", () => new GamesDialog(pcs["2019"], p, "graphics", false) }, { "try parts", () => new TryPartsDialog(a, p) }, { "versus", () => new VersusDialog(a, p) }, { "new pc", () => { var d = new NewPcDialog(a, p); d.Set(1600, "games", 1440); return d; } },
                { "tools", () => new ToolsDialog() }, { "keep the picture", () => new KeepScreenDialog("Zqxw") }, { "screens to set", () => new ScreensDialog(() => new List<ScreenNow> { one, Screen18(s => { s.Name = "Zqxw TV"; s.Main = false; s.Inches = 55; s.Coding = 3; s.Nits = 0; }) }, () => new List<string> { "NVIDIA GeForce RTX 4070" }, false) }
            };
            try { foreach (var w in wins) using (var f = w.Value()) { Off(f); Finish(Task.Delay(w.Key == "screens to set" ? 500 : 150)); f.PerformLayout(); Look17(w.Key, f, bad); f.Close(); } } finally { ScreenBest.Modes = modes; GamesDialog.Mine = mine; }
            Check("253. The windows for parts, games, tools and screens: every word in sight" + (bad.Count == 0 ? "" : ": " + string.Join(" | ", bad.Take(12))), bad.Count == 0);
        }
    }
}
