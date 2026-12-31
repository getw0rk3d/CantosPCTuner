using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // "Ready for the worst?": what helps on the day the PC doesn't start or is gone, in one check, with a page to print and put away.
    static class Worst
    {
        internal class Facts_ { public string Backup = ""; public Sev BackupSev = Sev.Info; public int Locked, Admins = -1; public bool? Recovery; public PcFacts Pc; public bool Stick; }   // Admins: accounts that can repair Windows and are switched on; -1: not told. Recovery: Windows' own repair menu is there

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetUserEnum(string server, int level, int filter, out IntPtr buf, int most, out int read, out int total, IntPtr resume);
        [DllImport("netapi32.dll")] static extern int NetApiBufferFree(IntPtr p);
        [StructLayout(LayoutKind.Sequential)] struct User1 { public IntPtr Name, Password; public int Age, Privilege; public IntPtr Home, Comment; public int Flags; public IntPtr Script; }

        // The number only; nobody's name is needed here.
        static int CountAdmins()
        {
            IntPtr p; int n, all; if (NetUserEnum(null, 1, 2, out p, -1, out n, out all, IntPtr.Zero) != 0) return -1; int size = Marshal.SizeOf(typeof(User1)), c = 0;
            try { for (int i = 0; i < n; i++) { var u = (User1)Marshal.PtrToStructure(p + i * size, typeof(User1)); if (u.Privilege == 2 && (u.Flags & 2) == 0) c++; } } finally { NetApiBufferFree(p); } return c;
        }
        internal static bool? Menu(string xml) { var m = Regex.Match(xml ?? "", @"<InstallState\s+state=""(\d)"""); return m.Success ? m.Groups[1].Value == "1" : (bool?)null; }
        static bool? MenuNow() { try { return Menu(File.ReadAllText(Path.Combine(Util.W, @"System32\Recovery\ReAgent.xml"))); } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; } }
        // A stick Windows' own program or Microsoft's page made.
        internal static bool IsRescue(string root) { try { return File.Exists(Path.Combine(root + "\\", @"sources\boot.wim")) || File.Exists(Path.Combine(root + "\\", @"sources\reconstruct.wim")); } catch (ArgumentException) { return false; } }

        internal static Func<PcFacts, int, Facts_> Source = (pc, locked) =>
        {
            var f = new Facts_ { Pc = pc, Locked = locked }; Finding o; try { f.Backup = ""; string v; Sev w; Backups.Judge(Backups.Read(), DateTime.Now, out v, out w, out o); f.Backup = v; f.BackupSev = w; } catch (Exception ex) { Util.Log("Ready for the worst: " + ex.Message); }
            try { f.Admins = CountAdmins(); } catch (Exception ex) { Util.Log("Ready for the worst: " + ex.Message); } f.Recovery = MenuNow(); f.Stick = RescueStick.Sticks().Any(s => IsRescue(s.Root)); return f;
        };

        static bool Crypt(Facts_ f) { return f.Locked == 1 || f.Locked == 3 || f.Locked == 5; }

        internal static List<Finding> Look(Facts_ f)
        {
            var l = new List<Finding>(); Action<Sev, string, string> say = (s, t, d) => l.Add(new Finding(s, "Rescue", t, d, null)); var k = RescueStick.KeysFor(f.Pc);
            if (f.Backup.Length > 0) say(f.BackupSev, f.BackupSev == Sev.Good ? L.T("Your files are backed up") : L.T("Your files: the backup needs a look"), f.Backup);
            if (Crypt(f)) say(Sev.Warn, L.T("The Windows drive is encrypted (BitLocker)"), L.T("Without the recovery key nobody can read it when Windows is broken, not even you. It should be on paper, not only in this PC.")); else say(Sev.Good, L.T("The Windows drive isn't encrypted"), L.T("So no key is needed to get your files off it. Whoever takes the PC can read them too."));
            if (f.Stick) say(Sev.Good, L.T("A rescue stick is plugged in right now"), "");
            if (f.Recovery == true) say(Sev.Good, L.T("Windows' own repair menu is there"), L.T("When Windows fails to start three times in a row, it comes by itself.")); else if (f.Recovery == false) say(Sev.Warn, L.T("Windows' own repair menu is switched off"), L.T("Then only a rescue stick helps. To switch it on: open Terminal as administrator, type reagentc /enable and press Enter."));
            if (f.Admins > 1) say(Sev.Good, L.F("{0} accounts here can repair Windows", f.Admins), L.T("When one can't sign in any more, the other one can.")); else if (f.Admins == 1) say(Sev.Warn, L.T("Only one account can repair Windows"), L.T("When it can't sign in any more, there's no way in without a stick. A second one costs nothing."));
            if (k != null) say(Sev.Info, L.F("The keys of this PC: {0} to start from a stick, {1} for the BIOS", L.T(k[0]), L.T(k[1])), L.T("Press it again and again right after turning the PC on.")); return l;
        }

        internal static List<HandStep> Steps(Facts_ f)
        {
            var l = new List<HandStep>(); Action<string, string, string, string, Action<IWin32Window>> add = (id, t, d, b, o) => l.Add(new HandStep { Id = id, Title = L.T(t), Text = L.T(d), Button = b, Open = o });
            add("backup", "A backup that isn't in this PC", "On a drive you unplug afterwards, or in a cloud. Look at it once: can you open a photo and a document from it?", "Backup check", o => BackupDialog.Open(o));
            if (Crypt(f)) add("key", "The BitLocker key on paper", "Sign in on the page, find this PC and write the 48 digits down. Not in this PC, and not only on the phone.", "Microsoft's page", o => UpgradeTab.Browser("https://account.microsoft.com/devices/recoverykey"));
            add("stick", "A rescue stick", "Any PC's stick helps, but one made on this PC knows it. Try it once.", "Rescue USB stick", o => RescueStick.Open(o));
            add("second", "A second way in", "Settings → Other users → Add account → “I don't have this person's sign-in information” → “Add a user without a Microsoft account”. Then “Change account type” → Administrator. Give it a password you'll still know in two years, and write it on the page.", "Other users in Windows", o => Util.Open("ms-settings:otherusers"));
            add("mail", "Your e-mail without this PC", "Nearly every password can be reset through your e-mail. Can you get into it from the phone, and without the phone? Most have spare codes to print: look for “backup codes” in the account's security page.", null, null);
            add("list", "What you'd need again", "A list of your programs, and of the parts for a repair or the insurance. Both can be saved here and copied to the backup.", "Before a new install", o => Reinstall.Open(o));
            add("print", "Print this page and put it away", "With the stick, at a place you'd find in the dark. Look at it again once a year.", null, null); return l;
        }

        // Only on paper: that's when it's needed.
        internal static List<string[]> Paper(Facts_ f)
        {
            var k = RescueStick.KeysFor(f.Pc); string key = k == null ? "F12, F11, F9, F8, Esc" : L.T(k[0]); var l = new List<string[]> { new[] { L.T("If the PC doesn't start"), "1. " + L.T("Pull out all USB drives, turn it off at the back, wait a minute and try again.") + "\n2. " + L.T("Turn it on and off three times while Windows is loading: its repair menu comes. Choose Startup Repair, then Uninstall Updates, then System Restore.") + "\n3. " + L.F("No menu: plug the rescue stick in, turn the PC on and press {0} again and again.", key) + "\n4. " + L.T("Never choose “Remove everything” before your files are safe.") } };
            l.Add(new[] { L.T("If it's stolen or lost"), "1. " + L.T("On another device: account.microsoft.com/devices → this PC → Lock.") + "\n2. " + L.T("Change the password of your e-mail first, then of your bank and the rest.") + "\n3. " + L.T("The police and the insurance want the serial number. It's on the invoice and in the list of parts.") });
            string line = "\n\n" + new string('_', 46); l.Add(new[] { L.T("Write down by hand"), (Crypt(f) ? L.T("BitLocker key, 48 digits:") + line + line + "\n\n" : "") + L.T("The second account and a hint for its password:") + line + "\n\n" + L.T("Where the backup is:") + line + "\n\n" + L.T("Who helps me with the PC, and their number:") + line }); return l;
        }

        internal static StepsDialog Make(Facts_ f) { var d = new StepsDialog("Ready for the worst?", "worstSteps", L.T("The day the PC doesn't start, breaks or is stolen, it's too late to prepare. This looks at what's ready, and the page can be printed."), Look(f), Steps(f)); d.Paper = Paper(f); return d; }
        public static void Open(IWin32Window owner) { Facts.Then(owner, async (pc, locked) => { var f = await Task.Run(() => Source(pc, locked)); var c = owner as Control; if (c != null && c.IsDisposed) return; using (var d = Make(f)) d.ShowDialog(owner); }); }
    }
}
