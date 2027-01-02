using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace PCTuner
{
    // "Report a problem" and "My part isn't in the list": a short text for the people who make this program. It's only sent when
    // somebody presses Send, and the window shows every word of it first. No name, no address, no number that stands for this PC.
    static class Feedback
    {
        public const string Site = "https://cantospctuner.com", Url = Site + "/api/report"; public const int Most = 12000;
        static readonly Regex known = new Regex("^[A-Z0-9]{5,8}$");

        // The number of the report, or null and why not. The tests put a stand-in here.
        internal static Func<string, string> Post = body =>
        {
            if (!Net.Online()) throw new WebException(Net.NoInternet); ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; var rq = (HttpWebRequest)WebRequest.Create(Url); rq.Method = "POST"; rq.ContentType = "application/json; charset=utf-8"; rq.UserAgent = "CantosPCTuner/" + Updater.CurrentText; rq.Timeout = rq.ReadWriteTimeout = 15000; rq.AllowAutoRedirect = false;
            var b = Encoding.UTF8.GetBytes(body); using (var s = rq.GetRequestStream()) s.Write(b, 0, b.Length); using (var rs = (HttpWebResponse)rq.GetResponse()) using (var sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8)) { var buf = new char[2000]; int n = sr.Read(buf, 0, buf.Length); return new string(buf, 0, n); }
        };

        internal static string Send(string kind, string text, out string err)
        {
            err = null; try
            {
                string back = Post(new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "v", 1 }, { "kind", kind }, { "app", Updater.CurrentText }, { "lang", L.Es ? "es" : "en" }, { "text", text } })); var d = new JavaScriptSerializer().DeserializeObject(back) as Dictionary<string, object>; object id;
                if (d != null && d.TryGetValue("id", out id) && id is string && known.IsMatch((string)id)) return (string)id; err = L.T("The answer wasn't understood."); return null;
            }
            catch (WebException ex) { var r = ex.Response as HttpWebResponse; err = r == null ? ex.Message : (int)r.StatusCode == 429 ? L.T("There were too many reports in a short time. Try again in an hour.") : L.F("The server said {0}.", (int)r.StatusCode); Util.Log("Report: " + ex.Message); return null; }
            catch (Exception ex) { err = ex.Message; Util.Log("Report: " + ex.Message); return null; }
        }

        // The last lines of the action log that tell of something going wrong, without the days before.
        internal static List<string> Errors(string log, DateTime now)
        {
            var l = new List<string>(); foreach (var line in (log ?? "").Split('\n').Select(x => x.TrimEnd('\r')))
            {
                DateTime w; if (line.Length < 22 || !DateTime.TryParseExact(line.Substring(0, 19), "yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out w) || w < now.AddDays(-3)) continue;
                if (Regex.IsMatch(line, @"exception|error|failed|couldn't|can't|denied|timed out|not found|   at ", RegexOptions.IgnoreCase)) l.Add(line.Length > 300 ? line.Substring(0, 300) + "…" : line);
            }
            return l.Skip(Math.Max(0, l.Count - 12)).ToList();
        }

        // Everything that is sent, as one plain text.
        internal static string Problem(string words, string pc, List<string> errors, string details, IEnumerable<string> names)
        {
            var b = new StringBuilder(); b.Append((words ?? "").Trim().Replace("\r\n", "\n")); if (!string.IsNullOrEmpty(details)) b.Append("\n\n--- What the program said\n" + details.Replace("\r\n", "\n").Trim()); if (!string.IsNullOrEmpty(pc)) b.Append("\n\n--- This PC\n" + pc); if (errors != null && errors.Count > 0) b.Append("\n\n--- The program's last messages\n" + string.Join("\n", errors)); return Cut(HelpFile.Scrub(b.ToString(), names));
        }
        internal static string Part(string kind, string name, string link, string windows, IEnumerable<string> names) { return Cut(HelpFile.Scrub("Part: " + kind + "\nName: " + (name ?? "").Trim() + (string.IsNullOrWhiteSpace(windows) ? "" : "\nWindows says: " + windows.Trim()), names) + (Link(link) ? "\nPage: " + link.Trim() : "")); }
        internal static bool Link(string s) { Uri u; return !string.IsNullOrWhiteSpace(s) && s.Trim().Length < 300 && Uri.TryCreate(s.Trim(), UriKind.Absolute, out u) && (u.Scheme == "https" || u.Scheme == "http") && u.Query.Length < 120 && u.UserInfo.Length == 0; }
        static string Cut(string s) { s = Regex.Replace(s, @"[^\S\n]+\n", "\n").Trim(); return s.Length > Most ? s.Substring(0, Most) : s; }

        // The PC in a few lines: what a fault can depend on, and no more.
        internal static string Pc(PcFacts f)
        {
            var l = new List<string>(); Action<string, string> add = (k, v) => { if (!string.IsNullOrWhiteSpace(v)) l.Add(k + ": " + v.Trim()); }; var p = Peer.Mine(f, null, new List<SpeedMark>(), new Dictionary<string, double>()); add("Windows", p.Word("windows") + (string.IsNullOrEmpty(f.Build) ? "" : " (" + f.Build + ")")); add("Processor", p.Word("cpu")); add("Graphics", string.Join(", ", f.Gpus.Select(g => ThisPc.Clean(g.Name ?? "") + (string.IsNullOrEmpty(g.Driver) ? "" : " (" + g.Driver + ")")))); add("Memory", p.Num("ram") > 0 ? p.Num("ram") + " GB " + p.Word("ramType") : ""); add("Board", p.Word("board")); add("Drive", p.Word("driveKind"));
            add("Screens", string.Join(", ", f.Screens.Select(s => s.W + "x" + s.H + " " + s.Hz + " Hz " + s.Scale + "%"))); add("Language", System.Globalization.CultureInfo.CurrentUICulture.Name + " / " + System.Globalization.CultureInfo.CurrentCulture.Name); add("Administrator", Util.IsAdmin ? "yes" : "no"); add("Laptop", f.Portable ? "yes" : "no"); return string.Join("\n", l);
        }
    }

    class ReportDialog : CardDialog
    {
        readonly bool part; readonly TextBox box, link, view; readonly ComboBox kind; readonly CheckBox pcTick, logTick; readonly Label says; readonly Button send, copy; readonly string details, windows; readonly Func<PcFacts> facts; string pc; List<string> errors = new List<string>(), names = new List<string>(); bool sent; internal static Func<string> Log_ = () => { try { using (var s = new FileStream(Util.LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { s.Seek(-Math.Min(s.Length, 200000), SeekOrigin.End); return new StreamReader(s, Encoding.UTF8).ReadToEnd(); } } catch (IOException) { return ""; } };
        internal static readonly string[][] Kinds = { new[] { "power", "Power supply" }, new[] { "cooler", "Processor cooler" }, new[] { "case", "Case" }, new[] { "graphics", "Graphics card" }, new[] { "processor", "Processor" }, new[] { "board", "Motherboard" }, new[] { "memory", "Memory" }, new[] { "drive", "SSD or hard drive" }, new[] { "screen", "Screen" }, new[] { "other", "Something else" } };

        public static void Open(IWin32Window owner) { Open(owner, null); }
        public static void Open(IWin32Window owner, string details) { using (var d = new ReportDialog(false, details, null, null, () => MyParts.With(ThisPc.Read()))) d.ShowDialog(owner); }
        public static void Part_(IWin32Window owner) { Part_(owner, null, null, null); }
        public static void Part_(IWin32Window owner, string kind, string name, string windows) { using (var d = new ReportDialog(true, name, kind, windows, null)) d.ShowDialog(owner); }

        // details: what the program itself said when it went wrong, or the part's name as it was typed.
        internal ReportDialog(bool part, string details, string kindOf, string windows, Func<PcFacts> facts) : base(part ? "My part isn't in the list" : "Report a problem", 700)
        {
            this.part = part; this.details = part ? null : details; this.windows = windows; this.facts = facts;
            if (part)
            {
                var p = Part("Which part is missing?", "Tell us, and it comes into the list. The program fetches the newest list by itself, so you get it without an update."); kind = Ui.Combo(240); kind.AccessibleName = L.T("Kind of part"); foreach (var k in Kinds) kind.Items.Add(L.T(k[1])); kind.SelectedIndex = Math.Max(0, Array.FindIndex(Kinds, k => k[0] == kindOf)); Row(p, Word("Kind of part"), kind);
                p.Controls.Add(Word("Brand and full name, the way it stands on the box or the label")); box = Box(p, 0, "Brand and full name"); box.Text = details ?? ""; p.Controls.Add(Word("The maker's page about it, if you have it at hand")); link = Box(p, 0, "The maker's page about it, if you have it at hand"); kind.SelectedIndexChanged += (s, e) => Show_(); link.TextChanged += (s, e) => Show_();
            }
            else { var p = Part("What went wrong?", "What did you press, what happened, and what should have happened? Write it in English or Spanish."); box = Box(p, 92, "What went wrong?"); pcTick = Tick("Add what's in this PC (Windows, processor, graphics card)", true); logTick = Tick("Add the program's last error messages", true); pcTick.CheckedChanged += (s, e) => Show_(); logTick.CheckedChanged += (s, e) => Show_(); Row(p, pcTick); Row(p, logTick).Margin = Padding.Empty; }
            var q = Part("This is all that gets sent", "Every word of it. Names, folders, e-mail and network addresses are taken out. There's no number in it that stands for you or this PC, and it's deleted after half a year."); says = Says(q); view = new TextBox { Multiline = true, ReadOnly = true, Width = Inside, Height = Ui.S(part ? 84 : 170), BackColor = Theme.Bg, ForeColor = Theme.Muted, BorderStyle = BorderStyle.FixedSingle, ScrollBars = ScrollBars.Vertical, Margin = new Padding(0, Ui.S(8), 0, 0), AccessibleName = L.T("This is all that gets sent"), TabStop = false }; Ui.DarkScroll(view); q.Controls.Add(view);
            send = Ui.Btn("Send", async (s, e) => await Send(), true); copy = Ui.Btn("Copy instead", (s, e) => { bool ok = GameShareDialog.Put(view.Text); Tell(says, ok ? Sev.Good : Sev.Warn, L.T(ok ? "Copied. You can post it on GitHub yourself." : "Another program holds the clipboard. Try again.")); }); foot.Controls.Add(send); foot.Controls.Add(copy); foot.Controls.Add(Ui.Btn("Open GitHub", (s, e) => Util.Open(Crash.IssuesUrl)));   // always in sight, also on a small screen
            box.TextChanged += (s, e) => Show_(); Show_(); Ready(); Shown += async (s, e) => { box.Focus(); box.Select(box.TextLength, 0); await Fill(); };
        }
        TextBox Box(Control to, int high, string name) { var t = new TextBox { Multiline = high > 0, Width = Inside, BackColor = Theme.Panel2, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, MaxLength = high > 0 ? 4000 : 200, Margin = new Padding(0, Ui.S(6), 0, 0), AccessibleName = L.T(name), AcceptsReturn = high > 0 }; if (high > 0) t.Height = Ui.S(high); to.Controls.Add(t); return t; }
        internal string All { get { return view.Text.Replace("\r\n", "\n"); } } internal TextBox Box_ { get { return box; } } internal TextBox Link_ { get { return link; } } internal ComboBox Kind_ { get { return kind; } } internal CheckBox PcTick { get { return pcTick; } } internal CheckBox LogTick { get { return logTick; } } internal string Said { get { return says.Text; } } internal bool CanSend { get { return send.Enabled; } }

        internal async Task Fill()
        {
            await Task.Run(() => { try { names = HelpFile.Names(); } catch (Exception ex) { Util.Log("Report: " + ex.Message); } if (part) return; try { errors = Feedback.Errors(Log_(), DateTime.Now); pc = Feedback.Pc(facts()); } catch (Exception ex) { Util.Log("Report: " + ex.Message); } }); if (closing || IsDisposed) return; ready = true; Show_();
        }
        bool ready;
        void Show_()
        {
            if (says == null) return; string t = part ? Feedback.Part(Kinds[kind.SelectedIndex][0], box.Text, link.Text, windows, names) : Feedback.Problem(box.Text, pcTick.Checked ? pc : null, logTick.Checked ? errors : null, details, names); view.Text = t.Replace("\n", "\r\n"); send.Enabled = ready && !sent && box.Text.Trim().Length >= (part ? 3 : details != null ? 0 : 10);
        }

        internal async Task Send()
        {
            if (!send.Enabled) return; send.Enabled = false; Tell(says, Sev.Info, L.T("Sending…")); string text = All, err = null, id = null; await Task.Run(() => id = Feedback.Send(part ? "part" : "problem", text, out err)); if (closing || IsDisposed) return; sent = id != null;
            if (sent) { Tell(says, Sev.Good, L.F("Thank you! It arrived as number {0}.", id) + " " + L.T(part ? "New parts usually come into the list within a few weeks." : "If you also post on GitHub, name that number.")); box.ReadOnly = true; } else { Tell(says, Sev.Warn, L.F("It wasn't sent: {0} You can copy it and post it on GitHub.", err.TrimEnd('.') + ".")); send.Enabled = true; }
        }
    }
}
