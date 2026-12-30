using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // What a game's anti-cheat wants to have turned on. From the list of games, so it can be put right without a new version.
    class GuardInfo
    {
        public string Name, When, Url; public string[] Also = new string[0], Must = new string[0], Able = new string[0], May = new string[0];
        // Must: has to be on. Able: the PC has to be able to. May: asked for on some PCs only. Out of: boot, tpm, win11, hvci, iommu.
        internal static readonly string[] Known = { "boot", "tpm", "win11", "hvci", "iommu" };
        // Who's asked for it: for everybody (null), or only there. The words are ours, so they can be translated.
        internal static readonly string[][] Whens = { new[] { "online", "Online play" }, new[] { "ranked", "Ranked games and some lists" }, new[] { "top", "Only the highest ranked division" }, new[] { "cups", "Only tournaments" }, new[] { "secure", "Only servers marked “Secure”" }, new[] { "platform", "Everybody who plays through it" } };
        // The list may only name pages of the makers themselves, so a changed list can't send anybody somewhere else.
        static readonly string[] Homes = { "ea.com", "activision.com", "callofduty.com", "riotgames.com", "fortnite.com", "epicgames.com", "faceit.com", "facepunchstudios.com", "facepunch.com", "ubisoft.com", "garena.com", "playdeltaforce.com", "microsoft.com", "xbox.com", "steampowered.com", "battle.net", "blizzard.com" };
        internal static string Page(string url)
        {
            Uri u; if (url == null || url.Length > 300 || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out u) || u.Scheme != "https" || !u.IsDefaultPort || u.UserInfo.Length > 0) return null; string host = u.IdnHost.ToLowerInvariant(); return Homes.Any(h => host == h || host.EndsWith("." + h, StringComparison.Ordinal)) ? u.AbsoluteUri : null;
        }
        internal static string Who(string when) { var w = Whens.FirstOrDefault(x => x[0] == when); return L.T(w == null ? "Everybody" : w[1]); }
    }

    // What this PC has of it. null: Windows doesn't say.
    class GuardState
    {
        public bool? Boot, Tpm, Hvci, Iommu, Uefi; public bool Win11; public bool OldChip;
        internal bool? Has(string what) { return what == "boot" ? Boot : what == "tpm" ? Tpm : what == "win11" ? Win11 : what == "hvci" ? Hvci : what == "iommu" ? Iommu : null; }
        internal static string Name(string what) { return what == "boot" ? "Secure Boot" : what == "tpm" ? "TPM 2.0" : what == "win11" ? "Windows 11" : what == "hvci" ? L.T("Memory integrity") : "IOMMU"; }
    }

    static class GameStart
    {
        internal static Func<GuardState> Read = () =>
        {
            var s = new GuardState(); s.Boot = GamesDialog.Secured(); s.Uefi = ThisPc.StartsUefi();
            var t = Util.Wmi("SELECT Name, Status FROM Win32_PnPEntity WHERE PNPClass = 'SecurityDevices'").FirstOrDefault(o => (Util.Prop(o, "Name") ?? "").IndexOf("Trusted Platform", StringComparison.OrdinalIgnoreCase) >= 0); s.Tpm = t != null && !(Util.Prop(t, "Name") ?? "").Contains("1.2") && (Util.Prop(t, "Status") ?? "OK").Equals("OK", StringComparison.OrdinalIgnoreCase);
            s.Win11 = Environment.OSVersion.Version.Build >= 22000; var g = Util.Wmi("SELECT AvailableSecurityProperties, SecurityServicesRunning FROM Win32_DeviceGuard", @"root\Microsoft\Windows\DeviceGuard").FirstOrDefault();
            if (g != null) { var can = g["AvailableSecurityProperties"] as uint[]; var on = g["SecurityServicesRunning"] as uint[]; if (on != null) s.Hvci = on.Contains(2u); if (can != null) s.Iommu = can.Contains(3u); }
            return s;
        };

        internal enum Say_ { Yes, Maybe, Not }
        // What's missing for this game, and how bad that is: Not when something it must have is off.
        internal static Say_ Judge(GuardInfo g, GuardState s, out List<string> missing)
        {
            missing = g.Must.Where(m => s.Has(m) != true).ToList(); if (missing.Count > 0) return missing.All(m => s.Has(m) == null) ? Say_.Maybe : Say_.Not;
            return Say_.Yes;
        }

        // One line per thing: what it is on this PC.
        internal static List<Finding> Facts_(GuardState s)
        {
            var l = new List<Finding>(); Action<Sev, string, string> say = (v, t, d) => l.Add(new Finding(v, "Games", t, d, null));
            if (s.Boot == true) say(Sev.Good, L.T("Secure Boot is on"), ""); else if (s.Uefi == false) say(Sev.Warn, L.T("Secure Boot can't be turned on yet"), L.T("Windows starts the old way here (legacy BIOS). The drive has to be changed over first: the steps say how.")); else say(Sev.Warn, L.T("Secure Boot is off"), L.T("It's a switch in the BIOS."));
            if (s.Tpm == true) say(Sev.Good, L.T("TPM 2.0 is on"), ""); else say(Sev.Warn, L.T("No TPM 2.0 is on"), L.T("PCs from about 2016 on have one, but it's often switched off in the BIOS: fTPM on AMD, PTT on Intel."));
            if (!s.Win11) say(Sev.Info, L.T("This is Windows 10"), L.T("Some of them ask for Windows 11.")); if (s.Hvci == false) say(Sev.Info, L.T("Memory integrity is off"), L.T("Only a few ask for it. It's in Windows Security, under Device security → Core isolation.")); return l;
        }

        internal static List<HandStep> Steps(PcFacts f, GuardState s, int locked)
        {
            var l = new List<HandStep>(); Action<string, string, string, string, Action<IWin32Window>> add = (id, t, d, b, o) => l.Add(new HandStep { Id = id, Title = L.T(t), Text = d, Button = b, Open = o }); var keys = RescueStick.KeysFor(f); string del = keys == null ? "Del / F2" : L.T(keys[1]); bool intel = (f.Cpu ?? "").IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0, amd = (f.Cpu ?? "").IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0;
            if (locked == 1 || locked == 3 || locked == 5) add("key", "Write down the BitLocker key", L.T("After a change like this Windows can ask for it. Sign in on the page, find this PC and write the 48 digits down on paper."), "Microsoft's page with the key", o => UpgradeTab.Browser("https://account.microsoft.com/devices/recoverykey"));
            add("copy", "Have a backup", L.T("Nothing should happen to your files. But if the PC doesn't start afterwards, you'll be glad to have one."), "Back up my files", o => CopyDialog.Open(o));
            if (s.Uefi == false) add("gpt", "Change the drive over to the new way", L.T("Windows has a program for it, called MBR2GPT. It keeps everything on the drive. Open the page and follow it to the letter: first “validate”, then “convert”. Only then turn UEFI on in the BIOS. If you don't feel sure about it, ask someone who does."), "Microsoft's page about it", o => UpgradeTab.Browser("https://learn.microsoft.com/windows/deployment/mbr-to-gpt"));
            add("bios", "Go into the BIOS", L.F("Restart and press {0} again and again. Or let Windows do it: Settings → System → Recovery → Advanced startup → Restart now, then Troubleshoot → Advanced options → UEFI Firmware Settings.", del), "Open Recovery in Settings", o => Util.Open("ms-settings:recovery"));
            if (s.Tpm != true) add("tpm", "Turn the TPM on", intel ? L.T("Look for “PTT” or “Intel Platform Trust Technology”, often under Security, Advanced or PCH-FW, and turn it on.") : amd ? L.T("Look for “fTPM”, “AMD CPU fTPM” or “Security Device Support”, often under Advanced, and turn it on.") : L.T("Look for “fTPM” (AMD) or “PTT” (Intel), often under Security or Advanced, and turn it on."), null, null);
            if (s.Boot != true) { add("csm", "Turn CSM off", L.T("“CSM” or “Legacy” lets old systems start, and Secure Boot doesn't work with it. It's under Boot. If the PC doesn't start any more afterwards, turn it back on: then the drive hasn't been changed over yet."), null, null); add("boot", "Turn Secure Boot on", L.T("Under Boot or Security. Choose “Windows UEFI mode” if it asks for a kind of system. If it says “not active” although it's on, look for “Restore factory keys” or “Install default keys” and choose that."), null, null); }
            add("save", "Save and look here again", L.T("F10 saves in nearly every BIOS. Back in Windows, open this window again: at the top it should say that both are on. If a game still complains, update the BIOS: with an old one, some games don't accept it."), "Update the BIOS", o => BiosGuide.Open(o)); return l;
        }
        internal static StepsDialog Make(PcFacts f, GuardState s, int locked) { return new StepsDialog("Turn on Secure Boot and the TPM", "bootSteps", L.T("Both are safe to have on, and Windows 11 wants them anyway. It takes 15 minutes. Each button only opens the right place. Print the steps: you can't see them in the BIOS."), Facts_(s).Where(x => x.Sev != Sev.Info).ToList(), Steps(f, s, locked)); }
        public static void Open(IWin32Window owner) { Facts.Then(owner, (f, locked) => { var s = Read(); using (var d = Make(f, s, locked)) d.ShowDialog(owner); }); }
    }

    // "Will this game start here?": games that refuse to start, or keep you out of a part, when something in the BIOS is off.
    class GameStartDialog : ListDialog
    {
        class Row { public GuardInfo G; public GameStart.Say_ Say; public List<string> Miss; public bool Mine; }
        readonly Label detail; readonly Button how, page; List<GuardInfo> all = new List<GuardInfo>(); internal GuardState Pc; List<Game> mine = new List<Game>(); DateTime day;
        internal static Func<GameList> Source = () => { bool asked; return GameList.Newest(PartList.Newest(false, out asked), Settings.CheckUpdates); };
        public static void Open(IWin32Window owner) { using (var d = new GameStartDialog(true)) d.ShowDialog(owner); }

        internal GameStartDialog(bool start) : base("Will this game start here?", 860, 680, "Some online games only start when Secure Boot, the TPM and other protections are on. This list says which, and whether they'd start on this PC. Look before you buy one.", null, null)
        {
            Ui.Col(grid, "Game", 28); Ui.Col(grid, "On this PC", 24); Ui.Col(grid, "It needs", 28); Ui.Col(grid, "Who is asked for it", 28); Ui.Wrap(grid, 0, 1, 2, 3);
            detail = Wide("", Theme.Base, Theme.Text, 8, 0); detail.MinimumSize = new Size(0, Ui.S(84)); body.Controls.Add(detail); body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            how = Ui.Btn("How do I turn them on?", (s, e) => GameStart.Open(this), true); foot.Controls.Add(how); page = Ui.Btn("The maker's page about it", (s, e) => { var r = Picked<Row>(); if (r != null && r.G.Url != null) UpgradeTab.Browser(r.G.Url); }); foot.Controls.Add(page);
            grid.SelectionChanged += (s, e) => Details(); if (start) Shown += async (s, e) => await Fill();
        }

        internal async Task Fill()
        {
            Tell(Sev.Info, L.T("Checking…")); bar.Style = ProgressBarStyle.Marquee; bar.Visible = true;
            var a = Task.Run(() => GameStart.Read()); var b = Task.Run(() => Source()); var c = Task.Run(() => { try { return GamesDialog.Mine(); } catch (Exception ex) { Util.Log("Games: " + ex.Message); return new List<Game>(); } });
            Pc = await a; var list = await b; mine = await c; if (closing || IsDisposed) return; bar.Visible = false; all = list == null ? all : list.Guards; day = list == null ? DateTime.Now : list.Date; Show_();
        }

        void Show_()
        {
            var keys = new HashSet<string>(mine.Select(m => GameList.Key(m.Name))); var rows = new List<Row>(); foreach (var g in all) { var r = new Row { G = g }; r.Say = GameStart.Judge(g, Pc, out r.Miss); r.Mine = new[] { g.Name }.Concat(g.Also).Any(n => keys.Contains(GameList.Key(n))); rows.Add(r); }
            grid.Rows.Clear(); foreach (var r in rows.OrderByDescending(x => x.Mine).ThenBy(x => x.G.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                string say = r.Say == GameStart.Say_.Yes ? L.T("It starts") : r.Say == GameStart.Say_.Maybe ? L.T("Can't tell") : r.G.When == null || r.G.When == "platform" ? L.F("Not yet. Missing: {0}", List_(r.Miss)) : L.F("Only in part. Missing: {0}", List_(r.Miss));
                int i = grid.Rows.Add(r.G.Name + (r.Mine ? "  ·  " + L.T("on this PC") : ""), say, string.Join(", ", r.G.Must.Select(GuardState.Name)), GuardInfo.Who(r.G.When)); var row = grid.Rows[i]; row.Tag = r; var c = r.Say == GameStart.Say_.Yes ? Theme.Good : r.Say == GameStart.Say_.Maybe ? Theme.Muted : Theme.Warn; row.Cells[1].Style.ForeColor = row.Cells[1].Style.SelectionForeColor = c;
            }
            if (grid.Rows.Count > 0) grid.Rows[0].Selected = true; int no = rows.Count(r => r.Say == GameStart.Say_.Not); how.Visible = Pc.Boot != true || Pc.Tpm != true;
            Tell(no == 0 ? Sev.Good : Sev.Warn, string.Join("  ·  ", GameStart.Facts_(Pc).Where(x => x.Sev != Sev.Info).Select(x => x.Title)) + (no == 0 ? "" : "\n" + L.F(no == 1 ? "{0} game wouldn't start, or only in part." : "{0} games wouldn't start, or only in part.", no))); Details();
        }

        internal static string List_(IEnumerable<string> l) { return string.Join(", ", l.Select(GuardState.Name)); }

        void Details()
        {
            var r = Picked<Row>(); page.Enabled = r != null && r.G.Url != null; if (r == null || Pc == null) { detail.Text = ""; return; } var s = new List<string>();
            if (r.Say == GameStart.Say_.Not) s.Add(r.G.When == null ? L.F("{0} refuses to start until this is on: {1}.", r.G.Name, List_(r.Miss)) : L.F("{0} asks for this in one part only ({1}). Until it's on, you're kept out there: {2}.", r.G.Name, GuardInfo.Who(r.G.When), List_(r.Miss))); else if (r.Say == GameStart.Say_.Yes) s.Add(L.F("{0} finds everything it asks for on this PC.", r.G.Name));
            if (r.G.Able.Contains("hvci")) s.Add(L.T("The PC also has to be able to use “Memory integrity”. It doesn't have to be on.")); if (r.G.May.Length > 0) s.Add(L.F("On some PCs it asks for this too: {0}.", List_(r.G.May)));
            s.Add(L.F("As of {0}. The makers change this now and then. Whether the PC is fast enough is another question: “Will my games run?” answers that.", day.ToString("MMMM yyyy", L.Culture))); detail.Text = string.Join("\n", s);
        }
        internal string Detail { get { return detail.Text; } }
    }
}
