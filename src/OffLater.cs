using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // What to do, and what to wait for.
    class OffPlan
    {
        public const double Quiet = 1e6;           // bits per second: under this, nothing is being downloaded
        public const int QuietFor = 300, GoneFor = 20;   // seconds. A launcher closes and opens again while it updates

        public string What = "off";                // "off", "sleep" or "restart"
        public string When = "time";               // "time" (At), "quiet" (downloads done) or "program" (Exe closed)
        public DateTime At;
        public string Exe, Name;
        DateTime? since;                           // quiet, or gone, since then

        // Called every second. down: bits per second now, null when there's no connection. runs: whether the program is open.
        public bool Due(DateTime now, double? down, bool runs)
        {
            if (When == "time") return now >= At;
            bool still = When == "quiet" ? down.HasValue && down.Value < Quiet : !runs;
            if (!still) { since = null; return false; }
            if (!since.HasValue || now < since.Value) since = now;
            return (now - since.Value).TotalSeconds >= (When == "quiet" ? QuietFor : GoneFor);
        }

        public int StillFor(DateTime now) { return since.HasValue ? (int)Math.Max(0, (now - since.Value).TotalSeconds) : 0; }

        // The next time the clock shows that time.
        public static DateTime Next(DateTime now, TimeSpan clock) { var t = now.Date + clock; return t > now ? t : t.AddDays(1); }
    }

    // Repair → Turn off later. The window can be minimized while it waits. Before anything happens there's a minute to stop it.
    class OffDialog : Form
    {
        static OffDialog open;
        readonly ComboBox what, how, inTime, program;
        readonly DateTimePicker clock;
        readonly Label says, hint;
        readonly Button go, close;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 1000 };
        static readonly int[] Minutes = { 15, 30, 60, 90, 120, 180, 240, 360, 480 };
        static readonly string[] Whats = { "off", "sleep", "restart" }, Whens = { "in", "clock", "quiet", "program" };
        List<RunningApp> apps = new List<RunningApp>();
        OffPlan plan;
        LiveMeter meter;
        bool busy, asking;

        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);

        public static void Open(IWin32Window owner)
        {
            if (open == null || open.IsDisposed) { open = new OffDialog(); open.Show(); return; }
            if (open.WindowState == FormWindowState.Minimized) open.WindowState = FormWindowState.Normal;
            open.Activate();
        }

        public static bool Waiting { get { return open != null && !open.IsDisposed && open.plan != null; } }

        internal static Func<string, string> Do = Power.Do;   // locked in every test (Power.cs)
        internal static Func<IWin32Window, string, bool> Ask = (o, text) => MessageBox.Show(o, text, "Cantos PC Tuner", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        internal static Func<string, int, bool> LastCall = OffSoon.Ask;

        internal OffDialog()
        {
            Text = L.T("Turn off later"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Ui.S(560), Ui.S(270));
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Bg, Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), 0) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.Controls.Add(Wide("For a download that runs into the night, or a movie in bed. Leave this window open, or minimize it. A minute before, it asks, and you can still stop it.", Theme.Base, Theme.Muted, 4, 8));
            var r1 = Row(); r1.Controls.Add(Word("What"));
            what = Ui.Combo(200); what.AccessibleName = L.T("What"); foreach (var x in new[] { "Turn the PC off", "Put it to sleep", "Restart it" }) what.Items.Add(L.T(x)); what.SelectedIndex = 0; r1.Controls.Add(what); t.Controls.Add(r1);
            var r2 = Row(); r2.Controls.Add(Word("When"));
            how = Ui.Combo(200); how.AccessibleName = L.T("When"); foreach (var x in new[] { "After some time", "At a time", "When downloads are done", "When a program closes" }) how.Items.Add(L.T(x)); r2.Controls.Add(how);
            inTime = Ui.Combo(220); inTime.AccessibleName = L.T("After some time"); foreach (int m in Minutes) inTime.Items.Add(m < 60 ? L.F("{0} minutes", m) : m == 60 ? L.T("1 hour") : L.F("{0} hours", (m / 60.0).ToString("0.#", L.Culture))); inTime.SelectedIndex = 2; r2.Controls.Add(inTime);
            clock = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = L.Culture.DateTimeFormat.ShortTimePattern, ShowUpDown = true, Font = Theme.Sub, Width = Ui.S(110), Margin = new Padding(0, Ui.S(3), 0, 0), Value = DateTime.Today.AddHours(23), AccessibleName = L.T("At a time") }; r2.Controls.Add(clock);
            program = Ui.Combo(220); program.AccessibleName = L.T("When a program closes"); r2.Controls.Add(program);
            t.Controls.Add(r2);
            hint = Wide("", Theme.Base, Theme.Muted, 6, 0); t.Controls.Add(hint);
            says = Wide("", Theme.Bold, Theme.Text, 10, 4); t.Controls.Add(says);
            for (int i = 0; i < 5; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(t);
            var foot = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), 0) };
            close = Ui.Btn("Close", (s, e) => Close());
            go = Ui.Btn("Start", (s, e) => { if (plan == null) Start(); else Stop(L.T("Stopped. The PC stays on.")); }, true);
            foot.Controls.Add(close); foot.Controls.Add(go); Controls.Add(foot);
            how.SelectedIndexChanged += (s, e) => Which(); what.SelectedIndexChanged += (s, e) => Which(); how.SelectedIndex = 0;
            program.DropDown += (s, e) => Apps();
            tick.Tick += async (s, e) => await Beat();
            FormClosing += (s, e) =>
            {
                if (plan == null || e.CloseReason != CloseReason.UserClosing) return;
                if (!Ask(this, L.T("Close this window? Then the PC stays on.\n\nTo keep waiting, press No and minimize it."))) e.Cancel = true;
            };
            FormClosed += (s, e) => { plan = null; tick.Dispose(); Awake(false); if (meter != null) { meter.Dispose(); meter = null; } };
        }

        static Label Wide(string text, Font f, Color c, int top, int bottom) { var l = Ui.Lbl(text, f, c); l.Margin = new Padding(0, Ui.S(top), 0, Ui.S(bottom)); l.Dock = DockStyle.Fill; return l; }
        static FlowLayoutPanel Row() { return new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, BackColor = Theme.Bg, Margin = new Padding(0, 0, 0, Ui.S(4)) }; }
        static Label Word(string s) { var l = Ui.Lbl(s, Theme.Bold, Theme.Text); l.AutoSize = false; l.Size = new Size(Ui.S(72), Ui.S(22)); l.Margin = new Padding(0, Ui.S(6), Ui.S(4), 0); return l; }
        internal string Says { get { return says.Text; } }
        internal OffPlan Plan { get { return plan; } }
        void Tell(string s, bool good = false) { says.Text = s; says.ForeColor = good ? Theme.Good : Theme.Text; }

        void Which()
        {
            string w = Whens[Math.Max(0, how.SelectedIndex)];
            inTime.Visible = w == "in"; clock.Visible = w == "clock"; program.Visible = w == "program";
            if (w == "program" && program.Items.Count == 0) Apps();
            string s = w == "quiet" ? L.T("Waits until less than 1 Mbps has come in for 5 minutes. A video or music that plays counts as a download.") : w == "program" ? L.T("For a game that updates, a video being made or a long copy.") : "";
            if (what.SelectedIndex != 1) s = (s + " " + L.T("Save your work first: a program with something unsaved can hold it up.")).Trim();
            hint.Text = s;
        }

        // The programs with a window, without this one.
        internal static Func<List<RunningApp>> OpenApps = () => new Running().Sample().Where(a => a.HasWindow && !a.Self && !a.Windows && a.Path != null).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        void Apps()
        {
            string had = program.SelectedIndex >= 0 && program.SelectedIndex < apps.Count ? apps[program.SelectedIndex].Path : null;
            apps = OpenApps(); program.Items.Clear(); foreach (var a in apps) program.Items.Add(a.Name);
            program.SelectedIndex = apps.Count == 0 ? -1 : Math.Max(0, apps.FindIndex(a => a.Path == had));
        }

        internal void Set(string w, string h, int minutes = 60) { what.SelectedIndex = Array.IndexOf(Whats, w); how.SelectedIndex = Array.IndexOf(Whens, h); int i = Array.IndexOf(Minutes, minutes); if (i >= 0) inTime.SelectedIndex = i; }

        internal void Start()
        {
            string w = Whens[how.SelectedIndex]; var now = DateTime.Now;
            var p = new OffPlan { What = Whats[what.SelectedIndex], When = w == "in" || w == "clock" ? "time" : w };
            if (w == "in") p.At = now.AddMinutes(Minutes[inTime.SelectedIndex]);
            if (w == "clock") p.At = OffPlan.Next(now, new TimeSpan(clock.Value.Hour, clock.Value.Minute, 0));
            if (w == "program") { if (program.SelectedIndex < 0) { Tell(L.T("Open the program first, and pick it here.")); return; } p.Exe = apps[program.SelectedIndex].Path; p.Name = apps[program.SelectedIndex].Name; }
            if (w == "quiet" && meter == null) meter = new LiveMeter();
            plan = p; what.Enabled = how.Enabled = inTime.Enabled = clock.Enabled = program.Enabled = false; go.Text = L.T("Stop");
            Awake(true); tick.Start(); Show(now, null, true);
        }

        void Stop(string why) { plan = null; tick.Stop(); Awake(false); what.Enabled = how.Enabled = inTime.Enabled = clock.Enabled = program.Enabled = true; go.Text = L.T("Start"); Tell(why); }

        // The PC doesn't fall asleep by itself while it waits: a download would stop.
        static void Awake(bool on) { SetThreadExecutionState(on ? 0x80000001 : 0x80000000); }

        async Task Beat()
        {
            var p = plan; if (p == null || busy || asking) return;
            busy = true; double? down = null; bool runs = true; var m = meter;
            try { await Task.Run(() => { if (p.When == "quiet" && m != null) down = m.Read().Down; if (p.When == "program") runs = Runs(p.Exe); }); }
            catch (Exception ex) { Util.Log("Turn off later: " + ex.Message); }
            finally { busy = false; }
            if (IsDisposed || plan != p) return;
            var now = DateTime.Now;
            if (p.When == "time" && (now - p.At).TotalMinutes > 10) { Stop(L.T("The PC was asleep at that time, so nothing was done.")); return; }   // somebody opened the laptop again
            if (!p.Due(now, down, runs)) { Show(now, down, runs); return; }
            asking = true; bool yes;
            try { yes = LastCall(p.What, 60); } finally { asking = false; }
            if (IsDisposed || plan != p) return;
            if (!yes) { Stop(L.T("Stopped. The PC stays on.")); return; }
            Stop(L.T(p.What == "sleep" ? "Going to sleep…" : p.What == "restart" ? "Restarting…" : "Shutting down…"));
            Util.Log("Turn off later: " + p.What + " (" + p.When + ")");
            string err = Do(p.What); if (err != null) Tell(err);
        }

        internal static Func<string, bool> Runs = exe => System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)).Select(x => { using (x) return true; }).ToList().Count > 0;

        void Show(DateTime now, double? down, bool runs)
        {
            var p = plan; if (p == null) return;
            if (p.When == "time")
            {
                var left = p.At - now; int min = (int)Math.Ceiling(left.TotalMinutes);
                string at = p.At.ToString("t", L.Culture), rest = min < 60 ? L.Plural(min, "minute", "minutes") : L.F("{0} h {1} min", min / 60, min % 60);
                Tell(L.F(p.What == "sleep" ? "Goes to sleep at {0}, in {1}." : p.What == "restart" ? "Restarts at {0}, in {1}." : "Turns off at {0}, in {1}.", at, rest), true);
            }
            else if (p.When == "quiet")
                Tell(!down.HasValue ? L.T("Waiting for a connection…") : p.StillFor(now) == 0 ? L.F("Still downloading: {0}.", LiveDialog.Speed(down.Value)) : L.F("Quiet for {0} of 5 minutes ({1} now).", TimeSpan.FromSeconds(p.StillFor(now)).ToString(@"m\:ss"), LiveDialog.Speed(down.Value)), true);
            else Tell(runs ? L.F("Waiting for {0} to close.", p.Name) : L.F("{0} is closed. Making sure it stays closed…", p.Name), true);
        }
    }

    // The last minute, above everything else. Doing nothing means yes.
    class OffSoon : Form
    {
        readonly Label says; int left; readonly string what;

        public static bool Ask(string what, int seconds) { using (var f = new OffSoon(what, seconds)) return f.ShowDialog() == DialogResult.OK; }

        internal OffSoon(string w, int seconds)
        {
            what = w; left = seconds;
            Text = L.T("Turn off later"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.FixedDialog; MinimizeBox = MaximizeBox = false; ShowIcon = false; TopMost = !Program.Testing; StartPosition = FormStartPosition.CenterScreen; ClientSize = new Size(Ui.S(420), Ui.S(140));
            says = Ui.Lbl("", Theme.Head, Theme.Text); says.AutoSize = false; says.TextAlign = ContentAlignment.MiddleCenter; says.Dock = DockStyle.Fill; Controls.Add(says);
            var foot = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), 0) };
            var no = Ui.Btn("Cancel", (s, e) => DialogResult = DialogResult.Cancel, true); foot.Controls.Add(no); foot.Controls.Add(Ui.Btn("Do it now", (s, e) => DialogResult = DialogResult.OK)); Controls.Add(foot);
            CancelButton = no; ActiveControl = no;
            var tick = new System.Windows.Forms.Timer { Interval = 1000 }; tick.Tick += (s, e) => { left--; if (left <= 0) { tick.Stop(); DialogResult = DialogResult.OK; } else Tell(); };
            Shown += (s, e) => { tick.Start(); Activate(); }; FormClosed += (s, e) => tick.Dispose();
            Tell();
        }

        void Tell() { says.Text = L.F(what == "sleep" ? "The PC goes to sleep in {0} seconds." : what == "restart" ? "The PC restarts in {0} seconds." : "The PC turns off in {0} seconds.", left); }
    }
}
