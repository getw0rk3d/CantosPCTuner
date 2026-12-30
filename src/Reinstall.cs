using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCTuner
{
    // "Repair Windows and keep everything": Windows over itself. It puts every Windows file in place again and keeps files, programs
    // and settings. The last thing to try before starting fresh. All of it is done by Windows' own setup; this shows the way.
    static class Reinstall
    {
        internal class Now { public int Build; public string Version, Language, Edition; public bool Waits, Battery; }
        internal static Func<Now> Read = () =>
        {
            const string K = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion"; Func<string, string> say = n => Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry64, K, n) as string; int b; int.TryParse(say("CurrentBuildNumber"), out b);
            string lang = null; try { using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Nls\Language")) { string id = k == null ? null : k.GetValue("InstallLanguage") as string; int n; if (id != null && int.TryParse(id, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n)) lang = new CultureInfo(n).DisplayName; } } catch (Exception ex) { Util.Log("Reinstall: " + ex.Message); }
            return new Now { Build = b, Version = say("DisplayVersion"), Edition = say("EditionID"), Language = lang, Waits = Slow.RestartWaits(), Battery = Speed.OnBattery };
        };

        // The short way is in Windows 11 since 22H2.
        internal static bool Short(Now n) { return n.Build >= 22621; }
        const long Gb = 1L << 30;

        internal static List<Finding> Look(PcFacts f, Now n, int locked)
        {
            var l = new List<Finding>(); Action<Sev, string, string> say = (s, t, d) => l.Add(new Finding(s, "Windows", t, d, null)); bool win11 = n.Build >= 22000;
            say(Sev.Info, L.F("This is {0}", (win11 ? "Windows 11" : "Windows 10") + (n.Version == null ? "" : " " + n.Version) + (n.Edition == "Core" ? " Home" : n.Edition == "Professional" ? " Pro" : "")) + (n.Language == null ? "" : ", " + n.Language), Short(n) ? L.T("It has the short way: Windows can do all of it by itself.") : L.T("It doesn't have the short way yet. The longer one works just as well."));
            if (f.FreeC > 0 && f.FreeC < 25 * Gb) say(Sev.Warn, L.F("Only {0} are free on the Windows drive", Util.Size(f.FreeC)), L.T("It takes about 25 GB. Make room under Cleaner first.")); if (n.Waits) say(Sev.Warn, L.T("Windows is waiting for a restart"), L.T("Restart first, so the last update can finish."));
            if (n.Battery) say(Sev.Warn, L.T("The PC runs on battery"), L.T("Plug the charger in. It takes one to two hours.")); if (locked == 1 || locked == 3 || locked == 5) say(Sev.Info, L.T("The Windows drive is encrypted (BitLocker)"), L.T("It normally goes through without a question. Have the recovery key ready anyway: account.microsoft.com/devices/recoverykey.")); return l;
        }

        internal static List<HandStep> Steps(PcFacts f, Now n, int locked)
        {
            var l = new List<HandStep>(); Action<string, string, string, string, Action<IWin32Window>> add = (id, t, d, b, o) => l.Add(new HandStep { Id = id, Title = L.T(t), Text = d, Button = b, Open = o }); bool win11 = n.Build >= 22000;
            add("small", "Try the small repair first", L.T("“Check Windows files (SFC)” and “Repair the Windows image (DISM)” under Repair fix most damage in half an hour. Go on here when they didn't help."), "Open Repair", o => StepsDialog.Leave(o, "repair:0"));
            add("copy", "Have a backup", L.T("Your files stay where they are. But with a big job like this, a copy on another drive is worth having."), "Back up my files", o => CopyDialog.Open(o));
            add("ready", "Clear the way", L.T("Restart the PC. Unplug USB drives, the printer and everything else you don't need. If you have a virus scanner of another maker, uninstall it: it's the most frequent reason why this fails."), "Programs", o => StepsDialog.Leave(o, "programs:0"));
            if (Short(n)) add("short", "The short way: let Windows do it", L.T("Settings → System → Recovery → “Fix problems using Windows Update” → “Reinstall now”. It downloads Windows again and puts it over the old one. You can go on working meanwhile; at the end it restarts a few times. If the button isn't there, or it fails, take the next step instead."), "Open Recovery in Settings", o => Util.Open("ms-settings:recovery"));
            add("iso", Short(n) ? "The other way: download Windows" : "Download Windows", L.F("On Microsoft's page, go to “Download Windows {0} Disk Image (ISO)”. Pick the same language Windows has now{1}, or it can't keep your programs.", win11 ? "11" : "10", n.Language == null ? "" : " (" + n.Language.Replace(" (", ", ").TrimEnd(')') + ")"), "Microsoft's page", o => UpgradeTab.Browser(win11 ? "https://www.microsoft.com/software-download/windows11" : "https://www.microsoft.com/software-download/windows10ISO"));
            add("run", Short(n) ? "Then start its setup" : "Start its setup", L.T("Double-click the file you downloaded, then “setup”. Start it from here, in Windows, not from a USB stick at power-on."), null, null);
            add("keep", "Look closely at the last page", L.T("It has to say “Keep personal files and apps”. If that's gray or says something else, stop: click “Change what to keep”, and if it can't be chosen, the language or edition is a different one. Only then press Install."), null, null);
            add("not", "Not the same: “Reset this PC”", L.T("That's right beside it in Settings, and it takes all your programs away, even with “Keep my files”. Leave it alone unless you want to start fresh."), null, null);
            add("after", "Afterwards", L.T("Run Windows Update until nothing is left. Then look at “Windows tidy-up” and Privacy: some switches are back to how Microsoft wants them. The old Windows takes up to 30 GB; Windows deletes it by itself after 10 days."), "Windows tidy-up", o => StepsDialog.Leave(o, "tidy:0")); return l;
        }

        internal static StepsDialog Make(PcFacts f, Now n, int locked) { return new StepsDialog("Repair Windows and keep everything", "reinstallSteps", L.T("Puts Windows over itself. Your files, programs and settings stay. It helps when updates keep failing, or Windows is damaged and nothing else worked. It takes one to two hours, most of it without you. Each button only opens the right place."), Look(f, n, locked), Steps(f, n, locked)); }
        public static void Open(IWin32Window owner) { Facts.Then(owner, (f, locked) => { var n = Read(); using (var d = Make(f, n, locked)) d.ShowDialog(owner); }); }
    }
}
