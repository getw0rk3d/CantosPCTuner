using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // One Wi-Fi network this PC hears: one entry for each router or extender that sends it.
    class WifiNet
    {
        public string Name = "", Id = "", Kind = ""; public int Dbm, Channel, Band, Width = 20; public double Mhz, Middle; public bool Mine;   // Band: 2, 5 or 6 GHz. Middle: of the whole width, in MHz
        public int Percent { get { return Math.Max(0, Math.Min(100, 2 * (Dbm + 100))); } }
    }
    class WifiLook { public string Problem, Page; public List<WifiNet> Nets = new List<WifiNet>(); public WifiNet Mine { get { return Nets.FirstOrDefault(n => n.Mine); } } }

    // Which Wi-Fi networks are around, how strong they are, and which channels are crowded. Only listens: the names are what
    // every phone in range sees too, and nothing about them is kept.
    static class Wifi
    {
        [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(uint version, IntPtr reserved, out uint negotiated, out IntPtr h);
        [DllImport("wlanapi.dll")] static extern int WlanCloseHandle(IntPtr h, IntPtr reserved);
        [DllImport("wlanapi.dll")] static extern int WlanEnumInterfaces(IntPtr h, IntPtr reserved, out IntPtr list);
        [DllImport("wlanapi.dll")] static extern int WlanScan(IntPtr h, [MarshalAs(UnmanagedType.LPStruct)] Guid iface, IntPtr ssid, IntPtr ie, IntPtr reserved);
        [DllImport("wlanapi.dll")] static extern int WlanGetNetworkBssList(IntPtr h, [MarshalAs(UnmanagedType.LPStruct)] Guid iface, IntPtr ssid, int type, bool security, IntPtr reserved, out IntPtr list);
        [DllImport("wlanapi.dll")] static extern int WlanQueryInterface(IntPtr h, [MarshalAs(UnmanagedType.LPStruct)] Guid iface, int op, IntPtr reserved, out int size, out IntPtr data, IntPtr type);
        [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr p);

        const int Denied = 5, NoService = 1062, RadioOff = unchecked((int)0x80342002);

        // fresh: asks the adapter to listen on every channel first, which takes about four seconds.
        internal static Func<bool, CancellationToken, WifiLook> Reader = (fresh, stop) =>
        {
            var look = new WifiLook(); uint v; IntPtr h = IntPtr.Zero, list = IntPtr.Zero; int rc;
            try { rc = WlanOpenHandle(2, IntPtr.Zero, out v, out h); } catch (DllNotFoundException) { rc = NoService; }
            if (rc != 0) { look.Problem = L.T("This PC has no Wi-Fi, or Windows' Wi-Fi service is off."); return look; }
            try
            {
                var ids = new List<Guid>();
                if (WlanEnumInterfaces(h, IntPtr.Zero, out list) == 0) { int n = Marshal.ReadInt32(list); for (int i = 0; i < n; i++) ids.Add((Guid)Marshal.PtrToStructure(list + 8 + i * 532, typeof(Guid))); WlanFreeMemory(list); }
                if (ids.Count == 0) { look.Problem = L.T("This PC has no Wi-Fi adapter."); return look; }
                int worst = 0;
                if (fresh) { foreach (var id in ids) { rc = WlanScan(h, id, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); if (rc != 0) worst = rc; } for (int i = 0; i < 42 && !stop.IsCancellationRequested; i++) Thread.Sleep(100); }
                foreach (var id in ids)
                {
                    string mine = null; int size; IntPtr data;
                    if (WlanQueryInterface(h, id, 7, IntPtr.Zero, out size, out data, IntPtr.Zero) == 0) { if (size >= 566 && Marshal.ReadInt32(data) == 1) mine = Hex(data + 560); WlanFreeMemory(data); }
                    rc = WlanGetNetworkBssList(h, id, IntPtr.Zero, 3, false, IntPtr.Zero, out list);
                    if (rc != 0) { worst = rc; continue; }
                    try
                    {
                        int all = Marshal.ReadInt32(list), n = Marshal.ReadInt32(list, 4);
                        for (int i = 0; i < n && 8 + (i + 1) * 360 <= all; i++)
                        {
                            var e = list + 8 + i * 360; int at = Marshal.ReadInt32(e, 352), len = Marshal.ReadInt32(e, 356); var ie = new byte[0];
                            if (at > 0 && len > 0 && len < 65536 && 8 + i * 360 + (long)at + len <= all) { ie = new byte[len]; Marshal.Copy(e + at, ie, 0, len); }
                            var name = new byte[Math.Max(0, Math.Min(32, Marshal.ReadInt32(e)))]; Marshal.Copy(e + 4, name, 0, name.Length);
                            var w = Make(name, Hex(e + 40), Marshal.ReadInt32(e, 52), Marshal.ReadInt32(e, 56), Marshal.ReadInt32(e, 92) / 1000.0, ie); if (w == null) continue;
                            w.Mine = w.Id == mine; var old = look.Nets.FirstOrDefault(x => x.Id == w.Id); if (old != null) { if (old.Dbm >= w.Dbm && !w.Mine) continue; look.Nets.Remove(old); }
                            look.Nets.Add(w);
                        }
                    }
                    finally { WlanFreeMemory(list); }
                }
                if (look.Nets.Count == 0)
                    if (worst == Denied) { look.Problem = L.T("Windows shows the Wi-Fi networks around you only when Location is on, because they give away where you are. Turn on Location services and \"Let desktop apps access your location\", then look again."); look.Page = "ms-settings:privacy-location"; }
                    else if (worst == RadioOff) { look.Problem = L.T("Wi-Fi is turned off on this PC. Turn it on, then look again."); look.Page = "ms-settings:network-wifi"; }
                    else look.Problem = L.T("No Wi-Fi network is in range, or Wi-Fi is turned off.");
                return look;
            }
            finally { WlanCloseHandle(h, IntPtr.Zero); }
        };

        static string Hex(IntPtr p) { var b = new byte[6]; Marshal.Copy(p, b, 0, 6); return BitConverter.ToString(b); }

        internal static int ChannelOf(double mhz, out int band)
        {
            int m = (int)Math.Round(mhz);
            if (m == 2484) { band = 2; return 14; } if (m >= 2412 && m <= 2472) { band = 2; return (m - 2407) / 5; }
            if (m == 5935) { band = 6; return 2; } if (m >= 5955 && m <= 7115) { band = 6; return (m - 5950) / 5; }
            if (m >= 5000 && m < 5925) { band = 5; return (m - 5000) / 5; }
            band = 0; return 0;
        }

        static readonly Dictionary<int, string> Kinds = new Dictionary<int, string> { { 4, "a" }, { 5, "b" }, { 6, "g" }, { 7, "Wi-Fi 4" }, { 8, "Wi-Fi 5" }, { 10, "Wi-Fi 6" }, { 11, "Wi-Fi 7" } };

        // From what the router announces about itself. The announcement comes from outside: every length in it is checked.
        internal static WifiNet Make(byte[] name, string id, int phy, int dbm, double mhz, byte[] ie)
        {
            int band, ch = ChannelOf(mhz, out band); if (ch == 0) return null;
            string s = Encoding.UTF8.GetString(name); s = new string(s.Where(c => !char.IsControl(c)).ToArray()).Trim();
            string kind; Kinds.TryGetValue(phy, out kind);
            var w = new WifiNet { Name = s, Id = id, Dbm = dbm, Mhz = mhz, Middle = mhz, Channel = ch, Band = band, Kind = band == 6 && phy == 10 ? "Wi-Fi 6E" : kind ?? "" };
            for (int i = 0; i + 2 <= ie.Length; )
            {
                int t = ie[i], n = ie[i + 1], d = i + 2; if (d + n > ie.Length) break; i = d + n;
                if (t == 61 && n >= 2 && w.Width == 20 && (ie[d + 1] & 4) != 0 && (ie[d + 1] & 3) != 0) { w.Width = 40; w.Middle = mhz + ((ie[d + 1] & 3) == 1 ? 10 : -10); }
                else if (t == 192 && n >= 3 && ie[d] >= 1 && band == 5)
                {
                    int a = ie[d + 1], b = ie[d + 2]; w.Width = ie[d] >= 2 || b != 0 && Math.Abs(b - a) == 8 ? 160 : 80;
                    int c = w.Width == 160 && b != 0 ? b : a; if (c > 0) w.Middle = 5000 + c * 5;
                }
                else if (t == 255 && n >= 7 && ie[d] == 36 && band == 6)   // Wi-Fi 6 on 6 GHz: its channel comes after the optional parts
                {
                    int f = ie[d + 1] | ie[d + 2] << 8 | ie[d + 3] << 16, p = d + 7 + ((f & 0x4000) != 0 ? 3 : 0) + ((f & 0x8000) != 0 ? 1 : 0);
                    if ((f & 0x20000) != 0 && p + 5 <= d + n) { int k = ie[p + 1] & 3, a = ie[p + 2], b = ie[p + 3]; w.Width = new[] { 20, 40, 80, 160 }[k]; int c = k == 3 && b != 0 ? b : a; if (c > 0) w.Middle = 5950 + c * 5; }
                }
            }
            return w;
        }

        // ---- Which channel is quiet ----

        internal class Spot { public int Band, Channel; public double Low, High, Load; public int Others; }

        // The places a home router can stand without overlapping the next one. 5 GHz: blocks of 80 MHz, named by their first channel.
        internal static List<Spot> Spots(List<WifiNet> nets, int band)
        {
            var l = new List<Spot>();
            if (band == 2) foreach (int c in new[] { 1, 6, 11 }) l.Add(new Spot { Band = 2, Channel = c, Low = 2407 + c * 5 - 10, High = 2407 + c * 5 + 10 });
            if (band == 5) foreach (int c in new[] { 36, 52, 100, 116, 132, 149 }) l.Add(new Spot { Band = 5, Channel = c, Low = 5000 + c * 5 - 10, High = 5000 + c * 5 + 70 });
            foreach (var s in l)
                foreach (var n in nets.Where(n => n.Band == band && !n.Mine))
                {
                    double over = Math.Min(s.High, n.Middle + n.Width / 2.0) - Math.Max(s.Low, n.Middle - n.Width / 2.0); if (over <= 1) continue;
                    s.Others++; s.Load += Math.Pow(n.Percent / 100.0, 2) * Math.Min(1, over / Math.Min(n.Width, s.High - s.Low));
                }
            return l;
        }

        // The quietest one. 36 and 149 win when it's close: on the others a router must leave when it hears a radar.
        internal static Spot Best(List<Spot> l) { return l.OrderBy(s => s.Load + (s.Band == 5 && s.Channel != 36 && s.Channel != 149 ? 0.4 : 0)).FirstOrDefault(); }

        internal static string Advice(WifiLook k, out Sev sev)
        {
            sev = Sev.Info; if (k.Problem != null) { sev = Sev.Warn; return k.Problem; }
            var me = k.Mine; string s = L.F("{0} in range.", L.Plural(k.Nets.Count, "Wi-Fi network", "Wi-Fi networks"));
            if (me == null)
            {
                var b2 = Best(Spots(k.Nets, 2)); var b5 = Best(Spots(k.Nets, 5));
                return s + " " + L.F("The quietest channels here: {0} at 2.4 GHz and {1} at 5 GHz.", b2.Channel, b5.Channel);
            }
            string signal = me.Percent >= 70 ? L.T("strong") : me.Percent >= 45 ? L.T("fine") : L.T("weak"); sev = me.Percent >= 45 ? Sev.Good : Sev.Warn;
            s += " " + L.F("Yours is on channel {0} at {1} GHz, and its signal is {2} ({3}%).", me.Channel, me.Band == 2 ? "2.4" : me.Band.ToString(), signal, me.Percent);
            if (me.Percent < 45) s += " " + (me.Band == 2 ? L.T("Move closer to the router, or put it higher and in the open.") : L.T("Move closer to the router, or use its 2.4 GHz network: it's slower but reaches farther."));
            if (me.Band == 6) return s;
            var spots = Spots(k.Nets, me.Band); var here = spots.OrderBy(x => Math.Abs((x.Low + x.High) / 2 - me.Middle)).First(); var best = Best(spots);
            if (me.Band == 2 && me.Channel != 1 && me.Channel != 6 && me.Channel != 11) { sev = Sev.Warn; return s + " " + L.F("Channel {0} overlaps two others: set your router to {1}.", me.Channel, best.Channel); }
            if (best.Channel != here.Channel && here.Load > best.Load + 0.5 && here.Load > best.Load * 1.6) { sev = Sev.Warn; return s + " " + L.F("It shares its channel with {0}. {1} is quieter: change it on your router's page.", L.Plural(here.Others, "neighbor", "neighbors"), best.Channel); }
            return s + " " + L.T("Its channel is a good one.");
        }
    }

    // The networks as hills over the channels they use: where hills overlap, they slow each other down.
    class WifiChart : Control
    {
        List<WifiNet> nets = new List<WifiNet>(); int band = 2;
        static readonly Color[] Dark = { Color.FromArgb(96, 165, 250), Color.FromArgb(251, 146, 60), Color.FromArgb(74, 222, 128), Color.FromArgb(244, 114, 182), Color.FromArgb(250, 204, 21), Color.FromArgb(167, 139, 250), Color.FromArgb(45, 212, 191), Color.FromArgb(248, 113, 113) };
        static readonly Color[] Light = { Color.FromArgb(29, 78, 216), Color.FromArgb(194, 65, 12), Color.FromArgb(21, 128, 61), Color.FromArgb(190, 24, 93), Color.FromArgb(133, 77, 14), Color.FromArgb(109, 40, 217), Color.FromArgb(15, 118, 110), Color.FromArgb(185, 28, 28) };

        public WifiChart() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); BackColor = Theme.Panel; ForeColor = Theme.Text; Font = Theme.Base; }
        public void Show(List<WifiNet> l, int b) { nets = l.Where(n => n.Band == b).OrderBy(n => n.Mine).ThenBy(n => n.Dbm).ToList(); band = b; AccessibleName = L.F("Channels at {0} GHz", b == 2 ? "2.4" : b.ToString()); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            double low = band == 2 ? 2397 : band == 5 ? 5160 : 5940, high = band == 2 ? 2487 : band == 5 ? 5900 : 7125;
            int left = Ui.S(44), right = Width - Ui.S(12), top = Ui.S(22), floor = Height - Ui.S(24); if (right - left < 50 || floor - top < 30) return;
            Func<double, float> x = m => (float)(left + (m - low) / (high - low) * (right - left)); Func<double, float> y = p => (float)(floor - p / 100 * (floor - top));
            using (var line = new Pen(Theme.Border))
            {
                foreach (int p in new[] { 0, 50, 100 }) { g.DrawLine(line, left, y(p), right, y(p)); TextRenderer.DrawText(g, p + "%", Font, new Rectangle(0, (int)y(p) - Ui.S(10), left - Ui.S(6), Ui.S(20)), Theme.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter); }
                var marks = band == 2 ? Enumerable.Range(1, 13).ToArray() : band == 5 ? new[] { 36, 52, 64, 100, 116, 132, 149, 165 } : new[] { 1, 33, 65, 97, 129, 161, 193, 225 };
                foreach (int c in marks) { double m = band == 2 ? 2407 + c * 5 : band == 5 ? 5000 + c * 5 : 5950 + c * 5; TextRenderer.DrawText(g, c.ToString(), Font, new Rectangle((int)x(m) - Ui.S(20), floor + Ui.S(2), Ui.S(40), Ui.S(20)), Theme.Muted, TextFormatFlags.HorizontalCenter); }
            }
            var colors = Theme.Light ? Light : Dark; var taken = new List<Rectangle>();
            for (int i = 0; i < nets.Count; i++)
            {
                var n = nets[i]; var c = n.Mine ? Theme.Accent : colors[Math.Abs(n.Id.GetHashCode()) % colors.Length];
                float a = x(n.Middle - n.Width / 2.0), b = x(n.Middle + n.Width / 2.0), t = y(Math.Max(4, n.Percent)), slope = Math.Min((b - a) / 4, Ui.S(18));
                using (var p = new GraphicsPath())
                {
                    p.AddBezier(a, floor, a + slope * 0.6f, floor, a + slope * 0.4f, t, a + slope, t); p.AddLine(a + slope, t, b - slope, t); p.AddBezier(b - slope, t, b - slope * 0.4f, t, b - slope * 0.6f, floor, b, floor);
                    using (var f = new SolidBrush(Color.FromArgb(n.Mine ? 70 : 28, c))) g.FillPath(f, p); using (var pen = new Pen(c, Ui.S(n.Mine ? 3 : 1))) g.DrawPath(pen, p);
                }
            }
            // Names on the strongest hills, as long as there's room.
            foreach (var n in nets.AsEnumerable().Reverse().Where(n => n.Name.Length > 0))
            {
                var size = TextRenderer.MeasureText(g, n.Name, n.Mine ? Theme.Bold : Font); int w = Math.Min(size.Width, Ui.S(150)); var r = new Rectangle(Math.Max(left, Math.Min(right - w, (int)x(n.Middle) - w / 2)), Math.Max(0, (int)y(Math.Max(4, n.Percent)) - Ui.S(19)), w, Ui.S(18));
                if (taken.Any(o => o.IntersectsWith(r))) continue; taken.Add(r);
                TextRenderer.DrawText(g, n.Name, n.Mine ? Theme.Bold : Font, r, n.Mine ? Theme.Text : colors[Math.Abs(n.Id.GetHashCode()) % colors.Length], TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter);
            }
            if (nets.Count == 0) TextRenderer.DrawText(g, L.T("Nothing on this band."), Font, new Rectangle(left, top + (floor - top) / 2, right - left, (floor - top) / 2), Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    // Repair → Wi-Fi around me.
    class WifiDialog : ListDialog
    {
        readonly WifiChart chart; readonly RadioButton[] bands; readonly Button again, open; readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 6000 };
        CancellationTokenSource stop; WifiLook look = new WifiLook(); bool chosen;

        public static void Open(IWin32Window owner) { using (var d = new WifiDialog(true)) d.ShowDialog(owner); }

        internal WifiDialog(bool start) : this(start, new TableLayoutPanel()) { }
        WifiDialog(bool start, TableLayoutPanel top) : base("Wi-Fi around me", 860, 660,
            "Every Wi-Fi network this PC hears, and the channels they use. Networks on the same channel take turns, so a crowded one is slower. With a laptop, walk around: the list follows every few seconds.",
            "The channel is changed on your router's page, under Wi-Fi or Wireless. At 2.4 GHz only 1, 6 and 11 don't overlap.", top)
        {
            top.ColumnCount = 1; top.Dock = DockStyle.Fill; top.AutoSize = true; top.AutoSizeMode = AutoSizeMode.GrowAndShrink; top.BackColor = Theme.Bg; top.Margin = Padding.Empty; top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); top.RowStyles.Add(new RowStyle(SizeType.Absolute, Ui.S(36))); top.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            bands = new[] { 2, 5, 6 }.Select(b => { var r = new ThemedRadio { Text = b == 2 ? "2.4 GHz" : b + " GHz", AutoSize = true, ForeColor = Theme.Text, BackColor = Theme.Bg, Font = Theme.Base, Tag = b, Checked = b == 2, Margin = new Padding(0, Ui.S(4), Ui.S(18), Ui.S(4)) }; return (RadioButton)r; }).ToArray();
            top.Controls.Add(Strip(bands)); chart = new WifiChart { Dock = DockStyle.Top, Height = Ui.S(210), Margin = new Padding(0, 0, 0, Ui.S(8)) }; top.Controls.Add(chart);
            foreach (var r in bands) r.CheckedChanged += (s, e) => { if (((RadioButton)s).Checked) chart.Show(look.Nets, (int)((RadioButton)s).Tag); };
            foreach (var r in bands) r.Click += (s, e) => chosen = true;
            Ui.Col(grid, "Name", 32); Ui.Tip(Ui.Col(grid, "Signal", 12, "0'%'"), "100% is right beside the router. Under 45% it gets slow and drops."); Ui.Col(grid, "Channel", 11); Ui.Col(grid, "Band", 12);
            Ui.Tip(Ui.Col(grid, "Width", 12), "Wider is faster, but it takes room from the neighbors and hears more of them."); Ui.Col(grid, "Kind", 14); Ui.Col(grid, "", 12);
            again = Ui.Btn("Look again", async (s, e) => await Go(true), true); open = Ui.Btn("Open the Windows setting", (s, e) => { if (look.Page != null) Util.Open(look.Page); }); open.Visible = false; foot.Controls.Add(again); foot.Controls.Add(open);
            chart.Show(look.Nets, 2);
            tick.Tick += async (s, e) => { if (stop == null && look.Problem == null) await Go(true); }; FormClosing += (s, e) => { tick.Stop(); if (stop != null) stop.Cancel(); }; Disposed += (s, e) => tick.Dispose();
            Action size = () => chart.Height = Math.Max(Ui.S(84), Math.Min(Ui.S(210), Ui.S(210) - (Ui.S(660) - ClientSize.Height) * 7 / 10)); Resize += (s, e) => size(); size();   // a small screen: the list keeps its room
            if (start) Shown += async (s, e) => { await Go(true); if (!closing && !IsDisposed) tick.Start(); };
        }

        internal async Task Go(bool fresh)
        {
            if (stop != null) return;
            var c = stop = new CancellationTokenSource(); if (look.Nets.Count == 0) { Tell(Sev.Info, L.T("Listening on every channel…")); bar.Style = ProgressBarStyle.Marquee; bar.Visible = true; } again.Enabled = false;
            var slow = Task.Delay(12000, c.Token).ContinueWith(t => { if (!t.IsCanceled) Later(() => { if (stop == c) Tell(Sev.Info, L.T("Still waiting. Windows may be asking in another window whether programs may know your location: say yes there.")); }); });
            WifiLook k; string err = null; k = await Task.Run(() => { try { return Wifi.Reader(fresh, c.Token); } catch (Exception ex) { err = ex.Message; return new WifiLook { Problem = ex.Message }; } });
            c.Cancel(); c.Dispose(); stop = null; if (closing || IsDisposed) return;
            if (err != null) Util.Log("Wi-Fi around me: " + err);
            look = k; again.Enabled = true; bar.Visible = false; open.Visible = k.Page != null;
            Sev sev; string s = Wifi.Advice(k, out sev); Tell(sev, s);
            if (!chosen && k.Nets.Count > 0) { int b = k.Mine != null ? k.Mine.Band : k.Nets.Any(n => n.Band == 2) ? 2 : 5; foreach (var r in bands) if ((int)r.Tag == b) r.Checked = true; }
            foreach (var r in bands) { int b = (int)r.Tag; r.Text = (b == 2 ? "2.4 GHz" : b + " GHz") + " (" + k.Nets.Count(n => n.Band == b) + ")"; }
            chart.Show(k.Nets, (int)bands.First(r => r.Checked).Tag);
            string keep = Picked<WifiNet>() == null ? null : Picked<WifiNet>().Id; int from = grid.FirstDisplayedScrollingRowIndex; grid.Rows.Clear();
            foreach (var n in k.Nets.OrderByDescending(n => n.Mine).ThenByDescending(n => n.Dbm))
            {
                int i = grid.Rows.Add(n.Name.Length > 0 ? n.Name : L.T("(hidden)"), n.Percent, n.Channel, n.Band == 2 ? "2.4 GHz" : n.Band + " GHz", n.Width + " MHz", n.Kind, n.Mine ? L.T("yours") : ""); var r = grid.Rows[i]; r.Tag = n; r.Cells[0].ToolTipText = n.Id.Replace('-', ':');
                if (n.Mine) r.DefaultCellStyle.Font = Theme.Bold; if (n.Id == keep) r.Selected = true;
            }
            if (from > 0 && from < grid.Rows.Count) grid.FirstDisplayedScrollingRowIndex = from;
        }
    }
}
