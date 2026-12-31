using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PCTuner
{
    // The other kinds of parts in "Compare parts side by side": drives, memory, power supplies, coolers and screens.
    partial class VersusDialog
    {
        class Thing : PartChoice { public Ssd Ssd; public int Gb, W, H, Hz; public PartList.Kit Kit; public Psu Psu; public CoolerModel Cooler; public ScreenModel Model; }
        static readonly string[] kinds = { "graphics", "processor", "drives", "memory", "power", "cooler", "screen" };
        internal static readonly string[] KindNames = { "Graphics cards", "Processors", "Drives", "Memory", "Power supplies", "Coolers", "Screens" };

        int Need { get { return Adviser.Watts(a.OwnCard ? a.Card : null, a.Cpu); } }
        string KindNow { get { return kinds[Math.Max(0, kind.SelectedIndex)]; } }

        List<PartChoice> Others(string k)
        {
            var l = new List<PartChoice>(); Action<Thing> add = t => { t.Part = t.Part ?? p.Part(t.Buy) ?? new Found { Key = k, Name = t.Text, Text = t.Buy }; l.Add(t); };
            if (k == "drives") foreach (var s in p.Ssds.OrderByDescending(s => s.Kind == "nvme").ThenByDescending(s => s.Mbs)) { var sizes = s.Usd == null || s.Usd.Count == 0 ? new[] { 1000 } : s.Usd.Keys.OrderBy(x => x).ToArray(); foreach (int gb in sizes) add(new Thing { Ssd = s, Gb = gb, Buy = PartList.SsdWords(s, gb), Text = s.Name + " " + Adviser.Tb(gb), Usd = s.Usd != null && s.Usd.ContainsKey(gb) ? s.Usd[gb] : null }); }
            else if (k == "memory") foreach (var m in p.Kits.Where(m => m.Form == (a.Lap ? "laptop" : "desktop")).OrderBy(m => m.Ddr).ThenBy(m => m.Gb)) add(new Thing { Kit = m, Gb = m.Gb, Buy = PartList.KitWords(2, m.Gb / 2, m.Ddr, a.Lap), Text = m.Gb + " GB " + m.Ddr + " (2 × " + m.Gb / 2 + ")", Usd = m.Usd });
            else if (k == "power") foreach (var s in p.Psus) foreach (int w in s.W) { string n = s.At(w); add(new Thing { W = w, Psu = PCTuner.Psu.Of(n, p), Buy = n, Text = n.IndexOf(w.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal) >= 0 ? n : n + " " + w + " W", Usd = s.Usd != null && s.Usd.ContainsKey(w) ? s.Usd[w] : null }); }
            else if (k == "cooler") foreach (var c in p.CoolerModels.OrderByDescending(c => c.Usd != null).ThenBy(c => c.Name)) add(new Thing { Cooler = c, Buy = PartList.CoolerWords(c.Name), Text = c.Name, Usd = c.Usd });
            else { foreach (var m in p.ScreenModels.OrderBy(m => m.H).ThenBy(m => m.W).ThenBy(m => m.Usd == null ? 9999 : m.Usd.Lo)) add(new Thing { Model = m, W = m.W, H = m.H, Hz = m.Hz, Buy = m.Buy, Text = m.Name, Usd = m.Usd }); foreach (var s in p.ScreenCosts.OrderBy(s => s.H).ThenBy(s => s.Hz)) add(new Thing { H = s.H, Hz = s.Hz, Buy = s.H + "p " + s.Hz + "Hz monitor", Text = s.H * 16 / 9 + " × " + s.H + ", " + s.Hz + " Hz", Usd = s.Usd }); }
            return l.GroupBy(x => x.Text).Select(g => g.First()).ToList();
        }

        // Three to start with: the ones that are the best value for this PC, not the first three of the list.
        string[] Starts(string k, List<PartChoice> l)
        {
            var t = l.Cast<Thing>().Where(x => x.Usd != null).ToList(); if (t.Count == 0) t = l.Cast<Thing>().ToList(); IEnumerable<Thing> best = t;
            if (k == "drives") best = t.Where(x => x.Gb == 1000).OrderBy(x => x.Ssd.Kind == "nvme" && x.Ssd.Pcie == (a.Pcie >= 5 ? 5 : 4) ? 0 : 1).ThenBy(x => x.Usd == null ? 9999 : x.Usd.Lo);
            else if (k == "memory") best = t.Where(x => x.Kit.Ddr == (a.Ddr ?? "DDR5") && x.Gb >= 16); else if (k == "power") { int need = Math.Max(550, Need); best = t.Where(x => x.W >= need && x.W <= need + 200).OrderBy(x => x.Usd == null ? 9999 : x.Usd.Lo); }
            else if (k == "screen" && p.ScreenModels.Count > 0) { var s = ScreenAdvice.For(p, 400, a.Use, "", a.CardI, a.Lap).Select(m => m.Name).ToList(); best = t.Where(x => s.Contains(x.Text)).OrderBy(x => s.IndexOf(x.Text)); }
            return best.Concat(t).Select(x => x.Text).Distinct().Take(3).ToArray();
        }

        void OtherRows(string k, List<PartChoice> l, int w)
        {
            var t = l.Cast<Thing>().ToList(); Action<Func<Thing, double>, string, bool> cost = null; cost = (many, name, high) => { if (!p.Priced || !t.Any(x => x.Usd != null)) return; Line("Price new", t.Select(x => x.Usd == null ? L.T("not known") : Cost.Big(x.Usd.Range)).ToArray(), Top(t.Select(x => x.Usd == null ? 0 : (double)x.Usd.Lo), false), w); if (many == null || t.Count(x => x.Usd != null) < 2) return; var each = t.Select(x => x.Usd == null ? 0 : (x.Usd.Lo + x.Usd.Hi) / 2.0 / many(x)).ToArray(); Line(name, each.Select(x => x <= 0 ? "–" : (L.Es ? "US$" : "$") + x.ToString("0.00", CultureInfo.InvariantCulture)).ToArray(), Top(each, false), w); };
            if (k == "drives")
            {
                if (t.All(x => x.Ssd.Mbs > 0)) Bars("Speed on paper", t.Select(x => x.Ssd.Mbs / (double)t[0].Ssd.Mbs).ToArray(), w);
                Line("Reads up to", t.Select(x => x.Ssd.Mbs > 0 ? L.F("{0} MB/s", x.Ssd.Mbs.ToString("#,0", L.Culture)) : "?").ToArray(), Top(t.Select(x => (double)x.Ssd.Mbs), true), w); Line("Size", t.Select(x => Adviser.Tb(x.Gb)).ToArray(), Top(t.Select(x => (double)x.Gb), true), w);
                Line("Goes into", t.Select(x => x.Ssd.Kind == "nvme" ? L.F("an M.2 slot (PCIe {0})", x.Ssd.Pcie) : L.T("a place for a 2.5-inch drive (SATA)")).ToArray(), null, w); cost(x => x.Gb / 100.0, "Price for each 100 GB", false); Line("What you notice", t.Select(x => L.T(x.Ssd.Kind == "sata" ? "Windows starts as fast as with the others. Big files copy slower." : x.Ssd.Pcie >= 5 ? "Only faster when you copy very big files. It gets warm: it wants a heat sink." : "Everything most people need, games too.")).ToArray(), null, w);
            }
            else if (k == "memory")
            {
                Line("Size", t.Select(x => x.Gb + " GB").ToArray(), Top(t.Select(x => (double)x.Gb), true), w); Line("Kind", t.Select(x => x.Kit.Ddr).ToArray(), null, w); cost(x => x.Gb, "Price for each GB", false);
                Line("Enough for", t.Select(x => L.T(x.Gb >= 64 ? "Long videos, 3D and several big programs at once." : x.Gb >= 32 ? "New games with other programs open, photos and video." : x.Gb >= 16 ? "Most games, and the web with many tabs." : "The web and letters.")).ToArray(), null, w);
            }
            else if (k == "power")
            {
                Line("Watts", t.Select(x => x.W.ToString(CultureInfo.InvariantCulture)).ToArray(), Top(t.Select(x => (double)x.W), true), w); Line("Badge for little waste", t.Select(x => x.Psu.Eff == null ? L.T("not known") : x.Psu.Eff == "none" ? L.T("none") : "80 PLUS " + x.Psu.Eff).ToArray(), null, w); Line("Warranty", t.Select(x => x.Psu.Years > 0 ? L.F("{0} years", x.Psu.Years) : L.T("not known")).ToArray(), Top(t.Select(x => (double)x.Psu.Years), true), w);
                Line("Cable for new graphics cards", t.Select(x => L.T(x.Psu.Plug == true ? "yes" : x.Psu.Plug == false ? "no" : "not known")).ToArray(), null, w); Line("Cables", t.Select(x => x.Psu.Mod == null ? L.T("not known") : L.T(x.Psu.Mod == "full" ? "all cables can be taken off" : x.Psu.Mod == "semi" ? "most cables can be taken off" : "fixed cables")).ToArray(), null, w); cost(x => x.W / 100.0, "Price for each 100 watts", false);
            }
            else if (k == "cooler") { Line("Kind", t.Select(x => L.T(x.Cooler.Kind == "water" ? "water cooler" : "air cooler")).ToArray(), null, w); Line("Height", t.Select(x => x.Cooler.Mm > 0 && x.Cooler.Kind != "water" ? x.Cooler.Mm + " mm" : "–").ToArray(), null, w); cost(null, null, false); }
            else
            {
                if (t.Any(x => x.Model != null)) { Line("Size", t.Select(x => x.Model == null ? "–" : L.F("{0} inches", x.Model.Inch.ToString("0.#", L.Culture))).ToArray(), null, w); Line("Kind of picture", t.Select(x => x.Model == null ? "–" : x.Model.Panel + (x.Model.Curve ? ", " + L.T("curved") : "")).ToArray(), null, w); } Line("Sharpness", t.Select(x => (x.W > 0 ? x.W : x.H * 16 / 9) + " × " + x.H).ToArray(), Top(t.Select(x => (double)x.H), true), w); Line("Pictures a second", t.Select(x => x.Hz.ToString(CultureInfo.InvariantCulture)).ToArray(), Top(t.Select(x => (double)x.Hz), true), w); cost(null, null, false);
                double card = a.CardI; if (card > 0) Line("New games with your graphics card", t.Select(x => { double want = 90 * Math.Pow(Math.Max(1, x.H * x.H / (1080.0 * 1080)), 0.8) * (x.Hz >= 120 ? 1.3 : 1); return L.T(card >= want ? "fine" : card >= want * 0.5 ? "with lower settings" : "too much for it"); }).ToArray(), null, w);
            }
            Fits(l, w);
        }

        string OtherVerdict(string k, List<PartChoice> l)
        {
            var t = l.Cast<Thing>().ToList(); var cheap = p.Priced ? t.Where(x => x.Usd != null).OrderBy(x => x.Usd.Lo).FirstOrDefault() : null; string low = cheap == null ? "" : " " + L.F("The cheapest is the {0}.", cheap.Text);
            if (k == "drives") return L.T(t.All(x => x.Ssd.Kind == "nvme") ? "In everyday use and in games nobody can tell these apart: take the cheaper one, or more space for the same money." : "The step from a hard disk to any of these is huge. Between them the difference is small.") + low;
            if (k == "memory") { var each = t.Where(x => x.Usd != null).OrderBy(x => x.Usd.Lo / (double)x.Gb).FirstOrDefault(); return L.F(a.Ddr == null ? "The memory has to be of the kind the board takes." : "This PC takes {0}. The other kind doesn't fit into its slots.", a.Ddr) + (each == null ? "" : " " + L.F("Most memory for the money: {0}.", each.Text)); }
            if (k == "power") { var good = t.OrderByDescending(x => x.Psu.Years).ThenBy(x => x.Usd == null ? 9999 : x.Usd.Lo).First(); return L.F("This PC needs one with about {0} watts.", Math.Max(450, Need)) + (good.Psu.Years > 0 ? " " + L.F("The {0} has the longest warranty: {1} years.", good.Text, good.Psu.Years) : "") + low; }
            if (k == "cooler") return L.T("A bigger cooler is quieter. Look at how much room your case has before you take a tall one.") + low; return L.T("More pictures a second look smoother in games. More lines make text and pictures sharper, but games get harder for the graphics card.") + low;
        }
    }
}
