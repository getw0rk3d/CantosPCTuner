using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCTuner
{
    // "Block a program from the internet": two rules in Windows' own firewall for each program, out and in. They carry this program's
    // name, so they're easy to find in Windows too, and only those are ever deleted.
    static class NetBlock
    {
        internal const string Mark = "Cantos PC Tuner - block ", Root = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\";
        internal class Item { public string Rule, Name, Path; public bool Gone; }

        // The self-test puts stand-ins here: no rule is ever made in a test.
        internal static Func<List<string>> Rules = () => { var l = new List<string>(); using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)) using (var k = b.OpenSubKey(Root + "FirewallRules")) if (k != null) foreach (var n in k.GetValueNames()) { string v = k.GetValue(n) as string; if (v != null && v.Contains("Name=" + Mark)) l.Add(v); } return l; };
        internal static Func<string, string> Shell = args => { if (!Power.Armed) return "test"; var r = Util.Run(Util.Sys("netsh.exe"), "advfirewall firewall " + args, 30000); return r.Code == 0 ? null : (r.Out + r.Err).Trim(); };
        internal static Func<bool> Rights = () => Util.IsAdmin;
        internal static Func<bool> FirewallOn = () => new[] { "StandardProfile", "PublicProfile" }.All(p => { object v = Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry64, Root + p, "EnableFirewall"); return !(v is int) || (int)v != 0; });

        internal static List<Item> Now()
        {
            var l = new List<Item>(); foreach (var r in Rules()) { var f = r.Split('|').Select(x => x.Split(new[] { '=' }, 2)).Where(x => x.Length == 2).GroupBy(x => x[0], StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First()[1], StringComparer.OrdinalIgnoreCase); string n, a, act, on; if (!f.TryGetValue("Name", out n) || !n.StartsWith(Mark) || !f.TryGetValue("App", out a) || !f.TryGetValue("Action", out act) || act != "Block" || f.TryGetValue("Active", out on) && on == "FALSE" || l.Any(x => x.Rule == n)) continue; string p = Environment.ExpandEnvironmentVariables(a); l.Add(new Item { Rule = n, Name = Regex.Replace(n.Substring(Mark.Length), @" \[[0-9a-f]{4}\]$", ""), Path = p, Gone = !File.Exists(p) }); } return l.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        internal static Item Of(string path) { try { return Now().FirstOrDefault(x => x.Path.Equals(path ?? "", StringComparison.OrdinalIgnoreCase)); } catch (Exception ex) { Util.Log("Block: " + ex.Message); return null; } }

        // Why this one can't be blocked, or null. Windows needs its own programs for updates, sign-in and the clock; a protection program needs its updates.
        internal static string Refuse(string path)
        {
            string p = path ?? ""; if (!Regex.IsMatch(p, @"^[A-Za-z]:\\[^""|<>?*\r\n]+\.exe$", RegexOptions.IgnoreCase) || !File.Exists(p)) return L.T("Pick a program: a file that ends in .exe."); if (Backups.Inside(p, Util.W) || p.IndexOf(@"\Windows Defender", StringComparison.OrdinalIgnoreCase) >= 0 || p.IndexOf(@"\Microsoft\Edge", StringComparison.OrdinalIgnoreCase) >= 0 && p.IndexOf("WebView", StringComparison.OrdinalIgnoreCase) >= 0) return L.T("That belongs to Windows. Without the internet its updates and other programs stop working, so it isn't blocked here.");
            return p.Equals(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) ? L.T("That's this program. It only goes online when you ask for it.") : null;
        }
        // A folder with a version number is replaced by the next update, and the rule doesn't come along.
        internal static bool Moves(string path) { return Regex.IsMatch(path ?? "", @"\\(app-|v)?\d+\.\d+[\d.]*(_[^\\]*)?\\|\\WindowsApps\\", RegexOptions.IgnoreCase); }
        static string RuleFor(string name, string path) { int h = 0; foreach (char c in path.ToLowerInvariant()) h = unchecked(h * 31 + c); return Mark + Regex.Replace(name ?? "", @"[""|=\r\n\t]", "").Trim() + " [" + (h & 0xFFFF).ToString("x4") + "]"; }

        // null, or why not.
        internal static string Block(string path, string name, bool record = true)
        {
            string no = Refuse(path); if (no != null) return no; if (!Rights()) return L.T("The firewall needs administrator rights: use “Restart as administrator” at the bottom left first."); if (Of(path) != null) return null; if (string.IsNullOrEmpty(name)) name = Path.GetFileNameWithoutExtension(path); string rule = RuleFor(name, path);
            foreach (string dir in new[] { "out", "in" }) { string err = Shell("add rule name=\"" + rule + "\" dir=" + dir + " action=block program=\"" + path + "\" enable=yes profile=any"); if (err != null) { Shell("delete rule name=\"" + rule + "\""); return err; } } if (record) History.Add("Security", L.F("Blocked {0} from the internet", name), path, "fw-block", rule); return null;
        }
        internal static string Allow(string rule) { if (rule == null || !rule.StartsWith(Mark) || rule.IndexOf('"') >= 0) return "Bad history entry."; if (!Rights()) return L.T("The firewall needs administrator rights: use “Restart as administrator” at the bottom left first."); return Now().Any(x => x.Rule == rule) ? Shell("delete rule name=\"" + rule + "\"") : null; }
    }

    class NetBlockDialog : CardDialog
    {
        readonly Label says; readonly FlowLayoutPanel list; readonly Button add, one; readonly string first, firstName; internal List<NetBlock.Item> Items = new List<NetBlock.Item>(); internal static Func<IWin32Window, string> Pick = o => { using (var d = new OpenFileDialog { CheckFileExists = true, Title = L.T("Pick the program"), Filter = L.T("Programs") + "|*.exe" }) return d.ShowDialog(o) == DialogResult.OK ? d.FileName : null; };
        public static void Open(IWin32Window owner) { Open(owner, null, null); }
        internal static void Open(IWin32Window owner, string path, string name) { using (var d = new NetBlockDialog(path, name)) d.ShowDialog(owner); }

        // path: from the list of programs that used the internet; it's only blocked when the button is pressed.
        internal NetBlockDialog(string path, string name) : base("Block a program from the internet", 700)
        {
            first = path; firstName = name; var p = Part("Which program should stay offline?", "Windows' own firewall blocks it; nothing has to be installed or kept running. The program still starts, but it can't load, send or update anything. Online games and chats stop working when they're blocked."); says = Says(p);
            if (path != null) { var b = Ui.Btn(L.F("Block {0}", name), async (s, e) => await Do(first, firstName), true); b.Name = "first"; b.UseMnemonic = false; one = b; Row(p, b); }
            list = Part("Blocked now", null); add = Ui.Btn("Pick a program…", async (s, e) => { string f = Pick(this); if (f != null) await Do(f, Nice(f)); }, path == null); foot.Controls.Add(add); foot.Controls.Add(Ui.Btn("Internet use", (s, e) => { if (Owner is NetUseDialog) Close(); else NetUseDialog.Open(this); })); Ready(); Shown += async (s, e) => await Look(null, Sev.Info);
        }
        static string Nice(string f) { try { string n = System.Diagnostics.FileVersionInfo.GetVersionInfo(f).FileDescription; if (!string.IsNullOrWhiteSpace(n) && n.Trim().Length < 50) return n.Trim(); } catch (IOException) { } return Path.GetFileNameWithoutExtension(f); }
        internal string Answer { get { return says.Text; } }

        internal async Task Look(string said, Sev how)
        {
            bool on = true; List<NetBlock.Item> l = null; await Task.Run(() => { try { l = NetBlock.Now(); on = NetBlock.FirewallOn(); } catch (Exception ex) { Util.Log("Block: " + ex.Message); } }); if (closing || IsDisposed) return; Items = l ?? new List<NetBlock.Item>(); if (one != null) one.Visible = !Items.Any(x => first.Equals(x.Path, StringComparison.OrdinalIgnoreCase)); list.SuspendLayout(); foreach (var c in list.Controls.Cast<Control>().Skip(1).ToList()) { list.Controls.Remove(c); c.Dispose(); }
            foreach (var x in Items) { var i = x; var t = Ui.Lbl("", Theme.Bold, Theme.Text); t.Text = i.Name + (i.Gone ? "  (" + L.T("not there any more") + ")" : ""); t.UseMnemonic = false; t.MaximumSize = new Size(Inside, 0); t.Margin = new Padding(0, Ui.S(10), 0, 0); list.Controls.Add(t); var w = Ui.Lbl("", Theme.Base, Theme.Muted); w.Text = Words.Fit(i.Path, Theme.Base, Inside); w.UseMnemonic = false; w.MaximumSize = new Size(Inside, 0); list.Controls.Add(w); var b = Ui.Btn("Let it online again", async (s, e) => await Free(i)); b.AccessibleName = L.T("Let it online again") + ": " + i.Name; list.Controls.Add(b); }
            if (Items.Count == 0) { var n = Ui.Lbl("Nothing is blocked here.", Theme.Base, Theme.Muted); n.Margin = new Padding(0, Ui.S(6), 0, 0); list.Controls.Add(n); } list.ResumeLayout(true);
            if (said != null) Tell(says, how, said); else if (!on) Tell(says, Sev.Warn, L.T("Windows' firewall is off, or another program does its work. Then a block here has no effect: use that program's own.")); else if (!NetBlock.Rights()) Tell(says, Sev.Info, L.T("The firewall needs administrator rights: use “Restart as administrator” at the bottom left first."));
        }
        internal async Task Do(string path, string name) { add.Enabled = false; string err = await Task.Run(() => { try { return NetBlock.Block(path, name); } catch (Exception ex) { return ex.Message; } }); if (closing || IsDisposed) return; add.Enabled = true; await Look(err ?? L.F("{0} is blocked. Close it and open it again, so that it lets go of what it's connected to.", name) + (NetBlock.Moves(path) ? " " + L.T("Its folder has a version number in its name: after its next update, block it again.") : ""), err == null ? Sev.Good : Sev.Warn); }
        internal async Task Free(NetBlock.Item i)
        {
            string err = await Task.Run(() => { try { string e = NetBlock.Allow(i.Rule); if (e == null) { var h = History.Load().FirstOrDefault(x => x.UndoKind == "fw-block" && x.UndoData == i.Rule && !x.Undone); if (h != null) History.Done(h); } return e; } catch (Exception ex) { return ex.Message; } }); if (closing || IsDisposed) return; await Look(err ?? L.F("{0} may go online again.", i.Name), err == null ? Sev.Good : Sev.Warn);
        }
    }
}
