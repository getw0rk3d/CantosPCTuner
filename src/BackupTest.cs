using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // "Test my backup": reads a number of files from the copy and compares them with the ones on this PC. Changes nothing.
    class BackupTrial
    {
        public int Read, Same, Newer, Gone, Files; public long Bytes; public List<string> Broken = new List<string>(), Differ = new List<string>(); public bool Stopped; public DateTime? Last;

        // pairs: a folder in the backup, and where it came from. much: how much to read at most.
        public static BackupTrial Run(List<KeyValuePair<string, string>> pairs, int most, long much, Action<int> done, CancellationToken stop, int seed = 0)
        {
            var t = new BackupTrial(); var all = new List<string[]>(); foreach (var p in pairs) foreach (var f in Under(p.Key, stop)) { all.Add(new[] { f, Path.Combine(p.Value, f.Substring(p.Key.TrimEnd('\\').Length + 1)) }); if (all.Count > 500000) break; } t.Files = all.Count; var rnd = seed == 0 ? new Random() : new Random(seed); var pick = all.OrderBy(x => rnd.Next()).Take(most).ToList(); int n = 0;
            foreach (var x in pick)
            {
                if (stop.IsCancellationRequested) { t.Stopped = true; break; } if (t.Bytes > much) break; try
                {
                    var copy = new FileInfo(x[0]); if (copy.Length > much / 4 && copy.Length > 64L << 20) continue; byte[] a = Hash(x[0]); t.Read++; t.Bytes += copy.Length; var here = new FileInfo(x[1]); if (!here.Exists) t.Gone++; else if (here.LastWriteTimeUtc > copy.LastWriteTimeUtc.AddSeconds(3)) t.Newer++; else if (here.Length != copy.Length) t.Differ.Add(x[1]); else { byte[] b; try { b = Hash(x[1]); } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; } if (a.SequenceEqual(b)) t.Same++; else t.Differ.Add(x[1]); }
                }
                catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException)) throw; t.Broken.Add(x[0]); } if (done != null) done(++n * 100 / Math.Max(1, pick.Count));
            }
            return t;
        }
        static IEnumerable<string> Under(string dir, CancellationToken stop) { if (stop.IsCancellationRequested) yield break; string[] f = new string[0], d = new string[0]; try { f = Directory.GetFiles(dir); d = Directory.GetDirectories(dir).Where(x => (File.GetAttributes(x) & FileAttributes.ReparsePoint) == 0).ToArray(); } catch (Exception) { } foreach (var x in f) yield return x; foreach (var x in d) foreach (var y in Under(x, stop)) yield return y; }
        static byte[] Hash(string f) { using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20, FileOptions.SequentialScan)) using (var h = SHA256.Create()) return h.ComputeHash(s); }

        public List<Finding> Say(DateTime now)
        {
            var l = new List<Finding>(); Action<Sev, string, string> say = (s, t, d) => l.Add(new Finding(s, "Backup", t, d, null)); if (Files == 0) { say(Sev.Bad, L.T("There are no files in the backup"), L.T("Make a new one with “Back up my files”.")); return l; }
            if (Broken.Count > 0) say(Sev.Bad, L.F("{0} can't be read", Util.Plural(Broken.Count, "file", "files")), L.T("The drive with the backup is failing, or was pulled out too early. Make a new backup on another drive, today.") + "\n" + string.Join("\n", Broken.Take(5))); if (Differ.Count > 0) say(Sev.Warn, L.F("{0} different from the one on this PC, though the date is the same", Util.Plural(Differ.Count, "file is", "files are")), L.T("Either the copy or the file here is damaged. Open both and see which one is right.") + "\n" + string.Join("\n", Differ.Take(5)));
            if (Broken.Count == 0 && Differ.Count == 0 && Read > 0) say(Sev.Good, L.F("All {0} that were tried can be read", Util.Plural(Read, "file", "files")), Same > 0 ? L.F("{0} of them are exactly the same as on this PC, byte for byte.", Same) : ""); if (Newer > 0) say(Sev.Info, L.F("{0} changed here since the backup", Util.Plural(Newer, "file was", "files were")), L.T("The next backup takes them along.")); if (Gone > 0) say(Sev.Info, L.F("{0} no longer on this PC", Util.Plural(Gone, "file is", "files are")), L.T("Deleted or moved. The backup still has them."));
            if (Last.HasValue) { int days = (int)(now - Last.Value).TotalDays; say(days > 45 ? Sev.Warn : Sev.Good, days < 1 ? L.T("The backup is from today") : L.F("The backup is {0} old", Util.Plural(days, "day", "days")), days > 45 ? L.T("Everything newer would be lost. Make a new one.") : ""); } return l;
        }
    }

    class BackupTestDialog : CardDialog
    {
        readonly Label says; readonly FlowLayoutPanel list; readonly Button go; readonly ThinBar bar; readonly CancellationTokenSource stop = new CancellationTokenSource(); internal BackupTrial Now; bool busy;
        // Where the backup is, its folders with their originals, and its date. Null: none, or its drive isn't connected.
        internal static Func<Tuple<string, List<KeyValuePair<string, string>>, DateTime?>> Source = () => { string to = MyBackup.FindTarget(); if (to == null) return null; var p = MyBackup.ReadNote(MyBackup.DirOn(to)); return p == null ? null : Tuple.Create(p.Dir, p.Folders.Select(f => new KeyValuePair<string, string>(Path.Combine(p.Dir, f.Key), f.Value)).ToList(), p.Last); };
        public static void Open(IWin32Window owner) { using (var d = new BackupTestDialog()) d.ShowDialog(owner); }

        internal BackupTestDialog() : base("Test my backup", 700)
        {
            var p = Part("Would it work if you needed it today?", "Takes 200 files at random from your backup, reads every one completely and compares it with the file on this PC. About a minute; nothing is changed."); go = Ui.Btn("Test it", async (s, e) => await Go(), true); Row(p, go, Ui.Btn("Back up my files", (s, e) => CopyDialog.Open(this))); bar = new ThinBar { Width = Inside, Height = Ui.S(6), Visible = false, Margin = new Padding(0, Ui.S(12), 0, 0) }; p.Controls.Add(bar); says = Says(p); list = Part(null, null); list.Visible = false; FormClosing += (s, e) => stop.Cancel(); Ready();
        }
        internal string Answer { get { return says.Text; } }

        internal async Task Go()
        {
            if (busy) return; busy = true; go.Enabled = false; Tell(says, Sev.Info, L.T("Looking for the backup…")); var src = await Task.Run(() => { try { return Source(); } catch (Exception ex) { Util.Log("Backup test: " + ex.Message); return null; } }); if (closing || IsDisposed) return;
            if (src == null) { busy = false; go.Enabled = true; Tell(says, Sev.Warn, L.T(MyBackup.Last.HasValue ? "The backup's drive isn't connected. Plug it in and try again." : "There's no backup made with this app yet. Make one first with “Back up my files”.")); return; }
            bar.Style = ProgressBarStyle.Continuous; bar.Value = 0; bar.Visible = true; Tell(says, Sev.Info, L.F("Reading files from {0}…", src.Item1)); BackupTrial t = null; string err = null; try { t = await Task.Run(() => BackupTrial.Run(src.Item2, 200, 2L << 30, n => Later(() => bar.Value = Math.Min(100, n)), stop.Token)); } catch (Exception ex) { err = ex.Message; Util.Log("Backup test: " + ex); } if (closing || IsDisposed) return; busy = false; go.Enabled = true; bar.Visible = false; if (t == null) { Tell(says, Sev.Warn, L.F("That didn't work: {0}", err)); return; } t.Last = src.Item3; Now = t; Fill(t.Say(DateTime.Now));
        }
        void Fill(List<Finding> l)
        {
            var worst = (Sev)l.Max(f => (int)f.Sev); Tell(says, worst == Sev.Info ? Sev.Good : worst, L.T(worst == Sev.Bad ? "Don't rely on this backup." : worst == Sev.Warn ? "It works, but look at this:" : "Your backup works.")); if (worst == Sev.Good || worst == Sev.Info) Settings.SetTime("backupTested", DateTime.Now); table.SuspendLayout(); list.SuspendLayout(); var old = list.Controls.Cast<Control>().ToList(); list.Controls.Clear(); foreach (var c in old) c.Dispose();
            foreach (var f in l) { list.Controls.Add(new Label { UseMnemonic = false, AutoSize = true, MaximumSize = new Size(Inside, 0), Font = Theme.Bold, ForeColor = Theme.For(f.Sev), BackColor = Theme.Panel, Text = f.Title, Margin = new Padding(0, f == l[0] ? 0 : Ui.S(10), 0, 0) }); if (f.Detail.Length > 0) list.Controls.Add(new Label { UseMnemonic = false, AutoSize = true, MaximumSize = new Size(Inside, 0), Font = Theme.Base, ForeColor = Theme.Text, BackColor = Theme.Panel, Text = f.Detail, Margin = new Padding(0, Ui.S(2), 0, 0) }); } list.Visible = true; list.ResumeLayout(true); table.ResumeLayout(true);
        }
    }
}
