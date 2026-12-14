using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace PCTuner
{
    // One computer policy value: Value null means "Not configured" (the value is removed).
    class PolicyValue
    {
        public string Path, Name;
        public object Value;
        public PolicyValue(string path, string name, object value) { Path = path; Name = name; Value = value; }
    }

    // Sets computer policy values through the local Group Policy object, the way the Group Policy editor does,
    // and lets Windows' Group Policy service write them to the registry.
    // Since late 2025 Windows' UCPD driver refuses direct writes to a few policy values (the Widgets ones),
    // even from administrators; the Group Policy service may still write them.
    // Windows Home has no local Group Policy object, so there it can't be done this way.
    static class LocalPolicy
    {
        [ComImport, Guid("EA502722-A23D-11d1-A7D3-0000F87571E3")]
        class GroupPolicyObjectClass { }

        // Every method up to GetRegistryKey is listed so the order matches the real interface; only three are called.
        [ComImport, Guid("EA502723-A23D-11d1-A7D3-0000F87571E3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IGroupPolicyObject
        {
            void New(IntPtr domainName, IntPtr displayName, uint flags);
            void OpenDSGPO(IntPtr path, uint flags);
            void OpenLocalMachineGPO(uint flags);
            void OpenRemoteMachineGPO(IntPtr computerName, uint flags);
            void Save([MarshalAs(UnmanagedType.Bool)] bool machine, [MarshalAs(UnmanagedType.Bool)] bool add,
                      [MarshalAs(UnmanagedType.LPStruct)] Guid extension, [MarshalAs(UnmanagedType.LPStruct)] Guid snapIn);
            void Delete();
            void GetName(IntPtr name, int max);
            void GetDisplayName(IntPtr name, int max);
            void SetDisplayName(IntPtr name);
            void GetPath(IntPtr path, int max);
            void GetDSPath(uint section, IntPtr path, int max);
            void GetFileSysPath(uint section, IntPtr path, int max);
            void GetRegistryKey(uint section, out IntPtr key);
        }

        const uint GPO_OPEN_LOAD_REGISTRY = 1, GPO_SECTION_MACHINE = 2, RP_FORCE = 1;
        static readonly Guid RegistryExtension = new Guid("35378EAC-683F-11D2-A89A-00C04FBBCFA2");
        static readonly Guid GpeSnapIn = new Guid("8FC0B734-A0E1-11d1-A7D3-0000F87571E3");

        [DllImport("userenv.dll", SetLastError = true)]
        static extern bool RefreshPolicyEx([MarshalAs(UnmanagedType.Bool)] bool machine, uint options);

        // True when this Windows has a local Group Policy object (not on Home).
        public static bool Available
        {
            get
            {
                using (var k = Registry.ClassesRoot.OpenSubKey(@"CLSID\{EA502722-A23D-11d1-A7D3-0000F87571E3}\InProcServer32")) return k != null;
            }
        }

        // Writes the values into the local Group Policy, asks Windows to apply it now, and waits up to 30 seconds
        // until the registry shows them. Returns null when they're in place, otherwise what went wrong.
        public static string Set(List<PolicyValue> values)
        {
            if (!Util.IsAdmin) return L.T("needs administrator");
            if (!Available) return L.T("Windows protects this setting, even from administrators, and this edition of Windows has no local Group Policy to set it through.");
            Util.Sta(() =>
            {
                var gpo = (IGroupPolicyObject)new GroupPolicyObjectClass();
                try
                {
                    gpo.OpenLocalMachineGPO(GPO_OPEN_LOAD_REGISTRY);
                    IntPtr h;
                    gpo.GetRegistryKey(GPO_SECTION_MACHINE, out h);
                    using (var root = RegistryKey.FromHandle(new SafeRegistryHandle(h, true)))
                    {
                        foreach (var v in values)
                        {
                            if (v.Value == null)
                            {
                                using (var k = root.OpenSubKey(v.Path, true)) if (k != null) k.DeleteValue(v.Name, false);
                            }
                            else
                            {
                                using (var k = root.CreateSubKey(v.Path))
                                {
                                    if (v.Value is int) k.SetValue(v.Name, v.Value, RegistryValueKind.DWord);
                                    else k.SetValue(v.Name, v.Value.ToString(), RegistryValueKind.String);
                                }
                            }
                        }
                        gpo.Save(true, true, RegistryExtension, GpeSnapIn);
                    }
                }
                finally { Marshal.ReleaseComObject(gpo); }
            });
            Util.Log("Local Group Policy: set " + string.Join(", ", values.ConvertAll(v => v.Path + "\\" + v.Name + "=" + (v.Value ?? "not configured"))));
            RefreshPolicyEx(true, RP_FORCE);
            for (int i = 0; i < 60; i++)
            {
                if (values.TrueForAll(v => Tweaks.Same(Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry64, v.Path, v.Name), v.Value))) return null;
                Thread.Sleep(500);
            }
            Util.Log("Local Group Policy: saved, but Windows hadn't applied it after 30 s");
            return L.T("It's saved in the local Group Policy, but Windows hadn't applied it after 30 seconds. Restart the PC and check again.");
        }

        // A direct write was refused: Windows' protection, not the key's permissions.
        public static bool IsProtectedPolicy(RegistryHive hive, string path, Exception ex)
        {
            return hive == RegistryHive.LocalMachine && ex is UnauthorizedAccessException &&
                   path.StartsWith(@"SOFTWARE\Policies\", StringComparison.OrdinalIgnoreCase);
        }
    }
}
