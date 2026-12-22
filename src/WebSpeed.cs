using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    class WebMark { public DateTime When; public double Down, Up, Ping, Busy; }   // Mbps and milliseconds; Busy: the ping while downloading

    // How fast the internet is: several connections to Cloudflare's own speed test at the same time, for a few seconds each way.
    static class WebSpeed
    {
        const string Host = "https://speed.cloudflare.com/";
        internal const double Seconds = 8;
        const long Most = 1500L * 1000 * 1000;     // a very fast line stops earlier
        const int Lines = 6;

        static HttpWebRequest Ask(string what)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; ServicePointManager.Expect100Continue = false;
            var r = (HttpWebRequest)WebRequest.Create(Host + what); r.ServicePoint.ConnectionLimit = 24; r.ServicePoint.UseNagleAlgorithm = false;
            r.Timeout = 10000; r.ReadWriteTimeout = 10000; r.UserAgent = "CantosPCTuner"; r.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore); return r;
        }

        static double? Ping(string group)
        {
            try
            {
                var r = Ask("__down?bytes=0"); r.ConnectionGroupName = group; r.KeepAlive = true; var sw = Stopwatch.StartNew();
                using (var a = r.GetResponse()) using (var s = a.GetResponseStream()) { var b = new byte[64]; while (s.Read(b, 0, 64) > 0) { } }
                return sw.Elapsed.TotalMilliseconds;
            }
            catch { return null; }
        }

        // The middle of several answers over one open connection.
        static double Pings(int n, string group, CancellationToken stop)
        {
            var l = new List<double>(); Ping(group);   // the first one also opens the connection
            for (int i = 0; i < n && !stop.IsCancellationRequested; i++) { var p = Ping(group); if (p.HasValue) l.Add(p.Value); }
            return Middle(l);
        }
        internal static double Middle(List<double> l) { if (l.Count == 0) return 0; var s = l.OrderBy(x => x).ToList(); return s[s.Count / 2]; }

        // Mbps from how much had passed at each moment: the first quarter doesn't count, connections start slowly.
        internal static double Rate(List<KeyValuePair<double, long>> seen)
        {
            if (seen.Count < 3) return 0;
            double end = seen.Last().Key, from = end * 0.25; var a = seen.First(x => x.Key >= from); var z = seen.Last();
            return z.Key - a.Key < 0.3 ? 0 : (z.Value - a.Value) * 8 / 1e6 / (z.Key - a.Key);
        }

        static double Move(bool up, Action<double> tell, Action<double> busy, CancellationToken stop, out string err)
        {
            long all = 0; bool over = false; string wrong = null; var sw = Stopwatch.StartNew(); var seen = new List<KeyValuePair<double, long>>(); var live = new List<HttpWebRequest>();
            var junk = new byte[256 * 1024]; if (up) new Random().NextBytes(junk);
            var threads = Enumerable.Range(0, Lines).Select(i => new Thread(() =>
            {
                var buf = up ? junk : new byte[128 * 1024]; int fails = 0;
                while (!Volatile.Read(ref over) && fails < 3)
                {
                    HttpWebRequest r = null;
                    try
                    {
                        r = Ask(up ? "__up" : "__down?bytes=25000000"); r.ConnectionGroupName = (up ? "u" : "d") + i; lock (live) live.Add(r);
                        if (up)
                        {
                            const int piece = 8 * 1024 * 1024; r.Method = "POST"; r.ContentType = "application/octet-stream"; r.ContentLength = piece; r.AllowWriteStreamBuffering = false;
                            using (var s = r.GetRequestStream()) for (int n = 0; n < piece && !Volatile.Read(ref over); n += buf.Length) { s.Write(buf, 0, Math.Min(buf.Length, piece - n)); Interlocked.Add(ref all, buf.Length); }
                            using (r.GetResponse()) { }
                        }
                        else using (var a = r.GetResponse()) using (var s = a.GetResponseStream()) { int n; while (!Volatile.Read(ref over) && (n = s.Read(buf, 0, buf.Length)) > 0) Interlocked.Add(ref all, n); }
                    }
                    catch (Exception ex) { if (!Volatile.Read(ref over)) { fails++; wrong = ex.Message; Thread.Sleep(200); } }
                    finally { if (r != null) lock (live) live.Remove(r); }
                }
            }) { IsBackground = true }).ToList();
            foreach (var t in threads) t.Start();
            var lag = new List<double>(); Thread ping = null;
            if (busy != null) { ping = new Thread(() => { Ping("p"); while (!Volatile.Read(ref over)) { var p = Ping("p"); if (p.HasValue && sw.Elapsed.TotalSeconds > 2) lock (lag) lag.Add(p.Value); Thread.Sleep(150); } }) { IsBackground = true }; ping.Start(); }
            while (sw.Elapsed.TotalSeconds < Seconds && !stop.IsCancellationRequested && Interlocked.Read(ref all) < Most && threads.Any(t => t.IsAlive))
            {
                Thread.Sleep(100); seen.Add(new KeyValuePair<double, long>(sw.Elapsed.TotalSeconds, Interlocked.Read(ref all)));
                if (seen.Count % 3 == 0) { var last = seen.Skip(Math.Max(0, seen.Count - 12)).ToList(); double secs = last.Last().Key - last[0].Key; if (secs > 0) tell((last.Last().Value - last[0].Value) * 8 / 1e6 / secs); }
            }
            Volatile.Write(ref over, true); lock (live) foreach (var r in live.ToList()) try { r.Abort(); } catch { }
            foreach (var t in threads) t.Join(1500);
            if (busy != null) lock (lag) busy(Middle(lag));
            double rate = Rate(seen); err = rate > 0 || stop.IsCancellationRequested ? null : wrong ?? L.T("No answer."); return rate;
        }

        // say: "Downloading…" and the speed right now. Returns null or what went wrong.
        internal static Func<WebMark, Action<string, double>, CancellationToken, string> Run = (m, say, stop) =>
        {
            m.When = DateTime.Now; string err; var cancelled = new Func<bool>(() => stop.IsCancellationRequested);
            say("ping", 0); m.Ping = Pings(8, "q", stop); if (cancelled()) return null;
            if (m.Ping <= 0) return Net.Online() ? L.T("Cloudflare's speed test doesn't answer. Try again in a minute.") : L.T("There's no internet right now.");
            m.Down = Move(false, v => say("down", v), v => m.Busy = v, stop, out err); if (err != null || cancelled()) return err;
            m.Up = Move(true, v => say("up", v), null, stop, out err); return err;
        };

        internal static string Mbps(double v) { return v >= 100 ? v.ToString("0", L.Culture) + " Mbps" : v >= 10 ? v.ToString("0.0", L.Culture) + " Mbps" : v.ToString("0.00", L.Culture) + " Mbps"; }

        // What it's enough for, in a sentence or two.
        internal static string Means(WebMark m, out Sev sev)
        {
            sev = m.Down >= 25 ? Sev.Good : m.Down >= 8 ? Sev.Info : Sev.Warn;
            string s = m.Down >= 100 ? L.T("Fast enough for several 4K videos and big downloads at the same time.") : m.Down >= 25 ? L.T("Enough for a 4K video and more beside it.") : m.Down >= 8 ? L.T("Enough for one HD video. 4K needs about 25 Mbps.") : L.T("Slow: videos may stop to load. Try again with a cable, or closer to the router.");
            if (m.Up > 0 && m.Up < 3) s += " " + L.T("Sending is slow: video calls and uploads suffer first.");
            if (m.Ping > 0 && m.Busy > m.Ping + 100) { if (sev == Sev.Good) sev = Sev.Warn; s += " " + L.F("When the line is busy, answers take {0} ms instead of {1}: games and calls stutter then. A router setting called QoS or SQM helps.", m.Busy.ToString("0", L.Culture), m.Ping.ToString("0", L.Culture)); }
            else if (m.Ping > 100) s += " " + L.T("Answers take long, which games and calls notice.");
            return s;
        }

        // ---- Earlier results ----
        static string FilePath { get { return Path.Combine(Util.AppDir, "webspeed.txt"); } }
        internal static List<WebMark> Load()
        {
            var l = new List<WebMark>();
            try
            {
                if (File.Exists(FilePath)) foreach (var line in File.ReadAllLines(FilePath))
                {
                    var f = line.Split('\t'); DateTime t; var v = f.Skip(1).Select(x => { double d; return double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : -1; }).ToList();
                    if (v.Count == 4 && v.All(x => x >= 0) && DateTime.TryParse(f[0], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t)) l.Add(new WebMark { When = t, Down = v[0], Up = v[1], Ping = v[2], Busy = v[3] });
                }
            }
            catch (Exception ex) { Util.Log("Internet speed: " + ex.Message); }
            return l;
        }
        internal static void Save(WebMark m)
        {
            try
            {
                var l = Load(); l.Add(m); if (l.Count > 100) l.RemoveRange(0, l.Count - 100); Directory.CreateDirectory(Util.AppDir);
                File.WriteAllLines(FilePath, l.Select(x => x.When.ToString("o", CultureInfo.InvariantCulture) + "\t" + string.Join("\t", new[] { x.Down, x.Up, x.Ping, x.Busy }.Select(v => v.ToString("0.###", CultureInfo.InvariantCulture)))));
            }
            catch (Exception ex) { Util.Log("Internet speed: " + ex.Message); }
        }
    }

    // Repair → Internet speed.
    class WebSpeedDialog : ListDialog
    {
        readonly Button go; readonly Label down, up, ping; CancellationTokenSource stop;

        public static void Open(IWin32Window owner) { using (var d = new WebSpeedDialog()) d.ShowDialog(owner); }

        internal WebSpeedDialog() : this(new TableLayoutPanel()) { }
        WebSpeedDialog(TableLayoutPanel big) : base("Internet speed", 760, 560,
            "Downloads and uploads test data for about 20 seconds, up to about 2 GB on a very fast line: don't use it on a phone's data plan. Pause other downloads first. The test talks to Cloudflare, which sees your internet address like any website does.",
            "Slower than what you pay for? Test with a cable: if that's fast, the Wi-Fi is what slows it down.", big)
        {
            big.ColumnCount = 3; big.RowCount = 2; big.Dock = DockStyle.Fill; big.AutoSize = true; big.BackColor = Theme.Panel; big.Margin = new Padding(0, Ui.S(4), 0, Ui.S(8)); big.Padding = new Padding(Ui.S(12), Ui.S(8), Ui.S(12), Ui.S(8));
            Func<string, int, Label> cell = (head, x) =>
            {
                big.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f)); var h = Ui.Lbl(head, Theme.Base, Theme.Muted); h.BackColor = Theme.Panel; h.Margin = new Padding(Ui.S(5), 0, 0, 0); big.Controls.Add(h, x, 0);
                var v = Ui.Lbl("—", Theme.Big, Theme.Text); v.BackColor = Theme.Panel; v.AccessibleName = L.T(head); big.Controls.Add(v, x, 1); return v;
            };
            down = cell("Download", 0); up = cell("Upload", 1); ping = cell("Time to answer", 2);
            Ui.Col(grid, "Tested", 26, "g"); Ui.Col(grid, "Download", 20); Ui.Col(grid, "Upload", 20); Ui.Col(grid, "Time to answer", 17); Ui.Tip(Ui.Col(grid, "While busy", 17), "How long an answer takes while the line is full. Much longer: games and calls stutter when somebody downloads.");
            Ui.Empty(grid, "No earlier results. They stay on this PC.");
            go = Ui.Btn("Start", async (s, e) => await Go(), true); foot.Controls.Add(go);
            FormClosing += (s, e) => { if (stop != null) stop.Cancel(); };
            Fill(null);
        }

        void Fill(WebMark now)
        {
            grid.Rows.Clear();
            foreach (var m in WebSpeed.Load().Where(x => now == null || x.When != now.When).OrderByDescending(x => x.When)) grid.Rows.Add(m.When, WebSpeed.Mbps(m.Down), WebSpeed.Mbps(m.Up), m.Ping.ToString("0", L.Culture) + " ms", m.Busy > 0 ? m.Busy.ToString("0", L.Culture) + " ms" : "");
        }

        internal string Down { get { return down.Text; } }

        internal async Task Go()
        {
            if (stop != null) { stop.Cancel(); return; }
            var c = stop = new CancellationTokenSource(); var m = new WebMark(); go.Text = L.T("Stop"); down.Text = up.Text = ping.Text = "—"; bar.Style = ProgressBarStyle.Marquee; bar.Visible = true;
            Tell(Sev.Info, L.T("Asking how long an answer takes…"));
            string err = await Task.Run(() => WebSpeed.Run(m, (w, v) => Later(() =>
            {
                if (m.Ping > 0) ping.Text = m.Ping.ToString("0", L.Culture) + " ms";
                if (w == "down") { down.Text = WebSpeed.Mbps(v); Tell(Sev.Info, L.T("Downloading…")); } else if (w == "up") { down.Text = WebSpeed.Mbps(m.Down); up.Text = WebSpeed.Mbps(v); Tell(Sev.Info, L.T("Uploading…")); }
            }), c.Token));
            bool cancelled = c.IsCancellationRequested; c.Dispose(); stop = null; if (closing || IsDisposed) return;
            go.Text = L.T("Start"); bar.Visible = false;
            if (cancelled) { Tell(Sev.Info, L.T("Stopped.")); return; }
            if (err != null) { Tell(Sev.Warn, L.F("The test didn't finish: {0}", err)); return; }
            down.Text = WebSpeed.Mbps(m.Down); up.Text = WebSpeed.Mbps(m.Up); ping.Text = m.Ping.ToString("0", L.Culture) + " ms";
            WebSpeed.Save(m); Fill(m); Sev sev; string text = WebSpeed.Means(m, out sev); Tell(sev, text);
        }
    }
}
