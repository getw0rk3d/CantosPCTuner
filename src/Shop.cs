using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Text;
using System.Windows.Forms;

namespace PCTuner
{
    class ShopItem { public string Text; public bool On = true; }   // On: ticked, so it counts in the check

    // My shopping list: names of parts, kept with the settings on this PC only. English product names, or the words
    // somebody typed; what they mean is worked out again each time (Found.cs), so a newer parts list counts for them too.
    static class Shop
    {
        public const int Most = 30;

        public static List<ShopItem> Load()
        {
            return (Settings.Get("shopping") ?? "").Split('\n').Where(x => x.Length > 2 && x[1] == '|').Take(Most).Select(x => new ShopItem { On = x[0] != '0', Text = x.Substring(2).Trim() }).Where(x => x.Text.Length > 0).ToList();
        }

        public static void Save(List<ShopItem> l) { Settings.Set("shopping", l.Count == 0 ? null : string.Join("\n", l.Take(Most).Select(x => (x.On ? "1|" : "0|") + x.Text))); }

        static bool Same(string a, string b) { return a.Equals(b, StringComparison.OrdinalIgnoreCase); }
        public static bool Has(string[] buy) { var l = Load(); return buy != null && buy.Length > 0 && buy.All(b => l.Any(x => Same(x.Text, b))); }

        // Puts them on the list, or takes them off when they're all on it. False: the list is full.
        public static bool Toggle(string[] buy)
        {
            var l = Load(); if (Has(buy)) l.RemoveAll(x => buy.Any(b => Same(x.Text, b)));
            else { var add = buy.Where(b => !l.Any(x => Same(x.Text, b))).ToList(); if (l.Count + add.Count > Most) return false; l.AddRange(add.Select(b => new ShopItem { Text = b })); }
            Save(l); return true;
        }

        public static string Title { get { int n = Load().Count; return n == 0 ? L.T("My shopping list") : L.T("My shopping list") + " (" + n + ")"; } }

        // One item with what it means. An item that isn't understood stays on the list, with a note.
        internal class Line { public ShopItem Item; public Found Part; public Offer Fit; public Cost Usd; }

        // Everything on the list, judged together, and what has to be right between the ticked ones.
        internal static List<Line> Judge(List<ShopItem> l, Adviser a, PartList p, out List<Finding> together)
        {
            var lines = l.Select(i => new Line { Item = i, Part = Ad.Read(i.Text, p).FirstOrDefault() }).ToList(); var on = lines.Where(x => x.Item.On && x.Part != null).Select(x => x.Part).ToList(); var plan = a.With(on);
            foreach (var x in lines)
            {
                // One that isn't ticked is judged as if it came with the ticked ones.
                x.Fit = x.Part == null ? new Offer { Title = x.Item.Text, Query = x.Item.Text, Fit = L.T("Not recognized"), FitSev = Sev.Info, Gain = "", Why = L.T("Cantos PC Tuner doesn't know what this is, so it can't check it.") } : a.For(x.Part, x.Item.On ? plan : a.With(new[] { x.Part }.Concat(on.Where(q => q.Key != x.Part.Key))), x.Item.Text);
                x.Usd = p.Price(x.Part, x.Item.Text);
            }
            together = a.Together(on); return lines;
        }

        // How much faster the PC gets with all the ticked parts.
        internal static List<Gain> Speeds(List<Line> lines, Adviser a) { return a.Gains(lines.Where(x => x.Item.On && x.Part != null && (x.Fit.FitSev != Sev.Bad || x.Part.Key == "power" || x.Part.Key == "cooler")).Select(x => x.Part)); }
        internal static string SpeedText(List<Line> lines, Adviser a) { string s = Pace.Line(Speeds(lines, a)); return s.Length == 0 ? "" : L.F("With everything on the list, this PC gets about this much faster: {0}.", s); }

        // What the ticked parts cost together, new. Null: no price known for any of them.
        internal static string Total(List<Line> lines, PartList p)
        {
            var on = lines.Where(x => x.Item.On).ToList(); var known = on.Where(x => x.Usd != null).ToList(); if (known.Count == 0) return null; int without = on.Count - known.Count;
            string s = L.F(on.Count == 1 ? "Price new: {0} ({1})." : "All together, new: {0} ({1}).", Cost.Of(known.Sum(x => x.Usd.Lo), known.Sum(x => x.Usd.Hi)).Range, p.PriceDay);
            return without == 0 ? s : s + " " + L.F(without == 1 ? "1 part has no price in the list and isn't counted." : "{0} parts have no price in the list and aren't counted.", without);
        }

        // ---- To print, to save or to paste ----

        static string H(string s) { return WebUtility.HtmlEncode(s ?? ""); }
        static string Tag(Sev s) { return s == Sev.Bad ? "bad" : s == Sev.Warn ? "warn" : s == Sev.Info ? "info" : "good"; }

        internal static string Html(List<Line> lines, List<Finding> together, string pc, string total = null, string speed = null)
        {
            var on = lines.Where(x => x.Item.On).ToList(); Sev worst; string say = Adviser.Verdict(on.Select(x => x.Fit.FitSev).Concat(together.Select(x => x.Sev)), on.Count, out worst);
            var sb = new StringBuilder(HtmlReport.Head(L.T("My shopping list")).Replace("</style>", ".box{display:inline-block;width:14px;height:14px;border:2px solid #5c6270;border-radius:3px}button{font:600 14px 'Segoe UI',sans-serif;padding:8px 18px;border:0;border-radius:8px;background:#0b5bb5;color:#fff;cursor:pointer;margin-top:14px}ul{margin:4px 0 0;padding-left:18px}@media print{button{display:none}}</style>"));
            sb.Append("<h1>" + H(L.T("My shopping list")) + "</h1><div class=\"sub\">" + H(L.F("Made by Cantos PC Tuner {0} on {1}", Updater.CurrentText, DateTime.Now.ToString("f", L.Culture))) + (pc.Length > 0 ? "<br>" + H(L.F("For this PC: {0}", pc)) : "") + "</div><button onclick=\"print()\">" + H(L.T("Print")) + "</button>");
            sb.Append("<p><span class=\"tag " + Tag(worst) + "\">" + H(say) + "</span></p><table><tr><th></th><th>" + H(L.T("Part")) + "</th><th>" + H(L.T("Does it fit?")) + "</th><th>" + H(L.T("Before you buy")) + "</th></tr>");
            foreach (var x in on)
                sb.Append("<tr><td><span class=\"box\"></span></td><td><b>" + H(x.Fit.Title) + "</b>" + (x.Part != null && Differs(x) ? "<br><span class=\"sub\">" + H(x.Item.Text) + "</span>" : "") + (x.Fit.Price != null ? "<br><span class=\"sub\">" + H(x.Fit.Price) + "</span>" : "") + "</td><td><span class=\"tag " + Tag(x.Fit.FitSev) + "\">" + H(x.Fit.Fit) + "</span><br>" + H(x.Fit.Why) + "</td><td>" + (x.Fit.Check.Count == 0 ? "" : "<ul>" + string.Concat(x.Fit.Check.Select(c => "<li>" + H(c) + "</li>")) + "</ul>") + "</td></tr>");
            sb.Append("</table>"); if (!string.IsNullOrEmpty(speed)) sb.Append("<p><b>" + H(speed) + "</b></p>"); if (total != null) sb.Append("<p><b>" + H(total) + "</b></p>");
            if (together.Count > 0) { sb.Append("<h2>" + H(L.T("Do they go together?")) + "</h2><table>"); foreach (var t in together) sb.Append("<tr><td><span class=\"tag " + Tag(t.Sev) + "\">" + H(t.Title) + "</span></td><td>" + H(t.Detail) + "</td></tr>"); sb.Append("</table>"); }
            return sb.Append("<p class=\"sub\">" + H(L.T(Adviser.Small_)) + "</p></main></body></html>").ToString();
        }

        // The user's own words are shown too when they say more than the name does.
        internal static bool Differs(Line x) { return x.Part != null && !Same(x.Item.Text, x.Part.Text) && !Same(x.Item.Text, x.Fit.Title) && !x.Fit.Title.EndsWith(x.Item.Text, StringComparison.OrdinalIgnoreCase); }

        internal static string AsText(List<Line> lines, List<Finding> together, string total = null, string speed = null)
        {
            var sb = new StringBuilder(); sb.AppendLine(L.T("My shopping list")); foreach (var x in lines.Where(x => x.Item.On)) sb.AppendLine("- " + (Differs(x) ? x.Item.Text : x.Fit.Title) + ": " + x.Fit.Fit + (x.Fit.Price == null ? "" : ". " + x.Fit.Price));
            if (!string.IsNullOrEmpty(speed)) sb.AppendLine(speed); if (total != null) sb.AppendLine(total);
            if (together.Count > 0) { sb.AppendLine(); foreach (var t in together) sb.AppendLine(t.Title + (t.Title.EndsWith("?") ? " " : ". ") + t.Detail); }
            return sb.ToString();
        }
    }

    // What both windows below have: the PC, the parts list, and what the buttons on a part do.
    class PartsDialog : CardDialog
    {
        protected readonly Adviser a; protected readonly PartList p;
        protected PartsDialog(string title, int width, Adviser a, PartList p) : base(title, width) { this.a = a; this.p = p; }
        protected virtual void Do(string what) { if (what.StartsWith("search:")) UpgradeTab.Browser(Lookup.Url(what.Substring(7))); }
        protected static Panel Mark(Sev s) { var c = Theme.For(s); var q = new Panel { Size = new Size(Ui.S(22), Ui.S(20)), BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(3), 0, 0) }; q.Controls.Add(new Label { Text = Theme.Glyph(c), Font = Theme.IconSmall, ForeColor = c, AutoSize = true, UseMnemonic = false, BackColor = Theme.Panel, AccessibleRole = AccessibleRole.Graphic }); return q; }
        protected static Label Line(string s, Font f, Color c, int left, int top, int w) { return new Label { UseMnemonic = false, Text = s, Font = f, ForeColor = c, AutoSize = true, MaximumSize = new Size(w, 0), BackColor = Theme.Panel, Margin = new Padding(Ui.S(left), Ui.S(top), 0, 0) }; }
        // The bars for what gets faster, with a line above them. Gone when there's nothing to say.
        protected static void Bars(FlowLayoutPanel to, string title, List<Gain> l, int width) { to.SuspendLayout(); Empty(to); bool any = l.Any(x => x.Pct != 0); if (any) { to.Controls.Add(Line(L.T(title), Theme.Base, Theme.Muted, 0, 0, width)); foreach (var b in SpeedBar.For(l, width, Theme.Panel)) { Ui.TipOn(b, L.T(UpgradePane.Speed_)); to.Controls.Add(b); } } to.Visible = any; to.ResumeLayout(true); }
        protected static void Empty(Control c) { var old = c.Controls.Cast<Control>().ToList(); c.Controls.Clear(); foreach (var x in old) x.Dispose(); }
    }

    // "Check a part I found": what somebody typed or pasted from an ad, whether it fits this PC and what it would change.
    class PartCheckDialog : PartsDialog
    {
        readonly TextBox box; readonly FlowLayoutPanel head, fast; readonly Label says, deal; readonly List<Control> cards = new List<Control>(); readonly Button list; internal List<Offer> Answers = new List<Offer>();

        public static void Open(IWin32Window owner, Adviser a, PartList p) { using (var d = new PartCheckDialog(a, p)) d.ShowDialog(owner); }

        internal PartCheckDialog(Adviser a, PartList p) : base("Check a part I found", 720, a, p)
        {
            head = Part("What does the ad say?", "Type or paste the name, or the whole ad. It says whether the part fits this PC, what you'd notice, and whether the price is fair when the ad has one in dollars. Nothing is sent anywhere.");
            box = new TextBox { Multiline = true, AcceptsReturn = false, ScrollBars = ScrollBars.Vertical, MaxLength = Ad.Most, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.Sub, Size = new Size(Inside, Ui.S(74)), Margin = new Padding(0, Ui.S(10), 0, 0), AccessibleName = L.T("What does the ad say?") }; Ui.DarkScroll(box);
            head.Controls.Add(box);
            var ex = Line(L.F("For example: {0}", "RTX 3070 8GB  ·  Ryzen 7 5800X3D  ·  2x16GB DDR4 3200  ·  Samsung 990 PRO 2TB  ·  B550 + 750W PSU"), Theme.Base, Theme.Muted, 0, 6, Inside); head.Controls.Add(ex);
            var go = Ui.Btn("Check it", (s, e) => Check(), true); var clear = Ui.Btn("Clear", (s, e) => { box.Text = ""; Check(); box.Focus(); }); Row(head, go, clear); AcceptButton = go; says = Says(head); deal = Says(head);
            fast = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(8), 0, 0), Visible = false }; head.Controls.Add(fast);
            list = Ui.Btn("My shopping list", (s, e) => { ShopDialog.Open(this, a, p); Again(); }); foot.Controls.Add(list); list.Text = Shop.Title;
            Shown += (s, e) => box.Focus(); Ready();
        }

        internal string Words { get { return box.Text; } set { box.Text = value; } }
        void Again() { list.Text = Shop.Title; if (box.Text.Trim().Length > 0) Check(); }

        internal void Check()
        {
            table.SuspendLayout(); foreach (var c in cards) { table.Controls.Remove(c); c.Dispose(); } cards.Clear(); Answers.Clear();
            string text = box.Text.Trim(); var found = Ad.Read(text, p);
            if (text.Length == 0) Tell(says, Sev.Info, "");
            else if (found.Count == 0) Tell(says, Sev.Warn, L.T("No part recognized. Type the name with its number, like RTX 3070 or i5-12400. It knows graphics cards, processors, motherboards, memory, drives, power supplies, coolers, Wi-Fi cards and screens."));
            else
            {
                var plan = a.With(found); bool whole = Ad.Whole(text, found);
                Answers = found.Select(x => a.For(x, plan, text)).ToList(); if (found.Count == 1 && Answers[0].Buy != null) { string own = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim(); if (own.Length <= 90) { var back = Ad.Read(own, p); if (back.Count == 1 && back[0].Name == found[0].Name) Answers[0].Buy = new[] { own }; } }   // the maker's name stays
                Tell(says, Sev.Info, whole ? L.T("This looks like a whole PC. Here is each part, as if you'd put it in yours. Whether the parts of a ready-made PC can move over isn't certain.") : found.Count > 1 ? L.F("{0} parts found. They're checked as if you buy them together.", found.Count) : "");
                foreach (var o in Answers)
                {
                    var c = UpgradePane.Card(o, Ui.S(720 - 32), Do, Theme.Panel); c.Margin = new Padding(0, 0, 0, Ui.S(10)); table.Controls.Add(c); cards.Add(c);
                }
            }
            Bars(fast, "How much faster this PC gets with all of it", found.Count > 1 ? a.Gains(found.Where((x, i) => Answers[i].FitSev != Sev.Bad)) : new List<Gain>(), Ui.S(500));
            Sev fair; string money = a.Deal(found, text, out fair); Tell(deal, fair, money ?? "");
            table.ResumeLayout(true);
        }
        internal string Price { get { return deal.Text; } }

        protected override void Do(string what) { if (what == "list") list.Text = Shop.Title; else base.Do(what); }
    }

    // "My shopping list": the parts, whether each fits, and whether they go together.
    class ShopDialog : PartsDialog
    {
        readonly FlowLayoutPanel parts, both, fast; readonly Label says, total; readonly Button print, copy; readonly string pc;
        internal List<Shop.Line> Lines = new List<Shop.Line>(); internal List<Finding> Together = new List<Finding>();

        public static void Open(IWin32Window owner, Adviser a, PartList p) { using (var d = new ShopDialog(a, p)) d.ShowDialog(owner); }

        internal ShopDialog(Adviser a, PartList p) : base("My shopping list", 780, a, p)
        {
            pc = a.Named; var head = Part("Does it all go together?", "Tick what you want to buy. The ticked parts are checked together: the board with the processor and the memory, and the power supply with everything. The list stays on this PC."); says = Says(head); total = Says(head); fast = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(8), 0, 0), Visible = false }; head.Controls.Add(fast);
            both = Part(null, null); parts = Part(null, null);
            print = Ui.Btn("Print or save", (s, e) => Print(), true); copy = Ui.Btn("Copy as text", (s, e) => { Lookup.Copy(Shop.AsText(Lines, Together, Shop.Total(Lines, p), Shop.SpeedText(Lines, a))); Tell(says, Sev.Good, L.T("Copied. Paste it into a message or a note.")); });
            foot.Controls.Add(print); foot.Controls.Add(copy); foot.Controls.Add(Ui.Btn("Add a part…", (s, e) => { PartCheckDialog.Open(this, a, p); Build(); }));
            Build(); Ready();
        }

        void Build()
        {
            var l = Shop.Load(); Lines = Shop.Judge(l, a, p, out Together); int w = Inside - Ui.S(30); var past = PriceLog.Load();
            table.SuspendLayout(); parts.SuspendLayout(); both.SuspendLayout(); Empty(parts); Empty(both);
            if (Lines.Count == 0) parts.Controls.Add(Line(L.T("The list is empty. Press “Add to my list” on a part under “What can I upgrade?”, or “Add a part…” below to type one yourself."), Theme.Base, Theme.Text, 0, 2, Inside));
            foreach (var x in Lines)
            {
                var line = x; var row = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, x == Lines[0] ? 0 : Ui.S(12), 0, 0) };
                var t = Tick("", x.Item.On); t.Text = x.Fit.Title; t.Font = Theme.Bold; t.Margin = Padding.Empty; t.MaximumSize = new Size(Inside, 0); row.Controls.Add(t);
                t.CheckedChanged += (s, e) => { line.Item.On = t.Checked; Shop.Save(Lines.Select(q => q.Item).ToList()); BeginInvoke((Action)(() => { if (!IsDisposed) Build(); })); };
                if (Shop.Differs(x)) row.Controls.Add(Line("“" + x.Item.Text + "”", Theme.Base, Theme.Muted, 24, 1, w));
                if (x.Fit.Price != null) row.Controls.Add(Line(x.Fit.Price, Theme.Base, Theme.Muted, 24, 1, w));
                List<PricePoint> old; Sev ps; string was = past.TryGetValue(x.Item.Text, out old) ? PriceLog.Say(old, out ps) : PriceLog.Say((List<PricePoint>)null, out ps); if (was.Length > 0) row.Controls.Add(Line(was, Theme.Base, ps == Sev.Info ? Theme.Muted : Theme.For(ps), 24, 1, w));
                var fit = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, BackColor = Theme.Panel, Margin = new Padding(Ui.S(24), Ui.S(2), 0, 0) }; fit.Controls.Add(Mark(x.Fit.FitSev)); fit.Controls.Add(Line(x.Fit.Fit, Theme.Bold, Theme.For(x.Fit.FitSev), 0, 2, w)); row.Controls.Add(fit);
                string quick = Pace.Line(x.Fit.Speeds); if (quick.Length > 0) row.Controls.Add(Line(L.F("This PC gets about this much faster: {0}.", quick), Theme.Base, Theme.Good, 24, 1, w));
                if (!string.IsNullOrEmpty(x.Fit.Why)) row.Controls.Add(Line(x.Fit.Why, Theme.Base, Theme.Text, 24, 1, w));
                foreach (var c in x.Fit.Check.Take(6)) row.Controls.Add(Line("•  " + c, Theme.Base, Theme.Text, 24, 1, w));
                var b = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(Ui.S(24), Ui.S(6), 0, 0) };
                b.Controls.Add(Stores.Button(Shop.Differs(x) ? x.Item.Text : x.Part != null ? x.Part.Text : x.Item.Text, x.Fit.Title, w)); b.Controls.Add(UpgradePane.Small(L.T("Search online"), x.Fit.Title, () => Do("search:" + (Shop.Differs(line) ? line.Item.Text : line.Fit.Query)), w)); b.Controls.Add(UpgradePane.Small(L.T("Remove"), x.Fit.Title, () => { Shop.Save(Lines.Where(q => q != line).Select(q => q.Item).ToList()); BeginInvoke((Action)(() => { if (!IsDisposed) Build(); })); }, w)); row.Controls.Add(b);
                parts.Controls.Add(row);
            }
            both.Visible = Together.Count > 0; bool first = true;
            foreach (var g in Together)
            {
                var fit = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(first ? 0 : 8), 0, 0) }; first = false; fit.Controls.Add(Mark(g.Sev)); fit.Controls.Add(Line(g.Title, Theme.Bold, Theme.For(g.Sev), 0, 2, w)); both.Controls.Add(fit);
                both.Controls.Add(Line(g.Detail, Theme.Base, Theme.Text, 22, 1, w));
            }
            var on = Lines.Where(x => x.Item.On).ToList(); Sev worst; string say = Adviser.Verdict(on.Select(x => x.Fit.FitSev).Concat(Together.Select(x => x.Sev)), on.Count, out worst);
            Bars(fast, "How much faster this PC gets with all of it", Shop.Speeds(Lines, a), Ui.S(500)); Tell(says, worst, on.Count == 0 ? "" : say); Tell(total, Sev.Info, Shop.Total(Lines, p) ?? ""); print.Enabled = copy.Enabled = on.Count > 0;
            both.ResumeLayout(true); parts.ResumeLayout(true); table.ResumeLayout(true);
        }

        internal string Print()
        {
            string path = HtmlReport.Keep(Shop.Html(Lines, Together, pc, Shop.Total(Lines, p), Shop.SpeedText(Lines, a)), L.T("Shopping list") + " " + DateTime.Now.ToString("yyyy-MM-dd HHmm") + ".html");
            Tell(says, Sev.Good, L.F("Saved, and open in your browser: {0}", path)); if (Power.Armed) Util.Open(path); return path;
        }
    }
}
