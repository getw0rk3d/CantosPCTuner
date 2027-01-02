using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCTuner
{
    // What the Gaming page looks at. Filled from the PC (Gaming.Read) or made up by the self-test.
    class GameInput
    {
        public bool Arm;
        public List<ScreenFacts> Screens = new List<ScreenFacts>();
        public List<RamStick> Ram = new List<RamStick>();
        public int Slots;
        public bool Laptop, OnBattery, Win11 = true;
        public bool? MouseAccel, GameMode, Recording, Hags, Vrr, Windowed;   // null = not set or not offered
        public string Plan;                                                  // the power plan's id
        public List<Upgrade> Parts;                                          // the advice for games from This PC → What can I upgrade?
    }

    // Gaming page: settings that quietly hold games back. Everything is read from Windows; nothing is measured in a game.
    static class Gaming
    {
        public const string PowerSaver = "a1841308-3541-4fab-bc81-f71556f20b4a";

        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(int action, int param, int[] v, int flags);

        // Windows' "Enhance pointer precision": two thresholds and whether it's on.
        public static int[] Mouse() { var v = new int[3]; return SystemParametersInfo(3, 0, v, 0) ? v : null; }
        public static string SetMouse(int[] v) { return SystemParametersInfo(4, 0, v, 3) ? null : new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message; }

        // "SwapEffectUpgradeEnable=1;VRROptimizeEnable=0;" → true, false, or null when it isn't in there.
        public static bool? Flag(string settings, string name)
        {
            var m = Regex.Match(settings ?? "", @"(?:^|;)\s*" + Regex.Escape(name) + @"\s*=\s*(\d)", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value != "0" : (bool?)null;
        }

        // The speed a memory stick is sold at, from its part number, for the makers that write it there. 0 when it doesn't say.
        // CMK32GX4M2D3600C18, F4-3600C16-8GTZ, F5-6000J3238F16G, UD5-6000: in full. KF436C18BB, BL8G36C16U4B, CP16G60C48U5: 36 = 3600.
        public static int SoldAs(string part)
        {
            string p = (part ?? "").Trim().ToUpperInvariant();
            var m = Regex.Match(p, @"^CM[A-Z0-9]+?[A-Z](\d{4})[A-Z]\d{2}|^F[345]-(\d{4})[A-Z]\d{2}|UD[45]-(\d{4})");
            if (m.Success)
            {
                int v = int.Parse(m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value);
                return v >= 1600 && v <= 9600 ? v : 0;
            }
            m = Regex.Match(p, @"^KF[345](\d{2})[CS]\d{2}|^(?:BL|CP)\d+G(\d{2})C\d{2}");
            if (!m.Success) return 0;
            int two = int.Parse(m.Groups[1].Value + m.Groups[2].Value);
            return two == 26 ? 2666 : two == 29 ? 2933 : two == 21 ? 2133 : two >= 16 && two <= 96 ? two * 100 : 0;
        }

        // Windows keeps its graphics switches for all games in one text: "SwapEffectUpgradeEnable=1;VRROptimizeEnable=0;".
        internal const string WindowedFlag = "SwapEffectUpgradeEnable"; internal static string DxRoot = @"Software\Microsoft\DirectX\UserGpuPreferences";   // the self-test uses its own key
        internal static string Dx
        {
            get { return Util.RegVal(RegistryHive.CurrentUser, RegistryView.Registry64, DxRoot, "DirectXUserGlobalSettings") as string; }
            set { using (var b = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64)) if (string.IsNullOrEmpty(value)) { using (var k = b.OpenSubKey(DxRoot, true)) if (k != null) k.DeleteValue("DirectXUserGlobalSettings", false); } else using (var k = b.CreateSubKey(DxRoot)) k.SetValue("DirectXUserGlobalSettings", value, RegistryValueKind.String); }
        }
        // The same text with one switch on or off, or without it (null). The others stay as they are.
        internal static string WithFlag(string text, string name, bool? on)
        {
            var l = (text ?? "").Split(';').Select(x => x.Trim()).Where(x => x.Length > 0).ToList(); int at = l.FindIndex(x => x.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase)); if (at >= 0) l.RemoveAt(at);
            if (on.HasValue) l.Insert(at >= 0 ? at : l.Count, name + "=" + (on.Value ? "1" : "0")); return l.Count == 0 ? "" : string.Join(";", l) + ";";
        }

        public static GameInput Read()
        {
            var facts = MyParts.With(ThisPc.Read()); bool asked;
            var i = new GameInput { Screens = facts.Screens, Ram = facts.Ram, Slots = facts.Slots };
            i.Laptop = Battery.Present();
            i.OnBattery = SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline;
            i.Win11 = Environment.OSVersion.Version.Build >= 22000; i.Arm = Util.Arm;
            var mouse = Mouse();
            i.MouseAccel = mouse == null ? (bool?)null : mouse[2] != 0;
            object gm = Util.RegVal(RegistryHive.CurrentUser, RegistryView.Registry64, @"Software\Microsoft\GameBar", "AutoGameModeEnabled");
            i.GameMode = !(gm is int) || (int)gm != 0;   // on unless it was switched off
            var rec = Tweaks.Get("gamedvr");
            i.Recording = rec == null ? (bool?)null : rec.IsOn() != true;
            var hags = Tweaks.Get("hags");
            i.Hags = hags == null ? (bool?)null : hags.IsOn();
            string dx = Dx;
            i.Vrr = Flag(dx, "VRROptimizeEnable"); i.Windowed = Flag(dx, WindowedFlag);
            i.Plan = Tweaks.ActiveScheme();
            try { i.Parts = new Adviser(facts, PartList.Newest(false, out asked), "games").All(); } catch (Exception ex) { Util.Log("Gaming: no advice about the parts: " + ex.Message); }
            return i;
        }

        static Finding F(Sev s, string title, string detail) { return new Finding(s, "Gaming", title, detail, null); }

        public static List<Finding> Judge(GameInput i)
        {
            var l = new List<Finding>();
            if (i.Arm) l.Add(F(Sev.Info, L.T("This PC has an ARM processor"), L.T("Games are made for Intel and AMD, so they run translated here, and slower. Some online games don't start at all, because of their protection. Look for the game at worksonwoa.com before you buy it.")));

            // Screens: Windows often leaves a fast screen at 60 Hz. One or two Hz apart is the same rate (59/60, 143/144).
            foreach (var s in i.Screens.Where(s => s.Hz > 1))
            {
                string name = !string.IsNullOrEmpty(s.Name) ? s.Name : i.Screens.Count > 1 ? L.F("Screen {0}", i.Screens.IndexOf(s) + 1) : L.T("The screen");
                if (s.MaxHz > s.Hz + 2 && s.MaxHz >= s.Hz * 1.08)
                    l.Add(F(i.Laptop && i.OnBattery ? Sev.Info : Sev.Warn, L.F("{0} runs at {1} Hz, but can do {2} Hz", name, s.Hz, s.MaxHz),
                        L.T("A higher refresh rate makes games and the mouse look smoother.")).WithFix("screens", "Set it"));
                else l.Add(F(Sev.Good, L.F("{0} runs at {1} Hz", name, s.Hz), L.F("The most it offers at {0} × {1}.", s.W, s.H)));
            }

            // Memory below the speed it's sold at: the memory profile in the BIOS is off. Some BIOSes report half the
            // speed (the clock instead of the transfers), which isn't a problem.
            var sticks = i.Ram.Where(r => r.Bytes > 0).ToList();
            int now = sticks.Select(r => r.Speed).Where(v => v > 0).DefaultIfEmpty(0).Min();
            var rates = sticks.Select(r => Math.Max(r.Rated, SoldAs(r.Part))).ToList();
            int rated = rates.Count > 0 && rates.All(v => v > 0) ? rates.Min() : 0;
            if (now > 0)
            {
                if (rated > 0 && now < rated * 0.95 && Math.Abs(now * 2 - rated) > rated * 0.03)
                    l.Add(F(i.Laptop ? Sev.Info : Sev.Warn, L.F("Memory runs at {0} MT/s, but it's made for {1}", now, rated),
                        i.Laptop ? L.T("Many laptops can't run it faster, so this may be normal.")
                                 : L.T("Turn on its profile in the BIOS (called XMP, EXPO or DOCP). It's a free speed-up in many games. If the PC becomes unstable afterwards, turn it off again.")));
                else l.Add(F(Sev.Good, L.F("Memory runs at {0} MT/s", now), rated > 0 ? L.T("That's its full speed.") : ""));
            }
            if (sticks.Count == 1 && i.Slots >= 2)
                l.Add(F(Sev.Info, "One memory stick", "Two matching sticks work side by side, which gives games more speed than one. Worth knowing if you ever add memory.").WithFix("go:memory", "See what fits").About(L.T("Memory")));

            // The parts themselves: what holds games back here, and where to see what fits.
            if (i.Parts != null)
            {
                var weak = i.Parts.Where(u => (u.Worth == Worth.Best || u.Worth == Worth.Good || u.NewPc) && (u.Key == "graphics" || u.Key == "processor" || u.Key == "memory" || u.Key == "drives")).ToList();
                foreach (var u in weak) if (!(u.Key == "memory" && l.Any(x => x.Fix == "go:memory"))) l.Add(F(Sev.Info, L.T(u.Part) + ": " + u.Short, u.Why).WithFix("go:" + u.Key, "See what fits").About(L.T(u.Part)));
                var card = i.Parts.FirstOrDefault(u => u.Key == "graphics"); if (card != null && card.Worth == Worth.Fine) l.Add(F(Sev.Good, L.T(card.Part) + ": " + card.Short, card.Have));
            }

            if (i.OnBattery) l.Add(F(Sev.Warn, "Running on battery", "Laptops slow the graphics and processor down on battery. Plug it in to play."));
            if (i.Plan == PowerSaver) l.Add(F(Sev.Warn, "The Power saver plan is on", "It slows the processor down.").WithFix("power-balanced", "Use Balanced"));

            if (i.GameMode.HasValue)
                l.Add(i.GameMode.Value ? F(Sev.Good, "Game Mode is on", "Games get priority, and Windows holds back updates and background work while you play.")
                                       : F(Sev.Info, "Game Mode is off", "With Game Mode on, games get priority and Windows holds back background work while you play.").WithFix("tweak:gamemode", "Turn on"));
            if (i.MouseAccel.HasValue)
                l.Add(i.MouseAccel.Value ? F(Sev.Info, "Mouse acceleration is on", "The pointer goes further when you move the mouse faster, which makes aiming less steady. Most people who play shooters turn it off. Leave it on if you like it or use a touchpad.").WithFix("tweak:mouse-accel", "Turn off")
                                         : F(Sev.Good, "Mouse acceleration is off", "The same hand movement always moves the pointer the same distance."));
            if (i.Hags.HasValue)
                l.Add(i.Hags.Value ? F(Sev.Good, "Hardware-accelerated GPU scheduling is on", "")
                                   : F(Sev.Info, "Hardware-accelerated GPU scheduling is off", "On modern graphics cards it can lower input lag, and some features (like frame generation) need it. Needs a restart.").WithFix("tweak:hags", "Turn on"));
            if (i.Recording.HasValue)
                l.Add(i.Recording.Value ? F(Sev.Info, "Game recording is on", "Xbox Game Bar can record clips while you play. If you don't use that, turning it off saves a little work. Win+Alt+G stops working then.").WithFix("tweak:gamedvr", "Turn off")
                                        : F(Sev.Good, "Game recording is off", "Xbox Game Bar doesn't record in the background."));

            // Two graphics settings Windows keeps in one text; it doesn't say whether this screen offers them.
            l.Add(i.Vrr == true ? F(Sev.Good, "Variable refresh rate is on", "The screen follows the game's frame rate, so there's less stutter and tearing.")
                                : F(Sev.Info, "Variable refresh rate isn't on in Windows", "It lets the screen follow the game's frame rate, for less stutter and tearing. Settings only shows the switch when your screen and graphics card can do it. G-SYNC and FreeSync also have a switch in the graphics card's own app.").WithFix("url:ms-settings:display-advancedgraphics", "Open Settings"));
            if (i.Win11)
                l.Add(i.Windowed == true ? F(Sev.Good, "Optimizations for windowed games are on", "Games in a window or borderless get lower delay.")
                                         : F(Sev.Info, "Optimizations for windowed games aren't on", "For DirectX 10 and 11 games played in a window or borderless: lower delay, and Auto HDR needs it.").WithFix("tweak:windowed", "Turn on"));
            return l.OrderByDescending(f => (int)f.Sev).ToList();
        }
    }

    // Gaming: a check-up of the settings that matter for games, and the games on this PC.
    partial class GamingPage : Page
    {
        readonly DataGridView gCheck, gGames;
        readonly Label summary;
        readonly TabStrip tabs;
        List<Finding> found = new List<Finding>();
        List<Game> games;
        readonly GameInput sample;
        readonly List<Game> sampleGames;
        const int ActCol = 3;

        public GamingPage(GameInput sample = null, List<Game> sampleGames = null) : base("Gaming", "The settings that quietly hold games back, and the games on this PC.")
        {
            this.sample = sample; this.sampleGames = sampleGames;
            // ---- Check-up ----
            var p0 = new Panel { BackColor = Theme.Bg };
            var bar = Ui.Toolbar();
            Act(bar, "Check again", Check, true, "Checking…");
            bar.Controls.Add(Ui.Btn("Graphics settings", (s, e) => Util.Open("ms-settings:display-advancedgraphics")));
            bar.Controls.Add(Ui.Btn("Game Mode settings", (s, e) => Util.Open("ms-settings:gaming-gamemode")));
            summary = new Label { UseMnemonic = false, Font = Theme.Bold, ForeColor = Theme.Text, Dock = DockStyle.Top, TextAlign = ContentAlignment.MiddleLeft }; Ui.Grow(summary, 30, 12);
            gCheck = Ui.Grid();
            var dot = Ui.Col(gCheck, "", 4);
            dot.AutoSizeMode = DataGridViewAutoSizeColumnMode.None; dot.Width = Ui.S(34); dot.SortMode = DataGridViewColumnSortMode.NotSortable;
            dot.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            dot.DefaultCellStyle.Font = new Font("Segoe UI", 12f);
            Ui.Tr(Ui.Col(gCheck, "What was checked", 34));
            Ui.Tr(Ui.Col(gCheck, "What to do / details", 54));
            var act = Ui.Tr(Ui.Col(gCheck, "Action", L.Es ? 16 : 13));
            act.DefaultCellStyle.Font = Theme.Bold;
            act.DefaultCellStyle.ForeColor = act.DefaultCellStyle.SelectionForeColor = Theme.Accent;
            act.SortMode = DataGridViewColumnSortMode.NotSortable;
            Ui.Wrap(gCheck, 1, 2);
            gCheck.CellClick += async (s, e) =>
            {
                var f = e.RowIndex >= 0 && e.ColumnIndex == ActCol ? gCheck.Rows[e.RowIndex].Tag as Finding : null;
                if (f != null && f.Fix == "recording") { SessionDialog.Open(this); return; }
                if (f != null && f.Fix == "screens") { ScreensDialog.Open(this); return; }
                if (f != null && f.Fix != null && f.Fix.StartsWith("go:")) { Main.Go("thispc:1", f.Item); return; }
                if (f != null && f.Fix != null && f.Sev != Sev.Good) await Run(L.F("Fixing: {0}…", f.Title), () => DoFix(f));
            };
            gCheck.CellMouseEnter += (s, e) => gCheck.Cursor = e.RowIndex >= 0 && e.ColumnIndex == ActCol && !string.IsNullOrEmpty(gCheck.Rows[e.RowIndex].Cells[ActCol].Value as string) ? Cursors.Hand : Cursors.Default;
            gCheck.MouseLeave += (s, e) => gCheck.Cursor = Cursors.Default;
            var hint = Ui.Hint("Click an Action to change it. Changes made here are listed in History, where you can undo them. \"Open Settings\" takes you to Windows' own page for it.");
            Ui.Layout(p0, gCheck, bar, summary, hint);

            // ---- My games ----
            var p1 = new Panel { BackColor = Theme.Bg };
            var bar1 = Ui.Toolbar();
            bar1.Controls.Add(Ui.Btn("Play", (s, e) => Play(), true));
            var runs = Ui.Btn("Will my games run?", async (s, e) => await Runs()); bar1.Controls.Add(runs); Guard(runs); bar1.Controls.Add(Ui.Btn("Will a game start here?", (s, e) => GameStartDialog.Open(this)));
            bar1.Controls.Add(Ui.Btn("Best settings", (s, e) => { var g = Ui.One<Game>(gGames); tuneFor = g == null ? null : g.Name; tabs.Select(2); }));
            bar1.Controls.Add(Ui.Btn("Why does it crash?", (s, e) => { var g = Ui.One<Game>(gGames); GameCrashDialog.Open(this, g == null ? null : g.Name); }));
            Act(bar1, "Refresh", LoadGames, false, "Looking for games…");
            var more = Ui.More("DLSS and FSR, another drive, sharing its settings, saved games, its folder and uninstalling it.", new Dictionary<string, Action>
            {
                { "Open folder", () => { var g = Ui.One<Game>(gGames); if (g == null) SetStatus("Select a game first."); else if (Directory.Exists(g.Folder ?? "")) Util.ShowInExplorer(g.Folder); else SetStatus("Its folder isn't known."); } },
                { "Clear its shader cache", async () => await Shaders() },
                { "Back up saved games", () => GameSavesDialog.Open(this, games ?? new List<Game>()) },
                { "DLSS and FSR in my games", () => GameTechDialog.Open(this) },
                { "Move a game to another drive", () => GameMoveDialog.Open(this) },
                { "Share my game settings", () => { var g = Ui.One<Game>(gGames); GameShareDialog.Open(this, g == null ? null : g.Name); } },
                { "Uninstall in its launcher", Uninstall },
            }); bar1.Controls.Add(more); Guard(more);
            gGames = Ui.Grid();
            Ui.Col(gGames, "Game", 34);
            Ui.Col(gGames, "Launcher", 13);
            var sz = Ui.Col(gGames, "Size", 11); sz.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            Ui.Tip(Ui.Col(gGames, "Last played", 14, "yyyy-MM-dd"), "From the launcher's own record on this PC. Epic, Xbox and some others don't keep one that can be read.");
            Ui.Col(gGames, "Folder", 34);
            Lookup.Attach(gGames, r => { var g = r.Tag as Game; return g == null ? null : new Lookup.Item { Name = g.Name, Path = g.Folder, Hint = L.T("game") }; });
            gGames.CellDoubleClick += (s, e) => { var g = e.RowIndex >= 0 ? gGames.Rows[e.RowIndex].Tag as Game : null; if (g != null && Directory.Exists(g.Folder ?? "")) Util.ShowInExplorer(g.Folder); };
            var hint1 = Ui.Hint("Games from Steam, Epic, Battle.net, Xbox and other launchers. Orange = not played in 6 months. Uninstalling happens in the game's own launcher, which asks first; saved games may only be on this PC, so check that they're in the cloud.");
            Ui.Layout(p1, gGames, bar1, hint1);

            tabs = new TabStrip(Body);
            tabs.Add("Check-up", p0);
            tabs.Add("My games", p1);
            tabs.Add("Best settings", pTune);
            tabs.Add("Faster PC", FasterTab());
            // After those four, so links to them keep their number.
            tabs.Add("While you play", RepairPage.Cards(() => Main, "boost", "record-game", "ready", "corner", "phone", "live"));
            tabs.Add("Tests", RepairPage.Cards(() => Main, "screens", "gpu-test", "speed", "ping", "pad", "motion"));
            tabs.Changed += i =>
            {
                Task t; if (Busy) return; if (i == 1 && games == null) t = Run("Looking for games…", LoadGames);
                if (i == 2) { if (tune == null) t = Run("Checking…", LoadTune); else { tune.Fresh(tuneFor); tuneFor = null; } }
                if (i == 3 && fast == null) t = Run("Checking…", LoadFast);
            };
            tuneFit.Tick += (s, e) => FitTune(); pTune.SizeChanged += (s, e) => { if (tune != null) { tuneFit.Stop(); tuneFit.Start(); } }; Disposed += (s, e) => tuneFit.Dispose();
        }

        public override void ShowTab(int i) { tabs.Select(i); }

        protected override void OnFirstShow() { var t = Run("Checking…", Check); }

        async Task Check()
        {
            Ui.Empty(gCheck, null);
            var i = sample ?? await Task.Run(() => Gaming.Read());
            found = Gaming.Judge(i); if (sample == null) try { found.InsertRange(0, await Task.Run(() => SlowerNow.Look(PlaySession.All(), DateTime.Now))); } catch (Exception ex) { Util.Log("Gaming: " + ex.Message); }
            Fill();
            SetStatus("");
        }

        void Fill()
        {
            gCheck.Rows.Clear();
            foreach (var f in found)
            {
                bool fix = f.Fix != null && f.Sev != Sev.Good;
                int r = gCheck.Rows.Add("●", f.Title, f.Detail, fix ? f.FixText : "");
                var row = gCheck.Rows[r];
                row.Tag = f;
                row.Cells[0].Style.ForeColor = row.Cells[0].Style.SelectionForeColor = Theme.For(f.Sev);
            }
            if (gCheck.Rows.Count > 0) gCheck.ClearSelection();
            Ui.Empty(gCheck, "Windows didn't answer. Press Check again.", false);
            int warn = found.Count(f => f.Sev >= Sev.Warn), info = found.Count(f => f.Sev == Sev.Info); bool part = found.Any(f => f.Sev == Sev.Info && f.Fix != null && f.Fix.StartsWith("go:")); string more = part ? Util.Plural(info, "thing", "things") : Util.Plural(info, "setting", "settings");
            summary.Text = warn > 0 ? L.F("{0} slowing games down, and {1} to consider.", Util.Plural(warn, "thing is", "things are"), more)
                         : info > 0 ? L.F(part ? "No setting slows games down. {0} to consider, if you want to." : "Nothing slows games down. {0} to consider, if you want to.", more) : L.T("Everything here is set well for games.");
            summary.ForeColor = warn > 0 ? Theme.Warn : Theme.Good;
        }

        async Task DoFix(Finding f)
        {
            if (f.Fix == "screens") { ScreensDialog.Open(this); return; }
            if (f.Fix.StartsWith("url:")) { Util.Open(f.Fix.Substring(4)); SetStatus("Windows' own settings page is open. Press Check again when you're done."); return; }
            string err, done;
            if (f.Fix == "power-balanced")
            {
                if (!Ask("Switch to the Balanced power plan?\n\nYou can undo it in History.")) return;
                err = await Task.Run(() => Tweaks.SetPowerPlan(Tweaks.BalancedGuid, "Balanced", "Gaming"));
                done = L.T("Switched to the Balanced power plan");
            }
            else
            {
                var t = Tweaks.Get(f.Fix.Substring(6));
                if (t == null) return;
                if (t.Admin && !Util.IsAdmin) { Tell(L.F("\"{0}\" needs administrator rights. Use \"Restart as administrator\" at the bottom left.", L.T(t.Name))); return; }
                if (!Ask(L.F("{0}?\n\n{1}\n\nYou can undo it in History.", L.T(t.Name), L.T(t.Desc)))) return;
                err = await Task.Run(() => Tweaks.Set(t, true, "Gaming"));
                done = L.T(t.Name) + (t.After == "restart" ? " — " + L.T("restart the PC to finish") : "");
            }
            if (err != null) { Tell(L.F("That didn't work:\n\n{0}", err)); return; }
            await Check();
            SetStatus("✓ " + done + ". " + L.T("Undo it in History if you change your mind."));
        }

        async Task LoadGames()
        {
            Ui.Empty(gGames, null);
            games = sampleGames ?? await Task.Run(() => Games.All());
            gGames.Rows.Clear();
            var cut = DateTime.Now.AddMonths(-6);
            foreach (var g in games)
            {
                int i = gGames.Rows.Add(g.Name, g.Launcher, new Sz(g.Bytes), g.Played.HasValue ? (object)g.Played.Value : null, g.Folder);
                gGames.Rows[i].Tag = g;
                if (g.Played.HasValue && g.Played.Value < cut) gGames.Rows[i].Cells[3].Style.ForeColor = gGames.Rows[i].Cells[3].Style.SelectionForeColor = Theme.Warn;
            }
            if (gGames.Rows.Count > 0) gGames.ClearSelection();
            Ui.Empty(gGames, "No games were found on this PC.", false);
            var old = games.Where(g => g.Played.HasValue && g.Played.Value < cut).ToList();
            SetStatus(games.Count == 0 ? L.T("No games were found on this PC.")
                : L.F("{0}, {1}.", Util.Plural(games.Count, "game", "games"), Util.Size(games.Sum(g => Math.Max(0, g.Bytes)))) +
                  (old.Count > 0 ? " " + L.F("{0} not played in 6 months: {1}.", old.Count, Util.Size(old.Sum(g => Math.Max(0, g.Bytes)))) : ""));
        }

        // The same window as in This PC → What can I upgrade?
        async Task Runs()
        {
            if (Busy) return; PcFacts f = null; PartList p = null; bool asked = false;
            await Run("Checking…", async () => { var a = Task.Run(() => MyParts.With(ThisPc.Read())); var b = Task.Run(() => PartList.Newest(false, out asked)); f = await a; p = await b; SetStatus(""); });
            if (f != null && p != null && !IsDisposed) GamesDialog.Open(this, f, p);
        }

        // ---- Best settings ----
        readonly Panel pTune = new Panel { BackColor = Theme.Bg }; readonly Timer tuneFit = new Timer { Interval = 350 }; GameTuneDialog tune; string tuneFor; int tuneWide; PcFacts facts; PartList parts; List<Game> mine;
        internal GameTuneDialog Tune { get { return tune; } }

        async Task LoadTune()
        {
            if (tune != null) return; bool asked = false; string want = tuneFor; tuneFor = null; var a = Task.Run(() => sample != null ? ThisPc.Sample() : MyParts.With(ThisPc.Read())); var b = Task.Run(() => sample != null ? PartList.BuiltIn() : PartList.Newest(false, out asked)); var c = Task.Run(() => games ?? sampleGames ?? Games.List());
            facts = await a; parts = await b; mine = await c; if (IsDisposed) return; MakeTune(want); SetStatus("");
        }

        void MakeTune(string game)
        {
            var old = tune; tuneWide = CardDialog.WideFor(pTune, 560, 1010); tune = new GameTuneDialog(facts, parts, mine, game, tuneWide); pTune.SuspendLayout(); if (old != null) { pTune.Controls.Remove(old); old.Dispose(); } tune.Into(pTune); pTune.ResumeLayout(true);
        }

        // The window got wider or narrower: made again to fit, for the same game.
        void FitTune() { if (tune == null || tune.Working) return; tuneFit.Stop(); if (!IsDisposed && pTune.Visible && Math.Abs(CardDialog.WideFor(pTune, 560, 1010) - tuneWide) > 12) MakeTune(tune.Name_); }

        // Only this one game's cache; the driver's own holds all games together and is under Cleaner.
        async Task Shaders()
        {
            var g = Ui.One<Game>(gGames); if (g == null) { SetStatus("Select a game first."); return; } if (Busy) return; List<string> l = null; long size = 0;
            await Run("Checking…", async () => { await Task.Run(() => { l = GameSaves.Shaders(g, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)); size = GameSaves.Size(l); }); SetStatus(""); }); if (l == null || IsDisposed) return;
            if (l.Count == 0 || size == 0) { SetStatus(L.F("{0} keeps no shader cache of its own. The graphics card's cache for all games is under Cleaner.", g.Name)); return; }
            if (!Ask(L.F("Clear the shader cache of {0}?\n\n{1}\n\nClose the game first. It builds the cache again, so the next start takes longer and it may stutter for a while.", g.Name, Util.Size(size)))) return; int left = 0;
            await Run("Clearing…", async () => { left = await Task.Run(() => GameSaves.Clear(l)); }); History.Add("Gaming", "Cleared a game's shader cache", g.Name, null); SetStatus(left == 0 ? L.F("Cleared: {0}.", Util.Size(size)) : L.F("Cleared, except {0} in use. Close the game and its launcher, then try again.", Util.Plural(left, "file", "files")));
        }

        void Play()
        {
            var g = Ui.One<Game>(gGames);
            if (g == null) { SetStatus("Select a game first."); return; }
            if (g.PlayUrl == null) { SetStatus(L.F("{0} can only be started from {1}.", g.Name, g.Launcher)); return; }
            Unelevated.Start(g.PlayUrl, "");   // as you, not as administrator
            SetStatus(L.F("{0} is starting {1}.", g.Launcher, g.Name));
        }

        void Uninstall()
        {
            var g = Ui.One<Game>(gGames);
            if (g == null) { SetStatus("Select a game first."); return; }
            if (g.Launcher == "Steam") { Unelevated.Start("steam://uninstall/" + g.Id, ""); SetStatus(L.F("Steam asks you about {0}.", g.Name)); }
            else if (g.Launcher == "Epic") { Unelevated.Start("com.epicgames.launcher://", ""); SetStatus(L.F("In Epic: Library → the three dots next to {0} → Uninstall.", g.Name)); }
            else if (g.Launcher == "Xbox") { Util.Open("ms-settings:appsfeatures"); SetStatus(L.F("Find {0} in this list to uninstall it.", g.Name)); }
            else Main.Go("programs:0", g.Name);
        }
    }
}
