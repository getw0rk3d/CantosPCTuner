using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // The checks added with 2.6 (see TESTING.md).
    static partial class SelfTest
    {
        // 89. Move a folder, with real files and links in a scratch folder. The person's own folders are never touched.
        static void MoverChecks()
        {
            string root = Path.Combine(Util.AppDir, "mv"), pc = Path.Combine(root, "pc"), other = Path.Combine(root, "other"), game = Path.Combine(pc, "Zqxw Game");
            var ask = MoveDialog.Ask; var again = Mover.TryAgain; var drives = Mover.Drives; int hist = History.Load().Count;
            Action<string, string> put = (p, text) => { Directory.CreateDirectory(Fs.Long(Path.GetDirectoryName(p))); File.WriteAllText(Fs.Long(p), text); File.SetLastWriteTimeUtc(Fs.Long(p), new DateTime(2026, 12, 20, 9, 0, 1)); };
            Func<string, string> all = dir =>
            {
                var l = new List<string>();
                Fs.Walk(dir, (a, n, size, w) => { using (var h = System.Security.Cryptography.SHA256.Create()) using (var s = new FileStream(Fs.Long(a + "\\" + n), FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) l.Add((a + "\\" + n).Substring(dir.Length) + "|" + w.ToString("o") + "|" + Convert.ToBase64String(h.ComputeHash(s))); }, null, CancellationToken.None);
                return string.Join("\n", l.OrderBy(x => x, StringComparer.Ordinal));
            };
            Func<int> left = () => Directory.Exists(other) ? Directory.GetFileSystemEntries(other).Length : 0;
            FileStream held = null;
            try
            {
                Mover.Sandbox = root; Mover.TryAgain = t => false; Directory.CreateDirectory(other);
                string deep = game; while (deep.Length < 330) deep += @"\a folder with a long name";
                put(game + @"\game.exe", "MZ zqxw"); put(game + @"\Café ñ 日本.txt", "names"); put(game + @"\empty.txt", ""); put(deep + @"\deep.txt", "deep"); put(game + @"\sub\read only.txt", "ro");
                File.SetAttributes(game + @"\sub\read only.txt", FileAttributes.ReadOnly); Directory.CreateDirectory(game + @"\nothing in it");
                var big = new byte[9 * 1024 * 1024 + 77]; new Random(5).NextBytes(big); File.WriteAllBytes(game + @"\big.bin", big);
                string before = all(game);

                var r = new MoveRun(); var m = Mover.Move(game, other, r);
                Check("move a folder: every file is on the other drive, bytes and dates the same (" + (r.Fatal ?? "ok") + ")", m != null && r.Fatal == null && r.Files == 6 && all(m.To) == before && m.To == Path.Combine(other, "Moved from " + root.Substring(0, 1).ToUpperInvariant(), "Zqxw Game"));
                Check("move a folder: the link leads there, and the old path works as before", Mover.Target(game) == m.To && Fs.IsLink(game) && File.ReadAllText(game + @"\game.exe") == "MZ zqxw" && Directory.Exists(game + @"\nothing in it"));
                Check("move a folder: the old copy is still there, whole", m.Old == game + " (old copy)" && all(m.Old) == before && m.State == "moved" && Mover.Load().Count == 1);
                Check("move a folder: an empty folder and read-only files came along", Directory.Exists(m.To + @"\nothing in it") && (File.GetAttributes(m.To + @"\sub\read only.txt") & FileAttributes.ReadOnly) != 0);
                var rules = new DirectoryInfo(m.To).GetAccessControl(); bool mine = Backups.Inside(game, Util.U);
                Check("move a folder: what came from the person's own profile stays private" + (mine ? "" : " (not in a profile here)"), !mine || rules.AreAccessRulesProtected && rules.GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)).Count == 3);
                Check("move a folder: History has it", History.Load().Count == hist + 1);
                Check("move a folder: neither the link nor its new place can be moved again", Mover.Refuse(game) != null && Mover.Refuse(m.To) != null && Mover.Refuse(m.Old) != null && Mover.Refuse(m.To + @"\sub") != null);

                // The backup goes through a link of ours, and still not through anybody else's.
                put(root + @"\elsewhere\secret.txt", "x"); Mover.MakeLink(pc + @"\foreign", root + @"\elsewhere");
                var usual = MyBackup.Usual; string usb = Path.Combine(root, "usb"); Directory.CreateDirectory(usb);
                var copy = new CopyRun(); MyBackup.Run(new List<BackupFolder> { new BackupFolder { Name = "Documents", Path = pc, On = true } }, usb, copy);
                string kept = MyBackup.DirOn(usb) + @"\Documents\";
                Check("move a folder: a backup of the folder around it still has the moved files", copy.Fatal == null && File.Exists(kept + @"Zqxw Game\game.exe") && !File.Exists(kept + @"foreign\secret.txt") && copy.Links == 1);

                // Back while the old copy is there: at once, and refused when something changed.
                put(game + @"\new.txt", "saved after the move"); var r2 = new MoveRun();
                Check("move back: with a file that's new since the move, the old copy isn't enough", !Mover.Back(m, r2) && r2.Fatal != null && Mover.Target(game) == m.To && File.Exists(game + @"\new.txt"));
                File.Delete(game + @"\new.txt"); var r3 = new MoveRun();
                Check("move back: at once with the old copy (" + (r3.Fatal ?? "ok") + ")", Mover.Back(m, r3) && !Fs.IsLink(game) && all(game) == before && m.State == "back" && !Directory.Exists(game + " (old copy)"));
                Check("move back: Free the space removes the other copy and its empty folders, and the folder stays", Mover.FreeSpace(m) == null && left() == 0 && all(game) == before && Mover.Load().Count == 0);

                // There again, old copy deleted, changed, and back.
                m = Mover.Move(game, other, new MoveRun()); string err = m == null ? "?" : Mover.FreeSpace(m);
                Check("free the space: the old copy goes, the link and the files stay", err == null && !Directory.Exists(game + " (old copy)") && Mover.Target(game) == m.To && all(m.To) == before && Mover.Load().Single().Old == "");
                put(game + @"\save.dat", "level 7"); string after = all(m.To);
                held = new FileStream(m.To + @"\save.dat", FileMode.Open, FileAccess.Write, FileShare.ReadWrite); var r4 = new MoveRun();
                Check("move back: not while a program still writes in it, and then nothing changed", !Mover.Back(m, r4) && r4.Fatal != null && Mover.Target(game) == m.To && all(m.To) == after && Directory.GetDirectories(pc).Length == 2 && m.State == "moved");
                held.Dispose(); held = null; var r5 = new MoveRun();
                Check("move back: with what was saved since", Mover.Back(m, r5) && !Fs.IsLink(game) && all(game) == after && Mover.FreeSpace(m) == null && left() == 0);

                // What goes wrong leaves everything as it was.
                held = new FileStream(game + @"\game.exe", FileMode.Open, FileAccess.Read, FileShare.ReadWrite); var r6 = new MoveRun(); int asked = 0; Mover.TryAgain = t => { asked++; return false; };
                Check("move a folder: one that's in use stays, and its copy goes", Mover.Move(game, other, r6) == null && r6.Fatal != null && asked == 1 && !Fs.IsLink(game) && all(game) == after && left() == 0 && Mover.Load().Count == 0);
                held.Dispose(); held = null; Mover.TryAgain = t => false;
                var r7 = new MoveRun(); var stopper = new Thread(() => { while (r7.Looking) Thread.Sleep(0); r7.Stop(); }) { IsBackground = true }; stopper.Start(); var gone = Mover.Move(game, other, r7); stopper.Join();
                Check("move a folder: Stop leaves it where it was, without a half copy", gone == null && r7.Stopped && r7.Fatal == null && all(game) == after && left() == 0 && Mover.Load().Count == 0 && Directory.GetDirectories(pc).Length == 2);
                Mover.MakeLink(game + @"\inside", root + @"\elsewhere"); var r8 = new MoveRun();
                Check("move a folder: not with a link to somewhere else inside", Mover.Move(game, other, r8) == null && r8.Fatal != null && File.Exists(root + @"\elsewhere\secret.txt") && left() == 0); Directory.Delete(game + @"\inside");

                // A power cut in the middle: what the list says, and how the folders were left.
                string list = Path.Combine(Util.AppDir, "moved.txt"), to = Path.Combine(other, "Moved from X", "Zqxw Game"), old = game + " (old copy)", home = game + " (coming back)";
                Action<string, string> cut = (state, spare) => File.WriteAllText(list, string.Join("\t", new[] { "id1", game, to, spare, state, DateTime.Now.ToString("o"), "7", "100" }.Select(Uri.EscapeDataString)) + "\n");
                cut("copying", old); put(to + @"\half.txt", "x"); Mover.Heal();
                Check("after a power cut while copying: the half copy goes", all(game) == after && left() == 0 && Mover.Load().Count == 0);
                cut("copying", old); put(to + @"\half.txt", "x"); Directory.Move(game, old); Mover.Heal();
                Check("after a power cut between the two names: the folder gets its own name back", all(game) == after && !Directory.Exists(old) && left() == 0 && Mover.Load().Count == 0);
                cut("copying", old); Directory.Move(game, old); Directory.CreateDirectory(Path.GetDirectoryName(to)); Util.Run(Util.Sys("robocopy.exe"), "\"" + old + "\" \"" + to + "\" /E /DCOPY:DAT", 30000); Mover.MakeLink(game, to); Mover.Heal(); var h1 = Mover.Load().Single();
                Check("after a power cut when the link was there: it's moved, with the old copy kept", h1.State == "moved" && h1.Old == old && h1.Files == 7 && all(old) == after && Mover.Target(game) == to);
                cut("swapping", old); Mover.Heal();
                Check("after a power cut before coming back: still moved, old copy kept", Mover.Load().Single().State == "moved" && all(old) == after);
                cut("swapping", old); Directory.Delete(game); Mover.Heal();
                Check("after a power cut in the middle of coming back: it's back", Mover.Load().Single().State == "back" && !Fs.IsLink(game) && all(game) == after && Directory.Exists(to));
                Mover.FreeSpace(Mover.Load().Single()); Directory.Move(game, to = Path.Combine(other, "g")); Mover.MakeLink(game, to); cut("returning", home); put(home + @"\half.txt", "x"); Mover.Heal();
                Check("after a power cut while copying back: the half copy goes, the folder stays on the other drive", !Directory.Exists(home) && Mover.Load().Single().State == "moved" && Mover.Load().Single().Old == "" && all(to) == after);
                Directory.Delete(game); string lost = Mover.Lost(Mover.Load().Single()); Check("a link somebody took away is said", lost != null && lost.Contains(to));
                Mover.MakeLink(game, root + @"\elsewhere"); cut("moved", old); Directory.CreateDirectory(old);
                Check("free the space: refused when the folder isn't where the list says", Mover.FreeSpace(Mover.Load().Single()) != null && Directory.Exists(old)); Directory.Delete(old); Directory.Delete(game);
                Directory.Move(to, game); File.Delete(list);

                // What isn't moved at all.
                string sand = Mover.Sandbox; Mover.Sandbox = null; string system = Path.GetPathRoot(Util.W);
                var no = new[] { system, Util.W, Path.Combine(Util.W, "System32"), Util.U, Path.GetDirectoryName(Util.U), Path.Combine(Util.U, "Downloads"), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Util.L, Path.Combine(Util.L, "Zqxw"), Util.PD, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"\\server\share\x", system + "Zqxw not there" };
                var yes = no.Where(p => p.Length > 0 && Mover.Refuse(p) == null).ToList(); foreach (var p in yes) log.AppendLine("     not refused: " + p.Replace(Util.U, "%USERPROFILE%"));
                Check("move a folder: refuses drives, Windows, Program Files, AppData, the profile and its known folders", yes.Count == 0 && !Mover.PeopleMayWrite(Util.W) && Mover.PeopleMayWrite(game));
                bool hidden = Backups.Inside(game, Path.GetDirectoryName(Util.L));   // the scratch folder is in AppData on a PC, and an ordinary folder on GitHub's build machine
                Check("move a folder: an ordinary folder may move, one in AppData may not (this one is " + (hidden ? "in AppData" : "ordinary") + ")", (Mover.Refuse(game) == null) == !hidden);
                Mover.Sandbox = sand;

                // The window, from a picked folder to the space freed.
                Mover.Drives = () => new List<BackupDrive> { new BackupDrive { Root = other, Label = "Zqxw", Format = "NTFS", Kind = "Hard disk", Free = 1L << 40, Total = 2L << 40 } }; var texts = new List<string>(); MoveDialog.Ask = (o, t) => { texts.Add(t); return true; };
                using (var f = new MoveDialog(game))
                {
                    f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-30000, -30000); f.ShowInTaskbar = false;
                    Func<string, Button> btn = t => Inner(f).OfType<Button>().Single(b => b.Text == L.T(t)); Func<Func<bool>, bool> wait = ok => { int until = Environment.TickCount + 20000; while (!ok() && Environment.TickCount - until < 0) Finish(Task.Delay(30)); return ok(); };
                    bool blind = !btn("Move it").Enabled && !btn("Move back").Enabled && !btn("Free the space").Enabled; f.Show();
                    Check("move window: it says how big it is and what a hard disk means, and only then can it start", blind && wait(() => btn("Move it").Enabled) && f.NoteSays.Contains("7") && f.NoteSays.Length > 60);
                    Clicked(f, () => f.Go()); Check("move window: moved, and it says what to do next", f.Says.Contains("7") && Mover.Target(game) != null && btn("Free the space").Enabled && btn("Move back").Enabled && !btn("Move it").Enabled);
                    Clicked(f, () => f.Home()); Check("move window: back", !Fs.IsLink(game) && all(game) == after && btn("Free the space").Enabled && !btn("Move back").Enabled);
                    Clicked(f, () => f.FreeIt()); Check("move window: it asks before it deletes, with the whole path", texts.Count == 1 && texts[0].Contains(Path.Combine(other, "Moved from")) && left() == 0 && Mover.Load().Count == 0);
                    f.Close();
                }
            }
            catch (Exception ex) { Check("move a folder: " + ex, false); }
            finally
            {
                if (held != null) held.Dispose();
                Mover.Sandbox = null; Mover.TryAgain = again; Mover.Drives = drives; MoveDialog.Ask = ask;
                foreach (var d in new[] { game, pc + @"\foreign", game + @"\inside" }) if (Mover.Target(d) != null) Directory.Delete(d);
                try { Fs.DeleteTree(root); } catch { }
                try { File.Delete(Path.Combine(Util.AppDir, "moved.txt")); } catch { }
            }
        }

        // 90. Who's on my network: what devices answer, and what's remembered. Nothing is asked in the real network.
        static void NetDevicesChecks()
        {
            Func<string, string, int> count = (ip, mask) => NetDevices.Range(IPAddress.Parse(ip), IPAddress.Parse(mask)).Count;
            Check("network: which addresses are asked", count("192.168.1.20", "255.255.255.0") == 254 && count("10.0.0.5", "255.255.252.0") == 1022 && count("10.1.2.3", "255.0.0.0") == 254 && count("8.8.8.8", "255.255.255.0") == 0 && count("172.32.0.1", "255.255.255.0") == 0 && count("192.168.1.20", "255.255.255.255") <= 254 && NetDevices.Range(IPAddress.Parse("10.1.2.3"), IPAddress.Parse("255.0.0.0"))[0] == NetDevices.Num(IPAddress.Parse("10.1.2.1")));
            Check("network: a name server outside the home isn't asked", NetDevices.Near(IPAddress.Parse("192.168.0.1")) && NetDevices.Near(IPAddress.Parse("fe80::1")) && !NetDevices.Near(IPAddress.Parse("8.8.8.8")) && !NetDevices.Near(IPAddress.Parse("2606:4700::1")) && !NetDevices.Near(IPAddress.Parse("172.15.0.1")));

            // An answer like a Cast device's: the name comes back pointing into the question, and the friendly one in its text.
            var b = new List<byte> { 0, 0, 0x84, 0, 0, 0, 0, 1, 0, 0, 0, 1 }; Action<string> label = s => { var x = Encoding.UTF8.GetBytes(s); b.Add((byte)x.Length); b.AddRange(x); };
            foreach (var s in "_googlecast._tcp.local".Split('.')) label(s); b.Add(0);
            b.AddRange(new byte[] { 0, 12, 0, 1, 0, 0, 0, 120, 0, 15 }); int inst = b.Count; label("Zqxw-3f2a901"); b.AddRange(new byte[] { 0xC0, 12 });
            b.AddRange(new byte[] { 0xC0, (byte)inst, 0, 16, 0x80, 1, 0, 0, 0, 120, 0, 21 }); label("id=99"); label("fn=Living Room");
            var got = NetDevices.Read(b.ToArray());
            Check("network: a TV's own name is read from its answer (" + string.Join(", ", got.Select(x => x.Key + " / " + x.Value)) + ")", got.Count == 1 && got[0].Key == "Living Room" && got[0].Value == "_googlecast._tcp.local");
            var rnd = new Random(6); int threw = 0;
            for (int i = 0; i < 20000; i++) { var c = b.ToArray(); for (int k = rnd.Next(1, 9); k > 0; k--) c[rnd.Next(c.Length)] = (byte)rnd.Next(256); if (i % 3 == 0) c = c.Take(rnd.Next(c.Length)).ToArray(); try { NetDevices.Read(c); } catch { threw++; } }
            var loop = new byte[] { 0, 0, 0x84, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0xC0, 12, 0, 12, 0, 1, 0, 0, 0, 0, 0, 2, 0xC0, 12 };
            Check("network: 20,000 broken answers and a name that points at itself do no harm", threw == 0 && NetDevices.Read(loop).Count == 0);
            var q = NetDevices.Question(new[] { "_ipp._tcp.local" }); Check("network: the question", q.Length == 12 + 17 + 4 && q[5] == 1 && q[12] == 4 && Encoding.ASCII.GetString(q, 13, 4) == "_ipp");

            var back = NetDevices.Backwards("192.168.7.20", true); var reply = back.Concat(new byte[] { 0xC0, 12, 0, 12, 0, 1, 0, 0, 0, 60, 0, 10, 4 }).Concat(Encoding.ASCII.GetBytes("zqxw")).Concat(new byte[] { 3 }).Concat(Encoding.ASCII.GetBytes("lan")).Concat(new byte[] { 0 }).ToArray(); reply[2] |= 0x80; reply[7] = 1; string ip7 = "?", none = "?";
            var win = new byte[57 + 36]; win[2] = 0x84; win[56] = 2; Encoding.ASCII.GetBytes("WORKGROUP      ").CopyTo(win, 57); win[57 + 16] = 0x84; Encoding.ASCII.GetBytes("ZQXW-PC        ").CopyTo(win, 75); win[75 + 16] = 0x04;
            Check("network: the name an address book and a Windows PC give", NetDevices.ReadBackwards(reply, ref ip7) == "zqxw" && ip7 == "192.168.7.20" && NetDevices.ReadBackwards(back, ref none) == null && NetDevices.ReadWindowsName(win) == "ZQXW-PC" && NetDevices.ReadWindowsName(win.Take(60).ToArray()) == null);
            threw = 0; for (int i = 0; i < 20000; i++) { var c = (i % 2 == 0 ? reply : win).ToArray(); for (int k = rnd.Next(1, 9); k > 0; k--) c[rnd.Next(c.Length)] = (byte)rnd.Next(256); if (i % 3 == 0) c = c.Take(rnd.Next(c.Length)).ToArray(); try { string x = ""; NetDevices.ReadBackwards(c, ref x); NetDevices.ReadWindowsName(c); } catch { threw++; } }
            Check("network: 20,000 broken names do no harm", threw == 0);

            var d = NetDevices.Describe("<root><device><deviceType>urn:schemas-upnp-org:device:MediaRenderer:1</deviceType><friendlyName>Kitchen &amp; Co</friendlyName><modelName>Zqxw</modelName></device></root>");
            Check("network: a device's own description", d[0] == "Kitchen & Co" && NetDevices.KindOf(new NetDevice { Name = d[0] }, d[1]) == "TV or speaker" && NetDevices.Describe("<html>") == null && NetDevices.Describe(null) == null);
            Func<string, string, string> kind = (name, says) => NetDevices.KindOf(new NetDevice { Name = name, Mac = "00:11:22:33:44:55" }, says);
            Check("network: what it is", kind("x", "_ipp._tcp.local") == "Printer" && kind("Ana's iPhone", "") == "Phone or tablet" && kind("PS5-123", "") == "Game console" && kind("DESKTOP-ZQXW", "") == "Computer" && kind("", "") == "" && NetDevices.KindOf(new NetDevice { Mac = "DA:11:22:33:44:55" }, "").StartsWith("Phone, tablet") && !new NetDevice { Mac = "00:11:22:33:44:55" }.Private);
            Check("network: a name can't bring line breaks or run on forever", NetDevices.Plain("a\r\n\tb\u202Ec") == "a bc" && NetDevices.Plain(new string('x', 500)).Length == 61);

            string file = Path.Combine(Util.AppDir, "devices.txt"); var scan = NetDevices.Scan; var askName = NetDevicesDialog.AskName;
            try
            {
                Func<string, string, NetDevice> dev = (mac, n) => new NetDevice { Ip = "192.168.7." + mac.Substring(15), Mac = "00:11:22:33:44:" + mac.Substring(15), Name = n };
                Func<NetDevice[], NetHome> home = l => { var h = new NetHome { Network = "AA:BB:CC:00:00:01", Router = "192.168.7.01" }; h.Devices.AddRange(l); return h; };
                string m1 = "00:11:22:33:44:01", m2 = "00:11:22:33:44:02", m3 = "00:11:22:33:44:03"; var t0 = new DateTime(2026, 12, 1, 8, 0, 0); Sev sev;
                var a = home(new[] { dev(m1, "Router"), dev(m2, "TV") }); NetDevices.Remember(a, t0); string first = NetDevices.Verdict(a, out sev);
                Check("network: the first look marks nothing as new", a.FirstTime && a.Devices.All(x => !x.New && x.Here) && first.Contains("2") && sev == Sev.Info);
                NetDevices.NameIt(a.Network, a.Devices[1], "Ana's\ttelevision");
                var c = home(new[] { dev(m1, "Router"), dev(m3, "") }); NetDevices.Remember(c, t0.AddDays(2)); string second = NetDevices.Verdict(c, out sev); var tv = c.Devices.Single(x => x.Mac == m2);
                Check("network: the second look marks the new one, and keeps the one that's gone, with its own name", c.Devices.Single(x => x.New).Mac == m3 && !tv.Here && tv.Own == "Ana's television" && tv.Last == t0 && sev == Sev.Warn && second.Contains("192.168.7.03") && c.Devices.Single(x => x.Mac == m1).First == t0);
                var e = home(new[] { dev(m1, "Router") }); NetDevices.Remember(e, t0.AddDays(120));
                Check("network: after 90 days a device without a name is forgotten, one with a name isn't", e.Devices.Count == 2 && e.Devices.Any(x => x.Mac == m2));
                var elsewhere = new NetHome { Network = "AA:BB:CC:00:00:02" }; elsewhere.Devices.Add(dev(m3, "x")); NetDevices.Remember(elsewhere, t0.AddDays(121)); Check("network: another home has its own list", elsewhere.FirstTime && elsewhere.Devices.Count == 1 && NetDevices.Load().Count == 3);

                int asks = 0; NetDevices.Scan = (progress, stop) => { asks++; progress(1, 1); return asks == 3 ? new NetHome { Problem = "Zqxw no network" } : home(new[] { dev(m1, "Router"), dev("00:11:22:33:44:0" + (3 + asks), "Zqxw" + asks) }); };
                NetDevicesDialog.AskName = (o, t, n) => "My speaker";
                using (var f = new NetDevicesDialog(null))
                {
                    f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-30000, -30000); f.ShowInTaskbar = false; f.Show();
                    int until = Environment.TickCount + 8000; while (f.List.Rows.Count == 0 && Environment.TickCount - until < 0) Finish(Task.Delay(30));
                    var row = f.List.Rows.Cast<DataGridViewRow>().First(x => Convert.ToString(x.Cells[1].Value) == "Zqxw1"); bool marked = Convert.ToString(row.Cells[0].Value) == L.T("New") && row.Index == 0;
                    f.List.ClearSelection(); row.Selected = true; Inner(f).OfType<Button>().Single(x => x.Text == L.T("Give it a name…")).PerformClick();
                    bool named = f.List.Rows.Cast<DataGridViewRow>().Any(x => Convert.ToString(x.Cells[1].Value) == "My speaker") && NetDevices.Load().Any(x => x.Value.Own == "My speaker");
                    Clicked(f, () => f.Look()); bool gone = f.List.Rows.Cast<DataGridViewRow>().Any(x => Convert.ToString(x.Cells[1].Value) == "My speaker" && Convert.ToString(x.Cells[4].Value) == L.T("not here now"));
                    Clicked(f, () => f.Look()); bool said = f.Says == "Zqxw no network";
                    Check("network window: the new one is first and marked, takes a name, and is said to be away later", marked && named && gone && said && asks == 3); f.Close();
                }
            }
            catch (Exception ex) { Check("network: " + ex, false); }
            finally { NetDevices.Scan = scan; NetDevicesDialog.AskName = askName; try { File.Delete(file); } catch { } }
        }

        // 91. The mini view.
        static void MiniChecks()
        {
            var sample = Enumerable.Range(0, 60).Select(i => new LiveNow { At = DateTime.Now.AddSeconds(i - 60), Cpu = 23, Mem = 91, Gpu = 45, Temp = 61, Down = 12e6, Up = 1e6 }).ToList();
            using (var f = new LiveDialog(sample, "Zqxw 9000"))
            {
                f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-30000, -30000); f.ShowInTaskbar = false; f.Show();
                f.Small(); var m = f.Mini;
                Check("mini view: the numbers, and the big window steps aside (" + m.Says + ")", m.Visible && !f.Visible && m.Says.Contains("23%") && m.Says.Contains("45%  61°") && m.Says.Contains("91%") && m.Says.Contains("12 Mbps"));
                int style = GetWindowLong(m.Handle, -20); Check("mini view: never takes the keyboard, and isn't in the taskbar", (style & 0x08000000) != 0 && (style & 0x80) != 0 && !m.ShowInTaskbar);
                int w = m.Width; m.Set(new LiveNow { Cpu = 100, Gpu = 100, Temp = 88, Mem = 7, Down = 2e5 }, true, true); Check("mini view: its width doesn't jump with the numbers", m.Width == w && m.Width < Ui.S(520));
                m.Location = new Point(90000, 90000); m.Stay(); Check("mini view: comes back from a screen that's gone", Screen.AllScreens.Any(s => s.Bounds.Contains(m.Bounds)));
                f.Big(); Check("mini view: back to the big window", f.Visible && f.Mini == null && m.IsDisposed);
                f.Small(); m = f.Mini; m.Close(); Check("mini view: closing the strip brings the window back too", f.Visible && f.Mini == null);
                f.Small(); m = f.Mini; f.Close(); Check("mini view: goes with the window", m.IsDisposed);
            }
        }
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr h, int i);

        // 92. Turn off later. Nothing is ever turned off here: the last step is a stand-in.
        static void OffLaterChecks()
        {
            var t = new DateTime(2026, 12, 22, 22, 0, 0);
            Check("turn off later: the next time the clock shows it", OffPlan.Next(t, new TimeSpan(23, 30, 0)) == t.AddMinutes(90) && OffPlan.Next(t, new TimeSpan(7, 0, 0)) == t.AddHours(9) && OffPlan.Next(t, new TimeSpan(22, 0, 0)) == t.AddDays(1));
            Func<OffPlan, Func<int, double?>, Func<int, bool>, int> when = (p, down, runs) => { for (int s = 0; s < 4000; s++) if (p.Due(t.AddSeconds(s), down(s), runs(s))) return s; return -1; };
            Check("turn off later: at the time", when(new OffPlan { At = t.AddSeconds(90) }, s => null, s => true) == 90);
            Check("turn off later: 5 quiet minutes after the download", when(new OffPlan { When = "quiet" }, s => s < 100 ? 50e6 : 2e5, s => true) == 400);
            Check("turn off later: a pause in the download isn't the end, and neither is a lost connection", when(new OffPlan { When = "quiet" }, s => s < 100 ? 50e6 : s < 350 ? 0 : s < 360 ? 9e6 : 0, s => true) == 660 && when(new OffPlan { When = "quiet" }, s => null, s => true) == -1);
            Check("turn off later: 20 seconds after the program closed, not when it opens again at once", when(new OffPlan { When = "program" }, s => null, s => s < 50 || s > 60 && s < 80) == 100);

            // First of all: the real thing is locked, and a stand-in takes its place before any window is made. It's never called here,
            // not even to see that it's locked: that once turned a PC off.
            var act = OffDialog.Do; var did = new List<string>(); OffDialog.Do = w => { did.Add(w); return null; };
            Check("turn off later: turning off, restarting and sleeping are locked in a test", !Power.Armed);
            if (Power.Armed) { OffDialog.Do = act; return; }
            Check("turn off later: Windows is asked, never forced", Power.Args("off") == "/s /t 0" && Power.Args("restart") == "/r /t 0" && Power.Args("sleep") == null && Power.Args("x") == null);
            var ask = OffDialog.Ask; var last = OffDialog.LastCall; var apps = OffDialog.OpenApps; var runsNow = OffDialog.Runs; int calls = 0; bool yes = false;
            try
            {
                OffDialog.LastCall = (w, s) => { calls++; return yes; }; OffDialog.Ask = (o, x) => false; OffDialog.Runs = p => false;
                OffDialog.OpenApps = () => new List<RunningApp> { new RunningApp { Name = "Zqxw game", Path = @"C:\Zqxw\zqxw.exe" } };
                using (var f = new OffDialog())
                {
                    f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-30000, -30000); f.ShowInTaskbar = false; f.Show();
                    Func<Func<bool>, bool> wait = ok => { int until = Environment.TickCount + 6000; while (!ok() && Environment.TickCount - until < 0) Finish(Task.Delay(30)); return ok(); };
                    f.Set("off", "in", 90); f.Start(); Check("turn off later window: says when (" + f.Says + ")", f.Plan != null && f.Says.Contains(DateTime.Now.AddMinutes(90).ToString("t", L.Culture).Split(':')[0]) && f.Says.Contains("1"));
                    f.Close(); Check("turn off later window: asks before it closes", f.Visible && f.Plan != null);
                    f.Plan.At = DateTime.Now; Check("turn off later window: Cancel in the last minute leaves the PC on", wait(() => calls == 1 && f.Plan == null) && did.Count == 0);
                    f.Set("off", "in", 90); f.Start(); f.Plan.At = DateTime.Now.AddHours(-3); Check("turn off later window: a time the PC slept through does nothing", wait(() => f.Plan == null) && calls == 1 && did.Count == 0);
                    yes = true; f.Set("restart", "program"); f.Start(); string waits = f.Says; f.Plan.Due(DateTime.Now.AddSeconds(-30), null, false); Check("turn off later window: after the program, once (" + waits + ")", waits.Contains("Zqxw game") && wait(() => did.Count > 0) && did.SequenceEqual(new[] { "restart" }) && f.Plan == null);
                    Finish(Task.Delay(1300)); Check("turn off later window: and not again", did.Count == 1 && calls == 2); f.Close();
                }
                using (var s = new OffSoon("sleep", 2)) { s.StartPosition = FormStartPosition.Manual; s.Location = new Point(-30000, -30000); s.ShowInTaskbar = false; var r = s.ShowDialog(); Check("turn off later: the last minute counts down and then goes on", r == DialogResult.OK); }
            }
            catch (Exception ex) { Check("turn off later: " + ex, false); }
            finally { OffDialog.Do = act; OffDialog.Ask = ask; OffDialog.LastCall = last; OffDialog.OpenApps = apps; OffDialog.Runs = runsNow; }
        }
    }
}
