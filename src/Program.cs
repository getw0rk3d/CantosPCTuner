using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
[assembly: System.Reflection.AssemblyTitle("Cantos PC Tuner")]
[assembly: System.Reflection.AssemblyDescription("Cleans, uninstalls, checks drivers and repairs Windows")]
[assembly: System.Reflection.AssemblyProduct("Cantos PC Tuner")]
[assembly: System.Reflection.AssemblyCompany("Cantos")]
[assembly: System.Reflection.AssemblyCopyright("Copyright (c) 2026 getw0rk3d. MIT License.")]
[assembly: System.Reflection.AssemblyVersion("3.4.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("3.4.0.0")]

namespace PCTuner
{
    static class Program
    {
        public static string FirstPage = "overview";
        public static string Wanted;   // from a notification or the icon by the clock: startup, cleaner, settings or network
        public static bool Testing;   // snapshot runs: don't read or save the window size

        [STAThread]
        static int Main(string[] args)
        {
            if (IntPtr.Size == 4) { MessageBox.Show(L.T("Cantos PC Tuner needs a 64-bit Windows. This one is 32-bit."), "Cantos PC Tuner", MessageBoxButtons.OK, MessageBoxIcon.Information); return 3; }
            // Spanish: dates, days and times in Spanish too (Mexican Spanish formats when Windows isn't already set to Spanish).
            // And everywhere: years and letters that work the same in every country (L.Steady).
            if (!ReferenceEquals(L.Culture, L.Region))
            {
                System.Globalization.CultureInfo.DefaultThreadCurrentCulture = L.Culture;
                Thread.CurrentThread.CurrentCulture = L.Culture;
            }
            if (args.Contains("--auto-clean")) return AutoClean.Run();
            if (args.Contains("--startup-watch")) return StartWatch.Run();
            if (args.Contains("--watch")) return Watch.Run();
            Wanted = Arg(args, "--page");
            if (Wanted == "startup" || Wanted == "cleaner" || Wanted == "settings") FirstPage = Wanted; else if (Wanted == "network") FirstPage = "repair"; else if (Wanted == null || !Wanted.StartsWith("thispc:") && !(Wanted.StartsWith("tool:") && MyTools.Get(Wanted.Substring(5)) != null)) Wanted = null;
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
            string lf = Arg(args, "--leftover-folders");
            if (lf != null) return Report.LeftoverFolders(lf, Arg(args, "--root"), Arg(args, "--startup"));
            string lo = Arg(args, "--leftovers");
            if (lo != null)
            {
                int i = Array.IndexOf(args, "--leftovers");
                return Report.Leftovers(lo, i + 2 < args.Length ? args[i + 2] : "");
            }
            string ot = Arg(args, "--offline-test");
            if (ot != null) return OfflineTest(ot, args.Skip(Array.IndexOf(args, "--offline-test") + 2).ToArray());
            string help = Arg(args, "--help-data"); if (help != null) { File.WriteAllText(help, HelpText.Data(), new System.Text.UTF8Encoding(false)); return 0; }   // for the help page on the web
            string snap = Arg(args, "--snapshot");

            if (snap == null && Arg(args, "--dpi-test") == null)
            {
                string real = Updater.Real(Application.ExecutablePath);   // started through winget's link: carry on as the real file
                if (real != null) try { Process.Start(new ProcessStartInfo(real, string.Join(" ", args.Select(a => a.Contains(' ') ? "\"" + a + "\"" : a))) { UseShellExecute = true }); return 0; } catch (System.ComponentModel.Win32Exception) { }
            }

            if (args.Contains("--install") || args.Contains("--uninstall")) { Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Crash.Hook(); Power.Arm(); return Installer.Run(args.Contains("--uninstall")); }   // only the window for it

            if (args.Contains("--tray")) { Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Crash.Hook(); Power.Arm(); return Tray.Run(); }   // the icon by the clock

            if (!Util.IsAdmin && snap == null && Arg(args, "--dpi-test") == null && !args.Contains("--no-elevate"))
            {
                try
                {
                    Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--elevated" + (Wanted != null ? " --page " + Wanted : "")) { UseShellExecute = true, Verb = "runas" });
                    return 0;
                }
                catch (System.ComponentModel.Win32Exception) { /* the user said no: carry on in limited mode */ }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Crash.Hook();   // unexpected errors: logged, then a window with details to copy
            if (snap != null) { Testing = true; InLoop(() => Snapshot(snap, args.Contains("--scan-disk"), Arg(args, "--size"))); return 0; }
            if (Arg(args, "--dpi-test") != null) { Testing = true; InLoop(() => DpiTest(Arg(args, "--dpi-test"))); return 0; }
            Power.Arm();   // only here: every test mode has returned above
            Application.AddMessageFilter(new HelpText.Watch());
            Application.Run(new MainForm());
            return 0;
        }

        static string Arg(string[] a, string name)
        {
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        // Test aid: opens every page off-screen and saves a picture of each.
        // The picture modes run inside a real message loop, like the app does. Outside one, WinForms drops its UI context each
        // time a pause (DoEvents) ends, so the pages' awaits carried on on background threads: their lists then got scroll
        // bars owned by those threads, and drawing the window for a picture waited on them (up to forever).
        static void InLoop(Action a)
        {
            var ctx = new ApplicationContext();
            Exception err = null;
            var go = new System.Windows.Forms.Timer { Interval = 1 };
            go.Tick += (s, e) =>
            {
                go.Stop(); go.Dispose();
                try { a(); } catch (Exception ex) { err = ex; } finally { ctx.ExitThread(); }
            };
            go.Start();
            Application.Run(ctx);
            if (err != null) throw new Exception("Test run failed", err);
        }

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
            f.Go("drivers:5");
            WaitIdle(f.Get<Page>("drivers"), 180000);
            Wait(800);
            Save(f, Path.Combine(dir, "drivers-components.png"));
            f.Go("drivers:6");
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
            foreach (var shot in new[] { new[] { "disk:3", "disk", "disk-health" }, new[] { "security:1", "security", "security-extensions" }, new[] { "security:2", "security", "security-privacy" }, new[] { "drivers:3", "drivers", "drivers-history" }, new[] { "startup:1", "startup", "startup-services" },
                                         new[] { "startup:2", "startup", "startup-tasks" }, new[] { "startup:3", "startup", "startup-menu" }, new[] { "startup:4", "startup", "startup-running" }, new[] { "programs:4", "programs", "programs-leftovers" } })
            {
                Util.Log("Snapshot: opening " + shot[0]);
                f.Go(shot[0]);
                Wait(400);
                WaitIdle(f.Get<Page>(shot[1]), 180000);
                Wait(800);
                if (shot[2] == "startup-running") Wait(3000);   // two looks, then one update
                Util.Log("Snapshot: saving " + shot[2]);
                Save(f, Path.Combine(dir, shot[2] + ".png"));
            }
            f.Go("programs:0");
            WaitIdle(f.Get<Page>("programs"), 180000);
            f.Get<ProgramsPage>("programs").ShowUnused(true);
            Wait(600);
            Save(f, Path.Combine(dir, "programs-unused.png"));
            f.Get<ProgramsPage>("programs").ShowUnused(false);
            SaveRightClick(f, "programs:0", Path.Combine(dir, "programs-rightclick.png"));
            SaveRightClick(f, "startup:0", Path.Combine(dir, "startup-rightclick.png"));
            SaveButtonMenu(f, "startup:0", "Start later", Path.Combine(dir, "startup-later.png"));
            f.Go("settings");
            Wait(400);
            f.Get<SettingsPage>("settings").ScrollToEnd();
            Wait(600);
            Save(f, Path.Combine(dir, "settings-bottom.png"));
            // Find a tool: the matches for a word, then where the best one leads.
            f.Go("cleaner");
            Wait(400);
            f.FindTest(L.Es ? "dns" : "dns");
            Wait(400);
            SaveOver(f, f.FindList, Path.Combine(dir, "find.png"));
            f.FindTest(L.Es ? "servicios" : "services");
            Wait(400);
            SaveOver(f, f.FindList, Path.Combine(dir, "find-services.png"));
            f.FindTest("dns", true);
            Wait(500);
            Save(f, Path.Combine(dir, "find-opened.png"));
            f.FindTest(L.Es ? "modo sencillo" : "simple mode", true);   // Settings → Look, with the new switches
            Wait(700);
            Save(f, Path.Combine(dir, "settings-look.png"));
            // Simple mode: the same pages with the advanced tools hidden (the test's own settings folder).
            Settings.Simple = true;
            f.SimpleChanged();
            foreach (var shot in new[] { new[] { "startup:0", "simple-startup" }, new[] { "repair", "simple-repair" }, new[] { "drivers:3", "simple-drivers-history" } })
            {
                f.Go(shot[0]);
                Wait(800);
                Save(f, Path.Combine(dir, shot[1] + ".png"));
            }
            f.FindTest("dns");
            Wait(400);
            SaveOver(f, f.FindList, Path.Combine(dir, "simple-find.png"));
            f.FindTest("");
            Settings.Simple = false;
            f.SimpleChanged();
            // The details panel beside lists shows when the window is wider than 1280 (it opens at 1340).
            var was = f.Size;
            f.Size = new Size(Ui.S(1440), Ui.S(800));
            foreach (var shot in new[] { new[] { "startup:0", "startup", "details-startup" }, new[] { "programs:0", "programs", "details-programs" }, new[] { "cleaner", "cleaner", "details-cleaner" },
                                         new[] { "startup:1", "startup", "details-services" }, new[] { "drivers:3", "drivers", "details-drivers-history" } })
            {
                f.Go(shot[0]);
                WaitIdle(f.Get<Page>(shot[1]), 180000);
                Wait(900);
                Save(f, Path.Combine(dir, shot[2] + ".png"));
            }
            // Switched off in Settings (while Drivers is open): gone from the other pages too.
            Settings.Details = false;
            DetailsPane.ApplyAll();
            f.Go("programs:0");
            Wait(600);
            Save(f, Path.Combine(dir, "details-off.png"));
            Settings.Details = true;
            DetailsPane.ApplyAll();
            f.Size = was;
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
            f.Get<OverviewPage>("overview").SelectRow(0);
            Wait(300);
            Save(f, Path.Combine(dir, "overview-selected.png"));
            f.Get<OverviewPage>("overview").SelectRow(-1);
            // Ctrl+number: the pages in the sidebar's order, Ctrl+0 Settings (each one checked, then back to the Overview).
            var keyed = new System.Collections.Generic.List<string>();
            foreach (var k in new[] { System.Windows.Forms.Keys.D3, System.Windows.Forms.Keys.NumPad5, System.Windows.Forms.Keys.D9, System.Windows.Forms.Keys.D0 })
            {
                bool took = f.KeyTest(System.Windows.Forms.Keys.Control | k);
                keyed.Add(k + "=" + (took ? f.Current : "ignored"));
            }
            f.KeyTest(System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.D1);
            Util.Log("Snapshot: keys " + string.Join(", ", keyed) + "; back on " + f.Current);
            Wait(300);
            // Open on findings about one item: the page opens with that row selected (one per page, at most three).
            int opened = 0;
            foreach (var fd in f.Get<OverviewPage>("overview").Shown().Where(x => x.Item != null && x.Page != null).GroupBy(x => x.Page.Split(':')[0]).Select(g => g.First()).Take(3))
            {
                Util.Log("Snapshot: Open on \"" + fd.Title + "\" -> " + fd.Page + " / " + fd.Item);
                f.Open(fd);
                WaitIdle(f.Get<Page>(fd.Page.Split(':')[0]), 180000);
                Wait(1500);
                Save(f, Path.Combine(dir, "overview-open-" + (++opened) + ".png"));
            }
            using (var h = new ScoreHistoryDialog { StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000) })
            {
                h.Show(f);
                Wait(600);
                Save(h, Path.Combine(dir, "score-history.png"));
                h.Close();
            }
            // Repair's two windows that read the PC (restore points need administrator to list anything).
            foreach (var shot in new[] { Tuple.Create<Form, string, int>(new RestorePointsDialog(), "repair-restorepoints", 800), Tuple.Create<Form, string, int>(new DnsDialog(), "repair-dns", 6000), Tuple.Create<Form, string, int>(new SleepDialog(), "repair-sleep", 4000), Tuple.Create<Form, string, int>(new CrashesDialog(), "repair-crashes", 5000), Tuple.Create<Form, string, int>(new SlowDialog(), "overview-slow", 7000), Tuple.Create<Form, string, int>(new SlowDialog(Slow.Sample()), "overview-slow-busy", 3000) })
                using (var d = shot.Item1)
                {
                    d.StartPosition = FormStartPosition.Manual; d.Location = new Point(-30000, -30000);
                    d.Show(f);
                    Wait(shot.Item3);
                    Save(d, Path.Combine(dir, shot.Item2 + ".png"));
                    var dns = d as DnsDialog;
                    if (dns != null)
                    {
                        // The speed test only sends a few lookups: nothing changes.
                        var t = dns.SpeedTest();
                        var until = DateTime.Now.AddSeconds(40);
                        while (!t.IsCompleted && DateTime.Now < until) Wait(200);
                        Wait(300);
                        Save(d, Path.Combine(dir, "repair-dns-test.png"));
                    }
                    d.Close();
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
            DpiTest(dir);
        }

        // Test aid: a display scale change, as Windows sends it when the window moves to a 150% monitor and back,
        // on the Programs page (grids) and the Overview (drawn score ring), plus a window opened while at 150%.
        static void DpiTest(string dir)
        {
            Directory.CreateDirectory(dir);
            var f = new MainForm { StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), ShowInTaskbar = false };
            f.MinimumSize = new Size(100, 100);
            f.Size = new Size(1180, 720);
            f.Show();
            Wait(1000);
            foreach (var page in new[] { "programs", "repair" })
            {
                f.Go(page);
                WaitIdle(f.Get<Page>(page), 120000);
                Wait(500);
                Save(f, Path.Combine(dir, "dpi-" + page + "-100.png"));
                DumpTree(f, Path.Combine(dir, "dpi-" + page + "-100.txt"));
                var b0 = f.Bounds;
                SendDpi(f, 144, new Rectangle(b0.X, b0.Y, b0.Width * 3 / 2, b0.Height * 3 / 2));
                Wait(800);
                Save(f, Path.Combine(dir, "dpi-" + page + "-150.png"));
                DumpTree(f, Path.Combine(dir, "dpi-" + page + "-150.txt"));
                if (page == "repair")
                    using (var h = new BootHistoryDialog(new System.Collections.Generic.List<BootPoint> { new BootPoint { When = DateTime.Now.AddDays(-1), TotalMs = 52000, DesktopMs = 20000 }, new BootPoint { When = DateTime.Now, TotalMs = 41000, DesktopMs = 18000 } })
                           { StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000) })
                    {
                        h.Show(f);
                        Wait(600);
                        Save(h, Path.Combine(dir, "dpi-dialog-150.png"));
                        h.Close();
                    }
                SendDpi(f, 96, b0);
                Wait(800);
                Save(f, Path.Combine(dir, "dpi-" + page + "-100-back.png"));
                DumpTree(f, Path.Combine(dir, "dpi-" + page + "-100-back.txt"));
            }
            f.Close();
        }

        static void DumpTree(Control root, string path)
        {
            var sb = new System.Text.StringBuilder();
            Action<Control, string> walk = null;
            walk = (c, ind) =>
            {
                if (!c.Visible && c.Parent != null) return;
                sb.AppendLine(ind + c.GetType().Name + " '" + (c.Text.Length > 20 ? c.Text.Substring(0, 20) : c.Text) + "' " + c.Bounds + " min=" + c.MinimumSize + " pad=" + c.Padding + " mar=" + c.Margin + " font=" + c.Font.SizeInPoints + (c is ButtonBase || c is Label ? " auto=" + c.AutoSize : ""));
                var g = c as DataGridView;
                if (g != null)
                    foreach (DataGridViewColumn col in g.Columns)
                        sb.AppendLine(ind + "  col '" + col.HeaderText + "' w=" + col.Width + " min=" + col.MinimumWidth + " fill=" + col.FillWeight + " mode=" + col.InheritedAutoSizeMode + (g.Rows.Count > 0 ? " row=" + g.Rows[0].Height : ""));
                foreach (Control x in c.Controls) walk(x, ind + "  ");
            };
            walk(root, "");
            File.WriteAllText(path, sb.ToString());
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref RECT r);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        // Right-clicks the second row of the first list on the page and saves the page with the menu drawn where it opened.
        static void SaveRightClick(MainForm f, string page, string path)
        {
            f.Go(page);
            WaitIdle(f.Get<Page>(page.Split(':')[0]), 180000);
            Wait(500);
            DataGridView g = null;
            Action<Control> find = null;
            find = c => { foreach (Control x in c.Controls) { if (g != null) return; var d = x as DataGridView; if (d != null && d.Visible && d.Rows.Count > 1) { g = d; return; } find(x); } };
            find(f.Get<Page>(page.Split(':')[0]));
            if (g == null) { Util.Log("Snapshot: no list on " + page); return; }
            var r = g.GetRowDisplayRectangle(1, true);
            var at = new Point(r.Left + Math.Min(Ui.S(160), r.Width / 3), r.Top + r.Height / 2);
            var lp = (IntPtr)((at.Y << 16) | (at.X & 0xFFFF));
            SendMessage(g.Handle, 0x0204 /* WM_RBUTTONDOWN */, (IntPtr)2, lp);
            SendMessage(g.Handle, 0x0205 /* WM_RBUTTONUP */, IntPtr.Zero, lp);
            Wait(500);
            var m = Lookup.Shown;
            using (var bmp = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                if (m != null)
                    using (var mb = new Bitmap(m.Width, m.Height))
                    using (var gr = Graphics.FromImage(bmp))
                    {
                        m.DrawToBitmap(mb, new Rectangle(0, 0, m.Width, m.Height));
                        var p = g.PointToScreen(at);
                        gr.DrawImage(mb, p.X - f.Left, p.Y - f.Top);
                    }
                bmp.Save(path, ImageFormat.Png);
            }
            Util.Log("Snapshot: right-click menu " + (m == null ? "didn't open" : "with " + m.Items.Count + " items") + " on " + page);
            if (m != null) m.Close();
            Wait(300);
        }

        // Clicks a toolbar button that opens a menu (Start later) and saves the page with the menu drawn under it.
        static void SaveButtonMenu(MainForm f, string page, string text, string path)
        {
            f.Go(page);
            WaitIdle(f.Get<Page>(page.Split(':')[0]), 180000);
            Wait(500);
            Button b = null;
            Action<Control> find = null;
            find = c => { foreach (Control x in c.Controls) { if (b != null) return; var y = x as Button; if (y != null && y.Visible && y.Text == L.T(text)) { b = y; return; } find(x); } };
            find(f.Get<Page>(page.Split(':')[0]));
            if (b == null) { Util.Log("Snapshot: no button " + text + " on " + page); return; }
            b.PerformClick();
            Wait(500);
            var m = Lookup.Shown;
            using (var bmp = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                if (m != null)
                    using (var mb = new Bitmap(m.Width, m.Height))
                    using (var gr = Graphics.FromImage(bmp))
                    {
                        m.DrawToBitmap(mb, new Rectangle(0, 0, m.Width, m.Height));
                        var p = b.PointToScreen(new Point(0, b.Height));
                        gr.DrawImage(mb, p.X - f.Left, p.Y - f.Top);
                    }
                bmp.Save(path, ImageFormat.Png);
            }
            Util.Log("Snapshot: " + text + " menu " + (m == null ? "didn't open" : "with " + m.Items.Count + " items"));
            if (m != null) m.Close();
            Wait(300);
        }

        static void SendDpi(Form f, int dpi, Rectangle r)
        {
            var rc = new RECT { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom };
            SendMessage(f.Handle, Dpi.WM_DPICHANGED, (IntPtr)(dpi | (dpi << 16)), ref rc);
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

        // DrawToBitmap draws a floating control under the page it sits on, so it's drawn again on top.
        static void SaveOver(Form f, Control over, string path)
        {
            using (var bmp = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                if (over.Visible)
                    using (var ob = new Bitmap(over.Width, over.Height))
                    using (var gr = Graphics.FromImage(bmp))
                    {
                        over.DrawToBitmap(ob, new Rectangle(0, 0, over.Width, over.Height));
                        var p = over.PointToScreen(Point.Empty);
                        gr.DrawImage(ob, p.X - f.Left, p.Y - f.Top);
                    }
                bmp.Save(path, ImageFormat.Png);
            }
            Util.Log("Snapshot: " + Path.GetFileName(path) + (over.Visible ? "" : " (nothing floating)"));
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
