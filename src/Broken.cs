using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    class BrokenLink
    {
        public string Path, Target, Where, Folder;   // Folder: the one it's in on the Start menu, like "TigerVNC"
        public string Label { get { string n = System.IO.Path.GetFileNameWithoutExtension(Path); return string.IsNullOrEmpty(Folder) ? n : Folder + " › " + n; } }
        public bool AllUsers;       // in a folder for everyone: removing it needs administrator
    }

    // Programs → Leftover folders → Broken shortcuts: shortcuts on the desktop and in Start whose program or file is gone.
    static class Broken
    {
        internal class Place { public string Dir, Name; public bool All; }

        internal static List<Place> Places()
        {
            Func<Environment.SpecialFolder, string> f = x => Environment.GetFolderPath(x);
            return new List<Place>
            {
                new Place { Dir = f(Environment.SpecialFolder.DesktopDirectory), Name = "Desktop" },
                new Place { Dir = f(Environment.SpecialFolder.CommonDesktopDirectory), Name = "Desktop", All = true },
                new Place { Dir = f(Environment.SpecialFolder.StartMenu), Name = "Start menu" },
                new Place { Dir = f(Environment.SpecialFolder.CommonStartMenu), Name = "Start menu", All = true },
            };
        }

        // Only when it's certain: a full path on a built-in drive that's there now. A shortcut to a network folder, a USB
        // drive, a Store app, a website or a part of Windows is never called broken.
        internal static bool Gone(string target, Func<string, bool> fixedDrive, Func<string, bool> exists, Func<string, bool> found)
        {
            string t = (target ?? "").Trim().Trim('"');
            if (t.IndexOf('%') >= 0) t = Environment.ExpandEnvironmentVariables(t);
            if (!Regex.IsMatch(t, @"^[A-Za-z]:\\[^\\]") || t.IndexOf('%') >= 0 || t.IndexOfAny(new[] { '*', '?', '<', '>', '|' }) >= 0) return false;
            if (Programs.Under(t, Util.W)) return false;             // Windows' own, and the icons Windows Installer shortcuts point at
            if (!fixedDrive(t.Substring(0, 3)) || exists(t)) return false;
            // A shortcut can hold only a name ("chrome.exe"), which Windows looks up when it's opened. Reading it puts the
            // desktop's folder in front, so there a name Windows can find isn't gone.
            string dir = Path.GetDirectoryName(t), name = Path.GetFileName(t);
            if (dir != null && Desktops.Any(d => string.Equals(d, dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) && found(name)) return false;
            // The same program in the other Program Files folder: Windows finds it, so the shortcut works.
            const string p64 = @":\Program Files\", p86 = @":\Program Files (x86)\";
            string twin = t.IndexOf(p86, StringComparison.OrdinalIgnoreCase) == 1 ? t[0] + p64 + t.Substring(1 + p86.Length)
                        : t.IndexOf(p64, StringComparison.OrdinalIgnoreCase) == 1 ? t[0] + p86 + t.Substring(1 + p64.Length) : null;
            return twin == null || !exists(twin);
        }

        // "TigerVNC" for a shortcut in Start Menu\Programs\TigerVNC: "License" alone doesn't say whose it is.
        internal static string Inside(string root, string file)
        {
            string rel = (Path.GetDirectoryName(file) ?? "").Substring(root.TrimEnd('\\').Length).Trim('\\');
            if (rel.Equals("Programs", StringComparison.OrdinalIgnoreCase)) return "";
            if (rel.StartsWith("Programs\\", StringComparison.OrdinalIgnoreCase)) rel = rel.Substring(9);
            return rel.Replace("\\", " › ");
        }

        internal static readonly string[] Desktops = new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory, Environment.SpecialFolder.Desktop }
            .Select(x => Environment.GetFolderPath(x).TrimEnd('\\')).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        // Would Windows find this program by its name alone? Its search folders, and the names programs register.
        internal static bool Findable(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                try { if (d.Trim().Length > 0 && File.Exists(Path.Combine(d.Trim().Trim('"'), name))) return true; } catch { }
            const string key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\";
            return Util.KeyExists(Microsoft.Win32.RegistryHive.CurrentUser, Microsoft.Win32.RegistryView.Registry64, key + name)
                || Util.KeyExists(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64, key + name)
                || Util.KeyExists(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry32, key + name);
        }

        static bool FixedDrive(string root)
        {
            try { var d = new DriveInfo(root); return d.DriveType == DriveType.Fixed && d.IsReady; } catch { return false; }
        }

        // A folder we aren't allowed to look into isn't gone.
        static bool Exists(string path)
        {
            if (File.Exists(path) || Directory.Exists(path)) return true;
            try { File.GetAttributes(path); return true; }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
            catch { return true; }
        }

        internal static List<BrokenLink> Find(List<Place> places = null)
        {
            var links = new List<BrokenLink>();
            foreach (var p in places ?? Places())
                if (!string.IsNullOrEmpty(p.Dir) && Directory.Exists(p.Dir))
                    foreach (var f in Orphans.Files(p.Dir, true, 5000).Where(x => x.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)))
                        links.Add(new BrokenLink { Path = f, Where = p.Name, AllUsers = p.All, Folder = Inside(p.Dir, f) });
            var targets = Orphans.Targets(links.Select(l => l.Path).ToList());
            var ready = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            Func<string, bool> drive = r => { bool b; if (!ready.TryGetValue(r, out b)) ready[r] = b = FixedDrive(r); return b; };
            foreach (var l in links) { string t; if (targets.TryGetValue(l.Path, out t)) l.Target = t; }
            return links.Where(l => Gone(l.Target, drive, Exists, Findable)).OrderBy(l => l.Where).ThenBy(l => l.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        // Kept for 30 days like removed folders. Returns the ones that couldn't be moved.
        internal static List<BrokenLink> Remove(List<BrokenLink> links)
        {
            var failed = new List<BrokenLink>(); var ids = new List<string>(); var done = new List<BrokenLink>();
            foreach (var l in links)
            {
                string why, id = Held.Keep(l.Path, out why);
                if (id != null) { ids.Add(id); done.Add(l); }
                else { failed.Add(l); Util.Log("Broken shortcuts: " + l.Path + " wasn't moved: " + why); }
            }
            if (done.Count > 0)
                History.Add("Programs", L.F("Removed {0}", Util.Plural(done.Count, "broken shortcut", "broken shortcuts")), string.Join("\n", done.Select(l => l.Path)), "held", Held.Data(null, ids), "Undo puts them back where they were.");
            return failed;
        }
    }

    class BrokenDialog : Form
    {
        readonly DataGridView grid;
        readonly Label verdict;
        readonly Button remove;
        readonly List<BrokenLink> given;
        List<BrokenLink> links = new List<BrokenLink>();

        public static void Open(IWin32Window owner) { using (var d = new BrokenDialog(null)) d.ShowDialog(owner); }

        internal BrokenDialog(List<BrokenLink> sample)   // sample: the picture test's made-up shortcuts
        {
            given = sample;
            Text = L.T("Broken shortcuts"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Ui.S(880), Ui.S(480)); MinimumSize = new Size(Ui.S(640), Ui.S(380));
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Bg, Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), 0) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.Controls.Add(new Label { UseMnemonic = false, Text = L.T("Shortcuts on the desktop and in Start whose program or file is gone, usually left by something you uninstalled. Shortcuts to USB drives, network folders and websites are never listed."),
                                       ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(0, Ui.S(4), 0, Ui.S(8)) }, 0, 0);
            verdict = new Label { UseMnemonic = false, Font = Theme.Bold, AutoSize = true, Margin = new Padding(0, 0, 0, Ui.S(10)) };
            t.Controls.Add(verdict, 0, 1);
            grid = Ui.Grid();
            Ui.CheckCol(grid);
            Ui.Col(grid, "Shortcut", 27); Ui.Tr(Ui.Col(grid, "In", 27)); Ui.Col(grid, "Pointed to", 46);
            Lookup.Attach(grid, r => { var l = r.Tag as BrokenLink; return l == null ? null : new Lookup.Item { Name = Path.GetFileNameWithoutExtension(l.Path), Path = l.Path, Hint = "" }; });
            t.Controls.Add(grid, 0, 2);
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Resize += (s, e) => { foreach (Control c in t.Controls) if (c is Label) c.MaximumSize = new Size(Math.Max(100, t.ClientSize.Width - t.Padding.Horizontal), 0); };
            Controls.Add(t);
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), 0) };
            var close = Ui.Btn("Close", (s, e) => Close());
            remove = Ui.Btn("Remove ticked shortcuts", async (s, e) => await RemoveTicked(), true);
            remove.Enabled = false;
            bar.Controls.Add(close); bar.Controls.Add(remove);
            Controls.Add(bar);
            CancelButton = close;
            Load += async (s, e) => await Reload(null);
        }

        internal string Says { get { return verdict.Text; } }
        internal DataGridView List { get { return grid; } }

        internal async Task Reload(string after)
        {
            verdict.Text = L.T("Looking for broken shortcuts…"); verdict.ForeColor = Theme.Text; remove.Enabled = false;
            Ui.Empty(grid, null);
            string err = null;
            if (given != null) links = given;
            else await Task.Run(() => { try { links = Broken.Find(); } catch (Exception ex) { err = ex.GetBaseException().Message; } });
            if (IsDisposed) return;
            grid.Rows.Clear();
            foreach (var l in links)
            {
                int i = grid.Rows.Add(false, l.Label, l.AllUsers ? l.Where + " (all users)" : l.Where, l.Target);
                grid.Rows[i].Tag = l;
                if (l.AllUsers && !Util.IsAdmin) grid.Rows[i].Cells[2].ToolTipText = L.T("It's in a folder for everyone on this PC, so removing it needs administrator.");
            }
            grid.ClearSelection();
            remove.Enabled = links.Count > 0;
            if (err != null) { verdict.Text = err; verdict.ForeColor = Theme.Warn; return; }
            Ui.Empty(grid, "No broken shortcuts.");
            verdict.Text = after ?? (links.Count == 0 ? L.T("Every shortcut works.") : L.F("{0} found. Tick the ones to remove.", Util.Plural(links.Count, "broken shortcut", "broken shortcuts")));
            verdict.ForeColor = links.Count == 0 && after == null ? Theme.Good : Theme.Text;
        }

        internal async Task RemoveTicked()
        {
            var sel = Ui.Checked<BrokenLink>(grid, 0);
            if (sel.Count == 0) { verdict.Text = L.T("Tick the shortcuts to remove first."); verdict.ForeColor = Theme.Warn; return; }
            remove.Enabled = false;
            var failed = await Task.Run(() => Broken.Remove(sel));
            if (IsDisposed) return;
            int done = sel.Count - failed.Count;
            string say = done > 0 ? L.F("Removed {0}. Kept for {1} days: Undo is in History.", Util.Plural(done, "broken shortcut", "broken shortcuts"), Held.KeepDays) : "";
            if (failed.Count > 0)
                say = (say + " " + (!Util.IsAdmin && failed.Any(f => f.AllUsers) ? L.F("{0} couldn't be removed: shortcuts for all users need administrator (Restart as administrator, bottom left).", Util.Plural(failed.Count, "shortcut", "shortcuts"))
                                                                             : L.F("{0} couldn't be removed.", Util.Plural(failed.Count, "shortcut", "shortcuts")))).Trim();
            await Reload(say);
            if (failed.Count > 0) verdict.ForeColor = Theme.Warn;
        }
    }
}
