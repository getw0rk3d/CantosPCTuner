using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // "Make my PC quieter": where the noise comes from and what helps, the free things first, with what this PC has.
    static class Quieter
    {
        internal class Now_ { public PcFacts F; public string Busy; public double Load, Gpu; public bool Fast; }   // Busy: what works the hardest now. Gpu: the card's temperature. Fast: Windows is set to its fastest

        internal static Func<PcFacts, Now_> Source = Read;   // the self-test puts a stand-in here
        static Now_ Read(PcFacts f)
        {
            var n = new Now_ { F = f }; try { var r = new Running(); r.Sample(); using (var m = new LiveMeter()) { m.Read(); Thread.Sleep(1500); var v = m.Read(); if (v.Temp.HasValue) n.Gpu = v.Temp.Value; } var l = r.Sample(); n.Load = l.Sum(a => a.Cpu); var top = l.Where(a => !a.Self).OrderByDescending(a => a.Cpu).FirstOrDefault(); if (top != null && top.Cpu >= 8) n.Busy = top.Name; } catch (Exception ex) { Util.Log("Quieter: " + ex.Message); }
            const string key = @"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes"; string plan = Util.RegVal(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64, key, "ActivePowerScheme") as string ?? "", over = Util.RegVal(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64, key, "ActiveOverlayAcPowerScheme") as string ?? "";
            n.Fast = IsFast(plan, over); return n;
        }
        // "High performance", "Ultimate Performance", or "Best performance" over the normal plan.
        internal static bool IsFast(string plan, string over) { return new[] { "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", "e9a42b02-d5df-448d-aa00-03f14749eb61" }.Contains((plan ?? "").Trim('{', '}').ToLowerInvariant()) || (over ?? "").Trim('{', '}').ToLowerInvariant() == "ded574b5-45a0-4f42-8737-46345c09c238"; }

        // What the maker of the board calls its fan settings in the BIOS.
        internal static string FanMenu(string maker) { string m = maker ?? ""; return Regex.IsMatch(m, "asus", RegexOptions.IgnoreCase) ? "Q-Fan Control" : Regex.IsMatch(m, "gigabyte|aorus", RegexOptions.IgnoreCase) ? "Smart Fan" : Regex.IsMatch(m, "micro-star|msi", RegexOptions.IgnoreCase) ? "Hardware Monitor" : Regex.IsMatch(m, "asrock", RegexOptions.IgnoreCase) ? "FAN-Tastic Tuning" : null; }

        internal static List<Finding> Look(Now_ n)
        {
            var l = new List<Finding>(); Action<Sev, string, string> say = (s, t, d) => l.Add(new Finding(s, "Noise", t, d, null)); if (n.Busy != null) say(Sev.Warn, L.F("{0} is working hard now", n.Busy), L.T("The fans follow the work. When it's done, or closed, it gets quiet by itself.")); else say(Sev.Good, L.T("Nothing is working hard now"), L.T("If it's loud all the same, it's dust, a fan or how the fans are set."));
            if (n.Gpu > 0) say(n.Gpu >= 65 && n.Busy == null ? Sev.Warn : Sev.Good, L.F("The graphics card is at {0}", LiveDialog.Degrees(n.Gpu)), n.Gpu >= 65 && n.Busy == null ? L.T("That's warm for doing nothing. Dust, or too little air in the case.") : n.Gpu < 50 ? L.T("Many cards stop their fans when they're this cool.") : ""); if (n.Fast) say(Sev.Warn, L.T("Windows is set to its highest speed all the time"), L.T("The processor stays fast and warm, also when you only read. In games “Balanced” is just as fast."));
            if (n.F.Drives.Any(d => d.Media == 3 && d.Bus != "USB")) say(Sev.Info, L.T("There's a hard disk with moving parts in it"), L.T("It hums, and its shaking goes into the case.")); return l;
        }

        internal static List<HandStep> Steps(Now_ n)
        {
            var l = new List<HandStep>(); bool lap = n.F.Portable; string card = n.F.Gpus.Select(g => ThisPc.Clean(g.Name ?? "")).FirstOrDefault(g => Regex.IsMatch(g, @"\b(?:RTX|GTX|RX|Arc)\b")), menu = FanMenu(n.F.BoardMaker); Action<string, string, string, string, Action<IWin32Window>> add = (id, t, d, b, o) => l.Add(new HandStep { Id = id, Title = L.T(t), Text = L.T(d), Button = b == null ? null : L.T(b), Open = o }); Action<string> more = s => l.Last().Text += "\n" + s; Action<IWin32Window, string> tool = (o, id) => { var h = MyTools.Get(id); var m = Application.OpenForms.OfType<MainForm>().FirstOrDefault(); if (h != null && m != null) h.Open(m); };
            add("where", "Find out where it comes from", lap ? "A laptop has one or two small fans. Whirring that comes and goes is normal. Rattling or scraping means a worn fan or something in it." : "Open the side of the case and listen, without touching anything: the processor's cooler, the graphics card, the fans of the case, the power supply. Stop a fan of the case for a second with a pencil on its middle, and you hear whether it's the one.", null, null);
            if (!lap) more(L.T("A high whistle that changes with the pictures on the screen isn't a fan: it's the coils of the graphics card or the power supply. It's harmless. Fewer pictures a second make it quieter."));
            add("busy", "Look at what's busy without you", "When it gets loud and you aren't doing anything, look at once: a browser tab, a sync or a search for updates is often the reason.", "Running now", o => StepsDialog.Leave(o, "startup:4")); add("dust", "Take the dust out", lap ? "Shut it down and unplug it. Blow short puffs of canned air into its slits, and hold the fan still through them if you can. A fan full of dust has to turn twice as fast." : "Shut it down and unplug it. Blow the dust out of the filters, the coolers and the power supply, and hold each fan still while you do. This is the step that helps the most on a PC older than a year.", "Is my PC getting warmer?", o => tool(o, "warmth"));
            add("plan", "Let it slow down when nothing happens", n.Fast ? "Yours is set to its highest speed. Pick “Balanced” in Windows' power settings: it's as fast when it counts." : "It's set right: don't pick “Best performance” in Windows' power settings. The processor would stay fast and warm for nothing.", "Power settings", o => Util.Open("ms-settings:powersleep"));
            if (lap) add("maker", "Use the quiet mode of its maker", "Nearly every laptop has one: MyASUS and Armoury Crate, Lenovo Vantage, MyDell, HP's OMEN and Command Center, Acer's NitroSense, MSI Center. Often a key with a fan on it switches it. For films and writing the quiet mode is fast enough.", null, null);
            add("cap", "Don't draw more pictures than the screen shows", "In a game the graphics card makes the most noise. Set the most pictures a second in the game's menu to what your screen can show, or a little less. In menus and old games that alone makes it quiet.", "Best settings", o => StepsDialog.Leave(o, "gaming:2"));
            if (card != null && !lap) { add("card", "Give the graphics card less power", "In the NVIDIA app, AMD's Adrenalin or MSI Afterburner: set the power limit to 80%. It costs 3 to 6% of the pictures and takes away a lot of the noise. That's not overclocking, and moving it back undoes it.", null, null); more(L.F("Yours is: {0}", card)); }
            if (!lap) { add("bios", "Let the fans turn slower in the BIOS", "Press Delete or F2 when the PC starts. Pick the quiet or silent curve for the processor's fan and the fans of the case. A fan that waits a few seconds before it speeds up is less annoying too.", null, null); if (menu != null) more(L.F("On your board it's called {0}.", menu)); }
            add("place", "Look at where it stands", lap ? "On something hard and flat, never on a bed or a cushion: it breathes in from below." : "Not in a closed corner of the desk, and not flat on a carpet: a hand's width of air behind it and on the sides. Something soft under its feet keeps the shaking off the desk.", null, null);
            if (n.F.Drives.Any(d => d.Media == 3 && d.Bus != "USB")) add("disk", "Retire the hard disk", "An SSD makes no sound at all. Move what's on the hard disk to one, or put the hard disk into a USB case and plug it in when you need it.", "What can I upgrade?", o => StepsDialog.Leave(o, "thispc:1"));
            if (!lap) add("parts", "Then buy, and only what's loud", "Fans of 140 mm move the same air more slowly than those of 120 mm. A big cooler for the processor is much quieter than the one that came with it. A fan that scrapes is worn: a new one costs about $10 to $25.", null, null); else add("parts", "If it still scrapes or rattles", "The fan is worn. A repair shop changes it, often for less than $80, and puts new paste on the processor at the same time.", null, null); return l;
        }

        internal static StepsDialog Make(Now_ n) { return new StepsDialog("Make my PC quieter", "quietSteps", L.T("The noise is nearly always a fan that has to work too hard. The free things come first."), Look(n), Steps(n)); }
        public static void Open(IWin32Window owner) { Facts.Then(owner, async (pc, locked) => { var n = await Task.Run(() => Source(pc)); var c = owner as Control; if (c != null && c.IsDisposed) return; using (var d = Make(n)) d.ShowDialog(owner); }); }
    }
}
