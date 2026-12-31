using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCTuner
{
    // Settings → Icon by the clock: a small copy of the program without its window, for quick actions and Game boost. It runs
    // without administrator rights, starts only when it's turned on, and ends from its own menu.
    static class Tray
    {
        const string Name = @"Local\CantosPCTuner-Icon", Bye = Name + "-stop"; internal const string RunName = "Cantos PC Tuner icon";
        internal static string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool On { get { return Settings.Bool("tray", false); } }
        public static bool AtStart { get { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(RunName) != null; } }
        public static bool Running { get { Mutex m; if (!Mutex.TryOpenExisting(Name, MutexRights.Synchronize, out m)) return false; m.Dispose(); return true; } }

        // The self-test has stand-ins for these two.
        internal static Func<bool> Launch = () => Power.Armed && Unelevated.Start(Application.ExecutablePath, "--tray");
        internal static Action Stop = () => { EventWaitHandle e; if (EventWaitHandle.TryOpenExisting(Bye, EventWaitHandleRights.Modify | EventWaitHandleRights.Synchronize, out e)) { e.Set(); e.Dispose(); } };

        // null, or what went wrong.
        internal static string Set(bool on, bool atStart)
        {
            try
            {
                Settings.SetBool("tray", on); using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) if (on && atStart) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\" --tray"); else k.DeleteValue(RunName, false);
                if (!on) Stop(); else if (!Running) Launch(); return null;
            }
            catch (Exception ex) { Util.Log("Icon by the clock: " + ex.Message); return ex.Message; }
        }

        // At the start of the program: the icon is there when it should be, and start-up points at this copy.
        internal static void Ensure() { if (!On) return; if (AtStart) Set(true, true); else if (!Running) Launch(); }

        internal static ContextMenuStrip Menu(Action<string> act)
        {
            var m = Lookup.NewMenu(); Action<string, string, bool> add = (id, text, bold) => Lookup.Add(m, L.T(text), () => act(id), bold);
            add("open", "Open Cantos PC Tuner", true); add("clean", "Clean junk…", false); m.Items.Add(new ToolStripSeparator()); add("mini", "Live numbers in a strip", false); add("boost", "Game boost…", false); add("close", "Close my background apps now", false); add("again", "Open them again", false); add("off", "Turn off later…", false);
            m.Items.Add(new ToolStripSeparator()); add("settings", "Settings", false); add("exit", "Close this icon", false);
            m.Opening += (s, e) => { int n = Boost.Chosen.Count, shut = Boost.Closed.Count; foreach (ToolStripItem i in m.Items) { if (i.Text == L.T("Close my background apps now")) i.Enabled = n > 0 && shut == 0; if (i.Text == L.T("Open them again")) i.Enabled = shut > 0; } }; return m;
        }

        public static int Run()
        {
            bool first; using (var one = new Mutex(true, Name, out first)) using (var bye = new EventWaitHandle(false, EventResetMode.AutoReset, Bye))
            {
                if (!first) return 0;
                using (var icon = new NotifyIcon { Text = "Cantos PC Tuner" }) using (var tick = new System.Windows.Forms.Timer { Interval = 1000 })
                {
                    try { icon.Icon = Theme.AppIcon; } catch (Exception) { icon.Icon = SystemIcons.Application; } bool busy = false; int n = 0; Action leave = () => { icon.Visible = false; Application.Exit(); };
                    Action<string> page = p => { if (!Unelevated.Start(Application.ExecutablePath, p == null ? "" : "--page " + p)) Util.Log("Icon by the clock: the program didn't open"); };
                    Action<Func<string>> work = f => { if (busy) return; busy = true; Task.Run(() => { try { return f(); } catch (Exception ex) { return ex.Message; } }).ContinueWith(t => { busy = false; icon.ShowBalloonTip(6000, L.T("Game boost"), t.Result, ToolTipIcon.None); }, TaskScheduler.FromCurrentSynchronizationContext()); };
                    Action<string> act = id =>
                    {
                        if (id == "open") page(null); else if (id == "clean") page("cleaner"); else if (id == "settings") page("settings"); else if (id == "close") work(() => Boost.Begin(0)); else if (id == "again") work(Boost.End);
                        else if (id == "mini") LiveDialog.Strip(); else if (id == "off") OffDialog.Open(null); else if (id == "boost") { if (busy) return; busy = true; try { BoostDialog.Open(null); } finally { busy = false; } }
                        else if (id == "exit") { if (OffDialog.Waiting && MessageBox.Show(L.T("Turn off later is waiting. Close everything? Then the PC stays on."), "Cantos PC Tuner", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return; leave(); }
                    };
                    icon.ContextMenuStrip = Menu(act); icon.MouseDoubleClick += (s, e) => { if (e.Button == MouseButtons.Left) act("open"); };
                    tick.Tick += (s, e) => { if (bye.WaitOne(0)) { leave(); return; } if (++n % 4 == 0) { Settings.Reload(); Task.Run(() => { Boost.Tick(); ReadyToPlay.Tick(); }); } }; icon.Visible = true; tick.Start(); Application.Run(); icon.Visible = false;
                }
            }
            return 0;
        }
    }
}
