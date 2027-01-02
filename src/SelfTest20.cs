using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PCTuner
{
    // 259 to 273: what's new in 3.4. Every game, battery, stick, PC and report in here is made up, and nothing is sent or changed.
    static partial class SelfTest
    {
        static void SeventhChecks() { SeventhA(); SeventhB(); SeventhC(); SeventhD(); SeventhE(); SeventhF(); SeventhG(); }
        static void SeventhA() { Fifth((p, pcs) => { TechChecks(); MoveGameChecks(); ShareChecks(); }); }
        static void SeventhB() { Fifth((p, pcs) => { EaterChecks(); YearsChecks(); }); }
        static void SeventhC() { Fifth((p, pcs) => { StickChecks(); PicChecks(); CableChecks(); }); }
        static void SeventhD() { Fifth((p, pcs) => { NumberChecks(); BackupFirstChecks(); UndoAllChecks(); HomeChecks(pcs["2019"]); }); }
        static void SeventhG() { Fifth((p, pcs) => ReportChecks(pcs["2019"])); }
        static void SeventhE() { Fifth((p, pcs) => { HelpChecks34(); WordChecks34(); KindChecks(); }); }
        static void SeventhF() { Fifth((p, pcs) => WindowChecks34(pcs["2019"])); }

        static void Done34(int n, string what, List<string> bad) { Check(n + ". " + what + Not(bad), bad.Count == 0); }
        static Game Game34(string dir, string name, params string[] files) { string at = Path.Combine(dir, name); Directory.CreateDirectory(Path.Combine(at, "Bin")); foreach (var f in files) File.WriteAllText(Path.Combine(at, "Bin", f), "x"); return new Game { Name = name, Launcher = "Steam", Folder = at, Bytes = 20L << 30 }; }
        static List<Game> Tech34(string dir) { return new List<Game> { Game34(dir, "Star Harbor", "nvngx_dlss.dll", "nvngx_dlssg.dll", "amd_fidelityfx_dx12.dll"), Game34(dir, "Old Roads", "ffx_fsr2_api_x64.dll"), Game34(dir, "Blue Mile", "libxess.dll"), Game34(dir, "Night Shift", "nvngx_dlss.dll"), Game34(dir, "Paper Town", "other.dll"), new Game { Name = "Lost One", Launcher = "Epic" } }; }

        // 259. DLSS, FSR and XeSS by the files in a game's folder, and what each kind of card can do with them.
        static void TechChecks()
        {
            var bad = new List<string>(); Action<string, bool> must = (n, ok) => { if (!ok) bad.Add(n); }; string dir = Place32("tech"); var v = GameTech.Version; var list = GameTech.List; var cards = GameTech.Cards; try
            {
                GameTech.Version = f => f.Contains("Night") ? "3.7.10" : f.EndsWith("libxess.dll") ? "1.3.1" : "310.2.1"; var games = Tech34(dir); var l = games.Select(g => GameTech.Look(g, System.Threading.CancellationToken.None)).ToList();
                must("DLSS 4 with frames", l[0].Dlss == "4" && l[0].DlssFrames && l[0].Fsr == "3.1" && l[0].FsrFrames); must("FSR 2: " + l[1].Fsr, l[1].Fsr == "2" && !l[1].FsrFrames && l[1].Dlss == null); must("XeSS: " + l[2].Xess, l[2].Xess == "1.3"); must("DLSS 3: " + l[3].Dlss, l[3].Dlss == "3.7"); must("none", !l[4].Any && l[4].There && !l[5].There);
                Func<string, TechCard> c = n => TechCard.Of(new[] { n }); must("the cards", c("NVIDIA GeForce RTX 4070 SUPER").DlssFrames && c("NVIDIA GeForce RTX 3060").Dlss && !c("NVIDIA GeForce RTX 3060").DlssFrames && !c("NVIDIA GeForce GTX 1060 6GB").Dlss && !c("AMD Radeon RX 7800 XT").Dlss && c("AMD Radeon RX 9070 XT").Fsr4 && !TechCard.Of(new string[0]).Known && c("NVIDIA GeForce RTX 5090 Laptop GPU").DlssFrames);
                must("two cards: the strong one", TechCard.Of(new[] { "Intel(R) UHD Graphics 770", "NVIDIA GeForce RTX 3060" }).Dlss); Func<int, string, string> say = (i, n) => GameTech.Say(l[i], c(n)).Detail;
                must("an RTX 40", say(0, "NVIDIA GeForce RTX 4070").Contains(L.T("“Frame generation” works with your card too. It looks smoother, but use it only from about 60 pictures a second up."))); must("an RTX 30", say(0, "NVIDIA GeForce RTX 3060").Contains(L.T("The one from FSR works with your card."))); must("an AMD card takes FSR", say(0, "AMD Radeon RX 6600").StartsWith(L.T("Turn on FSR in the game's graphics settings, with “Quality” first. It works with every card.").Substring(0, 12)));
                must("only DLSS, and no RTX", GameTech.Say(l[3], c("NVIDIA GeForce GTX 1060")).Sev == Sev.Warn); must("names of versions", GameTech.DlssWord("2.5.1") == "2.5" && GameTech.DlssWord(null) == "" && GameTech.FsrWord("ffx_fsr3_x64.dll") == "3" && GameTech.FsrWord("amd_fidelityfx_upscaler_dx12.dll") == "4");
                GameTech.List = () => games; GameTech.Cards = () => new List<string> { "NVIDIA GeForce RTX 3060" }; using (var d = new GameTechDialog()) { Off(d); must("the window", Until(() => d.Found.Count == 6 && d.Answer.Contains("RTX 3060"), 8000)); must("its words: " + d.Answer, d.Answer == L.F("{0} of {1} games have one that works with {2}.", 4, 6, d.Card.Name)); d.Close(); }
                GameTech.List = () => new List<Game>(); using (var d = new GameTechDialog()) { Off(d); Finish(System.Threading.Tasks.Task.Delay(200)); must("no games", d.Found.Count == 0 && d.Answer == ""); d.Close(); }
            }
            catch (Exception ex) { bad.Add(ex.ToString()); }
            finally { GameTech.Version = v; GameTech.List = list; GameTech.Cards = cards; try { Directory.Delete(dir, true); } catch (IOException) { } } Done34(259, "DLSS and FSR in my games: read from the files, and the right advice for each kind of card", bad);
        }

        static List<BackupDrive> Drives34() { return new List<BackupDrive> { new BackupDrive { Root = @"C:\", Label = "Windows", Kind = "NVMe SSD", Free = 300L << 30, Total = 1000L << 30 }, new BackupDrive { Root = @"D:\", Label = "Data", Kind = "Hard disk", Free = 900L << 30, Total = 2000L << 30 } }; }

        // 260. Which game would load faster elsewhere. The move itself is “Move a folder”, which has its own tests.
        static void MoveGameChecks()
        {
            var bad = new List<string>(); Action<string, bool> must = (n, ok) => { if (!ok) bad.Add(n); }; string dir = Place32("games34"); var list = GameMove.List; var kind = GameMove.KindOf; var refuse = GameMove.Refuse; var drives = Mover.Drives; var go = GameMoveDialog.Mover_; try
            {
                var g = Game34(dir, "Star Harbor"); string root = Path.GetPathRoot(dir).ToUpperInvariant(); Func<string, long, string, long, List<BackupDrive>> two = (a, af, b, bf) => new List<BackupDrive> { new BackupDrive { Root = root, Kind = a, Free = af << 30, Total = 1000L << 30 }, new BackupDrive { Root = @"Q:\", Kind = b, Free = bf << 30, Total = 1000L << 30 } }; GameMove.KindOf = r => ""; GameMove.Refuse = at => null;
                Func<List<BackupDrive>, GamePlace> one = l => GameMove.Look(new List<Game> { g }, l)[0]; var p = one(two("Hard disk", 500, "SSD", 500)); must("from a hard disk to an SSD", p.Faster && p.To.Root == @"Q:\" && GameMove.Say(p).Sev == Sev.Warn); p = one(two("Hard disk", 500, "SSD", 20)); must("no room there", !p.Faster && GameMove.Say(p).Detail == L.T("It's on a hard disk, where games load slowly. No faster drive in this PC has room for it."));
                p = one(two("NVMe SSD", 500, "Hard disk", 500)); must("already fast", !p.Faster && !p.Idle && GameMove.Say(p).Sev == Sev.Good); p = one(two("SSD", 500, "NVMe SSD", 500)); must("SSD to a faster SSD: hardly a gain, so no advice", !p.Faster); g.Played = DateTime.Now.AddMonths(-9); p = one(two("SSD", 60, "Hard disk", 500)); must("not played for months, on a full drive", p.Idle && p.To != null); g.Played = DateTime.Now; p = one(two("SSD", 60, "Hard disk", 500)); must("played today", !p.Idle);
                GameMove.Refuse = at => "Zqxw"; p = one(two("Hard disk", 500, "SSD", 500)); must("one that can't be moved", !p.Faster && GameMove.Say(p).Detail == "Zqxw"); GameMove.Refuse = at => null; must("no folder", GameMove.Look(new List<Game> { new Game { Name = "Z" } }, two("SSD", 1, "SSD", 1))[0].Why != null);
                string from = null, to = null; GameMove.List = () => new List<Game> { g, new Game { Name = "Zqxw", Launcher = "Epic" } }; Mover.Drives = () => two("Hard disk", 500, "SSD", 500); GameMoveDialog.Mover_ = (o, a, b) => { from = a; to = b; }; using (var d = new GameMoveDialog()) { Off(d); must("the window: " + d.Answer, Until(() => d.Answer == L.F("{0} game would load faster from another drive.", 1), 8000)); var b = Inner(d).OfType<Button>().First(x => x.Text == L.T("Move…")); must("its button", b.Enabled); b.PerformClick(); must("opens the move with both ends", from == g.Folder && to == @"Q:\"); d.Close(); }
                Mover.Drives = () => two("SSD", 500, "SSD", 500).Take(1).ToList(); using (var d = new GameMoveDialog()) { Off(d); must("one drive only", Until(() => d.Answer == L.T("This PC has only one built-in drive, so there's nowhere to move a game to."), 8000)); d.Close(); }
            }
            catch (Exception ex) { bad.Add(ex.ToString()); }
            finally { GameMove.List = list; GameMove.KindOf = kind; GameMove.Refuse = refuse; Mover.Drives = drives; GameMoveDialog.Mover_ = go; try { Directory.Delete(dir, true); } catch (IOException) { } } Done34(260, "Move a game to another drive: which ones gain, which don't, and why", bad);
        }

        // 261. Settings as a text: it survives a chat, and nothing but a game's own steps comes in with it.
        static void ShareChecks()
        {
            var bad = new List<string>(); Action<string, bool> must = (n, ok) => { if (!ok) bad.Add(n); }; string dir = Place32("share34"); var list = GameShareDialog.List_; var clip = GameShareDialog.Clip; var put = GameShareDialog.Put; var cards = GameTech.Cards; string local = GameFile.Local; try
            {
                Func<string, string, Game> made = (name, text) => { string root = Path.Combine(dir, name); Directory.CreateDirectory(Path.Combine(root, "Zq" + name.Length, "Binaries")); string cfg = Path.Combine(dir, "Local", "Zq" + name.Length, "Saved", "Config", "WindowsClient"); Directory.CreateDirectory(cfg); File.WriteAllText(Path.Combine(cfg, GameFile.Name), text); return new Game { Name = name, Launcher = "Steam", Folder = root }; };
                GameFile.Local = Path.Combine(dir, "Local"); var g = made("Star Harbor", FileFull); string file = GameFile.Find(g.Folder); must("the made-up game's file", file != null); var f = GameFile.Read(file);
                var mine = SharedSet.Of(g.Name, f, "GeForce RTX 3060", "1920 × 1080, 144 Hz"); string t = mine.Text(); must("people can read it", t.Contains("Star Harbor") && t.Contains("RTX 3060") && t.Split('\n').Length > 8); var r = SharedSet.Read(t); must("and the program", r != null && r.Game == "Star Harbor" && r.Card == "GeForce RTX 3060" && r.Set == mine.Set && r.For("star harbor", f) && !r.For("Old Roads", f));
                int mark = t.IndexOf("[cantos-game:", StringComparison.Ordinal); string torn = "> hey, try this\r\n" + Regex.Replace(t.Substring(mark), ".{40}", "$0\r\n ") + "\r\nsee you"; must("torn by a chat", SharedSet.Read(torn) != null && SharedSet.Read(torn).Set == mine.Set); must("half of it", SharedSet.Read(t.Substring(0, t.Length - 20)) == null && SharedSet.Read("hello") == null && SharedSet.Read(null) == null);
                Func<string, SharedSet> evil = set => SharedSet.Read("[cantos-game:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Join("\n", "1", "Star Harbor", "ue", "x\u202Ey", "", set))) + "]"); var e = evil("x;sg.ShadowQuality=0;Path=C:\\x;../a=1;sg.TextureQuality=9999999;[Section]=1;sg.EffectsQuality=1;Evil Path=1"); must("a line too many", evil("x;sg.ShadowQuality=0\nEvil=1") == null); must("only steps are taken: " + (e == null ? "null" : e.Set), e != null && e.Set.Contains("sg.ShadowQuality=0") && !e.Set.Contains("Path") && !e.Set.Contains("..") && !e.Set.Contains("9999999") && !e.Set.Contains("Evil") && !e.Set.Contains("Section") && !e.Card.Contains("\u202E")); must("none that fits", evil("x;rm=-rf;a=b") == null);
                GameShareDialog.List_ = () => new List<Game> { g }; GameTech.Cards = () => new List<string> { "NVIDIA GeForce RTX 4060" }; string copied = null; GameShareDialog.Put = s => { copied = s; return true; }; using (var d = new GameShareDialog())
                {
                    Off(d); must("the window", Until(() => d.Now != null, 8000) && d.Answer == L.T("This is how it's set now.")); Inner(d).OfType<Button>().First(b => b.Text == L.T("Copy for a friend")).PerformClick(); must("copied", copied != null && SharedSet.Read(copied) != null && SharedSet.Read(copied).Card.Contains("4060"));
                    d.Take("hello"); must("not settings", d.Answer.StartsWith(L.T("There are no settings in it. Copy your friend's whole message, down to its last line, and try again."))); var theirs = new SharedSet { Game = "Star Harbor", Form = "ue", Card = "GeForce RTX 3060", Set = "friend;sg.ShadowQuality=1;sg.EffectsQuality=2;sg.TextureQuality=3" }; d.Take(theirs.Text()); must("two are different: " + string.Join(", ", d.Changes.Select(c => c.Key)), d.Changes.Count == 2 && d.UseButton.Enabled && d.Answer.Contains("3060"));
                    var before = File.ReadAllText(file); d.Use(); var now = GameFile.Read(file); must("used: " + d.Answer, now.Level["sg.ShadowQuality"] == 1 && now.Level["sg.EffectsQuality"] == 2 && now.Level["sg.TextureQuality"] == 3); var h = History.Load().OrderByDescending(x => x.When).FirstOrDefault(x => x.UndoKind == "gameset" && !x.Undone); must("History puts it back", h != null && History.Undo(h) == null && File.ReadAllText(file) == before);
                    d.Take(new SharedSet { Game = "Old Roads", Form = "ue", Set = "friend;sg.ShadowQuality=1" }.Text()); must("another game's", d.Answer.Contains("Old Roads")); d.Close();
                }
                GameShareDialog.List_ = () => new List<Game>(); using (var d = new GameShareDialog()) { Off(d); Finish(System.Threading.Tasks.Task.Delay(200)); must("no games", d.Now == null && d.Answer == ""); d.Close(); }
            }
            catch (Exception ex) { bad.Add(ex.ToString()); }
            finally { GameFile.Local = local; GameShareDialog.List_ = list; GameShareDialog.Clip = clip; GameShareDialog.Put = put; GameTech.Cards = cards; try { Directory.Delete(dir, true); } catch (IOException) { } } Done34(261, "Share my game settings: readable, survives a chat, takes only the game's own steps, and can be undone", bad);
        }

        static string Srum34()
        {
            var b = new StringBuilder("AppId, UserId, TimeStamp, OnBattery, ScreenOn, BatterySaverActive, LowPowerEpochActive, Foreground, InteractivityState, CPUEnergyConsumption, SocEnergyConsumption, DisplayEnergyConsumption, DiskEnergyConsumption, NetworkEnergyConsumption, MBBEnergyConsumption, OtherEnergyConsumption\r\n");
            Action<string, int, bool, string, long, long> row = (app, hours, on, state, cpu, show) => b.Append("\"" + app + "\", S-1-5-21-1, " + DateTime.UtcNow.AddHours(-hours).ToString("yyyy-MM-dd:HH:mm:ss.0000", System.Globalization.CultureInfo.InvariantCulture) + ", " + (on ? "TRUE" : "FALSE") + ", TRUE, FALSE, FALSE, " + (state == "Focus" ? "TRUE" : "FALSE") + ", " + state + ", " + cpu + ", 0, " + show + ", 0, 0, 0, 0\r\n");
            string chrome = @"\Device\HarddiskVolume999\Zq\Chrome\chrome.exe", drive = @"\Device\HarddiskVolume999\Zq, Inc\OneDrive.exe"; row(chrome, 3, true, "Focus", 18000000, 9000000); row(chrome, 4, true, "NotVisible", 3600000, 0); row(drive, 5, true, "NotVisible", 7200000, 0); row(chrome, 6, false, "Focus", 99000000, 0); row(chrome, 24 * 12, true, "Focus", 36000000, 0); row("!!svchost.exe!2026/01/01:00:00:00!0![WaaSMedicSvc]", 3, true, "NotVisible", 1800000, 0); return b.ToString();
        }
        static string Battery34(bool two = false)
        {
            Func<int, long, string> mark = (months, full) => "<HistoryEntry LocalStartDate=\"" + DateTime.Now.AddMonths(-months).AddDays(-7).ToString("s") + "\" LocalEndDate=\"" + DateTime.Now.AddMonths(-months).ToString("s") + "\" FullChargeCapacity=\"" + full + "\" DesignCapacity=\"50000\" CycleCount=\"0\"/>"; string one = "<Battery><Id>ZQ 1</Id><Manufacturer>ZQ</Manufacturer><Chemistry>LION</Chemistry><DesignCapacity>50000</DesignCapacity><FullChargeCapacity>36000</FullChargeCapacity><CycleCount>410</CycleCount></Battery>";
            return "<BatteryReport xmlns=\"http://schemas.microsoft.com/battery/2012\"><Batteries>" + one + (two ? one.Replace("ZQ 1", "ZQ 2") : "") + "</Batteries><RuntimeEstimates><FullChargeCapacity><Capacity>36000</Capacity><ActiveRuntime>PT3H20M</ActiveRuntime></FullChargeCapacity><DesignCapacity><Capacity>50000</Capacity><ActiveRuntime>PT4H40M</ActiveRuntime></DesignCapacity></RuntimeEstimates><History>" + string.Concat(Enumerable.Range(0, 9).Select(i => mark(24 - i * 3, 46000 - i * 1250))) + "</History></BatteryReport>";
        }

        // 262. What empties the battery, from a made-up list of Windows.
        static void EaterChecks()
        {
            var bad = new List<string>(); Action<string, bool> must = (n, ok) => { if (!ok) bad.Add(n); }; var csv = BatteryUse.Csv; var rep = BatteryUse.Report; var there = BatteryUse.There; var draw = BatteryUse.Draw; try
            {
                string t = Srum34(); var l = BatteryUse.Read(new StringReader(t), DateTime.Now.AddDays(-7), NetUse.Named); Func<string, Eater> e = n => l.FirstOrDefault(x => (x.Name + " " + x.Path).IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0); must("the browser: " + string.Join(" | ", l.Select(x => x.Name + " " + x.Front + "/" + x.Back)), e("chrome") != null && Math.Round(e("chrome").Front) == 5000 && Math.Round(e("chrome").Back) == 1000);
                must("a comma in its folder", e("onedrive") != null && Math.Round(e("onedrive").Back) == 2000 && e("onedrive").Front == 0); must("the screen", l.Any(x => x.Screen && Math.Round(x.Front) == 2500)); must("on the cable doesn't count", l.Sum(x => x.All) < 12000); must("it adds up", Math.Abs(l.Sum(x => x.Share) - 1) < 0.02); must("longer back", Math.Round(BatteryUse.Read(new StringReader(t), DateTime.Now.AddDays(-30), NetUse.Named).First(x => !x.Screen).Front) == 15000);
                must("advice", BatteryUse.Tip(e("chrome")) == L.T("Close tabs you don't need. Its settings have a mode that saves energy on battery.") && BatteryUse.Tip(e("onedrive")) == L.T("It copies files to the cloud. Pause it while you're on battery.") && BatteryUse.Tip(l.First(x => x.Screen)).Length > 20 && BatteryUse.Tip(new Eater { Name = "Zqxw", Front = 10, Back = 1, Share = 0.4 }) == "" && BatteryUse.Tip(new Eater { Name = "Zqxw", Front = 1, Back = 10, Share = 0.4 }).Length > 20);
                must("not its list", BatteryUse.Read(new StringReader("a,b\r\n1,2"), DateTime.Now, NetUse.Named) == null && BatteryUse.Read(new StringReader(""), DateTime.Now, NetUse.Named) == null); must("names", BatteryUse.Id("Zq.App_1.2.3.0_x64__8wekyb3d8bbwe") == "Zq.App_8wekyb3d8bbwe"); must("a time in words", BatteryUse.Hours(TimeSpan.FromMinutes(200)) == L.F("{0} h {1} min", 3, 20));
                BatteryUse.There = () => true; BatteryUse.Csv = () => t; BatteryUse.Report = () => Battery34(); BatteryUse.Draw = () => 12400; using (var d = new BatteryUseDialog()) { Off(d); must("the window", Until(() => d.Eaters.Count >= 3, 8000)); must("its words: " + d.Answer, d.Answer.Contains(12.4.ToString("0.#", L.Culture)) && d.Answer.Contains(L.F("With a new battery it would be {0}.", BatteryUse.Hours(TimeSpan.FromMinutes(280))))); d.Close(); }
                BatteryUse.There = () => false; using (var d = new BatteryUseDialog()) { Off(d); Finish(System.Threading.Tasks.Task.Delay(300)); must("no battery", d.Eaters.Count == 0 && d.Answer == ""); d.Close(); } BatteryUse.There = () => true; BatteryUse.Csv = () => null; BatteryUse.Report = () => null; BatteryUse.Draw = () => 0; using (var d = new BatteryUseDialog()) { Off(d); Finish(System.Threading.Tasks.Task.Delay(300)); must("Windows says nothing", d.Eaters.Count == 0); d.Close(); }
            }
            catch (Exception ex) { bad.Add(ex.ToString()); }
            finally { BatteryUse.Csv = csv; BatteryUse.Report = rep; BatteryUse.There = there; BatteryUse.Draw = draw; } Done34(262, "What empties my battery: adds up the hours on battery only, with advice that fits", bad);
        }

        // 263. The battery's years, and each maker's way to stop at 80%.
        static void YearsChecks()
        {
            var bad = new List<string>(); Action<string, bool> must = (n, ok) => { if (!ok) bad.Add(n); }; try
            {
                var p = BatteryPast.Parse(Battery34()); must("how long it lasts: " + p.Now + " " + p.New, p.Now.TotalMinutes == 200 && p.New.TotalMinutes == 280); must("a year costs: " + p.Yearly(), p.Yearly() > 8 && p.Yearly() < 12); must("nothing to read", BatteryPast.Parse(null).Yearly() <= 0 && BatteryPast.Parse("<x").Marks.Count == 0);
                Func<string, string, string> way = (m, o) => { var w = ChargeLimit.Of(m, o); return w == null ? null : w.App ?? "BIOS"; }; must("the makers", way("LENOVO", "82K2") == "Lenovo Vantage" && way("ASUSTeK COMPUTER INC.", "") == "MyASUS" && way("Dell Inc.", "XPS") == "Dell Power Manager" && way("HP", "EliteBook") == "BIOS" && way("Micro-Star International Co., Ltd.", "") == "MSI Center" && way("Microsoft Corporation", "Surface Laptop") == "Surface" && way("Acer", "") == "Acer Care Center" && way("Framework", "") == "BIOS" && way("Zqxw", "Zqxw 1") == null && way(null, null) == null);
                must("a chip's name isn't a maker's", way("Zqxw", "Chipset 5") == null); foreach (var w in ChargeLimit.Ways) must("no words for " + w.Maker, w.Steps.Length > 30 && (L.Es == (L.T(w.Steps) != w.Steps)));
                using (var d = new BatteryYearsDialog(true, "LENOVO", "82K2", Battery34())) { Off(d); string all = string.Join("\n", Inner(d).Select(c => c.Text)); must("the window", all.Contains(L.F("It still holds {0}% of what it held when it was new.", 72)) && all.Contains("410") && d.Say_.StartsWith("Lenovo Vantage")); must("when it's down to 60", all.Contains(L.F("It loses about {0}% a year.", Math.Round(p.Yearly())))); d.Close(); }
                using (var d = new BatteryYearsDialog(true, "Zqxw", "", Battery34(true))) { Off(d); must("two batteries", string.Join("\n", Inner(d).Select(c => c.Text)).Contains("ZQ 2")); d.Close(); } using (var d = new BatteryYearsDialog(false, "Zqxw", "", null)) { Off(d); must("none", string.Join("\n", Inner(d).Select(c => c.Text)).Contains(L.T("The tool is for laptops and tablets. Open it there."))); d.Close(); }
            }
            catch (Exception ex) { bad.Add(ex.ToString()); } Done34(263, "Make the battery last more years: its wear in plain words, and the way of each maker", bad);
        }

        // A stick in memory. It keeps only each block's first numbers: the rest follows from those.
        class Stick34 : Flash
        {
            public long Real = long.MaxValue, Full = long.MaxValue, Gone = long.MaxValue; public bool Wraps; public readonly HashSet<long> Broken = new HashSet<long>(); public long Wrote; readonly Dictionary<long, ulong[]> has = new Dictionary<long, ulong[]>(); readonly ulong[] a = new ulong[StickRun.Block / 8]; public int Shut;
            public override void Write(long n, byte[] b) { if (n >= Full) throw new IOException("full", unchecked((int)0x80070070)); if (n >= Gone) throw new IOException("gone"); Wrote++; if (n >= Real && !Wraps) return; has[Wraps ? n % Real : n] = new[] { BitConverter.ToUInt64(b, 0), BitConverter.ToUInt64(b, 8) }; }
            public override bool Read(long n, byte[] b) { ulong[] v; if (!has.TryGetValue(Wraps ? n % Real : n, out v)) { Array.Clear(b, 0, b.Length); return true; } StickTest.Make(a, (long)v[0], v[1]); Buffer.BlockCopy(a, 0, b, 0, b.Length); if (Broken.Contains(n)) b[70000] ^= 1; return true; }
            public override void Dispose() { Shut++; }
        }

        // 264. Real sticks, fakes of both kinds, broken and unplugged ones: all in memory, no drive is written to.
        static void StickChecks()
        {
            var bad = new List<string>(); Action<string, bool> must = (n, ok) => { if (!ok) bad.Add(n); }; var open = StickTest.Open_; var free = StickTest.Free; var plug = StickTest.Plugged; long pace = StickTest.Pace; var drives = StickTest.Drives; var ask = StickDialog.Ask; try
            {
                StickTest.Pace = 32; StickTest.Plugged = r => true; StickTest.Free = r => (long)(232) << 20; Stick34 s = null; const long gb = 1L << 30; Func<Action<Stick34>, StickRun> run = set => { s = new Stick34(); set(s); StickTest.Open_ = r => s; var x = new StickRun(); StickTest.Go(@"Q:\", x); if (s.Shut != 1) bad.Add("not tidied up"); return x; };
                var good = run(x => { }); must("a real one: " + good.Good + " of " + good.Blocks, !good.Fake && good.Error == null && good.Blocks == 200 && good.Good == 200 && StickTest.Say(good, 0, gb).Sev == Sev.Good); var wrap = run(x => { x.Real = 70; x.Wraps = true; }); must("a fake that writes over its front: " + wrap.Real, wrap.Fake && wrap.Real == 70 && s.Wrote < 200 && StickTest.Say(wrap, 0, gb).Sev == Sev.Bad);
                var drop = run(x => x.Real = 90); must("a fake that forgets: " + drop.Real, drop.Fake && drop.Real == 90 && s.Wrote < 200); var late = run(x => x.Real = 70); must("a fake that ends in the last stretch: " + late.Real, late.Fake && late.Real == 70); var small = run(x => { x.Real = 195; }); must("one that's short by a little: " + small.Real + " " + small.Bad, small.FirstBad == 195 && StickTest.Say(small, 0, gb).Sev == Sev.Bad); var weak = run(x => { x.Broken.Add(17); x.Broken.Add(141); }); must("a broken one isn't a fake: " + weak.Bad, !weak.Fake && weak.Bad == 2 && StickTest.Say(weak, 0, gb).Title == L.F("It's damaged: {0} didn't come back right", Util.Size(2L << 20)));
                var full = run(x => x.Full = 150); must("full earlier than it said: " + full.Blocks, !full.Fake && full.Error == null && full.Blocks == 150 && full.Good == 150); StickTest.Plugged = r => s.Wrote < 50; var gone = run(x => x.Gone = 50); must("unplugged: " + gone.Error, !gone.Fake && gone.Error != null && StickTest.Say(gone, 0, gb).Sev == Sev.Warn); StickTest.Plugged = r => true; var stop = new StickRun { Stop = true }; StickTest.Open_ = r => new Stick34(); StickTest.Go(@"Q:\", stop); must("stopped at once", stop.Error == null && !stop.Fake && StickTest.Say(stop, 0, gb).Sev == Sev.Info);
                StickTest.Free = r => 10 << 20; var none = new StickRun(); StickTest.Go(@"Q:\", none); must("no room", none.Error == L.T("There's too little free space on it for a test.")); StickTest.Free = r => (long)232 << 20; StickTest.Open_ = r => { throw new UnauthorizedAccessException(); }; var shut = new StickRun(); StickTest.Go(@"Q:\", shut); must("locked", shut.Error != null && shut.Error.Contains("?"));
                StickTest.Open_ = open; string dir = Place32("stick"); StickTest.Free = r => 20L + 32 << 20; var real = new StickRun(); StickTest.Go(dir, real); must("with real files of 20 MB in the test's own folder: " + real.Good + " " + real.Error, real.Good == 20 && !real.Fake && !Directory.EnumerateFileSystemEntries(dir).Any()); Directory.CreateDirectory(Path.Combine(dir, "keep")); File.WriteAllText(Path.Combine(dir, "keep", "00001.tmp.txt"), "x"); StickTest.Clear(Path.Combine(dir, "keep")); must("foreign files stay", File.Exists(Path.Combine(dir, "keep", "00001.tmp.txt"))); Directory.Delete(dir, true);
                StickTest.Free = r => (long)232 << 20; StickTest.Drives = () => new List<BackupDrive> { new BackupDrive { Root = @"Q:\", Label = "ZQ 2TB", Kind = "USB drive", Free = 2000L << 30, Total = 2000L << 30 } }; StickTest.Open_ = r => s = new Stick34 { Real = 70, Wraps = true }; string asked = null; StickDialog.Ask = (o, q) => { asked = q; return true; }; using (var d = new StickDialog()) { Off(d); must("the window", Until(() => d.Now != null, 8000)); must("it ran", Clicked(d, d.Go) && asked != null && asked.Contains("Q:")); must("and says it: " + d.Said, d.Said == L.F("It's a fake: only about {0} of {1} are real", Util.Size(70L << 20), Util.Size(2000L << 30))); d.Close(); }
            }
            catch (Exception ex) { bad.Add(ex.ToString()); }
            finally { StickTest.Open_ = open; StickTest.Free = free; StickTest.Plugged = plug; StickTest.Pace = pace; StickTest.Drives = drives; StickDialog.Ask = ask; } Done34(264, "Is this USB stick real: finds both kinds of fakes early, and tells them from a broken or unplugged one", bad);
        }

        static Bitmap Words34(string text, int size) { var b = new Bitmap(900, 60 + 60 * text.Split('\n').Length); using (var g = Graphics.FromImage(b)) using (var f = new Font("Segoe UI", size)) { g.Clear(Color.White); g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; g.DrawString(text, f, Brushes.Black, 24, 24); } return b; }

        // 265. The words of a drawn picture. Without a reader in Windows (some servers), only the rest is tested.
        static void PicChecks()
        {
            var bad = new List<string>(); Action<string, bool> must = (n, ok) => { if (!ok) bad.Add(n); }; var langs = PicText.Languages; var read = PicText.Read; var clip = PicTextDialog.Clip; var pick = PicTextDialog.Pick; string dir = Place32("pic"), real = ""; try
            {
                must("codes", PicText.Codes("Error Ox8OO7OOO5: no, ex8007eees, øxCØ000142 (17), exceeded, example 0xC0000142") == "Error 0x80070005: no, 0x80070005, 0xC0000142 (17), exceeded, example 0xC0000142"); must("the fuller of two readings", PicText.Fuller(new List<string> { "Error", "abc" }, new List<string> { "Error 12", "ab" }).SequenceEqual(new[] { "Error 12", "abc" }) && PicText.Fuller(new List<string> { "a" }, new List<string> { "abcd", "e" }).Count == 2); must("line by line", PicText.Join(new List<string> { "one", "two" }, false) == "one\r\ntwo"); must("joined", PicText.Join(new List<string> { "This sentence goes on in the", "next line, and a divi-", "ded word too." }, true) == "This sentence goes on in the next line, and a divided word too."); must("a list stays one: " + PicText.Join(new List<string> { "Buy the following:", "• milk", "• bread" }, true).Replace("\r\n", "|"), PicText.Join(new List<string> { "Buy the following:", "• milk", "• bread" }, true).Split('\n').Length == 3);
                List<KeyValuePair<string, string>> have; try { have = PicText.Languages(); } catch (Exception ex) { have = new List<KeyValuePair<string, string>>(); real = ex.GetType().Name; } if (have.Count > 0) using (var b = Words34("Windows cannot find the printer\nError 0x80070005", 26)) { var l = PicText.Read(b, have[0].Key); string t = string.Join("\n", l ?? new List<string>()); must("read from a drawn picture: " + t.Replace("\n", " | "), l != null && l.Count == 2 && Regex.IsMatch(t, "Windows cannot find the printer", RegexOptions.IgnoreCase)); real = have[0].Key + (t.Contains("0x80070005") ? ", with its code" : ", without its code"); } else real = "no reader here " + real;
                string png = Path.Combine(dir, "a.png"); using (var b = Words34("Zqxw", 20)) b.Save(png, System.Drawing.Imaging.ImageFormat.Png); File.WriteAllText(Path.Combine(dir, "b.png"), "no picture"); using (var b = PicText.Load(png)) must("a file", b.Width == 900); PicText.Languages = () => new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("en-US", "English"), new KeyValuePair<string, string>("es-MX", "Español") }; PicText.Read = (b, tag) => tag == "es-MX" ? new List<string>() : new List<string> { "First line", "second line" };
                using (var d = new PicTextDialog())
                {
                    Off(d); Finish(System.Threading.Tasks.Task.Delay(200)); must("takes the file", Clicked(d, () => d.TakeFile(png)) && d.Box.Text == "First line\r\nsecond line"); must("its words: " + d.Said, d.Said == L.F("{0} found. Check it: 0 and O or 1 and l can be mixed up.", Util.Plural(2, "line", "lines"))); d.JoinTick.Checked = true; must("joins", d.Box.Text == "First line second line"); must("no picture", Clicked(d, () => d.TakeFile(Path.Combine(dir, "b.png"))) && d.Said == L.T("That file isn't a picture this program can open."));
                    Clicked(d, () => { Inner(d).OfType<ComboBox>().First().SelectedIndex = 1; return System.Threading.Tasks.Task.Delay(300); }); must("another language reads it again: " + d.Said, d.Said == L.T("No text found in it. Take a closer or sharper picture, with only the text in it.")); d.Close();
                }
                using (var shot = Words34("A", 20)) using (var d = new AreaPick(new Bitmap(shot), new Rectangle(-30000, -30000, 900, 120))) { d.Take(new Rectangle(10, 10, 3, 3)); must("too small a frame", d.Cut == null); d.Take(new Rectangle(800, 20, 500, 60)); must("cut at the edge", d.Cut != null && d.Cut.Width == 100 && d.Cut.Height == 60); d.Cut.Dispose(); }
                PicText.Languages = () => new List<KeyValuePair<string, string>>(); using (var d = new PicTextDialog()) { Off(d); Finish(System.Threading.Tasks.Task.Delay(200)); must("no reader", d.Said.Contains(L.T("Add a language"))); d.Close(); }
            }
            catch (Exception ex) { bad.Add(ex.ToString()); }
            finally { PicText.Languages = langs; PicText.Read = read; PicTextDialog.Clip = clip; PicTextDialog.Pick = pick; try { Directory.Delete(dir, true); } catch (IOException) { } } Done34(265, "Copy the text out of a picture (" + real + ")", bad);
        }

        // 266. The cable for a screen.
        static void CableChecks()
        {
            var bad = new List<string>(); Action<string, bool> must = (n, ok) => { if (!ok) bad.Add(n); }; try
            {
                Func<string, int, int, int, bool, bool, CableWay> best = (card, w, h, hz, hdr, tv) => CableNeed.Best(CableNeed.Ways(w, h, hz, hdr, CableNeed.Of(card)), tv); var c = best("GeForce RTX 4070 SUPER", 2560, 1440, 165, false, false); must("1440p 165", c.Cable == "DisplayPort 1.4 (DP8K)" && !c.Packed); c = best("GeForce RTX 4070", 3840, 2160, 120, true, true); must("a 4K TV at 120: " + c.Cable, c.Hdmi && c.Cable == "Ultra High Speed HDMI"); c = best("GeForce GTX 1060", 1920, 1080, 60, false, true); must("a plain TV: " + c.Cable, c.Cable == "High Speed HDMI");
                c = best("GeForce RTX 5080", 3840, 2160, 240, false, false); must("4K 240 on a 50: " + c.Cable + " " + c.Packed, c.Works && !c.Hdmi && c.Cable.Contains("2.1")); must("an old card can't", best("GeForce GTX 1060", 3840, 2160, 240, false, false) == null); c = best("GeForce RTX 3080", 3840, 2160, 144, false, false); must("4K 144 on a 30: " + c.Cable, c.Works); must("an unknown one", !CableNeed.Of("Zqxw 9").Sure && CableNeed.Of("Zqxw 9").Dp == 1.4);
                must("a TV by its name", CableNeed.Tv(new ScreenNow { Name = "LG TV", W = 3840, H = 2160 }) && !CableNeed.Tv(new ScreenNow { Name = "ZQ 27", W = 2560, H = 1440, Inches = 27 }) && !CableNeed.Tv(null)); var s = new ScreenNow { Name = "ZQ 27", W = 2560, H = 1440, BestW = 2560, BestH = 1440, Hz = 60, BestHz = 165, Says = 165, Link = 10, Inches = 27 };
                using (var d = new CableDialog(() => new List<ScreenNow> { s }, () => new List<string> { "NVIDIA GeForce RTX 4070 SUPER" }))
                {
                    Off(d); must("the window", Until(() => d.BestSays.Length > 0, 8000)); must("its words: " + d.BestSays + " / " + d.CardSays, d.BestSays == L.F("{0} cable", "DisplayPort 1.4 (DP8K)") && d.CardSays.Contains("RTX 4070 SUPER") && d.Which.Items.Count == 2); must("what it runs over now: " + d.NowSays, d.NowSays.Contains("60") && d.NowSays.Contains(L.F("Windows offers {0} Hz with the cable you have: turn that on first, under “Check my screens”.", 165)));
                    d.Which.SelectedIndex = 1; must("one to buy", d.Size_.Text == "2560 × 1440" && d.Rate_.Text == "144"); d.Tv_.Checked = true; must("a TV takes HDMI", d.Chosen != null && d.Chosen.Hdmi); d.Close();
                }
                using (var d = new CableDialog(() => { throw new InvalidOperationException("Zqxw"); }, () => new List<string>())) { Off(d); must("Windows says nothing", Until(() => d.BestSays.Length > 0, 8000) && d.CardSays == L.T("Windows didn't name the graphics card. This counts with sockets most have: DisplayPort 1.4 and HDMI 2.0.")); d.Close(); }
            }
            catch (Exception ex) { bad.Add(ex.ToString()); } Done34(266, "Which cable does my screen need: by size, rate and graphics card, also for a screen to buy", bad);
        }

        static List<HistoryEntry> Past34()
        {
            var now = DateTime.Now; Func<int, string, string, string, string, HistoryEntry> h = (days, area, title, kind, hint) => new HistoryEntry { Id = "zq" + days, When = now.AddDays(-days), Area = area, Title = title, Detail = "Zqxw", UndoKind = kind, UndoData = "zq" + days, Hint = hint };
            return new List<HistoryEntry> { h(1, "Tweaks", "Zqxw one", "tweak", ""), h(3, "Gaming", "Zqxw two", "gameset", ""), h(5, "Cleaner", "Zqxw three", "reg-folder", ""), h(6, "Uninstall", "Zqxw gone", "", "Install it again from the Microsoft Store"), h(8, "Settings", "Zqxw own", "", ""), h(9, "Tweaks", "Zqxw four", "service", ""), new HistoryEntry { Id = "zq10", When = now.AddDays(-10), Area = "Tweaks", Title = "Zqxw done", UndoKind = "tweak", Undone = true } };
        }

        // 267. Undo everything: with stand-ins, nothing on this PC is touched.
        // 274. Changes made right after each other: on many PCs the clock only moves on every 15 ms.
        static void NumberChecks()
        {
            var bad = new List<string>(); string file = History.FilePath, aside = file + ".n34"; bool had = File.Exists(file); if (had) { if (File.Exists(aside)) File.Delete(aside); File.Move(file, aside); }
            try
            {
                var made = new List<HistoryEntry>(); for (int i = 0; i < 120; i++) made.Add(History.Add("Zqxw", "change " + i, "", "zqxw", "x")); int twice = made.Count - made.Select(e => e.Id).Distinct().Count(); if (twice > 0) bad.Add(twice + " have the number of another one");
                foreach (var e in made) History.Done(e); int left = History.Load().Count(e => !e.Undone); if (left > 0) bad.Add(left + " can't be marked as undone");
                var dirs = new List<string>(); for (int i = 0; i < 40; i++) dirs.Add(History.NewBackupFolder()); if (dirs.Distinct().Count() < 40) bad.Add("one folder for two changes"); foreach (var d in dirs.Distinct()) Directory.Delete(d);
                // A history from before 3.4, where two did get the same number: the newest counts first, then the other.
                File.WriteAllText(file, "add\t77\t2026-12-01T10:00:00\tZqxw\tfirst\t\tzqxw\tx\t\nadd\t77\t2026-12-01T10:00:00\tZqxw\tsecond\t\tzqxw\tx\t\n"); History.Done(History.Load()[0]); var l = History.Load(); if (l.Count != 2 || !l[0].Undone || l[1].Undone) bad.Add("the newer of two with one number"); History.Done(l[1]); if (History.Load().Any(e => !e.Undone)) bad.Add("the older of two with one number");
            }
            finally { File.Delete(file); if (had) File.Move(aside, file); }
            Done34(274, "Changes made right after each other each have their own number, and all can be undone", bad);
        }

        // 275. A registry key is only deleted once its copy is really there.
        static void BackupFirstChecks()
        {
            var bad = new List<string>(); Action<string, bool> must = (n, ok) => { if (!ok) bad.Add(n); }; var real = History.Export; string sub = Key + @"\Zqxw34", inner = sub + @"\Inner"; int asked = 0; string dir = null, dir2 = null;
            Func<string, Leftover> left = s => new Leftover { Kind = "Registry", Hive = Microsoft.Win32.RegistryHive.CurrentUser, SubPath = s, Path = @"HKCU\" + s };
            try
            {
                Put(inner, "a", "b"); var said = new List<string>(); var o = new Held.Outcome(); History.Export = (k, f) => { asked++; return new ProcResult { Code = 1, Err = "ERROR: Unable to write to the file." }; };
                dir = Programs.RemoveLeftovers(new List<Leftover> { left(sub) }, said.Add, o); must("no copy, so it stays", Get(inner, "a") as string == "b" && o.Failed == 1 && asked == 5); must("and says so: " + said[0], said[0] == L.F("Skipped {0}: it couldn't be backed up first.", @"HKCU\" + sub));
                asked = 0; said.Clear(); o = new Held.Outcome(); History.Export = (k, f) => ++asked < 3 ? new ProcResult { Code = 1, Err = "ERROR: Unable to write to the file." } : real(k, f);
                dir2 = Programs.RemoveLeftovers(new List<Leftover> { left(sub), left(inner) }, said.Add, o); must("the third time it works", Get(inner, "a") == null && asked == 3 && o.Failed == 0 && Directory.GetFiles(dir2, "*.reg").Length == 1); must("one inside another is gone with it: " + said[1], said[1] == L.F("Already gone: {0}", @"HKCU\" + inner));
                asked = 0; string odd = Path.Combine(dir2, "odd.txt"); History.Export = (k, f) => { if (++asked > 1) return real(k, f); File.WriteAllText(f, "Windows Registry Editor Version 5.00\r\n\r\n[HKEY_CURRENT_USER\\Software\\Other]\r\n"); return new ProcResult(); }; must("another one's key isn't a copy", History.Backup(@"HKCU\" + Key, odd) && asked == 2 && !History.Holds(odd, @"HKCU\Software\Other") && !History.Holds(odd + "x", "HKCU")); File.Delete(odd);
                must("and back", History.ImportRegFolder(dir2) == null && Get(inner, "a") as string == "b");
            }
            finally { History.Export = real; using (var b = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.CurrentUser, Microsoft.Win32.RegistryView.Registry64)) b.DeleteSubKeyTree(sub, false); foreach (var d in new[] { dir, dir2 }) if (d != null) Directory.Delete(d, true); }
            Done34(275, "A registry key is only deleted once its copy is there, and a copy that fails is tried again", bad);
        }

        static void UndoAllChecks()
        {
            var bad = new List<string>(); Action<string, bool> must = (n, ok) => { if (!ok) bad.Add(n); }; var own = UndoAll.Own; var undo = UndoAll.Undo; var point = UndoAll.Point; var ask = UndoAllDialog.Ask; string file = History.FilePath, aside = file + ".was34"; bool had = File.Exists(file); try
            {
                if (had) { File.Delete(aside); File.Move(file, aside); } bool icon = true; UndoAll.Own = () => icon ? new List<UndoItem> { new UndoItem { Title = L.T("The icon by the clock"), Area = L.T("This program"), Off = () => { icon = false; return null; } } } : new List<UndoItem>(); var order = new List<string>(); UndoAll.Undo = e => { order.Add(e.Id); return e.Id == "zq3" ? "Zqxw can't" : null; }; UndoAll.Point = () => { order.Add("point"); return null; };
                List<HistoryEntry> not; var l = UndoAll.Find(Past34(), out not); must("five can, one can't: " + l.Count + " " + not.Count, l.Count == 5 && not.Count == 1 && not[0].Id == "zq6"); must("files are marked", l.Single(x => x.Files).Entry.Id == "zq5"); int n = UndoAll.Go(l, x => { }, () => false); must("newest first: " + string.Join(" ", order), n == 4 && order.SequenceEqual(new[] { "zq1", "zq3", "zq5", "zq9" }) && l.Single(x => x.Entry != null && x.Entry.Id == "zq3").State == "Zqxw can't"); order.Clear(); icon = true; l = UndoAll.Find(Past34(), out not); must("stops when told", UndoAll.Go(l, x => { }, () => order.Count >= 1) >= 1 && order.Count == 1);
                order.Clear(); icon = true; foreach (var h in Past34().AsEnumerable().Reverse().Where(h => !h.Undone)) History.Add(h.Area, h.Title, h.Detail, h.UndoKind, h.UndoData, h.Hint); UndoAll.Undo = e => { order.Add(e.Title); return null; }; int asked = 0; UndoAllDialog.Ask = (o, q) => { asked++; return asked > 1; };
                using (var d = new UndoAllDialog())
                {
                    Off(d); must("the window", Until(() => d.Items.Count == 5, 8000) && d.Not.Count == 1); must("No means no", Clicked(d, d.Go) && order.Count == 0 && asked == 1); d.PointTick.Checked = false; must("Yes", Clicked(d, d.Go) && asked == 2); must("only the ticked ones: " + string.Join(", ", order), order.Count == 3 && !order.Contains("Zqxw three") && !icon); must("its words: " + d.Answer, d.Answer.Contains(Util.Plural(4, "change", "changes")) && d.Answer.Contains(L.T("Restart the PC, so that all of it counts."))); d.Close();
                }
                File.Delete(file); icon = false; using (var d = new UndoAllDialog()) { Off(d); Finish(System.Threading.Tasks.Task.Delay(300)); must("nothing to undo", d.Items.Count == 0 && d.Answer == ""); d.Close(); }
            }
            catch (Exception ex) { bad.Add(ex.ToString()); }
            finally { UndoAll.Own = own; UndoAll.Undo = undo; UndoAll.Point = point; UndoAllDialog.Ask = ask; if (File.Exists(file)) File.Delete(file); if (had) File.Move(aside, file); } Done34(267, "Undo everything: newest first, files only when ticked, and it says what can't be put back", bad);
        }

        // 268. What a report holds, and that only what's on the screen is sent. A stand-in takes it: nothing goes online.
        static void ReportChecks(PcFacts pc)
        {
            var bad = new List<string>(); Action<string, bool> must = (n, ok) => { if (!ok) bad.Add(n); }; var post = Feedback.Post; var log = ReportDialog.Log_; try
            {
                var now = DateTime.Now; string t0 = now.AddHours(-1).ToString("yyyy-MM-dd HH:mm:ss"), old = now.AddDays(-9).ToString("yyyy-MM-dd HH:mm:ss"), text = t0 + "  Zqxw failed in C:\\Users\\Pat Doe\\x\r\n" + t0 + "  All is well\r\n" + old + "  Old error\r\nno date error\r\n"; var e = Feedback.Errors(text, now); must("only the last errors: " + e.Count, e.Count == 1 && e[0].Contains("Zqxw failed")); must("never more than twelve", Feedback.Errors(string.Concat(Enumerable.Repeat(t0 + "  error\r\n", 40)), now).Count == 12 && Feedback.Errors(null, now).Count == 0);
                string all = Feedback.Problem("It broke. Mail pat@example.com", "Windows: 11", e, null, new[] { "Pat Doe", "PATS-PC" }); must("nobody's name in it: " + all, !all.Contains("Pat Doe") && !all.Contains("pat@") && all.Contains("It broke.") && all.Contains("--- This PC")); must("not without end", Feedback.Problem(new string('x', 30000), null, null, null, new string[0]).Length == Feedback.Most);
                must("links", Feedback.Link("https://example.com/p1") && !Feedback.Link("javascript:alert(1)") && !Feedback.Link("file:///c:/x") && !Feedback.Link("https://a:b@example.com/") && !Feedback.Link("") && !Feedback.Link("example")); string part = Feedback.Part("power", " ZQ 750 Gold ", "https://example.com/zq750", "ZQ-750", new string[0]); must("a part: " + part.Replace("\n", " | "), part == "Part: power\nName: ZQ 750 Gold\nWindows says: ZQ-750\nPage: https://example.com/zq750"); must("about the PC", Feedback.Pc(pc).Contains("Processor: ") && !Feedback.Pc(pc).Contains(Environment.UserName + "\\"));
                string sent = null, err; Feedback.Post = b => { sent = b; return "{\"id\":\"AB12CD\"}"; }; must("sent", Feedback.Send("problem", "Zqxw", out err) == "AB12CD" && err == null && sent.Contains("\"kind\":\"problem\"") && sent.Contains("\"text\":\"Zqxw\"")); Feedback.Post = b => "<html>"; must("a strange answer", Feedback.Send("problem", "x", out err) == null && err != null); Feedback.Post = b => "{\"id\":\"<b>\"}"; must("a strange number", Feedback.Send("problem", "x", out err) == null); Feedback.Post = b => { throw new System.Net.WebException("Zqxw"); }; must("no internet", Feedback.Send("problem", "x", out err) == null && err == "Zqxw");
                must("only a safe address", Feedback.Url.StartsWith("https://", StringComparison.Ordinal)); ReportDialog.Log_ = () => text; Feedback.Post = b => { sent = b; return "{\"id\":\"AB12CD\"}"; }; sent = null; using (var d = new ReportDialog(false, null, null, null, () => pc))
                {
                    Off(d); must("the PC is in it", Until(() => d.All.Contains("--- This PC"), 20000)); must("too few words", !d.CanSend); d.Box_.Text = "The Check-up page stayed empty."; must("ready", d.CanSend && d.All.StartsWith(d.Box_.Text) && d.All.Contains("Zqxw failed") && !d.All.Contains("Pat Doe")); d.PcTick.Checked = d.LogTick.Checked = false; must("unticked", d.All == d.Box_.Text); string shown = d.All; must("it went", Clicked(d, d.Send) && sent != null); must("just what was shown", new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string, object>>(sent)["text"] as string == shown && sent.Length < shown.Length + 90); must("thanks: " + d.Said, d.Said.Contains("AB12CD") && !d.CanSend); d.Close();
                }
                Feedback.Post = b => { throw new System.Net.WebException("Zqxw"); }; using (var d = new ReportDialog(true, "ZQ 750", "power", "ZQ-750", null)) { Off(d); must("a part's window", Until(() => d.CanSend, 20000) && d.Kind_.Text == L.T("Power supply") && d.All.Contains("Name: ZQ 750")); d.Link_.Text = "nonsense"; must("a wrong page stays out", !d.All.Contains("nonsense")); must("when it fails: ", Clicked(d, d.Send) && d.Said.Contains("Zqxw") && d.CanSend); d.Close(); } must("kinds have names", ReportDialog.Kinds.All(k => !L.Es || L.T(k[1]) != k[1] || k[1] == "Monitor"));
            }
            catch (Exception ex) { bad.Add(ex.ToString()); }
            finally { Feedback.Post = post; ReportDialog.Log_ = log; } Done34(268, "Report a problem, and My part isn't in the list: without names, and exactly what was shown is sent", bad);
        }

        static HelpFile Home34(PcFacts f, int bad) { var l = new List<Finding>(); if (bad > 0) l.Add(new Finding(Sev.Bad, "Drive", "Zqxw is nearly full", "Zqxw", "cleaner")); if (bad > 1) l.Add(new Finding(Sev.Warn, "Start-up", "Zqxw starts slowly", "Zqxw", "startup")); return HelpFile.Of("", f, l, new List<StartupItem>(), new List<CrashEvent>(), new[] { "Zqname" }, 30, 2, false); }

        // 269. All my PCs: a folder for the test stands in for OneDrive.
        static void HomeChecks(PcFacts pc)
        {
            var bad = new List<string>(); Action<string, bool> must = (n, ok) => { if (!ok) bad.Add(n); }; string dir = Place32("home34"), was = Settings.Get("homePcs"); var name = HomePcs.Name; var cloud = HomePcs.Cloud; var make = HomePcs.Make; var ask = HomePcsDialog.Ask; var bin = HomePcsDialog.Bin; var look = HomePcsDialog.Look_; try
            {
                Settings.Set("homePcs", null); HomePcs.Cloud = () => dir; HomePcs.Name = () => "ZQ:DESK"; HomePcs.Make = l => Home34(pc, 1); must("off: writes nothing", HomePcs.Keep(new List<Finding>()) == null && !Directory.EnumerateFileSystemEntries(dir).Any()); must("a folder of its own", HomePcs.Use(dir) == null && HomePcs.Folder == Path.Combine(dir, HomePcs.Sub) && HomePcs.Use(HomePcs.Folder) == null && HomePcs.Folder == Path.Combine(dir, HomePcs.Sub)); must("no such drive", HomePcs.Use(@"?:\zq") != null);
                HomePcs.Folder = Path.Combine(dir, HomePcs.Sub); must("written", HomePcs.Keep(new List<Finding>()) == null && File.Exists(Path.Combine(HomePcs.Folder, "ZQ_DESK.html")) && Directory.GetFiles(HomePcs.Folder).Length == 1); string other = Path.Combine(HomePcs.Folder, "ZQ-LAPTOP.html"); File.WriteAllText(other, Home34(pc, 0).Html(), new UTF8Encoding(false)); File.SetLastWriteTime(other, DateTime.Now.AddDays(-20)); File.WriteAllText(Path.Combine(HomePcs.Folder, "notes.html"), "<html>mine</html>");
                var r = HomePcs.Read(HomePcs.Folder); must("two PCs, this one first: " + string.Join(", ", r.Select(x => x.Name)), r.Count == 2 && r[0].Mine && r[0].Name == "ZQ_DESK" && r[1].Days == 20); must("nobody's name", !File.ReadAllText(r[0].Path).Contains("Zqname")); string binned = null; HomePcsDialog.Ask = (o, q) => true; HomePcsDialog.Bin = p => { binned = p; File.Delete(p); return true; }; HelpFile seen = null; HomePcsDialog.Look_ = (o, h) => seen = h;
                using (var d = new HomePcsDialog(null)) { Off(d); must("the window", Until(() => d.Pcs.Count == 2, 8000)); must("its words: " + d.Answer, d.Answer == L.F("{0} of {1} needs something.", 1, 2) + " " + L.F("{0} not checked for two weeks.", 1)); Inner(d).OfType<Button>().First(b => b.Text == L.T("What to do there")).PerformClick(); must("opens it", seen != null); must("taken off", Clicked(d, d.Off) && binned != null && binned.EndsWith("ZQ_DESK.html") && d.Pcs.Count == 1); d.Close(); }
                Directory.Delete(HomePcs.Folder, true); must("folder gone", HomePcs.Keep(new List<Finding>()) != null); using (var d = new HomePcsDialog(null)) { Off(d); must("and it says so", Until(() => d.Answer == L.T("The folder isn't there right now. Is the other PC on, or OneDrive signed in?"), 8000)); d.Close(); } Settings.Set("homePcs", null); using (var d = new HomePcsDialog(null)) { Off(d); must("not set up", Until(() => d.Answer == L.T("First choose the folder."), 8000) && Inner(d).OfType<Button>().Any(b => b.Text == L.T("Use OneDrive") && b.Visible)); d.Close(); }
            }
            catch (Exception ex) { bad.Add(ex.ToString()); }
            finally { Settings.Set("homePcs", was); HomePcs.Name = name; HomePcs.Cloud = cloud; HomePcs.Make = make; HomePcsDialog.Ask = ask; HomePcsDialog.Bin = bin; HomePcsDialog.Look_ = look; try { Directory.Delete(dir, true); } catch (IOException) { } } Done34(269, "All my PCs: each one's last check in a shared folder, without anybody's name", bad);
        }

        // 270. Every tool is explained, in both languages, with the buttons' own names.
        static void HelpChecks34()
        {
            var bad = new List<string>(); var ids = new HashSet<string>(MyTools.All.Select(h => h.Id)); foreach (var h in MyTools.All) { if (!HelpText.Has(h.Id)) { bad.Add("no help: " + h.Id); continue; } var s = HelpText.Steps(h.Id); if (s.Count < 2 || s.Any(x => x.Length < 8 || x.Contains("[") || x.Contains("|"))) bad.Add("steps of " + h.Id); if (HelpText.Signs(h.Id).Count == 0) bad.Add("signs of " + h.Id); if (L.Es) foreach (var n in HelpText.Names(h.Id)) if (L.T(n) == n && !Regex.IsMatch(n, @"^[\w .]{1,10}$")) bad.Add("no Spanish for “" + n + "” in " + h.Id); }
            foreach (var r in HelpText.All) { if (!ids.Contains(r[0])) bad.Add("help without a tool: " + r[0]); if (r[2].Split('|').Length != r[3].Split('|').Length) bad.Add("steps differ: " + r[0]); } if (HelpText.All.Select(r => r[0]).Distinct().Count() != HelpText.All.Length) bad.Add("one twice");
            try { var t = MyTools.Get("cable"); using (var d = new HowDialog(t, true)) { Off(d); string all = string.Join("\n", Inner(d).Select(c => c.Text)); if (!all.Contains(HelpText.Steps("cable")[0]) || !Inner(d).OfType<Button>().Any(b => b.Text == L.T("Open it"))) bad.Add("its window"); Inner(d).OfType<Button>().First(b => b.Text == L.T("Open it")).PerformClick(); if (!d.Go) bad.Add("its button"); } using (var d = new CableDialog(() => new List<ScreenNow>(), () => new List<string>())) { Off(d); if (!Inner(d).OfType<Button>().Any(b => b.Text == "?")) bad.Add("no “?” in a tool's window"); if (HelpText.For(d.Text) != t) bad.Add("F1 doesn't know it"); d.Close(); } if (HelpText.Key(new Form { Text = "Zqxw" }, Keys.F1)) bad.Add("F1 in a foreign window"); if (!HelpText.Data().Contains("\"cable\"")) bad.Add("the web page's list"); } catch (Exception ex) { bad.Add(ex.ToString()); }
            Done34(270, "All " + ids.Count + " tools are explained, in both languages, by “?” and F1", bad);
        }

        // 271. The new tools are found by the words people type.
        static void WordChecks34()
        {
            var words = new Dictionary<string, string> { { "fake usb", "stick" }, { "memoria falsa", "stick" }, { "hdmi", "cable" }, { "ocr", "pic-text" }, { "captura", "pic-text" }, { "drain", "battery-use" }, { "80%", "battery-years" }, { "portatil", "battery-years" }, { "dlss", "game-tech" }, { "faster drive", "game-move" }, { "amigo", "game-share" }, { "family", "my-pcs" }, { "revertir", "undo-all" }, { "feedback", "report" }, { "bug", "report" }, { "missing", "part-missing" } }; var lost = new List<string>();
            using (var m = new MainForm { StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), ShowInTaskbar = false }) { var find = new Finder(m); foreach (var k in words) { var h = MyTools.Get(k.Value); string name = h == null ? "?" : L.T(h.Name); if (h == null || !find.Search(k.Key, 12).Any(s => s.Tool == k.Value || s.Text.TrimEnd('…') == name)) lost.Add(k.Key + " → " + k.Value); } } Done34(271, "Find a tool: the new ones of 3.4", lost);
        }

        // 272. On a Snapdragon PC it has to run as that PC's own kind of program, not translated. GitHub's test PCs say which they are.
        static void KindChecks()
        {
            var bad = new List<string>(); string kind = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString(), want = Environment.GetEnvironmentVariable("CANTOSPCTUNER_KIND"); if (IntPtr.Size != 8) bad.Add("not 64-bit"); if (!string.IsNullOrEmpty(want) && !want.Equals(kind, StringComparison.OrdinalIgnoreCase)) bad.Add("wanted " + want); if (!Util.Arm && !Util.Native) bad.Add("a normal PC called translated"); Done34(272, "Runs as " + kind + (Util.Arm ? " on an ARM PC" : ""), bad);
        }

        // Puts stand-ins in, hands the new windows over and puts everything back. Also for looking at pictures of them.
        internal static void Windows34(PcFacts f, Action<Dictionary<string, Func<Form>>> then)
        {
            string dir = Place32("wins34"), was = Settings.Get("homePcs"), file = History.FilePath, aside = file + ".w34"; bool had = File.Exists(file); var back = new List<Action>(); { var a = GameTech.Version; var b = GameTech.List; var c = GameTech.Cards; back.Add(() => { GameTech.Version = a; GameTech.List = b; GameTech.Cards = c; }); } { var a = GameMove.List; var b = GameMove.KindOf; var c = GameMove.Refuse; var d = Mover.Drives; back.Add(() => { GameMove.List = a; GameMove.KindOf = b; GameMove.Refuse = c; Mover.Drives = d; }); } { var a = GameShareDialog.List_; var b = GameFile.Local; back.Add(() => { GameShareDialog.List_ = a; GameFile.Local = b; }); }
            { var a = BatteryUse.Csv; var b = BatteryUse.Report; var c = BatteryUse.There; var d = BatteryUse.Draw; back.Add(() => { BatteryUse.Csv = a; BatteryUse.Report = b; BatteryUse.There = c; BatteryUse.Draw = d; }); } { var a = StickTest.Drives; var b = PicText.Languages; var c = PicText.Read; back.Add(() => { StickTest.Drives = a; PicText.Languages = b; PicText.Read = c; }); } { var a = UndoAll.Own; var b = ReportDialog.Log_; var c = Feedback.Post; var d = HomePcs.Name; back.Add(() => { UndoAll.Own = a; ReportDialog.Log_ = b; Feedback.Post = c; HomePcs.Name = d; }); }
            if (had) { if (File.Exists(aside)) File.Delete(aside); File.Move(file, aside); } back.Add(() => { if (File.Exists(file)) File.Delete(file); if (had) File.Move(aside, file); Settings.Set("homePcs", was); }); try
            {
                GameTech.Version = x => x.Contains("Night") ? "3.7.10" : x.EndsWith("libxess.dll") ? "1.3.1" : "310.2.1"; var games = Tech34(dir); GameTech.List = () => games; GameTech.Cards = () => new List<string> { "NVIDIA GeForce RTX 3060" }; string root = Path.GetPathRoot(dir).ToUpperInvariant(); GameMove.List = () => games; GameMove.KindOf = r => ""; GameMove.Refuse = at => null; games[1].Bytes = 84L << 30; games[2].Bytes = 7L << 30; Mover.Drives = () => new List<BackupDrive> { new BackupDrive { Root = root, Kind = "Hard disk", Free = 500L << 30, Total = 2000L << 30 }, new BackupDrive { Root = @"Q:\", Kind = "NVMe SSD", Free = 600L << 30, Total = 1000L << 30 } };
                string cfg = Path.Combine(dir, "Local", "Star", "Saved", "Config", "WindowsClient"); Directory.CreateDirectory(cfg); Directory.CreateDirectory(Path.Combine(dir, "Star Harbor", "Star", "Binaries")); File.WriteAllText(Path.Combine(cfg, GameFile.Name), FileFull); GameFile.Local = Path.Combine(dir, "Local"); GameShareDialog.List_ = () => games.Take(1).ToList(); string srum = Srum34(); BatteryUse.There = () => true; BatteryUse.Csv = () => srum; BatteryUse.Report = () => Battery34(); BatteryUse.Draw = () => 12400; StickTest.Drives = () => new List<BackupDrive> { new BackupDrive { Root = @"Q:\", Label = "2TB STICK", Kind = "USB drive", Free = 1999L << 30, Total = 2000L << 30 } };
                PicText.Languages = () => new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("en-US", "English (United States)") }; PicText.Read = (b, t) => new List<string> { "Windows cannot access the specified device,", "path, or file. You may not have the", "appropriate permissions to access the item." }; UndoAll.Own = () => new List<UndoItem> { new UndoItem { Title = L.T("The icon by the clock"), Area = L.T("This program"), Off = () => null } }; foreach (var t in new[] { "tips", "adid" }) History.Add("Tweaks", Tweaks.Get(t).Name, "", "tweak", t); History.Add("Uninstall", "Zqxw", "", "", "Install it again from the Microsoft Store");
                string log = DateTime.Now.AddHours(-2).ToString("yyyy-MM-dd HH:mm:ss") + "  Drivers: Windows Update failed: 0x8024402C\r\n"; ReportDialog.Log_ = () => log; Feedback.Post = b => { throw new InvalidOperationException("not in a test"); }; HomePcs.Name = () => "LIVING-ROOM"; Settings.Set("homePcs", null); HomePcs.Use(dir); File.WriteAllText(Path.Combine(HomePcs.Folder, "LIVING-ROOM.html"), Home34(f, 2).Html(), new UTF8Encoding(false)); File.WriteAllText(Path.Combine(HomePcs.Folder, "KIDS-LAPTOP.html"), Home34(f, 0).Html(), new UTF8Encoding(false)); string pic = Path.Combine(dir, "a.png"); using (var b = Words34("Zqxw", 20)) b.Save(pic, System.Drawing.Imaging.ImageFormat.Png);
                var s = new ScreenNow { Name = "Odyssey G5", W = 2560, H = 1440, BestW = 2560, BestH = 1440, Hz = 60, BestHz = 165, Says = 165, Link = 10, Inches = 27, HdrCan = true }; then(new Dictionary<string, Func<Form>>
                {
                    { "dlss", () => new GameTechDialog() }, { "move-game", () => new GameMoveDialog() }, { "share", () => new GameShareDialog() }, { "share-friend", () => { var d = new GameShareDialog(); d.Shown += async (o, e) => { for (int i = 0; i < 40 && d.Now == null; i++) await System.Threading.Tasks.Task.Delay(50); d.Take(new SharedSet { Game = "Star Harbor", Form = "ue", Card = "GeForce RTX 2060", Set = "friend;sg.ShadowQuality=1;sg.EffectsQuality=2;sg.FoliageQuality=0" }.Text()); }; return d; } },
                    { "battery-use", () => new BatteryUseDialog() }, { "battery-years", () => new BatteryYearsDialog(true, "LENOVO", "", Battery34()) }, { "stick", () => new StickDialog() }, { "pic-text", () => { var d = new PicTextDialog(); d.Shown += async (o, e) => { await System.Threading.Tasks.Task.Delay(120); await d.TakeFile(pic); }; return d; } }, { "cable", () => new CableDialog(() => new List<ScreenNow> { s }, () => new List<string> { "NVIDIA GeForce RTX 4070 SUPER" }) }, { "undo-all", () => new UndoAllDialog() },
                    { "report", () => { var d = new ReportDialog(false, null, null, null, () => f); d.Box_.Text = "The Check-up page stayed empty after I pressed Check this PC."; return d; } }, { "part", () => new ReportDialog(true, "Zephyr 750 Gold", "power", null, null) }, { "my-pcs", () => new HomePcsDialog(null) }, { "how", () => new HowDialog(MyTools.Get("stick"), true) }, { "news", () => new WhatsNewDialog() }
                });
            }
            finally { back.Reverse(); foreach (var b in back) try { b(); } catch (IOException) { } try { Directory.Delete(dir, true); } catch (IOException) { } }
        }

        // 273. All of them on a small screen.
        static void WindowChecks34(PcFacts f)
        {
            var bad = new List<string>(); var room = Ui.Room; int w = Ui.S(1024), h = Ui.S(540), n = 0; Ui.Room = x => new Rectangle(0, 0, w, h);
            try
            {
                Windows34(f, wins =>
                {
                    n = wins.Count; foreach (var win in wins) try
                    {
                        using (var d = win.Value())
                        {
                            Off(d); Finish(System.Threading.Tasks.Task.Delay(450)); d.PerformLayout(); if (d.Width > w || d.Height > h) bad.Add(win.Key + " is " + d.Width + "x" + d.Height);
                            foreach (var b in Inner(d).OfType<Button>().Where(x => x.Visible)) { bool scrolls = false; for (var q = b.Parent; q != null && q != d; q = q.Parent) { var sc = q as ScrollableControl; if (sc != null && sc.AutoScroll) scrolls = true; } if (!scrolls && !d.ClientRectangle.Contains(d.RectangleToClient(b.RectangleToScreen(b.ClientRectangle)))) bad.Add(win.Key + ": " + b.Text + " is out of sight"); }
                            foreach (var t in Inner(d).Where(x => x is TextBox || x is ComboBox).Where(x => x.Visible && string.IsNullOrEmpty(x.AccessibleName))) bad.Add(win.Key + ": a field without a name for screen readers"); bad.AddRange(Unreadable(d).Select(x => win.Key + ": " + x)); Look17(win.Key, d, bad); d.Close();
                        }
                    }
                    catch (Exception ex) { bad.Add(win.Key + ": " + ex.GetType().Name + " " + ex.Message); }
                });
            }
            catch (Exception ex) { bad.Add(ex.ToString()); } finally { Ui.Room = room; }
            Done34(273, "The " + n + " new windows of 3.4 fit a small screen with every button in sight, and all text can be read", bad);
        }
    }
}
