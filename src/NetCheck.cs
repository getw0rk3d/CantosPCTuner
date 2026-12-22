using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // A row of pings to one place.
    class PingStat
    {
        public int Sent, Got;
        public double Ms, Jitter;   // the middle answer time, and how much it jumps from one to the next
        public double Loss { get { return Sent == 0 ? 0 : 100.0 * (Sent - Got) / Sent; } }
        public bool Answers { get { return Got > 0; } }
        public PingStat() { }
        public PingStat(int sent, int got, double ms, double jitter) { Sent = sent; Got = got; Ms = ms; Jitter = jitter; }

        public static PingStat From(List<double?> times)
        {
            var ok = times.Where(t => t.HasValue).Select(t => t.Value).ToList();
            var p = new PingStat { Sent = times.Count, Got = ok.Count };
            if (ok.Count == 0) return p;
            p.Jitter = ok.Count < 2 ? 0 : ok.Zip(ok.Skip(1), (a, b) => Math.Abs(a - b)).Average();
            var s = ok.OrderBy(x => x).ToList();
            p.Ms = s[s.Count / 2];
            return p;
        }
    }

    class NetInput
    {
        public bool Up, Wifi, Vpn;
        public string Adapter = "", Gateway, DnsServer;
        public long Bps;
        public int? Signal;            // Wi-Fi, in percent; null when Windows doesn't say
        public PingStat Router = new PingStat(), Net1 = new PingStat(), Net2 = new PingStat();
        public int? DnsMs;
        public string Web = "none";    // "ok", "portal" (a sign-in page answers instead) or "none"
    }

    // Repair → Internet check: is a slow or dropping connection this PC, the Wi-Fi, the router or the provider? It pings the
    // router and two well-known addresses at the same time: whichever step starts losing answers is the weak one.
    static class NetCheck
    {
        const int Pings = 20;

        [DllImport("iphlpapi.dll")] static extern int GetBestInterface(uint dest, out int index);
        [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(uint version, IntPtr reserved, out uint negotiated, out IntPtr handle);
        [DllImport("wlanapi.dll")] static extern int WlanCloseHandle(IntPtr handle, IntPtr reserved);
        [DllImport("wlanapi.dll")] static extern int WlanQueryInterface(IntPtr handle, [MarshalAs(UnmanagedType.LPStruct)] Guid iface, int op, IntPtr reserved, out int size, out IntPtr data, IntPtr type);
        [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr p);

        // The Wi-Fi signal in percent (−50 dBm and better = 100, −100 dBm = 0), without the network's name or address:
        // Windows ties those to the location permission.
        internal static int? Signal(string id)
        {
            IntPtr h; uint v;
            if (WlanOpenHandle(2, IntPtr.Zero, out v, out h) != 0) return null;
            try
            {
                int size; IntPtr data;
                if (WlanQueryInterface(h, new Guid(id), 0x10000102 /* RSSI */, IntPtr.Zero, out size, out data, IntPtr.Zero) != 0) return null;
                try { return size >= 4 ? Percent(Marshal.ReadInt32(data)) : (int?)null; } finally { WlanFreeMemory(data); }
            }
            catch { return null; }
            finally { WlanCloseHandle(h, IntPtr.Zero); }
        }

        public static int? Percent(int dbm) { return dbm >= 0 || dbm < -120 ? (int?)null : Math.Max(0, Math.Min(100, 2 * (dbm + 100))); }

        static readonly Regex VpnName = new Regex(@"\bvpn\b|wireguard|wintun|tap-windows|openvpn|nordlynx|tailscale|zerotier|anyconnect|fortinet|globalprotect|warp|expressvpn|surfshark|proton|mullvad", RegexOptions.IgnoreCase);

        // The adapter Windows sends internet traffic through (a VPN's, when one carries everything).
        internal static NetworkInterface Way()
        {
            int ix;
            if (GetBestInterface(BitConverter.ToUInt32(IPAddress.Parse("1.1.1.1").GetAddressBytes(), 0), out ix) != 0) return null;
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                try { if (n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.GetIPProperties().GetIPv4Properties().Index == ix) return n; } catch { }
            return null;
        }

        internal static bool IsVpn(NetworkInterface n)
        {
            return n.NetworkInterfaceType == NetworkInterfaceType.Ppp || n.NetworkInterfaceType == NetworkInterfaceType.Tunnel || VpnName.IsMatch(n.Name + " " + n.Description);
        }

        internal static string GatewayOf(NetworkInterface n)
        {
            var gw = n.GetIPProperties().GatewayAddresses.Select(g => g.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any));
            return gw == null ? null : gw.ToString();
        }

        static PingStat Ping(string address, CancellationToken ct)
        {
            var times = new List<double?>();
            using (var p = new Ping())
                for (int i = 0; i < Pings && !ct.IsCancellationRequested; i++)
                {
                    int at = Environment.TickCount;
                    try { var r = p.Send(address, 1200); times.Add(r.Status == IPStatus.Success ? (double?)r.RoundtripTime : null); } catch { times.Add(null); }
                    if (times.Count == 6 && times.All(t => !t.HasValue)) break;   // it doesn't answer at all
                    int rest = 250 - (Environment.TickCount - at);
                    if (rest > 0) Thread.Sleep(rest);
                }
            return PingStat.From(times);
        }

        // Windows' own test page: its text, or something else (a hotel or airport sign-in page), or nothing.
        static string Web()
        {
            try
            {
                var rq = (HttpWebRequest)WebRequest.Create("http://www.msftconnecttest.com/connecttest.txt");
                rq.Timeout = 6000; rq.ReadWriteTimeout = 6000; rq.UserAgent = "CantosPCTuner"; rq.AllowAutoRedirect = false;
                using (var rs = (HttpWebResponse)rq.GetResponse())
                using (var sr = new StreamReader(rs.GetResponseStream()))
                    return sr.ReadToEnd().StartsWith("Microsoft Connect Test") ? "ok" : "portal";
            }
            catch { return "none"; }
        }

        public static NetInput Measure(CancellationToken ct)
        {
            var i = new NetInput();
            var n = Way();
            if (n == null) return i;
            i.Up = true; i.Adapter = n.Name; i.Bps = n.Speed;
            i.Wifi = n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
            i.Vpn = IsVpn(n);
            var ip = n.GetIPProperties();
            i.Gateway = GatewayOf(n);
            var dns = ip.DnsAddresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? ip.DnsAddresses.FirstOrDefault();
            i.DnsServer = dns == null ? null : dns.ToString();
            if (i.Wifi) i.Signal = Signal(n.Id);
            var jobs = new List<Task>
            {
                Task.Factory.StartNew(() => { if (i.Gateway != null) i.Router = Ping(i.Gateway, ct); }, TaskCreationOptions.LongRunning),
                Task.Factory.StartNew(() => i.Net1 = Ping("1.1.1.1", ct), TaskCreationOptions.LongRunning),
                Task.Factory.StartNew(() => i.Net2 = Ping("8.8.8.8", ct), TaskCreationOptions.LongRunning),
                Task.Factory.StartNew(() => { if (i.DnsServer != null) i.DnsMs = Dns.Speed(i.DnsServer); i.Web = Web(); }, TaskCreationOptions.LongRunning)
            };
            Task.WaitAll(jobs.ToArray());
            return i;
        }

        static Finding F(Sev s, string title, string detail) { return new Finding(s, "Internet", title, detail, null); }

        static string Stat(PingStat p)
        {
            return L.F("answers in {0} ms, {1} of {2} came back", p.Ms.ToString("0"), p.Got, p.Sent) + (p.Jitter >= 10 ? ", " + L.F("jumping by {0} ms", p.Jitter.ToString("0")) : "");
        }

        // The rows, from this PC outwards. `verdict` says in a sentence where the problem is.
        public static List<Finding> Judge(NetInput i, out string verdict, out Sev worst)
        {
            var l = new List<Finding>();
            verdict = null; worst = Sev.Good;
            if (!i.Up)
            {
                verdict = L.T("This PC isn't connected to a network."); worst = Sev.Bad;
                l.Add(F(Sev.Bad, "This PC has no connection", "Plug in the network cable, or join a Wi-Fi network from the taskbar. Check that airplane mode is off."));
                return l;
            }
            // Two addresses, so one that's busy or blocked doesn't count: the better of the two is the line itself.
            var net = !i.Net2.Answers || (i.Net1.Answers && i.Net1.Loss <= i.Net2.Loss) ? i.Net1 : i.Net2;
            bool netLoses = !net.Answers || net.Loss >= 10, netSlow = net.Answers && net.Ms > 100, netJumps = net.Answers && net.Jitter > 30;
            // A router may just not answer pings: it's only the weak step when the internet behind it suffers too.
            bool near = i.Router.Answers && (netLoses || netSlow || netJumps) && (i.Router.Loss >= 10 || i.Router.Ms > (i.Wifi ? 40 : 15) || i.Router.Jitter > 25);
            bool weak = i.Wifi && i.Signal.HasValue && i.Signal.Value < 45;

            // 1. This PC
            string link = i.Bps > 0 && i.Bps < 100000000000L ? L.F("Connected at {0} Mbit/s.", (i.Bps / 1000000).ToString("N0", L.Culture)) : L.T("Connected.");
            if (i.Wifi)
                l.Add(F(weak ? Sev.Warn : Sev.Good, i.Signal.HasValue ? L.F("Wi-Fi signal: {0}%", i.Signal.Value) : L.T("Connected by Wi-Fi"),
                    link + " " + (weak ? L.T("The signal is weak here: move closer to the router, or use a cable. Walls, floors and microwave ovens weaken it.")
                                       : i.Signal.HasValue ? "" : L.T("Windows doesn't say how strong the signal is."))));
            else if (!i.Vpn && i.Bps > 0 && i.Bps <= 100000000)
                l.Add(F(Sev.Info, L.F("The cable runs at only {0} Mbit/s", i.Bps / 1000000), "Most PCs and routers do 1,000. It's usually an old or damaged cable, or an older router. Try another cable (Cat 5e or newer)."));
            else l.Add(F(Sev.Good, i.Vpn ? L.F("Connected through {0}", i.Adapter) : L.T("Connected by cable"), link));
            if (i.Vpn) l.Add(F(Sev.Info, "A VPN carries this PC's internet", "It adds a detour, so everything below includes it. Turn it off and check again to compare."));

            // 2. The router
            if (i.Router.Answers)
                l.Add(F(near ? Sev.Bad : Sev.Good, near ? L.T("The step to the router is unsteady") : L.T("The router answers well"), L.T("Your router") + " " + Stat(i.Router) + "." +
                    (near ? " " + (i.Wifi ? L.T("Move closer, or try a cable to compare. If a cable fixes it, it's the Wi-Fi.") : L.T("Try another cable or another port on the router, then restart the router.")) : "")));
            else if (i.Gateway != null)
                l.Add(net.Answers || i.Web == "ok" ? F(Sev.Good, "The router is working", "It doesn't answer test signals, but it lets everything through.")
                                                   : F(Sev.Bad, "The router doesn't answer", "Restart it: unplug it for 10 seconds and give it 2 minutes to come back."));

            // 3. The internet behind it
            if (!net.Answers)
                l.Add(i.Web == "ok" ? F(Sev.Good, "The internet is reachable", "Websites load. This network blocks test signals, so lost data can't be measured here.")
                    : F(Sev.Bad, "The internet doesn't answer", i.Router.Answers ? "The router works, so it's the line behind it. Restart the router and any modem. Still nothing after 5 minutes? Call your provider: it may be an outage." : "Nothing gets past the router."));
            else
            {
                bool bad = !near && (netLoses || netSlow || netJumps);
                l.Add(F(near || !bad ? near ? Sev.Warn : Sev.Good : netLoses ? Sev.Bad : Sev.Warn,
                    netLoses ? L.F("{0}% of the data to the internet gets lost", net.Loss.ToString("0")) : netSlow ? L.T("The internet answers slowly") : netJumps ? L.T("The internet's speed jumps around") : L.T("The internet answers well"),
                    L.T("The internet") + " " + Stat(net) + "." +
                    (near ? " " + L.T("It starts at the step before: fix that one first.")
                     : netLoses ? " " + L.T("The router answers fine, so it's the line or your provider. Restart the router; if it stays, call them and mention the lost data.")
                     : netSlow ? " " + L.T("Normal for satellite and some mobile internet. Otherwise something may be using the line (downloads, updates, someone streaming), or it's your provider.")
                     : netJumps ? " " + L.T("Calls and games stutter. Usually someone is using the line fully: a download, a backup or an update.") : "")));
            }

            // 4. Finding websites
            bool dnsBad = i.DnsServer != null && net.Answers && (!i.DnsMs.HasValue || i.DnsMs.Value > 120);
            if (i.DnsServer != null && (net.Answers || i.DnsMs.HasValue))
                l.Add(dnsBad ? F(Sev.Warn, i.DnsMs.HasValue ? L.F("Finding websites is slow ({0} ms)", i.DnsMs.Value) : L.T("The DNS server doesn't answer"), "Each new website waits for it. Cloudflare or Google may be faster: DNS server lets you test them first.").WithFix("dns", "DNS server")
                             : F(Sev.Good, L.F("Websites are found quickly ({0} ms)", i.DnsMs ?? 0), ""));

            // 5. A page
            if (i.Web == "portal") l.Add(F(Sev.Warn, "This network wants you to sign in first", "Open a website in your browser: the network's own sign-in page appears (hotels, airports, cafés).").WithFix("url:http://www.msftconnecttest.com/redirect", "Open it"));
            else if (i.Web == "none" && net.Answers) l.Add(F(Sev.Warn, "The test page didn't load", "The line works, but a website doesn't. A firewall, a proxy or the DNS server may be in the way. Security shows whether a proxy is set."));
            else if (i.Web == "ok") l.Add(F(Sev.Good, "Websites load", ""));

            worst = l.Max(f => f.Sev);
            verdict = i.Web == "portal" ? L.T("The network wants you to sign in first.")
                : near ? (i.Wifi ? L.T("The weak spot is the Wi-Fi between this PC and the router.") : L.T("The weak spot is the cable or the router, not your provider."))
                : !net.Answers && i.Web != "ok" ? (i.Router.Answers ? L.T("This PC and the router are fine. The problem is the line or your provider.") : i.Gateway == null ? L.T("Nothing answers. The problem is this network.") : L.T("The router doesn't answer. Restart it first."))
                : net.Answers && (netLoses || netSlow || netJumps) ? L.T("This PC and the router are fine. The problem is the line or your provider.")
                : dnsBad ? L.T("The line is fine. Finding websites (DNS) is what's slow.")
                : i.Web == "none" ? L.T("The line is fine, but websites don't load.")
                : weak ? L.T("It works, but the Wi-Fi signal is weak here.")
                : L.T("Your internet connection is fine right now.");
            return l;
        }
    }

    class NetCheckDialog : Form
    {
        readonly DataGridView grid;
        readonly Label verdict;
        readonly Button again;
        readonly NetInput given;
        readonly CancellationTokenSource stop = new CancellationTokenSource();

        bool thenWatch;

        public static void Open(IWin32Window owner)
        {
            bool watch;
            using (var d = new NetCheckDialog()) { d.ShowDialog(owner); watch = d.thenWatch; }
            if (watch) NetWatchDialog.Open(owner);
        }

        internal NetCheckDialog(NetInput sample) : this() { given = sample; }   // the screenshot test's made-up connection

        internal NetCheckDialog()
        {
            Text = L.T("Internet check"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Ui.S(860), Ui.S(540)); MinimumSize = new Size(Ui.S(640), Ui.S(420));
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Bg, Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), 0) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.Controls.Add(new Label { UseMnemonic = false, Text = L.T("Where a slow or dropping connection comes from, step by step from this PC outwards. It sends small test signals to your router, to Cloudflare (1.1.1.1) and Google (8.8.8.8), and looks up a few well-known websites. Problems that come and go only show while they last, so run it when it's bad."),
                                       ForeColor = Theme.Muted, AutoSize = true, MaximumSize = new Size(Ui.S(810), 0), Margin = new Padding(0, Ui.S(4), 0, Ui.S(8)) });
            verdict = new Label { UseMnemonic = false, Font = Theme.Bold, AutoSize = true, MaximumSize = new Size(Ui.S(810), 0), Margin = new Padding(0, 0, 0, Ui.S(8)) };
            t.Controls.Add(verdict);
            grid = Ui.Grid();
            grid.MultiSelect = false;
            var dot = Ui.Col(grid, "", 4);
            dot.AutoSizeMode = DataGridViewAutoSizeColumnMode.None; dot.Width = Ui.S(34); dot.SortMode = DataGridViewColumnSortMode.NotSortable;
            dot.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            dot.DefaultCellStyle.Font = new Font("Segoe UI", 12f);
            Ui.Tr(Ui.Col(grid, "What was checked", 32));
            Ui.Tr(Ui.Col(grid, "What to do / details", 55));
            var act = Ui.Tr(Ui.Col(grid, "Action", 14));
            act.DefaultCellStyle.Font = Theme.Bold;
            act.DefaultCellStyle.ForeColor = act.DefaultCellStyle.SelectionForeColor = Theme.Accent;
            Ui.Wrap(grid, 1, 2);
            grid.CellClick += (s, e) =>
            {
                var f = e.RowIndex >= 0 && e.ColumnIndex == 3 ? grid.Rows[e.RowIndex].Tag as Finding : null;
                if (f == null || f.Fix == null) return;
                if (f.Fix == "dns") DnsDialog.Open(this); else if (f.Fix.StartsWith("url:")) Util.Open(f.Fix.Substring(4));
            };
            t.Controls.Add(grid);
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(t);
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), 0) };
            var close = Ui.Btn("Close", (s, e) => Close());
            again = Ui.Btn("Check again", async (s, e) => await Check(), true);
            bar.Controls.Add(close); bar.Controls.Add(again);
            bar.Controls.Add(Ui.Btn("Watch for drops", (s, e) => { thenWatch = true; Close(); }));
            bar.Controls.Add(Ui.Btn("Speed test", (s, e) => Util.Open("https://speed.cloudflare.com")));
            bar.Controls.Add(Ui.Btn("Internet use", (s, e) => NetUseDialog.Open(this)));
            Controls.Add(bar);
            CancelButton = close;
            Load += async (s, e) => await Check();
            FormClosed += (s, e) => stop.Cancel();
        }

        internal async Task Check()
        {
            again.Enabled = false;
            verdict.Text = L.T("Checking for about 5 seconds…");
            verdict.ForeColor = Theme.Text;
            grid.Rows.Clear();
            Ui.Empty(grid, null);
            NetInput i = given;
            string err = null;
            if (i == null) await Task.Run(() => { try { i = NetCheck.Measure(stop.Token); } catch (Exception ex) { err = ex.GetBaseException().Message; } });
            if (IsDisposed || stop.IsCancellationRequested) return;
            again.Enabled = true;
            if (i == null) { verdict.Text = err; verdict.ForeColor = Theme.Warn; return; }
            string say; Sev worst;
            var l = NetCheck.Judge(i, out say, out worst);
            verdict.Text = say;
            verdict.ForeColor = worst == Sev.Bad ? Theme.Bad : worst == Sev.Warn ? Theme.Warn : Theme.Good;
            foreach (var f in l)
            {
                int r = grid.Rows.Add("●", f.Title, f.Detail, f.Fix != null ? f.FixText : "");
                grid.Rows[r].Tag = f;
                grid.Rows[r].Cells[0].Style.ForeColor = grid.Rows[r].Cells[0].Style.SelectionForeColor = Theme.For(f.Sev);
            }
            grid.ClearSelection();
        }
    }
}
