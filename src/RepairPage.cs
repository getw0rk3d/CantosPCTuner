using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    class Tool
    {
        public string Id, Icon;   // Id: how a star on the Overview remembers it (never change one)
        public string Name, Desc, File, Args, Script, Launch, Confirm, After;
        public string Head;   // not a tool: the tab the next ones are on
        public Encoding Enc;
        public bool Admin, RestorePointFirst;
        public bool Advanced;   // hidden in Simple mode
        public Func<string> Custom;   // runs in-process and returns the text to show (records its own History)
        public Action<IWin32Window> Dialog;   // opens its own window
    }

    class RepairPage : Page
    {
        readonly ConsoleBox console;
        readonly Panel split;
        readonly TabStrip tabs;
        readonly Button stop, shut;
        readonly Dictionary<string, Control> cardOf = new Dictionary<string, Control>();
        CancellationTokenSource cts;

        public RepairPage() : base("Repair", "Repair tools, tests and helpers, one click each.")
        {
            stop = Ui.Btn("Stop the running tool", (s, e) => { if (cts != null) cts.Cancel(); });
            Bar.Controls.Add(stop);
            shut = Ui.Btn("Close the output", (s, e) => { console.Clear(); Output(false); }); Bar.Controls.Add(shut);

            var host = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            tabs = new TabStrip(host);
            foreach (var part in Tools().Aggregate(new List<List<Tool>>(), (l, t) => { if (t.Head != null) l.Add(new List<Tool>()); l[l.Count - 1].Add(t); return l; }))
                tabs.Add(part[0].Head, Cards(part.Skip(1)));
            console = new ConsoleBox(230);
            split = new Panel { Dock = DockStyle.Bottom, Height = Ui.S(10), BackColor = Theme.Bg };
            Ui.Layout(Body, host, console, split); Output(false);   // the room is for the cards until something runs
        }

        public override void ShowTab(int i) { tabs.Select(i); }
        internal Control CardOf(string id) { return cardOf[id]; }

        // Every tool, in the order of the tabs. The Overview's row and the All tools window read the same list.
        internal static List<Tool> Tools()
        {
            return new List<Tool>
            {
                new Tool { Head = "Fix Windows" },
                new Tool { Id = "whats-wrong", Icon = "\uE9CE", Name = "What's wrong?", Desc = "Say it in your own words. A few questions, and you're at the tool that helps.", Dialog = AskDialog.Open },
                new Tool { Id = "trouble", Icon = "\uE90F", Name = "Something not working?", Desc = "No sound, a stuck printer, Windows Update, the Store, search, the taskbar, Bluetooth or a wrong clock: a one-click fix for each.", Dialog = TroublesDialog.Open },
                new Tool { Id = "error-code", Icon = "\uE946", Name = "What does this error mean?", Desc = "Type a code like 0x80070005 and get plain words, and what to try.", Dialog = ErrorCodeDialog.Open },
                new Tool { Id = "restore-point", Icon = "\uE74E", Name = "Create a restore point", Desc = "A snapshot of system settings you can roll back to. Always makes a new one.", Custom = () => Fixes.RestorePoint("Repair").Message, Admin = true },
                new Tool { Id = "restore-on", Icon = "\uE73E", Name = "Turn on System Restore", Desc = "Switches on restore points for the Windows drive if they're off.", Script = "Enable-ComputerRestore -Drive \"$env:SystemDrive\\\"; 'System Restore is on for ' + $env:SystemDrive", Admin = true },
                new Tool { Id = "restore-points", Icon = "\uE777", Name = "Restore points", Desc = "See the restore points Windows has, delete old ones, or open System Restore to go back to one.", Dialog = RestorePointsDialog.Open, Admin = true },
                new Tool { Id = "changed-back", Icon = "\uE777", Name = "Windows changed it back", Desc = "Shows which of your settings a Windows update or a program changed back, and sets them again.", Dialog = ChangedBackDialog.Open },
                new Tool { Id = "sfc", Icon = "\uE9F9", Name = "Check Windows files (SFC)", Desc = "Finds and repairs damaged or missing Windows system files. 5–15 minutes.", File = "sfc.exe", Args = "/scannow", Enc = Encoding.Unicode, Admin = true },
                new Tool { Id = "dism", Icon = "\uE90F", Name = "Repair the Windows image (DISM)", Desc = "Repairs the store SFC fixes files from. Run it if SFC can't fix everything, then run SFC again. Needs internet; 10–20 minutes.", File = "dism.exe", Args = "/Online /Cleanup-Image /RestoreHealth", Admin = true },
                new Tool { Id = "wmi", Icon = "\uE950", Name = "Repair Windows' list of hardware", Desc = "For PCs where parts, drivers or drives don't show up, here or in other programs. Checks the list (WMI) and rebuilds it only if it's damaged.", File = @"wbem\WinMgmt.exe", Args = "/salvagerepository", Admin = true },
                new Tool { Id = "repair-install", Icon = "\uE72C", Name = "Repair Windows and keep everything", Desc = "Puts Windows over itself when nothing else helps: files, programs and settings stay. Step by step.", Dialog = Reinstall.Open },
                new Tool { Advanced = true, Id = "winsxs", Icon = "\uEA99", Name = "Clean up old Windows updates", Desc = "Removes replaced update files from the component store (WinSxS). Often frees several GB.", File = "dism.exe", Args = "/Online /Cleanup-Image /StartComponentCleanup", Admin = true },
                new Tool { Id = "chkdsk", Icon = "\uEDA2", Name = "Check drive C: for errors", Desc = "Scans the file system for errors while Windows runs (read-only scan).", File = "chkdsk.exe", Args = Util.WinDrive + " /scan", Admin = true },
                new Tool { Id = "defrag", Icon = "\uEC4A", Name = "Optimize drives", Desc = "Sends TRIM to SSDs and defragments hard drives — what Windows does weekly, now.", File = "defrag.exe", Args = "/C /O /H /U", Admin = true },
                new Tool { Id = "trim", Icon = "\uE945", Name = "Turn TRIM on for SSDs", Desc = "Only needed if the Overview says TRIM is off.", File = "fsutil.exe", Args = "behavior set DisableDeleteNotify 0", Admin = true },
                new Tool { Id = "crashes", Icon = "\uE7BA", Name = "Crashes and freezes", Desc = "Which programs crashed or froze lately, blue screens and sudden power-offs, with what to do about each.", Dialog = CrashesDialog.Open },
                new Tool { Id = "reliability", Icon = "\uE81C", Name = "Reliability history", Desc = "A timeline of crashes, failed updates and hardware errors. Good for finding what's unstable.", Launch = "perfmon.exe /rel" },
                new Tool { Id = "cleanmgr", Icon = "\uE74D", Name = "Windows Disk Cleanup", Desc = "Windows' own cleaner, including system files and old update packages.", Launch = "cleanmgr.exe" },
                new Tool { Id = "wu", Icon = "\uE895", Name = "Open Windows Update", Desc = "Install Windows updates and optional driver updates.", Launch = "ms-settings:windowsupdate" },
                new Tool { Id = "devmgmt", Icon = "\uE950", Name = "Open Device Manager", Desc = "See every device and its driver.", Launch = "devmgmt.msc" },
                new Tool { Id = "gpu-clean", Icon = "\uE7F4", Name = "Clean graphics driver", Desc = "Black screens, flicker or crashing games? Takes the graphics driver out completely and puts a new one in, step by step.", Dialog = CleanGpu.Open },
                new Tool { Id = "usb-check", Icon = "\uE88E", Name = "USB check", Desc = "What's plugged in, how fast each thing really runs, and which one sits in a slow port or has a problem.", Dialog = UsbDialog.Open },
                new Tool { Id = "bios", Icon = "\uE950", Name = "Update the BIOS", Desc = "Whether it's worth it on this PC, and how it's done on your board, step by step.", Dialog = BiosGuide.Open },
                new Tool { Id = "rescue-stick", Icon = "\uE88D", Name = "Rescue USB stick", Desc = "A USB stick that starts the PC when Windows doesn't. Make it while everything still works.", Dialog = RescueStick.Open },
                new Tool { Head = "Internet and home network" },
                new Tool { Id = "net-check", Icon = "\uE774", Name = "Internet check", Desc = "Slow or dropping internet? Shows in 5 seconds whether it's this PC, the Wi-Fi, the router or your provider.", Dialog = NetCheckDialog.Open },
                new Tool { Id = "net-speed", Icon = "\uEC4A", Name = "Internet speed", Desc = "How fast is your internet, down and up, and does it stay quick when it's busy? Remembers earlier results.", Dialog = WebSpeedDialog.Open },
                new Tool { Id = "net-watch", Icon = "\uE916", Name = "Watch my internet", Desc = "Internet that comes and goes? Leave this running for up to 3 hours: it writes down every drop, how long it lasted and where it came from.", Dialog = NetWatchDialog.Open },
                new Tool { Id = "net-devices", Icon = "\uE968", Name = "Who's on my network", Desc = "Lists the phones, TVs, consoles and other devices in your home network, and marks the ones that weren't there before.", Dialog = NetDevicesDialog.Open },
                new Tool { Id = "wifi", Icon = "\uE701", Name = "Wi-Fi around me", Desc = "Shows every Wi-Fi network in range, how strong yours is, and which channel is the quietest for your router.", Dialog = WifiDialog.Open },
                new Tool { Id = "wifi-code", Icon = "\uED14", Name = "My Wi-Fi password", Desc = "Shows your own Wi-Fi password if you forgot it, and a code guests scan with their phone to get on.", Dialog = WifiCodeDialog.Open },
                new Tool { Id = "ping", Icon = "\uEC05", Name = "Ping to game servers", Desc = "How long the places take to answer where online games run, to pick the best region in a game.", Dialog = PingDialog.Open },
                new Tool { Id = "net-use", Icon = "\uE8AB", Name = "Internet use", Desc = "Which programs use your internet, and how much: in the last 5 minutes, hour, day, week or month.", Dialog = NetUseDialog.Open },
                new Tool { Id = "block", Icon = "\uE8D8", Name = "Block a program from the internet", Desc = "One click, with Windows' own firewall, and one click to undo it.", Dialog = NetBlockDialog.Open },
                new Tool { Advanced = true, Id = "net-reset", Icon = "\uE90F", Name = "Fix network problems", Desc = "Resets DNS, the IP address, Winsock and TCP/IP. Fixes most \"connected, no internet\" problems. Restart after.", File = "cmd.exe", Args = "/c ipconfig /flushdns & netsh winsock reset & netsh int ip reset & ipconfig /release & ipconfig /renew", Admin = true, RestorePointFirst = true,
                    Confirm = "Reset the network settings?\n\nThe internet drops for a moment while the address is renewed. Wi-Fi passwords and saved networks stay.\n\nIf this PC uses a fixed (static) IP address or custom DNS servers, write them down: you'll need to set them again.\n\nRestart the PC afterwards to finish.",
                    After = "Restart the PC to finish the network reset." },
                new Tool { Advanced = true, Id = "dns", Icon = "\uE9E9", Name = "DNS server", Desc = "Switch to Cloudflare, Google or Quad9 when sites load slowly or fail to open, or back to automatic. History can undo it.", Dialog = DnsDialog.Open, Admin = true },
                new Tool { Id = "dns-flush", Icon = "\uE72C", Name = "Flush the DNS cache", Desc = "Fixes websites that won't load after a network or DNS change.", File = "ipconfig.exe", Args = "/flushdns" },
                new Tool { Head = "Test this PC" },
                new Tool { Id = "screens", Icon = "\uE7F4", Name = "Check my screens", Desc = "Whether each one runs as sharp and as fast as it can, and one click that sets it to its best.", Dialog = ScreensDialog.Open },
                new Tool { Id = "try-out", Icon = "\uE767", Name = "Test screen, sound and mic", Desc = "Finds dead pixels (dots on the screen that stay dark or lit), checks the left and right speaker, and whether the microphone hears you.", Dialog = TryOutDialog.Open },
                new Tool { Id = "keys", Icon = "\uE765", Name = "Keyboard and mouse test", Desc = "Every key and button lights up when you press it. Finds dead keys, and keys or mouse buttons that press themselves twice.", Dialog = KeysDialog.Open },
                new Tool { Id = "pad", Icon = "\uE7FC", Name = "Controller test", Desc = "Shows every button, trigger and stick of a game controller live, and finds stick drift.", Dialog = PadDialog.Open },
                new Tool { Id = "webcam", Icon = "\uE722", Name = "Webcam test", Desc = "Shows what your camera sees, before a call. Nothing is recorded or sent.", Dialog = CamDialog.Open },
                new Tool { Id = "motion", Icon = "\uE7F4", Name = "Monitor motion test", Desc = "Moving pictures that show ghosting and stutter, and whether the screen really runs at its full speed.", Dialog = MotionTest.Open },
                new Tool { Id = "gpu-test", Icon = "\uE9D9", Name = "Graphics card test", Desc = "How fast the graphics card is, and whether it stays cool and draws without mistakes under full load.", Dialog = GpuDialog.Open },
                new Tool { Id = "speed", Icon = "\uEC4A", Name = "Speed and stress test", Desc = "How fast are the processor, the memory and the drive, and do they stay fast? Compares with your earlier results.", Dialog = SpeedDialog.Open },
                new Tool { Id = "ram", Icon = "\uE950", Name = "Check memory (RAM)", Desc = "Windows Memory Diagnostic. Asks to restart and tests RAM before Windows starts.", Launch = "mdsched.exe" },
                new Tool { Id = "quiet", Icon = "\uE74F", Name = "Make my PC quieter", Desc = "Where the noise comes from and what helps, step by step: dust, fans and settings.", Dialog = Quieter.Open },
                new Tool { Id = "stick", Icon = "\uE88E", Name = "Is this USB stick real?", Desc = "Fake sticks and cards say they hold 2 TB and lose your files after the first few GB. This fills the free room, reads it back and tells you.", Dialog = StickDialog.Open },
                new Tool { Id = "cable", Icon = "\uE7F4", Name = "Which cable does my screen need?", Desc = "For its size, its rate and your graphics card: which cable, what has to be printed on it, and whether the one you have is good enough.", Dialog = CableDialog.Open },
                new Tool { Head = "Your files" },
                new Tool { Id = "lost-file", Icon = "\uE721", Name = "Find a lost file", Desc = "By a part of its name, by type, date or size, even when Windows search finds nothing. Also looks in the Recycle Bin.", Dialog = LostFileDialog.Open },
                new Tool { Id = "backup", Icon = "\uE74E", Name = "Back up my files", Desc = "Copies your documents, pictures and other folders to a USB or second drive. Later copies only take what's new or changed.", Dialog = CopyDialog.Open },
                new Tool { Id = "versions", Icon = "\uE81C", Name = "Older versions of a file", Desc = "Saved over something? Gets an earlier version from your backup, next to the file as it is now.", Dialog = VersionsDialog.Open },
                new Tool { Id = "backup-check", Icon = "\uE753", Name = "Backup check", Desc = "Are your documents and pictures copied anywhere but this PC? Checks OneDrive, File History and backup programs.", Dialog = BackupDialog.Open },
                new Tool { Id = "backup-test", Icon = "\uE9D5", Name = "Test my backup", Desc = "Opens a good number of files in your backup and compares them with the originals, so you know they can be read.", Dialog = BackupTestDialog.Open },
                new Tool { Id = "worst", Icon = "\uE7BA", Name = "Ready for the worst?", Desc = "Backup, BitLocker key, rescue stick and a second way into Windows: one check, and a page to print and put away.", Dialog = Worst.Open },
                new Tool { Id = "keep-sets", Icon = "\uE728", Name = "Back up bookmarks and app settings", Desc = "Bookmarks from every browser and the settings of well-known programs, in one file you can put back. No passwords.", Dialog = GameSavesDialog.Apps },
                new Tool { Id = "move", Icon = "\uE8DE", Name = "Move a folder to another drive", Desc = "Makes room on a full drive: copies a folder to another one, checks it, and leaves a link so everything still finds it.", Dialog = MoveDialog.Open },
                new Tool { Id = "photos", Icon = "\uE91B", Name = "Similar photos", Desc = "Finds photos that look alike, such as smaller copies or five shots of the same moment, and keeps the best.", Dialog = PhotosDialog.Open },
                new Tool { Id = "sort", Icon = "\uE8CB", Name = "Sort my Downloads", Desc = "Puts loose files into folders by type, after you've seen the list. One click puts them back.", Dialog = SortDialog.Open },
                new Tool { Id = "empty", Icon = "\uE8B7", Name = "Empty folders", Desc = "Finds folders with nothing in them and takes them away. One click puts them back.", Dialog = EmptyDialog.Open },
                new Tool { Id = "icons", Icon = "\uE8FD", Name = "Remember my desktop icons", Desc = "Puts them back where they were when a game or another screen mixed them up.", Dialog = IconsDialog.Open },
                new Tool { Id = "opens", Icon = "\uE7AC", Name = "Which program opens what", Desc = "The program behind PDFs, pictures, links and every other kind of file, and where to change it.", Dialog = OpensDialog.Open },
                new Tool { Id = "rename", Icon = "\uE8AC", Name = "Rename many files", Desc = "Numbers, dates or other words for hundreds of files at once. You see every new name first, and one click undoes it.", Dialog = RenameDialog.Open },
                new Tool { Id = "shrink", Icon = "\uE73F", Name = "Shrink photos and videos", Desc = "Smaller copies for sending or to save room. The originals stay as they are.", Dialog = ShrinkDialog.Open },
                new Tool { Id = "pic-text", Icon = "\uE8C8", Name = "Copy the text out of a picture", Desc = "From a photo, a screenshot or a part of the screen, such as an error you can't select. It happens on this PC; no picture is sent.", Dialog = PicTextDialog.Open },
                new Tool { Head = "Stay safe" },
                new Tool { Id = "scam", Icon = "\uE730", Name = "I think I was scammed", Desc = "What to do first, and whether a program for remote control is on this PC.", Dialog = ScamDialog.Open },
                new Tool { Id = "suspect", Icon = "\uE9F9", Name = "Is this file or link safe?", Desc = "Drop a download in, or paste a link you got: what speaks against it, before you open it.", Dialog = SuspectDialog.Open },
                new Tool { Id = "web-notes", Icon = "\uE7ED", Name = "Stop website notifications", Desc = "“Your PC is infected” in the corner? That's a website you once said yes to. See which ones, and turn them off.", Dialog = WebNotesDialog.Open },
                new Tool { Head = "On, off and moving on" },
                new Tool { Id = "new-ssd", Icon = "\uEDA2", Name = "Move to a new SSD", Desc = "Windows and everything on it to a bigger or faster SSD, without installing it again: step by step, for the drives in this PC.", Dialog = NewSsd.Open },
                new Tool { Id = "sell", Icon = "\uE8EC", Name = "Get this PC ready to sell", Desc = "The steps in the right order, from the backup to the reset, with a button for each.", Dialog = SellDialog.Open },
                new Tool { Id = "wipe", Icon = "\uE74D", Name = "Delete for good", Desc = "Files that nobody can bring back, and wiping what was deleted earlier from a drive.", Dialog = WipeDialog.Open },
                new Tool { Id = "off-later", Icon = "\uE7E8", Name = "Turn off later", Desc = "Turns the PC off, restarts it or puts it to sleep: after some time, when a download is done or when a program closes.", Dialog = OffDialog.Open },
                new Tool { Id = "awake", Icon = "\uE706", Name = "Keep the PC awake", Desc = "Until a time, until a download is done or as long as a program is open. No setting is changed.", Dialog = AwakeDialog.Open },
                new Tool { Id = "battery-use", Icon = "\uEBA7", Name = "What empties my battery", Desc = "For laptops: which programs took the most of it in the last days, in plain numbers, and what to do about each.", Dialog = BatteryUseDialog.Open },
                new Tool { Id = "battery-years", Icon = "\uEBAA", Name = "Make the battery last more years", Desc = "For laptops: how worn the battery is, how fast it wears, and how to stop charging at 80% on this model.", Dialog = BatteryYearsDialog.Open },
                new Tool { Id = "sleep", Icon = "\uE708", Name = "Sleep and wake", Desc = "What woke the PC lately, which devices can wake it, and wake timers. Stop one from waking it; History can undo it.", Dialog = SleepDialog.Open }
            };

        }

        FlowLayoutPanel Cards(IEnumerable<Tool> tools)
        {
            var l = new List<Control>(); foreach (var t in tools) { var c = Card(t); cardOf[t.Id] = c; l.Add(c); }
            return Flow(l);
        }

        // Tools that open a window, as cards for another page (Gaming), with the same stars.
        internal static FlowLayoutPanel Cards(Func<MainForm> main, params string[] ids)
        {
            var l = new List<Control>();
            foreach (var h in ids.Select(MyTools.Get))
            {
                var t = h; var c = Card(h.Id, h.Name, h.Desc, p => { var b = Ui.Btn("Open", (s, e) => t.Open(main())); b.AccessibleName = L.T("Open") + ": " + L.T(t.Name); p.Controls.Add(b); return b; }, false);
                if (h.Advanced) Ui.Advanced(c); l.Add(c);
            }
            return Flow(l);
        }

        static FlowLayoutPanel Flow(List<Control> all_)
        {
            var cards = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg, WrapContents = true, Padding = new Padding(0, 0, 0, Ui.S(6)) };
            Ui.DarkScroll(cards);
            cards.Controls.AddRange(all_.ToArray());
            // As many cards as fit share the width.
            int wide = 0;
            cards.Resize += (s, e) =>
            {
                int all = cards.ClientSize.Width - Ui.S(4), gap = Ui.S(10), n = Math.Max(1, (all + gap) / (Ui.S(326) + gap)), one = Math.Max(Ui.S(300), Math.Min(Ui.S(460), all / n - gap)); if (all == wide) return; wide = all;
                cards.SuspendLayout();
                foreach (Control c in cards.Controls) { c.Width = one; c.Margin = new Padding(0, 0, gap, gap); foreach (Control x in c.Controls) if (x is Label && !((Label)x).AutoSize) x.Width = one - Ui.S(28); }
                cards.ResumeLayout();
            };
            Ui.EvenCards(cards);
            return cards;
        }

        void Output(bool on) { console.Visible = split.Visible = stop.Visible = shut.Visible = Bar.Visible = on; }

        Control Card(Tool t)
        {
            var c = Card(t.Id, t.Name, t.Desc, p =>
            {
                var b = t.Dialog != null ? Ui.Btn("Open", (s, e) => t.Dialog(this)) : t.Launch != null ? Ui.Btn("Open", (s, e) => Util.Open(t.Launch)) : Act(p, "Run", () => RunTool(t), true, L.T(t.Name) + "…");
                if (t.Launch != null || t.Dialog != null) p.Controls.Add(b); return b;
            }, t.Admin && !Util.IsAdmin);
            if (t.Advanced) Ui.Advanced(c);
            return c;
        }

        // A card: its name, what it does, its button (which puts itself in) and its star.
        static Panel Card(string id, string title, string what, Func<Panel, Button> button, bool admin)
        {
            var p = new Panel { Width = Ui.S(330), Height = Ui.S(134), BackColor = Theme.Panel, Margin = new Padding(0, 0, Ui.S(12), Ui.S(12)), Padding = new Padding(Ui.S(14), Ui.S(10), Ui.S(12), Ui.S(10)) };
            var name = Ui.Lbl(title, Theme.Bold, Theme.Text); name.Location = new Point(Ui.S(14), Ui.S(10));
            var desc = new Label { UseMnemonic = false, Text = L.T(what), Font = Theme.Base, ForeColor = Theme.Muted, Location = new Point(Ui.S(14), Ui.S(34)), Size = new Size(Ui.S(302), Ui.S(50)), BackColor = Color.Transparent };
            int grow = Ui.Extra(desc.Text, desc.Font, desc.Width, desc.Height);   // long texts (and Spanish) get the room they need
            desc.Height += grow; p.Height += grow;
            desc.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            var b = button(p);
            b.Location = new Point(Ui.S(14), Ui.S(91) + grow); b.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            if (admin) { var a = Ui.Lbl("needs administrator", Theme.Base, Theme.Warn); a.Location = new Point(Ui.S(110), Ui.S(99) + grow); a.Anchor = AnchorStyles.Left | AnchorStyles.Bottom; p.Controls.Add(a); }
            p.Controls.Add(name); p.Controls.Add(desc);
            var star = MyTools.Star(id, title); star.Location = new Point(p.Width - star.Width - Ui.S(6), Ui.S(6)); star.Anchor = AnchorStyles.Top | AnchorStyles.Right; p.Controls.Add(star);
            Finder.Name(p, title, what);
            return p;
        }

        async Task RunTool(Tool t)
        {
            if (t.Admin && !Util.IsAdmin) { Tell(L.F("\"{0}\" needs administrator rights. Use \"Restart as administrator\" at the bottom left.", L.T(t.Name))); return; }
            if (t.Confirm != null && !Ask(t.Confirm, t.Name)) return;
            if (t.RestorePointFirst && !await RestorePointFirst()) return;
            cts = new CancellationTokenSource();
            var ct = cts.Token; Output(true);
            console.Line("");
            console.Line("══ " + L.T(t.Name) + "  (" + DateTime.Now.ToString("T", L.Culture) + ")");
            if (t.Custom != null)
            {
                SetStatus(L.T(t.Name) + "…");
                string msg = await Task.Run(t.Custom);
                console.Line(msg);
                SetStatus(msg.Split('\n')[0].Trim());
                return;
            }
            int code;
            if (t.Script != null)
                code = await Task.Run(() => Util.RunStream(Util.PowerShellExe, Util.PsArgs(t.Script), new UTF8Encoding(false), (l, p) => console.Line(l, p), ct));
            else
                code = await Task.Run(() => Util.RunStream(Util.Sys(t.File), t.Args, t.Enc, (l, p) => { if (l.Trim().Length > 0 || !p) console.Line(l, p); }, ct));
            console.Line(code == -2 ? "■ Stopped." : code == 0 ? "✓ Finished." : L.F("Finished with code {0}.", code));
            if (code != -2) History.Add("Repair", L.F("Ran: {0}", L.T(t.Name)), code == 0 ? "Finished." : L.F("Finished with code {0}.", code), "", "", t.After ?? "Repair tools fix Windows' own files and settings; there's nothing to undo.");
            if (code == 0 && t.After != null) console.Line(t.After);
            SetStatus(L.F(code == 0 ? "{0} finished." : code == -2 ? "{0} was stopped." : "{0} finished with code {1} — see the output.", L.T(t.Name), code));
        }
    }
}
