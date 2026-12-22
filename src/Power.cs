using System.Windows.Forms;

namespace PCTuner
{
    // The only place that can turn this PC off, restart it or put it to sleep. Locked from the start: Program.Main unlocks it
    // right before the normal window opens, and nothing else does. So a self-test, a picture run or any other test build can't
    // do it, whatever it calls or forgets to replace. Tests never call Do; they look at Args.
    static class Power
    {
        public static bool Armed { get; private set; }
        public static void Arm() { Armed = true; }

        // Never by force: a program with unsaved work can still hold Windows up.
        internal static string Args(string what) { return what == "restart" ? "/r /t 0" : what == "off" ? "/s /t 0" : null; }

        // Returns what went wrong, or null.
        public static string Do(string what) { return Do(what, Args(what)); }

        public static string Do(string what, string args)
        {
            if (!Armed) { Util.Log("Power: locked, nothing done (" + what + ")"); return "locked"; }
            if (what == "sleep") return Application.SetSuspendState(PowerState.Suspend, false, false) ? null : L.T("Windows didn't go to sleep.");
            if (args == null) return "?";
            var r = Util.Run(Util.Sys("shutdown.exe"), args, 15000);
            return r.Code == 0 ? null : (r.Out + r.Err).Trim();
        }
    }
}
