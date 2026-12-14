using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PCTuner
{
    // Start-up apps → Start later: the app starts 30 seconds to 2 minutes after sign-in instead of with everything
    // else. A scheduled task of the user's own starts it (for an "All users" entry, at every user's sign-in), and the
    // entry itself is turned off the way Task Manager does it. History undoes both.
    static class Later
    {
        public const string Prefix = "Cantos PC Tuner - start later ";
        static readonly Regex Ours = new Regex(@"^Cantos PC Tuner - start later (\d+)s - (.+)$");

        public static string TaskName(string item, int secs)
        {
            string safe = Regex.Replace(item ?? "", @"[\\/:*?""<>|\t\r\n]", " ").Trim();
            if (safe.Length > 80) safe = safe.Substring(0, 80).Trim();
            return Prefix + secs + "s - " + (safe.Length > 0 ? safe : "app");
        }

        // One of ours: the app's name and the delay in seconds; else null.
        public static Tuple<string, int> Parse(string taskName)
        {
            var m = Ours.Match(taskName ?? "");
            int s;
            return m.Success && int.TryParse(m.Groups[1].Value, out s) ? Tuple.Create(m.Groups[2].Value, s) : null;
        }

        public static string Words(int secs)
        {
            return secs < 60 ? L.F("{0} seconds", secs) : secs == 60 ? L.T("1 minute") : L.F("{0} minutes", secs / 60);
        }

        static bool ForEveryone(StartupItem i) { return i.Hive == RegistryHive.LocalMachine; }

        // What the task runs: the registry entry's own command, or the Start-up folder's file itself (a shortcut keeps
        // its arguments that way).
        public static bool Command(StartupItem i, out string exe, out string args)
        {
            exe = args = null;
            if (i.Kind == "Run")
            {
                Util.SplitCommand(i.Command, out exe, out args);
                return !string.IsNullOrWhiteSpace(exe);
            }
            if (i.Kind == "Folder" && !string.IsNullOrEmpty(i.FilePath))
            {
                if (i.FilePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) { exe = i.FilePath; args = ""; }
                else { exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"); args = "\"" + i.FilePath + "\""; }
                return true;
            }
            return false;
        }

        public static string Xml(StartupItem i, int secs, string sid)
        {
            string exe, args;
            if (!Command(i, out exe, out args)) return null;
            string dir = "";
            try { string full = Environment.ExpandEnvironmentVariables(exe); if (Path.IsPathRooted(full)) dir = Path.GetDirectoryName(full); } catch { }
            Func<string, string> x = s => SecurityElement.Escape(s ?? "");
            bool all = ForEveryone(i);
            var b = new StringBuilder();
            b.Append("<?xml version=\"1.0\" encoding=\"UTF-16\"?>\n<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\n");
            b.Append("  <RegistrationInfo><Author>Cantos PC Tuner</Author><Description>").Append(x("Starts " + i.Name + " " + secs + " seconds after sign-in instead of at once. Made by Cantos PC Tuner; undo it in its History.")).Append("</Description></RegistrationInfo>\n");
            b.Append("  <Triggers><LogonTrigger><Enabled>true</Enabled>").Append(all ? "" : "<UserId>" + x(sid) + "</UserId>").Append("<Delay>PT").Append(secs).Append("S</Delay></LogonTrigger></Triggers>\n");
            b.Append("  <Principals><Principal id=\"Author\">").Append(all ? "<GroupId>S-1-5-32-545</GroupId>" : "<UserId>" + x(sid) + "</UserId><LogonType>InteractiveToken</LogonType>")
             .Append("<RunLevel>LeastPrivilege</RunLevel></Principal></Principals>\n");
            // No time limit (the default stops it after 3 days) and normal priority (the default runs it slowed down).
            b.Append("  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>")
             .Append("<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowHardTerminate>false</AllowHardTerminate><StartWhenAvailable>false</StartWhenAvailable>")
             .Append("<IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings><AllowStartOnDemand>true</AllowStartOnDemand>")
             .Append("<Enabled>true</Enabled><Hidden>false</Hidden><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>5</Priority></Settings>\n");
            b.Append("  <Actions Context=\"Author\"><Exec><Command>").Append(x(exe)).Append("</Command>")
             .Append(string.IsNullOrEmpty(args) ? "" : "<Arguments>" + x(args) + "</Arguments>")
             .Append(dir.Length > 0 ? "<WorkingDirectory>" + x(dir) + "</WorkingDirectory>" : "").Append("</Exec></Actions>\n</Task>\n");
            return b.ToString();
        }

        // Task Scheduler checks the task without registering it (TASK_VALIDATE_ONLY). Null when it's fine.
        public static string Validate(string name, string xml)
        {
            try
            {
                var t = Type.GetTypeFromProgID("Schedule.Service");
                object svc = Activator.CreateInstance(t);
                var m = Type.Missing;
                t.InvokeMember("Connect", BindingFlags.InvokeMethod, null, svc, new[] { m, m, m, m });
                object root = t.InvokeMember("GetFolder", BindingFlags.InvokeMethod, null, svc, new object[] { "\\" });
                root.GetType().InvokeMember("RegisterTask", BindingFlags.InvokeMethod, null, root, new object[] { name, xml, 1, m, m, 3, m });
                return null;
            }
            catch (TargetInvocationException ex) { return (ex.InnerException ?? ex).Message; }
            catch (Exception ex) { return ex.Message; }
        }

        public static string Check(StartupItem i)
        {
            if (Parse(i.Name) != null) return L.T("This one already starts later.");
            if (i.Kind == "Task") return L.T("Scheduled tasks can't be started later here: turn it off instead.");
            if (!i.Enabled) return L.T("It's turned off. Turn it on first.");
            string exe, args;
            if (!Command(i, out exe, out args)) return L.T("Couldn't read what it starts.");
            if (ForEveryone(i) && !Util.IsAdmin) return L.T("It starts for every user on this PC, so changing it needs administrator.");
            return null;
        }

        public static string Apply(StartupItem i, int secs)
        {
            string err = Check(i);
            if (err != null) return err;
            string sid = WindowsIdentity.GetCurrent().User.Value, name = TaskName(i.Name, secs), xml = Xml(i, secs, sid);
            string file = Path.Combine(Path.GetTempPath(), "CantosPCTuner-later-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                File.WriteAllText(file, xml, Encoding.Unicode);
                var r = Util.Run(Util.Sys("schtasks.exe"), "/Create /TN \"" + name + "\" /XML \"" + file + "\"", 30000);
                if (r.Code != 0)
                {
                    string why = (r.Err + " " + r.Out).Trim();
                    return Util.IsAdmin ? why : L.F("Windows didn't allow it without administrator: {0}", why);
                }
            }
            finally { try { File.Delete(file); } catch { } }
            string off = null;
            try { off = StartupMgr.SetEnabled(i, false, false); } catch (Exception ex) { off = ex.Message; }
            if (off != null)
            {
                Util.Run(Util.Sys("schtasks.exe"), "/Delete /TN \"" + name + "\" /F", 30000);   // nothing half done
                return off;
            }
            History.Add("Start-up", L.F("Set {0} to start {1} after sign-in", i.Name, Words(secs)), i.Where, "startup-later", "\\" + name + "|" + History.StartupData(i, true));
            return null;
        }

        // Undo: the task goes, the entry is turned back on.
        public static string Undo(string data)
        {
            int bar = (data ?? "").IndexOf('|');
            if (bar < 0) return "Bad history entry.";
            string task = data.Substring(0, bar);
            var q = Util.Run(Util.Sys("schtasks.exe"), "/Query /TN \"" + task + "\"", 30000);
            if (q.Code == 0)
            {
                var r = Util.Run(Util.Sys("schtasks.exe"), "/Delete /TN \"" + task + "\" /F", 30000);
                if (r.Code != 0) return (r.Err + r.Out).Trim();
            }
            return History.UndoStartupToggleData(data.Substring(bar + 1));
        }
    }
}
