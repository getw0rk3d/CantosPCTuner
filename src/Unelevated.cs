using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace PCTuner
{
    // Starts a program as the signed-in user even though Cantos PC Tuner runs as administrator, so a browser
    // doesn't open with administrator rights. It asks the desktop (Explorer, which isn't elevated) to start it.
    static class Unelevated
    {
        [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface IShellWindows
        {
            void _Count(); void _Item(); void _NewEnum(); void _Register(); void _RegisterPending(); void _Revoke(); void _OnNavigate(); void _OnActivated();
            [return: MarshalAs(UnmanagedType.IDispatch)]
            object FindWindowSW([MarshalAs(UnmanagedType.Struct)] ref object pvarLoc, [MarshalAs(UnmanagedType.Struct)] ref object pvarLocRoot, int swClass, out int pHwnd, int swfwOptions);
        }

        [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IServiceProvider
        {
            [return: MarshalAs(UnmanagedType.IUnknown)]
            object QueryService(ref Guid service, ref Guid riid);
        }

        [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellBrowser
        {
            void _GetWindow(); void _ContextSensitiveHelp(); void _InsertMenusSB(); void _SetMenuSB(); void _RemoveMenusSB(); void _SetStatusTextSB();
            void _EnableModelessSB(); void _TranslateAcceleratorSB(); void _BrowseObject(); void _GetViewStateStream(); void _GetControlWindow(); void _SendControlMsg();
            IShellView QueryActiveShellView();
        }

        [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellView
        {
            void _GetWindow(); void _ContextSensitiveHelp(); void _TranslateAccelerator(); void _EnableModeless(); void _UIActivate(); void _Refresh();
            void _CreateViewWindow(); void _DestroyViewWindow(); void _GetCurrentInfo(); void _AddPropertySheetPages(); void _SaveViewState(); void _SelectItem();
            [return: MarshalAs(UnmanagedType.IUnknown)]
            object GetItemObject(uint item, ref Guid riid);
        }

        // The desktop's own list of icons (Icons.cs). Call it on a thread of its own: see Util.Sta.
        internal static object DesktopView()
        {
            var sw = (IShellWindows)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"))); object loc = 0, root = null; int hwnd; object desktop = sw.FindWindowSW(ref loc, ref root, 8, out hwnd, 1); if (desktop == null) return null;
            var sid = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"); var iid = typeof(IShellBrowser).GUID; return ((IShellBrowser)((IServiceProvider)desktop).QueryService(ref sid, ref iid)).QueryActiveShellView();
        }

        public static bool Start(string exe, string args)
        {
            if (!Util.IsAdmin)
            {
                try { Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true }); return true; }
                catch (Exception ex) { Util.Log("Start " + exe + " failed: " + ex.Message); return false; }
            }
            bool ok = false;
            try
            {
                Util.Sta(() =>
                {
                    var sw = (IShellWindows)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")));
                    object loc = 0, root = null;   // CSIDL_DESKTOP
                    int hwnd;
                    object desktop = sw.FindWindowSW(ref loc, ref root, 8 /* SWC_DESKTOP */, out hwnd, 1 /* SWFO_NEEDDISPATCH */);
                    var sid = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");   // SID_STopLevelBrowser
                    var iidBrowser = typeof(IShellBrowser).GUID;
                    var browser = (IShellBrowser)((IServiceProvider)desktop).QueryService(ref sid, ref iidBrowser);
                    var view = browser.QueryActiveShellView();
                    var iidDispatch = new Guid("00020400-0000-0000-C000-000000000046");
                    object folderView = view.GetItemObject(0 /* SVGIO_BACKGROUND */, ref iidDispatch);
                    object app = folderView.GetType().InvokeMember("Application", BindingFlags.GetProperty, null, folderView, null);
                    app.GetType().InvokeMember("ShellExecute", BindingFlags.InvokeMethod, null, app, new object[] { exe, args, "", "open", 1 });
                    ok = true;
                });
            }
            catch (Exception ex) { Util.Log("Start " + exe + " through the desktop failed: " + ex.Message); }
            return ok;
        }
    }
}
