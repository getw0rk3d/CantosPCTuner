using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace PCTuner
{
    // Who made a device's network chip, from the first half of its hardware address. The list is IEEE's public one, packed into
    // the program (tools\make-makers.ps1), so nothing is looked up online.
    static class Makers
    {
        static readonly object gate = new object();
        static string[] names; static uint[][] starts; static int[][] who;

        static uint Var(BinaryReader r) { uint v = 0; int s = 0; while (true) { byte b = r.ReadByte(); v |= (uint)(b & 0x7F) << s; if (b < 0x80) return v; s += 7; } }

        static bool Load()
        {
            lock (gate)
            {
                if (names != null) return names.Length > 0;
                names = new string[0];
                try
                {
                    using (var f = typeof(Makers).Assembly.GetManifestResourceStream("makers"))
                    {
                        if (f == null) return false;
                        using (var z = new GZipStream(f, CompressionMode.Decompress)) using (var r = new BinaryReader(z))
                        {
                            var text = Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32())).Split('\n'); starts = new uint[2][]; who = new int[2][];
                            for (int k = 0; k < 2; k++)
                            {
                                int n = r.ReadInt32(); starts[k] = new uint[n]; who[k] = new int[n]; uint last = 0;
                                for (int i = 0; i < n; i++) starts[k][i] = last += Var(r);
                                for (int i = 0; i < n; i++) who[k][i] = (int)Var(r);
                            }
                            names = text;
                        }
                    }
                }
                catch (Exception ex) { Util.Log("Makers: " + ex.Message); }
                return names.Length > 0;
            }
        }

        // "" when it isn't known, or when the device made its address up.
        public static string Of(string mac)
        {
            string h = Regex.Replace(mac ?? "", "[^0-9A-Fa-f]", ""); uint a;
            if (h.Length != 12 || !uint.TryParse(h.Substring(0, 7), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out a)) return "";
            if ((a >> 20 & 2) != 0 || !Load()) return "";
            int i = Array.BinarySearch(starts[1], a); if (i >= 0) return names[who[1][i]];   // a small maker shares the first half with others
            i = Array.BinarySearch(starts[0], a >> 4); return i >= 0 ? names[who[0][i]] : "";
        }

        // What a maker's devices usually are. Only makers of one kind of thing: a Samsung can be anything.
        static readonly string[][] Kinds =
        {
            new[] { "Game console", @"^nintendo|^sony interactive" },
            new[] { "TV or speaker", @"^roku|^sonos|^vizio|^hisense|^tcl\b|^bose|^harman|^denon|^sound united|^skyworth|^tp vision|^d&m" },
            new[] { "Camera", @"^hikvision|^hangzhou hikvision|^dahua|^zhejiang dahua|^reolink|^axis comm|^wyze|^arlo|^ezviz|^amcrest|^ring\b|^blink|^eufy|^lorex" },
            new[] { "Printer", @"^brother ind|^seiko epson|^canon|^lexmark|^kyocera|^xerox" },
            new[] { "Smart home", @"^espressif|^tuya|^philips lighting|^signify|^shelly|^allterco|^nest labs|^ecobee|^irobot|^roborock|^beijing roborock|^lutron|^resideo|^sonoff|^itead|^lifx|^nanoleaf|^govee|^aqara|^lumi united|^chamberlain|^meross|^wiz\b|^broadlink" },
            new[] { "Router or access point", @"^ubiquiti|^netgear|^mikrotik|^eero|^ruckus|^aruba|^arris|^commscope|^sagemcom|^technicolor|^vantiva|^zyxel" },
            new[] { "Computer", @"^raspberry pi|^synology|^qnap|^micro-star|^asrock|^giga-byte|^asustek|^dell\b|^super micro|^framework" },
            new[] { "Phone or tablet", @"^oneplus|^guangdong oppo|^oppo|^vivo mobile|^motorola mobility|^fairphone|^hmd global" }
        };

        public static string Kind(string maker)
        {
            foreach (var k in Kinds) if (Regex.IsMatch(maker, k[1], RegexOptions.IgnoreCase)) return k[0];
            return "";
        }
    }
}
