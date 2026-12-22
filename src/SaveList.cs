using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PCTuner
{
    // Right-click any list → Save this list, or Ctrl+S in it: what the list shows (its columns, its order, only the rows a
    // search left) as a file Excel, LibreOffice and Google Sheets open.
    static class SaveList
    {
        public static void Ask(DataGridView g)
        {
            int rows = g.Rows.GetRowCount(DataGridViewElementStates.Visible);
            var form = g.FindForm();
            if (rows == 0) { MessageBox.Show(form, L.T("The list is empty, so there's nothing to save."), "Cantos PC Tuner", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            Write(form, Name(g), region => Text(g, region), rows);
        }

        // Windows' save window, the file, and where it went. Also for the numbers of Live graphs.
        internal static void Write(Form form, string name, Func<CultureInfo, string> text, int rows)
        {
            string file;
            using (var d = new SaveFileDialog { Title = L.T("Save this list"), Filter = L.T("Spreadsheet (CSV)") + " (*.csv)|*.csv", FileName = name + " " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".csv",
                                                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) })
            {
                if (d.ShowDialog(form) != DialogResult.OK) return;
                file = d.FileName;
            }
            try { File.WriteAllText(file, text(CultureInfo.CurrentCulture), new UTF8Encoding(true)); }
            catch (Exception ex) { MessageBox.Show(form, ex.Message, "Cantos PC Tuner", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            Util.Log("Saved a list of " + rows + " rows");
            if (MessageBox.Show(form, L.F("Saved {0} to:\n{1}\n\nOpen the folder?", Util.Plural(rows, "row", "rows"), file), "Cantos PC Tuner", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes) Util.ShowInExplorer(file);
        }

        internal static string Separator(CultureInfo region)
        {
            string sep = region.TextInfo.ListSeparator;
            return sep == ";" || sep == "\t" ? sep : region.NumberFormat.NumberDecimalSeparator == "," ? ";" : ",";
        }

        // "Start-up apps - Background services": the page and the tab the list is on, or its window's title.
        internal static string Name(DataGridView g)
        {
            string page = null, tab = null;
            for (Control c = g; c != null; c = c.Parent)
            {
                if (tab == null)
                    foreach (var t in TabStrip.All)
                    {
                        int i = t.Pages.IndexOf(c);
                        if (i >= 0) { tab = t.Buttons[i].Text; break; }
                    }
                var p = c as Page;
                if (p != null) { page = L.T(p.Title); break; }
                if (c is Form) page = c.Text;
            }
            string name = string.Join(" - ", new[] { page, tab }.Where(s => !string.IsNullOrEmpty(s)));
            foreach (char bad in Path.GetInvalidFileNameChars()) name = name.Replace(bad, ' ');
            name = Regex.Replace(name, @"\s+", " ").Trim();
            return name.Length > 0 ? name : "Cantos PC Tuner";
        }

        // Excel splits columns at the list separator of the PC's own region (a comma, or a semicolon where the comma is the decimal sign).
        internal static string Text(DataGridView g, CultureInfo region)
        {
            string sep = Separator(region);
            var rows = g.Rows.Cast<DataGridViewRow>().Where(r => r.Visible && !r.IsNewRow).ToList();
            var cols = g.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).OrderBy(c => c.DisplayIndex).ToList();
            var heads = new List<string>(); var cells = new List<string[]>();
            foreach (var c in cols)
            {
                string head = c.HeaderText;
                var values = rows.Select(r => r.Cells[c.Index].Value).ToList();
                string[] texts;
                if (values.Any(v => v is Sz) && values.All(v => v == null || v is Sz))
                {
                    // Sizes as plain numbers, all in MB, so a spreadsheet can sort and add them.
                    head += " (MB)";
                    texts = values.Select(v => v == null || ((Sz)v).V < 0 ? "" : (((Sz)v).V / 1048576.0).ToString("0.##", region)).ToArray();
                }
                else if (values.Any(v => v is Rate) && values.All(v => v == null || v is Rate))
                {
                    head += " (MB/s)";
                    texts = values.Select(v => v == null ? "" : (((Rate)v).V / 1048576.0).ToString("0.##", region)).ToArray();
                }
                else
                {
                    if (c is DataGridViewCheckBoxColumn) head = L.T("Ticked");
                    else if (values.Count > 0 && values.All(v => "●".Equals(v))) head = L.T("Status");
                    texts = rows.Select(r => Cell(r, c)).ToArray();
                    if (texts.All(t => t.Length == 0) && head.Trim().Length == 0) continue;   // a column that's only a picture
                }
                heads.Add(head); cells.Add(texts);
            }
            var sb = new StringBuilder();
            sb.Append(string.Join(sep, heads.Select(h => Quote(h, sep)))).Append("\r\n");
            for (int i = 0; i < rows.Count; i++) sb.Append(string.Join(sep, cells.Select(c => Quote(c[i], sep)))).Append("\r\n");
            return sb.ToString();
        }

        static string Cell(DataGridViewRow r, DataGridViewColumn c)
        {
            object v = r.Cells[c.Index].Value;
            if (c is DataGridViewCheckBoxColumn) return L.T(v is bool && (bool)v ? "Yes" : "No");
            if (v == null || v is DBNull) return "";
            if ("●".Equals(v)) return StatusOf(r.Cells[c.Index]);
            if (v is DateTime) { var d = (DateTime)v; return d.ToString(d.TimeOfDay == TimeSpan.Zero ? "yyyy-MM-dd" : "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture); }
            string s = Lookup.Cell(r, c.Index);
            if (!(v is string)) { object shown = r.Cells[c.Index].FormattedValue; if (shown != null && (c.Tag as string) != "tr") s = shown.ToString(); }
            return (s ?? "").Trim();
        }

        // A coloured dot says its status in words: its tooltip, or what its colour stands for.
        static string StatusOf(DataGridViewCell c)
        {
            if (!string.IsNullOrEmpty(c.ToolTipText)) return c.ToolTipText;
            var k = c.Style.ForeColor;
            return L.T(k == Theme.Bad ? "Needs fixing" : k == Theme.Warn ? "Should be looked at" : k == Theme.Info ? "Good to know" : k == Theme.Good ? "All good" : "");
        }

        // A spreadsheet runs text that starts like a formula, and a file or program can be named anything: an apostrophe keeps it text.
        internal static string Quote(string s, string sep)
        {
            s = s ?? "";
            if (s.Length > 1 && ("=@\t\r".IndexOf(s[0]) >= 0 || ("+-".IndexOf(s[0]) >= 0 && !Regex.IsMatch(s, @"^[+-][\d.,]+%?$")))) s = "'" + s;
            return s.IndexOfAny(new[] { '"', '\r', '\n' }) >= 0 || s.Contains(sep) ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }
    }
}
