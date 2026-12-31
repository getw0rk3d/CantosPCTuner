using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace PCTuner
{
    // Which speakers and microphone Windows uses. When its sound services restart, every device comes back as if it were just
    // plugged in, and the last one to return can become the default: a monitor instead of the headset. The fix for "There's no
    // sound" notes the devices first and puts them back.
    class SoundOut
    {
        // Three uses each for playing (0-2) and recording (3-5): normal, music and films, calls. A device's id, or null for none.
        public Func<string[]> Now = Defaults;
        public Func<string, bool> Active = IsActive;
        public Func<string, int, bool> Set = Choose;
        public Func<string, string> Name = FriendlyName;
        public Action<int> Wait = System.Threading.Thread.Sleep;

        // Devices come back over a few seconds, so it looks until they've stayed as they were for 2 seconds, for at most 12.
        // True: everything is as before.
        internal bool PutBack(string[] before)
        {
            for (int t = 0, calm = 0; t < 24; t++)
            {
                var now = Now();
                var wrong = Enumerable.Range(0, before.Length).Where(i => before[i] != null && now[i] != before[i]).ToList();
                if (wrong.Count == 0) { if (++calm == 4) return true; }
                else { calm = 0; foreach (int i in wrong) if (Active(before[i])) Set(before[i], i % 3); }
                Wait(500);
            }
            return false;
        }

        // What to say after the restart: where the sound goes, or that it isn't where it was.
        internal TroubleResult After(string[] before, string good)
        {
            bool same = PutBack(before); string goes = Now()[0], was = before[0];
            if (goes == null) return new TroubleResult(Sev.Warn, L.T("Windows' sound was restarted, but Windows finds no speakers or headphones. Are they switched on and plugged in?"));
            if (!same && was != null && goes != was) return new TroubleResult(Sev.Warn, L.F("Windows' sound was restarted, but it now plays on {0} instead of {1}. Choose the right one in Sound settings.", Name(goes), Name(was)));
            return new TroubleResult(Sev.Good, good + " " + L.F("Sound goes to: {0}.", Name(goes)));
        }

        // ---------- Windows ----------

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr list);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice d);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice d);
        }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice
        {
            [PreserveSig] int Activate(IntPtr iid, int ctx, IntPtr p, out IntPtr o);
            [PreserveSig] int OpenPropertyStore(int mode, out IStore s);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out int state);
        }
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IStore { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetAt(int i, out Key k); [PreserveSig] int GetValue(ref Key k, out Variant v); }
        [StructLayout(LayoutKind.Sequential)] struct Key { public Guid Set; public int Id; }
        [StructLayout(LayoutKind.Sequential)] struct Variant { public ushort Type, A, B, C; public IntPtr P, Q; }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref Variant v);

        // Windows has no documented call to choose the default device. This is the one its own Sound settings use, unchanged since Windows 7.
        [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class Policy { }
        [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicy
        {
            void A(); void B(); void C(); void D(); void E(); void F(); void G(); void H(); void I(); void J();   // ten others, never called
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        }

        internal static string[] Defaults()
        {
            var o = new string[6];
            try
            {
                var e = (IEnumerator)new Enumerator();
                for (int i = 0; i < 6; i++) { IDevice d; string id; if (e.GetDefaultAudioEndpoint(i / 3, i % 3, out d) == 0 && d != null && d.GetId(out id) == 0) o[i] = id; }
            }
            catch (Exception ex) { Util.Log("Sound: " + ex.Message); }   // sound is broken: that's what the fix is for
            return o;
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices { [PreserveSig] int GetCount(out int n); [PreserveSig] int Item(int i, out IDevice d); }

        // Everything that's plugged in and switched on, by its id. mic: microphones instead of speakers and headphones.
        internal static List<KeyValuePair<string, string>> Devices(bool mic)
        {
            var l = new List<KeyValuePair<string, string>>(); try
            {
                IntPtr p; if (((IEnumerator)new Enumerator()).EnumAudioEndpoints(mic ? 1 : 0, 1, out p) != 0 || p == IntPtr.Zero) return l; var all = (IDevices)Marshal.GetObjectForIUnknown(p); Marshal.Release(p); int n; if (all.GetCount(out n) != 0) return l;
                for (int i = 0; i < n; i++) { IDevice d; string id; if (all.Item(i, out d) == 0 && d != null && d.GetId(out id) == 0) l.Add(new KeyValuePair<string, string>(id, FriendlyName(id))); }
            }
            catch (Exception ex) { Util.Log("Sound: " + ex.Message); } return l;
        }

        static IDevice Find(string id) { IDevice d; return ((IEnumerator)new Enumerator()).GetDevice(id, out d) == 0 ? d : null; }

        internal static bool IsActive(string id) { try { int s; var d = Find(id); return d != null && d.GetState(out s) == 0 && s == 1; } catch { return false; } }

        internal static bool Choose(string id, int role)
        {
            try { int r = ((IPolicy)new Policy()).SetDefaultEndpoint(id, role); if (r != 0) Util.Log("Sound: the default device couldn't be put back (0x" + r.ToString("X") + ")"); return r == 0; }
            catch (Exception ex) { Util.Log("Sound: the default device couldn't be put back: " + ex.Message); return false; }
        }

        // "Speakers (HD Audio)", as in Sound settings.
        internal static string FriendlyName(string id)
        {
            try
            {
                IStore s; var d = Find(id); var k = new Key { Set = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 14 }; Variant v;
                if (d == null || d.OpenPropertyStore(0, out s) != 0 || s.GetValue(ref k, out v) != 0) return "?";
                string name = v.Type == 31 ? Marshal.PtrToStringUni(v.P) : null; PropVariantClear(ref v);
                return string.IsNullOrEmpty(name) ? "?" : name;
            }
            catch { return "?"; }
        }
    }
}
