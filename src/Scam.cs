using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // A program somebody else can see and steer this PC with.
    class RemoteTool { public string Name, Path; public bool Runs, Installed, Loose; public DateTime? Since; public InstalledProgram Program; }

    // "I think I was scammed": what to do first, in the right order, and which programs for remote control are on the PC. They're
    // honest programs, but the ones that callers "from Microsoft" have people install. Only looks: taking one off happens under Programs.
    static class Scam
    {
        // name, how its entry in the list of programs looks, how its files are called.
        internal static readonly string[][] Tools =
        {
            new[] { "AnyDesk", "^anydesk", "^anydesk" }, new[] { "TeamViewer", "^teamviewer", "^teamviewer(?!.*update)" }, new[] { "UltraViewer", "^ultraviewer", "^ultraviewer" }, new[] { "ScreenConnect (ConnectWise)", "screenconnect|connectwise control", "^screenconnect|^connectwisecontrol" },
            new[] { "RustDesk", "^rustdesk", "^rustdesk" }, new[] { "HopToDesk", "^hoptodesk", "^hoptodesk" }, new[] { "LogMeIn", "^logmein(?! hamachi)", "^logmein|^lmi_rescue|^lmiguardian|^support-logmeinrescue" }, new[] { "GoTo", "^gotoassist|^gotomypc|^goto resolve|^goto opener", "^g2a|^g2comm|^gotoassist|^gotomypc|^goto-?resolve" },
            new[] { "Splashtop", "^splashtop", "^srserver|^srmanager|^srservice|^splashtop" }, new[] { "Supremo", "^supremo", "^supremo" }, new[] { "Zoho Assist", "^zoho assist|zohomeeting", "^za_connect|^zaservice|^zohomeeting|^zohours" }, new[] { "Chrome Remote Desktop", "^chrome remote desktop", "^remoting_host" },
            new[] { "Remote Utilities", "^remote utilities", "^rutserv|^rfusclient" }, new[] { "NetSupport", "^netsupport", "^client32$|^pcicfgui" }, new[] { "SimpleHelp", "^simplehelp|^jwrapper", "^simplehelp|^remote access(?: service)?$" }, new[] { "Atera", "^ateraagent|^atera", "^ateraagent" }, new[] { "Action1", "^action1", "^action1" },
            new[] { "AweSun", "^awesun|^aweray", "^awesun|^aweray" }, new[] { "Ammyy Admin", "^ammyy", "^aa_v\\d|^ammyy" }, new[] { "DWService", "^dwagent|^dwservice", "^dwag" }, new[] { "Getscreen.me", "^getscreen", "^getscreen" }, new[] { "FixMe.IT", "^fixme", "^fixme\\.?it|^tiexpert|^ticlient" }, new[] { "ISL Online", "^isl (?:light|online|alwayson)", "^isllight|^islalwayson" },
            new[] { "BeyondTrust (Bomgar)", "bomgar|^beyondtrust remote", "^bomgar" }, new[] { "Dameware", "^dameware", "^dwrcs|^dameware" }, new[] { "Radmin", "^radmin (?!vpn)", "^rserver3|^radmin(?!vpn)" }, new[] { "VNC", "^(?:realvnc|tightvnc|ultravnc|tigervnc|vnc )", "^vncserver|^winvnc|^tvnserver|^uvnc" }, new[] { "Iperius Remote", "^iperius ?remote", "^iperiusremote" }, new[] { "NinjaRemote", "^ninjaone|^ninjarmm", "^ninjarmm|^ncstreamer" }, new[] { "Level", "^level(?: agent)?$", "^level$|^level-windows" }, new[] { "Syncro", "^syncro", "^syncro" }, new[] { "Parsec", "^parsec$", "^parsecd$|^pservice$" }
        };
        static string Of(string text, int col) { text = (text ?? "").Trim(); if (text.Length == 0) return null; var t = Tools.FirstOrDefault(x => Regex.IsMatch(text, x[col], RegexOptions.IgnoreCase)); return t == null ? null : t[0]; }
        internal static string ByProgram(string name) { return Of(name, 1); }
        internal static string ByFile(string file) { try { return Of(Path.GetFileNameWithoutExtension(file ?? ""), 2); } catch (ArgumentException) { return null; } }

        // Installed, running now, or lying among the downloads (most of them run without being installed).
        internal static List<RemoteTool> Find(List<InstalledProgram> programs, IEnumerable<string> running, IEnumerable<string> folders)
        {
            var l = new List<RemoteTool>(); Func<string, RemoteTool> of = n => { var t = l.FirstOrDefault(x => x.Name == n); if (t == null) l.Add(t = new RemoteTool { Name = n }); return t; };
            foreach (var p in programs) { string n = ByProgram(p.Name); if (n == null) continue; var t = of(n); t.Installed = true; t.Program = t.Program ?? p; var at = p.KeyTime ?? p.Installed; if (at.HasValue && (t.Since == null || at > t.Since)) t.Since = at; }
            foreach (var r in running) { string n = ByFile(r); if (n != null) { var t = of(n); t.Runs = true; if (t.Path == null && r.IndexOf('\\') > 0) t.Path = r; } }
            foreach (var dir in folders) { try { foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.*").Where(x => x.Extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) || x.Extension.Equals(".msi", StringComparison.OrdinalIgnoreCase) || x.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))) { string n = ByFile(f.Name); if (n == null) continue; var t = of(n); t.Loose = true; if (t.Path == null) t.Path = f.FullName; if (t.Since == null) t.Since = f.CreationTime; } } catch (Exception ex) { Util.Log("Scam: " + ex.Message); } }
            return l.OrderByDescending(x => x.Runs).ThenByDescending(x => x.Since ?? DateTime.MinValue).ToList();
        }
        internal static Func<List<RemoteTool>> Read = () =>
        {
            var run = new List<string>(); foreach (var p in Process.GetProcesses()) using (p) { string path = null; try { path = p.MainModule.FileName; } catch (Exception) { } run.Add(path ?? p.ProcessName + ".exe"); }
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); return Find(Programs.List(), run, new[] { System.IO.Path.Combine(home, "Downloads"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), System.IO.Path.GetTempPath() }.Where(Directory.Exists));
        };
        // Programs that came in the last days, whatever they are.
        internal static Func<List<InstalledProgram>> Fresh = () => New(Programs.List(), DateTime.Now);
        internal static List<InstalledProgram> New(List<InstalledProgram> all, DateTime now) { return all.Where(p => p.Installed.HasValue && (now.Date - p.Installed.Value.Date).TotalDays <= 3 && ByProgram(p.Name) == null).OrderByDescending(p => p.Installed).Take(8).ToList(); }

        // Where it's reported. Only addresses of the authorities themselves; elsewhere the police.
        static readonly string[][] Offices = { new[] { "US", "https://reportfraud.ftc.gov", "ReportFraud.ftc.gov" }, new[] { "CA", "https://antifraudcentre-centreantifraude.ca", "Canadian Anti-Fraud Centre" }, new[] { "AU", "https://www.scamwatch.gov.au", "Scamwatch" }, new[] { "ES", "https://www.incibe.es", "INCIBE (017)" } };
        internal static string Land = null; static string Here() { if (Land != null) return Land; try { return RegionInfo.CurrentRegion.TwoLetterISORegionName; } catch (ArgumentException) { return ""; } }

        internal static readonly string[][] Happened =
        {
            new[] { "in", "Somebody was on my PC, or I installed something they told me to" }, new[] { "paid", "I paid, or gave the details of my card or bank" }, new[] { "gift", "I bought gift cards, or sent crypto or cash" }, new[] { "word", "I gave a password or a code from a text message" },
            new[] { "file", "I opened a file or ran something" }, new[] { "page", "A page says the PC is infected and shows a phone number" }, new[] { "id", "I gave my social security number or a picture of my ID" }
        };

        // What to do, the most urgent first. what: what happened, from the list above.
        internal static List<HandStep> Steps(HashSet<string> what, List<RemoteTool> tools)
        {
            var l = new List<HandStep>(); Action<string, string, string, string, Action<IWin32Window>> add = (id, t, d, b, o) => l.Add(new HandStep { Id = id, Title = L.T(t), Text = d, Button = b, Open = o }); bool all = what.Count == 0; Func<string, bool> did = x => all || what.Contains(x);
            if (did("in")) add("cut", "Take the PC off the internet", L.T("Pull the network cable out, or turn the Wi-Fi off. Hang up if they're still on the phone. Whoever is on the PC is gone at that moment. Read on with your phone, or print these steps first."), null, null);
            if (did("page")) add("page", "Close the page. The PC is most likely fine", L.T("Real warnings from Windows never show a phone number. Press Alt + F4. If the page fills the screen and won't go, press Ctrl + Alt + Del → Task Manager and end the browser. When it asks to bring the pages back, say no."), null, null);
            if (did("paid")) add("bank", "Call your bank now", L.T("Use the number on the back of your card, never one they gave you. Say it was fraud. Have the card blocked and the payment stopped or called back: in the first hours that often works. If they saw your online banking, have that blocked too."), null, null);
            if (did("gift")) add("gift", "Gift cards, crypto or cash", L.T("Gift cards: call the maker of the card with the card and the receipt in your hand. Sometimes the money is still on it. Crypto: tell the exchange you sent it from. Cash by mail: call the delivery service and ask them to stop it."), "Who to call for each card", o => UpgradeTab.Browser("https://consumer.ftc.gov/articles/avoiding-and-reporting-gift-card-scams"));
            if (did("word") || did("in")) add("words", "Change your passwords, on another device", L.T("Use your phone or another PC, because this one may still be watched. First your email: with it, all the others can be reset. Then the bank, then Amazon, PayPal and the like. Turn on two-step sign-in, and choose “Sign out everywhere” where there is one."), null, null);
            if (did("id")) add("id", "Protect your name", Here() == "US" ? L.T("Freeze your credit at Equifax, Experian and TransUnion. It's free, and nobody can open an account in your name then. IdentityTheft.gov makes a plan for you.") : L.T("Tell the police, and ask your bank how to block new accounts in your name. Have the ID card or passport you showed replaced."), Here() == "US" ? "IdentityTheft.gov" : null, Here() == "US" ? (Action<IWin32Window>)(o => UpgradeTab.Browser("https://www.identitytheft.gov")) : null);
            if (did("in")) add("off", "Take their program off the PC", tools.Count > 0 ? L.F("Found here: {0}. If you don't use it yourself, uninstall it under Programs. Look at what else was installed on that day, too.", string.Join(", ", tools.Select(t => t.Name))) : L.T("None of the known programs for remote control was found. Look under Programs at what was installed on that day, and uninstall what you don't know."), "Programs", o => StepsDialog.Leave(o, "programs:0", tools.Count > 0 && tools[0].Program != null ? tools[0].Program.Name : null));
            if (did("in") || did("file")) { add("scan", "Let Windows look for viruses before it starts", L.T("In Windows Security: Virus & threat protection → Scan options → “Microsoft Defender Antivirus (offline scan)” → Scan now. The PC restarts, and it takes 15 minutes. It finds things that hide while Windows runs."), "Open Windows Security", o => Util.Open("windowsdefender://threat")); add("doors", "Check for doors left open", L.T("The security check shows whether the virus scanner, the firewall or remote access was changed. “What changed?” on the Overview shows what's new on the PC and what starts with Windows since then."), "Open Security", o => StepsDialog.Leave(o, "security:0")); }
            var office = Offices.FirstOrDefault(x => x[0] == Here()); add("tell", "Report it", office != null ? L.F("At {0}, and to the police if you lost money: the bank often asks for the report. Write down names, phone numbers and times while you still know them, and keep the messages.", office[2]) : L.T("To the police, also online in many places: the bank often asks for the report. Write down names, phone numbers and times while you still know them, and keep the messages."), office != null ? "Open the page" : null, office != null ? (Action<IWin32Window>)(o => UpgradeTab.Browser(office[1])) : null);
            add("again", "Beware of the second one", L.T("Soon somebody may call or write who can “get your money back”, for a fee. That's the same people again. No bank, police or Microsoft ever asks for money, codes or access to your PC for that."), null, null);
            if (did("in")) add("fresh", "If you want to be completely sure", L.T("If they were on the PC for a while or it holds important things, copy your files away and install Windows fresh. That's the only way to know that nothing is left. “Rescue USB stick” shows how to make the stick."), "Rescue USB stick", o => RescueStick.Open(o)); return l;
        }
    }

    class ScamDialog : CardDialog
    {
        internal readonly List<CheckBox> Ticks = new List<CheckBox>(); readonly FlowLayoutPanel found; internal List<RemoteTool> Tools = new List<RemoteTool>(); readonly Label says; readonly List<Control> rows = new List<Control>();
        public static void Open(IWin32Window owner) { using (var d = new ScamDialog(true)) d.ShowDialog(owner); }

        internal ScamDialog(bool start) : base("I think I was scammed", 720)
        {
            var now = Part("Is somebody on the PC right now?", null); var l = Ui.Lbl(L.T("Pull the network cable or turn the Wi-Fi off, and hang up. That throws them out at once. Everything else can wait a minute."), Theme.Bold, Theme.Bad); l.MaximumSize = new Size(Inside, 0); l.Margin = new Padding(0, Ui.S(4), 0, 0); now.Controls.Add(l);
            var p = Part("What happened?", L.T("It happens to clever people every day, and it's not your fault. Tick what fits, then go through the steps. The most urgent ones come first. Nothing you tick leaves this PC."));
            foreach (var h in Scam.Happened) { var c = Tick(h[1], false); c.Tag = h[0]; c.Margin = new Padding(0, Ui.S(8), 0, 0); Ticks.Add(c); p.Controls.Add(c); }
            Row(p, Ui.Btn("What do I do now?", (s, e) => { using (var d = Next()) d.ShowDialog(this); }, true));
            found = Part("Can somebody get in from outside?", L.T("Programs that let others see and steer this PC. They're honest programs, and maybe you use one yourself. If you don't know it, or it came on that day, take it off.")); says = Says(found);
            Ready(); if (start) Shown += async (s, e) => await Fill();
        }

        internal HashSet<string> What { get { return new HashSet<string>(Ticks.Where(t => t.Checked).Select(t => (string)t.Tag)); } }
        internal StepsDialog Next()
        {
            var facts = Tools.Where(t => What.Count == 0 || What.Contains("in")).Take(4).Select(t => new Finding(t.Runs ? Sev.Warn : Sev.Info, "Security", L.F(t.Runs ? "{0} is running" : "{0} is on this PC", t.Name), t.Since.HasValue ? L.F("Installed or updated on {0}.", t.Since.Value.ToString("d", L.Culture)) : "", null)).ToList();
            return new StepsDialog("I think I was scammed: what to do", "scamSteps", L.T("From the top: the most urgent first. Each button only opens the right place. Print the steps, or read them on your phone, before you take the PC off the internet."), facts, Scam.Steps(What, Tools));
        }

        internal async Task Fill()
        {
            Tell(says, Sev.Info, L.T("Checking…")); List<InstalledProgram> fresh = new List<InstalledProgram>(); try { Tools = await Task.Run(() => Scam.Read()); fresh = await Task.Run(() => Scam.Fresh()); } catch (Exception ex) { Util.Log("Scam: " + ex.Message); } if (closing || IsDisposed) return;
            table.SuspendLayout(); foreach (var r in rows) { found.Controls.Remove(r); r.Dispose(); } rows.Clear(); int n = Tools.Count, run = Tools.Count(t => t.Runs);
            Tell(says, n == 0 ? Sev.Good : run > 0 ? Sev.Warn : Sev.Info, n == 0 ? L.F("None of the {0} best-known ones is on this PC.", Scam.Tools.Length) : L.F(n == 1 ? "{0} program was found" : "{0} programs were found", n) + (run > 0 ? ", " + L.F(run == 1 ? "{0} is running now" : "{0} are running now", run) : "") + ".");
            foreach (var t in Tools)
            {
                var tool = t; string say = string.Join("  ·  ", new[] { t.Runs ? L.T("running now") : null, t.Installed ? L.T("installed") : L.T("not installed, only the file"), t.Since.HasValue ? L.F("installed or updated on {0}", t.Since.Value.ToString("d", L.Culture)) : null }.Where(x => x != null)); var a = Ui.Lbl(t.Name + "  ·  " + say, Theme.Base, t.Runs ? Theme.Warn : Theme.Text); a.MaximumSize = new Size(Inside, 0); a.Margin = new Padding(0, Ui.S(8), 0, 0); Put(a);
                var b = t.Installed ? Ui.Btn("Show it under Programs", (s, e) => StepsDialog.Leave(this, "programs:0", tool.Program == null ? tool.Name : tool.Program.Name)) : t.Path != null ? Ui.Btn("Show the file", (s, e) => Util.ShowInExplorer(tool.Path)) : null; if (b != null) { b.Margin = new Padding(0, Ui.S(4), 0, 0); Put(b); }
            }
            if (fresh.Count > 0) { var a = Ui.Lbl(L.F("Installed in the last 3 days: {0}.", string.Join(", ", fresh.Select(x => x.Name))), Theme.Base, Theme.Muted); a.MaximumSize = new Size(Inside, 0); a.Margin = new Padding(0, Ui.S(10), 0, 0); Put(a); } table.ResumeLayout(true);
        }
        void Put(Control c) { rows.Add(c); found.Controls.Add(c); }
        internal string Answer { get { return says.Text; } }
    }
}
