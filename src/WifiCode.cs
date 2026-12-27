using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // A QR code for short texts: bytes, medium error correction, versions 1 to 10 (up to 213 bytes). ISO/IEC 18004.
    static class Qr
    {
        // For error correction "M": extra bytes per block, blocks of the first kind, their data bytes, blocks of the second kind (one byte longer).
        static readonly int[][] Blocks = { null, new[] { 10, 1, 16, 0 }, new[] { 16, 1, 28, 0 }, new[] { 26, 1, 44, 0 }, new[] { 18, 2, 32, 0 }, new[] { 24, 2, 43, 0 }, new[] { 16, 4, 27, 0 }, new[] { 18, 4, 31, 0 }, new[] { 22, 2, 38, 2 }, new[] { 22, 3, 36, 2 }, new[] { 26, 4, 43, 1 } };
        static readonly int[][] Marks = { null, new int[0], new[] { 6, 18 }, new[] { 6, 22 }, new[] { 6, 26 }, new[] { 6, 30 }, new[] { 6, 34 }, new[] { 6, 22, 38 }, new[] { 6, 24, 42 }, new[] { 6, 26, 46 }, new[] { 6, 28, 50 } };
        static readonly byte[] exp = new byte[512]; static readonly int[] log = new int[256];
        static Qr() { int x = 1; for (int i = 0; i < 255; i++) { exp[i] = (byte)x; log[x] = i; x <<= 1; if (x > 255) x ^= 0x11D; } for (int i = 255; i < 512; i++) exp[i] = exp[i - 255]; }

        static byte[] Extra(byte[] data, int n)
        {
            var g = new byte[] { 1 }; for (int i = 0; i < n; i++) { var h = new byte[g.Length + 1]; for (int j = 0; j < g.Length; j++) { h[j] ^= g[j]; if (g[j] != 0) h[j + 1] ^= exp[log[g[j]] + i]; } g = h; }
            var r = new byte[data.Length + n]; data.CopyTo(r, 0); for (int i = 0; i < data.Length; i++) { int c = r[i]; if (c == 0) continue; for (int j = 1; j < g.Length; j++) if (g[j] != 0) r[i + j] ^= exp[log[c] + log[g[j]]]; r[i] = 0; } return r.Skip(data.Length).ToArray();
        }

        // true = dark, [row, column]. Null: the text is too long. mask: -1 picks the best one.
        public static bool[,] Make(string text, int mask = -1)
        {
            var t = new UTF8Encoding(false).GetBytes(text ?? ""); int v = 1; for (; v <= 10; v++) if (4 + (v < 10 ? 8 : 16) + t.Length * 8 <= Data(v) * 8) break; if (v > 10) return null; var bits = new List<bool>(); Action<int, int> put = (x, n) => { for (int i = n - 1; i >= 0; i--) bits.Add((x >> i & 1) != 0); };
            put(4, 4); put(t.Length, v < 10 ? 8 : 16); foreach (var b in t) put(b, 8); int room = Data(v) * 8; put(0, Math.Min(4, room - bits.Count)); while (bits.Count % 8 != 0) bits.Add(false); for (int p = 0; bits.Count < room; p++) put(p % 2 == 0 ? 0xEC : 0x11, 8);
            var data = new byte[Data(v)]; for (int i = 0; i < bits.Count; i++) if (bits[i]) data[i / 8] |= (byte)(0x80 >> i % 8); var k = Blocks[v]; var d = new List<byte[]>(); int at = 0; for (int i = 0; i < k[1] + k[3]; i++) { int n = k[2] + (i >= k[1] ? 1 : 0); d.Add(data.Skip(at).Take(n).ToArray()); at += n; } var e = d.Select(x => Extra(x, k[0])).ToList();
            var all = new List<byte>(); for (int i = 0; i <= k[2]; i++) foreach (var x in d) if (i < x.Length) all.Add(x[i]); for (int i = 0; i < k[0]; i++) foreach (var x in e) all.Add(x[i]); if (mask >= 0) return Draw(v, all, mask); bool[,] best = null; int least = int.MaxValue; for (int m = 0; m < 8; m++) { var q = Draw(v, all, m); int s = Bad(q); if (s < least) { least = s; best = q; } } return best;
        }
        static int Data(int v) { var k = Blocks[v]; return k[1] * k[2] + k[3] * (k[2] + 1); }

        static bool[,] Draw(int v, List<byte> all, int mask)
        {
            int n = 17 + 4 * v; var q = new bool[n, n]; var used = new bool[n, n]; Action<int, int, bool> set = (r, c, on) => { q[r, c] = on; used[r, c] = true; };
            foreach (var o in new[] { new[] { 0, 0 }, new[] { 0, n - 7 }, new[] { n - 7, 0 } }) for (int r = -1; r <= 7; r++) for (int c = -1; c <= 7; c++) { int y = o[0] + r, x = o[1] + c; if (y < 0 || x < 0 || y >= n || x >= n) continue; int a = Math.Max(Math.Abs(r - 3), Math.Abs(c - 3)); set(y, x, a != 2 && a <= 3); }
            foreach (int r in Marks[v]) foreach (int c in Marks[v]) { if (used[r, c]) continue; for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++) set(r + y, c + x, Math.Max(Math.Abs(y), Math.Abs(x)) != 1); }
            for (int i = 8; i < n - 8; i++) { if (!used[6, i]) set(6, i, i % 2 == 0); if (!used[i, 6]) set(i, 6, i % 2 == 0); } set(n - 8, 8, true);
            int f = mask; int rem = f << 10; for (int i = 14; i >= 10; i--) if ((rem >> i & 1) != 0) rem ^= 0x537 << (i - 10); int fmt = (f << 10 | rem) ^ 0x5412;   // error correction "M" is 00
            for (int i = 0; i < 15; i++) { bool on = (fmt >> i & 1) != 0; if (i < 6) set(i, 8, on); else if (i < 8) set(i + 1, 8, on); else set(n - 15 + i, 8, on); if (i < 8) set(8, n - 1 - i, on); else if (i < 9) set(8, 7, on); else set(8, 14 - i, on); }
            if (v >= 7) { int w = v << 12; for (int i = 17; i >= 12; i--) if ((w >> i & 1) != 0) w ^= 0x1F25 << (i - 12); w |= v << 12; for (int i = 0; i < 18; i++) { bool on = (w >> i & 1) != 0; set(i / 3, n - 11 + i % 3, on); set(n - 11 + i % 3, i / 3, on); } }
            int bit = 0; bool up = true; for (int c = n - 1; c > 0; c -= 2) { if (c == 6) c--; for (int j = 0; j < n; j++) { int r = up ? n - 1 - j : j; for (int x = c; x > c - 2; x--) if (!used[r, x]) { bool on = bit < all.Count * 8 && (all[bit / 8] >> (7 - bit % 8) & 1) != 0; bit++; q[r, x] = on ^ Mask(mask, r, x); } } up = !up; }
            return q;
        }
        static bool Mask(int m, int r, int c) { switch (m) { case 0: return (r + c) % 2 == 0; case 1: return r % 2 == 0; case 2: return c % 3 == 0; case 3: return (r + c) % 3 == 0; case 4: return (r / 2 + c / 3) % 2 == 0; case 5: return r * c % 2 + r * c % 3 == 0; case 6: return (r * c % 2 + r * c % 3) % 2 == 0; default: return ((r + c) % 2 + r * c % 3) % 2 == 0; } }

        // How hard it is to read: long runs, 2×2 blocks and too much of one color.
        static int Bad(bool[,] q)
        {
            int n = q.GetLength(0), s = 0, dark = 0; for (int way = 0; way < 2; way++) for (int a = 0; a < n; a++) { int run = 0; bool last = false; int bits = 0; for (int b = 0; b < n; b++) { bool on = way == 0 ? q[a, b] : q[b, a]; if (b > 0 && on == last) { run++; if (run == 5) s += 3; else if (run > 5) s++; } else { run = 1; last = on; } bits = (bits << 1 | (on ? 1 : 0)) & 0x7FF; if (b >= 10 && (bits == 0x5D0 || bits == 0x05D)) s += 40; } }
            for (int r = 0; r < n; r++) for (int c = 0; c < n; c++) { if (q[r, c]) dark++; if (r > 0 && c > 0 && q[r, c] == q[r - 1, c] && q[r, c] == q[r, c - 1] && q[r, c] == q[r - 1, c - 1]) s += 3; } return s + Math.Abs(dark * 20 - n * n * 10) / (n * n) * 10;
        }

        public static Bitmap Picture(string text, int about)
        {
            var q = Make(text); if (q == null) return null; int n = q.GetLength(0), one = Math.Max(2, about / (n + 8)), w = one * (n + 8); var b = new Bitmap(w, w); using (var g = Graphics.FromImage(b)) { g.Clear(Color.White); for (int r = 0; r < n; r++) for (int c = 0; c < n; c++) if (q[r, c]) g.FillRectangle(Brushes.Black, (c + 4) * one, (r + 4) * one, one, one); } return b;   // always black on white: many phones can't read it the other way round
        }
    }

    // The Wi-Fi this PC is in, or has been in, with its password. Nothing of it is logged, saved or sent.
    class WifiKey
    {
        public string Name = "", Password, Kind = "WPA"; public bool Hidden, Now, Locked;   // Locked: Windows keeps the password for administrators
        static string Esc(string s) { return Regex.Replace(s ?? "", @"([\\;,:""])", @"\$1"); }
        // What a phone's camera understands.
        public string Code { get { return "WIFI:T:" + Kind + ";S:" + Esc(Name) + ";" + (Kind == "nopass" ? "" : "P:" + Esc(Password) + ";") + (Hidden ? "H:true;" : "") + ";"; } }

        [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(uint v, IntPtr r, out uint n, out IntPtr h);
        [DllImport("wlanapi.dll")] static extern int WlanCloseHandle(IntPtr h, IntPtr r);
        [DllImport("wlanapi.dll")] static extern int WlanEnumInterfaces(IntPtr h, IntPtr r, out IntPtr list);
        [DllImport("wlanapi.dll")] static extern int WlanGetProfileList(IntPtr h, [MarshalAs(UnmanagedType.LPStruct)] Guid i, IntPtr r, out IntPtr list);
        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] static extern int WlanGetProfile(IntPtr h, [MarshalAs(UnmanagedType.LPStruct)] Guid i, string name, IntPtr r, out IntPtr xml, ref uint flags, IntPtr access);
        [DllImport("wlanapi.dll")] static extern int WlanQueryInterface(IntPtr h, [MarshalAs(UnmanagedType.LPStruct)] Guid i, int op, IntPtr r, out int size, out IntPtr data, IntPtr type);
        [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr p);

        // From Windows' own profile. Null: a kind of network without one password for all (a company's).
        internal static WifiKey Read(string xml)
        {
            Func<string, string> tag = t => { var m = Regex.Match(xml ?? "", "<" + t + ">([^<]*)</" + t + ">"); return m.Success ? System.Net.WebUtility.HtmlDecode(m.Groups[1].Value) : null; }; var name = Regex.Match(xml ?? "", @"<SSID>.*?<name>([^<]*)</name>", RegexOptions.Singleline); if (!name.Success) return null; string auth = tag("authentication") ?? "";
            var k = new WifiKey { Name = System.Net.WebUtility.HtmlDecode(name.Groups[1].Value), Hidden = tag("nonBroadcast") == "true" }; if (auth == "open" && (tag("encryption") ?? "none") == "none") { k.Kind = "nopass"; return k; } if (auth == "open" || auth == "shared") k.Kind = "WEP"; else if (!Regex.IsMatch(auth, "PSK|SAE")) return null; if (tag("protected") == "false") k.Password = tag("keyMaterial"); else k.Locked = true; return k;
        }

        // password: also ask for the password of this one network. Without a name: only the names.
        internal static Func<string, List<WifiKey>> Source = only =>
        {
            var l = new List<WifiKey>(); IntPtr h, list; uint n; if (WlanOpenHandle(2, IntPtr.Zero, out n, out h) != 0) return l;
            try
            {
                if (WlanEnumInterfaces(h, IntPtr.Zero, out list) != 0) return l; var ids = new List<Guid>(); int c = Marshal.ReadInt32(list); for (int i = 0; i < c; i++) ids.Add((Guid)Marshal.PtrToStructure(list + 8 + i * 532, typeof(Guid))); WlanFreeMemory(list);
                foreach (var id in ids)
                {
                    string now = null; IntPtr d; int size; if (WlanQueryInterface(h, id, 7, IntPtr.Zero, out size, out d, IntPtr.Zero) == 0) { now = Marshal.PtrToStringUni(d + 8, 256).Split('\0')[0]; WlanFreeMemory(d); } if (WlanGetProfileList(h, id, IntPtr.Zero, out list) != 0) continue; int m = Marshal.ReadInt32(list); var names = new List<string>(); for (int i = 0; i < m; i++) names.Add(Marshal.PtrToStringUni(list + 8 + i * 516, 256).Split('\0')[0]); WlanFreeMemory(list);
                    foreach (var name in names) { if (only != null && name != only) continue; if (only == null) { if (!l.Any(x => x.Name == name)) l.Add(new WifiKey { Name = name, Now = name == now, Locked = true }); continue; } IntPtr x_; uint flags = 4; if (WlanGetProfile(h, id, name, IntPtr.Zero, out x_, ref flags, IntPtr.Zero) != 0) continue; string xml = Marshal.PtrToStringUni(x_); WlanFreeMemory(x_); var k = Read(xml); if (k != null) { k.Now = name == now; l.Add(k); return l; } }
                }
            }
            finally { WlanCloseHandle(h, IntPtr.Zero); } return l.OrderByDescending(x => x.Now).ToList();
        };
    }

    class WifiCodeDialog : CardDialog
    {
        readonly ComboBox pick; readonly Label says, word; readonly PictureBox pic; readonly Button show, copy; WifiKey now;
        public static void Open(IWin32Window owner) { using (var d = new WifiCodeDialog()) d.ShowDialog(owner); }

        internal WifiCodeDialog() : base("My Wi-Fi password", 560)
        {
            var p = Part("Show the password, or let a phone scan it", "For the networks this PC knows. Point a phone's camera at the code and it joins the Wi-Fi. Only show it to people you'd give the password to; it isn't saved or sent anywhere."); pick = Ui.Combo(300); pick.AccessibleName = L.T("Wi-Fi network"); show = Ui.Btn("Show it", async (s, e) => await Show_(), true); Row(p, pick, show); says = Says(p);
            pic = new PictureBox { SizeMode = PictureBoxSizeMode.AutoSize, Visible = false, Margin = new Padding(0, Ui.S(12), 0, 0), BackColor = Color.White }; p.Controls.Add(pic); word = new Label { UseMnemonic = false, AutoSize = true, MaximumSize = new Size(Inside, 0), Font = Theme.Mono, ForeColor = Theme.Text, BackColor = Theme.Panel, Visible = false, Margin = new Padding(0, Ui.S(10), 0, 0) }; p.Controls.Add(word);
            copy = Ui.Btn("Copy the password", (s, e) => { if (now != null && now.Password != null) Lookup.Copy(now.Password); }); copy.Visible = false; foot.Controls.Add(copy); pick.SelectedIndexChanged += (s, e) => Hide_(); Ready(); Shown += async (s, e) => await Look(); FormClosed += (s, e) => Hide_();
        }

        internal async Task Look() { show.Enabled = false; var l = await Task.Run(() => { try { return WifiKey.Source(null); } catch (Exception ex) { Util.Log("Wi-Fi password: " + ex.GetType().Name); return new List<WifiKey>(); } }); if (closing || IsDisposed) return; pick.Items.Clear(); foreach (var k in l) pick.Items.Add(k.Name); if (l.Count > 0) { pick.SelectedIndex = 0; show.Enabled = true; } else Tell(says, Sev.Info, L.T("This PC doesn't know any Wi-Fi network: it's on a cable, or has no Wi-Fi.")); }
        void Hide_() { now = null; if (pic.Image != null) { var i = pic.Image; pic.Image = null; i.Dispose(); } pic.Visible = word.Visible = copy.Visible = false; word.Text = ""; Tell(says, Sev.Info, ""); }

        internal async Task Show_()
        {
            string name = pick.SelectedItem as string; if (name == null) return; Hide_(); var l = await Task.Run(() => { try { return WifiKey.Source(name); } catch (Exception ex) { Util.Log("Wi-Fi password: " + ex.GetType().Name); return new List<WifiKey>(); } }); if (closing || IsDisposed) return; var k = l.FirstOrDefault(); if (k == null) { Tell(says, Sev.Info, L.T("This network has no single password: everybody signs in with their own name, as in a company or a school.")); return; }
            if (k.Locked) { Tell(says, Sev.Info, L.T("Windows only shows it to administrators. Press “Restart as administrator” at the bottom left, then open this again.")); return; } now = k; pic.Image = Qr.Picture(k.Code, Ui.S(300)); pic.Visible = pic.Image != null; word.Text = k.Kind == "nopass" ? L.T("No password: this network is open.") : L.T("Password") + ": " + k.Password; word.Visible = true; copy.Visible = k.Password != null;
        }
        internal string Answer { get { return says.Text; } }
        internal string Secret { get { return word.Text; } }
        internal Image Code { get { return pic.Image; } }
    }
}
