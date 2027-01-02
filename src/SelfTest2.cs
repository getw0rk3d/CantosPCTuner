using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace PCTuner
{
    // The checks added with 2.0 (see TESTING.md).
    static partial class SelfTest
    {
        static void V20()
        {
            HeldChecks();
            ChangesChecks();
            IgnoredChecks();
            GamingChecks();
            GamesChecks();
            MenuChecks();
            NetChecks();
            WatchChecks();
            BackupChecks();
            FilterChecks();
            LiveChecks();
            DefenderChecks();
            SwitchChecks();
            SaveListChecks();
            TroubleChecks();
            SoundOutChecks();
            BrokenChecks();
            HeatChecks();
            NetUseChecks();
            TryOutChecks();
            MySetupChecks();
            SpeedChecks();
            StressChecks();
            StartWatchChecks();
            MyBackupChecks();
            KeyChecks();
            MoverChecks();
            NetDevicesChecks();
            MiniChecks();
            OffLaterChecks();
            ReadableChecks(); PadChecks(); CamChecks(); GpuChecks(); MotionChecks(); MakerChecks(); WebSpeedChecks(); PingChecks(); WifiChecks(); BoostChecks(); FpsChecks(); PhotoChecks(); VersionChecks(); SortChecks(); WipeChecks(); SellChecks(); CompareChecks(); TrayChecks(); StyleChecks(); WingetChecks();
            UpgradeChecks(); SmallScreenChecks();
        }

        // 76. Something not working?: the real scripts, with stand-ins for the service commands and scratch folders. No service is touched.
        const string FakeServices = @"
$svc=@{ AudioEndpointBuilder=@{S='Running';T='Automatic';D=@('Audiosrv','ZqxwSound','ZqxwIdle')}; Audiosrv=@{S='Running';T='Automatic';D=@()}; ZqxwSound=@{S='Running';T='Automatic';D=@()}; ZqxwIdle=@{S='Stopped';T='Manual';D=@()};
 Spooler=@{S='Running';T='Automatic';D=@()}; WSearch=@{S='Stopped';T='Disabled';D=@()}; bits=@{S='Stopped';T='Manual';D=@()}; wuauserv=@{S='Running';T='Manual';D=@()}; W32Time=@{S='Stopped';T='Manual';D=@()}; bthserv=@{S='Running';T='Manual';D=@()} }
function Get-Service { param($Name) $x=$svc[$Name]; if (-not $x) { throw ""Cannot find $Name"" }; New-Object PSObject -Property @{ Name=$Name; Status=$x.S; StartType=$x.T; DependentServices=@($x.D | ForEach-Object { New-Object PSObject -Property @{ Name=$_; Status=$svc[$_].S } }) } }
function Stop-Service { param($Name,[switch]$Force) ""LOG stop $Name""; $svc[$Name].S='Stopped'; foreach ($d in $svc[$Name].D) { $svc[$d].S='Stopped' } }
function Start-Service { param($Name) if ($svc[$Name].T -eq 'Disabled' -or $Name -eq $stuck) { throw ""$Name can't start"" }; ""LOG start $Name""; $svc[$Name].S='Running' }
function Set-Service { param($Name,$StartupType) ""LOG set $Name $StartupType""; $svc[$Name].T=$StartupType }
function FakeTime { $global:tries++; $global:LASTEXITCODE = $(if ($global:tries -ge $syncAt) { 0 } else { 1 }) }
$w32tm='FakeTime'; $Fast=$true; $global:tries=0; $syncAt=2; $stuck='';
";
        static void TroubleChecks()
        {
            string was = Troubles.Prelude, spool = Path.Combine(Util.AppDir, "spool"), sd = Path.Combine(Util.AppDir, "SoftwareDistribution");
            Func<string, string> quote = p => "'" + p.Replace("'", "''") + "'";
            int before = History.Load().Count;
            try
            {
                Troubles.Prelude = FakeServices;
                Func<string, string> calls = text => string.Join(", ", text.Split('\n').Where(l => l.StartsWith("LOG ")).Select(l => l.Trim().Substring(4)));
                var sound = new[] { "AudioEndpointBuilder", "Audiosrv" }; var auto = new[] { "Automatic", "Automatic" };
                string s1 = Troubles.Script(sound, auto, ""), s2 = Troubles.Script(sound, auto, "throw 'Zqxw broke'");
                Troubles.Prelude = FakeServices + "$stuck='Audiosrv';"; string s3 = Troubles.Script(sound, auto, "");
                Troubles.Prelude = FakeServices; string s4 = Troubles.Script(new[] { "WSearch" }, new[] { "Automatic" }, ""), s5 = Troubles.Script(new[] { "W32Time" }, new[] { "Manual" }, Troubles.ClockSync), s6 = Troubles.Script(new[] { "ZqxwNone" }, new[] { "Manual" }, "");
                var o = new[] { s1, s2, s3, s4, s5, s6 }.Select(s => System.Threading.Tasks.Task.Run(() => Util.PS(s, 60000).Out)).ToArray();
                System.Threading.Tasks.Task.WaitAll(o);
                var a = o.Select((x, i) => Troubles.Read(x.Result, i < 3 ? 2 : 1)).ToList();
                string order = calls(o[0].Result);
                Check("fixes: sound restarts in order, and what it took down comes back: " + order, a[0].Ok && order == "stop Audiosrv, stop AudioEndpointBuilder, start AudioEndpointBuilder, start Audiosrv, start ZqxwSound");
                Check("fixes: a step that fails in between still starts everything again", !a[1].Ok && a[1].Errors.Single() == "Zqxw broke" && a[1].NotRunning.Count == 0 && calls(o[1].Result).EndsWith("start AudioEndpointBuilder, start Audiosrv, start ZqxwSound"));
                var stuck = Troubles.Say(a[2], "good"); var missing = Troubles.Say(a[5], "good");
                Check("fixes: a service that doesn't come back is said, never \"fixed\"", a[2].NotRunning.SequenceEqual(new[] { "Audiosrv" }) && stuck.Sev == Sev.Bad && stuck.Text.Contains("Audiosrv") && missing.Sev != Sev.Good && Troubles.Say(Troubles.Read("", 1), "good").Sev == Sev.Warn);
                Check("fixes: a switched-off service is switched on first", a[3].Ok && a[3].TurnedOn.SequenceEqual(new[] { "WSearch" }) && calls(o[3].Result) == "set WSearch Automatic, start WSearch" && Troubles.Say(a[3], "good").Text.Contains(L.T("It was switched off; it's on again.")));
                Check("fixes: the clock is asked again when the first try fails", a[4].Ok && a[4].Values["sync"] == "0");
                // Printing: the waiting documents go, anything else in the folder stays.
                Directory.CreateDirectory(spool); foreach (var f in new[] { "00002.SPL", "00002.SHD", "00003.spl", "00003.shd", "keep.txt" }) File.WriteAllText(Path.Combine(spool, f), "x");
                Troubles.Prelude = FakeServices + "$dir=" + quote(spool) + ";"; var print = Troubles.Print();
                Check("fixes: printing: " + print.Text.Split('.')[0], print.Sev == Sev.Good && print.Text.Contains(Util.Plural(2, "document", "documents")) && Directory.GetFiles(spool).Select(Path.GetFileName).SequenceEqual(new[] { "keep.txt" }));
                // Windows Update: the two folders go, also with an old .bak in the way; the rest stays.
                foreach (var d in new[] { "DataStore", "Download", "Download.bak", "SIH" }) { Directory.CreateDirectory(Path.Combine(sd, d)); File.WriteAllText(Path.Combine(sd, d, "x.txt"), d); }
                Troubles.Prelude = FakeServices + "$sd=" + quote(sd) + ";"; var up = Troubles.UpdateNow();
                Check("fixes: Windows Update starts fresh, nothing else is touched", up.Sev == Sev.Good && Directory.GetDirectories(sd).Select(Path.GetFileName).SequenceEqual(new[] { "SIH" }));
                // A file held open: nothing is lost, and the services run again.
                Directory.CreateDirectory(Path.Combine(sd, "DataStore")); string held = Path.Combine(sd, "DataStore", "x.txt"); File.WriteAllText(held, "x");
                TroubleResult locked; using (File.Open(held, FileMode.Open, FileAccess.Read, FileShare.None)) locked = Troubles.UpdateNow();
                Check("fixes: Windows Update with a file in use says it didn't work and keeps the file", locked.Sev == Sev.Warn && File.Exists(held));
            }
            finally { Troubles.Prelude = was; try { Directory.Delete(spool, true); Directory.Delete(sd, true); } catch { } }
            var all = Troubles.All();
            Check("fixes: " + all.Count + " in the list, each with a way to run it, and testing wrote nothing in History", all.Count >= 9 && all.Select(x => x.Id).Distinct().Count() == all.Count && all.All(x => (x.Run == null) != (x.Dialog == null)) && History.Load().Count == before);
            using (var d = new TroublesDialog(false))
            {
                var row = d.List.Rows.Cast<System.Windows.Forms.DataGridViewRow>().First(r => ((Trouble)r.Tag).Id == "sound");
                var t = d.Fix(row); bool stopped = t.IsCompleted && !d.Working && d.Says.Contains(L.T("There's no sound"));
                Check("fixes: without administrator the ones that need it say so and don't start", stopped && (string)row.Cells[3].Value == "Needs administrator" && History.Load().Count == before);
            }
        }

        // The sound fix must leave the sound where it was: made-up devices that come back late, in another order, or not at all.
        static void SoundOutChecks()
        {
            Func<string, int, bool, Tuple<TroubleResult, string, int>> run = (first, late, back) =>
            {
                int tick = 0, sets = 0; var now = new[] { first, first, "head", "mic", "mic", "mic" };
                var d = new SoundOut { Name = id => "Zqxw " + id, Wait = ms => { tick++; if (tick == 3 && first == null) now[0] = now[1] = "monitor"; if (tick == late + 1) now[1] = "monitor"; } };
                d.Now = () => (string[])now.Clone(); d.Active = id => back && tick >= late; d.Set = (id, role) => { sets++; now[role] = id; return true; };
                var r = d.After(new[] { "head", "head", "head", "mic", "mic", null }, "Good.");
                return Tuple.Create(r, now[0] + "," + now[1], sets);
            };
            var same = run("head", 100, true); var moved = run("monitor", 4, true); var lost = run(null, 6, true); var gone = run("monitor", 0, false);
            Check("fixes: sound stays on the same device, also when that one comes back last", same.Item1.Sev == Sev.Good && same.Item3 == 0 && moved.Item1.Sev == Sev.Good && moved.Item2 == "head,head" && moved.Item3 == 3 && lost.Item2 == "head,head" && lost.Item1.Text == "Good. " + L.F("Sound goes to: {0}.", "Zqxw head"));
            Check("fixes: a device that doesn't come back is named: " + gone.Item1.Text, gone.Item1.Sev == Sev.Warn && gone.Item3 == 0 && gone.Item1.Text.Contains("Zqxw monitor") && gone.Item1.Text.Contains("Zqxw head"));
            var none = new SoundOut { Now = () => new string[6], Wait = ms => { } }.After(new string[6], "Good.");
            var real = SoundOut.Defaults();
            Check("fixes: no speakers at all is said; here sound goes to: " + (real[0] == null ? "nothing" : "a device with a name"), none.Sev == Sev.Warn && real.Length == 6 && (real[0] == null || SoundOut.FriendlyName(real[0]).Length > 1));
        }

        // 77. Broken shortcuts: only what's certainly gone, on made-up paths and with real shortcuts in a scratch folder; removed and put back.
        static void BrokenChecks()
        {
            var there = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"C:\Zqxw\here.exe", @"C:\Program Files\Zqxw\app.exe" };
            Func<string, bool> gone = t => Broken.Gone(t, r => r.StartsWith("C", StringComparison.OrdinalIgnoreCase), there.Contains, x => x == "zqxw-known.exe");
            string desk = "C:\\" + Broken.Desktops[0].Substring(3) + "\\";
            var yes = new[] { desk + "zqxw-unknown.exe", @"C:\Zqxw\zqxw-known.exe", @"C:\Zqxw\gone.exe", "\"c:\\Zqxw\\gone.exe\"", @"C:\Program Files (x86)\Zqxw\other.exe" };
            var no = new[] { null, "", desk + "zqxw-known.exe", @"C:\Zqxw\here.exe", @"C:\Program Files (x86)\Zqxw\app.exe", @"E:\usb\gone.exe", @"\\server\share\gone.exe", "http://zqxw.example/x", @"::{20D04FE0-3AEA-1069-A2D8-08002B30309D}", "gone.exe", @"C:\", Path.Combine(Util.W, @"Installer\{0}\icon.exe"), @"%ZQXW_NOT_SET%\x.exe" };
            Check("broken shortcuts: gone for certain, or not listed", yes.All(gone) && !no.Any(gone) && Broken.Findable("cmd.exe") && !Broken.Findable("zqxw-none.exe")
                && Broken.Inside(@"C:\Start Menu", @"C:\Start Menu\Programs\Zqxw\Sub\a.lnk") == "Zqxw › Sub" && Broken.Inside(@"C:\Start Menu\", @"C:\Start Menu\Programs\a.lnk") == "" && Broken.Inside(@"C:\Desk", @"C:\Desk\a.lnk") == "");
            string dir = Path.Combine(Util.AppDir, "links"), real = Path.Combine(dir, "real.txt"), dead = Path.Combine(dir, "Zqxw dead.lnk");
            Directory.CreateDirectory(Path.Combine(dir, "Sub")); File.WriteAllText(real, "x");
            Lnk.Make(dead, @"C:\Zqxw folder\gone.exe", null, null); Lnk.Make(Path.Combine(dir, "Sub", "Zqxw good.lnk"), real, null, null);
            var place = new List<Broken.Place> { new Broken.Place { Dir = dir, Name = "Desktop" } };
            var found = Broken.Find(place); bool one = found.Count == 1 && found[0].Path == dead && found[0].Target == @"C:\Zqxw folder\gone.exe";
            var failed = one ? Broken.Remove(found) : null; bool removed = one && failed.Count == 0 && !File.Exists(dead) && Broken.Find(place).Count == 0;
            var h = History.Load().First(); string err = removed ? History.Undo(h) : "not removed";
            Check("broken shortcuts: one of two is found, removed, and Undo puts it back", removed && err == null && File.Exists(dead) && Broken.Find(place).Count == 1 && File.Exists(Path.Combine(dir, "Sub", "Zqxw good.lnk")));
            try { Directory.Delete(dir, true); } catch { }
            var sw = System.Diagnostics.Stopwatch.StartNew(); int n = Broken.Find().Count;
            Check("broken shortcuts, real: " + n + " found in " + sw.ElapsedMilliseconds + " ms", sw.ElapsedMilliseconds < 20000);
        }

        // 78. A drive's temperature from made-up answers, then the real drives (reading only), and Live graphs' numbers as a file.
        static void HeatChecks()
        {
            Func<short, short[], byte[]> answer = (warn, t) => { var o = new byte[1024]; BitConverter.GetBytes(warn).CopyTo(o, 10); BitConverter.GetBytes((ushort)t.Length).CopyTo(o, 12); for (int i = 0; i < t.Length; i++) BitConverter.GetBytes(t[i]).CopyTo(o, 24 + i * 16 + 2); return o; };
            double w1, w2, w3; var a = DriveHeat.Hottest(answer(84, new short[] { 41, 55, short.MinValue }), out w1); var none = DriveHeat.Hottest(answer(short.MinValue, new[] { short.MinValue, (short)0 }), out w2);
            Check("drive temperature: the hottest sensor, \"not reported\" isn't a temperature", a == 55 && w1 == 84 && none == null && w2 == 0 && DriveHeat.Hottest(null, out w3) == null && DriveHeat.Hottest(answer(0, new short[0]), out w3) == null);
            var sw = System.Diagnostics.Stopwatch.StartNew(); var l = DriveHeat.Fast(); long find = sw.ElapsedMilliseconds; sw.Restart(); var now = l.Select(d => DriveHeat.Read(d.Number)).ToList();
            Check("drive temperature, real, " + find + " + " + sw.ElapsedMilliseconds + " ms: " + l.Count + " NVMe drives" + (now.Count > 0 ? ", " + string.Join(", ", now.Select(t => t.HasValue ? LiveDialog.Degrees(t.Value) : "none")) : ""), now.All(t => t > 0 && t < 110) && l.All(d => d.Name.Length > 0 && d.Warn >= 50));
            var disks = DiskHealth.Parse("Zqxw SSD\tS1\tSSD\tNVMe\t1000\tHealthy\t\t\t\t\t\t\t\t\t1\nZqxw old\tS2\tHDD\tSATA\t1000\tHealthy\t1\t30\t60\t5\t0\t0\t0\t0");
            Check("drive temperature: a reading without administrator isn't saved as a check", disks.Count == 2 && disks[0].Number == 1 && !disks[0].Counters && disks[1].Number == null && disks[1].Temp == 30);
            var at = new DateTime(2026, 12, 21, 18, 0, 0);
            var data = new List<LiveNow> { new LiveNow { At = at, Mem = 50 }, new LiveNow { At = at.AddSeconds(1), Cpu = 12.4, Mem = 50, Gpu = 97, GpuUsed = 9L << 30, Temp = 71.6, Disk = 5, Drive = "C:", DriveBytes = 1572864, Ssd = 44, Down = 1250000, Up = 5e5 } };
            Func<string, string[]> lines = s => s.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            var us = lines(LiveDialog.Table(data, new System.Globalization.CultureInfo("en-US", false), true, true, true)); var es = lines(LiveDialog.Table(data, new System.Globalization.CultureInfo("es-ES", false), false, false, false));
            Check("live graphs as a file: " + us[us.Length - 1], us.Length == 3 && us[1] == "2026-12-21 18:00:00,,50,,,,,,,,," && us[2] == "2026-12-21 18:00:01,12,50,97,9216,72,C:,5,1.5,44,1.25,0.5" && us[0].Split(',').Length == 12 && es[2] == "2026-12-21 18:00:01;12;50;C:;5;1,5;1,25;0,5");
            using (var d = new LiveDialog(data, "Zqxw 9000")) Check("live graphs: the SSD has its row", d.Visibles.Any(r => r.Head == L.T("SSD temperature") && r.Value == "44 °C") && d.Visibles.Count() == 7);
        }

        // Lets a window's own work finish: its answers come back through the message queue.
        static bool Finish(System.Threading.Tasks.Task t, int ms = 20000)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (!t.IsCompleted && sw.ElapsedMilliseconds < ms) { System.Windows.Forms.Application.DoEvents(); System.Threading.Thread.Sleep(5); }
            return t.Status == System.Threading.Tasks.TaskStatus.RanToCompletion;
        }

        // 79. Internet use: made-up entries like Windows gives them, then the real list (reading only; a PC without the numbers must say so).
        static void NetUseChecks()
        {
            var vol = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { @"\Device\HarddiskVolume4", "C:" }, { @"\Device\HarddiskVolume40", "D:" } };
            Func<string, string[]> about = f => f.EndsWith("zqxw.exe") && f.Contains(@"\app-2") ? new[] { "Zqxw Browser", "Zqxw Inc." } : f.EndsWith("svchost.exe") ? new[] { "Host Process for Windows Services", "Microsoft Corporation" } : f.EndsWith("update.exe") && f.Contains("one") ? new[] { "One Updater", "One" } : new[] { "", "" };
            Func<string, long, long, NetUse.Raw> raw = (id, d, u) => new NetUse.Raw { Id = id, Down = d, Up = u };
            const long MB = 1048576; const string V = @"\device\harddiskvolume4\";
            var l = NetUse.Programs(new List<NetUse.Raw> { raw(V + @"zqxw\app-2\zqxw.exe", 300 * MB, 20 * MB), raw(V + @"zqxw\app-1\zqxw.exe", 100 * MB, 0), raw("System", 50 * MB, 10 * MB), raw("", 5 * MB, 0), raw(@"System\IPv6 Control Message", 2 * MB, 0),
                raw("Zqxw.App_8wekyb3d8bbwe", 9 * MB, 0), raw(V + @"windows\system32\svchost.exe", 30 * MB, 0), raw(V + @"game\zqxwclient-win64-shipping_eac.exe", 200 * MB, 1 * MB), raw(V + @"one\update.exe", 4 * MB, 0), raw(V + @"two\update.exe", 3 * MB, 0), raw(@"\device\harddiskvolume9\gone.exe", 2 * MB, 0), raw(V + "tiny.exe", 900, 0) },
                vol, about, f => "The app " + f.Substring(0, 8));
            string got = string.Join(" | ", l.Select(x => x.Name + " " + (x.Down + x.Up) / MB));
            Check("internet use: programs by name, an old version counts with today's: " + got, got == "Zqxw Browser 420 | Zqxw 201 | " + L.T("Windows itself") + " 67 | " + L.T("Windows services (updates and more)") + " 30 | The app Zqxw.App 9 | One Updater 4 | Update 3 | Gone 2" && l[0].Path == @"C:\zqxw\app-2\zqxw.exe" && l[0].Company == "Zqxw Inc.");
            Check("internet use: a drive's own number, not one that starts the same", NetUse.FileOf(@"\device\harddiskvolume40\a\b.exe", vol) == @"D:\a\b.exe" && NetUse.FileOf("System", vol) == null && NetUse.FileOf("", vol) == null && NetUse.FileOf(@"\device\harddiskvolume5\a.exe", vol) == null
                && NetUse.Plain("fortniteclient-win64-shipping_eac_eos") == "Fortnite" && NetUse.Plain("discord") == "Discord" && NetUse.Plain("client") == "Client" && NetUse.Plain("OneDrive") == "OneDrive");
            var gb = new List<NetUse.Raw> { raw("System", 2L << 30, 0) };
            Check("internet use: a count that's too low is said, a right one isn't", NetUse.Gap(gb, 5L << 30) != null && NetUse.Gap(gb, 5L << 30).Contains((2.5).ToString("0.#", L.Culture)) && NetUse.Gap(gb, (long)(2.1 * (1L << 30))) == null && NetUse.Gap(gb, 1000) == null && NetUse.Gap(new List<NetUse.Raw>(), 5L << 30) == null);
            Check("internet use: the summary: " + NetUse.Sum(l), NetUse.Sum(l).Contains("Zqxw Browser (57%)") && NetUse.Sum(new List<NetUser>()) == L.T("Nothing used the internet in that time.") && NetUse.Share(l.Last(), 1000 * MB) == "<1" && NetUse.Share(l[0], 0) == "0");
            using (var d = new NetUseDialog(l))
            {
                var h = d.Handle; bool ok = Clicked(d, () => d.Reload()) && d.List.Rows.Count == l.Count && d.Says == NetUse.Sum(l);
                d.List.Sort(d.List.Columns[3], System.ComponentModel.ListSortDirection.Descending); string top = (string)d.List.Rows[0].Cells[0].Value;
                ok = ok && Clicked(d, () => d.Reload()) && (string)d.List.Rows[0].Cells[0].Value == top && d.List.SortedColumn.Index == 3;
                Check("internet use: the window lists them and keeps the order you picked", ok && top == "Zqxw Browser");
            }
            string real; bool fine; var sw = System.Diagnostics.Stopwatch.StartNew();
            try { var r = NetUse.For(TimeSpan.FromHours(24)); real = r.Count + " programs in " + sw.ElapsedMilliseconds + " ms"; fine = r.All(x => x.Name.Length > 0 && x.Down >= 0 && x.Up >= 0) && r.SequenceEqual(r.OrderByDescending(x => x.Total)); }
            catch (Exception ex) { real = "Windows gives no numbers here (" + ex.GetBaseException().GetType().Name + ")"; fine = true; }
            Check("internet use, real: " + real, fine && sw.ElapsedMilliseconds < 45000);
        }

        // 80. The screen, sound and mic test: the sounds and verdicts on made-up samples. Nothing is played or recorded.
        // The speed test: its work, its results, and what they're called. Speeds themselves aren't judged: other PCs differ.
        static void SpeedChecks()
        {
            var table = new uint[Speed.Numbers]; ulong a = Speed.Work(7, table), b = Speed.Work(7, table), other = Speed.Work(8, table);
            Check("speed test: the same work gives the same answer, the one it's known for", a == b && a == Speed.Right && other != a);
            string root = Path.GetPathRoot(Path.GetTempPath()); var m = new SpeedMark { When = new DateTime(2026, 12, 21, 10, 0, 0), One = 1000, All = 1000.4, Memory = 17.5, Drive = "C:", Kind = "NVMe SSD" };
            var said = new List<string>(); string file = Speed.FileOn(root);
            Speed.Drive(root, m, said.Add, System.Threading.CancellationToken.None, 24 << 20);
            Check("speed test: the drive is written, read and read in small pieces, and the file is gone", m.Write > 0 && m.Read > 0 && m.Small > 0 && said.Count == 3 && !File.Exists(file) && Path.GetDirectoryName(file).Length > 3);
            var stopped = new System.Threading.CancellationTokenSource(); stopped.Cancel(); bool threw = false;
            try { Speed.Drive(root, new SpeedMark(), s => { }, stopped.Token, 24 << 20); } catch (OperationCanceledException) { threw = true; }
            Check("speed test: stopping half-way leaves no file", threw && !File.Exists(file));
            m.Read = 3200; m.Write = 2500; m.Small = 12500;
            var back = Speed.Parse(Speed.Line(m));
            Check("speed test: a result survives being saved, and damaged lines are skipped", Speed.Line(back) == Speed.Line(m) && back.When == m.When && back.All == 1000.4 && Speed.Parse("") == null && Speed.Parse("x\t1\t2") == null && Speed.Parse(Speed.Line(new SpeedMark { When = m.When })).One == null);
            // Compared with the best earlier one that's like it: the same drive, and plugged in with plugged in.
            var old = new List<SpeedMark> { new SpeedMark { When = m.When.AddDays(-9), One = 1300, All = 1010, Read = 3300, Drive = "C:", Kind = "NVMe SSD" }, new SpeedMark { When = m.When.AddDays(-5), One = 1200, Read = 9000, Drive = "D:", Kind = "NVMe SSD" }, new SpeedMark { When = m.When.AddDays(-2), One = 5000, Battery = true, Drive = "C:" } };
            var rows = Speed.Rows(m, old);
            Check("speed test: slower than before is noticed, a small difference isn't: " + rows[0].Means, rows[0].Sev == Sev.Warn && rows[0].Means.Contains("23%") && rows[1].Sev == Sev.Good && rows[3].Sev == Sev.Good && rows[3].Best.Contains("(") && rows[4].Best == "—" && rows.Count == 6);
            Func<string, double, double, double, string> means = (kind, r, w, s) => string.Join(",", Speed.Rows(new SpeedMark { When = m.When, Kind = kind, Drive = "E:", Read = r, Write = w, Small = s }, old).Skip(3).Select(x => x.Sev.ToString()));
            Check("speed test: each kind of drive is judged by its own measure", means("NVMe SSD", 500, 2000, 9000) == "Warn,Good,Good" && means("SSD", 500, 450, 9000) == "Good,Good,Good" && means("Hard disk", 150, 140, 90) == "Good,Good,Info" && means("Hard disk", 30, 20, 90) == "Warn,Warn,Info" && means("USB drive", 38, 20, 900) == "Info,Info,Info" && means("", 5, 5, 5) == "Info,Info,Info");
            Check("drives: the kind comes from how it's connected and whether it has a moving head", DriveHeat.Kind(17, null) == "NVMe SSD" && DriveHeat.Kind(11, new byte[] { 0, 0, 0, 0, 0, 0, 0, 0, 1 }) == "Hard disk" && DriveHeat.Kind(11, new byte[9]) == "SSD" && DriveHeat.Kind(7, null) == "USB drive" && DriveHeat.Kind(14, new byte[9]) == "" && DriveHeat.Kind(11, null) == "" && DriveHeat.NumberOf(root) >= -1 && DriveHeat.KindOf("?:\\") == "");
            // The window, with made-up measurements.
            var was = SpeedDialog.Tester; var results = Speed.Load();
            try
            {
                SpeedDialog.Tester = (r, x, say, c) => { say("Zqxw"); x.When = DateTime.Now; x.One = 777; x.Drive = "C:"; x.Kind = "SSD"; x.Read = 555; x.Others = 31; return null; };
                using (var d = new SpeedDialog(new List<string> { "C:\\" }, new DateTime(2026, 12, 3, 14, 5, 0)))
                {
                    var h = d.Handle; bool warned = d.VerdictNow.Contains(new DateTime(2026, 12, 3).ToString("MMM", L.Culture).TrimEnd('.').Substring(0, 2)) || d.VerdictNow.Contains(new DateTime(2026, 12, 3, 14, 5, 0).ToString("g", L.Culture));
                    Clicked(d, () => d.Test());
                    Check("speed test window: shows, keeps and copies the result, and tells of a PC that went off", warned && d.Cells.Contains("777") && d.Cells.Contains("555 MB/s") && d.SaysNow.Contains("31%") && Speed.OthersOf(36.25, 16) == 30 && Speed.OthersOf(5, 16) == 0 && d.AsText().Contains("777") && Speed.Load().Count == results.Count + 1 && Speed.Load().Last().One == 777);
                    SpeedDialog.Tester = (r, x, say, c) => { c.WaitHandle.WaitOne(5000); c.ThrowIfCancellationRequested(); return null; };
                    var t = d.Test(); var second = d.Test(); Finish(t);
                    Check("speed test window: Stop stops it and keeps the earlier result", d.Cells.Contains("777") && Speed.Load().Count == results.Count + 1);
                }
            }
            finally { SpeedDialog.Tester = was; }
        }

        static void StressChecks()
        {
            DateTime at = new DateTime(2026, 12, 21);
            Func<int, Func<int, double?>, List<LiveNow>> look = (secs, ghz) => Enumerable.Range(0, secs).Select(i => new LiveNow { At = at.AddSeconds(i), Ghz = ghz(i), Watts = 100 + i % 7 }).ToList();
            Func<int, Func<int, double?>, StressRun.Verdict> judge = (secs, ghz) => StressRun.Judge(look(secs, ghz), 3.8, 0, 0, secs, false);
            var holds = judge(300, i => 4.7); var sprint = judge(300, i => i < 40 ? 4.9 : 4.2); var hot = judge(300, i => i < 60 ? 4.7 : 2.4); var unknown = judge(300, i => null); var brief = judge(20, i => 4.7);
            Check("stress test: keeping its speed passes, with the power: " + holds.Text, holds.Sev == Sev.Good && holds.Text.Contains(StressRun.Ghz(4.7)) && holds.Text.Contains("106\u00A0W"));
            Check("stress test: a sprint at first is normal, dropping below the normal speed isn't", sprint.Sev == Sev.Good && sprint.Text.Contains(StressRun.Ghz(4.9)) && sprint.Text.Contains(StressRun.Ghz(4.2)) && hot.Sev == Sev.Warn && hot.Text.Contains(StressRun.Ghz(2.4)) && StressRun.Judge(look(300, i => 1.9), 3.8, 0, 0, 300, true).Text != StressRun.Judge(look(300, i => 1.9), 3.8, 0, 0, 300, false).Text);
            Check("stress test: too short says nothing, an unknown speed is said, and one short dip doesn't count", brief.Sev == Sev.Info && unknown.Sev == Sev.Good && unknown.Text != holds.Text && judge(300, i => i % 60 == 0 ? 1.0 : 4.7).Sev == Sev.Good);
            Check("stress test: a wrong answer fails, whatever the speed", StressRun.Judge(look(300, i => 4.7), 3.8, 2, 0, 300, false).Sev == Sev.Bad && StressRun.Judge(look(5, i => 4.7), 3.8, 0, 1, 5, false).Sev == Sev.Bad);
            // The real work for a moment: no mistakes, and a planted one is found.
            var run = new StressRun(); run.Start(2, 4 << 20); System.Threading.Thread.Sleep(700); run.Stop();
            int n = 0; var bad = new StressRun(); bad.Start(2, 0, v => System.Threading.Interlocked.Increment(ref n) == 5 ? v ^ 1 : v); System.Threading.Thread.Sleep(300); bad.Stop();
            Check("stress test: a healthy run makes no mistakes, a planted one is found", run.Pieces > 80 && run.Wrong == 0 && run.WrongMemory == 0 && bad.Wrong == 1 && StressRun.MemoryToUse() <= 2L << 30);
            Check("stress test: only a restart right after the last sign of life counts as switching off", StressRun.WentOff(at, at.AddMinutes(1)) && !StressRun.WentOff(at, at.AddHours(3)) && !StressRun.WentOff(at, at.AddDays(-1)));
            StressRun.Alive(); var alive = StressRun.SwitchedOff(); StressRun.Ended();
            Check("stress test: an app that was closed isn't a PC that went off", alive == null && StressRun.SwitchedOff() == null);
            Check("live: the processor chip's power is read from its own meter only", LiveMeter.Chip(new Dictionary<string, double> { { "_Total", 60000 }, { "RAPL_Package0_PKG", 32800 }, { "RAPL_Package0_PP0", 26000 }, { "RAPL_Package1_PKG", 1200 } }) == 34 && LiveMeter.Chip(new Dictionary<string, double> { { "_Total", 5 } }) == null);
            var secs2 = SpeedDialog.Seconds;
            try
            {
                SpeedDialog.Seconds = x => 2;
                using (var d = new SpeedDialog(new List<string>(), null)) { var h = d.Handle; Clicked(d, () => d.Stress()); Check("stress test window: runs, ends by itself and says how it went", d.VerdictNow.Length > 20 && !d.LeftNow.Contains("0:0") && StressRun.SwitchedOff() == null); }
            }
            finally { SpeedDialog.Seconds = secs2; }
        }

        // New start-up apps, with made-up lists. The scheduled task is only checked by Windows, never made.
        static void StartWatchChecks()
        {
            Func<string, bool, string, StartupItem> item = (name, on, kind) => new StartupItem { Name = name, Enabled = on, Kind = kind, Where = "Your account", TaskPath = kind == "Task" ? "\\" + name : null };
            string file = Path.Combine(Util.AppDir, "startup-known.txt"); byte[] kept = File.Exists(file) ? File.ReadAllBytes(file) : null; string news = Settings.Get("startupNews");
            var reader = StartWatch.Reader; var teller = StartWatch.Teller;
            try
            {
                if (kept != null) File.Delete(file);
                Settings.Set("startupNews", null);
                var told = new List<string>(); StartWatch.Teller = (a, b) => told.Add(b);
                var now = new List<StartupItem> { item("Zqxw Chat", true, "Run"), item("Zqxw Old", false, "Run"), item("ZqxwUpdate140.0.7272.0", true, "Task") };
                StartWatch.Reader = () => now;
                Check("start-up watch: the first look only remembers", StartWatch.Run() == 0 && told.Count == 0 && StartWatch.Load().Count == 3 && StartWatch.Pending() == null);
                now = new List<StartupItem> { item("Zqxw Chat", true, "Run"), item("Zqxw Old", false, "Run"), item("ZqxwUpdate141.0.1.9", true, "Task"), item("Cantos PC Tuner weekly maintenance", true, "Task"), item("Zqxw Quiet", false, "Run") };
                StartWatch.Run();
                Check("start-up watch: an update, our own task or something that's off isn't news", told.Count == 0);
                now.Add(item("Zqxw New", true, "Run")); now[1].Enabled = true;
                StartWatch.Run(); StartWatch.Run();
                Check("start-up watch: a new one and one that's back on are told once: " + string.Join(" | ", told), told.Count == 1 && told[0].Contains("Zqxw New") && told[0].Contains("Zqxw Old") && !told[0].Contains("Zqxw Chat") && StartWatch.Pending() != null);
                var page = StartWatch.Take(now);
                Check("start-up watch: the page still shows them, once", page.Count == 2 && page.Single(n => n.Back).Name == "Zqxw Old" && StartWatch.Take(now).Count == 0 && StartWatch.Pending() == null);
                // Turned on or put back by the user: no news. Deleted by the user and back again: news.
                now[4].Enabled = true; StartWatch.Changed(now[4]); int none = StartWatch.Take(now).Count;
                StartWatch.Deleted(now[0]); int again = StartWatch.Take(now).Count; StartWatch.Deleted(now[0]); StartWatch.PutBack("Zqxw Chat"); int undone = StartWatch.Take(now).Count;
                StartWatch.Deleted(now[1]); StartWatch.Changed(new StartupItem { Kind = "Run", Name = "Zqxw Old", Enabled = true }); int toggled = StartWatch.Take(now).Count;
                Check("start-up watch: what the user does here is no news, an app that comes back by itself is", none == 0 && again == 1 && undone == 0 && toggled == 0);
                now = new List<StartupItem>(); int empty = StartWatch.Run();
                Check("start-up watch: a list that can't be read forgets nothing", empty == 1 && StartWatch.Load().Count >= 5);
                string sid = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value, why = Later.Validate(StartWatch.TaskName + " selftest", StartWatch.Xml(@"C:\Zqxw & Co\CantosPCTuner.exe", sid));
                Check("start-up watch: Windows accepts its scheduled task" + (why == null ? "" : ": " + why), why == null || !Util.IsAdmin && why.IndexOf("0x80070005", StringComparison.OrdinalIgnoreCase) >= 0);
            }
            finally
            {
                StartWatch.Reader = reader; StartWatch.Teller = teller; Settings.Set("startupNews", news);
                if (kept != null) File.WriteAllBytes(file, kept); else if (File.Exists(file)) File.Delete(file);
            }
        }

        static void TryOutChecks()
        {
            var left = Tone.Chime(true, false); var right = Tone.Chime(false, true); var both = Tone.Chime(true, true);
            Func<short[], int, int> peak = (s, side) => s.Where((v, i) => i % 2 == side).Max(v => Math.Abs((int)v));
            Check("sound test: left is only left, right only right, and never loud", peak(left, 0) > 3000 && peak(left, 1) == 0 && peak(right, 0) == 0 && peak(right, 1) > 3000 && peak(both, 0) == peak(both, 1) && peak(both, 0) < 5000 && left[0] == 0 && Math.Abs((int)left[left.Length - 2]) < 50);
            var wav = Tone.Wav(both, 2); Func<int, int> at = i => BitConverter.ToInt32(wav, i);
            Check("sound test: the sound is a proper WAV file", Encoding.ASCII.GetString(wav, 0, 4) == "RIFF" && at(4) == wav.Length - 8 && at(24) == Tone.Rate && at(28) == Tone.Rate * 4 && BitConverter.ToInt16(wav, 22) == 2 && at(40) == both.Length * 2 && wav.Length == 44 + both.Length * 2);
            Func<double, short[]> voice = v => Enumerable.Range(0, Tone.Rate * 3).Select(i => (short)Math.Max(-32768, Math.Min(32767, Math.Sin(i / 20.0) * v * 32768))).ToArray();
            var click = new short[Tone.Rate * 3]; click[100] = 30000;
            Check("mic test: silence, hardly anything, good and too loud are told apart", Mic.Judge(new short[Tone.Rate * 3]).Sev == Sev.Bad && Mic.Judge(click).Sev == Sev.Bad && Mic.Judge(voice(0.0002)).Sev == Sev.Bad && Mic.Judge(voice(0.005)).Sev == Sev.Warn && Mic.Judge(voice(0.2)).Sev == Sev.Good && Mic.Judge(voice(1.6)).Sev == Sev.Warn
                && Mic.Judge(voice(0.005)).Text != Mic.Judge(voice(1.6)).Text && Mic.Peak(new short[] { short.MinValue }) == 1 && LevelBar.Part(0) == 0 && LevelBar.Part(1) == 1 && LevelBar.Part(0.03) > 0.3 && LevelBar.Part(0.03) < 0.6);
            Check("sound test: the device's whole name", Mic.Whole("Speakers (Zqxw Wireless Headset", new[] { "Zqxw", "Speakers (Zqxw Wireless Headset 9000)" }) == "Speakers (Zqxw Wireless Headset 9000)" && Mic.Whole("Speakers (Zqxw)", new[] { "Speakers (Zqxw) 2" }) == "Speakers (Zqxw)" && Mic.Whole("Speakers (Zqxw Wireless Headset", new string[0]).EndsWith("…"));
            using (var s = new ScreenTest(new System.Drawing.Rectangle(-30000, -30000, 320, 200)))
            {
                bool closed = false; s.FormClosed += (o, e) => closed = true; var h = s.Handle;
                for (int i = 0; i < ScreenTest.Steps.Length; i++)
                    using (var b = new System.Drawing.Bitmap(320, 200)) { s.DrawToBitmap(b, new System.Drawing.Rectangle(0, 0, 320, 200)); if (i == 2 && b.GetPixel(5, 5).ToArgb() != System.Drawing.Color.Red.ToArgb()) closed = true; if (i < ScreenTest.Steps.Length - 1) s.Go(1); }
                bool last = s.Step == ScreenTest.Steps.Length - 1 && !closed; s.Go(-1); bool back = s.Step == ScreenTest.Steps.Length - 2;
                for (int i = 0; i < 20; i++) s.Go(-1);
                Check("screen test: every picture draws, back stops at the first", last && back && s.Step == 0);
            }
            var play = TryOutDialog.Player; var rec = TryOutDialog.Recorder; var played = new List<byte[]>();
            try
            {
                TryOutDialog.Player = w => { played.Add(w); return null; };
                TryOutDialog.Recorder = (s, level, c) => { level(0.4); return Tuple.Create(voice(0.2), (string)null); };
                using (var d = new TryOutDialog("Zqxw speakers", "Zqxw mic"))
                {
                    var h = d.Handle; bool a = Clicked(d, () => d.Speak("Left")) && d.SoundSays.Length > 0 && !d.CanPlay;
                    bool b = Clicked(d, () => d.Listen()) && d.MicSays == Mic.Judge(voice(0.2)).Text; TryOutDialog.Player = w => "Zqxw broke"; bool c = Clicked(d, () => d.Back()) && d.MicSays.Contains("Zqxw broke");
                    Check("sound and mic test: the window plays left, records, and says when Windows can't play it", a && b && c && played.Count == 1 && played[0].Length == wav.Length);
                    TryOutDialog.Recorder = (s, level, k) => Tuple.Create((short[])null, "Zqxw busy");
                    Check("mic test: why it couldn't record is said, and there's nothing to play back", Clicked(d, () => d.Listen()) && d.MicSays == "Zqxw busy" && !d.CanPlay);
                }
            }
            finally { TryOutDialog.Player = play; TryOutDialog.Recorder = rec; }
            if (!Mic.Any) { string err; Check("mic test, no microphone here: " + (Mic.Record(1, null, System.Threading.CancellationToken.None, out err) == null ? err : "recorded?"), !string.IsNullOrEmpty(err)); }
        }

        // 81. Copy my setup: what a file holds, what it can't change, and the way back. The switches are stand-ins: no Windows setting changes.
        static void MySetupChecks()
        {
            var keys = new[] { "theme", "simple", "searchEngine", "cleanerChoices", "tuneUpSteps", "weeklyApps", "details", "rememberChoices", "language", "keptApps" }; var was = keys.ToDictionary(k => k, k => Settings.Get(k));
            try
            {
                foreach (var k in keys) Settings.Set(k, null);
                Settings.Set("theme", "dark"); Settings.Set("searchEngine", "bing"); Settings.Set("cleanerChoices", "Windows|Recycle Bin=1\nWindows|Thumbnail cache=1\nBrowsers|Zqxw: caché=0"); Settings.Set("weeklyNeeds", "Zqxw private");
                var state = Tweaks.All.Where(t => !t.Hidden).ToDictionary(t => t.Id, t => (bool?)(t.Id.Length % 2 == 0)); state["hags"] = null;
                string json = MySetup.Write(t => state[t.Id], new DateTime(2026, 12, 21));
                var f = MySetup.Parse(json); int same;
                Check("copy my setup: the file has switches and choices, never the Recycle Bin or anything private", f.Made == "2026-12-21" && f.Switches.Count == state.Count - 1 && !f.Switches.ContainsKey("hags") && !f.Switches.ContainsKey("trim") && f.Settings["theme"] == "dark" && json.Contains("Thumbnail") && json.Contains("Zqxw — cache=0")
                    && !json.Contains("Recycle") && !json.Contains("private") && !json.Contains(Environment.UserName + "\\") && !json.Contains(Environment.MachineName));
                Check("copy my setup: nothing to change on the PC it came from", MySetup.Plan(f, t => state[t.Id], true, out same).Count == 0 && same == f.Switches.Count + f.Settings.Count);
                // Someone else's file: unknown settings, wrong values and hidden switches are left out.
                var bad = MySetup.Parse("{\"CantosPCTunerSetup\":1,\"settings\":{\"theme\":\"pink\",\"welcomeShown\":\"0\",\"lastVersion\":\"1\",\"weeklyApps\":\"yes\",\"simple\":1,\"details\":\"0\",\"cleanerChoices\":\"Windows|Recycle Bin=1\\nWindows|Previous Windows installation=1\\nWindows|Crash dumps=0\",\"tuneUpSteps\":\"clean=1; del *\"},\"switches\":{\"trim\":false,\"zqxw-new\":true,\"Zqxw bad name\":true,\"tips\":\"yes\",\"widgets\":true}}");
                Check("copy my setup: a file can only carry known settings with sensible values", string.Join(",", bad.Settings.Keys.OrderBy(x => x)) == "cleanerChoices,details" && bad.Settings["cleanerChoices"] == "Windows|Crash dumps=0" && string.Join(",", bad.Switches.Keys.OrderBy(x => x)) == "widgets,zqxw-new");
                Func<string, bool> refused = t => { try { MySetup.Parse(t); return false; } catch (FormatException) { return true; } };
                Check("copy my setup: other files are refused", new[] { "", "Zqxw", "[]", "null", "{}", "{\"CantosPCTunerSetup\":2}", "{\"CantosPCTunerSetup\":\"1\"}" }.All(refused) && !refused("{\"CantosPCTunerSetup\":1}"));
                Check("copy my setup: a browser's cache keeps its tick in both languages", MySetup.Local("Browsers|Zqxw — cache=0\nBrowsers|Firefox — cache=1", true) == "Browsers|Zqxw: caché=0\nBrowsers|Firefox — cache=1" && MySetup.Neutral(MySetup.Local("Browsers|Zqxw — cache=0", true)) == "Browsers|Zqxw — cache=0" && MySetup.Local("Browsers|Zqxw: caché=1", false) == "Browsers|Zqxw — cache=1");
                // A PC that's different: the plan, without and with administrator.
                Settings.Set("theme", null); Settings.Set("searchEngine", null); Settings.Set("cleanerChoices", "Windows|Recycle Bin=1\nWindows|Crash dumps=0");
                var other = state.ToDictionary(kv => kv.Key, kv => kv.Value.HasValue ? !kv.Value : null); other["widgets"] = null; f.Switches["widgets"] = true; f.Switches["recall"] = true; other["recall"] = false; f.Switches["hibernate"] = true; other["hibernate"] = false;
                var user = MySetup.Plan(f, t => other[t.Id], false, out same); var admin = MySetup.Plan(f, t => other[t.Id], true, out same);
                bool recall = Tweaks.Get("recall") != null;   // Windows 11 24H2 and newer have it; on an older one it has to say "Not on this PC"
                Func<List<MySetup.Change>, string, MySetup.Change> pick = (p, id) => p.First(c => c.Switch != null && c.Switch.Id == id);
                Check("copy my setup: " + admin.Count + " differences; what needs administrator, isn't here or can't be undone isn't ticked", user.Where(c => c.Switch != null && c.Switch.Admin).All(c => c.Blocked && !c.Tick) && (recall ? !pick(admin, "recall").Tick && !pick(admin, "recall").Blocked : !admin.Any(c => c.Switch != null && c.Switch.Id == "recall")) && !pick(admin, "hibernate").Tick
                    && pick(admin, "tips").Tick && admin.Count(c => c.Blocked && c.Note == "Not on this PC") == (recall ? 1 : 2) && admin.Count(c => c.Kind == "This program") == 3);
                var ticks = admin.First(c => c.Keys != null && c.Keys[0] == "cleanerChoices");
                Check("copy my setup: which ticks change is said: " + ticks.Note, ticks.Note.Contains(L.T("Thumbnail cache")) && ticks.Note.Contains("Zqxw") && !ticks.Note.Contains(L.T("Recycle Bin")));
                int before = History.Load().Count; var set = new List<string>();
                var failed = MySetup.Apply(f, admin.Where(c => c.Tick).ToList(), (t, on) => { set.Add(t.Id + on); return t.Id == "tips" ? "Zqxw broke" : null; });
                var h = History.Load().First();
                bool done = failed.Count == 1 && failed[0].EndsWith("Zqxw broke") && set.Count == admin.Count(c => c.Tick && c.Switch != null) && Settings.ThemeMode == "dark" && Settings.SearchEngine == "bing" && Settings.Get("cleanerChoices").Contains("Thumbnail cache=1") && Settings.Get("cleanerChoices").Contains("Windows|Recycle Bin=1") && History.Load().Count == before + 1;
                string err = History.Undo(h);
                Check("copy my setup: loaded, a failed switch is named, and Undo puts every setting back", done && err == null && Settings.Get("theme") == null && Settings.Get("searchEngine") == null && Settings.Get("cleanerChoices") == "Windows|Recycle Bin=1\nWindows|Crash dumps=0");
                Check("copy my setup: a damaged way back changes nothing", MySetup.Undo("welcomeShown=+0") != null && MySetup.Undo("Zqxw") != null);
                var setter = MySetupDialog.Setter; set.Clear();
                try
                {
                    MySetupDialog.Setter = (t, on) => { set.Add(t.Id); other[t.Id] = on; return null; };
                    using (var d = new MySetupDialog(f, t => other[t.Id], true, () => System.Threading.Tasks.Task.FromResult(false)))
                    {
                        d.StartPosition = System.Windows.Forms.FormStartPosition.Manual; d.Location = new System.Drawing.Point(-30000, -30000); d.Show(); int rows = d.List.Rows.Count;
                        bool stopped = Clicked(d, () => d.Apply()) && set.Count == 0 && !d.Changed && rows == admin.Count; d.Close();
                        Check("copy my setup: no restore point and \"stop\" means nothing changes", stopped);
                    }
                    using (var d = new MySetupDialog(f, t => other[t.Id], true, () => System.Threading.Tasks.Task.FromResult(true)))
                    {
                        d.StartPosition = System.Windows.Forms.FormStartPosition.Manual; d.Location = new System.Drawing.Point(-30000, -30000); d.Show();
                        bool ok = Clicked(d, () => d.Apply()) && d.Changed && set.Count > 5 && d.List.Rows.Count == admin.Count(c => !c.Tick); string says = d.Says.Split('\n')[0]; d.Close();
                        Check("copy my setup: the window changes what's ticked and lists what's left: " + says, ok && says.Length > 0 && !set.Contains("recall") && !set.Contains("hibernate"));
                    }
                    History.Undo(History.Load().First());
                }
                finally { MySetupDialog.Setter = setter; }
            }
            finally { foreach (var kv in was) Settings.Set(kv.Key, kv.Value); Settings.Set("weeklyNeeds", null); }
        }

        // 72. Live graphs: the arithmetic on made-up numbers, the rows on made-up PCs, then two real looks (reading only).
        static void LiveChecks()
        {
            const string A = "luid_0x00000000_0x0000FAF3", B = "luid_0x00000000_0x0001260A";
            var eng = new Dictionary<string, double>
            {
                { "pid_10_" + A + "_phys_0_eng_0_engtype_3D", 30 }, { "pid_22_" + A + "_phys_0_eng_0_engtype_3D", 25 },
                { "pid_10_" + A + "_phys_0_eng_4_engtype_Copy", 40 }, { "pid_10_" + B + "_phys_0_eng_0_engtype_3D", 99 }
            };
            var over = new Dictionary<string, double> { { "pid_1_" + A + "_phys_0_eng_0_engtype_3D", 80 }, { "pid_2_" + A + "_phys_0_eng_0_engtype_3D", 60 } };
            Check("live graphs: a graphics card's use is its busiest engine, all programs together", LiveMeter.GpuUse(eng, A) == 55 && LiveMeter.GpuUse(eng, B) == 99 && LiveMeter.GpuUse(over, A) == 100 && LiveMeter.GpuUse(eng, "luid_0x1") == 0);
            var idle = new Dictionary<string, double> { { "0 E:", 100 }, { "1 C: D:", 40 }, { "_Total", 10 } };
            var quiet = new Dictionary<string, double> { { "0 E:", 100 }, { "1 C:", 100 }, { "2", 100 } };
            Check("live graphs: the busiest drive, C: when all are idle", LiveMeter.Letters(LiveMeter.Busiest(idle)) == "C: D:" && LiveMeter.Letters(LiveMeter.Busiest(quiet)) == "C:" && LiveMeter.Letters("2").EndsWith("2") && LiveMeter.Busiest(new Dictionary<string, double>()) == null);
            string nice = string.Join(" ", new[] { 0, 1.2e6, 3e6, 87e6, 940e6, 2.4e9 }.Select(v => (LiveRow.Nice(v, 1e6) / 1e6).ToString("0")));
            string speeds = string.Join(" | ", new[] { 0, 5e4, 1.26e6, 12.34e6, 940e6, 2.36e9 }.Select(LiveDialog.Speed).Select(Dot));
            Check("live graphs: scale " + nice + "; speeds " + speeds, nice == "1 2 5 100 1000 5000" && speeds == "0 Mbps | 0.1 Mbps | 1.3 Mbps | 12 Mbps | 940 Mbps | 2.4 Gbps");
            Func<string, bool, int, string> rows = (card, warm, load) =>
            {
                var l = new List<LiveNow>(); var at = DateTime.Now.AddSeconds(-20);
                for (int i = 0; i < 20; i++)
                    l.Add(new LiveNow { At = at.AddSeconds(i), Cpu = i == 0 ? (double?)null : load, Mem = 50, MemUsed = 8L << 30, MemTotal = 16L << 30, Gpu = card == null ? (double?)null : 70, Temp = warm ? (double?)(60 + i) : null, Disk = 5, Drive = "C:", Down = 1e6, Up = 1e5 });
                using (var d = new LiveDialog(l, card)) return string.Join(",", d.Visibles.Select(r => r.Head)) + "|" + d.Visibles.First().Value + "|" + (d.Visibles.First().ValueColor == Theme.Warn) + "|" + string.Join(";", d.Visibles.Where(r => r.Head == L.T("Graphics card temperature")).Select(r => r.Value + " " + r.Detail));
            };
            string full = rows("Zqxw 9000", true, 95), cool = rows("Zqxw 9000", false, 20), none = rows(null, false, 20);
            Check("live graphs: rows only for what the PC has, a warning colour when it's full", full.Split('|')[0].Split(',').Length == 6 && full.Contains("|95%|True|79 °C ") && full.EndsWith("79 °C") && cool.Split('|')[0].Split(',').Length == 5 && cool.Contains("|20%|False|") && none.Split('|')[0].Split(',').Length == 4);
            using (var m = new LiveMeter())
            {
                var one = m.Read(); System.Threading.Thread.Sleep(1000);
                var sw = System.Diagnostics.Stopwatch.StartNew(); var two = m.Read(); long ms = sw.ElapsedMilliseconds;
                bool ok = !one.Cpu.HasValue && two.Cpu >= 0 && two.Cpu <= 100 && two.Mem > 0 && two.Mem < 100 && two.MemTotal > two.MemUsed && (!two.Disk.HasValue || two.Drive != null) && (!two.Gpu.HasValue || m.Gpu != null && two.Gpu >= 0 && two.Gpu <= 100) && (!two.Temp.HasValue || two.Temp > 0 && two.Temp < 130) && ms < 3000;
                Check("live graphs, real, " + ms + " ms: processor " + LiveDialog.Percent(two.Cpu ?? -1) + ", memory " + LiveDialog.Percent(two.Mem ?? -1) + ", graphics " + (m.Gpu == null ? "none" : (two.Gpu.HasValue ? LiveDialog.Percent(two.Gpu.Value) : "not known") + " " + (two.Temp.HasValue ? LiveDialog.Degrees(two.Temp.Value) : "no temperature")) +
                      ", drive " + (two.Drive ?? "none") + ", internet " + (two.Down.HasValue ? "measured" : "none"), ok);
            }
        }

        // 73. Quick virus scan: what it says, on made-up answers from Defender. A real scan is never started here.
        static void DefenderChecks()
        {
            string newest = Defender.Newest(new[] { @"C:\P\4.18.26100.4-0", @"C:\P\4.18.26110.10-0", @"C:\P\4.18.26110.9-0", @"C:\P\CurrentVersion", @"C:\P\Temp" });
            Check("Defender: the newest copy, by number", newest == @"C:\P\4.18.26110.10-0" && Defender.Newest(new[] { @"C:\P\Temp" }) == null);
            Check("Defender: where a find was", Defender.Place(new[] { @"containerfile:_C:\D\a.zip", @"file:_C:\D\a.zip->x.exe" }) == @"C:\D\a.zip->x.exe" && Defender.Place(new[] { @"file:_C:\a.exe", @"file:_C:\b.exe" }) == L.F("{0} and more", @"C:\a.exe") && Defender.Place(null) == "" && Defender.Place(new[] { "regkey:_HKCU\\x" }) == "HKCU\\x");
            Sev s; var now = new DateTime(2026, 12, 21, 12, 0, 0);
            Func<int, ThreatFound> found = st => new ThreatFound { When = now, Name = "Zqxw/Test", Where = @"C:\a.exe", Status = st };
            var tests = new List<string>();
            foreach (var t in new[] { Tuple.Create(0, new int[0]), Tuple.Create(0, new[] { 3, 4 }), Tuple.Create(2, new[] { 3, 103 }), Tuple.Create(0, new[] { 1 }), Tuple.Create(2, new int[0]), Tuple.Create(-1, new int[0]), Tuple.Create(2, new[] { 3 }) })
            { string say = Defender.Verdict(t.Item1, t.Item2.Select(found).ToList(), out s); tests.Add(s.ToString()); }
            Check("Defender: what a scan comes down to: " + string.Join(" ", tests), string.Join(" ", tests) == "Good Good Bad Bad Warn Warn Warn");
            Func<int?, int?, bool, string> line = (quick, full, on) =>
            {
                var f = Defender.LastScan(new DefenderState { Known = true, On = on, Quick = quick.HasValue ? (DateTime?)now.AddDays(-quick.Value) : null, Full = full.HasValue ? (DateTime?)now.AddDays(-full.Value) : null }, now);
                return f == null ? "none" : f.Sev + ":" + f.Title + ":" + f.Fix;
            };
            Check("Defender: the check-up's line", line(3, null, true) == "Good:" + L.F("Last virus scan: {0}", L.F("{0} days ago", 3)) + ":sec:scan" && line(90, 1, true).StartsWith("Good:" + L.F("Last virus scan: {0}", L.T("yesterday"))) && line(45, null, true).StartsWith("Info:")
                  && line(null, null, true).StartsWith("Info:") && line(1, null, false) == "none" && Defender.LastScan(new DefenderState(), now) == null);
            var ready = new List<Sev>();
            var here = new DefenderState { Known = true, On = true };
            DefenderDialog.Ready(here, true, true, out s); ready.Add(s); DefenderDialog.Ready(here, false, true, out s); ready.Add(s); DefenderDialog.Ready(here, true, false, out s); ready.Add(s);
            string other = DefenderDialog.Ready(new DefenderState { Known = true, Other = "Zqxw Shield" }, true, true, out s); ready.Add(s);
            Check("Defender: when a scan can start", ready.SequenceEqual(new[] { Sev.Good, Sev.Info, Sev.Warn, Sev.Warn }) && other.Contains("Zqxw Shield"));
            var sw = System.Diagnostics.Stopwatch.StartNew(); var real = Defender.Read(true);
            Check("Defender, real, " + sw.ElapsedMilliseconds + " ms: " + (!real.Known ? "not on this PC" : (real.On ? "on" : "off") + ", last scan " + (Defender.Latest(real).HasValue ? "known" : "never") + ", " + real.Found.Count + " finds listed"), sw.ElapsedMilliseconds < 20000 && (!real.Known || Defender.Exe() != null));
        }

        // 74. The switches new in 2.2: the values Windows documents, each on the test key: on, and back to exactly what was there.
        static void SwitchChecks()
        {
            var bad = new List<string>(); int n = 0;
            foreach (var want in new[] { Tuple.Create("file-ext", "HideFileExt", 0, (object)1), Tuple.Create("taskbar-left", "TaskbarAl", 0, (object)null), Tuple.Create("no-sharing", "DODownloadMode", 0, (object)null) })
            {
                var t = Tweaks.Get(want.Item1);
                if (t == null) { if (want.Item1 != "taskbar-left" || Environment.OSVersion.Version.Build >= 22000) bad.Add(want.Item1 + " missing"); continue; }
                var r = t.Regs.Single();
                if (r.Name != want.Item2 || !want.Item3.Equals(r.On) || !Equals(want.Item4, r.Off) || t.Recommended || t.Admin != (r.Hive == RegistryHive.LocalMachine)) bad.Add(want.Item1 + " values");
                foreach (object before in new object[] { null, 1 })
                {
                    var copy = new Tweak { Id = "selftest", Group = "Test", Name = "Zqxw " + t.Id, Desc = "" };
                    copy.Regs.Add(new RegSet(RegistryHive.CurrentUser, Key + @"\Switches", r.Name, r.On, r.Off));
                    if (before != null) Put(Key + @"\Switches", r.Name, before);
                    bool off = copy.IsOn() == false; string e1 = Tweaks.Set(copy, true, "Self-test"); bool on = copy.IsOn() == true;
                    string e2 = History.Undo(History.Load().First());
                    if (!off || e1 != null || !on || e2 != null || !Equals(Get(Key + @"\Switches", r.Name), before)) bad.Add(want.Item1 + " from " + (before ?? "nothing"));
                    n++;
                }
            }
            Check("new switches: on and back, " + n + " times" + (bad.Count > 0 ? ": " + string.Join(", ", bad) : ""), bad.Count == 0 && n >= 4);
        }

        // 75. Save this list: what's shown, in its order, readable by a spreadsheet in both number styles; a name can't become a formula.
        static void SaveListChecks()
        {
            using (var f = new System.Windows.Forms.Form { Text = "Zqxw: list" })
            using (var g = Ui.Grid())
            {
                f.Controls.Add(g);
                Ui.CheckCol(g); Ui.Col(g, "", 4); Ui.Col(g, "Zqxw name", 40); Ui.Col(g, "Zqxw size", 10); Ui.Col(g, "Zqxw speed", 10); Ui.Col(g, "Zqxw day", 10, "d"); Ui.Tr(Ui.Col(g, "Zqxw state", 10)); Ui.Col(g, "Zqxw hidden", 5).Visible = false;
                Action<bool, System.Drawing.Color, string, long, double, DateTime, string> add = (tick, color, name, size, rate, day, state) =>
                { int i = g.Rows.Add(tick, "●", name, new Sz(size), new Rate(rate), day, state, "secret"); g.Rows[i].Cells[1].Style.ForeColor = color; };
                add(true, Theme.Good, "Plain", 1572864, 2097152, new DateTime(2026, 12, 21), "On");
                add(false, Theme.Bad, "=HYPERLINK(\"x\")", -1, 0, new DateTime(2026, 12, 21, 18, 5, 0), "Off");
                add(false, Theme.Warn, "Semi; comma, end", 1073741824, 524288, new DateTime(2026, 1, 2), "On");
                add(false, Theme.Info, "Left out", 1, 1, DateTime.Now, "On");
                g.Rows[3].Visible = false;
                string us = SaveList.Text(g, new System.Globalization.CultureInfo("en-US", false)), es = SaveList.Text(g, new System.Globalization.CultureInfo("es-ES", false));
                Func<string, string[]> lines = s => s.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                string yes = L.T("Yes"), no = L.T("No"), on = L.T("On"), off = L.T("Off");
                var a = lines(us); var b = lines(es);
                Check("save a list: " + a.Length + " lines, " + a[0], a.Length == 4 && a[0] == L.T("Ticked") + "," + L.T("Status") + ",Zqxw name,Zqxw size (MB),Zqxw speed (MB/s),Zqxw day,Zqxw state"
                      && a[1] == yes + "," + L.T("All good") + ",Plain,1.5,2,2026-12-21," + on && a[2] == no + "," + L.T("Needs fixing") + ",\"'=HYPERLINK(\"\"x\"\")\",,0,2026-12-21 18:05," + off
                      && a[3] == no + "," + L.T("Should be looked at") + ",\"Semi; comma, end\",1024,0.5,2026-01-02," + on);
                Check("save a list: a Spanish PC's spreadsheet splits at ; and writes 1,5", b.Length == 4 && b[1] == yes + ";" + L.T("All good") + ";Plain;1,5;2;2026-12-21;" + on && b[3].Contains(";\"Semi; comma, end\";1024;0,5;"));
                string q = string.Join("|", new[] { "-5", "+3,2%", "-rm x", "@SUM(1)", "=1", "-", "", "a\nb", "--tray" }.Select(x => SaveList.Quote(x, ",")));
                Check("save a list: text never turns into a formula", q == "-5|\"+3,2%\"|'-rm x|'@SUM(1)|'=1|-||\"a\nb\"|'--tray" && SaveList.Name(g) == "Zqxw list");
            }
        }

        // 69. Watch my internet: drops, slow spells and who's to blame, on made-up seconds; then a few real ones.
        static void WatchChecks()
        {
            var at = new DateTime(2026, 12, 21, 20, 0, 0);
            // Each letter is a second: . fine, x only the internet lost, R router lost too, L no link, s slow, S slow from the router on, _ the PC slept for a minute first.
            Func<string, bool, bool, List<NetSample>> make = (text, wifi, routerSilent) =>
            {
                var l = new List<NetSample>(); var t = at;
                foreach (char c in text)
                {
                    if (c == '_') { t = t.AddSeconds(60); continue; }
                    bool lost = c == 'x' || c == 'R' || c == 'L';
                    l.Add(new NetSample { At = t, Link = c != 'L', Wifi = wifi, Signal = wifi && c != 'L' ? (int?)48 : null,
                                          Router = routerSilent || c == 'R' || c == 'L' ? (double?)null : c == 'S' ? 140 : 2, Net = lost ? (double?)null : c == 's' || c == 'S' ? 400 : 12 });
                    t = t.AddSeconds(1);
                }
                return l;
            };
            Func<string, bool, bool, string> read = (text, wifi, silent) =>
            {
                var s = make(text, wifi, silent);
                return string.Join(" ", NetWatch.Events(s).Select(e => (e.Slow ? "slow" : "drop") + ":" + (e.From - at).TotalSeconds + "+" + e.Seconds + ":" + e.Where + (e.Open ? ":open" : "")));
            };
            string F20 = new string('.', 20);
            var tests = new List<Tuple<string, string, string>>
            {
                Tuple.Create("steady", "", read(F20 + F20, false, false)),
                Tuple.Create("two lost seconds aren't a drop", "", read(F20 + "xx" + F20 + "x" + F20, false, false)),
                Tuple.Create("the provider", "drop:20+5:line", read(F20 + "xxxxx" + F20, false, false)),
                Tuple.Create("the router", "drop:20+4:near", read(F20 + "RRRR" + F20, true, false)),
                Tuple.Create("the cable", "drop:20+6:pc", read(F20 + "LLLLLR" + F20, false, false)),
                Tuple.Create("one answer in between is still the same drop", "drop:20+7:line", read(F20 + "xxx.xxx" + F20, false, false)),
                Tuple.Create("two drops", "drop:20+3:line drop:43+4:near", read(F20 + "xxx" + F20 + "RRRR" + F20, false, false)),
                Tuple.Create("a router that ignores test signals", "drop:20+5:unknown", read(F20 + "xxxxx" + F20, false, true)),
                Tuple.Create("still going on", "drop:20+4:line:open", read(F20 + "xxxx", false, false)),
                Tuple.Create("sleeping isn't a drop", "", read(F20 + "_" + F20, false, false)),
                Tuple.Create("a drop ends where the PC fell asleep", "drop:20+3:line", read(F20 + "xxx_" + F20, false, false)),
                Tuple.Create("slow line", "slow:20+6:line", read(F20 + "ssssss" + F20, false, false)),
                Tuple.Create("slow Wi-Fi", "slow:20+6:near", read(F20 + "SSSSSS" + F20, true, false)),
                Tuple.Create("four slow seconds are nothing", "", read(F20 + "ssss" + F20, false, false)),
                Tuple.Create("always slow (satellite) is normal there", "", read(new string('s', 40), false, false)),
                Tuple.Create("nothing at all", "", read("", false, false))
            };
            foreach (var t in tests.Where(t => t.Item2 != t.Item3)) log.AppendLine("     " + t.Item1 + ": expected [" + t.Item2 + "], got [" + t.Item3 + "]");
            Check("internet watch: " + tests.Count + " made-up connections", tests.All(t => t.Item2 == t.Item3));

            Func<string, bool, bool, string> say = (text, wifi, vpn) => { var s = make(text, wifi, false); Sev v; string r = NetWatch.Say(NetWatch.Total(s, NetWatch.Events(s)), false, vpn, out v); return v + "|" + r; };
            string fine = say(F20 + F20, false, false), two = say(F20 + "xxx" + F20 + "xxxxx" + F20, false, false), mix = say(F20 + "RRRRRR" + F20 + "xxx" + F20, true, true), slowly = say(F20 + "ssssss" + F20, false, false);
            Check("internet watch: the sentence: " + two.Substring(two.IndexOf('|') + 1), L.Es ? fine.StartsWith("Good|") && two.StartsWith("Bad|") :
                  fine == "Good|No drops in 40 s. Your internet stayed steady." && two == "Bad|2 drops in 1 min 8 s: 8 s offline in all, the longest 5 s. The router kept answering, so it's the line or your provider."
                  && mix.Contains("another cause") && mix.Contains("between this PC and the router") && mix.Contains("VPN") && slowly.StartsWith("Warn|No drops in 46 s, but it got slow 1 time."));
            var saved = NetWatch.Text(make(F20 + "xxxxx" + F20, false, false), false);
            Check("internet watch: the saved list has the drop and no addresses of yours", saved.Contains(at.AddSeconds(20).ToString("G", L.Culture)) && !saved.Contains("192.168") && saved.Split('\n').Length >= 8 && NetWatch.Len(59.4) == "59 s" && NetWatch.Len(200) == "3 min 20 s" && NetWatch.Len(7260) == "2 h 1 min");
            int secs = 3 * 3600;
            var big = make(string.Concat(Enumerable.Repeat(new string('.', 95) + "xxxxx", secs / 100)), false, false);
            var sw = System.Diagnostics.Stopwatch.StartNew(); int found = NetWatch.Events(big).Count; NetWatch.Total(big, NetWatch.Events(big));
            Check("internet watch: 3 hours with " + found + " drops add up in " + sw.ElapsedMilliseconds + " ms", found == secs / 100 && sw.ElapsedMilliseconds < 700);
            if (!Net.Online()) { log.AppendLine("SKIP internet watch, real (offline)"); return; }
            var w = new NetWatch(TimeSpan.FromSeconds(5));
            for (int i = 0; i < 120 && !w.Done; i++) System.Threading.Thread.Sleep(100);
            var got = w.Samples();
            Check("internet watch, real: " + got.Count + " seconds, " + got.Count(s => s.Net.HasValue) + " answered, router " + got.Count(s => s.Router.HasValue), w.Done && got.Count >= 4 && got.Count <= 6 && got.All(s => s.Link));
            var direct = NetWatch.Connect();
            Check("internet watch, real: a connection answers where pings are blocked (" + direct + " ms)", direct.HasValue && direct.Value < 1000);
            var stopped = new NetWatch(TimeSpan.FromMinutes(5));
            System.Threading.Thread.Sleep(300); stopped.Stop();
            for (int i = 0; i < 40 && !stopped.Done; i++) System.Threading.Thread.Sleep(100);
            Check("internet watch: Stop stops it", stopped.Done);
        }

        // 70. Backup check: made-up PCs, then this one (it only reads settings).
        static void BackupChecks()
        {
            const string U = @"C:\Users\zqxw";
            var now = new DateTime(2026, 12, 21, 12, 0, 0);
            Func<string, BackupInput> pc = root =>
            {
                var i = new BackupInput();
                foreach (var n in new[] { "Desktop", "Documents", "Pictures", "Music", "Videos" })
                    i.Folders.Add(new OwnFolder { Name = n, Path = (n == "Music" || n == "Videos" ? U : root) + "\\" + n, HasFiles = n != "Videos", Main = n != "Music" && n != "Videos" });
                return i;
            };
            Func<string, Action<BackupInput>, string> judge = (root, change) =>
            {
                var i = pc(root); change(i);
                string v; Sev w; Finding o;
                var rows = Backups.Judge(i, now, out v, out w, out o);
                return (o == null ? "none" : o.Sev + "|" + o.Title) + "|" + w + "|" + rows.Count(f => f.Sev == Sev.Warn);
            };
            string one = U + @"\OneDrive";
            Action<BackupInput> live = i => { i.OneInstalled = i.OneRunning = true; i.OneLive.Add(one); };
            var tests = new List<Tuple<string, string, string>>
            {
                Tuple.Create("nothing", "Warn|Your files aren't backed up|Warn|1", judge(U, i => { })),
                Tuple.Create("OneDrive", "Good|Your files are backed up|Info|0", judge(one, live)),
                Tuple.Create("OneDrive removed", "Warn|Not copied online any more: Desktop, Documents, Pictures|Warn|1", judge(one, i => { })),
                Tuple.Create("OneDrive signed out", "Warn|Not copied online any more: Desktop, Documents, Pictures|Warn|1", judge(one, i => i.OneInstalled = i.OneRunning = true)),
                Tuple.Create("OneDrive not running", "Warn|OneDrive isn't running, so your files aren't copied|Warn|1", judge(one, i => { live(i); i.OneRunning = false; })),
                Tuple.Create("only Documents in OneDrive", "Warn|Not backed up: Desktop, Pictures|Warn|1", judge(U, i => { live(i); i.Folders[1].Path = one + @"\Documents"; })),
                Tuple.Create("File History", "Good|Your files are backed up|Good|0", judge(U, i => { i.History = "ok"; i.HistoryLast = now.AddHours(-2); i.HistoryTarget = "E:"; })),
                Tuple.Create("File History covers a dead OneDrive", "Good|Your files are backed up|Good|0", judge(one, i => { i.History = "ok"; i.HistoryLast = now.AddDays(-1); })),
                Tuple.Create("File History, no date", "Good|Your files are backed up|Good|0", judge(U, i => i.History = "unknown")),
                Tuple.Create("File History, two months ago", "Warn|File History isn't copying your files|Warn|2", judge(U, i => { i.History = "ok"; i.HistoryLast = now.AddDays(-60); })),
                Tuple.Create("File History's drive unplugged yesterday", "Good|Your files are backed up|Info|0", judge(U, i => { i.History = "away"; i.HistoryLast = now.AddDays(-1); })),
                Tuple.Create("File History's drive full", "Warn|File History isn't copying your files|Warn|2", judge(U, i => { i.History = "full"; i.HistoryLast = now.AddDays(-1); })),
                Tuple.Create("full, but OneDrive has it all", "Good|Your files are backed up|Info|0", judge(one, i => { live(i); i.Folders[3].HasFiles = false; i.History = "full"; })),
                Tuple.Create("Dropbox", "Good|Your files are backed up|Info|0", judge(U + @"\Dropbox", i => i.Clouds.Add(new KeyValuePair<string, string>("Dropbox", U + @"\Dropbox")))),
                Tuple.Create("a backup program", "Good|Backup program: Macrium Reflect Home|Info|0", judge(U, i => i.Programs.Add("Macrium Reflect Home"))),
                Tuple.Create("an empty PC", "none|Good|0", judge(U, i => { foreach (var f in i.Folders) f.HasFiles = false; }))
            };
            foreach (var t in tests.Where(t => !L.Es && t.Item2 != t.Item3)) log.AppendLine("     " + t.Item1 + ": expected " + t.Item2 + ", got " + t.Item3);
            Check("backup check: " + tests.Count + " made-up PCs", L.Es || tests.All(t => t.Item2 == t.Item3));
            Check("backup check: paths, names and dates", Backups.Inside(one + @"\Desktop", one) && !Backups.Inside(U + @"\OneDrive2\Desktop", one) && Backups.LooksOneDrive(U + @"\OneDrive - Zqxw Ltd\Documents") && Backups.LooksOneDrive(one) && !Backups.LooksOneDrive(U + @"\OneDriveOld\x")
                  && Backups.IsBackupProgram("Veeam Agent for Microsoft Windows") && Backups.IsBackupProgram("Google Drive") && !Backups.IsBackupProgram("Microsoft OneDrive") && !Backups.IsBackupProgram("Arquitecto 3D") && !Backups.IsBackupProgram(null)
                  && Backups.When(now.AddDays(-3).ToFileTime(), now) == now.AddDays(-3) && Backups.When(new DateTime(2039, 4, 23).ToFileTime(), now) == null && Backups.When(0L, now) == null && Backups.When("x", now) == null && Backups.When(-5L, now) == null
                  && Backups.State(0x1FF) == "ok" && Backups.State(1) == "off" && Backups.State(0x111) == "full" && Backups.State(21) == "away" && Backups.State(240) == "behind" && Backups.State(0) == "unknown");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var real = Backups.Read(); long ms = sw.ElapsedMilliseconds;
            string verdict; Sev worst; Finding line;
            var l = Backups.Judge(real, DateTime.Now, out verdict, out worst, out line);
            Check("backup check, real, " + ms + " ms: " + verdict + " File History " + real.History + ", OneDrive " + (real.OneInstalled ? "installed" : "not installed") + ", " + real.Folders.Count(f => f.HasFiles) + " folders with files, second drive " + (real.OtherDrive ?? "none"),
                  real.Folders.Count == 5 && ms < 8000 && (line == null || line.Page == "dialog:backup"));
        }

        class BusyPage : Page
        {
            public readonly TabStrip Tabs; public readonly List<int> Loaded = new List<int>();
            public BusyPage() : base("Zqxw", "")
            {
                Tabs = new TabStrip(Body);
                Tabs.Add("One", new System.Windows.Forms.Panel()); Tabs.Add("Two", new System.Windows.Forms.Panel());
                Tabs.Changed += i => { if (!Busy) Loaded.Add(i); };
            }
        }

        // 71. The search box over long lists, and a tab opened while its page is still busy.
        static void FilterChecks()
        {
            using (var p = new BusyPage())
            {
                var work = new System.Threading.Tasks.TaskCompletionSource<bool>();
                var run = p.Run("Zqxw…", () => work.Task);
                p.Tabs.Select(1);
                int during = p.Loaded.Count;
                work.SetResult(true);
                for (int i = 0; i < 50 && !run.IsCompleted; i++) { System.Windows.Forms.Application.DoEvents(); System.Threading.Thread.Sleep(10); }
                Check("tabs: one opened while the page is busy loads afterwards, once", during == 0 && run.IsCompleted && p.Loaded.SequenceEqual(new[] { 1 }));
            }
            using (var f = new System.Windows.Forms.Form { ShowInTaskbar = false, StartPosition = System.Windows.Forms.FormStartPosition.Manual, Location = new System.Drawing.Point(-30000, -30000), Size = new System.Drawing.Size(Ui.S(1300), 400) })
            using (var g = Ui.Grid())
            {
                var bar = Ui.Toolbar();
                var box = Ui.Filter(bar, g);
                Ui.CheckCol(g); Ui.Col(g, "Name", 40); Ui.Col(g, "Publisher", 30); Ui.Tr(Ui.Col(g, "Status", 20));
                Action fill = () =>
                {
                    g.Rows.Clear();
                    foreach (var r in new[] { "Sonido Realtek|Realtek|On", "Café Updater|Zqxw|Off", "Game Service|Valve|On", "Zqxw Helper|Other|Off" })
                    { var p = r.Split('|'); int i = g.Rows.Add(false, p[0], p[1], p[2]); g.Rows[i].Tag = p[0]; }
                };
                Lookup.Attach(g, 1, -1, null);
                // Windows keeps a window no wider than the screen (1024 px on a build machine); a panel in it can be, so the details fit.
                var wide = new System.Windows.Forms.Panel { Size = new System.Drawing.Size(Ui.S(1300), 360) };
                f.Controls.Add(wide);
                Ui.Layout(wide, g, bar); f.Show(); fill();
                Action settle = () => { for (int i = 0; i < 3; i++) System.Windows.Forms.Application.DoEvents(); };
                g.Focus();
                Func<string> seen = () => string.Join(",", g.Rows.Cast<System.Windows.Forms.DataGridViewRow>().Where(r => r.Visible).Select(r => r.Tag));
                g.CurrentCell = g.Rows[0].Cells[1]; g.Rows[0].Selected = true; g.Rows[2].Cells[0].Value = true;
                settle(); string before = DetailsPane.Shown(g);
                box.Text = "zqxw"; string one = seen(); settle(); string beside = DetailsPane.Shown(g);
                bool dropped = Ui.Selected<string>(g).Count == 0;
                box.Text = "cafe off"; string two = L.Es ? "Café Updater" : seen();
                box.Text = "  ZQXW   helper "; string three = seen();
                g.CurrentCell = g.Rows[3].Cells[1]; settle();
                box.Text = "nothing like this"; string none = seen(), said = Ui.EmptyText(g); settle(); string after = DetailsPane.Shown(g);
                bool ticks = Ui.Checked<string>(g, 0).SequenceEqual(new[] { "Game Service" });
                g.SelectAll(); bool hidden = Ui.Selected<string>(g).Count == 0;
                box.Text = "game"; fill(); System.Windows.Forms.Application.DoEvents(); string again = seen();
                Ui.ClearFilter(g); int all = seen().Split(',').Length;
                Check("search box: " + one + " | " + two + " | " + three + " | " + again, one == "Café Updater,Zqxw Helper" && two == "Café Updater" && three == "Zqxw Helper" && none == "" && said != null && said.Contains("nothing like this")
                      && again == "Game Service" && all == 4 && box.Text == "" && Ui.EmptyText(g) == null);
                Check("search box: hidden rows keep their tick but never count as selected", ticks && dropped && hidden);
                bool on = Settings.Details;
                Check("search box: the details beside it never show a hidden row (" + before + " | " + beside + " | " + after + ")", !on || before == "Sonido Realtek" && beside != before && after == L.T("Details"));
                g.Rows.Clear();
                for (int i = 0; i < 600; i++) g.Rows.Add(false, "Service number " + i, i % 7 == 0 ? "Zqxw" : "Other", "On");
                var sw = System.Diagnostics.Stopwatch.StartNew();
                box.Text = "zqxw"; long hide = sw.ElapsedMilliseconds; int left = g.Rows.GetRowCount(System.Windows.Forms.DataGridViewElementStates.Visible);
                box.Text = ""; long both = sw.ElapsedMilliseconds;
                Check("search box: 600 rows searched in " + hide + " ms, shown again in " + (both - hide) + " ms", left == 86 && both < 1500);
                f.Close();
            }
        }

        // 68. Internet check: who's to blame, on made-up connections; then the real one (it only sends pings and lookups).
        static void NetChecks()
        {
            Func<Action<NetInput>, string> say = change =>
            {
                var i = new NetInput { Up = true, Adapter = "Ethernet", Gateway = "192.168.1.1", DnsServer = "192.168.1.1", Bps = 1000000000, Router = new PingStat(20, 20, 1, 0), Net1 = new PingStat(20, 20, 14, 2), Net2 = new PingStat(20, 20, 16, 2), DnsMs = 12, Web = "ok" };
                change(i);
                string v; Sev w; var l = NetCheck.Judge(i, out v, out w);
                return w + "|" + v + "|" + l.Count(f => f.Sev >= Sev.Warn);
            };
            var tests = new List<Tuple<string, string, string>>
            {
                Tuple.Create("fine", "Good|Your internet connection is fine right now.|0", say(i => { })),
                Tuple.Create("no cable", "Bad|This PC isn't connected to a network.|1", say(i => i.Up = false)),
                Tuple.Create("bad Wi-Fi", "Bad|The weak spot is the Wi-Fi between this PC and the router.|3", say(i => { i.Wifi = true; i.Signal = 30; i.Router = new PingStat(20, 15, 60, 40); i.Net1 = new PingStat(20, 14, 80, 45); i.Net2 = new PingStat(20, 13, 85, 45); })),
                Tuple.Create("provider loses data", "Bad|This PC and the router are fine. The problem is the line or your provider.|1", say(i => { i.Net1 = new PingStat(20, 15, 20, 5); i.Net2 = new PingStat(20, 16, 20, 5); })),
                Tuple.Create("outage", "Bad|This PC and the router are fine. The problem is the line or your provider.|1", say(i => { i.Net1 = new PingStat(6, 0, 0, 0); i.Net2 = new PingStat(6, 0, 0, 0); i.DnsMs = null; i.Web = "none"; })),
                Tuple.Create("router down", "Bad|The router doesn't answer. Restart it first.|2", say(i => { i.Router = new PingStat(6, 0, 0, 0); i.Net1 = i.Net2 = new PingStat(6, 0, 0, 0); i.DnsMs = null; i.Web = "none"; })),
                Tuple.Create("router ignores pings", "Good|Your internet connection is fine right now.|0", say(i => i.Router = new PingStat(6, 0, 0, 0))),
                Tuple.Create("router drops some pings only", "Good|Your internet connection is fine right now.|0", say(i => i.Router = new PingStat(20, 12, 1, 0))),
                Tuple.Create("one address blocked", "Good|Your internet connection is fine right now.|0", say(i => i.Net1 = new PingStat(6, 0, 0, 0))),
                Tuple.Create("pings blocked", "Good|Your internet connection is fine right now.|0", say(i => { i.Net1 = i.Net2 = new PingStat(6, 0, 0, 0); })),
                Tuple.Create("slow DNS", "Warn|The line is fine. Finding websites (DNS) is what's slow.|1", say(i => i.DnsMs = 300)),
                Tuple.Create("hotel", "Warn|The network wants you to sign in first.|1", say(i => i.Web = "portal")),
                Tuple.Create("satellite", "Warn|This PC and the router are fine. The problem is the line or your provider.|1", say(i => { i.Net1 = new PingStat(20, 20, 600, 10); i.Net2 = new PingStat(20, 20, 610, 10); }))
            };
            foreach (var t in tests.Where(t => L.Es ? false : t.Item2 != t.Item3)) log.AppendLine("     " + t.Item1 + ": expected " + t.Item2 + ", got " + t.Item3);
            Check("internet check: " + tests.Count + " made-up connections", L.Es || tests.All(t => t.Item2 == t.Item3));
            var st = PingStat.From(new List<double?> { 10, null, 20, 12 });
            Check("internet check: numbers", st.Sent == 4 && st.Got == 3 && st.Loss == 25 && st.Ms == 12 && st.Jitter == 9 && NetCheck.Percent(-50) == 100 && NetCheck.Percent(-75) == 50 && NetCheck.Percent(-100) == 0 && NetCheck.Percent(0) == null);
            if (!Net.Online()) { log.AppendLine("SKIP internet check, real (offline)"); return; }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var real = NetCheck.Measure(System.Threading.CancellationToken.None);
            string verdict; Sev worst; var rows = NetCheck.Judge(real, out verdict, out worst);
            Check("internet check, real, " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s: " + verdict + " (router " + real.Router.Got + "/" + real.Router.Sent + " " + real.Router.Ms + " ms, internet " + real.Net1.Got + "/" + real.Net1.Sent + " " + real.Net1.Ms + " ms, DNS " + real.DnsMs + " ms, " + (real.Wifi ? "Wi-Fi" : "cable") + ")", real.Up && rows.Count >= 4 && sw.Elapsed.TotalSeconds < 45);
        }

        // 65. The Gaming page's check-up, on made-up PCs and on this one (read-only).
        static void GamingChecks()
        {
            Func<GameInput, string, Finding> find = (i, t) => Gaming.Judge(i).FirstOrDefault(f => f.Title.Contains(t));
            var slow = new GameInput { Slots = 4, MouseAccel = true, GameMode = false, Recording = true, Hags = false, Plan = Gaming.PowerSaver, OnBattery = false };
            slow.Screens.Add(new ScreenFacts { Name = "Zqxw 27", W = 2560, H = 1440, Hz = 60, MaxHz = 165, Main = true }); slow.Screens.Add(new ScreenFacts { W = 1920, H = 1080, Hz = 59, MaxHz = 60 });
            slow.Ram.Add(new RamStick { Bytes = 1L << 34, Speed = 2133, Rated = 2133, Part = "CMK32GX4M2D3600C18  " });
            var bad = Gaming.Judge(slow);
            Check("gaming: a badly set PC: " + string.Join("; ", bad.Where(f => f.Sev >= Sev.Warn).Select(f => f.Title)), bad.Count(f => f.Sev >= Sev.Warn) == 3 && find(slow, "165").Fix == "screens" && find(slow, "3600").Sev == Sev.Warn
                  && bad.Count(f => f.Sev >= Sev.Info && f.Title.Contains("59")) == 0 && string.Join(" ", bad.Where(f => f.Fix != null && f.Fix.StartsWith("tweak:")).Select(f => f.Fix.Substring(6)).OrderBy(x => x)) == "gamedvr gamemode hags mouse-accel windowed" && bad.Where(f => f.Fix != null && f.Fix.StartsWith("tweak:")).All(f => Tweaks.Get(f.Fix.Substring(6)) != null || f.Fix == "tweak:hags" || f.Fix == "tweak:windowed"));
            var good = new GameInput { Slots = 2, MouseAccel = false, GameMode = true, Recording = false, Hags = true, Vrr = true, Windowed = true };
            good.Screens.Add(new ScreenFacts { Name = "Zqxw 27", W = 2560, H = 1440, Hz = 143, MaxHz = 144 });
            good.Ram.Add(new RamStick { Bytes = 1L << 34, Speed = 1800, Rated = 3600 }); good.Ram.Add(new RamStick { Bytes = 1L << 34, Speed = 1800, Rated = 3600 });   // a BIOS that reports half
            Check("gaming: a well set PC has nothing to fix", Gaming.Judge(good).All(f => f.Sev == Sev.Good && f.Fix == null));
            Check("gaming: an empty reading doesn't fail", Gaming.Judge(new GameInput()).All(f => f.Sev <= Sev.Info));
            var parts = new Dictionary<string, int> { { "CMK32GX4M2D3600C18  ", 3600 }, { "CMH32GX5M2B5600C36", 5600 }, { "F4-3200C16-8GVKB", 3200 }, { "F5-6000J3238F16GX2", 6000 }, { "KF436C18BBK2/16", 3600 }, { "KF560C36-16", 6000 }, { "KF426C16BB/8", 2666 },
                { "BL8G36C16U4B.M8FE1", 3600 }, { "CP16G60C48U5.M8B", 6000 }, { "TEAMGROUP-UD4-3600", 3600 }, { "M471A1K43DB1-CTD", 0 }, { "HMA81GU6CJR8N-VK", 0 }, { "", 0 } };
            string wrong = string.Join(", ", parts.Where(p => Gaming.SoldAs(p.Key) != p.Value).Select(p => p.Key + "=" + Gaming.SoldAs(p.Key)));
            Check("gaming: memory speed from the part number" + (wrong.Length > 0 ? " WRONG " + wrong : ""), wrong.Length == 0);
            Check("gaming: graphics settings text", Gaming.Flag("SwapEffectUpgradeEnable=1;VRROptimizeEnable=0;", "VRROptimizeEnable") == false && Gaming.Flag("SwapEffectUpgradeEnable=1;", "SwapEffectUpgradeEnable") == true && Gaming.Flag(null, "VRROptimizeEnable") == null && Gaming.Flag("XVRROptimizeEnable=1", "VRROptimizeEnable") == null);
            var real = Gaming.Read(); var here = Gaming.Judge(real);
            foreach (var f in here) log.AppendLine("     [" + f.Sev + "] " + f.Title);
            Check("gaming, real: read " + real.Screens.Count + " screen(s), " + real.Ram.Count + " stick(s)", here.Count > 0 && real.Screens.All(x => x.MaxHz >= x.Hz) && real.MouseAccel.HasValue);
            Check("gaming: its switches are only on the Gaming page", new[] { "gamemode", "gamedvr", "mouse-accel" }.All(id => Tweaks.Get(id) != null && Tweaks.Get(id).Gaming) && (Tweaks.Get("windowed") == null || Tweaks.Get("windowed").Gaming) && !Fixes.TidyTodo().Any(t => t.Gaming) && Tweaks.Get("mouse-accel").IsOn() == !real.MouseAccel);
        }

        // 66. My games, from made-up launcher files and from this PC (read-only).
        static void GamesChecks()
        {
            string dir = Path.Combine(Util.AppDir, "games-test"), lib = Path.Combine(dir, "Steam", "steamapps"), epic = Path.Combine(dir, "Epic");
            Directory.CreateDirectory(lib); Directory.CreateDirectory(epic);
            File.WriteAllText(Path.Combine(lib, "appmanifest_10.acf"), "\"AppState\"\n{\n\t\"appid\"\t\t\"10\"\n\t\"name\"\t\t\"Zqxw \\\"Quest\\\"\"\n\t\"StateFlags\"\t\t\"4\"\n\t\"installdir\"\t\t\"Zqxw Quest\"\n\t\"LastPlayed\"\t\t\"1700000000\"\n\t\"SizeOnDisk\"\t\t\"5000000000\"\n}\n");
            File.WriteAllText(Path.Combine(lib, "appmanifest_11.acf"), "\"AppState\" { \"appid\" \"11\" \"name\" \"Gone\" \"StateFlags\" \"1\" \"installdir\" \"Gone\" }");
            File.WriteAllText(Path.Combine(lib, "appmanifest_12.acf"), "not a manifest");
            File.WriteAllText(Path.Combine(epic, "a.item"), "{\"DisplayName\":\"Zqxw Race\",\"AppName\":\"Race\",\"MainGameAppName\":\"Race\",\"InstallLocation\":\"C:/Games/Zqxw Race\",\"InstallSize\":7000,\"CatalogNamespace\":\"ns\",\"CatalogItemId\":\"it\",\"AppCategories\":[\"public\",\"games\"]}");
            File.WriteAllText(Path.Combine(epic, "b.item"), "{\"DisplayName\":\"Zqxw Race extra\",\"AppName\":\"Dlc\",\"MainGameAppName\":\"Race\"}");
            File.WriteAllText(Path.Combine(epic, "c.item"), "{\"DisplayName\":\"Zqxw Engine\",\"AppName\":\"UE\",\"AppCategories\":[\"engines\"]}");
            File.WriteAllText(Path.Combine(epic, "d.item"), "broken");
            var s = Games.Steam(Path.Combine(dir, "Steam")); var e = Games.Epic(epic);
            Check("my games: Steam and Epic records", s.Count == 1 && s[0].Name == "Zqxw \"Quest\"" && s[0].Bytes == 5000000000 && s[0].Played.HasValue && s[0].Played.Value.Year == 2023 && s[0].Folder == Path.Combine(lib, @"common\Zqxw Quest") && s[0].PlayUrl == "steam://rungameid/10"
                  && e.Count == 1 && e[0].Name == "Zqxw Race" && e[0].Folder == @"C:\Games\Zqxw Race" && e[0].PlayUrl == "com.epicgames.launcher://apps/ns%3Ait%3ARace?action=launch&silent=true");
            try { Directory.Delete(dir, true); } catch { }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var real = Games.All();
            Check("my games, real: " + real.Count + " games in " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s, " + string.Join(", ", real.GroupBy(g => g.Launcher).Select(g => g.Count() + " " + g.Key)), real.All(g => g.Name.Length > 0) && real.Select(g => g.Launcher + g.Name).Distinct().Count() == real.Count);
        }

        // 67. The classic right-click menu switch, on the test key: both parts on, and Undo puts back exactly what was there.
        static void MenuChecks()
        {
            var t = Tweaks.Get("classic-menu");
            if (t == null) { log.AppendLine("SKIP classic menu (Windows 10)"); return; }
            string was = Tweaks.MenuRoot, a = Key + @"\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}", b = Key + @"\CLSID\{51668040-5e31-4023-bbe3-149163bd80f1}";
            try
            {
                Tweaks.MenuRoot = Key + @"\CLSID";
                bool two = Util.KeyExists(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Classes\CLSID\{51668040-5e31-4023-bbe3-149163bd80f1}");
                bool off = t.IsOn() == false;
                string e1 = Tweaks.Set(t, true, "Self-test"); bool on = t.IsOn() == true && Get(a + @"\InprocServer32", "") as string == "" && (Get(b + @"\InprocServer32", "") as string == "") == two;
                string e2 = History.Undo(History.Load().First()); bool clean = t.IsOn() == false && !Util.KeyExists(RegistryHive.CurrentUser, RegistryView.Registry64, a) && !Util.KeyExists(RegistryHive.CurrentUser, RegistryView.Registry64, b);
                // Somebody who already had the older half set by hand gets just that back.
                Put(a + @"\InprocServer32", "", ""); Tweaks.Set(t, true, "Self-test"); History.Undo(History.Load().First());
                bool half = Get(a + @"\InprocServer32", "") as string == "" && !Util.KeyExists(RegistryHive.CurrentUser, RegistryView.Registry64, b);
                Check("classic menu: on, off and back again (" + (two ? "two parts" : "one part") + " on this Windows)", off && e1 == null && on && e2 == null && clean && half);
            }
            finally { Tweaks.MenuRoot = was; }
            int build = Environment.OSVersion.Version.Build;
            var rc = Tweaks.Get("recall"); var cp = Tweaks.Get("copilot");
            Check("Recall and Copilot switches fit this Windows (build " + build + ")", (rc != null) == (build >= 26100) && (cp != null) == (build >= 19045 && build < 26100) && (rc == null || (rc.Admin && !rc.Recommended && rc.Regs.Count == 2)));
        }

        // 62. What changed: new, removed, updated and switched things, without false alarms.
        static void ChangesChecks()
        {
            Func<string, string, string, string, Changes.Entry> e = (kind, key, name, state) => new Changes.Entry { Kind = kind, Key = key, Name = name, State = state, File = @"C:\Zqxw\" + name + ".exe", Company = "Zqxw" };
            var a = new Changes.Snap { When = DateTime.Now.AddDays(-8), Admin = true }; var b = new Changes.Snap { When = DateTime.Now, Admin = true };
            foreach (var k in Changes.Kinds) { a.Read.Add(k); b.Read.Add(k); }
            a.Items.Add(e("Program", "{A}", "Zqxw Player 1.2.0", "1.2.0")); b.Items.Add(e("Program", "{B}", "Zqxw Player 1.3.0", "1.3.0"));      // an MSI update: a new key, the same program
            a.Items.Add(e("Program", "Old", "Zqxw Old", "1")); b.Items.Add(e("Program", "New", "Zqxw New", "7"));
            a.Items.Add(e("Program", "Same", "Zqxw Same", "5")); b.Items.Add(e("Program", "Same", "Zqxw Same", "5"));
            a.Items.Add(e("Start-up app", "Run|You|Tray", "Tray", "On")); b.Items.Add(e("Start-up app", "Run|You|Tray", "Tray", "Off"));
            b.Items.Add(e("Start-up app", "Run|You|Fresh", "Fresh", "On"));
            a.Items.Add(e("Service", Changes.Steady("ZqxwUpdater140.0.7272.0"), "Zqxw Updater (140.0.7272.0)", "With Windows"));
            b.Items.Add(e("Service", Changes.Steady("ZqxwUpdater141.0.1.5"), "Zqxw Updater (141.0.1.5)", "With Windows"));
            b.Items.Add(e("Scheduled task", @"\Zqxw task", "Zqxw task", "On"));
            var d = Changes.Diff(a, b);
            Func<string, string, bool> has = (what, name) => d.Count(c => c.What == what && c.Name == name) == 1;
            string all = string.Join(", ", d.Select(c => c.What + " " + c.Name));
            Check("what changed: " + all, d.Count == 6 && has("Updated", "Zqxw Player 1.3.0") && has("Removed", "Zqxw Old") && has("New", "Zqxw New") && has("Turned off", "Tray") && has("New", "Fresh") && has("New", "Zqxw task"));
            b.Admin = false; int noTasks = Changes.Diff(a, b).Count(c => c.Kind == "Scheduled task"); b.Admin = true;
            b.Read.Remove("Program"); int noProgs = Changes.Diff(a, b).Count(c => c.Kind == "Program"); b.Read.Add("Program");
            Check("what changed: a list that couldn't be read, or was read without administrator, isn't compared", noTasks == 0 && noProgs == 0);
            var back = Changes.Parse(Changes.Text(a));
            Check("what changed: a list reads back the same", back != null && back.Admin && back.Read.SetEquals(a.Read) && back.Items.Count == a.Items.Count && Changes.Diff(a, back).Count == 0 && Changes.Parse("junk") == null && Changes.Parse("") == null);
            var today = new DateTime(2026, 12, 21);
            Check("what changed: compares with about a week ago", Changes.Default(new List<DateTime> { today, today.AddDays(-1), today.AddDays(-7), today.AddDays(-20) }, today) == today.AddDays(-7)
                  && Changes.Default(new List<DateTime> { today, today.AddDays(-1), today.AddDays(-3) }, today) == today.AddDays(-3) && Changes.Default(new List<DateTime> { today }, today) == null);
            Check("what changed: steady names", Changes.Steady("OneDrive Task-S-1-5-21-1111111111-222-333-1001") == "OneDrive Task" && Changes.Steady("cbdhsvc_4f2a1") == "cbdhsvc" && Changes.Steady("Steam Client Service") == "Steam Client Service");
            // The real lists of this PC (read-only): the second look finds nothing new, and no command line is kept.
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var real = Changes.Take(); var real2 = Changes.Parse(Changes.Text(real));
            Check("what changed, real: " + real.Items.Count + " items in " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s, " + string.Join(", ", Changes.Kinds.Select(k => real.Items.Count(x => x.Kind == k) + " " + k)),
                  real.Read.Contains("Program") && Changes.Diff(real, real2).Count == 0 && !real.Items.Any(x => x.File.Contains(" --") || x.File.Contains(" /")));
        }

        // 63–64. Ignore this, and the What's new window.
        static void IgnoredChecks()
        {
            var f = new Finding(Sev.Warn, "System", "Not restarted in 9 days", "", null).WithFix("restart", "Restart"); var f2 = new Finding(Sev.Warn, "System", "Not restarted in 12 days", "", null).WithFix("restart", "Restart");
            var bad = new Finding(Sev.Bad, "System", "Not restarted in 40 days", "", null).WithFix("restart", "Restart"); var o = new Finding(Sev.Info, "Gaming", "Game Mode is off", "", "tidy").WithFix("tweak:gamemode", "Turn on");
            var guard = new Finding(Sev.Bad, "Security", "Antivirus is off", "", "security").Always();
            int before = Fixes.Score(new[] { f, o });
            Ignored.Set(f, true); Ignored.Set(guard, true);
            bool ok = Ignored.Is(f) && Ignored.Is(f2) && !Ignored.Is(bad) && !Ignored.Is(o) && !Ignored.Is(guard);
            int after = Fixes.Score(new[] { f2, o });
            var needs = AutoClean.Needs(new List<Finding> { guard }, 90, 90, new Dictionary<string, string>(), null, DateTime.Today);
            Settings.Reload();
            bool kept = Ignored.Is(f);
            Ignored.Set(f2, false);
            Check("ignore this: score " + before + " → " + after + ", kept " + kept + ", comes back when it gets worse, never for the antivirus", ok && kept && before == 93 && after == 99 && !Ignored.Is(f) && needs.Count == 1 && Settings.Get("ignoredFindings") == null);

            Settings.Set("lastVersion", null); bool first = WhatsNewDialog.Due(true), again = WhatsNewDialog.Due(false);
            Settings.Set("lastVersion", "1.9.1"); bool update = WhatsNewDialog.Due(false), twice = WhatsNewDialog.Due(false);
            Check("what's new: after an update once, never on a first run", !first && !again && update == (Updater.CurrentText + ".").StartsWith(WhatsNewDialog.For + ".") && !twice);
        }

        // 61. Put back: a removed folder waits 30 days, Undo puts it back exactly, and nothing else is touched.
        static void HeldChecks()
        {
            Check("put back: the app's own folder never shows as a leftover", Orphans.Owner(@"C:\ProgramData\CantosPCTuner", new List<string>(), new List<InstalledProgram>()) != null);
            string lockDir = Path.Combine(Util.AppDir, "lock-test");
            Directory.CreateDirectory(lockDir);
            Check("put back: a holding folder anyone could have made isn't trusted", !Held.Locked(lockDir) && !Held.Locked(lockDir + "-none"));
            if (Util.IsAdmin)
            {
                string full = Path.Combine(lockDir, "full"); Directory.CreateDirectory(full); File.WriteAllText(Path.Combine(full, "planted.txt"), "x");
                string empty = Path.Combine(lockDir, "empty"); Directory.CreateDirectory(empty);
                bool no = false; try { Held.Lock(full); } catch (IOException) { no = true; }
                Held.Lock(empty); Held.Lock(empty);
                var acl = Directory.GetAccessControl(empty).GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)).Cast<System.Security.AccessControl.FileSystemAccessRule>().ToList();
                Check("put back: the shared holding folder is locked to administrators, and one with somebody's files in it is refused", no && File.Exists(Path.Combine(full, "planted.txt")) && Held.Locked(empty) && acl.Count == 3
                      && acl.Count(r => (r.FileSystemRights & System.Security.AccessControl.FileSystemRights.WriteData) != 0) == 2);
            }
            else log.AppendLine("SKIP put back: locking the shared holding folder (needs administrator; GitHub's build runs it)");
            try { Directory.Delete(lockDir, true); } catch { }
            string work = Path.Combine(Util.AppDir, "held-test"), app = Path.Combine(work, "Zqxw Maker"), other = Path.Combine(work, "Someone else");
            Func<string> make = () =>
            {
                Directory.CreateDirectory(Path.Combine(app, "sub")); Directory.CreateDirectory(other);
                File.WriteAllText(Path.Combine(app, "keep.txt"), "keep me"); File.WriteAllText(Path.Combine(app, @"sub\read only.dat"), "12345");
                File.SetAttributes(Path.Combine(app, @"sub\read only.dat"), FileAttributes.ReadOnly);
                File.WriteAllText(Path.Combine(other, "mine.txt"), "mine");
                return app;
            };
            string err;
            make();
            string id = Held.Keep(app, out err);
            var it = Held.Get(id);
            Check("held: moved aside" + (err == null ? "" : " (" + err + ")"), id != null && !Directory.Exists(app) && it != null && it.Original == app && Held.List().Count == 1 && Held.Size(it) == 12);
            Directory.CreateDirectory(app);
            string busy = Held.PutBack(it);
            Check("held: a folder that exists again is never overwritten", busy != null && Held.Get(id) != null && Directory.GetFileSystemEntries(app).Length == 0);
            Directory.Delete(app);
            Check("held: put back with its files", Held.PutBack(it) == null && File.ReadAllText(Path.Combine(app, "keep.txt")) == "keep me" && File.Exists(Path.Combine(app, @"sub\read only.dat")) && Held.List().Count == 0 && !Directory.Exists(it.Dir));

            // The whole way: leftovers of a program (a folder and a registry key) removed, then one Undo in History.
            Put(Key + @"\Held", "Setting", "back");
            var moved = new Held.Outcome();
            string backup = Programs.RemoveLeftovers(new List<Leftover>
            {
                new Leftover { Kind = "Folder", Path = app },
                new Leftover { Kind = "Registry", Hive = RegistryHive.CurrentUser, SubPath = Key + @"\Held", Path = @"HKCU\" + Key + @"\Held" }
            }, s => log.AppendLine("     " + s), moved);
            bool gone = !Directory.Exists(app) && Get(Key + @"\Held", "Setting") == null;
            string data = Held.Data(backup, moved.Ids);
            History.Add("Programs", "Self-test held", "", "held", data, "");
            var until = Held.Until(data);
            string undo = History.Undo(History.Load().First());
            Check("held: one Undo puts the folder and the registry key back" + (undo == null ? "" : " (" + undo + ")"), gone && moved.Ids.Count == 1 && moved.Binned == 0 && until.HasValue && (until.Value - DateTime.Now.AddDays(30)).Duration().TotalMinutes < 5
                  && undo == null && File.Exists(Path.Combine(app, "keep.txt")) && (string)Get(Key + @"\Held", "Setting") == "back" && Held.Until(data) == null && Held.Undo(data) != null);

            // After 30 days it's deleted, read-only files too; a link inside only loses the link, not what it points to.
            var mk = Util.Run("cmd.exe", "/c mklink /J \"" + Path.Combine(app, "link") + "\" \"" + other + "\"", 20000);
            id = Held.Keep(app, out err);
            it = Held.Get(id);
            int early = Held.Purge(DateTime.Now.AddDays(29)), late = Held.Purge(DateTime.Now.AddDays(31));
            Check("held: kept on day 29, deleted on day 31, a link's target stays (link made: " + (mk.Code == 0) + ")", early == 0 && late == 1 && it != null && !Directory.Exists(it.Dir) && File.Exists(Path.Combine(other, "mine.txt")));

            // A changed note can't send a folder from your own data into Program Files, and an id is never a path.
            make();
            id = Held.Keep(app, out err);
            it = Held.Get(id);
            File.WriteAllText(Path.Combine(it.Dir, "held.txt"), "path\t" + Uri.EscapeDataString(Path.Combine(Util.PF, "Zqxw Maker")) + "\nwhen\t" + DateTime.Now.ToString("o") + "\n");
            var bent = Held.Get(id);
            string refused = bent == null ? null : Held.PutBack(bent);
            string e1, e2, e3;
            Check("held: refuses a changed note, an odd id, system folders and its own folder", refused != null && !Directory.Exists(Path.Combine(Util.PF, "Zqxw Maker")) && Held.Get(@"..\..") == null && Held.Get(null) == null
                  && Held.Keep(Util.PF, out e1) == null && Held.Keep(Path.Combine(Util.W, "System32"), out e2) == null && Held.Keep(Held.UserRoot, out e3) == null
                  && Held.RootFor(Path.Combine(Util.L, "X")) == Held.UserRoot && Held.RootFor(Path.Combine(Util.PF, "X")) == Held.SystemRoot && Held.RootFor(Path.Combine(Util.PD, "X")) == Held.SystemRoot);
            Fs.DeleteTree(work); Fs.DeleteTree(Held.UserRoot);
            Check("held: test folders cleaned up", !Directory.Exists(work) && !Directory.Exists(Held.UserRoot));
        }
    }
}
