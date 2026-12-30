using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCTuner
{
    class OpensWith { public string Kind, End, App, Exe; public bool Gone; }

    // "Which program opens what": the program behind each kind of file, link and address. Windows only lets people change that in its
    // own settings (it guards the choice against programs), so this shows the list and opens that page.
    static class Opens
    {
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int AssocQueryStringW(uint flags, int what, string assoc, string extra, StringBuilder text, ref uint size);
        static string Ask(string end, int what) { uint n = 1024; var s = new StringBuilder((int)n); return AssocQueryStringW(0x40, what, end, null, s, ref n) == 0 && s.Length > 0 ? s.ToString() : null; }   // 0x40: don't start anything to find out

        // Kinds people look for, each with its endings. A plain word is a link ("https", "mailto").
        internal static readonly string[][] Usual =
        {
            new[] { "Web pages", "https", "http", ".html" }, new[] { "Email addresses", "mailto" }, new[] { "PDF", ".pdf" }, new[] { "Pictures", ".jpg", ".png", ".gif", ".webp", ".heic", ".bmp", ".tif" }, new[] { "Videos", ".mp4", ".mkv", ".mov", ".avi", ".webm" }, new[] { "Music", ".mp3", ".m4a", ".flac", ".wav" },
            new[] { "Text", ".txt", ".rtf", ".md", ".log" }, new[] { "Documents", ".docx", ".doc", ".odt" }, new[] { "Tables", ".xlsx", ".xls", ".csv", ".ods" }, new[] { "Slides", ".pptx", ".ppt", ".odp" }, new[] { "Packed files", ".zip", ".rar", ".7z" }, new[] { "Disk images", ".iso" }, new[] { "Books", ".epub" }, new[] { "Phone numbers", "tel" }
        };

        internal static Func<string, string[]> Query = end => new[] { Ask(end, 4), Ask(end, 2) };   // the program's name, its file
        internal static OpensWith One(string kind, string end)
        {
            var a = Query(end); string exe = a[1], app = a[0]; if (exe != null && exe.Equals("%1", StringComparison.Ordinal)) exe = null; if (app != null && Regex.IsMatch(app, @"^(?:OpenWith|Pick an app|rundll32)", RegexOptions.IgnoreCase) || exe != null && Regex.IsMatch(exe, @"\\OpenWith\.exe$", RegexOptions.IgnoreCase)) { app = null; exe = null; }
            var o = new OpensWith { Kind = kind, End = end, App = app ?? (exe == null ? null : Path.GetFileNameWithoutExtension(exe)), Exe = exe }; o.Gone = exe != null && exe.Length > 3 && exe[1] == ':' && !File.Exists(exe); return o;
        }

        // Every other ending this PC knows a program for.
        internal static List<string> Endings() { var l = new HashSet<string>(StringComparer.OrdinalIgnoreCase); foreach (var k in new[] { Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts"), Registry.ClassesRoot.OpenSubKey("") }) if (k != null) using (k) foreach (var n in k.GetSubKeyNames()) if (Regex.IsMatch(n, @"^\.\w{1,12}$")) l.Add(n.ToLowerInvariant()); return l.OrderBy(x => x).ToList(); }

        internal static List<OpensWith> List(bool all)
        {
            var l = Usual.SelectMany(k => k.Skip(1).Select(e => One(k[0], e))).ToList(); if (all) { var have = new HashSet<string>(l.Select(x => x.End)); l.AddRange(Endings().Where(e => !have.Contains(e)).Select(e => One(null, e)).Where(o => o.App != null)); } return l;
        }
    }

    class OpensDialog : ListDialog
    {
        readonly ComboBox which; readonly TextBox find; List<OpensWith> all = new List<OpensWith>(); int turn; internal static Action<string> Go = u => Util.Open(u);
        public static void Open(IWin32Window owner) { using (var d = new OpensDialog()) d.ShowDialog(owner); }
        internal OpensDialog() : this(Strip()) { }
        OpensDialog(FlowLayoutPanel top) : base("Which program opens what", 820, 660, "What happens when you double-click a file or click a link. Did a program take over your PDFs or pictures? Here you see it at once.", "Windows only lets you change it in its own settings. The button copies the ending, such as “.pdf”: paste it into the search box there, and pick the program you want.", top)
        {
            find = new TextBox { Width = Ui.S(170), BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.Sub, MaxLength = 60, Margin = new Padding(0, Ui.S(4), Ui.S(14), 0), AccessibleName = L.T("Search") }; which = Ui.Combo(200); which.Items.AddRange(new object[] { L.T("The usual kinds"), L.T("All kinds of files") }); which.SelectedIndex = 0; which.AccessibleName = L.T("Which ones"); which.Margin = new Padding(0, Ui.S(4), 0, 0);
            top.Controls.AddRange(new Control[] { Word(L.T("Search")), find, Word(L.T("Which ones")), which }); Ui.Tr(Ui.Col(grid, "Kind", 24)); Ui.Col(grid, "Ending", 14); Ui.Col(grid, "Opens with", 32); Ui.Col(grid, "The program's file", 40);
            foot.Controls.Add(Ui.Btn("Change it in Windows", (s, e) => Change(), true)); foot.Controls.Add(Ui.Btn("Check again", async (s, e) => await Fill())); which.SelectedIndexChanged += async (s, e) => await Fill(); find.TextChanged += (s, e) => Show_(); grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) Change(); }; Shown += async (s, e) => await Fill();
        }

        internal async Task Fill()
        {
            int mine = ++turn; bool every = which.SelectedIndex == 1; bar.Style = ProgressBarStyle.Marquee; bar.Visible = true; Tell(Sev.Info, L.T("Looking…")); var l = await Task.Run(() => { try { return Opens.List(every); } catch (Exception ex) { Util.Log("Opens: " + ex.Message); return new List<OpensWith>(); } }); if (closing || IsDisposed || mine != turn) return; bar.Visible = false; all = l; Show_();
        }

        void Show_()
        {
            string q = find.Text.Trim(); var keep = Picked<OpensWith>(); grid.Rows.Clear(); foreach (var o in all.Where(o => q.Length == 0 || (o.End + " " + o.App + " " + o.Kind + " " + L.T(o.Kind ?? "")).IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0))
            {
                int i = grid.Rows.Add(o.Kind ?? "Other files", Say(o.End), o.App ?? L.T("Nothing yet: Windows asks"), o.Gone ? L.F("Gone: {0}", o.Exe) : o.Exe ?? ""); var r = grid.Rows[i]; r.Tag = o; if (o.Gone || o.App == null) r.Cells[2].Style.ForeColor = r.Cells[2].Style.SelectionForeColor = o.Gone ? Theme.Warn : Theme.Muted; if (keep != null && keep.End == o.End) r.Selected = true;
            }
            if (grid.Rows.Count == 0) Ui.Empty(grid, "Nothing fits."); int gone = all.Count(o => o.Gone); var most = all.Where(o => o.App != null).GroupBy(o => o.App).OrderByDescending(g => g.Count()).Take(3).ToList();
            Tell(gone > 0 ? Sev.Warn : Sev.Info, gone > 0 ? L.F("{0} would be opened with a program that's gone. Pick another one for them.", L.Plural(gone, "kind of file", "kinds of files")) : most.Count == 0 ? "" : L.F("Most of them open with: {0}.", string.Join(", ", most.Select(g => g.Key + " (" + g.Count() + ")"))));
        }
        static string Say(string end) { return end.StartsWith(".") ? end : end == "mailto" ? "mailto:" : end == "tel" ? "tel:" : end + "://"; }

        internal void Change()
        {
            var o = Picked<OpensWith>(); if (o == null) { Tell(Sev.Info, L.T("Pick a line first.")); return; } string copy = o.End.StartsWith(".") ? o.End : o.End.ToUpperInvariant(); Lookup.Copy(copy); Tell(Sev.Good, L.F("“{0}” is copied. Paste it into the search box on Windows' page (Ctrl + V).", copy)); Go("ms-settings:defaultapps");
        }
        internal ComboBox Which { get { return which; } }
    }
}
