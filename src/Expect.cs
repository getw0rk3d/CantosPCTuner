using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace PCTuner
{
    // One thing that was measured, next to what these parts should reach.
    class Expected
    {
        public string What, Now, Should, Say = ""; public double Share; public Sev Sev; public List<string> Try = new List<string>();   // Share: of what it should be, 1 = just right. 0: not measured
    }

    // "Is my PC as fast as it should be?": the results of the speed test and the graphics card test, against what the same
    // parts normally reach. The numbers behind it are our own rough ones, so a little less is nothing to worry about.
    static class Expect
    {
        static string Points(double v) { return L.F("{0} points", v.ToString("#,0", L.Culture)); }
        static string Mb(double v) { return L.F("{0} MB/s", v.ToString("#,0", L.Culture)); }

        // The newest run on a drive that counts: plugged in, and with little else running.
        internal static SpeedMark Latest(List<SpeedMark> l, Func<SpeedMark, bool> which) { return l.Where(m => !m.Battery && which(m)).OrderByDescending(m => m.When).FirstOrDefault(); }

        static Expected Row(string what, double now, double should, Func<double, string> show, bool laptop)
        {
            double share = now / should, ok = laptop ? 0.72 : 0.85, low = laptop ? 0.5 : 0.7;   // the same chip does less in a thin laptop
            var r = new Expected { What = what, Now = show(now), Should = L.F("about {0}", show(should)), Share = share, Sev = share >= ok ? Sev.Good : share >= low ? Sev.Info : Sev.Warn };
            r.Say = L.T(share >= 1.15 ? "Faster than usual for this part." : share >= ok ? "Just as it should be." : share >= low ? "A bit less than usual." : "Clearly less than this part can do."); return r;
        }

        // gpu: points of the graphics card test, 0 when it wasn't run.
        public static List<Expected> Rows(Adviser a, PcFacts f, PartList p, List<SpeedMark> marks, double gpu)
        {
            var l = new List<Expected>(); var known = Ad.Known("Core i7-10700K", p); var card = p.Cards.FirstOrDefault(c => c.Name == "RTX 4070 SUPER"); bool lap = a.Laptop;
            var m = Latest(marks, x => x.One.HasValue && x.All.HasValue);
            if (m == null) l.Add(new Expected { What = "Processor, one core", Say = L.T("Not measured yet.") }); 
            else if (a.Cpu.Core <= 0 || known.Core <= 0) l.Add(new Expected { What = "Processor, one core", Now = Points(m.One.Value), Say = L.T("This part isn't in the list, so there's nothing to compare with.") });
            else
            {
                var one = Row("Processor, one core", m.One.Value, 1000 * a.Cpu.Core / known.Core, Points, lap); var all = Row("Processor, all cores", m.All.Value, 1000 * a.Cpu.Work / known.Work, Points, lap); l.Add(one); l.Add(all);
                if (one.Sev != Sev.Good) one.Try.AddRange(new[] { "Close other programs, wait a minute and test again. That alone is often it.", "Look at the power plan: under Windows tidy-up, “Balanced” or higher, not Power saver.", lap ? "Plug the laptop in, and set Windows' power mode to Best performance." : "Update the BIOS if the board is new or the processor was changed." });
                if (all.Sev != Sev.Good) all.Try.AddRange(new[] { "All cores together make the most heat. Clean the dust from the fans and the cooler, and check that every fan turns.", lap ? "Put the laptop on something hard, not on a bed: it breathes from below." : "Is the cooler small, or older than 5 years? New thermal paste or a better cooler helps.", "Run the stress test: it shows whether the processor slows down when it gets warm." });
            }
            if (gpu <= 0) l.Add(new Expected { What = "Graphics card", Say = L.T("Not measured yet.") });
            else if (a.Card == null || a.Card.I < 20 || card == null) l.Add(new Expected { What = "Graphics card", Now = Points(gpu), Say = L.T("This part isn't in the list, so there's nothing to compare with.") });
            else
            {
                var g = Row("Graphics card", gpu, 1000.0 * a.Card.I / card.I, Points, lap); l.Add(g);
                if (g.Sev != Sev.Good) g.Try.AddRange(new[] { "Get the newest driver: This PC, Download drivers.", lap ? "Plug the laptop in: on the battery the graphics card gets half the power. Many makers have a program with a performance mode." : "Check that every power plug of the card is in, each with its own cable from the power supply.", "Run the graphics card test for a few minutes: it shows the temperature. Above 85 °C it slows itself down.", lap ? "Some laptops give the same card less power than others. That can't be changed." : "The card belongs in the top long slot of the board. In a lower one it often runs at a quarter of the speed." });
            }
            var ram = f.Ram.Where(r => r.Speed > 0).ToList(); int runs = ram.Select(r => r.Speed).DefaultIfEmpty(0).Min(), can = ram.Select(r => r.Rated).Where(r => r > 0).DefaultIfEmpty(0).Min();
            if (runs > 0)
            {
                bool slow = can > runs * 1.05, one = f.Ram.Count == 1 && !lap; var r = new Expected { What = "Memory", Now = runs + " MT/s", Should = can > 0 ? Math.Max(can, runs) + " MT/s" : "", Share = can > 0 ? Math.Min(1, runs / (double)can) : 1, Sev = slow || one ? Sev.Info : Sev.Good, Say = L.T(slow ? "It runs slower than what it's sold for." : one ? "Its speed is right, but one stick works at half the width of two." : "Just as it should be.") };
                if (slow) r.Try.Add("Turn on XMP or EXPO in the BIOS: the setting that lets memory run at the speed on its box. Gaming, Check-up says how."); if (one) r.Try.Add("A second stick of the same kind makes games and heavy work faster. See What can I upgrade?."); l.Add(r);
            }
            foreach (var g in marks.Where(x => x.Read.HasValue && !x.Battery && x.Kind != "USB drive").GroupBy(x => x.Drive + "|" + x.Kind).Select(g => g.OrderByDescending(x => x.When).First()).OrderBy(x => x.Drive).Take(4))
            {
                double least = g.Kind == "NVMe SSD" ? 1800 : g.Kind == "SSD" ? 450 : g.Kind == "Hard disk" ? 110 : 0; if (least == 0) continue; double v = g.Read.Value, share = v / least;
                var r = new Expected { What = L.F("Drive {0}", g.Drive), Now = Mb(v), Should = L.F("{0} or more", Mb(least)), Share = Math.Min(1.5, share), Sev = share >= 0.95 ? Sev.Good : share >= 0.6 ? Sev.Info : Sev.Warn, Say = L.T(g.Kind) + ". " + L.T(share >= 0.95 ? "Just as it should be." : share >= 0.6 ? "A bit less than usual." : "Clearly less than this part can do.") };
                if (r.Sev != Sev.Good) r.Try.AddRange(g.Kind == "Hard disk" ? new[] { "A hard disk that got slow can be a sign of wear: look at Disk space, Drive health, and back up your files.", "The end of a full hard disk is slower than its beginning." } : new[] { "An SSD that's nearly full writes and reads slower. Keep about 15% free.", g.Kind == "NVMe SSD" ? "An NVMe SSD in the slower M.2 slot runs at half its speed or less. The board's manual says which slot is the fast one." : "It may hang on an old SATA port. The board's manual says which ones are the fast ones.", "Repair, Optimize drives does what Windows does weekly, now." });
                l.Add(r);
            }
            if (!marks.Any(x => x.Read.HasValue)) l.Add(new Expected { What = "Drives", Say = L.T("Not measured yet.") });
            return l;
        }

        public static string Verdict(List<Expected> l, out Sev sev)
        {
            var on = l.Where(x => x.Share > 0).ToList(); int slow = on.Count(x => x.Sev == Sev.Warn), bit = on.Count(x => x.Sev == Sev.Info); sev = slow > 0 ? Sev.Warn : bit > 0 ? Sev.Info : Sev.Good;
            if (on.All(x => x.What == "Memory")) { sev = Sev.Info; return L.T("Run the two tests below first: together they take about a minute."); }
            return slow > 0 ? L.F(slow == 1 ? "One part is clearly slower than it should be: {0}." : "Some parts are clearly slower than they should be: {0}.", string.Join(", ", on.Where(x => x.Sev == Sev.Warn).Select(x => L.T(x.What)))) : bit > 0 ? L.F("Nearly. A little can be won here: {0}.", string.Join(", ", on.Where(x => x.Sev == Sev.Info).Select(x => L.T(x.What)))) : L.T("Yes. Every part that was measured is as fast as it should be.");
        }

        internal static string AsText(List<Expected> l, string verdict) { return string.Join("\r\n", new[] { L.T("Is my PC as fast as it should be?"), verdict }.Concat(l.Select(x => "- " + L.T(x.What) + ": " + (x.Now == null ? "" : x.Now + (string.IsNullOrEmpty(x.Should) ? "" : " (" + L.F("should be {0}", x.Should) + ")") + ". ") + x.Say))); }
    }

    class ExpectDialog : PartsDialog
    {
        readonly PcFacts f; readonly Label says; readonly FlowLayoutPanel list; internal List<Expected> Rows = new List<Expected>();
        internal static Func<List<SpeedMark>> Marks = () => Speed.Load();        // the self-test and the pictures put their own here
        internal static Func<Adviser, double> Gpu = a => { var d = GpuBench.Load(); var k = d.Where(x => a.CardName != null && ThisPc.Clean(x.Key).IndexOf(ThisPc.Clean(a.Card == null ? a.CardName : a.Card.Name), StringComparison.OrdinalIgnoreCase) >= 0).Select(x => x.Value).DefaultIfEmpty(0).Max(); return k <= 0 ? 0 : GpuBench.Points(k); };

        public static void Open(IWin32Window owner, PcFacts f, PartList p) { using (var d = new ExpectDialog(f, p)) d.ShowDialog(owner); }

        internal ExpectDialog(PcFacts f, PartList p) : base("Is my PC as fast as it should be?", 780, new Adviser(f, p, Settings.Get("upgradeUse")), p)
        {
            this.f = f; var top = Part("Is my PC as fast as it should be?", "Compares what the tests measured with what the same parts normally reach. When something is slower, it says what usually helps."); says = Says(top);
            Row(top, Ui.Btn("Test the processor and the drive", (s, e) => { SpeedDialog.Open(this); Again(); }, true), Ui.Btn("Test the graphics card", (s, e) => { GpuDialog.Open(this); Again(); }));
            list = Part(null, null); foot.Controls.Add(Ui.Btn("Copy as text", (s, e) => { Lookup.Copy(Expect.AsText(Rows, says.Text)); })); Again(); Ready();
        }

        internal string Answer { get { return says.Text; } }

        internal void Again()
        {
            Rows = Expect.Rows(a, f, p, Marks(), Gpu(a)); Sev sev; string v = Expect.Verdict(Rows, out sev); Tell(says, sev, v); table.SuspendLayout(); list.SuspendLayout(); Empty(list); double most = Math.Max(1.1, Rows.Max(x => x.Share));
            foreach (var x in Rows)
            {
                list.Controls.Add(Line(L.T(x.What), Theme.Bold, Theme.Text, 0, x == Rows[0] ? 0 : 14, Inside));
                if (x.Share > 0) { var b = new SpeedBar("", x.Share, most, Inside - Ui.S(20), Theme.Panel, null, Math.Round(x.Share * 100).ToString(CultureInfo.InvariantCulture) + "%"); list.Controls.Add(b); }
                list.Controls.Add(Line((x.Now == null ? "" : x.Now + (string.IsNullOrEmpty(x.Should) ? "" : ", " + L.F("should be {0}", x.Should)) + ". ") + x.Say, Theme.Base, x.Share > 0 ? Theme.For(x.Sev == Sev.Info ? Sev.Warn : x.Sev) : Theme.Muted, 0, 2, Inside));
                foreach (var t in x.Try) list.Controls.Add(Line("•  " + L.T(t), Theme.Base, Theme.Text, 10, 2, Inside - Ui.S(12)));
            }
            list.ResumeLayout(true); table.ResumeLayout(true);
        }
    }
}
