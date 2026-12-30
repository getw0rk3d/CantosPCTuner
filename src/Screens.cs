using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // A screen as Windows runs it now, and as it could be.
    class ScreenNow
    {
        public string Name, Chip, Device; public bool Main, Inside; public int W, H, Hz, BestW, BestH, BestHz, Scale; public int Link = -1;
        public int Says;              // the highest rate the screen names itself, at whatever size (0: it doesn't say)
        public double Inches;         // from corner to corner (0: it doesn't say)
        public bool? HdrCan, HdrOn;
        internal string LinkName { get { return Inside ? L.T("built in") : Link == 0 ? "VGA" : Link == 4 ? "DVI" : Link == 5 ? "HDMI" : Link == 10 || Link == 11 ? "DisplayPort" : Link == 18 ? "USB-C (DisplayPort)" : Link == 15 ? L.T("wireless") : Link == 16 ? L.T("a USB adapter or dock") : Link == 17 ? L.T("a virtual screen") : null; } }
    }

    // "Check my screens": whether each one runs as sharp and as fast as it can, over the right cable and on the right chip. Only looks; the changes are made in Windows' own settings.
    static class ScreenCheck
    {
        // What each kind of cable can carry, in Gbit/s for the picture itself.
        static readonly object[][] Hdmi = { new object[] { 8.2, "HDMI 1.4" }, new object[] { 14.4, "HDMI 2.0" }, new object[] { 42.6, "HDMI 2.1" } }, Dp = { new object[] { 17.3, "DisplayPort 1.2" }, new object[] { 26.0, "DisplayPort 1.4" }, new object[] { 77.0, "DisplayPort 2.1" } };
        internal static double Load(int w, int h, int hz) { return w * (double)h * hz * 24 * 1.07 / 1e9; }
        internal static string Needs(int w, int h, int hz) { double g = Load(w, h, hz); var a = Hdmi.FirstOrDefault(x => (double)x[0] >= g); var b = Dp.FirstOrDefault(x => (double)x[0] >= g); return a == null || b == null ? "DisplayPort 2.1" : L.F("{0} or {1}", b[1], a[1]); }

        // chips: the names of the graphics cards of its own this PC has (not the ones in the processor).
        internal static List<Finding> Look(ScreenNow s, List<string> cards, bool laptop)
        {
            var l = new List<Finding>(); Action<Sev, string, string, string> say = (v, t, d, fix) => { var f = new Finding(v, "Screen", t, d, null); if (fix != null) f.WithFix(fix, "Change it"); l.Add(f); };
            if (s.BestW * (long)s.BestH > s.W * (long)s.H) say(Sev.Warn, L.F("Not as sharp as it can be: {0} instead of {1}", s.W + " × " + s.H, s.BestW + " × " + s.BestH), L.T("Choose the one marked “Recommended” in Windows' settings. If writing gets too small, make it larger under “Scale”, not with a lower resolution."), "ms-settings:display");
            if (s.BestHz > s.Hz + 2) say(Sev.Warn, L.F("Slower than it can be: {0} Hz instead of {1} Hz", s.Hz, s.BestHz), L.T("Everything moves more smoothly with it, not only games. Pick the higher number under “Choose a refresh rate”."), "ms-settings:display-advanced");
            else if (!s.Inside && s.Says > s.BestHz + 9 && s.Link != 17) say(Sev.Info, L.F("The screen itself names up to {0} Hz, but only {1} Hz are offered at this size", s.Says, s.BestHz), L.F("Often it's the cable or the socket. {0} Hz at {1} takes {2}. Some screens reach their highest number only at a smaller size: its manual says so.", s.Says, s.W + " × " + s.H, Needs(s.W, s.H, s.Says)), null);
            else if (!s.Inside && s.BestHz <= 75 && s.Link != 17) say(Sev.Good, L.F("As fast as it can be: {0} Hz", s.Hz), s.Link == 5 || s.Link == 4 || s.Link == 0 ? L.T("If its box names more than that, use DisplayPort or another cable: over this one the screen doesn't offer it.") : "", null); else say(Sev.Good, L.F("As fast as it can be: {0} Hz", s.Hz), "", null);
            bool own = s.Chip != null && cards.Any(c => c.Equals(s.Chip, StringComparison.OrdinalIgnoreCase)); if (cards.Count > 0 && s.Chip != null && !own && !laptop && s.Link != 17 && s.Link != 16) say(Sev.Bad, L.F("Plugged into the wrong place: it runs on {0}", s.Chip), L.F("Plug its cable into the graphics card ({0}), not into the sockets of the motherboard. Otherwise the card you paid for does little or nothing for this screen.", cards[0]), null);
            if (s.Link == 0) say(Sev.Info, L.T("Connected with VGA, the old blue plug"), L.T("The picture is a little blurred with it. A digital cable (HDMI or DisplayPort) is sharper, if both have the socket."), null);
            if (s.HdrCan == true) say(Sev.Info, s.HdrOn == true ? L.T("HDR is on") : L.T("It can do HDR, and that's off"), s.HdrOn == true ? L.T("Good for games and films made for it. If the desktop looks pale, turn it off for everyday use, or run Microsoft's free app “Windows HDR Calibration”.") : L.T("Turn it on for games and films made for it (Windows key + Alt + B). On cheap screens the picture often looks better without."), "ms-settings:display-hdr");
            if (s.Inches > 0 && s.W > 0) { double dpi = Math.Sqrt(s.W * (double)s.W + s.H * (double)s.H) / s.Inches; int good = (int)(Math.Round(dpi / (s.Inside ? 120 : 96) * 4, MidpointRounding.AwayFromZero) * 25); good = Math.Max(100, Math.Min(300, good)); if (s.Scale > 0 && Math.Abs(s.Scale - good) >= 50 && s.Inches < 40) say(Sev.Info, L.F("Writing is shown at {0}%. For this size {1}% is usual", s.Scale, good), L.T("Only if you find it too small or too large: change “Scale” in Windows' settings."), "ms-settings:display"); }
            return l;
        }

        // ---- Asking Windows ----

        [StructLayout(LayoutKind.Sequential)] struct Luid { public uint Low; public int High; }
        [StructLayout(LayoutKind.Sequential)] struct PathInfo { public Luid SAdapter; public uint SId, SMode, SFlags; public Luid TAdapter; public uint TId, TMode; public int Tech, Rotation, Scaling; public uint RateN, RateD; public int Lines, Available; public uint TFlags, Flags; }
        [StructLayout(LayoutKind.Sequential, Size = 64)] struct ModeInfo { public int Kind; }
        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint paths, [In, Out] PathInfo[] p, ref uint modes, [In, Out] ModeInfo[] m, IntPtr topology);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(IntPtr packet);

        // One question to Windows about a screen or its source: the answer as bytes, or null.
        static byte[] Ask(int kind, int size, Luid a, uint id)
        {
            var mem = Marshal.AllocHGlobal(size); try { var b = new byte[size]; BitConverter.GetBytes(kind).CopyTo(b, 0); BitConverter.GetBytes(size).CopyTo(b, 4); BitConverter.GetBytes(a.Low).CopyTo(b, 8); BitConverter.GetBytes(a.High).CopyTo(b, 12); BitConverter.GetBytes(id).CopyTo(b, 16); Marshal.Copy(b, 0, mem, size); if (DisplayConfigGetDeviceInfo(mem) != 0) return null; Marshal.Copy(mem, b, 0, size); return b; } finally { Marshal.FreeHGlobal(mem); }
        }
        static string Text(byte[] b, int at, int chars) { string s = Encoding.Unicode.GetString(b, at, chars * 2); int i = s.IndexOf('\0'); return i < 0 ? s : s.Substring(0, i); }

        // What the screen says about itself (EDID): the highest rate and its size.
        internal static void Edid(byte[] e, ScreenNow s)
        {
            if (e == null || e.Length < 128 || e[0] != 0 || e[1] != 0xFF) return; double w = e[21], h = e[22]; if (w > 0 && h > 0) s.Inches = Math.Round(Math.Sqrt(w * w + h * h) / 2.54, 1);
            for (int i = 54; i <= 108; i += 18) if (e[i] == 0 && e[i + 1] == 0 && e[i + 3] == 0xFD) { int v = e[i + 6] + ((e[i + 4] & 2) != 0 ? 255 : 0); if (v >= 50 && v <= 510) s.Says = v; }
        }

        internal static Func<List<ScreenNow>> Read = () =>
        {
            var l = new List<ScreenNow>(); uint n, m; if (GetDisplayConfigBufferSizes(2, out n, out m) != 0) return l; var p = new PathInfo[n]; var modes = new ModeInfo[m]; if (QueryDisplayConfig(2, ref n, p, ref m, modes, IntPtr.Zero) != 0) return l; var known = ThisPc.ScreensNow();
            foreach (var x in p.Take((int)n))
            {
                var src = Ask(1, 84, x.SAdapter, x.SId); var tar = Ask(2, 420, x.TAdapter, x.TId); if (src == null) continue; string dev = Text(src, 20, 32); var k = known.FirstOrDefault(q => dev.Equals(q.Device, StringComparison.OrdinalIgnoreCase)); if (k == null) continue;
                var s = new ScreenNow { Device = dev, Main = k.Main, W = k.W, H = k.H, Hz = k.Hz, BestHz = k.MaxHz, BestW = k.W, BestH = k.H, Scale = k.Scale, Chip = k.Chip, Link = x.Tech, Inside = x.Tech == int.MinValue || x.Tech == 6 || x.Tech == 11 || x.Tech == 13, Name = tar == null ? k.Name : Text(tar, 36, 64) }; if (string.IsNullOrEmpty(s.Name)) s.Name = k.Name;
                var best = Ask(3, 80, x.TAdapter, x.TId); if (best != null) { int w = BitConverter.ToInt32(best, 20), h = BitConverter.ToInt32(best, 24); if (x.Rotation == 2 || x.Rotation == 4) { int t = w; w = h; h = t; } if (w >= 640 && h >= 480 && w <= 16384 && w * (long)h > s.W * (long)s.H) { s.BestW = w; s.BestH = h; } }
                var c = Ask(15, 36, x.TAdapter, x.TId); if (c != null) { uint v = BitConverter.ToUInt32(c, 20); s.HdrCan = (v & 16) != 0; s.HdrOn = BitConverter.ToInt32(c, 32) == 2; } else if ((c = Ask(9, 32, x.TAdapter, x.TId)) != null) { uint v = BitConverter.ToUInt32(c, 20); s.HdrCan = (v & 1) != 0; s.HdrOn = (v & 2) != 0; }
                if (tar != null) { var parts = Text(tar, 164, 128).Replace(@"\\?\", "").Split('#'); if (parts.Length >= 3) try { using (var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\DISPLAY\" + parts[1] + @"\" + parts[2] + @"\Device Parameters")) if (key != null) Edid(key.GetValue("EDID") as byte[], s); } catch (Exception ex) { Util.Log("Screen: " + ex.Message); } }
                l.Add(s);
            }
            return l.OrderByDescending(q => q.Main).ToList();
        };

        // The graphics cards of their own, not the ones in the processor.
        internal static Func<List<string>> Cards = () => Util.Wmi("SELECT Name FROM Win32_VideoController").Select(o => Util.Prop(o, "Name") ?? "").Where(n => Own(n)).ToList();
        internal static bool Own(string n) { return Regex.IsMatch(n, @"GeForce|Quadro|\bRTX\b|\bGTX\b|Radeon (?:RX|Pro|R[579] [1-4M]|HD [5-8]\d{3})|\bArc\b.*(?:[AB]\d{3})", RegexOptions.IgnoreCase); }
    }

    class ScreensDialog : CardDialog
    {
        readonly Func<List<ScreenNow>> read; readonly Func<List<string>> cards; readonly bool laptop; internal List<ScreenNow> List = new List<ScreenNow>(); readonly Panel wait; internal readonly List<Finding> All = new List<Finding>();
        public static void Open(IWin32Window owner) { using (var d = new ScreensDialog(ScreenCheck.Read, ScreenCheck.Cards, ThisPc.IsLaptop())) d.ShowDialog(owner); }

        internal ScreensDialog(Func<List<ScreenNow>> read, Func<List<string>> cards, bool laptop) : base("Check my screens", 700)
        {
            this.read = read; this.cards = cards; this.laptop = laptop; var p = Part("Each screen, one by one", L.T("Many screens run slower or less sharp than they can, because Windows or the cable was never set right. This only looks. The buttons open Windows' own page for it.")); wait = p;
            foot.Controls.Add(Ui.Btn("Check again", async (s, e) => await Fill())); foot.Controls.Add(Ui.Btn("Test for bad pixels", (s, e) => { using (var t = new ScreenTest(Screen.FromControl(this).Bounds)) t.ShowDialog(this); })); Ready(); Shown += async (s, e) => await Fill();
        }

        internal async Task Fill()
        {
            var a = Task.Run(() => { try { return read(); } catch (Exception ex) { Util.Log("Screens: " + ex.Message); return new List<ScreenNow>(); } }); var b = Task.Run(() => { try { return cards(); } catch (Exception) { return new List<string>(); } }); List = await a; var own = await b; if (closing || IsDisposed) return;
            table.SuspendLayout(); foreach (var c in table.Controls.Cast<Control>().Where(c => c != wait).ToList()) { table.Controls.Remove(c); c.Dispose(); } All.Clear();
            int n = 0; foreach (var s in List)
            {
                n++; var p = Part((s.Name ?? L.F("Screen {0}", n)) + (s.Main && List.Count > 1 ? "  ·  " + L.T("main screen") : ""), string.Join("  ·  ", new[] { s.Inches > 0 ? L.F("{0} inches", s.Inches.ToString("0.#", L.Culture)) : null, s.W + " × " + s.H, s.Hz + " Hz", s.Scale > 0 ? s.Scale + "%" : null, s.LinkName, s.Chip }.Where(x => !string.IsNullOrEmpty(x))));
                foreach (var f in ScreenCheck.Look(s, own, laptop))
                {
                    All.Add(f); var t = Ui.Lbl(f.Title, Theme.Bold, f.Sev == Sev.Info ? Theme.Text : Theme.For(f.Sev)); t.MaximumSize = new Size(Inside, 0); t.Margin = new Padding(0, Ui.S(8), 0, 0); p.Controls.Add(t);
                    if (!string.IsNullOrEmpty(f.Detail)) { var d = Ui.Lbl(f.Detail, Theme.Base, Theme.Text); d.MaximumSize = new Size(Inside, 0); d.Margin = new Padding(0, Ui.S(2), 0, 0); p.Controls.Add(d); }
                    if (f.Fix != null) { string open = f.Fix; var k = Ui.Btn(open.EndsWith("hdr") ? "HDR settings" : open.EndsWith("advanced") ? "Change the rate" : "Display settings", (o, e) => Util.Open(open)); k.Margin = new Padding(0, Ui.S(6), 0, 0); p.Controls.Add(k); }
                }
            }
            if (List.Count == 0) Part("Windows didn't name a screen", L.T("That happens over Remote Desktop. Try it at the PC itself.")); table.ResumeLayout();
        }
    }
}
