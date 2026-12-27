using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // The newest driver NVIDIA offers for one of its cards.
    class NvidiaDriver { public string Version, Page, File, Size; public DateTime? Date; }

    // Asks NVIDIA's own server which driver is the newest for a card, the same question its download page asks. It gets the
    // card's number in NVIDIA's list and the Windows version, nothing about this PC.
    static class NvidiaNews
    {
        internal static Func<string, string> Fetch = u => PartList.Download(u, 1024 * 1024);   // the self-test puts a stand-in here
        const string Cards = "https://www.nvidia.com/Download/API/lookupValueSearch.aspx?TypeID=3";
        internal static string Question(string id, bool eleven) { return "https://gfwsl.geforce.com/services_toolkit/services/com/nvidia/services/AjaxDriverService.php?func=DriverManualLookup&pfid=" + id + "&osID=" + (eleven ? "135" : "57") + "&languageCode=1033&isWHQL=1&dch=1&sort1=0&numberOfResults=1"; }

        // "NVIDIA GeForce RTX 4070 SUPER" → its number in NVIDIA's list. Null when the name isn't there exactly.
        internal static string Id(string list, string card)
        {
            string name = Regex.Replace(ThisPc.Clean(card), @"^NVIDIA\s+|\s+\d+\s*GB$", "", RegexOptions.IgnoreCase);
            foreach (Match m in Regex.Matches(list ?? "", @"<Name>([^<]*)</Name>\s*<Value>(\d{1,6})</Value>"))
                if (Regex.Replace(m.Groups[1].Value.Trim(), @"^NVIDIA\s+", "", RegexOptions.IgnoreCase).Equals(name, StringComparison.OrdinalIgnoreCase)) return m.Groups[2].Value;
            return null;
        }

        // Only addresses on NVIDIA's own servers are kept.
        internal static NvidiaDriver Read(string json)
        {
            Func<string, string> get = k => { var m = Regex.Match(json ?? "", "\"" + k + "\"\\s*:\\s*\"([^\"]*)\""); return m.Success ? Uri.UnescapeDataString(m.Groups[1].Value.Replace("\\/", "/")) : ""; };
            Func<string, string> own = u => { Uri x; return Uri.TryCreate(u, UriKind.Absolute, out x) && x.Scheme == "https" && (x.Host == "nvidia.com" || x.Host.EndsWith(".nvidia.com", StringComparison.OrdinalIgnoreCase)) ? x.AbsoluteUri : null; };
            string v = get("Version"); if (!Regex.IsMatch(v, @"^\d{3}\.\d{2}$")) return null;
            DateTime d; bool dated = DateTime.TryParseExact(get("ReleaseDateTime"), "ddd MMM dd, yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out d);
            return new NvidiaDriver { Version = v, Date = dated ? d : (DateTime?)null, Page = own(get("DetailsURL")), File = own(get("DownloadURL")), Size = get("DownloadURLFileSize") };
        }

        public static NvidiaDriver For(string card)
        {
            try
            {
                string name = ThisPc.Clean(card), kept = Settings.Get("nvidiaCard", ""), id = kept.StartsWith(name + "|", StringComparison.Ordinal) ? kept.Substring(name.Length + 1) : null;
                if (id == null || !Regex.IsMatch(id, @"^\d{1,6}$")) { id = Id(Fetch(Cards), name); if (id == null) return null; Settings.Set("nvidiaCard", name + "|" + id); }
                return Read(Fetch(Question(id, Environment.OSVersion.Version.Build >= 22000)));
            }
            catch (Exception ex) { Util.Log("NVIDIA's newest driver: " + ex.Message); return null; }
        }
    }

    // One row of This PC → Drivers: a part, the driver it has, the newest one if its maker says so, and where to get it.
    class PartDriver
    {
        public string Part, Name, Have = "", Newest = "", Advice = "", Link, Word = "Open the download page", Paste;   // Paste: put on the clipboard, for a page that asks for the model
        public Sev Sev = Sev.Good;
        public string Device;                                                                                           // a missing driver: its name in the Drivers page
    }

    static class PartDrivers
    {
        // Pages where the maker of a whole PC or laptop finds the drivers for it.
        static readonly string[][] Makers =
        {
            new[] { @"\bdell\b|alienware", "https://www.dell.com/support/home" }, new[] { @"\bhp\b|hewlett", "https://support.hp.com/drivers" }, new[] { "lenovo", "https://pcsupport.lenovo.com" },
            new[] { "acer|gateway|packard bell", "https://www.acer.com/support" }, new[] { "asus", "https://www.asus.com/support/download-center/" }, new[] { "micro-star|\\bmsi\\b", "https://www.msi.com/support/download" },
            new[] { "microsoft", "https://support.microsoft.com/surface" }, new[] { "samsung", "https://www.samsung.com/us/support/downloads/" }, new[] { "razer", "https://mysupport.razer.com" },
            new[] { "gigabyte|aorus", "https://www.gigabyte.com/Support" }, new[] { "framework", "https://knowledgebase.frame.work" }, new[] { "\\blg\\b", "https://www.lg.com/us/support/software-firmware-drivers" }
        };

        // What a drive's maker offers for its health and its own software. Windows has the driver itself.
        static readonly string[][] DriveTools =
        {
            new[] { @"^samsung|^mz", "Samsung Magician", "https://semiconductor.samsung.com/consumer-storage/magician/" }, new[] { @"^wd|^western|sandisk", "Western Digital Dashboard", "https://support-en.wd.com/app/products/downloads/softwaredownloads" },
            new[] { @"^ct\d|crucial|micron", "Crucial Storage Executive", "https://www.crucial.com/support/storage-executive" }, new[] { "kingston|^skc|^snv|^sa400", "Kingston SSD Manager", "https://www.kingston.com/en/support/technical/ssdmanager" },
            new[] { "^st\\d|seagate|firecuda|barracuda", "Seagate SeaTools", "https://www.seagate.com/support/downloads/seatools/" }, new[] { "corsair", "Corsair SSD Toolbox", "https://www.corsair.com/us/en/s/downloads" }, new[] { "intel|solidigm|ssdpe", "Solidigm Storage Tool", "https://www.solidigm.com/support-page/drivers-downloads.html" }
        };

        internal static string MakerPage(string maker) { var m = Makers.FirstOrDefault(x => Regex.IsMatch(maker ?? "", x[0], RegexOptions.IgnoreCase)); return m == null ? null : m[1]; }
        internal static string[] DriveTool(string name) { return DriveTools.FirstOrDefault(x => Regex.IsMatch(ThisPc.Clean(name), x[0], RegexOptions.IgnoreCase)); }

        // "616.92" next to "621.47".
        internal static bool Newer(string newest, string have) { Version a, b; return Version.TryParse(newest ?? "", out a) && Version.TryParse((have ?? "").Split(' ')[0], out b) && a > b; }

        public static List<PartDriver> Build(PcFacts f, List<KeyComponent> keys, List<DeviceIssue> issues, Func<string, NvidiaDriver> news)
        {
            var l = new List<PartDriver>(); Func<DateTime?, string> day = d => d.HasValue && d.Value.Year >= 2006 ? " · " + d.Value.ToString("d", L.Culture) : "";
            // A device without a driver comes first: that's the one thing here that's really broken.
            foreach (var i in issues.Where(i => i.Missing).Take(8)) l.Add(new PartDriver { Part = "Without a driver", Name = i.Name, Have = L.T("none"), Advice = "Look in Windows Update first. If it isn't there, get it from the maker of the PC or the board", Sev = Sev.Bad, Device = i.Name, Link = "drivers", Word = "Find its driver" });
            bool brand = f != null && ThisPc.Brand(f) != null; string all = brand ? MakerPage(f.Maker) : null;
            if (all != null) l.Add(new PartDriver { Part = f.Portable ? "Laptop" : "Computer", Name = ThisPc.Brand(f), Advice = f.Portable ? "Start here: on a laptop, the maker's own drivers fit best. The model is copied, so you can paste it on the page" : "The maker's page has every driver for this PC. The model is copied, so you can paste it there", Link = all, Paste = ThisPc.Clean(f.Model), Sev = Sev.Info });
            foreach (var k in keys)
            {
                var d = new PartDriver { Part = k.Kind, Name = ThisPc.Clean(k.Name), Have = (k.Version ?? "") + day(k.Date), Advice = k.Advice ?? "", Link = k.Link, Sev = k.Sev };
                if (k.Kind == "Graphics card" && k.Name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string have = (k.Version ?? "").Split(' ')[0]; d.Have = have + day(k.Date); var n = news(k.Name);
                    if (n != null)
                    {
                        d.Newest = n.Version + day(n.Date);
                        if (Newer(n.Version, have)) { d.Sev = Sev.Info; d.Advice = L.F("Version {0} is out. Close your games, then run the file you download ({1})", n.Version, n.Size.Length > 0 ? n.Size : "≈ 1 GB"); d.Link = n.File ?? n.Page ?? d.Link; d.Word = n.File != null ? "Download it from NVIDIA" : d.Word; }
                        else { d.Sev = Sev.Good; d.Advice = "You have the newest one"; d.Link = n.Page ?? d.Link; }
                    }
                }
                else if (k.Kind == "Motherboard + BIOS" && k.Link != null && !k.Link.Contains("bing.com") && !k.Link.EndsWith("/support", StringComparison.Ordinal)) d.Paste = Regex.Replace(k.Name, @"\s*\(MS-\w+\)", "").Trim();
                if (d.Sev == Sev.Good && d.Advice == "OK") d.Advice = "Fine as it is. A newer one only helps if something doesn't work";
                l.Add(d);
            }
            if (f != null) foreach (var dr in f.Drives.GroupBy(x => x.Name).Select(g => g.First()))
            {
                var t = DriveTool(dr.Name); if (t == null || dr.Bus == "USB") continue;
                l.Add(new PartDriver { Part = "Drive", Name = ThisPc.Clean(dr.Name), Have = L.T("comes with Windows"), Advice = L.F("Needs no driver. {0}, its maker's free program, looks for newer firmware", t[1]), Link = t[2], Word = "Open the maker's page" });
            }
            return l;
        }
    }

    // This PC → Drivers: every part with its driver and where the newest one is.
    class PartDriversTab : Panel
    {
        readonly ThisPcPage page; readonly DataGridView grid; readonly Label says; readonly Button get; List<PartDriver> rows = new List<PartDriver>();
        public bool Loaded { get; private set; }
        internal List<PartDriver> Rows { get { return rows; } }
        internal DataGridView List { get { return grid; } }
        internal string Answer { get { return says.Text; } }
        internal static Action<string> Go = u => UpgradeTab.Browser(u);   // the self-test puts a stand-in here

        // The part of the pages that ask Windows and NVIDIA; the self-test and the pictures use made-up ones.
        internal static Func<List<KeyComponent>> Keys = () => Drivers.KeyComponents(Drivers.InstalledDrivers());
        internal static Func<List<DeviceIssue>> Issues = () => Drivers.ProblemDevices();

        public PartDriversTab(ThisPcPage page, FlowLayoutPanel bar)
        {
            this.page = page; BackColor = Theme.Bg;
            get = Ui.Btn("Get the driver", (s, e) => Get(Now), true); bar.Controls.Add(get); bar.Controls.SetChildIndex(get, 0);
            bar.Controls.Add(Ui.Btn("Drivers from Windows Update", (s, e) => { if (page.Main != null) page.Main.Go("drivers:2"); }));
            bar.Controls.Add(Ui.Btn("All drivers", (s, e) => { if (page.Main != null) page.Main.Go("drivers:1"); }));
            grid = Ui.Grid(); grid.MultiSelect = false; grid.AccessibleName = L.T("Drivers for the parts of this PC");
            Ui.Tr(Ui.Col(grid, "Part", 18)).DefaultCellStyle.ForeColor = Theme.Muted; Ui.Col(grid, "Name", 25); Ui.Col(grid, "Installed driver", 18); Ui.Col(grid, "Newest", 14); Ui.Tr(Ui.Col(grid, "What to do", 34)); Ui.Tr(Ui.Col(grid, "Download", 19));
            Ui.Wrap(grid, 0, 1, 2, 3, 4, 5);
            foreach (DataGridViewColumn c in grid.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.CellClick += (s, e) => { if (e.RowIndex >= 0 && e.ColumnIndex == 5) Get(grid.Rows[e.RowIndex].Tag as PartDriver); };
            grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0 && e.ColumnIndex != 5) Get(grid.Rows[e.RowIndex].Tag as PartDriver); };
            grid.CellMouseEnter += (s, e) => grid.Cursor = e.RowIndex >= 0 && e.ColumnIndex == 5 ? Cursors.Hand : Cursors.Default;
            grid.SelectionChanged += (s, e) => get.Enabled = Now != null && Now.Link != null;
            says = Ui.Lbl("", Theme.Bold, Theme.Text); says.Dock = DockStyle.Top; says.Padding = new Padding(0, 0, 0, Ui.S(8)); says.AutoSize = true;
            Ui.Layout(this, grid, bar, says, Ui.Hint("The links go to the maker's own page, never to a driver site. Memory, the power supply, the cooler and the case need no driver."));
            Lookup.Attach(grid, 1, -1, null);   // after the layout: the table says it all, so there's no side panel
        }

        PartDriver Now { get { return grid.SelectedRows.Count > 0 ? grid.SelectedRows[0].Tag as PartDriver : null; } }

        internal void Get(PartDriver d)
        {
            if (d == null || d.Link == null) return;
            if (d.Link == "drivers") { if (page.Main != null) page.Main.Go("drivers:0", d.Device); return; }
            if (d.Paste != null) Lookup.Copy(d.Paste);
            Go(d.Link); page.SetStatus(d.Paste != null ? L.F("The page is open in your browser. “{0}” is copied: paste it into the search box there.", d.Paste) : L.T("The page is open in your browser."));
        }

        internal void Pick(string part) { foreach (DataGridViewRow r in grid.Rows) if (((PartDriver)r.Tag).Part == part || part == "Computer" && ((PartDriver)r.Tag).Part == "Laptop") { grid.ClearSelection(); r.Selected = true; grid.CurrentCell = r.Cells[1]; return; } }

        public async Task Check(Func<PcFacts> read)
        {
            Ui.Empty(grid, null); bool ask = Settings.CheckUpdates;
            var l = await Task.Run(() => PartDrivers.Build(read(), Keys(), Issues(), n => ask ? NvidiaNews.For(n) : null));
            if (!IsDisposed) Show(l);
        }

        internal void Show(List<PartDriver> l)
        {
            rows = l; Loaded = true; grid.Rows.Clear();
            foreach (var d in l)
            {
                var r = grid.Rows[grid.Rows.Add(d.Part, d.Name, d.Have, d.Newest, d.Advice, d.Link == null ? "" : d.Word)]; r.Tag = d;
                r.Cells[4].Style.ForeColor = d.Sev == Sev.Good ? Theme.Muted : Theme.For(d.Sev); r.Cells[5].Style.ForeColor = Theme.Accent; r.Cells[3].Style.ForeColor = d.Newest.Length > 0 && d.Sev == Sev.Good ? Theme.Good : Theme.Text;
            }
            if (grid.Rows.Count > 0) { grid.ClearSelection(); grid.Rows[0].Selected = true; }
            Ui.Empty(grid, "Windows didn't answer. Press Check again.", false); get.Enabled = Now != null && Now.Link != null;
            int missing = l.Count(d => d.Sev == Sev.Bad), newer = l.Count(d => d.Newest.Length > 0 && d.Sev == Sev.Info), old = l.Count(d => d.Sev == Sev.Warn || d.Sev == Sev.Info && d.Newest.Length == 0 && d.Part != "Laptop" && d.Part != "Computer");
            var t = new List<string>(); if (missing > 0) t.Add(L.F("{0} without a driver.", Util.Plural(missing, "device", "devices"))); if (newer > 0) t.Add(L.T("A newer graphics driver is out.")); if (old > 0) t.Add(L.F("{0} with an older driver: look at the maker's page now and then.", Util.Plural(old, "part", "parts")));
            says.Text = l.Count == 0 ? "" : t.Count == 0 ? L.T("Your drivers look fine. Nothing has to be downloaded.") : string.Join(" ", t); says.ForeColor = missing > 0 ? Theme.Bad : t.Count > 0 ? Theme.Text : Theme.Good;
            page.SetStatus("");
        }

        public string AsText() { return rows.Count == 0 ? null : string.Join(Environment.NewLine, rows.Select(d => L.T(d.Part) + ": " + d.Name + " | " + d.Have + (d.Newest.Length > 0 ? " | " + L.T("Newest") + ": " + d.Newest : "") + " | " + L.T(d.Advice))); }
    }
}
