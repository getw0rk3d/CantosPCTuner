using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // "Which cable does my screen need?": what a size and a rate take, what this graphics card's sockets give, and what has to be
    // printed on the cable. The numbers are the data rates of the standards themselves (VESA and HDMI Forum).
    class Sockets { public double Dp, Hdmi; public bool Packs, Sure; }   // Packs: it can send the picture packed (DSC)
    class CableWay { public bool Hdmi, Packed; public string Cable = "", Ask = ""; public int Max; public bool Works { get { return Cable.Length > 0; } } }   // Ask: what to type into a shop's search. Max: what it reaches at this size when it doesn't work

    static class CableNeed
    {
        internal static double Rate(bool hdmi, double v) { return hdmi ? (v >= 2.1 ? 42.6 : v >= 2 ? 14.4 : 8.16) : v >= 2.1 ? 52.2 : v >= 2 ? 38.7 : v >= 1.4 ? 25.92 : 17.28; }
        internal static double Load(int w, int h, int hz, bool hdr) { return ScreenCheck.Load(w, h, hz) * (hdr ? 1.25 : 1); }

        // Which version the card's own sockets have, by its generation.
        internal static Sockets Of(string card)
        {
            string n = card ?? ""; Func<string, bool> q = p => Regex.IsMatch(n, p, RegexOptions.IgnoreCase); Func<double, double, bool, Sockets> s = (dp, hdmi, packs) => new Sockets { Dp = dp, Hdmi = hdmi, Packs = packs, Sure = true };
            if (q(@"RTX\s*50\d\d")) return s(2.1, 2.1, true); if (q(@"RTX\s*(40|30)\d\d")) return s(1.4, 2.1, true); if (q(@"RTX\s*20\d\d")) return s(1.4, 2.0, true); if (q(@"GTX\s*1[06]\d\d")) return s(1.4, 2.0, false); if (q(@"GTX\s*9\d\d")) return s(1.2, 2.0, false); if (q(@"GTX\s*[5-7]\d\d|GeForce (GT|8|9)")) return s(1.2, 1.4, false);
            if (q(@"RX\s*9\d{3}|RX\s*7\d{3}")) return s(2.1, 2.1, true); if (q(@"RX\s*6\d{3}")) return s(1.4, 2.1, true); if (q(@"RX\s*5[3-7]\d\d")) return s(1.4, 2.0, true); if (q(@"RX\s*(4|5)\d\d\b|Vega|Radeon VII")) return s(1.4, 2.0, false); if (q(@"Radeon.*(R[579]|HD)\b")) return s(1.2, 1.4, false);
            if (q(@"\bArc\b.*B\d{3}")) return s(2.1, 2.1, true); if (q(@"\bArc\b.*A\d{3}")) return s(2.0, 2.0, true); if (q(@"Radeon.*(6[68]0M|7[4-9]0M|8[4-9]0M|890M)|\bArc\b")) return s(1.4, 2.1, true); if (q(@"Iris.*Xe|UHD Graphics 7\d\d")) return s(1.4, 2.0, true); if (q(@"UHD|HD Graphics|Iris")) return s(1.2, 1.4, false); return new Sockets { Dp = 1.4, Hdmi = 2.0 };
        }

        internal static List<CableWay> Ways(int w, int h, int hz, bool hdr, Sockets k)
        {
            double load = Load(w, h, hz, hdr); return new[] { false, true }.Select(hdmi =>
            {
                double v = hdmi ? k.Hdmi : k.Dp, rate = Rate(hdmi, v); bool packs = k.Packs && v >= (hdmi ? 2.1 : 1.4); var c = new CableWay { Hdmi = hdmi }; if (load > rate * (packs ? 2.8 : 1)) { c.Max = (int)(rate * (packs ? 2.8 : 1) / Load(w, h, 1, hdr)); return c; } c.Packed = load > rate;
                if (hdmi) { c.Cable = load <= 8.16 ? "High Speed HDMI" : load <= 14.4 ? "Premium High Speed HDMI" : "Ultra High Speed HDMI"; c.Ask = load <= 14.4 ? "Premium High Speed HDMI cable certified 18Gbps 2 m" : "Ultra High Speed HDMI cable certified 48Gbps 2 m"; }
                else { c.Cable = load <= 25.92 || c.Packed && v < 2 ? "DisplayPort 1.4 (DP8K)" : load <= 38.7 ? "DisplayPort 2.1 (DP40)" : "DisplayPort 2.1 (DP80)"; c.Ask = c.Cable.Contains("DP8K") ? "VESA certified DisplayPort 1.4 cable DP8K 2 m" : c.Cable.Contains("DP40") ? "VESA certified DP40 DisplayPort 2.1 cable 2 m" : "VESA certified DP80 DisplayPort 2.1 cable 1 m"; } return c;
            }).ToList();
        }
        // The one to buy: what works unpacked first, then DisplayPort for a monitor and HDMI for a TV (they rarely have the other).
        internal static CableWay Best(List<CableWay> l, bool tv) { var ok = l.Where(c => c.Works).ToList(); if (tv) return ok.FirstOrDefault(c => c.Hdmi) ?? null; return ok.OrderBy(c => c.Packed).ThenBy(c => c.Hdmi).FirstOrDefault(); }
        internal static bool Tv(ScreenNow s) { return s != null && (s.Inches >= 42 && s.H * 21 > s.W * 9 || Regex.IsMatch(s.Name ?? "", @"\bTV\b|BRAVIA|OLED TV", RegexOptions.IgnoreCase)); }
        internal static string Ver(double v) { return v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); }
    }

    class CableDialog : CardDialog
    {
        static readonly int[][] sizes = { new[] { 1920, 1080 }, new[] { 2560, 1080 }, new[] { 2560, 1440 }, new[] { 3440, 1440 }, new[] { 3840, 2160 }, new[] { 5120, 1440 }, new[] { 5120, 2160 }, new[] { 7680, 2160 }, new[] { 7680, 4320 } }; static readonly int[] rates = { 60, 75, 100, 120, 144, 165, 180, 240, 280, 360, 480, 540 };
        readonly ComboBox which, size, rate; readonly CheckBox hdr, tv; readonly Label card, best, why, other, now; readonly Button copy; readonly Func<List<ScreenNow>> read; readonly Func<List<string>> cards; List<ScreenNow> list = new List<ScreenNow>(); List<int[]> wh = sizes.ToList(); List<int> hz = rates.ToList(); string name = ""; bool filling; internal CableWay Chosen;
        public static void Open(IWin32Window owner) { using (var d = new CableDialog(ScreenCheck.Read, GameTech.Cards)) d.ShowDialog(owner); }

        internal CableDialog(Func<List<ScreenNow>> read, Func<List<string>> cards) : base("Which cable does my screen need?", 700)
        {
            this.read = read; this.cards = cards; var p = Part("Your screen", "Pick one that's plugged in, or “Another one…” for one you want to buy. The size and the rate are on its box."); which = Ui.Combo(330); which.AccessibleName = L.T("Screen"); Row(p, Word("Screen"), which); size = Ui.Combo(140); size.AccessibleName = L.T("Size"); rate = Ui.Combo(100); rate.AccessibleName = L.T("Hz"); hdr = Tick("With HDR", false); tv = Tick("It's a TV", false); Row(p, Word("Size"), size, Word("Hz"), rate, hdr, tv); card = Says(p); card.Font = Theme.Base;
            var q = Part("The cable to get", null); best = Says(q); best.Font = Theme.Head; why = Says(q); why.Font = Theme.Base; copy = Ui.Btn("Copy it for the shop's search", (s, e) => { if (Chosen == null) return; if (GameShareDialog.Put(Chosen.Ask)) copy.Text = L.T("✓ Copied"); }); Row(q, copy); other = Says(q); other.Font = Theme.Base; now = Says(q); now.Font = Theme.Base;
            var h = Part("Before you buy", null); foreach (var t in new[] { "“8K”, “2.1” or “gold” on a box proves nothing. Look for the sticker with a code to scan: “Ultra Certified Cable” for HDMI, “VESA Certified” for DisplayPort.", "Up to 2 meters (6 feet) any of these works. Longer than 3 meters, get an “active” or optical one.", "DisplayPort on the PC to HDMI on the screen works with a simple adapter. The other way round doesn't.", "Plug it into the graphics card, lower on the back of the PC, not into the sockets of the motherboard." }) { var l = Ui.Lbl("", Theme.Base, Theme.Text); l.Text = "•  " + L.T(t); l.MaximumSize = new Size(Inside, 0); l.Margin = new Padding(0, Ui.S(6), 0, 0); h.Controls.Add(l); }
            which.SelectedIndexChanged += (s, e) => Pick(); size.SelectedIndexChanged += (s, e) => Say(); rate.SelectedIndexChanged += (s, e) => Say(); hdr.CheckedChanged += (s, e) => Say(); tv.CheckedChanged += (s, e) => Say(); foot.Controls.Add(Ui.Btn("Check my screens", (s, e) => ScreensDialog.Open(this))); Ready(); Shown += async (s, e) => await Fill();
        }
        internal ComboBox Which { get { return which; } } internal ComboBox Size_ { get { return size; } } internal ComboBox Rate_ { get { return rate; } } internal CheckBox Hdr_ { get { return hdr; } } internal CheckBox Tv_ { get { return tv; } } internal string BestSays { get { return best.Text; } } internal string WhySays { get { return why.Text; } } internal string OtherSays { get { return other.Text; } } internal string CardSays { get { return card.Text; } } internal string NowSays { get { return now.Text; } }

        internal async Task Fill()
        {
            List<ScreenNow> l = null; var c = new List<string>(); await Task.Run(() => { try { l = read(); } catch (Exception ex) { Util.Log("Cable: " + ex.Message); } try { c = cards(); } catch (Exception ex) { Util.Log("Cable: " + ex.Message); } }); if (closing || IsDisposed) return;
            list = (l ?? new List<ScreenNow>()).Where(s => !s.Inside && s.Link != 17 && s.Link != 15).ToList(); name = ThisPc.Clean(c.FirstOrDefault(ScreenCheck.Own) ?? c.FirstOrDefault() ?? ""); int n = 0; foreach (var s in list) which.Items.Add(s.Name ?? L.F("Screen {0}", ++n)); which.Items.Add(L.T("Another one…")); which.SelectedIndex = 0;
        }

        void Pick()
        {
            filling = true; var s = which.SelectedIndex < list.Count && which.SelectedIndex >= 0 ? list[which.SelectedIndex] : null; wh = sizes.ToList(); hz = rates.ToList(); int w = 2560, h = 1440, r = 144; if (s != null) { w = s.BestW; h = s.BestH; if (h > w) { int t = w; w = h; h = t; } r = Math.Max(s.BestHz, s.Says); if (!wh.Any(x => x[0] == w && x[1] == h)) wh.Add(new[] { w, h }); if (!hz.Contains(r)) hz.Add(r); }
            wh = wh.OrderBy(x => x[0] * (long)x[1]).ToList(); hz.Sort(); size.Items.Clear(); foreach (var x in wh) size.Items.Add(x[0] + " × " + x[1]); rate.Items.Clear(); foreach (int x in hz) rate.Items.Add(x.ToString()); size.SelectedIndex = wh.FindIndex(x => x[0] == w && x[1] == h); rate.SelectedIndex = hz.IndexOf(r); hdr.Checked = s != null && s.HdrCan == true; tv.Checked = CableNeed.Tv(s); filling = false; Say();
        }

        void Say()
        {
            if (filling || size.SelectedIndex < 0 || rate.SelectedIndex < 0) return; var d = wh[size.SelectedIndex]; int r = hz[rate.SelectedIndex]; var k = CableNeed.Of(name); copy.Text = L.T("Copy it for the shop's search"); Tell(card, Sev.Info, name.Length == 0 ? L.T("Windows didn't name the graphics card. This counts with sockets most have: DisplayPort 1.4 and HDMI 2.0.") : L.F(k.Sure ? "Your {0} has DisplayPort {1} and HDMI {2}." : "{0}: its sockets aren't in the list. This counts with DisplayPort {1} and HDMI {2}.", name, CableNeed.Ver(k.Dp), CableNeed.Ver(k.Hdmi)));
            var l = CableNeed.Ways(d[0], d[1], r, hdr.Checked, k); Chosen = CableNeed.Best(l, tv.Checked); string at = d[0] + " × " + d[1] + ", " + r + " Hz"; copy.Visible = Chosen != null; var most = l.Where(c => !tv.Checked || c.Hdmi).OrderByDescending(c => c.Max).First();
            if (Chosen == null) { Tell(best, Sev.Warn, L.F("No cable does {0} with this card", at)); Tell(why, Sev.Info, L.F("At this size it reaches about {0} Hz, over {1}. The screen works all the same, only slower.", most.Max, most.Hdmi ? "HDMI" : "DisplayPort")); other.Visible = false; }
            else
            {
                Tell(best, Sev.Good, L.F("{0} cable", Chosen.Cable)); Tell(why, Sev.Info, L.F("It carries {0}.", at + (hdr.Checked ? ", HDR" : "")) + (Chosen.Packed ? " " + L.T("The card packs the picture for it (DSC). You don't see a difference, but the screen has to know it too: look for “DSC” in its data.") : ""));
                var o = l.First(c => c != Chosen); Tell(other, Sev.Info, tv.Checked ? L.T("TVs rarely have DisplayPort, so HDMI it is.") : o.Works ? L.F("This one works too: {0} cable.", o.Cable) + (o.Packed ? " " + L.T("Packed (DSC).") : "") : L.F("Not over {0}: it stops at about {1} Hz there.", o.Hdmi ? "HDMI" : "DisplayPort", o.Max));
            }
            var s = which.SelectedIndex < list.Count ? list[which.SelectedIndex] : null; if (s == null || s.LinkName == null) { now.Visible = false; return; } bool fine = s.Hz + 2 >= r; Tell(now, fine ? Sev.Good : Sev.Info, fine ? L.F("It runs over {0} now with {1} Hz: your cable is good enough, you don't need a new one.", s.LinkName, s.Hz) : L.F("It runs over {0} now with {1} Hz.", s.LinkName, s.Hz) + (s.BestHz > s.Hz + 2 ? " " + L.F("Windows offers {0} Hz with the cable you have: turn that on first, under “Check my screens”.", s.BestHz) : ""));
        }
    }
}
