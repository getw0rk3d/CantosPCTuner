using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace PCTuner
{
    // "Back up bookmarks and app settings": the small things people miss after a new start. Never passwords, cookies or sign-ins.
    static class KeepSets
    {
        static readonly DateTime from1601 = new DateTime(1601, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        static string E(string s) { return WebUtility.HtmlEncode(s ?? ""); }

        // The form every browser can import.
        static string Page(string inside) { return "<!DOCTYPE NETSCAPE-Bookmark-file-1>\n<META HTTP-EQUIV=\"Content-Type\" CONTENT=\"text/html; charset=UTF-8\">\n<TITLE>Bookmarks</TITLE>\n<H1>Bookmarks</H1>\n<DL><p>\n" + inside + "</DL><p>\n"; }

        static Dictionary<string, object> Map(object o) { return o as Dictionary<string, object>; }
        static object At(object o, string k) { var d = Map(o); object v; return d != null && d.TryGetValue(k, out v) ? v : null; }
        static Dictionary<string, object> Json(string text) { return new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 64 * 1048576, RecursionLimit = 200 }.DeserializeObject(text) as Dictionary<string, object>; }

        // Chrome, Edge, Brave and Vivaldi: one JSON file. n: how many there are.
        internal static string Chromium(string json, out int n)
        {
            int count = 0; var sb = new StringBuilder(); Action<object, bool> walk = null; walk = (o, head) =>
            {
                string name = At(o, "name") as string ?? "", type = At(o, "type") as string; if (type == "url") { string url = At(o, "url") as string ?? ""; if (url.Length > 0 && !url.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase)) { sb.Append("<DT><A HREF=\"" + E(url) + "\">" + E(name) + "</A>\n"); count++; } return; }
                var kids = At(o, "children") as object[]; if (kids == null) return; if (head && kids.Length == 0) return; sb.Append("<DT><H3>" + E(name) + "</H3>\n<DL><p>\n"); foreach (var k in kids) walk(k, false); sb.Append("</DL><p>\n");
            };
            var roots = At(Json(json), "roots"); foreach (var r in new[] { "bookmark_bar", "other", "synced" }) walk(At(roots, r), true); n = count; return Page(sb.ToString());
        }

        // Firefox: its own daily copy, a compressed JSON file.
        internal static string Firefox(string json, out int n)
        {
            int count = 0; var sb = new StringBuilder(); Action<object, int> walk = null; walk = (o, deep) =>
            {
                string title = At(o, "title") as string ?? "", uri = At(o, "uri") as string; if (uri != null) { if (!uri.StartsWith("place:") && !uri.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase)) { sb.Append("<DT><A HREF=\"" + E(uri) + "\">" + E(title) + "</A>\n"); count++; } return; }
                var kids = At(o, "children") as object[]; if (kids == null || kids.Length == 0) return; string root = At(o, "root") as string; if (root == "tagsFolder") return; if (deep > 0) sb.Append("<DT><H3>" + E(title == "toolbar" ? "Bookmarks bar" : title == "menu" ? "Bookmarks menu" : title == "unfiled" ? "Other bookmarks" : title == "mobile" ? "Mobile" : title) + "</H3>\n<DL><p>\n"); foreach (var k in kids) walk(k, deep + 1); if (deep > 0) sb.Append("</DL><p>\n");
            };
            walk(Json(json), 0); n = count; return Page(sb.ToString());
        }

        // Mozilla's "mozLz40" file: 8 letters, the length, then one LZ4 block.
        internal static string Unpack(byte[] b)
        {
            if (b == null || b.Length < 12 || Encoding.ASCII.GetString(b, 0, 7) != "mozLz40") return null; int size = BitConverter.ToInt32(b, 8), i = 12, o = 0; if (size < 0 || size > 64 * 1048576) return null; var r = new byte[size];
            try
            {
                while (i < b.Length)
                {
                    int t = b[i++], n = t >> 4; if (n == 15) { int x; do { x = b[i++]; n += x; } while (x == 255); } Buffer.BlockCopy(b, i, r, o, n); i += n; o += n; if (i >= b.Length) break; int back = b[i] | b[i + 1] << 8; i += 2; if (back == 0 || back > o) return null; n = (t & 15) + 4; if (n == 19) { int x; do { x = b[i++]; n += x; } while (x == 255); } for (int k = 0; k < n; k++, o++) r[o] = r[o - back];
                }
            }
            catch (IndexOutOfRangeException) { return null; } catch (ArgumentException) { return null; } return Encoding.UTF8.GetString(r, 0, o);
        }

        // What's known of each program: a place, the path in it, and only these files. Nothing in this list holds a password or a sign-in.
        static readonly string[][] Apps =
        {
            new[] { "Outlook: signatures", "Roaming", @"Microsoft\Signatures", "." }, new[] { "Office: own dictionary", "Roaming", @"Microsoft\UProof", @"\.dic$" }, new[] { "Office: own templates", "Roaming", @"Microsoft\Templates", @"\.(?:dotx|dotm|potx|xltx)$" },
            new[] { "Visual Studio Code: settings and shortcuts", "Roaming", @"Code\User", @"\\(?:settings|keybindings)\.json$|\\snippets\\[^\\]+$" }, new[] { "Windows Terminal: settings", "Local", @"Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState", @"\\settings\.json$" },
            new[] { "Notepad++: settings", "Roaming", "Notepad++", @"\\(?:config|shortcuts|stylers|contextMenu)\.xml$|\\userDefineLangs\\[^\\]+$" }, new[] { "OBS Studio: scenes", "Roaming", @"obs-studio\basic\scenes", @"\.json$" }, new[] { "OBS Studio: profiles", "Roaming", @"obs-studio\basic\profiles", @"\\basic\.ini$" },
            new[] { "PowerToys: settings", "Local", @"Microsoft\PowerToys", @"\\(?:settings|default|custom-layouts|layout-hotkeys)\.json$" }, new[] { "Windows: own sticky notes", "Local", @"Packages\Microsoft.MicrosoftStickyNotes_8wekyb3d8bbwe\LocalState", @"\\plum\.sqlite(?:-wal|-shm)?$" },
            new[] { "VLC: settings", "Roaming", "vlc", @"\\(?:vlcrc|vlc-qt-interface\.ini)$" }, new[] { "Paint.NET: plug-ins and palettes", "Documents", "paint.net App Files", @"\.(?:txt|pal)$" }, new[] { "Fonts installed for you only", "Local", @"Microsoft\Windows\Fonts", @"\.(?:ttf|otf|ttc)$" }, new[] { "AutoHotkey: scripts", "Documents", "AutoHotkey", @"\.ahk$" }
        };

        internal static Func<List<string[]>> Browsers = () => Extensions.NoteBrowsers();
        internal static Func<string> FirefoxDir = () => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Mozilla\Firefox\Profiles");

        public static List<SaveSet> Find(CancellationToken stop)
        {
            var l = new List<SaveSet>(); foreach (var b in Browsers()) try
            {
                foreach (var p in Directory.GetDirectories(b[1])) { string f = Path.Combine(p, "Bookmarks"); if (!File.Exists(f)) continue; int n; string page = Chromium(File.ReadAllText(f, Encoding.UTF8), out n); if (n == 0) continue; l.Add(new SaveSet { Name = L.F("Bookmarks: {0}", b[0] + (Path.GetFileName(p) == "Default" ? "" : " (" + Path.GetFileName(p) + ")")), Text = page, File_ = "Bookmarks " + b[0] + " " + Path.GetFileName(p) + ".html", Path_ = L.F("{0}, as a page every browser can import", Util.Plural(n, "bookmark", "bookmarks")), Bytes = Encoding.UTF8.GetByteCount(page), Files = 1, Last = File.GetLastWriteTime(f) }); }
            }
            catch (Exception ex) { Util.Log("Bookmarks, " + b[0] + ": " + ex.Message); }
            try
            {
                string ff = FirefoxDir(); if (Directory.Exists(ff)) foreach (var p in Directory.GetDirectories(ff)) { string d = Path.Combine(p, "bookmarkbackups"); var f = Directory.Exists(d) ? new DirectoryInfo(d).GetFiles("*.jsonlz4").OrderByDescending(x => x.LastWriteTime).FirstOrDefault() : null; if (f == null) continue; int n; string page = Firefox(Unpack(File.ReadAllBytes(f.FullName)) ?? "{}", out n); if (n == 0) continue; l.Add(new SaveSet { Name = L.F("Bookmarks: {0}", "Firefox"), Text = page, File_ = "Bookmarks Firefox " + Path.GetFileName(p) + ".html", Path_ = L.F("{0}, as a page every browser can import", Util.Plural(n, "bookmark", "bookmarks")), Bytes = Encoding.UTF8.GetByteCount(page), Files = 1, Last = f.LastWriteTime }); }
            }
            catch (Exception ex) { Util.Log("Bookmarks, Firefox: " + ex.Message); }
            var roots = GameSaves.Roots(); foreach (var a in Apps) { stop.ThrowIfCancellationRequested(); string root; if (!roots.TryGetValue(a[1], out root)) continue; string dir = Path.Combine(root, a[2]); if (!Directory.Exists(dir)) continue; var s = GameSaves.Measure(a[1], root, dir, L.T(a[0]), new Regex(a[3], RegexOptions.IgnoreCase)); if (s != null) l.Add(s); } return l;
        }
    }
}
