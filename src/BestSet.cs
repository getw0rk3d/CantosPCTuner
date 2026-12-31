using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PCTuner
{
    enum Way { NotYet, Right, Up, Down, Chip, Hot, Card, Memory, Crashed }

    // What a recording says about a game's settings. Room: how much more (over 1) or less work the graphics card should get.
    class BestLook
    {
        public Way Way; public double Room = 1, Fps = -1, Slow = -1, Hard = -1, Temp = -1; public int Target, Cap; public bool End, Early, Ready;   // Ready: not measured, but what suits the goal is known and can be set. End: it should go lower, but there's nothing lower left. Early: only the first minutes in a new mode were recorded

        public string Title { get { return Way == Way.NotYet ? L.T(Ready ? "Set it, then play" : "Not measured yet") : Way == Way.Right ? L.T("This is the right amount for your PC") : Way == Way.Up ? L.T("Your PC can do more") : Way == Way.Down ? L.T("A bit too much for this PC") : Way == Way.Chip ? L.T("The processor sets the pace here") : Way == Way.Hot ? L.F("The graphics card got hot: {0} °C", Math.Round(Temp)) : Way == Way.Card ? L.T("The graphics card's memory is full") : Way == Way.Memory ? L.T("The memory was nearly full") : L.T("It crashed with these settings"); } }
        public Sev Sev { get { return Way == Way.Right || Way == Way.Up ? Sev.Good : Way == Way.NotYet || Way == Way.Chip ? Sev.Info : Sev.Warn; } }
        public string Say()
        {
            if (Ready) return L.T("The settings with an arrow suit what you picked. Press “Set it for me”, then play: the next match shows whether they're right."); if (Early) return L.T("The first ten minutes in the new mode don't count: the game can stutter while it gets everything ready. Play one more match."); if (Way == Way.NotYet) return L.T("Press “Measure while I play” and play for five to ten minutes. A real match counts, the menu doesn't. Then come back here.");
            string facts = Fps < 0 ? "" : L.F("{0} pictures a second in the game, {1} is the goal. The graphics card gives {2}% of what it can and got {3} °C warm.", Math.Round(Fps), Target, Math.Round(Hard), Temp < 0 ? "?" : Math.Round(Temp).ToString("0")) + " ";
            return facts + (End ? L.T("It's already as low as it goes. Pick “A balance of both” or “As beautiful as possible” for a lower goal, or look at “What can I upgrade?”.") : Way == Way.Right ? L.T("Leave it like this.") : Way == Way.Up ? Fps > Target * 1.15 ? L.F("There's room for a nicer picture. It then gets slower, but stays at about {0} or more.", Target) : L.T("There's room for a nicer picture without getting slower.") : Way == Way.Down ? L.T("A step lower makes it smooth.") : Way == Way.Chip ? L.T("A lower picture quality wouldn't make it faster. Fewer things in the distance and smaller crowds do.") : Way == Way.Hot ? L.T("A lower limit and one step less cool it down. Clean the dust from its fans too, and look whether the case lets air in and out.") : Way == Way.Card ? L.T("That makes a game stutter. One step less for the textures fixes it, and you hardly see it.") : Way == Way.Memory ? L.T("That isn't the game's settings: close the browser before you play, or add memory.") : L.T("Go back to the old settings, and look at “Crashes and freezes” if it goes on."));
        }
    }

    // One setting that should change.
    class BestChange { public string Key, Name, Why, From, To, Old, New; }

    // "Best settings for a game": as much as this PC can do, and not more. It learns from recordings: play, look, one step, play again.
    static class BestSet
    {
        internal static readonly string[] Wishes = { "As smooth as possible", "A balance of both", "As beautiful as possible" };
        internal static int Target(int hz, int wish) { return Math.Min(hz, wish == 0 ? hz : wish == 1 ? Math.Max(60, (int)Math.Round(hz * 0.6)) : 60); }

        // ---- What a recording says ----

        // cap: the limit in the game's own settings; -1: it has none; 0: not known. skip: seconds of the match at its start that don't count.
        internal static int Top(int cap, int hz) { return cap == 0 ? 0 : cap < 0 ? hz : Math.Min(cap, hz); }
        // The newest recording since the settings were changed here. skip: how much of it doesn't count.
        internal static PlaySession Newest(List<PlaySession> all, Note n, Func<string, bool> same, int cap, int hz, out int skip)
        {
            var l = all.Where(s => s.Clean && s.Start > n.Set && same(s.Game)).OrderByDescending(s => s.Start).ToList(); skip = n.First && l.Count > 0 ? Math.Max(0, Settle - l.Skip(1).Sum(s => s.Within(Top(cap, hz)).Count)) : 0; return l.FirstOrDefault();
        }
        internal const int Settle = 600;   // a new mode: so long the game may still be getting its shaders ready
        internal static BestLook Look(PlaySession s, int hz, int wish, bool crashed, int cap = 0, int skip = 0)
        {
            var b = new BestLook { Target = Target(hz < 30 ? 60 : hz, wish) }; if (crashed) b.Way = Way.Crashed; if (s == null || !s.Clean) return b; int top = Top(cap, hz); bool menu = s.Below(top); var t = s.Within(top); if (t.Count < 60 && menu && s.Inside.Count >= 600) { menu = false; t = s.Inside; } if (t.Count < 60) return b;   // so long: something else limits it, not the menu
            if (skip > 0) { if (t.Count < skip + 60) { b.Early = true; return b; } t = t.Skip(skip).ToList(); }
           
            var fps = t.Select(x => x.Fps.Value).OrderBy(x => x).ToList(); b.Fps = fps.Average(); b.Slow = fps[fps.Count / 10]; b.Temp = s.Temp; var hard = t.Select(x => x.Hard ?? x.Gpu).Where(x => x.HasValue).Select(x => x.Value).OrderBy(x => x).ToList(); if (hard.Count < 30) return b; b.Hard = Math.Min(100, hard[hard.Count * 3 / 4]);   // the moments with much to do count, not the quiet ones
            var lim = s.Limits(); if (!menu && lim.Count > 0 && lim[lim.Count - 1].Fps < b.Target) b.Cap = b.Target = lim[lim.Count - 1].Fps; if (crashed) return b;
            if (b.Temp >= LiveDialog.HotGpu) { b.Way = Way.Hot; b.Room = 0.82; return b; } if (s.Card >= 96) { b.Way = Way.Card; b.Room = 0.95; return b; } if (s.Mem >= 95) { b.Way = Way.Memory; return b; }
            if (b.Fps >= b.Target * 0.93 && b.Slow >= b.Target * 0.8) { b.Room = 88 / Math.Max(10, b.Hard) * Math.Max(1, b.Slow / b.Target); b.Way = b.Room >= 1.12 && b.Temp < LiveDialog.HotGpu - 4 ? Way.Up : Way.Right; if (b.Way == Way.Right) b.Room = 1; }
            else if (b.Hard >= 82) { b.Way = Way.Down; b.Room = Math.Max(0.5, Math.Min(0.94, Math.Min(b.Fps / b.Target, b.Slow / (b.Target * 0.85)) * 92 / b.Hard)); }
            else b.Way = Way.Chip; return b;
        }

        // Whether the game crashed, or the graphics card's driver started again, while it was played or shortly after. folder: where the game is.
        internal static Func<PlaySession, string, bool> Crashed = (s, folder) =>
        {
            DateTime end = s.Start + s.Time + TimeSpan.FromMinutes(3); int days = (int)Math.Ceiling((DateTime.Now - s.Start).TotalDays) + 1; if (days > 30) return false;
            return Crashes.Read(days).Any(c => c.When >= s.Start && c.When <= end && (c.Kind == "gpu" || c.Kind == "bluescreen" || c.Kind == "crash" && !string.IsNullOrEmpty(folder) && (c.Path ?? "").StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)));
        };

        // ---- The step to take ----

        // Values, Words: for a game with a form of its own (MoreGames.cs), what's in its file and what the menu calls it, from low to high. High: not above this one here. Soft: helps the processor too.
        internal class Knob { public string Key, Name, Why; public double[] Cost; public string[] Values, Words; public int High = -1; public bool Chip, Switch, Soft, Memory; public int Size { get { return Switch ? 1 : Cost.Length - 1; } } public int Max { get { return High >= 0 ? High : Size; } } }
        static Knob[] Of(GameFile f) { return f.Form == null ? knobs : f.Form.Knobs; }
        static Knob Any(string key) { return knobs.Concat(GameForm.All.SelectMany(g => g.Knobs)).FirstOrDefault(k => k.Key == key); }
        static int Memory(int gb) { return gb >= 11 ? 3 : gb >= 8 ? 2 : gb >= 6 ? 1 : 0; }
        static int At(string key, string v) { var k = Any(key); int i = k == null || k.Values == null ? -1 : Array.IndexOf(k.Values, v); double d; return i >= 0 ? i : v == "True" ? 1 : v == "False" ? 0 : double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? (int)d : 0; }
        // In the order in which they're worth it. Cost: about how much of a picture's time each step takes. Only rough, but the next recording shows what it really cost.
        static readonly Knob[] knobs =
        {
            K("Texture", "Textures", "They need memory on the graphics card, not speed.", 0, 0, 0, 0), K("ViewDistance", "View distance", "Work for the processor: how far away things are still drawn.", 0, .02, .04, .06, true), S("bUseNanite", "Nanite", "Much finer shapes: every stone and every roof tile.", .1), K("AntiAliasing", "Smooth edges", "Takes the stairs off slanted lines.", 0, .01, .03, .05), K("Effects", "Effects", "Explosions, smoke and water.", 0, .02, .05, .08),
            K("Reflection", "Reflections", "The next ones to lower when it isn't smooth.", 0, .04, .08, .14), K("Shading", "Materials", "How skin, metal and cloth catch the light.", 0, .02, .04, .06), K("Foliage", "Grass and plants", "More of it, and farther away.", 0, .02, .04, .07), K("Population", "Crowds", "Work for the processor: how many people are around.", 0, .01, .02, .03, true), K("Sky", "Sky", "Clouds and the light of the day.", 0, .01, .02, .04), K("Landscape", "Ground", "How finely hills and paths are drawn.", 0, .01, .02, .03),
            K("Volumetrics", "Fog and rays of light", "Pretty, but it costs a lot.", 0, .03, .06, .1), K("Shadow", "Shadows", "They cost a lot and you hardly notice a step less.", 0, .04, .09, .15), K("PostProcess", "Glow and blur", "Mostly a matter of taste.", 0, .02, .05, .08), K("GlobalIllumination", "Lighting", "Light that bounces off walls. The most expensive one.", 0, .08, .18, .3), S("bRayTracing", "Ray tracing", "It costs a third to half of the pictures a second.", .35),
        };
        static Knob S(string key, string name, string why, double cost) { return new Knob { Key = key, Name = name, Why = why, Cost = new[] { 0, cost, cost, cost }, Switch = true }; }
        static Knob K(string key, string name, string why, double a, double b, double c, double d, bool chip = false) { return new Knob { Key = "sg." + key + "Quality", Name = name, Why = why, Cost = new[] { a, b, c, d }, Chip = chip, Memory = key == "Texture", Soft = key == "Foliage" || key == "Shadow" }; }
        internal static readonly int[] Caps = { 30, 60, 75, 90, 100, 120, 144, 165, 170, 175, 180, 200, 240, 280, 300, 360, 480, 500, 540 };
        internal static int CapFor(int hz) { return Caps.Where(c => c <= hz + 1).DefaultIfEmpty(60).Max(); }

        internal static double Cost(GameFile f, Dictionary<string, int> at, double res) { double sum = 0.45; foreach (var k in Of(f)) { int v; if (at.TryGetValue(k.Key, out v)) sum += k.Cost[v]; } double q = res / 100; return sum * (0.3 + 0.7 * q * q); }

        // A step the way the game's own menu calls it.
        static string Step(GameFile f, Knob k, int i)
        {
            if (k.Words != null) return L.T(k.Words[i]); if (k.Switch) return L.T(i > 0 ? "On" : "Off"); if (!f.Fort) return GameTune.Step(i); if (k.Key == "sg.GlobalIlluminationQuality") return L.T(new[] { "Off", "Ambient occlusion", "Lumen High", "Lumen Epic" }[i]); if (k.Key == "sg.ReflectionQuality") return L.T(new[] { "Off", "Screen space", "Lumen High", "Lumen Epic" }[i]); return i == 3 ? L.T("Epic") : GameTune.Step(i);
        }
        static BestChange Change(GameFile f, Knob k, int to) { return new BestChange { Key = k.Key, Name = k.Name, Why = k.Why, From = Step(f, k, f.Level[k.Key]), To = Step(f, k, to), Old = f.Raw[k.Key], New = k.Values != null ? k.Values[to] : k.Switch ? (to > 0 ? "True" : "False") : GameFile.Like(f.Raw[k.Key], to) }; }

        // Fortnite can draw in two ways: "Performance" leaves out shadows, light and reflections, and DirectX 12 has it all. The step to start
        // with there, for this graphics card and screen; 0: better not. Epic asks for an RTX 3070 (145 in our list) for its highest step.
        internal static int Deep(GamePower w) { if (!w.CardKnown || w.CardI <= 0) return 0; double r = w.CardI / (145 * Math.Pow(Math.Max(0.5, w.Screen), 0.8)); return r >= 1.5 ? 3 : r >= 0.75 ? 2 : r >= 0.4 ? 1 : 0; }
        // The same for each goal. Smooth: its "Performance" mode. A balance: DirectX 12, one step below what the card can do.
        internal static int DeepFor(GamePower w, int wish) { return wish == 2 ? Deep(w) : wish == 1 ? Math.Max(0, Deep(w) - 1) : 0; }
        internal static string Mode(string v) { return v == "es31" ? L.T("Performance") : v == "sm5" ? "DirectX 11" : "DirectX 12"; }
        internal const string ModeKey = "PreferredFeatureLevel", ModeName = "Rendering mode"; const string LightWhy = "The fastest way to play: it leaves out shadows, light and reflections.", ModeWhy = "“Performance” leaves out shadows, light and reflections. DirectX 12 has everything the game can show.";
        static BestChange ModeTo(GameFile f, string v, string why) { return new BestChange { Key = ModeKey, Name = ModeName, Why = why, From = Mode(f.Raw[ModeKey]), To = Mode(v), Old = f.Raw[ModeKey], New = v }; }
        internal static bool Switches(List<BestChange> l) { return l.Any(c => c.Key == ModeKey); }

        // To DirectX 12, or to another step there: everything at once, at the step that suits the card. The next recordings do the rest.
        static List<BestChange> Everything(GameFile f, int deep, int gb, int hz, double chip)
        {
            var l = new List<BestChange>(); if (!f.Deep) l.Add(ModeTo(f, "sm6", ModeWhy)); if (f.CanRes) l.AddRange(Sharper(f, 100));
            foreach (var k in knobs.Where(k => f.Level.ContainsKey(k.Key) && !f.Sets(k.Key))) { int to = k.Key == "sg.TextureQuality" ? (gb >= 11 ? 3 : gb >= 8 ? 2 : gb >= 6 ? 1 : 0) : k.Key == "bRayTracing" ? 0 : k.Switch ? (deep >= 2 && gb >= 8 ? 1 : 0) : k.Chip ? (chip > 70 ? deep - 1 : f.Uses(k.Key) ? Math.Max(deep, f.Level[k.Key]) : deep) : deep; if (to != f.Level[k.Key]) l.Add(Change(f, k, to)); }
            if (f.Cap < 0 || f.Cap > hz + 5) l.AddRange(Limit(f, CapFor(hz))); return l;
        }
        // To "Performance". What that mode leaves out is set low as well, the way the game keeps it. strong: the card can do the whole picture there.
        static List<BestChange> Fastest(GameFile f, int gb, int hz, double chip, bool strong)
        {
            var l = new List<BestChange>(); if (!f.Light) l.Add(ModeTo(f, "es31", LightWhy)); if (f.CanRes && strong) l.AddRange(Sharper(f, 100));
            foreach (var k in knobs.Where(k => f.Level.ContainsKey(k.Key) && !f.Sets(k.Key))) { int now = f.Level[k.Key], to = k.Key == "sg.TextureQuality" ? (gb >= 11 ? 3 : gb >= 8 ? 2 : gb >= 6 ? 1 : 0) : k.Chip ? (chip > 70 ? Math.Min(1, now) : now) : 0; if (to != now) l.Add(Change(f, k, to)); }
            if (f.Cap < 0 || f.Cap > hz + 5) l.AddRange(Limit(f, CapFor(hz))); return l;
        }

        // How much more work the picture may be for one goal than for "A balance of both". The same on a screen where all goals are the same.
        internal static double Lean(int wish, int hz) { return Math.Pow((double)Target(hz < 30 ? 60 : hz, 1) / Target(hz < 30 ? 60 : hz, wish), 0.6); }

        // Another goal was picked, and there's no recording that says what to change: what suits it, right away. kept: what was right for it
        // before (see Keep). was: that's what it is. Empty: play first.
        internal static List<BestChange> Start(GameFile f, int wish, Note n, string kept, GamePower w, int hz, double chip, out bool was)
        {
            was = false; bool other = n.At != wish || Lost(f).Contains(ModeName); if (other && kept != null) { was = true; return Again(f, kept); } int deep = DeepFor(w, wish);
            if (f.Fort && f.Raw.ContainsKey(ModeKey)) { if (deep > 0 && (!f.Deep || other && n.At >= 0)) return Everything(f, deep, w.CardGb, hz, chip); if (deep == 0 && wish < 2 && other) { var l = Fastest(f, w.CardGb, hz, chip, Deep(w) > 0); if (l.Count > 0) return l; } }
            if (n.At < 0 || n.At == wish) return new List<BestChange>(); double room = Lean(wish, hz) / Lean(n.At, hz); return Math.Abs(room - 1) < 0.05 ? new List<BestChange>() : Plan(f, new BestLook { Way = room > 1 ? Way.Up : Way.Down, Room = room }, w.CardGb, hz, chip, 100, deep, w.Rays);
        }

        // What was just right for a goal is kept, so that picking the goal again leads back there. pc: the screen and the card it was right for.
        internal static void Keep(string game, int wish, string pc, GameFile f)
        {
            string key = KeyOf(game) + "." + wish; if (f == null) { if (Settings.Get(key) != null) Settings.Set(key, null); return; } var l = new List<string> { pc.Replace(";", "") }; if (f.Fort && f.Raw.ContainsKey(ModeKey)) l.Add(ModeKey + "=" + f.Raw[ModeKey]); if (f.CanRes) l.Add("res=" + f.Res.ToString("0.##", CultureInfo.InvariantCulture)); if (f.Cap > 0) l.Add("cap=" + f.Cap);
            l.AddRange(Of(f).Where(k => f.Level.ContainsKey(k.Key) && !f.Sets(k.Key)).Select(k => k.Key + "=" + f.Level[k.Key])); string s = string.Join(";", l); if (Settings.Get(key) != s) Settings.Set(key, s);
        }
        internal static string Kept(string game, int wish, string pc) { string s = Settings.Get(KeyOf(game) + "." + wish); return s != null && s.Split(';')[0] == pc.Replace(";", "") ? s : null; }
        internal static List<BestChange> Again(GameFile f, string kept)
        {
            var to = kept.Split(';').Skip(1).Select(x => x.Split(new[] { '=' }, 2)).Where(x => x.Length == 2).GroupBy(x => x[0]).ToDictionary(g => g.Key, g => g.First()[1]); var l = new List<BestChange>(); string v; double res; int i;
            if (f.Fort && to.TryGetValue(ModeKey, out v) && f.Raw.ContainsKey(ModeKey) && Regex.IsMatch(v, "^(es31|sm5|sm6)$") && !f.Is(ModeKey, v)) l.Add(ModeTo(f, v, v == "es31" ? LightWhy : ModeWhy)); if (f.CanRes && to.TryGetValue("res", out v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out res) && res >= 25 && res <= 100) l.AddRange(Sharper(f, res));
            foreach (var k in Of(f).Where(k => f.Level.ContainsKey(k.Key) && !f.Sets(k.Key))) if (to.TryGetValue(k.Key, out v) && int.TryParse(v, out i) && i >= 0 && i <= k.Size && i != f.Level[k.Key]) l.Add(Change(f, k, i)); if (to.TryGetValue("cap", out v) && int.TryParse(v, out i) && i >= 30 && i <= 1000) l.AddRange(Limit(f, i)); return l;
        }
        // Whether these make the picture less work than now, or more. 0: not to compare, in another mode.
        internal static double Shift(GameFile f, List<BestChange> l)
        {
            if (Switches(l)) return 0; var at = f.Level.Where(k => f.Uses(k.Key)).ToDictionary(k => k.Key, k => k.Value); double was = Cost(f, at, f.Res), res = f.Res; foreach (var c in l) { if (c.Key == "sg.ResolutionQuality") res = double.Parse(c.New, CultureInfo.InvariantCulture); else if (at.ContainsKey(c.Key)) at[c.Key] = At(c.Key, c.New); } return Cost(f, at, res) - was;
        }

        static IEnumerable<BestChange> Sharper(GameFile f, double res)
        {
            if (Math.Abs(res - f.Res) > 0.5) yield return new BestChange { Key = "sg.ResolutionQuality", Name = "3D resolution", Why = "How sharp the picture is: the game draws a smaller one and stretches it.", From = Pct(f.Res), To = Pct(res), Old = f.Raw["sg.ResolutionQuality"], New = GameFile.Like(f.Raw["sg.ResolutionQuality"], res) };
            if (res > f.Res - 0.5 && f.Is("bUseDynamicResolution", "True")) yield return new BestChange { Key = "bUseDynamicResolution", Name = "Dynamic 3D resolution", Why = DynWhy, From = L.T("On"), To = L.T("Off"), Old = f.Raw["bUseDynamicResolution"], New = "False" };
        }
        const string DynWhy = "The game makes the picture blurrier by itself when there's much to do. Switched off, it stays sharp.";
        static IEnumerable<BestChange> Limit(GameFile f, int cap) { if (f.Form != null) cap = Math.Min(cap, f.Form.MostCap); if (cap != f.Cap && f.Raw.ContainsKey("FrameRateLimit")) yield return new BestChange { Key = "FrameRateLimit", Name = "Limit (pictures a second)", Why = "More than the screen can show only makes the card warm and loud.", From = f.Cap < 0 ? L.T("none") : f.Cap.ToString(), To = cap.ToString(), Old = f.Raw["FrameRateLimit"], New = GameFile.Like(f.Raw["FrameRateLimit"], cap) }; }

        // gb: the graphics card's memory. chip: how busy the processor was, in percent. deep: see Deep, 0 when the player wants it smooth
        // rather than beautiful. rays: the card can do ray tracing.
        internal static List<BestChange> Plan(GameFile f, BestLook b, int gb, int hz, double chip, double card, int deep = 0, bool rays = false, bool strong = false)
        {
            if (deep == 0 && f.Fort && !f.Light && f.Raw.ContainsKey(ModeKey) && (b.Way == Way.Chip || b.Way == Way.Down && b.Room < 0.85)) return Fastest(f, gb, hz, chip, strong);   // far too slow for that goal: not in many small steps
            if (b.Way == Way.Up && deep > 0 && f.Fort && !f.Deep && f.Raw.ContainsKey(ModeKey)) return Everything(f, deep, gb, hz, chip);
            var use = Of(f).Where(k => f.Level.ContainsKey(k.Key) && f.Uses(k.Key)).ToList(); var at = use.ToDictionary(k => k.Key, k => f.Level[k.Key]); double res = f.Res; bool sharp = f.CanRes; double from = Cost(f, at, res), may = from * (b.Room <= 1.4 ? b.Room : Math.Min(3, 1.4 + (b.Room - 1.4) * 0.7)); Func<double> cost = () => Cost(f, at, res); int cap = f.Cap;
            if (b.Way == Way.Up)
            {
                foreach (var k in use.Where(k => k.Memory)) for (int i = 0; i < (card < 50 ? 2 : card < 75 ? 1 : 0); i++) if (at[k.Key] < Memory(gb)) at[k.Key]++;   // free, as long as there's memory
                bool wait = f.Fast && b.Room < 1.8;   // the upscaler first: see Also
                Action<double> clear = to => { while (sharp && res + 5 <= to + 0.01) { res += 5; if (cost() > may) { res -= 5; break; } } }; clear(70);   // a blurry picture first
                for (int round = 0; round < 3 && !wait; round++) foreach (var k in use.Where(k => !k.Memory && !(k.Chip && (chip > 70 || round > 0)))) if (at[k.Key] < k.Max && (!sharp || res >= 65) && (k.Key != "bRayTracing" || rays && round == 2)) { at[k.Key]++; if (cost() > may) at[k.Key]--; }
                clear(100);
            }
            else if (b.Way == Way.Down || b.Way == Way.Hot)
            {
                for (int round = 0; round < (sharp ? 3 : 1) && cost() > may; round++) { foreach (var k in Enumerable.Reverse(use).Where(k => k.Cost[k.Cost.Length - 1] > 0)) if (at[k.Key] > 0 && cost() > may) at[k.Key]--; while (sharp && cost() > may && res - 5 >= (round == 0 ? 70 : 50)) res -= 5; }
                if (b.Way == Way.Hot && cap != 0) { int now = cap < 0 ? CapFor(hz) : cap; cap = Math.Max(60, Caps.Where(c => c < now).DefaultIfEmpty(60).Max()); }
            }
            else if (b.Way == Way.Chip) foreach (var k in use.Where(k => k.Chip || k.Soft)) at[k.Key] = Math.Max(0, at[k.Key] - 1);
            else if (b.Way == Way.Card) foreach (var k in use.Where(k => k.Memory)) at[k.Key] = Math.Max(0, at[k.Key] - 1);
            if (b.Way != Way.NotYet && b.Way != Way.Crashed && b.Way != Way.Hot && hz >= 60 && (cap < 0 || cap > hz + 5)) cap = CapFor(hz);   // more than the screen shows only makes heat

            var l = new List<BestChange>(); if (sharp && (b.Way == Way.Up || Math.Abs(res - f.Res) > 0.5)) l.AddRange(Sharper(f, res)); foreach (var k in use) if (at[k.Key] != f.Level[k.Key]) l.Add(Change(f, k, at[k.Key]));
            if (b.Way == Way.Down && l.Count == 0 && deep == 0 && f.Deep && f.Raw.ContainsKey(ModeKey)) l.Add(ModeTo(f, "es31", LightWhy));
            l.AddRange(Limit(f, cap)); return l;
        }
        static string Pct(double v) { return Math.Round(v).ToString("0") + "%"; }

        // What the file says now, for the list.
        internal static List<TuneLine> Now(GameFile f) { var l = new List<TuneLine>(); if (f.Fort && f.Raw.ContainsKey(ModeKey)) l.Add(new TuneLine { Name = ModeName, Value = Mode(f.Raw[ModeKey]), Why = ModeWhy }); if (f.CanRes) l.Add(new TuneLine { Name = "3D resolution", Value = Pct(f.Res), Why = "How sharp the picture is: the game draws a smaller one and stretches it." }); if (f.CanRes && f.Raw.ContainsKey("bUseDynamicResolution")) l.Add(new TuneLine { Name = "Dynamic 3D resolution", Value = L.T(f.Is("bUseDynamicResolution", "True") ? "On" : "Off"), Why = DynWhy }); l.AddRange(Of(f).Where(k => f.Level.ContainsKey(k.Key) && f.Uses(k.Key)).Select(k => new TuneLine { Name = k.Name, Value = Step(f, k, f.Level[k.Key]), Why = k.Why })); if (f.Cap != 0) l.Add(new TuneLine { Name = "Limit (pictures a second)", Value = f.Cap < 0 ? L.T("none") : f.Cap.ToString(), Why = "More than the screen can show only makes the card warm and loud." }); return l; }

        // What counts most in a game with an upscaler or ray tracing, but only its own menu can set.
        internal static List<TuneLine> Also(GameFile f, BestLook b)
        {
            var l = new List<TuneLine>(); bool less = b.Way == Way.Down || b.Way == Way.Hot; Action<string, string, string> add = (n, v, why) => l.Add(new TuneLine { Name = n, Value = L.F("In the game's own menu: {0}", L.T(v)), Why = why });
            if (less && f.Rays && !f.Level.ContainsKey("bRayTracing")) add("Ray tracing", "Off", "It costs a third to half of the pictures a second.");
            if (less && f.Raw.ContainsKey("sg.ResolutionQuality") && !f.CanRes || b.Way == Way.Up && f.Fast) add("Upscaling", less ? "One step faster, for example from “Quality” to “Balanced”" : "One step sharper, for example from “Performance” to “Balanced”", "The game draws a smaller picture and makes it sharp again. The setting with the most effect: on “Quality” you hardly see it."); return l;
        }

        // For a game whose settings can't be read: in words, for its own menu.
        internal static List<TuneLine> Words(BestLook b)
        {
            var l = new List<TuneLine>(); Action<string, string, string> add = (n, v, why) => l.Add(new TuneLine { Name = n, Value = L.T(v), Why = why }); string one = "One step up", less = "One step down";
            if (b.Way == Way.Up) { add("Upscaling", "One step sharper, for example from “Performance” to “Balanced”", "The game draws a smaller picture and makes it sharp again. The setting with the most effect: on “Quality” you hardly see it."); add("Overall (preset)", one, "When upscaling is on “Quality” or off already."); if (b.Room > 1.5) add("Shadows", one, "There's much room, so you can take this step at once too."); }
            if (b.Way == Way.Down || b.Way == Way.Hot) { add("Upscaling", "One step faster, for example from “Quality” to “Balanced”", "The game draws a smaller picture and makes it sharp again. The setting with the most effect: on “Quality” you hardly see it."); add("Shadows", less, "They cost a lot and you hardly notice a step less."); add("Reflections and lighting", less, "The next ones to lower when it isn't smooth."); }
            if (b.Way == Way.Hot) add("Limit (pictures a second)", "One step lower", "More than the screen can show only makes the card warm and loud."); if (b.Way == Way.Chip) add("Crowds, view distance, physics", less, "This is work for the processor, not for the graphics card."); if (b.Way == Way.Card) add("Textures", less, "They need memory on the graphics card, not speed. Too high, and the game stutters when you turn around."); return l;
        }

        // ---- Setting it ----

        internal static Func<string, bool> Runs = folder => { if (string.IsNullOrEmpty(folder)) return false; string at = folder.TrimEnd('\\') + "\\"; foreach (var p in Process.GetProcesses()) using (p) { string x = Running.PathOf(p.Id); if (x != null && x.StartsWith(at, StringComparison.OrdinalIgnoreCase)) return true; } return false; };

        // null, or why not. Only the lines in the list change, everything else in the file stays as it is, letter by letter.
        internal static string Apply(string path, string folder, string game, List<BestChange> l)
        {
            if (l.Count == 0) return L.T("There's nothing to change."); if (Runs(folder)) return L.F("Close {0} first: a game writes its settings again when it's closed.", game);
            var f = GameFile.Read(path); if (f == null) return L.T("The game's settings can't be read any more."); if (f.Locked) return L.T("You made the game's settings file read-only, so it stays as it is."); if (l.Any(c => !f.Raw.ContainsKey(c.Key) || f.Raw[c.Key] != c.Old)) return L.T("The game's settings changed in the meantime. Look again.");
            try
            {
                string keep = History.NewBackupFolder(); foreach (var p in f.Files) File.Copy(p, Path.Combine(keep, Path.GetFileName(p)), true); var to = l.ToDictionary(c => c.Key, c => c.New); var also = f.Follow(to); foreach (var k in also) to[k.Key] = k.Value; var old = to.Keys.ToDictionary(k => k, k => f.Raw[k]);
                f.Save(to); var back = GameFile.Read(path); if (back == null || to.Any(k => back.Raw[k.Key] != k.Value)) return L.T("The game's settings couldn't be saved.");
                History.Add("Gaming", L.F("Settings of {0}", game), string.Join(", ", l.Select(c => L.T(c.Name) + ": " + c.From + " → " + c.To)), "gameset", path + "\n" + (folder ?? "") + "\n" + string.Join("\n", old.Select(k => k.Key + "=" + k.Value).Concat(to.Select(k => ">" + k.Key + "=" + k.Value)))); return null;   // ">": what it was set to, for Lost
            }
            catch (IOException ex) { return ex.Message; } catch (UnauthorizedAccessException ex) { return ex.Message; }
        }

        internal static HistoryEntry Last(string path) { return History.Load().Where(h => h.UndoKind == "gameset" && h.CanUndo && h.UndoData.StartsWith(path + "\n", StringComparison.OrdinalIgnoreCase)).OrderByDescending(h => h.When).FirstOrDefault(); }

        // What was set here, but isn't in the file any more: the game changed it back, or the player did, in its menu. The names, in English.
        internal static List<string> Lost(GameFile f)
        {
            var l = new List<string>(); var h = f == null ? null : Last(f.Path); if (h == null) return l; var set = h.UndoData.Split('\n').Where(x => x.StartsWith(">", StringComparison.Ordinal)).Select(x => x.Substring(1).Split(new[] { '=' }, 2)).Where(x => x.Length == 2).GroupBy(x => x[0]).ToDictionary(g => g.Key, g => g.First()[1]);
            foreach (var k in set) { if (f.Sets(k.Key)) continue; string now, own = GameFile.Master(k.Key), name = k.Key == ModeKey ? ModeName : k.Key == "sg.ResolutionQuality" ? "3D resolution" : k.Key == "bUseDynamicResolution" ? "Dynamic 3D resolution" : k.Key == "FrameRateLimit" ? "Limit (pictures a second)" : Any(k.Key) == null ? null : Any(k.Key).Name; if (name == null) continue; string key = own != null && set.ContainsKey(own) ? own : k.Key; double x, y; if (!f.Raw.TryGetValue(key, out now)) continue; if (double.TryParse(now, NumberStyles.Float, CultureInfo.InvariantCulture, out x) && double.TryParse(set[key], NumberStyles.Float, CultureInfo.InvariantCulture, out y) ? Math.Abs(x - y) > 0.5 : !now.Equals(set[key], StringComparison.OrdinalIgnoreCase)) l.Add(name); } return l.Contains(ModeName) ? new List<string> { ModeName } : l;   // the rest comes with it
        }

        // A game's settings in short, for a recording: which mode, how sharp, the limit, and every step. And their names, for comparing two of them.
        internal static List<KeyValuePair<string, string>> Said(GameFile f)
        {
            var l = new List<KeyValuePair<string, string>>(); Action<string, string> add = (k, v) => l.Add(new KeyValuePair<string, string>(k, v)); if (f.Fort && f.Raw.ContainsKey(ModeKey)) add(ModeKey, f.Raw[ModeKey]); if (f.CanRes) add("res", f.Res.ToString("0.##", CultureInfo.InvariantCulture)); add("cap", f.Cap.ToString(CultureInfo.InvariantCulture)); foreach (var k in Of(f).Where(k => f.Level.ContainsKey(k.Key) && f.Uses(k.Key))) add(k.Key, f.Level[k.Key].ToString()); return l;
        }
        internal static string SaidName(string key) { return L.T(key == ModeKey ? ModeName : key == "res" ? "3D resolution" : key == "cap" ? "Limit (pictures a second)" : Any(key) == null ? key : Any(key).Name); }
        internal static string SaidValue(string key, string v) { int i; var k = Any(key); if (key == ModeKey) return Mode(v); if (key == "res") return v + "%"; if (!int.TryParse(v, out i)) return v; if (key == "cap") return i <= 0 ? L.T("none") : v; return k == null ? v : k.Words != null ? L.T(k.Words[Math.Max(0, Math.Min(k.Size, i))]) : k.Switch ? L.T(i > 0 ? "On" : "Off") : GameTune.Step(Math.Max(0, Math.Min(3, i))); }

        // For History: puts back the lines that were changed, and leaves what the game changed since.
        internal static string Undo(string data)
        {
            var p = data.Split('\n'); if (p.Length < 3 || !Path.GetFileName(p[0]).Equals(GameFile.Name, StringComparison.OrdinalIgnoreCase) && GameForm.Of(p[0]) == null) return "Bad history entry."; if (Runs(p[1])) return L.T("Close the game first: it writes its settings again when it's closed.");
            var f = GameFile.Read(p[0]); if (f == null) return L.T("The game's settings can't be read any more."); if (f.Locked) return L.T("You made the game's settings file read-only, so it stays as it is.");
            f.Save(p.Skip(2).Select(x => x.Split(new[] { '=' }, 2)).Where(x => x.Length == 2 && f.Raw.ContainsKey(x[0]) && (f.Form != null ? f.Form.Good(x[0], x[1]) : GameFile.Fine(x[1]))).ToDictionary(x => x[0], x => x[1])); return null;
        }

        // ---- What's kept for each game: what matters to the player, how the PC compares with what was expected, and since when ----

        internal class Note { public int Wish = -1, Less, At = -1; public double More = 1, Chip = 1; public DateTime Set; public bool First; }   // First: a new mode was set, and the first match in it doesn't count. At: the goal its settings were set for here; -1: they weren't
        internal static string KeyOf(string game) { return "best." + Regex.Replace(GameList.Key(game), @"[^\p{L}\d]", ""); }
        internal static Note Get(string game) { var n = new Note(); var v = (Settings.Get(KeyOf(game)) ?? "").Split('|'); if (v.Length < 5 || v.Length > 7) return n; n.First = v.Length > 5 && v[5] == "1"; int i; double d; DateTime t; if (v.Length > 6 && int.TryParse(v[6], out i) && i >= 0 && i < 3) n.At = i; else if (n.First) n.At = 2; if (int.TryParse(v[0], out i) && i >= -1 && i < 3) n.Wish = i; if (double.TryParse(v[1], NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d > 0.05 && d < 20) n.More = d; if (double.TryParse(v[2], NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d > 0.05 && d < 20) n.Chip = d; if (int.TryParse(v[3], out i) && i >= 0 && i < 4) n.Less = i; if (DateTime.TryParse(v[4], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t)) n.Set = t; return n; }
        internal static void Put(string game, Note n) { Settings.Set(KeyOf(game), string.Join("|", n.Wish.ToString(), n.More.ToString("0.###", CultureInfo.InvariantCulture), n.Chip.ToString("0.###", CultureInfo.InvariantCulture), n.Less.ToString(), n.Set.ToString("o", CultureInfo.InvariantCulture)) + (n.At >= 0 ? "|" + (n.First ? "1" : "0") + "|" + n.At : n.First ? "|1" : "")); }

        // For such a game when another goal is picked. null: there's nothing to go by, or it stays the same.
        internal static Note Lean(Note n, int wish, int hz) { if (n.At == wish || n.At < 0 && n.Set > DateTime.MinValue) return null; return new Note { Wish = n.Wish, More = n.More * Lean(wish, hz) / (n.At < 0 ? 1 : Lean(n.At, hz)), Chip = n.Chip, Less = n.Less, Set = n.Set, At = wish }; }

        // The next suggestion for a game whose settings can't be read: moves on until at least one line changes. null: nothing left to change.
        internal static Note Next(GameInfo g, GamePower w, int hz, Note n, BestLook b)
        {
            string h; Func<Note, string> all = x => string.Join("|", GameTune.For(g, w, hz, out h, x.More, x.Chip, x.Less).Select(q => q.Name + q.Value)); string now = all(n); var to = new Note { Wish = n.Wish, More = n.More, Chip = n.Chip, Less = n.Less, Set = n.Set, First = n.First, At = n.At };
            if (b.Way == Way.Card) { to.Less = Math.Min(3, n.Less + 1); return all(to) == now ? null : to; }
            for (int i = 0; i < 10; i++) { if (b.Way == Way.Chip) to.Chip *= 0.85; else to.More *= i == 0 ? Math.Max(0.6, Math.Min(1.5, b.Room)) : b.Room > 1 ? 1.1 : 0.9; if (all(to) != now) return to; } return null;
        }
    }

    // A game's own settings file, in the form that games made with the Unreal Engine use: plain text, one setting a line. That's what
    // the game's menu writes too. Nothing is ever added; only numbers that are there already change.
    class GameFile
    {
        internal const string Name = "GameUserSettings.ini"; const string Part = "[ScalabilityGroups]";
        public GameForm Form; public string Path; public bool Locked, Light, CanRes, Fast, Rays, Fort; public double Res = 100; public int Cap; public Dictionary<string, int> Level = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); public Dictionary<string, string> Raw = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); string text; Encoding enc; byte[] mark;
        static readonly string[] extra = { "FrameRateLimit", "ResolutionSizeX", "ResolutionSizeY", "DesiredScreenWidth", "DesiredScreenHeight", "LastUserConfirmedDesiredScreenWidth", "LastUserConfirmedDesiredScreenHeight", "NeverUpscaledResolutionQuality", "DesiredGlobalIlluminationQuality", "DesiredReflectionQuality" }, words = { "PreferredFeatureLevel", "PreferredRHI", "FortAntiAliasingMethod", "bUseDynamicResolution", "bUseNanite", "bRayTracing" };   // words: only Fortnite's
        internal bool Deep { get { return Fort && !Light && !Is("PreferredFeatureLevel", "sm5"); } }   // Fortnite with DirectX 12
        internal bool Is(string key, string value) { string v; return Raw.TryGetValue(key, out v) && v.Equals(value, StringComparison.OrdinalIgnoreCase); }
        internal static bool Fine(string v) { return Regex.IsMatch(v, @"^(-?\d+(\.\d+)?|[A-Za-z]\w{0,23})$"); }
        // Fortnite keeps some of them twice, and at its start this one counts: it writes it over the other.
        internal static string Master(string key) { return key == "sg.ResolutionQuality" ? "NeverUpscaledResolutionQuality" : key == "sg.GlobalIlluminationQuality" ? "DesiredGlobalIlluminationQuality" : key == "sg.ReflectionQuality" ? "DesiredReflectionQuality" : null; }

        // Where a game keeps it: under the name of its project, or that of its folder. null: it has none, or hasn't been started yet.
        internal static string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        internal static string Find(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return null; string own = GameForm.Find(folder); if (own != null) return own; var names = new List<string>();
            try { names.AddRange(new DirectoryInfo(folder).GetDirectories().Where(d => !d.Name.Equals("Engine", StringComparison.OrdinalIgnoreCase) && Directory.Exists(System.IO.Path.Combine(d.FullName, "Binaries"))).Select(d => d.Name)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            if (names.Count == 0) return null; names.Add(new DirectoryInfo(folder).Name); FileInfo best = null;
            foreach (var n in names) foreach (var os in new[] { "WindowsClient", "Windows", "WindowsNoEditor", "WinGDK", "WinGDKClient" }) { var f = new FileInfo(System.IO.Path.Combine(Local, n, "Saved", "Config", os, Name)); if (f.Exists && f.Length < 4 * 1048576 && (best == null || f.LastWriteTimeUtc > best.LastWriteTimeUtc)) best = f; } return best == null ? null : best.FullName;
        }

        internal static GameFile Read(string path)
        {
            try
            {
                if (path == null || !File.Exists(path)) return null; var b = File.ReadAllBytes(path); var f = new GameFile { Path = path, Locked = (File.GetAttributes(path) & FileAttributes.ReadOnly) != 0 }; bool wide = b.Length > 1 && b[0] == 0xFF && b[1] == 0xFE, utf = b.Length > 2 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF;
                f.mark = b.Take(wide ? 2 : utf ? 3 : 0).ToArray(); f.enc = wide ? new UnicodeEncoding(false, false) : Encoding.GetEncoding(28591); f.text = f.enc.GetString(b, f.mark.Length, b.Length - f.mark.Length); if (!f.enc.GetBytes(f.text).SequenceEqual(b.Skip(f.mark.Length))) return null;   // must come out exactly as it went in
                f.Form = GameForm.Of(path); if (f.Form != null) { f.Form.Fill(f, f.text); foreach (var p in f.Files) if ((File.GetAttributes(p) & FileAttributes.ReadOnly) != 0) f.Locked = true; return f.Level.Count == 0 ? null : f; }
                int at = f.text.IndexOf(Part, StringComparison.OrdinalIgnoreCase); if (at < 0) return null; f.Fort = f.text.IndexOf("FortGameUserSettings]", StringComparison.OrdinalIgnoreCase) >= 0;
                foreach (Match m in Regex.Matches(f.Groups_(), @"(?m)^(sg\.\w+)=(-?\d+(?:\.\d+)?)[ \t]*\r?$")) if (!f.Raw.ContainsKey(m.Groups[1].Value)) { f.Raw[m.Groups[1].Value] = m.Groups[2].Value; int v; if (int.TryParse(m.Groups[2].Value, out v) && v >= 0 && v <= 3) f.Level[m.Groups[1].Value] = v; }
                foreach (var k in extra) { var m = Regex.Match(f.text, @"(?m)^" + k + @"=(-?\d+(?:\.\d+)?)[ \t]*\r?$"); if (m.Success) f.Raw[k] = m.Groups[1].Value; }
                if (f.Fort)
                {
                    foreach (var k in words) { var m = Regex.Matches(f.text, @"(?m)^" + k + @"=([A-Za-z]\w{0,23})[ \t]*\r?$"); if (m.Count == 1) f.Raw[k] = m[0].Groups[1].Value; } foreach (var k in new[] { "bUseNanite", "bRayTracing" }) if (f.Is(k, "True") || f.Is(k, "False")) f.Level[k] = f.Is(k, "True") ? 1 : 0;
                    foreach (var k in new[] { "sg.GlobalIlluminationQuality", "sg.ReflectionQuality" }) { double v = f.Num(Master(k)); if (f.Level.ContainsKey(k) && v >= 0 && v <= 3) f.Level[k] = (int)v; }
                }
                f.Light = f.Has("PreferredFeatureLevel", "es31"); double d = f.Num("sg.ResolutionQuality"); if (f.Fort && !f.Upscaler() && f.Num(Master("sg.ResolutionQuality")) >= 25) d = f.Num(Master("sg.ResolutionQuality")); f.Res = d >= 25 && d <= 100 ? d : 100; f.CanRes = d >= 25 && d <= 100 && !f.Upscaler(); f.Fast = d >= 25 && !f.Fort && f.Upscaler() && Regex.IsMatch(f.text, @"(?mi)^\w*(?:Upscal|DLSS|FSR|XeSS)\w*=\s*\w*(?:Performance|Balanced)"); f.Rays = Regex.IsMatch(f.text, @"(?mi)^b\w*Ray\w*Trac\w*=\s*True\b"); d = f.Num("FrameRateLimit"); f.Cap = double.IsNaN(d) ? 0 : d <= 0 || d > 1000 ? -1 : (int)Math.Round(d); return f;
            }
            catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
        }

        double Num(string key) { string v; double d; return Raw.TryGetValue(key, out v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : double.NaN; }
        bool Has(string key, string value) { return Regex.IsMatch(text, @"(?mi)^" + key + "=" + value + @"[ \t]*\r?$"); }
        string Groups_() { int a = text.IndexOf(Part, StringComparison.OrdinalIgnoreCase), z = text.IndexOf("\n[", a + 1, StringComparison.Ordinal); return z < 0 ? text.Substring(a) : text.Substring(a, z - a + 1); }
        // With DLSS, FSR or the like switched on, that decides how sharp the picture is, and the 3D resolution isn't looked at.
        bool Upscaler() { if (Fort) { var m = Regex.Match(text, @"(?m)^FortAntiAliasingMethod=(\w+)"); return m.Success && !Regex.IsMatch(m.Groups[1].Value, "^(TAA|FXAA|MSAA.*|Disabled|None|Off)$", RegexOptions.IgnoreCase); } return Regex.IsMatch(text, @"(?mi)^\w*(?:Upscal\w*Mode|Upscaler|UpscalingMethod|DLSSMode|DLSSQuality|FSR\w*Mode|XeSS\w*Mode|SuperResolution\w*)=(?!\s*(?:off|none|disabled|false|0|native)\b)\S"); }
        // Fortnite's performance mode has only a few of them, and Nanite and Lumen need DirectX 12.
        internal bool Uses(string key) { return !Fort || !Sets(key) && (Deep || (Light ? key == "sg.TextureQuality" || key == "sg.ViewDistanceQuality" : key.StartsWith("sg.", StringComparison.Ordinal) && Master(key) == null)); }
        // Its menu doesn't have these two: it sets them itself, and what's written there is replaced at its next start.
        internal bool Sets(string key) { return Fort && (key == "sg.AntiAliasingQuality" || key == "sg.FoliageQuality"); }

        // The lines that belong to those: where the game keeps one of them twice, and the size of the picture that belongs to the 3D resolution, where it matches now.
        internal Dictionary<string, string> Follow(Dictionary<string, string> to)
        {
            var l = new Dictionary<string, string>(); string v; double res; if (Form != null) { string on = Form.Id + "." + Form.CapOn; if (to.ContainsKey("FrameRateLimit") && Raw.ContainsKey(on) && Raw[on] != "true") l[on] = "true"; return l; } if (Fort) foreach (var k in to) { string own = Master(k.Key); if (own != null && Raw.ContainsKey(own)) l[own] = Like(Raw[own], double.Parse(k.Value, CultureInfo.InvariantCulture)); }
            if (to.TryGetValue("PreferredFeatureLevel", out v) && v == "sm6") { if (Raw.ContainsKey("PreferredRHI") && !Is("PreferredRHI", "dx12")) l["PreferredRHI"] = "dx12"; if (Raw.ContainsKey("FortAntiAliasingMethod") && Regex.IsMatch(Raw["FortAntiAliasingMethod"], "^(FXAA|Disabled|None|Off)$", RegexOptions.IgnoreCase)) l["FortAntiAliasingMethod"] = "TAA"; }   // DirectX 12 without smooth edges flickers
            else if (v == "es31" && Is("PreferredRHI", "dx12")) l["PreferredRHI"] = "dx11";
            if (!to.TryGetValue("sg.ResolutionQuality", out v) || !double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out res)) return l; double was = Num("sg.ResolutionQuality");
            foreach (var k in extra.Where(k => k.Contains("DesiredScreen") && Raw.ContainsKey(k))) { double full = Num(k.EndsWith("Width") ? "ResolutionSizeX" : "ResolutionSizeY"); if (full > 0 && Math.Abs(Num(k) - full * was / 100) < 1) l[k] = Like(Raw[k], Math.Round(full * res / 100)); } return l;
        }

        // The number written the way it was: 30 or 30.000000.
        internal static string Like(string old, double v) { int dot = old.IndexOf('.'); return v.ToString(dot < 0 ? "0" : "0." + new string('0', old.Length - dot - 1), CultureInfo.InvariantCulture); }

        internal string With(Dictionary<string, string> to)
        {
            if (Form != null) return Form.With(text, to); string s = text; foreach (var k in to.Where(k => Fine(k.Value))) { int from = k.Key.StartsWith("sg.", StringComparison.OrdinalIgnoreCase) ? s.IndexOf(Part, StringComparison.OrdinalIgnoreCase) : 0; var m = new Regex(@"^" + Regex.Escape(k.Key) + @"=(-?\d+(?:\.\d+)?|[A-Za-z]\w{0,23})(?=[ \t]*\r?$)", RegexOptions.Multiline | RegexOptions.IgnoreCase).Match(s, from); if (m.Success) s = s.Substring(0, m.Groups[1].Index) + k.Value + s.Substring(m.Groups[1].Index + m.Groups[1].Length); } return s;
        }
        internal string[] Files { get { string two = Form == null ? null : Form.Twin(Path); return two == null ? new[] { Path } : new[] { Path, two }; } }
        internal void Save(Dictionary<string, string> to) { File.WriteAllBytes(Path, mark.Concat(enc.GetBytes(With(to))).ToArray()); foreach (var p in Files.Skip(1)) File.WriteAllBytes(p, enc.GetBytes(Form.With(enc.GetString(File.ReadAllBytes(p)), to))); }
    }
}
