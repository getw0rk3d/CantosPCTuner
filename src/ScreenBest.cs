using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // One thing to change on a screen, with a tick.
    class ScreenStep { public string Key, Title, Why; public int W, H, Hz; public bool On = true; }

    // "Set it to its best": the sharpest size, the highest rate, a rate that follows the game, and HDR off where it only makes
    // the picture pale. A new size or rate is tried first: without a yes within 15 seconds the old one comes back.
    static class ScreenBest
    {
        // The self-test puts stand-ins here: no screen is really switched.
        internal static Func<string, List<int[]>> Modes = ThisPc.ModesOf;
        internal static Func<string, int, int, int, bool, int> Put = (dev, w, h, hz, keep) => Power.Armed ? ThisPc.SetMode(dev, w, h, hz, keep) : -99;
        internal static Action Back = () => { if (Power.Armed) ThisPc.ModesBack(); };
        internal static Func<bool, string, bool> Hdr = (on, dev) => Power.Armed && ScreenCheck.Hdr(on, dev) > 0;
        internal static Func<string, string, bool> Sure = KeepScreenDialog.Ask;
        internal const string VrrFlag = "VRROptimizeEnable";

        // ---- Is HDR worth it here? ----

        internal enum Worth { No, Little, Yes, Unknown }
        // Screens with OLED say so in their name, or are known by it. Their black is really black, so they need less light.
        internal static bool Oled(string name) { return Regex.IsMatch(name ?? "", @"OLED|\bATNA|\bAW(?:3423|3225|2725|2726|3425)|\bPG(?:27AQD|27UCDM|32UCDM|34WCDM|39WCDM|42UQ|48UQ|49WCD)|(?:271QRX|272QRX|321URX|321CURX|341CQPX|491CQP)|\bG[69]0S[CD]|\bG8[05]S[BD]|\bG9[35]S[CD]", RegexOptions.IgnoreCase); }
        internal static Worth HdrWorth(ScreenNow s) { return Oled(s.Name) ? Worth.Yes : s.Nits <= 0 ? Worth.Unknown : s.Nits >= 580 ? Worth.Yes : s.Nits >= 430 ? Worth.Little : Worth.No; }
        internal static string HdrTitle(ScreenNow s) { var w = HdrWorth(s); return L.T(w == Worth.Yes ? "HDR is worth it on this screen" : w == Worth.Little ? "HDR brings only a little on this screen" : w == Worth.No ? "Better leave HDR off on this screen" : "Whether HDR is worth it depends on the screen"); }
        internal static string HdrWhy(ScreenNow s)
        {
            var w = HdrWorth(s); string n = Math.Round(s.Nits / 10) * 10 + "";
            return w == Worth.Yes ? (Oled(s.Name) ? L.T("Its black is really black, so lamps, fire and the sun stand out.") : L.F("It gets bright enough for lamps, fire and the sun to glow: about {0} nits.", n)) + " " + L.T("Turn it on for games and films made for it (Windows key + Alt + B), and off again for everything else. Games don't get faster with it.")
                 : w == Worth.Little ? L.F("It gets about {0} nits bright, and real HDR starts at about 600. Try it in a game, and keep what looks better to you. Games don't get faster with it.", n)
                 : w == Worth.No ? L.F("It takes the signal, but it only gets about {0} nits bright, and real HDR starts at about 600. The picture mostly gets paler, not better, and games don't get faster with it.", n)
                 : L.T("This one doesn't say how bright it gets. It's worth it with OLED, Mini-LED or “DisplayHDR 600” and more on the box. With only “HDR10” or “HDR400”, leave it off. Games don't get faster with it.");
        }
        // For the window that turns HDR on with a game: one line for each screen that can do it.
        internal static string HdrLine(List<ScreenNow> l) { var can = l.Where(s => s.HdrCan == true).ToList(); return string.Join("\n", can.Select(s => (can.Count > 1 && s.Name != null ? s.Name + ": " : "") + HdrTitle(s) + ". " + HdrWhy(s))); }

        // ---- What would be better ----

        // modes: width, height and rate of everything the screen offers. vrr: Windows' own switch (null: never touched).
        internal static List<ScreenStep> Plan(ScreenNow s, List<int[]> modes, bool? vrr)
        {
            var l = new List<ScreenStep>(); if (s.Link == 17) return l; Func<int, int, int> most = (w, h) => modes.Where(m => m[0] == w && m[1] == h).Select(m => m[2]).DefaultIfEmpty(0).Max();
            int best = most(s.BestW, s.BestH); bool size = s.BestW * (long)s.BestH > s.W * (long)s.H && best > 0; if (size)
                l.Add(new ScreenStep { Key = "size", W = s.BestW, H = s.BestH, Hz = best, On = best >= s.Hz - 2, Title = L.F("{0} instead of {1}", s.BestW + " × " + s.BestH, s.W + " × " + s.H), Why = L.T("The screen's own number of dots, so everything is sharp.") + (best < s.Hz - 2 ? " " + L.F("But then it does {0} Hz at most, not {1}. For fast games you may like it better as it is.", best, s.Hz) : "") });
            int now = Math.Max(most(s.W, s.H), s.BestHz), hz = size && best >= s.Hz - 2 ? best : now; if (hz > s.Hz + 2)
                l.Add(new ScreenStep { Key = "rate", W = s.W, H = s.H, Hz = now, Title = L.F("{0} Hz instead of {1} Hz", hz, s.Hz), Why = L.T("Everything moves more smoothly, not only games.") + (s.Inside ? " " + L.T("On battery it takes more power.") : "") });
            if (vrr != true && s.Low > 0 && s.Says >= 90 && s.Says >= s.Low * 2) l.Add(new ScreenStep { Key = "vrr", Title = L.T("Variable refresh rate on"), Why = L.T("The screen waits for the game's next picture, for less stutter and tearing. This is Windows' own switch, for games that don't do it themselves.") });
            if (s.HdrOn == true && HdrWorth(s) == Worth.No) l.Add(new ScreenStep { Key = "hdr", Title = L.T("HDR off"), Why = HdrWhy(s) });
            return l;
        }

        // The size and the rate go together: one try, one question. What was set comes back as text for History, or null when nothing changed.
        internal static async Task<string> Apply(ScreenNow s, List<ScreenStep> l, List<int[]> modes, List<string> bad)
        {
            var did = new List<string>(); var undo = new List<string>(); var size = l.FirstOrDefault(x => x.Key == "size"); var rate = l.FirstOrDefault(x => x.Key == "rate"); string name = s.Name ?? L.T("The screen");
            if (size != null || rate != null)
            {
                int w = size != null ? size.W : s.W, h = size != null ? size.H : s.H, hz = size == null ? rate.Hz : rate != null ? size.Hz : modes.Where(m => m[0] == w && m[1] == h && m[2] <= s.Hz + 2).Select(m => m[2]).DefaultIfEmpty(size.Hz).Max();
                string was = "mode|" + s.Device + "|" + s.W + "|" + s.H + "|" + s.Hz; int r = await Task.Run(() => Put(s.Device, w, h, hz, false)); string to = w + " × " + h + ", " + hz + " Hz";
                if (r != 0) { Back(); bad.Add(L.F("The screen didn't take {0}, so it stays as it was.", to)); }
                else { await Task.Delay(Wait); if (!Sure(name, s.Device)) { Back(); bad.Add(L.T("The old picture is back.")); } else { Put(s.Device, w, h, hz, true); undo.Add(was); did.Add(to); } }
            }
            if (l.Any(x => x.Key == "vrr")) { bool? was = Gaming.Flag(Gaming.Dx, VrrFlag); Gaming.Dx = Gaming.WithFlag(Gaming.Dx, VrrFlag, true); if (Gaming.Flag(Gaming.Dx, VrrFlag) == true) { undo.Add("vrr|" + (was == null ? "-" : was == true ? "1" : "0")); did.Add(L.T("Variable refresh rate on")); } else bad.Add(L.T("Windows didn't take the variable refresh rate.")); }
            if (l.Any(x => x.Key == "hdr")) { if (Hdr(false, s.Device)) { undo.Add("hdr|" + s.Device); did.Add(L.T("HDR off")); } else bad.Add(L.T("Windows didn't turn HDR off.")); }
            if (did.Count == 0) return null; History.Add("Screen", "Set the screen to its best", name + ": " + string.Join(", ", did), "screen", string.Join("\n", undo)); return string.Join(", ", did);
        }
        internal static int Wait = 700;   // Windows and the screen need a moment

        internal static string Undo(string data)
        {
            var bad = new List<string>();
            foreach (var p in (data ?? "").Split('\n').Select(x => x.Trim().Split('|')).Reverse())
                if (p[0] == "mode" && p.Length == 5) { if (Put(p[1], int.Parse(p[2]), int.Parse(p[3]), int.Parse(p[4]), true) != 0) bad.Add(L.T("The screen didn't take its old picture. Is it plugged in?")); }
                else if (p[0] == "vrr" && p.Length == 2) Gaming.Dx = Gaming.WithFlag(Gaming.Dx, VrrFlag, p[1] == "-" ? (bool?)null : p[1] == "1");
                else if (p[0] == "hdr" && p.Length == 2) { if (!Hdr(true, p[1])) bad.Add(L.T("Windows didn't turn HDR on.")); }
            return bad.Count == 0 ? null : string.Join(" ", bad);
        }

        // ---- What only the buttons on the screen can change ----

        internal static List<string[]> ByHand(ScreenNow s, List<string> cards)
        {
            var l = new List<string[]>(); Action<string, string> add = (t, w) => l.Add(new[] { L.T(t), L.T(w) }); bool tv = s.Inches >= 40; string card = string.Join(" ", cards);
            if (tv) { add("Game mode: on", "A TV works on the picture before it shows it. In game mode it does less, and the mouse and the controller react at once."); add("The name of the socket: PC", "Many TVs then show writing sharper. It's where you pick the source."); add("Picture size: “Screen fit”, “Just scan” or “1:1”", "Otherwise the edge is cut off and everything is a little blurred."); add("The socket's signal: “Enhanced”, “UHD Color” or “Input signal plus”", "Only with it does HDMI carry 4K with 120 Hz."); }
            if (s.Says >= 90) add("Adaptive-Sync, FreeSync or G-SYNC: on", Regex.IsMatch(card, "NVIDIA|GeForce", RegexOptions.IgnoreCase) ? "Then the picture doesn't tear. Afterwards turn on G-SYNC in the NVIDIA app, under System → Displays." : "Then the picture doesn't tear. Afterwards turn it on in the graphics card's own program too.");
            if (!tv) { if (s.Says >= 90) { add("Response time: the middle step", "Often it's called “Faster”. The fastest step mostly leaves bright shadows behind things that move. The motion test shows which one looks best."); add("Low input lag or game mode: on", "The mouse reacts sooner, and the picture stays the same."); } add("Picture: “Standard”, “Custom” or “sRGB”", "“Dynamic” and “Vivid” look strong in the shop, but swallow detail."); }
            add("Power saving and automatic brightness: off", "They make the picture darker and slower by themselves."); add("Sharpness: as it came", "More of it only draws white edges around letters."); add("Brightness: like paper", "Hold a white sheet beside a white page. Both should be about as bright; in the evening that's less than at noon."); return l;
        }
    }

    // "Is the picture all right?" Without an answer it goes back: whoever sees nothing can't click either.
    class KeepScreenDialog : CardDialog
    {
        internal static int Seconds = 15; internal bool Keep; readonly Label left; int at = Seconds; readonly Timer clock = new Timer { Interval = 1000 };
        // On the screen that was changed: a yes on another one would say nothing.
        internal static bool Ask(string name, string device)
        {
            using (var d = new KeepScreenDialog(name))
            {
                var on = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == device); if (on != null) { var a = on.WorkingArea; d.StartPosition = FormStartPosition.Manual; d.Load += (s, e) => d.Location = new Point(a.X + (a.Width - d.Width) / 2, a.Y + (a.Height - d.Height) / 2); }
                d.ShowDialog(); return d.Keep;
            }
        }

        internal KeepScreenDialog(string name) : base("Is the picture all right?", 500)
        {
            StartPosition = FormStartPosition.CenterScreen; TopMost = true; Part(name, L.T("Keep it if you see everything well. Without an answer it goes back by itself.")); var p = Part(null, null); left = Ui.Lbl("", Theme.Head, Theme.Text); p.Controls.Add(left);
            close.Text = L.T("Go back"); foot.Controls.Add(Ui.Btn("Keep it", (s, e) => { Keep = true; Close(); }, true)); Say(); Ready(); clock.Tick += (s, e) => { at--; if (at <= 0) { clock.Stop(); Close(); } else Say(); }; Shown += (s, e) => { Activate(); clock.Start(); }; Disposed += (s, e) => clock.Dispose();
        }
        void Say() { left.Text = L.F("Back in {0} seconds", at); }
    }
}
