using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // "DLSS and FSR in my games": which ways to more pictures a second each game brings along, read from the files in its folder.
    // Nothing is changed: swapping such files can get an online game's player banned.
    class TechFound
    {
        public Game Game; public bool There = true;            // There: its folder could be looked at
        public string Dlss, Fsr, Xess;                         // the version in words, "" when it's there without one; null: not found
        public bool DlssFrames, FsrFrames, XessFrames, DlssRays;
        public bool Any { get { return Dlss != null || Fsr != null || Xess != null; } }
    }

    // What the graphics card can use.
    class TechCard
    {
        public string Name; public bool Dlss, DlssFrames, Fsr4, Known;
        internal static TechCard Of(IEnumerable<string> cards)
        {
            string n = cards.OrderByDescending(c => Regex.IsMatch(c, @"\bRTX\b") ? 3 : ScreenCheck.Own(c) ? 2 : 1).FirstOrDefault(); var t = new TechCard { Name = ThisPc.Clean(n ?? ""), Known = !string.IsNullOrEmpty(n) };
            var m = Regex.Match(n ?? "", @"\bRTX\s*(?:PRO\s*)?(A?\d{4})", RegexOptions.IgnoreCase); t.Dlss = Regex.IsMatch(n ?? "", @"\bRTX\b", RegexOptions.IgnoreCase);
            int v; if (m.Success && int.TryParse(m.Groups[1].Value, out v)) t.DlssFrames = v >= 4050 && v < 9999; t.Fsr4 = Regex.IsMatch(n ?? "", @"\bRX\s*9\d{3}\b", RegexOptions.IgnoreCase); return t;
        }
    }

    static class GameTech
    {
        // The self-test puts a stand-in here.
        internal static Func<string, string> Version = path => { try { var v = FileVersionInfo.GetVersionInfo(path); return v.FileMajorPart + "." + v.FileMinorPart + "." + v.FileBuildPart; } catch (IOException) { return null; } };
        static readonly Regex Fsr = new Regex(@"^(amd_fidelityfx_(?!framegen)\w*|ffx_fsr\w*|fsr\d?\w*|ffx_backend\w*)\.dll$", RegexOptions.IgnoreCase), FsrFrames = new Regex(@"^(amd_fidelityfx_framegeneration\w*|ffx_frameinterpolation\w*|amd_fidelityfx_(dx12|vk))\.dll$", RegexOptions.IgnoreCase);

        internal static TechFound Look(Game g, CancellationToken ct)
        {
            var t = new TechFound { Game = g }; if (string.IsNullOrEmpty(g.Folder) || !Directory.Exists(g.Folder)) { t.There = false; return t; }
            Fs.Walk(g.Folder, (dir, name, size, when) =>
            {
                if (!name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) return; string n = name.ToLowerInvariant(), at = Path.Combine(dir, name);
                if (n == "nvngx_dlss.dll") t.Dlss = Newer(t.Dlss, DlssWord(Version(at))); else if (n == "nvngx_dlssg.dll") t.DlssFrames = true; else if (n == "nvngx_dlssd.dll") t.DlssRays = true;
                else if (n == "libxess_fg.dll") t.XessFrames = true; else if (n == "libxess.dll" || n == "libxess_dx11.dll") t.Xess = Newer(t.Xess, Short(Version(at)));
                else if (Fsr.IsMatch(n)) { t.Fsr = Newer(t.Fsr, FsrWord(n)); if (FsrFrames.IsMatch(n)) t.FsrFrames = true; } else if (FsrFrames.IsMatch(n)) { t.Fsr = Newer(t.Fsr, "3"); t.FsrFrames = true; }
            }, (dir, when) => true, ct);
            return t;
        }

        // A game can hold the same file twice, for two engines: the newer one counts.
        static string Newer(string a, string b) { if (a == null) return b ?? ""; if (string.IsNullOrEmpty(b)) return a; return Num(b) > Num(a) ? b : a; }
        static double Num(string s) { double d; var m = Regex.Match(s ?? "", @"\d+(\.\d+)?"); return m.Success && double.TryParse(m.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d) ? d : 0; }
        static string Short(string v) { var m = Regex.Match(v ?? "", @"^(\d+)\.(\d+)"); return m.Success && m.Value != "0.0" ? m.Value : ""; }

        // NVIDIA jumped from 3.8 to 310, which is what it calls DLSS 4.
        internal static string DlssWord(string v) { string s = Short(v); double n = Num(s); return n >= 310 ? "4" : s; }
        // AMD writes the version into the name.
        internal static string FsrWord(string n) { var m = Regex.Match(n, @"fsr(\d)"); return m.Success ? m.Groups[1].Value : n.StartsWith("amd_fidelityfx_upscaler") || n.StartsWith("amd_fidelityfx_loader") ? "4" : n.StartsWith("amd_fidelityfx_") ? "3.1" : ""; }

        internal static string Cell(string version, bool frames) { return version == null ? (frames ? L.T("more pictures") : "—") : (version.Length > 0 ? version : L.T("yes")) + (frames ? " + " + L.T("more pictures") : ""); }

        // What to choose in the game, for this card.
        internal static Finding Say(TechFound t, TechCard c)
        {
            Func<Sev, string, Finding> f = (s, text) => new Finding(s, "Gaming", t.Game.Name, text, null);
            if (!t.There) return f(Sev.Info, L.T("Its folder isn't known, so it couldn't be looked at."));
            if (t.Dlss != null && c.Dlss) return f(Sev.Good, L.T("Turn on DLSS in the game's graphics settings, with “Quality” first.") + (t.DlssFrames ? " " + L.T(c.DlssFrames ? "“Frame generation” works with your card too. It looks smoother, but use it only from about 60 pictures a second up." : "Its frame generation needs an RTX 40 or newer.") : "") + (t.DlssFrames && !c.DlssFrames && t.FsrFrames ? " " + L.T("The one from FSR works with your card.") : ""));
            if (t.Fsr != null) return f(Sev.Good, L.T("Turn on FSR in the game's graphics settings, with “Quality” first. It works with every card.") + (t.FsrFrames ? " " + L.T("It can also add pictures in between (frame generation): only from about 60 a second up.") : ""));
            if (t.Xess != null) return f(Sev.Good, L.T("Turn on XeSS in the game's graphics settings, with “Quality” first. It works with cards from NVIDIA and AMD too."));
            if (t.Dlss != null) return f(Sev.Warn, L.T("It only brings DLSS, and your card can't use that. A lower resolution in the game helps instead."));
            return f(Sev.Info, L.T("Nothing found in its folder. Some games have FSR built in without a file of its own: look for “Upscaling” or “Super resolution” in its graphics settings."));
        }

        internal static Func<List<Game>> List = () => Games.All();
        internal static Func<List<string>> Cards = () => Util.Wmi("SELECT Name FROM Win32_VideoController").Select(o => Util.Prop(o, "Name") ?? "").Where(n => n.Length > 0).ToList();
    }

    class GameTechDialog : ListDialog
    {
        readonly CancellationTokenSource stop = new CancellationTokenSource(); readonly Button play, folder; internal readonly List<TechFound> Found = new List<TechFound>(); internal TechCard Card;
        public static void Open(IWin32Window owner) { using (var d = new GameTechDialog()) d.ShowDialog(owner); }

        internal GameTechDialog() : base("DLSS and FSR in my games", 1000, 620, "DLSS (NVIDIA), FSR (AMD) and XeSS (Intel) draw a smaller picture and make it sharp again. That gives many more pictures a second for a loss you hardly see. This list shows which of your games have them.",
            "It's read from the files in each game's folder, and nothing is changed. Don't swap those files for newer ones in online games: their cheat protection can ban you for it.")
        {
            Ui.Col(grid, "Game", 26); Ui.Tip(Ui.Col(grid, "DLSS", 13), "The number is the version in the game's folder."); Ui.Col(grid, "FSR", 13); Ui.Col(grid, "XeSS", 11); Ui.Col(grid, "What to do with your card", 52); Ui.Wrap(grid, 0, 1, 2, 3, 4); Ui.Empty(grid, "No games were found on this PC.");
            play = Ui.Btn("Play", (s, e) => { var t = Picked<TechFound>(); if (t != null && t.Game.PlayUrl != null) Util.Open(t.Game.PlayUrl); }); folder = Ui.Btn("Open folder", (s, e) => { var t = Picked<TechFound>(); if (t != null && Directory.Exists(t.Game.Folder ?? "")) Util.ShowInExplorer(t.Game.Folder); });
            foot.Controls.Add(play); foot.Controls.Add(folder); grid.SelectionChanged += (s, e) => Buttons(); Buttons();
            Shown += async (s, e) => await Fill(); FormClosed += (s, e) => stop.Cancel();
        }
        void Buttons() { var t = Picked<TechFound>(); play.Enabled = t != null && t.Game.PlayUrl != null; folder.Enabled = t != null && t.There; }

        internal async Task Fill()
        {
            Tell(Sev.Info, L.T("Looking for games…")); bar.Visible = true; List<Game> games = null; await Task.Run(() => { try { games = GameTech.List(); Card = TechCard.Of(GameTech.Cards()); } catch (Exception ex) { Util.Log("DLSS and FSR: " + ex.Message); } }); if (closing || IsDisposed) return; games = games ?? new List<Game>(); Card = Card ?? new TechCard();
            bar.Maximum = Math.Max(1, games.Count); int n = 0;
            foreach (var g in games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                Tell(Sev.Info, L.F("Looking at {0}…", g.Name)); var game = g; TechFound t = null; await Task.Run(() => { try { t = GameTech.Look(game, stop.Token); } catch (Exception ex) { Util.Log("DLSS and FSR, " + game.Name + ": " + ex.Message); } }); if (closing || IsDisposed) return;
                t = t ?? new TechFound { Game = game, There = false }; Found.Add(t); var say = GameTech.Say(t, Card); int i = grid.Rows.Add(g.Name, GameTech.Cell(t.Dlss, t.DlssFrames), GameTech.Cell(t.Fsr, t.FsrFrames), GameTech.Cell(t.Xess, t.XessFrames), say.Detail); var r = grid.Rows[i]; r.Tag = t;
                if (t.Dlss != null && !Card.Dlss) r.Cells[1].Style.ForeColor = Theme.Muted; if (say.Sev == Sev.Warn) r.Cells[4].Style.ForeColor = Theme.Warn; bar.Value = Math.Min(bar.Maximum, ++n);
            }
            bar.Visible = false; int have = Found.Count(t => t.Any && (Card.Dlss || t.Fsr != null || t.Xess != null)); string with = Card.Known ? Card.Name : L.T("your graphics card");
            if (Found.Count == 0) Tell(Sev.Info, ""); else Tell(have > 0 ? Sev.Good : Sev.Info, L.F("{0} of {1} games have one that works with {2}.", have, Found.Count, with)); Buttons();
        }
    }
}
