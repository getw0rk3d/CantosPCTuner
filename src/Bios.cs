using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PCTuner
{
    // "Update the BIOS": whether it's worth it on this PC, and how it's done on this very board, step by step. The program never
    // writes a BIOS itself: that's done with the maker's own tool, because a wrong file can leave a board dead.
    static class BiosGuide
    {
        // How each maker does it: pattern, the name of its tool, where that is (0: inside the BIOS, 1: a program in Windows), the ending of the file, and the way back when the board doesn't start.
        class Maker { public string Match, Tool, File, Back; public bool Windows; }
        static readonly Maker[] Makers =
        {
            new Maker { Match = @"\bdell\b|alienware", Tool = "Dell SupportAssist", File = ".exe", Windows = true }, new Maker { Match = @"\bhp\b|hewlett", Tool = "HP Support Assistant", File = ".exe", Windows = true }, new Maker { Match = "lenovo", Tool = "Lenovo Vantage", File = ".exe", Windows = true },
            new Maker { Match = "acer|gateway|packard bell", Tool = null, File = ".exe", Windows = true }, new Maker { Match = "surface|microsoft", Tool = "Windows Update", File = null, Windows = true },
            new Maker { Match = "asus", Tool = "EZ Flash", File = ".CAP", Back = "BIOS FlashBack" }, new Maker { Match = @"micro-star|\bmsi\b", Tool = "M-Flash", File = "", Back = "Flash BIOS Button" }, new Maker { Match = "gigabyte|aorus", Tool = "Q-Flash", File = "", Back = "Q-Flash Plus" }, new Maker { Match = "asrock", Tool = "Instant Flash", File = "", Back = "BIOS Flashback" }, new Maker { Match = "biostar", Tool = "BIOSTAR BIO-Flasher", File = "" }
        };
        static Maker Of(PcFacts f) { string who = ThisPc.Brand(f) != null ? ThisPc.Join(f.Maker, f.Model) : f.BoardMaker; return Makers.FirstOrDefault(m => Regex.IsMatch(who ?? "", m.Match, RegexOptions.IgnoreCase)); }

        // Some Intel processors of the 13th and 14th generation wear out with a BIOS from before autumn 2024: it gives them too much voltage.
        internal static bool Raptor(PcFacts f) { return f.Cpu != null && Regex.IsMatch(f.Cpu, @"i[579]-1[34]\d00(?:K|KF|KS|F)?\b", RegexOptions.IgnoreCase) && !Regex.IsMatch(f.Cpu, @"i5-1[34]4\d\d|i5-13500|i5-14500", RegexOptions.IgnoreCase); }

        internal static List<Finding> Look(PcFacts f, int locked)
        {
            var l = new List<Finding>(); Action<Sev, string, string> say = (s, t, d) => l.Add(new Finding(s, "BIOS", t, d, null)); string board = (ThisPc.Brand(f) != null ? ThisPc.Join(f.Maker, f.Model) : ThisPc.BoardName(f)).Trim(); say(Sev.Info, L.F("Your board: {0}", board.Length > 0 ? board : "?"), string.IsNullOrEmpty(f.Bios) ? "" : f.BiosDate.HasValue ? L.F("BIOS {0} from {1}", f.Bios.Trim(), f.BiosDate.Value.ToString("d", L.Culture)) : L.F("BIOS {0}", f.Bios.Trim()));
            double years = f.BiosDate.HasValue ? (DateTime.Now - f.BiosDate.Value).TotalDays / 365.25 : 0;
            if (Raptor(f) && f.BiosDate.HasValue && f.BiosDate.Value < new DateTime(2024, 10, 1)) say(Sev.Warn, L.T("This one should be updated"), L.T("Some Intel processors of the 13th and 14th generation wear out early with a BIOS from before October 2024, because it gives them too much voltage. A newer one stops that."));
            else if (!f.BiosDate.HasValue) say(Sev.Info, L.T("Windows doesn't say how old it is"), L.T("The maker's page lists the versions with their dates. Only update it when that page names something you need."));
            else if (years >= 2) say(Sev.Info, L.F("It's {0} years old. Update it if you have a reason", Math.Floor(years)), L.T("Good reasons: a new processor, memory that doesn't run well, crashes nobody can explain, or a security hole the maker names. “It's old” alone isn't one.")); else say(Sev.Good, L.T("It's recent"), L.T("Only update it when the maker's page names something you need."));
            if (locked == 1 || locked == 3 || locked == 5) say(Sev.Warn, L.T("The Windows drive is encrypted (BitLocker)"), L.T("After a BIOS update Windows can ask for the recovery key. Get it first: it's at account.microsoft.com/devices/recoverykey.")); if (f.Portable) say(Sev.Info, L.T("Plug the charger in, and have the battery at half or more"), L.T("If the power goes away in the middle, the PC may never start again.")); return l;
        }

        internal static List<HandStep> Steps(PcFacts f, int locked)
        {
            var m = Of(f); bool win = m != null && m.Windows, brand = ThisPc.Brand(f) != null; var l = new List<HandStep>(); Action<string, string, string, string, Action<IWin32Window>> add = (id, t, d, b, o) => l.Add(new HandStep { Id = id, Title = L.T(t), Text = d, Button = b, Open = o }); var keys = RescueStick.KeysFor(f); string del = keys == null ? "Del / F2" : L.T(keys[1]);
            add("read", "Read what the new one fixes", L.T("Open the page, pick your exact board and look under BIOS. If nothing in the list concerns you, stop here: a BIOS that works is fine."), "Open the maker's page", o => UpgradeTab.Browser(Drivers.BoardLink(brand ? f.Maker : f.BoardMaker, brand ? f.Model : f.Board)));
            add("same", "Check the name, letter by letter", L.F("Yours is: {0}. “WIFI”, “II” or “rev. 1.2” in the name are different boards, and the wrong file can end it. The revision is printed on the board itself.", (brand ? f.Model : f.Board) ?? "?"), null, null);
            add("photo", "Take pictures of your settings", L.F("Restart, press {0} again and again, and photograph the pages you changed once: memory profile (XMP or EXPO), the order of the drives, fans. After the update they're back to the maker's.", del), null, null);
            if (locked == 1 || locked == 3 || locked == 5) add("key", "Write down the BitLocker key, then pause it", L.T("Sign in on the page, find this PC and write the 48 digits down on paper. Then choose “Suspend protection” in BitLocker's settings: it turns itself on again after the restart."), "Microsoft's page with the key", o => UpgradeTab.Browser("https://account.microsoft.com/devices/recoverykey"));
            if (win) add("tool", "Let the maker's program do it", m.Tool == "Windows Update" ? L.T("On a Surface it comes with Windows Update, under “Optional updates” too. Nothing else is needed.") : m.Tool != null ? L.F("{0} finds the right file for this PC by itself. Without it: download the BIOS from the page, close everything else and run the file. The PC restarts and does the rest.", m.Tool) : L.T("Download the BIOS from the page, close everything else and run the file. The PC restarts and does the rest."), m.Tool == "Windows Update" ? "Open Windows Update" : null, m.Tool == "Windows Update" ? (Action<IWin32Window>)(o => Util.Open("ms-settings:windowsupdate")) : null);
            else
            {
                add("stick", "Put the file on a USB stick", L.F("A stick with 32 GB or less, formatted as FAT32. Unpack the download first and copy only the BIOS file{0} to it, not into a folder.", m != null && !string.IsNullOrEmpty(m.File) ? " (" + m.File + ")" : "") + (m != null && m.Match == "asus" ? " " + L.T("If there's a small program called BIOSRenamer beside it, run that first.") : ""), null, null);
                add("flash", "Start it from the BIOS", m != null ? L.F("Restart, press {0} again and again, and look for “{1}”. Pick the file on the stick and say yes.", del, m.Tool) : L.F("Restart, press {0} again and again, and look for an entry with “Flash” or “Update”, often under Tools. Pick the file on the stick and say yes.", del), "How to get into the BIOS", o => RescueStick.Open(o));
            }
            add("wait", "Don't touch it until it's done", L.T("It takes 3 to 10 minutes, and it may restart several times with a dark screen. Never turn it off in the middle. A thunderstorm is a good reason to wait until tomorrow."), null, null);
            add("back", "Put your settings back", L.T("Go into the BIOS once more, choose the memory profile (XMP or EXPO) again and check that it starts from the drive with Windows. If Windows asks for the recovery key, type the 48 digits."), null, null);
            add("check", "Check that it worked", L.T("Open this window again: the date at the top should be the new one."), "This PC", o => StepsDialog.Leave(o, "thispc:0"));
            add("dead", "If it doesn't start any more", m != null && m.Back != null ? L.F("Wait 10 minutes first. Then turn it off, take the round battery out of the board for 5 minutes and try again. Many boards can also write a BIOS without starting: look for “{0}” in the manual.", m.Back) : L.T("Wait 10 minutes first. Then turn it off, unplug it, hold the power button for 30 seconds and try again. If that doesn't help, the maker's support can write it again."), null, null); return l;
        }

        internal static StepsDialog Make(PcFacts f, int locked) { return new StepsDialog("Update the BIOS", "biosSteps", L.T("The BIOS is the small program on the board that starts the PC. Updating it is seldom needed and takes 20 minutes. Each button only opens the right place; nothing is changed from here. Print the steps: you can't see them during the update."), Look(f, locked), Steps(f, locked)); }
        public static void Open(IWin32Window owner) { Facts.Then(owner, (f, locked) => { using (var d = Make(f, locked)) d.ShowDialog(owner); }); }
    }
}
