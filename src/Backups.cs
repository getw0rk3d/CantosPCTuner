using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCTuner
{
    class OwnFolder
    {
        public string Name, Path;   // "Documents" (the English name), where it really is
        public bool HasFiles, Main; // Main: Desktop, Documents and Pictures; Music and Videos matter less
    }

    class BackupInput
    {
        public List<OwnFolder> Folders = new List<OwnFolder>();
        public bool OneInstalled, OneRunning;
        public List<string> OneLive = new List<string>();      // folders of the OneDrive accounts signed in here
        public List<KeyValuePair<string, string>> Clouds = new List<KeyValuePair<string, string>>();   // Dropbox, iCloud Drive: name, folder
        public List<string> Programs = new List<string>();     // backup programs that are installed
        public string History = "off";                         // File History: off, policy, ok, away, full, blocked, behind, error, unknown
        public DateTime? HistoryLast;
        public string HistoryTarget;
        public string OtherDrive;                              // a second drive File History could use ("E:")
        public DateTime? OwnLast;                              // Back up my files: the last one that finished, where, which folders
        public string OwnTarget;
        public List<string> OwnNames = new List<string>();
        public int OwnFailed;
    }

    // Repair → Backup check: are the person's own files copied anywhere but this PC? Only reads Windows' and the sync
    // programs' settings; nothing in the files themselves is opened.
    static class Backups
    {
        // Windows' documented File History interface (fhcfg.h). Only the reading methods are called; the others keep the order.
        [ComImport, Guid("6A5FEA5B-BF8F-4EE5-B8C3-44D8A0D7331C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFhConfigMgr
        {
            [PreserveSig] int LoadConfiguration();
            [PreserveSig] int CreateDefaultConfiguration(bool overwrite);
            [PreserveSig] int SaveConfiguration();
            [PreserveSig] int AddRemoveExcludeRule(bool add, int category, IntPtr item);
            [PreserveSig] int GetIncludeExcludeRules(bool include, int category, out IntPtr iterator);
            [PreserveSig] int GetLocalPolicy(int type, out ulong value);
            [PreserveSig] int SetLocalPolicy(int type, ulong value);
            [PreserveSig] int GetBackupStatus(out int status);
            [PreserveSig] int SetBackupStatus(int status);
            [PreserveSig] int GetDefaultTarget(out IFhTarget target);
            [PreserveSig] int ValidateTarget(IntPtr url, out int result);
            [PreserveSig] int ProvisionAndSetNewTarget(IntPtr url, IntPtr name);
            [PreserveSig] int ChangeDefaultTargetRecommendation(bool recommend);
            [PreserveSig] int QueryProtectionStatus(out uint state, [MarshalAs(UnmanagedType.BStr)] out string until);
        }

        [ComImport, Guid("D87965FD-2BAD-4657-BD3B-9567EB300CED"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFhTarget
        {
            [PreserveSig] int GetStringProperty(int type, [MarshalAs(UnmanagedType.BStr)] out string value);
            [PreserveSig] int GetNumericalProperty(int type, out ulong value);
        }

        const string OneKey = @"Software\Microsoft\OneDrive\Accounts";
        internal const string GetOneDrive = "url:https://www.microsoft.com/microsoft-365/onedrive/download";

        static readonly Regex Known = new Regex(@"^(Macrium Reflect|Acronis (True Image|Cyber Protect)|Veeam Agent|Backblaze|Carbonite|IDrive|Duplicati|Cobian|CrashPlan|EaseUS Todo Backup|AOMEI Backupper|Paragon (Backup|Hard Disk Manager)|MiniTool ShadowMaker|Syncthing|SyncTrayzor|FreeFileSync|Synology (Drive|Active Backup)|MEGAsync|pCloud|Hasleo Backup|Uranium Backup|Arq\b|Kopia|NovaBACKUP|Iperius|Proton Drive|Nextcloud|Bvckup|SyncBack|Personal Backup|Resilio|Box Drive|Google Drive|WD Backup|Seagate Toolkit|SpiderOak)", RegexOptions.IgnoreCase);

        public static bool IsBackupProgram(string name) { return name != null && Known.IsMatch(name.Trim()); }

        public static bool Inside(string path, string root)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(root)) return false;
            return (path.TrimEnd('\\') + "\\").StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        // A folder OneDrive made ("C:\Users\me\OneDrive\Documents", "…\OneDrive - Work\Desktop"), whether it still runs or not.
        public static bool LooksOneDrive(string path) { return path != null && Regex.IsMatch(path, @"\\OneDrive( - [^\\]+)?(\\|$)", RegexOptions.IgnoreCase); }

        // Something worth keeping: a file that isn't a shortcut, or a folder. Only the top level is listed.
        static bool Any(string dir)
        {
            try
            {
                foreach (var f in new DirectoryInfo(dir).EnumerateFileSystemInfos())
                {
                    if ((f.Attributes & (FileAttributes.System | FileAttributes.Hidden)) != 0) continue;
                    if (!Regex.IsMatch(f.Extension, @"^\.(lnk|url|ini)$", RegexOptions.IgnoreCase)) return true;
                }
            }
            catch { }
            return false;
        }

        static void Try(string what, Action a) { try { a(); } catch (Exception ex) { Util.Log("Backup check, " + what + ": " + ex.Message); } }

        public static BackupInput Read()
        {
            var i = new BackupInput();
            Action<string, Environment.SpecialFolder, bool> add = (n, f, main) =>
            {
                string p = Environment.GetFolderPath(f);
                if (!string.IsNullOrEmpty(p)) i.Folders.Add(new OwnFolder { Name = n, Path = p, Main = main, HasFiles = Any(p) });
            };
            Try("folders", () =>
            {
                add("Desktop", Environment.SpecialFolder.DesktopDirectory, true);
                add("Documents", Environment.SpecialFolder.MyDocuments, true);
                add("Pictures", Environment.SpecialFolder.MyPictures, true);
                add("Music", Environment.SpecialFolder.MyMusic, false);
                add("Videos", Environment.SpecialFolder.MyVideos, false);
            });
            Try("OneDrive", () =>
            {
                i.OneInstalled = OneExe() != null;
                i.OneRunning = Runs("OneDrive");
                using (var k = Registry.CurrentUser.OpenSubKey(OneKey))
                    foreach (var n in k == null ? new string[0] : k.GetSubKeyNames())
                        using (var a = k.OpenSubKey(n))
                        {
                            string folder = a == null ? null : a.GetValue("UserFolder") as string;
                            if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder)) i.OneLive.Add(folder);
                        }
            });
            Try("Dropbox", () =>
            {
                foreach (var d in new[] { Util.L, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) })
                {
                    string f = Path.Combine(d, @"Dropbox\info.json");
                    if (!File.Exists(f) || !Runs("Dropbox")) continue;
                    foreach (Match m in Regex.Matches(File.ReadAllText(f), "\"path\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""))
                        i.Clouds.Add(new KeyValuePair<string, string>("Dropbox", Regex.Unescape(m.Groups[1].Value)));
                    break;
                }
            });
            Try("iCloud", () =>
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "iCloudDrive");
                if (Directory.Exists(d) && Runs("iCloudDrive")) i.Clouds.Add(new KeyValuePair<string, string>("iCloud Drive", d));
            });
            Try("programs", () =>
            {
                i.Programs = Programs.List().Where(p => IsBackupProgram(p.Name)).Select(p => p.Name.Trim()).Distinct().Take(4).ToList();
                if (Runs("GoogleDriveFS") && !i.Programs.Any(p => p.StartsWith("Google Drive"))) i.Programs.Add("Google Drive");
            });
            Try("File History", () => ReadHistory(i));
            Try("own backup", () =>
            {
                i.OwnLast = MyBackup.Last; i.OwnTarget = (Settings.Get("backupTo") ?? "").TrimEnd('\\'); i.OwnFailed = Settings.Int("backupFailed", 0);
                i.OwnNames = (Settings.Get("backupHas") ?? "").Split('\n').Where(n => n.Length > 0).ToList();
            });
            if (i.History == "off") Try("second drive", () => i.OtherDrive = SecondDrive());
            return i;
        }

        static bool Runs(string name)
        {
            var l = Process.GetProcessesByName(name);
            foreach (var p in l) p.Dispose();
            return l.Length > 0;
        }

        public static string OneExe()
        {
            return new[] { Path.Combine(Util.L, @"Microsoft\OneDrive\OneDrive.exe"), Path.Combine(Util.PF, @"Microsoft OneDrive\OneDrive.exe"), Path.Combine(Util.PF + " (x86)", @"Microsoft OneDrive\OneDrive.exe") }.FirstOrDefault(File.Exists);
        }

        static void ReadHistory(BackupInput i)
        {
            var type = Type.GetTypeFromCLSID(new Guid("ED43BB3C-09E9-498A-9DF6-2177244C6DB4"));
            object o;
            try { o = Activator.CreateInstance(type); } catch (Exception ex) { Util.Log("File History isn't on this Windows: " + ex.Message); return; }
            try
            {
                var m = (IFhConfigMgr)o;
                if (m.LoadConfiguration() != 0) return;   // never set up
                int status;
                if (m.GetBackupStatus(out status) != 0 || status == 0) return;
                if (status == 1) { i.History = "policy"; return; }
                uint state; string until;
                i.History = m.QueryProtectionStatus(out state, out until) == 0 ? State(state) : "unknown";
                IFhTarget t;
                if (m.GetDefaultTarget(out t) == 0 && t != null)
                {
                    string name, url;
                    t.GetStringProperty(0, out name); t.GetStringProperty(1, out url);
                    i.HistoryTarget = string.IsNullOrWhiteSpace(name) ? (url ?? "").TrimEnd('\\') : name.Trim();
                    Marshal.ReleaseComObject(t);
                }
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\FileHistory"))
                    i.HistoryLast = When(k == null ? null : k.GetValue("ProtectedUpToTime"), DateTime.Now);
            }
            finally { Marshal.ReleaseComObject(o); }
        }

        // FH_STATE_* from fhcfg.h; 0x100 is added while a copy is being made.
        public static string State(uint state)
        {
            switch (state & 0xFF)
            {
                case 1: return "off";
                case 2: return "policy";
                case 3: return "error";
                case 13: case 14: case 15: return "blocked";
                case 16: case 17: return "full";
                case 18: case 240: return "behind";
                case 21: return "away";
                case 19: case 20: case 255: return "ok";
                default: return "unknown";
            }
        }

        public static DateTime? When(object fileTime, DateTime now)
        {
            if (!(fileTime is long) || (long)fileTime <= 0) return null;
            try { var d = DateTime.FromFileTime((long)fileTime); return d.Year < 2012 || d > now.AddDays(2) ? (DateTime?)null : d; }   // Windows sometimes stores a date years ahead
            catch { return null; }
        }

        // A drive on another disk than Windows', big enough to hold copies.
        static string SecondDrive()
        {
            var disk = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var o in Util.Wmi("SELECT Antecedent, Dependent FROM Win32_LogicalDiskToPartition"))
            {
                var a = Regex.Match(o["Antecedent"] + "", @"Disk #(\d+)"); var d = Regex.Match(o["Dependent"] + "", "DeviceID=\"([A-Z]:)\"");
                if (a.Success && d.Success) disk[d.Groups[1].Value] = a.Groups[1].Value;
            }
            string sys = Path.GetPathRoot(Util.W).TrimEnd('\\'), own;
            if (!disk.TryGetValue(sys, out own)) return null;
            string got;
            return DriveInfo.GetDrives().Where(d => (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable) && d.IsReady && d.TotalSize > 32L << 30 && d.DriveFormat == "NTFS"
                                                    && disk.TryGetValue(d.Name.TrimEnd('\\'), out got) && got != own)
                            .OrderByDescending(d => d.AvailableFreeSpace).Select(d => d.Name.TrimEnd('\\')).FirstOrDefault();
        }

        // ---- What it adds up to ----

        static Finding F(Sev s, string title, string detail) { return new Finding(s, "Backup", title, detail, null); }
        static string Names(IEnumerable<OwnFolder> l) { return string.Join(", ", l.Select(f => L.T(f.Name))); }

        // The rows of the window, one sentence on top, and the line for the Overview (null = nothing worth a line).
        public static List<Finding> Judge(BackupInput i, DateTime now, out string verdict, out Sev worst, out Finding overview)
        {
            var l = new List<Finding>();
            overview = null; worst = Sev.Good;
            var own = i.Folders.Where(f => f.HasFiles).ToList();
            bool old = i.HistoryLast.HasValue && (now - i.HistoryLast.Value).TotalDays > 30;
            bool recent = i.HistoryLast.HasValue && (now - i.HistoryLast.Value).TotalDays <= 7;
            bool history = !old && (i.History == "ok" || i.History == "unknown" || i.History == "away" && recent);
            bool program = i.Programs.Count > 0;
            Sev alone = history ? Sev.Good : program ? Sev.Info : Sev.Warn;   // how bad a folder is that no cloud copies

            var one = own.Where(f => i.OneInstalled && i.OneLive.Any(r => Inside(f.Path, r))).ToList();
            var cloud = own.Except(one).Where(f => i.Clouds.Any(c => Inside(f.Path, c.Value))).ToList();
            // Folders in a copy made by Back up my files. After 30 days it's too old to count on.
            var mine = i.OwnLast.HasValue ? own.Where(f => i.OwnNames.Contains(f.Name)).ToList() : new List<OwnFolder>();
            int age = i.OwnLast.HasValue ? Math.Max(0, (int)(now - i.OwnLast.Value).TotalDays) : 0;
            bool fresh = mine.Count > 0 && age <= 30;
            var safe = fresh ? mine : new List<OwnFolder>();
            var left = own.Except(one).Except(cloud).Except(safe).Where(f => LooksOneDrive(f.Path)).ToList();   // OneDrive's folder, but no OneDrive behind it
            var rest = own.Except(one).Except(cloud).Except(mine).Except(left).ToList();   // an old copy of your own has its own line

            // 1. The folders
            if (mine.Count > 0)
                l.Add((fresh ? F(i.OwnFailed > 0 ? Sev.Info : Sev.Good, L.F("{0}: backed up to {1}", Names(mine), i.OwnTarget), L.F("Last backup: {0}.", i.OwnLast.Value.ToString("d", L.Culture)) + (i.OwnFailed > 0 ? " " + L.F("{0} couldn't be copied.", Util.Plural(i.OwnFailed, "file", "files")) : ""))
                             : F(history || mine.All(f => cloud.Contains(f) || one.Contains(f) && i.OneRunning) ? Sev.Info : alone, L.F("Your backup on {0} is {1} days old", i.OwnTarget, age), "Connect that drive and back up again. Only what's new or changed is copied."))
                      .WithFix("mybackup", "Back up now"));
            if (one.Count > 0)
                l.Add(i.OneRunning ? F(Sev.Good, L.F("{0}: copied online by OneDrive", Names(one)), "To be sure, rest the mouse on the cloud icon by the clock: it should say everything is up to date.")
                                   : F(alone, L.F("{0}: OneDrive isn't running", Names(one)), "Changes aren't copied online until it runs again. Start it, then check that the cloud icon by the clock says everything is up to date.").WithFix("onedrive", "Start OneDrive"));
            foreach (var g in cloud.GroupBy(f => i.Clouds.First(c => Inside(f.Path, c.Value)).Key)) l.Add(F(Sev.Good, L.F("{0}: copied online by {1}", Names(g), g.Key), ""));
            if (left.Count > 0)
                l.Add(F(alone, L.F("{0}: in a OneDrive folder, but not copied online", Names(left)), i.OneInstalled
                    ? "OneDrive isn't signed in, so new and changed files stay only on this PC. Open it and sign in, or use File History with a second drive."
                    : "OneDrive isn't installed any more, so new and changed files stay only on this PC. Install it and sign in, or use File History with a second drive.").WithFix(i.OneInstalled ? "onedrive" : GetOneDrive, i.OneInstalled ? "Open OneDrive" : "Get OneDrive"));
            if (rest.Count > 0 && !history)
            {
                bool main = rest.Any(f => f.Main);
                var f2 = F(main ? alone : Sev.Info, L.F(program ? "{0}: not in a cloud folder" : "{0}: only on this PC", Names(rest)), program
                    ? L.F("{0} may include them: check its list of folders.", string.Join(", ", i.Programs))
                    : one.Count > 0 && i.OneRunning ? L.T("OneDrive can copy these too: Settings → Accounts → Windows backup, or OneDrive's own settings under Sync and backup.") : L.T("If the drive fails or the PC is stolen, they're gone. Copy them somewhere else, best by itself: OneDrive, or File History with a second drive."));
                l.Add(one.Count > 0 && i.OneRunning ? f2.WithFix("url:ms-settings:backup", "Open settings") : f2.WithFix("mybackup", "Back up now"));
            }

            // 2. File History
            string target = string.IsNullOrEmpty(i.HistoryTarget) ? L.T("its drive") : i.HistoryTarget;
            string last = i.HistoryLast.HasValue ? L.F("Last copy: {0}.", i.HistoryLast.Value.ToString("d", L.Culture)) + " " : "";
            Sev trouble = own.Count > 0 && own.All(f => one.Contains(f) && i.OneRunning || cloud.Contains(f) || safe.Contains(f)) ? Sev.Info : Sev.Warn;   // less urgent when a cloud has it all
            if (i.History == "off")
            {
                if (own.Count > 0) l.Add(F(Sev.Info, "File History is off", i.OtherDrive != null
                    ? L.F("Windows can copy your files to drive {0} by itself, and keep older versions too. Turn it on and pick that drive.", i.OtherDrive)
                    : L.T("With a USB drive plugged in, Windows can copy your files to it by itself, and keep older versions too.")).WithFix("filehistory", "Set it up"));
            }
            else if (i.History == "policy") l.Add(F(Sev.Info, "File History is turned off by your organization", "Ask whoever manages this PC how your files are backed up."));
            else
            {
                Finding h = i.History == "full" ? F(trouble, L.F("File History's drive is full ({0})", target), last + L.T("New copies aren't made. Delete old versions in its settings, or give it a bigger drive."))
                    : i.History == "blocked" ? F(trouble, L.F("File History can't write to {0}", target), last + L.T("Check that drive for errors, or pick another one."))
                    : i.History == "behind" ? F(trouble, "File History is behind", last + L.T("Leave the PC on with its drive connected for a few hours, then check again."))
                    : i.History == "error" ? F(trouble, "File History has a problem", last + L.T("Open it: turning it off and on again usually fixes it."))
                    : i.History == "away" ? F(recent ? Sev.Info : trouble, L.F("File History's drive isn't connected ({0})", target), last + L.T("Plug it in, and leave it in for an hour so it can catch up."))
                    : old ? F(trouble, L.F("File History copies to {0}, but not lately", target), last + L.T("Sometimes Windows only shows an old date. Open it and press Run now to be sure."))
                    : F(Sev.Good, L.F("File History copies your files to {0}", target), last.Trim());
                l.Add(h.WithFix("filehistory", "Open"));
            }

            // 3. Programs whose settings can't be read
            foreach (var p in i.Programs) l.Add(F(Sev.Good, L.F("{0} is installed", p), "What it copies can't be seen from here. Open it and check the date of its last backup."));

            // The sentence on top and the Overview's line, about Desktop, Documents and Pictures.
            var main3 = own.Where(f => f.Main).ToList();
            var bad = main3.Where(f => !history && !cloud.Contains(f) && !safe.Contains(f) && !(one.Contains(f) && i.OneRunning)).ToList();
            worst = l.Count == 0 ? Sev.Good : l.Max(f => f.Sev);
            if (own.Count == 0) { verdict = L.T("There are no files of your own on this PC to back up yet."); worst = Sev.Good; return l; }
            if (bad.Count == 0)
            {
                verdict = L.T("Your files are copied somewhere else too.");
                if (worst == Sev.Warn) worst = Sev.Info;
                if (main3.Count > 0) overview = F(Sev.Good, "Your files are backed up", string.Join(" · ", new[] { history ? L.T("File History") : null, fresh ? L.F("your copy on {0}", i.OwnTarget) : null, one.Count > 0 && i.OneRunning ? "OneDrive" : null }.Concat(cloud.Count > 0 ? i.Clouds.Select(c => c.Key).Distinct() : new string[0]).Where(x => x != null)));
            }
            else if (program)
            {
                verdict = L.F("{0} is installed: open it and check that it includes your files.", i.Programs[0]);
                overview = F(Sev.Good, L.F("Backup program: {0}", string.Join(", ", i.Programs)), "Open it now and then to check that its last backup worked.");
            }
            else
            {
                worst = Sev.Warn;
                bool allLeft = bad.All(left.Contains), stopped = bad.All(one.Contains), stale = !fresh && bad.All(mine.Contains);
                bool broken = i.History != "off" && i.History != "policy";
                string t = stale ? L.F("Your backup is {0} days old", age) : allLeft ? L.F("Not copied online any more: {0}", Names(bad)) : stopped ? L.T("OneDrive isn't running, so your files aren't copied") : broken ? L.T("File History isn't copying your files")
                         : bad.Count < main3.Count ? L.F("Not backed up: {0}", Names(bad)) : L.T("Your files aren't backed up");
                verdict = stale ? L.F("Your last backup is {0} days old: connect its drive and back up again.", age) : allLeft || bad.Count < main3.Count && !stopped && !broken ? t + "." : stopped ? L.T("OneDrive isn't running, so your files aren't being copied.") : broken ? L.T("File History isn't copying your files right now.") : L.T("Your files are only on this PC.");
                overview = F(Sev.Warn, t, stale ? L.T("Connect that drive and back up again. Only what's new or changed is copied.") : L.T(allLeft ? "They're in a OneDrive folder, but OneDrive isn't running here with an account." : "If the drive fails or the PC is stolen, they're gone.") + " " + L.T("If you copy them yourself, right-click this line and choose Ignore this."));
            }
            if (overview != null) overview.Page = "dialog:backup";
            return l;
        }

        // The Overview's line.
        public static List<Finding> Check()
        {
            string v; Sev w; Finding o;
            Judge(Read(), DateTime.Now, out v, out w, out o);
            return o == null ? new List<Finding>() : new List<Finding> { o };
        }

        public static void Fix(IWin32Window owner, string fix)
        {
            if (fix == "mybackup") { CopyDialog.Open(owner); return; }
            if (fix == "filehistory") Util.Open("control.exe /name Microsoft.FileHistory");
            else if (fix == "onedrive")
            {
                // Through Explorer: OneDrive refuses to run as administrator.
                string exe = OneExe();
                if (exe != null) try { Process.Start(Path.Combine(Util.W, "explorer.exe"), "\"" + exe + "\""); } catch (Exception ex) { Util.Log("Starting OneDrive: " + ex.Message); }
            }
            else if (fix.StartsWith("url:")) Util.Open(fix.Substring(4));
        }
    }

    class BackupDialog : Form
    {
        readonly DataGridView grid;
        readonly Label verdict;
        readonly Button again;
        readonly BackupInput given;

        public static void Open(IWin32Window owner) { using (var d = new BackupDialog()) d.ShowDialog(owner); }

        internal BackupDialog(BackupInput sample) : this() { given = sample; }   // the screenshot test's made-up PC

        internal BackupDialog()
        {
            Text = L.T("Backup check"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Ui.S(860), Ui.S(480)); MinimumSize = new Size(Ui.S(640), Ui.S(400));
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Bg, Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), 0) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.Controls.Add(new Label { UseMnemonic = false, Text = L.T("Would your own files survive a broken drive or a stolen PC? This looks at where your folders are and which copy programs run. It only reads settings, never your files, and it can't see copies you make by hand."),
                                       ForeColor = Theme.Muted, AutoSize = true, MaximumSize = new Size(Ui.S(810), 0), Margin = new Padding(0, Ui.S(4), 0, Ui.S(8)) });
            verdict = new Label { UseMnemonic = false, Font = Theme.Bold, AutoSize = true, MaximumSize = new Size(Ui.S(810), 0), Margin = new Padding(0, 0, 0, Ui.S(8)) };
            t.Controls.Add(verdict);
            grid = Ui.Grid();
            grid.MultiSelect = false;
            var dot = Ui.Col(grid, "", 4);
            dot.AutoSizeMode = DataGridViewAutoSizeColumnMode.None; dot.Width = Ui.S(34); dot.SortMode = DataGridViewColumnSortMode.NotSortable;
            dot.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            dot.DefaultCellStyle.Font = new Font("Segoe UI", 12f);
            Ui.Tr(Ui.Col(grid, "What was checked", 34));
            Ui.Tr(Ui.Col(grid, "What to do / details", 52));
            var act = Ui.Tr(Ui.Col(grid, "Action", 16));
            act.DefaultCellStyle.Font = Theme.Bold;
            act.DefaultCellStyle.ForeColor = act.DefaultCellStyle.SelectionForeColor = Theme.Accent;
            Ui.Wrap(grid, 1, 2);
            grid.CellClick += async (s, e) =>
            {
                var f = e.RowIndex >= 0 && e.ColumnIndex == 3 ? grid.Rows[e.RowIndex].Tag as Finding : null;
                if (f == null || f.Fix == null) return;
                Backups.Fix(this, f.Fix);
                if (f.Fix == "mybackup") await Check();
            };
            t.Controls.Add(grid);
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(t);
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), Ui.S(12), 0) };
            var close = Ui.Btn("Close", (s, e) => Close());
            again = Ui.Btn("Check again", async (s, e) => await Check(), true);
            bar.Controls.Add(close); bar.Controls.Add(again);
            bar.Controls.Add(Ui.Btn("Back up my files", async (s, e) => { CopyDialog.Open(this); await Check(); }));
            Controls.Add(bar);
            CancelButton = close;
            Load += async (s, e) => await Check();
        }

        async Task Check()
        {
            again.Enabled = false;
            verdict.Text = L.T("Checking…"); verdict.ForeColor = Theme.Text;
            grid.Rows.Clear();
            var i = given;
            if (i == null) await Task.Run(() => i = Backups.Read());
            if (IsDisposed) return;
            again.Enabled = true;
            string say; Sev worst; Finding o;
            var l = Backups.Judge(i, DateTime.Now, out say, out worst, out o);
            verdict.Text = say;
            verdict.ForeColor = Theme.For(worst == Sev.Info ? Sev.Good : worst);
            foreach (var f in l)
            {
                int r = grid.Rows.Add("●", f.Title, f.Detail, f.Fix != null ? f.FixText : "");
                grid.Rows[r].Tag = f;
                grid.Rows[r].Cells[0].Style.ForeColor = grid.Rows[r].Cells[0].Style.SelectionForeColor = Theme.For(f.Sev);
            }
            grid.ClearSelection();
        }
    }
}
