using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PCTuner
{
    // Games that keep their settings in a form of their own. Each is a plain text file with one setting a line (or a JSON entry), and
    // only those the game's own menu has are changed, to a step the menu has as well. Nothing is added, and nobody's account is in them.
    class GameForm
    {
        internal string Id, Game, Before, Between, After, Section, ResKey, CapKey, CapOn; internal int MostCap = 1000; internal Regex File_, Upscaler, Fast; internal BestSet.Knob[] Knobs; internal Func<string, string> Where;   // Before, Between, After: what stands around a value, as patterns
        internal static string Docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

        static BestSet.Knob K(string key, string name, string why, double cost, string[] values, string[] words, bool chip = false, bool soft = false, bool memory = false, int high = -1)
        {
            int n = values.Length - 1; return new BestSet.Knob { Key = key, Name = name, Why = why, Values = values, Words = words, Chip = chip, Soft = soft, Memory = memory, High = high, Cost = Enumerable.Range(0, values.Length).Select(i => cost * Math.Pow((double)i / n, 1.3)).ToArray() };
        }
        static string[] W(string s) { return s.Split('|'); }
        const string Shadows = "They cost a lot and you hardly notice a step less.", Corners = "Soft shadows where things meet, such as in the corners of a room.", Reflect = "The next ones to lower when it isn't smooth.", Fog = "Pretty, but it costs a lot.", Taste = "Mostly a matter of taste.", Booms = "Explosions, smoke and water.";
        static readonly string[] five = W("Off|Low|Medium|High|Very high"), low4 = W("Very low|Low|Medium|High|Very high"), offOn = W("Off|On"), bools = W("False|True");

        internal static readonly GameForm[] All = { CallOfDuty(), League(), Halo(), Rocket() };

        // ShadowQuality@0;3981;58629 = Very_High // one of Very_Low, Low, Medium, High, Very_High
        // It keeps the same settings in two files, one of them as a spare.
        static GameForm CallOfDuty()
        {
            string[] amb = W("Off|Low|Medium|High|Ultra"), hq = W("Low Quality|Medium Quality|High Quality"), three = W("Low|Medium|High"), olh = W("Off|Low|High");
            return new GameForm
            {
                Id = "cod", Game = "Call of Duty", Before = @"^", Between = @"@\d+;\d+;\d+ = ", After = @"(?=[ \t]*(?://[^\r\n]*)?\r?$)", ResKey = "ResolutionMultiplier", CapKey = "MaxFpsInGame", CapOn = "CapFps", MostCap = 300, File_ = new Regex(@"^s\.\d\.\d\.cod\d\d\.txt0$", RegexOptions.IgnoreCase),
                Upscaler = new Regex(@"(?m)^AATechniquePreferredMP@\S+ = (?:DLSS|XeSS|FSR)"), Fast = new Regex(@"(?m)^DLSSPerfModeMP@\S+ = (?:Ultra Performance|Maximum Performance|Balanced)"),
                Where = folder => !new[] { "", "_retail_" }.Any(d => Exists(Path.Combine(folder, d, "cod.exe")) || Exists(Path.Combine(folder, d, "bootstrapper.exe"))) ? null : Newest(Path.Combine(Docs, "Call of Duty", "players"), @"s.*.cod*.txt0"),
                Knobs = new[] {
                    K("TextureQuality", "Textures", "They need memory on the graphics card, not speed.", 0, W("3|2|1|0"), W("Very low|Low|Medium|High"), memory: true), K("ModelQuality", "Shapes of things", "How finely people, weapons and houses are built.", .04, hq, three), K("ParticleQuality", "Effects", Booms, .06, W("very low|low|medium|high"), W("Very low|Low|Medium|High")), K("Tessellation", "Bumps on the ground", "Stones and bark stand out instead of being painted on.", .03, W("0_Off|1_Near|2_All"), W("Off|Nearby|Everywhere")),
                    K("WaterCausticsMode", "Light on the water", Taste, .03, W("Off|Low Quality|High Quality"), olh), K("DepthOfFieldQuality", "Blur in the distance", Taste, .02, W("Low|High"), W("Low|High")), K("SSRQuality", "Reflections", Reflect, .08, W("Off|Low|High"), olh), K("WeatherGridVolumesQuality", "Clouds and weather", Fog, .07, amb, W("Off|Low|Medium|High|Ultra")), K("ScreenSpaceShadowQuality", "Fine shadows", Shadows, .05, W("Off|Low|High"), olh, soft: true),
                    K("AmbientLightingQuality", "Shadows in corners", Corners, .08, amb, W("Off|Low|Medium|High|Ultra")), K("VolumetricQuality", "Fog and rays of light", Fog, .09, W("QUALITY_LOW|QUALITY_MEDIUM|QUALITY_HIGH"), three), K("ShadowQuality", "Shadows", Shadows, .13, W("Very_Low|Low|Medium|High|Very_High"), low4, soft: true) }
            };
        }

        // [Performance] ShadowQuality=4
        static GameForm League()
        {
            var n = W("0|1|2|3|4"); return new GameForm
            {
                Id = "lol", Game = "League of Legends", Before = "^", Between = "=", After = @"(?=[ \t]*\r?$)", Section = "[Performance]", File_ = new Regex(@"^game\.cfg$", RegexOptions.IgnoreCase), Where = folder => Exists(Path.Combine(folder, "LeagueClient.exe")) && Exists(Path.Combine(folder, "Config", "game.cfg")) ? Path.Combine(folder, "Config", "game.cfg") : null,
                Knobs = new[] { K("CharacterQuality", "Champions", "How finely the champions are drawn.", .06, n, low4), K("EnableFXAA", "Smooth edges", "Takes the stairs off slanted lines.", .03, W("0|1"), offOn), K("EnvironmentQuality", "The map", "How finely the map is drawn.", .08, n, low4, soft: true), K("EffectsQuality", "Effects", "What spells look like in a team fight.", .1, n, low4, soft: true), K("ShadowQuality", "Shadows", Shadows, .16, n, five, soft: true) }
            };
        }

        // "spec_control_shadows": { "version": 0, "value": "Low" }. "Ultra" is left alone where the player has it, and isn't set here.
        static GameForm Halo()
        {
            string[] v = W("Low|Medium|High|Ultra"), o = W("Off|Low|Medium|High|Ultra"); return new GameForm
            {
                Id = "halo", Game = "Halo Infinite", Before = "\"", Between = @"""\s*:\s*\{\s*""version""\s*:\s*\d+\s*,\s*""value""\s*:\s*""?", After = @"(?=""?\s*\})", ResKey = "spec_control_resolution_scale", File_ = new Regex(@"^SpecControlSettings\.json$", RegexOptions.IgnoreCase), Where = folder => Exists(Path.Combine(folder, "HaloInfinite.exe")) && Exists(Path.Combine(GameFile.Local, "HaloInfinite", "Settings", "SpecControlSettings.json")) ? Path.Combine(GameFile.Local, "HaloInfinite", "Settings", "SpecControlSettings.json") : null,
                Knobs = new[] {
                    K("spec_control_texture_quality", "Textures", "They need memory on the graphics card, not speed.", 0, v, v, memory: true), K("spec_control_effects", "Effects", Booms, .06, v, v, high: 2), K("spec_control_render_terrain", "Ground", "How finely hills and paths are drawn.", .04, v, v, high: 2), K("spec_control_simulation_quality", "Moving things", "Work for the processor: how exactly things fall and fly.", .02, v, v, chip: true, high: 2), K("spec_control_dof", "Blur in the distance", Taste, .02, v, v, high: 2), K("spec_control_sky_quality", "Sky", "Clouds and the light of the day.", .05, v, v, high: 2),
                    K("spec_control_decorators", "Grass and plants", "More of it, and farther away.", .06, v, v, soft: true, high: 2), K("spec_control_reflections", "Reflections", Reflect, .07, o, o, high: 3), K("spec_control_ao", "Shadows in corners", Corners, .05, v, v, high: 2), K("spec_control_lighting", "Lighting", "How many lamps and flashes throw light.", .07, v, v, high: 2), K("spec_control_volumetric_fog", "Fog and rays of light", Fog, .09, o, o, high: 3), K("spec_control_shadows", "Shadows", Shadows, .13, v, v, soft: true, high: 2) }
            };
        }

        // [SystemSettings] DynamicShadows=True. The game's own menu writes these lines too.
        static GameForm Rocket()
        {
            return new GameForm
            {
                Id = "rl", Game = "Rocket League", Before = "^", Between = "=", After = @"(?=[ \t]*\r?$)", Section = "[SystemSettings]", File_ = new Regex(@"^TASystemSettings\.ini$", RegexOptions.IgnoreCase), Where = folder => Directory.Exists(Path.Combine(folder, "TAGame")) && Exists(Path.Combine(Docs, "My Games", "Rocket League", "TAGame", "Config", "TASystemSettings.ini")) ? Path.Combine(Docs, "My Games", "Rocket League", "TAGame", "Config", "TASystemSettings.ini") : null,
                Knobs = new[] { K("DetailMode", "Around the field", "Grass, crowds and what's beside the field.", .07, W("0|1|2"), W("Low|Medium|High"), soft: true), K("bAllowHighQualityMaterials", "Materials", "How paint and metal catch the light.", .08, bools, offOn), K("LensFlares", "Lens flares", Taste, .01, bools, offOn), K("Bloom", "Glow", Taste, .03, bools, offOn), K("MotionBlur", "Motion blur", Taste, .03, bools, offOn), K("bAllowLightShafts", "Rays of light", Fog, .04, bools, offOn), K("DepthOfField", "Blur in the distance", Taste, .05, bools, offOn), K("AmbientOcclusion", "Shadows in corners", Corners, .07, bools, offOn), K("DynamicShadows", "Shadows", Shadows, .12, bools, offOn, soft: true) }
            };
        }

        static bool Exists(string p) { try { return File.Exists(p); } catch (ArgumentException) { return false; } }
        static string Newest(string dir, string what) { if (!Directory.Exists(dir)) return null; try { return new DirectoryInfo(dir).GetFiles(what).Where(f => All[0].File_.IsMatch(f.Name) && f.Length < 1048576).OrderByDescending(f => f.LastWriteTimeUtc).Select(f => f.FullName).FirstOrDefault(); } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; } }

        internal static string Find(string folder) { foreach (var f in All) { string p = f.Where(folder); if (p != null) return p; } return null; }
        internal static GameForm Of(string path) { string n = Path.GetFileName(path ?? ""); return All.FirstOrDefault(f => f.File_.IsMatch(n)); }
        // A second file with the same settings.
        internal string Twin(string path) { if (Id != "cod") return null; string p = path.Substring(0, path.Length - 1) + "1"; return Exists(p) ? p : null; }

        // Our names for the lines: "sg.ResolutionQuality" and "FrameRateLimit" for what every game has, "cod.ShadowQuality" for the rest.
        string Line(string key) { return key == "sg.ResolutionQuality" ? ResKey : key == "FrameRateLimit" ? CapKey : key.StartsWith(Id + ".", StringComparison.Ordinal) ? key.Substring(Id.Length + 1) : null; }
        Match Look(string text, string line)
        {
            int from = 0, len = text.Length; if (Section != null) { var s = Regex.Match(text, "(?m)^" + Regex.Escape(Section) + @"[ \t]*\r?$"); if (!s.Success) return Match.Empty; from = s.Index + s.Length; int z = text.IndexOf("\n[", from, StringComparison.Ordinal); len = (z < 0 ? text.Length : z + 1); }
            var m = new Regex(Before + Regex.Escape(line) + Between + @"(?<v>-?\w[\w .+-]{0,30}?)" + After, RegexOptions.Multiline).Match(text, from); return m.Success && m.Index < len ? m : Match.Empty;
        }
        internal bool Good(string key, string v) { double d; if (Line(key) == null) return false; if (key == "sg.ResolutionQuality" || key == "FrameRateLimit") return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d >= 0 && d <= 1000; if (key == Id + "." + CapOn) return v == "true" || v == "false"; return Knobs.Any(k => k.Key == key && k.Values.Contains(v)); }

        internal void Fill(GameFile f, string text)
        {
            foreach (var k in Knobs) { var m = Look(text, Line(k.Key)); if (!m.Success) continue; string v = m.Groups["v"].Value; int i = Array.IndexOf(k.Values, v); if (i < 0) continue; f.Raw[k.Key] = v; f.Level[k.Key] = i; } f.Cap = 0; f.Res = 100;
            if (ResKey != null) { var m = Look(text, ResKey); double d; if (m.Success && double.TryParse(m.Groups["v"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) { f.Raw["sg.ResolutionQuality"] = m.Groups["v"].Value; bool up = Upscaler != null && Upscaler.IsMatch(text); if (d >= 25 && d <= 100) { f.Res = d; f.CanRes = !up; } f.Fast = up && Fast.IsMatch(text); } }
            if (CapKey != null) { var m = Look(text, CapKey); var on = Look(text, CapOn); int c; if (m.Success && on.Success && int.TryParse(m.Groups["v"].Value, out c)) { f.Raw["FrameRateLimit"] = m.Groups["v"].Value; f.Raw[Id + "." + CapOn] = on.Groups["v"].Value; f.Cap = on.Groups["v"].Value == "true" ? c : -1; } }
        }
        internal string With(string text, Dictionary<string, string> to) { foreach (var k in to.Where(k => Good(k.Key, k.Value))) { var m = Look(text, Line(k.Key)); if (!m.Success) continue; var g = m.Groups["v"]; text = text.Substring(0, g.Index) + k.Value + text.Substring(g.Index + g.Length); } return text; }

        static GameForm() { foreach (var f in All) foreach (var k in f.Knobs) k.Key = f.Id + "." + k.Key; }
    }
}
