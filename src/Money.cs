using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PCTuner
{
    // Prices are looked up in US shops, in dollars. Somebody in another country can see them in their own money too: the rate comes
    // from open.er-api.com, once a day at most, and only when a currency was picked. Nothing about the PC is sent.
    static class Money
    {
        internal const string Site = "https://www.exchangerate-api.com", Url = "https://open.er-api.com/v6/latest/USD";
        internal static Func<string> Fetch = () => PartList.Download(Url, 256 * 1024);   // the self-test puts a stand-in here
        // The money of the places where this program is used most, and the large ones.
        internal static readonly string[][] All =
        {
            new[] { "ARS", "Argentine pesos" }, new[] { "AUD", "Australian dollars" }, new[] { "BOB", "Bolivian bolivianos" }, new[] { "BRL", "Brazilian reais" }, new[] { "GBP", "British pounds" }, new[] { "CAD", "Canadian dollars" }, new[] { "CLP", "Chilean pesos" },
            new[] { "COP", "Colombian pesos" }, new[] { "CRC", "Costa Rican colones" }, new[] { "DOP", "Dominican pesos" }, new[] { "EUR", "Euros" }, new[] { "GTQ", "Guatemalan quetzales" }, new[] { "HNL", "Honduran lempiras" }, new[] { "INR", "Indian rupees" }, new[] { "JPY", "Japanese yen" },
            new[] { "MXN", "Mexican pesos" }, new[] { "NIO", "Nicaraguan córdobas" }, new[] { "PYG", "Paraguayan guaraníes" }, new[] { "PEN", "Peruvian soles" }, new[] { "PLN", "Polish zloty" }, new[] { "SEK", "Swedish kronor" }, new[] { "CHF", "Swiss francs" }, new[] { "TRY", "Turkish lira" }, new[] { "UYU", "Uruguayan pesos" }, new[] { "VES", "Venezuelan bolívares" }
        };

        static string code; static double rate; static DateTime day; static bool read;
        static void Read()
        {
            if (read) return; read = true; code = null; rate = 0; var p = (Settings.Get("currency") ?? "").Split('|'); double r; DateTime d;
            if (p.Length == 3 && All.Any(x => x[0] == p[0]) && double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out r) && r > 0 && r < 1e7 && DateTime.TryParseExact(p[2], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) { code = p[0]; rate = r; day = d; }
        }
        internal static void Forget() { read = false; }
        public static string Code { get { Read(); return code; } }
        public static double Rate { get { Read(); return rate; } }
        public static DateTime Day { get { Read(); return day; } }

        // What one dollar is in that money, from the answer of the rate service. 0: not in it.
        internal static double RateIn(string json, string c)
        {
            if (json == null || !Regex.IsMatch(json, "\"result\"\\s*:\\s*\"success\"") || !Regex.IsMatch(json, "\"base_code\"\\s*:\\s*\"USD\"")) return 0;
            var m = Regex.Match(json, "\"" + c + "\"\\s*:\\s*([0-9.]+(?:[eE][+-]?\\d+)?)"); double r; return m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out r) && r > 0 && r < 1e7 ? r : 0;
        }

        // Picks a currency (null: dollars only). False: its rate couldn't be read.
        public static bool Use(string c)
        {
            if (c == null) { Settings.Set("currency", null); Forget(); return true; }
            try { double r = RateIn(Fetch(), c); if (r <= 0) return false; Settings.Set("currency", c + "|" + r.ToString("R", CultureInfo.InvariantCulture) + "|" + DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)); Forget(); return true; }
            catch (Exception ex) { Util.Log("Currency: no rate: " + ex.Message); return false; }
        }

        // With a currency picked, and a rate that's older than a day.
        public static void Freshen() { if (Code != null && (DateTime.Today - Day).TotalDays >= 1) Use(Code); }

        static double Neat(double v) { if (v <= 0) return 0; double p = Math.Pow(10, Math.Floor(Math.Log10(v)) - 1); return Math.Round(v / p * 2) / 2 * p; }   // two and a half digits: it's an "about"
        static string Say(double v) { return Neat(v).ToString("#,0", L.Culture); }

        // " ≈ 27,000–30,000 DOP", or nothing.
        public static string Also(int lo, int hi) { Read(); return code == null ? "" : " ≈ " + Say(lo * rate) + (hi > lo && Neat(hi * rate) > Neat(lo * rate) ? "–" + Say(hi * rate) : "") + " " + code; }
        public static string Name(string c) { var x = All.FirstOrDefault(q => q[0] == c); return x == null ? c : L.T(x[1]) + " (" + c + ")"; }
        internal static string Guess { get { try { string c = new RegionInfo(CultureInfo.CurrentCulture.Name).ISOCurrencySymbol; return All.Any(x => x[0] == c) ? c : null; } catch (ArgumentException) { return null; } } }
    }

    // "Prices in my money"
    class MoneyDialog : CardDialog
    {
        readonly ComboBox pick; readonly Label says; readonly List<string> codes;
        public static void Open(IWin32Window owner) { using (var d = new MoneyDialog()) d.ShowDialog(owner); }
        internal MoneyDialog() : base("Prices in my money", 560)
        {
            var top = Part("Which money do you use?", "The parts list has prices from US shops, in dollars. Pick a currency and they're shown in it too. In your country a part can cost more: tax, shipping and customs come on top.");
            codes = new string[] { null }.Concat(Money.All.OrderBy(x => L.T(x[1]), StringComparer.CurrentCultureIgnoreCase).Select(x => x[0])).ToList(); pick = Ui.Combo(320); pick.AccessibleName = L.T("Which money do you use?"); pick.MaxDropDownItems = 16; foreach (var c in codes) pick.Items.Add(c == null ? L.T("US dollars only") : Money.Name(c));
            pick.SelectedIndex = Math.Max(0, codes.IndexOf(Money.Code)); pick.Margin = new Padding(0, Ui.S(12), 0, 0); top.Controls.Add(pick); says = Says(top); says.Font = Theme.Base; Now(); pick.SelectedIndexChanged += async (s, e) => { string c = codes[pick.SelectedIndex]; pick.Enabled = false; Tell(says, Sev.Info, c == null ? "" : L.T("Looking up the rate…")); bool ok = await System.Threading.Tasks.Task.Run(() => Money.Use(c)); if (closing || IsDisposed) return; pick.Enabled = true; if (ok) Now(); else Tell(says, Sev.Warn, L.T("The rate couldn't be read. Is this PC on the internet? Prices stay as they were.")); };
            if (Money.Code == null && Money.Guess != null && Money.Guess != "USD") { string g = Money.Guess; Row(top, Ui.Btn("", (s, e) => pick.SelectedIndex = codes.IndexOf(g))); ((Button)top.Controls[top.Controls.Count - 1].Controls[0]).Text = L.F("Use {0}", Money.Name(g)); }
            var link = Ui.Btn("Rates by Exchange Rate API", (s, e) => UpgradeTab.Browser(Money.Site)); foot.Controls.Add(link); Ready();
        }
        internal string Answer { get { return says.Text; } }
        internal void Pick(string c) { pick.SelectedIndex = codes.IndexOf(c); }
        internal bool Asking { get { return !pick.Enabled; } }
        void Now() { Tell(says, Sev.Info, Money.Code == null ? "" : L.F("1 US dollar = {0} {1} ({2}). It's looked up again once a day.", Money.Rate.ToString(Money.Rate < 10 ? "0.###" : "#,0.#", L.Culture), Money.Code, Money.Day.ToString("d", L.Culture))); }
    }
}
