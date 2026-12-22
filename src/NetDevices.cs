using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // One device in the home network.
    class NetDevice
    {
        public string Ip = "", Mac = "", Name = "", Kind = "", Own = "";   // Kind: English, the list translates it. Own: the name the person gave it
        public bool Self, Router, New, Here, Unseen;   // Unseen: the hourly look found it, and the list wasn't opened since
        public DateTime First, Last;
        // Phones and laptops make up an address of their own for each network, so shops can't follow them around.
        public bool Private { get { int b; return Mac.Length >= 2 && int.TryParse(Mac.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b) && (b & 2) != 0; } }
        string maker; public string Maker { get { return maker ?? (maker = Makers.Of(Mac)); } }
        public string Shown { get { return Own.Length > 0 ? Own : Name; } }
    }

    // What one look found.
    class NetHome
    {
        public string Network = "", Router, Problem;   // Network: the router's hardware address, so two homes don't mix
        public List<NetDevice> Devices = new List<NetDevice>();
        public bool FirstTime;
    }

    // Repair → Who's on my network. Asks every address in the home network whether somebody's there (ARP, what every PC does
    // before it talks to another one), and then for names the ways TVs, printers and speakers announce themselves. All of it
    // stays inside the home network, and nothing is opened, tried or guessed.
    static class NetDevices
    {
        [DllImport("iphlpapi.dll", ExactSpelling = true)] static extern int SendARP(uint dest, uint source, byte[] mac, ref int length);

        const int Most = 1024;   // addresses asked at most: a /22, four times a normal home

        // ---- Looking ----

        internal static NetworkInterface HomeAdapter()
        {
            var way = NetCheck.Way();
            if (way != null && !NetCheck.IsVpn(way) && NetCheck.GatewayOf(way) != null) return way;
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces())   // behind a VPN: the real cable or Wi-Fi
                try { if (n.OperationalStatus == OperationalStatus.Up && !NetCheck.IsVpn(n) && (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) && NetCheck.GatewayOf(n) != null) return n; } catch { }
            return null;
        }

        internal static uint Num(IPAddress a) { var b = a.GetAddressBytes(); return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); }
        internal static IPAddress Addr(uint n) { return new IPAddress(new[] { (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n }); }

        // Every address that can belong to a device here. Only private networks: never the provider's or a public one.
        internal static List<uint> Range(IPAddress ip, IPAddress mask)
        {
            uint me = Num(ip), m = Num(mask);
            bool home = me >> 24 == 10 || me >> 20 == 0xAC1 || me >> 16 == 0xC0A8;
            if (!home) return new List<uint>();
            if (~m + 1 > Most || ~m == uint.MaxValue) m = 0xFFFFFF00;   // a very big network: the part around this PC
            uint first = (me & m) + 1, last = (me | ~m) - 1; var l = new List<uint>();
            for (uint a = first; a <= last && a >= first; a++) l.Add(a);
            return l;
        }

        internal static bool Near(IPAddress a)
        {
            var b = a.GetAddressBytes();
            return b.Length == 4 ? b[0] == 10 || b[0] == 127 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] >> 4 == 1 || b[0] == 169 && b[1] == 254 : a.IsIPv6LinkLocal || a.IsIPv6SiteLocal || (b[0] & 0xFE) == 0xFC;
        }

        internal static string Mac(byte[] b, int n) { return n < 6 ? "" : string.Join(":", b.Take(6).Select(x => x.ToString("X2"))); }

        static string Arp(uint ip, uint me)
        {
            var b = new byte[8]; int n = b.Length;
            var d = Addr(ip).GetAddressBytes(); var s = Addr(me).GetAddressBytes();
            return SendARP(BitConverter.ToUInt32(d, 0), BitConverter.ToUInt32(s, 0), b, ref n) == 0 ? Mac(b, n) : "";
        }

        internal static Func<Action<int, int>, CancellationToken, NetHome> Scan = (progress, stop) =>
        {
            var h = new NetHome();
            var n = HomeAdapter();
            if (n == null) { h.Problem = L.T("This PC isn't connected to a home network right now."); return h; }
            var own = n.GetIPProperties().UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
            var range = own == null ? new List<uint>() : Range(own.Address, own.IPv4Mask);
            if (range.Count == 0) { h.Problem = L.T("This connection isn't a home network, so there's nobody to list."); return h; }
            uint me = Num(own.Address); h.Router = NetCheck.GatewayOf(n);
            var found = new Dictionary<uint, string>(); int next = -1, done = 0;
            // Nobody answers at most addresses, and Windows waits seconds for each: so many at the same time.
            Action<List<uint>> ask = list =>
            {
                next = -1; int t0 = Environment.TickCount;
                var threads = Enumerable.Range(0, Math.Min(384, list.Count)).Select(i => new Thread(() =>
                {
                    int k;
                    while (!stop.IsCancellationRequested && (k = Interlocked.Increment(ref next)) < list.Count)
                    {
                        int early = k * 9 - (Environment.TickCount - t0); if (early > 0) Thread.Sleep(early);   // evenly, not all at once: Wi-Fi drops part of a burst
                        string mac = list[k] == me ? "" : Arp(list[k], me);
                        if (mac.Length > 0 && mac != "00:00:00:00:00:00") lock (found) found[list[k]] = mac;
                        progress(Math.Min(range.Count, Interlocked.Increment(ref done)), range.Count);
                    }
                }, 256 * 1024) { IsBackground = true }).ToList();
                foreach (var t in threads) t.Start();
                foreach (var t in threads) t.Join();
            };
            Dictionary<string, string[]> says = null;
            var names = Task.Factory.StartNew(() => says = Announced(own.Address, stop), TaskCreationOptions.LongRunning);
            ask(range);
            names.Wait();
            // A phone that dozes can miss the first question: whoever said something, or was here before, is asked once more.
            var quiet = says.Keys.Concat(Load().Select(x => x.Value.Ip)).Distinct().Select(x => { IPAddress a; return IPAddress.TryParse(x, out a) && a.AddressFamily == AddressFamily.InterNetwork ? Num(a) : 0; }).Where(x => x != me && range.Contains(x) && !found.ContainsKey(x)).ToList();
            if (quiet.Count > 0) ask(quiet);
            if (stop.IsCancellationRequested) return h;
            foreach (var f in found) h.Devices.Add(new NetDevice { Ip = Addr(f.Key).ToString(), Mac = f.Value, Router = Addr(f.Key).ToString() == h.Router });
            h.Devices.Add(new NetDevice { Ip = own.Address.ToString(), Mac = Mac(n.GetPhysicalAddress().GetAddressBytes(), 6), Name = Environment.MachineName, Self = true });
            // The address book is asked only when it's in this home too (the router, a Pi-hole): the list stays here.
            var books = n.GetIPProperties().DnsAddresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork && Near(a) && !IPAddress.IsLoopback(a)).Select(a => a.ToString()).Concat(new[] { h.Router }).Distinct().ToList();
            var known = HostNames(h.Devices.Where(d => !d.Self).Select(d => d.Ip).ToList(), books, own.Address, stop);
            foreach (var d in h.Devices) { string s; if (!d.Self && known.TryGetValue(d.Ip, out s)) d.Name = s; }
            foreach (var d in h.Devices)
            {
                string[] s; says.TryGetValue(d.Ip, out s);
                if (s != null && s[0].Length > 0 && !d.Self) d.Name = s[0];   // "Living Room TV" says more than "Chromecast-3f2a"
                d.Kind = d.Self ? "This PC" : d.Router ? "Router" : KindOf(d, s == null ? "" : s[1]);
            }
            var r = h.Devices.FirstOrDefault(d => d.Router); h.Network = r != null ? r.Mac : "";
            return h;
        };

        // The name the network knows a device by, without the network's own part ("nas.lan" → "nas"). Asked three ways: the
        // address book in this home, the device itself the Apple and Linux way (mDNS), and the Windows way (NetBIOS).
        static Dictionary<string, string> HostNames(List<string> ips, List<string> books, IPAddress me, CancellationToken stop)
        {
            var best = new Dictionary<string, string>(); var from3 = new Dictionary<string, int>();
            try
            {
                using (var u = new UdpClient(AddressFamily.InterNetwork))
                {
                    try { u.Client.IOControl(unchecked((int)0x9800000C), new byte[4], null); } catch { }   // a device that refuses doesn't end the listening
                    int t0 = Environment.TickCount, round = 0; var windows = WindowsName();
                    while (Environment.TickCount - t0 < 2600 && !stop.IsCancellationRequested)
                    {
                        if (round < 2 && Environment.TickCount - t0 >= round * 900)
                        {
                            round++;
                            foreach (var ip in ips.Where(x => !best.ContainsKey(x)))
                                foreach (var to in books.Select(b => new IPEndPoint(IPAddress.Parse(b), 53)).Concat(new[] { new IPEndPoint(IPAddress.Parse(ip), 5353), new IPEndPoint(IPAddress.Parse(ip), 137) }))
                                    try { var q = to.Port == 137 ? windows : Backwards(ip, to.Port == 53); u.Send(q, q.Length, to); } catch (SocketException) { }
                        }
                        if (!u.Client.Poll(100000, SelectMode.SelectRead)) continue;
                        try
                        {
                            var from = new IPEndPoint(IPAddress.Any, 0); var b = u.Receive(ref from); string who = from.Address.ToString(), ip = who, name; int rank;
                            if (from.Port == 137) { name = ReadWindowsName(b); rank = 2; }
                            else { name = ReadBackwards(b, ref ip); rank = from.Port == 53 ? 1 : 3; if (from.Port == 53 ? !books.Contains(who) : ip != who) continue; }
                            int had; if (string.IsNullOrEmpty(name) || !ips.Contains(ip) || from3.TryGetValue(ip, out had) && had >= rank) continue;
                            best[ip] = name; from3[ip] = rank;
                        }
                        catch (SocketException) { }
                    }
                }
            }
            catch (Exception ex) { Util.Log("Who's on my network, names: " + ex.Message); }
            foreach (var g in best.GroupBy(x => x.Value).Where(g => g.Count() > 3).ToList()) foreach (var x in g.ToList()) best.Remove(x.Key);   // a router that calls everything "unknown"
            return best;
        }

        // "Which name belongs to 192.168.1.20?"
        internal static byte[] Backwards(string ip, bool book)
        {
            var q = Question(new[] { string.Join(".", ip.Split('.').Reverse()) + ".in-addr.arpa" });
            q[q.Length - 2] = 0; if (book) { q[0] = 0x43; q[1] = 0x50; q[2] = 1; }
            return q;
        }

        internal static string ReadBackwards(byte[] b, ref string ip)
        {
            if (b.Length < 12 || (b[2] & 0x80) == 0) return null;
            int at = 12, qs = b[4] << 8 | b[5], rs = b[6] << 8 | b[7];
            for (int i = 0; i < qs; i++) { if (DnsName(b, ref at) == null) return null; at += 4; }
            for (int i = 0; i < rs && i < 50; i++)
            {
                string name = DnsName(b, ref at); if (name == null || at + 10 > b.Length) return null;
                int type = b[at] << 8 | b[at + 1], len = b[at + 8] << 8 | b[at + 9]; at += 10; if (at + len > b.Length) return null;
                var m = Regex.Match(name, @"^(\d+)\.(\d+)\.(\d+)\.(\d+)\.in-addr\.arpa$", RegexOptions.IgnoreCase); int p = at;
                if (type == 12 && m.Success) { string to = DnsName(b, ref p); ip = m.Groups[4].Value + "." + m.Groups[3].Value + "." + m.Groups[2].Value + "." + m.Groups[1].Value; to = Plain((to ?? "").Split('.')[0]); return to == ip.Split('.')[0] ? null : to; }
                at += len;
            }
            return null;
        }

        // "Which names do you go by?", the way Windows PCs have always asked each other.
        static byte[] WindowsName() { return new byte[] { 0x43, 0x50, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0x20, (byte)'C', (byte)'K' }.Concat(Enumerable.Repeat((byte)'A', 30)).Concat(new byte[] { 0, 0, 0x21, 0, 1 }).ToArray(); }

        internal static string ReadWindowsName(byte[] b)
        {
            if (b.Length < 57 || (b[2] & 0x80) == 0) return null;
            for (int i = 0, at = 57; i < b[56] && at + 18 <= b.Length; i++, at += 18)
                if (b[at + 15] == 0 && (b[at + 16] & 0x80) == 0) return Plain(Encoding.ASCII.GetString(b, at, 15));   // its own name, not its workgroup's
            return null;
        }

        // Names come from other devices: only what can be shown in a list, and not too long.
        internal static string Plain(string s)
        {
            if (s == null) return "";
            s = Regex.Replace(new string(s.Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.Format).Select(c => char.IsControl(c) ? ' ' : c).ToArray()), @"\s+", " ").Trim();
            return s.Length > 60 ? s.Substring(0, 60).TrimEnd() + "…" : s;
        }

        // What kind of device it is, from what it announces, and otherwise from its name. "" when nothing says so.
        internal static string KindOf(NetDevice d, string says)
        {
            string s = says.ToLowerInvariant(), n = d.Name.ToLowerInvariant();
            if (Regex.IsMatch(s, @"_ipp|_printer|_pdl-datastream|device:printer")) return "Printer";
            if (Regex.IsMatch(n, @"xbox|playstation|\bps[345]\b|nintendo")) return "Game console";
            if (Regex.IsMatch(s, @"_googlecast|_airplay|_raop|_androidtvremote|_amzn-wplay|_spotify-connect|mediarenderer|dial|roku|zoneplayer")) return "TV or speaker";
            if (Regex.IsMatch(s, @"_hap\.|_hue|_matter|basic:1")) return "Smart home";
            if (Regex.IsMatch(n, @"iphone|ipad|android|galaxy|pixel|\bphone\b|oneplus|xiaomi|redmi|huawei")) return "Phone or tablet";
            if (Regex.IsMatch(n, @"\btv\b|chromecast|roku|bravia|webos|firetv|fire-tv|shield|echo|alexa|sonos|homepod")) return "TV or speaker";
            if (Regex.IsMatch(n, @"camera|\bcam\b|doorbell")) return "Camera";
            if (Regex.IsMatch(n, @"printer|epson|canon|brother|officejet|laserjet|deskjet")) return "Printer";
            if (Regex.IsMatch(s, @"_smb|_workstation|_companion-link|mediaserver") || Regex.IsMatch(n, @"desktop-|laptop|macbook|imac|\bpc\b|raspberry|\bnas\b")) return "Computer";
            if (Regex.IsMatch(s, @"internetgatewaydevice|wfadevice")) return "Router or access point";
            return d.Private ? "Phone, tablet or laptop (hides its real address)" : Makers.Kind(d.Maker);
        }

        // ---- What devices say about themselves ----

        static readonly string[] Services = { "_googlecast._tcp.local", "_airplay._tcp.local", "_raop._tcp.local", "_androidtvremote2._tcp.local", "_amzn-wplay._tcp.local", "_spotify-connect._tcp.local", "_ipp._tcp.local", "_printer._tcp.local", "_hap._tcp.local", "_hue._tcp.local", "_smb._tcp.local", "_workstation._tcp.local", "_companion-link._tcp.local" };

        // Address → { name, everything it said about its kind }. Two questions to everybody at once, the ones a phone's Cast
        // button asks: mDNS and SSDP (UPnP). Whoever wants to answers in the next few seconds.
        static Dictionary<string, string[]> Announced(IPAddress me, CancellationToken stop)
        {
            var all = new Dictionary<string, string[]>(); var pages = new List<KeyValuePair<string, string>>();
            Action<string, string, string> add = (ip, name, kind) => { lock (all) { string[] s; if (!all.TryGetValue(ip, out s)) all[ip] = s = new[] { "", "" }; if (s[0].Length == 0 && name != null) s[0] = Plain(name); if (s[1].Length < 4000) s[1] += " " + kind; } };
            try
            {
                // Never bound by hand: that would make Windows ask whether this program may let others in. Answers come back anyway.
                using (var mdns = new UdpClient(AddressFamily.InterNetwork))
                using (var ssdp = new UdpClient(AddressFamily.InterNetwork))
                {
                    foreach (var u in new[] { mdns, ssdp }) u.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, me.GetAddressBytes());   // the home network, not a VPN
                    var q = Question(Services); var m = Encoding.ASCII.GetBytes("M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: upnp:rootdevice\r\n\r\n");
                    int until = Environment.TickCount + 5000, asked = 0;
                    while (Environment.TickCount - until < 0 && !stop.IsCancellationRequested)
                    {
                        if (asked < 3 && Environment.TickCount - until > -5000 + asked * 1200) { asked++; mdns.Send(q, q.Length, "224.0.0.251", 5353); ssdp.Send(m, m.Length, "239.255.255.250", 1900); }
                        var ready = new List<Socket> { mdns.Client, ssdp.Client };
                        Socket.Select(ready, null, null, 200000);
                        foreach (var s in ready)
                            try
                            {
                                var from = new IPEndPoint(IPAddress.Any, 0);
                                if (s == mdns.Client) { var b = mdns.Receive(ref from); foreach (var x in Read(b)) add(from.Address.ToString(), x.Key, x.Value); }
                                else
                                {
                                    string t = Encoding.UTF8.GetString(ssdp.Receive(ref from)), ip = from.Address.ToString();
                                    var loc = Regex.Match(t, @"^LOCATION:\s*(\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline);
                                    Uri page;   // only the device's own page, never one somewhere else
                                    if (loc.Success && Uri.TryCreate(loc.Groups[1].Value, UriKind.Absolute, out page) && page.Scheme == "http" && page.Host == ip && pages.Count < 100 && !pages.Any(p => p.Value == page.ToString())) pages.Add(new KeyValuePair<string, string>(ip, page.ToString()));
                                }
                            }
                            catch (SocketException) { }
                    }
                }
                var reads = pages.Select(p => Task.Factory.StartNew(() => { var d = Describe(Page(p.Value)); if (d != null) add(p.Key, d[0], d[1]); }, TaskCreationOptions.LongRunning)).ToArray();
                Task.WaitAll(reads, 4000);
            }
            catch (Exception ex) { Util.Log("Who's on my network, names: " + ex.Message); }
            lock (all) return new Dictionary<string, string[]>(all);
        }

        static string Page(string url)
        {
            try
            {
                var rq = (HttpWebRequest)WebRequest.Create(url);
                rq.Timeout = 2500; rq.ReadWriteTimeout = 2500; rq.AllowAutoRedirect = false; rq.Proxy = null; rq.UserAgent = "CantosPCTuner";
                using (var rs = rq.GetResponse()) using (var st = rs.GetResponseStream())
                {
                    var b = new byte[65536]; int n = 0, g;
                    while (n < b.Length && (g = st.Read(b, n, b.Length - n)) > 0) n += g;
                    return Encoding.UTF8.GetString(b, 0, n);
                }
            }
            catch { return null; }
        }

        // A UPnP description: { its name, its type and model }.
        internal static string[] Describe(string xml)
        {
            if (xml == null) return null;
            Func<string, string> tag = t => { var m = Regex.Match(xml, "<" + t + @">\s*([^<]{1,200})</" + t + ">", RegexOptions.IgnoreCase); return m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value.Trim()) : ""; };
            string name = tag("friendlyName"); if (Regex.IsMatch(name, @"^[\d.]+(:\d+)?$")) name = "";
            string kind = tag("deviceType") + " " + tag("modelName") + " " + tag("manufacturer");
            return name.Length + kind.Trim().Length == 0 ? null : new[] { name.Length > 0 ? name : null, kind };
        }

        // An mDNS question for several services in one packet, answered straight to this PC.
        internal static byte[] Question(string[] names)
        {
            var b = new List<byte> { 0, 0, 0, 0, 0, (byte)names.Length, 0, 0, 0, 0, 0, 0 };
            foreach (var n in names)
            {
                foreach (var part in n.Split('.')) { var x = Encoding.UTF8.GetBytes(part); b.Add((byte)x.Length); b.AddRange(x); }
                b.Add(0); b.AddRange(new byte[] { 0, 12, 0x80, 1 });
            }
            return b.ToArray();
        }

        // An mDNS answer: name → service. Another device wrote it, so nothing in it is trusted: every length is checked, and
        // names that point at themselves end.
        internal static List<KeyValuePair<string, string>> Read(byte[] b)
        {
            var l = new List<KeyValuePair<string, string>>(); var nice = new Dictionary<string, string>();
            if (b.Length < 12 || (b[2] & 0x80) == 0) return l;
            int at = 12, qs = b[4] << 8 | b[5], rs = (b[6] << 8 | b[7]) + (b[8] << 8 | b[9]) + (b[10] << 8 | b[11]);
            for (int i = 0; i < qs; i++) { if (DnsName(b, ref at) == null) return l; at += 4; }
            for (int i = 0; i < rs && i < 200; i++)
            {
                string name = DnsName(b, ref at); if (name == null || at + 10 > b.Length) break;
                int type = b[at] << 8 | b[at + 1], len = b[at + 8] << 8 | b[at + 9]; at += 10;
                if (at + len > b.Length) break;
                if (type == 12) { int p = at; string to = DnsName(b, ref p); if (to != null && to.EndsWith("." + name, StringComparison.OrdinalIgnoreCase)) l.Add(new KeyValuePair<string, string>(to, name)); }
                if (type == 16)
                    for (int p = at; p < at + len; p += b[p] + 1)
                    {
                        if (p + 1 + b[p] > at + len) break;
                        string t = Encoding.UTF8.GetString(b, p + 1, b[p]); if (t.StartsWith("fn=")) nice[name.ToLowerInvariant()] = t.Substring(3);
                    }
                at += len;
            }
            return l.Select(x =>
            {
                string n; if (!nice.TryGetValue(x.Key.ToLowerInvariant(), out n)) n = x.Key.Substring(0, x.Key.Length - x.Value.Length - 1);
                int a = n.IndexOf('@'); if (a >= 0 && x.Value.StartsWith("_raop")) n = n.Substring(a + 1);   // "48D6D5…@Kitchen"
                if (Regex.IsMatch(n, @"^[0-9a-f]{12,}$|^[0-9a-f-]{32,}$|^[\w-]*[0-9a-f]{24,}$", RegexOptions.IgnoreCase)) n = null;   // a number, not a name
                return new KeyValuePair<string, string>(n, x.Value);
            }).ToList();
        }

        static string DnsName(byte[] b, ref int at)
        {
            var s = new StringBuilder(); int p = at, jumps = 0; bool jumped = false;
            while (true)
            {
                if (p < 0 || p >= b.Length) return null;
                int n = b[p];
                if (n == 0) { if (!jumped) at = p + 1; return s.ToString(); }
                if ((n & 0xC0) == 0xC0)
                {
                    if (p + 1 >= b.Length || ++jumps > 20) return null;
                    if (!jumped) at = p + 2;
                    jumped = true; p = (n & 0x3F) << 8 | b[p + 1]; continue;
                }
                if (n > 63 || p + 1 + n > b.Length || s.Length > 300) return null;
                if (s.Length > 0) s.Append('.');
                s.Append(Encoding.UTF8.GetString(b, p + 1, n)); p += n + 1;
            }
        }

        // ---- What was there before ----

        static string FilePath { get { return Path.Combine(Util.AppDir, "devices.txt"); } }

        internal static List<KeyValuePair<string, NetDevice>> Load()
        {
            var l = new List<KeyValuePair<string, NetDevice>>();
            try
            {
                if (File.Exists(FilePath))
                    foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        var f = line.Split('\t').Select(x => { try { return Uri.UnescapeDataString(x); } catch { return x; } }).ToArray();
                        DateTime a, z;
                        if (f.Length < 8 || f[1].Length != 17 || !DateTime.TryParse(f[6], null, DateTimeStyles.RoundtripKind, out a) || !DateTime.TryParse(f[7], null, DateTimeStyles.RoundtripKind, out z)) continue;
                        l.Add(new KeyValuePair<string, NetDevice>(f[0], new NetDevice { Mac = f[1], Ip = f[2], Name = f[3], Kind = f[4], Own = f[5], First = a, Last = z, Unseen = f.Length > 8 && f[8] == "1" }));
                    }
            }
            catch (Exception ex) { Util.Log("Who's on my network: couldn't read the list: " + ex.Message); }
            return l;
        }

        static void Save(List<KeyValuePair<string, NetDevice>> l)
        {
            try
            {
                Directory.CreateDirectory(Util.AppDir);
                File.WriteAllText(FilePath, string.Concat(l.Select(x => string.Join("\t", new[] { x.Key, x.Value.Mac, x.Value.Ip, x.Value.Name, x.Value.Kind, x.Value.Own, x.Value.First.ToString("o"), x.Value.Last.ToString("o"), x.Value.Unseen ? "1" : "" }.Select(v => Uri.EscapeDataString(v ?? ""))) + "\n")), new UTF8Encoding(false));
            }
            catch (Exception ex) { Util.Log("Who's on my network: couldn't save the list: " + ex.Message); }
        }

        // Compares with what was here before, remembers what's here now, and adds the ones that aren't here at the moment.
        // Forgets what hasn't been here for 90 days, unless the person gave it a name.
        // hourly: the look without a window. What it finds stays marked as new until the person opens the list.
        internal static void Remember(NetHome h, DateTime now, bool hourly = false)
        {
            var all = Load(); var known = all.Where(x => x.Key == h.Network).Select(x => x.Value).ToList();
            h.FirstTime = known.Count == 0;
            foreach (var d in h.Devices)
            {
                var k = known.FirstOrDefault(x => x.Mac == d.Mac);
                d.Here = true; d.Last = now; d.First = k != null ? k.First : now; d.New = k == null && !h.FirstTime && !d.Self || !hourly && k != null && k.Unseen; d.Unseen = hourly && (d.New || k != null && k.Unseen);
                if (k == null) continue;
                d.Own = k.Own; if (d.Name.Length == 0) d.Name = k.Name; if (d.Kind.Length == 0 || d.Kind.StartsWith("Phone, tablet")) d.Kind = k.Kind.Length > 0 ? k.Kind : d.Kind;
            }
            var gone = known.Where(k => h.Devices.All(d => d.Mac != k.Mac) && (k.Own.Length > 0 || (now - k.Last).TotalDays < 90)).ToList();
            if (!hourly) foreach (var k in gone) { k.New = k.Unseen; k.Unseen = false; }
            h.Devices.AddRange(gone);
            Save(all.Where(x => x.Key != h.Network).Concat(h.Devices.Where(d => d.Mac.Length == 17).Select(d => new KeyValuePair<string, NetDevice>(h.Network, d))).ToList());
        }

        internal static void NameIt(string network, NetDevice d, string name)
        {
            d.Own = Plain(name); var all = Load();
            foreach (var x in all.Where(x => x.Key == network && x.Value.Mac == d.Mac)) x.Value.Own = d.Own;
            Save(all);
        }

        // The sentence above the list.
        internal static string Verdict(NetHome h, out Sev sev)
        {
            sev = Sev.Info;
            if (h.Problem != null) { sev = Sev.Warn; return h.Problem; }
            var here = h.Devices.Where(d => d.Here).ToList(); var fresh = h.Devices.Where(d => d.New).ToList();
            string s = L.F("{0} here now, this PC included.", L.Plural(here.Count, "device", "devices"));
            if (h.FirstTime) return s + " " + L.T("They're remembered: the next time, new ones are marked.");
            if (fresh.Count == 0) { sev = Sev.Good; return s + " " + L.T("Nothing new since the last look."); }
            sev = Sev.Warn;
            return s + " " + L.F("New since the last look: {0}.", string.Join(", ", fresh.Take(4).Select(d => d.Shown.Length > 0 ? d.Shown : d.Maker.Length > 0 ? d.Maker + " (" + d.Ip + ")" : d.Ip)) + (fresh.Count > 4 ? "…" : ""));
        }
    }

    class NetDevicesDialog : Form
    {
        readonly DataGridView grid;
        readonly Label says;
        readonly ProgressBar bar;
        readonly Button again, name, router, close;
        CancellationTokenSource stop;
        NetHome home;

        public static void Open(IWin32Window owner) { using (var d = new NetDevicesDialog(null)) d.ShowDialog(owner); }

        internal static Func<IWin32Window, string, string, string> AskName = NameBox;

        // sample: the picture test's made-up home; nothing is looked at then.
        internal NetDevicesDialog(NetHome sample)
        {
            Text = L.T("Who's on my network"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Ui.S(1000), Ui.S(560)); MinimumSize = new Size(Ui.S(840), Ui.S(420));
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Bg, Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), 0) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.Controls.Add(Wide("The devices that answer in your home network right now: phones, TVs, consoles, cameras. One that sleeps may not answer. Turn a device off and look again to find out which one it is. Nothing leaves your home.", Theme.Base, Theme.Muted, 4, 6));
            says = Wide("", Theme.Bold, Theme.Text, 0, 8); t.Controls.Add(says);
            grid = Ui.Grid(); grid.MultiSelect = false; grid.AccessibleName = Text;
            Ui.Col(grid, "", 8); Ui.Col(grid, "Name", 26); Ui.Col(grid, "What it is", 22); Ui.Tip(Ui.Col(grid, "Made by", 18), "Who made its network chip, from the public list built into this program. For PCs that's often the chip's maker, like Intel or Realtek.");
            Ui.Col(grid, "Address", 14);
            Ui.Tip(Ui.Col(grid, "Hardware address", 17), "The number the maker gave its network chip. Your router's page shows the same one.");
            Ui.Col(grid, "First seen", 13, "d"); Ui.Col(grid, "Last seen", 13, "d");
            Ui.Wrap(grid, 2, 3);
            grid.SelectionChanged += (s, e) => name.Enabled = Picked != null;
            grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) Rename(); };
            t.Controls.Add(grid);
            bar = new ThinBar { Height = Ui.S(8), Dock = DockStyle.Top, Visible = false, Margin = new Padding(0, Ui.S(10), 0, 0) }; t.Controls.Add(bar);
            var hint = Wide("A device you don't know? Change the Wi-Fi password on your router's page: after that, only devices you give the new one to can join. Phones that hide their address can show up as new again.", Theme.Base, Theme.Muted, 8, 0); t.Controls.Add(hint);
            for (int i = 0; i < 5; i++) t.RowStyles.Add(i == 2 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            Controls.Add(t);
            var foot = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), Ui.S(4)) };
            close = Ui.Btn("Close", (s, e) => Close());
            again = Ui.Btn("Look again", async (s, e) => await Look(), true);
            name = Ui.Btn("Give it a name…", (s, e) => Rename()); name.Enabled = false;
            router = Ui.Btn("Router's page", (s, e) => { if (home != null && home.Router != null) Util.Open("http://" + home.Router + "/"); }); router.Enabled = false;
            foreach (var b in new[] { close, again, name, router }) foot.Controls.Add(b);
            Controls.Add(foot); CancelButton = close;
            FormClosing += (s, e) => { if (stop != null) stop.Cancel(); };
            if (sample != null) { home = sample; Fill(); return; }
            Shown += async (s, e) => await Look();
        }

        static Label Wide(string text, Font f, Color c, int top, int bottom) { var l = Ui.Lbl(text, f, c); l.Margin = new Padding(0, Ui.S(top), 0, Ui.S(bottom)); l.Dock = DockStyle.Fill; return l; }
        NetDevice Picked { get { return grid.SelectedRows.Count > 0 ? grid.SelectedRows[0].Tag as NetDevice : null; } }
        internal string Says { get { return says.Text; } }
        internal DataGridView List { get { return grid; } }

        internal async Task Look()
        {
            if (stop != null) return;
            var c = stop = new CancellationTokenSource(); int done = 0;
            again.Enabled = false; bar.Visible = true; bar.Value = 0; says.ForeColor = Theme.Text; says.Text = L.T("Asking every address in your network. This takes 10 to 20 seconds…");
            var tick = new System.Windows.Forms.Timer { Interval = 150 }; tick.Tick += (s, e) => bar.Value = Math.Min(100, Volatile.Read(ref done)); tick.Start();
            NetHome h = null; string err = null;
            await Task.Run(() => { try { h = NetDevices.Scan((n, of) => Volatile.Write(ref done, n * 100 / of), c.Token); if (h.Problem == null && !c.IsCancellationRequested) NetDevices.Remember(h, DateTime.Now); } catch (Exception ex) { err = ex.Message; } });
            tick.Dispose(); stop = null; if (IsDisposed) return;
            again.Enabled = true; bar.Visible = false;
            if (err != null) { says.ForeColor = Theme.Bad; says.Text = err; return; }
            home = h; Fill();
        }

        void Fill()
        {
            Sev sev; says.Text = NetDevices.Verdict(home, out sev); says.ForeColor = sev == Sev.Info ? Theme.Text : Theme.For(sev);
            router.Enabled = home.Router != null;
            string keep = Picked == null ? null : Picked.Mac; grid.Rows.Clear();
            foreach (var d in home.Devices.OrderByDescending(d => d.Here).ThenByDescending(d => d.New).ThenByDescending(d => d.Self).ThenByDescending(d => d.Router).ThenBy(d => d.Shown.Length == 0).ThenBy(d => d.Shown, StringComparer.CurrentCultureIgnoreCase))
            {
                int i = grid.Rows.Add(d.New ? L.T("New") : "", d.Shown.Length > 0 ? d.Shown : L.T("(doesn't say)"), d.Kind.Length > 0 ? L.T(d.Kind) : L.T("Unknown"), d.Maker, d.Here ? d.Ip : L.T("not here now"), d.Mac, d.First, d.Last);
                var r = grid.Rows[i]; r.Tag = d;
                if (d.New) r.Cells[0].Style.ForeColor = Theme.Warn;
                if (!d.Here) r.DefaultCellStyle.ForeColor = Theme.Muted;
                if (d.Mac == keep) r.Selected = true;
            }
        }

        void Rename()
        {
            var d = Picked; if (d == null) return;
            string s = AskName(this, L.F("A name for {0}:", d.Name.Length > 0 ? d.Name : d.Ip), d.Shown);
            if (s == null) return;
            NetDevices.NameIt(home.Network, d, s.Trim() == d.Name ? "" : s); Fill();
        }

        // One line to type. null: cancelled.
        static string NameBox(IWin32Window owner, string text, string now)
        {
            using (var f = new Form { Text = L.T("Give it a name…").TrimEnd('…'), BackColor = Theme.Bg, ForeColor = Theme.Text, Font = Theme.Base, FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, ShowIcon = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(Ui.S(420), Ui.S(130)) })
            {
                Theme.TitleBar(f);
                var l = Ui.Lbl("", Theme.Base, Theme.Text); l.Text = text; l.AutoSize = false; l.AutoEllipsis = true; l.SetBounds(Ui.S(16), Ui.S(14), Ui.S(388), Ui.S(22));
                var b = new TextBox { Text = now, MaxLength = 60, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.Sub }; b.SetBounds(Ui.S(16), Ui.S(40), Ui.S(388), Ui.S(26));
                var ok = Ui.Btn("OK", (s, e) => f.DialogResult = DialogResult.OK, true); var no = Ui.Btn("Cancel", (s, e) => f.DialogResult = DialogResult.Cancel);
                var foot = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), 0) };
                foot.Controls.Add(no); foot.Controls.Add(ok); f.Controls.Add(l); f.Controls.Add(b); f.Controls.Add(foot); f.AcceptButton = ok; f.CancelButton = no; b.SelectAll(); f.ActiveControl = b;
                return f.ShowDialog(owner) == DialogResult.OK ? b.Text : null;
            }
        }
    }
}
