using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // "Keep the PC awake": for a download, a long copy or a presentation. No setting is changed: it's a request to Windows that ends
    // with it, with this program, or when the PC is switched off.
    static class Awake
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Reason { public uint Version, Flags; [MarshalAs(UnmanagedType.LPWStr)] public string Text; }
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr PowerCreateRequest(ref Reason r);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool PowerSetRequest(IntPtr h, int type);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        static IntPtr handle = IntPtr.Zero; static System.Threading.Timer clock; static LiveMeter meter; static int busy; static OffPlan plan; static readonly object gate = new object();
        internal static bool ScreenToo; public static bool On { get { return plan != null; } } internal static OffPlan Plan { get { return plan; } } internal static string Ended { get; private set; } internal static double? Down;
        // The self-test puts stand-ins here. Hold: ask Windows, or let go.
        internal static Func<bool, bool, bool> Hold = Ask_; internal static Func<double?> Speed = () => { if (meter == null) meter = new LiveMeter(); return meter.Read().Down; }; internal static Func<string, bool> Runs = exe => OffDialog.Runs(exe);

        static bool Ask_(bool on, bool screen)
        {
            if (handle != IntPtr.Zero && handle != new IntPtr(-1)) CloseHandle(handle); handle = IntPtr.Zero; if (!on) return true; var r = new Reason { Flags = 1, Text = "Cantos PC Tuner: Keep the PC awake" }; handle = PowerCreateRequest(ref r); if (handle == IntPtr.Zero || handle == new IntPtr(-1)) return false; return PowerSetRequest(handle, 1) && (!screen || PowerSetRequest(handle, 0));
        }

        internal static bool Start(OffPlan p, bool screen) { lock (gate) { Stop(null); if (!Hold(true, screen)) { Hold(false, false); return false; } ScreenToo = screen; plan = p; Ended = null; clock = new System.Threading.Timer(x => Beat(DateTime.Now), null, 5000, 5000); return true; } }
        internal static void Stop(string why) { lock (gate) { if (clock != null) clock.Dispose(); clock = null; if (plan != null) Hold(false, false); plan = null; Ended = why; if (meter != null) { meter.Dispose(); meter = null; } } }

        internal static void Beat(DateTime now)
        {
            if (System.Threading.Interlocked.Exchange(ref busy, 1) == 1) return; try
            {
                var p = plan; if (p == null || p.When == "never") return; double? d = p.When == "quiet" ? Speed() : null; Down = d; bool runs = p.When != "program" || Runs(p.Exe); lock (gate) if (plan == p && p.Due(now, d, runs)) { Stop(L.F(p.When == "time" ? "It ended at {0}. The PC may sleep again." : p.When == "quiet" ? "The download was done at {0}. The PC may sleep again." : "The program was closed at {0}. The PC may sleep again.", now.ToString("t", L.Culture))); Util.Log("Keep awake: ended"); }
            }
            catch (Exception ex) { Util.Log("Keep awake: " + ex.Message); } finally { busy = 0; }
        }

        internal static string Say(DateTime now)
        {
            var p = plan; if (p == null) return Ended ?? ""; string s = p.When == "never" ? L.T("The PC stays awake until you press Stop.") : p.When == "time" ? L.F("The PC stays awake until {0}.", p.At.ToString(p.At.Date == now.Date ? "t" : "g", L.Culture)) : p.When == "program" ? L.F("The PC stays awake until {0} is closed.", p.Name) : L.T("The PC stays awake until the download is done.") + (Down.HasValue ? " " + L.F("{0} now.", LiveDialog.Speed(Down.Value)) : ""); return s + " " + L.T(ScreenToo ? "The screen stays on too." : "The screen may turn off.");
        }
    }

    class AwakeDialog : CardDialog
    {
        static readonly string[] Ways = { "never", "in", "clock", "quiet", "program" }; static readonly int[] Minutes = { 30, 60, 120, 180, 240, 360, 480, 720 };
        internal readonly ComboBox How, Long, Which; internal readonly DateTimePicker Clock; internal readonly CheckBox Screen_; readonly Label says, hint; readonly Button go; List<RunningApp> apps = new List<RunningApp>(); readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 1000 };
        public static void Open(IWin32Window owner) { using (var d = new AwakeDialog()) d.ShowDialog(owner); }

        internal AwakeDialog() : base("Keep the PC awake", 620)
        {
            var p = Part("How long?", "For a download overnight, a long copy or a presentation. No setting of Windows is changed. It ends when it's done, when you press Stop, or when Cantos PC Tuner is closed; this window can be closed."); How = Ui.Combo(260); How.AccessibleName = L.T("How long?"); How.Items.AddRange(new object[] { L.T("Until I stop it"), L.T("For some time"), L.T("Until a time"), L.T("Until the download is done"), L.T("As long as a program is open") }); Long = Ui.Combo(130); Long.AccessibleName = L.T("For some time"); foreach (int m in Minutes) Long.Items.Add(m < 60 ? L.Plural(m, "minute", "minutes") : L.Plural(m / 60, "hour", "hours")); Long.SelectedIndex = 1;
            Clock = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = L.Culture.DateTimeFormat.ShortTimePattern, ShowUpDown = true, Width = Ui.S(110), Value = DateTime.Today.AddHours(7), Margin = new Padding(0, Ui.S(3), Ui.S(8), 0), AccessibleName = L.T("Until a time") }; Which = Ui.Combo(240); Which.AccessibleName = L.T("As long as a program is open"); Row(p, How, Long, Clock, Which); hint = Ui.Lbl("", Theme.Base, Theme.Muted); hint.MaximumSize = new Size(Inside, 0); hint.Margin = new Padding(0, Ui.S(6), 0, 0); p.Controls.Add(hint);
            Screen_ = Tick("The screen stays on too", Awake.On && Awake.ScreenToo); p.Controls.Add(Screen_); says = Says(p); go = Ui.Btn("Start", (s, e) => Press(), true); Row(p, go); How.SelectedIndexChanged += (s, e) => Which_(); How.SelectedIndex = 0; tick.Tick += (s, e) => Show_(); FormClosed += (s, e) => tick.Dispose(); tick.Start(); Show_(); Ready();
        }
        internal string Answer { get { return says.Text; } }

        void Which_()
        {
            string w = Ways[Math.Max(0, How.SelectedIndex)]; Long.Visible = w == "in"; Clock.Visible = w == "clock"; Which.Visible = w == "program"; if (w == "program" && Which.Items.Count == 0) { apps = OffDialog.OpenApps(); foreach (var a in apps) Which.Items.Add(a.Name); Which.SelectedIndex = apps.Count > 0 ? 0 : -1; }
            hint.Text = w == "quiet" ? L.T("Waits until less than 1 Mbps has come in for 5 minutes. A video or music that plays counts as a download.") : ThisPc.IsLaptop() ? L.T("A laptop still sleeps when its lid is closed.") : ""; hint.Visible = hint.Text.Length > 0;
        }

        internal void Press()
        {
            if (Awake.On) { Awake.Stop(null); Show_(); return; } string w = Ways[How.SelectedIndex]; var now = DateTime.Now; var p = new OffPlan { What = "awake", When = w == "in" || w == "clock" ? "time" : w }; if (w == "in") p.At = now.AddMinutes(Minutes[Long.SelectedIndex]); if (w == "clock") p.At = OffPlan.Next(now, new TimeSpan(Clock.Value.Hour, Clock.Value.Minute, 0));
            if (w == "program") { if (Which.SelectedIndex < 0) { Tell(says, Sev.Warn, L.T("Open the program first, and pick it here.")); return; } p.Exe = apps[Which.SelectedIndex].Path; p.Name = apps[Which.SelectedIndex].Name; } if (!Awake.Start(p, Screen_.Checked)) { Tell(says, Sev.Warn, L.T("Windows didn't allow it.")); return; } Show_();
        }
        void Show_() { bool on = Awake.On; go.Text = L.T(on ? "Stop" : "Start"); How.Enabled = Long.Enabled = Clock.Enabled = Which.Enabled = Screen_.Enabled = !on; string s = Awake.Say(DateTime.Now); if (on || s.Length > 0 || says.ForeColor == Theme.For(Sev.Good)) Tell(says, on ? Sev.Good : Sev.Info, s); }
    }
}
