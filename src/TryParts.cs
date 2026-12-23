using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace PCTuner
{
    // "Try parts together": pick one or several new parts and see how much faster this PC gets with all of them, what they
    // cost together and whether they go together. Nothing is bought or changed here.
    class TryPartsDialog : PartsDialog
    {
        readonly Dictionary<string, ComboBox> boxes = new Dictionary<string, ComboBox>(); readonly FlowLayoutPanel fast, both; readonly Label says, total, rest; readonly Button add, missing; bool filling;
        internal List<Gain> Speeds = new List<Gain>(); internal List<Finding> Together = new List<Finding>();
        const int Wide = 780, Left_ = 170;

        public static void Open(IWin32Window owner, Adviser a, PartList p) { using (var d = new TryPartsDialog(a, p)) d.ShowDialog(owner); }

        static string Label_(string k) { return k == "processor" ? "Processor" : k == "board" ? "Motherboard" : k == "graphics" ? "Graphics card" : k == "memory" ? "Memory" : k == "drives" ? "Drive for Windows" : k == "power" ? "Power supply" : "Processor cooler"; }

        // list: start with what's ticked on the shopping list.
        internal TryPartsDialog(Adviser a, PartList p, bool list = true) : base("Try parts together", Wide, a, p)
        {
            var top = Part("Which new parts?", a.Fixed ? "In a laptop, an all-in-one or a mini PC only the memory and the drive can be changed, and not in every model." : "Pick one part or several. Below you see how much faster this PC gets with all of them together, and whether they go together.");
            var mine = list ? Shop.Load().Where(x => x.On).Select(x => new { x.Text, f = Ad.Read(x.Text, p).FirstOrDefault() }).Where(x => x.f != null).ToList() : null;
            foreach (var k in Adviser.Picks)
            {
                var l = a.Stock(k); var own = mine == null ? null : mine.FirstOrDefault(x => x.f.Key == k); if (l.Count == 0 && own == null) continue; if (l.Count == 0) continue;
                string has = a.Has_(k); var c = Ui.Combo(300); c.Width = Inside - Ui.S(Left_); c.Items.Add(new PartChoice { Text = has.Length > 0 ? L.F("Keep: {0}", has) : L.T("Keep what's there") });
                int at = own == null ? 0 : l.FindIndex(x => x.Buy.Equals(own.Text, StringComparison.OrdinalIgnoreCase) || x.Part.Name == own.f.Name) + 1;
                if (own != null && at == 0) { l.Insert(0, new PartChoice { Buy = own.Text, Part = own.f, Usd = p.Price(own.f, own.Text), Text = L.F("From my shopping list: {0}", own.f.Name) }); at = 1; }
                foreach (var x in l) c.Items.Add(x); c.SelectedIndex = at; c.DropDownWidth = Math.Max(c.Width, Math.Min(Ui.S(900), c.Items.Cast<object>().Max(x => TextRenderer.MeasureText(x.ToString(), c.Font).Width) + Ui.S(30))); c.MaxDropDownItems = 16;
                var row = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(8), 0, 0) }; row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(Left_))); row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                var name = Line(L.T(Label_(k)), Theme.Bold, Theme.Text, 0, 5, Ui.S(Left_ - 10)); row.Controls.Add(name, 0, 0); c.AccessibleName = name.Text; c.Margin = Padding.Empty; row.Controls.Add(c, 1, 0); top.Controls.Add(row);
                boxes[k] = c; c.SelectedIndexChanged += (s, e) => { if (!filling) Again(); };
            }
            missing = Ui.Btn("Add what's still missing", (s, e) => Complete()); Ui.TipOn(missing, L.T("Picks a board, memory, a power supply or a cooler when the new parts can't work without them.")); var clear = Ui.Btn("Start again", (s, e) => Clear()); Row(top, missing, clear); missing.Visible = !a.Fixed && a.Brand == null; rest = Says(top);

            var low = Part("This PC with the new parts", null); says = Says(low);
            fast = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(8), 0, 0) }; low.Controls.Add(fast); total = Says(low); total.Font = Theme.Bold;
            both = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(6), 0, 0) }; low.Controls.Add(both);
            low.Controls.Add(Line(L.T(UpgradePane.Speed_), Theme.Base, Theme.Muted, 0, 10, Inside));
            add = Ui.Btn("Add to my shopping list", (s, e) => ToList(), true); foot.Controls.Add(add); Again(); Ready();
        }

        internal IEnumerable<PartChoice> Picked { get { return Adviser.Picks.Where(boxes.ContainsKey).Select(k => (PartChoice)boxes[k].SelectedItem).Where(x => x.Part != null); } }
        internal void Pick(string k, Func<PartChoice, bool> which) { var c = boxes[k]; int i = c.Items.Cast<PartChoice>().ToList().FindIndex(x => x.Part != null && which(x)); c.SelectedIndex = Math.Max(0, i); }
        internal List<PartChoice> Choices(string k) { return boxes.ContainsKey(k) ? boxes[k].Items.Cast<PartChoice>().Where(x => x.Part != null).ToList() : new List<PartChoice>(); }
        internal string Answer { get { return says.Text; } }
        internal string Money { get { return total.Text; } }
        internal string Missing_ { get { return rest.Text; } }
        internal Button Add_ { get { return add; } }

        void Again()
        {
            var l = Picked.ToList(); var parts = l.Select(x => x.Part).ToList(); table.SuspendLayout(); both.SuspendLayout(); Empty(both);
            Speeds = a.Gains(parts); Together = a.Together(parts); var plan = a.With(parts); var fits = l.Select(x => new { x, o = a.For(x.Part, plan, x.Buy) }).ToList();
            Sev worst; string say = Adviser.Verdict(fits.Select(x => x.o.FitSev).Concat(Together.Select(x => x.Sev)), l.Count, out worst);
            Tell(says, l.Count == 0 ? Sev.Info : worst, l.Count == 0 ? L.T("Pick a part above.") : say);
            Bars(fast, "How much faster this PC gets", Speeds, Inside); bool any = Speeds.Any(x => x.Pct != 0);
            if (l.Count > 0 && !any) { fast.Controls.Add(Line(L.T(Speeds.Count == 0 && parts.Any(x => x.Key != "power" && x.Key != "cooler") ? "How much faster can't be worked out: a part of this PC isn't in the parts list. Fill it in under My parts." : "The PC doesn't get faster with that."), Theme.Base, Theme.Text, 0, 0, Inside)); fast.Visible = true; }
            var known = l.Where(x => x.Usd != null).ToList(); int without = l.Count - known.Count;
            Tell(total, Sev.Info, known.Count == 0 || !p.Priced ? "" : L.F(l.Count == 1 ? "Price new: {0} ({1})." : "All together, new: {0} ({1}).", Cost.Of(known.Sum(x => x.Usd.Lo), known.Sum(x => x.Usd.Hi)).Range, p.PriceDay) + (without == 0 ? "" : " " + L.F(without == 1 ? "1 part has no price in the list and isn't counted." : "{0} parts have no price in the list and aren't counted.", without)));
            bool first = true; int w = Inside - Ui.S(24); Action<Sev, string, string> line = (sev, title, text) =>
            {
                var fit = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(first ? 0 : 7), 0, 0) }; first = false; fit.Controls.Add(Mark(sev)); fit.Controls.Add(Line(title, Theme.Bold, Theme.For(sev), 0, 2, w)); both.Controls.Add(fit);
                if (!string.IsNullOrEmpty(text)) both.Controls.Add(Line(text, Theme.Base, Theme.Text, 22, 1, w));
            };
            // What stands in the way of one part first, then what's between them. What fits needs no line of its own.
            foreach (var x in fits.Where(x => x.o.FitSev == Sev.Bad || x.o.FitSev == Sev.Warn)) line(x.o.FitSev, x.o.Title + ": " + x.o.Fit, x.o.Why);
            foreach (var t in Together) line(t.Sev, t.Title, t.Detail);
            both.Visible = !first; add.Enabled = l.Count > 0; missing.Enabled = l.Count > 0 && a.Missing(parts).Count > 0; Tell(rest, Sev.Info, missing.Enabled ? L.F("Still missing: {0}.", string.Join(", ", a.Missing(parts).Select(x => L.T(Label_(x.Part.Key)).ToLower(L.Culture)))) : "");
            both.ResumeLayout(true); table.ResumeLayout(true);
        }

        internal void Complete()
        {
            var more = a.Missing(Picked.Select(x => x.Part)); filling = true;
            foreach (var m in more)
            {
                ComboBox c; if (!boxes.TryGetValue(m.Part.Key, out c)) continue; int i = c.Items.Cast<PartChoice>().ToList().FindIndex(x => x.Buy == m.Buy); if (i < 0) { c.Items.Add(m); i = c.Items.Count - 1; }
                c.SelectedIndex = i;
            }
            filling = false; Again();
        }

        internal void Clear() { filling = true; foreach (var c in boxes.Values) c.SelectedIndex = 0; filling = false; Again(); }

        internal void ToList()
        {
            var l = Shop.Load(); int n = 0;
            foreach (var x in Picked.ToList())
            {
                if (l.Any(i => i.Text.Equals(x.Buy, StringComparison.OrdinalIgnoreCase))) { foreach (var i in l.Where(i => i.Text.Equals(x.Buy, StringComparison.OrdinalIgnoreCase))) i.On = true; continue; }
                if (l.Count >= Shop.Most) { Tell(says, Sev.Warn, L.F("The shopping list is full ({0} parts). Remove something first.", Shop.Most)); return; }
                l.Add(new ShopItem { Text = x.Buy }); n++;
            }
            Shop.Save(l); Tell(says, Sev.Good, L.T(n == 0 ? "They're on your shopping list already." : "Added to your shopping list."));
        }
    }
}
