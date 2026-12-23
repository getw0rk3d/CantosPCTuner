using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace PCTuner
{
    // The parts that decide how fast a PC is. Zero: not known.
    class Rig { public double Core, Work, Game, Card, Gb; public int Drive; }   // Drive, where Windows is: 1 hard disk, 2 simple storage, 3 SATA SSD, 4 NVMe SSD

    class Gain { public string Kind; public double Ratio; public int Pct { get { return Pace.Pct(Ratio); } } }

    // About how much faster a PC gets with other parts, in three things: games, heavy work and everyday use. The slowest part
    // decides: a strong graphics card brings little when the processor can't keep up. Rough numbers of our own (see Parts.cs).
    static class Pace
    {
        public static readonly string[] Kinds = { "games", "work", "everyday" };
        public static string Name(string k) { return k == "games" ? "Games" : k == "work" ? "Heavy work" : "Everyday use"; }

        static double Between(double x, params double[] at)
        {
            if (x <= at[0]) return at[1];
            for (int i = 2; i < at.Length; i += 2) if (x <= at[i]) return at[i - 1] + (at[i + 1] - at[i - 1]) * (x - at[i - 2]) / (at[i] - at[i - 2]);
            return at[at.Length - 1];
        }

        // sharp: how much more a screen asks of the graphics card than one with 1920 x 1080.
        public static double Games(Rig r, double sharp)
        {
            if (r.Card <= 0 || r.Game <= 0) return 0; double card = r.Card / Math.Max(0.5, sharp), chip = r.Game * 1.65;
            return Math.Pow(Math.Pow(card, -4) + Math.Pow(chip, -4), -0.25) * (r.Gb <= 0 ? 1 : Between(r.Gb, 4, 0.6, 8, 0.85, 12, 0.95, 16, 1, 32, 1.02));
        }

        public static double Work(Rig r) { return r.Work <= 0 ? 0 : r.Work * (r.Gb <= 0 ? 1 : Between(r.Gb, 4, 0.55, 8, 0.75, 16, 0.94, 32, 1, 64, 1.03)) * (r.Drive == 1 ? 0.88 : 1); }

        // Half of it is the processor, the rest is waiting for the drive, and for memory when there's too little.
        public static double Everyday(Rig r)
        {
            if (r.Core <= 0) return 0; double drive = r.Drive == 1 ? 4 : r.Drive == 2 ? 2 : r.Drive == 4 ? 0.93 : 1;
            return 1 / (0.6 * 100 / r.Core + 0.4 * drive + (r.Gb <= 0 ? 0 : Between(r.Gb, 4, 1.2, 8, 0.2, 12, 0.04, 16, 0)));
        }

        public static double Of(string kind, Rig r, double sharp) { return kind == "games" ? Games(r, sharp) : kind == "work" ? Work(r) : Everyday(r); }

        // To five percent: the numbers aren't better than that.
        public static int Pct(double ratio) { return (int)Math.Round((ratio - 1) * 20, MidpointRounding.AwayFromZero) * 5; }

        // "+45%", "+220% (3.2×)", "the same"
        public static string Say(double ratio)
        {
            int n = Pct(ratio); if (n == 0) return L.T("the same");
            return (n > 0 ? "+" : "\u2212") + Math.Abs(n).ToString(CultureInfo.InvariantCulture) + "%" + (ratio >= 1.95 ? " (" + ratio.ToString(ratio < 9.95 ? "0.0" : "0", CultureInfo.InvariantCulture) + "×)" : "");
        }

        // "Games +45%, heavy work +10%", for a text. "" when nothing changes.
        public static string Line(List<Gain> l) { var g = l == null ? new List<Gain>() : l.Where(x => x.Pct != 0).ToList(); return string.Join(", ", g.Select(x => L.T(Name(x.Kind)) + " " + Say(x.Ratio))); }
    }

    partial class Adviser
    {
        // How much more a screen asks of the graphics card than one with 1920 x 1080.
        internal double Sharp { get { if (sharp <= 0) sharp = Math.Pow(PowerFor(null).Screen, 0.8); return sharp; } }
        double sharp; Rig rigNow;
        internal Rig Now { get { return rigNow ?? (rigNow = RigOf(null)); } }

        DriveFacts WindowsDrive { get { var inside = f.Drives.Where(d => d.Bus != "USB" && d.Bus != "SD").ToList(); return inside.FirstOrDefault(d => d.Windows) ?? (inside.Count == 1 ? inside[0] : null); } }

        // This PC, or this PC with these parts in it. A new SSD counts as the one Windows is moved to.
        internal Rig RigOf(IEnumerable<Found> with)
        {
            var l = (with ?? new Found[0]).ToList(); var n = With(l); var d = WindowsDrive; int drive = d == null ? 0 : d.Media == 3 ? 1 : d.Bus == "MMC" ? 2 : d.Bus == "NVMe" ? 4 : d.Media == 4 ? 3 : 0;
            foreach (var x in l.Where(x => x.Key == "drives")) drive = Math.Max(drive, x.Kind == "nvme" ? 4 : x.Kind == "sata" || x.Kind == "m2sata" || x.Kind == "ssd" ? 3 : 0);
            return new Rig { Core = Math.Max(0, n.Cpu.Core), Work = n.Cpu.Core > 0 ? n.Cpu.Work : 0, Game = n.Cpu.Core > 0 ? n.Cpu.Game : 0, Card = n.HasCard || n.NewCpu == null ? (n.NewCard == null && unknownCard ? 0 : n.CardI) : 0, Gb = Math.Round(RamWith(n)), Drive = drive };
        }

        // What gets faster with these parts, the main use first. Empty: it can't be worked out, or they have nothing to do with speed.
        internal List<Gain> Gains(IEnumerable<Found> with)
        {
            var l = with.Where(x => x != null).ToList(); var r = new List<Gain>(); if (!l.Any(x => Fast.Contains(x.Key))) return r;
            var a = Now; var b = RigOf(l); double sharp = Sharp;
            foreach (var k in Pace.Kinds.OrderBy(k => k == use ? 0 : 1)) { double x = Pace.Of(k, a, sharp), y = Pace.Of(k, b, sharp); if (x > 0 && y > 0) r.Add(new Gain { Kind = k, Ratio = y / x }); }
            return r;
        }
        static readonly string[] Fast = { "processor", "graphics", "memory", "drives", "board" };

        // Only what changes, and what the PC is used for. Nothing for a part that doesn't fit: it wouldn't get faster by it.
        List<Gain> Shown(Offer o, IEnumerable<Found> with) { if (o.FitSev == Sev.Bad) return new List<Gain>(); var l = Gains(with); return l.Where(g => g.Pct != 0 || g.Kind == use && l.Any(x => x.Pct != 0)).ToList(); }

        void PutSpeeds(List<Upgrade> l) { foreach (var u in l) foreach (var o in u.Offers) if (o.Buy != null) o.Speeds = Shown(o, o.Buy.Select(p.Part)); }
    }

    partial class PartList
    {
        // What the words on a shopping list mean. Read once: the same ones come back all the time.
        internal Found Part(string buy) { Found x; lock (parts) if (parts.TryGetValue(buy, out x)) return x; x = Ad.Read(buy, this).FirstOrDefault(); lock (parts) parts[buy] = x; return x; }
        readonly Dictionary<string, Found> parts = new Dictionary<string, Found>(StringComparer.Ordinal);
    }

    // One line: "Games", a bar, "+45%". The gray part is the PC now, the green part is what comes with the new parts;
    // what gets lost is orange.
    class SpeedBar : Control
    {
        readonly string name, value; readonly double now, then; readonly int label, right; readonly Color shade;

        // most: the longest bar beside this one, so they can be compared.
        public SpeedBar(string name, double ratio, double most, int width, Color back, Font font = null, string say = null)
        {
            this.name = name; value = say ?? Pace.Say(ratio); double whole = Math.Max(1, most); now = Math.Min(1, 1 / whole); then = Math.Min(1, ratio / whole); int n = Pace.Pct(ratio);
            shade = n > 0 ? Theme.Good : n < 0 ? Theme.Warn : Theme.Muted; DoubleBuffered = true; SetStyle(ControlStyles.Selectable, false); TabStop = false; BackColor = back; ForeColor = Theme.Text; Font = font ?? Theme.Base;
            label = name.Length == 0 ? 0 : Pace.Kinds.Max(k => TextRenderer.MeasureText(L.T(Pace.Name(k)), Font).Width) + Ui.S(6); if (name.Length > 0) label = Math.Max(label, Math.Min(width / 3, TextRenderer.MeasureText(name, Font).Width + Ui.S(6))); width -= Ui.S(3); right = TextRenderer.MeasureText("+888% (8.8×)", new Font(Font, FontStyle.Bold)).Width + Ui.S(4);
            Size = new Size(width, Font.Height + Ui.S(6)); Margin = new Padding(Ui.S(3), Ui.S(2), 0, 0); AccessibleRole = AccessibleRole.StaticText; AccessibleName = name + ": " + value; Text = AccessibleName;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor); int h = Ui.S(10), top = (Height - h) / 2, w = Width - label - right - Ui.S(8);
            TextRenderer.DrawText(g, name, Font, new Rectangle(0, 0, label, Height), ForeColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            if (w > Ui.S(20))
            {
                int a = (int)(w * now), b = (int)(w * then);
                using (var old = new SolidBrush(Theme.Muted)) g.FillRectangle(old, label, top, Math.Min(a, b), h);
                if (b > a) using (var up = new SolidBrush(shade)) g.FillRectangle(up, label + a, top, b - a, h);
                if (a > b) using (var down = new Pen(shade)) g.DrawRectangle(down, label + b, top, Math.Max(1, a - b - 1), h - 1);
            }
            using (var bold = new Font(Font, FontStyle.Bold)) TextRenderer.DrawText(g, value, bold, new Rectangle(Width - right, 0, right, Height), shade == Theme.Muted ? Theme.Muted : shade, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        // The bars for a part, under each other.
        public static IEnumerable<SpeedBar> For(List<Gain> l, int width, Color back, Font font = null) { double most = l.Count == 0 ? 1 : l.Max(x => x.Ratio); return l.Select(x => new SpeedBar(L.T(Pace.Name(x.Kind)), x.Ratio, most, width, back, font)); }
    }
}
