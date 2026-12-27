using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace PCTuner
{
    // A device on a USB port. Speed: 0 low (1.5 Mbps), 1 full (12), 2 high (480), 3 USB 3 (5 Gbps), 4 USB 3.2 (10 Gbps or more).
    class UsbThing { public string Name = "", Kind = "", Port = "", Id = ""; public int Speed, Can, Trouble, Watts; public bool Hub; }

    // "USB check": which devices are on a port that's slower than they are. Asks Windows' USB hubs; read-only.
    static class UsbPorts
    {
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(ref Guid c, string e, IntPtr w, uint flags);
        [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr dev, ref Guid c, uint n, ref Interface_ i);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref Interface_ i, IntPtr detail, uint size, out uint need, IntPtr dev);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr t);
        [DllImport("kernel32.dll")] static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] i, int ni, byte[] o, int no, out int got, IntPtr ov);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNode(out uint dev, string id, uint flags);
        [DllImport("cfgmgr32.dll")] static extern int CM_Get_Child(out uint child, uint dev, uint flags);
        [DllImport("cfgmgr32.dll")] static extern int CM_Get_Sibling(out uint next, uint dev, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Get_DevNode_PropertyW")] static extern int CM_Get_DevNode_Property(uint dev, ref Key_ key, out uint type, byte[] buffer, ref int size, uint flags);
        [StructLayout(LayoutKind.Sequential)] struct Interface_ { public int Size; public Guid Class; public uint Flags; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)] struct Key_ { public Guid Fmt; public uint Pid; }
        static Key_ busName = new Key_ { Fmt = new Guid("540b947e-8b40-45bc-a8a2-6a0b894cbda2"), Pid = 4 }, friendly = new Key_ { Fmt = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Pid = 14 }, describes = new Key_ { Fmt = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Pid = 2 }, klass = new Key_ { Fmt = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Pid = 9 };
        const uint NodeInfo = 0x220408, ConnInfoEx = 0x220448, ConnInfoV2 = 0x22045C, DriverKey = 0x220420;

        static List<string> Hubs()
        {
            var l = new List<string>(); var g = new Guid("f18a0e88-c30c-11d0-8815-00a0c906bed8"); IntPtr set = SetupDiGetClassDevs(ref g, null, IntPtr.Zero, 0x12); if (set == new IntPtr(-1)) return l;
            try { for (uint n = 0; n < 200; n++) { var i = new Interface_(); i.Size = Marshal.SizeOf(i); if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, n, ref i)) break; uint need; SetupDiGetDeviceInterfaceDetail(set, ref i, IntPtr.Zero, 0, out need, IntPtr.Zero); if (need == 0) continue; IntPtr m = Marshal.AllocHGlobal((int)need); try { Marshal.WriteInt32(m, IntPtr.Size == 8 ? 8 : 6); if (SetupDiGetDeviceInterfaceDetail(set, ref i, m, need, out need, IntPtr.Zero)) l.Add(Marshal.PtrToStringUni(m + 4)); } finally { Marshal.FreeHGlobal(m); } } } finally { SetupDiDestroyDeviceInfoList(set); }
            return l;
        }

        static string Prop(uint dev, Key_ k) { uint t; int n = 1024; var b = new byte[n]; return CM_Get_DevNode_Property(dev, ref k, out t, b, ref n, 0) == 0 && n > 2 ? Encoding.Unicode.GetString(b, 0, n).Split('\0')[0].Trim() : ""; }

        // Windows' name for each USB device, by the key of its driver.
        static Dictionary<string, string> Devices()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB")) if (k != null) foreach (var v in k.GetSubKeyNames()) using (var k2 = k.OpenSubKey(v)) if (k2 != null) foreach (var s in k2.GetSubKeyNames()) using (var k3 = k2.OpenSubKey(s)) { var dr = k3 == null ? null : k3.GetValue("Driver") as string; if (dr != null) d[dr] = @"USB\" + v + @"\" + s; }
            return d;
        }

        static readonly Regex plain = new Regex(@"^(?:USB (?:Composite|Mass Storage|Input|Attached SCSI|Audio) .*|USB Device.*|USB 2\.0 .{0,8}|Generic.*|Dispositivo .*USB.*|HID.*|WinUsb Device|Unknown.*)$", RegexOptions.IgnoreCase);

        static void Name(UsbThing t, string id)
        {
            t.Id = id; uint dev, c; if (CM_Locate_DevNode(out dev, id, 0) != 0) return; string bus = Prop(dev, busName), own = Prop(dev, friendly), desc = Prop(dev, describes); t.Kind = Prop(dev, klass); string child = "";
            if (CM_Get_Child(out c, dev, 0) == 0) for (int i = 0; i < 12; i++) { string f = Prop(c, friendly), k = Prop(c, klass); if (k == "DiskDrive" && f.Length > 0) { child = Regex.Replace(f, @"\s+USB Device$", ""); t.Kind = k; break; } if (child.Length == 0 && f.Length > 0) child = f; if (t.Kind == "USB" && k.Length > 0 && k != "USB") t.Kind = k; uint n; if (CM_Get_Sibling(out n, c, 0) != 0) break; c = n; }
            t.Name = new[] { t.Kind == "DiskDrive" ? child : "", bus, own, child, desc }.FirstOrDefault(x => x.Length > 0 && !plain.IsMatch(x)) ?? new[] { child, own, desc, bus }.FirstOrDefault(x => x.Length > 0) ?? L.T("A device without a name");
        }

        static void Put(byte[] b, int at, uint v) { BitConverter.GetBytes(v).CopyTo(b, at); }

        // One port's answers. info: USB_NODE_CONNECTION_INFORMATION_EX, v2: …_EX_V2 or null. Null: nothing on the port.
        internal static UsbThing Read(byte[] info, byte[] v2)
        {
            int state = BitConverter.ToInt32(info, 31); if (state == 0) return null; var t = new UsbThing { Speed = Math.Min(3, (int)info[23]), Hub = info[24] != 0, Trouble = state == 1 ? 0 : state }; t.Can = t.Speed;
            if (v2 != null) { uint f = BitConverter.ToUInt32(v2, 12); if ((f & 1) != 0) t.Speed = 3; if ((f & 4) != 0) t.Speed = 4; t.Can = (f & 8) != 0 ? 4 : (f & 2) != 0 ? 3 : t.Speed; t.Can = Math.Max(t.Can, t.Speed); } return t;
        }

        public static List<UsbThing> All()
        {
            var l = new List<UsbThing>(); var ids = Devices(); int hub = 0;
            foreach (var path in Hubs())
            {
                hub++; using (var h = CreateFileW(path, 0x40000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                {
                    if (h.IsInvalid) continue; int got; var node = new byte[76]; if (!DeviceIoControl(h, NodeInfo, node, node.Length, node, node.Length, out got, IntPtr.Zero)) continue; int ports = node[6];   // after the node's type: the hub descriptor, whose third byte is the number of ports
                    for (uint p = 1; p <= ports && p < 64; p++)
                    {
                        var c = new byte[35 + 30 * 11]; Put(c, 0, p); if (!DeviceIoControl(h, ConnInfoEx, c, c.Length, c, c.Length, out got, IntPtr.Zero) || got < 35) continue; var v = new byte[16]; Put(v, 0, p); Put(v, 4, 16); Put(v, 8, 7); bool two = DeviceIoControl(h, ConnInfoV2, v, 16, v, 16, out got, IntPtr.Zero);
                        var t = Read(c, two ? v : null); if (t == null) continue; t.Port = hub + "." + p; var k = new byte[1024]; Put(k, 0, p); string id; if (DeviceIoControl(h, DriverKey, k, k.Length, k, k.Length, out got, IntPtr.Zero) && ids.TryGetValue(Encoding.Unicode.GetString(k, 8, k.Length - 8).Split('\0')[0], out id)) Name(t, id); else if (t.Trouble != 0) t.Name = L.T("A device that doesn't answer"); l.Add(t);
                    }
                }
            }
            return l.OrderByDescending(t => (int)Judge(t).Sev).ThenBy(t => t.Hub).ThenByDescending(t => t.Can).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        public static string Say(int speed) { return speed >= 4 ? L.T("10 Gbps or more (USB 3.2)") : speed == 3 ? "5 Gbps (USB 3)" : speed == 2 ? "480 Mbps (USB 2)" : speed == 1 ? "12 Mbps (USB 1)" : "1.5 Mbps (USB 1)"; }

        public static Finding Judge(UsbThing t)
        {
            Func<Sev, string, Finding> f = (s, d) => new Finding(s, "USB", t.Name, d, null);
            if (t.Trouble == 4) return f(Sev.Bad, L.T("Takes more power than the port gives, so Windows turned it off. Use another port, or a hub with its own power supply.")); if (t.Trouble == 5) return f(Sev.Bad, L.T("Doesn't get enough power. Plug it into the PC itself, not into a hub without a power supply.")); if (t.Trouble == 6) return f(Sev.Bad, L.T("There's no room left on this connection. Move it to a port on another side of the PC.")); if (t.Trouble != 0) return f(Sev.Bad, L.T("Windows can't recognize it. Try another port and another cable; if it's the same on another PC, the device is broken."));
            if (t.Can >= 3 && t.Speed < 3) return f(Sev.Warn, t.Hub ? L.T("This hub can do USB 3, but runs at USB 2: everything on it is about ten times slower. Use a blue port or USB-C, and the cable that came with it.") : L.T("Runs about ten times slower than it can. Plug it into a blue port, one marked SS, or USB-C. If it already is, try another cable: many have no USB 3 wires."));
            if (t.Can == 4 && t.Speed == 3) return f(Sev.Info, L.T("Fast enough for most things. It could go twice as fast on a red or turquoise port, or a USB-C port marked 10.")); if (t.Kind == "DiskDrive" && t.Can <= 2) return f(Sev.Info, L.T("The device itself is USB 2: a newer stick or drive copies ten times faster.")); return f(Sev.Good, L.T(t.Can <= 2 && !t.Hub ? "Fine: it doesn't need more" : "Runs as fast as it can"));
        }
    }

    class UsbDialog : ListDialog
    {
        internal static Func<List<UsbThing>> Source = UsbPorts.All; readonly Timer soon = new Timer { Interval = 900 }; bool busy;
        public static void Open(IWin32Window owner) { using (var d = new UsbDialog()) d.ShowDialog(owner); }

        internal UsbDialog() : base("USB check", 880, 560, "Which devices are on a port or a cable that's slower than they are. Plug something in or out: the list follows by itself.", "Blue, turquoise and red ports are USB 3; black and white ones are usually USB 2. On a desktop, the ports on the back are the better ones.")
        {
            Ui.Tr(Ui.Col(grid, "Device", 30)); Ui.Col(grid, "Runs at", 19); Ui.Col(grid, "Could do", 19); Ui.Col(grid, "What it means", 46); Ui.Wrap(grid, 0, 3); soon.Tick += async (s, e) => { soon.Stop(); await Look(); }; Shown += async (s, e) => await Look(); FormClosed += (s, e) => soon.Dispose();
        }
        protected override void WndProc(ref Message m) { base.WndProc(ref m); if (m.Msg == 0x219 && IsHandleCreated && !closing) { soon.Stop(); soon.Start(); } }   // WM_DEVICECHANGE
        internal string Answer { get { return says.Text; } }

        internal async Task Look()
        {
            if (busy) { soon.Start(); return; } busy = true; List<UsbThing> l; try { l = await Task.Run(Source); } catch (Exception ex) { Util.Log("USB: " + ex.Message); l = new List<UsbThing>(); } finally { busy = false; } if (closing || IsDisposed) return; grid.Rows.Clear(); int slow = 0, bad = 0;
            foreach (var t in l) { var f = UsbPorts.Judge(t); if (t.Hub && f.Sev <= Sev.Info) continue; if (f.Sev == Sev.Bad) bad++; else if (f.Sev == Sev.Warn) slow++; int i = grid.Rows.Add(t.Name, t.Trouble != 0 ? "–" : UsbPorts.Say(t.Speed), t.Trouble != 0 ? "–" : UsbPorts.Say(t.Can), f.Detail); var row = grid.Rows[i]; row.Tag = t; row.Cells[1].Style.ForeColor = row.Cells[1].Style.SelectionForeColor = Theme.For(f.Sev); }
            grid.ClearSelection(); Ui.Empty(grid, "No USB devices were found.", false); Tell(bad > 0 ? Sev.Bad : slow > 0 ? Sev.Warn : Sev.Good, grid.Rows.Count == 0 ? "" : bad > 0 ? L.F(bad == 1 ? "{0} device has a problem." : "{0} devices have a problem.", bad) : slow > 0 ? L.F(slow == 1 ? "{0} device runs slower than it can." : "{0} devices run slower than they can.", slow) : L.T("Everything runs as fast as it can."));
        }
    }
}
