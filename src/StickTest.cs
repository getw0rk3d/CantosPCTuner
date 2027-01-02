using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace PCTuner
{
    // "Is this USB stick real?": sticks and memory cards sold with more space than they have take every file and lose it. The only
    // sure test is to fill what's free and read it all back. What's on the stick isn't touched by this, and the test's own files are
    // deleted at the end.
    abstract class Flash : IDisposable { public abstract void Write(long block, byte[] b); public abstract bool Read(long block, byte[] b); public virtual void Dispose() { } }   // Read: false when it can't be read

    class StickRun
    {
        public const int Block = 1 << 20;
        public long Blocks, Written, Checked, Good, FirstBad = -1, Wrap; public bool Reading, Fake; public volatile bool Stop; public string Error; public double WriteMs, ReadMs;   // Wrap: after how many blocks it starts again from the front
        internal long Bad { get { return Checked - Good; } }
        internal double WriteSpeed { get { return WriteMs > 0 ? Written * 1048576.0 / WriteMs * 1000 : 0; } } internal double ReadSpeed { get { return ReadMs > 0 ? Checked * 1048576.0 / ReadMs * 1000 : 0; } }
        internal long Real { get { return Wrap > 0 ? Wrap : Fake && FirstBad >= 0 && Reading ? Good : FirstBad; } }   // in MB, as far as it's known
    }

    static class StickTest
    {
        const string Dir = "CantosPCTuner-test";
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr t);

        // The real thing: files of 1 GB, read past Windows' own memory, or it would answer instead of the stick.
        class Files : Flash
        {
            const long per = 1024; readonly string dir; FileStream w; long open = -1;
            public Files(string dir) { this.dir = dir; Directory.CreateDirectory(dir); }
            string At(long f) { return Path.Combine(dir, f.ToString("00000") + ".tmp"); }
            public override void Write(long block, byte[] b) { long f = block / per; if (f != open) { Shut(); w = new FileStream(At(f), FileMode.Create, FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough); open = f; } w.Write(b, 0, StickRun.Block); }
            void Shut() { if (w != null) { w.Flush(true); w.Dispose(); w = null; } open = -1; }
            public override bool Read(long block, byte[] b)
            {
                if (w != null && open == block / per) w.Flush(true); var h = CreateFileW(At(block / per), 0x80000000, 3, IntPtr.Zero, 3, 0x20000000, IntPtr.Zero); if (h.IsInvalid) { h.Dispose(); return false; }   // no buffering
                var raw = Marshal.AllocHGlobal(StickRun.Block + 4096); try { var p = new IntPtr((raw.ToInt64() + 4095) / 4096 * 4096); long to; if (!SetFilePointerEx(h, block % per * StickRun.Block, out to, 0)) return false; int got; if (!ReadFile(h, p, StickRun.Block, out got, IntPtr.Zero) || got != StickRun.Block) return false; Marshal.Copy(p, b, 0, StickRun.Block); return true; } finally { Marshal.FreeHGlobal(raw); h.Dispose(); }
            }
            public override void Dispose() { try { Shut(); } catch (IOException) { } Clear(dir); }
        }
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetFilePointerEx(SafeFileHandle h, long to, out long now, uint how);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(SafeFileHandle h, IntPtr b, int n, out int got, IntPtr o);

        // Only what this test made: its own folder, and in it only its own numbered files.
        internal static void Clear(string dir) { try { if (!Directory.Exists(dir)) return; foreach (var f in Directory.GetFiles(dir, "?????.tmp")) File.Delete(f); if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); } catch (IOException ex) { Util.Log("USB test, tidying: " + ex.Message); } catch (UnauthorizedAccessException ex) { Util.Log("USB test, tidying: " + ex.Message); } }

        // Each block has its own number and the run's in it, and the rest follows from those: what comes back is either exactly that or wrong.
        internal static void Make(ulong[] a, long block, ulong run) { ulong x = run ^ (ulong)(block + 1) * 0x9E3779B97F4A7C15UL; if (x == 0) x = 1; a[0] = (ulong)block; a[1] = run; for (int i = 2; i < a.Length; i++) { x ^= x << 13; x ^= x >> 7; x ^= x << 17; a[i] = x; } }

        internal static Func<string, Flash> Open_ = root => { string dir = Path.Combine(root, Dir); Clear(dir); return new Files(dir); }; internal static Func<string, long> Free = root => MyBackup.Free(root); internal static Func<string, bool> Plugged = root => Directory.Exists(root);
        internal static long Pace = 256;   // how many blocks between two looks back

        // Writes all of it, looks back now and then to find a fake early, and then reads everything. most: no more blocks than this.
        internal static void Go(string root, StickRun r, long most = long.MaxValue)
        {
            SetThreadExecutionState(0x80000001); var clock = new Stopwatch(); ulong run = (ulong)DateTime.UtcNow.Ticks | 1; var a = new ulong[StickRun.Block / 8]; var b = new byte[StickRun.Block]; var back = new byte[StickRun.Block];
            try
            {
                r.Blocks = Math.Min(most, Math.Max(0, Free(root) - (32L << 20)) / StickRun.Block); if (r.Blocks < 16) { r.Error = L.T("There's too little free space on it for a test."); return; }
                using (var f = Open_(root))
                {
                    Func<long, bool> right = n =>
                    {
                        Make(a, n, run); Buffer.BlockCopy(a, 0, b, 0, b.Length); if (!f.Read(n, back)) return false; if (Same(b, back)) return true;
                        long k = BitConverter.ToInt64(back, 0); if (BitConverter.ToUInt64(back, 8) == run && k > n && k < r.Blocks && (r.Wrap == 0 || k - n < r.Wrap)) r.Wrap = k - n; return false;   // a later one stands where this one was
                    };
                    bool full = false; for (long n = 0; n < r.Blocks && !r.Stop; n++)
                    {
                        Make(a, n, run); Buffer.BlockCopy(a, 0, b, 0, b.Length); clock.Restart(); try { f.Write(n, b); } catch (IOException ex) { if ((ex.HResult & 0xFFFF) == 112) { r.Blocks = n; full = true; break; } if (n < 16) throw; r.FirstBad = n; r.Fake = true; r.Error = null; break; } r.WriteMs += clock.Elapsed.TotalMilliseconds; r.Written = n + 1;
                        if ((n + 1) % Pace == 0) { foreach (long look in new[] { 0, n / 3, n - Pace / 2, n }.Distinct().OrderBy(x => x)) if (look >= 0 && !right(look)) { r.Fake = true; r.FirstBad = look == 0 || r.Wrap > 0 ? (r.Wrap > 0 ? r.Wrap : n) : look; break; } if (r.Fake) { if (!Plugged(root)) { r.Fake = false; r.Error = Gone; return; } if (Sure(r, right)) return; r.Fake = false; r.FirstBad = -1; } }   // not sure yet: a little more will tell
                    }
                    if (r.Fake && !Plugged(root)) { r.Fake = false; r.Error = Gone; return; } if (r.Fake) { r.Fake = Sure(r, right); if (r.Fake) return; } if (full && r.Blocks < 16) { r.Error = L.T("There's too little free space on it for a test."); return; }
                    r.Reading = true; long run_ = 0, longest = 0; r.FirstBad = -1; for (long n = 0; n < r.Written && !r.Stop; n++) { clock.Restart(); bool ok = right(n); r.ReadMs += clock.Elapsed.TotalMilliseconds; r.Checked++; if (ok) { r.Good++; run_ = 0; } else { if (!Plugged(root)) { r.Error = Gone; return; } if (r.FirstBad < 0) r.FirstBad = n; longest = Math.Max(longest, ++run_); } }
                    r.Fake = r.Wrap > 0 || r.Bad > 0 && longest > Math.Max(8, r.Checked / 50);   // a whole stretch missing is a fake; a few here and there are a broken stick
                }
            }
            catch (IOException ex) { r.Error = Plugged(root) ? ex.Message : Gone; } catch (UnauthorizedAccessException) { r.Error = L.T("Windows doesn't let this program write there. Is the stick or card locked with its little switch?"); } finally { SetThreadExecutionState(0x80000000); }
        }

        static string Gone { get { return L.T("The stick was unplugged or stopped answering. Plug it in again, straight into the PC, and start once more."); } }

        // A single wrong block could be a broken one: a fake has lost (nearly) everything from there on, or writes over its front.
        static bool Sure(StickRun r, Func<long, bool> right) { if (r.Wrap > 0) return true; long from = Math.Max(0, r.Written - Math.Min(r.Written, Pace)); int bad = 0, all = 0; for (long n = from; n < r.Written; n += Math.Max(1, (r.Written - from) / 16)) { all++; if (!right(n)) bad++; } if (bad * 2 < all) return false; long lo = 0, hi = r.Written; while (lo < hi) { long m = (lo + hi) / 2; if (right(m)) lo = m + 1; else hi = m; } r.FirstBad = r.Wrap > 0 ? r.Wrap : lo; return true; }
        static bool Same(byte[] a, byte[] b) { for (int i = 0; i < a.Length; i += 8) if (BitConverter.ToInt64(a, i) != BitConverter.ToInt64(b, i)) return false; return true; }

        // used: what was on it before, which counts as real space.
        internal static Finding Say(StickRun r, long used, long total)
        {
            Func<Sev, string, string, Finding> f = (s, t, d) => new Finding(s, "USB", t, d, null); string speed = r.WriteSpeed > 0 ? L.F("It writes {0} a second", Util.Size((long)r.WriteSpeed)) + (r.ReadSpeed > 0 ? " " + L.F("and reads {0}", Util.Size((long)r.ReadSpeed)) : "") + "." : "";
            if (r.Error != null) return f(Sev.Warn, L.T("The test couldn't be finished"), r.Error);
            if (r.Fake) return f(Sev.Bad, L.F("It's a fake: only about {0} of {1} are real", Util.Size(r.Real * StickRun.Block + used), Util.Size(total)), L.T("Everything beyond that is lost without a word. Don't use it, and get your money back: most shops must take a fake back.") + " " + speed);
            if (r.Reading && r.Bad > 0) return f(Sev.Bad, L.F("It's damaged: {0} didn't come back right", Util.Size(r.Bad * StickRun.Block)), L.T("Its size is real, but it loses files. Copy what's on it somewhere else and don't use it any more.") + " " + speed);
            if (r.Stop) return f(Sev.Info, L.T("Stopped before the end"), r.Reading ? L.F("{0} were right so far. Only the whole test is sure.", Util.Size(r.Good * StickRun.Block)) : L.F("{0} were written, and nothing was wrong so far. Only the whole test is sure.", Util.Size(r.Written * StickRun.Block)));
            return f(Sev.Good, L.F("It's real: all {0} that were free came back right", Util.Size(r.Good * StickRun.Block)), speed + (r.WriteSpeed > 0 && r.WriteSpeed < 12e6 ? " " + L.T("That's slow, but fine for documents and pictures.") : ""));
        }

        internal static Func<List<BackupDrive>> Drives = () =>
        {
            var l = new List<BackupDrive>(); string win = Path.GetPathRoot(Util.W); foreach (var d in DriveInfo.GetDrives()) try { if (d.DriveType != DriveType.Removable && d.DriveType != DriveType.Fixed || !d.IsReady || d.Name.Equals(win, StringComparison.OrdinalIgnoreCase)) continue; string k = DriveHeat.KindOf(d.Name); if (k != "USB drive" && k != "Memory card" && d.DriveType != DriveType.Removable) continue; l.Add(new BackupDrive { Root = d.Name, Label = d.VolumeLabel, Format = d.DriveFormat, Free = d.AvailableFreeSpace, Total = d.TotalSize, Kind = k }); } catch (IOException) { } catch (UnauthorizedAccessException) { } return l;
        };
    }

    class StickDialog : CardDialog
    {
        readonly ComboBox drive; readonly Button go, stop, again; readonly Label about, says, told; readonly ThinBar bar; readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 500 }; StickRun run; Stopwatch clock; bool leave; internal static Func<IWin32Window, string, bool> Ask = WipeDialog.Ask; internal static long Most = long.MaxValue;
        public static void Open(IWin32Window owner) { using (var d = new StickDialog()) d.ShowDialog(owner); }

        internal StickDialog() : base("Is this USB stick real?", 660)
        {
            var p = Part("Test a stick or memory card", "Many cheap ones claim more space than they have. They take every file, and later it's gone. This fills the free space and reads it all back. Files already on it stay as they are.");
            drive = Ui.Combo(360); drive.AccessibleName = L.T("Stick or card"); again = Ui.Btn("Look again", async (s, e) => await Fill()); Row(p, Word("Stick or card"), drive, again); about = Says(p);
            go = Ui.Btn("Start the test", async (s, e) => await Go(), true); stop = Ui.Btn("Stop", (s, e) => { if (run != null) { run.Stop = true; stop.Enabled = false; } }); stop.Enabled = go.Enabled = false; Row(p, go, stop); bar = new ThinBar { Width = Inside, Height = Ui.S(8), Visible = false, Maximum = 1000, Margin = new Padding(0, Ui.S(12), 0, 0) }; p.Controls.Add(bar); says = Says(p); says.Font = Theme.Bold; told = Says(p); told.Font = Theme.Base;
            Part("Good to know", "A test takes as long as filling the stick: about 10 minutes for a fast one with 32 GB, hours for a slow one with 256 GB. A fake is usually found much earlier. You can go on working meanwhile, but don't unplug it.");
            drive.SelectedIndexChanged += (s, e) => About(); tick.Tick += (s, e) => Progress(); FormClosing += (s, e) => { if (run == null) return; e.Cancel = true; closing = false; leave = true; run.Stop = true; stop.Enabled = false; Tell(says, Sev.Info, L.T("Stopping, and deleting the test's files…")); }; FormClosed += (s, e) => tick.Dispose(); Ready(); Shown += async (s, e) => await Fill();
        }
        internal BackupDrive Now { get { return drive.SelectedItem as BackupDrive; } } internal string Said { get { return says.Text; } } internal string Told { get { return told.Text; } } internal string AboutSays { get { return about.Text; } }

        internal async Task Fill()
        {
            again.Enabled = false; var l = await Task.Run(() => StickTest.Drives()); if (closing || IsDisposed) return; again.Enabled = true; var had = Now; drive.Items.Clear(); foreach (var d in l) drive.Items.Add(d); int i = had == null ? -1 : l.FindIndex(d => d.Root == had.Root); if (l.Count > 0) drive.SelectedIndex = Math.Max(0, i); About();
        }
        void About()
        {
            var d = Now; go.Enabled = d != null && run == null; if (d == null) { Tell(about, Sev.Info, L.T("Plug the stick or card in, then press Look again.")); return; } long used = d.Total - d.Free; bool some = used > Math.Max(64L << 20, d.Total / 200);
            Tell(about, some ? Sev.Warn : Sev.Info, some ? L.F("There are {0} of files on it. Copy them somewhere else first: if it's a fake, filling it can damage them.", Util.Size(used)) : L.F("{0} will be written and read back.", Util.Size(d.Free)));
        }
        void Progress()
        {
            var r = run; if (r == null || r.Stop || clock == null) return; double part = r.Blocks == 0 ? 0 : r.Reading ? 0.7 + 0.3 * r.Checked / Math.Max(1, r.Written) : 0.7 * r.Written / r.Blocks; bar.Value = (int)Math.Max(0, Math.Min(1000, part * 1000)); double writeLeft = r.Reading || r.WriteSpeed <= 0 ? 0 : (r.Blocks - r.Written) * 1048576.0 / r.WriteSpeed, readLeft = (r.Reading ? r.Written - r.Checked : r.Blocks) * 1048576.0 / (r.ReadSpeed > 0 ? r.ReadSpeed : Math.Max(1, r.WriteSpeed) * 3);
            string left = clock.Elapsed.TotalSeconds < 6 ? "" : " " + L.F("About {0} left.", BatteryUse.Hours(TimeSpan.FromSeconds(writeLeft + readLeft + 30))); Tell(says, Sev.Info, L.F(r.Reading ? "Reading back: {0} of {1}." : "Filling it: {0} of {1}.", Util.Size((r.Reading ? r.Checked : r.Written) * StickRun.Block), Util.Size((r.Reading ? r.Written : r.Blocks) * StickRun.Block)) + left);
        }

        internal async Task Go()
        {
            var d = Now; if (d == null || run != null) return; long used = d.Total - d.Free; if (!Ask(this, L.F("Fill the free space of {0} and read it back?\n\nDon't unplug it until it's done. The test's files are deleted at the end.", d.ToString()))) return;
            run = new StickRun(); clock = Stopwatch.StartNew(); go.Enabled = drive.Enabled = again.Enabled = false; stop.Enabled = true; bar.Value = 0; bar.Visible = true; Tell(told, Sev.Info, ""); Tell(says, Sev.Info, L.T("Starting…")); tick.Start(); var r = run; await Task.Run(() => { try { StickTest.Go(d.Root, r, Most); } catch (Exception ex) { r.Error = ex.Message; Util.Log("USB test: " + ex); } });
            tick.Stop(); run = null; if (IsDisposed) return; var f = StickTest.Say(r, used, d.Total); Util.Log("USB test of " + d.Root + ": " + f.Title); drive.Enabled = again.Enabled = true; stop.Enabled = false; bar.Visible = false; go.Enabled = Now != null; Tell(says, f.Sev, f.Title); Tell(told, Sev.Info, f.Detail); if (leave) Close();
        }
    }
}
