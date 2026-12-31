using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // "Ready when a game starts": the headset, HDR and silence come on with a game and go off after it. What was there before is written
    // down first, so it's put back even if the PC or this program stops in between. What the player changed meanwhile stays as it is.
    static class ReadyToPlay
    {
        // Windows' switch for "Do not disturb". There's no documented call; this is the one the bell in the taskbar uses.
        [ComImport, Guid("6bff4732-81ec-4ffb-ae67-b6c1bc29631f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IQuiet { [PreserveSig] int Get([MarshalAs(UnmanagedType.LPWStr)] out string id); [PreserveSig] int Put([MarshalAs(UnmanagedType.LPWStr)] string id); }
        const string Kind = "Microsoft.QuietHoursProfile."; internal const string Loud = Kind + "Unrestricted", Quiet = Kind + "PriorityOnly";
        static IQuiet Bell() { return (IQuiet)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("f53321fa-34f8-4b7f-b9a3-361877cb94cf"))); }

        // The self-test puts stand-ins here: nothing in this PC is really switched.
        internal static Func<string> BellNow = () => { try { string s; return Bell().Get(out s) == 0 ? s : null; } catch (Exception) { return null; } };
        internal static Func<string, bool> BellSet = s => { if (!Power.Armed) return false; try { return Bell().Put(s) == 0; } catch (Exception ex) { Util.Log("Do not disturb: " + ex.Message); return false; } };
        internal static Func<bool, string> SoundNow = mic => SoundOut.Defaults()[mic ? 3 : 0]; internal static Func<bool, List<KeyValuePair<string, string>>> Sounds = SoundOut.Devices;
        internal static Func<string, bool, bool> SoundSet = (id, mic) => Power.Armed && SoundOut.IsActive(id) && SoundOut.Choose(id, 0) & SoundOut.Choose(id, 1) & SoundOut.Choose(id, 2);
        internal static Func<List<ScreenNow>> Screens = () => ScreenCheck.Read(); internal static Func<bool?> HdrNow = () => { var l = Screens().Where(s => s.HdrCan == true).ToList(); return l.Count == 0 ? (bool?)null : l.All(s => s.HdrOn == true); }; internal static Func<bool, bool> HdrSet = on => Power.Armed && ScreenCheck.Hdr(on) > 0;

        public static bool Auto { get { return Settings.Bool("readyAuto", false); } set { Settings.SetBool("readyAuto", value); } }
        internal static string Sound { get { return Settings.Get("readySound") ?? ""; } set { Settings.Set("readySound", string.IsNullOrEmpty(value) ? null : value); } }
        internal static string Mic { get { return Settings.Get("readyMic") ?? ""; } set { Settings.Set("readyMic", string.IsNullOrEmpty(value) ? null : value); } }
        internal static bool Hdr { get { return Settings.Bool("readyHdr", false); } set { Settings.SetBool("readyHdr", value); } }
        internal static bool Silent { get { return Settings.Bool("readyQuiet", true); } set { Settings.SetBool("readyQuiet", value); } }
        // The desktop's icons go their own way: ticked in "Remember my desktop icons", with or without the rest.
        internal static bool Desk { get { return Settings.Bool("readyIcons", false); } set { Settings.SetBool("readyIcons", value); } }
        internal static bool Any { get { return Sound.Length > 0 || Mic.Length > 0 || Hdr || Silent; } }

        static readonly object gate = new object(); static int game, seen, gone, busy; static List<string> places = new List<string>(); static DateTime placesAt = DateTime.MinValue;
        static string FilePath { get { return Path.Combine(Util.AppDir, "ready.txt"); } }
        internal static bool Active { get { return File.Exists(FilePath); } }
        internal static void Forget() { game = seen = gone = 0; placesAt = DateTime.MinValue; }

        // pid: the game's, or 0 for "Try it now". What was switched, in a sentence. One line for each: what, how it was, what it's now.
        internal static string Begin(int pid)
        {
            lock (gate)
            {
                if (Active) return L.T("It's on already."); var did = new List<string[]>(); var bad = new List<string>(); Action keep = () => { Directory.CreateDirectory(Util.AppDir); File.WriteAllText(FilePath, pid + "\n" + string.Join("\n", did.Select(d => string.Join("\t", d))), new UTF8Encoding(false)); };
                Action<string, string, string, Func<bool>, string> set = (what, was, to, act, name) => { if (was == to) return; did.Add(new[] { what, was ?? "", to }); keep(); if (act()) return; did.RemoveAt(did.Count - 1); keep(); bad.Add(name); };   // written down before it's done
                bool all = pid == 0 || Auto; if (all && Sound.Length > 0) set("sound", SoundNow(false), Sound, () => SoundSet(Sound, false), L.T("Sound")); if (all && Mic.Length > 0) set("mic", SoundNow(true), Mic, () => SoundSet(Mic, true), L.T("Microphone"));
                if (all && Hdr) { var now = HdrNow(); if (now == null) bad.Add("HDR"); else set("hdr", now == true ? "1" : "0", "1", () => HdrSet(true), "HDR"); } if (all && Silent) { var now = BellNow(); if (now == null) bad.Add(L.T("Do not disturb")); else if (now == Loud) set("bell", now, Quiet, () => BellSet(Quiet), L.T("Do not disturb")); }
                if (Desk && pid != 0) { did.Insert(0, new[] { "icons", "", "1" }); keep(); }   // the last thing to be put back
                 if (did.Count == 0) File.Delete(FilePath); else game = pid; gone = 0; return Say((did.Count > 0 ? L.F("Ready: {0}.", string.Join(", ", did.Select(d => Word(d[0])).Distinct())) : L.T("Everything was already set.")) + (bad.Count > 0 ? " " + L.F("Didn't work: {0}.", string.Join(", ", bad)) : ""));
            }
        }
        static string Word(string k) { return k == "sound" ? L.T("Sound") : k == "mic" ? L.T("Microphone") : k == "hdr" ? "HDR" : k == "icons" ? L.T("Desktop icons") : L.T("Do not disturb"); }

        internal static string End()
        {
            lock (gate)
            {
                game = seen = gone = 0; if (!Active) return L.T("There's nothing to put back."); var back = new List<string>(); var bad = new List<string>(); string[] l; try { l = File.ReadAllLines(FilePath, Encoding.UTF8); } catch (IOException ex) { return ex.Message; }
                foreach (var d in l.Skip(1).Select(x => x.Split('\t')).Where(x => x.Length == 3).Reverse())
                {
                    if (d[0] == "icons") { if (Icons.AfterGame()) back.Add(Word(d[0])); else bad.Add(Word(d[0])); continue; }
                    string now = null; try { now = d[0] == "sound" ? SoundNow(false) : d[0] == "mic" ? SoundNow(true) : d[0] == "hdr" ? (HdrNow() == true ? "1" : "0") : BellNow(); } catch (Exception ex) { Util.Log("Ready to play: " + ex.Message); }
                    if (now != d[2] || d[1].Length == 0) continue;   // somebody changed it in between
                    bool ok = d[0] == "sound" ? SoundSet(d[1], false) : d[0] == "mic" ? SoundSet(d[1], true) : d[0] == "hdr" ? HdrSet(d[1] == "1") : BellSet(d[1]); (ok ? back : bad).Add(Word(d[0]));
                }
                File.Delete(FilePath); return Say((back.Count > 0 ? L.F("Put back: {0}.", string.Join(", ", back)) : L.T("Nothing had to be put back.")) + (bad.Count > 0 ? " " + L.F("Didn't work: {0}.", string.Join(", ", bad)) : ""));
            }
        }
        static string Say(string s) { Settings.Set("readyLast", DateTime.Now.ToString("g", L.Culture) + ": " + s); Util.Log("Ready to play: " + s); return s; }

        // Every few seconds, next to Game boost: see Boost.Tick for how a game is noticed.
        internal static void Tick()
        {
            if (Interlocked.Exchange(ref busy, 1) == 1) return; try
            {
                if (game == 0 && Active) { int was; string first; try { first = File.ReadLines(FilePath).FirstOrDefault(); } catch (IOException) { return; } int.TryParse(first, out was); if (was == 0) { if (File.GetLastWriteTime(FilePath) < DateTime.Now.AddMinutes(-2)) End(); return; } if (Boost.IsGame(Boost.FileOf(was), Boost.Places())) { game = was; gone = 0; } else End(); return; }   // begun by another copy, or before this program or the PC stopped
                if (game != 0) { if (Boost.FileOf(game) != null) gone = 0; else if (++gone >= 2) End(); return; } if (!(Auto && Any) && !Desk) return;
                if ((DateTime.UtcNow - placesAt).TotalMinutes > 60) { places = Boost.Places(); placesAt = DateTime.UtcNow; } int pid = Boost.Front(); if (pid == 0 || !Boost.IsGame(Boost.FileOf(pid), places)) { seen = 0; if (Desk) Icons.Note(DateTime.UtcNow); return; } if (seen != pid) { seen = pid; return; } seen = 0; Begin(pid);
            }
            catch (Exception ex) { Util.Log("Ready to play: " + ex); } finally { Interlocked.Exchange(ref busy, 0); }
        }
    }

    class ReadyDialog : CardDialog
    {
        internal readonly CheckBox Auto, Hdr, Quiet; internal readonly ComboBox Sound, Mic; readonly Label says, worth; readonly Button test; List<KeyValuePair<string, string>> outs = new List<KeyValuePair<string, string>>(), mics = new List<KeyValuePair<string, string>>(); bool filling = true; internal static int TryFor = 10000;
        public static void Open(IWin32Window owner) { using (var d = new ReadyDialog()) d.ShowDialog(owner); }

        internal ReadyDialog() : base("Ready when a game starts", 700)
        {
            var p = Part("What should be on while you play?", "It's switched when a game starts and put back as it was when you close it. It works while Cantos PC Tuner or its icon by the clock is running."); Auto = Tick("Do this by itself when a game starts", ReadyToPlay.Auto); p.Controls.Add(Auto);
            Sound = Ui.Combo(380); Sound.AccessibleName = L.T("Sound"); Mic = Ui.Combo(380); Mic.AccessibleName = L.T("Microphone"); Row(p, Wide("Sound"), Sound); Row(p, Wide("Microphone"), Mic); Hdr = Tick("HDR on", ReadyToPlay.Hdr); Quiet = Tick("No notifications (Windows' “Do not disturb”)", ReadyToPlay.Silent); p.Controls.Add(Quiet); p.Controls.Add(Hdr); worth = Ui.Lbl("", Theme.Base, Theme.Muted); worth.MaximumSize = new Size(Inside - Ui.S(22), 0); worth.Margin = new Padding(Ui.S(22), 0, 0, 0); worth.Visible = false; p.Controls.Add(worth); says = Says(p);
            test = Ui.Btn("Try it for ten seconds", async (s, e) => await Try_()); foot.Controls.Add(test); Auto.CheckedChanged += (s, e) => Keep(); Quiet.CheckedChanged += (s, e) => Keep(); Hdr.CheckedChanged += (s, e) => Keep(); Sound.SelectedIndexChanged += (s, e) => Keep(); Mic.SelectedIndexChanged += (s, e) => Keep(); Shown += async (s, e) => await Look(); Ready();
        }
        static Label Wide(string t) { var l = Word(t); l.AutoSize = false; l.Size = new Size(Ui.S(110), Ui.S(22)); return l; }
        internal string Answer { get { return says.Text; } }
        internal string Worth { get { return worth.Text; } }

        internal async Task Look()
        {
            bool? hdr = null; string line = ""; await Task.Run(() => { outs = ReadyToPlay.Sounds(false); mics = ReadyToPlay.Sounds(true); try { hdr = ReadyToPlay.HdrNow(); if (hdr != null) line = ScreenBest.HdrLine(ReadyToPlay.Screens()); } catch (Exception ex) { Util.Log("HDR: " + ex.Message); } }); if (closing || IsDisposed) return; filling = true; Fill(Sound, outs, ReadyToPlay.Sound); Fill(Mic, mics, ReadyToPlay.Mic);
            worth.Text = line; worth.Visible = line.Length > 0; if (hdr == null) { Hdr.Enabled = false; Hdr.Text = L.T("HDR on (none of the screens can do it, or it's switched off in the screen's own menu)"); } filling = false; Say();
        }
        // One that isn't plugged in now stays in the list, so that it isn't lost.
        static void Fill(ComboBox c, List<KeyValuePair<string, string>> l, string want) { c.Items.Clear(); c.Items.Add(L.T("Leave it as it is")); foreach (var x in l) c.Items.Add(x.Value); int i = l.FindIndex(x => x.Key == want); if (want.Length > 0 && i < 0) { l.Add(new KeyValuePair<string, string>(want, "")); c.Items.Add(L.T("The one you picked (not plugged in now)")); i = l.Count - 1; } c.SelectedIndex = want.Length == 0 ? 0 : i + 1; }

        void Keep()
        {
            if (filling) return; ReadyToPlay.Auto = Auto.Checked; ReadyToPlay.Silent = Quiet.Checked; ReadyToPlay.Hdr = Hdr.Checked; ReadyToPlay.Sound = Sound.SelectedIndex <= 0 ? "" : outs[Sound.SelectedIndex - 1].Key; ReadyToPlay.Mic = Mic.SelectedIndex <= 0 ? "" : mics[Mic.SelectedIndex - 1].Key; Say();
        }
        void Say() { string last = Settings.Get("readyLast"); test.Enabled = ReadyToPlay.Any; Tell(says, ReadyToPlay.Auto && ReadyToPlay.Any ? Sev.Good : Sev.Info, (!ReadyToPlay.Any ? L.T("Nothing is picked yet.") : ReadyToPlay.Auto ? L.T("On: the next game starts with it.") : L.T("Off: tick “Do this by itself” when it suits you.")) + (last != null ? " " + L.F("Last time, {0}", last) : "")); }

        internal async Task Try_()
        {
            test.Enabled = false; string on = await Task.Run(() => ReadyToPlay.Begin(0)); if (!IsDisposed && !closing) Tell(says, Sev.Info, on + " " + L.T("It's put back in ten seconds.")); await Task.Delay(TryFor); string off = await Task.Run(() => ReadyToPlay.End()); if (closing || IsDisposed) return; Tell(says, Sev.Good, on + " " + off); test.Enabled = true;
        }
    }
}
