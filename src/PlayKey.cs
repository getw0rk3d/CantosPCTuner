using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // One key while playing: the first press starts a recording, every further one marks a moment that felt bad. Off until somebody
    // picks a key. Windows passes the key on (RegisterHotKey), so nothing listens to what else is typed.
    static class PlayKey
    {
        internal class Key { public string Id, Name; public int Mod, Code; }
        internal static readonly Key[] Keys = { new Key { Id = "", Name = "Off" }, new Key { Id = "c-f8", Name = "Ctrl + F8", Mod = 2, Code = 0x77 }, new Key { Id = "c-f9", Name = "Ctrl + F9", Mod = 2, Code = 0x78 }, new Key { Id = "c-f10", Name = "Ctrl + F10", Mod = 2, Code = 0x79 }, new Key { Id = "c-f11", Name = "Ctrl + F11", Mod = 2, Code = 0x7A }, new Key { Id = "pause", Name = "Pause", Code = 0x13 }, new Key { Id = "scroll", Name = "Scroll Lock", Code = 0x91 } };
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr h, int id, int mod, int key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        // The self-test puts stand-ins here: no key is really taken, nothing sounds and nothing is recorded.
        internal static Func<IntPtr, int, int, bool> Take = (h, mod, key) => Power.Armed && RegisterHotKey(h, 7, mod | 0x4000, key); internal static Action<IntPtr> Give = h => UnregisterHotKey(h, 7); internal static Action<double[]> Sound = Play; internal static Action Go = () => GameTuneDialog.Go();

        class Window : NativeWindow { protected override void WndProc(ref Message m) { if (m.Msg == 0x0312) Pressed(); base.WndProc(ref m); } }
        static Window win; static bool busy; static DateTime lastStart = DateTime.MinValue;
        public static string Id { get { return Settings.Get("playKey") ?? ""; } }
        public static Key Now { get { return Keys.FirstOrDefault(k => k.Id == Id) ?? Keys[0]; } }
        public static bool Held { get; private set; }

        // On the window's own thread. false: another program has that key.
        internal static bool Hold()
        {
            if (win == null) { win = new Window(); win.CreateHandle(new CreateParams { Parent = (IntPtr)(-3) }); } if (Held) Give(win.Handle); Held = false; var k = Now; if (k.Id.Length == 0) return true; Held = Take(win.Handle, k.Mod, k.Code); return Held;
        }
        internal static bool Set(string id) { Settings.Set("playKey", id); return Hold(); }
        internal static void Drop() { if (win == null) return; if (Held) Give(win.Handle); Held = false; win.DestroyHandle(); win = null; }

        static void Pressed() { string s = Press(); if (s != null) Util.Log("Key while playing: " + s); }
        // What the press did: "start", "mark", "wait" (it's on, but no game is in front) or null.
        internal static string Press()
        {
            if (busy) return null; if (Recorder.On) { bool ok = Recorder.Mark(); Sound(ok ? new[] { 880.0 } : new[] { 330.0 }); return ok ? "mark" : "wait"; }
            busy = true; lastStart = DateTime.Now; Task.Run(() => { try { Go(); Sound(new[] { 523.25, 784.0 }); } catch (Exception ex) { Util.Log("Recording: " + ex.Message); Sound(new[] { 330.0, 262.0 }); } finally { busy = false; } }); return "start";
        }
        internal static bool Busy { get { return busy; } }

        // Short and soft, so that it's heard over a game without getting in the way: two rising notes when it starts, one when a moment is marked, a low one when there's nothing to mark.
        static void Play(double[] notes) { Task.Run(() => Tone.Play(Tone.Wav(Notes(notes), 2))); }
        internal static short[] Notes(double[] notes)
        {
            int rate = Tone.Rate, each = rate * 12 / 100; var s = new short[notes.Length * each * 2]; for (int n = 0; n < notes.Length; n++) for (int i = 0; i < each; i++) { double edge = Math.Min(1, Math.Min(i, each - 1 - i) / (rate * 0.015)); short v = (short)(Math.Sin(2 * Math.PI * notes[n] * i / rate) * edge * 0.14 * short.MaxValue); s[(n * each + i) * 2] = s[(n * each + i) * 2 + 1] = v; } return s;
        }
    }
}
