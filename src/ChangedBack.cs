using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // "Windows changed it back": switches that were set here, but aren't set any more. History knows what was set and when, so nothing
    // else is kept. A big Windows update does it now and then, and so do programs that switch themselves on again.
    static class ChangedBack
    {
        internal class Item { public string Id, Name, Entry; public DateTime When; public bool Admin; public Tweak Tweak; public StartupItem Start; }   // Entry: the change in History it's about

        // The self-test puts stand-ins here.
        internal static Func<List<HistoryEntry>> Past = History.Load; internal static Func<List<StartupItem>> Starts = StartupMgr.List; internal static Func<Tweak, bool?> Now = t => t.IsOn(); internal static Func<string> Windows = () => { string v; return PlayWith.Windows().TryGetValue("windows", out v) ? v : ""; };
        internal static Func<Item, string> Again = i => i.Tweak != null ? Tweaks.Set(i.Tweak, true) : StartupMgr.SetEnabled(i.Start, false);

        static HashSet<string> Left { get { return new HashSet<string>((Settings.Get("backLeft") ?? "").Split('|').Where(x => x.Length > 0)); } }
        internal static void Forget(IEnumerable<Item> l) { var s = Left; foreach (var i in l) s.Add(i.Entry); Settings.Set("backLeft", s.Count == 0 ? null : string.Join("|", s.Reverse().Take(200).Reverse())); }

        // The newest thing that was done here with each switch, unless it was undone since.
        internal static List<Item> Look()
        {
            var l = new List<Item>(); var past = Past().Where(e => !e.Undone).OrderByDescending(e => e.When).ToList(); var left = Left; var tw = past.Where(e => e.UndoKind == "tweak").ToList();
            foreach (var t in Tweaks.All)
            {
                var names = new[] { t.Name, L.Spanish(t.Name) }; var back = new[] { "Back to Windows' default: {0}", L.Spanish("Back to Windows' default: {0}") }; var last = tw.FirstOrDefault(e => names.Contains(e.Title) || back.Any(b => names.Any(n => e.Title == string.Format(b, n)))); if (last == null || !names.Contains(last.Title) || left.Contains(last.Id)) continue;
                bool? on; try { on = Now(t); } catch (Exception ex) { Util.Log("Changed back: " + ex.Message); continue; } if (on == false) l.Add(new Item { Id = "tweak:" + t.Id, Name = L.T(t.Name), Entry = last.Id, When = last.When, Admin = t.Admin, Tweak = t });
            }
            var st = past.Where(e => e.UndoKind == "startup").Select(e => new { E = e, F = e.UndoData.Split('|') }).Where(x => x.F.Length == 7).GroupBy(x => string.Join("|", x.F.Take(6))).Select(g => g.First()).Where(x => x.F[6] == "1" && !left.Contains(x.E.Id)).ToList(); if (st.Count == 0) return l;   // "1": it was on, so it was turned off here
            List<StartupItem> now; try { now = Starts(); } catch (Exception ex) { Util.Log("Changed back: " + ex.Message); return l; }
            foreach (var x in st) { string key = string.Join("|", x.F.Take(6)); var i = now.FirstOrDefault(q => q.Enabled && History.StartupData(q, true).StartsWith(key + "|", StringComparison.OrdinalIgnoreCase)); if (i != null) l.Add(new Item { Id = "start:" + key, Name = L.F("{0} starts with Windows again", i.Name), Entry = x.E.Id, When = x.E.When, Admin = i.Kind == "Task" || i.Hive == Microsoft.Win32.RegistryHive.LocalMachine, Start = i }); } return l;
        }

        // Whether Windows was updated since everything was still as set.
        internal static bool Updated() { string was = Settings.Get("backWin"), now = Windows(); return was != null && now.Length > 0 && was != now; }

        // For the Overview.
        public static List<Finding> Check()
        {
            var l = Look(); if (l.Count == 0) { string now = Windows(); if (now.Length > 0 && Settings.Get("backWin") != now) Settings.Set("backWin", now); return new List<Finding>(); }
            return new List<Finding> { new Finding(Sev.Info, "Windows tidy-up", L.F("{0} you made here changed back", L.Plural(l.Count, "setting", "settings")), string.Join(", ", l.Take(4).Select(i => i.Name)) + (l.Count > 4 ? "…" : "") + ". " + L.T(Updated() ? "Windows was updated in between, and that does it now and then." : "Windows updates and programs do that now and then. Open sets them again, or leaves them as they are."), "tool:changed-back") };
        }
    }

    class ChangedBackDialog : CardDialog
    {
        readonly Label says; readonly FlowLayoutPanel list; readonly Button set, leave; internal List<ChangedBack.Item> Items = new List<ChangedBack.Item>(); internal readonly List<CheckBox> Boxes = new List<CheckBox>();
        public static void Open(IWin32Window owner) { using (var d = new ChangedBackDialog()) d.ShowDialog(owner); }

        internal ChangedBackDialog() : base("Windows changed it back", 700)
        {
            var p = Part("Is everything still the way you set it?", "After a big update some settings are Windows' own again, and some programs switch themselves back on. This compares what you set here, as written in History, with what it is now."); says = Says(p); list = Part(null, null); list.Visible = false;
            set = Ui.Btn("Set the ticked ones again", async (s, e) => await Do(true), true); leave = Ui.Btn("Leave the ticked ones as they are", async (s, e) => await Do(false)); foot.Controls.Add(set); foot.Controls.Add(leave); set.Enabled = leave.Enabled = false; Ready(); Shown += async (s, e) => await Look(null);
        }
        internal string Answer { get { return says.Text; } }

        internal async Task Look(string first)
        {
            Tell(says, Sev.Info, L.T("Looking…")); List<ChangedBack.Item> l = null; bool upd = false; await Task.Run(() => { try { l = ChangedBack.Look(); upd = ChangedBack.Updated(); } catch (Exception ex) { Util.Log("Changed back: " + ex.Message); } }); if (closing || IsDisposed) return;
            Items = l ?? new List<ChangedBack.Item>(); list.SuspendLayout(); foreach (var c in list.Controls.Cast<Control>().ToList()) { list.Controls.Remove(c); c.Dispose(); } Boxes.Clear();
            foreach (var i in Items) { var t = Tick("", true); t.UseMnemonic = false; t.Text = i.Name; t.MaximumSize = new Size(Inside, 0); list.Controls.Add(t); Boxes.Add(t); var u = Ui.Lbl(L.F("Set here on {0}.", i.When.ToString("d", L.Culture)) + (i.Admin && !Util.IsAdmin ? " " + L.T("Needs administrator rights.") : ""), Theme.Base, Theme.Muted); u.Margin = new Padding(Ui.S(20), 0, 0, Ui.S(4)); list.Controls.Add(u); }
            list.Visible = Items.Count > 0; list.ResumeLayout(true); set.Enabled = leave.Enabled = Items.Count > 0; string now = l == null ? L.T("That didn't work. The log says more.") : Items.Count == 0 ? L.T("Everything is still the way you set it.") : L.F("{0} changed back.", L.Plural(Items.Count, "setting", "settings")) + (upd ? " " + L.T("Windows was updated in between.") : ""); Tell(says, l == null || Items.Count > 0 ? Sev.Warn : Sev.Good, first == null ? now : first + " " + now);
        }

        internal async Task Do(bool again)
        {
            var l = Items.Where((x, i) => Boxes[i].Checked).ToList(); if (l.Count == 0) { Tell(says, Sev.Info, L.T("Nothing is ticked.")); return; } set.Enabled = leave.Enabled = false; if (!again) { ChangedBack.Forget(l); await Look(L.T("Noted: they stay as they are.")); return; }
            var bad = new List<string>(); int ok = 0; string after = ""; await Task.Run(() => { foreach (var i in l) { string err; try { err = i.Admin && !Util.IsAdmin && Power.Armed ? "needs administrator" : ChangedBack.Again(i); } catch (Exception ex) { err = ex.Message; } if (err == null) { ok++; if (i.Tweak != null && i.Tweak.AfterText.Length > 0) after = i.Tweak.AfterText; } else bad.Add(i.Name + (err == "needs administrator" ? "" : ": " + err)); } }); if (closing || IsDisposed) return;
            await Look((ok > 0 ? L.F("Set again: {0}.", ok) + (after.Length > 0 ? " " + L.T("Some of it shows after the next restart.") : "") : "") + (bad.Count > 0 ? (ok > 0 ? " " : "") + L.F("Didn't work: {0}.", string.Join(", ", bad)) + (Util.IsAdmin ? "" : " " + L.T("Use “Restart as administrator” at the bottom left first.")) : ""));
        }
    }
}
