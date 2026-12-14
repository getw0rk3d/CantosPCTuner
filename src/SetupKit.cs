using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    class KitApp
    {
        public string Group, Name, Id, Desc, Match, StoreName;   // Match: the start of its name in Installed programs
        public bool Installed;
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
            return a.StoreName != null
                ? "install --id \"" + a.Id + "\" --source msstore -e --silent --accept-package-agreements --accept-source-agreements --disable-interactivity"
                : Winget.InstallArgs(a.Id);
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

        Panel BuildKit()
        {
            var p = new Panel { BackColor = Theme.Bg };
            var bar = Ui.Toolbar();
            Act(bar, "Install ticked", InstallKit, true, "Installing apps…");
            Act(bar, "Refresh", LoadKit, false, "Checking which apps are installed…");
            gKit = Ui.Grid();
            Ui.CheckCol(gKit);
            Ui.Col(gKit, "App", 22);
            Ui.Tr(Ui.Col(gKit, "What it is", 46));
            Ui.Tr(Ui.Col(gKit, "Kind", 18));
            Ui.Tr(Ui.Col(gKit, "On this PC", 14));
            var hint = Ui.Hint("Handy on a new or reset PC: tick what you want and install it all in one go. Each app comes from its maker through winget, Windows' own app installer, and needs internet.");
            cKit = new ConsoleBox(150);
            Ui.Layout(p, gKit, bar, cKit, hint);
            return p;
        }

        async Task LoadKit()
        {
            if (programs.Count == 0) { programs = await Task.Run(() => Programs.List()); Main.State.Programs = programs; }
            var progs = programs;
            await Task.Run(() => SetupKit.Check(progs));
            kitLoaded = true;
            FillKit();
            SetStatus(L.F("{0} of these are already on this PC. Tick the ones you want, then Install ticked.", SetupKit.All.Count(a => a.Installed)));
        }

        void FillKit()
        {
            var keep = new HashSet<string>(Ui.Checked<KitApp>(gKit, 0).Select(a => a.Id));
            gKit.Rows.Clear();
            foreach (var a in SetupKit.All)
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

        async Task InstallKit()
        {
            gKit.EndEdit();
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
