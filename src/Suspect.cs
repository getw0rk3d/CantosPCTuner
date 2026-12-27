using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // "Is this file or link safe?": the signs people who know look at. It never opens the file or the link, and nothing leaves
    // this PC until a button for it is pressed; then only the file's fingerprint or the link goes to the site that's named on it.
    class Suspicion { public string Head = "", Hash, Link, File; public Sev Sev; public List<Finding> Signs = new List<Finding>(); }

    static class Suspect
    {
        static readonly Regex runs = new Regex(@"\.(?:exe|msi|msix|appx|bat|cmd|com|scr|pif|ps1|vbs|vbe|js|jse|wsf|hta|jar|reg|cpl|lnk|dll|chm|application|gadget|msc|appinstaller|url|settingcontent-ms)$", RegexOptions.IgnoreCase), script = new Regex(@"\.(?:bat|cmd|ps1|vbs|vbe|js|jse|wsf|hta|reg|lnk|chm|settingcontent-ms)$", RegexOptions.IgnoreCase), disk = new Regex(@"\.(?:iso|img|vhd|vhdx)$", RegexOptions.IgnoreCase), macro = new Regex(@"\.(?:docm|xlsm|pptm|dotm|xlam|xll|one)$", RegexOptions.IgnoreCase);
        static readonly Regex twice = new Regex(@"\.(?:pdf|docx?|xlsx?|pptx?|jpe?g|png|gif|mp4|mp3|avi|txt|zip|html?)[\s._-]*\.[a-z0-9-]{2,}$", RegexOptions.IgnoreCase);

        // What the file really is, by its first bytes.
        internal static string Real(byte[] b)
        {
            Func<int, string, bool> at = (o, s) => b.Length >= o + s.Length && Encoding.ASCII.GetString(b, o, s.Length) == s; if (at(0, "MZ")) return "program"; if (at(0, "%PDF")) return "pdf"; if (at(0, "PK\u0003\u0004")) return "zip"; if (at(0, "Rar!")) return "rar"; if (b.Length > 5 && b[0] == 0x37 && b[1] == 0x7A && b[2] == 0xBC) return "7z"; if (b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8) return "jpg"; if (b.Length > 3 && b[0] == 0x89 && at(1, "PNG")) return "png"; if (b.Length > 7 && b[0] == 0xD0 && b[1] == 0xCF && b[2] == 0x11 && b[3] == 0xE0) return "ole"; return "";
        }

        // zone: what Windows wrote down about where it came from. signer: who signed it, or null; valid: whether that holds.
        internal static Suspicion Judge(string name, long size, byte[] start, string zone, bool valid, string signer)
        {
            var s = new Suspicion { File = name }; Action<Sev, string, string> say = (v, t, d) => s.Signs.Add(new Finding(v, "File", t, d, null)); string shown = name.Replace("\u202E", "").Replace("\u200B", ""), real = Real(start), ext = Path.GetExtension(shown).ToLowerInvariant(); bool run = runs.IsMatch(shown) || real == "program";
            if (shown != name) say(Sev.Bad, L.T("Its name contains a hidden character that turns letters around"), L.T("That's only done to make a program look like a document. Delete it.")); if (run && twice.IsMatch(shown)) say(Sev.Bad, L.T("It pretends to be a document"), L.F("The real ending is {0}: it's a program, not what the first ending says.", ext));
            if (real == "program" && !runs.IsMatch(shown)) say(Sev.Bad, L.T("It's a program, but its name says something else"), L.F("The ending is {0}, and inside is a Windows program.", ext.Length > 0 ? ext : "–"));
            if (valid && signer != null) say(Sev.Good, L.F("Signed by {0}", signer), L.T("The signature is valid: it comes from them and nobody changed it. Is that who you expected?")); else if (real == "program" || Regex.IsMatch(ext, @"^\.(?:exe|msi|dll|msix)$")) say(Sev.Warn, L.T("Not signed: nobody says who made it"), L.T("Small free programs often aren't. A bank, Microsoft, a printer maker or a big game always signs its programs."));
            if (script.IsMatch(shown)) say(Sev.Warn, L.T("It's a script or a shortcut"), L.T("Those run at once when you open them, and nobody sends one as a bill, a photo or a letter.")); if (disk.IsMatch(shown)) say(Sev.Warn, L.T("It's a disk image"), L.T("Fine for installing Windows or Linux. In an email it's a trick to get past the virus scanner.")); if (macro.IsMatch(shown)) say(Sev.Warn, L.T("An Office file that can run programs"), L.T("If it asks you to “Enable content” or “Enable macros”, don't. Ask the sender on the phone."));
            var from = Regex.Match(zone ?? "", @"^HostUrl=(\S+)", RegexOptions.Multiline); string host = null; Uri u; if (from.Success && Uri.TryCreate(from.Groups[1].Value, UriKind.Absolute, out u) && u.Host.Length > 0) host = u.Host;
            if (host != null) { say(Sev.Info, L.F("Downloaded from {0}", host), L.T("Is that the maker's own website?")); var about = Link(from.Groups[1].Value); if (about != null && about.Sev >= Sev.Warn) foreach (var x in about.Signs.Where(x => x.Sev >= Sev.Warn).Take(2)) s.Signs.Add(x); } else if (Regex.IsMatch(zone ?? "", "ZoneId=[34]")) say(Sev.Info, L.T("It came from the internet or an email"), "");
            if (run && size > 0 && size < 40 * 1024 && !(valid && signer != null) && real == "program") say(Sev.Info, L.T("Very small for a program"), L.T("Such a file often only downloads the real one.")); if (size > 600L * 1048576 && real == "program" && !valid) say(Sev.Warn, L.T("Very big, and not signed"), L.T("Virus scanners skip huge files; some are blown up with empty data for that reason."));
            Finish(s, run); return s;
        }

        static void Finish(Suspicion s, bool run) { s.Sev = s.Signs.Count == 0 ? Sev.Info : (Sev)s.Signs.Max(x => (int)x.Sev); int warn = s.Signs.Count(x => x.Sev == Sev.Warn); s.Head = s.Sev == Sev.Bad ? L.T("Don't open it. Delete it.") : warn > 1 ? L.T("Be careful: several things don't look right.") : warn == 1 ? L.T("Look twice before you open it.") : s.Link == null && !run ? L.T("No warning signs. It isn't a program either.") : L.T("No warning signs. That's no guarantee: only open what you expected."); s.Signs = s.Signs.OrderByDescending(x => (int)x.Sev).ToList(); }

        public static Suspicion File_(string path)
        {
            var i = new FileInfo(path); var b = new byte[64]; int n; using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) n = f.Read(b, 0, b.Length); string zone = null; try { using (var h = Zone.Open(path)) if (h != null) using (var r = new StreamReader(h)) zone = r.ReadToEnd(); } catch (IOException) { }
            bool valid = OfflineKit.HasValidSignature(path); string who = null; if (valid) try { var c = new X509Certificate2(X509Certificate.CreateFromSignedFile(path)); who = c.GetNameInfo(X509NameType.SimpleName, false); } catch (CryptographicException) { valid = false; } var s = Judge(i.Name, i.Length, b.Take(n).ToArray(), zone, valid, who); using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var sha = SHA256.Create()) s.Hash = BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant(); return s;
        }

        // ---- Links ----

        static readonly string[] brands = { "paypal", "amazon", "microsoft", "apple", "google", "netflix", "facebook", "instagram", "whatsapp", "steamcommunity", "steampowered", "discord", "ebay", "walmart", "bankofamerica", "wellsfargo", "chase", "coinbase", "binance", "usps", "fedex", "dhl", "ups", "outlook", "office", "icloud", "roblox", "epicgames", "spotify", "telegram", "linkedin", "dropbox", "docusign", "zelle", "venmo", "cashapp", "irs", "popular", "banreservas", "bhd" };
        static readonly Dictionary<string, string> owners = new Dictionary<string, string> { { "paypal", "paypal.com paypal.me paypalobjects.com" }, { "ups", "ups.com" }, { "chase", "chase.com" }, { "irs", "irs.gov" }, { "popular", "popular.com popularenlinea.com" }, { "office", "office.com office365.com office.net" }, { "discord", "discord.com discord.gg discordapp.com discord.media" }, { "google", "google.com googleapis.com googleusercontent.com withgoogle.com blog.google" }, { "microsoft", "microsoft.com microsoftonline.com" }, { "amazon", "amazon.com amazonaws.com amazon.es amazon.de amazon.co.uk amazon.com.mx amazon.ca" }, { "telegram", "telegram.org telegram.me" }, { "instagram", "instagram.com" }, { "apple", "apple.com" }, { "bhd", "bhd.com.do" }, { "banreservas", "banreservas.com" } };
        static readonly Regex shorts = new Regex(@"^(?:bit\.ly|tinyurl\.com|t\.co|goo\.gl|is\.gd|cutt\.ly|rebrand\.ly|ow\.ly|t\.ly|rb\.gy|shorturl\.at|tiny\.cc|s\.id|v\.gd|qrco\.de)$", RegexOptions.IgnoreCase), tld = new Regex(@"\.(?:top|xyz|click|icu|buzz|rest|sbs|cfd|monster|quest|cyou|bond|zip|mov|gq|tk|ml|cf|ga|support|loan|win|vip|work)$", RegexOptions.IgnoreCase);

        // The part of a name somebody has to register: "amazon.co.uk" of "www.amazon.co.uk".
        internal static string Own(string host) { var p = host.TrimEnd('.').Split('.'); if (p.Length <= 2) return host; bool two = p[p.Length - 1].Length == 2 && Regex.IsMatch(p[p.Length - 2], @"^(?:com|co|net|org|gob|gov|edu|ac)$"); return string.Join(".", p.Skip(p.Length - (two ? 3 : 2))); }
        internal static int Far(string a, string b) { var d = new int[a.Length + 1, b.Length + 1]; for (int i = 0; i <= a.Length; i++) for (int j = 0; j <= b.Length; j++) d[i, j] = i == 0 ? j : j == 0 ? i : Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1)); return d[a.Length, b.Length]; }

        // Null: not a link.
        public static Suspicion Link(string text)
        {
            string t = (text ?? "").Trim().Trim('<', '>', '"', '\''); if (t.Length == 0 || t.Length > 4000 || Regex.IsMatch(t, @"\s")) return null; if (!Regex.IsMatch(t, @"^[a-z][a-z0-9+.-]*:", RegexOptions.IgnoreCase) || Regex.IsMatch(t, @"^[\w.-]+:\d+(?:/|$)")) t = "http://" + t; Uri u; if (!Uri.TryCreate(t, UriKind.Absolute, out u)) return null; var s = new Suspicion { Link = t }; Action<Sev, string, string> say = (v, a, b) => s.Signs.Add(new Finding(v, "Link", a, b, null));
            if (u.Scheme == "javascript" || u.Scheme == "data" || u.Scheme == "vbscript") { say(Sev.Bad, L.T("It isn't a page but a small program"), L.T("Nobody sends such a link for a good reason.")); Finish(s, true); return s; } if (u.Scheme != "http" && u.Scheme != "https") { say(Sev.Warn, L.F("It opens a program on this PC, not a page ({0}:)", u.Scheme), L.T("Only use it if you know that program and expected the link.")); Finish(s, true); return s; } string host = u.IdnHost.ToLowerInvariant(); if (host.IndexOf('.') < 0 && u.HostNameType == UriHostNameType.Dns) return null; string own = Own(host), name = own.Split('.')[0];
            say(Sev.Info, L.F("It leads to: {0}", own), L.T("This part is what counts. Everything in front of it and after it can be made up."));
            if (u.HostNameType != UriHostNameType.Dns) say(Sev.Bad, L.T("A number instead of a name"), L.T("Real shops, banks and parcel services have a name. (Your own router's page is the exception.)")); if (u.UserInfo.Length > 0) say(Sev.Bad, L.T("It has an @ in it, to mislead"), L.F("What's in front of the @ doesn't count: it really leads to {0}.", own)); if (host.StartsWith("xn--") || host.Contains(".xn--")) say(Sev.Warn, L.T("It has letters from another alphabet"), L.T("Some look the same as ours. Often that's a copy of a well-known site; in languages with their own letters it's normal."));
            string near = null; bool real = false; foreach (var b in brands) { string mine; if (!owners.TryGetValue(b, out mine)) mine = b + ".com " + b + ".net " + b + ".org"; if (mine.Split(' ').Contains(own) || name == b && b.Length > 4) { real = true; near = null; break; } string plain = name.Replace("0", "o").Replace("1", "l").Replace("rn", "m").Replace("3", "e").Replace("5", "s"); if (near == null && b.Length > 4 && (plain == b || Math.Abs(plain.Length - b.Length) <= 1 && Far(plain, b) == 1)) near = b; if (near == null && b.Length > 2 && host.Split('.', '-').Contains(b)) near = b; }
            if (near != null) near = Regex.Replace(near, "^(?:paypal|ebay|dhl|ups|usps|fedex|whatsapp|youtube|linkedin|icloud|hsbc|bbva|github|onedrive|imdb|ing|irs)$|^.", m => { switch (m.Value) { case "paypal": return "PayPal"; case "ebay": return "eBay"; case "fedex": return "FedEx"; case "whatsapp": return "WhatsApp"; case "youtube": return "YouTube"; case "linkedin": return "LinkedIn"; case "icloud": return "iCloud"; case "github": return "GitHub"; case "onedrive": return "OneDrive"; default: return m.Value.ToUpperInvariant(); } });
            if (!real && near != null) say(Sev.Bad, L.F("It wants to look like {0}, but it isn't", near), L.F("The real address of {0} is different. Type it in yourself, or use the app.", near));
            if (shorts.IsMatch(own)) say(Sev.Warn, L.T("A short link: you can't see where it goes"), L.T("Fine from a friend, not in a message about money, parcels or accounts.")); if (tld.IsMatch(own)) say(Sev.Warn, L.F("The ending {0} is cheap and used a lot for fraud", own.Substring(own.LastIndexOf('.'))), ""); if (own.Count(c => c == '-') >= 2 || Regex.IsMatch(name, @"\d{4,}") || host.Split('.').Length > 5) say(Sev.Warn, L.T("A strange, made-up looking name"), "");
            string rest = Uri.UnescapeDataString(u.PathAndQuery); if (!real && Regex.IsMatch(rest + host, "login|signin|sign-in|verify|secure|account|wallet|password|update-|confirm|unlock|suspend", RegexOptions.IgnoreCase)) say(Sev.Warn, L.T("It asks you to sign in or confirm something"), L.T("Don't come to such a page from a message. Open the site yourself and look there.")); if (runs.IsMatch(u.AbsolutePath) || disk.IsMatch(u.AbsolutePath)) say(Sev.Warn, L.T("It downloads a program right away"), L.F("The file is called {0}.", Path.GetFileName(Uri.UnescapeDataString(u.AbsolutePath)))); if (u.Scheme == "http" && text.IndexOf("http:", StringComparison.OrdinalIgnoreCase) >= 0) say(Sev.Info, L.T("Without a lock (http)"), L.T("Don't type a password or a card number there."));
            Finish(s, true); return s;
        }

        internal static string Lookup_(Suspicion s) { return s.Hash != null ? "https://www.virustotal.com/gui/file/" + s.Hash : "https://www.virustotal.com/gui/search/" + Uri.EscapeDataString(Uri.EscapeDataString(s.Link)); }
        internal static string AsText(Suspicion s) { return (s.File ?? s.Link) + "\r\n" + s.Head + "\r\n" + string.Join("\r\n", s.Signs.Select(x => "- " + x.Title + (x.Detail.Length > 0 ? ". " + x.Detail : ""))) + (s.Hash != null ? "\r\nSHA-256: " + s.Hash : ""); }

        // "file.exe:Zone.Identifier": .NET refuses such a name, so Windows opens it.
        static class Zone
        {
            [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string n, uint a, uint s, IntPtr p, uint h, uint f, IntPtr t);
            public static Stream Open(string path) { var h = CreateFileW(path + ":Zone.Identifier", 0x80000000, 7, IntPtr.Zero, 3, 0, IntPtr.Zero); if (h.IsInvalid) { h.Dispose(); return null; } return new FileStream(h, FileAccess.Read); }
        }
    }

    class SuspectDialog : CardDialog
    {
        readonly TextBox box; readonly Label says; readonly FlowLayoutPanel list; readonly Button look, scan, copy; string path; internal Suspicion Now; readonly Label name;
        internal static Func<string, System.Diagnostics.Process> Scanner = file => { string exe = Defender.Exe(); if (!Power.Armed || exe == null) return null; return System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "-Scan -ScanType 3 -File \"" + file + "\" -DisableRemediation") { UseShellExecute = false, CreateNoWindow = true }); };
        public static void Open(IWin32Window owner) { using (var d = new SuspectDialog()) d.ShowDialog(owner); }

        internal SuspectDialog() : base("Is this file or link safe?", 760)
        {
            var p = Part("A file or a link you don't trust", "Looks for the signs that give a trick away. It never opens the file or the link, and nothing is sent. To copy a link without opening it: right-click it → Copy link.");
            box = new TextBox { Width = Ui.S(430), BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.Sub, MaxLength = 4000, Margin = new Padding(0, Ui.S(4), Ui.S(10), 0), AccessibleName = L.T("Link") }; Row(p, box, Ui.Btn("Check the link", (s, e) => Check(box.Text), true), Ui.Btn("Pick a file…", async (s, e) => { using (var d = new OpenFileDialog { DereferenceLinks = false, CheckFileExists = true }) if (d.ShowDialog(this) == DialogResult.OK) await Check_(d.FileName); })); var hint = Ui.Lbl("You can also drop a file here.", Theme.Base, Theme.Muted); hint.Margin = new Padding(0, Ui.S(8), 0, 0); p.Controls.Add(hint); says = Says(p);
            box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Check(box.Text); } }; list = Part(null, null); name = new Label { UseMnemonic = false, AutoSize = true, MaximumSize = new Size(Inside, 0), Font = Theme.Bold, ForeColor = Theme.Text, BackColor = Theme.Panel }; list.Visible = false;
            look = Ui.Btn("Look it up at VirusTotal", (s, e) => { if (Now != null) UpgradeTab.Browser(Suspect.Lookup_(Now)); }); Ui.TipOn(look, L.T("Opens virustotal.com with the file's fingerprint or the link, and shows what 70 virus scanners say. The file itself isn't sent. “No matches found” means nobody asked about it before.")); scan = Ui.Btn("Scan it with Windows Security", async (s, e) => await Scan()); copy = Ui.Btn("Copy as text", (s, e) => { if (Now != null) Lookup.Copy(Suspect.AsText(Now)); }); foreach (var b in new[] { look, scan, copy }) { b.Visible = false; foot.Controls.Add(b); }
            AllowDrop = true; DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.UnicodeText) ? DragDropEffects.Copy : DragDropEffects.None; DragDrop += async (s, e) => { var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null && f.Length > 0) await Check_(f[0]); else { box.Text = e.Data.GetData(DataFormats.UnicodeText) as string ?? ""; Check(box.Text); } }; Ready();
        }
        internal string Answer { get { return says.Text; } }

        internal void Check(string text) { path = null; var s = Suspect.Link(text); if (s == null) { Now = null; list.Visible = false; look.Visible = scan.Visible = copy.Visible = false; Tell(says, Sev.Info, L.T("That isn't a link. It looks like this: www.example.com/page")); return; } Fill(s); }
        internal async Task Check_(string file)
        {
            if (Directory.Exists(file)) { Tell(says, Sev.Info, L.T("That's a folder. Pick one file in it.")); return; } Tell(says, Sev.Info, L.T("Checking…")); Suspicion s; try { s = await Task.Run(() => Suspect.File_(file)); } catch (Exception ex) { if (!closing && !IsDisposed) Tell(says, Sev.Warn, L.F("That file can't be read: {0}", ex.Message)); return; } if (closing || IsDisposed) return; path = file; Fill(s);
        }

        void Fill(Suspicion s)
        {
            Now = s; Tell(says, s.Sev == Sev.Info ? Sev.Good : s.Sev, s.Head); table.SuspendLayout(); list.SuspendLayout(); var old = list.Controls.Cast<Control>().Where(c => c != name).ToList(); list.Controls.Clear(); foreach (var c in old) c.Dispose(); name.Text = (s.File ?? s.Link).Replace("\u202E", "⟲"); if (name.Text.Length > 200) name.Text = name.Text.Substring(0, 200) + "…"; list.Controls.Add(name);
            foreach (var f in s.Signs) { list.Controls.Add(new Label { UseMnemonic = false, AutoSize = true, MaximumSize = new Size(Inside, 0), Font = Theme.Bold, ForeColor = Theme.For(f.Sev), BackColor = Theme.Panel, Text = f.Title, Margin = new Padding(0, Ui.S(10), 0, 0) }); if (f.Detail.Length > 0) list.Controls.Add(new Label { UseMnemonic = false, AutoSize = true, MaximumSize = new Size(Inside, 0), Font = Theme.Base, ForeColor = Theme.Text, BackColor = Theme.Panel, Text = f.Detail, Margin = new Padding(0, Ui.S(2), 0, 0) }); }
            list.Visible = true; look.Visible = copy.Visible = true; scan.Visible = path != null && Defender.Exe() != null; list.ResumeLayout(true); table.ResumeLayout(true);
        }

        async Task Scan() { if (path == null) return; scan.Enabled = false; Tell(says, Sev.Info, L.T("Windows Security is looking at it…")); int code = -1; try { var p = Scanner(path); if (p != null) using (p) code = await Task.Run(() => { p.WaitForExit(300000); return p.HasExited ? p.ExitCode : -1; }); } catch (Exception ex) { Util.Log("Scan of one file: " + ex.Message); } if (closing || IsDisposed) return; scan.Enabled = true; Tell(says, code == 2 ? Sev.Bad : code == 0 ? Sev.Good : Sev.Info, L.T(code == 2 ? "Windows Security found something in it. Delete it." : code == 0 ? "Windows Security found nothing in it." : "The scan didn't work. Right-click the file in File Explorer and choose “Scan with Microsoft Defender”.")); }
    }
}
