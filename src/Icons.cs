using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // "Remember my desktop icons": where each icon on the desktop is, written down for each arrangement of screens, and put back when a
    // game or another screen mixed them up. Only their places; the files themselves are never touched.
    static class Icons
    {
        internal class Icon_ { public string Name; public int X, Y; }
        internal class Saved { public string Screens; public DateTime When; public List<Icon_> List = new List<Icon_>(); }

        // The self-test puts stand-ins here: no icon is really moved in a test. Put returns how many were moved, or -1.
        internal static Func<List<Icon_>> Read = () => Desk(null, false).Item1; internal static Func<List<Icon_>, int> Put = l => Power.Armed ? Desk(l, false).Item2 : -1; internal static Func<bool> Tidy = () => Desk(null, true).Item3;
        internal static Func<string> Screens = () => string.Join(" ", Screen.AllScreens.OrderBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y).Select(s => s.Bounds.Width + "x" + s.Bounds.Height + "@" + s.Bounds.X + "," + s.Bounds.Y));

        static string FilePath { get { return Path.Combine(Util.AppDir, "icons.txt"); } }
        static readonly object gate = new object();

        internal static List<Saved> Load()
        {
            var l = new List<Saved>(); lock (gate) try
                {
                    if (!File.Exists(FilePath)) return l; foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8)) { var f = line.Split('\t'); DateTime w; if (f.Length < 2 || !DateTime.TryParse(f[0], null, System.Globalization.DateTimeStyles.RoundtripKind, out w)) continue; var s = new Saved { When = w, Screens = f[1] }; foreach (var x in f.Skip(2)) { var p = x.Split('|'); int a, b; if (p.Length == 3 && int.TryParse(p[1], out a) && int.TryParse(p[2], out b)) try { s.List.Add(new Icon_ { Name = Uri.UnescapeDataString(p[0]), X = a, Y = b }); } catch (UriFormatException) { } } if (s.List.Count > 0) l.Add(s); }
                }
                catch (IOException ex) { Util.Log("Desktop icons: " + ex.Message); } return l.OrderByDescending(s => s.When).ToList();
        }
        static void Write(List<Saved> l) { lock (gate) { Directory.CreateDirectory(Util.AppDir); File.WriteAllLines(FilePath, l.OrderByDescending(s => s.When).Take(8).Select(s => s.When.ToString("o") + "\t" + s.Screens + string.Concat(s.List.Select(i => "\t" + Uri.EscapeDataString(i.Name) + "|" + i.X + "|" + i.Y))), new UTF8Encoding(false)); } }

        // Once for each arrangement of screens. The number of icons.
        internal static int Remember() { var now = Read(); if (now.Count == 0) return 0; string s = Screens(); var l = Load(); l.RemoveAll(x => x.Screens == s); l.Add(new Saved { When = DateTime.Now, Screens = s, List = now }); Write(l); return now.Count; }
        internal static Saved Mine() { string s = Screens(); return Load().FirstOrDefault(x => x.Screens == s); }
        internal static List<Icon_> Moved(List<Icon_> was, List<Icon_> now) { var at = now.GroupBy(i => i.Name).ToDictionary(g => g.Key, g => g.First()); Icon_ n; return was.Where(i => at.TryGetValue(i.Name, out n) && (n.X != i.X || n.Y != i.Y)).ToList(); }

        // The number that moved back; 0: all were right; -1: it didn't work. Twice, because Windows pushes an icon aside whose place is still taken.
        internal static int Back(List<Icon_> was) { int first = -1; for (int i = 0; i < 3; i++) { var l = Moved(was, Read()); if (first < 0) first = l.Count; if (l.Count == 0) return first; if (Put(l) < 0) return -1; } return first; }

        // ---- Around a game (Ready.cs) ----
        // Noted every now and then while no game is in front: when one is noticed, it may have changed the screen already.
        static List<Icon_> before; static string beforeOn, lastOn; static DateTime noted; internal static int WaitFor = 12000;
        internal static void Forget() { before = null; beforeOn = lastOn = null; noted = DateTime.MinValue; }
        internal static void Note(DateTime now) { if (now >= noted && (now - noted).TotalSeconds < 20) return; noted = now; string s = Screens(); if (s != lastOn) { lastOn = s; if (before != null) return; } try { before = Read(); beforeOn = s; } catch (Exception ex) { Util.Log("Desktop icons: " + ex.Message); } }
        // The screen can need a moment to get its own size back.
        internal static bool AfterGame()
        {
            var l = before; if (l == null || l.Count == 0) return true; var w = System.Diagnostics.Stopwatch.StartNew(); while (Screens() != beforeOn) { if (w.ElapsedMilliseconds > WaitFor) return false; System.Threading.Thread.Sleep(Math.Min(500, WaitFor / 4 + 1)); }
            try { int n = Back(l); if (n > 0) Util.Log("Desktop icons: put back " + n); return n >= 0; } catch (Exception ex) { Util.Log("Desktop icons: " + ex.Message); return false; }
        }

        // ---- The desktop itself, through Explorer ----

        [StructLayout(LayoutKind.Sequential)] struct Pt { public int X, Y; }
        [ComImport, Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFolderView
        {
            void _GetCurrentViewMode(); void _SetCurrentViewMode(); [PreserveSig] int GetFolder(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object folder); [PreserveSig] int Item(int i, out IntPtr pidl); [PreserveSig] int ItemCount(uint which, out int n);
            void _Items(); void _GetSelectionMarkedItem(); void _GetFocusedItem(); [PreserveSig] int GetItemPosition(IntPtr pidl, out Pt p); void _GetSpacing(); void _GetDefaultSpacing(); [PreserveSig] int GetAutoArrange(); void _SelectItem();
            [PreserveSig] int SelectAndPositionItems(uint n, [In] ref IntPtr pidls, [In] ref Pt at, uint flags);
        }
        [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellFolder
        {
            void _ParseDisplayName(); void _EnumObjects(); void _BindToObject(); void _BindToStorage(); void _CompareIDs(); void _CreateViewObject(); void _GetAttributesOf(); void _GetUIObjectOf(); [PreserveSig] int GetDisplayNameOf(IntPtr pidl, uint how, out StrRet name);
        }
        [StructLayout(LayoutKind.Sequential, Size = 272)] struct StrRet { public uint Type; public IntPtr P; }
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int StrRetToBuf(ref StrRet s, IntPtr pidl, StringBuilder b, uint n);

        // to: where some of them should go; null: only look. Item1: all of them, Item2: moved, Item3: Windows arranges them by itself.
        static Tuple<List<Icon_>, int, bool> Desk(List<Icon_> to, bool onlyAuto)
        {
            var l = new List<Icon_>(); int moved = 0; bool auto = false; Util.Sta(() =>
            {
                var v = Unelevated.DesktopView() as IFolderView; if (v == null) throw new InvalidOperationException("no desktop"); auto = v.GetAutoArrange() == 0; if (onlyAuto) return; object o; var id = typeof(IShellFolder).GUID; int n; if (v.GetFolder(ref id, out o) != 0 || v.ItemCount(2 /* all */, out n) != 0) throw new InvalidOperationException("no list"); var f = (IShellFolder)o; var want = to == null ? null : to.GroupBy(i => i.Name).ToDictionary(g => g.Key, g => g.First());
                for (int i = 0; i < Math.Min(n, 2000); i++)
                {
                    IntPtr p; if (v.Item(i, out p) != 0 || p == IntPtr.Zero) continue; try { StrRet s; var b = new StringBuilder(1024); if (f.GetDisplayNameOf(p, 0x8001 /* in its folder, for parsing */, out s) != 0 || StrRetToBuf(ref s, p, b, 1024) != 0) continue; string name = b.ToString(); Pt at; if (name.Length == 0 || v.GetItemPosition(p, out at) != 0) continue; l.Add(new Icon_ { Name = name, X = at.X, Y = at.Y }); Icon_ go; if (want == null || !want.TryGetValue(name, out go) || go.X == at.X && go.Y == at.Y) continue; var q = new Pt { X = go.X, Y = go.Y }; if (v.SelectAndPositionItems(1, ref p, ref q, 0x80 /* only the place */) == 0) moved++; }
                    finally { Marshal.FreeCoTaskMem(p); }
                }
            }); return Tuple.Create(l, moved, auto);
        }
    }

    class IconsDialog : CardDialog
    {
        readonly Label says; readonly Button save, back; readonly CheckBox game;
        public static void Open(IWin32Window owner) { using (var d = new IconsDialog()) d.ShowDialog(owner); }

        internal IconsDialog() : base("Remember my desktop icons", 620)
        {
            var p = Part("Put them back where they were", "Games and another screen often push the icons together. Arrange them the way you like and press “Remember them”. When they're mixed up, one click puts them back. Each arrangement of screens is remembered on its own."); says = Says(p);
            save = Ui.Btn("Remember them", async (s, e) => await Save_(), true); back = Ui.Btn("Put them back", async (s, e) => await Back_()); Row(p, save, back); game = Tick("Do it by itself after a game", ReadyToPlay.Desk); p.Controls.Add(game); var n = Ui.Lbl("Then they're noted when a game starts, and put back when you close it. It works while Cantos PC Tuner or its icon by the clock is running.", Theme.Base, Theme.Muted); n.MaximumSize = new Size(Inside, 0); p.Controls.Add(n);
            game.CheckedChanged += (s, e) => { ReadyToPlay.Desk = game.Checked; }; Ready(); Shown += async (s, e) => await Look();
        }
        internal string Answer { get { return says.Text; } }
        internal bool CanBack { get { return back.Enabled; } }

        async Task Look()
        {
            back.Enabled = false; bool auto = false, ok = true; int off = 0; Icons.Saved m = null; await Task.Run(() => { try { auto = Icons.Tidy(); m = Icons.Mine(); if (m != null) off = Icons.Moved(m.List, Icons.Read()).Count; } catch (Exception ex) { ok = false; Util.Log("Desktop icons: " + ex.Message); } }); if (closing || IsDisposed) return; back.Enabled = ok && m != null && !auto; save.Enabled = ok;
            if (!ok) Tell(says, Sev.Warn, L.T("The desktop didn't answer. Is Explorer running?")); else if (auto) Tell(says, Sev.Warn, L.T("Windows arranges the icons by itself here. Right-click the desktop → View → take the tick off “Auto arrange icons” first.")); else if (m == null) Tell(says, Sev.Info, L.T(Icons.Load().Count > 0 ? "Nothing is remembered for these screens yet." : "Nothing is remembered yet.")); else Tell(says, off > 0 ? Sev.Warn : Sev.Good, L.F("Remembered on {0}: {1}.", m.When.ToString("g", L.Culture), L.Plural(m.List.Count, "icon", "icons")) + " " + (off > 0 ? L.F("{0} moved since.", L.Plural(off, "icon", "icons")) : L.T("All of them are in their place.")));
        }
        internal async Task Save_() { save.Enabled = back.Enabled = false; int n = -1; await Task.Run(() => { try { n = Icons.Remember(); } catch (Exception ex) { Util.Log("Desktop icons: " + ex.Message); } }); if (closing || IsDisposed) return; await Look(); if (n == 0) Tell(says, Sev.Info, L.T("There are no icons on the desktop.")); }
        internal async Task Back_()
        {
            save.Enabled = back.Enabled = false; int n = -1; await Task.Run(() => { try { var m = Icons.Mine(); if (m != null) n = Icons.Back(m.List); } catch (Exception ex) { Util.Log("Desktop icons: " + ex.Message); } }); if (closing || IsDisposed) return; await Look(); if (n < 0) Tell(says, Sev.Warn, L.T("They couldn't be put back.")); else if (n > 0) Tell(says, Sev.Good, L.F("Put back: {0}.", L.Plural(n, "icon", "icons")));
        }
    }
}
