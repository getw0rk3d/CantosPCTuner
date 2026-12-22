using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    class DirNode
    {
        public string Name;
        public DirNode Parent;
        public List<DirNode> Children = new List<DirNode>();
        public long Size, OwnFiles;
        public int Files;
        public string Path { get { return Parent == null ? Name : Parent.Path.TrimEnd('\\') + "\\" + Name; } }
    }

    class BigFile { public string Path; public long Size; public DateTime Written; }

    // Scans a whole drive and shows where the space went, biggest first.
    partial class DiskPage : Page
    {
        readonly ComboBox drive;
        readonly DataGridView gDirs, gFiles;
        readonly Label where;
        readonly TreeMap map;
        readonly TabStrip tabs;
        DirNode root, current;
        List<BigFile> bigFiles = new List<BigFile>();
        Dictionary<string, long> byExt = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        CancellationTokenSource cts;
        long scanned, scannedFiles;

        public DiskPage() : base("Disk space", "See what's filling a drive, find duplicates and old downloads, delete files stuck in use, and check your drives' health")
        {
            tabs = new TabStrip(Body);
            var pMap = new Panel { BackColor = Theme.Bg };
            var barM = Ui.Toolbar();
            drive = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Ui.S(240), Font = Theme.Sub, BackColor = Theme.Panel2, ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat, Margin = new Padding(0, Ui.S(5), Ui.S(10), 0),
                                   DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = Ui.S(22) };
            drive.DrawItem += (s, e) =>
            {
                if (e.Index < 0) return;
                bool sel = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
                using (var b = new SolidBrush(sel ? Theme.Select : Theme.Panel2)) e.Graphics.FillRectangle(b, e.Bounds);
                TextRenderer.DrawText(e.Graphics, drive.Items[e.Index].ToString(), drive.Font, new Rectangle(e.Bounds.X + Ui.S(4), e.Bounds.Y, e.Bounds.Width - Ui.S(4), e.Bounds.Height), Theme.Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            };
            foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
                drive.Items.Add(L.F("{0}  {1}({2} used)", d.Name, (string.IsNullOrEmpty(d.VolumeLabel) ? "" : d.VolumeLabel + "  "), Util.Size(d.TotalSize - d.TotalFreeSpace)));
            if (drive.Items.Count > 0) drive.SelectedIndex = 0;
            barM.Controls.Add(drive);
            Guard(drive);
            Act(barM, "Scan drive", Scan, true, "Scanning…");
            var stop = Ui.Btn("Stop", (s, e) => { if (cts != null) cts.Cancel(); });
            barM.Controls.Add(stop);
            barM.Controls.Add(Ui.Btn("Up one level", (s, e) => { if (current != null && current.Parent != null) Show(current.Parent); }));
            barM.Controls.Add(Ui.Btn("Show in Explorer", (s, e) => { string p = SelectedPath(); if (p != null) Util.ShowInExplorer(p); }));
            barM.Controls.Add(Ui.Btn("Move to another drive…", (s, e) => { string p = SelectedPath(); if (p == null || File.Exists(p)) { SetStatus(L.T("Select a folder first.")); return; } MoveDialog.Open(this, p); }));
            Act(barM, "Delete (to Recycle Bin)", DeleteSelected, false, "Deleting…");

            where = Ui.Lbl("Pick a drive and press Scan drive. Scanning a big drive takes a minute or two.", Theme.Bold, Theme.Text);
            where.Dock = DockStyle.Top; where.AutoSize = false; where.Height = Ui.S(28); where.AutoEllipsis = true;

            gDirs = Ui.Grid();
            gDirs.MultiSelect = false;
            Ui.Col(gDirs, "Folder (double-click to open)", 44);
            var s1 = Ui.Col(gDirs, "Size", 12); s1.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            var pc = Ui.Tip(Ui.Col(gDirs, "Share", 14), "How much of the folder above this one it takes up."); pc.DefaultCellStyle.Font = new Font("Segoe UI", 8f);
            var fc = Ui.Col(gDirs, "Files", 10); fc.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            Lookup.Attach(gDirs, r => { var d = r.Tag as DirNode; return d == null ? null : new Lookup.Item { Path = d.Path, Hint = L.T("folder") }; });
            gDirs.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex < 0) return;
                var n = gDirs.Rows[e.RowIndex].Tag as DirNode;
                if (n != null && n.Children.Count > 0) Show(n);
            };
            gDirs.CellPainting += PaintShare;
            gDirs.SelectionChanged += (s, e) => { map.Selected = Ui.Selected<DirNode>(gDirs).FirstOrDefault(); map.Invalidate(); };
            map = new TreeMap { Dock = DockStyle.Top, Height = Ui.S(170) };
            map.Picked += n =>
            {
                foreach (DataGridViewRow r in gDirs.Rows)
                    if (r.Tag == n) { gDirs.ClearSelection(); r.Selected = true; gDirs.CurrentCell = r.Cells[0]; break; }
            };
            map.Opened += n => { if (n.Children.Count > 0) Show(n); };
            var mapGap = new Panel { Dock = DockStyle.Top, Height = Ui.S(10), BackColor = Theme.Bg };
            gFiles = Ui.Grid();
            Ui.Filter(barM, gFiles, "Search the biggest files", 200);
            gFiles.MultiSelect = false;
            Ui.Col(gFiles, "Biggest files on the drive", 46);
            var s2 = Ui.Col(gFiles, "Size", 12); s2.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            Ui.Col(gFiles, "Changed", 12, "yyyy-MM-dd");
            Lookup.Attach(gFiles, -1, 0, null);
            gFiles.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) { var f = gFiles.Rows[e.RowIndex].Tag as BigFile; if (f != null) Util.ShowInExplorer(f.Path); } };

            var split = new SplitContainer { Dock = DockStyle.Fill, BackColor = Theme.Bg, SplitterWidth = Ui.S(10), Orientation = Orientation.Vertical };
            split.Panel1.Controls.Add(gDirs);
            split.Panel2.Controls.Add(gFiles);
            split.Panel1.BackColor = Theme.Bg; split.Panel2.BackColor = Theme.Bg;
            Ui.Layout(pMap, split, barM, where, map, mapGap);
            pMap.Resize += (s, e) => { if (pMap.Width > Ui.S(400)) split.SplitterDistance = (int)(pMap.Width * 0.52); };
            tabs.Add("Drive map", pMap);
            tabs.Add("Duplicates & old downloads", BuildDupes());
            tabs.Add("Unlock & delete", BuildUnlock(), true);
            tabs.Add("Drive health", BuildHealth());
        }

        public override void ShowTab(int i) { tabs.Select(i); }

        void PaintShare(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex != 2) return;
            var n = gDirs.Rows[e.RowIndex].Tag as DirNode;
            e.PaintBackground(e.CellBounds, (e.State & DataGridViewElementStates.Selected) != 0);
            if (n != null && current != null && current.Size > 0)
            {
                double f = Math.Min(1, (double)n.Size / current.Size);
                var r = new Rectangle(e.CellBounds.X + Ui.S(6), e.CellBounds.Y + e.CellBounds.Height / 2 - Ui.S(5), (int)((e.CellBounds.Width - Ui.S(52)) * f), Ui.S(10));
                using (var b = new SolidBrush(Theme.Accent)) e.Graphics.FillRectangle(b, r);
                TextRenderer.DrawText(e.Graphics, (f * 100).ToString("0") + "%", Theme.Base, new Point(e.CellBounds.Right - Ui.S(44), e.CellBounds.Y + Ui.S(6)), Theme.Muted);
            }
            e.Handled = true;
        }

        string SelectedPath()
        {
            if (gFiles.Focused || gFiles.ContainsFocus)
            {
                var f = Ui.Selected<BigFile>(gFiles).FirstOrDefault();
                if (f != null) return f.Path;
            }
            var n = Ui.Selected<DirNode>(gDirs).FirstOrDefault();
            if (n != null) return n.Path;
            var bf = Ui.Selected<BigFile>(gFiles).FirstOrDefault();
            return bf != null ? bf.Path : null;
        }

        async Task Scan()
        {
            if (drive.SelectedItem == null) return;
            string rootPath = drive.SelectedItem.ToString().Substring(0, 3);
            cts = new CancellationTokenSource();
            var ct = cts.Token;
            scanned = 0; scannedFiles = 0;
            var timer = new System.Windows.Forms.Timer { Interval = 400 };
            timer.Tick += (s, e) => SetStatus(L.F("Scanning {0} … {1} in {2} files", rootPath, Util.Size(Interlocked.Read(ref scanned)), Interlocked.Read(ref scannedFiles).ToString("N0")));
            timer.Start();
            var started = DateTime.Now;
            DirNode r = null; List<BigFile> big = null; Dictionary<string, long> ext = null;
            try
            {
                await Task.Run(() =>
                {
                    var nodes = new Dictionary<string, DirNode>(StringComparer.OrdinalIgnoreCase);
                    var order = new List<DirNode>();
                    var rn = new DirNode { Name = rootPath.TrimEnd('\\') };
                    nodes[rn.Name] = rn; order.Add(rn);
                    var top = new List<BigFile>();
                    long minTop = 0;
                    var exts = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                    Fs.Walk(rootPath, (dir, name, size, w) =>
                    {
                        DirNode n;
                        if (nodes.TryGetValue(dir, out n)) { n.OwnFiles += size; n.Files++; }
                        Interlocked.Add(ref scanned, size); Interlocked.Increment(ref scannedFiles);
                        int dot = name.LastIndexOf('.');
                        string e = dot > 0 && name.Length - dot <= 8 ? name.Substring(dot).ToLowerInvariant() : "(none)";
                        long cur; exts.TryGetValue(e, out cur); exts[e] = cur + size;
                        if (size > minTop || top.Count < 200)
                        {
                            top.Add(new BigFile { Path = dir + "\\" + name, Size = size, Written = w.ToLocalTime() });
                            if (top.Count > 1200) { top = top.OrderByDescending(x => x.Size).Take(200).ToList(); minTop = top[top.Count - 1].Size; }
                        }
                    }, (sub, w) =>
                    {
                        int cut = sub.LastIndexOf('\\');
                        DirNode parent;
                        if (!nodes.TryGetValue(sub.Substring(0, cut), out parent)) return true;
                        var n = new DirNode { Name = sub.Substring(cut + 1), Parent = parent };
                        parent.Children.Add(n);
                        nodes[sub] = n; order.Add(n);
                        return true;
                    }, ct);
                    for (int i = order.Count - 1; i >= 0; i--)
                    {
                        var n = order[i];
                        n.Size += n.OwnFiles;
                        if (n.Parent != null) { n.Parent.Size += n.Size; n.Parent.Files += n.Files; }
                    }
                    r = rn;
                    big = top.OrderByDescending(x => x.Size).Take(200).ToList();
                    ext = exts;
                });
            }
            finally { timer.Stop(); timer.Dispose(); }
            root = r; bigFiles = big; byExt = ext;
            Show(root);
            gFiles.Rows.Clear();
            foreach (var f in bigFiles)
            {
                int i = gFiles.Rows.Add(f.Path, new Sz(f.Size), f.Written == DateTime.MinValue ? null : (object)f.Written);
                gFiles.Rows[i].Tag = f;
            }
            var types = byExt.OrderByDescending(kv => kv.Value).Take(5).Select(kv => kv.Key + " " + Util.Size(kv.Value));
            SetStatus((ct.IsCancellationRequested ? L.T("Stopped early.") : L.F("Scanned in {0} s.", (int)(DateTime.Now - started).TotalSeconds)) + " " +
                      L.F("{0} in {1} files. Biggest types: {2}", Util.Size(root.Size), root.Files.ToString("N0"), string.Join(", ", types)) +
                      (Util.IsAdmin ? "" : "  " + L.T("(Not administrator: some system folders couldn't be read.)")));
        }

        void Show(DirNode n)
        {
            current = n;
            where.Text = n.Path + (n.Path.EndsWith("\\") ? "" : "\\") + "   —   " + Util.Size(n.Size);
            gDirs.Rows.Clear();
            if (n.OwnFiles > 0) { int i = gDirs.Rows.Add("(files directly in this folder)", new Sz(n.OwnFiles), "", ""); gDirs.Rows[i].DefaultCellStyle.ForeColor = Theme.Muted; }
            foreach (var c in n.Children.OrderByDescending(c => c.Size).Take(400))
            {
                int i = gDirs.Rows.Add(c.Name, new Sz(c.Size), "", c.Files.ToString("N0"));
                gDirs.Rows[i].Tag = c;
            }
            map.Show(n);
        }

        async Task DeleteSelected()
        {
            string p = SelectedPath();
            if (p == null) { SetStatus("Select a folder or file first."); return; }
            if (Refused(p)) return;
            bool isDir = Directory.Exists(p);
            if (!Ask(L.F(isDir ? "Move this folder to the Recycle Bin?\n\n{0}" : "Move this file to the Recycle Bin?\n\n{0}", p))) return;
            bool ok = await Task.Run(() => Fs.ToRecycleBin(p));
            if (!ok) { Util.Log("Could not recycle " + p); Tell("Couldn't delete it (it may be in use)."); return; }
            History.Add("Disk space", L.F("Moved to the Recycle Bin: {0}", Path.GetFileName(p.TrimEnd('\\'))), p, "recycle", "", "Restore it from the Recycle Bin.");
            var n = Ui.Selected<DirNode>(gDirs).FirstOrDefault();
            if (isDir && n != null && n.Path.Equals(p, StringComparison.OrdinalIgnoreCase))
            {
                for (var a = n.Parent; a != null; a = a.Parent) { a.Size -= n.Size; a.Files -= n.Files; }
                n.Parent.Children.Remove(n);
                bigFiles.RemoveAll(f => f.Path.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase));
            }
            else
            {
                var bf = bigFiles.FirstOrDefault(f => f.Path.Equals(p, StringComparison.OrdinalIgnoreCase));
                if (bf != null)
                {
                    bigFiles.Remove(bf);
                    for (var a = current; a != null; a = a.Parent) { if (p.StartsWith(a.Path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) a.Size -= bf.Size; }
                }
            }
            Show(current);
            gFiles.Rows.Clear();
            foreach (var f in bigFiles) { int i = gFiles.Rows.Add(f.Path, new Sz(f.Size), f.Written == DateTime.MinValue ? null : (object)f.Written); gFiles.Rows[i].Tag = f; }
            SetStatus(L.F("Moved to the Recycle Bin: {0}. Empty the Recycle Bin (Cleaner) to free the space.", p));
        }
    }
}
