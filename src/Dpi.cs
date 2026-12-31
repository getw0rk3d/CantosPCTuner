using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PCTuner
{
    // Per-monitor display scaling. The app lays itself out once, at the main monitor's scale (Ui.Scale, fonts in points).
    // When Windows says a window moved to a monitor with another scale (WM_DPICHANGED), the window's layout, fonts and
    // grids are scaled by the change, and new windows use the new scale. On one monitor nothing ever changes.
    static class Dpi
    {
        public const int WM_DPICHANGED = 0x02E0;
        public static int System = 96;    // the scale Windows uses for font points in this app (the main monitor's at sign-in)
        public static int Current = 96;   // the main window's monitor now, with bigger text counted in

        // Bigger text (Settings → Look): everything is laid out as if the monitor's scale were higher, so nothing gets cut off.
        public static float Extra = 1;
        public static readonly int[] Sizes = { 0, 100, 115, 130, 150 };   // 0: the same as Windows' own "Text size" (Settings → Accessibility)
        internal static int WindowsSize() { try { object v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Accessibility", "TextScaleFactor", null); return v is int ? Math.Max(100, Math.Min(150, (int)v)) : 100; } catch (Exception) { return 100; } }
        // Never so big that the main window doesn't fit on the screen.
        internal static float Fitting(int want, int dpi, Size room) { if (want == 0) want = WindowsSize(); float most = Math.Min(room.Width / (1020f * dpi / 96), room.Height / (640f * dpi / 96)); return Math.Max(1f, Math.Min(Math.Max(100, Math.Min(150, want)) / 100f, most)); }
        static int Eff(int dpi) { return (int)Math.Round(dpi * Extra); }

        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

        public static void Init(int systemDpi)
        {
            System = systemDpi > 0 ? systemDpi : 96; float was = Extra; Extra = Fitting(Settings.Int("textSize", 0), System, Screen.FromPoint(Cursor.Position).WorkingArea.Size); Current = Eff(System); Ui.Scale = Current / 96f; if (Extra != 1 || was != 1) Theme.Rescale(Current / (float)System);
        }

        public static int ForWindow(IntPtr h) { try { return (int)GetDpiForWindow(h); } catch { return 0; } }

        // Every window calls this (through Theme.TitleBar). WinForms rebuilds a window's handle when some properties
        // change (ShowInTaskbar, for one), so the watcher is attached again to each new handle.
        public static void Follow(Form f)
        {
            var t = new Tracker { F = f, Dpi = Current };
            if (f.IsHandleCreated) t.Attach();
            f.HandleCreated += (s, e) => t.Attach();
            // Opened on a monitor with another scale than the one it was laid out for.
            f.Load += (s, e) => { int now = Eff(ForWindow(f.Handle)); if (now > 0 && now != t.Dpi) t.Change(now, null); };
        }

        class Tracker
        {
            public Form F;
            public int Dpi;
            Watcher w;

            public void Attach()
            {
                if (w != null && w.Handle == F.Handle) return;
                if (w != null && w.Handle != IntPtr.Zero) w.ReleaseHandle();
                w = new Watcher(this);
            }

            public void Change(int dpi, Rectangle? suggested)
            {
                if (dpi <= 0 || dpi == Dpi) { if (suggested.HasValue) F.Bounds = suggested.Value; return; }
                float k = dpi / (float)Dpi;
                Dpi = dpi;
                try { Rescale(F, dpi, k, suggested); }
                catch (Exception ex) { Util.Log("Display scale change failed: " + ex.Message); }
            }
        }

        class Watcher : NativeWindow
        {
            readonly Tracker t;

            public Watcher(Tracker tracker)
            {
                t = tracker;
                AssignHandle(t.F.Handle);
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_DPICHANGED)
                {
                    int dpi = (int)((long)m.WParam & 0xFFFF);
                    var r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                    t.Change(Eff(dpi), new Rectangle(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top));
                    m.Result = IntPtr.Zero;
                    return;
                }
                if (m.Msg == 0x0082) { base.WndProc(ref m); ReleaseHandle(); return; }   // WM_NCDESTROY: the handle is gone
                base.WndProc(ref m);
            }
        }

        // Each control's padding, margin and minimum size at 96 DPI, kept from the first change, so going back and forth
        // between monitors never drifts by a pixel.
        class Design { public float[] Pad, Mar; public SizeF Min; }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, Design> designs = new System.Runtime.CompilerServices.ConditionalWeakTable<Control, Design>();

        static Design DesignOf(Control c, int dpiNow)
        {
            Design d;
            if (designs.TryGetValue(c, out d)) return d;
            float to96 = 96f / dpiNow;
            Func<Padding, float[]> f = p => new[] { p.Left * to96, p.Top * to96, p.Right * to96, p.Bottom * to96 };
            d = new Design { Pad = f(c.Padding), Mar = f(c.Margin), Min = new SizeF(c.MinimumSize.Width * to96, c.MinimumSize.Height * to96) };
            designs.Add(c, d);
            return d;
        }

        static Padding At(float[] v, float s) { return new Padding((int)Math.Round(v[0] * s), (int)Math.Round(v[1] * s), (int)Math.Round(v[2] * s), (int)Math.Round(v[3] * s)); }

        // The main window also moves the app-wide scale (new windows, drawing, theme fonts); another window only rescales itself.
        // Order matters: layout first, fonts after. Buttons only ever grow to fit their text, so a bigger font first would stick.
        public static void Rescale(Form f, int dpi, float k, Rectangle? suggested)
        {
            int oldDpi = (int)Math.Round(dpi / k);
            var fonts = new Dictionary<Font, Font>();
            if (f is MainForm)
            {
                Current = dpi;
                Ui.Scale = dpi / 96f;
                fonts = Theme.Rescale(dpi / (float)System);   // old theme font → new one
            }
            // Record every control's font first: setting a parent's font changes what its children report.
            var all = new List<Control>();
            Collect(f, all);
            var was = all.Select(c => c.Font).ToList();
            var design = all.Select(c => DesignOf(c, oldDpi)).ToList();
            float s = dpi / 96f;
            // Auto-sized buttons only grow by default: let them shrink to their new text for this change, then put that back.
            var growOnly = all.OfType<Button>().Where(c => c.AutoSize && c.AutoSizeMode == AutoSizeMode.GrowOnly).ToList();
            foreach (var c in growOnly) c.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            // A grid quietly rewrites its columns' fill weights when a minimum width gets in the way: keep the shares as they are now.
            var weights = all.OfType<DataGridView>().SelectMany(g => g.Columns.Cast<DataGridViewColumn>()).ToDictionary(c => c, c => c.FillWeight);
            f.SuspendLayout();
            try
            {
                f.MinimumSize = Size.Empty;
                f.Scale(new SizeF(k, k));
                for (int i = 0; i < all.Count; i++)
                {
                    var c = all[i]; var d = design[i];
                    c.Padding = At(d.Pad, s);
                    c.Margin = At(d.Mar, s);
                    c.MinimumSize = new Size((int)Math.Round(d.Min.Width * s), (int)Math.Round(d.Min.Height * s));
                }
                for (int i = 0; i < all.Count; i++) all[i].Font = Map(was[i], k, fonts);
                foreach (var g in all.OfType<DataGridView>()) Grid(g, k, oldDpi, s, fonts);
                if (suggested.HasValue) f.Bounds = suggested.Value;
            }
            finally { f.ResumeLayout(true); }
            foreach (var w in weights) if (w.Key.FillWeight != w.Value) w.Key.FillWeight = w.Value;
            foreach (var g in all.OfType<WordGrid>()) g.Scaled();
            foreach (var c in growOnly) { c.PerformLayout(); c.AutoSizeMode = AutoSizeMode.GrowOnly; }
            foreach (var c in all) c.Invalidate();
            Util.Log("Display scale: " + (int)Math.Round(dpi / 0.96) + "% (" + f.GetType().Name + ")");
        }

        static void Collect(Control c, List<Control> all) { all.Add(c); foreach (Control x in c.Controls) Collect(x, all); }

        public static Font Map(Font f, float k, Dictionary<Font, Font> cache)
        {
            if (f == null) return null;
            Font n;
            if (cache.TryGetValue(f, out n)) return n;
            n = new Font(f.FontFamily, (float)Math.Round(f.Size * k, 2), f.Style, f.Unit);
            cache[f] = n;
            return n;
        }

        static Padding Pad(Padding p, float k) { return new Padding((int)Math.Round(p.Left * k), (int)Math.Round(p.Top * k), (int)Math.Round(p.Right * k), (int)Math.Round(p.Bottom * k)); }

        static void Style(DataGridViewCellStyle s, float k, Dictionary<Font, Font> fonts)
        {
            if (s == null) return;
            if (s.Font != null) s.Font = Map(s.Font, k, fonts);
            if (s.Padding != Padding.Empty) s.Padding = Pad(s.Padding, k);
        }

        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DataGridViewColumn, object> colMin = new System.Runtime.CompilerServices.ConditionalWeakTable<DataGridViewColumn, object>();

        static void Grid(DataGridView g, float k, int oldDpi, float s, Dictionary<Font, Font> fonts)
        {
            Style(g.DefaultCellStyle, k, fonts);
            Style(g.ColumnHeadersDefaultCellStyle, k, fonts);
            Style(g.RowsDefaultCellStyle, k, fonts);
            Style(g.AlternatingRowsDefaultCellStyle, k, fonts);
            foreach (DataGridViewColumn c in g.Columns)
            {
                Style(c.DefaultCellStyle, k, fonts);
                if (c.InheritedAutoSizeMode == DataGridViewAutoSizeColumnMode.None) c.Width = Math.Max(2, (int)Math.Round(c.Width * k));   // fill columns keep their share
                if (g is WordGrid && c.InheritedAutoSizeMode == DataGridViewAutoSizeColumnMode.Fill) { c.MinimumWidth = 8; continue; }   // it works its widths out again itself
                float min96 = (float)colMin.GetValue(c, x => (object)(x.MinimumWidth * 96f / oldDpi));   // at 96 DPI, kept from the first change
                c.MinimumWidth = Math.Max(2, (int)Math.Round(min96 * s));
            }
            g.ColumnHeadersHeight = Math.Max(4, (int)Math.Round(g.ColumnHeadersHeight * k));
            g.RowTemplate.Height = Math.Max(4, (int)Math.Round(g.RowTemplate.Height * k));
            foreach (DataGridViewRow r in g.Rows) r.Height = g.RowTemplate.Height;
        }
    }
}
