using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCTuner
{
    class RestorePointInfo { public int Seq; public DateTime When; public string Description, Kind; }

    // ---------- Restore points: list, delete, open System Restore ----------

    static class RestorePoints
    {
        public static List<RestorePointInfo> List()
        {
            if (!Util.IsAdmin) return new List<RestorePointInfo>();
            var r = Util.PS("Get-ComputerRestorePoint -ErrorAction Stop | ForEach-Object { \"{0}`t{1}`t{2}`t{3}\" -f $_.SequenceNumber, $_.CreationTime, $_.RestorePointType, ($_.Description -replace \"`t\",' ') }", 60000);
            return Parse(r.Out);
        }

        public static List<RestorePointInfo> Parse(string output)
        {
            var l = new List<RestorePointInfo>();
            foreach (var raw in output.Split('\n'))
            {
                var f = raw.TrimEnd('\r').Split('\t');
                int seq, type;
                if (f.Length < 4 || !int.TryParse(f[0], out seq)) continue;
                var m = Regex.Match(f[1], @"^(\d{14})");   // WMI time: 20261214093012.000000-000
                DateTime when;
                if (!m.Success || !DateTime.TryParseExact(m.Groups[1].Value, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out when)) continue;
                int.TryParse(f[2], out type);
                l.Add(new RestorePointInfo { Seq = seq, When = when.ToLocalTime(), Description = f[3].Trim(), Kind = Kind(type) });
            }
            return l.OrderByDescending(p => p.When).ToList();
        }

        static string Kind(int t)
        {
            switch (t)
            {
                case 0: return "Program installed";
                case 1: return "Program removed";
                case 10: return "Driver installed";
                case 12: return "Settings changed";
                case 13: return "Cancelled";
                default: return "Restore point";
            }
        }

        [DllImport("srclient.dll")]
        static extern int SRRemoveRestorePoint(int seq);

        // Deleting can't be undone. Returns null, or what went wrong.
        public static string Delete(IEnumerable<RestorePointInfo> points)
        {
            if (!Util.IsAdmin) return L.T("Needs administrator.");
            var failed = new List<string>();
            int n = 0;
            foreach (var p in points)
            {
                int rc = SRRemoveRestorePoint(p.Seq);
                if (rc == 0) n++; else failed.Add(L.F("{0} (code {1})", p.When.ToString("g", L.Culture), rc));
            }
            if (n > 0)
            {
                Util.Log("Deleted " + n + " restore points");
                History.Add("Repair", L.F("Deleted {0}", Util.Plural(n, "restore point", "restore points")), "", "", "", "Deleted restore points can't be brought back.");
            }
            return failed.Count == 0 ? null : L.F("Some couldn't be deleted: {0}", string.Join(", ", failed));
        }
    }

    class RestorePointsDialog : Form
    {
        readonly DataGridView grid;
        readonly Label head;
        List<RestorePointInfo> pts = new List<RestorePointInfo>();

        public static void Open(IWin32Window owner) { using (var d = new RestorePointsDialog()) d.ShowDialog(owner); }

        internal RestorePointsDialog()   // internal: the screenshot test opens it
        {
            Text = L.T("Restore points"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            Size = new Size(Ui.S(760), Ui.S(500)); MinimumSize = new Size(Ui.S(560), Ui.S(360));
            Padding = new Padding(Ui.S(18), Ui.S(14), Ui.S(18), Ui.S(12));
            head = Ui.Lbl("", Theme.Base, Theme.Muted);
            head.Dock = DockStyle.Top; head.AutoSize = false; head.Height = Ui.S(44);
            grid = Ui.Grid();
            Ui.CheckCol(grid);
            Ui.Col(grid, "Made", 22, "g");
            Ui.Col(grid, "Description", 46);
            Ui.Tr(Ui.Col(grid, "Kind", 22));
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), 0, 0) };
            var close = Ui.Btn("Close", (s, e) => Close(), true);
            bar.Controls.Add(close);
            bar.Controls.Add(Ui.Btn("Open System Restore", (s, e) => Util.Open(Util.Sys("rstrui.exe"))));
            bar.Controls.Add(Ui.Btn("Delete ticked", (s, e) => DeleteTicked()));
            bar.Controls.Add(Ui.Btn("Tick all but the newest", (s, e) => { for (int i = 0; i < grid.Rows.Count; i++) if (grid.Rows[i].Tag != null) grid.Rows[i].Cells[0].Value = i > 0; }));
            CancelButton = close;
            Ui.Layout(this, grid, head, bar);
            Load += (s, e) => Reload();
        }

        void Reload()
        {
            pts = RestorePoints.List();
            grid.Rows.Clear();
            foreach (var p in pts) { int i = grid.Rows.Add(false, p.When, p.Description, p.Kind); grid.Rows[i].Tag = p; }
            Ui.Empty(grid, Util.IsAdmin ? "No restore points." : "Needs administrator.", false);
            head.Text = !Util.IsAdmin ? L.T("Restore points need administrator. Use \"Restart as administrator\" at the bottom left.")
                      : pts.Count == 0 ? L.T("There are no restore points. If System Restore is off, turn it on with the card on the Repair page.")
                      : L.F("{0}. Each one lets Windows roll system files, drivers and settings back to that moment (your documents aren't touched). Old ones use disk space; Windows also deletes the oldest by itself when space runs short.", Util.Plural(pts.Count, "restore point", "restore points"));
        }

        void DeleteTicked()
        {
            grid.EndEdit();
            var sel = Ui.Checked<RestorePointInfo>(grid, 0);
            if (sel.Count == 0) { MessageBox.Show(this, L.T("Nothing is ticked."), "Cantos PC Tuner"); return; }
            string warn = sel.Count == pts.Count ? "\n\n" + L.T("That's every restore point: Windows would have none to go back to.") : "";
            if (MessageBox.Show(this, L.F("Delete {0}? This can't be undone.", Util.Plural(sel.Count, "restore point", "restore points")) + warn, "Cantos PC Tuner", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            string err = RestorePoints.Delete(sel);
            if (err != null) MessageBox.Show(this, err, "Cantos PC Tuner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            Reload();
        }
    }

    // ---------- DNS server switcher ----------

    class DnsAdapter { public int Index; public string Name, Guid; public string[] Now; public string Static4 = "", Static6 = ""; }

    static class Dns
    {
        public class Choice { public string Name, Note; public string[] V4, V6; }

        public static readonly Choice[] Choices =
        {
            new Choice { Name = "Automatic (from your router)", Note = "Back to normal: whatever your network hands out. Use this if a website stops working after a change.", V4 = null, V6 = null },
            new Choice { Name = "Cloudflare (1.1.1.1)", Note = "Fast and private: doesn't keep logs of what you look up.", V4 = new[] { "1.1.1.1", "1.0.0.1" }, V6 = new[] { "2606:4700:4700::1111", "2606:4700:4700::1001" } },
            new Choice { Name = "Google (8.8.8.8)", Note = "Fast and reliable everywhere.", V4 = new[] { "8.8.8.8", "8.8.4.4" }, V6 = new[] { "2001:4860:4860::8888", "2001:4860:4860::8844" } },
            new Choice { Name = "Quad9 (9.9.9.9)", Note = "Blocks known malware and phishing sites.", V4 = new[] { "9.9.9.9", "149.112.112.112" }, V6 = new[] { "2620:fe::fe", "2620:fe::9" } },
        };

        // Connected network adapters (Wi-Fi, Ethernet), what they use now, and their own (static) settings from the registry.
        public static List<DnsAdapter> Adapters()
        {
            var r = Util.PS("Get-NetAdapter -Physical -ErrorAction SilentlyContinue | Where-Object Status -eq 'Up' | ForEach-Object { " +
                            "$d = (Get-DnsClientServerAddress -InterfaceIndex $_.ifIndex -ErrorAction SilentlyContinue | ForEach-Object { $_.ServerAddresses }) -join ','; " +
                            "\"{0}`t{1}`t{2}`t{3}\" -f $_.ifIndex, $_.Name, $_.InterfaceGuid, $d }", 60000);
            var l = new List<DnsAdapter>();
            foreach (var raw in r.Out.Split('\n'))
            {
                var f = raw.TrimEnd('\r').Split('\t');
                int ix;
                if (f.Length < 4 || !int.TryParse(f[0], out ix)) continue;
                var a = new DnsAdapter { Index = ix, Name = f[1], Guid = f[2].Trim(), Now = f[3].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries) };
                a.Static4 = Clean(Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\" + a.Guid, "NameServer") as string);
                a.Static6 = Clean(Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters\Interfaces\" + a.Guid, "NameServer") as string);   // Windows pads it with NULs
                l.Add(a);
            }
            return l;
        }

        // The registry's NameServer list, without the NULs Windows pads it with after a shorter value replaced a longer one.
        public static string Clean(string s) { return (s ?? "").Replace("\0", "").Trim(); }

        // Which choice the adapters use now, or null for something else (a home DNS server, a VPN, a mix).
        public static int? Current(List<DnsAdapter> l)
        {
            if (l.Count == 0) return null;
            if (l.All(a => a.Static4.Length == 0 && a.Static6.Length == 0)) return 0;
            for (int i = 1; i < Choices.Length; i++)
                if (l.All(a => Split(a.Static4).SequenceEqual(Choices[i].V4))) return i;
            return null;
        }

        // A private address (192.168…, 10…) handed out by the network: often a home ad blocker such as Pi-hole.
        public static string HomeServer(List<DnsAdapter> l)
        {
            foreach (var a in l)
                if (a.Static4.Length == 0)
                    foreach (var s in a.Now)
                    {
                        IPAddress ip;
                        if (!IPAddress.TryParse(s, out ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) continue;
                        var b = ip.GetAddressBytes();
                        if (b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168)) return s;
                    }
            return null;
        }

        static string[] Split(string s) { return (s ?? "").Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries); }

        // "guid|v4list|v6list;…" (empty lists = automatic), for History's undo.
        public static string Snapshot(List<DnsAdapter> l) { return string.Join(";", l.Select(a => a.Guid + "|" + a.Static4 + "|" + a.Static6)); }

        static string Quote(IEnumerable<string> a) { return "@(" + string.Join(",", a.Select(x => "'" + x.Replace("'", "") + "'")) + ")"; }

        // One PowerShell script that sets each adapter (by its GUID) and empties the DNS cache.
        public static string Script(IEnumerable<Tuple<string, string[], string[]>> plan)
        {
            var sb = new System.Text.StringBuilder("$ErrorActionPreference='Stop'; ");
            foreach (var p in plan)
            {
                if (!Regex.IsMatch(p.Item1, @"^\{[0-9A-Fa-f\-]{36}\}$")) continue;
                // Back to automatic first: setting only IPv4 addresses leaves IPv6 as it was (an undo must not keep Cloudflare's IPv6).
                sb.Append("$a = Get-NetAdapter | Where-Object InterfaceGuid -eq '" + p.Item1 + "'; if ($a) { Set-DnsClientServerAddress -InterfaceIndex $a.ifIndex -ResetServerAddresses; ");
                var ips = (p.Item2 ?? new string[0]).Concat(p.Item3 ?? new string[0]).Where(x => { IPAddress ip; return IPAddress.TryParse(x, out ip); }).ToList();
                if (ips.Count > 0) sb.Append("Set-DnsClientServerAddress -InterfaceIndex $a.ifIndex -ServerAddresses " + Quote(ips) + "; ");
                sb.Append("} ");
            }
            sb.Append("Clear-DnsClientCache; 'OK'");
            return sb.ToString();
        }

        public static string Apply(List<DnsAdapter> l, int choice)
        {
            if (!Util.IsAdmin) return L.T("Needs administrator.");
            var c = Choices[choice];
            string before = Snapshot(l);
            var r = Util.PS(Script(l.Select(a => Tuple.Create(a.Guid, c.V4, c.V6))), 60000);
            if (!r.Out.Contains("OK")) return (r.Err + r.Out).Trim();
            Util.Log("DNS set to " + c.Name + " on " + string.Join(", ", l.Select(a => a.Name)));
            History.Add("Repair", L.F("DNS server: {0}", L.T(c.Name)), string.Join(", ", l.Select(a => a.Name)), "dns", before);
            return null;
        }

        // ---------- Speed test (only asks: nothing changes) ----------

        static readonly string[] TestNames = { "google.com", "youtube.com", "facebook.com", "amazon.com", "wikipedia.org", "microsoft.com", "netflix.com", "whatsapp.com" };

        // A standard DNS question for the name's address (A record), with recursion wanted.
        public static byte[] Query(string name, ushort id)
        {
            var b = new List<byte> { (byte)(id >> 8), (byte)id, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
            foreach (var part in name.Split('.')) { b.Add((byte)part.Length); b.AddRange(System.Text.Encoding.ASCII.GetBytes(part)); }
            b.AddRange(new byte[] { 0, 0, 1, 0, 1 });
            return b.ToArray();
        }

        // The middle answer time in milliseconds over two rounds of common names, or null when it doesn't answer.
        public static int? Speed(string server)
        {
            IPAddress ip;
            if (!IPAddress.TryParse(server, out ip)) return null;
            var times = new List<double>();
            int fails = 0;
            var rnd = new Random();
            try
            {
                using (var u = new UdpClient(ip.AddressFamily))
                {
                    u.Client.ReceiveTimeout = 1500;
                    u.Connect(ip, 53);
                    for (int round = 0; round < 2; round++)
                        foreach (var n in TestNames)
                        {
                            var q = Query(n, (ushort)rnd.Next(1, 65535));
                            var sw = Stopwatch.StartNew();
                            try
                            {
                                u.Send(q, q.Length);
                                IPEndPoint from = null;
                                while (true)
                                {
                                    var r = u.Receive(ref from);
                                    if (r.Length >= 12 && r[0] == q[0] && r[1] == q[1]) break;   // its answer, not a late one
                                }
                                times.Add(sw.Elapsed.TotalMilliseconds);
                            }
                            catch (SocketException) { if (++fails >= 4) return null; }
                        }
                }
            }
            catch (Exception ex) { Util.Log("DNS speed test " + server + ": " + ex.Message); return null; }
            if (times.Count == 0) return null;
            times.Sort();
            return (int)Math.Round(times[times.Count / 2]);
        }

        // Undo: each adapter back to exactly what it had.
        public static string Restore(string data)
        {
            if (!Util.IsAdmin) return L.T("Needs administrator.");
            var plan = (data ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('|')).Where(x => x.Length == 3)
                                   .Select(x => Tuple.Create(x[0], Split(x[1]), Split(x[2]))).ToList();
            if (plan.Count == 0) return L.T("Nothing to put back.");
            var r = Util.PS(Script(plan), 60000);
            return r.Out.Contains("OK") ? null : (r.Err + r.Out).Trim();
        }
    }

    class DnsDialog : Form
    {
        readonly List<RadioButton> radios = new List<RadioButton>();
        readonly List<Label> speeds = new List<Label>();
        readonly Label now;
        string tested;   // the speed test's summary line, kept when the adapters are read again
        List<DnsAdapter> adapters = new List<DnsAdapter>();

        public static void Open(IWin32Window owner) { using (var d = new DnsDialog()) d.ShowDialog(owner); }

        internal DnsDialog()   // internal: the screenshot test opens it
        {
            Text = L.T("DNS server"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Ui.S(560), Ui.S(430));
            var intro = new Label { UseMnemonic = false, Text = L.T("The DNS server turns names like google.com into addresses. A faster or safer one can help when sites load slowly or fail to open. It applies to every connected Wi-Fi and Ethernet adapter, and History can undo it."),
                                    Font = Theme.Base, ForeColor = Theme.Muted, Location = new Point(Ui.S(18), Ui.S(14)), Size = new Size(Ui.S(524), Ui.S(58)) };
            Controls.Add(intro);
            int y = Ui.S(80);
            for (int i = 0; i < Dns.Choices.Length; i++)
            {
                var c = Dns.Choices[i];
                var rb = new ThemedRadio { Text = L.T(c.Name), Font = Theme.Bold, ForeColor = Theme.Text, Location = new Point(Ui.S(18), y), AutoSize = true, UseMnemonic = false };
                var note = new Label { UseMnemonic = false, Text = L.T(c.Note), Font = Theme.Base, ForeColor = Theme.Muted, Location = new Point(Ui.S(40), y + Ui.S(24)) };
                // As tall as its text needs: some notes (and most in Spanish) take two lines.
                note.Size = new Size(Ui.S(500), TextRenderer.MeasureText(note.Text, note.Font, new Size(Ui.S(500), 0), TextFormatFlags.WordBreak).Height + Ui.S(2));
                var ms = new Label { UseMnemonic = false, Font = Theme.Base, ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleRight, Location = new Point(Ui.S(322), y), Size = new Size(Ui.S(220), Ui.S(22)) };
                Controls.Add(ms); speeds.Add(ms);
                Controls.Add(rb); Controls.Add(note); radios.Add(rb);
                y += Ui.S(24) + note.Height + Ui.S(10);
            }
            now = new Label { UseMnemonic = false, Font = Theme.Base, ForeColor = Theme.Text, Location = new Point(Ui.S(18), y + Ui.S(4)), Size = new Size(Ui.S(524), Ui.S(44)) };
            Controls.Add(now);
            ClientSize = new Size(Ui.S(560), y + Ui.S(4) + now.Height + Ui.S(64));
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), 0) };
            var close = Ui.Btn("Close", (s, e) => Close());
            var apply = Ui.Btn("Use this one", async (s, e) => await ApplyChoice(), true);
            Button test = null;
            test = Ui.Btn("Test which is fastest", async (s, e) => { test.Enabled = false; try { await SpeedTest(); } finally { test.Enabled = true; } });
            bar.Controls.Add(close); bar.Controls.Add(apply); bar.Controls.Add(test);
            Controls.Add(bar);
            CancelButton = close;
            Load += async (s, e) => await Reload();
        }

        async Task Reload()
        {
            now.Text = L.T("Reading your network adapters…");
            adapters = await Task.Run(() => Dns.Adapters());
            if (IsDisposed) return;
            int? cur = Dns.Current(adapters);
            for (int i = 0; i < radios.Count; i++) radios[i].Checked = cur == i;
            string home = Dns.HomeServer(adapters);
            if (adapters.Count == 0) now.Text = L.T("No connected Wi-Fi or Ethernet adapter was found.");
            else
            {
                now.Text = L.F("Now: {0}", string.Join("; ", adapters.Select(a => a.Name + " → " + (a.Now.Length == 0 ? "—" : string.Join(", ", a.Now.Take(2))))));
                if (home != null) { now.Text += "\n" + L.F("{0} is a server on your own network, often an ad blocker such as Pi-hole. Choosing another one here skips it.", home); now.ForeColor = Theme.Warn; }
                else now.ForeColor = Theme.Text;
            }
            if (tested != null) now.Text += "\n" + tested;
            if (!Util.IsAdmin) now.Text += "\n" + L.T("Changing it needs administrator.");
            // The window grows (or shrinks) with this text: in Spanish the home-server note takes more lines.
            int need = TextRenderer.MeasureText(now.Text, now.Font, new Size(now.Width, 0), TextFormatFlags.WordBreak).Height + Ui.S(4);
            if (need != now.Height) { ClientSize = new Size(ClientSize.Width, ClientSize.Height + need - now.Height); now.Height = need; }
        }

        // Times each choice from this PC, and what the adapters use now (Automatic: the network's own server).
        internal async Task SpeedTest()
        {
            foreach (var l in speeds) { l.Text = L.T("testing…"); l.ForeColor = Theme.Muted; }
            if (adapters.Count == 0) adapters = await Task.Run(() => Dns.Adapters());
            string current = adapters.SelectMany(a => a.Now).FirstOrDefault(x => { IPAddress ip; return IPAddress.TryParse(x, out ip) && ip.AddressFamily == AddressFamily.InterNetwork; });
            bool auto = adapters.Count > 0 && adapters.All(a => a.Static4.Length == 0);
            var servers = new List<string>();
            for (int i = 0; i < Dns.Choices.Length; i++) servers.Add(i == 0 ? (auto ? current : null) : Dns.Choices[i].V4[0]);
            bool currentIsChoice = current != null && servers.Contains(current);
            var tasks = servers.Select(sv => sv == null ? Task.FromResult<int?>(null) : Task.Run(() => Dns.Speed(sv))).ToList();
            var cur = current != null && !auto && !currentIsChoice ? Task.Run(() => Dns.Speed(current)) : Task.FromResult<int?>(null);
            await Task.WhenAll(tasks.Concat(new[] { cur }));
            if (IsDisposed) return;
            var res = tasks.Select(t => t.Result).ToList();
            var ok = res.Where(x => x.HasValue).Select(x => x.Value).ToList();
            int best = ok.Count == 0 ? -1 : ok.Min();
            for (int i = 0; i < speeds.Count; i++)
            {
                speeds[i].Text = servers[i] == null ? "—" : res[i].HasValue ? Ms(res[i].Value) + (res[i].Value == best ? " · " + L.T("fastest") : "") : L.T("no answer");
                speeds[i].ForeColor = res[i].HasValue && res[i].Value == best ? Theme.Good : res[i].HasValue ? Theme.Text : Theme.Muted;
            }
            int fastest = res.FindIndex(x => x.HasValue && x.Value == best);
            if (fastest < 0) tested = L.T("None of them answered: this network may block DNS servers other than its own.");
            else
            {
                tested = L.F("Fastest from here: {0} ({1}).", fastest == 0 ? L.T("your network's own server") + " (" + current + ")" : L.T(Dns.Choices[fastest].Name), Ms(best));
                if (cur.Result.HasValue) tested += " " + L.F("What you use now ({0}): {1}.", current, Ms(cur.Result.Value));
                if (fastest == 0 || (servers[fastest] == current)) tested += " " + L.T("You already use the fastest one.");
                else if (best >= 0 && res.Where(x => x.HasValue).All(x => x.Value - best < 5)) tested += " " + L.T("They're all about as fast: pick by what you like (privacy, blocking).");
            }
            Util.Log("DNS speed test: " + string.Join(", ", servers.Select((sv, i) => (sv ?? "-") + "=" + (res[i].HasValue ? res[i].Value + "ms" : "none"))));
            await Reload();
        }

        static string Ms(int ms) { return ms < 1 ? L.T("under 1 ms") : L.F("{0} ms", ms); }

        async Task ApplyChoice()
        {
            int pick = radios.FindIndex(r => r.Checked);
            if (pick < 0) { now.Text = L.T("Pick one first."); return; }
            if (!Util.IsAdmin) { MessageBox.Show(this, L.T("Changing the DNS server needs administrator rights. Use \"Restart as administrator\" at the bottom left."), "Cantos PC Tuner"); return; }
            if (adapters.Count == 0) return;
            string err = await Task.Run(() => Dns.Apply(adapters, pick));
            if (IsDisposed) return;
            if (err != null) MessageBox.Show(this, L.F("That didn't work: {0}", err), "Cantos PC Tuner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            await Reload();
            if (err == null) now.Text = "✓ " + L.F("Now using {0}. Undo is in History.", L.T(Dns.Choices[pick].Name)) + "\n" + now.Text;
        }
    }
}
