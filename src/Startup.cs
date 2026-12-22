using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace PCTuner
{
    class StartupItem
    {
        public string Name, Command, Where, Kind, Publisher;
        public RegistryHive Hive;
        public string RunPath, ApprovedSub, ApprovedName, FilePath, TaskPath;
        public bool Enabled;
    }

    // Start-up apps, switched on and off the same way Task Manager does it (so it can always be undone).
    static class StartupMgr
    {
        const string Approved = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

        public static List<StartupItem> List()
        {
            var list = new List<StartupItem>();
            ReadRun(list, RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "Run", "Your account");
            ReadRun(list, RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "Run", "All users");
            ReadRun(list, RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "Run32", "All users (32-bit)");
            ReadFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.Startup), RegistryHive.CurrentUser, "Your Startup folder");
            ReadFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), RegistryHive.LocalMachine, "All users' Startup folder");
            ReadTasks(list);
            foreach (var i in list)
            {
                string exe = Util.ExeFromCommand(i.Command);
                i.Publisher = Util.Company(exe);
            }
            return list;
        }

        static bool IsEnabled(RegistryHive hive, string sub, string name)
        {
            var b = Util.RegVal(hive, RegistryView.Registry64, Approved + sub, name) as byte[];
            if (b == null || b.Length == 0) return true;
            return (b[0] & 1) == 0;
        }

        static void ReadRun(List<StartupItem> list, RegistryHive hive, string path, string approvedSub, string where)
        {
            try
            {
                using (var b = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (var k = b.OpenSubKey(path))
                {
                    if (k == null) return;
                    foreach (var v in k.GetValueNames())
                    {
                        if (string.IsNullOrEmpty(v)) continue;
                        list.Add(new StartupItem
                        {
                            Name = v, Command = Util.RegStr(k, v) ?? "", Where = L.F("{0} (registry)", L.T(where)), Kind = "Run",
                            Hive = hive, RunPath = path, ApprovedSub = approvedSub, ApprovedName = v,
                            Enabled = IsEnabled(hive, approvedSub, v)
                        });
                    }
                }
            }
            catch { }
        }

        static void ReadFolder(List<StartupItem> list, string dir, RegistryHive hive, string where)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            foreach (var f in Directory.GetFiles(dir))
            {
                string fn = Path.GetFileName(f);
                if (fn.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                string cmd = f;
                if (f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    string t = LinkTarget(f);
                    if (!string.IsNullOrEmpty(t)) cmd = t;
                }
                list.Add(new StartupItem
                {
                    Name = Path.GetFileNameWithoutExtension(f), Command = cmd, Where = where, Kind = "Folder",
                    Hive = hive, ApprovedSub = "StartupFolder", ApprovedName = fn, FilePath = f,
                    Enabled = IsEnabled(hive, "StartupFolder", fn)
                });
            }
        }

        static string LinkTarget(string lnk)
        {
            string target = null;
            try
            {
                Util.Sta(() =>
                {
                    Type t = Type.GetTypeFromProgID("WScript.Shell");
                    object sh = Activator.CreateInstance(t);
                    object sc = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
                    var tt = sc.GetType();
                    string path = tt.InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, sc, null) as string;
                    string args = tt.InvokeMember("Arguments", System.Reflection.BindingFlags.GetProperty, null, sc, null) as string;
                    target = string.IsNullOrEmpty(path) ? null : "\"" + path + "\"" + (string.IsNullOrEmpty(args) ? "" : " " + args);
                });
            }
            catch { }
            return target;
        }

        static void ReadTasks(List<StartupItem> list)
        {
            const string script =
                "Get-ScheduledTask | Where-Object { $_.TaskPath -notlike '\\Microsoft\\*' } | ForEach-Object { " +
                "$t = $_; $hit = @($t.Triggers | Where-Object { $_ -ne $null -and ($_.CimClass.CimClassName -eq 'MSFT_TaskLogonTrigger' -or $_.CimClass.CimClassName -eq 'MSFT_TaskBootTrigger') }); " +
                "if ($hit.Count -gt 0) { $a = (@($t.Actions) | ForEach-Object { ([string]$_.Execute + ' ' + [string]$_.Arguments).Trim() }) -join ' ; '; " +
                "\"{0}`t{1}`t{2}`t{3}\" -f $t.TaskPath, $t.TaskName, $t.State, ($a -replace \"`t\",' ') } }";
            var r = Util.PS(script, 90000);
            foreach (var line in r.Out.Split('\n'))
            {
                var f = line.TrimEnd('\r').Split('\t');
                if (f.Length < 4) continue;
                var later = Later.Parse(f[1]);   // one of ours: shown as the app it starts, a little after sign-in
                list.Add(new StartupItem
                {
                    Name = later != null ? L.F("{0} ({1} after sign-in)", later.Item1, Later.Words(later.Item2)) : f[1], Command = f[3],
                    Where = later != null ? "Started later (Cantos PC Tuner)" : "Scheduled task (at sign-in)", Kind = "Task",
                    TaskPath = f[0] + f[1], Enabled = !f[2].Equals("Disabled", StringComparison.OrdinalIgnoreCase)
                });
            }
        }

        public static string SetEnabled(StartupItem i, bool on, bool record = true)
        {
            bool was = i.Enabled;
            if (i.Kind == "Task")
            {
                var r = Util.Run(Util.Sys("schtasks.exe"), "/Change /TN \"" + i.TaskPath + "\" " + (on ? "/ENABLE" : "/DISABLE"), 30000);
                if (r.Code != 0) return (r.Err + r.Out).Trim();
            }
            else
            {
                var data = new byte[12];
                data[0] = on ? (byte)2 : (byte)3;
                if (!on) Array.Copy(BitConverter.GetBytes(DateTime.Now.ToFileTimeUtc()), 0, data, 4, 8);
                using (var b = RegistryKey.OpenBaseKey(i.Hive, RegistryView.Registry64))
                using (var k = b.CreateSubKey(Approved + i.ApprovedSub))
                    k.SetValue(i.ApprovedName, data, RegistryValueKind.Binary);
            }
            i.Enabled = on;
            StartWatch.Changed(i);
            if (record) History.Add("Start-up", L.F(on ? "Turned on {0}" : "Turned off {0}", i.Name), i.Where, "startup", History.StartupData(i, was));
            else Util.Log((on ? "Enabled" : "Disabled") + " start-up item " + i.Name + " (" + i.Where + ")");
            return null;
        }

        public static string Delete(StartupItem i)
        {
            if (i.Kind == "Task")
            {
                // Keep a copy of the task so the delete can be undone.
                string xml = Path.Combine(History.NewBackupFolder(), "task.xml");
                int cut = i.TaskPath.LastIndexOf('\\');
                string folder = cut >= 0 ? i.TaskPath.Substring(0, cut + 1) : "\\", name = cut >= 0 ? i.TaskPath.Substring(cut + 1) : i.TaskPath;
                Util.PS("Export-ScheduledTask -TaskPath '" + folder.Replace("'", "''") + "' -TaskName '" + name.Replace("'", "''") + "' | Out-File -Encoding Unicode -LiteralPath '" + xml.Replace("'", "''") + "'", 60000);
                var r = Util.Run(Util.Sys("schtasks.exe"), "/Delete /TN \"" + i.TaskPath + "\" /F", 30000);
                if (r.Code != 0) return (r.Err + r.Out).Trim();
                StartWatch.Deleted(i);
                History.Add("Start-up", L.F("Deleted start-up task {0}", i.Name), i.Command, File.Exists(xml) ? "startup-task" : "", xml + "|" + i.TaskPath);
                return null;
            }
            if (i.Kind == "Folder")
            {
                if (!Fs.ToRecycleBin(i.FilePath)) return "Could not move the shortcut to the Recycle Bin.";
                StartWatch.Deleted(i);
                History.Add("Start-up", L.F("Deleted start-up shortcut {0}", i.Name), i.FilePath, "recycle", "", "It's in the Recycle Bin: restore it from there.");
                return null;
            }
            using (var b = RegistryKey.OpenBaseKey(i.Hive, RegistryView.Registry64))
            using (var k = b.OpenSubKey(i.RunPath, true))
                if (k != null) k.DeleteValue(i.Name, false);
            StartWatch.Deleted(i);
            History.Add("Start-up", L.F("Deleted start-up entry {0}", i.Name), i.Command, "startup-run", History.RunData(i));
            return null;
        }
    }
}
