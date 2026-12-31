using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PCTuner
{
    // Right-click menu on the app's lists: look a file, program or setting up online (people often see a name and don't
    // know what it is), show it in File Explorer, open its Windows properties, or copy its name or path.
    // Only the name goes into the search, never the folder it's in: folders can hold your user name.
    static class Lookup
    {
        public class Item { public string Name, Path, Hint; }
        public static ContextMenuStrip Shown;   // the open menu, for the snapshot picture
        static readonly System.Collections.Generic.Dictionary<DataGridView, Func<DataGridViewRow, Item>> pickers = new System.Collections.Generic.Dictionary<DataGridView, Func<DataGridViewRow, Item>>();

        // How a list's rows are read (the details panel beside it uses the same), or null for a list without the menu.
        public static Func<DataGridViewRow, Item> PickerOf(DataGridView g) { Func<DataGridViewRow, Item> p; return g != null && pickers.TryGetValue(g, out p) ? p : null; }

        // nameCol / pathCol: the columns with the name and the file, folder or command (-1 = none).
        // hint: a word or two that tells the search what kind of thing it is; hintCol: a column to use for it instead (the publisher).
        public static void Attach(DataGridView g, int nameCol, int pathCol, string hint, int hintCol = -1)
        {
            Attach(g, r => new Item { Name = Cell(r, nameCol), Path = PathIn(Cell(r, pathCol)), Hint = Clean(Cell(r, hintCol)) ?? hint });
        }

        public static void Attach(DataGridView g, Func<DataGridViewRow, Item> pick)
        {
            pickers[g] = pick;
            g.Disposed += (s, e) => pickers.Remove(g);
            // A right-click picks the row under the mouse first, like in File Explorer.
            g.CellMouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Right || e.RowIndex < 0) return;
                var row = g.Rows[e.RowIndex];
                if (row.Selected) return;
                g.ClearSelection();
                try { int c = e.ColumnIndex >= 0 && g.Columns[e.ColumnIndex].Visible ? e.ColumnIndex : FirstVisible(g); if (c >= 0) g.CurrentCell = row.Cells[c]; } catch { }
                row.Selected = true;
            };
            g.CellMouseClick += (s, e) =>
            {
                if (e.Button != MouseButtons.Right || e.RowIndex < 0) return;
                Item it;
                try { it = pick(g.Rows[e.RowIndex]); } catch (Exception ex) { Util.Log("Right-click menu: " + ex.Message); return; }
                var menu = it == null ? null : Menu(g, it);
                if (menu == null) return;
                menu.Closed += (s2, e2) => { if (Shown == menu) Shown = null; g.BeginInvoke(new Action(menu.Dispose)); };
                Shown = menu;
                // Where the click was (the cell's corner plus the click inside it), so the menu opens under the mouse.
                var at = g.PointToClient(Cursor.Position);
                if (e.ColumnIndex >= 0) { var rc = g.GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, false); at = new Point(rc.X + e.X, rc.Y + e.Y); }
                menu.Show(g, at);
            };
        }

        static int FirstVisible(DataGridView g) { foreach (DataGridViewColumn c in g.Columns) if (c.Visible) return c.Index; return -1; }

        // The text a cell shows (columns marked for translation are translated when drawn, so here too).
        public static string Cell(DataGridViewRow r, int col)
        {
            if (r == null || col < 0 || col >= r.Cells.Count) return null;
            object v = r.Cells[col].Value;
            if (v == null || v is bool || v is DateTime) return null;
            string s = v.ToString();
            return r.DataGridView != null && (r.DataGridView.Columns[col].Tag as string) == "tr" ? L.T(s) : s;
        }

        // A file or folder in a cell that may hold a command line ("C:\x\y.exe" --tray). Anything else (registry keys, "Store app") → null.
        public static string PathIn(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = Environment.ExpandEnvironmentVariables(s.Trim());
            try { if (File.Exists(s) || Directory.Exists(s)) return s; } catch { }
            string exe = null;
            try { exe = Util.ExeFromCommand(s); } catch { }
            if (!string.IsNullOrEmpty(exe) && Regex.IsMatch(exe, @"^([A-Za-z]:\\|\\\\)")) return exe;
            return Regex.IsMatch(s, @"^([A-Za-z]:\\|\\\\)") && s.IndexOfAny(Path.GetInvalidPathChars()) < 0 ? s : null;
        }

        public static string Clean(string s)
        {
            if (s == null) return null;
            s = Regex.Replace(s, @"\s+", " ").Trim();
            if (s.Length == 0 || s == "—" || s == "-") return null;
            return s.Length > 120 ? s.Substring(0, 120) : s;
        }

        // What gets looked up: a program file's own name says the most ("SuperF4.exe"); otherwise the name in the list,
        // or the file or folder's name. Never the folder it's in.
        public static string Term(Item it)
        {
            string name = Clean(it.Name);
            string file = null;
            if (!string.IsNullOrEmpty(it.Path))
            {
                string p = it.Path.TrimEnd('\\');
                try { file = Clean(Path.GetFileName(p)); } catch { }
                if (file != null && Regex.IsMatch(p, @"^[A-Za-z]:$")) file = null;   // a whole drive
            }
            if (file != null && Regex.IsMatch(file, @"\.(exe|dll|sys|bat|cmd|ps1|vbs|js|msi|scr|com|cpl|ocx)$", RegexOptions.IgnoreCase)) return file;
            return name ?? file;
        }

        public static string Query(Item it)
        {
            string term = Term(it);
            if (term == null) return null;
            string q = "\"" + term.Replace("\"", "") + "\"";
            string hint = Clean(it.Hint);
            if (hint != null && term.IndexOf(hint, StringComparison.OrdinalIgnoreCase) < 0) q += " " + hint;
            return q + (L.Es ? " qué es" : " what is it");
        }

        // Settings → Search online: key, name, search address (the query is added to the end).
        public static readonly string[][] Engines =
        {
            new[] { "google", "Google", "https://www.google.com/search?q=" },
            new[] { "bing", "Bing", "https://www.bing.com/search?q=" },
            new[] { "duckduckgo", "DuckDuckGo", "https://duckduckgo.com/?q=" },
        };

        public static string EngineName { get { return Engines.First(e => e[0] == Settings.SearchEngine)[1]; } }

        public static string SearchUrl(Item it)
        {
            string q = Query(it);
            return q == null ? null : Engines.First(e => e[0] == Settings.SearchEngine)[2] + Uri.EscapeDataString(q);
        }

        // A plain search, for a product to buy or a page to find.
        public static void Search(string words) { Util.Open(Url(words)); }
        public static string Url(string words) { return Engines.First(e => e[0] == Settings.SearchEngine)[2] + Uri.EscapeDataString(words); }

        static ContextMenuStrip Menu(Control owner, Item it)
        {
            string term = Term(it);
            bool exists = false;
            try { exists = !string.IsNullOrEmpty(it.Path) && (File.Exists(it.Path) || Directory.Exists(it.Path)); } catch { }
            string name = Clean(it.Name) ?? term;
            if (term == null && !exists) return null;
            var m = NewMenu();
            if (term != null) Add(m, L.F("Search online: what is {0}?", term.Length > 48 ? term.Substring(0, 47) + "…" : term), () => Search(it), true);
            if (exists)
            {
                Add(m, L.T("Open file location"), () => Util.ShowInExplorer(it.Path), false);
                Add(m, L.T("Properties"), () => Properties(owner, it.Path), false);
            }
            if (name != null || !string.IsNullOrEmpty(it.Path)) m.Items.Add(new ToolStripSeparator());
            if (name != null) Add(m, L.T("Copy name"), () => Copy(name), false);
            if (!string.IsNullOrEmpty(it.Path)) Add(m, L.T("Copy path"), () => Copy(it.Path), false);
            var list = owner as DataGridView;
            if (list != null)
            {
                m.Items.Add(new ToolStripSeparator()); var words = list as WordGrid;
                if (words != null) words.More(m); else Add(m, L.T("Save this list…"), () => SaveList.Ask(list), false);
            }
            return m;
        }

        // The app's menu look, for other pop-up menus too.
        internal static ContextMenuStrip NewMenu()
        {
            return new ContextMenuStrip { ShowImageMargin = false, Font = Theme.Base, BackColor = Theme.Panel2, ForeColor = Theme.Text, Renderer = new ToolStripProfessionalRenderer(new Colors()) };
        }

        internal static void Add(ContextMenuStrip m, string text, Action act, bool bold)
        {
            var i = new ToolStripMenuItem(text) { ForeColor = Theme.Text, Padding = new Padding(Ui.S(4), Ui.S(3), Ui.S(4), Ui.S(3)) };
            if (bold) i.Font = Theme.Bold;
            i.Click += (s, e) => { try { act(); } catch (Exception ex) { Util.Log("Right-click menu: " + ex.Message); } };
            m.Items.Add(i);
        }

        // A small menu under the mouse, for a button with more than one answer.
        internal static ContextMenuStrip ShowMenu(IWin32Window owner, IEnumerable<KeyValuePair<string, Action>> items)
        {
            var m = NewMenu(); foreach (var i in items) { var act = i.Value; Add(m, i.Key, () => act(), false); } var c = owner as Control;
            m.Closed += (s, e) => { if (Shown == m) Shown = null; if (c != null && c.IsHandleCreated) c.BeginInvoke(new Action(m.Dispose)); }; Shown = m; if (Power.Armed) m.Show(Cursor.Position); return m;
        }

        // Opened as the signed-in user, not as administrator, so the browser isn't running elevated.
        public static void Search(Item it)
        {
            string url = SearchUrl(it);
            if (url == null) return;
            Util.Log("Searched online for " + Term(it));
            Unelevated.Start(url, "");
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern bool SHObjectProperties(IntPtr hwnd, uint type, string name, string page);

        public static void Properties(Control owner, string path)
        {
            if (!SHObjectProperties(owner.FindForm() != null ? owner.FindForm().Handle : IntPtr.Zero, 0x2 /* SHOP_FILEPATH */, path, null))
                Util.Log("Properties didn't open for " + path);
        }

        public static void Copy(string s)
        {
            try { Clipboard.SetDataObject(s, true, 5, 100); } catch (Exception ex) { Util.Log("Copy failed: " + ex.Message); }
        }

        class Colors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Theme.Panel2; } }
            public override Color MenuBorder { get { return Theme.Border; } }
            public override Color MenuItemBorder { get { return Theme.Hover; } }
            public override Color MenuItemSelected { get { return Theme.Hover; } }
            public override Color MenuItemSelectedGradientBegin { get { return Theme.Hover; } }
            public override Color MenuItemSelectedGradientEnd { get { return Theme.Hover; } }
            public override Color MenuItemPressedGradientBegin { get { return Theme.Hover; } }
            public override Color MenuItemPressedGradientEnd { get { return Theme.Hover; } }
            public override Color ImageMarginGradientBegin { get { return Theme.Panel2; } }
            public override Color ImageMarginGradientMiddle { get { return Theme.Panel2; } }
            public override Color ImageMarginGradientEnd { get { return Theme.Panel2; } }
            public override Color SeparatorDark { get { return Theme.Border; } }
            public override Color SeparatorLight { get { return Theme.Panel2; } }
        }
    }
}
