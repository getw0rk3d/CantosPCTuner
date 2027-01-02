using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // The right side of This PC → What can I upgrade?: everything about the selected part, with a card for each thing that fits.
    class UpgradePane : Panel
    {
        readonly Panel card; readonly FlowLayoutPanel flow; readonly Action<string> act; Upgrade now; int builtWidth; bool pending;

        // act: what a button does ("search:…", "ms-settings:…", "back up").
        public UpgradePane(Action<string> act)
        {
            this.act = act;
            BackColor = Theme.Bg;
            card = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Panel, AutoScroll = true, Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(10), Ui.S(12)) };
            Ui.DarkScroll(card);
            flow = Flow(FlowDirection.TopDown, Theme.Panel); flow.WrapContents = false; flow.Location = new Point(Ui.S(16), Ui.S(12));
            card.Controls.Add(flow); Controls.Add(card);
            AccessibleName = L.T("What would fit");
            Resize += (s, e) => { if (Width != builtWidth) Later(); };   // the text wraps again
        }

        static FlowLayoutPanel Flow(FlowDirection d, Color back) { return new FlowLayoutPanel { FlowDirection = d, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = back, Margin = new Padding(0) }; }

        int TextWidth { get { return Math.Max(Ui.S(160), Width - Padding.Horizontal - card.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - Ui.S(4)); } }

        void Later()
        {
            if (pending || !IsHandleCreated) return;
            pending = true;
            BeginInvoke(new Action(() => { pending = false; if (!IsDisposed && Width != builtWidth) Build(); }));
        }

        public void Again() { if (now != null) Build(); }   // the shopping list changed
        public void Show(Upgrade u) { bool other = u != now; now = u; Build(); if (other) card.AutoScrollPosition = Point.Empty; }

        void Build()
        {
            builtWidth = Width; int w = TextWidth;
            flow.SuspendLayout();
            var old = flow.Controls.Cast<Control>().ToList(); flow.Controls.Clear(); foreach (var c in old) c.Dispose();
            if (now == null) { Add(flow, L.T("Select a part on the left to see what fits and what you'd notice."), Theme.Base, Theme.Muted, 0, w); flow.ResumeLayout(); return; }
            var u = now;
            Add(flow, L.T(u.Part), Theme.Head, Theme.Text, 0, w);
            Add(flow, L.T(Adviser.WorthName(u.Worth)) + " · " + u.Short, Theme.Bold, WorthColor(u.Worth), 2, w);
            if (u.Have.Length > 0) { Add(flow, L.T("In this PC now"), Theme.Base, Theme.Muted, 10, w); Add(flow, u.Have, Theme.Base, Theme.Text, 1, w); }
            if (u.Fill != null && u.Do != "mine:" + u.Fill) { var b = Small(L.T("Not right? Fill it in"), L.T(u.Part), () => act("mine:" + u.Fill), w); b.Tag = "mine"; b.Margin = new Padding(0, Ui.S(5), 0, 0); flow.Controls.Add(b); }
            Add(flow, u.Why, Theme.Base, Theme.Text, 10, w);
            if (u.Note != null && u.Offers.Count > 0) Add(flow, u.Note, Theme.Base, Theme.Muted, 6, w);
            if (u.Do != null) { var b = Ui.Btn(u.DoText, (s, e) => act(u.Do), u.Worth == Worth.Free); b.Margin = new Padding(0, Ui.S(10), 0, 0); b.MaximumSize = new Size(w, 0); flow.Controls.Add(b); }
            if (u.Offers.Count > 0 && (u.Key == "graphics" || u.Key == "processor" || u.Key == "memory" || u.Key == "board")) { var b = Small(L.T("What would change in my games?"), L.T(u.Part), () => act("games:" + u.Key), w); b.Tag = "games"; b.Margin = new Padding(0, Ui.S(8), 0, 0); flow.Controls.Add(b); }
            if (u.Offers.Count > 0)
            {
                Add(flow, L.T(u.Worth == Worth.Fine || u.Worth == Worth.No ? "You don't need it now. This would fit:" : u.Worth == Worth.Look ? "If you need a new one:" : "What fits this PC"), Theme.Head, Theme.Text, 16, w);
                foreach (var o in u.Offers) flow.Controls.Add(Card(o, w, act, Theme.Bg));
            }
            if (u.Common.Count > 0) { Add(flow, L.T("Before you buy one of these"), Theme.Head, Theme.Text, 16, w); foreach (var t in u.Common) Add(flow, "•  " + t, Theme.Base, Theme.Text, 4, w); }
            if (u.Steps.Count > 0)
            {
                Add(flow, L.T(u.Offers.Count > 0 ? "How it's done" : "What to do"), Theme.Head, Theme.Text, 16, w); int i = 0;
                foreach (var s in u.Steps) Add(flow, ++i + ".  " + s, Theme.Base, Theme.Text, 4, w);
            }
            if (u.Offers.Count > 0 && GuideFor(u) != null) { var b = Small(L.T("Step by step, with pictures"), L.T(u.Part), () => act("guide:" + GuideFor(u)), w); b.Tag = "guide"; b.Margin = new Padding(0, Ui.S(8), 0, 0); flow.Controls.Add(b); }
            if (u.Offers.Count > 0) Add(flow, L.T(Adviser.Small_), Theme.Base, Theme.Muted, 16, w);
            if (u.Offers.Count > 0 && !Watch.Parts) { var b = Small(L.T("Tell me when something better comes out"), L.T(u.Part), () => act("tell"), w); b.Tag = "tell"; b.Margin = new Padding(0, Ui.S(8), 0, 0); flow.Controls.Add(b); }
            flow.ResumeLayout();
        }

        internal static bool Lap;   // this PC is a laptop: its guide is another one
        internal static string GuideFor(Upgrade u) { return Lap && (u.Key == "memory" || u.Key == "drives") ? "laptop" : u.Key == "memory" ? "memory" : u.Key == "drives" ? "m2" : u.Key == "graphics" ? "graphics" : u.Key == "power" ? "power" : null; }

        // One part that could be bought, also used by "Check a part I found".
        internal const string Speed_ = "Gray is this PC now, green is what comes with the new part. A rough guess for the whole PC: the slowest part decides. Games are meant at your screen's resolution.";

        internal static Control Card(Offer o, int w, Action<string> act, Color back)
        {
            int inner = w - Ui.S(24);
            var c = Flow(FlowDirection.TopDown, back); c.WrapContents = false; c.Margin = new Padding(0, Ui.S(8), 0, 0); c.Padding = new Padding(Ui.S(12), Ui.S(10), Ui.S(12), Ui.S(10)); c.MinimumSize = new Size(w, 0);
            c.AccessibleName = o.Title;
            Add(c, o.Title, Theme.Bold, Theme.Text, 0, inner); if (o.Price != null) Add(c, o.Price, Theme.Base, Theme.Muted, 1, inner);
            var marks = new List<Tuple<string, Color>> { Tuple.Create(o.Fit, Theme.For(o.FitSev)) };
            if (o.Pick) marks.Insert(0, Tuple.Create(L.T("Look at this one first"), Theme.Accent)); if (o.Value) marks.Add(Tuple.Create(L.T("Most speed for the money"), Theme.Good)); if (o.New) marks.Add(Tuple.Create(L.T("New on the market"), Theme.Info));
            var row = Flow(FlowDirection.LeftToRight, back); row.MaximumSize = new Size(inner, 0); row.Margin = new Padding(0, Ui.S(3), 0, 0);
            foreach (var m in marks)
            {
                string icon = o.Pick && m == marks[0] ? "\uE735" : Theme.Glyph(m.Item2);   // a filled star, or the icon of its color
                if (icon != null) row.Controls.Add(new Label { Text = icon, Font = Theme.IconSmall, ForeColor = m.Item2, AutoSize = true, BackColor = Color.Transparent, UseMnemonic = false, Margin = new Padding(0, Ui.S(2), 0, 0), AccessibleRole = AccessibleRole.Graphic, AccessibleName = " " });
                row.Controls.Add(new Label { Text = m.Item1, Font = Theme.Bold, ForeColor = m.Item2, AutoSize = true, BackColor = Color.Transparent, UseMnemonic = false, Margin = new Padding(0, 0, Ui.S(12), 0), MaximumSize = new Size(inner - Ui.S(24), 0) });
            }
            c.Controls.Add(row);
            if (o.Speeds != null && o.Speeds.Count > 0) { Add(c, L.T("How much faster this PC gets"), Theme.Base, Theme.Muted, 6, inner); foreach (var b in SpeedBar.For(o.Speeds, Math.Min(inner, Ui.S(440)), back)) { Ui.TipOn(b, L.T(Speed_)); c.Controls.Add(b); } }
            if (!string.IsNullOrEmpty(o.Why)) Add(c, o.Why, Theme.Base, Theme.Text, 4, inner);
            if (o.Gain.Length > 0) { Add(c, L.T("What you'd notice"), Theme.Base, Theme.Muted, 8, inner); Add(c, o.Gain, Theme.Base, Theme.Text, 1, inner); }
            if (o.Check.Count > 0) { Add(c, L.T("Before you buy"), Theme.Base, Theme.Muted, 8, inner); foreach (var t in o.Check) Add(c, "•  " + t, Theme.Base, Theme.Text, 2, inner); }
            if (o.Names != null && o.Names.Length > 0) Add(c, L.T("Where to buy"), Theme.Base, Theme.Muted, 8, inner);
            var links = Flow(FlowDirection.LeftToRight, back); links.MaximumSize = new Size(inner, 0); links.Margin = new Padding(0, Ui.S(o.Names != null && o.Names.Length > 0 ? 3 : 10), 0, 0);
            if (o.Names == null || o.Names.Length == 0) { if (o.Buy != null && o.Buy.Length == 1) links.Controls.Add(Stores.Button(o.Buy[0], o.Title, inner)); links.Controls.Add(Find("Search online", o.Title, o.Query ?? o.Title, inner, act)); }
            else foreach (var n in o.Names) { var b = Stores.Button(n + (o.Query != null ? " " + o.Query : ""), n, inner, n); links.Controls.Add(b); }
            c.Controls.Add(links);
            if (o.Buy != null && o.Buy.Length > 0)
            {
                Button b = null; Action name = () => { bool on = Shop.Has(o.Buy); b.Text = on ? "✓ " + L.T("On my list") : L.T("Add to my list"); b.AccessibleName = b.Text + ": " + o.Title; b.ForeColor = on ? Theme.Good : Theme.Text; Ui.TipOn(b, L.T(on ? "Takes it off your shopping list." : "Puts it on your shopping list, which checks whether everything on it goes together.")); };
                b = Small("", o.Title, () => { if (!Shop.Toggle(o.Buy)) { act("full"); return; } name(); act("list"); }, inner); b.Tag = "list"; name();
                if (o.Names == null || o.Names.Length == 0) links.Controls.Add(b); else { b.Margin = new Padding(0, Ui.S(2), 0, 0); c.Controls.Add(b); }
            }
            return c;
        }

        // A button that looks the product up in the browser. text null: the product's own name is on it.
        static Button Find(string text, string what, string query, int most, Action<string> act)
        {
            var b = Small(text == null ? what : L.T(text), what, () => act("search:" + query), most);
            Ui.TipOn(b, L.F("Searches for “{0}” in your browser.", query));
            return b;
        }

        // A smaller button than the ones in a toolbar. text is in the app's language already; what: the part it's about.
        internal static Button Small(string text, string what, Action click, int most)
        {
            var b = Ui.Btn("", (s, e) => click()); b.Text = text; if (text != what) b.AccessibleName = text + ": " + what;
            b.Font = Theme.Base; b.Padding = new Padding(Ui.S(6), Ui.S(1), Ui.S(6), Ui.S(1)); b.MinimumSize = new Size(0, Ui.S(30)); b.MaximumSize = new Size(most, 0); b.Margin = new Padding(0, 0, Ui.S(6), Ui.S(6));
            return b;
        }

        static void Add(Control to, string text, Font f, Color c, int top, int w)
        {
            to.Controls.Add(new Label { UseMnemonic = false, Text = text, Font = f, ForeColor = c, AutoSize = true, BackColor = Color.Transparent, MaximumSize = new Size(w, 0), Margin = new Padding(0, Ui.S(top), 0, 0) });
        }

        public static Color WorthColor(Worth w)
        {
            return w == Worth.Free || w == Worth.Fine ? Theme.Good : w == Worth.Best ? Theme.Accent : w == Worth.Good ? Theme.Info : Theme.Muted;
        }

        internal string Shown { get { return string.Join("\n", Inner(flow).OfType<Label>().Select(x => x.Text)); } }   // the self-test reads it
        static IEnumerable<Control> Inner(Control c) { foreach (Control x in c.Controls) { yield return x; foreach (var y in Inner(x)) yield return y; } }
    }

    // The tab itself: what the PC is used for, the list of parts and the panel beside it.
    class UpgradeTab : Panel
    {
        readonly Page page; readonly Label summary; readonly DataGridView grid; readonly UpgradePane pane; readonly ComboBox use; readonly Panel split;
        readonly Button found, shop, mine, runs, tries, more; PcFacts facts; PartList parts; List<Upgrade> list = new List<Upgrade>(); bool filling;
        internal static Action<string> Browser = u => Unelevated.Start(u, "");   // the self-test puts a stand-in here

        public UpgradeTab(Page page, FlowLayoutPanel bar)
        {
            this.page = page; BackColor = Theme.Bg;
            var l = Ui.Lbl("What do you use this PC for?", Theme.Base, Theme.Text); l.Margin = new Padding(Ui.S(4), Ui.S(9), Ui.S(8), 0); bar.Controls.Add(l);
            use = Ui.Combo(200); use.AccessibleName = l.Text; foreach (var u in Adviser.Uses) use.Items.Add(L.T(Adviser.UseName(u))); use.Width = use.Items.Cast<string>().Max(x => TextRenderer.MeasureText(x, use.Font).Width) + Ui.S(30); bar.Controls.Add(use);
            use.SelectedIndexChanged += (s, e) => { if (filling || facts == null) return; Settings.Set("upgradeUse", Adviser.Uses[use.SelectedIndex]); Fill(); };
            found = Ui.Btn("Check a part I found", (s, e) => { if (facts == null) return; PartCheckDialog.Open(page, Ask(), parts); Listed(); }); shop = Ui.Btn("My shopping list", (s, e) => { if (facts == null) return; ShopDialog.Open(page, Ask(), parts); Listed(); });
            Ui.TipOn(found, L.T("Type a name from an ad: it says whether it fits this PC and what you'd notice.")); shop.Text = Shop.Title; mine = Ui.Btn("Fill in my parts", (s, e) => Do("mine:")); Ui.TipOn(mine, L.T("Type what Windows can't see or gets wrong, like your power supply. Then everything is checked again."));
            runs = Ui.Btn("Will my games run?", (s, e) => Do("games")); Ui.TipOn(runs, L.T("What each game's maker asks for, next to this PC and to a part you might buy."));
            tries = Ui.Btn("Try parts together", (s, e) => Do("try")); Ui.TipOn(tries, L.T("Pick several new parts and see how much faster this PC gets with all of them, in percent."));
            more = Ui.Btn("More ▾", (s, e) => More_().Show(more, new Point(0, more.Height))); Ui.TipOn(more, L.T("Compare parts, plan a new PC, how to put a part in, used PCs, laptops, plans and prices."));
            bar.Controls.AddRange(new Control[] { mine, found, tries, shop, runs, more }); Ready(false);
            summary = new Label { UseMnemonic = false, Font = Theme.Bold, ForeColor = Theme.Text, Dock = DockStyle.Top, AutoSize = false, Height = Ui.S(30), TextAlign = ContentAlignment.MiddleLeft };

            grid = Ui.Grid();
            var dot = Ui.Col(grid, "", 4); dot.AutoSizeMode = DataGridViewAutoSizeColumnMode.None; dot.Width = Ui.S(32); dot.SortMode = DataGridViewColumnSortMode.NotSortable;
            dot.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter; dot.DefaultCellStyle.Font = new Font("Segoe UI", 12f);
            Ui.Tr(Ui.Col(grid, "Part", 30)).DefaultCellStyle.Font = Theme.Bold;
            Ui.Tr(Ui.Col(grid, "Worth it?", 28)); Ui.Col(grid, "In short", 48);
            Ui.Wrap(grid, 1, 2, 3); foreach (DataGridViewColumn c in grid.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;   // best first is the point
            pane = new UpgradePane(Do);
            grid.SelectionChanged += (s, e) => { if (!filling) pane.Show(Selected); };

            split = new Panel { BackColor = Theme.Bg }; split.Controls.Add(grid); split.Controls.Add(pane); grid.Dock = DockStyle.None; pane.Dock = DockStyle.None;
            split.Layout += (s, e) => Place();
            Ui.Layout(this, split, bar, summary);
            Resize += (s, e) => FitSummary();
        }

        // While the selection changes, CurrentRow is still the old row: the selected one counts.
        Upgrade Selected { get { var r = Ui.OneRow(grid); return r == null ? null : r.Tag as Upgrade; } }

        // Side by side; in a narrow window the list goes above the explanation.
        void Place()
        {
            int w = split.ClientSize.Width, h = split.ClientSize.Height, gap = Ui.S(10); if (w <= 0 || h <= 0) return;
            if (w >= Ui.S(700)) { int a = (int)(w * 0.42); grid.Bounds = new Rectangle(0, 0, a, h); pane.Bounds = new Rectangle(a + gap, 0, w - a - gap, h); }
            else { int a = (int)(h * 0.4); grid.Bounds = new Rectangle(0, 0, w, a); pane.Bounds = new Rectangle(0, a + gap, w, h - a - gap); }
        }

        void FitSummary() { int w = ClientSize.Width; if (w > 0) summary.Height = Math.Max(Ui.S(30), TextRenderer.MeasureText(summary.Text, summary.Font, new Size(w, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + Ui.S(12)); }

        void Do(string what)
        {
            if (what.StartsWith("mine:")) { string k = what.Substring(5); var t = Mine(k.Length == 0 ? null : k); return; }
            if (what.StartsWith("games")) { if (facts != null) GamesDialog.Open(page, facts, parts, what.Length > 6 ? what.Substring(6) : null); return; }
            if (what == "try") { if (facts != null) { TryPartsDialog.Open(page, Ask(), parts); Listed(); } return; }
            if (what == "plan") { if (facts != null) NewPcDialog.Open(page, Ask(), parts); return; }
            if (what == "expect") { if (facts != null) ExpectDialog.Open(page, facts, parts); return; }
            if (what == "ornew") { if (facts != null) { OrNewDialog.Open(page, Ask(), parts); Listed(); } return; }
            if (what == "worth") { if (facts != null) OldWorthDialog.Open(page, facts, parts); return; }
            if (what == "used") { if (facts != null) UsedPcDialog.Open(page, Ask(), parts); return; }
            if (what == "pick-screen") { if (facts != null) { ScreenPickDialog.Open(page, Ask(), parts); Listed(); } return; }
            if (what == "laptop") { if (facts != null) LaptopDialog.Open(page, Ask(), parts); return; }
            if (what == "plans") { if (facts != null) { var s = PlansDialog.Open(page, Ask(), parts); if (s != null) NewPcDialog.Open(page, Ask(), parts, s.Wish); } return; }
            if (what == "history") { if (facts != null) { PriceLogDialog.Open(page, Ask(), parts); Listed(); } return; }
            if (what == "money") { MoneyDialog.Open(page); if (facts != null) { Fill(); } return; }
            if (what.StartsWith("guide")) { GuideDialog.Open(page, what.Length > 6 ? what.Substring(6) : null); return; }
            if (what.StartsWith("compare")) { if (facts != null) { VersusDialog.Open(page, Ask(), parts, what.Length > 8 ? what.Substring(8) : null); Listed(); } return; }
            if (what == "missing") { ReportDialog.Part_(page); return; }
            if (what == "tell") { var t = TellMe(); return; }
            if (what == "drivers") { Drivers_(); return; }
            if (what == "back up") { CopyDialog.Open(page); return; }
            if (what == "list") { shop.Text = Shop.Title; page.SetStatus(L.T("My shopping list, at the top, checks whether everything on it goes together.")); return; }
            if (what == "full") { page.SetStatus(L.F("The shopping list is full ({0} parts). Remove something first.", Shop.Most)); return; }
            if (what.StartsWith("search:")) { Browser(Lookup.Url(what.Substring(7))); page.SetStatus(L.T("The search is open in your browser.")); return; }
            Util.Open(what);
        }

        internal static readonly string[][] MoreTools = { new[] { "compare", "Compare parts side by side" }, new[] { "plan", "Plan a new PC" }, new[] { "ornew", "Upgrade or buy new?" }, new[] { "worth", "What are my old parts worth?" }, new[] { "expect", "Is my PC as fast as it should be?" }, new[] { "guide", "How do I put a part in?" }, new[] { "used", "Check a used PC" }, new[] { "laptop", "Pick a laptop" }, new[] { "pick-screen", "Pick a screen" }, new[] { "plans", "My plans" }, new[] { "history", "Price history" }, new[] { "money", "Prices in my money" }, new[] { "missing", "My part isn't in the list" } };
        internal ContextMenuStrip More_() { var m = Lookup.NewMenu(); foreach (var t in MoreTools) { string id = t[0]; Lookup.Add(m, L.T(t[1]), () => Do(id), false); } m.Closed += (s, e) => { if (Lookup.Shown == m) Lookup.Shown = null; BeginInvoke(new Action(m.Dispose)); }; Lookup.Shown = m; return m; }
        internal Button MoreButton { get { return more; } }

        internal Func<string, Task> Mine = k => Task.FromResult(0);   // opens "My parts": the page does it, because the other list changes too
        internal Func<Task> TellMe = () => Task.FromResult(0);        // turns the heads-up on, after asking
        internal Action Drivers_ = () => { };                         // opens the tab Download drivers
        internal PcFacts Facts { get { return facts; } }
        internal PartList Parts { get { return parts; } }
        internal Button MineButton { get { return mine; } }

        Adviser Ask() { return new Adviser(facts, parts, Settings.Get("upgradeUse")); }
        void Listed() { shop.Text = Shop.Title; pane.Again(); }
        internal Button FoundButton { get { return found; } }
        internal Button ShopButton { get { return shop; } }
        void Ready(bool on) { foreach (var b in new[] { found, shop, mine, runs, tries, more }) b.Enabled = on; }

        public bool Loaded { get { return facts != null; } }
        public List<Upgrade> List { get { return list; } }
        internal UpgradePane Pane { get { return pane; } }
        internal DataGridView Grid { get { return grid; } }

        // read: how to learn about the PC. online: also look for a newer parts list.
        public async Task Check(Func<PcFacts> read, bool online)
        {
            Ui.Empty(grid, null); bool asked = false;
            var a = Task.Run(read); var b = Task.Run(() => PartList.Newest(online, out asked));
            facts = await a; parts = await b; { var q = parts; await Task.Run(() => { PriceLog.Note(q); if (online) Money.Freshen(); }); }
            if (IsDisposed) return;
            Ready(true);
            Fill();
            Ui.Empty(grid, "Windows didn't answer. Press Check again.", false);
            string day = parts.Date.ToString("D", L.Culture);
            string s = asked ? L.F("Parts list of {0}, checked online just now.", day) : online ? L.F("The newest parts list couldn't be read (no internet?). This one is of {0}.", day) : L.F("Parts list of {0}. Press Check again to look for a newer one.", day);
            if ((DateTime.Today - parts.Date).TotalDays > 150) s += " " + L.T("That's a while ago, so newer parts may be out.");
            page.SetStatus(s); if (asked && Watch.Parts) { var p = parts; await Task.Run(() => Better.Remember(p)); }   // seen, so not told again
        }

        void Fill()
        {
            var ad = Ask();
            string keep = Selected == null ? null : Selected.Key;
            list = ad.All(); UpgradePane.Lap = ad.Laptop;
            filling = true;
            use.SelectedIndex = Array.IndexOf(Adviser.Uses, ad.Use);
            grid.Rows.Clear();
            foreach (var u in list)
            {
                var r = grid.Rows[grid.Rows.Add(u.Worth == Worth.Best ? "★" : "●", u.Part, Adviser.WorthName(u.Worth), u.Short)]; r.Tag = u;
                var c = UpgradePane.WorthColor(u.Worth); foreach (int i in new[] { 0, 2 }) { r.Cells[i].Style.ForeColor = c; r.Cells[i].Style.SelectionForeColor = c; }
            }
            int at = Math.Max(0, list.FindIndex(u => u.Key == keep)); if (keep == null) at = 0;
            if (grid.Rows.Count > 0) { grid.CurrentCell = grid.Rows[at].Cells[1]; grid.ClearSelection(); grid.Rows[at].Selected = true; }
            filling = false;
            summary.Text = facts.Unread ? L.T("Windows doesn't say what's in this PC, so nothing can be judged. Press “Fill in my parts”.") : Adviser.Summary(list); FitSummary();
            pane.Show(list.Count > 0 ? list[at] : null);
        }

        public string AsText() { return list.Count == 0 ? null : Adviser.Text(list, parts, Adviser.Uses[Math.Max(0, use.SelectedIndex)]); }
        internal void Pick(string key) { foreach (DataGridViewRow r in grid.Rows) if (((Upgrade)r.Tag).Key == key) { grid.CurrentCell = r.Cells[1]; r.Selected = true; } }
        internal void UseFor(string u) { use.SelectedIndex = Array.IndexOf(Adviser.Uses, u); }
    }
}
