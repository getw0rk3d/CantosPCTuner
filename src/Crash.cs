using System;
using System.Drawing;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCTuner
{
    // An error nobody expected: logged, then shown in a window with the details to copy for a bug report.
    // The details hold the version, Windows and the error itself; no names, paths of the user's files or settings.
    static class Crash
    {
        public const string IssuesUrl = "https://github.com/getw0rk3d/CantosPCTuner/issues";
        static bool showing;

        public static void Hook()
        {
            Application.ThreadException += (s, e) => Show(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                var ex = e.ExceptionObject as Exception;
                Util.Log("Fatal error: " + e.ExceptionObject);
                if (ex != null && !Program.Testing) try { Show(ex); } catch { }
            };
            // A background task that failed and nobody looked at: log it, don't end the program.
            TaskScheduler.UnobservedTaskException += (s, e) => { Util.Log("Background error: " + e.Exception); e.SetObserved(); };
        }

        public static void Show(Exception ex)
        {
            Util.Log("UI error: " + ex);
            if (showing || Program.Testing) return;
            showing = true;
            try { using (var d = new CrashDialog(Details(ex))) d.ShowDialog(); }
            finally { showing = false; }
        }

        public static string Details(Exception ex)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Cantos PC Tuner " + Updater.CurrentText);
            sb.AppendLine("Windows: " + WindowsText());
            sb.AppendLine("Language: " + (L.Es ? "es" : "en") + ", administrator: " + (Util.IsAdmin ? "yes" : "no"));
            sb.AppendLine("Time: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine();
            sb.Append(ex == null ? "(no details)" : ex.ToString());
            return sb.ToString();
        }

        public static string WindowsText()
        {
            try
            {
                using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var k = b.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (k == null) return Environment.OSVersion.VersionString;
                    string name = Util.RegStr(k, "ProductName") ?? "Windows", ver = Util.RegStr(k, "DisplayVersion") ?? Util.RegStr(k, "ReleaseId") ?? "";
                    string build = Util.RegStr(k, "CurrentBuild") ?? "";
                    object ubr = k.GetValue("UBR");
                    int b2;
                    // Windows 11 still says "Windows 10" in ProductName; the build number tells them apart.
                    if (int.TryParse(build, out b2) && b2 >= 22000) name = name.Replace("Windows 10", "Windows 11");
                    return (name + " " + ver).Trim() + " (build " + build + (ubr is int ? "." + ubr : "") + ")" + (Environment.Is64BitOperatingSystem ? ", 64-bit" : ", 32-bit") + (Util.Arm ? ", ARM64" + (Util.Native ? "" : ", translated") : "");
                }
            }
            catch { return Environment.OSVersion.VersionString; }
        }
    }

    class CrashDialog : Form
    {
        public CrashDialog(string details)
        {
            Text = L.T("Something went wrong"); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            Size = new Size(Ui.S(720), Ui.S(500)); StartPosition = FormStartPosition.CenterScreen;
            MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = true; Padding = new Padding(Ui.S(16));
            var head = Ui.Lbl("Cantos PC Tuner ran into a problem it didn't expect", Theme.Head, Theme.Text);
            head.Dock = DockStyle.Top; Ui.Grow(head, 30);
            var say = Ui.Hint("You can carry on. If it keeps happening, press Report the problem: you see everything before it's sent. The details only hold the version, Windows and the error itself.");
            say.Dock = DockStyle.Top; say.TextAlign = ContentAlignment.TopLeft;
            var box = new ConsoleBox { Dock = DockStyle.Fill, Text = details };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(50), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(10), 0, 0) };
            var close = Ui.Btn("Close", (s, e) => Close(), true);
            var copy = Ui.Btn("Copy details", null);
            copy.Click += (s, e) => { try { Clipboard.SetText(details); copy.Text = L.T("✓ Copied"); } catch { } };
            var report = Ui.Btn("Report the problem", (s, e) => ReportDialog.Open(this, details));
            var log = Ui.Btn("Open the action log", (s, e) => Util.Open(Util.LogFile));
            bar.Controls.Add(close); bar.Controls.Add(copy); bar.Controls.Add(report); bar.Controls.Add(log);
            Controls.Add(box); Controls.Add(bar); Controls.Add(say); Controls.Add(head);
            AcceptButton = close; CancelButton = close;
        }
    }
}
