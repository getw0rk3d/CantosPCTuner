using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace PCTuner
{
    // One change Cantos PC Tuner made, and how to undo it.
    class HistoryEntry
    {
        public string Id;
        public DateTime When;
        public string Area, Title, Detail;
        public string UndoKind = "";   // "" (can't be undone), "reg-folder", "tweak", "startup", "startup-run", "startup-task", "service", "ctx", "held", "sorted", "emptied", "gameset", "boost", "renamed", "recycle"
        public string UndoData = "";
        public string Hint = "";       // shown when it can't be undone, e.g. "Install it again from the Microsoft Store"
        public bool Undone;

        public bool CanUndo { get { return !Undone && UndoKind.Length > 0; } }
    }

    // The change history, kept in %LOCALAPPDATA%\CantosPCTuner\history.txt on the PC that was changed.
    // Append-only: one line per change, and an "undone" line when a change is undone.
    static class History
    {
        static readonly object gate = new object();
        public static string FilePath { get { return Path.Combine(Util.AppDir, "history.txt"); } }
        public static string BackupDir { get { return Path.Combine(Util.AppDir, "Backups"); } }

        public static HistoryEntry Add(string area, string title, string detail, string undoKind = "", string undoData = "", string hint = "")
        {
            var e = new HistoryEntry
            {
                Id = NextId(),
                When = DateTime.Now, Area = area ?? "", Title = title ?? "", Detail = detail ?? "",
                UndoKind = undoKind ?? "", UndoData = undoData ?? "", Hint = hint ?? ""
            };
            Write("add", e.Id, e.When.ToString("o"), e.Area, e.Title, e.Detail, e.UndoKind, e.UndoData, e.Hint);
            Util.Log(area + ": " + title + (string.IsNullOrEmpty(detail) ? "" : " — " + detail));
            return e;
        }

        // A number no other change has. The clock alone isn't enough: on many PCs it only moves on every 15 ms.
        static long lastId; static readonly Random luck = new Random(Guid.NewGuid().GetHashCode());
        static string NextId() { lock (gate) { lastId = Math.Max(lastId + 1, DateTime.Now.Ticks); return lastId.ToString() + luck.Next(1000, 9999); } }

        static void Write(params string[] fields)
        {
            try
            {
                lock (gate)
                {
                    Directory.CreateDirectory(Util.AppDir);
                    File.AppendAllText(FilePath, string.Join("\t", fields.Select(f => Uri.EscapeDataString(f ?? ""))) + "\n", new UTF8Encoding(false));
                }
            }
            catch { }
        }

        public static List<HistoryEntry> Load()
        {
            var list = new List<HistoryEntry>();
            var byId = new Dictionary<string, List<HistoryEntry>>();   // before 3.4 two changes could get the same number
            string[] lines;
            lock (gate)
            {
                try { lines = File.Exists(FilePath) ? File.ReadAllLines(FilePath, Encoding.UTF8) : new string[0]; }
                catch { lines = new string[0]; }
            }
            foreach (var line in lines)
            {
                var f = line.Split('\t').Select(x => { try { return Uri.UnescapeDataString(x); } catch { return x; } }).ToArray();
                if (f.Length >= 9 && f[0] == "add")
                {
                    DateTime w; DateTime.TryParse(f[2], null, System.Globalization.DateTimeStyles.RoundtripKind, out w);
                    var e = new HistoryEntry { Id = f[1], When = w, Area = f[3], Title = f[4], Detail = f[5], UndoKind = f[6], UndoData = f[7], Hint = f[8] };
                    list.Add(e); List<HistoryEntry> same; if (!byId.TryGetValue(e.Id, out same)) byId[e.Id] = same = new List<HistoryEntry>(); same.Add(e);
                }
                else if (f.Length >= 2 && f[0] == "undone")
                {
                    List<HistoryEntry> same; var e = byId.TryGetValue(f[1], out same) ? same.LastOrDefault(x => !x.Undone) : null;
                    if (e != null) e.Undone = true;
                }
            }
            list.Reverse();
            return list;
        }

        // Undoes one change. Returns null when it worked, or what went wrong.
        public static string Undo(HistoryEntry e)
        {
            if (!e.CanUndo) return L.T("This change can't be undone here.") + (e.Hint.Length > 0 ? " " + L.T(e.Hint) : "");
            string err = null;
            try
            {
                switch (e.UndoKind)
                {
                    case "reg-folder": err = ImportRegFolder(e.UndoData); break;
                    case "tweak": err = Tweaks.Restore(e.UndoData); break;
                    case "startup": err = UndoStartupToggle(e.UndoData); break;
                    case "startup-run": err = UndoStartupRun(e.UndoData); break;
                    case "startup-task": err = UndoStartupTask(e.UndoData); break;
                    case "startup-later": err = Later.Undo(e.UndoData); break;
                    case "service": err = Background.UndoService(e.UndoData); break;
                    case "ctx": err = Background.UndoCtx(e.UndoData); break;
                    case "wu-pause": err = WinUpdate.Restore(e.UndoData); break;
                    case "dns": err = Dns.Restore(e.UndoData); break;
                    case "wake-device": err = Sleep.UndoDevice(e.UndoData); break;
                    case "wake-timers": err = Sleep.UndoTimers(e.UndoData); break;
                    case "setup": err = MySetup.Undo(e.UndoData); break;
                    case "held": err = Held.Undo(e.UndoData); break;
                    case "sorted": err = Sorting.Undo(e.UndoData); break;
                    case "boost": err = Faster.UndoBoost(e.UndoData); break;
                    case "fw-block": err = NetBlock.Allow(e.UndoData); break;
                    case "gameset": err = BestSet.Undo(e.UndoData); break;
                    case "screen": err = ScreenBest.Undo(e.UndoData); break;
                    case "emptied": err = EmptyDirs.Undo(e.UndoData); break;
                    case "renamed": { int stay = Renamer.Undo(e.UndoData); err = stay < 0 ? L.T("The list of what was moved is gone.") : stay > 0 ? L.T("Some files were moved or renamed since, so they stay.") : null; break; }
                    case "recycle": Util.Open("shell:RecycleBinFolder"); return "OPENED";
                    default: err = "Unknown kind of change."; break;
                }
            }
            catch (Exception ex) { err = ex.Message; }
            if (err == null)
            {
                Done(e);
                Util.Log("Undid: " + e.Title);
            }
            return err;
        }

        internal static void Done(HistoryEntry e) { Write("undone", e.Id, DateTime.Now.ToString("o")); e.Undone = true; }

        internal static string ImportRegFolder(string dir)
        {
            if (!Directory.Exists(dir)) return L.F("The backup folder is gone: {0}", dir);
            var files = Directory.GetFiles(dir, "*.reg");
            if (files.Length == 0) return L.F("There are no registry backups in {0}. Removed files and folders are in the Recycle Bin.", dir);
            var failed = new List<string>();
            foreach (var f in files)
            {
                var r = Util.Run(Util.Sys("reg.exe"), "import \"" + f + "\"", 60000);
                if (r.Code != 0) failed.Add(Path.GetFileName(f) + ": " + (r.Err + r.Out).Trim());
            }
            return failed.Count == 0 ? null : L.F("Some keys couldn't be put back (run as administrator?):\n{0}", string.Join("\n", failed));
        }

        // ---- Start-up apps ----

        public static string StartupData(StartupItem i, bool wasEnabled)
        {
            return string.Join("|", i.Kind, ((int)i.Hive).ToString(), i.ApprovedSub ?? "", i.ApprovedName ?? "", i.TaskPath ?? "", i.Name ?? "", wasEnabled ? "1" : "0");
        }

        internal static string UndoStartupToggleData(string data) { return UndoStartupToggle(data); }

        static string UndoStartupToggle(string data)
        {
            var p = data.Split('|');
            if (p.Length < 7) return "Bad history entry.";
            var item = new StartupItem { Kind = p[0], Hive = (RegistryHive)int.Parse(p[1]), ApprovedSub = p[2], ApprovedName = p[3], TaskPath = p[4], Name = p[5] };
            return StartupMgr.SetEnabled(item, p[6] == "1", false);
        }

        // A deleted Run value: hive|path|name|command (base64)
        public static string RunData(StartupItem i)
        {
            return string.Join("|", ((int)i.Hive).ToString(), i.RunPath, Convert.ToBase64String(Encoding.UTF8.GetBytes(i.Name)), Convert.ToBase64String(Encoding.UTF8.GetBytes(i.Command ?? "")));
        }

        static string UndoStartupRun(string data)
        {
            var p = data.Split('|');
            if (p.Length < 4) return "Bad history entry.";
            string name = Encoding.UTF8.GetString(Convert.FromBase64String(p[2])), cmd = Encoding.UTF8.GetString(Convert.FromBase64String(p[3]));
            using (var b = RegistryKey.OpenBaseKey((RegistryHive)int.Parse(p[0]), RegistryView.Registry64))
            using (var k = b.CreateSubKey(p[1]))
                k.SetValue(name, cmd, RegistryValueKind.String);
            StartWatch.PutBack(name);
            return null;
        }

        // A deleted scheduled task: its exported XML file|task path
        static string UndoStartupTask(string data)
        {
            int bar = data.LastIndexOf('|');
            if (bar < 0) return "Bad history entry.";
            string xml = data.Substring(0, bar), task = data.Substring(bar + 1);
            if (!File.Exists(xml)) return L.F("The task backup is gone: {0}", xml);
            var r = Util.Run(Util.Sys("schtasks.exe"), "/Create /TN \"" + task + "\" /XML \"" + xml + "\" /F", 30000);
            if (r.Code == 0) StartWatch.PutBack(task);
            return r.Code == 0 ? null : (r.Err + r.Out).Trim();
        }

        internal static Func<string, string, ProcResult> Export = (key, file) => Util.Run(Util.Sys("reg.exe"), "export \"" + key + "\" \"" + file + "\" /y", 60000);

        // Copies a registry key into a .reg file before it's deleted. False: there's no copy, so leave the key alone.
        // When another reg.exe runs at the same moment, it now and then says "Unable to write to the file", or even
        // reports success and leaves a file without the key in it. A moment later it works.
        internal static bool Backup(string key, string file)
        {
            string why = "";
            for (int i = 1; i <= 5; i++)
            {
                var r = Export(key, file); if (r.Code == 0 && Holds(file, key)) return true;
                why = r.Code == 0 ? "the copy is missing or empty" : (r.Err + r.Out).Trim(); System.Threading.Thread.Sleep(100 * i);
            }
            Util.Log("No backup of " + key + ": " + why); return false;
        }

        // Is it the copy of this key? Its first [line] names it, with the long name of the hive.
        internal static bool Holds(string file, string key)
        {
            try
            {
                string full = key.StartsWith("HKCU\\", StringComparison.OrdinalIgnoreCase) ? "HKEY_CURRENT_USER" + key.Substring(4) : key.StartsWith("HKLM\\", StringComparison.OrdinalIgnoreCase) ? "HKEY_LOCAL_MACHINE" + key.Substring(4) : key;
                string first = File.ReadLines(file).FirstOrDefault(l => l.StartsWith("[", StringComparison.Ordinal)); return first != null && first.Equals("[" + full + "]", StringComparison.OrdinalIgnoreCase);
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        public static string NewBackupFolder()
        {
            lock (gate)
            {
                string name = Path.Combine(BackupDir, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")), d = name;
                for (int i = 2; Directory.Exists(d); i++) d = name + "-" + i;   // never in with another change's copies
                Directory.CreateDirectory(d);
                return d;
            }
        }
    }
}
