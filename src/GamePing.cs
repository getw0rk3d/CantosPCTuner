using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    class PingPlace { public string City, Region; public List<double> Times = new List<double>(); public int Lost; public bool Done; }

    // How far away the places are where online games run. Game companies keep their own servers' addresses to themselves and block
    // questions, but most of them stand in the same data centers as Amazon's: its front doors there answer everybody.
    static class GamePing
    {
        internal static readonly string[][] Places =
        {
            new[] { "Virginia (US East)", "us-east-1" }, new[] { "Ohio (US Central)", "us-east-2" }, new[] { "Oregon (US West)", "us-west-2" }, new[] { "California (US West)", "us-west-1" }, new[] { "Montreal (Canada)", "ca-central-1" },
            new[] { "Mexico", "mx-central-1" }, new[] { "São Paulo (Brazil)", "sa-east-1" }, new[] { "London (UK)", "eu-west-2" }, new[] { "Frankfurt (Germany)", "eu-central-1" }, new[] { "Paris (France)", "eu-west-3" }, new[] { "Madrid (Spain)", "eu-south-2" }, new[] { "Stockholm (Sweden)", "eu-north-1" },
            new[] { "Dubai (Middle East)", "me-central-1" }, new[] { "Mumbai (India)", "ap-south-1" }, new[] { "Singapore", "ap-southeast-1" }, new[] { "Tokyo (Japan)", "ap-northeast-1" }, new[] { "Seoul (Korea)", "ap-northeast-2" }, new[] { "Sydney (Australia)", "ap-southeast-2" }
        };

        // One knock at the door: the time until it opens. null: no answer in 2 seconds.
        internal static Func<string, IPAddress, double?> Knock = (region, ip) =>
        {
            using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
                try
                {
                    var sw = Stopwatch.StartNew(); var a = s.BeginConnect(ip, 443, null, null);
                    return a.AsyncWaitHandle.WaitOne(2000) && s.Connected ? sw.Elapsed.TotalMilliseconds : (double?)null;
                }
                catch (SocketException) { return null; }
        };
        internal static Func<string, IPAddress> Find = region => { try { return System.Net.Dns.GetHostAddresses("dynamodb." + region + ".amazonaws.com").FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork); } catch (SocketException) { return null; } };

        public static void Run(List<PingPlace> l, int times, Action tell, CancellationToken stop)
        {
            var threads = l.Select(p => new Thread(() =>
            {
                try
                {
                    var ip = Find(p.Region);
                    for (int i = 0; i < times && ip != null && !stop.IsCancellationRequested; i++)
                    {
                        var t = Knock(p.Region, ip); if (t.HasValue) p.Times.Add(t.Value); else p.Lost++;
                        if (t.HasValue && t < 250) Thread.Sleep(250 - (int)t.Value);
                    }
                }
                catch (Exception ex) { Util.Log("Ping: " + p.Region + ": " + ex.Message); }
                p.Done = true; tell();
            }, 256 * 1024) { IsBackground = true }).ToList();
            foreach (var t in threads) t.Start(); foreach (var t in threads) t.Join();
        }

        internal static double Typical(PingPlace p) { return WebSpeed.Middle(p.Times); }
        // How much it jumps: the average step from one answer to the next.
        internal static double Jumps(PingPlace p) { double s = 0; for (int i = 1; i < p.Times.Count; i++) s += Math.Abs(p.Times[i] - p.Times[i - 1]); return p.Times.Count < 2 ? 0 : s / (p.Times.Count - 1); }

        internal static string Good(PingPlace p, out Sev sev)
        {
            if (p.Times.Count == 0) { sev = Sev.Info; return L.T("No answer"); }
            double t = Typical(p); if (p.Lost > 0 && p.Lost * 10 >= p.Times.Count + p.Lost) { sev = Sev.Warn; return L.T("Part of the data gets lost"); }
            if (t < 40) { sev = Sev.Good; return L.T("Great for every game"); } if (t < 80) { sev = Sev.Good; return L.T("Good"); }
            if (t < 130) { sev = Sev.Info; return L.T("Fine, but shooters feel it"); } sev = Sev.Warn; return L.T("Too far for fast games");
        }
    }

    // Gaming → Ping to game servers.
    class PingDialog : ListDialog
    {
        readonly Button again; CancellationTokenSource stop;
        List<PingPlace> places = new List<PingPlace>();

        public static void Open(IWin32Window owner) { using (var d = new PingDialog(true)) d.ShowDialog(owner); }

        internal PingDialog(bool start) : base("Ping to game servers", 760, 620,
            "Most online games run in the data centers of these places. This measures how long an answer takes from each one: pick the server region with the lowest number in your game. The game's own number can differ a little.",
            "Under 40 ms feels instant. High numbers everywhere? Use a cable instead of Wi-Fi, and see Internet check in Repair.")
        {
            Ui.Col(grid, "Place", 29); Ui.Col(grid, "Answer", 14); Ui.Tip(Ui.Col(grid, "Varies", 13), "How much the time changes from one answer to the next. Over 15 ms, a game stutters even with a good time."); Ui.Col(grid, "Lost", 11); Ui.Col(grid, "For games", 33);
            again = Ui.Btn("Measure again", async (s, e) => await Go(), true); foot.Controls.Add(again);
            FormClosing += (s, e) => { if (stop != null) stop.Cancel(); };
            if (start) Shown += async (s, e) => await Go();
        }

        internal async Task Go()
        {
            if (stop != null) return;
            var c = stop = new CancellationTokenSource(); again.Enabled = false; bar.Style = ProgressBarStyle.Continuous; bar.Maximum = GamePing.Places.Length; bar.Value = 0; bar.Visible = true; Tell(Sev.Info, L.T("Measuring…"));
            var l = places = GamePing.Places.Select(p => new PingPlace { City = p[0], Region = p[1] }).ToList(); Fill();
            await Task.Run(() => GamePing.Run(l, 8, () => Later(() => { bar.Value = Math.Min(bar.Maximum, l.Count(p => p.Done)); Fill(); }), c.Token));
            c.Dispose(); stop = null; if (closing || IsDisposed) return;
            again.Enabled = true; bar.Visible = false; Fill();
            var best = l.Where(p => p.Times.Count > 0).OrderBy(GamePing.Typical).FirstOrDefault();
            if (best == null) { Tell(Sev.Warn, L.T("No place answered. Is the internet working?")); return; }
            Sev sev; GamePing.Good(best, out sev); double j = GamePing.Jumps(best);
            Tell(j > 15 ? Sev.Warn : sev, L.F("Closest to you: {0}, {1} ms.", L.T(best.City), GamePing.Typical(best).ToString("0", L.Culture)) + (j > 15 ? " " + L.F("But it jumps by {0} ms, so games may stutter: use a cable instead of Wi-Fi.", j.ToString("0", L.Culture)) : ""));
        }

        void Fill()
        {
            grid.Rows.Clear();
            foreach (var p in places.OrderBy(p => p.Times.Count == 0).ThenBy(GamePing.Typical))
            {
                if (!p.Done) continue; Sev sev; string good = GamePing.Good(p, out sev); int n = p.Times.Count + p.Lost;
                int i = grid.Rows.Add(L.T(p.City), p.Times.Count == 0 ? "" : GamePing.Typical(p).ToString("0", L.Culture) + " ms", p.Times.Count < 2 ? "" : GamePing.Jumps(p).ToString("0", L.Culture) + " ms", n == 0 ? "" : LiveDialog.Percent(100.0 * p.Lost / n), good);
                grid.Rows[i].Tag = p; if (sev != Sev.Info) grid.Rows[i].Cells[4].Style.ForeColor = Theme.For(sev);
            }
        }
    }
}
