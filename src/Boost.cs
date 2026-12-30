using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCTuner
{
    // Gaming → Game boost: the background apps the person chose are closed when a game starts, and opened again when it ends.
    // Nothing is chosen at first. An app that asks something (unsaved work) stays open. What was closed is written down before
    // it's closed, with the game's number or "hand", so this program's window and its icon by the clock can both carry on with it.
    static class Boost
    {
        internal class App { public string Name, Path, Id = ""; }   // Id: a Store app's own name, which is how Windows opens it

        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr process, ref uint length, StringBuilder id);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);

        // The self-test has a stand-in for each of these, and without Power.Arm (which only the real start calls) the real ones do nothing.
        internal static Func<List<RunningApp>> Reader = () => new Running().Sample();
        internal static Func<RunningApp, int> AskClose = a => Power.Armed ? Running.Close(a) : 0;
        internal static Func<RunningApp, int> Kill = a => Power.Armed ? Running.End(a) : a.Pids.Count;
        internal static Func<App, bool> Opener = a => Power.Armed && (a.Id.Length > 0 ? Unelevated.Start(Path.Combine(Util.W, "explorer.exe"), "shell:AppsFolder\\" + a.Id) : File.Exists(a.Path) && Unelevated.Start(a.Path, ""));
        internal static Func<int> Front = () => { int pid; var h = GetForegroundWindow(); if (h == IntPtr.Zero) return 0; GetWindowThreadProcessId(h, out pid); return pid; };
        internal static Func<int, string> FileOf = Running.PathOf;
        internal static Func<List<string>> Places = GamePlaces;
        internal static int Patience = 5000;   // how long an app has to close by itself

        public static bool Auto { get { return Settings.Bool("boostAuto", false); } set { Settings.SetBool("boostAuto", value); } }

        // ---- Which apps ----

        // A game launcher stays: many games stop when it does.
        static readonly Regex Launcher = new Regex(@"^(steam|steamwebhelper|epicgameslauncher|epicwebhelper|battle\.net|agent|eadesktop|eabackgroundservice|origin|ubisoftconnect|upc|uplaywebcore|galaxyclient|riotclientservices|riotclientux|vanguard|vgtray|easyanticheat.*|beservice.*|rockstar.*|launcher|xboxpcapp|xboxpcappft|gamingservices.*|gamebar.*)$", RegexOptions.IgnoreCase);

        // Parts other programs work with, not programs of their own: closing one breaks its owner, and opened again alone it does nothing.
        static readonly Regex Piece = new Regex(@"^(java|javaw|node|python\d*|pythonw|dotnet|msedgewebview2|cefsharp.*|conhost|openconsole|cmd|powershell|pwsh|bash|sh|git|ssh|adb|qemu.*|vmmem.*|wsl.*|docker.*)$", RegexOptions.IgnoreCase);

        internal static bool Can(RunningApp a)
        {
            return a.Path != null && !a.Self && !a.Windows && a.CanEnd && a.Kind != "Security" && a.Kind != "Hardware" && !Launcher.IsMatch(Path.GetFileNameWithoutExtension(a.Path)) && !Piece.IsMatch(Path.GetFileNameWithoutExtension(a.Path)) && !IsGame(a.Path, places);
        }

        // An app that updated itself is in a folder with another number.
        internal static string Same(string path) { return Regex.Replace(Regex.Replace(path.ToLowerInvariant(), @"\\(app-)?\d[\d.]*(?=\\)", @"\*"), @"_\d[\d.]*_", "_*_"); }

        static string Pack(List<App> l) { return string.Join("\n", l.Select(a => string.Join("|", new[] { a.Name, a.Path, a.Id }.Select(Uri.EscapeDataString)))); }
        static List<App> Unpack(string s)
        {
            var l = new List<App>();
            foreach (var line in (s ?? "").Split('\n')) { var f = line.Split('|'); if (f.Length == 3 && f[1].Length > 0) try { l.Add(new App { Name = Uri.UnescapeDataString(f[0]), Path = Uri.UnescapeDataString(f[1]), Id = Uri.UnescapeDataString(f[2]) }); } catch (UriFormatException) { } }
            return l;
        }
        internal static List<App> Chosen { get { return Unpack(Settings.Get("boostApps")); } set { Settings.Set("boostApps", value.Count == 0 ? null : Pack(value)); } }

        internal static App Of(RunningApp a)
        {
            var r = new App { Name = a.Name, Path = a.Path };
            if (a.Path.IndexOf(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase) < 0) return r;
            foreach (int pid in a.Pids)
            {
                IntPtr h = OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) continue;
                try { uint n = 300; var s = new StringBuilder((int)n); if (GetApplicationUserModelId(h, ref n, s) == 0) { r.Id = s.ToString(); break; } } finally { CloseHandle(h); }
            }
            return r;
        }

        // ---- What is a game ----

        static List<string> places = new List<string>(); static DateTime placesAt = DateTime.MinValue;

        // The folders the launchers installed games in, and the programs Windows itself treats as games.
        internal static List<string> GamePlaces()
        {
            var l = Games.List().Select(g => g.Folder).Where(f => !string.IsNullOrEmpty(f) && f.TrimEnd('\\').Count(c => c == '\\') >= 2).Select(f => f.TrimEnd('\\') + "\\").ToList();
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children"))
                    if (k != null) foreach (var n in k.GetSubKeyNames()) using (var c = k.OpenSubKey(n)) { var p = c == null ? null : c.GetValue("MatchedExeFullPath") as string; if (!string.IsNullOrEmpty(p)) l.Add(p); }
            }
            catch (Exception ex) { Util.Log("Game boost: " + ex.Message); }
            return l;
        }

        internal static bool IsGame(string path, List<string> places)
        {
            return path != null && places.Any(p => p.EndsWith("\\") ? path.StartsWith(p, StringComparison.OrdinalIgnoreCase) : path.Equals(p, StringComparison.OrdinalIgnoreCase)) && !Launcher.IsMatch(Path.GetFileNameWithoutExtension(path));
        }

        // ---- Closing and opening ----

        static readonly object gate = new object();
        static string FilePath { get { return Path.Combine(Util.AppDir, "boost.txt"); } }
        static int game, seen, gone, busy;

        internal static List<App> Closed { get { try { return File.Exists(FilePath) ? Unpack(File.ReadAllText(FilePath, Encoding.UTF8)) : new List<App>(); } catch (IOException) { return new List<App>(); } } }
        static void Keep(List<App> l, string why) { if (l.Count == 0) { File.Delete(FilePath); return; } Directory.CreateDirectory(Util.AppDir); File.WriteAllText(FilePath, why + "\n" + Pack(l), Encoding.UTF8); }
        static string Why { get { try { return File.ReadAllLines(FilePath, Encoding.UTF8).FirstOrDefault() ?? ""; } catch (IOException) { return "hand"; } } }
        internal static bool Active { get { return game != 0 || File.Exists(FilePath); } }
        internal static void Forget() { game = seen = gone = 0; }   // the self-test starts afresh

        // pid: the game's, or 0 when the person pressed the button. Returns what happened, in a sentence.
        public static string Begin(int pid)
        {
            lock (gate)
            {
                var want = Chosen.Select(a => Same(a.Path)).ToList(); Func<List<RunningApp>> find = () => Reader().Where(a => Can(a) && want.Contains(Same(a.Path))).ToList();
                var run = find(); if (pid != 0) { game = pid; gone = 0; } string why = pid != 0 ? pid.ToString() : "hand";
                if (run.Count == 0) return Say(L.T("None of the chosen apps is running."));
                var l = Closed; foreach (var a in run) if (l.All(x => Same(x.Path) != Same(a.Path))) l.Add(Of(a));
                Keep(l, why); foreach (var a in run) AskClose(a);
                var left = find(); for (int t = 0; t < Patience && left.Count > 0; t += 500) { Thread.Sleep(Math.Min(500, Patience)); left = find(); }
                var stay = new List<string>();
                foreach (var a in left) if (a.HasWindow || Kill(a) > 0) { stay.Add(a.Name); l.RemoveAll(x => Same(x.Path) == Same(a.Path)); }   // it asks something: the person decides
                Keep(l, why); var shut = run.Where(a => !stay.Contains(a.Name)).Select(a => a.Name).ToList();
                return Say((shut.Count > 0 ? L.F("Closed: {0}.", string.Join(", ", shut)) : L.T("Nothing was closed.")) + (stay.Count > 0 ? " " + L.F("Stayed open: {0}.", string.Join(", ", stay)) : ""));
            }
        }

        public static string End()
        {
            lock (gate)
            {
                game = seen = gone = 0; var l = Closed; if (l.Count == 0) return Say(L.T("Nothing to open again."));
                var on = Reader().Where(a => a.Path != null).Select(a => Same(a.Path)).ToList(); var bad = new List<string>(); var ok = new List<string>();
                foreach (var a in l) if (on.Contains(Same(a.Path))) continue; else if (Opener(a)) ok.Add(a.Name); else bad.Add(a.Name);
                File.Delete(FilePath);
                return Say((ok.Count > 0 ? L.F("Opened again: {0}.", string.Join(", ", ok)) : L.T("They were open already.")) + (bad.Count > 0 ? " " + L.F("Couldn't open: {0}.", string.Join(", ", bad)) : ""));
            }
        }

        static string Say(string s) { Settings.Set("boostLast", DateTime.Now.ToString("g", L.Culture) + ": " + s); Util.Log("Game boost: " + s); return s; }

        // Every few seconds while the program or its icon by the clock runs.
        internal static void Tick()
        {
            if (Interlocked.Exchange(ref busy, 1) == 1) return;
            try
            {
                if (game != 0)
                {
                    if (FileOf(game) != null) gone = 0; else if (++gone >= 2) End();   // twice: some games start themselves again
                    return;
                }
                bool left = File.Exists(FilePath); if (!Auto && !left) return;
                if (left && File.GetLastWriteTime(FilePath) < DateTime.Now.AddMilliseconds(-Uptime())) { File.Delete(FilePath); left = false; }   // the PC restarted since: they started with it, or not
                if (left) { int was; if (!int.TryParse(Why, out was)) return; if (IsGame(FileOf(was), Places())) { game = was; gone = 0; } else End(); return; }   // by hand: until the button is pressed. Closed for a game by another copy: carry on with it
                if (Auto && (DateTime.UtcNow - placesAt).TotalMinutes > 60) { places = Places(); placesAt = DateTime.UtcNow; }
                int pid = Front(); bool play = Auto && pid != 0 && IsGame(FileOf(pid), places);
                if (!play) { seen = 0; return; }
                if (seen != pid) { seen = pid; return; }   // in front twice in a row: not a window that only flashes by
                seen = 0; Begin(pid);
            }
            catch (Exception ex) { Util.Log("Game boost: " + ex); }
            finally { Interlocked.Exchange(ref busy, 0); }
        }
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        static double Uptime() { return GetTickCount64(); }
        internal static void LookAgain() { placesAt = DateTime.MinValue; }
    }

    // Gaming → Game boost.
    class BoostDialog : ListDialog
    {
        readonly CheckBox auto; readonly Button now, back; bool filling;

        public static void Open(IWin32Window owner) { using (var d = new BoostDialog()) d.ShowDialog(owner); }

        internal BoostDialog() : this(Ui.Chk("Do this by itself when a game starts, and open them again after it", Boost.Auto)) { }
        BoostDialog(CheckBox auto) : base("Game boost", 760, 600,
            "Tick the apps that may close while you play: chat, music, cloud and update programs. They use memory, internet and processor time that a game can use.",
            "An app that asks you to save something stays open. Game launchers, security programs and Windows' own parts aren't listed. By itself, it works while Cantos PC Tuner or its icon by the clock is running.", Strip(auto))
        {
            this.auto = auto; auto.CheckedChanged += (s, e) => { Boost.Auto = auto.Checked; Boost.LookAgain(); Note(); };
            Ui.CheckCol(grid, false); Ui.Col(grid, "App", 37); Ui.Col(grid, "Kind", 26); var m = Ui.Col(grid, "Memory", 14); m.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight; Ui.Col(grid, "", 23);
            grid.CurrentCellDirtyStateChanged += (s, e) => { if (grid.IsCurrentCellDirty) grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            grid.CellValueChanged += (s, e) => { if (!filling && e.ColumnIndex == 0 && e.RowIndex >= 0) { Boost.Chosen = grid.Rows.Cast<DataGridViewRow>().Where(r => r.Cells[0].Value is bool && (bool)r.Cells[0].Value).Select(r => (Boost.App)r.Tag).ToList(); Note(); } };
            now = Ui.Btn("Close them now", async (s, e) => await Do(true), true); back = Ui.Btn("Open them again", async (s, e) => await Do(false)); foot.Controls.Add(now); foot.Controls.Add(back);
            Shown += async (s, e) => await Fill();
        }

        void Note()
        {
            int n = Boost.Chosen.Count, shut = Boost.Closed.Count; now.Enabled = n > 0 && !busy; back.Enabled = shut > 0 && !busy; if (busy) return;
            string last = Settings.Get("boostLast");
            if (n == 0) Tell(auto.Checked ? Sev.Warn : Sev.Info, L.T("Nothing is ticked yet, so nothing is closed."));
            else Tell(auto.Checked ? Sev.Good : Sev.Info, (auto.Checked ? L.F("On: {0} when a game starts.", L.Plural(n, "app closes", "apps close")) : L.T("Off: use the button below before you play.")) + (last != null ? " " + L.F("Last time, {0}", last) : ""));
        }
        bool busy;

        internal async Task Fill()
        {
            Tell(Sev.Info, L.T("Looking at what's running…")); var chosen = Boost.Chosen;
            var l = await Task.Run(() => Boost.Reader().Where(Boost.Can).Select(a => new { A = a, Me = Boost.Of(a) }).ToList()); if (closing || IsDisposed) return;
            filling = true; grid.Rows.Clear(); var have = new HashSet<string>();
            Action<Boost.App, string, string, string> add = (a, kind, mem, note) => { if (!have.Add(Boost.Same(a.Path))) return; int i = grid.Rows.Add(chosen.Any(c => Boost.Same(c.Path) == Boost.Same(a.Path)), a.Name, kind, mem, note); grid.Rows[i].Tag = a; grid.Rows[i].Cells[1].ToolTipText = a.Path; };
            foreach (var x in l.OrderByDescending(x => chosen.Any(c => Boost.Same(c.Path) == Boost.Same(x.Me.Path))).ThenByDescending(x => x.A.Memory)) add(x.Me, L.T(x.A.HasWindow ? "Open app" : string.IsNullOrEmpty(x.A.Kind) ? "Background app" : x.A.Kind), Util.Size(x.A.Memory), "");
            foreach (var c in chosen) add(c, "", "", L.T("not running now"));
            filling = false; Note();
        }

        internal async Task Do(bool close)
        {
            if (busy) return; busy = true; Note(); Tell(Sev.Info, L.T(close ? "Closing them…" : "Opening them again…"));
            string said = await Task.Run(() => { try { return close ? Boost.Begin(0) : Boost.End(); } catch (Exception ex) { Util.Log("Game boost: " + ex); return ex.Message; } });
            busy = false; if (closing || IsDisposed) return; await Fill(); if (!closing && !IsDisposed) Tell(Sev.Info, said);
        }
    }
}
