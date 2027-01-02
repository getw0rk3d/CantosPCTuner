using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // One of the app's tools, wherever it is, as it stands in the All tools window and, with a star, on the Overview.
    class Handy
    {
        public string Id, Name, Desc, Icon, Where;   // Id is saved in the settings: never change one
        public bool Advanced;                        // hidden in Simple mode
        public Action<MainForm> Open;
    }

    // "My tools": the tools with a star stand on the Overview, one click away. They're chosen in the All tools window or
    // with the star on a card of the Repair page.
    static class MyTools
    {
        public const int Most = 10;
        internal static readonly string[] First = { "whats-wrong", "net-check", "backup", "upgrade", "games" };   // until the user picks their own
        public static event Action Changed;

        static List<Handy> all;
        public static List<Handy> All { get { return all ?? (all = Build()); } }
        public static Handy Get(string id) { return All.FirstOrDefault(h => h.Id == id); }

        static List<Handy> Build()
        {
            var l = new List<Handy>();
            int tab = -1; string head = "";
            foreach (var t in RepairPage.Tools())
            {
                if (t.Head != null) { tab++; head = t.Head; continue; }
                var tool = t; int at = tab;
                // A window or one of Windows' own tools opens at once. One that runs something is only shown, so a click here never starts it.
                l.Add(new Handy { Id = t.Id, Name = t.Name, Desc = t.Desc, Icon = t.Icon, Where = "Repair|" + head, Advanced = t.Advanced,
                                  Open = m => { if (tool.Dialog != null) tool.Dialog(m); else if (tool.Launch != null) Util.Open(tool.Launch); else m.Point("repair", at, m.Get<RepairPage>("repair").CardOf(tool.Id)); } });
            }
            Action<string, string, string, string, string, Action<MainForm>> add = (id, name, desc, icon, where, open) => l.Add(new Handy { Id = id, Name = name, Desc = desc, Icon = icon, Where = where, Open = open });
            add("cleaner", "Cleaner", "Temporary files, caches and the Recycle Bin, with what each one takes.", "\uE74D", "Cleaner", m => m.Go("cleaner"));
            add("uninstall", "Installed programs", "Every program with its size and when you last opened it, and a clean uninstall.", "\uE71D", "Programs", m => m.Go("programs:0"));
            add("app-updates", "App updates", "New versions of the programs on this PC, all in one go.", "\uE896", "Programs", m => m.Go("programs:1"));
            add("kit", "Set up a PC", "Popular free programs for a new PC. Tick the ones you want and they install one after another.", "\uE8FD", "Programs", m => m.Go("programs:3"));
            add("running", "Running now", "What uses the processor, the memory and the disk this minute, and whether it's safe to close.", "\uE9D9", "Start-up apps", m => m.Go("startup:4"));
            add("live", "Live graphs", "Processor, memory, graphics card and its temperature, the busiest drive and the internet, every second.", "\uE9D2", "Start-up apps|Running now", m => LiveDialog.Open());
            add("map", "Drive map", "What fills a drive, as a map and a list of the biggest folders and files.", "\uE8B7", "Disk space", m => m.Go("disk:0"));
            add("dupes", "Duplicates & old downloads", "Files that are exact copies of each other, and downloads you forgot about.", "\uE8C8", "Disk space", m => m.Go("disk:1"));
            add("drive-health", "Drive health", "How worn each drive is, its temperature and its errors, and how that changes.", "\uEDA2", "Disk space", m => m.Go("disk:3"));
            add("boost", "Game boost", "Closes the apps you pick while you play and opens them again after the game.", "\uE945", "Gaming|While you play", BoostDialog.Open);
            add("games", "Will my games run?", "What a game asks for next to what this PC has, with what holds it back.", "\uE7FC", "This PC|What can I upgrade?", m => Know(m, (f, p) => GamesDialog.Open(m, f, p)));
            add("upgrade", "What can I upgrade?", "Which parts are worth changing in this PC, what fits, about what it costs and what you'd notice.", "\uE950", "This PC", m => m.Go("thispc:1"));
            add("found-part", "Check a part I found", "Paste an ad or a part's name: does it fit this PC, and is it worth the price?", "\uE8EC", "This PC|What can I upgrade?", m => Know(m, (f, p) => PartCheckDialog.Open(m, new Adviser(f, p, Settings.Get("upgradeUse")), p)));
            add("try-parts", "Try parts together", "Pick several new parts and see how much faster this PC gets with all of them, in percent.", "\uEA86", "This PC|What can I upgrade?", m => Know(m, (f, p) => TryPartsDialog.Open(m, new Adviser(f, p, Settings.Get("upgradeUse")), p)));
            add("compare-parts", "Compare parts side by side", "Two or three parts next to each other: graphics cards, processors, SSDs, memory, power supplies, coolers or screens.", "\uE8AB", "This PC|What can I upgrade?", m => Know(m, (f, p) => VersusDialog.Open(m, new Adviser(f, p, Settings.Get("upgradeUse")), p)));
            add("plan-pc", "Plan a new PC", "Say what it may cost and what it's for, and get a list of parts that fit each other.", "\uE977", "This PC|What can I upgrade?", m => Know(m, (f, p) => NewPcDialog.Open(m, new Adviser(f, p, Settings.Get("upgradeUse")), p)));
            add("shopping", "My shopping list", "The parts you put aside, checked together, with what they add up to.", "\uE7BF", "This PC|What can I upgrade?", m => Know(m, (f, p) => ShopDialog.Open(m, new Adviser(f, p, Settings.Get("upgradeUse")), p)));
            add("as-fast", "Is my PC as fast as it should be?", "The speed test's results next to what the same parts normally reach, with what helps when one is slow.", "\uEC4A", "This PC|What can I upgrade?", m => Know(m, (f, p) => ExpectDialog.Open(m, f, p)));
            add("part-guide", "How do I put a part in?", "From a stick of memory to a whole PC: step by step, with pictures.", "\uE8F1", "This PC|What can I upgrade?", m => GuideDialog.Open(m));
            add("or-new", "Upgrade or buy new?", "One clear answer for the money you'd spend: new parts for this PC, or a new one, with what each brings.", "\uE8F8", "This PC|What can I upgrade?", m => Know(m, (f, p) => OrNewDialog.Open(m, new Adviser(f, p, Settings.Get("upgradeUse")), p)));
            add("old-worth", "What are my old parts worth?", "A fair used price for this PC or single parts of it, and a text for the ad.", "\uE8C9", "This PC|What can I upgrade?", m => Know(m, (f, p) => OldWorthDialog.Open(m, f, p)));
            add("used-pc", "Check a used PC", "Paste the ad: what its parts are worth, what's weak in it, and what the same money buys new.", "\uE8EC", "This PC|What can I upgrade?", m => Know(m, (f, p) => UsedPcDialog.Open(m, new Adviser(f, p, Settings.Get("upgradeUse")), p)));
            add("pick-screen", "Pick a screen", "Exact models for your money, what you do and your graphics card.", "\uE7F4", "This PC|What can I upgrade?", m => Know(m, (f, p) => ScreenPickDialog.Open(m, new Adviser(f, p, Settings.Get("upgradeUse")), p)));
            add("laptop", "Pick a laptop", "What should be in a laptop for your money, and what to think of one you found.", "\uE7F8", "This PC|What can I upgrade?", m => Know(m, (f, p) => LaptopDialog.Open(m, new Adviser(f, p, Settings.Get("upgradeUse")), p)));
            add("my-plans", "My plans", "The plans you kept for a new PC side by side, worked out again with today's prices.", "\uE8A9", "This PC|What can I upgrade?", m => Know(m, (f, p) => { var a = new Adviser(f, p, Settings.Get("upgradeUse")); var s = PlansDialog.Open(m, a, p); if (s != null) NewPcDialog.Open(m, a, p, s.Wish); }));
            add("currency", "Prices in my money", "Shows what parts cost in the money of your country too, not only in dollars.", "\uE8C7", "This PC|What can I upgrade?", m => MoneyDialog.Open(m));
            add("price-history", "Price history", "What parts cost before and what they cost now, those on your shopping list first.", "\uE9D2", "This PC|What can I upgrade?", m => Know(m, (f, p) => PriceLogDialog.Open(m, new Adviser(f, p, Settings.Get("upgradeUse")), p)));
            add("corner", "Small counter in the corner", "Pictures per second and the graphics card's temperature over the game, in a corner of the screen.", "\uE7B3", "Gaming|While you play", CornerDialog.Open);
            add("game-start", "Will this game start here?", "Which online games need Secure Boot, the TPM and more, and whether this PC has them on.", "\uE72E", "Gaming|My games", GameStartDialog.Open);
            add("record-game", "Record a game", "Pictures a second, temperatures and what held the game back, noted while you play.", "\uE7C8", "Gaming|While you play", SessionDialog.Open);
            add("game-settings", "Best settings", "Measures a game while you play and finds the settings that suit this PC.", "\uE713", "Gaming", m => m.Go("gaming:2"));
            add("faster", "Make my PC faster", "Everything that starts, runs or is switched on here without games needing it. Tick it, and it's off; undo puts it back.", "\uEB9D", "Gaming", m => m.Go("gaming:3"));
            add("ready", "Ready when a game starts", "Switches to the headset, turns HDR on and notifications off when a game starts, and puts it all back after it.", "\uE7F6", "Gaming|While you play", ReadyDialog.Open);
            add("phone", "On my phone", "Pictures a second and temperatures on your phone while you play. Nothing to install on it.", "\uE8EA", "Gaming|While you play", PhoneDialog.Open);
            add("game-crash", "Why does this game crash?", "What Windows and the game wrote down each time, in plain words, and what to try first.", "\uE7BA", "Gaming|My games", GameCrashDialog.Open);
            add("game-saves", "Back up saved games", "Finds saved games that are only on this PC and keeps them in one file, or puts them back.", "\uE74E", "Gaming|My games", m => GameSavesDialog.Open(m, Games.List()));
            add("game-tech", "DLSS and FSR in my games", "Which of your games have DLSS, FSR or XeSS, which version, and what your graphics card can do with it.", "\uE9F5", "Gaming|My games", GameTechDialog.Open);
            add("game-move", "Move a game to another drive", "Which games sit on a slow or full drive, and moving one to the faster drive. Its launcher still finds it.", "\uE8DE", "Gaming|My games", GameMoveDialog.Open);
            add("game-share", "Share my game settings", "Your graphics settings of a game as a text or file for a friend, and a friend's settings into your game.", "\uE72D", "Gaming|My games", o => GameShareDialog.Open(o));
            add("monthly", "This month on my PC", "What changed in the last 30 days: the score, room on the drive, crashes and the backup.", "\uE787", "Overview", MonthlyDialog.Open);
            add("warmth", "Is my PC getting warmer?", "The temperatures over the months, which show dust in the fans early, and a reminder to clean it.", "\uE9CA", "Overview", WarmthDialog.Open);
            add("help-file", "Get help from somebody", "One file about this PC for somebody who helps you, with nothing private in it. The helper opens it here and gets a ready answer.", "\uE716", "Overview", HelpDialog.Open);
            add("peer", "Compare with a saved report", "Your PC next to a friend's, your old one, or itself a year ago.", "\uE8AB", "Overview", m => Know(m, (f, p) => PeerDialog.Open(m, f, p)));
            add("my-pcs", "All my PCs", "Every PC in your home in one list: how it's doing and what to do first.", "\uE977", "Overview", HomePcsDialog.Open);
            add("undo-all", "Undo everything", "All changes this program made, the newest first, put back in one go.", "\uE7A7", "History", UndoAllDialog.Open);
            add("report", "Report a problem", "Tell the maker of this program what went wrong. You see every word before it's sent.", "\uE939", "Settings|This program", o => ReportDialog.Open(o));
            add("part-missing", "My part isn't in the list", "Names a part the list doesn't know, so that it comes into the list for everybody.", "\uE710", "This PC|What can I upgrade?", o => ReportDialog.Part_(o));
            add("part-drivers", "Download drivers", "Every part of this PC with its driver, and the maker's page for a newer one.", "\uE896", "This PC", m => m.Go("thispc:2"));
            return l;
        }

        // The tools that need to know this PC: what This PC has read already, or a quick look now.
        static bool reading;
        static async void Know(MainForm m, Action<PcFacts, PartList> then)
        {
            var guide = m.Get<ThisPcPage>("thispc").Guide; var f = guide.Facts; var p = guide.Parts;
            if (f == null || p == null)
            {
                if (reading) return; reading = true; m.UseWaitCursor = true;
                try { bool asked; f = await Task.Run(() => MyParts.With(ThisPc.Read())); p = await Task.Run(() => PartList.Newest(false, out asked)); }
                catch (Exception ex) { Util.Log("My tools: " + ex.Message); }
                finally { reading = false; if (!m.IsDisposed) m.UseWaitCursor = false; }
            }
            if (f != null && p != null && !m.IsDisposed) then(f, p);
        }

        public static string WhereText(Handy h) { return string.Join(" › ", h.Where.Split('|').Select(L.T)); }

        // ---------- The stars ----------

        // A tool that isn't there any more (an older or newer version wrote the list) is left out, but stays in the setting.
        public static List<string> Ids { get { string v = Settings.Get("myTools"); return v == null ? First.ToList() : v.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Distinct().ToList(); } }
        public static List<Handy> Mine { get { return Ids.Select(Get).Where(h => h != null && !(h.Advanced && Settings.Simple)).ToList(); } }
        public static bool Has(string id) { return Ids.Contains(id); }

        static void Keep(List<string> ids) { Settings.Set("myTools", string.Join("|", ids)); if (Changed != null) Changed(); }

        public static void Again() { if (Changed != null) Changed(); }   // Simple mode hides some

        // False when the row is full.
        public static bool Set(string id, bool on)
        {
            var ids = Ids; if (on == ids.Contains(id)) return true;
            if (on && ids.Count(x => Get(x) != null) >= Most) return false;
            if (on) ids.Add(id); else ids.Remove(id);
            Keep(ids); return true;
        }

        // by: -1 = one place to the left, 1 = to the right.
        public static bool Move(string id, int by)
        {
            var ids = Ids; var seen = Mine.Select(h => h.Id).ToList(); int i = seen.IndexOf(id), j = i + by;
            if (i < 0 || j < 0 || j >= seen.Count) return false;
            int a = ids.IndexOf(seen[i]), b = ids.IndexOf(seen[j]); ids[a] = seen[j]; ids[b] = seen[i];
            Keep(ids); return true;
        }

        public static void Full(Control owner) { MessageBox.Show(owner.FindForm(), L.F("The Overview has room for {0} tools. Take a star off another one first.", Most), "Cantos PC Tuner", MessageBoxButtons.OK, MessageBoxIcon.Information); }

        // The star on a card: outlined, or filled when the tool stands on the Overview.
        public static Button Star(string id, string name)
        {
            var b = Ui.Btn("", null); b.AutoSize = false; b.MinimumSize = Size.Empty; b.Size = new Size(Ui.S(30), Ui.S(28)); b.Padding = Padding.Empty; b.Margin = Padding.Empty;
            b.Font = Theme.IconSmall; b.BackColor = Theme.Panel; b.FlatAppearance.MouseOverBackColor = Theme.Hover; b.Name = "star-" + id;
            Action show = () => { bool on = Has(id); b.Text = on ? "\uE735" : "\uE734"; b.ForeColor = on ? Theme.Warn : Theme.Muted; string tip = on ? "Take it off the Overview" : "Keep it on the Overview"; Ui.TipOn(b, tip); b.AccessibleName = L.T(name) + ": " + L.T(tip); };
            show(); Changed += show; b.Disposed += (s, e) => Changed -= show;
            b.Click += (s, e) => { if (!Set(id, !Has(id))) Full(b); };
            return b;
        }
    }

    // One tool in the row on the Overview: its picture and its name.
    class ToolChip : ClickPanel
    {
        readonly string icon, text; readonly Color tint;

        public ToolChip(string icon, string text, string tip, Color tint, Action click)
        {
            this.icon = icon; this.text = text; this.tint = tint; Spoken = () => text;
            BackColor = Theme.Panel; Hoverable = true; Cursor = Cursors.Hand; DoubleBuffered = true; ResizeRedraw = true;
            Margin = new Padding(0, 0, Ui.S(8), Ui.S(8));
            Size = new Size(Ui.S(38) + TextRenderer.MeasureText(text, Theme.Base, Size.Empty, TextFormatFlags.NoPrefix).Width + Ui.S(8), Ui.S(36));
            if (tip != null) Ui.TipOn(this, tip);
            Click += (s, e) => { var m = e as MouseEventArgs; if (m == null || m.Button == MouseButtons.Left) click(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            TextRenderer.DrawText(e.Graphics, icon, Theme.IconSmall, new Rectangle(Ui.S(8), 0, Ui.S(26), Height), tint, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(e.Graphics, text, Theme.Base, new Rectangle(Ui.S(36), 0, Width - Ui.S(38), Height), Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            base.OnPaint(e);
        }
    }

    // The row of tools on the Overview. It fills itself again whenever a star changes.
    class ToolRow : FlowLayoutPanel
    {
        readonly Func<MainForm> main;

        public ToolRow(Func<MainForm> main)
        {
            this.main = main; Dock = DockStyle.Top; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; WrapContents = true; BackColor = Theme.Bg; Padding = new Padding(0, 0, 0, Ui.S(4));
            AccessibleName = L.T("My tools"); Fill();
            Action again = () => { if (!IsDisposed) Fill(); };
            MyTools.Changed += again; Disposed += (s, e) => MyTools.Changed -= again;
        }

        // In a low window only the first line stays, so the list below keeps its room. "All tools" is always on it.
        bool low;
        public bool Low { get { return low; } set { if (low == value) return; low = value; Room(); } }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); if (low && Width != wide) Room(); }
        int wide;

        void Room()
        {
            wide = Width; if (Controls.Count == 0) return; var last = Controls[Controls.Count - 1]; int left = Width - last.Width - last.Margin.Horizontal; bool full = false;
            SuspendLayout();
            for (int i = 0; i < Controls.Count - 1; i++) { var c = Controls[i]; int w = c.Width + c.Margin.Horizontal; if (low && w > left) full = true; left -= w; c.Visible = !full; }
            ResumeLayout();
        }

        public void Fill()
        {
            SuspendLayout();
            var old = Controls.Cast<Control>().ToList(); Controls.Clear();
            var mine = MyTools.Mine;
            foreach (var h in mine)
            {
                var t = h; ToolChip c = null; c = new ToolChip(h.Icon, L.T(h.Name), h.Desc, Theme.Accent, () => t.Open(main()));
                c.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right) Menu(t).Show(c, e.Location); };
                c.KeyDown += (s, e) => { if (e.KeyCode == Keys.Apps || e.KeyCode == Keys.F10 && e.Shift) { Menu(t).Show(c, new Point(Ui.S(8), c.Height)); e.Handled = true; } };
                Controls.Add(c);
            }
            Controls.Add(new ToolChip("\uE71D", L.T("All tools"), "Every tool in one list. The ones with a star stand here.", Theme.Muted, () => ToolsDialog.Open(main())));
            ResumeLayout(); if (low) Room();
            // Later: the click that led here may still be running on one of them.
            if (old.Count > 0 && IsHandleCreated) BeginInvoke((Action)(() => { foreach (var c in old) c.Dispose(); })); else foreach (var c in old) c.Dispose();
        }

        internal ContextMenuStrip Menu(Handy h)
        {
            var m = Lookup.NewMenu(); var mine = MyTools.Mine; int i = mine.IndexOf(h);
            Lookup.Add(m, L.T("Open"), () => h.Open(main()), true);
            if (i > 0) Lookup.Add(m, L.T("Move left"), () => MyTools.Move(h.Id, -1), false);
            if (i >= 0 && i < mine.Count - 1) Lookup.Add(m, L.T("Move right"), () => MyTools.Move(h.Id, 1), false);
            Lookup.Add(m, L.T("Take it off the Overview"), () => MyTools.Set(h.Id, false), false);
            m.Closed += (s, e) => { if (IsHandleCreated) BeginInvoke((Action)m.Dispose); };
            return m;
        }
    }

    // Every tool in one list, to open one or to choose which stand on the Overview.
    class ToolsDialog : ListDialog
    {
        readonly Button open, star, how; readonly TextBox find;
        internal Handy Chosen;

        // The window closes first, then the tool opens.
        public static void Open(MainForm m) { Handy h; using (var d = new ToolsDialog()) { d.ShowDialog(m); h = d.Chosen; } if (h != null) h.Open(m); }

        internal ToolsDialog() : this(Strip()) { }
        ToolsDialog(FlowLayoutPanel top) : base("All tools", 980, 640, "Click a star to keep a tool on the Overview, one click away. Double-click a tool to open it.", null, top)
        {
            find = Ui.Filter(top, grid, "Search the tools", 280, 0); says.Visible = false;
            var s0 = Ui.Col(grid, "", 4); s0.AutoSizeMode = DataGridViewAutoSizeColumnMode.None; s0.Width = Ui.S(40); s0.DefaultCellStyle.Font = Theme.IconSmall; s0.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter; s0.ToolTipText = L.T("On the Overview");
            Ui.Col(grid, "Tool", 28); Ui.Col(grid, "What it does", 58); Ui.Col(grid, "Where it is", 27); Ui.Wrap(grid, 1, 2, 3);
            foreach (var h in MyTools.All.Where(h => !(h.Advanced && Settings.Simple)))
            {
                int i = grid.Rows.Add("", L.T(h.Name), L.T(h.Desc), MyTools.WhereText(h)); grid.Rows[i].Tag = h; Mark(grid.Rows[i]);
            }
            how = Ui.Btn("How it works", (s, e) => { var h = Picked<Handy>(); if (h != null && HowDialog.Ask(this, h)) Take(h); });
            open = Ui.Btn("Open", (s, e) => Take(Picked<Handy>()), true); star = Ui.Btn("Keep it on the Overview", (s, e) => Toggle(Ui.OneRow(grid)));
            foot.Controls.Add(open); foot.Controls.Add(how); foot.Controls.Add(star);
            grid.CellClick += (s, e) => { if (e.RowIndex >= 0 && e.ColumnIndex == 0) Toggle(grid.Rows[e.RowIndex]); };
            grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0 && e.ColumnIndex > 0) Take(grid.Rows[e.RowIndex].Tag as Handy); };
            grid.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { Take(Picked<Handy>()); e.Handled = true; } else if (e.KeyCode == Keys.Space) { Toggle(Ui.OneRow(grid)); e.Handled = true; } };
            grid.SelectionChanged += (s, e) => Where(); Where();
            Shown += (s, e) => { grid.ClearSelection(); Where(); find.Focus(); };
        }

        void Take(Handy h) { if (h == null) return; Chosen = h; Close(); }

        void Mark(DataGridViewRow r)
        {
            bool on = MyTools.Has(((Handy)r.Tag).Id); r.Cells[0].Value = on ? "\uE735" : "\uE734";
            r.Cells[0].Style.ForeColor = r.Cells[0].Style.SelectionForeColor = on ? Theme.Warn : Theme.Muted; r.Cells[0].ToolTipText = L.T(on ? "Take it off the Overview" : "Keep it on the Overview");
        }

        internal void Toggle(DataGridViewRow r)
        {
            var h = r == null ? null : r.Tag as Handy; if (h == null) return;
            if (!MyTools.Set(h.Id, !MyTools.Has(h.Id))) { MyTools.Full(this); return; }
            Mark(r); Where();
        }

        void Where()
        {
            var h = Picked<Handy>(); open.Enabled = star.Enabled = h != null; how.Enabled = h != null && HelpText.Has(h.Id);
            star.Text = L.T(h != null && MyTools.Has(h.Id) ? "Take it off the Overview" : "Keep it on the Overview");
        }
    }
}
