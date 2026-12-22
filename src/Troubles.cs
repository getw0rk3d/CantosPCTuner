using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    class TroubleResult
    {
        public Sev Sev; public string Text;
        public TroubleResult(Sev s, string text) { Sev = s; Text = text; }
    }

    // Something that stopped working, and Microsoft's own remedy for it.
    class Trouble
    {
        public string Id, Name, What, Ask;            // Ask: the question before it starts, when it interrupts something
        public bool Admin;
        public Func<TroubleResult> Run;
        public Action<IWin32Window> Dialog;           // opens one of the app's own windows instead
        public Func<TroubleResult, string> Settings;  // the Windows page to offer after it
    }

    // Repair → Something not working?: no sound, stuck printing, Windows Update… Each remedy restarts the part of Windows
    // that hangs. Whatever is stopped is started again, also when a step in between fails.
    static class Troubles
    {
        internal static string Prelude = "";          // the self-test's stand-ins for the service commands: nothing real is stopped then

        // names: the services in the order they start. modes: how Windows sets them up, for one that was switched off.
        // middle: PowerShell that runs while they're stopped.
        internal static string Script(string[] names, string[] modes, string middle)
        {
            Func<string[], string> list = a => "@(" + string.Join(",", a.Select(x => "'" + x + "'")) + ")";
            return Prelude +
                "$ErrorActionPreference='Stop'; $WarningPreference='SilentlyContinue'; $names=" + list(names) + "; $modes=" + list(modes) + "; $back=@()\n" +
                "try {\n" +
                "  for ($i=0; $i -lt $names.Count; $i++) {\n" +
                "    $s = Get-Service -Name $names[$i]\n" +
                "    if ([string]$s.StartType -eq 'Disabled') { Set-Service -Name $names[$i] -StartupType $modes[$i]; 'ON ' + $names[$i] }\n" +
                // Stopping a service stops the ones that need it too (a sound card's own service…): those come back as well.
                "    foreach ($d in @($s.DependentServices)) { if ($d -and [string]$d.Status -eq 'Running' -and $names -notcontains $d.Name -and $back -notcontains $d.Name) { $back += $d.Name } }\n" +
                "  }\n" +
                "  for ($i=$names.Count-1; $i -ge 0; $i--) { if ([string](Get-Service -Name $names[$i]).Status -ne 'Stopped') { Stop-Service -Name $names[$i] -Force } }\n" +
                middle + "\n" +
                "} catch { 'ERR ' + $_.Exception.Message }\n" +
                Again();
        }

        static string Again()
        {
            return "foreach ($n in $names) { try { Start-Service -Name $n } catch { 'ERR ' + $_.Exception.Message } }\n" +
                   "foreach ($n in $back) { try { Start-Service -Name $n } catch { 'LEFT ' + $n } }\n" +
                   "foreach ($n in $names) { 'STATE ' + $n + ' ' + [string](Get-Service -Name $n).Status }\n";
        }

        internal class Answer
        {
            public List<string> Errors = new List<string>(), TurnedOn = new List<string>(), NotRunning = new List<string>(), Left = new List<string>();
            public Dictionary<string, string> Values = new Dictionary<string, string>();
            public bool Complete;                     // every service reported its state at the end
            public bool Ok { get { return Complete && Errors.Count == 0 && NotRunning.Count == 0; } }
        }

        internal static Answer Read(string text, int services)
        {
            var a = new Answer(); int states = 0;
            foreach (var raw in (text ?? "").Split('\n'))
            {
                string l = raw.Trim(); int sp = l.IndexOf(' ');
                if (sp < 0) continue;
                string k = l.Substring(0, sp), v = l.Substring(sp + 1).Trim();
                if (k == "ERR") a.Errors.Add(v);
                else if (k == "ON") a.TurnedOn.Add(v);
                else if (k == "LEFT") a.Left.Add(v);
                else if (k == "STATE") { states++; if (!v.EndsWith(" Running") && !v.EndsWith(" StartPending")) a.NotRunning.Add(v.Split(' ')[0]); }
                else if (k == "VAL") { int at = v.IndexOf(' '); if (at > 0) a.Values[v.Substring(0, at)] = v.Substring(at + 1); }
            }
            a.Complete = states >= services;
            return a;
        }

        static Answer Services(string[] names, string[] modes, string middle)
        {
            var r = Util.PS(Script(names, modes, middle), 150000);
            var a = Read(r.Out, names.Length);
            if (!a.Complete)
            {
                // It hung or was cut off halfway: never leave the services stopped.
                Util.Log("Fix: " + string.Join(", ", names) + " didn't finish (" + (r.TimedOut ? "time ran out" : "code " + r.Code) + ") " + (r.Err ?? "").Trim());
                var again = Read(Util.PS(Prelude + "$names=@(" + string.Join(",", names.Select(x => "'" + x + "'")) + "); $back=@()\n" + Again(), 60000).Out, names.Length);
                a.NotRunning = again.NotRunning;
                if (a.Errors.Count == 0) a.Errors.Add(L.T("Windows didn't answer in time."));
            }
            foreach (var n in a.TurnedOn)
                if (Prelude.Length == 0) History.Add("Repair", L.F("Turned the {0} service back on", n), L.T("It was switched off, so what needs it couldn't work."), "service", n + "|disabled");
            foreach (var e in a.Errors) Util.Log("Fix: " + string.Join(", ", names) + ": " + e);
            foreach (var n in a.Left) Util.Log("Fix: " + n + " was running before and didn't start again");
            return a;
        }

        internal static TroubleResult Say(Answer a, string good)
        {
            if (a.Ok) return new TroubleResult(Sev.Good, good + (a.TurnedOn.Count > 0 ? " " + L.T("It was switched off; it's on again.") : ""));
            if (a.NotRunning.Count > 0) return new TroubleResult(Sev.Bad, L.F("This part of Windows didn't start again: {0}. Restart the PC; that usually brings it back.", string.Join(", ", a.NotRunning)));
            return new TroubleResult(Sev.Warn, L.F("It didn't work: {0} Restart the PC and try once more.", a.Errors.Count > 0 ? a.Errors[0].TrimEnd('.') + "." : ""));
        }

        // ---------- The remedies ----------

        internal static SoundOut Devices = new SoundOut();   // the self-test puts a made-up one here

        internal static TroubleResult Sound()
        {
            var before = Devices.Now();
            string good = L.T("Windows' sound was restarted. Play something. Still nothing? Check in Sound settings that the right speakers or headphones are chosen.");
            var a = Services(new[] { "AudioEndpointBuilder", "Audiosrv" }, new[] { "Automatic", "Automatic" }, "");
            var r = Say(a, good);
            return a.Ok ? Devices.After(before, r.Text) : r;
        }

        // Only the waiting documents: nothing else in the folder is touched.
        internal const string PrintClear =
            "  if (-not $dir) { $dir = (Get-ItemProperty 'HKLM:\\SYSTEM\\CurrentControlSet\\Control\\Print\\Printers').DefaultSpoolDirectory }\n" +
            "  if (-not $dir) { $dir = Join-Path $env:SystemRoot 'System32\\spool\\PRINTERS' }\n" +
            "  $f = @(Get-ChildItem -LiteralPath $dir -File | Where-Object { '.spl','.shd','.tmp' -contains $_.Extension })\n" +
            "  'VAL jobs ' + @($f | Where-Object { $_.Extension -eq '.shd' }).Count\n" +
            "  $f | Remove-Item -Force";

        internal static TroubleResult Print()
        {
            var a = Services(new[] { "Spooler" }, new[] { "Automatic" }, PrintClear);
            string n; int jobs; int.TryParse(a.Values.TryGetValue("jobs", out n) ? n : "0", out jobs);
            return Say(a, (jobs > 0 ? L.F("Removed {0} that waited to print.", Util.Plural(jobs, "document", "documents")) : L.T("Nothing was waiting to print.")) + " " +
                L.T("Printing was restarted: print again. If the printer still doesn't react, switch it off for a minute."));
        }

        // Microsoft's reset, second attempt: the two folders are renamed while the services are stopped, so Windows makes new
        // ones. The old ones go only after that worked.
        internal const string UpdateReset =
            "  if (-not $sd) { $sd = Join-Path $env:SystemRoot 'SoftwareDistribution' }\n" +
            "  $aside = @()\n" +
            "  foreach ($n in 'DataStore','Download') {\n" +
            "    $p = Join-Path $sd $n; $b = $p + '.bak'\n" +
            "    if (-not (Test-Path -LiteralPath $p)) { continue }\n" +
            "    if (Test-Path -LiteralPath $b) { Remove-Item -LiteralPath $b -Recurse -Force }\n" +
            "    for ($t=1; ; $t++) { try { Rename-Item -LiteralPath $p -NewName ($n + '.bak'); break } catch { if ($t -ge 5) { throw }; Start-Sleep -Milliseconds 800; Stop-Service -Name wuauserv -Force } }\n" +
            "    $aside += $b\n" +
            "  }\n" +
            "  'VAL moved ' + $aside.Count\n" +
            "  foreach ($b in $aside) { Remove-Item -LiteralPath $b -Recurse -Force -ErrorAction SilentlyContinue }";

        internal static bool RestartWaits()
        {
            return Util.KeyExists(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending")
                || Util.KeyExists(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
        }

        static TroubleResult Update()
        {
            // An update that's half installed finishes at the restart; clearing its files now would break it off.
            if (RestartWaits()) return new TroubleResult(Sev.Warn, L.T("Nothing was changed: Windows is waiting for a restart to finish an update. Restart the PC first; that often fixes it."));
            return UpdateNow();
        }

        internal static TroubleResult UpdateNow()
        {
            return Say(Services(new[] { "bits", "wuauserv" }, new[] { "Manual", "Manual" }, UpdateReset),
                L.T("Windows Update starts fresh. Open it and press Check for updates; the first check takes longer."));
        }

        static TroubleResult Store()
        {
            return Unelevated.Start(Util.Sys("WSReset.exe"), "")
                ? new TroubleResult(Sev.Good, L.T("The Store is being reset. An empty black window shows for about half a minute, then the Store opens by itself."))
                : new TroubleResult(Sev.Warn, L.T("Windows' own reset for the Store didn't start."));
        }

        internal static TroubleResult Search()
        {
            return Say(Services(new[] { "WSearch" }, new[] { "Automatic" }, ""),
                L.T("Windows' search was restarted. If it still misses files, press Open Windows' page and choose Advanced, then Rebuild."));
        }

        [DllImport("shell32.dll")] static extern void SHChangeNotify(int what, uint flags, IntPtr a, IntPtr b);

        static TroubleResult Shell()
        {
            int me = Process.GetCurrentProcess().SessionId;
            foreach (var name in new[] { "StartMenuExperienceHost", "ShellExperienceHost", "SearchHost", "SearchApp" })   // Windows opens these again by itself
                foreach (var p in Process.GetProcessesByName(name))
                    using (p) try { if (p.SessionId == me) p.Kill(); } catch { }
            SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED: read the icons again */, 0, IntPtr.Zero, IntPtr.Zero);
            Tweaks.RestartExplorer();
            return Process.GetProcessesByName("explorer").Length > 0
                ? new TroubleResult(Sev.Good, L.T("The taskbar, Start and the icons were loaded again."))
                : new TroubleResult(Sev.Bad, L.T("The taskbar didn't come back. Press Ctrl+Shift+Esc, choose Run new task and type explorer."));
        }

        internal static TroubleResult Bluetooth()
        {
            return Say(Services(new[] { "bthserv" }, new[] { "Manual" }, ""),
                L.T("Bluetooth was restarted. Switch your device off and on again. If it still doesn't connect, remove it in Bluetooth settings and add it again."));
        }

        internal const string ClockSync =
            "  $at = 0\n" +
            "  Start-Service -Name W32Time\n" +
            "  if (-not $w32tm) { $w32tm = Join-Path $env:SystemRoot 'System32\\w32tm.exe' }\n" +
            "  for ($t=1; $t -le 4; $t++) { Start-Sleep -Milliseconds $(if ($Fast) { 1 } else { 1500 }); $null = & $w32tm /resync /force; $at = $LASTEXITCODE; if ($at -eq 0) { break } }\n" +
            "  'VAL sync ' + $at";

        internal static TroubleResult Clock()
        {
            var a = Services(new[] { "W32Time" }, new[] { "Manual" }, ClockSync);
            string code; a.Values.TryGetValue("sync", out code);
            if (a.Ok && code != "0") return new TroubleResult(Sev.Warn, L.T("Windows' time server didn't answer. Press Open Windows' page and check that the time is set automatically."));
            return Say(a, L.F("The clock was set from the internet: it's {0}. Is the hour wrong? Then check the time zone. If the clock is wrong again after every start, the small battery on the motherboard is empty.", DateTime.Now.ToString("t", L.Culture)));
        }

        static TroubleResult Websites()
        {
            var r = Util.Run(Util.Sys("ipconfig.exe"), "/flushdns", 30000);
            return r.Code == 0 ? new TroubleResult(Sev.Good, L.T("Windows forgot the saved website addresses and looks them up again. Try the website now. If only one doesn't open, it may be down for everybody."))
                               : new TroubleResult(Sev.Warn, L.F("It didn't work: {0} Restart the PC and try once more.", (r.Out + r.Err).Trim()));
        }

        // Read once: whether there's anything Bluetooth in this PC.
        static bool? bluetooth;
        static bool HasBluetooth { get { if (!bluetooth.HasValue) bluetooth = Util.Wmi("SELECT Name FROM Win32_PnPEntity WHERE PNPClass='Bluetooth'").Count > 0; return bluetooth.Value; } }

        public static List<Trouble> All()
        {
            var l = new List<Trouble>
            {
                new Trouble { Id = "sound", Name = "There's no sound", What = "Restarts Windows' sound. Whatever is playing stops for a few seconds.", Admin = true, Run = Sound, Settings = r => "ms-settings:sound" },
                new Trouble { Id = "print", Name = "Printing is stuck", What = "Removes every document that waits to print, on all printers, and restarts printing.", Admin = true, Run = Print, Settings = r => "ms-settings:printers",
                              Ask = "Remove every document that waits to print?\n\nThey're only taken off the list; the documents themselves stay. Print them again after this." },
                new Trouble { Id = "internet", Name = "The internet is slow or gone", What = "Shows whether it's this PC, the Wi-Fi, the router or your provider.", Dialog = NetCheckDialog.Open },
                new Trouble { Id = "websites", Name = "A website doesn't open", What = "Makes Windows forget the website addresses it saved and look them up again.", Run = Websites },
                new Trouble { Id = "update", Name = "Windows Update fails or hangs", What = "Clears what Windows Update downloaded and its list, so it starts fresh. Installed updates stay.", Admin = true, Run = Update, Settings = r => "ms-settings:windowsupdate",
                              Ask = "Let Windows Update start fresh?\n\nInstalled updates stay. Its list of past updates starts empty, and updates that were downloaded but not installed are downloaded again." },
                new Trouble { Id = "store", Name = "The Microsoft Store doesn't open or download", What = "Runs Windows' own reset for the Store. Your apps and your account stay.", Run = Store },
                new Trouble { Id = "search", Name = "Search in Windows finds nothing", What = "Restarts Windows' search.", Admin = true, Run = Search, Settings = r => "control.exe srchadmin.dll" },
                new Trouble { Id = "shell", Name = "The taskbar, Start or icons are stuck or look wrong", What = "Loads them again. Open File Explorer windows close; your programs stay open.", Run = Shell,
                              Ask = "Load the taskbar, Start and the icons again?\n\nThe screen flickers for a moment and open File Explorer windows close. Wait until files that are being copied are done." },
                new Trouble { Id = "bluetooth", Name = "A Bluetooth device doesn't connect", What = "Restarts Bluetooth. Connected devices drop for a few seconds.", Admin = true, Run = Bluetooth, Settings = r => "ms-settings:bluetooth",
                              Ask = "Restart Bluetooth?\n\nA Bluetooth mouse, keyboard or headset stops for a few seconds and then connects again." },
                new Trouble { Id = "clock", Name = "The clock is wrong", What = "Sets the clock from the internet. A wrong clock also stops websites from opening.", Admin = true, Run = Clock, Settings = r => "ms-settings:dateandtime" },
                new Trouble { Id = "crash", Name = "A program or the PC keeps crashing", What = "Shows what crashed lately and what to do about each.", Dialog = CrashesDialog.Open },
            };
            if (!File.Exists(Util.Sys("WSReset.exe"))) l.RemoveAll(x => x.Id == "store");
            if (!HasBluetooth) l.RemoveAll(x => x.Id == "bluetooth");
            return l;
        }
    }

    class TroublesDialog : Form
    {
        readonly DataGridView grid;
        readonly Label verdict;
        readonly Button page, close;
        readonly bool admin;
        string settings;
        bool working;

        public static void Open(IWin32Window owner) { using (var d = new TroublesDialog(Util.IsAdmin)) d.ShowDialog(owner); }

        internal TroublesDialog(bool isAdmin)
        {
            admin = isAdmin;
            Text = L.T("Something not working?"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Ui.S(900), Math.Min(Ui.S(690), Ui.Room(this).Height - Ui.S(60))); MinimumSize = new Size(Ui.S(680), Ui.S(420));
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Bg, Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), 0) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.Controls.Add(new Label { UseMnemonic = false, Text = L.T("Find what's wrong in the list and press Fix. Each one restarts the part of Windows that hangs. Your own files are never touched."),
                                       ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(0, Ui.S(4), 0, Ui.S(8)) }, 0, 0);
            verdict = new Label { UseMnemonic = false, Font = Theme.Bold, AutoSize = true, Margin = new Padding(0, 0, 0, Ui.S(10)) };
            t.Controls.Add(verdict, 0, 1);
            grid = Ui.Grid();
            grid.MultiSelect = false;
            var dot = Ui.Col(grid, "", 4);
            dot.AutoSizeMode = DataGridViewAutoSizeColumnMode.None; dot.Width = Ui.S(34); dot.SortMode = DataGridViewColumnSortMode.NotSortable;
            dot.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter; dot.DefaultCellStyle.Font = new Font("Segoe UI", 12f);
            Ui.Tr(Ui.Col(grid, "What's wrong", 34)); Ui.Tr(Ui.Col(grid, "What the fix does", 50));
            var act = Ui.Tr(Ui.Col(grid, "Action", 16));
            act.DefaultCellStyle.Font = Theme.Bold; act.DefaultCellStyle.ForeColor = act.DefaultCellStyle.SelectionForeColor = Theme.Accent;
            foreach (DataGridViewColumn c in grid.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
            Ui.Wrap(grid, 1, 2, 3);
            grid.CellClick += async (s, e) => { if (e.RowIndex >= 0 && e.ColumnIndex == 3) await Fix(grid.Rows[e.RowIndex]); };
            grid.CellMouseEnter += (s, e) => grid.Cursor = e.RowIndex >= 0 && e.ColumnIndex == 3 && !working ? Cursors.Hand : Cursors.Default;
            grid.MouseLeave += (s, e) => grid.Cursor = Cursors.Default;
            t.Controls.Add(grid, 0, 2);
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Resize += (s, e) => { foreach (Control c in t.Controls) if (c is Label) c.MaximumSize = new Size(Math.Max(100, t.ClientSize.Width - t.Padding.Horizontal), 0); };
            Controls.Add(t);
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), 0) };
            close = Ui.Btn("Close", (s, e) => Close());
            page = Ui.Btn("Open Windows' page", (s, e) => { if (settings != null) Util.Open(settings); });
            page.Visible = false;
            bar.Controls.Add(close); bar.Controls.Add(page);
            Controls.Add(bar);
            CancelButton = close;
            FormClosing += (s, e) => { if (working) { e.Cancel = true; Tell(Sev.Info, L.T("One moment: it's still working. The window can close when it's done.")); } };
            foreach (var x in Troubles.All())
            {
                bool blocked = x.Admin && !admin;
                int i = grid.Rows.Add("", x.Name, x.What, x.Dialog != null ? "Open" : blocked ? "Needs administrator" : "Fix");
                grid.Rows[i].Tag = x;
                if (blocked) grid.Rows[i].Cells[3].Style.ForeColor = grid.Rows[i].Cells[3].Style.SelectionForeColor = Theme.Warn;
            }
            Tell(admin ? Sev.Good : Sev.Info, admin ? L.T("Press Fix next to what's wrong.") : L.T("Most fixes need administrator: close this, press Restart as administrator at the bottom left, and open this again."));
            if (admin) verdict.ForeColor = Theme.Text;
            Shown += (s, e) => grid.ClearSelection();
        }

        void Tell(Sev sev, string text) { verdict.Text = text; verdict.ForeColor = sev == Sev.Good ? Theme.Good : Theme.For(sev); }

        internal string Says { get { return verdict.Text; } }
        internal bool Working { get { return working; } }
        internal DataGridView List { get { return grid; } }

        internal async Task Fix(DataGridViewRow row)
        {
            var x = row.Tag as Trouble;
            if (x == null || working) return;
            if (x.Dialog != null) { x.Dialog(this); return; }
            if (x.Admin && !admin) { Tell(Sev.Warn, L.F("\"{0}\" needs administrator: close this, press Restart as administrator at the bottom left, and open this again.", L.T(x.Name))); return; }
            if (x.Ask != null && !Program.Testing && MessageBox.Show(this, L.T(x.Ask), L.T(x.Name), MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            working = true; page.Visible = false; close.Enabled = false; UseWaitCursor = true;
            Tell(Sev.Info, L.F("Fixing: {0}…", L.T(x.Name)));
            TroubleResult r = null;
            try { r = await Task.Run(x.Run); }
            catch (Exception ex) { Util.Log("Fix " + x.Id + ": " + ex); r = new TroubleResult(Sev.Warn, L.F("It didn't work: {0} Restart the PC and try once more.", ex.GetBaseException().Message)); }
            working = false;
            if (IsDisposed) return;
            close.Enabled = true; UseWaitCursor = false;
            Tell(r.Sev, r.Text);
            row.Cells[0].Value = "●"; row.Cells[0].Style.ForeColor = row.Cells[0].Style.SelectionForeColor = Theme.For(r.Sev); row.Cells[0].ToolTipText = r.Text;
            settings = x.Settings == null ? null : x.Settings(r);
            page.Visible = settings != null;
            History.Add("Repair", L.F("Ran: {0}", L.T(x.Name)), r.Text, "", "", "There's nothing to undo.");
        }
    }
}
