using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    class KitApp
    {
        public string Group, Name, Id, Desc, Match, StoreName;   // Match: the start of its name in Installed programs
        public bool Installed, Store;   // Store: from the Microsoft Store (msstore source)
    }

    // Programs → Set up a PC: popular apps, installed in one go from their makers through winget.
    static class SetupKit
    {
        public static readonly KitApp[] All =
        {
            new KitApp { Group = "Browsers", Name = "Google Chrome", Id = "Google.Chrome", Match = "Google Chrome", Desc = "Google's web browser." },
            new KitApp { Group = "Browsers", Name = "Mozilla Firefox", Id = "Mozilla.Firefox", Match = "Mozilla Firefox", Desc = "An open-source web browser that's big on privacy." },
            new KitApp { Group = "Browsers", Name = "Brave", Id = "Brave.Brave", Match = "Brave", Desc = "A web browser that blocks ads and trackers." },
            new KitApp { Group = "Chat and calls", Name = "WhatsApp", Id = "9NKSQGP7F2NH", StoreName = "5319275A.WhatsAppDesktop", Match = "WhatsApp", Desc = "WhatsApp for the PC, from the Microsoft Store." },
            new KitApp { Group = "Chat and calls", Name = "Discord", Id = "Discord.Discord", Match = "Discord", Desc = "Voice, video and text chat for friends and games." },
            new KitApp { Group = "Chat and calls", Name = "Zoom", Id = "Zoom.Zoom", Match = "Zoom", Desc = "Video calls and meetings." },
            new KitApp { Group = "Chat and calls", Name = "Telegram", Id = "Telegram.TelegramDesktop", Match = "Telegram Desktop", Desc = "Messages and groups." },
            new KitApp { Group = "Music and video", Name = "VLC media player", Id = "VideoLAN.VLC", Match = "VLC media player", Desc = "Plays almost any video or music file." },
            new KitApp { Group = "Music and video", Name = "OBS Studio", Id = "OBSProject.OBSStudio", Match = "OBS Studio", Desc = "Records or streams your screen and games." },
            new KitApp { Group = "Music and video", Name = "Audacity", Id = "Audacity.Audacity", Match = "Audacity", Desc = "Records and edits audio." },
            new KitApp { Group = "Games", Name = "Steam", Id = "Valve.Steam", Match = "Steam", Desc = "The biggest PC game store and launcher." },
            new KitApp { Group = "Games", Name = "Epic Games Launcher", Id = "EpicGames.EpicGamesLauncher", Match = "Epic Games Launcher", Desc = "Epic's store, with free games every week." },
            new KitApp { Group = "Games", Name = "EA app", Id = "ElectronicArts.EADesktop", Match = "EA app", Desc = "EA's launcher (FC, Battlefield, The Sims)." },
            new KitApp { Group = "Games", Name = "Ubisoft Connect", Id = "Ubisoft.Connect", Match = "Ubisoft Connect", Desc = "Ubisoft's launcher (Assassin's Creed, Far Cry)." },
            new KitApp { Group = "Games", Name = "GOG Galaxy", Id = "GOG.Galaxy", Match = "GOG GALAXY", Desc = "GOG's launcher for DRM-free games." },
            new KitApp { Group = "Tools", Name = "7-Zip", Id = "7zip.7zip", Match = "7-Zip", Desc = "Opens zip, rar, 7z and other archives." },
            new KitApp { Group = "Tools", Name = "Notepad++", Id = "Notepad++.Notepad++", Match = "Notepad++", Desc = "A better Notepad for text and code." },
            new KitApp { Group = "Tools", Name = "PowerToys", Id = "Microsoft.PowerToys", Match = "PowerToys", Desc = "Microsoft's extra tools: window layouts, color picker, quick launcher." },
            new KitApp { Group = "Tools", Name = "Everything", Id = "voidtools.Everything", Match = "Everything", Desc = "Finds any file on the PC instantly." },
            new KitApp { Group = "Documents", Name = "LibreOffice", Id = "TheDocumentFoundation.LibreOffice", Match = "LibreOffice", Desc = "A free office suite: documents, spreadsheets and slides." },
            new KitApp { Group = "Documents", Name = "Adobe Acrobat Reader", Id = "Adobe.Acrobat.Reader.64-bit", Match = "Adobe Acrobat", Desc = "Opens, fills in and signs PDFs." },
            new KitApp { Group = "Documents", Name = "SumatraPDF", Id = "SumatraPDF.SumatraPDF", Match = "SumatraPDF", Desc = "A small, fast PDF and e-book reader." },
            new KitApp { Group = "Cloud and remote help", Name = "Google Drive", Id = "Google.GoogleDrive", Match = "Google Drive", Desc = "Your Google Drive files in File Explorer." },
            new KitApp { Group = "Cloud and remote help", Name = "Dropbox", Id = "Dropbox.Dropbox", Match = "Dropbox", Desc = "Your Dropbox files in File Explorer." },
            new KitApp { Group = "Cloud and remote help", Name = "AnyDesk", Id = "AnyDesk.AnyDesk", Match = "AnyDesk", Desc = "Lets someone you trust help on your screen from afar." },
            new KitApp { Group = "Cloud and remote help", Name = "TeamViewer", Id = "TeamViewer.TeamViewer", Match = "TeamViewer", Desc = "Remote help and remote access." },
        };

        public static string Args(KitApp a)
        {
            return a.StoreName != null || a.Store
                ? "install --id \"" + a.Id + "\" --source msstore -e --silent --accept-package-agreements --accept-source-agreements --disable-interactivity"
                : Winget.InstallArgs(a.Id);
        }

        // ---------- Move to a new PC ----------
        // "Save this PC's apps" is winget's own export, so the file also works with "winget import" by hand.

        public static string ExportArgs(string file) { return "export -o \"" + file + "\" --accept-source-agreements"; }

        // The apps in a saved list (winget export's JSON). Popular apps keep their names; others get one made from the id.
        public static List<KitApp> ParseExport(string json)
        {
            var list = new List<KitApp>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var d = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(json);
            object sources;
            if (d == null || !d.TryGetValue("Sources", out sources) || !(sources is IEnumerable)) throw new FormatException(L.T("This isn't a list of apps saved by Cantos PC Tuner or winget."));
            foreach (var so in (IEnumerable)sources)
            {
                var s = so as Dictionary<string, object>;
                if (s == null) continue;
                object det, pk, nm;
                string source = s.TryGetValue("SourceDetails", out det) && det is Dictionary<string, object> && ((Dictionary<string, object>)det).TryGetValue("Name", out nm) ? (nm ?? "").ToString() : "winget";
                if (!s.TryGetValue("Packages", out pk) || !(pk is IEnumerable)) continue;
                foreach (var po in (IEnumerable)pk)
                {
                    var p = po as Dictionary<string, object>;
                    object idv;
                    if (p == null || !p.TryGetValue("PackageIdentifier", out idv) || idv == null) continue;
                    string id = idv.ToString().Trim();
                    if (!Winget.ValidId(id) || !seen.Add(id)) continue;
                    var known = All.FirstOrDefault(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
                    bool store = source.Equals("msstore", StringComparison.OrdinalIgnoreCase);
                    list.Add(new KitApp
                    {
                        Group = "From your saved list", Id = id, Store = store || (known != null && known.StoreName != null),
                        Name = known != null ? known.Name : Pretty(id, store), Match = known != null ? known.Match : null, StoreName = known != null ? known.StoreName : null,
                        Desc = known != null ? known.Desc : L.F(store ? "Microsoft Store app {0}" : "winget app {0}", id)
                    });
                }
            }
            return list;
        }

        // "Microsoft.VisualStudioCode" → "Microsoft Visual Studio Code"; "Python.Python.3.12" → "Python 3.12".
        public static string Pretty(string id, bool store)
        {
            if (store && Regex.IsMatch(id, @"^[0-9A-Z]{12,16}$")) return L.F("Store app {0}", id);
            var words = new List<string>();
            foreach (var part in id.Split('.'))
            {
                string w = Regex.Replace(part, @"(?<=[a-z])(?=[A-Z])", " ");
                if (words.Count == 0 || !words[words.Count - 1].Equals(w, StringComparison.OrdinalIgnoreCase)) words.Add(w);
            }
            return Regex.Replace(string.Join(" ", words), @"(\d) (\d)", "$1.$2");
        }

        // The ids winget can see on this PC (its own export, to a temporary file). Null when that fails.
        public static HashSet<string> InstalledIds()
        {
            string tmp = Path.Combine(Util.AppDir, "installed-apps.json");
            try
            {
                Directory.CreateDirectory(Util.AppDir);
                var r = Util.Run("winget.exe", ExportArgs(tmp), 180000, new UTF8Encoding(false));
                if (!File.Exists(tmp)) return null;
                return new HashSet<string>(ParseExport(File.ReadAllText(tmp)).Select(a => a.Id), StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex) { Util.Log("winget export (installed apps) failed: " + ex.Message); return null; }
            finally { try { File.Delete(tmp); } catch { } }
        }

        // Which ones are on this PC: by name in Installed programs, Store apps by package name.
        public static void Check(List<InstalledProgram> progs)
        {
            var store = All.Where(a => a.StoreName != null).ToList();
            var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (store.Count > 0)
            {
                var r = Util.PS("Get-AppxPackage -Name " + string.Join(",", store.Select(a => "'" + a.StoreName + "'")) + " | ForEach-Object { $_.Name }", 60000);
                foreach (var l in r.Out.Split('\n')) if (l.Trim().Length > 0) have.Add(l.Trim());
            }
            foreach (var a in All)
                a.Installed = a.StoreName != null ? have.Contains(a.StoreName) : progs.Any(p => p.Name.StartsWith(a.Match, StringComparison.OrdinalIgnoreCase));
        }
    }

    partial class ProgramsPage
    {
        DataGridView gKit;
        ConsoleBox cKit;
        bool kitLoaded;
        List<KitApp> saved = new List<KitApp>();   // apps from a loaded list, shown first
        HashSet<string> savedIds;                   // what winget sees on this PC, for those
        HashSet<string> tickNext;

        Panel BuildKit()
        {
            var p = new Panel { BackColor = Theme.Bg };
            var bar = Ui.Toolbar();
            Act(bar, "Install ticked", InstallKit, true, "Installing apps…");
            Act(bar, "Refresh", LoadKit, false, "Checking which apps are installed…");
            Act(bar, "Save this PC's apps…", SaveApps, false, "Saving the list of apps…");
            Act(bar, "Load a saved list…", LoadSaved, false, "Reading the list…");
            gKit = Ui.Grid();
            Ui.Filter(bar, gKit);
            Ui.CheckCol(gKit);
            Ui.Col(gKit, "App", 22);
            Ui.Tr(Ui.Col(gKit, "What it is", 46));
            Ui.Tr(Ui.Col(gKit, "Kind", 18));
            Ui.Tr(Ui.Col(gKit, "On this PC", 14));
            Lookup.Attach(gKit, 1, -1, null);
            var hint = Ui.Hint("Handy on a new or reset PC: tick what you want and install it all in one go. Moving to a new PC? Save this PC's apps to a file, then load it there. Each app comes from its maker through winget, Windows' own app installer, and needs internet.");
            cKit = new ConsoleBox(150, true);
            Ui.Layout(p, gKit, bar, cKit, hint);
            return p;
        }

        async Task LoadKit()
        {
            if (programs.Count == 0) { programs = await Task.Run(() => Programs.List()); Main.State.Programs = programs; }
            var progs = programs;
            await Task.Run(() => SetupKit.Check(progs));
            if (saved.Count > 0)
            {
                if (savedIds == null) savedIds = await Task.Run(() => SetupKit.InstalledIds());
                foreach (var a in saved)
                    a.Installed = a.Match != null || a.StoreName != null ? SetupKit.All.Any(k => k.Id.Equals(a.Id, StringComparison.OrdinalIgnoreCase) && k.Installed)
                                                                        : savedIds != null && savedIds.Contains(a.Id);
            }
            kitLoaded = true;
            FillKit();
            SetStatus(saved.Count > 0 ? L.F("Your saved list has {0}: {1} already here, {2} ticked to install.", Util.Plural(saved.Count, "app", "apps"), saved.Count(a => a.Installed), Ui.Checked<KitApp>(gKit, 0).Count)
                                      : L.F("{0} of these are already on this PC. Tick the ones you want, then Install ticked.", SetupKit.All.Count(a => a.Installed)));
        }

        void FillKit()
        {
            var keep = new HashSet<string>(Ui.Checked<KitApp>(gKit, 0).Select(a => a.Id), StringComparer.OrdinalIgnoreCase);
            if (tickNext != null) { keep.UnionWith(tickNext); tickNext = null; }
            gKit.Rows.Clear();
            foreach (var a in saved.Concat(SetupKit.All.Where(k => !saved.Any(x => x.Id.Equals(k.Id, StringComparison.OrdinalIgnoreCase)))))
            {
                int i = gKit.Rows.Add(!a.Installed && keep.Contains(a.Id), a.Name, L.T(a.Desc), L.T(a.Group), L.T(a.Installed ? "Installed" : "Not installed"));
                var r = gKit.Rows[i];
                r.Tag = a;
                if (a.Installed)
                {
                    r.Cells[0].ReadOnly = true;
                    r.DefaultCellStyle.ForeColor = Theme.Muted;
                    r.Cells[4].Style.ForeColor = Theme.Good;
                }
            }
        }

        async Task SaveApps()
        {
            if (!OfflineKit.HasWinget) { Tell("winget isn't on this PC, so the list can't be saved. Install \"App Installer\" from the Microsoft Store, then try again."); return; }
            string file;
            using (var d = new SaveFileDialog { Title = L.T("Save this PC's apps"), Filter = L.T("App list") + " (*.json)|*.json", FileName = L.F("Apps {0}", DateTime.Now.ToString("yyyy-MM-dd")) + ".json",
                                                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                file = d.FileName;
            }
            cKit.Line("── " + L.T("Save this PC's apps"));
            var missing = new List<string>();
            int code = await Task.Run(() => Util.RunStream("winget.exe", SetupKit.ExportArgs(file), new UTF8Encoding(false), (l, prog) =>
            {
                // "Installed package is not available from any source: Name" — those need installing by hand.
                var m = Regex.Match(l, @":\s*(.+)$");
                if (l.IndexOf("not available from any source", StringComparison.OrdinalIgnoreCase) >= 0 && m.Success) { lock (missing) missing.Add(m.Groups[1].Value.Trim()); }
                else cKit.Line(l, prog);
            }, CancellationToken.None));
            List<KitApp> got = null;
            try { if (File.Exists(file)) got = SetupKit.ParseExport(File.ReadAllText(file)); } catch { }
            if (got == null) { cKit.Line("✗ " + L.F("Finished with code {0}", code)); SetStatus("The list couldn't be saved. The log below says why."); return; }
            cKit.Line("✓ " + L.F("Saved {0} to {1}", Util.Plural(got.Count, "app", "apps"), file));
            var miss = missing.Distinct().ToList();
            if (miss.Count > 0) cKit.Line(L.F("Not in winget, so install these by hand on the new PC: {0}", string.Join(", ", miss.Take(60))) + (miss.Count > 60 ? " " + L.F("and {0} more", miss.Count - 60) : ""));
            Util.Log("Saved app list (" + got.Count + " apps) to " + file);
            SetStatus(L.F("Saved {0}. On the new PC: Programs → Set up a PC → Load a saved list.", Util.Plural(got.Count, "app", "apps")) +
                      (missing.Count > 0 ? " " + L.F("{0} can't be installed this way (listed below).", Util.Plural(missing.Distinct().Count(), "program", "programs")) : ""));
        }

        async Task LoadSaved()
        {
            string file;
            using (var d = new OpenFileDialog { Title = L.T("Load a saved list"), Filter = L.T("App list") + " (*.json)|*.json", CheckFileExists = true,
                                                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                file = d.FileName;
            }
            List<KitApp> got;
            try { got = await Task.Run(() => SetupKit.ParseExport(File.ReadAllText(file))); }
            catch (Exception ex) { Tell(L.F("That file couldn't be read:\n\n{0}", ex.Message)); return; }
            if (got.Count == 0) { Tell("That list has no apps in it."); return; }
            saved = got; savedIds = null;
            SetStatus("Checking which of them are already on this PC…");
            await LoadKit();
            tickNext = new HashSet<string>(saved.Where(a => !a.Installed).Select(a => a.Id), StringComparer.OrdinalIgnoreCase);
            FillKit();
            cKit.Line(L.F("Loaded {0} from {1}", Util.Plural(saved.Count, "app", "apps"), Path.GetFileName(file)));
            SetStatus(L.F("Your saved list has {0}: {1} already here, {2} ticked to install.", Util.Plural(saved.Count, "app", "apps"), saved.Count(a => a.Installed), saved.Count(a => !a.Installed)) +
                      " " + L.T("Untick any you don't want, then Install ticked."));
        }

        async Task InstallKit()
        {
            gKit.EndEdit();
            Ui.ClearFilter(gKit);   // every ticked app is in view before it asks
            if (!kitLoaded) await LoadKit();
            var list = Ui.Checked<KitApp>(gKit, 0).Where(a => !a.Installed).ToList();
            if (list.Count == 0) { SetStatus("Tick the apps to install first."); return; }
            if (!await Task.Run(() => Net.Online())) { SetStatus(L.T(Net.NoInternet) + ". " + L.T("Installing apps needs internet.")); return; }
            if (!OfflineKit.HasWinget) { Tell("winget isn't on this PC, so apps can't be installed from here. Install \"App Installer\" from the Microsoft Store, then try again."); return; }
            if (!Ask(L.F("Install {0}?\n\n{1}\n\nEach one comes from its maker through winget and installs without questions. It can take a few minutes; leave the PC on until it's done.",
                         Util.Plural(list.Count, "app", "apps"), string.Join(", ", list.Select(a => a.Name))))) return;
            int ok = 0, n = 0;
            foreach (var a in list)
            {
                n++;
                SetStatus(L.F("Installing {0} ({1} of {2})…", a.Name, n, list.Count));
                cKit.Line("── " + a.Name);
                var aa = a;
                int code = await Task.Run(() => Util.RunStream("winget.exe", SetupKit.Args(aa), new UTF8Encoding(false), (l, prog) => cKit.Line(l, prog), CancellationToken.None));
                cKit.Line(code == 0 ? "✓ " + L.T("Done") : "✗ " + L.F("Finished with code {0}", code));
                if (code == 0) ok++;
                Util.Log("winget install " + a.Id + " -> exit " + code);
            }
            History.Add("Programs", L.F("Installed {0} of {1}", ok, Util.Plural(list.Count, "app", "apps")), string.Join(", ", list.Select(a => a.Name)), "", "",
                        L.T("To remove one, use Programs → Installed programs → Uninstall."));
            programs = await Task.Run(() => Programs.List());
            Main.State.Programs = programs;
            FillInst();
            await LoadKit();
            SetStatus(L.F("Installed {0} of {1}.", ok, Util.Plural(list.Count, "app", "apps")) + (ok < list.Count ? " " + L.T("The log below says what went wrong.") : ""));
        }
    }
}
