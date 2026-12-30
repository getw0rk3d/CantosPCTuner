using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Windows.Forms;

namespace PCTuner
{
    class GuideStep { public string Title, Text, Pic; public bool Mind; }   // Mind: what goes wrong most often, shown in the warning color
    class Guide { public string Id, Name, Time, Tools; public List<GuideStep> Steps = new List<GuideStep>(); }

    // "How do I put it in?": changing a part, step by step, with simple drawings of our own.
    static partial class Guides
    {
        static GuideStep S(string pic, string title, string text, bool mind = false) { return new GuideStep { Pic = pic, Title = title, Text = text, Mind = mind }; }

        static readonly GuideStep Off = S("off", "Turn it off and unplug it", "Shut Windows down (not sleep). Turn the switch at the back to O, pull the plug, then hold the power button for 5 seconds: that empties what's left inside.");
        static readonly GuideStep Touch = S("touch", "Touch bare metal", "Put a hand on the metal of the case before you touch a part, and again now and then. It takes the static electricity off you, which can kill a part without you noticing.");
        static readonly GuideStep Side = S("side", "Take the side off", "Lay the PC on its side. Two screws at the back hold the panel you need: the left one, seen from the front. Slide it back, then lift it. Glass ones often open with a handle or four thumb screws.");

        public static readonly List<Guide> All = new List<Guide>
        {
            new Guide { Id = "memory", Name = "Memory", Time = "15 minutes", Tools = "A screwdriver for the case. Nothing else.", Steps = {
                S(null, "Is it the right kind?", "“What can I upgrade?” says which kind this PC takes (DDR4 or DDR5) and how much. The kinds can't be mixed, and the notch is in another place, so the wrong one doesn't go in."), Off, Touch, Side,
                S("slots", "Find the right slots", "The long narrow slots beside the processor. With two sticks, use the second and the fourth, counted from the processor: that's where they work together. With four, fill them all."),
                S("stick", "Press it in", "Open the clips at the ends of the slot. Turn the stick so that its notch is over the bump in the slot. Press on both ends with your thumbs until the clips snap shut. It takes more force than you'd expect."),
                S("check", "Look whether it's there", "Close the case, plug it in and start it. The first start can take a few minutes with a dark screen: the board is getting to know the memory. This PC shows how much there is, and whether it runs at full speed."),
                S(null, "Does the screen stay dark?", "After 10 minutes, turn it off and press each stick in again. Then try with one stick only. Most of the time one just wasn't in all the way.", true) } },
            new Guide { Id = "m2", Name = "M.2 SSD (a small stick)", Time = "20 minutes", Tools = "A small cross-head screwdriver. The tiny screw is in the box of the board, or already in it.", Steps = {
                S(null, "First, a copy of your files", "Putting in a second SSD leaves the old one as it is. If the new one should replace the drive with Windows, open “Move to a new SSD” first."), Off, Touch, Side,
                S("m2slot", "Find the slot", "A short slot lying flat on the board, often under a metal cover. The one closest to the processor is usually the fastest. The board's manual says which SSD goes where, and whether a SATA socket turns off when you use it."),
                S("m2in", "Slide it in, then press it down", "Slide the SSD in at an angle until its gold contacts are gone. Press the other end flat and fix it with the screw, not too tight. If there's a metal cover, take the film off its soft pad and put it back on."),
                S("check", "Tell Windows about it", "A new SSD is empty and doesn't show up in File Explorer by itself. Right-click Start, open Disk Management, say OK to GPT, then right-click the black bar and choose New Simple Volume."),
                S(null, "It isn't in Disk Management?", "Take it out and slide it in again. If it still isn't there, look in the BIOS: some slots only take SATA or only NVMe, and some are off until a setting is changed.", true) } },
            new Guide { Id = "sata", Name = "2.5-inch SSD or hard disk", Time = "20 minutes", Tools = "A screwdriver and a SATA cable. SSDs often come without one.", Steps = {
                S(null, "First, a copy of your files", "Putting in a second SSD leaves the old one as it is. If the new one should replace the drive with Windows, open “Move to a new SSD” first."), Off, Touch, Side,
                S(null, "Put it in its place", "Many cases have a holder for it behind the board or near the front. An SSD has no moving parts, so any place where it can't slip is fine. A hard disk needs all four screws."),
                S("sata", "Two cables", "The wide one brings power from the power supply, the narrow one goes to a SATA socket on the board. Both have an L-shape inside, so they only fit one way. Don't use force."),
                S("check", "Tell Windows about it", "A new SSD is empty and doesn't show up in File Explorer by itself. Right-click Start, open Disk Management, say OK to GPT, then right-click the black bar and choose New Simple Volume.", true) } },
            new Guide { Id = "graphics", Name = "Graphics card", Time = "30 minutes", Tools = "A cross-head screwdriver.", Steps = {
                S(null, "Measure and count first", "Is there room for its length? Does the power supply have enough watts and the right plugs? Put the card on “My shopping list”: it checks both when you filled in your case and power supply."), Off, Touch, Side,
                S("cardout", "Take the old one out", "Pull the power plugs out of the card, holding the plug and not the cable. Undo the one or two screws at the back. Push down the small latch at the end of the slot, then pull the card straight up."),
                S("cardin", "Put the new one in", "Use the top long slot: the others are slower. Hold the card over it and press evenly until the latch clicks. Put the screws back in, so it doesn't hang on the slot alone."),
                S("power", "Give it power", "Every power socket on the card has to be filled. Give each one its own cable from the power supply, not two plugs from the same cable. Push until it clicks, and don't bend it sharply right behind the plug."),
                S("screen", "The screen goes into the card", "Plug the screen into the card, not into the sockets of the board. That's the most frequent mistake: the PC works, but the new card does nothing.", true),
                S("check", "Get the driver", "Windows shows a picture right away, at first a coarse one. Then get the newest driver: This PC, Download drivers. Going from NVIDIA to AMD or back? “Clean graphics driver” helps when something is odd afterwards.") } },
            new Guide { Id = "power", Name = "Power supply", Time = "1 hour", Tools = "A cross-head screwdriver, and your phone for pictures.", Steps = {
                S(null, "Take pictures first", "Photograph the inside from several sides before you pull a single plug. That's the best manual there is for putting it back together. Never open the power supply itself: it stays dangerous for a long time after it's unplugged.", true), Off, Touch, Side,
                S("cables", "Pull out all its cables", "The wide one of the board (24 pins), the one beside the processor (4 or 8), those of the graphics card and of every drive. Press the small clip while you pull."),
                S("psu", "Change it", "Four screws at the back of the case hold it. Put the new one in the same way round: the fan faces the holes with the dust filter, usually down."),
                S("cables", "Plug the new one in", "Only use the cables from the new box. The old ones look the same, but the pins behind them can be different, and that kills drives and boards. The plugs for the processor (CPU) and the graphics card (PCIe) look alike too: read what's on them.", true),
                S("check", "Start it", "Switch at the back to I, then the power button. If nothing happens, look at the plug beside the processor first: it's the one people forget.") } },
            new Guide { Id = "laptop", Name = "Memory or SSD in a laptop", Time = "30 minutes", Tools = "A small cross-head screwdriver, and something flat of plastic, like an old bank card.", Steps = {
                S(null, "Can yours be opened?", "In many thin laptops the memory is soldered. “What can I upgrade?” says what it knows about yours. Search for its model with the word “teardown” and watch a video first: every one opens in another way."),
                S("off", "Turn it off, all the way", "Shut Windows down and pull out the charger. Some have a setting in the BIOS that turns the battery off for repairs: use it. If not, unplug the battery inside as the first thing.", true), Touch,
                S("under", "Open the bottom", "Undo all screws, and look under the rubber feet too. Remember which one was where: they can be of different lengths. Go around the edge with the plastic card until the clips let go. Don't use force."),
                S("sodimm", "Memory: at an angle, then down", "Push the two clips outward and the old stick jumps up. Slide the new one in at an angle, until its contacts are nearly gone, and press it down until it clicks."),
                S("m2in", "SSD: at an angle, then the screw", "Slide it in at an angle, press it flat and put the screw in. Look at the length: most take 2280 (80 mm), some only 2230 or 2242."),
                S("check", "Close it and start", "The first start can take a few minutes. If it doesn't start, plug the charger in: some only wake up with it after the battery was unplugged.") } },
        };
        static Guides() { All.AddRange(More()); }

        static string H(string s) { return WebUtility.HtmlEncode(s ?? ""); }
        internal static string Html(Guide g)
        {
            var sb = new StringBuilder(HtmlReport.Head(L.T(g.Name)).Replace("</style>", "button{font:600 14px 'Segoe UI',sans-serif;padding:8px 18px;border:0;border-radius:8px;background:#0b5bb5;color:#fff;cursor:pointer;margin-top:14px}img{max-width:420px;display:block;margin:8px 0}h2{break-after:avoid}section{break-inside:avoid}@media print{button{display:none}}</style>")); sb.Append("<h1>" + H(L.F("Putting it in: {0}", L.T(g.Name))) + "</h1><div class=\"sub\">" + H(L.F("Takes about {0}.", L.T(g.Time)) + " " + L.T(g.Tools)) + "</div><button onclick=\"print()\">" + H(L.T("Print")) + "</button>"); int i = 0;
            foreach (var s in g.Steps) { sb.Append("<section><h2>" + ++i + ". " + H(L.T(s.Title)) + "</h2><p>" + H(L.T(s.Text)) + "</p>"); if (s.Pic != null) using (var b = GuidePic.Picture(s.Pic, 880, 380, true)) using (var m = new MemoryStream()) { b.Save(m, System.Drawing.Imaging.ImageFormat.Png); sb.Append("<img alt=\"" + H(L.T(s.Title)) + "\" src=\"data:image/png;base64," + Convert.ToBase64String(m.ToArray()) + "\">"); } sb.Append("</section>"); }
            return sb.Append("</main></body></html>").ToString();
        }
    }

    // A simple drawing for a step. All of them are made for 440 x 190 and drawn at any size.
    class GuidePic : Control
    {
        readonly string pic; public GuidePic(string p, int w) { pic = p; Size = new Size(w, w * 190 / 440); DoubleBuffered = true; BackColor = Theme.Panel2; AccessibleRole = AccessibleRole.Graphic; }
        protected override void OnPaint(PaintEventArgs e) { Draw(e.Graphics, pic, Width, Height, Theme.Panel2, Theme.Text, Theme.Muted, Theme.Border, Theme.Accent, Theme.Good, Theme.Bad); }
        internal static Bitmap Picture(string pic, int w, int h, bool print) { var b = new Bitmap(w, h); using (var g = Graphics.FromImage(b)) Draw(g, pic, w, h, print ? Color.FromArgb(243, 245, 248) : Theme.Panel2, print ? Color.FromArgb(30, 34, 42) : Theme.Text, print ? Color.FromArgb(92, 98, 112) : Theme.Muted, print ? Color.FromArgb(178, 186, 200) : Theme.Border, print ? Color.FromArgb(11, 91, 181) : Theme.Accent, print ? Color.FromArgb(20, 120, 60) : Theme.Good, print ? Color.FromArgb(190, 40, 40) : Theme.Bad); return b; }

        static void Draw(Graphics g, string pic, int w, int h, Color back, Color ink, Color soft, Color line, Color mark, Color good, Color bad)
        {
            g.Clear(back); g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; float k = Math.Min(w / 440f, h / 190f); g.TranslateTransform((w - 440 * k) / 2, (h - 190 * k) / 2); g.ScaleTransform(k, k);
            using (var pi = new Pen(ink, 2.2f) { LineJoin = LineJoin.Round }) using (var ps = new Pen(soft, 1.6f)) using (var pm = new Pen(mark, 3.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) using (var pg = new Pen(good, 3f)) using (var pb = new Pen(bad, 3.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) using (var bl = new SolidBrush(line)) using (var bm = new SolidBrush(mark)) using (var bk = new SolidBrush(back)) using (var bi = new SolidBrush(ink)) using (var bs = new SolidBrush(soft)) using (var fo = new Font("Segoe UI", 15f, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                Action<float, float, float, float, Pen, Brush> box = (x, y, a, b, p, f) => { using (var r = Round(x, y, a, b, 4)) { if (f != null) g.FillPath(f, r); if (p != null) g.DrawPath(p, r); } };
                Action<float, float, float, float> arrow = (x1, y1, x2, y2) => { g.DrawLine(pm, x1, y1, x2, y2); double t = Math.Atan2(y2 - y1, x2 - x1); foreach (double d in new[] { 2.6, -2.6 }) g.DrawLine(pm, x2, y2, x2 + (float)(11 * Math.Cos(t + d)), y2 + (float)(11 * Math.Sin(t + d))); };
                Action<float, float> screw = (x, y) => { g.FillEllipse(bk, x - 5, y - 5, 10, 10); g.DrawEllipse(pm, x - 5, y - 5, 10, 10); g.DrawLine(pm, x - 2, y, x + 2, y); }; Action<string, float, float, Brush> word = (s, x, y, b) => g.DrawString(L.T(s), fo, b, x, y);
                Action board = () => { box(110, 12, 220, 166, pi, null); box(170, 44, 48, 48, pi, bl); word("Processor", 118, 22, bs); };
                switch (pic)
                {
                    case "off": box(40, 30, 150, 130, pi, null); g.DrawEllipse(ps, 60, 60, 70, 70); g.DrawEllipse(ps, 78, 78, 34, 34); box(146, 60, 26, 40, pm, bk); g.DrawString("I", fo, bs, 154, 58); g.DrawString("O", fo, bm, 151, 78); box(146, 112, 28, 26, pi, bl); g.DrawBezier(pi, 260, 125, 290, 125, 290, 60, 330, 60); box(330, 46, 34, 28, pi, bl); g.DrawLine(pi, 364, 54, 378, 54); g.DrawLine(pi, 364, 66, 378, 66); arrow(196, 125, 250, 125); break;
                    case "touch": box(60, 20, 150, 150, pi, null); box(78, 40, 114, 110, ps, bl); g.DrawEllipse(pm, 196, 80, 26, 26); g.DrawEllipse(pm, 188, 72, 42, 42); arrow(320, 93, 238, 93); word("Bare metal", 246, 54, bi); break;
                    case "side": box(80, 24, 150, 146, pi, null); box(112, 24, 150, 146, pi, bl); arrow(170, 97, 238, 97); screw(270, 44); screw(270, 150); arrow(330, 44, 284, 44); arrow(330, 150, 284, 150); word("Two screws", 300, 86, bi); break;
                    case "slots": board(); for (int i = 0; i < 4; i++) { bool on = i % 2 == 1; box(236 + i * 20, 32, 11, 104, on ? pm : ps, on ? bm : null); g.DrawString((i + 1).ToString(), fo, on ? bm : bs, 234 + i * 20, 140); } arrow(385, 84, 316, 84); word("2 and 4", 344, 52, bi); break;
                    case "stick": box(80, 40, 280, 46, pi, bl); for (int i = 0; i < 8; i++) if (i != 4) box(92 + i * 33, 48, 24, 24, ps, bk); g.FillRectangle(bk, 232, 78, 9, 10); g.DrawRectangle(pi, 232, 78, 9, 9); box(70, 128, 300, 20, pi, null); g.FillRectangle(bm, 232, 128, 9, 9); g.DrawLine(pm, 66, 148, 56, 116); g.DrawLine(pm, 374, 148, 384, 116); arrow(110, 8, 110, 34); arrow(330, 8, 330, 34); g.DrawLine(ps, 236.5f, 92, 236.5f, 124); word("The notch", 246, 94, bi); break;
                    case "m2slot": board(); box(136, 122, 122, 14, pm, bl); screw(268, 129); box(136, 150, 170, 10, ps, bl); arrow(60, 129, 128, 129); word("M.2 slot", 14, 98, bi); word("Graphics card", 334, 144, bs); break;
                    case "m2in": g.DrawLine(pi, 50, 158, 400, 158); box(70, 128, 34, 30, pi, bl); g.DrawLine(ps, 104, 148, 330, 148); { var m = g.Save(); g.TranslateTransform(100, 146); g.RotateTransform(-24); box(0, -5, 230, 9, pm, bm); box(50, -13, 50, 8, ps, bl); box(120, -13, 50, 8, ps, bl); g.Restore(m); } arrow(352, 62, 352, 120); g.DrawLine(pi, 330, 158, 330, 146); screw(330, 142); word("Then the screw", 300, 162, bi); break;
                    case "sodimm": g.DrawLine(pi, 50, 158, 400, 158); box(70, 128, 34, 30, pi, bl); { var m = g.Save(); g.TranslateTransform(100, 146); g.RotateTransform(-24); box(0, -5, 200, 9, pm, bm); for (int i = 0; i < 4; i++) box(24 + i * 42, -13, 30, 8, ps, bl); g.Restore(m); } arrow(312, 64, 312, 126); g.DrawLine(pi, 300, 158, 300, 142); g.DrawLine(pi, 300, 142, 290, 142); word("Until it clicks", 322, 82, bi); break;
                    case "cardout": board(); box(136, 118, 168, 24, pi, bl); g.DrawLine(pi, 124, 104, 124, 156); screw(124, 104); box(306, 122, 14, 16, pm, bm); arrow(384, 130, 326, 130); word("Latch", 350, 100, bi); arrow(60, 104, 112, 104); word("Screw", 20, 76, bi); break;
                    case "cardin": board(); box(136, 112, 168, 10, pm, bm); box(136, 146, 168, 8, ps, null); arrow(384, 117, 312, 117); word("The top one", 336, 86, bi); g.DrawLine(pb, 88, 144, 100, 156); g.DrawLine(pb, 100, 144, 88, 156); g.DrawLines(pg, new[] { new PointF(86, 116), new PointF(92, 122), new PointF(102, 108) }); break;
                    case "power": box(40, 100, 90, 70, pi, bl); g.DrawEllipse(ps, 60, 112, 44, 44); box(220, 40, 190, 54, pi, bl); g.DrawEllipse(ps, 240, 46, 40, 40); g.DrawEllipse(ps, 320, 46, 40, 40); box(374, 26, 13, 14, pm, bk); box(390, 26, 13, 14, pm, bk); g.DrawBezier(pm, 130, 118, 220, 118, 380, 170, 380, 14); g.DrawBezier(pm, 130, 150, 240, 150, 430, 200, 396, 14); word("Power supply", 24, 74, bi); word("Each its own cable", 176, 164, bi); break;
                    case "screen": box(70, 10, 120, 170, pi, null); box(84, 22, 30, 62, ps, bl); box(92, 28, 14, 8, ps, bk); box(92, 42, 14, 8, ps, bk); g.DrawLine(pb, 206, 40, 226, 60); g.DrawLine(pb, 226, 40, 206, 60); word("Board: no", 240, 42, bi); box(84, 106, 92, 24, pm, bk); for (int i = 0; i < 3; i++) box(92 + i * 27, 113, 20, 9, ps, bl); g.DrawLines(pg, new[] { new PointF(206, 118), new PointF(214, 127), new PointF(228, 106) }); word("Graphics card: yes", 240, 110, bi); break;
                    case "psu": box(110, 14, 220, 162, pi, null); box(126, 112, 120, 54, pm, bl); g.DrawEllipse(ps, 142, 118, 42, 42); foreach (var q in new[] { new PointF(134, 104), new PointF(238, 104), new PointF(118, 158), new PointF(254, 130) }) screw(q.X, q.Y); box(200, 132, 32, 20, ps, bk); arrow(390, 138, 270, 138); word("Four screws", 336, 104, bi); break;
                    case "cables": { Action<float, float, int, int, string> plug = (x, y, cols, rows, t) => { box(x, y, cols * 11 + 6, rows * 11 + 6, pi, bl); for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++) g.DrawRectangle(ps, x + 4 + c * 11, y + 4 + r * 11, 8, 8); word(t, x, y + rows * 11 + 10, bi); }; plug(40, 40, 12, 2, "Board (24)"); plug(230, 40, 4, 2, "Processor (CPU)"); plug(40, 116, 4, 2, "Graphics (PCIe)"); box(230, 118, 78, 14, pi, bl); g.DrawLine(ps, 238, 125, 296, 125); g.DrawLine(ps, 238, 125, 238, 129); word("Drives (SATA)", 230, 138, bi); break; }
                    case "sata": box(60, 40, 180, 110, pi, bl); word("SSD", 130, 86, bi); box(240, 58, 12, 46, pm, bk); box(240, 112, 12, 26, pm, bk); g.DrawBezier(pm, 256, 80, 300, 80, 300, 50, 350, 50); g.DrawBezier(pm, 256, 125, 300, 125, 300, 140, 350, 140); word("Power supply", 330, 22, bi); word("Board", 356, 129, bi); break;
                    case "under": box(90, 24, 260, 142, pi, bl); foreach (var q in new[] { new PointF(104, 38), new PointF(220, 36), new PointF(336, 38), new PointF(104, 152), new PointF(336, 152), new PointF(220, 154) }) screw(q.X, q.Y); box(130, 126, 60, 10, ps, bk); box(250, 126, 60, 10, ps, bk); arrow(400, 95, 356, 95); word("Clips", 366, 64, bi); break;
                    // The longer jobs (Guides2.cs).
                    case "coolerout": box(150, 128, 140, 12, pi, bl); g.DrawLine(pi, 60, 158, 380, 158); box(196, 140, 48, 12, pm, bm); for (int i = 0; i < 6; i++) box(156 + i * 22, 58, 16, 66, ps, bl); foreach (var q in new[] { 140f, 300f }) screw(q, 134); g.DrawArc(pm, 170, 14, 100, 34, 200, 140); g.DrawLine(pm, 267, 38, 262, 26); g.DrawLine(pm, 267, 38, 255, 40); arrow(350, 110, 350, 50); word("Turn a little,", 14, 40, bi); word("then lift", 14, 60, bi); word("2", 312, 126, bs); word("1", 118, 126, bs); break;
                    case "wipe": box(60, 60, 110, 90, pi, bl); g.FillEllipse(bs, 86, 80, 58, 50); box(270, 60, 110, 90, pi, bk); g.DrawLines(pg, new[] { new PointF(300, 106), new PointF(318, 124), new PointF(352, 84) }); arrow(186, 105, 254, 105); word("Old paste", 72, 30, bi); word("Bare and dry", 276, 30, bi); break;
                    case "socket": box(150, 40, 120, 120, pi, bl); box(170, 60, 80, 80, pm, bk); g.FillPolygon(bm, new[] { new PointF(174, 136), new PointF(174, 122), new PointF(188, 136) }); g.FillPolygon(bs, new[] { new PointF(154, 156), new PointF(154, 144), new PointF(166, 156) }); g.DrawLine(pi, 284, 150, 284, 60); g.DrawLine(pi, 284, 60, 312, 34); arrow(330, 100, 304, 66); word("Lever", 330, 98, bi); g.DrawLine(ps, 118, 128, 166, 130); word("Triangle on", 24, 108, bi); word("triangle", 24, 128, bi); arrow(210, 6, 210, 34); break;
                    case "paste": box(60, 50, 110, 100, pi, bl); g.FillEllipse(bm, 106, 91, 18, 18); g.DrawLines(pg, new[] { new PointF(100, 166), new PointF(110, 176), new PointF(128, 156) }); box(270, 50, 110, 100, pi, bl); g.FillEllipse(bm, 284, 60, 82, 80); g.DrawLine(pb, 316, 160, 334, 178); g.DrawLine(pb, 334, 160, 316, 178); word("Like a pea", 74, 22, bi); word("Too much", 290, 22, bi); break;
                    case "coolerin": g.DrawLine(pi, 60, 158, 380, 158); box(196, 142, 48, 12, pm, bm); box(150, 126, 140, 12, pi, bl); for (int i = 0; i < 6; i++) box(156 + i * 22, 56, 16, 66, ps, bl); foreach (var q in new[] { 140f, 300f }) screw(q, 132); arrow(220, 8, 220, 46); g.DrawBezier(pm, 290, 80, 340, 80, 330, 140, 356, 150); box(350, 146, 24, 12, pm, bk); word("CPU_FAN", 346, 118, bi); word("Crosswise,", 34, 60, bi); word("bit by bit", 34, 80, bi); break;
                    case "airflow": box(110, 20, 220, 150, pi, null); foreach (var y in new[] { 34f, 82f }) { box(116, y, 14, 42, pm, bl); arrow(50, y + 21, 104, y + 21); } box(310, 30, 14, 42, pi, bl); arrow(336, 51, 392, 51); box(196, 60, 54, 54, ps, bl); g.DrawEllipse(ps, 204, 68, 38, 38); box(170, 128, 130, 12, ps, bl); g.DrawBezier(ps, 138, 80, 170, 60, 180, 80, 190, 84); g.DrawBezier(ps, 256, 84, 280, 80, 286, 56, 304, 52); word("Front: in", 24, 136, bi); word("Back: out", 338, 76, bi); break;
                    case "fandir": g.DrawRectangle(pi, 190, 30, 40, 120); g.DrawLine(ps, 200, 40, 200, 140); g.DrawLine(ps, 210, 40, 210, 140); foreach (var y in new[] { 44f, 88f, 132f }) box(224, y - 4, 12, 8, pm, bm); foreach (var y in new[] { 56f, 90f, 124f }) { arrow(100, y, 174, y); arrow(248, y, 322, y); } word("Open side: in", 60, 14, bi); word("Side with bars: out", 252, 14, bi); break;
                    case "fanplug": box(60, 60, 100, 46, pi, bl); for (int i = 0; i < 3; i++) box(72 + i * 22, 74, 14, 18, ps, bk); box(250, 60, 120, 46, pi, null); for (int i = 0; i < 4; i++) g.FillRectangle(i < 3 ? bm : bs, 264 + i * 22, 74, 10, 18); box(250, 106, 70, 10, pm, bm); box(60, 106, 70, 10, pm, bk); arrow(172, 84, 238, 84); word("Plug (3 or 4)", 60, 30, bi); word("SYS_FAN, CHA_FAN", 236, 30, bi); word("The small bar", 326, 112, bs); break;
                    case "standoffs": box(60, 26, 230, 140, pi, null); foreach (var q in new[] { new PointF(76, 42), new PointF(174, 42), new PointF(272, 42), new PointF(76, 96), new PointF(174, 96), new PointF(272, 96), new PointF(76, 150), new PointF(174, 150), new PointF(272, 150) }) { g.FillEllipse(bk, q.X - 7, q.Y - 7, 14, 14); g.DrawEllipse(pg, q.X - 7, q.Y - 7, 14, 14); } g.FillEllipse(bk, 120, 116, 14, 14); g.DrawEllipse(pb, 120, 116, 14, 14); g.DrawLine(pb, 108, 104, 146, 142); g.DrawLine(pb, 146, 104, 108, 142); word("A post under", 306, 34, bi); word("each hole", 306, 54, bi); word("None where", 306, 104, bi); word("there's no hole", 306, 124, bi); break;
                    case "boardin": box(80, 20, 270, 150, pi, null); { var m = g.Save(); g.TranslateTransform(112, 150); g.RotateTransform(-9); box(0, -110, 200, 110, pm, bl); box(4, -100, 16, 60, ps, bk); box(80, -86, 40, 40, ps, bk); g.Restore(m); } box(82, 34, 8, 74, pm, bm); arrow(150, 100, 98, 82); word("Sockets first", 160, 144, bi); break;
                    case "front": { string[] t = { "+", "\u2212", "S", "S", "" }, b = { "+", "\u2212", "R", "R", "" }; for (int i = 0; i < 5; i++) { if (i < 4) { box(120 + i * 38, 46, 30, 30, i < 2 ? pg : pm, bk); g.DrawString(t[i], fo, bi, 128 + i * 38, 50); } box(120 + i * 38, 84, 30, 30, i < 2 ? ps : i < 4 ? pi : ps, bk); g.DrawString(b[i], fo, bi, 128 + i * 38, 88); } word("Power light", 100, 18, bi); word("Button", 206, 18, bi); word("Drive light", 100, 122, bi); word("Reset", 206, 122, bi); word("No pin", 326, 50, bs); g.DrawLine(ps, 320, 61, 278, 61); break; }
                    case "bios": box(110, 14, 220, 136, pi, bl); g.DrawLine(pi, 220, 150, 220, 170); g.DrawLine(pi, 176, 172, 264, 172); box(124, 28, 90, 48, ps, bk); box(226, 28, 90, 48, pm, bk); box(124, 88, 192, 48, ps, bk); g.DrawLine(ps, 134, 126, 170, 116); g.DrawLine(ps, 170, 116, 210, 104); g.DrawLine(ps, 210, 104, 306, 96); g.DrawString("CPU", fo, bi, 134, 42); g.DrawString("XMP", fo, bm, 250, 42); arrow(390, 52, 324, 52); break;
                    case "stick2": box(60, 70, 110, 50, pi, bl); box(170, 80, 36, 30, pi, bk); g.FillRectangle(bs, 180, 87, 8, 6); g.FillRectangle(bs, 180, 98, 8, 6); arrow(222, 95, 272, 95); box(290, 50, 100, 80, pi, bl); foreach (var q in new[] { new PointF(318, 66), new PointF(342, 66), new PointF(318, 90), new PointF(342, 90) }) g.FillRectangle(bm, q.X, q.Y, 20, 20); word("USB stick", 80, 40, bi); word("Windows 11", 296, 22, bi); break;
                    default: box(120, 20, 200, 120, pi, bl); g.DrawLine(pi, 220, 140, 220, 164); g.DrawLine(pi, 180, 166, 260, 166); using (var big = new Pen(good, 9f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) g.DrawLines(big, new[] { new PointF(188, 82), new PointF(210, 104), new PointF(254, 56) }); break;
                }
            }
        }
        static GraphicsPath Round(float x, float y, float w, float h, float r) { r = Math.Min(r, Math.Min(w, h) / 2); var p = new GraphicsPath(); p.AddArc(x, y, 2 * r, 2 * r, 180, 90); p.AddArc(x + w - 2 * r, y, 2 * r, 2 * r, 270, 90); p.AddArc(x + w - 2 * r, y + h - 2 * r, 2 * r, 2 * r, 0, 90); p.AddArc(x, y + h - 2 * r, 2 * r, 2 * r, 90, 90); p.CloseFigure(); return p; }
    }

    class GuideDialog : CardDialog
    {
        readonly ComboBox pick; readonly FlowLayoutPanel steps; readonly Label says;
        public static void Open(IWin32Window owner, string id = null) { using (var d = new GuideDialog(id)) d.ShowDialog(owner); }
        internal GuideDialog(string id = null) : base("How do I put a part in?", 760)
        {
            var top = Part("Which part?", "Step by step, with pictures. Print it, or keep it open on your phone: the PC is off while you work."); pick = Ui.Combo(320); foreach (var g in Guides.All) pick.Items.Add(L.T(g.Name)); pick.AccessibleName = L.T("Which part?"); pick.SelectedIndex = Math.Max(0, Guides.All.FindIndex(g => g.Id == id)); pick.Margin = new Padding(0, Ui.S(10), 0, 0); top.Controls.Add(pick); says = Says(top); says.Font = Theme.Base; steps = Part(null, null);
            pick.SelectedIndexChanged += (s, e) => Again(); foot.Controls.Add(Ui.Btn("Print or save", (s, e) => Print(), true)); Again(); Ready();
        }
        internal void Pick(string id) { pick.SelectedIndex = Guides.All.FindIndex(g => g.Id == id); }
        Guide Now { get { return Guides.All[pick.SelectedIndex]; } }
        void Again()
        {
            table.SuspendLayout(); steps.SuspendLayout(); var old = steps.Controls.Cast<Control>().ToList(); steps.Controls.Clear(); foreach (var x in old) x.Dispose(); Tell(says, Sev.Info, L.F("Takes about {0}.", L.T(Now.Time)) + " " + L.T(Now.Tools)); int i = 0, left = Ui.S(300);
            foreach (var s in Now.Steps)
            {
                var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, i == 0 ? 0 : Ui.S(16), 0, 0) }; t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Inside - left)); t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, left)); int w = s.Pic == null ? Inside : Inside - left - Ui.S(16);
                var f = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = Padding.Empty }; var c = Tick("", false); c.Text = ++i + ". " + L.T(s.Title); c.Font = Theme.Bold; c.ForeColor = s.Mind ? Theme.Warn : Theme.Text; c.Margin = Padding.Empty; c.MaximumSize = new Size(w, 0); f.Controls.Add(c);
                f.Controls.Add(new Label { UseMnemonic = false, Text = L.T(s.Text), Font = Theme.Base, ForeColor = Theme.Text, AutoSize = true, MaximumSize = new Size(w - Ui.S(20), 0), BackColor = Theme.Panel, Margin = new Padding(Ui.S(20), Ui.S(4), 0, 0) }); t.Controls.Add(f, 0, 0); if (s.Pic == null) t.SetColumnSpan(f, 2); else { var p = new GuidePic(s.Pic, left - Ui.S(4)) { Margin = Padding.Empty, AccessibleName = L.T(s.Title) }; t.Controls.Add(p, 1, 0); } steps.Controls.Add(t);
            }
            steps.ResumeLayout(true); table.ResumeLayout(true); all.AutoScrollPosition = Point.Empty;
        }
        internal string Print() { string path = HtmlReport.Keep(Guides.Html(Now), L.F("Putting it in: {0}", L.T(Now.Name)).Replace(":", "") + ".html"); Tell(says, Sev.Good, L.F("Saved, and open in your browser: {0}", path)); if (Power.Armed) Util.Open(path); return path; }
    }
}
