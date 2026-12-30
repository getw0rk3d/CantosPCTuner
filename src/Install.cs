using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCTuner
{
    // Settings → Install on this PC. The program needs no installing; this is for people who want it in the Start menu and in
    // Windows' list of installed apps. It goes to Program Files, where only an administrator can change it, because it runs
    // as administrator itself. Removing it takes away everything it put on the PC, and the settings too when that's ticked.
    static class Installer
    {
        public const string AppName = "Cantos PC Tuner", KeyName = "CantosPCTuner"; const string UninstallPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        // The self-test puts folders and a registry key of its own here.
        internal static string Programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Menu = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), Desktop = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), KeyPath = UninstallPath, Source = Application.ExecutablePath;
        internal static RegistryHive Hive = RegistryHive.LocalMachine;

        public static string Folder { get { return Path.Combine(Programs, AppName); } }
        public static string Exe { get { return Path.Combine(Folder, "CantosPCTuner.exe"); } }
        internal static string MenuLink { get { return Path.Combine(Menu, AppName + ".lnk"); } }
        internal static string DeskLink { get { return Path.Combine(Desktop, AppName + ".lnk"); } }

        static readonly bool here = string.Equals(Path.GetDirectoryName(Application.ExecutablePath), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AppName), StringComparison.OrdinalIgnoreCase);
        // This very copy is the installed one.
        public static bool Here { get { return here; } }

        // The version that's installed, or null.
        public static Version Installed
        {
            get { if (!File.Exists(Exe)) return null; using (var b = RegistryKey.OpenBaseKey(Hive, RegistryView.Registry64)) using (var k = b.OpenSubKey(KeyPath + "\\" + KeyName)) { if (k == null) return null; try { return AssemblyName.GetAssemblyName(Exe).Version; } catch (Exception) { return new Version(0, 0); } } }
        }

        static void Link(string lnk, string target)
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell"); object sh = Activator.CreateInstance(t), sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
            Action<string, object> set = (n, v) => sc.GetType().InvokeMember(n, BindingFlags.SetProperty, null, sc, new[] { v }); set("TargetPath", target); set("WorkingDirectory", Path.GetDirectoryName(target)); set("Description", L.T("Cleans, uninstalls, checks drivers and repairs Windows")); sc.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
        }

        // Puts this copy there, or a newer one over the older one. Returns null, or what went wrong.
        public static string Install(bool desktop)
        {
            try
            {
                bool was = Installed != null; Directory.CreateDirectory(Folder);
                if (!string.Equals(Path.GetFullPath(Source), Path.GetFullPath(Exe), StringComparison.OrdinalIgnoreCase))
                {
                    string old = Exe + ".old"; if (File.Exists(old)) try { File.Delete(old); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    if (File.Exists(Exe)) try { File.Copy(Source, Exe, true); } catch (IOException) { File.Move(Exe, old); File.Copy(Source, Exe); } else File.Copy(Source, Exe);   // a running one can be renamed, not overwritten
                    Motw.Clear(Exe); string read = Path.Combine(Path.GetDirectoryName(Source), "README.md"); if (File.Exists(read)) File.Copy(read, Path.Combine(Folder, "README.md"), true);
                }
                Link(MenuLink, Exe); if (desktop) Link(DeskLink, Exe); Register();
                History.Add("Settings", was ? "Updated the installed copy" : "Installed Cantos PC Tuner on this PC", Folder, "", "", "To remove it: Settings → Install on this PC, or Windows' list of installed apps."); return null;
            }
            catch (Exception ex) { Util.Log("Install: " + ex); return ex.Message; }
        }

        static void Register()
        {
            using (var b = RegistryKey.OpenBaseKey(Hive, RegistryView.Registry64)) using (var k = b.CreateSubKey(KeyPath + "\\" + KeyName))
            {
                k.SetValue("DisplayName", AppName); k.SetValue("DisplayVersion", AssemblyName.GetAssemblyName(Exe).Version.ToString(3)); k.SetValue("Publisher", "Cantos"); k.SetValue("DisplayIcon", Exe); k.SetValue("InstallLocation", Folder); k.SetValue("UninstallString", "\"" + Exe + "\" --uninstall");
                k.SetValue("URLInfoAbout", "https://github.com/" + Updater.Repo); k.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024), RegistryValueKind.DWord); k.SetValue("NoModify", 1, RegistryValueKind.DWord); k.SetValue("NoRepair", 1, RegistryValueKind.DWord); if (k.GetValue("InstallDate") == null) k.SetValue("InstallDate", DateTime.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
            }
        }

        // After an update from inside the program, Windows' list should say the new version too.
        public static void Refresh()
        {
            if (!Here || !Util.IsAdmin) return;
            try { using (var b = RegistryKey.OpenBaseKey(Hive, RegistryView.Registry64)) using (var k = b.OpenSubKey(KeyPath + "\\" + KeyName)) if (k == null || (k.GetValue("DisplayVersion") as string) == Updater.CurrentText) return; Register(); } catch (Exception ex) { Util.Log("Install: the list of apps wasn't updated: " + ex.Message); }
        }

        // ---------- Removing ----------

        // What runs by itself: the tasks and the icon by the clock. The self-test has a stand-in.
        internal static Func<string> StopAll = () =>
        {
            var bad = new List<string>(); Tray.Set(false, false); foreach (var t in new[] { AutoClean.TaskName, "Cantos PC Tuner weekly clean", StartWatch.TaskName, Watch.TaskName }) { string q = "/TN \"" + t + "\""; if (Util.Run(Util.Sys("schtasks.exe"), "/Query " + q, 15000).Code != 0) continue; if (Util.Run(Util.Sys("schtasks.exe"), "/Delete " + q + " /F", 30000).Code != 0) bad.Add(t); }
            return bad.Count == 0 ? null : string.Join(", ", bad);
        };

        // Windows opened from the installed copy, besides this one.
        internal static bool Open_()
        {
            int me = Process.GetCurrentProcess().Id; foreach (var p in Process.GetProcessesByName("CantosPCTuner")) using (p) try { if (p.Id != me && p.MainWindowHandle != IntPtr.Zero && string.Equals(p.MainModule.FileName, Exe, StringComparison.OrdinalIgnoreCase)) return true; } catch (Exception) { }
            return false;
        }

        static void Gone(string file) { if (File.Exists(file)) File.Delete(file); }

        // Takes the program off this PC. data: also its settings, History and the backups for Undo. Only files it put there itself
        // are deleted; a folder with something else in it stays. Returns what's left over, or null.
        public static string Remove(bool data)
        {
            var left = new List<string>(); Action<string, Action> step = (what, a) => { try { a(); } catch (Exception ex) { Util.Log("Uninstall: " + what + ": " + ex.Message); left.Add(what); } };
            step(L.T("scheduled tasks"), () => { string s = StopAll(); if (s != null) throw new IOException(s); }); step(MenuLink, () => Gone(MenuLink)); step(DeskLink, () => Gone(DeskLink));
            step(Exe, () =>
            {
                if (File.Exists(Exe)) try { File.Delete(Exe); } catch (Exception) { string away = Path.Combine(Path.GetTempPath(), "CantosPCTuner-removed-" + DateTime.Now.Ticks + ".exe"); File.Move(Exe, away); Fs.DeleteAtRestart(away); }   // it's this very program: it goes the next time Windows starts
                Gone(Exe + ".old"); Gone(Path.Combine(Folder, "README.md")); if (Directory.Exists(Folder) && !Directory.EnumerateFileSystemEntries(Folder).Any()) Directory.Delete(Folder);
            });
            step(L.T("Windows' list of apps"), () => { using (var b = RegistryKey.OpenBaseKey(Hive, RegistryView.Registry64)) using (var k = b.OpenSubKey(KeyPath, true)) if (k != null) k.DeleteSubKeyTree(KeyName, false); });
            if (data) step(Util.AppDir, () => TakeData(Util.AppDir)); return left.Count == 0 ? null : string.Join("\n", left);
        }

        // Only a folder with the program's own name: CANTOSPCTUNER_DATA may point at one with somebody's files in it. Kept folders of
        // removed programs can have read-only files and links in them; a link goes, what it leads to stays.
        internal static void TakeData(string dir)
        {
            if (!Directory.Exists(dir)) return; if (!string.Equals(Path.GetFileName(dir.TrimEnd('\\')), "CantosPCTuner", StringComparison.OrdinalIgnoreCase)) throw new IOException("not its own folder");
            Fs.DeleteTree(dir); if (Directory.Exists(dir)) throw new IOException("not all of it could be deleted");
        }

        // Runs this program once more as administrator, for one of the two windows below. False: the user said no.
        internal static bool Elevate(string exe, string what) { if (!Power.Armed) return false; try { Process.Start(new ProcessStartInfo(exe, what) { UseShellExecute = true, Verb = "runas" }); return true; } catch (System.ComponentModel.Win32Exception) { return false; } }

        // --install and --uninstall: only the window for it.
        public static int Run(bool remove) { if (!Util.IsAdmin) { Elevate(Application.ExecutablePath, remove ? "--uninstall" : "--install"); return 0; } if (remove) using (var d = new RemoveDialog { StartPosition = FormStartPosition.CenterScreen, ShowInTaskbar = true }) Application.Run(d); else using (var d = new InstallDialog { StartPosition = FormStartPosition.CenterScreen, ShowInTaskbar = true }) Application.Run(d); return 0; }
    }

    class InstallDialog : CardDialog
    {
        readonly CheckBox desk; readonly Button go, open; readonly Label says; internal bool Done, Leave;

        internal InstallDialog() : base("Install on this PC", 620)
        {
            var was = Installer.Installed; bool newer = was != null && !Installer.Here;
            var p = Part(was == null ? "Do you want it installed?" : L.F("Version {0} is installed", was.ToString(3)), was == null ? "It isn't needed: the file you downloaded works as it is, also from a USB stick. Installed, it's in the Start menu and in Windows' list of apps, and any user of this PC can open it." : "This copy goes over the installed one. Your settings and History stay.");
            p.Controls.Add(new Label { UseMnemonic = false, AutoSize = true, MaximumSize = new Size(Inside, 0), Font = Theme.Base, ForeColor = Theme.Text, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(10), 0, 0), Text = L.F("It goes to: {0}", Installer.Folder) });
            desk = Tick("Also put it on the desktop", File.Exists(Installer.DeskLink)); p.Controls.Add(desk); says = Says(p);
            go = Ui.Btn(newer ? "Update the installed copy" : "Install", (s, e) => Go(), true); open = Ui.Btn("Open the installed one", (s, e) => { if (Power.Armed) try { Process.Start(new ProcessStartInfo(Installer.Exe, "") { UseShellExecute = true }); Leave = true; Close(); } catch (Exception ex) { Tell(says, Sev.Bad, ex.Message); } }, true); open.Visible = false; foot.Controls.Add(go); foot.Controls.Add(open); if (Installer.Here) go.Enabled = false; Ready();
        }

        internal void Go()
        {
            go.Enabled = false; string err = Installer.Install(desk.Checked); if (err != null) { go.Enabled = true; Tell(says, Sev.Bad, L.F("That didn't work: {0}", err)); return; }
            Done = true; go.Visible = false; open.Visible = true; close.Text = L.T("Close"); Tell(says, Sev.Good, L.T("Installed. You find it in the Start menu. The file you downloaded isn't needed any more, so you can delete it.")); open.Focus();
        }
        internal string Answer { get { return says.Text; } } internal CheckBox Desk { get { return desk; } }
    }

    class RemoveDialog : CardDialog
    {
        readonly CheckBox data; readonly Button go; readonly Label says; internal bool Done;

        internal RemoveDialog() : base("Remove Cantos PC Tuner", 620)
        {
            var p = Part("Remove it from this PC?", "The program, its shortcuts, weekly maintenance, the alerts and the icon by the clock go. What it changed in Windows stays as it is: to take some of that back, open History first and undo it there."); data = Tick("Also delete its settings, History and the backups for Undo", false); p.Controls.Add(data);
            p.Controls.Add(new Label { UseMnemonic = false, AutoSize = true, MaximumSize = new Size(Inside - Ui.S(20), 0), Font = Theme.Base, ForeColor = Theme.Muted, BackColor = Theme.Panel, Margin = new Padding(Ui.S(20), Ui.S(2), 0, 0), Text = L.F("They're in {0}. Folders of removed programs that still wait there for their 30 days go with them.", Util.AppDir) });
            says = Says(p); go = Ui.Btn("Remove", (s, e) => Go(), true); foot.Controls.Add(go); close.Text = L.T("Cancel"); Ready();
        }

        internal void Go()
        {
            if (Installer.Open_()) { Tell(says, Sev.Warn, L.T("Cantos PC Tuner is still open. Close its window, then press Remove again.")); return; }
            go.Enabled = data.Enabled = false; Cursor = Cursors.WaitCursor; string left = Installer.Remove(data.Checked); Cursor = Cursors.Default; Done = true; go.Visible = false; close.Text = L.T("Close");
            Tell(says, left == null ? Sev.Good : Sev.Warn, left == null ? L.T("It's gone from this PC. Thanks for using it.") : L.T("Removed, but this stayed:") + "\n" + left);
        }
        internal string Answer { get { return says.Text; } } internal CheckBox Data { get { return data; } }
    }
}
