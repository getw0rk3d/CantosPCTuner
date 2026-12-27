using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // A website that may show notifications on this PC.
    class WebNote { public string Browser, Profile, Site, Exe, Page; public Sev Sev; public string Say; public DateTime? Since; }

    static partial class Extensions
    {
        internal static Func<List<string[]>> NoteBrowsers = () => Browsers().Where(b => Directory.Exists(b.Dir)).Select(b => new[] { b.Name, b.Dir, AppPath(b.Exe), b.Scheme }).ToList();

        // Read from each profile's settings; only the browser itself changes them.
        public static List<WebNote> Notes(string browser, string dir, string exe, string scheme)
        {
            var l = new List<WebNote>(); foreach (var p in Directory.GetDirectories(dir).Where(d => File.Exists(Path.Combine(d, "Preferences"))))
            {
                var j = Json(Path.Combine(p, "Preferences")); if (j == null) continue; string name = Str(j, "profile", "name") ?? Path.GetFileName(p); var on = Get(j, "profile", "content_settings", "exceptions", "notifications") as Dictionary<string, object>; if (on == null) continue;
                foreach (var x in on) { if (Num(x.Value, "setting", 0) != 1) continue; string site = Regex.Replace(x.Key.Split(',')[0], @"^\[\*\.\]|^https?://|:\d+$|/.*$", ""); if (site.Length == 0 || site.Contains("*") || site.StartsWith("chrome-extension")) continue; string say; Sev sev = WebNotes.Judge(site, out say); DateTime? since = null; long at; if (long.TryParse(Str(x.Value, "last_modified") ?? "", out at) && at > 0) try { since = new DateTime(1601, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddTicks(at * 10).ToLocalTime(); } catch (ArgumentOutOfRangeException) { } l.Add(new WebNote { Browser = browser, Profile = name, Site = site, Exe = exe, Page = scheme + "://settings/content/notifications", Sev = sev, Say = say, Since = since }); }
            }
            return l;
        }
    }

    static class WebNotes
    {
        static readonly Regex known = new Regex(@"(?:^|\.)(?:google|gmail|youtube|microsoft|office|outlook|live|teams|slack|discord|whatsapp|telegram|facebook|messenger|instagram|x|twitter|reddit|linkedin|github|gitlab|amazon|ebay|paypal|spotify|netflix|twitch|zoom|dropbox|apple|icloud|yahoo|proton|notion|trello|asana|figma|canva|airbnb|booking|uber)\.(?:com|net|org|me|tv|us|io)$", RegexOptions.IgnoreCase);
        static readonly Regex odd = new Regex(@"push|notif|captcha|robot|verify|allow|click|prize|winner|bonus|casino|bet\d*\b|xxx|porn|video-?play|dating|adblock|antivirus|scan|clean-?pc|(?:^|[.-])[a-z]*\d{3,}[a-z]*\.|\.(?:top|xyz|click|club|online|site|live|icu|buzz|rest|sbs|cfd|monster|quest|cyou|bond|life)$", RegexOptions.IgnoreCase);
        public static Sev Judge(string site, out string say) { if (known.IsMatch(site)) { say = "A well-known site"; return Sev.Good; } if (odd.IsMatch(site)) { say = "Looks like one that only sends ads or false alarms. Remove it"; return Sev.Warn; } say = "Do you want messages from it? If not, remove it"; return Sev.Info; }
    }

    class WebNotesDialog : ListDialog
    {
        internal static Func<List<WebNote>> Source = () => { var l = new List<WebNote>(); foreach (var b in Extensions.NoteBrowsers()) try { l.AddRange(Extensions.Notes(b[0], b[1], b[2], b[3])); } catch (Exception ex) { Util.Log("Website notifications (" + b[0] + "): " + ex.Message); } return l; };
        internal static Action<WebNote> Opener = n => { if (Power.Armed && n.Exe != null) Unelevated.Start(n.Exe, n.Page); };
        public static void Open(IWin32Window owner) { using (var d = new WebNotesDialog()) d.ShowDialog(owner); }

        internal WebNotesDialog() : base("Stop website notifications", 820, 600, "“Your PC is infected!” in the corner of the screen usually comes from a website that was once allowed to send messages. These are allowed now. Taking the permission away happens in the browser itself; this only shows them.", "In the browser: find the site in the list “Allowed to send notifications” → the three dots → Remove or Block. Firefox: Settings → Privacy & Security → Notifications.")
        {
            Ui.Col(grid, "Website", 34); Ui.Col(grid, "Browser", 24); Ui.Col(grid, "Since", 14, "yyyy-MM-dd"); Ui.Tr(Ui.Col(grid, "What to think of it", 42)); Ui.Wrap(grid, 3);
            foot.Controls.Add(Ui.Btn("Open that page in the browser", (s, e) => { var n = Picked<WebNote>() ?? grid.Rows.Cast<DataGridViewRow>().Select(r => (WebNote)r.Tag).FirstOrDefault(); if (n == null) return; Lookup.Copy(n.Page); Opener(n); Tell(Sev.Info, L.F("If the page doesn't open by itself: its address is copied, so paste it into {0}.", n.Browser)); }, true)); foot.Controls.Add(Ui.Btn("Check again", async (s, e) => await Look())); foot.Controls.Add(Ui.Btn("Windows' notifications", (s, e) => Util.Open("ms-settings:notifications"))); Shown += async (s, e) => await Look();
        }
        internal string Answer { get { return says.Text; } }
        internal async Task Look()
        {
            var l = await Task.Run(Source); if (closing || IsDisposed) return; grid.Rows.Clear(); foreach (var n in l.OrderByDescending(n => (int)n.Sev == 1 ? 1 : (int)n.Sev == 2 ? 2 : 0).ThenBy(n => n.Site, StringComparer.OrdinalIgnoreCase)) { int i = grid.Rows.Add(n.Site, n.Browser + (string.IsNullOrEmpty(n.Profile) ? "" : " · " + n.Profile), n.Since, n.Say); grid.Rows[i].Tag = n; grid.Rows[i].Cells[3].Style.ForeColor = grid.Rows[i].Cells[3].Style.SelectionForeColor = Theme.For(n.Sev); }
            Ui.Empty(grid, "No website may send notifications.", false); if (grid.Rows.Count > 0) { grid.ClearSelection(); grid.Rows[0].Selected = true; } int bad = l.Count(n => n.Sev == Sev.Warn); Tell(bad > 0 ? Sev.Warn : l.Count == 0 ? Sev.Good : Sev.Info, l.Count == 0 ? L.T("Good: no website may send you notifications.") : L.F("{0} may send you notifications.", Util.Plural(l.Count, "website", "websites")) + (bad > 0 ? " " + L.F(bad == 1 ? "{0} of them looks like nothing but ads." : "{0} of them look like nothing but ads.", bad) : ""));
        }
    }
}
