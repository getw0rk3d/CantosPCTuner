using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // "Move a game to the faster drive": which drive each game is on, how fast that one is, and where it would load faster. The move
    // itself is "Move a folder" (Mover.cs): it copies, checks, and leaves a link, so that the launcher still finds the game.
    class GamePlace
    {
        public Game Game; public string Root = "", Kind = "", Why; public BackupDrive To; public bool Faster, Idle, Moved;   // Why: it can't be moved, and why not. Faster: it loads faster over there. Idle: not played for long, and it takes room on the fast drive
        internal string Drive { get { return Root.Length == 0 ? "" : Root.TrimEnd('\\') + (Kind.Length > 0 ? " · " + L.T(Kind) : ""); } }
    }

    static class GameMove
    {
        internal static Func<List<Game>> List = () => Games.All(); internal static Func<string, string> KindOf = root => DriveHeat.KindOf(root), Refuse = Mover.Refuse;
        internal static int Rank(string kind) { return kind == "NVMe SSD" ? 3 : kind == "SSD" ? 2 : kind == "Hard disk" ? 1 : 0; }
        const long Spare = 15L << 30;   // what stays free on the new drive: Windows and updates need it

        internal static List<GamePlace> Look(List<Game> games, List<BackupDrive> drives)
        {
            var kinds = drives.ToDictionary(d => d.Root, d => d.Kind ?? "", StringComparer.OrdinalIgnoreCase); var moved = Mover.Load().Where(m => m.State == "moved").ToList(); var l = new List<GamePlace>();
            foreach (var g in games)
            {
                var p = new GamePlace { Game = g }; l.Add(p); if (string.IsNullOrEmpty(g.Folder) || !Directory.Exists(g.Folder)) { p.Why = L.T("Its folder isn't known."); continue; } string at = g.Folder.TrimEnd('\\');
                var m = moved.FirstOrDefault(x => x.From.TrimEnd('\\').Equals(at, StringComparison.OrdinalIgnoreCase)); if (m != null) { p.Moved = true; at = m.To; } p.Root = (Path.GetPathRoot(at) ?? "").ToUpperInvariant(); string k; p.Kind = kinds.TryGetValue(p.Root, out k) ? k : KindOf(p.Root) ?? "";
                if (m != null) continue; p.Why = Refuse(at); if (p.Why != null) continue; var room = drives.Where(d => !d.Root.Equals(p.Root, StringComparison.OrdinalIgnoreCase) && d.Free - Math.Max(0, g.Bytes) > Spare).ToList(); int now = Rank(p.Kind);
                var up = room.Where(d => now > 0 && Rank(d.Kind) > now).OrderByDescending(d => Rank(d.Kind)).ThenByDescending(d => d.Free).FirstOrDefault(); if (up != null && now == 1) { p.To = up; p.Faster = true; continue; }
                var own = drives.FirstOrDefault(d => d.Root.Equals(p.Root, StringComparison.OrdinalIgnoreCase)); bool full = own != null && own.Total > 0 && own.Free < own.Total / 5, old = g.Played.HasValue && g.Played.Value < DateTime.Now.AddMonths(-6);
                p.To = room.OrderByDescending(d => d.Free).FirstOrDefault(); p.Idle = old && full && p.To != null;
            }
            return l;
        }

        // What to do with it, in words.
        internal static Finding Say(GamePlace p)
        {
            Func<Sev, string, Finding> f = (s, t) => new Finding(s, "Gaming", p.Game.Name, t, null); if (p.Moved) return f(Sev.Good, L.T("You moved it there. “Move” shows how to bring it back.")); if (p.Why != null) return f(Sev.Info, p.Why);
            if (p.Faster) return f(Sev.Warn, L.F("It loads faster from {0} ({1}), and there's room for it.", p.To.Root.TrimEnd('\\'), L.T(p.To.Kind))); if (p.Idle) return f(Sev.Info, L.F("Not played for months. On {0} it would leave room here for others.", p.To.Root.TrimEnd('\\')));
            if (Rank(p.Kind) == 1) return f(Sev.Info, L.T("It's on a hard disk, where games load slowly. No faster drive in this PC has room for it.")); return f(Sev.Good, Rank(p.Kind) >= 2 ? L.T("It's on a fast drive. Nothing to do.") : L.T("This drive doesn't say how fast it is."));
        }
    }

    class GameMoveDialog : ListDialog
    {
        readonly Button go, folder; internal List<GamePlace> Places = new List<GamePlace>(); internal List<BackupDrive> Drives = new List<BackupDrive>(); internal static Action<IWin32Window, string, string> Mover_ = (o, from, to) => MoveDialog.Open(o, from, to);
        public static void Open(IWin32Window owner) { using (var d = new GameMoveDialog()) d.ShowDialog(owner); }

        internal GameMoveDialog() : base("Move a game to another drive", 960, 600, "Games load much faster from an SSD than from a hard disk. This shows where each one is, and which ones would gain from a move. They keep working afterwards: a link stays in the old place, so the launcher still finds them.",
            "Close the game and its launcher before you move it. Steam can do it too: Settings → Storage. The Xbox app moves its own games.")
        {
            Ui.Col(grid, "Game", 28); Ui.Col(grid, "Launcher", 11); var size = Ui.Col(grid, "Size", 10); size.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight; Ui.Col(grid, "Where it is", 17); Ui.Col(grid, "What helps", 46); Ui.Wrap(grid, 0, 3, 4); Ui.Empty(grid, "No games were found on this PC.");
            go = Ui.Btn("Move…", async (s, e) => { var p = Picked<GamePlace>(); if (p == null) return; Mover_(this, p.Moved ? null : p.Game.Folder, p.To == null ? null : p.To.Root); await Fill(); }, true); folder = Ui.Btn("Open folder", (s, e) => { var p = Picked<GamePlace>(); if (p != null && Directory.Exists(p.Game.Folder ?? "")) Util.ShowInExplorer(p.Game.Folder); });
            foot.Controls.Add(go); foot.Controls.Add(folder); grid.SelectionChanged += (s, e) => Buttons(); Buttons(); Shown += async (s, e) => await Fill();
        }
        void Buttons() { var p = Picked<GamePlace>(); go.Enabled = p != null && (p.Moved || p.Why == null && p.To != null); folder.Enabled = p != null && p.Root.Length > 0; }

        internal async Task Fill()
        {
            Tell(Sev.Info, L.T("Looking for games…")); bar.Style = ProgressBarStyle.Marquee; bar.Visible = true; await Task.Run(() => { try { Drives = Mover.Drives(); Places = GameMove.Look(GameMove.List(), Drives); } catch (Exception ex) { Util.Log("Move a game: " + ex.Message); } }); if (closing || IsDisposed) return; bar.Visible = false; grid.Rows.Clear();
            foreach (var p in Places.OrderByDescending(p => p.Faster).ThenByDescending(p => p.Idle).ThenByDescending(p => p.Game.Bytes)) { var say = GameMove.Say(p); int i = grid.Rows.Add(p.Game.Name, p.Game.Launcher, new Sz(p.Game.Bytes), p.Drive, say.Detail); grid.Rows[i].Tag = p; if (say.Sev == Sev.Warn) grid.Rows[i].Cells[4].Style.ForeColor = Theme.Warn; }
            int n = Places.Count(p => p.Faster); if (Places.Count == 0) Tell(Sev.Info, ""); else if (Drives.Count < 2) Tell(Sev.Info, L.T("This PC has only one built-in drive, so there's nowhere to move a game to.")); else if (n > 0) Tell(Sev.Warn, L.F(n == 1 ? "{0} game would load faster from another drive." : "{0} games would load faster from another drive.", n)); else Tell(Sev.Good, L.T("No game would load faster from another drive.")); Buttons();
        }
    }
}
