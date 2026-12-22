using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // Folders the app removes (Leftover folders, what an uninstall left behind, Force remove) aren't deleted: they're
    // moved aside on the same drive and kept for 30 days, so Undo can put them back exactly where they were. The
    // Recycle Bin can't promise that: anything that empties it takes them along.
    //
    // Two places: your own folders wait in this app's data folder; folders from Program Files and ProgramData wait in
    // ProgramData, where only administrators can change them (otherwise any program could swap a file in one before
    // it's put back). Each removed item has its own folder with a note of where it came from.
    static class Held
    {
        public const int KeepDays = 30;
        const string Note = "held.txt";

        public class Item
        {
            public string Id, Dir, Original;
            public DateTime When;
            public long Bytes = -1;
            public bool System;                          // waits in ProgramData: moving it needs administrator
            public string Path { get { return Dir + "\\" + global::System.IO.Path.GetFileName(Original); } }
            public DateTime Until { get { return When.AddDays(KeepDays); } }
        }

        // What removing a list of leftovers did with the files and folders.
        public class Outcome { public List<string> Ids = new List<string>(); public int Binned, Failed; }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool MoveFileExW(string from, string to, int flags);

        static bool TestData { get { return !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CANTOSPCTUNER_DATA")); } }
        public static string UserRoot { get { return Path.Combine(Util.AppDir, "Held"); } }
        public static string SystemRoot { get { return TestData ? Path.Combine(Util.AppDir, "HeldSystem") : Path.Combine(Util.PD, "CantosPCTuner", "Held"); } }

        static readonly Regex IdForm = new Regex(@"^\d{8}-\d{6}-\d{1,6}$");
        static readonly object gate = new object();
        static int counter;

        internal static string RootFor(string path) { return Programs.Under(path, Util.U) ? UserRoot : SystemRoot; }

        static bool SameDrive(string a, string b)
        {
            try { return string.Equals(Path.GetPathRoot(Path.GetFullPath(a)), Path.GetPathRoot(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        // Moves a file or folder aside. Returns its id, or null with the reason (the caller then uses the Recycle Bin).
        public static string Keep(string path, out string err)
        {
            err = null;
            string full;
            try { full = Path.GetFullPath(path).TrimEnd('\\'); } catch (Exception ex) { err = ex.Message; return null; }
            if (Fs.IsProtected(full)) { err = "protected"; return null; }
            if (!File.Exists(full) && !Directory.Exists(full)) { err = "gone"; return null; }
            if (Fs.IsLink(full)) { err = "link"; return null; }
            string root = RootFor(full);
            if (Programs.Under(root, full) || Programs.Under(full, UserRoot) || Programs.Under(full, SystemRoot)) { err = "own folder"; return null; }
            if (!SameDrive(full, root)) { err = "other drive"; return null; }
            string dir = null;
            lock (gate)
                try
                {
                    if (root == SystemRoot && !TestData)
                    {
                        if (!Util.IsAdmin) { err = "administrator"; return null; }
                        Lock(Path.GetDirectoryName(root)); Lock(root);
                    }
                    else Directory.CreateDirectory(root);
                    if (Fs.IsLink(root)) { err = "link"; return null; }
                    string id;
                    do { id = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + (++counter); dir = Path.Combine(root, id); } while (Directory.Exists(dir));
                    Directory.CreateDirectory(dir);
                    File.WriteAllText(Path.Combine(dir, Note), "path\t" + Uri.EscapeDataString(full) + "\nwhen\t" + DateTime.Now.ToString("o", CultureInfo.InvariantCulture) + "\n", new UTF8Encoding(false));
                    // A rename on the same drive: instant, whatever the size, and it keeps the folder's permissions.
                    if (MoveFileExW(Fs.Long(full), Fs.Long(Path.Combine(dir, Path.GetFileName(full))), 0))
                    {
                        Util.Log("Kept for " + KeepDays + " days: " + full + " (" + id + ")");
                        return id;
                    }
                    err = new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message;
                }
                catch (Exception ex) { err = ex.Message; }
            if (dir != null) try { File.Delete(Path.Combine(dir, Note)); Directory.Delete(dir); } catch { }
            return null;
        }

        // True when only administrators can change this folder. Any program may make folders in ProgramData, so one that
        // isn't ours is never read: a note in it could send a planted file into Program Files when it's "put back".
        internal static bool Locked(string dir)
        {
            try
            {
                if (!Directory.Exists(dir) || Fs.IsLink(dir)) return false;
                var now = Directory.GetAccessControl(dir);
                var owner = now.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
                return now.AreAccessRulesProtected && owner != null && (owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) || owner.IsWellKnown(WellKnownSidType.LocalSystemSid));
            }
            catch { return false; }
        }

        static IEnumerable<string> Roots { get { return new[] { UserRoot, SystemRoot }.Where(r => r == UserRoot || TestData || (Locked(Path.GetDirectoryName(r)) && Locked(r))); } }

        // The holding folder in ProgramData: administrators change it, everyone else can only look.
        internal static void Lock(string dir)
        {
            var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            if (Locked(dir)) return;
            if (Directory.Exists(dir)) Directory.Delete(dir);   // somebody else's: only when it's empty (or a link, which leaves its target alone); otherwise this fails and the Recycle Bin is used
            var ds = new DirectorySecurity();
            ds.SetAccessRuleProtection(true, false);
            const InheritanceFlags all = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
            ds.AddAccessRule(new FileSystemAccessRule(admins, FileSystemRights.FullControl, all, PropagationFlags.None, AccessControlType.Allow));
            ds.AddAccessRule(new FileSystemAccessRule(system, FileSystemRights.FullControl, all, PropagationFlags.None, AccessControlType.Allow));
            ds.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.ReadAndExecute, all, PropagationFlags.None, AccessControlType.Allow));
            ds.SetOwner(admins);
            Directory.CreateDirectory(dir, ds);
            if (!Locked(dir)) throw new IOException(dir + " couldn't be locked.");
        }

        static Item Read(string dir, bool system)
        {
            try
            {
                string id = Path.GetFileName(dir);
                if (!IdForm.IsMatch(id) || Fs.IsLink(dir)) return null;
                var it = new Item { Id = id, Dir = dir, System = system };
                bool dated = false;
                foreach (var line in File.ReadAllLines(Path.Combine(dir, Note), Encoding.UTF8))
                {
                    int t = line.IndexOf('\t');
                    if (t < 0) continue;
                    string v = line.Substring(t + 1);
                    if (line.StartsWith("path\t")) it.Original = Uri.UnescapeDataString(v);
                    else if (line.StartsWith("when\t")) dated = DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out it.When);
                }
                return dated && !string.IsNullOrEmpty(it.Original) && it.Original.Length > 3 && it.Original.IndexOf('\\') > 0 ? it : null;
            }
            catch { return null; }
        }

        // Everything that waits, newest first (sizes are measured by the caller when it needs them).
        public static List<Item> List()
        {
            var list = new List<Item>();
            foreach (var root in Roots)
                try
                {
                    if (!Directory.Exists(root) || Fs.IsLink(root)) continue;
                    foreach (var dir in Directory.GetDirectories(root))
                    {
                        var it = Read(dir, root == SystemRoot);
                        if (it != null && (File.Exists(it.Path) || Directory.Exists(it.Path))) list.Add(it);
                    }
                }
                catch (Exception ex) { Util.Log("Removed folders: " + ex.Message); }
            return list.OrderByDescending(i => i.When).ThenByDescending(i => i.Id).ToList();
        }

        public static Item Get(string id)
        {
            if (id == null || !IdForm.IsMatch(id)) return null;
            foreach (var root in Roots)
            {
                string dir = Path.Combine(root, id);
                if (!Directory.Exists(dir)) continue;
                var it = Read(dir, root == SystemRoot);
                if (it != null && (File.Exists(it.Path) || Directory.Exists(it.Path))) return it;
            }
            return null;
        }

        public static long Size(Item it)
        {
            try { return File.Exists(it.Path) ? new FileInfo(it.Path).Length : Fs.DirSize(it.Path, CancellationToken.None); } catch { return -1; }
        }

        // Puts one back where it was. Null when it worked, or what's in the way.
        public static string PutBack(Item it)
        {
            string to = it.Original;
            // A note in your own data folder can only send things back into your own folders.
            if (Fs.IsProtected(to) || !string.Equals(RootFor(to), it.System ? SystemRoot : UserRoot, StringComparison.OrdinalIgnoreCase)) return L.F("{0} isn't a place Cantos PC Tuner puts folders back in.", to);
            if (it.System && !TestData && !Util.IsAdmin) return L.F("{0} needs administrator to go back. Use \"Restart as administrator\" at the bottom left.", to);
            if (File.Exists(to) || Directory.Exists(to)) return L.F("{0} exists again, so the old one wasn't put on top of it. Rename or move the new one first.", to);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                if (!MoveFileExW(Fs.Long(it.Path), Fs.Long(to), 0)) return to + ": " + new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message;
            }
            catch (Exception ex) { return to + ": " + ex.Message; }
            try { File.Delete(Path.Combine(it.Dir, Note)); Directory.Delete(it.Dir); } catch { }
            Util.Log("Put back: " + to);
            return null;
        }

        // Deletes one for good. True when nothing of it is left.
        public static bool Delete(Item it)
        {
            if (!IdForm.IsMatch(Path.GetFileName(it.Dir))) return false;
            Fs.DeleteTree(it.Dir);
            bool gone = !Directory.Exists(it.Dir);
            Util.Log((gone ? "Deleted for good: " : "Couldn't delete all of: ") + it.Original + " (removed " + it.When.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ")");
            return gone;
        }

        // Deletes what has waited its 30 days. Runs when the app opens and with weekly maintenance.
        public static int Purge(DateTime now)
        {
            int n = 0;
            foreach (var it in List())
                if (it.When <= now.AddDays(-KeepDays) && (!it.System || TestData || Util.IsAdmin) && Delete(it)) n++;
            return n;
        }

        // ---- History ----

        // A change's undo data: the folder with registry backups (or none) and the ids of what was moved aside.
        public static string Data(string regBackup, IEnumerable<string> ids)
        {
            var l = new List<string>();
            if (!string.IsNullOrEmpty(regBackup)) l.Add("reg|" + regBackup);
            l.AddRange(ids.Select(i => "held|" + i));
            return string.Join("\n", l);
        }

        static void Split(string data, out string reg, out List<Item> left)
        {
            reg = null; left = new List<Item>();
            foreach (var l in (data ?? "").Split('\n'))
                if (l.StartsWith("reg|")) reg = l.Substring(4);
                else if (l.StartsWith("held|")) { var it = Get(l.Substring(5)); if (it != null) left.Add(it); }
        }

        // The day a change can still be undone until, or null when nothing of it waits any more.
        public static DateTime? Until(string data)
        {
            string reg; List<Item> left;
            Split(data, out reg, out left);
            return left.Count == 0 ? (DateTime?)null : left.Min(i => i.Until);
        }

        public static string Undo(string data)
        {
            string reg; List<Item> left;
            Split(data, out reg, out left);
            if (left.Count == 0) return L.F("The files aren't kept any more: they're deleted after {0} days, or when you delete or put them back under Removed folders.", KeepDays);
            var errs = left.Select(PutBack).Where(e => e != null).ToList();
            if (reg != null && Directory.Exists(reg) && Directory.GetFiles(reg, "*.reg").Length > 0)
            {
                string e = History.ImportRegFolder(reg);
                if (e != null) errs.Add(e);
            }
            return errs.Count == 0 ? null : string.Join("\n", errs);
        }
    }

    // History → Removed folders: what waits, where it was, and until when.
    class HeldDialog : Form
    {
        readonly DataGridView grid;
        readonly Label head;
        List<Held.Item> items = new List<Held.Item>();
        bool working;

        public static void Open(IWin32Window owner) { using (var d = new HeldDialog()) d.ShowDialog(owner); }

        internal HeldDialog()
        {
            Text = L.T("Removed folders"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            Size = new Size(Ui.S(980), Ui.S(520)); MinimumSize = new Size(Ui.S(640), Ui.S(380));
            Padding = new Padding(Ui.S(18), Ui.S(14), Ui.S(18), Ui.S(12));
            head = Ui.Lbl("", Theme.Base, Theme.Muted);
            head.Dock = DockStyle.Top; head.AutoSize = false; head.Height = Ui.S(58);
            grid = Ui.Grid();
            Ui.CheckCol(grid);
            Ui.Col(grid, "Folder", 26);
            Ui.Col(grid, "Where it was", 42);
            var sz = Ui.Col(grid, "Size", 11); sz.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            Ui.Col(grid, "Removed", 16, "g");
            Ui.Col(grid, "Kept until", 14, "d");
            Ui.Wrap(grid, 1);
            grid.CellDoubleClick += (s, e) => { var it = e.RowIndex >= 0 ? grid.Rows[e.RowIndex].Tag as Held.Item : null; if (it != null) Util.ShowInExplorer(it.Path); };
            Lookup.Attach(grid, r => { var it = r.Tag as Held.Item; return it == null ? null : new Lookup.Item { Name = Path.GetFileName(it.Original), Path = it.Path, Hint = L.T("folder") }; });
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), 0, 0) };
            var close = Ui.Btn("Close", (s, e) => Close());
            bar.Controls.Add(close);
            bar.Controls.Add(Ui.Btn("Delete ticked for good", async (s, e) => await DeleteTicked()));
            bar.Controls.Add(Ui.Btn("Put ticked back", async (s, e) => await PutBackTicked(), true));
            CancelButton = close;
            Ui.Layout(this, grid, head, bar);
            Load += async (s, e) => await Reload();
        }

        internal async Task Reload()
        {
            Ui.Empty(grid, null);
            await Task.Run(() => { items = Held.List(); foreach (var it in items) it.Bytes = Held.Size(it); });
            if (IsDisposed) return;
            grid.Rows.Clear();
            foreach (var it in items) { int i = grid.Rows.Add(false, Path.GetFileName(it.Original), Path.GetDirectoryName(it.Original), new Sz(it.Bytes), it.When, it.Until); grid.Rows[i].Tag = it; }
            if (grid.Rows.Count > 0) grid.ClearSelection();
            Ui.Empty(grid, "No removed folders are waiting.");
            head.Text = items.Count == 0
                ? L.F("Folders you remove with Leftover folders, an uninstall or Force remove wait here for {0} days before they're deleted.", Held.KeepDays)
                : L.F("{0} ({1}). They're deleted {2} days after you removed them. Put one back if a program misses it, or delete them now to free the space.",
                      Util.Plural(items.Count, "removed item", "removed items"), Util.Size(items.Sum(i => Math.Max(0, i.Bytes))), Held.KeepDays) +
                  (!Util.IsAdmin && items.Any(i => i.System) ? " " + L.T("The ones from Program Files and ProgramData need administrator.") : "");
        }

        List<Held.Item> Ticked()
        {
            grid.EndEdit();
            var sel = Ui.Checked<Held.Item>(grid, 0);
            if (sel.Count == 0) MessageBox.Show(this, L.T("Nothing is ticked."), "Cantos PC Tuner");
            return sel;
        }

        async Task PutBackTicked()
        {
            if (working) return;
            var sel = Ticked();
            if (sel.Count == 0) return;
            working = true;
            var errs = new List<string>(); var back = new List<Held.Item>();
            await Task.Run(() => { foreach (var it in sel) { string e = Held.PutBack(it); if (e == null) back.Add(it); else errs.Add(e); } });
            if (back.Count > 0) History.Add("Programs", L.F("Put back {0}", Util.Plural(back.Count, "removed item", "removed items")), string.Join("\n", back.Select(i => i.Original)));
            working = false;
            if (IsDisposed) return;
            await Reload();
            if (errs.Count > 0) MessageBox.Show(this, string.Join("\n\n", errs), "Cantos PC Tuner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        async Task DeleteTicked()
        {
            if (working) return;
            var sel = Ticked();
            if (sel.Count == 0) return;
            if (!Util.IsAdmin && sel.Any(i => i.System)) { MessageBox.Show(this, L.T("The ones from Program Files and ProgramData need administrator. Use \"Restart as administrator\" at the bottom left."), "Cantos PC Tuner"); return; }
            if (MessageBox.Show(this, L.F("Delete {0} ({1}) for good? This can't be undone.", Util.Plural(sel.Count, "removed item", "removed items"), Util.Size(sel.Sum(i => Math.Max(0, i.Bytes)))),
                "Cantos PC Tuner", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            working = true;
            int failed = 0;
            await Task.Run(() => { foreach (var it in sel) if (!Held.Delete(it)) failed++; });
            if (failed < sel.Count) History.Add("Programs", L.F("Deleted {0} for good", Util.Plural(sel.Count - failed, "removed item", "removed items")), string.Join("\n", sel.Select(i => i.Original)), "", "", "Deleted for good.");
            working = false;
            if (IsDisposed) return;
            await Reload();
            if (failed > 0) MessageBox.Show(this, L.F("{0} couldn't be deleted completely: a file in it may be open.", Util.Plural(failed, "removed item", "removed items")), "Cantos PC Tuner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
