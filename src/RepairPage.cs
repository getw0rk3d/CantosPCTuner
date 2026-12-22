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
        public string Name, Desc, File, Args, Script, Launch, Confirm, After;
        public string Head;   // not a tool: the heading above the next ones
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
        int wide;
        CancellationTokenSource cts;

        public RepairPage() : base("Repair", "Repair tools, tests and helpers, one click each.")
        {
            var stop = Ui.Btn("Stop the running tool", (s, e) => { if (cts != null) cts.Cancel(); });
            Bar.Controls.Add(stop);
            Bar.Controls.Add(Ui.Btn("Close the output", (s, e) => { console.Clear(); Output(false); }));

            var tools = new List<Tool>
            {
                new Tool { Head = "Fix Windows" },
                new Tool { Name = "Something not working?", Desc = "No sound, a stuck printer, Windows Update, the Store, search, the taskbar, Bluetooth or a wrong clock: a one-click fix for each.", Dialog = TroublesDialog.Open },
                new Tool { Name = "Create a restore point", Desc = "A snapshot of system settings you can roll back to. Always makes a new one.", Custom = () => Fixes.RestorePoint("Repair").Message, Admin = true },
                new Tool { Name = "Turn on System Restore", Desc = "Switches on restore points for the Windows drive if they're off.", Script = "Enable-ComputerRestore -Drive \"$env:SystemDrive\\\"; 'System Restore is on for ' + $env:SystemDrive", Admin = true },
                new Tool { Name = "Restore points", Desc = "See the restore points Windows has, delete old ones, or open System Restore to go back to one.", Dialog = RestorePointsDialog.Open, Admin = true },
                new Tool { Name = "Check Windows files (SFC)", Desc = "Finds and repairs damaged or missing Windows system files. 5–15 minutes.", File = "sfc.exe", Args = "/scannow", Enc = Encoding.Unicode, Admin = true },
                new Tool { Name = "Repair the Windows image (DISM)", Desc = "Repairs the store SFC fixes files from. Run it if SFC can't fix everything, then run SFC again. Needs internet; 10–20 minutes.", File = "dism.exe", Args = "/Online /Cleanup-Image /RestoreHealth", Admin = true },
                new Tool { Advanced = true, Name = "Clean up old Windows updates", Desc = "Removes replaced update files from the component store (WinSxS). Often frees several GB.", File = "dism.exe", Args = "/Online /Cleanup-Image /StartComponentCleanup", Admin = true },
                new Tool { Name = "Check drive C: for errors", Desc = "Scans the file system for errors while Windows runs (read-only scan).", File = "chkdsk.exe", Args = "C: /scan", Admin = true },
                new Tool { Name = "Optimize drives", Desc = "Sends TRIM to SSDs and defragments hard drives — what Windows does weekly, now.", File = "defrag.exe", Args = "/C /O /H /U", Admin = true },
                new Tool { Name = "Turn TRIM on for SSDs", Desc = "Only needed if the Overview says TRIM is off.", File = "fsutil.exe", Args = "behavior set DisableDeleteNotify 0", Admin = true },
                new Tool { Name = "Crashes and freezes", Desc = "Which programs crashed or froze lately, blue screens and sudden power-offs, with what to do about each.", Dialog = CrashesDialog.Open },
                new Tool { Name = "Reliability history", Desc = "A timeline of crashes, failed updates and hardware errors. Good for finding what's unstable.", Launch = "perfmon.exe /rel" },
                new Tool { Name = "Windows Disk Cleanup", Desc = "Windows' own cleaner, including system files and old update packages.", Launch = "cleanmgr.exe" },
                new Tool { Name = "Open Windows Update", Desc = "Install Windows updates and optional driver updates.", Launch = "ms-settings:windowsupdate" },
                new Tool { Name = "Open Device Manager", Desc = "See every device and its driver.", Launch = "devmgmt.msc" },
                new Tool { Head = "Internet and home network" },
                new Tool { Name = "Internet check", Desc = "Slow or dropping internet? Shows in 5 seconds whether it's this PC, the Wi-Fi, the router or your provider.", Dialog = NetCheckDialog.Open },
                new Tool { Name = "Internet speed", Desc = "How fast is your internet, down and up, and does it stay quick when it's busy? Remembers earlier results.", Dialog = WebSpeedDialog.Open },
                new Tool { Name = "Watch my internet", Desc = "Internet that comes and goes? Leave this running for up to 3 hours: it writes down every drop, how long it lasted and where it came from.", Dialog = NetWatchDialog.Open },
                new Tool { Name = "Who's on my network", Desc = "Lists the phones, TVs, consoles and other devices in your home network, and marks the ones that weren't there before.", Dialog = NetDevicesDialog.Open },
                new Tool { Name = "Wi-Fi around me", Desc = "Shows every Wi-Fi network in range, how strong yours is, and which channel is the quietest for your router.", Dialog = WifiDialog.Open },
                new Tool { Name = "Ping to game servers", Desc = "How long the places take to answer where online games run, to pick the best region in a game.", Dialog = PingDialog.Open },
                new Tool { Name = "Internet use", Desc = "Which programs use your internet, and how much: in the last 5 minutes, hour, day, week or month.", Dialog = NetUseDialog.Open },
                new Tool { Advanced = true, Name = "Fix network problems", Desc = "Resets DNS, the IP address, Winsock and TCP/IP. Fixes most \"connected, no internet\" problems. Restart after.", File = "cmd.exe", Args = "/c ipconfig /flushdns & netsh winsock reset & netsh int ip reset & ipconfig /release & ipconfig /renew", Admin = true, RestorePointFirst = true,
                    Confirm = "Reset the network settings?\n\nThe internet drops for a moment while the address is renewed. Wi-Fi passwords and saved networks stay.\n\nIf this PC uses a fixed (static) IP address or custom DNS servers, write them down: you'll need to set them again.\n\nRestart the PC afterwards to finish.",
                    After = "Restart the PC to finish the network reset." },
                new Tool { Advanced = true, Name = "DNS server", Desc = "Switch to Cloudflare, Google or Quad9 when sites load slowly or fail to open, or back to automatic. History can undo it.", Dialog = DnsDialog.Open, Admin = true },
                new Tool { Name = "Flush the DNS cache", Desc = "Fixes websites that won't load after a network or DNS change.", File = "ipconfig.exe", Args = "/flushdns" },
                new Tool { Head = "Test this PC" },
                new Tool { Name = "Test screen, sound and mic", Desc = "Finds dead pixels (dots on the screen that stay dark or lit), checks the left and right speaker, and whether the microphone hears you.", Dialog = TryOutDialog.Open },
                new Tool { Name = "Keyboard and mouse test", Desc = "Every key and button lights up when you press it. Finds dead keys, and keys or mouse buttons that press themselves twice.", Dialog = KeysDialog.Open },
                new Tool { Name = "Controller test", Desc = "Shows every button, trigger and stick of a game controller live, and finds stick drift.", Dialog = PadDialog.Open },
                new Tool { Name = "Webcam test", Desc = "Shows what your camera sees, before a call. Nothing is recorded or sent.", Dialog = CamDialog.Open },
                new Tool { Name = "Monitor motion test", Desc = "Moving pictures that show ghosting and stutter, and whether the screen really runs at its full speed.", Dialog = MotionTest.Open },
                new Tool { Name = "Graphics card test", Desc = "How fast the graphics card is, and whether it stays cool and draws without mistakes under full load.", Dialog = GpuDialog.Open },
                new Tool { Name = "Speed and stress test", Desc = "How fast are the processor, the memory and the drive, and do they stay fast? Compares with your earlier results.", Dialog = SpeedDialog.Open },
                new Tool { Name = "Check memory (RAM)", Desc = "Windows Memory Diagnostic. Asks to restart and tests RAM before Windows starts.", Launch = "mdsched.exe" },
                new Tool { Head = "Your files" },
                new Tool { Name = "Back up my files", Desc = "Copies your documents, pictures and other folders to a USB or second drive. Later copies only take what's new or changed.", Dialog = CopyDialog.Open },
                new Tool { Name = "Older versions of a file", Desc = "Saved over something? Gets an earlier version from your backup, next to the file as it is now.", Dialog = VersionsDialog.Open },
                new Tool { Name = "Backup check", Desc = "Are your documents and pictures copied anywhere but this PC? Checks OneDrive, File History and backup programs.", Dialog = BackupDialog.Open },
                new Tool { Name = "Move a folder to another drive", Desc = "Makes room on a full drive: copies a folder to another one, checks it, and leaves a link so everything still finds it.", Dialog = MoveDialog.Open },
                new Tool { Name = "Similar photos", Desc = "Finds photos that look alike, such as smaller copies or five shots of the same moment, and keeps the best.", Dialog = PhotosDialog.Open },
                new Tool { Name = "Sort my Downloads", Desc = "Puts loose files into folders by type, after you've seen the list. One click puts them back.", Dialog = SortDialog.Open },
                new Tool { Head = "On, off and moving on" },
                new Tool { Name = "Get this PC ready to sell", Desc = "The steps in the right order, from the backup to the reset, with a button for each.", Dialog = SellDialog.Open },
                new Tool { Name = "Delete for good", Desc = "Files that nobody can bring back, and wiping what was deleted earlier from a drive.", Dialog = WipeDialog.Open },
                new Tool { Name = "Turn off later", Desc = "Turns the PC off, restarts it or puts it to sleep: after some time, when a download is done or when a program closes.", Dialog = OffDialog.Open },
                new Tool { Name = "Sleep and wake", Desc = "What woke the PC lately, which devices can wake it, and wake timers. Stop one from waking it; History can undo it.", Dialog = SleepDialog.Open }
            };

            var cards = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg, WrapContents = true, Padding = new Padding(0, 0, 0, Ui.S(6)) };
            Ui.DarkScroll(cards);
            foreach (var t in tools)
                if (t.Head == null) cards.Controls.Add(Card(t));
                else
                {
                    var h = Ui.Lbl(t.Head, Theme.Head, Theme.Text); h.AutoSize = false; h.Height = Ui.S(30); h.TextAlign = ContentAlignment.MiddleLeft; h.Margin = new Padding(0, Ui.S(cards.Controls.Count == 0 ? 0 : 8), 0, Ui.S(4));
                    cards.Controls.Add(h); cards.SetFlowBreak(h, true);
                }
            // A heading takes a whole line, and as many cards as fit share the width of the next ones.
            cards.Resize += (s, e) =>
            {
                int all = cards.ClientSize.Width - Ui.S(4), gap = Ui.S(10), n = Math.Max(1, (all + gap) / (Ui.S(326) + gap)), one = Math.Max(Ui.S(300), Math.Min(Ui.S(460), all / n - gap)); if (all == wide) return; wide = all;
                cards.SuspendLayout();
                foreach (Control c in cards.Controls) if (c is Label) c.Width = Math.Max(Ui.S(300), all); else { c.Width = one; c.Margin = new Padding(0, 0, gap, gap); foreach (Control x in c.Controls) if (x is Label && !((Label)x).AutoSize) x.Width = one - Ui.S(28); }
                cards.ResumeLayout();
            };
            Ui.EvenCards(cards);
            console = new ConsoleBox(230);
            split = new Panel { Dock = DockStyle.Bottom, Height = Ui.S(10), BackColor = Theme.Bg };
            Ui.Layout(Body, cards, console, split); Output(false);   // the room is for the cards until something runs
        }

        void Output(bool on) { console.Visible = split.Visible = on; }

        Control Card(Tool t)
        {
            var p = new Panel { Width = Ui.S(330), Height = Ui.S(134), BackColor = Theme.Panel, Margin = new Padding(0, 0, Ui.S(12), Ui.S(12)), Padding = new Padding(Ui.S(14), Ui.S(10), Ui.S(12), Ui.S(10)) };
            var name = Ui.Lbl(t.Name, Theme.Bold, Theme.Text); name.Location = new Point(Ui.S(14), Ui.S(10));
            var desc = new Label { UseMnemonic = false, Text = L.T(t.Desc), Font = Theme.Base, ForeColor = Theme.Muted, Location = new Point(Ui.S(14), Ui.S(34)), Size = new Size(Ui.S(302), Ui.S(50)), BackColor = Color.Transparent };
            int grow = Ui.Extra(desc.Text, desc.Font, desc.Width, desc.Height);   // long texts (and Spanish) get the room they need
            desc.Height += grow; p.Height += grow;
            desc.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            var b = t.Dialog != null ? Ui.Btn("Open", (s, e) => t.Dialog(this)) : t.Launch != null ? Ui.Btn("Open", (s, e) => Util.Open(t.Launch)) : Act(p, "Run", () => RunTool(t), true, L.T(t.Name) + "…");
            b.Location = new Point(Ui.S(14), Ui.S(91) + grow); b.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            if (t.Launch != null || t.Dialog != null) p.Controls.Add(b);
            if (t.Admin && !Util.IsAdmin) { var a = Ui.Lbl("needs administrator", Theme.Base, Theme.Warn); a.Location = new Point(Ui.S(110), Ui.S(99) + grow); a.Anchor = AnchorStyles.Left | AnchorStyles.Bottom; p.Controls.Add(a); }
            p.Controls.Add(name); p.Controls.Add(desc);
            Finder.Name(p, t.Name, t.Desc);
            if (t.Advanced) Ui.Advanced(p);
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
