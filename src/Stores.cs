using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PCTuner
{
    // "Where to buy": opens the search of a shop for one exact part. Which shops, goes by the country set in Windows, and can be
    // changed in the menu. The addresses hold nothing but the part's name: no code that pays anybody for the click.
    static class Stores
    {
        internal class Store { public string Name, Url; public bool Dash; }   // Url: the words are added to the end. Dash: with dashes between them

        static Store S(string name, string url, bool dash = false) { return new Store { Name = name, Url = url, Dash = dash }; }
        static readonly Store google = S("Google Shopping", "https://www.google.com/search?udm=28&q=");
        static Store Ebay(string end) { return S("eBay", "https://www.ebay." + end + "/sch/i.html?_nkw="); }
        static Store Amazon(string end) { return S("Amazon", "https://www.amazon." + end + "/s?k="); }
        static Store Libre(string end) { return S("Mercado Libre", "https://listado.mercadolibre." + end + "/", true); }

        // Country → shops, the big ones for PC parts first.
        static readonly Dictionary<string, Store[]> lands = new Dictionary<string, Store[]>
        {
            { "US", new[] { Amazon("com"), S("Newegg", "https://www.newegg.com/p/pl?d="), S("Best Buy", "https://www.bestbuy.com/site/searchpage.jsp?st="), S("Micro Center", "https://www.microcenter.com/search/search_results.aspx?Ntt="), S("B&H", "https://www.bhphotovideo.com/c/search?q="), S("Walmart", "https://www.walmart.com/search?q="), Ebay("com") } },
            { "CA", new[] { Amazon("ca"), S("Newegg", "https://www.newegg.ca/p/pl?d="), S("Best Buy", "https://www.bestbuy.ca/en-ca/search?search="), S("Canada Computers", "https://www.canadacomputers.com/en/search?s="), S("Memory Express", "https://www.memoryexpress.com/Search/Products?Search="), Ebay("ca") } },
            { "MX", new[] { Amazon("com.mx"), Libre("com.mx"), S("Cyberpuerta", "https://www.cyberpuerta.mx/index.php?cl=search&searchparam=") } },
            { "ES", new[] { S("PcComponentes", "https://www.pccomponentes.com/search/?query="), Amazon("es"), S("idealo", "https://www.idealo.es/resultados.html?q="), Ebay("es") } },
            { "GB", new[] { Amazon("co.uk"), S("Scan", "https://www.scan.co.uk/search?q="), S("Overclockers UK", "https://www.overclockers.co.uk/search?query="), S("Currys", "https://www.currys.co.uk/search?q="), S("idealo", "https://www.idealo.co.uk/mscat.html?q="), Ebay("co.uk") } },
            { "DE", new[] { S("Geizhals", "https://geizhals.de/?fs="), S("idealo", "https://www.idealo.de/preisvergleich/MainSearchProductCategory.html?q="), Amazon("de"), S("Alternate", "https://www.alternate.de/listing.xhtml?q="), Ebay("de") } },
            { "FR", new[] { S("LDLC", "https://www.ldlc.com/recherche/"), Amazon("fr"), S("idealo", "https://www.idealo.fr/prechcat.html?q="), Ebay("fr") } }, { "IT", new[] { Amazon("it"), S("idealo", "https://www.idealo.it/risultati.html?q="), Ebay("it") } },
            { "AR", new[] { Libre("com.ar") } }, { "CO", new[] { Libre("com.co") } }, { "CL", new[] { Libre("cl") } }, { "PE", new[] { Libre("com.pe") } }, { "", new[] { Amazon("com"), Ebay("com") } },
        };
        internal static IEnumerable<string> Lands { get { return lands.Keys.Where(k => k.Length > 0); } }
        internal static string NameOf(string land) { return land.Length == 0 ? L.T("Other countries") : L.T(land == "US" ? "United States" : land == "CA" ? "Canada" : land == "MX" ? "Mexico" : land == "ES" ? "Spain" : land == "GB" ? "United Kingdom" : land == "DE" ? "Germany" : land == "FR" ? "France" : land == "IT" ? "Italy" : land == "AR" ? "Argentina" : land == "CO" ? "Colombia" : land == "CL" ? "Chile" : "Peru"); }

        internal static Func<string> Here = () => L.Land;
        internal static string Land { get { string s = Settings.Get("shopLand") ?? Here(); return s != null && lands.ContainsKey(s) ? s : ""; } set { Settings.Set("shopLand", value); } }
        internal static List<Store> Of(string land) { Store[] l; return (lands.TryGetValue(land ?? "", out l) ? l : lands[""]).Concat(new[] { google }).ToList(); }

        internal static string Url(Store s, string words)
        {
            string w = Regex.Replace(words ?? "", @"\s+", " ").Trim(); if (w.Length > 120) w = w.Substring(0, 120); if (s.Dash) return s.Url + Uri.EscapeDataString(Regex.Replace(w.ToLowerInvariant(), @"[^\p{L}\p{N}.]+", "-").Trim('-')); return s.Url + Uri.EscapeDataString(w);
        }

        internal static Action<string> Go = UpgradeTab.Browser;   // the self-test puts a stand-in here
        internal static ContextMenuStrip Menu(string words)
        {
            var m = Lookup.NewMenu(); string land = Land; foreach (var s in Of(land)) { var shop = s; Lookup.Add(m, shop.Name, () => Go(Url(shop, words)), false); } m.Items.Add(new ToolStripSeparator()); Lookup.Add(m, L.T("Search the web"), () => Go(Lookup.Url(words)), false);
            var other = new ToolStripMenuItem(L.F("Shops in: {0}", NameOf(land))); foreach (var k in lands.Keys) { string to = k; var i = new ToolStripMenuItem(NameOf(k)) { Checked = k == land }; i.Click += (o, e) => { Land = to; }; other.DropDownItems.Add(i); } var d = other.DropDown as ToolStripDropDownMenu; if (d != null) { d.Renderer = m.Renderer; d.BackColor = m.BackColor; d.ForeColor = m.ForeColor; foreach (ToolStripItem i in d.Items) i.ForeColor = m.ForeColor; } m.Items.Add(other); return m;
        }

        // The button beside "Search online". words: the exact part, in the words a shop knows.
        internal static Button Button(string words, string what, int most, string label = null)
        {
            Button b = null; b = UpgradePane.Small((label ?? L.T("Where to buy")) + " ▾", what, () => { var m = Menu(words); m.Closed += (s, e) => { if (Lookup.Shown == m) Lookup.Shown = null; if (b.IsHandleCreated) b.BeginInvoke(new Action(m.Dispose)); }; Lookup.Shown = m; m.Show(b, new System.Drawing.Point(0, b.Height)); }, most);
            b.AccessibleName = L.T("Where to buy") + ": " + what; b.Tag = "shops"; Ui.TipOn(b, L.F("Opens a shop's own search for “{0}”. Cantos PC Tuner gets nothing for it.", words)); return b;
        }
    }
}
