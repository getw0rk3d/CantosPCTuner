using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // A folder with saved games. Root: which of the known places it's in; Rel: the path from there. A copy keeps those two, so it
    // can go back on another PC with another user name.
    class SaveSet
    {
        public string Name, Root, Rel, Path_; public long Bytes; public int Files; public DateTime Last;
        public System.Text.RegularExpressions.Regex Only;   // take only these files
        public string Text, File_;                          // not a folder but a page made here: what's in it, and its name in the copy
    }

    static class GameSaves
    {
        internal const long Largest = 2L << 30;   // a folder over 2 GB isn't saved games only

        // The places where games keep them. The self-test puts others here.
        internal static Func<Dictionary<string, string>> Roots = () =>
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); var d = new Dictionary<string, string> { { "Saved Games", Path.Combine(home, "Saved Games") }, { "Documents", docs }, { "Local", local }, { "LocalLow", Path.Combine(home, @"AppData\LocalLow") }, { "Roaming", Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) } };
            object v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null); if (v != null) d["Steam"] = Path.Combine(Path.GetFullPath(Convert.ToString(v)), "userdata"); return d;
        };

        static readonly Regex notGame = new Regex(@"^(?:Microsoft|Google|Mozilla|Adobe|Apple|Packages|Temp|NVIDIA.*|AMD|Intel|Programs|Unity|UnityHub|Sentry.*|Epic.*|EpicGamesLauncher|UnrealEngine.*|CrashReportClient|CEF|D3DSCache|PlaceholderTileLogoFolder|Oracle|Sun|Discord|Spotify|Zoom|Razer|Logitech|Corsair|ASUS|MSI|Dropbox|OneDrive|desktop\.ini)$", RegexOptions.IgnoreCase);

        static IEnumerable<string> Dirs(string p) { try { return Directory.Exists(p) ? Directory.GetDirectories(p).Where(d => (File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0) : Enumerable.Empty<string>(); } catch (Exception) { return Enumerable.Empty<string>(); } }

        // steam: the names of games by their number in Steam.
        public static List<SaveSet> Find(Dictionary<string, string> steam, CancellationToken stop)
        {
            var l = new List<SaveSet>(); var roots = Roots(); Action<string, string, string> add = (root, path, name) => { stop.ThrowIfCancellationRequested(); var s = Measure(root, roots[root], path, name); if (s != null && !l.Any(x => (path + "\\").StartsWith(x.Path_ + "\\", StringComparison.OrdinalIgnoreCase))) l.Add(s); }; string r;
            if (roots.TryGetValue("Saved Games", out r)) foreach (var d in Dirs(r)) add("Saved Games", d, Path.GetFileName(d));
            if (roots.TryGetValue("Documents", out r)) { foreach (var d in Dirs(Path.Combine(r, "My Games"))) add("Documents", d, Path.GetFileName(d)); foreach (var d in Dirs(Path.Combine(r, "Rockstar Games"))) add("Documents", d, Path.GetFileName(d)); foreach (var d in Dirs(r)) if (Path.GetFileName(d) != "My Games" && Path.GetFileName(d) != "Rockstar Games") foreach (var s in Dirs(d).Where(IsSaves)) add("Documents", s, Path.GetFileName(d)); }
            if (roots.TryGetValue("Local", out r)) foreach (var d in Dirs(r).Where(d => !notGame.IsMatch(Path.GetFileName(d)))) { string s = Path.Combine(d, @"Saved\SaveGames"); if (Directory.Exists(s)) add("Local", s, Path.GetFileName(d)); else foreach (var x in Dirs(d).Take(40)) { if (IsSaves(x)) add("Local", x, Path.GetFileName(d)); else { s = Path.Combine(x, @"Saved\SaveGames"); if (Directory.Exists(s)) add("Local", s, Path.GetFileName(x)); } } }
            if (roots.TryGetValue("LocalLow", out r)) foreach (var m in Dirs(r).Where(d => !notGame.IsMatch(Path.GetFileName(d)))) foreach (var d in Dirs(m)) if (Files(d, 4).Any(f => Saves.IsMatch(Path.GetFileName(f))) || Dirs(d).Any(IsSaves)) add("LocalLow", d, Path.GetFileName(d));
            if (roots.TryGetValue("Roaming", out r)) foreach (var d in Dirs(r).Where(d => !notGame.IsMatch(Path.GetFileName(d)))) { if (Path.GetFileName(d) == ".minecraft") { string s = Path.Combine(d, "saves"); if (Directory.Exists(s)) add("Roaming", s, "Minecraft"); } else foreach (var x in Dirs(d).Take(40).Where(IsSaves)) add("Roaming", x, Path.GetFileName(d)); }
            if (roots.TryGetValue("Steam", out r)) foreach (var u in Dirs(r).Where(u => Regex.IsMatch(Path.GetFileName(u), @"^\d+$"))) foreach (var g in Dirs(u).Where(g => Regex.IsMatch(Path.GetFileName(g), @"^\d+$"))) { string s = Path.Combine(g, "remote"), name; if (Directory.Exists(s)) add("Steam", s, steam != null && steam.TryGetValue(Path.GetFileName(g), out name) ? name : L.F("Steam game {0}", Path.GetFileName(g))); }
            return l.OrderByDescending(x => x.Last).ToList();
        }

        static readonly Regex Saves = new Regex(@"\.(?:sav|save|savegame|sgd|slot|es3)$|^(?:save|slot|profile|player)[\w-]*\.(?:dat|json|bin|xml)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static bool IsSaves(string dir) { return Regex.IsMatch(Path.GetFileName(dir), @"^(?:saves?|save ?games?|savedata|save ?data|saved ?games?|save_games|profiles?)$", RegexOptions.IgnoreCase); }
        static IEnumerable<string> Files(string dir, int deep) { string[] f; try { f = Directory.GetFiles(dir); } catch (Exception) { yield break; } foreach (var x in f) yield return x; if (deep > 1) foreach (var d in Dirs(dir)) foreach (var x in Files(d, deep - 1)) yield return x; }

        internal static SaveSet Measure(string root, string from, string path, string name, Regex only = null)
        {
            var s = new SaveSet { Name = name, Root = root, Path_ = path, Only = only, Rel = path.Substring(from.TrimEnd('\\').Length).Trim('\\') }; foreach (var f in Files(path, 8)) { if (only != null && !only.IsMatch(f)) continue; try { var i = new FileInfo(f); s.Bytes += i.Length; s.Files++; if (i.LastWriteTime > s.Last) s.Last = i.LastWriteTime; } catch (IOException) { } if (s.Files > 20000 || s.Bytes > Largest) return null; } return s.Files == 0 ? null : s;
        }

        // ---- Copy and put back ----

        // A zip with every file under "<place>/<path>". What can't be read (a game that runs) is skipped and counted.
        public static string Copy(List<SaveSet> l, string zip, Action<int> done, CancellationToken stop, out int skipped)
        {
            skipped = 0; string part = zip + ".part"; int n = 0, all = Math.Max(1, l.Sum(x => x.Files));
            try
            {
                using (var z = ZipFile.Open(part, ZipArchiveMode.Create)) foreach (var s in l) { if (s.Text != null) { using (var to = new StreamWriter(z.CreateEntry(s.File_).Open(), new System.Text.UTF8Encoding(false))) to.Write(s.Text); if (done != null) done(++n * 100 / all); continue; } foreach (var f in Files(s.Path_, 8)) { stop.ThrowIfCancellationRequested(); if (s.Only != null && !s.Only.IsMatch(f)) continue; string inside = s.Root + "/" + (s.Rel + "\\" + f.Substring(s.Path_.Length).TrimStart('\\')).Replace('\\', '/'); try { using (var from = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { var e = z.CreateEntry(inside, CompressionLevel.Fastest); e.LastWriteTime = File.GetLastWriteTime(f); using (var to = e.Open()) from.CopyTo(to); } } catch (IOException) { skipped++; } catch (UnauthorizedAccessException) { skipped++; } if (done != null) done(++n * 100 / all); } }
                if (File.Exists(zip)) File.Delete(zip); File.Move(part, zip); return null;
            }
            catch (OperationCanceledException) { Gone(part); return L.T("Stopped. Nothing was kept."); } catch (Exception ex) { Gone(part); Util.Log("Saved games: " + ex.Message); return ex.Message; }
        }
        static void Gone(string f) { try { if (File.Exists(f)) File.Delete(f); } catch (IOException) { } }

        // Where a file of the copy belongs. Null: not one of the known places, or a path that tries to leave them.
        internal static string Target(string inside, Dictionary<string, string> roots)
        {
            var m = Regex.Match(inside ?? "", @"^([^/\\]+)/(.+[^/\\])$"); string root; if (!m.Success || !roots.TryGetValue(m.Groups[1].Value, out root) || m.Groups[2].Value.IndexOf(':') >= 0) return null; string full; try { full = Path.GetFullPath(Path.Combine(root, m.Groups[2].Value.Replace('/', '\\'))); } catch (Exception) { return null; }
            if (!full.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return null; return Regex.IsMatch(full, @"\.(?:exe|dll|bat|cmd|com|ps1|vbs|js|lnk|scr|msi|reg|url|hta|wsf|pif|cpl)$", RegexOptions.IgnoreCase) || full.IndexOf(@"\Start Menu\", StringComparison.OrdinalIgnoreCase) >= 0 ? null : full;   // saved games are never programs
        }

        // What's in a copy: the folders by name, with how many files.
        public static List<KeyValuePair<string, int>> Look(string zip) { var roots = Roots(); using (var z = ZipFile.OpenRead(zip)) return z.Entries.Where(e => Target(e.FullName, roots) != null).GroupBy(e => string.Join("/", e.FullName.Split('/').Take(3))).Select(g => new KeyValuePair<string, int>(g.Key, g.Count())).ToList(); }

        // Puts a copy back. keep: a zip for what's there now, made first; without it nothing is changed.
        public static string Back(string zip, string keep, out int files, out int skipped)
        {
            files = skipped = 0; var roots = Roots();
            try
            {
                using (var z = ZipFile.OpenRead(zip))
                {
                    var l = z.Entries.Select(e => new { e, to = Target(e.FullName, roots) }).ToList(); skipped = l.Count(x => x.to == null && x.e.FullName.IndexOf('/') > 0 && !x.e.FullName.EndsWith("/")); l = l.Where(x => x.to != null).ToList(); if (l.Count == 0) return L.T("There are no saved games in that file."); if (l.Sum(x => x.e.Length) > 20L << 30) return L.T("That file is too big for saved games.");
                    var now = l.Where(x => File.Exists(x.to)).ToList(); if (now.Count > 0) using (var k = ZipFile.Open(keep, ZipArchiveMode.Create)) foreach (var x in now) k.CreateEntryFromFile(x.to, x.e.FullName, CompressionLevel.Fastest);
                    foreach (var x in l) { try { Directory.CreateDirectory(Path.GetDirectoryName(x.to)); x.e.ExtractToFile(x.to, true); files++; } catch (IOException) { skipped++; } catch (UnauthorizedAccessException) { skipped++; } }
                }
                return null;
            }
            catch (Exception ex) { Util.Log("Saved games: " + ex.Message); return ex.Message; }
        }

        // ---- The shader cache of one game ----

        // Its folders and files: Steam's own for that game, and what Unreal Engine games keep. The driver's cache holds all games
        // together, so that one is under Cleaner.
        internal static List<string> Shaders(Game g, string local)
        {
            var l = new List<string>(); if (g == null) return l; if (g.Launcher == "Steam" && !string.IsNullOrEmpty(g.Folder) && Regex.IsMatch(g.Id ?? "", @"^\d+$")) { var m = Regex.Match(g.Folder, @"^(.+\\steamapps)\\common\\", RegexOptions.IgnoreCase); if (m.Success) { string d = Path.Combine(m.Groups[1].Value, "shadercache", g.Id); if (Directory.Exists(d)) l.Add(d); } }
            string key = Regex.Replace((g.Name ?? "").ToLowerInvariant(), @"[^\p{L}\d]", ""); if (key.Length > 2) foreach (var d in Dirs(local).Where(d => Regex.Replace(Path.GetFileName(d).ToLowerInvariant(), @"[^\p{L}\d]", "") == key)) { string s = Path.Combine(d, "Saved"); if (Directory.Exists(s)) try { l.AddRange(Directory.GetFiles(s, "*.upipelinecache", SearchOption.AllDirectories)); l.AddRange(Directory.GetFiles(d, "D3DDriverByteCodeBlob*", SearchOption.AllDirectories)); } catch (Exception) { } }
            return l;
        }
        internal static long Size(IEnumerable<string> l) { return l.Sum(x => Directory.Exists(x) ? Fs.DirSize(x, CancellationToken.None) : File.Exists(x) ? new FileInfo(x).Length : 0); }
        internal static int Clear(IEnumerable<string> l) { int left = 0; foreach (var x in l) try { if (Directory.Exists(x)) foreach (var f in Files(x, 12).ToList()) { try { File.Delete(f); } catch (Exception) { left++; } } else if (File.Exists(x)) File.Delete(x); } catch (Exception) { left++; } return left; }
    }

    // "Back up saved games", and with other places "Back up bookmarks and app settings" (KeepSets.cs)
    class GameSavesDialog : ListDialog
    {
        readonly bool apps; readonly Func<CancellationToken, List<SaveSet>> find; readonly CancellationTokenSource stop = new CancellationTokenSource(); bool busy; readonly Button copy, back;
        internal static Func<IWin32Window, string, string> AskTo = (o, name) => { using (var d = new SaveFileDialog { Filter = "Zip|*.zip", FileName = name + " " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".zip" }) return d.ShowDialog(o) == DialogResult.OK ? d.FileName : null; };
        internal static Func<IWin32Window, string> AskFrom = o => { using (var d = new OpenFileDialog { Filter = "Zip|*.zip" }) return d.ShowDialog(o) == DialogResult.OK ? d.FileName : null; };
        internal static Func<IWin32Window, string, bool> Sure = (o, s) => MessageBox.Show(o, s, "Cantos PC Tuner", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
        public static void Open(IWin32Window owner, List<Game> games) { using (var d = new GameSavesDialog(games)) d.ShowDialog(owner); }

        public static void Apps(IWin32Window owner) { using (var d = new GameSavesDialog(null, true)) d.ShowDialog(owner); }

        internal GameSavesDialog(List<Game> games, bool apps = false) : base(apps ? "Back up bookmarks and app settings" : "Back up saved games", 860, 640, apps ? "The small things people miss after a new start: bookmarks, signatures, templates, shortcuts and settings of programs. Tick them and keep them in one file. Passwords and sign-ins are never in it." : "Many games only save on this PC. Tick the folders you want and keep them in one file, on another drive or a USB stick. Games that are missing here save online or in a place of their own.", apps ? "Bookmarks: open the copy, take the page out, and in the browser choose Import bookmarks → HTML file. The rest goes back with “Put a copy back”, with the programs closed." : "Close the games first. Putting a copy back first keeps what's there now, in a second file next to it.")
        {
            this.apps = apps; var steam = (games ?? new List<Game>()).Where(g => g.Launcher == "Steam" && g.Id != null).GroupBy(g => g.Id).ToDictionary(g => g.Key, g => g.First().Name); if (apps) find = KeepSets.Find; else find = t => GameSaves.Find(steam, t); var c = new DataGridViewCheckBoxColumn { HeaderText = "", Width = Ui.S(34), AutoSizeMode = DataGridViewAutoSizeColumnMode.None }; grid.Columns.Add(c); Ui.Col(grid, apps ? "What" : "Game or folder", 34); var sz = Ui.Col(grid, "Size", 12); sz.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight; Ui.Col(grid, "Last saved", 16, "yyyy-MM-dd"); Ui.Col(grid, apps ? "Where it is" : "Folder", 50);
            grid.ReadOnly = false; foreach (DataGridViewColumn x in grid.Columns) x.ReadOnly = x != c; grid.CurrentCellDirtyStateChanged += (s, e) => { if (grid.IsCurrentCellDirty) grid.CommitEdit(DataGridViewDataErrorContexts.Commit); }; grid.CellValueChanged += (s, e) => { if (e.ColumnIndex == 0) Count(); };
            copy = Ui.Btn("Keep a copy…", async (s, e) => await Copy(), true); back = Ui.Btn("Put a copy back…", async (s, e) => await Back()); foot.Controls.Add(copy); foot.Controls.Add(back); foot.Controls.Add(Ui.Btn("Select all", (s, e) => { bool on = Ticked.Count < grid.Rows.Count; foreach (DataGridViewRow r in grid.Rows) r.Cells[0].Value = on; Count(); })); copy.Enabled = false; Shown += async (s, e) => await Look(); FormClosing += (s, e) => stop.Cancel();
        }

        internal List<SaveSet> Ticked { get { return grid.Rows.Cast<DataGridViewRow>().Where(r => true.Equals(r.Cells[0].Value)).Select(r => (SaveSet)r.Tag).ToList(); } }
        internal string Answer { get { return says.Text; } }
        void Count() { var t = Ticked; copy.Enabled = !busy && t.Count > 0; if (!busy) Tell(Sev.Info, L.F("{0} selected, {1}.", Util.Plural(t.Count, "folder", "folders"), Util.Size(t.Sum(x => x.Bytes)))); }

        internal async Task Look()
        {
            busy = true; Tell(Sev.Info, L.T(apps ? "Looking…" : "Looking for saved games…")); bar.Style = ProgressBarStyle.Marquee; bar.Visible = true; List<SaveSet> l; try { l = await Task.Run(() => find(stop.Token)); } catch (OperationCanceledException) { return; } if (closing || IsDisposed) return; bar.Visible = false; busy = false; grid.Rows.Clear();
            foreach (var s in l) { int i = grid.Rows.Add(true, s.Name, new Sz(s.Bytes), s.Last, s.Path_); grid.Rows[i].Tag = s; } grid.ClearSelection(); Ui.Empty(grid, apps ? "Nothing was found." : "No saved games were found in the usual places.", false); Count();
        }

        internal async Task Copy()
        {
            if (busy) return; var l = Ticked; if (l.Count == 0) return; string to = AskTo(this, L.T(apps ? "Bookmarks and settings" : "Saved games")); if (to == null) return; busy = true; copy.Enabled = back.Enabled = false; bar.Style = ProgressBarStyle.Continuous; bar.Value = 0; bar.Visible = true; int skipped = 0; string err = await Task.Run(() => GameSaves.Copy(l, to, n => Later(() => bar.Value = Math.Min(100, n)), stop.Token, out skipped)); if (closing || IsDisposed) return; busy = false; back.Enabled = true; bar.Visible = false; Count();
            if (err != null) Tell(Sev.Warn, L.F("That didn't work: {0}", err)); else { History.Add(apps ? "Files" : "Gaming", apps ? "Kept a copy of bookmarks and settings" : "Kept a copy of saved games", to, null); Tell(skipped > 0 ? Sev.Warn : Sev.Good, L.F("Kept in {0}.", to) + (skipped > 0 ? " " + L.F(apps ? "{0} couldn't be read: is the program still open?" : "{0} couldn't be read: is a game still open?", Util.Plural(skipped, "file", "files")) : "")); }
        }

        internal async Task Back()
        {
            if (busy) return; string from = AskFrom(this); if (from == null) return; List<KeyValuePair<string, int>> l; try { l = GameSaves.Look(from); } catch (Exception ex) { Tell(Sev.Warn, L.F("That file can't be read: {0}", ex.Message)); return; } if (l.Count == 0) { Tell(Sev.Warn, L.T(apps ? "There are no app settings in that file. Bookmarks go back in the browser itself." : "There are no saved games in that file.")); return; }
            if (!Sure(this, L.F("Put back {0}?\n\n{1}\n\nWhat's there now is kept first, in a file next to the copy.", Util.Plural(l.Sum(x => x.Value), "file", "files"), string.Join("\n", l.Take(12).Select(x => x.Key)) + (l.Count > 12 ? "\n…" : "")))) return;
            busy = true; copy.Enabled = back.Enabled = false; string keep = Path.Combine(Path.GetDirectoryName(from), Path.GetFileNameWithoutExtension(from) + " " + L.T("before") + " " + DateTime.Now.ToString("yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture) + ".zip"); int n = 0, skipped = 0; string err = await Task.Run(() => GameSaves.Back(from, keep, out n, out skipped)); if (closing || IsDisposed) return; busy = false; back.Enabled = true; Count();
            if (err != null) Tell(Sev.Warn, L.F("That didn't work: {0}", err)); else { History.Add(apps ? "Files" : "Gaming", apps ? "Put app settings back" : "Put saved games back", from, null); Tell(skipped > 0 ? Sev.Warn : Sev.Good, L.F("{0} put back.", Util.Plural(n, "file", "files")) + (File.Exists(keep) ? " " + L.F("What was there before is in {0}.", keep) : "") + (skipped > 0 ? " " + L.F(apps ? "{0} couldn't be written: is the program still open?" : "{0} couldn't be written: is a game still open?", Util.Plural(skipped, "file", "files")) : "")); }
        }
    }
}
