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
            string speeds = string.Join(" | ", new[] { 0, 5e4, 1.26e6, 12.34e6, 940e6, 2.36e9 }.Select(LiveDialog.Speed)).Replace(",", ".");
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
            Check("gaming: a badly set PC: " + string.Join("; ", bad.Where(f => f.Sev >= Sev.Warn).Select(f => f.Title)), bad.Count(f => f.Sev >= Sev.Warn) == 3 && find(slow, "165").Fix.StartsWith("url:ms-settings:") && find(slow, "3600").Sev == Sev.Warn
                  && bad.Count(f => f.Sev >= Sev.Info && f.Title.Contains("59")) == 0 && bad.Count(f => f.Fix != null && f.Fix.StartsWith("tweak:")) == 4 && bad.Where(f => f.Fix != null && f.Fix.StartsWith("tweak:")).All(f => Tweaks.Get(f.Fix.Substring(6)) != null || f.Fix == "tweak:hags"));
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
            Check("gaming: its switches are only on the Gaming page", new[] { "gamemode", "gamedvr", "mouse-accel" }.All(id => Tweaks.Get(id) != null && Tweaks.Get(id).Gaming) && !Fixes.TidyTodo().Any(t => t.Gaming) && Tweaks.Get("mouse-accel").IsOn() == !real.MouseAccel);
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
