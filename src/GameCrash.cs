using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCTuner
{
    // "Why does this game crash?": what Windows and the game itself wrote down each time, put into plain words, and what to try first.
    static class GameCrash
    {
        internal const int Days = 90;
        internal static Func<int, List<CrashEvent>> Source = Crashes.Read; internal static Func<string> Chip = () => Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry64, @"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString") as string ?? "";   // the self-test puts stand-ins here

        // What was running in the game when it stopped. The first that fits counts.
        static readonly string[][] modules =
        {
            new[] { "driver", @"^(?:nvlddmkm|nvwgf2um|nvd3dum|nvoglv|nvoptix|nvgpucomp|nvngx|nvldumd|amdxx|amdxc|atidxx|atio6|amdvlk|amdkmdag|atikmdag|aticfx|igd|igc|igxel|ig\d+icd|intelocl)" },
            new[] { "overlay", @"discordhook|discord_|rtsshooks|gameoverlayrenderer|eosovr|overlay|owclient|ow-graphics|graphics-hook|medal|nahimic|sonicstudio|reshade|nvspcap|bdcam|fraps|specialk|xsplit|outplayed" },
            new[] { "cheat", @"^(?:easyanticheat|eos_?anticheat|beclient|bedaisy|battleye|vgc|vgk|faceit|punkbuster|gameguard)" }, new[] { "directx", @"^(?:d3d|dxgi|dxcore|dxil|directstorage|dstorage|vulkan-1)" }, new[] { "runtime", @"^(?:vcruntime|msvcp|msvcr|concrt|vcomp|mfc)" }, new[] { "sound", @"^(?:xaudio|audioses|mmdevapi|nahimic|a-volute|rtk|xinput|dinput|gameinput)" }
        };
        static readonly string[][] codes = { new[] { "drive", "0xC0000006" }, new[] { "lost", "0x887A0005" }, new[] { "lost", "0x887A0006" }, new[] { "lost", "0x887A0007" }, new[] { "lost", "0x887A0020" }, new[] { "chip", "0xC000001D" }, new[] { "chip", "0xC0000096" }, new[] { "runtime", "0xC000007B" }, new[] { "runtime", "0xC0000135" }, new[] { "runtime", "0xC0000142" }, new[] { "memory", "0xC0000017" }, new[] { "memory", "0xC000012D" } };
        // The same from what the game wrote itself.
        static readonly string[][] words =
        {
            new[] { "vram", @"out of video memory|video memory exhausted|E_OUTOFMEMORY.*(?:texture|resource)|VK_ERROR_OUT_OF_DEVICE_MEMORY" }, new[] { "lost", @"DXGI_ERROR_DEVICE|device (?:removed|hung|lost)|D3D device being lost|GPU (?:has )?crash|VK_ERROR_DEVICE_LOST|D3DDevice|LogD3D1[12]RHI.*(?:removed|hung)" }, new[] { "chip", @"decompress|oodle|zlib|corrupt.*pak" }, new[] { "memory", @"out of memory|ran out of memory|paging file" }, new[] { "directx", @"shader compil|pipeline state|PSO" }
        };

        internal static string Kind(CrashEvent e)
        {
            string s = Said(e); foreach (var w in words) if (s.Length > 0 && Regex.IsMatch(s, w[1], RegexOptions.IgnoreCase)) return w[0]; if (e.Kind == "hang") return "hang"; foreach (var c in codes) if (e.Code.Equals(c[1], StringComparison.OrdinalIgnoreCase)) return c[0]; foreach (var m in modules) if (Regex.IsMatch(e.Module ?? "", m[1], RegexOptions.IgnoreCase)) return m[0]; return "game";
        }
        static string Said(CrashEvent e) { return e.Detail == "while closing" || e.Detail == "from-41" ? "" : e.Detail ?? ""; }

        // The crashes of one game: its programs lie in its folder.
        internal static List<CrashEvent> Of(List<CrashEvent> all, string folder)
        {
            if (string.IsNullOrEmpty(folder)) return new List<CrashEvent>(); string at = folder.TrimEnd('\\') + "\\"; return all.Where(e => (e.Kind == "crash" || e.Kind == "hang" && e.Detail != "while closing") && (e.Path ?? "").StartsWith(at, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        // Unreal games keep a folder for every crash, with the reason in words. Only that one line and the time are read.
        internal static List<CrashEvent> Own(string folder, int days)
        {
            var l = new List<CrashEvent>(); try
            {
                string set = GameFile.Find(folder); if (set == null || Path.GetFileName(set) != GameFile.Name) return l; string dir = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(set))), "Crashes"); if (!Directory.Exists(dir)) return l;
                foreach (var d in new DirectoryInfo(dir).GetDirectories().Where(d => d.LastWriteTime > DateTime.Now.AddDays(-days)).OrderByDescending(d => d.LastWriteTime).Take(20)) { string f = Path.Combine(d.FullName, "CrashContext.runtime-xml"); if (!File.Exists(f) || new FileInfo(f).Length > 20000000) continue; var m = Regex.Match(File.ReadAllText(f), "<ErrorMessage>(.*?)</ErrorMessage>", RegexOptions.Singleline); string s = m.Success ? Regex.Replace(WebUtility.HtmlDecode(m.Groups[1].Value), @"\s+", " ").Trim() : ""; l.Add(new CrashEvent { When = d.LastWriteTime, Kind = "crash", App = "", Detail = s.Length > 160 ? s.Substring(0, 160) + "…" : s }); }
            }
            catch (Exception ex) { Util.Log("Why does it crash: " + ex.Message); } return l;
        }
        // The same crash from both sides is one.
        internal static List<CrashEvent> Together(List<CrashEvent> windows, List<CrashEvent> own)
        {
            var l = windows.Select(e => new CrashEvent { When = e.When, Kind = e.Kind, App = e.App, Path = e.Path, Version = e.Version, Module = e.Module, Code = e.Code, Detail = Said(e) }).ToList(); foreach (var o in own) { var same = l.FirstOrDefault(e => Math.Abs((e.When - o.When).TotalMinutes) <= 3 && Said(e).Length == 0); if (same != null) same.Detail = o.Detail; else if (!l.Any(e => Math.Abs((e.When - o.When).TotalMinutes) <= 3)) l.Add(o); } return l.OrderByDescending(e => e.When).ToList();
        }

        // Intel's 13th and 14th generation: many of the fast ones got unstable, which shows as exactly these crashes. A BIOS from the end of 2024 or later stops it.
        internal static bool Raptor(string chip) { return Regex.IsMatch(chip ?? "", @"i[579]-1[34]\d00(?:K|F|KF|KS|T)?\b|i[79]-1[34]\d\d0(?:H|HX)", RegexOptions.IgnoreCase); }

        internal static string Title(string kind) { return L.T(kind == "driver" ? "It stops in the graphics driver" : kind == "lost" ? "The graphics card stopped answering" : kind == "vram" ? "The graphics card's memory ran out" : kind == "overlay" ? "Another program that draws over the game gets in the way" : kind == "cheat" ? "It stops in its anti-cheat program" : kind == "directx" ? "It stops while drawing" : kind == "runtime" ? "A part of Windows that games need is missing or broken" : kind == "sound" ? "It stops in sound or controller parts" : kind == "drive" ? "A file of the game couldn't be read" : kind == "chip" ? "The processor got something wrong, or a file is broken" : kind == "memory" ? "The memory ran out" : kind == "hang" ? "It froze" : "It stops in the game itself"); }
        internal static string Text(string kind, string chip)
        {
            switch (kind)
            {
                case "driver": return L.T("Mostly the driver itself: another version often ends it. Overclocking or heat can look the same.");
                case "lost": return L.T("Mostly overclocking, heat, a driver, or a power supply that's too weak.");
                case "vram": return Raptor(chip) ? L.T("With this processor the message often means something else: Intel's 13th and 14th generation got unstable with older BIOS versions. Update the BIOS first.") : L.T("Lower the textures by a step or two, and close the browser before you play.");
                case "overlay": return L.T("Discord, Steam, recorders and counters draw into the game. Turn them off one after another.");
                case "cheat": return L.T("It checks the game's files and the drivers. A repair of it mostly helps.");
                case "directx": return L.T("Often a leftover from an older driver: clear the game's shader cache, then get a newer driver.");
                case "runtime": return L.T("The “Visual C++” parts. Installing them again takes two minutes.");
                case "sound": return L.T("Unplug headset and controller once, and try without the maker's sound program.");
                case "drive": return L.T("Check the game's files first. If it comes back, look at the drive's health.");
                case "chip": return Raptor(chip) ? L.T("Intel's 13th and 14th generation got unstable with older BIOS versions, and unpacking a game shows it first. Update the BIOS.") : L.T("Check the game's files. If it comes back, turn overclocking off, also the memory's XMP, and test the memory.");
                case "memory": return L.T("Close the browser and other programs before you play. More memory ends it for good.");
                case "hang": return L.T("It stopped answering, and Windows or you closed it. When it happens while loading, it's mostly the drive or a broken file.");
                default: return L.T("Mostly a mistake in the game or a broken file. Check its files, and look whether others have it since the last update.");
            }
        }

        // The answer for one game. pc: everything else Windows noted, for graphics driver resets and blue screens near the crashes.
        internal static List<Finding> Judge(string game, List<CrashEvent> l, List<CrashEvent> pc, string chip, DateTime now)
        {
            var o = new List<Finding>(); Action<Sev, string, string, string> say = (s, t, d, k) => o.Add(new Finding(s, "Game", t, d, null).About(k)); if (l.Count == 0) { say(Sev.Good, L.F("Windows noted no crash of {0} in the last {1} days", game, Days), L.T("If it still closes by itself without a message, it's mostly the game's own doing: its anti-cheat, its server or a sign-in. Its launcher or its status page then says more."), null); return o; }
            foreach (var g in l.GroupBy(Kind).OrderByDescending(g => g.Count()).Take(3)) say(g.Count() * 2 >= l.Count ? Sev.Warn : Sev.Info, Title(g.Key) + (l.Count > 1 ? " (" + L.F("{0} of {1} times", g.Count(), l.Count) + ")" : ""), Text(g.Key, chip), g.Key);
            int near = pc.Count(e => e.Kind == "gpu" && l.Any(c => Math.Abs((c.When - e.When).TotalMinutes) <= 3)); if (near > 0) say(Sev.Warn, L.T("The graphics driver started again just then"), L.T("So it isn't the game alone: the driver, heat, overclocking or the power supply."), "lost");
            int blue = pc.Count(e => e.Kind == "bluescreen"); if (blue > 0) say(Sev.Warn, L.F("Windows itself also stopped {0}", Util.Plural(blue, "time", "times")), L.T("See “Crashes and freezes” for the reason. What makes Windows stop makes games crash too."), "pc");
            if (l.Count >= 3 && l.All(e => e.When > now.AddDays(-14))) say(Sev.Info, L.T("It only began in the last two weeks"), L.T("What changed then? An update of the game or the driver, a new program or part. Take that back first."), "new"); return o;
        }

        // What to try, the likeliest first.
        internal static List<HandStep> Steps(Game g, List<Finding> why, string chip)
        {
            var l = new List<HandStep>(); var has = new HashSet<string>(why.Where(f => f.Item != null).Select(f => f.Item)); Action<string, string, string, string, Action<IWin32Window>> add = (id, t, d, b, open) => { if (l.All(s => s.Id != id)) l.Add(new HandStep { Id = id, Title = L.T(t), Text = L.T(d), Button = b, Open = open }); };
            Action files = () => { bool steam = g.Launcher == "Steam" && !string.IsNullOrEmpty(g.Id); add("files", "Check the game's files", steam ? "Steam compares every file and downloads the broken ones again. Your saved games stay." : g.Launcher == "Epic" ? "In the Epic launcher: Library, the three dots at the game, Manage, Verify. Your saved games stay." : g.Launcher == "Battle.net" ? "In Battle.net: the gear next to Play, Scan and Repair. Your saved games stay." : g.Launcher == "Xbox" ? "In the Xbox app: the three dots at the game, Manage, Files, Verify and repair. Your saved games stay." : g.Launcher == "Riot" ? "In the Riot client: the gear next to Play, then Repair. Your saved games stay." : "Its launcher has it in the game's menu, as “Verify” or “Repair”. Your saved games stay.", steam ? "Check in Steam" : null, o => Util.Open("steam://validate/" + g.Id)); };
            Action driver = () => { add("driver", "Get another driver for the graphics card", "A newer one if there is one. If the crashes began with an update, the one before it.", "Download drivers", o => StepsDialog.Leave(o, "thispc:2")); add("driver-clean", "If that isn't enough: put the driver in clean", "Takes everything of the old driver off first. Only when a newer one alone didn't help.", "Show me how", o => StepsDialog.Leave(o, "repair", "gpu-clean")); };
            Action calm = () => { add("clock", "Turn overclocking off", "Of the graphics card (MSI Afterburner and others), the processor and, for a test, the memory's XMP or EXPO in the BIOS. Many cards come overclocked: 50 MHz less in Afterburner is a good test.", null, null); add("heat", "Look at the temperatures while you play", "Over 85 °C the graphics card slows down, over 95 °C it switches off. Clean the dust from its fans.", "Counter in the corner", o => CornerDialog.Open(o)); };
            Action bios = () => { if (Raptor(chip)) add("bios", "Update the BIOS", "For Intel's 13th and 14th generation this is the first thing to do: a BIOS from the end of 2024 or later stops the damage. What's already damaged, Intel exchanges: the warranty is five years.", "Show me how", o => StepsDialog.Leave(o, "repair", "bios")); };
            if ((has.Contains("vram") || has.Contains("chip")) && Raptor(chip)) bios(); if (has.Contains("drive") || has.Contains("game") || has.Contains("chip") || has.Contains("hang") || has.Contains("cheat")) files();
            if (has.Contains("cheat")) add("cheat", "Repair its anti-cheat program", "In the game's folder, in “EasyAntiCheat” or “BattlEye”, there's a setup program: start it, pick the game and press Repair.", string.IsNullOrEmpty(g.Folder) ? null : "Open folder", o => Util.ShowInExplorer(g.Folder));
            if (has.Contains("overlay")) add("overlay", "Turn off what draws over the game", "Discord: Settings, Game Overlay. Steam: the game's Properties, General. GeForce or AMD: the overlay in their app. Also Overwolf, Medal, MSI Afterburner and the counter in the corner here.", null, null);
            if (has.Contains("runtime")) add("runtime", "Install the Visual C++ parts again", "From Microsoft's page: take both, x64 and x86, for 2015 to 2022.", "Open Microsoft's page", o => Util.Open("https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist"));
            if (has.Contains("vram")) add("textures", "Lower the textures by a step or two", "They fill the graphics card's memory, and nothing else does it as much. Ray tracing needs some too.", "Best settings", o => StepsDialog.Leave(o, "gaming:2")); if (has.Contains("memory")) add("memory", "Close other programs before you play", "Browsers take the most. “Game boost” closes them by itself when a game starts and opens them again after it.", "Game boost", o => BoostDialog.Open(o));
            if (has.Contains("driver") || has.Contains("lost") || has.Contains("directx")) { add("shaders", "Clear the game's shader cache", "The game builds it again, so the first start afterwards takes longer. On “My games”: pick the game, then “Clear its shader cache”.", "Open “My games”", o => StepsDialog.Leave(o, "gaming:1")); driver(); } if (has.Contains("lost") || has.Contains("driver") || has.Contains("chip") || has.Contains("pc")) calm();
            if (has.Contains("lost")) add("power", "Look at the power supply", "Two separate cables from it to the graphics card, not one with two plugs, and pushed in all the way. If it's old or smaller than the card's maker asks for, it can be the reason.", "See what fits", o => StepsDialog.Leave(o, "thispc:1", L.T("Power supply")));
            if (has.Contains("drive") || has.Contains("hang")) add("drive", "Look at the drive's health", "A drive that's dying shows in games first, because they read so much.", "Drive health", o => StepsDialog.Leave(o, "disk:3")); if (has.Contains("chip") || has.Contains("memory") || has.Contains("pc")) add("ram", "Test the memory", "Takes a restart and about half an hour. Save your work first.", "Check memory (RAM)", o => StepsDialog.Leave(o, "repair", "ram")); if (has.Contains("sound")) add("sound", "Try without headset and controller", "If it runs then, get their driver from the maker, or plug them in somewhere else.", null, null);
            files(); add("again", "Install the game again", "The last thing to try. Check first that your saved games are in the cloud or in a copy.", "Back up saved games", o => GameSavesDialog.Open(o, new List<Game> { g })); return l;
        }

        // One line for each crash: when, what Windows or the game wrote.
        internal static string Row(CrashEvent e) { string s = Said(e); return e.When.ToString("g", L.Culture) + ": " + (s.Length > 0 ? s : e.Kind == "hang" ? L.T("stopped responding") : L.F("in {0}", string.IsNullOrEmpty(e.Module) ? "?" : e.Module) + (string.IsNullOrEmpty(e.Code) ? "" : ", " + e.Code)); }
    }

    class GameCrashDialog : CardDialog
    {
        internal static Func<List<Game>> Mine = Games.List; internal readonly ComboBox pick; readonly Label says; readonly FlowLayoutPanel why, list; readonly Button steps, copy; List<Game> games = new List<Game>(); List<CrashEvent> pc = new List<CrashEvent>(); List<Finding> found = new List<Finding>(); List<CrashEvent> now = new List<CrashEvent>(); readonly string first;
        public static void Open(IWin32Window owner) { Open(owner, null); }
        public static void Open(IWin32Window owner, string first) { using (var d = new GameCrashDialog(first)) d.ShowDialog(owner); }

        internal GameCrashDialog(string first = null) : base("Why does this game crash?", 760)
        {
            this.first = first; var top = Part("Which game?", "Puts what Windows and the game wrote down at each crash into plain words, and says what to try first."); pick = Ui.Combo(420); pick.AccessibleName = L.T("Which game?"); pick.MaxDropDownItems = 18; pick.Enabled = false; Row(top, pick); says = Says(top); why = Part(null, null); why.Visible = false; list = Part("Each time", null); list.Visible = false;
            steps = Ui.Btn("What to try, step by step", (s, e) => Steps_(), true); copy = Ui.Btn("Copy as text", (s, e) => Lookup.Copy(AsText())); foot.Controls.Add(copy); steps.Enabled = copy.Enabled = false; Tell(says, Sev.Info, L.T("Reading…")); pick.SelectedIndexChanged += (s, e) => Show_(); Shown += async (s, e) => await Look(); Ready();
        }
        internal string Answer { get { return says.Text; } }
        internal List<Finding> Found { get { return found; } }
        internal Game Now { get { int i = pick.SelectedIndex; return i >= 0 && i < games.Count ? games[i] : null; } }

        internal async Task Look()
        {
            List<Game> g = null; List<CrashEvent> l = null; string err = null; try { await Task.Run(() => { g = Mine(); l = GameCrash.Source(GameCrash.Days); }); } catch (Exception ex) { err = ex.Message; } if (closing || IsDisposed) return; if (err != null) { Tell(says, Sev.Warn, err); return; }
            pc = l; games = g.Where(x => !string.IsNullOrEmpty(x.Folder)).OrderByDescending(x => GameCrash.Of(l, x.Folder).Count).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList(); if (games.Count == 0) { Tell(says, Sev.Info, L.T("No games were found on this PC.")); return; }
            foreach (var x in games) { int n = GameCrash.Of(l, x.Folder).Count; pick.Items.Add(x.Name + (n > 0 ? "  (" + Util.Plural(n, "crash", "crashes") + ")" : "")); } pick.Enabled = true; pick.SelectedIndex = Math.Max(0, first == null ? 0 : games.FindIndex(x => x.Name == first));
        }

        async void Show_()
        {
            var g = Now; if (g == null) return; string chip = null; var l = GameCrash.Of(pc, g.Folder); List<CrashEvent> own = null; await Task.Run(() => { own = GameCrash.Own(g.Folder, GameCrash.Days); chip = GameCrash.Chip(); }); if (closing || IsDisposed || g != Now) return; now = GameCrash.Together(l, own); found = GameCrash.Judge(g.Name, now, pc, chip, DateTime.Now); int n = now.Count;
            Tell(says, n == 0 ? Sev.Good : Sev.Info, n == 0 ? L.T("Nothing to worry about.") : L.F("{0} in the last {1} days, the last one on {2}.", Util.Plural(n, "crash", "crashes"), GameCrash.Days, now[0].When.ToString("g", L.Culture)));
            table.SuspendLayout(); foreach (var p in new[] { why, list }) { p.SuspendLayout(); foreach (var c in p.Controls.Cast<Control>().Skip(p == list ? 1 : 0).Where(c => c != steps).ToList()) { p.Controls.Remove(c); c.Dispose(); } p.Controls.Remove(steps); }
            Func<string, Font, Color, int, Label> line = (t, f, c, y) => new Label { UseMnemonic = false, Text = t, Font = f, ForeColor = c, AutoSize = true, MaximumSize = new Size(Inside, 0), BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(y), 0, 0) };
            foreach (var f in found) { why.Controls.Add(line(f.Title, Theme.Bold, f.Sev == Sev.Info ? Theme.Text : Theme.For(f.Sev), why.Controls.Count == 0 ? 0 : 10)); if (f.Detail.Length > 0) why.Controls.Add(line(f.Detail, Theme.Base, Theme.Text, 2)); } if (n > 0) { steps.Margin = new Padding(0, Ui.S(12), 0, 0); why.Controls.Add(steps); } foreach (var e in now.Take(12)) list.Controls.Add(line(GameCrash.Row(e), Theme.Base, Theme.Muted, 4));
            why.Visible = true; list.Visible = n > 0; steps.Enabled = n > 0; copy.Enabled = true; foreach (var p in new[] { why, list }) p.ResumeLayout(true); table.ResumeLayout(true);
        }

        internal StepsDialog Guide() { var g = Now; return new StepsDialog("What to try, step by step", "crash." + Regex.Replace(GameList.Key(g.Name), @"[^\p{L}\d]", ""), L.F("For {0}. After each step, play for a while before you go on, so you know what helped.", g.Name), found.Where(f => f.Item != null).Take(2).ToList(), GameCrash.Steps(g, found, GameCrash.Chip())); }
        void Steps_() { if (Now == null) return; using (var d = Guide()) { d.ShowDialog(this); } if (Application.OpenForms.OfType<MainForm>().Any() && closing) return; }
        internal string AsText() { return (Now == null ? "" : Now.Name) + "\r\n" + says.Text + "\r\n" + string.Join("\r\n", found.Select(f => "- " + f.Title + (f.Detail.Length > 0 ? ". " + f.Detail : ""))) + string.Concat(now.Take(12).Select(e => "\r\n  " + GameCrash.Row(e))); }
    }
}
