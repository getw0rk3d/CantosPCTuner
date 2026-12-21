using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // One second of the watch. Net is the quicker of the two internet addresses; null = neither answered.
    class NetSample
    {
        public DateTime At;
        public bool Link = true, Wifi;
        public int? Signal;
        public double? Router, Net;
    }

    // A drop (nothing answered for 3 seconds or more) or a slow spell.
    class NetEvent
    {
        public bool Slow, Wifi, Open;   // Open: still going on
        public DateTime From, To;
        public string Where;            // "pc", "near" (this PC to the router), "line" (behind the router) or "unknown"
        public int? Signal;
        public double Ms;
        public double Seconds { get { return Math.Max(1, (To - From).TotalSeconds); } }
    }

    class NetTotal
    {
        public double Watched, Offline, Longest, Ms, RouterMs, Lost;   // seconds, seconds, seconds, ms, ms, percent
        public int Drops, SlowSpells;
        public string Where;            // where most of the time offline came from
        public bool Mixed;
    }

    // Repair → Watch my internet: a test signal every second for up to 3 hours, and a list of every time the internet
    // stopped: when, how long, and whether it was this PC, the way to the router, or the line behind it.
    class NetWatch
    {
        const int StartsAt = 3, EndsAt = 2, SlowFor = 5, GapSeconds = 8;

        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);

        readonly List<NetSample> samples = new List<NetSample>();
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        public readonly TimeSpan Length;
        public readonly DateTime Started = DateTime.Now;
        public volatile bool Vpn, Done;

        public NetWatch(TimeSpan length)
        {
            Length = length;
            Task.Factory.StartNew(Loop, TaskCreationOptions.LongRunning);
        }

        public void Stop() { stop.Cancel(); }
        public List<NetSample> Samples() { lock (samples) return samples.ToList(); }

        void Loop()
        {
            SetThreadExecutionState(0x80000001);   // the PC doesn't go to sleep by itself until the watch ends
            try
            {
                var end = DateTime.UtcNow + Length;
                NetworkInterface way = null;
                string router = null;
                bool wifi = false, quiet = false;   // quiet: test signals don't come back, so a connection is tried at the same time
                int? signal = null;
                int looked = 0;
                while (!stop.IsCancellationRequested && DateTime.UtcNow < end)
                {
                    int at = Environment.TickCount;
                    var s = new NetSample { At = DateTime.Now };
                    if (looked == 0 || way == null || quiet || at - looked >= 5000)
                    {
                        looked = at == 0 ? 1 : at;
                        try { way = NetCheck.Way(); } catch { way = null; }
                        if (way != null)
                        {
                            wifi = way.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
                            signal = wifi ? NetCheck.Signal(way.Id) : null;
                            if (NetCheck.IsVpn(way)) Vpn = true;
                            router = NetCheck.GatewayOf(way);
                        }
                    }
                    s.Link = way != null; s.Wifi = wifi; s.Signal = way == null ? null : signal;
                    if (way != null)
                    {
                        string r = router;
                        var tr = Task.Run(() => r == null ? null : Ping(r));
                        var a = Task.Run(() => Ping("1.1.1.1"));
                        var b = Task.Run(() => Ping("8.8.8.8"));
                        var t = quiet ? Task.Run(() => Connect()) : null;
                        if (t != null) t.Wait();
                        if (t == null || t.Result == null) { a.Wait(); b.Wait(); }
                        s.Net = Best(a.IsCompleted ? a.Result : null, b.IsCompleted ? b.Result : null);
                        quiet = !s.Net.HasValue;
                        // Some networks throw test signals away: it only counts as lost when a real connection fails as well.
                        if (quiet) s.Net = t != null ? t.Result : Connect();
                        tr.Wait();
                        s.Router = tr.Result;
                    }
                    lock (samples) samples.Add(s);
                    int rest = 1000 - (Environment.TickCount - at);
                    if (rest > 0) stop.Token.WaitHandle.WaitOne(rest);
                }
            }
            catch (Exception ex) { Util.Log("Internet watch: " + ex.Message); }
            finally { SetThreadExecutionState(0x80000000); Done = true; }
        }

        static double? Best(double? a, double? b) { return !a.HasValue ? b : !b.HasValue ? a : Math.Min(a.Value, b.Value); }

        static double? Ping(string address)
        {
            try { using (var p = new Ping()) { var r = p.Send(address, 1000); return r.Status == IPStatus.Success ? (double?)r.RoundtripTime : null; } }
            catch { return null; }
        }

        // Opens (and closes) a connection to the same two addresses' web port, with one second to answer.
        internal static double? Connect()
        {
            var socks = new List<Socket>();
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var waits = new List<Tuple<Socket, IAsyncResult>>();
                foreach (var ip in new[] { "1.1.1.1", "8.8.8.8" })
                {
                    var k = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                    socks.Add(k);
                    try { waits.Add(Tuple.Create(k, k.BeginConnect(IPAddress.Parse(ip), 443, null, null))); } catch (SocketException) { }
                }
                while (waits.Count > 0)
                {
                    int left = 1000 - (int)sw.ElapsedMilliseconds;
                    int i = left <= 0 ? WaitHandle.WaitTimeout : WaitHandle.WaitAny(waits.Select(w => w.Item2.AsyncWaitHandle).ToArray(), left);
                    if (i == WaitHandle.WaitTimeout) return null;
                    if (waits[i].Item1.Connected) return sw.ElapsedMilliseconds;
                    waits.RemoveAt(i);
                }
                return null;
            }
            catch { return null; }
            finally { foreach (var k in socks) try { k.Close(); } catch { } }
        }

        // ---- What the seconds add up to (no network from here on: the self-test runs these on made-up ones) ----

        static bool Gap(NetSample a, NetSample b) { return (b.At - a.At).TotalSeconds > GapSeconds; }   // the PC slept in between
        static bool Lost(NetSample s) { return !s.Net.HasValue; }

        static double Middle(IEnumerable<double> v)
        {
            var l = v.OrderBy(x => x).ToList();
            return l.Count == 0 ? 0 : l[l.Count / 2];
        }

        // From how many ms on an answer counts as slow: well above what's normal here (a satellite line is always slow).
        public static double SlowAt(List<NetSample> s) { return Math.Max(150, 3 * Middle(s.Where(x => x.Net.HasValue).Select(x => x.Net.Value))); }

        public static List<NetEvent> Events(List<NetSample> s)
        {
            var l = new List<NetEvent>();
            int n = s.Count;
            bool routerAnswers = s.Any(x => x.Router.HasValue);
            var taken = new bool[n];
            // Drops: from the first lost second to the first of two answered ones; at least three lost.
            for (int i = 0; i < n; )
            {
                if (!Lost(s[i])) { i++; continue; }
                int last = i, ok = 0, j = i + 1;
                for (; j < n && !Gap(s[j - 1], s[j]); j++)
                {
                    if (Lost(s[j])) { last = j; ok = 0; } else if (++ok == EndsAt) break;
                }
                var lost = s.Skip(i).Take(last - i + 1).Where(Lost).ToList();
                if (lost.Count >= StartsAt)
                {
                    bool ended = last + 1 < n && !Gap(s[last], s[last + 1]);
                    var e = new NetEvent { From = s[i].At, To = ended ? s[last + 1].At : s[last].At.AddSeconds(1), Open = j == n && ok < EndsAt, Wifi = lost[0].Wifi };
                    var sig = s.Take(last + 1).Reverse().Take(last - i + 11).FirstOrDefault(x => x.Signal.HasValue);
                    e.Signal = e.Wifi && sig != null ? sig.Signal : null;
                    e.Where = lost.Count(x => !x.Link) * 2 >= lost.Count ? "pc" : !routerAnswers ? "unknown" : lost.Count(x => x.Router.HasValue) * 2 >= lost.Count ? "line" : "near";
                    l.Add(e);
                    for (int k = i; k <= last; k++) taken[k] = true;
                }
                i = last + 1;
            }
            // Slow spells: five slow seconds in a row start one, three normal ones end it.
            double slow = SlowAt(s);
            for (int i = 0; i < n; )
            {
                if (taken[i] || Lost(s[i]) || s[i].Net.Value <= slow) { i++; continue; }
                int last = i, ok = 0, j = i + 1;
                for (; j < n && !taken[j] && !Gap(s[j - 1], s[j]); j++)
                {
                    if (!Lost(s[j]) && s[j].Net.Value > slow) { last = j; ok = 0; } else if (++ok == 3) break;
                }
                var run = s.Skip(i).Take(last - i + 1).ToList();
                if (run.Count(x => x.Net.HasValue && x.Net.Value > slow) >= SlowFor)
                {
                    var near = run.Where(x => x.Router.HasValue).Select(x => x.Router.Value).ToList();
                    l.Add(new NetEvent
                    {
                        Slow = true, From = s[i].At, To = s[last].At.AddSeconds(1), Open = j == n && ok < 3, Wifi = run[0].Wifi, Signal = run[0].Signal,
                        Ms = Middle(run.Where(x => x.Net.HasValue).Select(x => x.Net.Value)),
                        Where = near.Count == 0 ? "unknown" : Middle(near) > (run[0].Wifi ? 60 : 30) ? "near" : "line"
                    });
                }
                i = last + 1;
            }
            return l.OrderBy(e => e.From).ToList();
        }

        public static NetTotal Total(List<NetSample> s, List<NetEvent> events)
        {
            var t = new NetTotal();
            for (int i = 1; i < s.Count; i++) if (!Gap(s[i - 1], s[i])) t.Watched += (s[i].At - s[i - 1].At).TotalSeconds; else t.Watched += 1;
            if (s.Count > 0) t.Watched += 1;
            var drops = events.Where(e => !e.Slow).ToList();
            t.Drops = drops.Count; t.SlowSpells = events.Count - drops.Count;
            t.Offline = drops.Sum(e => e.Seconds);
            t.Longest = drops.Count == 0 ? 0 : drops.Max(e => e.Seconds);
            t.Ms = Middle(s.Where(x => x.Net.HasValue).Select(x => x.Net.Value));
            t.RouterMs = Middle(s.Where(x => x.Router.HasValue).Select(x => x.Router.Value));
            t.Lost = s.Count == 0 ? 0 : 100.0 * s.Count(Lost) / s.Count;
            var by = (drops.Count > 0 ? drops : events).GroupBy(e => e.Where).OrderByDescending(g => g.Sum(e => e.Seconds)).ToList();
            t.Where = by.Count == 0 ? null : by[0].Key;
            t.Mixed = by.Count > 1;
            return t;
        }

        public static string Len(double seconds)
        {
            int n = (int)Math.Round(seconds);
            return n < 60 ? L.F("{0} s", n) : n < 3600 ? n % 60 == 0 ? L.F("{0} min", n / 60) : L.F("{0} min {1} s", n / 60, n % 60) : L.F("{0} h {1} min", n / 3600, n % 3600 / 60);
        }

        // One sentence for the whole watch.
        public static string Say(NetTotal t, bool running, bool vpn, out Sev sev)
        {
            string s;
            if (t.Drops == 0 && t.SlowSpells == 0)
            {
                sev = Sev.Good;
                return running ? L.F("No drops so far, after {0}.", Len(t.Watched)) : L.F("No drops in {0}. Your internet stayed steady.", Len(t.Watched));
            }
            if (t.Drops == 0)
            {
                sev = Sev.Warn;
                s = L.F("No drops in {0}, but it got slow {1}.", Len(t.Watched), Util.Plural(t.SlowSpells, "time", "times"));
            }
            else
            {
                sev = Sev.Bad;
                s = t.Drops == 1 ? L.F("1 drop in {0}, offline for {1}.", Len(t.Watched), Len(t.Offline))
                                 : L.F("{0} drops in {1}: {2} offline in all, the longest {3}.", t.Drops, Len(t.Watched), Len(t.Offline), Len(t.Longest));
            }
            s += " " + L.T(
                t.Where == "pc" ? "This PC itself lost its connection."
                : t.Where == "near" ? "The weak spot is between this PC and the router."
                : t.Where == "line" ? "The router kept answering, so it's the line or your provider."
                : "Your router doesn't answer test signals, so it could be the router or the line.");
            if (t.Mixed) s += " " + L.T("Some had another cause: see the list.");
            if (vpn) s += " " + L.T("A VPN was on: turn it off and watch again to rule it out.");
            return s;
        }

        public static string What(NetEvent e)
        {
            if (e.Slow) return e.Where == "near" ? L.F(e.Wifi ? "The Wi-Fi was slow ({0} ms)" : "The router was slow to answer ({0} ms)", e.Ms.ToString("0")) : L.F("The internet was slow ({0} ms)", e.Ms.ToString("0"));
            string s = L.T(e.Where == "pc" ? (e.Wifi ? "This PC lost the Wi-Fi" : "This PC lost its network cable connection")
                         : e.Where == "near" ? (e.Wifi ? "The router didn't answer over the Wi-Fi" : "The router didn't answer")
                         : e.Where == "line" ? "The internet behind the router stopped" : "The internet stopped");
            return e.Signal.HasValue && e.Where != "line" ? s + " " + L.F("(signal {0}%)", e.Signal.Value) : s;
        }

        public static string Advice(NetEvent e)
        {
            if (e.Slow)
                return L.T(e.Where == "near" ? (e.Wifi ? "Move closer to the router, or try a cable to compare." : "Restart the router. Try another cable or another port on it.")
                                             : "Usually someone is using the whole line: a download, an update, a backup or a stream. If nobody is, it's your provider.");
            return L.T(e.Where == "pc" ? (e.Wifi ? "Move closer to the router. If it keeps happening nearby, look for a newer Wi-Fi driver." : "Push the cable in at both ends, then try another cable or another port on the router.")
                     : e.Where == "near" ? (e.Wifi ? "Weak or disturbed Wi-Fi, or the router restarted. Move closer, or use a cable to compare." : "The router restarted or froze, or the cable is loose. If it keeps happening, the router may be failing.")
                     : e.Where == "line" ? "Check the cable between the router and the wall or modem. If it's tight, call your provider and give them these times."
                     : "If other devices drop at the same moment, restart the router; if it keeps happening, call your provider.");
        }

        // The list as text, for the provider. No addresses and no network name.
        public static string Text(List<NetSample> s, bool vpn)
        {
            var ev = Events(s); var t = Total(s, ev);
            Sev sev;
            var sb = new StringBuilder();
            sb.AppendLine(L.T("Internet watch by Cantos PC Tuner"));
            if (s.Count > 0) sb.AppendLine(L.F("From {0} to {1}", s[0].At.ToString("g", L.Culture), s[s.Count - 1].At.ToString("g", L.Culture)));
            sb.AppendLine();
            sb.AppendLine(Say(t, false, vpn, out sev));
            sb.AppendLine(Numbers(t));
            if (ev.Count > 0) sb.AppendLine();
            foreach (var e in ev) sb.AppendLine(e.From.ToString("G", L.Culture) + "   " + Len(e.Seconds).PadRight(12) + What(e));
            sb.AppendLine();
            sb.AppendLine(L.T("A test signal every second to the router, Cloudflare (1.1.1.1) and Google (8.8.8.8). A drop is 3 seconds or more without an answer."));
            return sb.ToString();
        }

        public static string Numbers(NetTotal t)
        {
            string s = L.F("The internet answers in {0} ms, {1}% lost", t.Ms.ToString("0"), t.Lost.ToString(t.Lost > 0 && t.Lost < 10 ? "0.0" : "0", L.Culture));
            return t.RouterMs > 0 || t.Ms > 0 ? s + " · " + L.F("the router in {0} ms", t.RouterMs < 1 ? "<1" : t.RouterMs.ToString("0")) : s;
        }
    }

    // The watch as a picture: a line per second, green (taller = slower), yellow for slow and red for no answer.
    class NetStrip : Control
    {
        List<NetSample> data = new List<NetSample>();
        DateTime from; TimeSpan span = TimeSpan.FromMinutes(10);

        public NetStrip()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel; Font = Theme.Base;
            AccessibleRole = AccessibleRole.Graphic; AccessibleName = L.T("Timeline of the watch");
        }

        public void Set(List<NetSample> s, DateTime start, TimeSpan length) { data = s; from = start; span = length; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int text = Font.Height + Ui.S(6), pad = Ui.S(8), w = Width - pad * 2, h = Height - text - Ui.S(8), top = Ui.S(6);
            if (w < 20 || h < 10) return;
            using (var b = new SolidBrush(Theme.Panel2)) g.FillRectangle(b, pad, top, w, h);
            double slow = NetWatch.SlowAt(data), sec = Math.Max(1, span.TotalSeconds);
            using (var good = new SolidBrush(Theme.Good)) using (var warn = new SolidBrush(Theme.Warn)) using (var bad = new SolidBrush(Theme.Bad))
            {
                // Worst last, so a lost second is never painted over by its neighbours.
                foreach (int pass in new[] { 0, 1, 2 })
                    for (int i = 0; i < data.Count; i++)
                    {
                        var s = data[i];
                        int kind = !s.Net.HasValue ? 2 : s.Net.Value > slow ? 1 : 0;
                        if (kind != pass) continue;
                        double at = (s.At - from).TotalSeconds, next = i + 1 < data.Count ? Math.Min(3, (data[i + 1].At - s.At).TotalSeconds) : 1;
                        float x = (float)(pad + at / sec * w), wide = Math.Max(1f, (float)(next / sec * w));
                        if (x > pad + w) continue;
                        float high = kind == 2 ? h : (float)(h * (0.15 + 0.75 * Math.Min(1, s.Net.Value / (slow * 1.5))));
                        g.FillRectangle(kind == 2 ? bad : kind == 1 ? warn : good, x, top + h - high, Math.Min(wide, pad + w - x), high);
                    }
            }
            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.Top;
            var row = new Rectangle(pad, top + h + Ui.S(3), w, text);
            TextRenderer.DrawText(g, from.ToString("t", L.Culture), Font, row, Theme.Muted, flags | TextFormatFlags.Left);
            TextRenderer.DrawText(g, (from + span).ToString("t", L.Culture), Font, row, Theme.Muted, flags | TextFormatFlags.Right);
            TextRenderer.DrawText(g, L.T("Green: answers (taller is slower) · Yellow: slow · Red: no answer"), Font, row, Theme.Muted, flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    // Its own window, not a dialog: the rest of the program (and the PC) stays usable while it watches.
    class NetWatchDialog : Form
    {
        static readonly int[] Minutes = { 10, 30, 60, 180 };
        static NetWatchDialog open;

        readonly DataGridView grid;
        readonly Label verdict, numbers;
        readonly NetStrip strip;
        readonly ComboBox howLong;
        readonly Button go, save;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 1000 };
        NetWatch watch;
        List<NetSample> samples = new List<NetSample>();
        List<NetEvent> shown = new List<NetEvent>();
        bool vpn;

        [DllImport("user32.dll")] static extern bool FlashWindow(IntPtr h, bool invert);

        public static void Open(IWin32Window owner)
        {
            if (open == null || open.IsDisposed) { open = new NetWatchDialog(); open.Show(); return; }
            if (open.WindowState == FormWindowState.Minimized) open.WindowState = FormWindowState.Normal;
            open.Activate();
        }

        public static bool Running { get { return open != null && !open.IsDisposed && open.watch != null; } }

        // The screenshot test's made-up watch.
        internal NetWatchDialog(List<NetSample> sample, int minutes) : this()
        {
            samples = sample;
            strip.Set(sample, sample[0].At, TimeSpan.FromMinutes(minutes));
            Fill(false);
        }

        internal NetWatchDialog()
        {
            Text = L.T("Watch my internet"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Ui.S(900), Ui.S(580)); MinimumSize = new Size(Ui.S(680), Ui.S(460));
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Bg, Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), 0) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.Controls.Add(new Label { UseMnemonic = false, Text = L.T("Internet that comes and goes? Press Start and keep using the PC. Every second it sends a small test signal to your router, Cloudflare and Google, and it writes down each drop: when, how long and where. You can minimize this window. The PC doesn't go to sleep by itself until it's done."),
                                       ForeColor = Theme.Muted, AutoSize = true, MaximumSize = new Size(Ui.S(850), 0), Margin = new Padding(0, Ui.S(4), 0, Ui.S(8)) });
            verdict = new Label { UseMnemonic = false, Text = L.T("Not started yet."), Font = Theme.Bold, AutoSize = true, MaximumSize = new Size(Ui.S(850), 0), Margin = new Padding(0, 0, 0, Ui.S(3)) };
            numbers = new Label { UseMnemonic = false, Text = " ", ForeColor = Theme.Muted, AutoSize = true, MaximumSize = new Size(Ui.S(850), 0), Margin = new Padding(0, 0, 0, Ui.S(8)) };
            t.Controls.Add(verdict); t.Controls.Add(numbers);
            strip = new NetStrip { Dock = DockStyle.Fill, Height = Ui.S(92), Margin = new Padding(0, 0, 0, Ui.S(10)) };
            strip.Set(samples, DateTime.Now, TimeSpan.FromMinutes(30));
            t.Controls.Add(strip);
            grid = Ui.Grid();
            grid.MultiSelect = false;
            var dot = Ui.Col(grid, "", 4);
            dot.AutoSizeMode = DataGridViewAutoSizeColumnMode.None; dot.Width = Ui.S(34); dot.SortMode = DataGridViewColumnSortMode.NotSortable;
            dot.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            dot.DefaultCellStyle.Font = new Font("Segoe UI", 12f);
            Ui.Col(grid, "When", 13, "T");
            Ui.Col(grid, "How long", 12);
            Ui.Col(grid, "What happened", 32);
            Ui.Col(grid, "What to do", 46);
            foreach (DataGridViewColumn c in grid.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;   // in the order they happened
            Ui.Wrap(grid, 3, 4);
            t.Controls.Add(grid);
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, Ui.S(102)));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.SizeChanged += (s, e) => { foreach (Control c in t.Controls) if (c is Label) c.MaximumSize = new Size(Math.Max(Ui.S(300), t.ClientSize.Width - t.Padding.Horizontal - Ui.S(6)), 0); };
            Controls.Add(t);
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), 0) };
            var close = Ui.Btn("Close", (s, e) => Close());
            go = Ui.Btn("Start", (s, e) => { if (watch == null) Start(); else watch.Stop(); }, true);
            save = Ui.Btn("Save the list…", (s, e) => Save());
            save.Enabled = false;
            howLong = Ui.Combo(120);
            foreach (int m in Minutes) howLong.Items.Add(m < 60 ? L.F("{0} minutes", m) : m == 60 ? L.T("1 hour") : L.F("{0} hours", m / 60));
            howLong.SelectedIndex = 1;
            howLong.AccessibleName = L.T("How long to watch");
            bar.Controls.Add(close); bar.Controls.Add(go); bar.Controls.Add(howLong); bar.Controls.Add(save);
            Controls.Add(bar);
            tick.Tick += (s, e) => Refill();
            FormClosing += (s, e) =>
            {
                if (watch == null || Program.Testing || e.CloseReason != CloseReason.UserClosing || samples.Count < 60) return;
                if (MessageBox.Show(this, L.T("It's still watching. Stop and close?\n\nThe list is lost unless you save it first."), Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) e.Cancel = true;
            };
            FormClosed += (s, e) => { tick.Stop(); tick.Dispose(); if (watch != null) watch.Stop(); };
        }

        internal void Start(double minutes = 0)
        {
            if (watch != null) return;
            grid.Rows.Clear(); shown.Clear(); samples = new List<NetSample>();
            watch = new NetWatch(TimeSpan.FromMinutes(minutes > 0 ? minutes : Minutes[Math.Max(0, howLong.SelectedIndex)]));
            howLong.Enabled = false; save.Enabled = false;
            go.Text = L.T("Stop");
            Ui.Empty(grid, "No drops so far.");
            verdict.Text = L.T("Watching…"); verdict.ForeColor = Theme.Text; numbers.Text = " ";
            tick.Start();
            Util.Log("Internet watch started for " + watch.Length.TotalMinutes.ToString("0.#") + " min");
        }

        void Refill()
        {
            if (watch == null) return;
            bool done = watch.Done;
            samples = watch.Samples(); vpn = watch.Vpn;
            var w = watch;
            if (done) watch = null;
            strip.Set(samples, w.Started, w.Length);
            Fill(!done);
            if (!done) return;
            tick.Stop();
            go.Text = L.T("Start"); howLong.Enabled = true;
            if (ActiveForm != this) try { FlashWindow(Handle, true); } catch { }
        }

        void Fill(bool running)
        {
            var ev = NetWatch.Events(samples);
            var t = NetWatch.Total(samples, ev);
            Sev sev;
            if (samples.Count == 0) { verdict.Text = L.T(running ? "Watching…" : "Not started yet."); return; }
            string say = NetWatch.Say(t, running, vpn, out sev), num = NetWatch.Numbers(t);
            if (verdict.Text != say) verdict.Text = say;
            verdict.ForeColor = Theme.For(sev);
            if (numbers.Text != num) numbers.Text = num;
            save.Enabled = samples.Count > 5;
            Ui.Empty(grid, running ? "No drops so far." : "No drops.");
            // A new second usually only changes the last row, so the list doesn't flicker or lose its place.
            while (grid.Rows.Count > ev.Count) grid.Rows.RemoveAt(grid.Rows.Count - 1);
            for (int i = 0; i < ev.Count; i++)
            {
                var e = ev[i];
                string len = NetWatch.Len(e.Seconds) + (e.Open && running ? " …" : "");
                var cells = new object[] { "●", e.From, len, NetWatch.What(e), NetWatch.Advice(e) };
                bool added = i >= grid.Rows.Count;
                if (added) grid.Rows.Add(cells);
                else for (int c = 0; c < cells.Length; c++) if (!cells[c].Equals(grid.Rows[i].Cells[c].Value)) grid.Rows[i].Cells[c].Value = cells[c];
                var st = grid.Rows[i].Cells[0].Style;
                st.ForeColor = st.SelectionForeColor = Theme.For(e.Slow ? Sev.Warn : Sev.Bad);
                if (added) { grid.ClearSelection(); try { grid.FirstDisplayedScrollingRowIndex = i; } catch { } }
            }
            shown = ev;
        }

        void Save()
        {
            string file;
            using (var d = new SaveFileDialog { Title = L.T("Save the list"), Filter = L.T("Text file") + " (*.txt)|*.txt", FileName = L.F("Internet drops {0}", DateTime.Now.ToString("yyyy-MM-dd")) + ".txt",
                                                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                file = d.FileName;
            }
            try { File.WriteAllText(file, NetWatch.Text(samples, vpn), new UTF8Encoding(true)); numbers.Text = L.F("Saved to {0}", file); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
    }
}
