using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // "All my PCs": each PC writes what its last check found into one folder all of them can reach (OneDrive, or a shared folder at
    // home), and this window reads them all. No server, no open door in the firewall: only files in the user's own folder. The file is
    // the one from "Get help from somebody" (HelpFile.cs): nobody's name or folders are in it, and its own name says which PC it is.
    class HomePc { public string Name = "", Path; public DateTime When; public HelpFile File; public bool Mine; public int Days { get { return (int)(DateTime.Now - When).TotalDays; } } }

    static class HomePcs
    {
        internal const string Sub = "Cantos PC Tuner - my PCs"; internal static Func<string> Name = () => Environment.MachineName;
        public static string Folder { get { return Settings.Get("homePcs"); } set { Settings.Set("homePcs", value); } } public static bool On { get { return !string.IsNullOrEmpty(Folder); } }
        static string Safe(string s) { return Regex.Replace(s ?? "", @"[^\w\-. ]", "_").Trim(' ', '.'); }

        // A folder that's on all PCs of the same person already.
        internal static Func<string> Cloud = () => new[] { "OneDriveConsumer", "OneDrive" }.Select(Environment.GetEnvironmentVariable).FirstOrDefault(p => !string.IsNullOrEmpty(p) && Directory.Exists(p));

        // null, or why it can't be used. The files go into a folder of their own in there.
        internal static string Use(string where)
        {
            try { string d = Path.GetFileName(where.TrimEnd('\\')).Equals(Sub, StringComparison.OrdinalIgnoreCase) ? where : Path.Combine(where, Sub); Directory.CreateDirectory(d); string t = Path.Combine(d, "try-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp"); File.WriteAllText(t, "x"); File.Delete(t); Folder = d; return null; }
            catch (Exception ex) { Util.Log("All my PCs: " + ex.Message); return L.T("This program can't write into that folder. Pick another one."); }
        }

        // This PC's file, from a finished check. Called after each one; does nothing when no folder is set.
        internal static Func<List<Finding>, HelpFile> Make = found => { var boot = Health.LastBoot(); return HelpFile.Of("", MyParts.With(ThisPc.Read()), found, StartupMgr.List(), Crashes.Read(30), HelpFile.Names(), boot == null ? 0 : boot.Item1 / 1000, Slow.DaysOn(), Slow.RestartWaits()); };
        internal static string Keep(List<Finding> found)
        {
            if (!On) return null; try { if (!Directory.Exists(Folder)) return L.T("The folder isn't there right now."); string at = Path.Combine(Folder, Safe(Name()) + ".html"), temp = at + ".new"; File.WriteAllText(temp, Make(found).Html(), new UTF8Encoding(false)); File.Copy(temp, at, true); File.Delete(temp); return null; } catch (Exception ex) { Util.Log("All my PCs: " + ex.Message); return ex.Message; }
        }

        internal static List<HomePc> Read(string folder)
        {
            var l = new List<HomePc>(); string me = Safe(Name()); foreach (var f in new DirectoryInfo(folder).GetFiles("*.html").Take(60)) try { if (f.Length > 5000000) continue; var h = HelpFile.Read(File.ReadAllText(f.FullName, Encoding.UTF8)); if (h == null) continue; string n = Path.GetFileNameWithoutExtension(f.Name); l.Add(new HomePc { Name = n, Path = f.FullName, When = f.LastWriteTime, File = h, Mine = n.Equals(me, StringComparison.OrdinalIgnoreCase) }); } catch (IOException ex) { Util.Log("All my PCs, " + f.Name + ": " + ex.Message); } catch (UnauthorizedAccessException ex) { Util.Log("All my PCs, " + f.Name + ": " + ex.Message); }
            return l.OrderByDescending(p => p.Mine).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        internal static double Num(HelpFile h, string k) { double v; return h.Num.TryGetValue(k, out v) ? v : 0; }
    }

    class HomePcsDialog : ListDialog
    {
        readonly OverviewPage page; readonly Button cloud, pick, look, check, off; readonly Label where; internal List<HomePc> Pcs = new List<HomePc>(); internal static Func<IWin32Window, string, bool> Ask = PhotosDialog.Ask; internal static Func<string, bool> Bin = Fs.ToRecycleBin; internal static Action<IWin32Window, HelpFile> Look_ = (o, h) => HelpViewDialog.Open(o, h);
        internal static Func<IWin32Window, string> Pick = o => { using (var d = new FolderBrowserDialog { Description = L.T("Pick a folder all your PCs can open: in OneDrive, in Dropbox, or a shared folder at home"), ShowNewFolderButton = true }) return d.ShowDialog(o) == DialogResult.OK ? d.SelectedPath : null; };
        public static void Open(MainForm m) { using (var d = new HomePcsDialog(m.Get<OverviewPage>("overview"))) d.ShowDialog(m); }

        internal HomePcsDialog(OverviewPage page) : this(page, Ui.Lbl("", Theme.Base, Theme.Muted), Ui.Btn("Use OneDrive", null, true), Ui.Btn("Pick a folder…", null)) { }
        HomePcsDialog(OverviewPage page, Label where, Button cloud, Button pick) : base("All my PCs", 920, 560, "Every PC in your home in one list: how it's doing, and what to do first. Each one puts its last check into a folder all of them can open, such as OneDrive. Do this once on every PC, with the same folder.",
            "The files hold what's in the PC and what the check found, not your name, your files or passwords. A PC shows up after its next check, and again after every one.", Strip(where, cloud, pick))
        {
            this.page = page; this.where = where; this.cloud = cloud; this.pick = pick; where.Margin = new Padding(0, Ui.S(8), Ui.S(12), 0); Ui.Col(grid, "PC", 20); var s = Ui.Col(grid, "Health score", 11); s.DefaultCellStyle.Font = Theme.Bold; Ui.Col(grid, "What to do first", 42); Ui.Col(grid, "Free on the Windows drive", 15); Ui.Col(grid, "Last checked", 14, "g"); Ui.Wrap(grid, 0, 2, 3); Ui.Empty(grid, "No PC has written anything into this folder yet.", false);
            look = Ui.Btn("What to do there", (o, e) => { var p = Picked<HomePc>(); if (p != null) Look_(this, p.File); }, true); check = Ui.Btn("Check this PC now", async (o, e) => await Check()); off = Ui.Btn("Take it off the list", async (o, e) => await Off()); foreach (var b in new[] { look, check, off }) foot.Controls.Add(b);
            cloud.Click += async (o, e) => { string c = HomePcs.Cloud(); if (c != null) await Use(c); }; pick.Click += async (o, e) => { string c = Pick(this); if (c != null) await Use(c); }; grid.SelectionChanged += (o, e) => Buttons(); grid.CellDoubleClick += (o, e) => { var p = e.RowIndex >= 0 ? grid.Rows[e.RowIndex].Tag as HomePc : null; if (p != null) Look_(this, p.File); }; Shown += async (o, e) => await Fill(); Buttons();
        }
        bool busy; void Buttons() { var p = Picked<HomePc>(); look.Enabled = off.Enabled = p != null && !busy; check.Enabled = HomePcs.On && !busy; pick.Enabled = cloud.Enabled = !busy; } internal string WhereSays { get { return where.Text; } }

        internal async Task Use(string c) { string err = await Task.Run(() => HomePcs.Use(c)); if (closing || IsDisposed) return; if (err != null) { Tell(Sev.Warn, err); return; } if (page != null && page.Scanned) { var l = page.Findings.ToList(); await Task.Run(() => HomePcs.Keep(l)); if (closing || IsDisposed) return; await Fill(); } else await Check(); }

        internal async Task Fill(string said = null)
        {
            string f = HomePcs.Folder; cloud.Visible = !HomePcs.On && HomePcs.Cloud() != null; pick.Text = L.T(HomePcs.On ? "Another folder…" : "Pick a folder…"); where.Text = HomePcs.On ? L.F("Folder: {0}", Short(f)) : L.T("No folder yet."); Buttons(); if (!HomePcs.On) { Tell(Sev.Info, L.T("First choose the folder.")); return; }
            List<HomePc> l = null; await Task.Run(() => { try { l = HomePcs.Read(f); } catch (Exception ex) { Util.Log("All my PCs: " + ex.Message); } }); if (closing || IsDisposed) return; grid.Rows.Clear(); Pcs = l ?? new List<HomePc>();
            if (l == null) { Tell(Sev.Warn, L.T("The folder isn't there right now. Is the other PC on, or OneDrive signed in?")); Buttons(); return; } int bad = 0;
            foreach (var p in l)
            {
                int score = (int)HomePcs.Num(p.File, "score"); double free = HomePcs.Num(p.File, "freeC"), size = HomePcs.Num(p.File, "sizeC"); var steps = p.File.Steps().Where(x => x.Sev >= Sev.Warn).ToList(); if (steps.Count > 0) bad++;
                int i = grid.Rows.Add(p.Name + (p.Mine ? "  (" + L.T("this PC") + ")" : ""), score > 0 ? score.ToString() : "", steps.Count == 0 ? L.T("Nothing. It's fine.") : steps[0].Title + (steps.Count > 1 ? "\n" + L.F("and {0} more", steps.Count - 1) : ""), size > 0 ? free.ToString("N0", L.Culture) + " GB (" + Math.Round(free * 100 / size) + "%)" : "", p.When); var r = grid.Rows[i]; r.Tag = p;
                r.Cells[1].Style.ForeColor = Theme.For(score >= 80 ? Sev.Good : score >= 60 ? Sev.Warn : Sev.Bad); if (steps.Count > 0) r.Cells[2].Style.ForeColor = Theme.For(steps[0].Sev); if (size > 0 && free / size < 0.1) r.Cells[3].Style.ForeColor = Theme.Warn; if (p.Days > 14) { r.Cells[4].Style.ForeColor = Theme.Warn; r.Cells[4].ToolTipText = L.F("Not checked for {0} days. Open Cantos PC Tuner there once.", p.Days); }
            }
            int old = l.Count(p => p.Days > 14); Tell(bad > 0 ? Sev.Warn : Sev.Good, said ?? (l.Count == 0 ? "" : (bad == 0 ? L.T("All of them are fine.") : L.F(bad == 1 ? "{0} of {1} needs something." : "{0} of {1} need something.", bad, l.Count)) + (old > 0 ? " " + L.F("{0} not checked for two weeks.", old) : ""))); Buttons();
        }
        static string Short(string f) { return f.StartsWith(Util.U + "\\", StringComparison.OrdinalIgnoreCase) ? f.Substring(Util.U.Length + 1) : f; }

        internal async Task Check()
        {
            if (busy || page == null) return; busy = true; Buttons(); bar.Style = ProgressBarStyle.Marquee; bar.Visible = true; Tell(Sev.Info, L.T("Checking this PC. That takes about a minute…")); string err = null; try { if (page.Scanned) await page.Scan(); else await page.Ready(); var l = page.Findings.ToList(); err = await Task.Run(() => HomePcs.Keep(l)); } catch (Exception ex) { err = ex.Message; } busy = false; if (closing || IsDisposed) return; bar.Visible = false; await Fill(err == null ? null : L.F("That didn't work: {0}", err));
        }

        internal async Task Off()
        {
            var p = Picked<HomePc>(); if (p == null || !Ask(this, L.F("Take {0} off the list?\n\nIts file goes to the Recycle Bin. It comes back when that PC is checked again.", p.Name))) return; bool ok = await Task.Run(() => Bin(p.Path)); if (closing || IsDisposed) return; await Fill(ok ? null : L.T("Windows couldn't move the file."));
        }
    }
}
