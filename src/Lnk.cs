using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace PCTuner
{
    // Shortcuts whose names and paths may be in any language. Windows' older way (WScript.Shell) only knows the letters of one:
    // on an English Windows it can't read one in a folder with a Chinese or Russian name.
    static class Lnk
    {
        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLink
        {
            [PreserveSig] int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size, IntPtr data, uint how);
            void GetIDList(out IntPtr list);
            void SetIDList(IntPtr list);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int size);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int size);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int size);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short key);
            void SetHotkey(short key);
            void GetShowCmd(out int show);
            void SetShowCmd(int show);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
            void Resolve(IntPtr window, uint how);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }

        // Target is "" for a Store app and other things that aren't a file.
        internal class Info { public string Target = "", Args = "", Work = "", Icon = ""; }

        // What each shortcut says. The ones that can't be read are missing in the answer.
        internal static Dictionary<string, Info> Read(IEnumerable<string> files)
        {
            var d = new Dictionary<string, Info>();
            Util.Sta(() =>
            {
                foreach (var file in files)
                {
                    object o = null;
                    try
                    {
                        o = new ShellLink(); ((IPersistFile)o).Load(file, 0); var l = (IShellLink)o; var i = new Info(); int n;
                        Func<Action<StringBuilder>, string> get = f => { var s = new StringBuilder(32768); try { f(s); } catch (COMException) { return ""; } catch (ArgumentException) { return ""; } return s.ToString(); };
                        i.Target = get(s => { if (l.GetPath(s, s.Capacity, IntPtr.Zero, 0) != 0) s.Length = 0; });
                        i.Args = get(s => l.GetArguments(s, s.Capacity)); i.Work = get(s => l.GetWorkingDirectory(s, s.Capacity)); i.Icon = get(s => l.GetIconLocation(s, s.Capacity, out n));
                        d[file] = i;
                    }
                    catch (Exception ex) { if (!(ex is COMException || ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)) throw; }
                    finally { if (o != null) Marshal.ReleaseComObject(o); }
                }
            });
            return d;
        }

        internal static Info Read(string file) { Info i; return Read(new[] { file }).TryGetValue(file, out i) ? i : null; }

        internal static void Make(string file, string target, string work, string about)
        {
            Util.Sta(() =>
            {
                object o = new ShellLink();
                try { var l = (IShellLink)o; l.SetPath(target); if (work != null) l.SetWorkingDirectory(work); if (about != null) l.SetDescription(about); ((IPersistFile)o).Save(file, true); }
                finally { Marshal.ReleaseComObject(o); }
            });
        }
    }
}
