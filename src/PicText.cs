using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // "Copy the text out of a picture": reads what's written in a picture with the text reader that's part of Windows 10 and 11.
    // It works without internet, and the picture never leaves this PC.
    static class PicText
    {
        static Type T(string name) { return Type.GetType("Windows." + name + ", Windows, ContentType=WindowsRuntime", true); }
        static object Wait(object op, Type result)
        {
            var ext = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089").GetType("System.WindowsRuntimeSystemExtensions", true);
            var m = ext.GetMethods().First(x => x.Name == "AsTask" && x.IsGenericMethodDefinition && x.GetParameters().Length == 1 && x.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1").MakeGenericMethod(result); var t = (Task)m.Invoke(null, new[] { op }); if (!t.Wait(60000)) throw new TimeoutException(L.T("Windows didn't answer in time.")); return t.GetType().GetProperty("Result").GetValue(t, null);
        }

        // The languages Windows can read here: their tags ("en-US"), the user's own first.
        internal static Func<List<KeyValuePair<string, string>>> Languages = () =>
        {
            var l = new List<KeyValuePair<string, string>>(); var engine = T("Media.Ocr.OcrEngine"); var lang = T("Globalization.Language"); foreach (var x in (IEnumerable)engine.GetProperty("AvailableRecognizerLanguages").GetValue(null, null)) l.Add(new KeyValuePair<string, string>((string)lang.GetProperty("LanguageTag").GetValue(x, null), (string)lang.GetProperty("DisplayName").GetValue(x, null)));
            string own = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName; return l.OrderBy(x => x.Key.StartsWith(own, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ToList();
        };

        // The lines of text, from top to bottom. null: this Windows can't read that language. Windows now and then leaves a word out,
        // but not the same one in another size: so it reads three times, and the fullest line counts.
        // Measured with drawn pictures: that halves the wrong letters.
        internal static Func<Bitmap, string, List<string>> Read = (pic, tag) => { var a = Once(pic, tag, 1); if (a == null) return null; foreach (double size in new[] { 1.3, 0.6 }) a = Fuller(a, Once(pic, tag, size)); return a.Select(Codes).ToList(); };
        internal static List<string> Fuller(List<string> a, List<string> b) { Func<string, int> n = s => s.Count(char.IsLetterOrDigit); if (a.Count == b.Count) return a.Select((x, i) => n(b[i]) > n(x) + 1 ? b[i] : x).ToList(); return b.Sum(n) > a.Sum(n) + 1 ? b : a; }

        // "Ox8OO7OOO5" → "0x80070005": in a code like that an O is always a zero. Where its first 0 came out as an e, the others did too.
        internal static string Codes(string s)
        {
            return Regex.Replace(s, @"(?<![\p{L}\p{N}])([0OoøØe])[xX×]([0-9A-Fa-fOoøØsS]{8})(?![\p{L}\p{N}])", m => { bool e = m.Groups[1].Value == "e"; string c = m.Groups[2].Value; if (!c.Any(char.IsDigit)) return m.Value; return "0x" + Regex.Replace(Regex.Replace(c, e ? "[OoøØe]" : "[OoøØ]", "0"), "[sS]", "5").ToUpperInvariant(); });
        }

        internal static List<string> Once(Bitmap pic, string tag, double size)
        {
            var engine = T("Media.Ocr.OcrEngine"); int most = (int)(uint)engine.GetProperty("MaxImageDimension").GetValue(null, null); var lang = Activator.CreateInstance(T("Globalization.Language"), tag); var e = engine.GetMethod("TryCreateFromLanguage").Invoke(null, new[] { lang }); if (e == null) return null;
            using (var ready = Better(pic, most, size)) using (var ms = new MemoryStream())
            {
                ready.Save(ms, ImageFormat.Bmp); ms.Position = 0; var asRas = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089").GetType("System.IO.WindowsRuntimeStreamExtensions", true).GetMethod("AsRandomAccessStream", new[] { typeof(Stream) }); var ras = asRas.Invoke(null, new object[] { ms });
                Type dec = T("Graphics.Imaging.BitmapDecoder"), soft = T("Graphics.Imaging.SoftwareBitmap"), res = T("Media.Ocr.OcrResult"), line = T("Media.Ocr.OcrLine"); var d = Wait(dec.GetMethods().First(m => m.Name == "CreateAsync" && m.GetParameters().Length == 1).Invoke(null, new[] { ras }), dec); var bmp = Wait(dec.GetMethods().First(m => m.Name == "GetSoftwareBitmapAsync" && m.GetParameters().Length == 0).Invoke(d, null), soft);
                try { var r = Wait(engine.GetMethod("RecognizeAsync").Invoke(e, new[] { bmp }), res); return ((IEnumerable)res.GetProperty("Lines").GetValue(r, null)).Cast<object>().Select(x => (string)line.GetProperty("Text").GetValue(x, null)).ToList(); } finally { var c = bmp as IDisposable; if (c != null) c.Dispose(); }
            }
        }

        // Small writing is read much better twice as big; a huge picture must fit what Windows takes. See-through parts become white.
        static double Zoom(Bitmap p) { return p.Width < 1600 && p.Height < 1600 ? 2 : 1; }
        static Bitmap Better(Bitmap p, int most, double size)
        {
            double z = Zoom(p) * size; z = Math.Min(z, Math.Min((most - 40.0) / p.Width, (most - 40.0) / p.Height)); int w = Math.Max(1, (int)(p.Width * z)), h = Math.Max(1, (int)(p.Height * z)), edge = 16; var b = new Bitmap(w + edge * 2, h + edge * 2, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(b)) { g.Clear(p.Width > 0 && p.Height > 0 && p.GetPixel(0, 0).A > 200 ? p.GetPixel(0, 0) : Color.White); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(p, new Rectangle(edge, edge, w, h)); } return b;
        }

        // One line after another, or joined: a line that goes on in the next one belongs to it.
        internal static string Join(List<string> lines, bool join)
        {
            if (!join) return string.Join("\r\n", lines); var b = new StringBuilder(); string before = null; foreach (var x in lines.Select(x => x.Trim()).Where(x => x.Length > 0)) { if (before != null) { bool word = before.EndsWith("-", StringComparison.Ordinal) && before.Length > 1 && char.IsLetter(before[before.Length - 2]) && char.IsLower(x[0]); if (word) b.Length--; else b.Append(Regex.IsMatch(before, @"[.!?:]$") && before.Length < lines.Max(l => l.Length) * 0.75 || Regex.IsMatch(x, @"^(?:[•\-–*]|\d{1,2}[.)])\s") ? "\r\n" : " "); } b.Append(x); before = x; } return b.ToString();
        }

        internal static Bitmap Load(string path) { using (var s = new MemoryStream(File.ReadAllBytes(path))) using (var i = Image.FromStream(s)) { if (i.PropertyIdList.Contains(0x112)) { int o = i.GetPropertyItem(0x112).Value[0]; if (o == 3) i.RotateFlip(RotateFlipType.Rotate180FlipNone); else if (o == 6) i.RotateFlip(RotateFlipType.Rotate90FlipNone); else if (o == 8) i.RotateFlip(RotateFlipType.Rotate270FlipNone); } return new Bitmap(i); } }
    }

    // The whole screen, a little darker: pull a frame around the part to read. Esc leaves it.
    class AreaPick : Form
    {
        readonly Bitmap shot, dark; Point from; Rectangle mark; bool down; public Bitmap Cut;
        internal AreaPick(Bitmap shot, Rectangle at)
        {
            this.shot = shot; dark = new Bitmap(shot.Width, shot.Height, PixelFormat.Format32bppPArgb); using (var g = Graphics.FromImage(dark)) { g.DrawImageUnscaled(shot, 0, 0); using (var b = new SolidBrush(Color.FromArgb(110, 0, 0, 0))) g.FillRectangle(b, 0, 0, shot.Width, shot.Height); }
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; DoubleBuffered = true; Cursor = Cursors.Cross; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None; Bounds = at; KeyPreview = true; KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
            MouseDown += (s, e) => { if (e.Button != MouseButtons.Left) { Close(); return; } down = true; from = e.Location; mark = Rectangle.Empty; }; MouseMove += (s, e) => { if (!down) return; mark = Rectangle.FromLTRB(Math.Min(from.X, e.X), Math.Min(from.Y, e.Y), Math.Max(from.X, e.X), Math.Max(from.Y, e.Y)); Invalidate(); }; MouseUp += (s, e) => { if (down) Take(mark); };
        }
        internal void Take(Rectangle r) { down = false; r.Intersect(new Rectangle(0, 0, shot.Width, shot.Height)); if (r.Width < 6 || r.Height < 6) return; Cut = shot.Clone(r, PixelFormat.Format32bppArgb); DialogResult = DialogResult.OK; Close(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.DrawImageUnscaled(dark, 0, 0); if (mark.Width > 0 && mark.Height > 0) { e.Graphics.DrawImage(shot, mark, mark, GraphicsUnit.Pixel); using (var p = new Pen(Theme.Accent, 2)) e.Graphics.DrawRectangle(p, mark); return; }
            string t = L.T("Pull a frame around the text. Esc: back"); var z = TextRenderer.MeasureText(t, Theme.Head); var s = Screen.FromPoint(Cursor.Position).Bounds; var at = new Rectangle(s.Left - Left + (s.Width - z.Width) / 2 - 16, s.Top - Top + 40, z.Width + 32, z.Height + 16); using (var b = new SolidBrush(Theme.Panel)) e.Graphics.FillRectangle(b, at); TextRenderer.DrawText(e.Graphics, t, Theme.Head, at, Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        protected override void Dispose(bool all) { if (all) { shot.Dispose(); dark.Dispose(); } base.Dispose(all); }
    }

    class PicTextDialog : CardDialog
    {
        readonly Button area, clip, file, copy; readonly ComboBox lang; readonly CheckBox join; readonly TextBox box; readonly Label says; List<string> lines = new List<string>(); List<KeyValuePair<string, string>> langs = new List<KeyValuePair<string, string>>(); Bitmap last;
        internal static Func<IWin32Window, string> Pick = o => { using (var d = new OpenFileDialog { CheckFileExists = true, Title = L.T("Pick a picture"), Filter = L.T("Pictures") + "|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff" }) return d.ShowDialog(o) == DialogResult.OK ? d.FileName : null; };
        internal static Func<Bitmap> Clip = () => { try { var i = Clipboard.GetImage(); return i == null ? null : new Bitmap(i); } catch (System.Runtime.InteropServices.ExternalException) { return null; } };
        internal static Func<Rectangle, Bitmap> Shot = r => { var b = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppPArgb); using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size); return b; };
        public static void Open(IWin32Window owner) { using (var d = new PicTextDialog()) d.ShowDialog(owner); }

        internal PicTextDialog() : base("Copy the text out of a picture", 700)
        {
            var p = Part("Where's the text?", "An error message, a photo of a letter, a slide in a video: get the words as text you can copy. Everything stays on this PC."); area = Ui.Btn("A part of the screen", async (s, e) => await Area(), true); clip = Ui.Btn("Paste a picture", async (s, e) => { var b = Clip(); if (b == null) Tell(says, Sev.Info, L.T("There's no picture to paste. Copy one first, or press Win+Shift+S.")); else await Take(b); }); file = Ui.Btn("Open a picture…", async (s, e) => { string at = Pick(this); if (at != null) await TakeFile(at); }); Row(p, area, clip, file);
            lang = Ui.Combo(230); lang.AccessibleName = L.T("Language of the text"); Row(p, Word("Language of the text"), lang, Ui.Btn("Add a language", (s, e) => Util.Open("ms-settings:regionlanguage"))); says = Says(p);
            var q = Part("The text", null); box = new TextBox { Multiline = true, Width = Inside, Height = Ui.S(230), BackColor = Theme.Panel2, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true, Margin = new Padding(0, Ui.S(8), 0, 0), AccessibleName = L.T("The text") }; Ui.DarkScroll(box); q.Controls.Add(box);
            join = Tick("Join the lines", false); join.CheckedChanged += (s, e) => Show_(); copy = Ui.Btn("Copy the text", (s, e) => { if (box.TextLength == 0) return; bool ok = GameShareDialog.Put(box.Text); Tell(says, ok ? Sev.Good : Sev.Warn, L.T(ok ? "Copied. Paste it with Ctrl+V." : "Another program holds the clipboard. Try again.")); }); Row(q, copy, join); copy.Enabled = false; box.TextChanged += (s, e) => copy.Enabled = box.TextLength > 0;
            AllowDrop = true; DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; DragDrop += async (s, e) => { var g = e.Data.GetData(DataFormats.FileDrop) as string[]; if (g != null && g.Length > 0) await TakeFile(g[0]); };
            KeyPreview = true; KeyDown += async (s, e) => { if (e.KeyData == (Keys.Control | Keys.V) && !box.Focused) { e.Handled = true; var b = Clip(); if (b != null) await Take(b); } }; lang.SelectedIndexChanged += async (s, e) => { if (last != null) await Again(); }; FormClosed += (s, e) => { if (last != null) last.Dispose(); }; Ready(); Shown += async (s, e) => await Fill();
        }
        internal string Said { get { return says.Text; } } internal TextBox Box { get { return box; } } internal CheckBox JoinTick { get { return join; } }

        internal async Task Fill()
        {
            await Task.Run(() => { try { langs = PicText.Languages(); } catch (Exception ex) { Util.Log("Text from a picture: " + ex.Message); langs = new List<KeyValuePair<string, string>>(); } }); if (closing || IsDisposed) return; lang.Items.Clear(); foreach (var l in langs) lang.Items.Add(l.Value); bool ok = langs.Count > 0; if (ok) lang.SelectedIndex = 0; area.Enabled = clip.Enabled = file.Enabled = ok;
            if (!ok) Tell(says, Sev.Warn, L.T("Windows has no text reader for a language on this PC. “Add a language” opens the right page: pick your language, then “Optical character recognition”."));
        }

        async Task Area()
        {
            var all = SystemInformation.VirtualScreen; var hide = new List<Form>(); foreach (var f in Application.OpenForms.Cast<Form>().Where(f => f.Visible && f.TopLevel)) hide.Add(f); var clear = hide.Where(f => f.AllowTransparency).ToList(); foreach (var f in hide) f.Opacity = 0; await Task.Delay(300); Bitmap shot = null; try { shot = Shot(all); } catch (System.ComponentModel.Win32Exception ex) { Util.Log("Text from the screen: " + ex.Message); }
            Bitmap cut = null; if (shot != null) using (var d = new AreaPick(shot, all)) { d.ShowDialog(this); cut = d.Cut; } foreach (var f in hide) if (!f.IsDisposed) { f.Opacity = 1; if (!clear.Contains(f)) f.AllowTransparency = false; } Activate(); if (cut != null) await Take(cut); else if (shot == null) Tell(says, Sev.Warn, L.T("Windows doesn't let the screen be read right now."));
        }

        internal async Task TakeFile(string path) { Bitmap b = null; try { b = PicText.Load(path); } catch (Exception ex) { Util.Log("Text from a picture: " + ex.Message); } if (b == null) Tell(says, Sev.Warn, L.T("That file isn't a picture this program can open.")); else await Take(b); }
        internal async Task Take(Bitmap b) { if (last != null) last.Dispose(); last = b; await Again(); }
        async Task Again()
        {
            if (lang.SelectedIndex < 0) return; string tag = langs[lang.SelectedIndex].Key; var b = last; area.Enabled = clip.Enabled = file.Enabled = lang.Enabled = false; Tell(says, Sev.Info, L.T("Reading…")); List<string> l = null; string err = null; await Task.Run(() => { try { l = PicText.Read(b, tag); } catch (Exception ex) { err = (ex.InnerException ?? ex).Message; Util.Log("Text from a picture: " + ex); } }); if (closing || IsDisposed) return; area.Enabled = clip.Enabled = file.Enabled = lang.Enabled = true;
            if (err != null || l == null) { Tell(says, Sev.Warn, L.F("That didn't work: {0}", err ?? L.T("Windows can't read this language."))); return; } lines = l; Show_(); Tell(says, l.Count > 0 ? Sev.Good : Sev.Info, l.Count > 0 ? L.F("{0} found. Check it: 0 and O or 1 and l can be mixed up.", Util.Plural(l.Count, "line", "lines")) : L.T("No text found in it. Take a closer or sharper picture, with only the text in it."));
        }
        void Show_() { box.Text = PicText.Join(lines, join.Checked); }
    }
}
