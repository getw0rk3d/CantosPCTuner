using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    static class Theme
    {
        // Settings → Look: follows Windows' "app mode" (Settings → Personalization → Colors) unless the user
        // picked Light or Dark. Read once at start.
        public static readonly bool Light = ReadLight();

        // Settings → Look: the shades of the dark and the light look, and the color of buttons and marks.
        internal static readonly string[] DarkStyles = { "standard", "black", "midnight", "forest", "plum" }, LightStyles = { "standard", "paper", "mist" }, Accents = { "blue", "teal", "green", "purple", "pink", "orange", "red" };
        public static string Style(bool light) { string v = Settings.Get(light ? "styleLight" : "styleDark", "standard"); return Array.IndexOf(light ? LightStyles : DarkStyles, v) >= 0 ? v : "standard"; }
        public static string AccentName { get { string v = Settings.Get("accent", "blue"); return Array.IndexOf(Accents, v) >= 0 ? v : "blue"; } }

        static Color C(int rgb) { return Color.FromArgb(rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255); }
        static Color Mix(Color a, Color b, double part) { return Color.FromArgb((int)Math.Round(a.R + (b.R - a.R) * part), (int)Math.Round(a.G + (b.G - a.G) * part), (int)Math.Round(a.B + (b.B - a.B) * part)); }

        // In order: Bg, Side, Panel, PanelAlt, Panel2, Hover, Border, Text, Muted, Accent, AccentHover, RowHover, Select.
        internal static Color[] Colors(bool light, string style, string accent)
        {
            int[] c = light ? style == "paper" ? new[] { 0xF6F1E7, 0xECE5D6, 0xFFFCF5, 0xFAF5EA, 0xE6DDCB, 0xDACFB9, 0xE3DAC8, 0x2A2419, 0x6B6251 } : style == "mist" ? new[] { 0xE9EEF3, 0xDCE4EC, 0xFDFEFF, 0xF0F4F8, 0xD5DFE9, 0xC5D2DF, 0xD3DDE7, 0x16202B, 0x50606F }
                    : new[] { 0xF3F4F7, 0xE7E9EE, 0xFFFFFF, 0xF7F8FA, 0xE1E4EB, 0xD2D7E1, 0xDEE1E7, 0x181A20, 0x5C6270 }
                : style == "black" ? new[] { 0x000000, 0x000000, 0x0E0F12, 0x14151A, 0x202228, 0x2D3038, 0x26282F, 0xE8EAF0, 0x969BAA } : style == "midnight" ? new[] { 0x0F1626, 0x0A0F1C, 0x17203A, 0x1B2542, 0x243056, 0x2F3D68, 0x283357, 0xE6EBF8, 0x9AA8C8 }
                : style == "forest" ? new[] { 0x121A17, 0x0C120F, 0x1A2521, 0x1E2B26, 0x293A34, 0x354A42, 0x2A3B35, 0xE4EDE8, 0x98ABA2 } : style == "plum" ? new[] { 0x1B1422, 0x130E19, 0x261D30, 0x2B2137, 0x3A2D4A, 0x4A3A5D, 0x3B2F4A, 0xEEE8F4, 0xAC9FBB }
                : new[] { 0x16171C, 0x0F1014, 0x1E2027, 0x22242C, 0x2C2E38, 0x383B47, 0x2E303A, 0xE8EAF0, 0x969BAA };
            var l = new Color[13]; for (int i = 0; i < 9; i++) l[i] = C(c[i]);
            int[] a = accent == "teal" ? new[] { 0x0F9488, 0x0B7F78 } : accent == "green" ? new[] { 0x2E9B4F, 0x1C7F3C } : accent == "purple" ? new[] { 0x9A6BFF, 0x6D3FD6 } : accent == "pink" ? new[] { 0xE4559B, 0xC02672 } : accent == "orange" ? new[] { 0xDB6A1B, 0xB4500A } : accent == "red" ? new[] { 0xEB5353, 0xC22B2B } : new[] { 0x3884FF, 0x0063DC };
            l[9] = C(a[light ? 1 : 0]); l[10] = accent == "blue" ? light ? C(0x1C7AF0) : C(0x5698FF) : Mix(l[9], Color.White, 0.14);
            bool usual = style == "standard" && accent == "blue"; l[11] = usual ? light ? C(0xEAEFF8) : C(0x2A2D38) : Mix(l[2], l[9], light ? 0.07 : 0.10); l[12] = usual ? light ? C(0xCCE0FF) : C(0x263E6E) : Mix(l[2], l[9], light ? 0.20 : 0.34); return l;
        }
        static readonly Color[] now = Colors(Light, Style(Light), AccentName);

        // How well two colors stand out from each other: 1 is not at all, 21 is black on white. Small text needs about 4.5.
        internal static double Contrast(Color a, Color b)
        {
            Func<int, double> lin = v => { double x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); };
            Func<Color, double> lum = c => 0.2126 * lin(c.R) + 0.7152 * lin(c.G) + 0.0722 * lin(c.B);
            double p = lum(a), q = lum(b); return (Math.Max(p, q) + 0.05) / (Math.Min(p, q) + 0.05);
        }

        // A color that can be read on "on": moved toward the text's color as far as it takes.
        internal static Color Clear(Color c, Color on, Color text) { for (int i = 0; i < 10 && Contrast(c, on) < 4.5; i++) c = Mix(c, text, 0.15); return c; }
        static readonly Dictionary<Color, Color> picked = new Dictionary<Color, Color>();
        internal static Color Picked(Color c) { Color to; if (!picked.TryGetValue(c, out to)) picked[c] = to = Clear(c, Select, Text); return to; }   // for the chosen row of a list

        public static readonly Color Bg = now[0], Side = now[1], Panel = now[2], PanelAlt = now[3], Panel2 = now[4], Hover = now[5], Border = now[6], Text = now[7], Muted = now[8], Accent = now[9], AccentHover = now[10];
        public static readonly Color RowHover = now[11], Select = now[12];   // the row under the mouse, and the chosen one
        public static readonly Color Good = Light ? Color.FromArgb(14, 135, 64) : Color.FromArgb(64, 200, 110);
        public static readonly Color Info = Light ? Color.FromArgb(0, 105, 210) : Color.FromArgb(110, 170, 255);
        public static readonly Color Warn = Light ? Color.FromArgb(186, 104, 0) : Color.FromArgb(255, 180, 50);
        public static readonly Color Bad = Light ? Color.FromArgb(205, 35, 35) : Color.FromArgb(255, 95, 95);
        public static readonly Color ConsoleBg = Light ? Color.FromArgb(250, 250, 252) : Color.FromArgb(12, 13, 16);
        public static readonly Color ConsoleText = Light ? Color.FromArgb(35, 38, 46) : Color.FromArgb(200, 205, 215);

        static bool ReadLight()
        {
            string force = Environment.GetEnvironmentVariable("CANTOSPCTUNER_THEME");
            if (force == "light") return true;
            if (force == "dark") return false;
            string mode = Settings.ThemeMode;
            if (mode == "light") return true;
            if (mode == "dark") return false;
            return WindowsLight();
        }

        public static bool WindowsLight()
        {
            object v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0);
            return v is int && (int)v == 1;
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        // Dark title bar to match the dark theme (Windows 10 2004+ / 11). On Windows 11 the title bar also takes the
        // window's own colour, with a matching border and text, so the window looks like one piece (Windows 10 ignores these).
        // The main window already has its handle here (it measured the screen first), so it's coloured at once too:
        // before 1.9.0 its title bar stayed white in the dark theme.
        static System.Drawing.Icon appIcon;
        internal static System.Drawing.Icon AppIcon { get { return appIcon ?? (appIcon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath)); } }

        public static void TitleBar(Form f)
        {
            if (!(f is MainForm) && f.ShowIcon) try { f.Icon = AppIcon; } catch { }   // Windows' own empty-window icon looks unfinished
            if (f.IsHandleCreated) ColorTitle(f);
            f.HandleCreated += (s, e) => ColorTitle(f);
            Dpi.Follow(f);
            if (!(f is MainForm)) f.Load += (s, e) => Ui.FitScreen(f);
        }

        static void ColorTitle(Form f)
        {
            try
            {
                int on = Light ? 0 : 1; DwmSetWindowAttribute(f.Handle, 20, ref on, 4);
                int caption = ColorRef(Bg), border = ColorRef(Border), text = ColorRef(Text);
                DwmSetWindowAttribute(f.Handle, 35, ref caption, 4);   // DWMWA_CAPTION_COLOR
                DwmSetWindowAttribute(f.Handle, 34, ref border, 4);    // DWMWA_BORDER_COLOR
                DwmSetWindowAttribute(f.Handle, 36, ref text, 4);      // DWMWA_TEXT_COLOR
            }
            catch { }
        }

        static int ColorRef(Color c) { return c.R | (c.G << 8) | (c.B << 16); }
        // Sizes in points at the app's base scale; Dpi.Rescale replaces them when the main window moves to a monitor with another scale.
        public static Font Base = new Font("Segoe UI", 9.75f);
        public static Font Bold = new Font("Segoe UI Semibold", 9.75f);
        public static Font Title = new Font("Segoe UI Semibold", 20f);
        public static Font Sub = new Font("Segoe UI", 10f);
        public static Font Nav = new Font("Segoe UI", 10.5f);
        public static Font Mono = new Font("Consolas", 9.5f);
        public static Font Big = new Font("Segoe UI Semibold", 21f);
        public static Font Brand = new Font("Segoe UI Semibold", 15f);
        public static Font Head = new Font("Segoe UI Semibold", 12f);
        public static readonly bool Fluent = HasFont("Segoe Fluent Icons");   // Windows 11's icon font; Windows 10 has Segoe MDL2 Assets
        public static Font Icon = new Font(Fluent ? "Segoe Fluent Icons" : "Segoe MDL2 Assets", 13f);
        public static Font IconSmall = new Font(Fluent ? "Segoe Fluent Icons" : "Segoe MDL2 Assets", 11f);
        public static Font IconBig = new Font(Fluent ? "Segoe Fluent Icons" : "Segoe MDL2 Assets", 28f);
        static readonly float[] BaseSizes = { 9.75f, 9.75f, 20f, 10f, 10.5f, 9.5f, 21f, 15f, 12f, 13f, 11f, 28f };

        static Font[] All() { return new[] { Base, Bold, Title, Sub, Nav, Mono, Big, Brand, Head, Icon, IconSmall, IconBig }; }

        // factor = the main window's scale ÷ the scale font points are drawn at. Returns old font → new font.
        public static Dictionary<Font, Font> Rescale(float factor)
        {
            var old = All();
            var now = old.Select((f, i) => new Font(f.FontFamily, (float)Math.Round(BaseSizes[i] * factor, 2), f.Style)).ToArray();
            Base = now[0]; Bold = now[1]; Title = now[2]; Sub = now[3]; Nav = now[4]; Mono = now[5]; Big = now[6]; Brand = now[7]; Head = now[8]; Icon = now[9]; IconSmall = now[10]; IconBig = now[11];
            var map = new Dictionary<Font, Font>();
            for (int i = 0; i < old.Length; i++) map[old[i]] = now[i];
            return map;
        }

        static bool HasFont(string n) { using (var f = new Font(n, 10f)) return f.Name == n; }

        public static Color For(Sev s)
        {
            switch (s) { case Sev.Bad: return Bad; case Sev.Warn: return Warn; case Sev.Info: return Info; default: return Good; }
        }

        // The icon a status colour stands for: a tick, a warning sign, an error or an "i". Null for any other colour.
        public static string Glyph(Color c)
        {
            if (c == Good) return "\uEC61";                        // CompletedSolid
            if (c == Warn) return "\uE7BA";                        // Warning
            if (c == Bad) return "\uEB90";                         // StatusErrorFull
            if (c == Info || c == Accent) return Fluent ? "\uF167" : "\uE946";   // InfoSolid (Windows 11) / Info
            return null;
        }

        public static Color ForScore(int score) { return score >= 85 ? Good : score >= 70 ? Info : score >= 50 ? Warn : Bad; }
    }

    static class Ui
    {
        public static float Scale = 1f;
        public static int S(int v) { return (int)Math.Round(v * Scale); }

        // ---- Small screens ----

        // The room a window has: its screen without the taskbar. The self-test puts a small laptop's here.
        internal static Func<Form, Rectangle> Room = f => (f.Owner != null || f.IsHandleCreated ? Screen.FromControl(f.Owner ?? (Control)f) : Screen.FromPoint(Cursor.Position)).WorkingArea;

        // A window never opens bigger than the screen: its list gets shorter, so the buttons at the bottom stay in sight.
        public static void FitScreen(Form f)
        {
            var room = Room(f);
            if (f.MinimumSize.Width > room.Width || f.MinimumSize.Height > room.Height)
                f.MinimumSize = new Size(Math.Min(f.MinimumSize.Width, room.Width), Math.Min(f.MinimumSize.Height, room.Height));
            if (f.Width > room.Width || f.Height > room.Height) f.Size = new Size(Math.Min(f.Width, room.Width), Math.Min(f.Height, room.Height));
            if (f.StartPosition == FormStartPosition.Manual) return;
            var o = f.Owner != null && f.Owner.WindowState != FormWindowState.Minimized ? f.Owner.Bounds : room;
            int x = o.X + (o.Width - f.Width) / 2, y = o.Y + (o.Height - f.Height) / 2;
            f.StartPosition = FormStartPosition.Manual;
            f.Location = new Point(Math.Max(room.X, Math.Min(x, room.Right - f.Width)), Math.Max(room.Y, Math.Min(y, room.Bottom - f.Height)));
        }

        // For a window whose size follows its text: as tall as the text, or as the screen allows, and then it scrolls.
        public static void FitText(Form f, ScrollableControl text, int width, int height, int below)
        {
            int most = Room(f).Height - (f.Height - f.ClientSize.Height);
            bool scroll = height + below > most;
            if (scroll && !text.AutoScroll) { text.AutoScroll = true; DarkScroll(text); }
            f.ClientSize = new Size(width + (scroll ? SystemInformation.VerticalScrollBarWidth : 0), Math.Min(height + below, most));
        }

        public static Button Btn(string text, EventHandler click, bool primary = false)
        {
            var b = new Button
            {
                Text = L.T(text), AutoSize = true, FlatStyle = FlatStyle.Flat, Font = Theme.Bold,
                Cursor = Cursors.Hand, UseVisualStyleBackColor = false, UseMnemonic = false   // "Unlock & delete" keeps its "&"
            };
            b.FlatAppearance.BorderSize = 0;
            Style(b, primary);
            b.Padding = new Padding(S(10), S(3), S(10), S(3));
            b.Margin = new Padding(0, 0, S(8), S(6));
            b.MinimumSize = new Size(0, S(34));
            if (click != null) b.Click += click;
            // Windows writes a switched-off button's text almost black, which can't be read on the dark theme.
            b.Paint += (s, e) =>
            {
                if (b.Enabled) return;
                e.Graphics.Clear(Theme.Panel2);
                TextRenderer.DrawText(e.Graphics, b.Text, b.Font, b.ClientRectangle, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            };
            string tip;
            if (BtnTips.TryGetValue(text, out tip)) TipOn(b, tip);
            return b;
        }

        // ---- Tooltips: what a button does when its name doesn't say it all (in the app's colours) ----
        public static readonly Dictionary<string, string> BtnTips = new Dictionary<string, string>
        {
            { "Tune up", "The usual maintenance in one go: a restore point, junk, recommended tidy-ups, old driver versions and app updates. You pick the steps first." },
            { "Mini view", "The numbers in one small strip above other windows, for beside a game. It works when the game runs in a window or borderless. Drag it anywhere; a double-click brings the graphs back." },
            { "Move to another drive…", "Makes room here: the folder goes to another drive, and a link in its place keeps programs and shortcuts working." },
            { "Free the space", "Deletes the copy that isn't used any more, for good. Only when the folder works in its new place." },
            { "Move back", "Brings the folder home, with everything that changed since. The link goes." },
            { "Router's page", "Opens your router's own page in the browser. It asks for the router's password, often on a sticker under it." },
            { "Why is it slow?", "A 2-second look at what slows the PC down right now, each answer with where to fix it." },
            { "What changed?", "The programs, start-up apps, services and tasks that are new, removed or switched since about a week ago." },
            { "Ignore this", "For a finding you're fine with: it moves to the bottom and stops lowering your score. It comes back if it gets worse." },
            { "Stop ignoring", "Puts the finding back in the list and in your score." },
            { "Live graphs", "Processor, memory, graphics card and its temperature, the busiest drive and the internet, every second, in a window you can keep beside a game." },
            { "Quick virus scan", "Starts Microsoft Defender's own quick scan and shows what it found. A few minutes; you can keep using the PC." },
            { "Internet use", "Which programs use your internet, and how much: in the last 5 minutes, hour, day, week or month." },
            { "Test screen, sound and mic", "Finds dead pixels (dots on the screen that stay dark or lit), checks the left and right speaker, and whether the microphone hears you." },
            { "Speed and stress test", "How fast are the processor, the memory and the drive, and do they stay fast? Compares with your earlier results." },
            { "Keyboard and mouse test", "Every key and button lights up when you press it. Finds dead keys, and keys or mouse buttons that press themselves twice." },
            { "Back up my files", "Copies your documents, pictures and other folders to a USB or second drive. Later copies only take what's new or changed." },
            { "Put files back…", "Finds files that are in the backup but not on this PC any more, and asks before it copies them back." },
            { "Game boost", "Closes the apps you choose while you play, and opens them again after the game." },
            { "Before and after", "Compares two scans of this PC: what cleaning, tidying and updating changed, in numbers." },
            { "Internet speed", "Measures how fast the internet is, down and up. About 20 seconds; it uses some of a limited data plan." },
            { "Ping to game servers", "How long the places take to answer where online games run, to pick the best region in a game." },
            { "Controller test", "Shows every button, trigger and stick of a game controller live, and finds stick drift." },
            { "Graphics card test", "How fast the graphics card is, and whether it stays cool and draws without mistakes under full load." },
            { "Shake it", "Runs the controller's motors for half a second." },
            { "Tick all but the best", "Ticks every photo that has a better one in its group. Nothing is deleted yet." },
            { "Wipe the free space", "Writes over what was deleted before. Your files stay as they are." },
            { "Close them now", "Asks the ticked apps to close. One with unsaved work stays open." },
            { "Broken shortcuts", "Shortcuts on the desktop and in Start that point to something that's gone." },
            { "Save the numbers", "Saves everything measured since this window opened, a line per second, for a spreadsheet." },
            { "Start over", "Clears the graphs and the highest values." },
            { "Scan again", "Runs every check again. Scanning changes nothing." },
            { "Save report", "Writes a one-page report of this PC to keep, print or send to whoever helps you with it." },
            { "Analyze", "Measures how much each item would free. Nothing is deleted." },
            { "Uninstall ticked", "Removes the ticked programs one after another, quietly when their uninstaller allows it, then looks for what they left behind." },
            { "Force remove", "For a program whose uninstaller is broken or missing: closes it and removes its folders, registry keys, services, tasks and shortcuts." },
            { "Find leftover folders", "Looks for folders left by programs you removed. Nothing is ticked: you check each one first." },
            { "Remove ticked folders", "Moves the ticked folders aside for 30 days, then deletes them. Undo in History puts them back." },
            { "Removed folders", "The folders you removed in the last 30 days: put them back, or delete them now to free the space." },
            { "Skip this version", "Hides this update until a newer version comes out." },
            { "Tick recommended", "Ticks only the recommended items, which are safe for most PCs." },
            { "Apply changes", "Makes the ticks real. Every change is listed in History, where you can undo it." },
            { "Restart Explorer", "Restarts the taskbar and File Explorer so some changes show. Open File Explorer windows close." },
            { "Start only when needed", "The service starts when a program asks for it, instead of with Windows." },
            { "Start later", "The app starts 30 seconds to 2 minutes after you sign in, so the desktop is ready sooner." },
            { "Close app", "Asks the program to close, like its X button." },
            { "End task", "Stops the program at once. Anything unsaved in it is lost." },
            { "Remove left-behind entries", "Removes right-click entries whose program is gone." },
            { "Optional driver updates", "Opens Windows Update's optional driver updates." },
            { "Search driver for device", "Searches online for a driver for the selected device." },
            { "Open maker's page", "Opens the maker's driver download page." },
            { "Close them and delete", "Closes the programs using it (anything unsaved in them is lost), then moves it to the Recycle Bin." },
            { "Delete at next restart", "For files Windows itself holds: they're deleted when the PC restarts." },
            { "Test which is fastest", "Times your DNS server and the public ones from this PC. Nothing changes." },
            { "Stop the running tool", "Stops the repair tool that is running now." },
            { "Reliability history", "Windows' own day-by-day record of crashes, failed updates and changes." },
            { "Restart as administrator", "Some tools need administrator rights: drive health, start-up impact, restore points and more." },
            { "Undo selected", "Puts back what the selected change did." },
            { "Full action log", "Every action Cantos PC Tuner took, with the details." },
        };

        static ToolTip tipper;
        public static void TipOn(Control c, string text)
        {
            if (tipper == null)
            {
                tipper = new ToolTip { AutoPopDelay = 20000, InitialDelay = 500, ReshowDelay = 100, OwnerDraw = true };
                tipper.Popup += (s, e) =>
                {
                    var sz = TextRenderer.MeasureText(tipper.GetToolTip(e.AssociatedControl), Theme.Base, new Size(S(340), 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                    e.ToolTipSize = new Size(sz.Width + S(20), sz.Height + S(14));
                };
                tipper.Draw += (s, e) =>
                {
                    using (var b = new SolidBrush(Theme.Panel2)) e.Graphics.FillRectangle(b, e.Bounds);
                    using (var p = new Pen(Theme.Border)) e.Graphics.DrawRectangle(p, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
                    TextRenderer.DrawText(e.Graphics, e.ToolTipText, Theme.Base, new Rectangle(S(10), S(7), e.Bounds.Width - S(20), e.Bounds.Height - S(14)), Theme.Text,
                        TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                };
            }
            tipper.SetToolTip(c, L.T(text));
        }

        public static string TipOf(Control c) { return tipper == null ? "" : tipper.GetToolTip(c); }

        // "More ▾": what's needed less often, in a small menu instead of a third row of buttons. The search still finds each one.
        public static Button More(string tip, Dictionary<string, Action> what)
        {
            Button b = null;
            b = Btn("More ▾", (s, e) =>
            {
                var m = Lookup.NewMenu(); foreach (var w in what) { var act = w.Value; Lookup.Add(m, L.T(w.Key), () => act(), false); }
                m.Closed += (s2, e2) => { if (Lookup.Shown == m) Lookup.Shown = null; if (b.IsHandleCreated) b.BeginInvoke(new Action(m.Dispose)); }; Lookup.Shown = m; m.Show(b, new Point(0, b.Height));
            });
            if (tip != null) TipOn(b, L.T(tip)); Finder.InMenu(b, what.Keys); return b;
        }

        public static void Style(Button b, bool primary)
        {
            b.BackColor = primary ? Theme.Accent : Theme.Panel2;
            b.ForeColor = primary ? Color.White : Theme.Text;
            b.FlatAppearance.MouseOverBackColor = primary ? Theme.AccentHover : Theme.Hover;
            b.FlatAppearance.MouseDownBackColor = primary ? Theme.Accent : Theme.Panel;
        }

        public static FlowLayoutPanel Toolbar()
        {
            return new FlowLayoutPanel
            {
                Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true, BackColor = Theme.Bg, Padding = new Padding(0, S(2), 0, S(4))
            };
        }

        public static Label Lbl(string text, Font f, Color c)
        {
            return new Label { UseMnemonic = false, Text = L.T(text), Font = f, ForeColor = c, AutoSize = true, BackColor = Color.Transparent };
        }

        // The muted note under a list. One line when it fits; it grows to two or three when the window is
        // narrow or the text is long (Spanish runs about a quarter longer than English).
        public static Label Hint(string text)
        {
            var l = Lbl(text, Theme.Base, Theme.Muted);
            l.Dock = DockStyle.Bottom; l.TextAlign = ContentAlignment.BottomLeft;
            return Grow(l, 26, 8);
        }

        // How high a line has to be so all its words show at this width.
        public static int High(string text, Font f, int width) { return TextRenderer.MeasureText(text, f, new Size(width, int.MaxValue), Words.Flags).Height; }

        // A line docked above or below a list: as high as its words need, at least `least`.
        public static Label Grow(Label l, int least, int extra = 6)
        {
            l.AutoSize = false; l.Height = S(least);
            // Sized in the host's Layout event, which runs before docking places the controls, so the list above makes room.
            LayoutEventHandler fit = (s, e) =>
            {
                int w = ((Control)s).DisplayRectangle.Width - l.Padding.Horizontal;
                if (w <= 0) return;
                int h = Math.Max(S(least), High(l.Text, l.Font, w) + S(extra) + l.Padding.Vertical);
                if (l.Height != h) l.Height = h;
            };
            Control host = null;
            l.ParentChanged += (s, e) =>
            {
                if (host != null) host.Layout -= fit;
                host = l.Parent;
                if (host != null) host.Layout += fit;
            };
            l.TextChanged += (s, e) => { if (host != null) host.PerformLayout(); };
            return l;
        }

        public static CheckBox Chk(string text, bool on = false)
        {
            return new ThemedCheck
            {
                Text = L.T(text), UseMnemonic = false, Checked = on, ForeColor = Theme.Text, AutoSize = true, Font = Theme.Base,
                Margin = new Padding(S(4), S(9), S(14), 0), BackColor = Theme.Bg
            };
        }

        public static TextBox SearchBox(string cue, int width)
        {
            var t = new CueBox(L.T(cue))
            {
                Width = S(width), BackColor = Theme.Panel2, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Sub, Margin = new Padding(0, S(5), S(10), S(6))
            };
            t.AccessibleName = t.Cue;   // the hint is drawn by the app, so a screen reader gets it here
            return t;
        }

        // ---- A search box over a long list: rows that don't match are hidden, so ticks and the order stay ----
        static readonly Dictionary<DataGridView, TextBox> filters = new Dictionary<DataGridView, TextBox>();
        static readonly Dictionary<DataGridView, int> unsearched = new Dictionary<DataGridView, int>();

        // skip: a column of set phrases ("No: part of Windows") that would match nearly every row.
        public static TextBox Filter(Control bar, DataGridView g, string cue = "Search this list", int width = 180, int skip = -1)
        {
            var t = SearchBox(cue, width);
            t.AccessibleName = L.T(cue);
            filters[g] = t;
            if (skip >= 0) unsearched[g] = skip;
            if (!empties.ContainsKey(g)) Empty(g, null);
            g.Disposed += (s, e) => { filters.Remove(g); unsearched.Remove(g); };
            t.TextChanged += (s, e) => ApplyFilter(g);
            t.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape && t.Text.Length > 0) { t.Text = ""; e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Down) { g.Focus(); e.SuppressKeyPress = true; }
            };
            // A list that fills again (Refresh, new rows in Running now) is searched again once it's done.
            bool waiting = false;
            g.RowsAdded += (s, e) =>
            {
                if (waiting || t.Text.Trim().Length == 0 || !g.IsHandleCreated) return;
                waiting = true;
                g.BeginInvoke(new Action(() => { waiting = false; if (!g.IsDisposed) ApplyFilter(g); }));
            };
            bar.Controls.Add(t);
            return t;
        }

        static string FilterText(DataGridView g) { TextBox t; return filters.TryGetValue(g, out t) ? t.Text.Trim() : ""; }
        public static void ClearFilter(DataGridView g) { TextBox t; if (filters.TryGetValue(g, out t) && t.Text.Length > 0) t.Text = ""; }
        static int VisibleRows(DataGridView g) { return g.Rows.GetRowCount(DataGridViewElementStates.Visible); }

        // Every word has to be somewhere in the row, in any column, whatever its accents or capitals.
        internal static bool RowMatches(DataGridViewRow r, string[] words)
        {
            if (words.Length == 0) return true;
            var sb = new System.Text.StringBuilder();
            int skip;
            if (!unsearched.TryGetValue(r.DataGridView, out skip)) skip = -1;
            foreach (DataGridViewColumn c in r.DataGridView.Columns) if (c.Visible && c.Index != skip) sb.Append(Lookup.Cell(r, c.Index)).Append('\n');
            string all = Finder.Fold(sb.ToString());
            return words.All(w => all.Contains(w));
        }

        static void ApplyFilter(DataGridView g)
        {
            var words = Finder.Fold(FilterText(g)).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (DataGridViewRow r in g.Rows)
            {
                bool show = RowMatches(r, words);
                if (r.Visible == show) continue;
                if (!show)
                {
                    if (g.CurrentCell != null && g.CurrentCell.RowIndex == r.Index) g.CurrentCell = null;   // Windows doesn't hide the current row
                    r.Selected = false;   // a hidden row is never acted on because it was selected before
                }
                r.Visible = show;
            }
            // Hiding a row can make Windows pick another one that is hidden next: nothing hidden stays current or selected.
            if (g.CurrentRow != null && !g.CurrentRow.Visible) g.CurrentCell = null;
            foreach (DataGridViewRow r in g.SelectedRows) if (!r.Visible) r.Selected = false;
            DetailsPane.Refresh(g);
            g.Invalidate();
        }

        public static DataGridView Grid()
        {
            var g = new WordGrid
            {
                Dock = DockStyle.Fill, BackgroundColor = Theme.Panel, BorderStyle = BorderStyle.None,
                GridColor = Theme.Border, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                EnableHeadersVisualStyles = false, ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                RowHeadersVisible = false, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = true, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                ColumnHeadersHeight = S(36), ShowCellToolTips = true
            };
            g.ColumnHeadersDefaultCellStyle.BackColor = Theme.Panel2;
            g.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Muted;
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.Panel2;
            g.ColumnHeadersDefaultCellStyle.Font = Theme.Bold;
            g.ColumnHeadersDefaultCellStyle.Padding = new Padding(S(4), 0, S(4), 0);
            g.DefaultCellStyle.BackColor = Theme.Panel;
            g.DefaultCellStyle.ForeColor = Theme.Text;
            g.DefaultCellStyle.SelectionBackColor = Theme.Select;
            g.DefaultCellStyle.SelectionForeColor = Theme.Text;
            g.DefaultCellStyle.Font = Theme.Base;
            g.DefaultCellStyle.Padding = new Padding(S(4), 0, S(4), 0);
            g.AlternatingRowsDefaultCellStyle.BackColor = Theme.PanelAlt;
            g.RowTemplate.Height = S(30);
            typeof(DataGridView).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(g, true, null);
            foreach (Control sb in g.Controls) if (sb is ScrollBar) DarkScroll(sb);   // its own scroll bars stayed white in dark mode
            g.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (g.IsCurrentCellDirty && g.CurrentCell is DataGridViewCheckBoxCell) g.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            g.DataError += (s, e) => { e.ThrowException = false; };
            g.KeyDown += (s, e) => { if (e.Control && !e.Alt && !e.Shift && e.KeyCode == Keys.S) { e.SuppressKeyPress = true; SaveList.Ask(g); } };
            // The row under the mouse is highlighted (selected rows keep their own colour).
            int hover = -1;
            g.CellMouseEnter += (s, e) =>
            {
                if (e.RowIndex == hover) return;
                int was = hover; hover = e.RowIndex;
                if (was >= 0 && was < g.RowCount) g.InvalidateRow(was);
                if (hover >= 0 && hover < g.RowCount) g.InvalidateRow(hover);
            };
            g.MouseLeave += (s, e) => { int was = hover; hover = -1; if (was >= 0 && was < g.RowCount) g.InvalidateRow(was); };
            g.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0) return; if (e.RowIndex == hover) e.CellStyle.BackColor = Theme.RowHover;
                if ((g.Rows.GetRowState(e.RowIndex) & DataGridViewElementStates.Selected) != 0) e.CellStyle.SelectionForeColor = Theme.Picked(e.CellStyle.SelectionForeColor);   // a blue link or a green tick on the blue row
            };
            // A status dot ("●" coloured good, info, warning or bad) is drawn as its icon.
            g.CellPainting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0 || !"●".Equals(e.Value)) return;
                string glyph = Theme.Glyph(e.CellStyle.ForeColor);
                if (glyph == null) return;
                e.PaintBackground(e.CellBounds, (e.State & DataGridViewElementStates.Selected) != 0);
                TextRenderer.DrawText(e.Graphics, glyph, Theme.IconSmall, e.CellBounds, e.CellStyle.ForeColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                e.Handled = true;
            };
            g.SortCompare += (s, e) =>
            {
                object a = e.CellValue1, b = e.CellValue2;
                bool an = a == null || a is DBNull, bn = b == null || b is DBNull;
                if (an || bn) e.SortResult = an && bn ? 0 : an ? -1 : 1;
                else if (a is string && b is string) e.SortResult = string.Compare((string)a, (string)b, StringComparison.CurrentCultureIgnoreCase);
                else if (a.GetType() == b.GetType() && a is IComparable) e.SortResult = ((IComparable)a).CompareTo(b);
                else e.SortResult = string.Compare(a.ToString(), b.ToString(), StringComparison.CurrentCultureIgnoreCase);
                e.Handled = true;
            };
            if (L.Es)
                g.CellFormatting += (o, e) =>
                {
                    if (e.ColumnIndex < 0 || e.RowIndex < 0 || !(e.Value is string) || !"tr".Equals(g.Columns[e.ColumnIndex].Tag)) return;
                    e.Value = L.T((string)e.Value); e.FormattingApplied = true;
                };
            return g;
        }

        // ---- Simple mode (Settings → Look): tools that change Windows deeply are hidden ----
        // ---- Empty lists: an icon and one line where the blank box was ----
        static readonly Dictionary<DataGridView, Tuple<string, bool>> empties = new Dictionary<DataGridView, Tuple<string, bool>>();

        // What the list says while it has no rows: good = a green tick (nothing wrong), otherwise a grey "i".
        // Null shows nothing (while it's still loading). Set it after each load; rows hide it again.
        public static void Empty(DataGridView g, string text, bool good = true)
        {
            bool first = !empties.ContainsKey(g);
            empties[g] = text == null ? null : Tuple.Create(L.T(text), good);
            if (first)
            {
                g.Paint += PaintEmpty;
                g.RowsAdded += (s, e) => g.Invalidate();
                g.RowsRemoved += (s, e) => g.Invalidate();
                g.Resize += (s, e) => g.Invalidate();
                g.Disposed += (s, e) => empties.Remove(g);
            }
            g.Invalidate();
        }

        // The text an empty list shows now (the self-test reads it), or null.
        public static string EmptyText(DataGridView g)
        {
            Tuple<string, bool> t;
            t = EmptyNow(g);
            return t == null ? null : t.Item1;
        }

        // The line for a list with no rows, or with every row hidden by its search box; null while there are rows to show.
        static Tuple<string, bool> EmptyNow(DataGridView g)
        {
            Tuple<string, bool> t;
            if (g.Rows.Count > 0) return VisibleRows(g) == 0 && FilterText(g).Length > 0 ? Tuple.Create(L.F("Nothing here matches “{0}”.", FilterText(g)), false) : null;
            return empties.TryGetValue(g, out t) ? t : null;
        }

        static void PaintEmpty(object sender, PaintEventArgs e)
        {
            var g = (DataGridView)sender;
            var t = EmptyNow(g);
            if (t == null) return;
            int top = g.ColumnHeadersVisible ? g.ColumnHeadersHeight : 0;
            var area = new Rectangle(0, top, g.ClientSize.Width, g.ClientSize.Height - top);
            if (area.Height < S(40) || area.Width < S(120)) return;
            string glyph = t.Item2 ? "\uEC61" : (Theme.Fluent ? "\uF167" : "\uE946");
            var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix;
            int iconH = area.Height >= S(110) ? TextRenderer.MeasureText(e.Graphics, glyph, Theme.IconBig).Height : 0;   // a low list shows the line alone
            int textW = Math.Max(S(80), area.Width - S(48));
            var ts = TextRenderer.MeasureText(e.Graphics, t.Item1, Theme.Sub, new Size(textW, 0), flags | TextFormatFlags.WordBreak);
            int gap = iconH > 0 ? S(6) : 0;
            int y = area.Top + Math.Max(S(8), (area.Height - iconH - gap - ts.Height) / 2);
            if (iconH > 0) TextRenderer.DrawText(e.Graphics, glyph, Theme.IconBig, new Rectangle(area.Left, y, area.Width, iconH), t.Item2 ? Theme.Good : Theme.Muted, flags);
            TextRenderer.DrawText(e.Graphics, t.Item1, Theme.Sub, new Rectangle(area.Left + (area.Width - textW) / 2, y + iconH + gap, textW, ts.Height + S(4)), Theme.Muted, flags | TextFormatFlags.WordBreak);
        }

        static readonly HashSet<Control> advanced = new HashSet<Control>();   // hidden in Simple mode
        static readonly HashSet<Control> areas = new HashSet<Control>();      // advanced tabs: their button and what's on them

        // Marks a tool (a button, a card) as advanced: hidden while Simple mode is on.
        public static T Advanced<T>(T c) where T : Control { advanced.Add(c); if (Settings.Simple) c.Visible = false; return c; }
        public static void AdvancedArea(Control c) { areas.Add(c); }

        // Shows or hides every advanced tool at once (Settings → Look changes it straight away).
        public static void ApplySimple()
        {
            bool hide = Settings.Simple;
            foreach (var c in advanced) c.Visible = !hide;
            foreach (var t in TabStrip.All) t.RefreshButtons();
        }

        // Hidden right now because it, or something it sits in, is an advanced tool (Find a tool leaves these out).
        public static bool HiddenBySimple(Control c)
        {
            if (!Settings.Simple) return false;
            for (var p = c; p != null; p = p.Parent) if (advanced.Contains(p) || areas.Contains(p)) return true;
            return false;
        }

        // What a column means, shown when the mouse rests on its header.
        public static T Tip<T>(T c, string tip) where T : DataGridViewColumn { c.ToolTipText = L.T(tip); return c; }

        // A column whose text is translated as it's drawn (findings, notes, advice); names, paths and commands aren't.
        public static DataGridViewTextBoxColumn Tr(DataGridViewTextBoxColumn c) { c.Tag = "tr"; return c; }

        public static DataGridViewTextBoxColumn Col(DataGridView g, string header, float fill, string format = null)
        {
            var c = new DataGridViewTextBoxColumn
            {
                HeaderText = L.T(header), FillWeight = fill, ReadOnly = true, CellTemplate = new WordCell(),
                SortMode = DataGridViewColumnSortMode.Automatic, MinimumWidth = S(40)
            };
            if (format == null) c.DefaultCellStyle.WrapMode = DataGridViewTriState.True;   // every word shows: the row gets higher (see Lists.cs)
            if (format != null) c.DefaultCellStyle.Format = format;
            // A date is never cut short ("2026-04…"): the column keeps room for the whole date.
            if (format != null && format.StartsWith("yyyy"))
                c.MinimumWidth = TextRenderer.MeasureText(new DateTime(2026, 12, 28, 23, 58, 0).ToString(format), Theme.Base).Width + S(16);
            g.Columns.Add(c);
            return c;
        }

        // Long text in these columns wraps onto more lines instead of being cut off (for short lists of advice).
        public static void Wrap(DataGridView g, params int[] cols)
        {
            foreach (int c in cols)
            {
                g.Columns[c].DefaultCellStyle.WrapMode = DataGridViewTriState.True;
                g.Columns[c].DefaultCellStyle.Padding = new Padding(S(4), S(6), S(4), S(6));
            }
            if (!(g is WordGrid)) g.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        }

        // tickAll: clicking ✓ ticks or unticks every row. Off where each row has to be looked at first.
        public static DataGridViewCheckBoxColumn CheckCol(DataGridView g, bool tickAll = true)
        {
            var c = new DataGridViewCheckBoxColumn
            {
                HeaderText = "✓", Width = S(38), AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                ReadOnly = false, Resizable = DataGridViewTriState.False, SortMode = DataGridViewColumnSortMode.NotSortable
            };
            g.Columns.Add(c);
            if (tickAll) g.ColumnHeaderMouseClick += (s, e) =>
            {
                if (e.ColumnIndex != c.Index) return;
                g.EndEdit();
                bool any = g.Rows.Cast<DataGridViewRow>().Any(r => r.Visible && !r.Cells[c.Index].ReadOnly && !(r.Cells[c.Index].Value is bool && (bool)r.Cells[c.Index].Value));
                foreach (DataGridViewRow r in g.Rows) if (r.Visible && !r.Cells[c.Index].ReadOnly) r.Cells[c.Index].Value = any;   // only what the search box shows
            };
            return c;
        }

        public static List<T> Checked<T>(DataGridView g, int col) where T : class
        {
            var l = new List<T>();
            foreach (DataGridViewRow r in g.Rows)
            {
                object v = r.Cells[col].Value;
                if (v is bool && (bool)v && r.Tag is T) l.Add((T)r.Tag);
            }
            return l;
        }

        // The row a button for one thing works on: the picked one, and when several are picked the one with the cursor.
        public static DataGridViewRow OneRow(DataGridView g)
        {
            if (g.SelectedRows.Count == 0) return null; var c = g.CurrentRow;
            return g.SelectedRows.Count > 1 && c != null && c.Selected && c.Visible ? c : g.SelectedRows.Cast<DataGridViewRow>().FirstOrDefault(r => r.Visible) ?? g.SelectedRows[0];
        }
        public static T One<T>(DataGridView g) where T : class { var r = OneRow(g); return r == null || !r.Visible ? null : r.Tag as T; }

        public static List<T> Selected<T>(DataGridView g) where T : class
        {
            var l = new List<T>();
            foreach (DataGridViewRow r in g.SelectedRows) if (r.Visible && r.Tag is T) l.Add((T)r.Tag);   // Ctrl+A also selects rows the search box hides
            l.Reverse();
            return l;
        }

        // Puts `fill` in the middle and the edge controls around it; the first edge is the outermost.
        public static void Layout(Control host, Control fill, params Control[] edges)
        {
            fill.Dock = DockStyle.Fill;
            host.Controls.Add(fill);
            // A list with the right-click menu gets the details panel beside it (docked just behind the list,
            // so the bars above and below keep the full width).
            var pick = Lookup.PickerOf(fill as DataGridView);
            if (pick != null) host.Controls.Add(new DetailsPane((DataGridView)fill, pick));
            for (int i = edges.Length - 1; i >= 0; i--) host.Controls.Add(edges[i]);
        }

        // How much taller than `room` a wrapped text needs to be at this width (0 when it fits).
        public static int Extra(string text, Font f, int width, int room)
        {
            int need = TextRenderer.MeasureText(text ?? "", f, new Size(width, int.MaxValue), TextFormatFlags.WordBreak).Height;
            return Math.Max(0, need - room);
        }

        // Gives every card in a row of cards the height of the tallest (their buttons are anchored to the bottom).
        public static void EvenCards(Control flow)
        {
            int h = 0;
            foreach (Control c in flow.Controls) if (!(c is Label)) h = Math.Max(h, c.Height);   // labels are the headings between them
            foreach (Control c in flow.Controls) if (!(c is Label)) c.Height = h;
        }

        public static Panel Spacer(int h) { return new Panel { Dock = DockStyle.Top, Height = S(h), BackColor = Theme.Bg }; }

        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);

        // Dark scroll bars on a scrolling panel in dark mode (Windows 10 1809 and later; older ones keep the light ones).
        public static void DarkScroll(Control c)
        {
            if (Theme.Light) return;
            EventHandler apply = (s, e) => { try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { } };
            if (c.IsHandleCreated) apply(c, EventArgs.Empty);
            c.HandleCreated += apply;
        }

        // A drop-down list drawn in the theme's colors (the standard one stays white in dark mode).
        public static ComboBox Combo(int width)
        {
            var c = new ThemedCombo { DropDownStyle = ComboBoxStyle.DropDownList, Width = S(width), Font = Theme.Sub, BackColor = Theme.Panel2, ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat,
                                   DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = S(22), Margin = new Padding(0, S(2), S(8), 0) };
            c.DrawItem += (s, e) =>
            {
                if (e.Index < 0) return;
                bool sel = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
                using (var b = new SolidBrush(sel ? Theme.Select : Theme.Panel2)) e.Graphics.FillRectangle(b, e.Bounds);
                TextRenderer.DrawText(e.Graphics, c.Items[e.Index].ToString(), c.Font, new Rectangle(e.Bounds.X + S(4), e.Bounds.Y, e.Bounds.Width - S(4), e.Bounds.Height), c.Enabled ? Theme.Text : Theme.Muted,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            };
            return c;
        }
    }

    abstract class Page : UserControl
    {
        public MainForm Main;
        public readonly string Title;
        protected readonly Panel Body;
        protected readonly FlowLayoutPanel Bar;
        readonly Label status, sub;
        readonly Panel head, foot, spinWrap;
        readonly ProgressBar spinner;
        readonly List<Control> actions = new List<Control>();
        bool shownOnce;
        string busyText;
        public bool Busy { get; private set; }

        protected Page(string title, string subtitle)
        {
            Title = title;
            Dock = DockStyle.Fill; BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Padding = new Padding(Ui.S(28), Ui.S(18), Ui.S(28), Ui.S(8));

            Body = new Panel { BackColor = Theme.Bg };
            foot = new Panel { Dock = DockStyle.Bottom, Height = Ui.S(30), BackColor = Theme.Bg };
            spinWrap = new Panel { Visible = false, Dock = DockStyle.Right, Width = Ui.S(150), Padding = new Padding(Ui.S(10), Ui.S(13), 0, 0), BackColor = Theme.Bg };
            spinner = new ThinBar { Style = ProgressBarStyle.Marquee, Dock = DockStyle.Top, Height = Ui.S(5), Visible = false, MarqueeAnimationSpeed = 25 };
            spinWrap.Controls.Add(spinner);
            status = new Label { UseMnemonic = false, Dock = DockStyle.Fill, ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
            foot.Controls.Add(status); foot.Controls.Add(spinWrap);

            Bar = Ui.Toolbar();
            head = new Panel { Dock = DockStyle.Top, Height = Ui.S(68), BackColor = Theme.Bg };
            var t = Ui.Lbl(title, Theme.Title, Theme.Text); t.Location = new Point(0, 0);   // Title itself stays English (History areas)
            sub = Ui.Lbl(subtitle, Theme.Sub, Theme.Muted); sub.AutoSize = false; sub.Location = new Point(Ui.S(2), Ui.S(40));
            head.Controls.Add(t); head.Controls.Add(sub);

            Ui.Layout(this, Body, head, Bar, foot);
            Layout += (x, e) => Frame();
            status.TextChanged += (x, e) => { if (!Busy) PerformLayout(); };
        }

        // The line under the title and the one at the bottom take as many lines as their words need. While something runs
        // the bottom one stays a single line: it changes many times a second then.
        void Frame()
        {
            int w = DisplayRectangle.Width; if (w < Ui.S(100)) return;
            int h = Ui.High(sub.Text, sub.Font, w - Ui.S(4)) + Ui.S(2); if (sub.Width != w - Ui.S(4) || sub.Height != h) sub.Size = new Size(w - Ui.S(4), h);
            h = Math.Max(Ui.S(68), sub.Top + h + Ui.S(6)); if (head.Height != h) head.Height = h;
            h = Busy ? Ui.S(30) : Math.Max(Ui.S(30), Ui.High(status.Text, status.Font, w) + Ui.S(12)); if (foot.Height != h) foot.Height = h;
        }

        public void Activate()
        {
            if (shownOnce) { OnShowAgain(); return; }
            shownOnce = true;
            OnFirstShow();
        }

        protected virtual void OnFirstShow() { }
        protected virtual void OnShowAgain() { }

        public virtual void ShowTab(int i) { }

        // ---- Overview → Open: select the row a finding is about (the program, device, drive or setting) ----
        // Lists fill in the background, so it tries again until the row is there, the page has finished
        // loading without it, or you've moved on.
        string revealing;
        int revealIdle;
        DateTime revealUntil;
        Timer revealTimer;

        public void Reveal(string item)
        {
            revealing = string.IsNullOrWhiteSpace(item) ? null : item.Trim();
            if (revealing == null) return;
            revealIdle = 0;
            revealUntil = DateTime.Now.AddSeconds(120);
            if (revealTimer == null) { revealTimer = new Timer { Interval = 300 }; revealTimer.Tick += (s, e) => RevealTick(); }
            revealTimer.Start();
            RevealTick();
        }

        void RevealTick()
        {
            if (revealing == null || !Visible || DateTime.Now > revealUntil) { StopReveal(); return; }
            if (RevealNow(revealing)) { StopReveal(); return; }
            // Loaded and still not there: it was removed, or a filter hides it.
            if (!Busy && Lists().Any(g => g.Rows.Count > 0) && ++revealIdle >= 4)
            {
                SetStatus(L.F("“{0}” isn't in this list now. It may have been removed already, or a filter above the list hides it.", revealing));
                StopReveal();
            }
        }

        void StopReveal() { revealing = null; if (revealTimer != null) revealTimer.Stop(); }

        IEnumerable<DataGridView> Lists()
        {
            var stack = new Stack<Control>(); stack.Push(this);
            while (stack.Count > 0)
            {
                var c = stack.Pop();
                var g = c as DataGridView;
                if (g != null) { if (g.Visible) yield return g; continue; }
                foreach (Control ch in c.Controls) stack.Push(ch);
            }
        }

        // Best match first: a cell that says exactly that, then one that starts with it, then one inside it.
        bool RevealNow(string item)
        {
            var r = Match(Lists().ToList(), item);
            if (r == null) return false;
            SelectRow(r.DataGridView, r);
            return true;
        }

        internal static DataGridViewRow Match(List<DataGridView> grids, string item)
        {
            string want = Finder.Fold(item);
            foreach (int pass in new[] { 0, 1, 2 })
                foreach (var g in grids)
                    foreach (DataGridViewRow r in g.Rows)
                        foreach (DataGridViewColumn col in g.Columns)
                        {
                            if (!col.Visible) continue;
                            string v = Lookup.Cell(r, col.Index);
                            if (string.IsNullOrEmpty(v)) continue;
                            v = Finder.Fold(v.Trim());
                            bool hit = pass == 0 ? v == want : pass == 1 ? v.StartsWith(want) || (v.Length >= 6 && want.StartsWith(v)) : v.Length >= 4 && (v.Contains(want) || want.Contains(v));
                            if (hit) return r;
                        }
            return null;
        }

        static void SelectRow(DataGridView g, DataGridViewRow r)
        {
            try
            {
                if (!r.Visible) Ui.ClearFilter(g);
                g.ClearSelection();
                foreach (DataGridViewColumn c in g.Columns) if (c.Visible && !(c is DataGridViewCheckBoxColumn)) { g.CurrentCell = r.Cells[c.Index]; break; }
                r.Selected = true;
                int top = Math.Max(0, r.Index - 2);
                while (top < r.Index && !g.Rows[top].Visible) top++;
                g.FirstDisplayedScrollingRowIndex = top;
                g.Focus();
            }
            catch (Exception ex) { Util.Log("Selecting a row: " + ex.Message); }
        }

        protected Button Act(Control parent, string text, Func<Task> work, bool primary = false, string busy = null)
        {
            var b = Ui.Btn(text, null, primary);
            b.Click += async (s, e) => { await Run(busy ?? (L.T(text) + "…"), work); };
            parent.Controls.Add(b);
            actions.Add(b);
            return b;
        }

        protected void Guard(Control c) { actions.Add(c); }

        public async Task Run(string text, Func<Task> work)
        {
            if (Busy) return;
            Busy = true;
            foreach (var a in actions) a.Enabled = false;
            spinWrap.Visible = spinner.Visible = true;
            text = L.T(text);
            busyText = text;
            status.Text = text;
            string err = null;
            try { await work(); }
            catch (Exception ex) { Util.Log("Error: " + ex); err = ex.Message; }
            Busy = false;
            foreach (var a in actions) a.Enabled = true;
            spinWrap.Visible = spinner.Visible = false; PerformLayout();
            if (err != null)
            {
                status.Text = L.F("Something went wrong: {0}", err);
                MessageBox.Show(this, err, "Cantos PC Tuner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else if (status.Text == busyText) status.Text = L.T("Done.");
            if (err == null && !IsDisposed) TabStrip.CatchUp(this);
        }

        internal string StatusNow { get { return status.Text; } }   // the self-test reads it
        public void SetStatus(string s)
        {
            if (InvokeRequired) { BeginInvoke(new Action(() => SetStatus(s))); return; }
            status.Text = L.T(s);
        }

        public void Post(Action a)
        {
            if (IsHandleCreated) BeginInvoke(a); else a();
        }

        // Before a big change: a restore point, when Settings asks for one and this runs as administrator.
        // Returns false when none could be made and the user chose to stop.
        protected async Task<bool> RestorePointFirst()
        {
            if (!Settings.RestorePointFirst || !Util.IsAdmin) return true;
            SetStatus("Making a restore point first (can take a minute)…");
            var r = await Task.Run(() => Fixes.EnsureRestorePoint(Title));
            if (r.Ok) return true;
            bool go = MessageBox.Show(this, L.F("A restore point couldn't be made:\n\n{0}\n\nCarry on without it?\n\n(Settings → Safety and choices turns off making a restore point first.)", L.T(r.Message)),
                L.T("Restore point"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
            if (!go) SetStatus("Stopped: no restore point was made, so nothing was changed.");
            return go;
        }

        internal static Func<string, bool> Answers;   // the self-test answers instead of somebody
        protected bool Ask(string text, string caption = "Cantos PC Tuner")
        {
            if (Answers != null) return Answers(L.T(text));
            return MessageBox.Show(this, L.T(text), L.T(caption), MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
        }

        protected void Tell(string text, string caption = "Cantos PC Tuner")
        {
            if (Answers != null) { Answers(L.T(text)); return; }
            MessageBox.Show(this, L.T(text), L.T(caption), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    class TabStrip : FlowLayoutPanel
    {
        readonly List<Button> btns = new List<Button>();
        readonly List<Control> pages = new List<Control>();
        readonly HashSet<int> adv = new HashSet<int>();
        public static readonly List<TabStrip> All = new List<TabStrip>();
        public IList<Button> Buttons { get { return btns; } }
        public IList<Control> Pages { get { return pages; } }
        readonly Control host;
        public event Action<int> Changed;
        bool missed;   // a tab was opened while its page was busy, so its list couldn't load yet
        public int Index { get; private set; }

        public TabStrip(Control host)
        {
            this.host = host;
            Dock = DockStyle.Top; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            WrapContents = true; BackColor = Theme.Bg; Padding = new Padding(0, 0, 0, Ui.S(6));
            host.Controls.Add(this);
            All.Add(this);
        }

        // advanced: hidden in Simple mode, except while it's the open tab (a link from the Overview can still lead there).
        public void Add(string text, Control page, bool advanced = false)
        {
            text = L.T(text);
            int idx = btns.Count;
            page.Dock = DockStyle.Fill;
            page.Visible = idx == 0;
            host.Controls.Add(page);
            page.BringToFront();
            var b = Ui.Btn(text, (s, e) => Select(idx));
            b.Margin = new Padding(0, 0, Ui.S(4), Ui.S(4));
            btns.Add(b); pages.Add(page); Controls.Add(b);
            Ui.Style(b, idx == Index);
            if (advanced) { adv.Add(idx); Ui.AdvancedArea(b); Ui.AdvancedArea(page); RefreshButtons(); }
        }

        public void RefreshButtons()
        {
            foreach (int i in adv) btns[i].Visible = !Settings.Simple || i == Index;
        }

        public void Select(int i)
        {
            Index = i;
            RefreshButtons();
            for (int j = 0; j < pages.Count; j++) { pages[j].Visible = j == i; Ui.Style(btns[j], j == i); }
            var p = Owner();
            missed = p != null && p.Busy;
            if (Changed != null) Changed(i);
        }

        Page Owner() { Control c = host; while (c != null && !(c is Page)) c = c.Parent; return c as Page; }

        // The page finished what it was doing: load the tab that was opened meanwhile.
        public static void CatchUp(Page page)
        {
            foreach (var t in All.Where(t => t.missed && !t.IsDisposed && t.Owner() == page).ToList())
            {
                t.missed = false;
                if (t.Changed != null) t.Changed(t.Index);
            }
        }
    }

    class ConsoleBox : RichTextBox
    {
        bool lastProgress;
        int progressStart;
        readonly bool quiet;   // takes no room until it has something to say

        public ConsoleBox(int height = 180, bool quiet = false)
        {
            this.quiet = quiet; if (quiet) Visible = false;
            Dock = DockStyle.Bottom; Height = Ui.S(height);
            AccessibleName = L.T("Output");
            BackColor = Theme.ConsoleBg; ForeColor = Theme.ConsoleText;
            Font = Theme.Mono; ReadOnly = true; BorderStyle = BorderStyle.None; WordWrap = true;
            ScrollBars = RichTextBoxScrollBars.Vertical; DetectUrls = false;
            Ui.DarkScroll(this);
        }

        public void Line(string s, bool progress = false)
        {
            if (InvokeRequired) { BeginInvoke(new Action(() => Line(s, progress))); return; }
            s = L.Exact(s); if (quiet) Visible = true;
            if (lastProgress && progressStart <= TextLength)
            {
                Select(progressStart, TextLength - progressStart);
                SelectedText = "";
            }
            if (TextLength > 300000) { Select(0, 150000); SelectedText = ""; }
            progressStart = TextLength;
            AppendText(progress ? s : s + "\n");
            lastProgress = progress;
            SelectionStart = TextLength;
            ScrollToCaret();
        }
    }

    // A panel that works like a button: Tab reaches it, Enter or Space clicks it, and screen readers
    // hear its name (Spoken) and role. The sidebar items, the Overview tiles and the score ring use it.
    class ClickPanel : Panel
    {
        protected AccessibleRole Kind = AccessibleRole.PushButton;
        public Func<string> Spoken;

        public ClickPanel()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            GotFocus += (s, e) => FocusChanged();
            LostFocus += (s, e) => FocusChanged();
        }

        protected virtual void FocusChanged() { Invalidate(); }

        // Tiles light up under the mouse, like buttons (the sidebar has its own look).
        protected bool Hoverable;
        bool hot;
        Color rest;
        protected override void OnControlAdded(ControlEventArgs e)
        {
            base.OnControlAdded(e);
            e.Control.MouseEnter += (s, a) => Hot(true);
            e.Control.MouseLeave += (s, a) => Cool();
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Hot(true); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Cool(); }
        void Cool() { if (!ClientRectangle.Contains(PointToClient(Cursor.Position))) Hot(false); }
        void Hot(bool on)
        {
            if (!Hoverable || on == hot) return;
            if (on) rest = BackColor;
            hot = on;
            BackColor = on ? Theme.RowHover : rest;
        }

        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; }
            else if ((e.KeyCode == Keys.Up || e.KeyCode == Keys.Down) && Parent != null)
            {
                Parent.SelectNextControl(this, e.KeyCode == Keys.Down, true, false, true);
                e.Handled = true;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Focused && ShowFocusCues)
                using (var p = new Pen(Theme.Accent, Ui.S(2)) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot })
                    e.Graphics.DrawRectangle(p, Ui.S(1), Ui.S(1), Width - Ui.S(3), Height - Ui.S(3));
        }

        protected override AccessibleObject CreateAccessibilityInstance() { return new Acc(this); }

        class Acc : ControlAccessibleObject
        {
            readonly ClickPanel c;
            public Acc(ClickPanel c) : base(c) { this.c = c; }
            public override AccessibleRole Role { get { return c.Kind; } }
            public override string Name { get { return c.Spoken != null ? c.Spoken() : base.Name; } set { } }
            public override string DefaultAction { get { return L.T("Open"); } }
            public override void DoDefaultAction() { c.OnClick(EventArgs.Empty); }
            public override AccessibleStates State
            {
                get
                {
                    var s = AccessibleStates.Focusable;
                    if (c.Focused) s |= AccessibleStates.Focused;
                    if (c.IsSelected) s |= AccessibleStates.Selected | AccessibleStates.Selectable;
                    return s;
                }
            }
        }

        protected virtual bool IsSelected { get { return false; } }
    }

    class NavItem : ClickPanel
    {
        readonly Label icon, text;
        bool selected, hover;

        public NavItem(string glyph, string label)
        {
            Kind = AccessibleRole.PageTab; Spoken = () => text.Text;
            Height = Ui.S(44); Cursor = Cursors.Hand; BackColor = Theme.Side;
            Padding = new Padding(Ui.S(5), 0, 0, 0); Margin = new Padding(0);
            icon = new Label { UseMnemonic = false, Text = glyph, Font = Theme.Icon, Width = Ui.S(38), Dock = DockStyle.Left, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Theme.Muted, BackColor = Color.Transparent };
            text = new Label { UseMnemonic = false, Text = label, Font = Theme.Nav, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Theme.Muted, BackColor = Color.Transparent };
            Controls.Add(text); Controls.Add(icon);
            foreach (Control c in new Control[] { icon, text })
            {
                c.Click += (s, e) => OnClick(e);
                c.MouseEnter += (s, e) => { hover = true; Restyle(); };
                c.MouseLeave += (s, e) => { hover = false; Restyle(); };
            }
            MouseEnter += (s, e) => { hover = true; Restyle(); };
            MouseLeave += (s, e) => { hover = false; Restyle(); };
        }

        public bool Selected { get { return selected; } set { selected = value; Restyle(); } }
        internal string Words { get { return text.Text; } set { text.Text = value; } }
        protected override bool IsSelected { get { return selected; } }
        protected override void FocusChanged() { Restyle(); }

        void Restyle()
        {
            bool lit = hover || Focused;   // keyboard focus looks like hover
            BackColor = selected ? Theme.Panel2 : lit ? Theme.Panel : Theme.Side;
            text.ForeColor = selected ? Theme.Text : lit ? Theme.Text : Theme.Muted;
            icon.ForeColor = selected ? Theme.Accent : text.ForeColor;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (selected) using (var b = new SolidBrush(Theme.Accent)) e.Graphics.FillRectangle(b, 0, Height / 4, Ui.S(3), Height - Height / 4 * 2);
        }
    }

    class Tile : ClickPanel
    {
        readonly Label val, cap;

        public Tile(string caption, EventHandler click)
        {
            Spoken = () => val.Text + " " + cap.Text;   // "933 MB junk you can clean"
            Size = new Size(Ui.S(186), Ui.S(88)); BackColor = Theme.Panel; Hoverable = true;
            Margin = new Padding(0, 0, Ui.S(12), Ui.S(12)); Cursor = Cursors.Hand;
            Padding = new Padding(Ui.S(14), Ui.S(8), Ui.S(10), Ui.S(8));
            val = new Label { UseMnemonic = false, Text = "…", Font = Theme.Big, ForeColor = Theme.Text, Dock = DockStyle.Top, Height = Ui.S(46), AutoSize = false, BackColor = Color.Transparent };
            cap = new Label { UseMnemonic = false, Text = L.T(caption), Font = Theme.Sub, ForeColor = Theme.Muted, Dock = DockStyle.Fill, BackColor = Color.Transparent };
            Controls.Add(cap); Controls.Add(val);
            foreach (Control c in new Control[] { this, val, cap }) c.Click += click;
        }

        public void Set(string v, Color c) { val.Text = v; val.ForeColor = c; Room(); }

        // How high it has to be at this width: the words under the number may need two lines. A long number gets smaller letters.
        public int High(int w) { return Math.Max(Ui.S(88), Padding.Vertical + val.Height + Ui.High(cap.Text, cap.Font, w - Padding.Horizontal) + Ui.S(2)); }
        void Room() { var f = Words.Wide(val.Text, Theme.Big) > val.Width - Ui.S(4) ? Theme.Brand : Theme.Big; if (val.Font != f) val.Font = f; }
        protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); if (val != null) Room(); }
    }

    // The health score: a ring that fills up to the score, with the number in the middle.
    class ScoreRing : ClickPanel
    {
        int? score;
        string word = "Scanning…";

        public ScoreRing(EventHandler click)
        {
            Spoken = () => score == null ? L.T(word) : L.F("Health score {0}: {1}", score.Value, L.T(word)) + (trend != null ? ". " + trend : "");
            Size = new Size(Ui.S(186), Ui.S(88)); BackColor = Theme.Panel; Hoverable = true;
            Margin = new Padding(0, 0, Ui.S(12), Ui.S(12)); Cursor = Cursors.Hand;
            DoubleBuffered = true; ResizeRedraw = true;
            Click += click;
        }

        public int? Score { get { return score; } }

        public void Set(int? s, string w) { score = s; word = w; Invalidate(); }

        // "▲ 6 since 6 Dec" under the words (Scores.Trend).
        public string Trend { get { return trend; } set { trend = value; Invalidate(); } }
        string trend;

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            int d = Math.Min(Height, Ui.S(88)) - Ui.S(18), th = Ui.S(7);
            var r = new Rectangle(Ui.S(12), (Height - d) / 2, d, d);
            Color c = score == null ? Theme.Muted : Theme.ForScore(score.Value);
            using (var back = new Pen(Theme.Panel2, th)) g.DrawEllipse(back, r);
            if (score != null && score > 0)
                using (var p = new Pen(c, th) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
                    g.DrawArc(p, r, -90, 360f * score.Value / 100f);
            var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using (var b = new SolidBrush(Theme.Text)) g.DrawString(score == null ? "…" : score.Value.ToString(), Theme.Brand, b, r, fmt);
            int x = r.Right + Ui.S(12);
            int y0 = trend == null ? Height / 2 - Ui.S(22) : Height / 2 - Ui.S(31);
            float room = Width - x - Ui.S(6);
            // Spanish runs longer: a shorter form when the full one doesn't fit, then "…" as a last resort.
            string cap = L.T("health score"), tr = trend;
            if (g.MeasureString(cap, Theme.Sub).Width > room) cap = L.T("score");
            if (tr != null && g.MeasureString(tr, Theme.Base).Width > room)
            {
                var w = tr.Split(' ');
                if (w.Length > 2 && (w[0] == "▲" || w[0] == "▼")) tr = w[0] + " " + w[1];
            }
            var cut = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            using (var b = new SolidBrush(c)) g.DrawString(L.T(word), Theme.Bold, b, new RectangleF(x, y0, room, Ui.S(24)), cut);
            using (var b = new SolidBrush(Theme.Muted)) g.DrawString(cap, Theme.Sub, b, new RectangleF(x, y0 + Ui.S(23), room, Ui.S(24)), cut);
            if (tr != null) using (var b = new SolidBrush(Theme.Muted)) g.DrawString(tr, Theme.Base, b, new RectangleF(x, y0 + Ui.S(44), room, Ui.S(24)), cut);
        }
    }

    class TextDialog : Form
    {
        public TextDialog(string title, string body)
        {
            Text = L.T(title); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Base;
            Theme.TitleBar(this);
            Size = new Size(Ui.S(760), Ui.S(520)); StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false; ShowInTaskbar = false; Padding = new Padding(Ui.S(14));
            var box = new ConsoleBox { Dock = DockStyle.Fill, Text = body };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(48), FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Ui.S(8), 0, 0) };
            var ok = Ui.Btn("OK", (s, e) => Close(), true);
            bar.Controls.Add(ok);
            Controls.Add(box); Controls.Add(bar);
            AcceptButton = ok;
        }

        public static void Show(IWin32Window owner, string title, string body)
        {
            using (var d = new TextDialog(title, body)) d.ShowDialog(owner);
        }
    }
}
