using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // More checks added with 2.7: the hardware tests and the network tools. Nothing here needs a controller, a webcam, a
    // graphics card or the internet: each has a stand-in.
    static partial class SelfTest
    {
        // What a window does after a pause comes back on the window's own thread, as in the app. Without a message loop WinForms
        // forgets that thread after every DoEvents, and the windows then worked from two threads at once.
        internal static void LikeTheApp() { WindowsFormsSynchronizationContext.AutoInstall = false; SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext()); }

        static void Off(Form f) { f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-30000, -30000); f.ShowInTaskbar = false; f.Show(); }
        static bool Until(Func<bool> done, int ms) { int t0 = Environment.TickCount; while (!done()) { if (Environment.TickCount - t0 > ms) return false; Finish(Task.Delay(20)); } return true; }

        // 94. The controller test.
        static void PadChecks()
        {
            Sev sev; Func<double, double, List<PadState>> rest = (l, r) => Enumerable.Range(0, 20).Select(i => new PadState { Lx = l, Rx = r + (i % 2) * 0.01 }).ToList();
            var said = new[] { Pads.Drift(rest(0.03, 0), out sev) + sev, Pads.Drift(rest(0.18, 0), out sev) + sev, Pads.Drift(rest(0, 0.4), out sev) + sev, Pads.Drift(new List<PadState>(), out sev) + sev };
            var moved = rest(0, 0); moved[5].Lx = 0.9; string m = Pads.Drift(moved, out sev) + sev;
            Check("controller: a stick that rests in the middle, a bit off, far off, and one that was moved", said[0].EndsWith("Good") && said[1].EndsWith("Warn") && said[2].EndsWith("Bad") && said[2].StartsWith(L.T("The right stick")) && said[3].EndsWith("Warn") && m.EndsWith("Info"));
            var j = Pads.FromJoy(0, 14, 0, 0, 0, 0, 0x2002, 4500); var still = Pads.FromJoy(1, 40, 0, 0, 0, 0, 0, 0xFFFF);
            Check("controller: buttons and arrows of one that isn't an Xbox controller", j.Down.SetEquals(new[] { "2", "14", "Up", "Right" }) && still.Down.Count == 0 && still.Buttons == 32);
            var reader = Pads.Reader; var shaker = Pads.Shaker; double secs = PadDialog.RestSeconds; var now = new List<PadState>(); var shakes = new List<double>();
            try
            {
                Pads.Reader = () => now; Pads.Shaker = (id, a, b) => shakes.Add(a); PadDialog.RestSeconds = 0.3;
                using (var d = new PadDialog())
                {
                    Off(d); Finish(Task.Delay(60)); string none = d.Named; bool canShake = d.CanShake;
                    var p = new PadState { Id = "x0", Name = "Zqxw pad", Xbox = true }; p.Down.Add("A"); now = new List<PadState> { p }; Until(() => d.Named.StartsWith("Zqxw"), 2000);
                    for (int i = 0; i < 64; i++) { now = new List<PadState> { new PadState { Id = "x0", Name = "Zqxw pad", Xbox = true, Lx = Math.Cos(i * Math.PI / 32), Ly = Math.Sin(i * Math.PI / 32), Lt = 1 } }; d.Look(); }
                    now = new List<PadState> { new PadState { Id = "x0", Name = "Zqxw pad", Xbox = true } }; d.Look(); bool seen = d.View.Seen.Contains("A") && d.View.Seen.Contains("LT") && !d.View.Seen.Contains("B") && d.View.LeftReach > 0.95 && d.View.RightReach < 0;
                    d.Check(); Until(() => d.Verdict.StartsWith(L.T("Both sticks").Split('(')[0].Trim().Substring(0, 5)) , 3000); string verdict = d.Verdict;
                    var btn = Inner(d).OfType<Button>().First(b => b.Text == L.T("Shake it")); btn.PerformClick(); d.Close(); bool ended = shakes.Count >= 2 && shakes.First() > 0.5 && shakes.Last() == 0;
                    Check("controller window: finds one that's plugged in later, marks what was pressed, checks for drift, and never leaves it shaking", none == L.T("No controller found. Connect one with a cable or Bluetooth: it shows up here by itself.") && !canShake && seen && verdict.Length > 0 && !verdict.Contains("3 ") && ended);
                }
            }
            finally { Pads.Reader = reader; Pads.Shaker = shaker; PadDialog.RestSeconds = secs; }
        }

        // 95. The webcam test.
        static void CamChecks()
        {
            Func<int, CamFrame> grey = v => new CamFrame { Width = 64, Height = 48, Bits = Enumerable.Repeat((byte)v, 64 * 48 * 4).ToArray() };
            Sev sev; Func<double, double, bool, string> judge = (fps, light, frozen) => { Cam.Judge(1280, 720, fps, light, frozen, out sev); return sev.ToString(); };
            Check("webcam: knows a dark, black, stuck, slow and good picture", Math.Abs(Cam.Light(grey(100)) - 100) < 2 && Cam.Change(grey(100), grey(100)) == 0 && Cam.Change(grey(100), grey(130)) == 30 && Cam.Change(null, grey(1)) == 255 &&
                judge(30, 120, false) == "Good" && judge(30, 2, false) == "Warn" && judge(30, 30, false) == "Info" && judge(30, 120, true) == "Warn" && judge(8, 120, false) == "Info");
            Check("webcam: says why it can't be used", new[] { 0x80070005u, 0xC00D3704u, 0xC00D36D5u, 0xC00D36B4u, 0x80004005u }.Select(x => Cam.Why(unchecked((int)x))).Distinct().Count() == 5 && Cam.Why(unchecked((int)0x80004005)).Contains("80004005"));
            var camera = CamDialog.Camera;
            try
            {
                bool stopped = false;
                CamDialog.Camera = (i, on, stop) => { int n = 0; while (!stop.IsCancellationRequested) { on(grey(90 + n++ % 20)); Thread.Sleep(15); } stopped = true; return null; };
                using (var d = new CamDialog(new List<string> { "Zqxw cam" }))
                {
                    Off(d); var t = d.Go(); bool shows = Until(() => d.HasPicture, 3000); bool says = Until(() => d.Verdict.Contains("64 × 48"), 5000); string v = d.Verdict; d.Close();
                    Check("webcam window: shows the picture, judges it, and lets go of the camera when it closes (" + v + ")", shows && says && Until(() => stopped, 2000) && Until(() => t.IsCompleted, 2000));
                }
                CamDialog.Camera = (i, on, stop) => "Zqxw problem";
                using (var d = new CamDialog(new List<string> { "Zqxw cam" })) { Off(d); Clicked(d, () => d.Go()); Check("webcam window: a problem is said, and it can be tried again", d.Verdict == "Zqxw problem" && !d.Watching && !d.HasPicture); d.Close(); }
            }
            finally { CamDialog.Camera = camera; }
        }

        // 96. The graphics card test: Windows' own software drawing, so it also runs where there's no card.
        static void GpuChecks()
        {
            Sev sev; var bench = GpuDialog.Bench; var heat = GpuBench.Heat; var secs = GpuDialog.Seconds;
            Func<Action<GpuRun>, bool, string> judge = (set, stress) => { var r = new GpuRun { Checks = 50, Seconds = 300, Best = 1000, Last = 990 }; set(r); GpuBench.Judge(r, stress, out sev); return sev.ToString(); };
            Check("graphics card: good, slowed by heat, too hot, wrong sums, lost and not possible", judge(r => { }, true) == "Good" && judge(r => r.Last = 700, true) == "Warn" && judge(r => { r.TooHot = true; r.Hottest = 96; }, true) == "Bad" && judge(r => r.Wrong = 2, true) == "Bad" &&
                judge(r => r.Lost = true, false) == "Bad" && judge(r => r.Problem = "x", false) == "Warn" && judge(r => r.Checks = 0, false) == "Info" && GpuBench.Points(2000) == 1000);
            Check("graphics card: one slow second doesn't count as slowing down", GpuBench.Means(new List<double> { 10, 10, 10, 10, 10, 5, 10, 10 }).Min() >= 9 && GpuBench.Means(new List<double>()).Count == 1);
            Check("graphics card: only NVIDIA's cards are asked through its driver", Nvidia.Busy("AMD Radeon RX 7800") == null && Nvidia.Busy(null) == null && Nvidia.Busy("NVIDIA Zqxw 1") == null);
            GpuRun run, hot;
            using (var f = new Form { Size = new Size(340, 220) })
            {
                Off(f); var hwnd = f.Handle;
                var t1 = Task.Run(() => GpuBench.Run(hwnd, 320, 180, null, 2.6, () => 60, null, CancellationToken.None)); Finish(t1); run = t1.Result;
                var t2 = Task.Run(() => GpuBench.Run(hwnd, 320, 180, null, 20, () => 97, null, CancellationToken.None)); Finish(t2); hot = t2.Result; f.Close();
            }
            Check("graphics card: draws, and the sums are right (" + run.Checks + " checks)" + (run.Problem == null ? "" : " " + run.Problem), run.Problem == null && !run.Lost && run.Checks > 0 && run.Wrong == 0 && run.Speed > 0 && run.Hottest == 60);
            Check("graphics card: stops by itself when it gets too hot", hot.TooHot && hot.Seconds < 10);
            try
            {
                string f = Path.Combine(Util.AppDir, "graphics.txt"); if (File.Exists(f)) File.Delete(f); GpuDialog.Seconds = m => m; GpuBench.Heat = () => 61; double asked = 0;
                GpuDialog.Bench = (w, x, y, card, s, h, tell, stop) => { asked = s; var r = new GpuRun { Checks = 9, Seconds = s, Speed = 1000, Best = 1000, Last = 995, Hottest = h() }; r.All.AddRange(new double[] { 1000, 1000, 1000, 1000 }); tell(r); while (s > 4 && !stop.IsCancellationRequested) Thread.Sleep(20); return r; };
                using (var d = new GpuDialog(new List<GpuCard> { new GpuCard { Name = "Zqxw 9000" } }))
                {
                    Off(d); Clicked(d, () => d.Go(false)); string first = d.Verdict; bool kept = GpuBench.Load()["Zqxw 9000"] == 1000; GpuBench.Keep("Zqxw 9000", 900); kept &= GpuBench.Load()["Zqxw 9000"] == 1000;
                    var t = d.Go(true); Finish(Task.Delay(80)); double five = asked; d.Close(); bool open = !d.IsDisposed && !t.IsCompleted; Until(() => t.IsCompleted, 3000);
                    Check("graphics card window: points, the best is kept, and closing waits until the card is done (" + first + ")", first.Contains("500") && kept && five == 5 && Until(() => d.IsDisposed || !d.Visible, 2000));
                }
            }
            finally { GpuDialog.Bench = bench; GpuBench.Heat = heat; GpuDialog.Seconds = secs; }
        }

        // 97. The motion test.
        static void MotionChecks()
        {
            var gaps = Enumerable.Repeat(1 / 144.0, 100).ToList(); gaps.Add(0.5); int now, most; MotionTest.Rates(Screen.PrimaryScreen.DeviceName, out now, out most);
            Check("motion test: counts pictures per second, one hiccup doesn't count, and half the pictures move twice as far", Math.Abs(MotionTest.Rate(gaps) - 144) < 0.5 && Enumerable.Range(0, 400).All(i => MotionTest.At(i, 2, 7, 1920, 200) == MotionTest.At(i / 2 * 2, 1, 7, 1920, 200)) &&
                MotionTest.At(0, 1, 7, 1920, 200) == -200 && Enumerable.Range(0, 2000).All(i => MotionTest.At(i, 1, 7, 1920, 200) < 1920));
            Check("motion test: reads the screen's speed (" + now + " Hz, at most " + most + ")", now >= 0 && most >= now);
        }

        // 98. Who made a device, and the hourly look for new ones.
        static void MakerChecks()
        {
            Check("makers: the list is in the program and right for known ones", Makers.Of("B8:27:EB:01:02:03").StartsWith("Raspberry Pi") && Makers.Kind(Makers.Of("98-B6-E9-01-02-03")) == "Game console" && Makers.Of("24:0a:c4:00:00:00") == "Espressif");
            Check("makers: an address that's made up, broken or unknown has none", Makers.Of("B6:27:EB:01:02:03") == "" && Makers.Of(null) == "" && Makers.Of("12:34") == "" && Makers.Of("FC:FF:FF:00:00:00") == "" && Makers.Kind("") == "" && Makers.Kind("Samsung Electronics") == "");
            var scan = NetDevices.Scan; var teller = Watch.Teller; var reader = Watch.Reader; var turn = Watch.Switch; string file = Path.Combine(Util.AppDir, "devices.txt"); var told = new List<string>(); var turned = new List<bool>(); string fail = null; var devs = new List<NetDevice>(); Sev sev;
            Func<NetHome> home = () => { var h = new NetHome { Network = "AA:BB:CC:00:00:01" }; foreach (var d in devs) h.Devices.Add(new NetDevice { Mac = d.Mac, Ip = d.Ip, Name = d.Name, Kind = d.Kind }); return h; };
            try
            {
                if (File.Exists(file)) File.Delete(file); Settings.Set("watchTold", null); Settings.Set("watchNetwork", null); Settings.Set("watchDrives", null);
                NetDevices.Scan = (p, c) => home(); Watch.Teller = (t, x, page) => told.Add(page + ": " + x); Watch.Switch = on => { turned.Add(on); return fail; };
                devs.Add(new NetDevice { Mac = "AA:BB:CC:00:00:01", Ip = "192.168.7.1", Name = "Router" });
                bool ran = Watch.Run() == 0 && told.Count == 0;                                          // everything off: nothing is looked at
                string e1 = Watch.Set(true, true), e2 = Watch.Set(false, true), e3 = Watch.Set(true, false); bool still = Watch.Drives && !Watch.Network; string e4 = Watch.Set(false, false);
                Check("alerts: the task goes on with the first one and off with the last", ran && e1 == null && e2 == null && e3 == null && e4 == null && still && turned.SequenceEqual(new[] { true, false }));
                fail = "Zqxw says no"; string no = Watch.Set(false, true); Check("alerts: when Windows says no, it stays off", no == fail && !Watch.Drives && !Watch.Network); fail = null;
                Watch.Set(true, true); Watch.Run(); bool quiet = told.Count == 0 && NetDevices.Load().Count == 0;                 // a network that was never opened in the program
                NetDevices.Remember(home(), DateTime.Now); devs.Add(new NetDevice { Mac = "98:B6:E9:00:00:07", Ip = "192.168.7.9" }); Watch.Run(); Watch.Run();
                bool once = told.Count == 1 && told[0].StartsWith("network: ") && told[0].Contains("Nintendo");
                Check("alerts: a new device is told once, only in a network that's known here (" + string.Join(" | ", told) + ")", quiet && once);
                var seen = home(); NetDevices.Remember(seen, DateTime.Now); string v = NetDevices.Verdict(seen, out sev); var later = home(); NetDevices.Remember(later, DateTime.Now); Sev after; NetDevices.Verdict(later, out after);
                Check("alerts: it's still marked as new when the list is opened, and then no more", sev == Sev.Warn && seen.Devices.Single(d => d.Mac.EndsWith("07")).New && after == Sev.Good && later.Devices.All(d => !d.New));

                const long gb = 1L << 30; Func<string, long, long, bool, Watch.Room> room = (n, free, size, sys) => new Watch.Room { Name = n, Free = free * gb, Size = size * gb, System = sys };
                Check("alerts: which drives are almost full", Watch.Low(room("C:", 30, 500, true)) && !Watch.Low(room("C:", 60, 500, true)) && Watch.Low(room("C:", 9, 60, true)) && !Watch.Low(room("C:", 100, 2000, true)) && Watch.Low(room("D:", 4, 1000, false)) && !Watch.Low(room("D:", 30, 500, false)) && !Watch.Low(room("E:", 0, 16, false)));
                var saidOn = new Dictionary<string, string>(); var day = new DateTime(2026, 12, 1); var full = new List<Watch.Room> { room("C:", 5, 500, true), room("D:", 400, 500, false) };
                int a1 = Watch.Full(full, saidOn, day).Count, a2 = Watch.Full(full, saidOn, day.AddDays(3)).Count, a3 = Watch.Full(full, saidOn, day.AddDays(7)).Count; full[0].Free = 200 * gb; int a4 = Watch.Full(full, saidOn, day.AddDays(8)).Count; full[0].Free = gb; int a5 = Watch.Full(full, saidOn, day.AddDays(9)).Count;
                Check("alerts: a full drive is told once a week, and again when it fills up again", a1 == 1 && a2 == 0 && a3 == 1 && a4 == 0 && a5 == 1);
                told.Clear(); Watch.Reader = () => full; Watch.Set(false, true); Watch.Run(); Watch.Run(); Check("alerts: a full drive opens the Cleaner (" + string.Join(" | ", told) + ")", told.Count == 1 && told[0].StartsWith("cleaner: ") && told[0].Contains("C:"));
                string xml = Watch.Xml(@"C:\a & b\x.exe", "S-1-5-21-1", day); var doc = new System.Xml.XmlDocument(); doc.LoadXml(xml.Substring(xml.IndexOf('\n') + 1));
                Check("alerts: the task runs once an hour, without administrator", xml.Contains("PT1H") && xml.Contains("LeastPrivilege") && xml.Contains("--watch") && doc.InnerText.Contains(@"C:\a & b\x.exe"));
            }
            finally { NetDevices.Scan = scan; Watch.Teller = teller; Watch.Reader = reader; Watch.Switch = turn; Settings.Set("watchTold", null); Settings.Set("watchNetwork", null); Settings.Set("watchDrives", null); if (File.Exists(file)) File.Delete(file); }
        }

        // 99. Internet speed.
        static void WebSpeedChecks()
        {
            var seen = Enumerable.Range(1, 80).Select(i => new KeyValuePair<double, long>(i / 10.0, i <= 20 ? i * 100000L : 2000000 + (i - 20) * 1250000L)).ToList(); Sev sev;
            Check("internet speed: the slow start doesn't count", Math.Abs(WebSpeed.Rate(seen) - 100) < 0.5 && WebSpeed.Rate(seen.Take(2).ToList()) == 0);
            Func<double, double, double, double, string> means = (d, u, p, b) => { WebSpeed.Means(new WebMark { Down = d, Up = u, Ping = p, Busy = b }, out sev); return sev.ToString(); };
            Check("internet speed: what it's enough for", means(500, 50, 15, 20) == "Good" && means(12, 5, 20, 30) == "Info" && means(3, 1, 20, 30) == "Warn" && means(500, 50, 15, 300) == "Warn" && WebSpeed.Middle(new List<double> { 9, 1, 2 }) == 2 && WebSpeed.Middle(new List<double>()) == 0);
            var run = WebSpeed.Run; string file = Path.Combine(Util.AppDir, "webspeed.txt");
            try
            {
                if (File.Exists(file)) File.Delete(file); string err = null; bool wait = false;
                WebSpeed.Run = (m, say, stop) => { m.When = DateTime.Now; m.Ping = 12; say("down", 50); say("up", 20); m.Down = 321; m.Up = 45.6; m.Busy = 18; while (wait && !stop.IsCancellationRequested) Thread.Sleep(10); return err; };
                using (var d = new WebSpeedDialog())
                {
                    Off(d); Clicked(d, () => d.Go()); Finish(Task.Delay(30)); string down = d.Down, says = d.Answer; Clicked(d, () => d.Go()); int rows = d.List.Rows.Count, kept = WebSpeed.Load().Count;
                    err = "Zqxw"; Clicked(d, () => d.Go()); bool said = d.Answer.Contains("Zqxw") && WebSpeed.Load().Count == 2; err = null; wait = true; var t = d.Go(); Finish(Task.Delay(60)); Clicked(d, () => d.Go()); bool stopped = Until(() => t.IsCompleted, 2000) && d.Answer == L.T("Stopped.") && WebSpeed.Load().Count == 2;
                    Check("internet speed window: shows and keeps results, says what went wrong, and can be stopped (" + down + ")", down.StartsWith("321") && says.Length > 10 && rows == 1 && kept == 2 && said && stopped); d.Close();
                }
            }
            finally { WebSpeed.Run = run; if (File.Exists(file)) File.Delete(file); }
        }

        // 100. Ping to game servers.
        static void PingChecks()
        {
            var knock = GamePing.Knock; var find = GamePing.Find; Sev sev;
            try
            {
                int n = 0; GamePing.Find = r => r == "eu-west-3" ? null : IPAddress.Loopback; GamePing.Knock = (r, ip) => r == "us-west-2" && Interlocked.Increment(ref n) % 2 == 0 ? (double?)null : r == "us-east-1" ? 251 : 300;
                var l = new[] { "us-east-1", "us-west-2", "eu-west-3" }.Select(r => new PingPlace { City = r, Region = r }).ToList(); int told = 0; GamePing.Run(l, 4, () => Interlocked.Increment(ref told), CancellationToken.None);
                Check("game servers: measures, counts what gets lost, and a place without an address", told == 3 && GamePing.Typical(l[0]) == 251 && l[1].Lost == 2 && l[1].Times.Count == 2 && l[2].Times.Count == 0 && l[2].Done);
                Func<double[], int, string> good = (t, lost) => { GamePing.Good(new PingPlace { Times = t.ToList(), Lost = lost }, out sev); return sev.ToString(); };
                Check("game servers: near, fair, far and lossy", good(new double[] { 20, 21, 22 }, 0) == "Good" && good(new double[] { 100, 100, 100 }, 0) == "Info" && good(new double[] { 200, 200 }, 0) == "Warn" && good(new double[] { 20, 20 }, 1) == "Warn" && good(new double[0], 8) == "Info" && Math.Abs(GamePing.Jumps(new PingPlace { Times = new List<double> { 10, 30, 10 } }) - 20) < 0.01);
                GamePing.Knock = (r, ip) => r == "sa-east-1" ? 251 : 260;
                using (var d = new PingDialog(false)) { Off(d); var t = d.Go(); Until(() => t.IsCompleted, 8000); Finish(Task.Delay(40)); Check("game servers window: the closest place first (" + d.Answer + ")", t.IsCompleted && d.Answer.Contains("251") && d.List.Rows.Count == GamePing.Places.Length && ((PingPlace)d.List.Rows[0].Tag).Region == "sa-east-1"); d.Close(); }
            }
            finally { GamePing.Knock = knock; GamePing.Find = find; }
        }

        // 102. Game boost, with made-up apps: nothing real is closed or opened.
        static void BoostChecks()
        {
            var reader = Boost.Reader; var ask = Boost.AskClose; var kill = Boost.Kill; var opener = Boost.Opener; var front = Boost.Front; var fileOf = Boost.FileOf; var places = Boost.Places; int patience = Boost.Patience; string file = Path.Combine(Util.AppDir, "boost.txt");
            Func<string, string, bool, RunningApp> app = (name, path, window) => { var a = new RunningApp { Name = name, Path = path, HasWindow = window, Memory = 5 << 20 }; a.Pids.Add(name.GetHashCode()); return a; };
            var on = new List<RunningApp>(); var did = new List<string>(); int fg = 0; var files = new Dictionary<int, string>();
            try
            {
                bool harmless = Boost.AskClose(app("Zqxw", @"C:\Zqxw\none.exe", true)) == 0 && Boost.Kill(app("Zqxw", @"C:\Zqxw\none.exe", true)) == 1 && !Boost.Opener(new Boost.App { Name = "x", Path = Path.Combine(Util.W, "notepad.exe") });
                Check("game boost: without the real start of the program, nothing real is closed or opened", harmless);
                if (File.Exists(file)) File.Delete(file); Settings.Set("boostApps", null); Settings.Set("boostAuto", null); Settings.Set("boostLast", null); Boost.Forget(); Boost.LookAgain(); Boost.Patience = 0;
                Boost.Reader = () => on.ToList(); Boost.Opener = a => { did.Add("open " + a.Name); on.Add(app(a.Name, a.Path, false)); return a.Name != "Lost"; }; Boost.Front = () => fg; Boost.FileOf = p => { string f; return files.TryGetValue(p, out f) ? f : null; }; Boost.Places = () => new List<string> { @"D:\Games\Zqxw Quest\", @"C:\Other\play.exe" };
                Boost.AskClose = a => { did.Add("ask " + a.Name); if (a.Name == "Chat") a.HasWindow = false; if (a.Name == "Music") on.RemoveAll(x => x.Name == "Music"); return 1; }; Boost.Kill = a => { did.Add("end " + a.Name); on.RemoveAll(x => x.Name == a.Name); return 0; };
                Check("game boost: what may be chosen", Boost.Can(app("Chat", @"C:\Users\me\AppData\Local\Chat\app-1.2.3\Chat.exe", true)) && !Boost.Can(app("Steam", @"C:\Program Files (x86)\Steam\steam.exe", true)) && !Boost.Can(new RunningApp { Name = "x", Path = @"C:\x\x.exe", Kind = "Security" }) && !Boost.Can(new RunningApp { Name = "x", Path = null }) && !Boost.Can(new RunningApp { Name = "x", Path = @"C:\x\x.exe", Windows = true }));
                Check("game boost: an app that updated itself is still the same one", Boost.Same(@"C:\A\Chat\app-1.0.9\Chat.exe") == Boost.Same(@"c:\a\chat\app-1.0.10\chat.exe") && Boost.Same(@"C:\Program Files\WindowsApps\Music_1.2.3.0_x64__abc\m.exe") == Boost.Same(@"C:\Program Files\WindowsApps\Music_1.3.0.0_x64__abc\m.exe") && Boost.Same(@"C:\A\b.exe") != Boost.Same(@"C:\A\c.exe"));
                string chat = @"C:\A\Chat\app-1.0.9\Chat.exe", music = @"C:\A\Music\music.exe", work = @"C:\A\Work\work.exe", quest = @"D:\Games\Zqxw Quest\bin\quest.exe";
                on.AddRange(new[] { app("Chat", @"C:\A\Chat\app-1.0.10\Chat.exe", true), app("Music", music, true), app("Work", work, true), app("Free", @"C:\A\Free\free.exe", false) });
                Boost.Chosen = new[] { new[] { "Chat", chat }, new[] { "Music", music }, new[] { "Work", work } }.Select(x => new Boost.App { Name = x[0], Path = x[1] }).ToList(); files[7] = quest; files[8] = @"C:\A\Free\free.exe"; fg = 7;
                Boost.Tick(); Boost.Tick(); bool offStays = did.Count == 0; Boost.Auto = true; fg = 8; Boost.Tick(); Boost.Tick(); fg = 7; Boost.Tick(); bool notYet = did.Count == 0; Boost.Tick();
                string s1 = string.Join(",", did); did.Clear(); var written = Boost.Closed.Select(a => a.Name).ToList(); Boost.Tick(); fg = 8; Boost.Tick(); bool plays = did.Count == 0 && Boost.Active;
                Check("game boost: only when it's on and a game is in front twice; asks first, ends what only hides, and leaves what asks to save (" + s1 + ")", offStays && notYet && s1 == "ask Chat,ask Music,ask Work,end Chat" && written.SequenceEqual(new[] { "Chat", "Music" }) && on.Any(a => a.Name == "Work") && plays);
                files.Remove(7); Boost.Tick(); bool wait = did.Count == 0; Boost.Tick(); string s2 = string.Join(",", did); Boost.Tick(); Boost.Tick();
                Check("game boost: opens them again when the game is gone, once (" + s2 + ")", wait && s2 == "open Chat,open Music" && did.Count == 2 && !File.Exists(file) && !Boost.Active);
                did.Clear(); Boost.Begin(0); fg = 0; Boost.Tick(); Boost.Forget(); Boost.Tick(); Boost.Tick(); bool holds = did.All(d => !d.StartsWith("open")) && Boost.Active; did.Clear(); Boost.End(); string s3 = string.Join(",", did); files[7] = quest; did.Clear(); Boost.Begin(7); Boost.Forget(); Boost.Tick(); bool carries = did.All(d => !d.StartsWith("open")); did.Clear(); files.Remove(7); Boost.Tick(); Boost.Tick(); string s4 = string.Join(",", did);   // Forget: as if another copy of the program goes on
                Check("game boost: by hand it waits for the button, also in another copy; one closed for a game comes back when that ends (" + s3 + "; " + s4 + ")", holds && s3.StartsWith("open") && carries && s4.StartsWith("open"));
                did.Clear(); Boost.Begin(0); Boost.Forget(); File.SetLastWriteTime(file, DateTime.Now.AddYears(-1)); Boost.Tick(); Check("game boost: after a restart of the PC, nothing old is opened", did.All(d => !d.StartsWith("open")) && !File.Exists(file));
                using (var d = new BoostDialog())
                {
                    Boost.Auto = false; Off(d); Until(() => d.List.Rows.Count > 0, 3000); int rows = d.List.Rows.Count; var free = d.List.Rows.Cast<DataGridViewRow>().First(r => (string)r.Cells[1].Value == "Free"); free.Cells[0].Value = true; bool saved = Boost.Chosen.Any(a => a.Name == "Free");
                    did.Clear(); Clicked(d, () => d.Do(true)); bool shut = did.Any(x => x.StartsWith("ask")); did.Clear(); Clicked(d, () => d.Do(false)); Check("game boost window: ticks are saved, and both buttons work (" + d.Answer + ")", rows == 4 && saved && shut && did.Any(x => x == "open Free")); d.Close();
                }
            }
            finally { Boost.Reader = reader; Boost.AskClose = ask; Boost.Kill = kill; Boost.Opener = opener; Boost.Front = front; Boost.FileOf = fileOf; Boost.Places = places; Boost.Patience = patience; Boost.Forget(); Boost.LookAgain(); foreach (var k in new[] { "boostApps", "boostAuto", "boostLast" }) Settings.Set(k, null); if (File.Exists(file)) File.Delete(file); }
        }

        // 103. Pictures per second in the Mini view, from made-up events.
        static void FpsChecks()
        {
            Fps.Clear(); long t = 133000000000000000; for (int i = 0; i < 400; i++) { long at = t + i * 10000000L / 144; Fps.Take(5, Fps.Dxgi, 42, at); if (i % 2 == 0) Fps.Take(5, Fps.Kernel, 184, at); Fps.Take(5, Fps.Dxgi, 43, at); if (i % 3 == 0) Fps.Take(6, Fps.Kernel, 184, at); if (i % 4 == 0) Fps.Take(9, Guid.NewGuid(), 42, at); }
            long end = t + 400 * 10000000L / 144; var a = Fps.Of(5, end); var b = Fps.Of(6, end); var gone = Fps.Of(5, end + 50000000); Fps.Clear();
            Check("FPS: counts each program's own pictures, once, and forgets one that stopped (" + (a ?? 0).ToString("0.0") + ", " + (b ?? 0).ToString("0.0") + ")", a.HasValue && Math.Abs(a.Value - 144) < 1 && b.HasValue && Math.Abs(b.Value - 48) < 1 && gone == null && Fps.Of(9, end) == null && Fps.Of(5, end) == null && !Fps.On);
            using (var m = new LiveMini(() => { })) { m.Set(new LiveNow { Cpu = 10 }, true, true); bool without = !m.Says.Contains("FPS"); m.Set(new LiveNow { Cpu = 10, Fps = 143.6 }, true, true); Check("Mini view: shows FPS only when Windows gives them", without && m.Says.StartsWith("FPS 144")); }
        }

        // 101. Wi-Fi around me.
        static void WifiChecks()
        {
            int band; Func<double, string> ch = m => { int c = Wifi.ChannelOf(m, out band); return c + "@" + band; }; Sev sev;
            Check("Wi-Fi: channels from frequencies", ch(2412) == "1@2" && ch(2462) == "11@2" && ch(2484) == "14@2" && ch(5180) == "36@5" && ch(5745) == "149@5" && ch(5955) == "1@6" && ch(6135) == "37@6" && ch(900) == "0@0");
            Func<int, double, byte[], WifiNet> make = (phy, mhz, ie) => Wifi.Make(Encoding.UTF8.GetBytes("Zqxw"), "00-00-00-00-00-01", phy, -50, mhz, ie);
            var n40 = make(7, 2437, new byte[] { 0, 4, 90, 113, 120, 119, 61, 22, 6, 5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }); var ac80 = make(8, 5180, new byte[] { 61, 2, 36, 5, 192, 5, 1, 42, 0, 0, 0 }); var ac160 = make(8, 5180, new byte[] { 192, 5, 1, 42, 50, 0, 0 });
            var ax6 = make(10, 5975, new byte[] { 255, 12, 36, 0, 0, 2, 0, 0, 0, 5, 2, 7, 0, 0 });
            Check("Wi-Fi: the width a router announces", n40.Width == 40 && n40.Middle == 2447 && ac80.Width == 80 && ac80.Middle == 5210 && ac160.Width == 160 && ac160.Middle == 5250 && ax6.Width == 80 && ax6.Middle == 5985 && ax6.Kind == "Wi-Fi 6E" && make(11, 5180, new byte[0]).Kind == "Wi-Fi 7");
            var rnd = new Random(7); bool ok = true; for (int i = 0; i < 20000; i++) { var b = new byte[rnd.Next(40)]; rnd.NextBytes(b); if (b.Length > 2 && i % 2 == 0) { b[0] = (byte)(i % 6 == 0 ? 192 : i % 6 == 2 ? 61 : 255); b[1] = (byte)rnd.Next(b.Length); b[2] = 36; } try { var w = make(10, i % 3 == 0 ? 5955 : 5180, b); ok &= w.Width >= 20 && w.Width <= 160; } catch (Exception) { ok = false; } }
            Check("Wi-Fi: 20,000 broken announcements do no harm", ok);
            Func<int, int, int, bool, WifiNet> net = (c, b, pct, mine) => new WifiNet { Name = "n" + c, Id = Guid.NewGuid().ToString(), Channel = c, Band = b, Mhz = b == 2 ? 2407 + c * 5 : 5000 + c * 5, Middle = b == 2 ? 2407 + c * 5 : 5030 + c * 5, Width = b == 2 ? 20 : 80, Dbm = pct / 2 - 100, Mine = mine };
            var look = new WifiLook(); look.Nets.AddRange(new[] { net(6, 2, 80, true), net(6, 2, 90, false), net(6, 2, 90, false), net(1, 2, 80, false) }); string crowded = Wifi.Advice(look, out sev); bool c1 = sev == Sev.Warn && crowded.Contains("11");
            look.Nets.RemoveRange(1, 2); string fine = Wifi.Advice(look, out sev); bool c2 = sev == Sev.Good; look.Nets[0].Channel = 4; look.Nets[0].Middle = 2427; string odd = Wifi.Advice(look, out sev); bool c3 = sev == Sev.Warn && odd.Contains("4");
            look.Nets.Clear(); look.Nets.Add(net(36, 5, 30, true)); Wifi.Advice(look, out sev); bool c4 = sev == Sev.Warn; look.Nets[0].Mine = false; Wifi.Advice(look, out sev); bool c5 = sev == Sev.Info;
            Check("Wi-Fi: a crowded channel, a good one, one in between, a weak signal, and no Wi-Fi of its own", c1 && c2 && c3 && c4 && c5);
            Check("Wi-Fi: channels that aren't used by radar win when it's close", Wifi.Best(Wifi.Spots(new List<WifiNet>(), 5)).Channel == 36 && Wifi.Best(Wifi.Spots(new List<WifiNet> { net(36, 5, 90, false), net(36, 5, 90, false) }, 5)).Channel == 149);
            var reader = Wifi.Reader;
            try
            {
                var k = new WifiLook(); k.Nets.AddRange(new[] { net(6, 2, 80, true), net(1, 2, 40, false), net(149, 5, 60, false) }); Wifi.Reader = (f, s) => k;
                using (var d = new WifiDialog(false))
                {
                    Off(d); Clicked(d, () => d.Go(true)); int rows = d.List.Rows.Count; string first = d.List.Rows[0].Cells[1].FormattedValue.ToString(); var chart = Inner(d).OfType<WifiChart>().Single(); using (var b = new Bitmap(chart.Width, chart.Height)) chart.DrawToBitmap(b, new Rectangle(Point.Empty, b.Size));
                    k = new WifiLook { Problem = "Zqxw", Page = "ms-settings:x" }; Clicked(d, () => d.Go(true)); bool said = d.Answer == "Zqxw" && Inner(d).OfType<Button>().Single(b => b.Text == L.T("Open the Windows setting")).Visible;
                    Check("Wi-Fi window: the list and the picture, yours first (" + first + "), and the way to the setting when Windows says no", rows == 3 && first == "80%" && said); d.Close();
                }
            }
            finally { Wifi.Reader = reader; }
        }
    }
}
