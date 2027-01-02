using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;
using System.Xml.Linq;

namespace PCTuner
{
    // "What empties my battery": Windows writes down, hour by hour, how much energy each program took while the PC ran on its
    // battery (powercfg /srumutil, only for administrators). Nothing is measured or changed here.
    class Eater { public string Name = "", Path; public double Front, Back, Share; public bool Screen; public double All { get { return Front + Back; } } }   // in mWh. Front: while its window was in use. Share: of everything, 0 to 1

    // What Windows' battery report says besides the battery's state.
    class BatteryPast
    {
        public class Mark { public DateTime When; public long Full, Design; }
        public TimeSpan Now, New; public readonly List<Mark> Marks = new List<Mark>();   // Now, New: how long a full charge lasts, and lasted when the battery was new, the way this PC is used

        internal static BatteryPast Parse(string xml)
        {
            var p = new BatteryPast(); XDocument d; try { d = XDocument.Parse(xml ?? ""); } catch (XmlException) { return p; }
            Func<XElement, string, XElement> child = (e, n) => e == null ? null : e.Elements().FirstOrDefault(x => x.Name.LocalName == n); var est = d.Descendants().FirstOrDefault(e => e.Name.LocalName == "RuntimeEstimates"); p.Now = Time(child(child(est, "FullChargeCapacity"), "ActiveRuntime")); p.New = Time(child(child(est, "DesignCapacity"), "ActiveRuntime"));
            foreach (var h in d.Descendants().Where(e => e.Name.LocalName == "HistoryEntry"))
            {
                DateTime w; long f, g; if (!DateTime.TryParse((string)h.Attribute("LocalEndDate") ?? "", CultureInfo.InvariantCulture, DateTimeStyles.None, out w) || !long.TryParse((string)h.Attribute("FullChargeCapacity") ?? "", out f) || !long.TryParse((string)h.Attribute("DesignCapacity") ?? "", out g) || f <= 0 || g <= 0) continue;
                if ("1" == (string)h.Attribute("BatteryChanged")) p.Marks.Clear(); p.Marks.Add(new Mark { When = w, Full = f, Design = g });   // a new battery: what was before doesn't count
            }
            return p;
        }
        static TimeSpan Time(XElement e) { try { return e == null ? TimeSpan.Zero : XmlConvert.ToTimeSpan(e.Value.Trim()); } catch (FormatException) { return TimeSpan.Zero; } }

        // How many percent of its original charge it loses in a year. 0: too short a time to say, or nothing lost.
        internal double Yearly()
        {
            if (Marks.Count < 8) return 0; double days = (Marks.Last().When - Marks[0].When).TotalDays; if (days < 90) return 0; int n = Math.Max(2, Marks.Count / 5); Func<IEnumerable<Mark>, double> mid = l => { var v = l.Select(m => m.Full * 100.0 / m.Design).OrderBy(x => x).ToList(); return v[v.Count / 2]; };
            double lost = mid(Marks.Take(n)) - mid(Marks.Skip(Marks.Count - n)); return lost < 1 ? 0 : lost / (days * (1 - 1.0 / 5)) * 365;
        }
    }

    static class BatteryUse
    {
        static string Ask(string what, string ext) { string file = Path.Combine(Path.GetTempPath(), "CantosPCTuner-battery-" + Guid.NewGuid().ToString("N") + ext); try { Util.Run(Util.Sys("powercfg.exe"), what + " /output \"" + file + "\"" + (ext == ".csv" ? " /csv" : " /xml"), 180000); return File.Exists(file) ? File.ReadAllText(file) : null; } finally { try { File.Delete(file); } catch (IOException) { } } }
        internal static Func<string> Csv = () => Ask("/srumutil", ".csv"), Report = () => Ask("/batteryreport", ".xml"); internal static Func<bool> There = Battery.Present;
        // What it uses at this moment, in milliwatts. 0: it's on the cable, or doesn't say.
        internal static Func<int> Draw = () => { int sum = 0; foreach (var o in Util.Wmi("SELECT DischargeRate, Discharging FROM BatteryStatus", @"root\wmi")) { int v; if ("True".Equals(Util.Prop(o, "Discharging"), StringComparison.OrdinalIgnoreCase) && int.TryParse(Util.Prop(o, "DischargeRate"), out v) && v > 0 && v < 400000) sum += v; } return sum; };

        static readonly string[] parts = { "CPUEnergyConsumption", "GpuEnergyConsumption", "DiskEnergyConsumption", "NetworkEnergyConsumption", "MBBEnergyConsumption", "NPUEnergyConsumption", "OtherEnergyConsumption" };

        // "App_1.2.3.0_x64__8wekyb3d8bbwe" → "App_8wekyb3d8bbwe"; "!!svchost.exe!2026/…![DPS]" → a file without a place. The rest stays.
        internal static string Id(string s)
        {
            s = (s ?? "").Trim().Trim('"'); var m = Regex.Match(s, @"^([^\\!]+?)_[\d.]+_[^_]*_[^_]*_([a-z0-9]{13})$", RegexOptions.IgnoreCase); if (m.Success) return m.Groups[1].Value + "_" + m.Groups[2].Value; m = Regex.Match(s, @"^!!([^!]+\.exe)!", RegexOptions.IgnoreCase); return m.Success ? @"\device\none\" + m.Groups[1].Value : s;
        }

        // Each row is one program for one hour. Only the rows on battery count, and those since a day. Times are in UTC there.
        internal static List<Eater> Read(TextReader r, DateTime since, Func<List<NetUse.Raw>, List<NetUser>> names)
        {
            string head = r.ReadLine(); if (head == null) return null; var cols = head.Trim('\uFEFF').Split(',').Select(x => x.Trim().Trim('"')).ToList(); Func<string, int> at = n => cols.FindIndex(c => c.Equals(n, StringComparison.OrdinalIgnoreCase)); int on = at("OnBattery"), time = at("TimeStamp"), state = at("InteractivityState"), front = at("Foreground"), show = at("DisplayEnergyConsumption"); var use = parts.Select(at).Where(i => i >= 0).ToList(); if (on < 0 || use.Count == 0) return null;
            var sum = new Dictionary<string, NetUse.Raw>(StringComparer.OrdinalIgnoreCase); double screen = 0; string line;
            while ((line = r.ReadLine()) != null)
            {
                var f = line.Split(','); int more = f.Length - cols.Count; if (more < 0) continue; if (more > 0) f = new[] { string.Join(",", f.Take(more + 1)) }.Concat(f.Skip(more + 1)).ToArray();   // a comma in a folder's name
                if (!f[on].Trim().Trim('"').Equals("TRUE", StringComparison.OrdinalIgnoreCase)) continue; DateTime w; if (time >= 0 && Day(f[time], out w) && w < since.ToUniversalTime()) continue;
                double e = 0, v; foreach (int i in use) if (double.TryParse(f[i].Trim().Trim('"'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0) e += v; if (show >= 0 && double.TryParse(f[show].Trim().Trim('"'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0) screen += v; if (e <= 0) continue;
                string id = Id(f[0]), st = state >= 0 ? f[state].Trim().Trim('"') : front >= 0 && f[front].Trim().Trim('"').Equals("TRUE", StringComparison.OrdinalIgnoreCase) ? "Focus" : ""; bool seen = Regex.IsMatch(st, "^(Focus|Visible|Foreground)$", RegexOptions.IgnoreCase);
                NetUse.Raw u; if (!sum.TryGetValue(id, out u)) sum[id] = u = new NetUse.Raw { Id = id }; if (seen) u.Down += (long)e; else u.Up += (long)e;
            }
            var l = names(sum.Values.ToList()).Select(n => new Eater { Name = n.Name, Path = n.Path, Front = n.Down / 3600.0, Back = n.Up / 3600.0 }).ToList(); if (screen > 0) l.Add(new Eater { Name = L.T("The screen"), Front = screen / 3600, Screen = true });
            double all = l.Sum(x => x.All); foreach (var x in l) x.Share = all > 0 ? x.All / all : 0; return l.Where(x => x.Share >= 0.002).OrderByDescending(x => x.All).ToList();
        }
        static bool Day(string s, out DateTime w) { w = DateTime.MinValue; var m = Regex.Match(s, @"(\d{4})[-/](\d\d?)[-/](\d\d?)[T: ]+(\d\d?):(\d\d)"); if (!m.Success) return false; var n = Enumerable.Range(1, 5).Select(i => int.Parse(m.Groups[i].Value)).ToArray(); try { w = new DateTime(n[0], n[1], n[2], n[3], n[4], 0, DateTimeKind.Utc); return true; } catch (ArgumentOutOfRangeException) { return false; } }

        static readonly string[][] tips =
        {
            new[] { @"chrome|msedge|edge|firefox|opera|brave|vivaldi", "Close tabs you don't need. Its settings have a mode that saves energy on battery." }, new[] { @"teams|zoom|discord|skype|webex|slack", "Video calls take a lot. Close it when you don't wait for anybody: it works in the background too." }, new[] { @"onedrive|dropbox|googledrive|drivefs|icloud|megasync", "It copies files to the cloud. Pause it while you're on battery." },
            new[] { @"steam|epicgames|battle\.net|eadesktop|galaxyclient|ubisoft|upc\b|riot|xbox", "Close the launcher when you don't play: it keeps working in the background." }, new[] { @"spotify|vlc|netflix|disney|primevideo|youtube", "Videos and music from a file you've downloaded take less than from the internet." }, new[] { @"msmpeng|avast|avg|norton|mcafee|bitdefender|kaspersky|eset", "Your virus protection. Leave it on: it works hardest after many new files." }, new[] { @"searchindexer|searchhost", "Windows' search makes its list. It's done after a while." }
        };
        internal static string Tip(Eater e)
        {
            if (e.Screen) return L.T("Make it darker: nothing saves more. Many laptops also last longer with 60 Hz instead of 120 or more."); string n = (Path.GetFileNameWithoutExtension(e.Path ?? "") + " " + e.Name).ToLowerInvariant().Replace(" ", ""); var t = tips.FirstOrDefault(x => Regex.IsMatch(n, x[0])); if (t != null) return L.T(t[1]);
            if (e.Name == L.T("Windows services (updates and more)") || e.Name == L.T("Windows itself")) return L.T("Mostly updates. Plug the PC in for an hour now and then, so they don't run on battery."); return e.Back > e.Front * 2 && e.Share > 0.02 ? L.T("It takes most of it in the background. Close it when you don't need it, or stop it from starting with Windows.") : "";
        }
        internal static string Hours(TimeSpan t) { return t.TotalMinutes < 1 ? "" : t.TotalHours >= 1 ? L.F("{0} h {1} min", (int)t.TotalHours, t.Minutes) : L.F("{0} min", t.Minutes); }
    }

    class BatteryUseDialog : ListDialog
    {
        readonly ComboBox span; readonly Button years, start, set; string csv; bool asked; long full; BatteryPast past = new BatteryPast(); int draw; internal List<Eater> Eaters = new List<Eater>();
        public static void Open(IWin32Window owner) { using (var d = new BatteryUseDialog()) d.ShowDialog(owner); }

        internal BatteryUseDialog() : this(Ui.Combo(190)) { }
        BatteryUseDialog(ComboBox span) : base("What empties my battery", 920, 620, "Windows writes down how much energy each program takes while the PC runs on its battery. This list adds it up, with what helps.", "Windows works these numbers out from how busy each part was, so they're about right, not exact. Nothing is changed here.", Strip(Word("In the last"), span))
        {
            this.span = span; span.AccessibleName = L.T("In the last"); foreach (var s in new[] { "24 hours", "7 days", "30 days" }) span.Items.Add(L.T(s)); span.SelectedIndex = 1; span.SelectedIndexChanged += async (s, e) => { if (asked) await Show_(); };
            Ui.Col(grid, "What", 26); foreach (var c in new[] { Ui.Col(grid, "Share", 9), Ui.Tip(Ui.Col(grid, "Of a full charge", 13), "How much of a full battery that was, all added up."), Ui.Tip(Ui.Col(grid, "In the background", 14), "The part it took while you weren't looking at it.") }) c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight; Ui.Col(grid, "What helps", 46); Ui.Wrap(grid, 0, 4);
            years = Ui.Btn("Make the battery last more years", (s, e) => BatteryYearsDialog.Open(this)); start = Ui.Btn("Start-up apps", (s, e) => { Close(); { var m = Application.OpenForms.OfType<MainForm>().FirstOrDefault(); if (m != null) m.Go("startup"); }; }); set = Ui.Btn("Energy settings", (s, e) => Util.Open("ms-settings:batterysaver")); foreach (var b in new[] { set, start, years }) foot.Controls.Add(b); Shown += async (s, e) => await Fill();
        }

        internal async Task Fill()
        {
            span.Enabled = false; bar.Style = ProgressBarStyle.Marquee; bar.Visible = true; Tell(Sev.Info, L.T("Reading what Windows wrote down. This can take a minute…")); bool there = false;
            await Task.Run(() => { try { there = BatteryUse.There(); if (!there) return; string xml = BatteryUse.Report(); var b = Battery.Parse(xml ?? "").FirstOrDefault(); full = b == null ? 0 : Battery.Parse(xml).Sum(x => x.Full); past = BatteryPast.Parse(xml); draw = BatteryUse.Draw(); csv = BatteryUse.Csv(); } catch (Exception ex) { Util.Log("Battery use: " + ex.Message); } }); if (closing || IsDisposed) return; bar.Visible = false; asked = true;
            if (!there) { Ui.Empty(grid, "This PC has no battery. The tool is for laptops and tablets."); Tell(Sev.Info, ""); years.Enabled = false; return; } span.Enabled = csv != null; await Show_();
        }

        async Task Show_()
        {
            var since = DateTime.Now.AddDays(span.SelectedIndex == 0 ? -1 : span.SelectedIndex == 1 ? -7 : -30); List<Eater> l = null; string text = csv; if (text != null) await Task.Run(() => { try { l = BatteryUse.Read(new StringReader(text), since, NetUse.Named); } catch (Exception ex) { Util.Log("Battery use: " + ex.Message); } }); if (closing || IsDisposed) return; grid.Rows.Clear(); Eaters = l ?? new List<Eater>();
            foreach (var x in Eaters) { int i = grid.Rows.Add(x.Name, (x.Share * 100).ToString("0.#", L.Culture) + "%", full > 0 ? (x.All * 100 / full).ToString(x.All * 100 / full < 10 ? "0.#" : "0", L.Culture) + "%" : "", x.Screen || x.All <= 0 ? "" : Math.Round(x.Back * 100 / x.All) + "%", BatteryUse.Tip(x)); grid.Rows[i].Tag = x; if (x.Screen) grid.Rows[i].DefaultCellStyle.Font = Theme.Bold; }
            string now = draw > 0 ? L.F("Right now it takes {0} watts.", (draw / 1000.0).ToString("0.#", L.Culture)) : "", lasts = past.Now.TotalMinutes >= 10 ? L.F("A full charge lasts about {0} the way you use it.", BatteryUse.Hours(past.Now)) + (past.New.TotalMinutes > past.Now.TotalMinutes + 15 ? " " + L.F("With a new battery it would be {0}.", BatteryUse.Hours(past.New)) : "") : "";
            if (csv == null) { Ui.Empty(grid, Util.IsAdmin ? "Windows didn't give out its numbers on this PC." : "Windows shows these numbers only to an administrator. Start Cantos PC Tuner again and answer Yes when Windows asks."); } else Ui.Empty(grid, l == null ? "Windows didn't give out its numbers on this PC." : "The PC wasn't on its battery in this time."); Tell(Sev.Info, (now + " " + lasts).Trim());
        }
    }

    // "Make the battery last more years": what it lost so far, how this maker's laptops stop charging before 100%, and the habits that count.
    static class ChargeLimit
    {
        internal class Way { public string Maker, App, Steps, Store; public bool Bios; }
        static Way W(string maker, string app, string steps, string store = null, bool bios = false) { return new Way { Maker = maker, App = app, Steps = steps, Store = store, Bios = bios }; }
        internal static readonly Way[] Ways =
        {
            W(@"lenovo", "Lenovo Vantage", "Device → Power → “Conservation mode” or “Battery charge threshold”. It then stops between 60 and 80%.", "Lenovo Vantage"), W(@"asus", "MyASUS", "Battery care (or “Battery Health Charging”) → “Balanced” or the 80% limit. On ROG and TUF laptops it can be in Armoury Crate.", "MyASUS"),
            W(@"dell|alienware", "Dell Power Manager", "Battery → settings → “Primarily AC use”, or “Custom” with a stop at 80%. Newer ones have it in MyDell or Dell Optimizer, and many in the BIOS too.", "Dell Power Manager"), W(@"\bhp\b|hewlett", null, "It's in the BIOS: restart, press F10, then Advanced or Power: “Battery Health Manager” → “Maximize my battery health”. Not every HP has it.", null, true),
            W(@"acer|gateway|packard bell", "Acer Care Center", "Checkup → Battery health → the charge limit of 80%. Newer ones have it in AcerSense or PredatorSense.", "Acer Care Center"), W(@"micro-star|\bmsi\b", "MSI Center", "Battery (older: Dragon Center) → “Balanced” stops at 80%, “Best for battery” at 60%.", "MSI Center"),
            W(@"microsoft", "Surface", "Battery & charging → the limit of 80%, or “Smart charging”. Older ones have “Battery limit” in their UEFI: hold Volume up while it starts.", "Surface"), W(@"samsung", "Samsung Settings", "Battery → battery protection: it then stops at 80 or 85%.", "Samsung Settings"), W(@"\blg\b|lg electronics", "LG Smart Assistant", "Power or Battery → the longer battery life setting. It then stops at 80%.", "LG Smart Assistant"),
            W(@"huawei|honor", "PC Manager", "Battery → Smart charge: pick “Home” or “Office” to stop earlier.", null), W(@"razer", "Razer Synapse", "Battery → “Battery Health Optimizer”, with a stop at 80% or less.", null), W(@"framework", null, "It's in the BIOS: restart, press F2, then “Battery charge limit”, and type 80.", null, true), W(@"gigabyte|aorus", "Gigabyte Control Center", "Battery → the charging policy: set the stop to 80%.", null), W(@"toshiba|dynabook", "dynabook Settings", "Battery → the eco charge mode. It then stops at 80%.", null)
        };
        internal static Way Of(string maker, string model) { string m = ((maker ?? "") + " " + (model ?? "")).ToLowerInvariant(); return Ways.FirstOrDefault(w => Regex.IsMatch(maker ?? "", w.Maker, RegexOptions.IgnoreCase)) ?? Ways.FirstOrDefault(w => Regex.IsMatch(m, w.Maker, RegexOptions.IgnoreCase)); }
    }

    class BatteryYearsDialog : CardDialog
    {
        public static void Open(IWin32Window owner) { Facts.Then(owner, (f, locked) => { string xml = null; bool there = f.HasBattery || f.Batteries.Count > 0 || BatteryUse.There(); if (there) try { xml = BatteryUse.Report(); } catch (Exception ex) { Util.Log("Battery: " + ex.Message); } using (var d = new BatteryYearsDialog(there, f.Maker, f.Model, xml)) d.ShowDialog(owner); }); }

        internal BatteryYearsDialog(bool there, string maker, string model, string xml) : base("Make the battery last more years", 680)
        {
            if (!there) { Part("This PC has no battery", L.T("The tool is for laptops and tablets. Open it there.")); Ready(); return; }
            var all = Battery.Parse(xml ?? ""); var past = BatteryPast.Parse(xml); double year = past.Yearly();
            foreach (var b in all)
            {
                int pct = Math.Min(100, b.Percent); var sev = pct >= 80 ? Sev.Good : pct >= 60 ? Sev.Info : pct >= 40 ? Sev.Warn : Sev.Bad; var p = Part(all.Count > 1 ? L.F("Your battery: {0}", b.Name) : "Your battery", null); Line(p, L.F("It still holds {0}% of what it held when it was new.", pct), sev == Sev.Info ? Theme.Text : Theme.For(sev), true);
                if (b.Cycles > 0) Line(p, L.F("It was charged about {0} times from empty to full. Most batteries are made for 300 to 1000 times.", b.Cycles.ToString("N0", L.Culture)), Theme.Text, false); if (all.Count == 1 && year >= 1) { double left = (pct - 60) / year; Line(p, L.F("It loses about {0}% a year.", Math.Round(year)) + (pct > 62 && left < 15 ? " " + L.F("If that goes on, it's down to 60% in about {0}.", left < 1 ? Util.Plural(Math.Max(1, (int)Math.Round(left * 12)), "month", "months") : Util.Plural((int)Math.Round(left), "year", "years")) : ""), Theme.Text, false); }
                if (pct < 50) Line(p, L.T("A new battery brings more than any setting now. If the case bulges or the touchpad gets stiff, stop using it: a worn battery can swell."), Theme.Warn, false);
            }
            if (all.Count == 0) Part("Your battery", L.T("Windows didn't say how it's doing. The rest here helps all the same."));
            var way = ChargeLimit.Of(maker, model); var q = Part("1. Don't always fill it to the top", L.T("A battery that's always full and warm wears out fastest. If the laptop is mostly plugged in, let it stop at 80%: it then lasts clearly longer. Before a trip, switch it to 100% once.")); Say_ = way == null ? L.T("Look for a battery or charge limit in the maker's own program or in the BIOS. Not every laptop has one.") : (way.App == null ? "" : way.App + ": ") + L.T(way.Steps); Line(q, Say_, Theme.Text, true);
            if (way != null && way.App != null) { string app = way.App, store = way.Store; Row(q, store != null ? Ui.Btn("Find it in the Microsoft Store", (s, e) => Util.Open("ms-windows-store://search/?query=" + Uri.EscapeDataString(store)), true) : Ui.Btn("Look for it", (s, e) => Util.Open("https://www.google.com/search?q=" + Uri.EscapeDataString(app + " battery charge limit")), true)); }
            var h = Part("2. Keep it cool", L.T("Heat ages a battery more than use does.")); foreach (var t in new[] { "Put it on a table, not on a bed or a sofa: it breathes through the bottom.", "Don't leave it in a car in summer, and don't charge it in the sun.", "While you play, take it off 100%: playing on the cable with a full battery is the hottest it gets." }) Line(h, "•  " + L.T(t), Theme.Text, false);
            var k = Part("3. Don't run it down to zero", null); foreach (var t in new[] { "Plug it in at about 20%. Short charges don't hurt: the old advice to empty it first was for other batteries.", "Put away for weeks? Leave it about half full and switched off, and charge it every few months." }) Line(k, "•  " + L.T(t), Theme.Text, false);
            foot.Controls.Add(Ui.Btn("What empties my battery", (s, e) => BatteryUseDialog.Open(this))); Ready();
        }
        internal string Say_ = "";
        void Line(Control p, string text, System.Drawing.Color c, bool bold) { var l = Ui.Lbl("", bold ? Theme.Bold : Theme.Base, c); l.Text = text; l.MaximumSize = new System.Drawing.Size(Inside, 0); l.Margin = new Padding(0, Ui.S(6), 0, 0); p.Controls.Add(l); }
    }
}
