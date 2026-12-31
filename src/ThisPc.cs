using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCTuner
{
    // What's inside this PC, read from Windows (WMI, the registry and the screens). Nothing here changes anything.
    // No serial numbers, network (MAC) addresses or the PC's name: the copied text is meant for forums and helpers.
    class PcPart { public string Part, Name, Detail; }

    class RamStick { public long Bytes; public int Speed, Rated, Type, Form; public string Maker, Part; }   // Form: 8 = desktop stick, 12 = laptop stick
    class GpuFacts { public string Name, Driver; public DateTime? DriverDate; public long Vram; }
    class DriveFacts { public string Name, Bus; public int Media, Number = -1, Health; public long Bytes; public bool Windows; }   // Health: 0 = healthy, 1 = warning, 2 = failing
    class ScreenFacts { public string Name, Device, Chip; public int W, H, Hz, MaxHz, Scale; public bool Main; }
    class NetFacts { public string Name; public long Bps; public bool Wifi; }

    // For windows that need to know the parts: reads them without holding anything up, then opens the window.
    static class Facts
    {
        static bool reading;
        public static async void Then(IWin32Window owner, Action<PcFacts, int> then)
        {
            var c = owner as Control; if (reading) return; reading = true; if (c != null) c.UseWaitCursor = true; PcFacts f = null; int locked = 0;
            try { await Task.Run(() => { f = MyParts.With(ThisPc.Read()); try { locked = Security.BitLockerState(System.IO.Path.GetPathRoot(Util.W).TrimEnd('\\')); } catch (Exception ex) { Util.Log("BitLocker: " + ex.Message); } }); }
            catch (Exception ex) { Util.Log("Reading the parts: " + ex.Message); } finally { reading = false; if (c != null && !c.IsDisposed) c.UseWaitCursor = false; }
            if (f != null && (c == null || !c.IsDisposed)) then(f, locked);
        }
    }

    class PcFacts
    {
        public string Cpu; public int Cores, Threads, MHz;
        internal bool Unread { get { return string.IsNullOrEmpty(Cpu) && Ram.Count == 0 && Gpus.Count == 0; } }   // Windows' list of hardware didn't answer
        public List<GpuFacts> Gpus = new List<GpuFacts>();
        public List<RamStick> Ram = new List<RamStick>();
        public int Slots; public long RamVisible;
        public string Maker, Model, BoardMaker, Board, Bios; public DateTime? BiosDate;
        public List<DriveFacts> Drives = new List<DriveFacts>();
        public string Windows, WinVersion, Build; public DateTime? Installed; public bool X64 = true;
        public List<ScreenFacts> Screens = new List<ScreenFacts>();
        public List<NetFacts> Nets = new List<NetFacts>();
        public List<BatteryInfo> Batteries = new List<BatteryInfo>();

        // For "What can I upgrade?"
        public int Chassis;            // what kind of case, as the maker wrote it down (SMBIOS: 3 desktop, 9 laptop, 13 all-in-one…)
        public bool Mobile;            // Windows counts it as a laptop or tablet
        public bool Portable { get { return Mobile || new[] { 8, 9, 10, 11, 14, 30, 31, 32 }.Contains(Chassis); } }
        public bool? Uefi;             // how Windows starts: false = the old BIOS way
        public string Chipset;         // Windows' name for the board's chip ("Intel(R) LPC Controller (Z490) - 0685")
        public long MaxRam;            // what the BIOS says the board takes (often too low, sometimes nonsense)
        public long SizeC, FreeC;
        public int RamUsedPct;         // right now
        public string WifiCard;        // a Wi-Fi card that is there, connected or not
        public bool HasBattery;

        // What the user filled in under "My parts" (MyParts.cs). Raw: this PC as Windows said it. Filled: the parts that count as filled in.
        public MyParts Mine; public PcFacts Raw; public List<string> Filled = new List<string>();

        public PcFacts Copy()
        {
            var f = (PcFacts)MemberwiseClone();
            f.Gpus = Gpus.ToList(); f.Ram = Ram.ToList(); f.Drives = Drives.ToList(); f.Screens = Screens.ToList(); f.Nets = Nets.ToList(); f.Batteries = Batteries.ToList(); f.Filled = new List<string>();
            return f;
        }
    }

    static class ThisPc
    {
        // ---- Reading (each part on its own: one that fails leaves the others) ----

        public static PcFacts Read()
        {
            var f = new PcFacts();
            Try("processor", () =>
            {
                foreach (var o in Util.Wmi("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed FROM Win32_Processor"))
                {
                    if (f.Cpu == null) { f.Cpu = Util.Prop(o, "Name"); f.MHz = Int(o, "MaxClockSpeed"); }
                    f.Cores += Int(o, "NumberOfCores"); f.Threads += Int(o, "NumberOfLogicalProcessors");
                }
            });
            Try("graphics", () =>
            {
                var vram = VideoMemory();
                foreach (var o in Util.Wmi("SELECT Name, DriverVersion, DriverDate, AdapterRAM FROM Win32_VideoController"))
                {
                    var g = new GpuFacts { Name = Util.Prop(o, "Name"), Driver = Util.Prop(o, "DriverVersion"), DriverDate = Util.CimDate(Util.Prop(o, "DriverDate")) };
                    if (string.IsNullOrEmpty(g.Name) || g.Name.IndexOf("Remote Display", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    long v;
                    if (vram.TryGetValue(g.Name, out v)) g.Vram = v;
                    else { long ram = Long(o, "AdapterRAM"); if (ram > 0 && ram < uint.MaxValue) g.Vram = ram; }   // a 32-bit count: wrong above 4 GB
                    f.Gpus.Add(g);
                }
            });
            Try("memory", () =>
            {
                Memory(f); var use = Running.Memory(); if (use[0] > 0) f.RamUsedPct = (int)(100.0 * use[1] / use[0]);
                var cs = Util.Wmi("SELECT Manufacturer, Model, TotalPhysicalMemory, PCSystemType FROM Win32_ComputerSystem").FirstOrDefault();
                if (cs != null) { f.Mobile = Int(cs, "PCSystemType") == 2; f.RamVisible = Long(cs, "TotalPhysicalMemory"); f.Maker = Util.Prop(cs, "Manufacturer"); f.Model = Util.Prop(cs, "Model"); }
            });
            Try("motherboard", () =>
            {
                var b = Util.Wmi("SELECT Manufacturer, Product FROM Win32_BaseBoard").FirstOrDefault();
                if (b != null) { f.BoardMaker = Util.Prop(b, "Manufacturer"); f.Board = Util.Prop(b, "Product"); }
                var bios = Util.Wmi("SELECT SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS").FirstOrDefault();
                if (bios != null) { f.Bios = Util.Prop(bios, "SMBIOSBIOSVersion"); f.BiosDate = Util.CimDate(Util.Prop(bios, "ReleaseDate")); }
                var box = Util.Wmi("SELECT ChassisTypes FROM Win32_SystemEnclosure").Select(o => o["ChassisTypes"] as ushort[]).FirstOrDefault(a => a != null && a.Length > 0);
                if (box != null) f.Chassis = box[0];
                uint kind; if (GetFirmwareType(out kind) && (kind == 1 || kind == 2)) f.Uefi = kind == 2;
            });
            Try("chipset", () => { f.Chipset = Util.Wmi("SELECT Name FROM Win32_PnPEntity WHERE Name LIKE '%LPC%' OR Name LIKE '%eSPI%' OR Name LIKE '%Chipset%'").Select(o => Util.Prop(o, "Name")).FirstOrDefault(n => n != null && Regex.IsMatch(n, @"\b[A-Z]{1,2}\d{2,3}[A-Z]?\b")); });
            Try("drives", () =>
            {
                Drives(f);
                if (f.Drives.Count == 0)
                    foreach (var o in Util.Wmi("SELECT Model, Size, InterfaceType FROM Win32_DiskDrive"))
                        f.Drives.Add(new DriveFacts { Name = Util.Prop(o, "Model"), Bus = Util.Prop(o, "InterfaceType"), Bytes = Long(o, "Size") });
            });
            Try("free space", () => { var c = new System.IO.DriveInfo(Environment.SystemDirectory.Substring(0, 1)); f.SizeC = c.TotalSize; f.FreeC = c.TotalFreeSpace; });
            Try("windows", () =>
            {
                var o = Util.Wmi("SELECT Caption, BuildNumber, InstallDate FROM Win32_OperatingSystem").FirstOrDefault();
                if (o != null) { f.Windows = Util.Prop(o, "Caption"); f.Build = Util.Prop(o, "BuildNumber"); f.Installed = Util.CimDate(Util.Prop(o, "InstallDate")); }
                const string cv = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
                f.WinVersion = Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry64, cv, "DisplayVersion") as string;
                object ubr = Util.RegVal(RegistryHive.LocalMachine, RegistryView.Registry64, cv, "UBR");
                if (ubr is int && f.Build != null) f.Build += "." + (int)ubr;
                f.X64 = Environment.Is64BitOperatingSystem;
            });
            Try("screens", () => f.Screens = Screens());
            Try("network", () =>
            {
                foreach (var o in Util.Wmi("SELECT Name, NetConnectionID, Speed, PNPDeviceID, NetEnabled FROM Win32_NetworkAdapter WHERE PhysicalAdapter = TRUE"))
                {
                    string pnp = Util.Prop(o, "PNPDeviceID") ?? "";
                    if (!pnp.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase) && !pnp.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase)) continue;   // virtual adapters
                    string name = Util.Prop(o, "Name") ?? "", id = Util.Prop(o, "NetConnectionID") ?? "";
                    bool wifi = Regex.IsMatch(name + " " + id, @"wi-?fi|wireless|wlan|802\.11", RegexOptions.IgnoreCase) && !Regex.IsMatch(name, "Bluetooth|Direct Virtual", RegexOptions.IgnoreCase);
                    if (wifi && f.WifiCard == null) f.WifiCard = name;
                    if (true.Equals(o["NetEnabled"])) f.Nets.Add(new NetFacts { Name = name, Bps = Long(o, "Speed"), Wifi = wifi });
                }
            });
            Try("battery", () => { f.HasBattery = Battery.Present(); if (f.HasBattery) f.Batteries = Battery.Read(); });
            return f;
        }

        static void Drives(PcFacts f)
        {
            foreach (var o in Util.Wmi("SELECT FriendlyName, MediaType, BusType, Size, DeviceId, HealthStatus FROM MSFT_PhysicalDisk", @"root\Microsoft\Windows\Storage")
                                 .OrderBy(o => Int(o, "DeviceId")))
            {
                int bus = Int(o, "BusType");
                if (bus == 15) continue;   // a virtual disk file (VHD) Windows has mounted
                f.Drives.Add(new DriveFacts { Name = Util.Prop(o, "FriendlyName"), Media = Int(o, "MediaType"), Bus = BusName(bus), Bytes = Long(o, "Size"), Number = o["DeviceId"] == null ? -1 : Int(o, "DeviceId"), Health = Int(o, "HealthStatus") });
            }
            char win = char.ToUpperInvariant(Environment.SystemDirectory[0]);
            var part = Util.Wmi("SELECT DriveLetter, DiskNumber FROM MSFT_Partition", @"root\Microsoft\Windows\Storage").FirstOrDefault(o => { try { return char.ToUpperInvariant(Convert.ToChar(o["DriveLetter"])) == win; } catch { return false; } });
            int on = part == null ? -1 : Int(part, "DiskNumber"); foreach (var x in f.Drives) x.Windows = on >= 0 && x.Number == on;
        }

        // For "Why is it slow?": an old PC with Windows on a hard disk is slow all the time.
        public static bool WindowsOnHardDisk() { var f = new PcFacts(); Drives(f); return f.Drives.Any(d => d.Windows && d.Media == 3 && d.Bus != "USB"); }

        static void Memory(PcFacts f)
        {
            foreach (var o in Util.Wmi("SELECT Capacity, ConfiguredClockSpeed, Speed, SMBIOSMemoryType, FormFactor, Manufacturer, PartNumber FROM Win32_PhysicalMemory"))
            {
                int sp = Int(o, "ConfiguredClockSpeed");
                f.Ram.Add(new RamStick { Bytes = Long(o, "Capacity"), Speed = sp > 0 ? sp : Int(o, "Speed"), Rated = Int(o, "Speed"), Type = Int(o, "SMBIOSMemoryType"), Form = Int(o, "FormFactor"), Maker = Util.Prop(o, "Manufacturer"), Part = (Util.Prop(o, "PartNumber") ?? "").Trim() });
            }
            var arrays = Util.Wmi("SELECT MemoryDevices, Use, MaxCapacityEx FROM Win32_PhysicalMemoryArray");
            var sys = arrays.Where(o => Int(o, "Use") == 3).ToList();   // 3 = system memory (not video or flash)
            f.Slots = (sys.Count > 0 ? sys : arrays).Sum(o => Int(o, "MemoryDevices"));
            f.MaxRam = (sys.Count > 0 ? sys : arrays).Sum(o => Long(o, "MaxCapacityEx")) * 1024;
        }

        [DllImport("kernel32.dll")] static extern bool GetFirmwareType(out uint kind);

        static void Try(string what, Action a)
        {
            try { a(); } catch (Exception ex) { Util.Log("This PC: reading the " + what + " failed: " + ex.Message); }
        }

        static int Int(ManagementBaseObject o, string name) { try { return Convert.ToInt32(o[name] ?? 0); } catch { return 0; } }
        static long Long(ManagementBaseObject o, string name) { try { return Convert.ToInt64(o[name] ?? 0); } catch { return 0; } }

        static string BusName(int b)
        {
            switch (b)
            {
                case 17: return "NVMe";
                case 11: return "SATA";
                case 3: return "ATA";
                case 7: return "USB";
                case 8: return "RAID";
                case 10: return "SAS";
                case 1: return "SCSI";
                case 12: return "SD";
                case 13: return "MMC";
                default: return null;
            }
        }

        // The graphics cards' memory from their driver's settings (WMI's own count stops at 4 GB).
        static Dictionary<string, long> VideoMemory()
        {
            var d = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            const string cls = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
            using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var k = b.OpenSubKey(cls))
            {
                if (k == null) return d;
                foreach (var sub in k.GetSubKeyNames().Where(n => Regex.IsMatch(n, @"^\d{4}$")))
                {
                    try
                    {
                        using (var a = k.OpenSubKey(sub))
                        {
                            if (a == null) continue;
                            string desc = a.GetValue("DriverDesc") as string;
                            long size = Bytes(a.GetValue("HardwareInformation.qwMemorySize"));
                            if (size <= 0) size = Bytes(a.GetValue("HardwareInformation.MemorySize"));
                            if (!string.IsNullOrEmpty(desc) && size > 0 && !d.ContainsKey(desc)) d[desc] = size;
                        }
                    }
                    catch { }   // some adapters' keys are for the system only
                }
            }
            return d;
        }

        static long Bytes(object v)
        {
            if (v is long) return (long)v;
            if (v is int) return (uint)(int)v;
            var a = v as byte[];
            if (a != null && a.Length >= 8) return BitConverter.ToInt64(a, 0);
            if (a != null && a.Length >= 4) return BitConverter.ToUInt32(a, 0);
            return 0;
        }

        // ---- Screens: the real mode (not scaled), the Windows scale and the monitor's own name ----

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE dm);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string device, int index, ref DISPLAY_DEVICE dd, int flags);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT pt, int flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr mon, int type, out uint x, out uint y);

        // The graphics chip a screen hangs on.
        static string ChipOf(string device) { for (int i = 0; i < 32; i++) { var d = new DISPLAY_DEVICE { cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) }; if (!EnumDisplayDevices(null, i, ref d, 0)) break; if (device.Equals(d.DeviceName, StringComparison.OrdinalIgnoreCase)) return d.DeviceString; } return null; }
        internal static bool? StartsUefi() { uint kind; return GetFirmwareType(out kind) && (kind == 1 || kind == 2) ? kind == 2 : (bool?)null; }
        internal static bool IsLaptop() { var f = new PcFacts(); var c = Util.Wmi("SELECT PCSystemType FROM Win32_ComputerSystem").FirstOrDefault(); if (c != null) f.Mobile = Int(c, "PCSystemType") == 2; var b = Util.Wmi("SELECT ChassisTypes FROM Win32_SystemEnclosure").Select(o => o["ChassisTypes"] as ushort[]).FirstOrDefault(a => a != null && a.Length > 0); if (b != null) f.Chassis = b[0]; return f.Portable; }
        internal static List<ScreenFacts> ScreensNow() { return Screens(); }

        // Everything a screen offers: width, height and rate (interlaced modes left out).
        internal static List<int[]> ModesOf(string device)
        {
            var l = new List<int[]>(); var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
            for (int m = 0; EnumDisplaySettings(device, m, ref dm); m++) if ((dm.dmDisplayFlags & 2) == 0 && dm.dmBitsPerPel >= 24) l.Add(new[] { dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency });
            return l;
        }

        // Another size and rate for one screen. keep false: only for a try, and Windows forgets it with ModesBack or the next sign-in.
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string device, ref DEVMODE dm, IntPtr wnd, uint flags, IntPtr p);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "ChangeDisplaySettingsExW")] static extern int ChangeDisplaySettingsBack(string device, IntPtr dm, IntPtr wnd, uint flags, IntPtr p);
        internal static int SetMode(string device, int w, int h, int hz, bool keep)
        {
            var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) }; if (!EnumDisplaySettings(device, -1, ref dm)) return -5;
            dm.dmPelsWidth = w; dm.dmPelsHeight = h; dm.dmDisplayFrequency = hz; dm.dmFields = 0x80000 | 0x100000 | 0x400000;
            int r = ChangeDisplaySettingsEx(device, ref dm, IntPtr.Zero, 2, IntPtr.Zero); if (r == 0) r = ChangeDisplaySettingsEx(device, ref dm, IntPtr.Zero, keep ? 1u : 0u, IntPtr.Zero);   // first only the question whether it can
            Util.Log("Screen " + w + "x" + h + " " + hz + " Hz" + (keep ? "" : " (a try)") + ": " + r); return r;
        }
        internal static void ModesBack() { int r = ChangeDisplaySettingsBack(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero); Util.Log("Screens back as they were: " + r); }
        static List<ScreenFacts> Screens()
        {
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var o in Util.Wmi("SELECT InstanceName, UserFriendlyName FROM WmiMonitorID", @"root\wmi"))
            {
                var chars = o["UserFriendlyName"] as ushort[];
                string inst = Util.Prop(o, "InstanceName");
                if (chars == null || inst == null) continue;
                string name = new string(chars.TakeWhile(c => c != 0).Select(c => (char)c).ToArray()).Trim();
                if (name.Length > 0) names[Regex.Replace(inst, @"_\d+$", "")] = name;
            }
            var list = new List<ScreenFacts>();
            foreach (var s in Screen.AllScreens.OrderByDescending(x => x.Primary).ThenBy(x => x.Bounds.X))
            {
                var sf = new ScreenFacts { Main = s.Primary, Device = s.DeviceName, Chip = ChipOf(s.DeviceName), W = s.Bounds.Width, H = s.Bounds.Height };
                var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                if (EnumDisplaySettings(s.DeviceName, -1, ref dm)) { sf.W = dm.dmPelsWidth; sf.H = dm.dmPelsHeight; sf.Hz = dm.dmDisplayFrequency; }
                // The highest rate the screen offers at this resolution (interlaced modes left out).
                sf.MaxHz = sf.Hz;
                for (int m = 0; EnumDisplaySettings(s.DeviceName, m, ref dm); m++)
                    if (dm.dmPelsWidth == sf.W && dm.dmPelsHeight == sf.H && (dm.dmDisplayFlags & 2) == 0 && dm.dmDisplayFrequency > sf.MaxHz) sf.MaxHz = dm.dmDisplayFrequency;
                try
                {
                    var c = new POINT { X = s.Bounds.X + s.Bounds.Width / 2, Y = s.Bounds.Y + s.Bounds.Height / 2 };
                    uint dx, dy;
                    if (GetDpiForMonitor(MonitorFromPoint(c, 2), 0, out dx, out dy) == 0) sf.Scale = (int)Math.Round(dx * 100 / 96.0);
                }
                catch { }
                var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) };
                if (EnumDisplayDevices(s.DeviceName, 0, ref dd, 1) && !string.IsNullOrEmpty(dd.DeviceID))
                {
                    // \\?\DISPLAY#GSM5B7F#5&2b6c&0&UID4352#{e6f0…} is WMI's DISPLAY\GSM5B7F\5&2b6c&0&UID4352_0
                    var parts = dd.DeviceID.Replace(@"\\?\", "").Split('#');
                    string name;
                    if (parts.Length >= 3 && names.TryGetValue(parts[0] + @"\" + parts[1] + @"\" + parts[2], out name)) sf.Name = name;
                }
                list.Add(sf);
            }
            return list;
        }

        // ---- What the page shows ----

        static readonly string[] Placeholder = { "System Product Name", "To Be Filled By O.E.M.", "Default string", "System manufacturer", "Not Applicable", "Not Available", "None", "" };

        // "Dell Inc. XPS 15 9520", or null for a self-built PC.
        // Windows inside another PC: its parts are made up, so nothing can be bought for it.
        internal static bool Virtual(PcFacts f) { return Regex.IsMatch((f.Maker ?? "") + "|" + (f.Model ?? "") + "|" + (f.BoardMaker ?? "") + "|" + (f.Board ?? ""), @"Virtual Machine|VMware|VirtualBox|\bKVM\b|Parallels|QEMU|innotek|Bochs|HVM domU|\bXen\b", RegexOptions.IgnoreCase); }

        public static string Brand(PcFacts f)
        {
            string model = Clean(f.Model);
            return model.Length > 0 && !Placeholder.Contains(model, StringComparer.OrdinalIgnoreCase) && Clean(f.Board).IndexOf(model, StringComparison.OrdinalIgnoreCase) < 0 ? Join(Clean(f.Maker), model) : null;
        }

        public static List<PcPart> Build(PcFacts f)
        {
            var parts = new List<PcPart>(); Func<string, List<string>, string> join = (k, d) => string.Join("; ", f.Filled.Contains(k) ? d.Concat(new[] { L.T("filled in by you") }) : d);
            Action<string, string, string> add = (pt, nm, dt) => { if (!string.IsNullOrWhiteSpace(nm)) parts.Add(new PcPart { Part = pt, Name = nm.Trim(), Detail = (dt ?? "").Trim() }); };

            // A brand PC or laptop (Dell XPS 15…); a self-built PC only repeats its motherboard here.
            if (Brand(f) != null) add("Computer", Brand(f), "");

            if (f.Cpu != null)
            {
                var d = new List<string>();
                if (f.Cores > 0) d.Add(Util.Plural(f.Cores, "core", "cores") + (f.Threads > f.Cores ? ", " + Util.Plural(f.Threads, "thread", "threads") : ""));
                if (f.MHz > 0) d.Add(L.F("base speed {0} GHz", (Math.Round(f.MHz / 100.0) / 10).ToString("0.0", L.Culture)));   // 3792 MHz is a 3.8 GHz chip
                add("Processor", Clean(f.Cpu), join("processor", d));
            }

            foreach (var g in f.Gpus)
            {
                var d = new List<string>();
                if (g.Vram > 0) d.Add(L.F("{0} of video memory", Gb(g.Vram)));
                if (!string.IsNullOrEmpty(g.Driver)) d.Add(g.DriverDate.HasValue ? L.F("driver {0} from {1}", g.Driver, g.DriverDate.Value.ToString("d", L.Culture)) : L.F("driver {0}", g.Driver));
                add("Graphics", Clean(g.Name), g == f.Gpus[0] ? join("graphics", d) : string.Join("; ", d));
            }

            long installed = f.Ram.Sum(r => r.Bytes);
            if (installed > 0 || f.RamVisible > 0)
            {
                var d = new List<string>();
                if (f.Ram.Count > 0)
                {
                    string sticks = string.Join(" + ", f.Ram.GroupBy(r => r.Bytes).OrderByDescending(g => g.Key).Select(g => g.Count() + " × " + Gb(g.Key)));
                    string type = Ddr(f.Ram.Select(r => r.Type).FirstOrDefault(t => Ddr(t) != null));
                    int speed = f.Ram.Select(r => r.Speed).Where(s => s > 0).DefaultIfEmpty(0).Min();
                    string used = f.Slots >= f.Ram.Count ? L.F("{0} of {1} slots used", f.Ram.Count, f.Slots) : Util.Plural(f.Ram.Count, "stick", "sticks");
                    d.Add(used + ": " + sticks + (type != null ? " " + type : "") + (speed > 0 ? ", " + speed + " MT/s" : ""));
                    var makers = f.Ram.Select(r => Clean(r.Maker)).Where(m => m.Length > 1 && !Regex.IsMatch(m, @"^(0x)?[0-9A-F]+$|^Unknown$|^Undefined", RegexOptions.IgnoreCase))
                                      .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    if (makers.Count > 0) d.Add(string.Join(", ", makers));
                }
                if (installed > 0 && f.RamVisible > 0 && installed - f.RamVisible > 1024L * 1024 * 1024)
                    d.Add(L.F("{0} usable (the rest is kept for the graphics chip or the system)", Gb(f.RamVisible)));
                add("Memory", Gb(installed > 0 ? installed : f.RamVisible), join("memory", d));
            }

            if (!string.IsNullOrWhiteSpace(f.Board))
                add("Motherboard", Join(Clean(f.BoardMaker), Clean(f.Board)), f.Filled.Contains("board") ? L.T("filled in by you") :
                    string.IsNullOrEmpty(f.Bios) ? "" : f.BiosDate.HasValue ? L.F("BIOS {0} from {1}", f.Bios.Trim(), f.BiosDate.Value.ToString("d", L.Culture)) : L.F("BIOS {0}", f.Bios.Trim()));

            if (f.Mine != null && f.Mine["power"].Length > 0) { int w = f.Mine.Watts; var ps = f.Mine.Supply; string t = f.Mine["power"]; bool bare = ps != null && ps.Bare; var d2 = bare || w == 0 ? new List<string>() : new List<string> { L.F("{0} watts", w) }; if (ps != null) d2.AddRange(ps.FactList); add("Power supply", bare && w > 0 ? L.F("{0} watts", w) : ps != null ? ps.Name : t, join("power", d2)); }
            if (f.Mine != null && f.Mine["coolerName"].Length > 0) add("Processor cooler", f.Mine.Cooler != null ? f.Mine.Cooler.Name : f.Mine["coolerName"], (f.Mine.Cooler != null && f.Mine.Cooler.Mm > 0 ? L.F("{0} mm tall", f.Mine.Cooler.Mm) + ", " : "") + L.T("filled in by you"));
            else if (f.Mine != null && f.Mine["cooler"].Length > 0) add("Processor cooler", L.T(MyParts.CoolerName(f.Mine["cooler"])), L.T("filled in by you"));
            if (f.Mine != null && f.Mine["case"].Length > 0) add("Case", f.Mine.Case != null ? f.Mine.Case.Name : f.Mine["case"], (f.Mine.Case != null ? L.F("room for a graphics card of {0} mm", f.Mine.Case.Card) + ", " : "") + L.T("filled in by you"));

            foreach (var dr in f.Drives)
            {
                var d = new List<string>();
                if (dr.Bytes > 0) d.Add(Util.Size(dr.Bytes));
                if (dr.Media == 4) d.Add(L.T("SSD")); else if (dr.Media == 3) d.Add(L.T("hard disk"));
                if (!string.IsNullOrEmpty(dr.Bus)) d.Add(dr.Bus);
                add("Drive", Clean(dr.Name), string.Join(", ", d));
            }

            if (f.Windows != null)
            {
                var d = new List<string>();
                if (!string.IsNullOrEmpty(f.Build)) d.Add(L.F("build {0}", f.Build));
                d.Add(f.X64 ? L.T("64-bit") : L.T("32-bit"));
                if (f.Installed.HasValue) d.Add(L.F("installed {0}", f.Installed.Value.ToString("d", L.Culture)));
                add("Windows", Join(Regex.Replace(f.Windows, @"^Microsoft\s+", ""), f.WinVersion), string.Join(", ", d));
            }

            int n = 0;
            foreach (var s in f.Screens)
            {
                n++;
                var d = new List<string> { s.W + " × " + s.H };
                if (s.Hz > 1) d.Add(s.Hz + " Hz");
                if (s.Scale > 0) d.Add(L.F("scale {0}%", s.Scale));
                if (s.Main && f.Screens.Count > 1) d.Add(L.T("main display"));
                add("Display", string.IsNullOrEmpty(s.Name) ? L.F("Display {0}", n) : s.Name, string.Join(", ", d));
            }

            foreach (var x in f.Nets)
            {
                string kind = L.T(x.Wifi ? "Wi-Fi" : "Wired");
                add("Network", Clean(x.Name), x.Bps > 0 ? L.F("{0}, connected at {1}", kind, Speed(x.Bps)) : kind);
            }

            foreach (var b in f.Batteries)
            {
                var d = new List<string>();
                if (b.Percent > 0) d.Add(L.F("holds {0}% of the charge it held when new", b.Percent));
                if (b.Cycles >= 0) d.Add(Util.Plural(b.Cycles, "charge cycle", "charge cycles"));
                add("Battery", string.IsNullOrWhiteSpace(b.Name) ? L.T("Battery") : b.Name, string.Join(", ", d));
            }
            return parts;
        }

        // For a forum post or whoever helps with the PC: one line per part.
        public static string Text(List<PcPart> parts)
        {
            var sb = new StringBuilder();
            sb.AppendLine(L.F("This PC (from Cantos PC Tuner {0}, {1})", Updater.CurrentText, DateTime.Now.ToString("d", L.Culture)));
            foreach (var p in parts) sb.AppendLine(L.T(p.Part) + ": " + p.Name + (p.Detail.Length > 0 ? " (" + p.Detail + ")" : ""));
            return sb.ToString();
        }

        // 16 GB, not 16.0 GB: memory comes in whole gigabytes.
        public static string Gb(long b)
        {
            double g = b / 1073741824.0;
            if (g < 1) return Util.Size(b);
            return g.ToString(Math.Abs(g - Math.Round(g)) < 0.05 ? "0" : "0.0", L.Culture) + " GB";
        }

        internal static string Speed(long bps)
        {
            return bps >= 1000000000 ? (bps / 1e9).ToString("0.#", L.Culture) + " Gbit/s" : Math.Round(bps / 1e6) + " Mbit/s";
        }

        // SMBIOS memory types.
        public static string Ddr(int t)
        {
            switch (t)
            {
                case 18: return "DDR";
                case 19: case 20: return "DDR2";
                case 24: return "DDR3";
                case 26: return "DDR4";
                case 27: return "LPDDR";
                case 28: return "LPDDR2";
                case 29: return "LPDDR3";
                case 30: return "LPDDR4";
                case 34: return "DDR5";
                case 35: return "LPDDR5";
                default: return null;
            }
        }

        // "Intel(R) Core(TM) i7-9700K CPU @ 3.60GHz" → "Intel Core i7-9700K CPU @ 3.60GHz"
        public static string Clean(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            s = Regex.Replace(s, @"\((R|TM|C)\)|®|™", "", RegexOptions.IgnoreCase);
            return Regex.Replace(s, @"\s+", " ").Trim();
        }

        internal static string Join(string a, string b)
        {
            a = (a ?? "").Trim(); b = (b ?? "").Trim();
            if (a.Length == 0) return b;
            if (b.Length == 0 || b.StartsWith(a, StringComparison.OrdinalIgnoreCase)) return b.Length == 0 ? a : b;
            return a + " " + b;
        }

        // The way it's written on its box: "MSI MAG B550 TOMAHAWK".
        internal static string BoardName(PcFacts f)
        {
            string m = Adviser.MakerName(f.BoardMaker ?? ""), b = Regex.Replace(f.Board ?? "", @"\s*\(MS-\w+\)", "").Trim();
            return b.StartsWith(m, StringComparison.OrdinalIgnoreCase) ? b : (m + " " + b).Trim();
        }

        // A made-up PC, for the self-test and the screenshots.
        public static PcFacts Sample()
        {
            var f = new PcFacts
            {
                Cpu = "AMD Ryzen 7 5800X 8-Core Processor   ", Cores = 8, Threads = 16, MHz = 3801,
                Slots = 4, RamVisible = 34282979328L, Chassis = 3, Uefi = true, SizeC = 998000000000L, FreeC = 412000000000L, RamUsedPct = 41,
                Maker = "Micro-Star International Co., Ltd.", Model = "MS-7C91", BoardMaker = "Micro-Star International Co., Ltd.", Board = "MAG B550 TOMAHAWK (MS-7C91)",
                Bios = "A.80", BiosDate = new DateTime(2023, 5, 11),
                Windows = "Microsoft Windows 11 Pro", WinVersion = "24H2", Build = "26100.4061", Installed = new DateTime(2024, 11, 3), X64 = true,
            };
            f.Gpus.Add(new GpuFacts { Name = "NVIDIA GeForce RTX 4070 SUPER", Driver = "32.0.15.7680", DriverDate = new DateTime(2025, 6, 10), Vram = 12884901888L });
            f.Ram.Add(new RamStick { Bytes = 17179869184L, Speed = 3200, Type = 26, Form = 8, Maker = "Corsair", Part = "CMK32GX4M2E3200C16" });
            f.Ram.Add(new RamStick { Bytes = 17179869184L, Speed = 3200, Type = 26, Form = 8, Maker = "Corsair", Part = "CMK32GX4M2E3200C16" });
            f.Drives.Add(new DriveFacts { Name = "Samsung SSD 980 PRO 1TB", Media = 4, Bus = "NVMe", Bytes = 1000204886016L, Number = 0, Windows = true });
            f.Drives.Add(new DriveFacts { Name = "ST2000DM008-2FR102", Media = 3, Bus = "SATA", Bytes = 2000398934016L, Number = 1 });
            f.Screens.Add(new ScreenFacts { Name = "LG ULTRAGEAR", W = 2560, H = 1440, Hz = 165, Scale = 100, Main = true });
            f.Screens.Add(new ScreenFacts { W = 1920, H = 1080, Hz = 60, Scale = 100 });
            f.Nets.Add(new NetFacts { Name = "Realtek Gaming 2.5GbE Family Controller", Bps = 1000000000L });
            return f;
        }
    }

    class ThisPcPage : Page
    {
        readonly DataGridView grid;
        List<PcPart> parts = new List<PcPart>();
        readonly PcFacts sample;
        readonly TabStrip tabs; readonly UpgradeTab guide; readonly PartDriversTab drivers;

        public ThisPcPage(PcFacts sample = null) : base("This PC", "What's inside this PC, drivers for its parts, and what's worth upgrading. Nothing here changes anything.")
        {
            this.sample = sample;
            // ---- What's inside ----
            var p0 = new Panel { BackColor = Theme.Bg }; var bar = Ui.Toolbar();
            var copy = Ui.Btn("Copy as text", null, true);
            copy.Click += (s, e) =>
            {
                if (parts.Count == 0) return;
                Lookup.Copy(ThisPc.Text(parts));
                SetStatus(L.T("Copied. Paste it into a message, a forum post or a note."));
            };
            bar.Controls.Add(copy);
            Act(bar, "Refresh", ReadPc, false, "Reading this PC…");
            bar.Controls.Add(Ui.Btn("Fill in my parts", async (s, e) => await FillIn(null)));
            bar.Controls.Add(Ui.Btn("Live graphs", (s, e) => LiveDialog.Open()));
            bar.Controls.Add(Ui.Btn("Speed and stress test", (s, e) => SpeedDialog.Open(this)));
            bar.Controls.Add(Ui.Btn("Test screen, sound and mic", (s, e) => TryOutDialog.Open(this)));
            bar.Controls.Add(Ui.More("Windows' own tools for the parts of this PC.", new Dictionary<string, Action> { { "System Information", () => Util.Open(Util.Sys("msinfo32.exe")) }, { "Device Manager", () => Util.Open(Util.Sys("devmgmt.msc")) } }));

            grid = Ui.Grid();
            var part = Ui.Tr(Ui.Col(grid, "Part", 17));
            part.DefaultCellStyle.ForeColor = Theme.Muted;
            Ui.Col(grid, "Name", 38);
            Ui.Col(grid, "Details", 45);
            Ui.Tr(Ui.Col(grid, "Driver", 15)).DefaultCellStyle.ForeColor = Theme.Accent;
            Ui.Wrap(grid, 1, 2);
            grid.CellClick += (s, e) => { if (e.RowIndex >= 0 && e.ColumnIndex == 3 && Convert.ToString(grid.Rows[e.RowIndex].Cells[3].Value).Length > 0) ShowDrivers(DriverPart(((PcPart)grid.Rows[e.RowIndex].Tag).Part)); };
            grid.CellMouseEnter += (s, e) => grid.Cursor = e.RowIndex >= 0 && e.ColumnIndex == 3 && Convert.ToString(grid.Rows[e.RowIndex].Cells[3].Value).Length > 0 ? Cursors.Hand : Cursors.Default;
            Lookup.Attach(grid, 1, -1, null);
            grid.KeyDown += (s, e) =>
            {
                if (e.Control && e.KeyCode == System.Windows.Forms.Keys.C && grid.SelectedRows.Count > 0)
                {
                    var sel = grid.SelectedRows.Cast<DataGridViewRow>().OrderBy(r => r.Index).Select(r => r.Tag as PcPart).Where(p => p != null).ToList();
                    Lookup.Copy(string.Join(Environment.NewLine, sel.Select(p => L.T(p.Part) + ": " + p.Name + (p.Detail.Length > 0 ? " (" + p.Detail + ")" : ""))));
                    e.Handled = true;
                }
            };
            var hint = Ui.Hint("Is a part missing or wrong? Press “Fill in my parts”. Right-click a row to search for it online, or select rows and press Ctrl+C. Serial numbers, network addresses and the PC's name are never shown or copied.");
            Ui.Layout(p0, grid, bar, hint);

            // ---- What can I upgrade? ----
            var bar1 = Ui.Toolbar();
            Act(bar1, "Check again", () => guide.Check(ReadFacts, true), true, "Reading this PC and looking for the newest parts…");
            var copy1 = Ui.Btn("Copy as text", null);
            copy1.Click += (s, e) => { string t = guide.AsText(); if (t == null) return; Lookup.Copy(t); SetStatus(L.T("Copied. Paste it into a message, a forum post or a note.")); };
            bar1.Controls.Add(copy1);
            guide = new UpgradeTab(this, bar1); guide.Mine = FillIn; guide.TellMe = TellMe; guide.Drivers_ = () => ShowDrivers("Graphics card");

            // ---- Drivers ----
            var bar2 = Ui.Toolbar();
            Act(bar2, "Check again", () => drivers.Check(ReadFacts), false, "Looking for the newest drivers…");
            var copy2 = Ui.Btn("Copy as text", null);
            copy2.Click += (s, e) => { string t = drivers.AsText(); if (t == null) return; Lookup.Copy(t); SetStatus(L.T("Copied. Paste it into a message, a forum post or a note.")); };
            bar2.Controls.Add(copy2);
            drivers = new PartDriversTab(this, bar2);

            tabs = new TabStrip(Body);
            tabs.Add("What's inside", p0);
            tabs.Add("What can I upgrade?", guide);
            tabs.Add("Download drivers", drivers);
            // Every time the list is opened it looks for a newer one, unless checking for updates is turned off in Settings.
            tabs.Changed += i => { if (i == 1 && !guide.Loaded && !Busy) { var t = Run("Reading this PC and looking for the newest parts…", () => guide.Check(ReadFacts, Settings.CheckUpdates)); } };
            tabs.Changed += i => { if (i == 2 && !drivers.Loaded && !Busy) { var t = Run("Looking for the newest drivers…", () => drivers.Check(ReadFacts)); } };
        }

        internal PartDriversTab DriverTab { get { return drivers; } }

        // The part's row in the list of drivers. The tab reads the drivers the first time; the row is picked once they're there.
        internal async void ShowDrivers(string part)
        {
            tabs.Select(2); if (part == null) return;
            for (int i = 0; i < 300 && !drivers.Loaded && !IsDisposed; i++) await Task.Delay(100);
            if (!IsDisposed && drivers.Loaded) drivers.Pick(part);
        }

        // Which of the parts have a driver to download, and what they're called in that list.
        internal static string DriverPart(string part)
        {
            switch (part) { case "Graphics": return "Graphics card"; case "Motherboard": return "Motherboard + BIOS"; case "Processor": return "Processor + chipset"; case "Network": return "Network"; case "Computer": return "Computer"; }
            return null;
        }

        public override void ShowTab(int i) { tabs.Select(i); }
        internal UpgradeTab Guide { get { return guide; } }

        // The list stays right when you come back to it later, also on another day.
        protected override void OnShowAgain() { if (tabs.Index == 1 && !Busy && Settings.CheckUpdates && (DateTime.Now - lookedAt).TotalHours >= 1) { var t = Run("Reading this PC and looking for the newest parts…", () => guide.Check(ReadFacts, true)); } }
        DateTime lookedAt = DateTime.MinValue;

        PcFacts ReadFacts() { lookedAt = DateTime.Now; return MyParts.With(sample ?? ThisPc.Read()); }

        // "My parts": what the user knows better than Windows. After saving, both lists are worked out again.
        // The heads-up for new parts (Better.cs), from the button under the advice.
        async Task TellMe()
        {
            if (Busy || !Ask("Look for something better once a day?\n\nWindows then starts Cantos PC Tuner for a moment once an hour, and once a day it reads the newest parts list on GitHub. You get a notification when a new part fits this PC and is worth it, or when a part on your shopping list got at least a tenth cheaper. Nothing about this PC is sent.\n\nYou can turn it off in Settings.")) return;
            await Run("Saving…", async () => { string err = await Task.Run(() => Watch.Set("parts", true)); if (err != null) Tell(L.F("Couldn't change the alert:\n\n{0}", err)); else SetStatus("Saved. The alert is on."); });
            guide.Pane.Again();
        }

        internal async Task FillIn(string first)
        {
            if (Busy) return;
            PcFacts raw = guide.Facts; if (raw == null) await Run("Reading this PC…", async () => { raw = await Task.Run(() => ReadFacts()); });
            if (raw == null || IsDisposed) return; raw = raw.Raw ?? raw; bool asked; var list = guide.Parts ?? PartList.Newest(false, out asked);
            if (!MyPartsDialog.Open(this, raw, list, first)) return;
            await Run("Checking again with what you filled in…", async () => { var f = await Task.Run(() => ReadFacts()); Show(f); if (guide.Loaded || tabs.Index == 1) await guide.Check(() => f, false); SetStatus(L.T("Checked again with what you filled in.")); });
        }

        protected override void OnFirstShow()
        {
            var t = Run("Reading this PC…", ReadPc);
        }

        async Task ReadPc()
        {
            Ui.Empty(grid, null);
            var s = sample;
            var facts = await Task.Run(() => MyParts.With(s ?? ThisPc.Read())); if (!IsDisposed) Show(facts);   // closed while it was reading
        }

        void Show(PcFacts facts)
        {
            parts = ThisPc.Build(facts);
            Fill();
            Ui.Empty(grid, "Windows didn't answer. Press Refresh to try again.", false);
            SetStatus(facts.Unread ? Util.NoWmiText : parts.Count == 0 ? "" : L.F("{0}. Copy as text puts them all on the clipboard.", Util.Plural(parts.Count, "part", "parts")));
        }

        void Fill()
        {
            grid.Rows.Clear();
            foreach (var p in parts)
            {
                int i = grid.Rows.Add(p.Part, p.Name, p.Detail, DriverPart(p.Part) != null ? "Download…" : "");
                grid.Rows[i].Tag = p;
            }
            if (grid.Rows.Count > 0) grid.ClearSelection();
        }

        public List<PcPart> Parts { get { return parts; } }
    }
}
