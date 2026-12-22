using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    class WakeEvent
    {
        public DateTime Slept, Woke;   // local time
        public int Type;
        public string Text = "", Owner = "", Context = "";
        public string Who;             // in words (English; shown translated)
        public string Detail = "";     // the device or timer, as Windows names it
        public bool ByItself;          // not the power button, a key or the mouse
    }

    // Repair → Sleep and wake: what woke the PC lately (Windows' own record), which devices may wake it, and wake
    // timers. Reading needs nothing; stopping a device or the timers needs administrator, and History undoes both.
    static class Sleep
    {
        // ---------- What woke it ----------

        public static List<WakeEvent> Wakes(int max = 60)
        {
            var l = new List<WakeEvent>();
            try
            {
                var q = new System.Diagnostics.Eventing.Reader.EventLogQuery("System", System.Diagnostics.Eventing.Reader.PathType.LogName,
                    "*[System[Provider[@Name='Microsoft-Windows-Power-Troubleshooter'] and (EventID=1)]]") { ReverseDirection = true };
                using (var r = new System.Diagnostics.Eventing.Reader.EventLogReader(q))
                    for (var e = r.ReadEvent(); e != null && l.Count < max; e = r.ReadEvent())
                        using (e)
                        {
                            var w = FromXml(e.ToXml());
                            if (w != null) l.Add(w);
                        }
            }
            catch (Exception ex) { Util.Log("Sleep and wake: " + ex.Message); }
            return l;
        }

        internal static string Field(string xml, string name)   // one named value of an event's data (also used by Crashes)
        {
            var m = Regex.Match(xml, "Name='" + name + "'>([^<]*)<");
            return m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value).Trim() : "";
        }

        public static WakeEvent FromXml(string xml)
        {
            DateTime slept, woke;
            if (!DateTime.TryParse(Field(xml, "SleepTime"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out slept)) return null;
            if (!DateTime.TryParse(Field(xml, "WakeTime"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out woke)) return null;
            int type;
            int.TryParse(Field(xml, "WakeSourceType"), out type);
            var w = new WakeEvent { Slept = slept.ToLocalTime(), Woke = woke.ToLocalTime(), Type = type, Text = Field(xml, "WakeSourceText"),
                                    Owner = Field(xml, "WakeTimerOwner"), Context = Field(xml, "WakeTimerContext") };
            Describe(w);
            return w;
        }

        // Windows' wake source types: 0 unknown, 1 a fixed button (power), 2 and 3 a timer, 4 Windows itself, 5 a device.
        public static void Describe(WakeEvent w)
        {
            string kind = DeviceKind(w.Text);
            if (w.Type == 2 || w.Type == 3 || kind == "Wake alarm")
            {
                w.Who = "Wake timer"; w.ByItself = true;
                w.Detail = w.Context.Length > 0 ? w.Context : w.Owner.Length > 0 ? w.Owner : w.Text;
            }
            else if (w.Type == 1 && w.Text.Length == 0) { w.Who = "Power button"; w.ByItself = false; }
            else if (w.Type == 4) { w.Who = "Windows itself"; w.ByItself = true; }
            // Windows often can't tell after hibernate (hybrid sleep), even when the power button woke it: not counted as "by itself".
            else if (w.Text.Length == 0) { w.Who = "Unknown (Windows didn't record it)"; w.ByItself = false; }
            else
            {
                w.Detail = w.Text;
                w.Who = kind;
                w.ByItself = kind == "Network card";
            }
        }

        static readonly Regex Mouse = new Regex(@"keyboard|teclado|mouse|rat[oó]n|\bhid\b|razer|logitech|corsair|steelseries|basilisk|touchpad|trackpad|system controller|consumer control|controlador del sistema|control del consumidor", RegexOptions.IgnoreCase);
        static readonly Regex Net = new Regex(@"ethernet|wi-?fi|wireless|wlan|\blan\b|gbe|network|\bred\b|802\.11|killer|realtek pcie|inal[aá]mbric", RegexOptions.IgnoreCase);
        static readonly Regex Usb = new Regex(@"\busb\b|xhci|extensible host|host controller", RegexOptions.IgnoreCase);
        static readonly Regex Alarm = new Regex(@"wake alarm|alarma|\brtc\b|real time clock|reloj", RegexOptions.IgnoreCase);

        public static string DeviceKind(string name)
        {
            if (string.IsNullOrEmpty(name)) return "Device";
            if (Alarm.IsMatch(name)) return "Wake alarm";
            if (Net.IsMatch(name)) return "Network card";
            if (Usb.IsMatch(name)) return "USB controller";
            if (Mouse.IsMatch(name)) return "Keyboard or mouse";
            return "Device";
        }

        public static string Advice(string kind)
        {
            switch (kind)
            {
                case "Keyboard or mouse": return "Keep it to wake the PC with a key or a click. Turn it off if a bumped mouse keeps waking it.";
                case "Network card": return "Wakes it when another device asks over the network (Wake-on-LAN, remote access apps, a home server). Turn it off only if you never wake this PC from another device.";
                case "USB controller": return "A USB keyboard or mouse wakes the PC through it. Keep it unless the PC wakes by itself.";
                default: return "Turn it off if the PC wakes up by itself.";
            }
        }

        // "Last 30 days: woke up by itself 4 times (network card 3, unknown 1)." (null when it never did)
        public static string ByItselfSummary(List<WakeEvent> l, int days)
        {
            var mine = l.Where(w => w.ByItself && w.Woke >= DateTime.Now.AddDays(-days)).ToList();
            if (mine.Count == 0) return null;
            var parts = mine.GroupBy(w => w.Who).OrderByDescending(g => g.Count()).Select(g => L.T(Short(g.Key)) + " " + g.Count());
            return L.F("It woke up by itself {0} in the last {1} days ({2}).", Util.Plural(mine.Count, "time", "times"), days, string.Join(", ", parts));
        }

        static string Short(string who) { return who == "Network card" ? "network card" : who == "Wake timer" ? "wake timer" : who == "Windows itself" ? "Windows" : who; }

        // ---------- What can wake it ----------

        static Encoding Oem { get { try { return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage); } catch { return Encoding.Default; } } }

        static List<string> Query(string what)
        {
            var r = Util.Run("powercfg.exe", "/devicequery " + what, 30000, Oem);
            return r.Out.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        }

        // Devices allowed to wake the PC now (only names Windows also lists as able to: "NONE" in any language drops out).
        public static List<string> Armed()
        {
            var can = new HashSet<string>(Query("wake_programmable"), StringComparer.OrdinalIgnoreCase);
            return Query("wake_armed").Where(can.Contains).ToList();
        }

        // Wake timers in the power plan: 0 off, 1 on, 2 important ones only. { plugged in, on battery }, or null.
        public static int[] Timers()
        {
            var r = Util.Run("powercfg.exe", "/q SCHEME_CURRENT 238c9fa8-0aad-41ed-83f4-97be242c8f20 bd3b718a-0680-4d9d-8ab2-e1d2b4ac806d", 30000, Oem);
            return ParseTimers(r.Out);
        }

        public static int[] ParseTimers(string output)
        {
            var m = Regex.Matches(output ?? "", @"0x([0-9a-fA-F]{8})");
            if (m.Count < 2) return null;
            return new[] { Convert.ToInt32(m[m.Count - 2].Groups[1].Value, 16), Convert.ToInt32(m[m.Count - 1].Groups[1].Value, 16) };
        }

        public static string TimersWord(int v) { return v == 0 ? "not allowed" : v == 2 ? "only important ones" : "allowed"; }

        // ---------- Changes (administrator; History undoes them) ----------

        static string Done(ProcResult r) { return r.Code == 0 ? null : ((r.Err + " " + r.Out).Trim().Length > 0 ? (r.Err + " " + r.Out).Trim() : L.F("powercfg ended with code {0}.", r.Code)); }

        public static string StopDevice(string name)
        {
            if (!Util.IsAdmin) return L.T("Needs administrator.");
            if (name.IndexOf('"') >= 0) return L.T("That name can't be used.");
            string err = Done(Util.Run("powercfg.exe", "/devicedisablewake \"" + name + "\"", 30000, Oem));
            if (err != null) return err;
            Util.Log("Sleep and wake: stopped " + name + " waking the PC");
            History.Add("Repair", L.F("Stopped {0} waking the PC", name), "", "wake-device", name);
            return null;
        }

        public static string UndoDevice(string name)
        {
            if (!Util.IsAdmin) return L.T("Needs administrator.");
            return Done(Util.Run("powercfg.exe", "/deviceenablewake \"" + name.Replace("\"", "") + "\"", 30000, Oem));
        }

        public static string SetTimers(int ac, int dc, bool record)
        {
            var before = Timers();
            if (ac < 0 || ac > 2 || dc < 0 || dc > 2) return L.T("Nothing to put back.");
            const string s = "SCHEME_CURRENT 238c9fa8-0aad-41ed-83f4-97be242c8f20 bd3b718a-0680-4d9d-8ab2-e1d2b4ac806d ";
            string err = Done(Util.Run("powercfg.exe", "/setacvalueindex " + s + ac, 30000, Oem))
                      ?? Done(Util.Run("powercfg.exe", "/setdcvalueindex " + s + dc, 30000, Oem))
                      ?? Done(Util.Run("powercfg.exe", "/setactive SCHEME_CURRENT", 30000, Oem));
            if (err != null) return err;
            Util.Log("Sleep and wake: wake timers " + ac + "/" + dc);
            if (record && before != null)
                History.Add("Repair", ac == 0 ? L.T("Turned off wake timers") : L.T("Turned on wake timers"), "", "wake-timers", before[0] + "|" + before[1]);
            return null;
        }

        public static string UndoTimers(string data)
        {
            var p = (data ?? "").Split('|');
            int ac, dc;
            if (p.Length != 2 || !int.TryParse(p[0], out ac) || !int.TryParse(p[1], out dc)) return L.T("Nothing to put back.");
            return SetTimers(ac, dc, false);
        }
    }

    class SleepDialog : Form
    {
        readonly DataGridView gWake, gArmed;
        readonly Label summary, timers, status;
        readonly Button stop, timerBtn;
        int[] timerNow;

        public static void Open(IWin32Window owner) { using (var d = new SleepDialog()) d.ShowDialog(owner); }

        internal SleepDialog()   // internal: the screenshot test opens it
        {
            Text = L.T("Sleep and wake"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Ui.S(820), Ui.S(640));
            MinimumSize = new Size(Ui.S(640), Ui.S(520));

            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Bg, Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), 0) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Func<string, Font, Color, Label> label = (s, f, c) => new Label { UseMnemonic = false, Text = L.T(s), Font = f, ForeColor = c, AutoSize = true, MaximumSize = new Size(Ui.S(780), 0), Margin = new Padding(0, Ui.S(4), 0, Ui.S(4)) };
            t.Controls.Add(label("Why the PC woke up the last times it slept, and what's allowed to wake it. A network card or a wake timer can wake it at night; a mouse that gets bumped can too.", Theme.Base, Theme.Muted));
            t.Controls.Add(label("What woke it lately", Theme.Bold, Theme.Text));
            gWake = Ui.Grid();
            gWake.MultiSelect = false;
            Ui.Col(gWake, "Woke up", 18, "g");
            Ui.Col(gWake, "Asleep for", 12);
            Ui.Tr(Ui.Col(gWake, "Woken by", 22));
            Ui.Col(gWake, "Details", 48);
            t.Controls.Add(gWake);
            summary = label("", Theme.Base, Theme.Text);
            t.Controls.Add(summary);
            t.Controls.Add(label("What can wake it", Theme.Bold, Theme.Text));
            gArmed = Ui.Grid();
            gArmed.MultiSelect = false;
            Ui.Col(gArmed, "Device", 30);
            Ui.Tr(Ui.Col(gArmed, "Kind", 16));
            Ui.Tr(Ui.Col(gArmed, "What to do", 54));
            Ui.Wrap(gArmed, 2);
            Lookup.Attach(gArmed, 0, -1, L.T("device"));
            gArmed.SelectionChanged += (s, e) =>
            {
                var r = gArmed.SelectedRows.Count > 0 ? gArmed.SelectedRows[0] : null;
                var d = r == null ? null : r.Tag as string;
                if (d != null) status.Text = d + ": " + L.T(Sleep.Advice(Sleep.DeviceKind(d)));
            };
            t.Controls.Add(gArmed);
            timers = label("", Theme.Base, Theme.Text);
            t.Controls.Add(timers);
            status = label("", Theme.Base, Theme.Muted);
            t.Controls.Add(status);
            foreach (var h in new[] { 0, 1 }) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(t);

            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), 0) };
            var close = Ui.Btn("Close", (s, e) => Close());
            stop = Ui.Btn("Stop this one waking the PC", async (s, e) => await StopSelected());
            timerBtn = Ui.Btn("Turn wake timers off", async (s, e) => await ToggleTimers());
            bar.Controls.Add(close); bar.Controls.Add(stop); bar.Controls.Add(timerBtn);
            Controls.Add(bar);
            CancelButton = close;
            Load += async (s, e) => await Reload();
        }

        static string Span(TimeSpan d)
        {
            if (d.TotalMinutes < 1) return L.T("under a minute");
            if (d.TotalHours < 1) return L.F("{0} min", (int)d.TotalMinutes);
            if (d.TotalDays < 1) return L.F("{0} h {1} min", (int)d.TotalHours, d.Minutes);
            return L.F("{0} d {1} h", (int)d.TotalDays, d.Hours);
        }

        internal async Task Reload()
        {
            status.Text = L.T("Reading Windows' sleep record…");
            Ui.Empty(gWake, null); Ui.Empty(gArmed, null);
            List<WakeEvent> wakes = null; List<string> armed = null;
            await Task.Run(() => { wakes = Sleep.Wakes(); armed = Sleep.Armed(); timerNow = Sleep.Timers(); });
            if (IsDisposed) return;
            gWake.Rows.Clear();
            foreach (var w in wakes)
            {
                int i = gWake.Rows.Add(w.Woke, Span(w.Woke - w.Slept), w.Who, w.Detail);
                gWake.Rows[i].Tag = w;
                if (w.ByItself) gWake.Rows[i].Cells[2].Style.ForeColor = Theme.Warn;
            }
            gWake.ClearSelection();
            string by = Sleep.ByItselfSummary(wakes, 30);
            summary.Text = wakes.Count == 0 ? L.T("Windows has no record of the PC waking from sleep.")
                         : by ?? L.T("In the last 30 days it only woke up when you pressed the power button or used the keyboard or mouse.");
            summary.ForeColor = by != null ? Theme.Warn : Theme.Text;
            gArmed.Rows.Clear();
            foreach (var d in armed)
            {
                string kind = Sleep.DeviceKind(d);
                int i = gArmed.Rows.Add(d, kind, L.T(Sleep.Advice(kind)));
                gArmed.Rows[i].Tag = d;
            }
            gArmed.ClearSelection();
            Ui.Empty(gWake, "Windows has no record of the PC waking from sleep.", false);
            Ui.Empty(gArmed, "No device is allowed to wake the PC.");
            if (timerNow == null) timers.Text = L.T("Couldn't read the wake timer setting.");
            else timers.Text = L.F("Wake timers (scheduled tasks and updates waking the PC): {0} when plugged in, {1} on battery.", L.T(Sleep.TimersWord(timerNow[0])), L.T(Sleep.TimersWord(timerNow[1])));
            timerBtn.Text = timerNow != null && timerNow[0] == 0 && timerNow[1] == 0 ? L.T("Turn wake timers on") : L.T("Turn wake timers off");
            status.Text = armed.Count == 0 ? L.T("No device is allowed to wake the PC.") : Util.IsAdmin ? L.T("Changes are listed in History, where you can undo them.") : L.T("Changing what can wake the PC needs administrator. History can undo every change.");
        }

        async Task StopSelected()
        {
            var r = gArmed.SelectedRows.Count > 0 ? gArmed.SelectedRows[0] : gArmed.CurrentRow;
            string name = r == null ? null : r.Tag as string;
            if (name == null) { status.Text = L.T("Select a device in the list first."); return; }
            if (!Util.IsAdmin) { MessageBox.Show(this, L.T("Changing what can wake the PC needs administrator rights. Use \"Restart as administrator\" at the bottom left."), "Cantos PC Tuner"); return; }
            string kind = Sleep.DeviceKind(name);
            string warn = kind == "Network card" ? "\n\n" + L.T("If you wake this PC from your phone, another computer or a home server (Wake-on-LAN), that stops working.")
                        : kind == "Keyboard or mouse" ? "\n\n" + L.T("Then only the power button (or another keyboard) wakes the PC.") : "";
            if (MessageBox.Show(this, L.F("Stop {0} waking the PC?", name) + warn + "\n\n" + L.T("History can undo it."), "Cantos PC Tuner", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            string err = await Task.Run(() => Sleep.StopDevice(name));
            if (IsDisposed) return;
            if (err != null) MessageBox.Show(this, L.F("That didn't work: {0}", err), "Cantos PC Tuner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            await Reload();
            if (err == null) status.Text = "✓ " + L.F("{0} no longer wakes the PC. Undo is in History.", name);
        }

        async Task ToggleTimers()
        {
            if (timerNow == null) return;
            bool off = timerNow[0] == 0 && timerNow[1] == 0;
            if (!off && MessageBox.Show(this, L.T("Turn off wake timers?\n\nScheduled tasks, including Windows Update's night-time restarts and maintenance, can no longer wake the PC. They run the next time it's awake instead.\n\nHistory can undo it."),
                                        "Cantos PC Tuner", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            string err = await Task.Run(() => off ? Sleep.SetTimers(1, 1, true) : Sleep.SetTimers(0, 0, true));
            if (IsDisposed) return;
            if (err != null) MessageBox.Show(this, L.F("That didn't work: {0}", err) + (Util.IsAdmin ? "" : "\n\n" + L.T("It may need administrator (Restart as administrator, bottom left).")), "Cantos PC Tuner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            await Reload();
            if (err == null) status.Text = "✓ " + (off ? L.T("Wake timers are on again.") : L.T("Wake timers are off. Undo is in History."));
        }
    }
}
