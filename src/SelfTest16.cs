using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace PCTuner
{
    // All new windows of 3.3 with made-up data: for the test on a small screen, and for looking at pictures of them.
    static partial class SelfTest
    {
        const string Star = "Star Harbor";

        internal static List<PlaySession> Runs33()
        {
            var day = DateTime.Today.AddHours(20); Busy sync = new Busy { Name = "Cloud Sync", Cpu = 31, Disk = 85 };
            return new List<PlaySession>
            {
                Match15(Star, 1500, 142, s => { Slow15(s, 310, 9, 61, 97, 48, sync); Slow15(s, 905, 6, 78, 41, 99); s.Marks.Add(312); }, day.AddDays(-1), "610.20", "sg.ShadowQuality=1,sg.EffectsQuality=2"),
                Match15(Star, 1320, 121, s => Slow15(s, 700, 7, 58, 44, 99), day.AddDays(-9), "605.10")
            };
        }

        // Puts stand-ins in, hands the windows over and puts everything back.
        internal static void Windows33(PartList p, PcFacts f, Action<Dictionary<string, Func<Form>>> then)
        {
            string dir = Place32("wins33"), game = Path.Combine(dir, "Games", Star); Directory.CreateDirectory(game); File.WriteAllText(Path.Combine(game, "chat.exe"), "x"); var a = new Adviser(f, p, "games"); var now = DateTime.Now; var back = new List<Action>(); string[] keep = { "phoneOn", "phoneKey", "readyAuto", "readySound", "readyMic", "readyHdr", "readyQuiet", "readyIcons", "backLeft", "backWin", "screenBudget", "shopLand", "laptopBudget", "worstSteps", "quietSteps" }; foreach (var k in keep) { string key = k, was = Settings.Get(k); back.Add(() => Settings.Set(key, was)); Settings.Set(k, null); }
            string file = Path.Combine(Util.AppDir, "icons.txt"), aside = file + ".was"; if (File.Exists(file)) File.Move(file, aside); back.Add(() => { if (File.Exists(file)) File.Delete(file); if (File.Exists(aside)) File.Move(aside, file); });
            { var x = GameCrash.Source; var y = GameCrash.Chip; var z = GameCrashDialog.Mine; back.Add(() => { GameCrash.Source = x; GameCrash.Chip = y; GameCrashDialog.Mine = z; }); } { var x = ReadyToPlay.Sounds; var y = ReadyToPlay.SoundNow; var z = ReadyToPlay.HdrNow; var q = ReadyToPlay.BellNow; back.Add(() => { ReadyToPlay.Sounds = x; ReadyToPlay.SoundNow = y; ReadyToPlay.HdrNow = z; ReadyToPlay.BellNow = q; }); }
            { var x = Phone.Address; var y = Phone.May; var z = Phone.Wanted; var q = Phone.Read; back.Add(() => { Phone.Stop(); Phone.Address = x; Phone.May = y; Phone.Wanted = z; Phone.Read = q; }); } { var x = ChangedBack.Past; var y = ChangedBack.Now; var z = ChangedBack.Starts; var q = ChangedBack.Windows; back.Add(() => { ChangedBack.Past = x; ChangedBack.Now = y; ChangedBack.Starts = z; ChangedBack.Windows = q; }); }
            { var x = NetBlock.Rules; var y = NetBlock.Rights; var z = NetBlock.FirewallOn; back.Add(() => { NetBlock.Rules = x; NetBlock.Rights = y; NetBlock.FirewallOn = z; }); } { var x = Icons.Read; var y = Icons.Screens; var z = Icons.Tidy; back.Add(() => { Icons.Read = x; Icons.Screens = y; Icons.Tidy = z; }); }
            try
            {
                Func<string, string, string, int, CrashEvent> ev = (mod, code, said, days) => new CrashEvent { When = now.AddDays(-days), Kind = "crash", App = "star.exe", Path = game + @"\star.exe", Module = mod, Code = code, Detail = said }; GameCrash.Source = d => new List<CrashEvent> { ev("nvwgf2umx.dll", "0xC0000005", "", 1), ev("nvwgf2umx.dll", "0xC0000005", "", 3), ev("star.exe", "0xC0000005", "", 6), new CrashEvent { When = now.AddDays(-1).AddMinutes(1), Kind = "gpu", App = "nvlddmkm" } }; GameCrash.Chip = () => "Ryzen 5 2600"; GameCrashDialog.Mine = () => new List<Game> { new Game { Name = Star, Launcher = "Steam", Folder = game } };
                ReadyToPlay.Sounds = m => m ? new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("webcam", "Webcam"), new KeyValuePair<string, string>("headmic", "Headset microphone") } : new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("speakers", "Speakers"), new KeyValuePair<string, string>("headset", "Headset") }; ReadyToPlay.SoundNow = m => m ? "webcam" : "speakers"; ReadyToPlay.HdrNow = () => false; ReadyToPlay.BellNow = () => ReadyToPlay.Loud; ReadyToPlay.Sound = "headset"; ReadyToPlay.Mic = "headmic";
                Phone.Address = () => System.Net.IPAddress.Loopback; Phone.May = () => true; Phone.Wanted = 0; Phone.Read = () => new LiveNow { Fps = 142, Cpu = 41, Gpu = 88, Temp = 66, Mem = 52, GpuUsed = 6, GpuTotal = 12 }; var ids = new[] { "tips", "adid" }; ChangedBack.Past = () => ids.Select((id, i) => new HistoryEntry { Id = "z" + i, Title = Tweaks.Get(id).Name, UndoKind = "tweak", UndoData = id, When = now.AddDays(-20 + i) }).ToList(); ChangedBack.Now = t => false; ChangedBack.Starts = () => new List<StartupItem>(); ChangedBack.Windows = () => "26300.1";
                NetBlock.Rules = () => new List<string> { "v2.33|Action=Block|Active=TRUE|Dir=Out|App=" + game + @"\chat.exe|Name=" + NetBlock.Mark + "Old Chat [0001]|" }; NetBlock.Rights = () => true; NetBlock.FirewallOn = () => true; int moved = 0; Icons.Screens = () => "1920x1080@0,0"; Icons.Tidy = () => false; Icons.Read = () => Enumerable.Range(0, 24).Select(i => new Icons.Icon_ { Name = "Zqxw " + i, X = 20 + i / 9 * 90 + (i < moved ? 300 : 0), Y = 20 + i % 9 * 100 }).ToList(); Icons.Remember(); moved = 7;
                var runs = Runs33(); foreach (var r in runs) r.Save(); back.Add(() => { foreach (var r in runs) if (File.Exists(r.File_)) File.Delete(r.File_); }); Func<bool, Worst.Facts_> worst = good => new Worst.Facts_ { Pc = f, Backup = "Zqxw", BackupSev = good ? Sev.Good : Sev.Warn, Admins = good ? 2 : 1, Recovery = true, Locked = good ? 0 : 1 };
                then(new Dictionary<string, Func<Form>>
                {
                    { "record", () => new SessionDialog() }, { "compare", () => new TwoRunsDialog(PlaySession.All(), PlaySession.All()[0]) }, { "crash", () => new GameCrashDialog(Star) }, { "crash-steps", () => { using (var d = new GameCrashDialog(Star)) { Off(d); Until(() => d.Found.Count > 0, 8000); return d.Guide(); } } }, { "ready", () => new ReadyDialog() }, { "phone-off", () => new PhoneDialog() },
                    { "phone-on", () => { Phone.Set(true); return new PhoneDialog(); } }, { "worst", () => Worst.Make(worst(false)) }, { "changed-back", () => new ChangedBackDialog() }, { "block", () => new NetBlockDialog(null, null) }, { "block-one", () => new NetBlockDialog(game + @"\chat.exe", "Old Chat") }, { "error-code", () => new ErrorCodeDialog("0x80070005") }, { "error-none", () => new ErrorCodeDialog(null) },
                    { "icons", () => new IconsDialog() }, { "awake", () => new AwakeDialog() }, { "screen", () => { var d = new ScreenPickDialog(a, p); d.Set(350, "games", ""); return d; } }, { "laptop", () => new LaptopDialog(a, p) }, { "quiet", () => Quieter.Make(new Quieter.Now_ { F = f, Busy = "Cloud Sync", Load = 40, Gpu = 48, Fast = true }) }, { "news", () => new WhatsNewDialog() }
                });
            }
            finally { back.Reverse(); foreach (var b in back) try { b(); } catch (IOException) { } try { Directory.Delete(dir, true); } catch (IOException) { } }
        }

        static void SixthG() { Fifth((p, pcs) => WindowChecks33(p, pcs["2019"])); }

        static void WindowChecks33(PartList p, PcFacts f)
        {
            var bad = new List<string>(); var room = Ui.Room; int w = Ui.S(1024), h = Ui.S(540), n = 0; Ui.Room = x => new Rectangle(0, 0, w, h);
            try
            {
                Windows33(p, f, wins =>
                {
                    n = wins.Count; foreach (var win in wins) try
                    {
                        using (var d = win.Value())
                        {
                            Off(d); Finish(System.Threading.Tasks.Task.Delay(150)); d.PerformLayout(); if (d.Width > w || d.Height > h) bad.Add(win.Key + " is " + d.Width + "x" + d.Height);
                            foreach (var b in Inner(d).OfType<Button>().Where(x => x.Visible)) { bool scrolls = false; for (var q = b.Parent; q != null && q != d; q = q.Parent) { var sc = q as ScrollableControl; if (sc != null && sc.AutoScroll) scrolls = true; } if (!scrolls && !d.ClientRectangle.Contains(d.RectangleToClient(b.RectangleToScreen(b.ClientRectangle)))) bad.Add(win.Key + ": " + b.Text + " is out of sight"); }
                            foreach (var t in Inner(d).Where(x => x is TextBox || x is ComboBox).Where(x => x.Visible && string.IsNullOrEmpty(x.AccessibleName))) bad.Add(win.Key + ": a field without a name for screen readers"); bad.AddRange(Unreadable(d).Select(x => win.Key + ": " + x)); Look17(win.Key, d, bad); d.Close();
                        }
                    }
                    catch (Exception ex) { bad.Add(win.Key + ": " + ex.GetType().Name + " " + ex.Message); }
                });
            }
            finally { Ui.Room = room; }
            Check("246. The " + n + " new windows of 3.3 fit a small screen with every button in sight, and all text can be read" + Not(bad), bad.Count == 0 && n > 15);
        }
    }
}
