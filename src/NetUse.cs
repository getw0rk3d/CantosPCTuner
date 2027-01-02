using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    class NetUser
    {
        public string Name, Path, Company = "";
        public long Down, Up;
        public long Total { get { return Down + Up; } }
    }

    // Start-up apps → Running now → Internet use: which programs used the internet, and how much. Windows counts it anyway
    // (Settings → Network → Data usage); this asks for the same numbers. Nothing is captured, and it needs no administrator.
    static class NetUse
    {
        internal class Raw { public string Id = "", Name = ""; public long Down, Up; }

        const string WinNs = "Windows.Networking.Connectivity.", WinRt = ", Windows, ContentType=WindowsRuntime";
        static Type T(string name) { return Type.GetType(WinNs + name + WinRt, true); }
        static object Get(object o, Type t, string name) { return t.GetProperty(name).GetValue(o, null); }

        // Windows' own count for the connections of this PC (cable, Wi-Fi, mobile). A VPN's traffic goes through one of
        // those as well, so its own connection is left out: it would count twice.
        internal static List<Raw> Read(TimeSpan back)
        {
            Type info = T("NetworkInformation"), profile = T("ConnectionProfile"), use = T("AttributedNetworkUsage"), states = T("NetworkUsageStates"), adapter = T("NetworkAdapter");
            var ext = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089").GetType("System.WindowsRuntimeSystemExtensions", true);
            var asTask = ext.GetMethods().First(m => m.Name == "AsTask" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1")
                            .MakeGenericMethod(typeof(IReadOnlyList<>).MakeGenericType(use));
            object any = Activator.CreateInstance(states);
            var now = DateTimeOffset.Now;
            var sum = new Dictionary<string, Raw>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in (IEnumerable)info.GetMethod("GetConnectionProfiles").Invoke(null, null))
            {
                object a = Get(p, profile, "NetworkAdapter");
                if (a == null) continue;
                uint kind = (uint)Get(a, adapter, "IanaInterfaceType");
                if (kind != 6 && kind != 71 && kind != 243 && kind != 244) continue;
                var t = (Task)asTask.Invoke(null, new[] { profile.GetMethod("GetAttributedNetworkUsageAsync").Invoke(p, new[] { now - back, now, any }) });
                if (!t.Wait(20000)) throw new TimeoutException(L.T("Windows didn't answer in time."));
                foreach (var u in (IEnumerable)t.GetType().GetProperty("Result").GetValue(t, null))
                {
                    string id = (string)Get(u, use, "AttributionId") ?? "";
                    Raw r; if (!sum.TryGetValue(id, out r)) sum[id] = r = new Raw { Id = id, Name = (string)Get(u, use, "AttributionName") ?? "" };
                    r.Down += (long)(ulong)Get(u, use, "BytesReceived"); r.Up += (long)(ulong)Get(u, use, "BytesSent");
                }
            }
            return sum.Values.ToList();
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern int QueryDosDevice(string name, StringBuilder target, int max);

        // "\device\harddiskvolume4" → "C:"
        static Dictionary<string, string> Volumes()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var v in DriveInfo.GetDrives())
            {
                string letter = v.Name.TrimEnd('\\'); var sb = new StringBuilder(600);
                if (QueryDosDevice(letter, sb, sb.Capacity) > 0) d[sb.ToString()] = letter;
            }
            return d;
        }

        // A program's file: "\device\harddiskvolume4\program files\x\x.exe" → "C:\program files\x\x.exe". Null for the rest.
        internal static string FileOf(string id, Dictionary<string, string> volumes)
        {
            var m = Regex.Match(id, @"^(\\device\\[^\\]+)(\\.+)$", RegexOptions.IgnoreCase);
            string letter;
            return m.Success && volumes.TryGetValue(m.Groups[1].Value, out letter) ? letter + m.Groups[2].Value : null;
        }

        // A program without a name of its own: "fortniteclient-win64-shipping_eac_eos" → "Fortnite".
        internal static string Plain(string exe)
        {
            string s = Regex.Replace(exe, @"[-_](win(64|32|gdk)|eac|be|x64|x86).*$", "", RegexOptions.IgnoreCase);
            if (s != exe) s = Regex.Replace(s, @"(?<=.{4})client$", "", RegexOptions.IgnoreCase);
            return s.Length == 0 ? exe : s == s.ToLowerInvariant() ? char.ToUpper(s[0]) + s.Substring(1) : s;
        }

        static readonly string[] Common = { "setup", "install", "installer", "uninstall", "update", "updater", "launcher", "helper", "service", "app", "main", "client", "game" };

        // Turns Windows' entries into programs with a name people know, the biggest first. Two copies of the same program
        // (an update puts it in a new folder) count as one. about: a file's own name and company; app: a Store app's name.
        internal static List<NetUser> Programs(IEnumerable<Raw> raw, Dictionary<string, string> volumes, Func<string, string[]> about, Func<string, string> app)
        {
            var by = new Dictionary<string, NetUser>(StringComparer.CurrentCultureIgnoreCase);
            // An old version's file is gone after an update, and its name with it: it goes by the name of today's file.
            var named = raw.Select(r => FileOf(r.Id, volumes)).Where(f => f != null).Select(f => new { Exe = Path.GetFileNameWithoutExtension(f), A = about(f) }).Where(x => x.A[0].Length > 0 && !Common.Contains(x.Exe.ToLowerInvariant()))
                           .GroupBy(x => x.Exe, StringComparer.OrdinalIgnoreCase).Where(g => g.Select(x => x.A[0] + "|" + x.A[1]).Distinct(StringComparer.CurrentCultureIgnoreCase).Count() == 1)
                           .ToDictionary(g => g.Key, g => g.First().A, StringComparer.OrdinalIgnoreCase);
            foreach (var r in raw.OrderByDescending(x => x.Down + x.Up))
            {
                if (r.Down + r.Up < 1024) continue;
                string file = FileOf(r.Id, volumes), name, company = "";
                if (file != null || r.Id.StartsWith(@"\device\", StringComparison.OrdinalIgnoreCase))
                {
                    var a = file == null ? new[] { "", "" } : about(file);
                    string exe = Path.GetFileNameWithoutExtension(file ?? r.Id); string[] today;
                    if (a[0].Length == 0 && named.TryGetValue(exe, out today)) a = today;
                    // Windows runs its services in one program: say so, instead of "Host Process for Windows Services".
                    name = exe.Equals("svchost", StringComparison.OrdinalIgnoreCase) ? L.T("Windows services (updates and more)") : a[0].Length > 0 ? a[0] : Plain(exe);
                    company = a[1];
                }
                else if (Regex.IsMatch(r.Id, @"_[a-z0-9]{13}$", RegexOptions.IgnoreCase)) { name = app(r.Id); }
                else if (r.Id.Length == 0 || r.Id.StartsWith("System", StringComparison.OrdinalIgnoreCase)) name = L.T("Windows itself");
                else name = r.Name.Length > 0 ? r.Name : r.Id;
                NetUser u; string key = name + "|" + company;
                if (!by.TryGetValue(key, out u)) by[key] = u = new NetUser { Name = name, Path = file, Company = company };
                u.Down += r.Down; u.Up += r.Up;
            }
            return by.Values.OrderByDescending(x => x.Total).ToList();
        }

        static readonly Dictionary<string, string[]> seen = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        static string[] About(string file)
        {
            string[] a;
            lock (seen) if (seen.TryGetValue(file, out a)) return a;
            a = new[] { "", "" };
            try { var v = FileVersionInfo.GetVersionInfo(file); a = new[] { (v.FileDescription ?? "").Trim(), (v.CompanyName ?? "").Trim() }; } catch { }   // uninstalled since
            if (a[0].Length == 0 || a[0].Length > 60) a[0] = "";
            lock (seen) seen[file] = a;
            return a;
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string source, StringBuilder text, int max, IntPtr none);

        // "Microsoft.WindowsStore_8wekyb3d8bbwe" → "Microsoft Store": the name Windows shows, else one made from the id.
        static string AppName(string family)
        {
            string[] a;
            lock (seen) if (seen.TryGetValue(family, out a)) return a[0];
            string name = family.Substring(0, family.LastIndexOf('_')), nice = "";
            try
            {
                using (var root = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(@"Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"))
                    if (root != null)
                        foreach (var full in root.GetSubKeyNames().Where(k => k.StartsWith(name + "_", StringComparison.OrdinalIgnoreCase)))
                            using (var k = root.OpenSubKey(full))
                            {
                                string d = Util.RegStr(k, "DisplayName") ?? "";
                                if (d.StartsWith("@")) { var sb = new StringBuilder(300); d = SHLoadIndirectString(d, sb, sb.Capacity, IntPtr.Zero) == 0 ? sb.ToString() : ""; }
                                if (d.Length > 0 && !d.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)) { nice = d; break; }
                            }
            }
            catch { }
            if (nice.Length == 0) nice = SetupKit.Pretty(name, false);
            lock (seen) seen[family] = new[] { nice, "" };
            return nice;
        }

        internal static List<NetUser> Named(List<Raw> raw) { return Programs(raw, Volumes(), About, AppName); }
        public static List<NetUser> For(TimeSpan back) { return Programs(Read(back), Volumes(), About, AppName); }

        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();

        // Windows' count per program can be far too low for downloads (with some network cards half is missing), while uploads
        // are right. The card's own counter since the last start shows whether that's so on this PC.
        internal static string Gap(List<Raw> sinceStart, long card)
        {
            long list = sinceStart.Sum(x => x.Down);
            if (card < 1L << 30 || list <= 0 || card < list * 1.25) return null;
            return L.F("On this PC Windows counts downloads too low: since the last start it counted {0}, and the network card {1}. The order in the list is still about right, but real downloads are about {2} times as big.",
                       Util.Size(list), Util.Size(card), ((double)card / list).ToString("0.#", L.Culture));
        }

        internal static string Gap()
        {
            long card = 0;
            foreach (var n in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                try
                {
                    var k = n.NetworkInterfaceType;
                    if (k != System.Net.NetworkInformation.NetworkInterfaceType.Ethernet && k != System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211) continue;
                    if (n.GetIPProperties().GatewayAddresses.Count > 0) card += n.GetIPStatistics().BytesReceived;
                }
                catch { }
            return card < 1L << 30 ? null : Gap(Read(TimeSpan.FromMilliseconds(GetTickCount64())), card);
        }

        // "1.2 GB down, 80 MB up. Most: Google Chrome (62%)."
        internal static string Sum(List<NetUser> l)
        {
            long down = l.Sum(x => x.Down), up = l.Sum(x => x.Up);
            if (down + up == 0) return L.T("Nothing used the internet in that time.");
            return L.F("{0} downloaded, {1} uploaded. The most: {2} ({3}%).", Util.Size(down), Util.Size(up), l[0].Name, Share(l[0], down + up));
        }

        internal static string Share(NetUser u, long all) { double p = all == 0 ? 0 : 100.0 * u.Total / all; return p > 0 && p < 1 ? "<1" : Math.Round(p).ToString("0"); }
    }

    class NetUseDialog : Form
    {
        internal static readonly int[] Spans = { 5, 60, 1440, 10080, 43200 };   // minutes

        readonly DataGridView grid;
        readonly Label verdict, note;
        readonly ComboBox span;
        readonly Button again, block;
        readonly List<NetUser> given;
        readonly Timer tick = new Timer { Interval = 30000 };
        bool reading, more;

        public static void Open(IWin32Window owner) { using (var d = new NetUseDialog(null)) d.ShowDialog(owner); }

        internal NetUseDialog(List<NetUser> sample)   // sample: the picture test's made-up programs
        {
            given = sample;
            Text = L.T("Internet use"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Ui.S(860), Ui.S(560)); MinimumSize = new Size(Ui.S(660), Ui.S(400));
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Bg, Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), 0) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.Controls.Add(new Label { UseMnemonic = false, Text = L.T("Which programs used the internet, as Windows counts it: the same numbers as in Settings, Network, Data usage. They are updated about once a minute, and what goes to a TV, printer or other PC at home counts too."),
                                       ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(0, Ui.S(4), 0, Ui.S(8)) }, 0, 0);
            verdict = new Label { UseMnemonic = false, Font = Theme.Bold, AutoSize = true, Margin = new Padding(0, 0, 0, Ui.S(10)) };
            t.Controls.Add(verdict, 0, 1);
            grid = Ui.Grid();
            Ui.Col(grid, "Program", 40); Ui.Col(grid, "Company", 24);
            foreach (var c in new[] { Ui.Col(grid, "Downloaded", 13), Ui.Col(grid, "Uploaded", 13), Ui.Col(grid, "Share", 10) })
            {
                c.DefaultCellStyle.Alignment = c.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
                c.MinimumWidth = Ui.S(104);   // the whole heading, in both languages
            }
            grid.Columns[4].SortMode = DataGridViewColumnSortMode.NotSortable;
            Lookup.Attach(grid, r => { var u = r.Tag as NetUser; return u == null ? null : new Lookup.Item { Name = u.Name, Path = u.Path, Hint = L.T("program") }; });
            note = new Label { UseMnemonic = false, ForeColor = Theme.Warn, AutoSize = true, Margin = new Padding(0, 0, 0, Ui.S(10)), Visible = false };
            t.Controls.Add(note, 0, 2);
            t.Controls.Add(grid, 0, 3);
            for (int i = 0; i < 3; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Resize += (s, e) => { foreach (Control c in t.Controls) if (c is Label) c.MaximumSize = new Size(Math.Max(100, t.ClientSize.Width - t.Padding.Horizontal), 0); };
            Controls.Add(t);
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), 0) };
            var close = Ui.Btn("Close", (s, e) => Close());
            again = Ui.Btn("Refresh", async (s, e) => await Reload());
            span = Ui.Combo(170);
            span.AccessibleName = L.T("How far back");
            span.Items.AddRange(new object[] { L.T("Last 5 minutes"), L.T("Last hour"), L.T("Last 24 hours"), L.T("Last 7 days"), L.T("Last 30 days") });
            span.SelectedIndex = 1;
            span.SelectedIndexChanged += async (s, e) => await Reload();
            block = Ui.Btn("Block it…", (s, e) => { var u = Ui.One<NetUser>(grid); if (u != null && u.Path != null) NetBlockDialog.Open(this, u.Path, u.Name); }); block.Enabled = false; grid.SelectionChanged += (s, e) => { var u = Ui.One<NetUser>(grid); block.Enabled = u != null && u.Path != null && File.Exists(u.Path); };
            bar.Controls.Add(close); bar.Controls.Add(block); bar.Controls.Add(again); bar.Controls.Add(span);
            Controls.Add(bar);
            CancelButton = close;
            tick.Tick += async (s, e) => { if (span.SelectedIndex == 0) await Reload(); };   // the last 5 minutes follow by themselves
            FormClosed += (s, e) => tick.Dispose();
            Load += async (s, e) => { if (given == null) tick.Start(); await Reload(); if (given == null) await Compare(); };
        }

        // Once per window: does Windows' count match the network card's?
        async Task Compare()
        {
            string gap = await Task.Run(() => { try { return NetUse.Gap(); } catch (Exception ex) { Util.Log("Internet use: " + ex.GetBaseException().Message); return null; } });
            if (gap != null && !IsDisposed) Remark(gap);
        }
        internal void Remark(string text) { note.Text = text; note.Visible = true; }

        internal string Says { get { return verdict.Text; } }
        internal DataGridView List { get { return grid; } }
        internal ComboBox Span { get { return span; } }

        internal async Task Reload()
        {
            if (reading) { more = true; return; }   // another period was picked meanwhile: once more after this one
            reading = true; again.Enabled = false;
            if (grid.Rows.Count == 0) { verdict.Text = L.T("Asking Windows…"); verdict.ForeColor = Theme.Text; }
            List<NetUser> l = null; string err = null;
            do
            {
                more = false; int minutes = Spans[span.SelectedIndex];
                if (given != null) l = given;
                else await Task.Run(() => { try { l = NetUse.For(TimeSpan.FromMinutes(minutes)); err = null; } catch (Exception ex) { l = null; err = ex.GetBaseException().Message; } });
                if (IsDisposed) return;
            } while (more);
            reading = false; again.Enabled = true;
            if (l == null)
            {
                Util.Log("Internet use: " + err);
                grid.Rows.Clear(); verdict.Text = L.T("Windows didn't tell which programs used the internet on this PC."); verdict.ForeColor = Theme.Warn; return;
            }
            // Keep the order the person chose, the row they're on and where they had scrolled to.
            var sort = grid.SortedColumn; var order = grid.SortOrder; int first = grid.FirstDisplayedScrollingRowIndex;
            string on = grid.SelectedRows.Count > 0 && grid.SelectedRows[0].Tag is NetUser ? ((NetUser)grid.SelectedRows[0].Tag).Name : null;
            long all = l.Sum(x => x.Total);
            grid.Rows.Clear();
            foreach (var u in l) { int i = grid.Rows.Add(u.Name, u.Company, new Sz(u.Down), new Sz(u.Up), NetUse.Share(u, all) + " %"); grid.Rows[i].Tag = u; }
            if (sort != null && order != SortOrder.None && sort.Index != 4) grid.Sort(sort, order == SortOrder.Descending ? System.ComponentModel.ListSortDirection.Descending : System.ComponentModel.ListSortDirection.Ascending);
            grid.ClearSelection();
            foreach (DataGridViewRow r in grid.Rows) if (on != null && ((NetUser)r.Tag).Name == on) { r.Selected = true; break; }
            if (first > 0 && first < grid.Rows.Count) grid.FirstDisplayedScrollingRowIndex = first;
            Ui.Empty(grid, "Nothing used the internet in that time.");
            verdict.Text = NetUse.Sum(l); verdict.ForeColor = Theme.Text;
        }
    }
}
