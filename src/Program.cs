using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
[assembly: System.Reflection.AssemblyTitle("Cantos PC Tuner")]
[assembly: System.Reflection.AssemblyDescription("Cleans, uninstalls, checks drivers and repairs Windows")]
[assembly: System.Reflection.AssemblyProduct("Cantos PC Tuner")]
[assembly: System.Reflection.AssemblyCompany("Cantos")]
[assembly: System.Reflection.AssemblyCopyright("Copyright (c) 2026 getw0rk3d. MIT License.")]
[assembly: System.Reflection.AssemblyVersion("1.3.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.3.0.0")]

namespace PCTuner
{
    static class Program
    {
        public static bool Testing;   // snapshot runs: don't read or save the window size

        [STAThread]
        static int Main(string[] args)
        {
            // Spanish: dates, days and times in Spanish too (Mexican Spanish formats when Windows isn't already set to Spanish).
            if (L.Es && System.Globalization.CultureInfo.CurrentCulture.TwoLetterISOLanguageName != "es")
            {
                System.Globalization.CultureInfo.DefaultThreadCurrentCulture = L.Culture;
                Thread.CurrentThread.CurrentCulture = L.Culture;
            }
            if (args.Contains("--auto-clean")) return AutoClean.Run();
            if (args.Contains("--notify-test"))
            {
                // Test aid: shows the notification weekly maintenance uses, with made-up text. Changes nothing.
                AutoClean.Notify(L.T("Your PC needs a look"), L.T("This is a test of the weekly maintenance notification. Click to open Cantos PC Tuner."), 1);
                return 0;
            }
            string selftest = Arg(args, "--selftest");
            if (selftest != null) return SelfTest.Run(selftest);
            string report = Arg(args, "--report");
            if (report != null) return Report.Write(report);
            string lo = Arg(args, "--leftovers");
            if (lo != null)
            {
                int i = Array.IndexOf(args, "--leftovers");
                return Report.Leftovers(lo, i + 2 < args.Length ? args[i + 2] : "");
            }
            string ot = Arg(args, "--offline-test");
            if (ot != null) return OfflineTest(ot, args.Skip(Array.IndexOf(args, "--offline-test") + 2).ToArray());
            string snap = Arg(args, "--snapshot");

            if (!Util.IsAdmin && snap == null && !args.Contains("--no-elevate"))
            {
                try
                {
                    Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--elevated") { UseShellExecute = true, Verb = "runas" });
                    return 0;
                }
                catch (System.ComponentModel.Win32Exception) { /* the user said no: carry on in limited mode */ }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Crash.Hook();   // unexpected errors: logged, then a window with details to copy
            if (snap != null) { Testing = true; Snapshot(snap, args.Contains("--scan-disk"), Arg(args, "--size")); return 0; }
            Application.Run(new MainForm());
            return 0;
        }

        static string Arg(string[] a, string name)
        {
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        // Test aid: opens every page off-screen and saves a picture of each.
        static void Snapshot(string dir, bool scanDisk, string size)
        {
            Directory.CreateDirectory(dir);
            var f = new MainForm { StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), ShowInTaskbar = false };
            if (size != null)
            {
                var wh = size.Split('x');
                f.MinimumSize = new Size(100, 100);
                f.Size = new Size(int.Parse(wh[0]), int.Parse(wh[1]));
            }
            f.Show();
            Wait(1000);
            if (scanDisk)
            {
                // Read-only: runs Disk space → Scan drive on the first drive and saves the result.
                f.Go("disk");
                var page = f.Get<Page>("disk");
                Wait(600);
                var scan = Find(page, "Scan drive") as Button;
                if (scan != null) scan.PerformClick();
                WaitIdle(page, 600000);
                Wait(800);
                Save(f, Path.Combine(dir, "disk-scanned.png"));
                f.Close();
                return;
            }
            foreach (var key in f.Keys.Where(k => k != "overview"))
            {
                f.Go(key);
                WaitIdle(f.Get<Page>(key), 180000);
                Wait(800);
                Save(f, Path.Combine(dir, key + ".png"));
            }
            f.Go("drivers:4");
            WaitIdle(f.Get<Page>("drivers"), 180000);
            Wait(800);
            Save(f, Path.Combine(dir, "drivers-components.png"));
            f.Go("drivers:5");
            Wait(800);
            Save(f, Path.Combine(dir, "drivers-tools.png"));
            f.Go("programs:3");                      // Set up a PC: reads which apps are installed
            Wait(400);
            WaitIdle(f.Get<Page>("programs"), 180000);
            Wait(800);
            Save(f, Path.Combine(dir, "programs-kit.png"));
            f.Go("disk:1");
            Wait(600);
            Save(f, Path.Combine(dir, "disk-dupes.png"));
            f.Go("disk:2");
            Wait(600);
            Save(f, Path.Combine(dir, "disk-unlock.png"));
            foreach (var shot in new[] { new[] { "disk:3", "disk", "disk-health" }, new[] { "security:1", "security", "security-extensions" }, new[] { "startup:1", "startup", "startup-services" },
                                         new[] { "startup:2", "startup", "startup-tasks" }, new[] { "startup:3", "startup", "startup-menu" } })
            {
                f.Go(shot[0]);
                Wait(400);
                WaitIdle(f.Get<Page>(shot[1]), 180000);
                Wait(800);
                Save(f, Path.Combine(dir, shot[2] + ".png"));
            }
            f.Go("settings");
            Wait(400);
            f.Get<SettingsPage>("settings").ScrollToEnd();
            Wait(600);
            Save(f, Path.Combine(dir, "settings-bottom.png"));
            using (var w = new WelcomeDialog { StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000) })
            {
                w.Show(f);
                Wait(600);
                Save(w, Path.Combine(dir, "welcome.png"));
                w.Close();
            }
            f.Go("overview");
            WaitIdle(f.Get<Page>("overview"), 420000);
            Wait(800);
            Save(f, Path.Combine(dir, "overview.png"));
            using (var h = new ScoreHistoryDialog { StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000) })
            {
                h.Show(f);
                Wait(600);
                Save(h, Path.Combine(dir, "score-history.png"));
                h.Close();
            }
            string crash;
            try { throw new InvalidOperationException("This is a test error for the picture."); } catch (Exception ex) { crash = Crash.Details(ex); }
            using (var c = new CrashDialog(crash) { StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000) })
            {
                c.Show(f);
                Wait(600);
                Save(c, Path.Combine(dir, "crash.png"));
                c.Close();
            }
            f.Close();
        }

        // Test aid: saves the named runtimes into <dir>\Runtimes and checks each saved installer
        // (signature, quiet switches). Installs nothing. Extra args: files whose signature to check.
        static int OfflineTest(string dir, string[] extra)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("Online: " + Net.Online() + "   winget: " + OfflineKit.HasWinget);
            string root = Path.Combine(dir, "Runtimes");
            var want = new[] { "Microsoft.VCRedist.2005.x86", "Microsoft.VCRedist.2015+.x64", "Microsoft.DotNet.DesktopRuntime.10", "Microsoft.EdgeWebView2Runtime", "directx" };
            foreach (var r in Drivers.Runtimes(new System.Collections.Generic.List<InstalledProgram>()).Where(r => want.Contains(r.Special ?? r.WingetId)))
            {
                var t = DateTime.Now;
                int code = OfflineKit.Save(r, (l, p) => { }, CancellationToken.None, root);
                string f = OfflineKit.Saved(r, root);
                string why = "";
                bool signed = f != null && OfflineKit.SignedByMicrosoft(f, out why);
                string sw = f != null && File.Exists(Path.Combine(Path.GetDirectoryName(f), "switches.txt")) ? File.ReadAllText(Path.Combine(Path.GetDirectoryName(f), "switches.txt")) : "(none)";
                sb.AppendLine(r.Name + ": save=" + code + " in " + (int)(DateTime.Now - t).TotalSeconds + "s, file=" + (f == null ? "-" : Path.GetFileName(f) + " " + Util.Size(new FileInfo(f).Length)) +
                              ", signed=" + signed + (why.Length > 0 ? " (" + why + ")" : "") + ", switches=[" + sw + "]");
            }
            foreach (var e in extra)
            {
                string why;
                bool ok = OfflineKit.SignedByMicrosoft(e, out why);
                sb.AppendLine("Check " + e + ": " + ok + (why.Length > 0 ? " (" + why + ")" : ""));
            }
            File.WriteAllText(Path.Combine(dir, "offline-test.txt"), sb.ToString());
            return 0;
        }

        static Control Find(Control root, string text)
        {
            foreach (Control c in root.Controls)
            {
                if (c is Button && c.Text == text) return c;
                var hit = Find(c, text);
                if (hit != null) return hit;
            }
            return null;
        }

        static void Wait(int ms)
        {
            var end = DateTime.Now.AddMilliseconds(ms);
            while (DateTime.Now < end) { Application.DoEvents(); Thread.Sleep(20); }
        }

        static void WaitIdle(Page p, int maxMs)
        {
            Wait(600);
            var end = DateTime.Now.AddMilliseconds(maxMs);
            while (p.Busy && DateTime.Now < end) { Application.DoEvents(); Thread.Sleep(30); }
        }

        static void Save(Form f, string path)
        {
            using (var bmp = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                bmp.Save(path, ImageFormat.Png);
            }
        }
    }
}
