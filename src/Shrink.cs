using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Img = System.Windows.Media.Imaging;

namespace PCTuner
{
    // Windows' own media parts (WinRT), called by name: the .NET this program is made with doesn't know them.
    static class WinRt
    {
        static Type ext;
        internal static Type T(string name) { return Type.GetType("Windows." + name + ", Windows, ContentType=WindowsRuntime", true); }
        internal static object Get(object o, Type t, string name) { return t.GetProperty(name).GetValue(o, null); }
        internal static void Set(object o, Type t, string name, object v) { t.GetProperty(name).SetValue(o, v, null); }
        static Type Ext { get { return ext ?? (ext = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089").GetType("System.WindowsRuntimeSystemExtensions", true)); } }

        // Waits for something that answers with an object of the type.
        internal static object Wait(object op, Type result, CancellationToken stop)
        {
            var m = Ext.GetMethods().First(x => x.Name == "AsTask" && x.IsGenericMethodDefinition && x.GetGenericArguments().Length == 1 && x.GetParameters().Length == 2 && x.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1").MakeGenericMethod(result); var t = (Task)m.Invoke(null, new object[] { op, stop }); try { t.Wait(); } catch (AggregateException ex) { throw ex.GetBaseException(); } return t.GetType().GetProperty("Result").GetValue(t, null);
        }

        // Waits for something that only tells how far it is (0 to 100).
        internal static void Wait(object op, Action<double> far, CancellationToken stop)
        {
            var m = Ext.GetMethods().First(x => x.Name == "AsTask" && x.IsGenericMethodDefinition && x.GetGenericArguments().Length == 1 && x.GetParameters().Length == 3 && x.GetParameters()[0].ParameterType.Name == "IAsyncActionWithProgress`1").MakeGenericMethod(typeof(double)); var t = (Task)m.Invoke(null, new object[] { op, stop, new Far { Tell = far } }); try { t.Wait(); } catch (AggregateException ex) { throw ex.GetBaseException(); }
        }
        class Far : IProgress<double> { public Action<double> Tell; public void Report(double v) { if (Tell != null) Tell(v); } }
        internal static object File_(string path, CancellationToken stop) { var t = T("Storage.StorageFile"); return Wait(t.GetMethod("GetFileFromPathAsync").Invoke(null, new object[] { path }), t, stop); }
    }

    // "Shrink photos and videos": smaller copies next to the originals, for sending or to save room. The originals are never touched.
    static class Shrink
    {
        internal const string PhotoEnds = @"\.(?:jpe?g|png|bmp|tiff?|heic|heif|webp)$", VideoEnds = @"\.(?:mp4|mov|m4v|avi|wmv|mkv|3gp|mts|m2ts)$";
        internal static readonly int[] Sides = { 1600, 2560, 4000, 0 }, Heights = { 720, 1080, 1440, 0 };
        internal class One { public string Path, Out, Problem; public long Was, Now = -1; public bool Video; }

        internal static bool Fits(string f) { return Regex.IsMatch(f, PhotoEnds + "|" + VideoEnds, RegexOptions.IgnoreCase); }
        // "Smaller" beside the file, with a number when the name is taken.
        internal static string Target(string path, string ext) { string dir = Path.Combine(Path.GetDirectoryName(path), L.T("Smaller")); Directory.CreateDirectory(dir); return Versions.Free(dir, Path.GetFileNameWithoutExtension(path), ext); }

        static bool SeeThrough(Img.BitmapSource b)
        {
            var f = b.Format; if (f != System.Windows.Media.PixelFormats.Bgra32 && f != System.Windows.Media.PixelFormats.Pbgra32 && f != System.Windows.Media.PixelFormats.Rgba64 && f != System.Windows.Media.PixelFormats.Prgba64 && b.Palette == null) return false; double k = Math.Min(1, 300.0 / Math.Max(b.PixelWidth, b.PixelHeight)); var s = new Img.FormatConvertedBitmap(new Img.TransformedBitmap(b, new System.Windows.Media.ScaleTransform(k, k)), System.Windows.Media.PixelFormats.Bgra32, null, 0); var px = new byte[s.PixelWidth * 4 * s.PixelHeight]; s.CopyPixels(px, s.PixelWidth * 4, 0); for (int i = 3; i < px.Length; i += 4) if (px[i] < 250) return true; return false;
        }

        // side: the longer side at most, 0 = as it is. The day it was taken, the camera and which way is up are kept.
        internal static void Photo(One x, int side)
        {
            byte[] made; using (var f = new FileStream(x.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                Img.BitmapDecoder d; try { d = Img.BitmapDecoder.Create(f, Img.BitmapCreateOptions.PreservePixelFormat | Img.BitmapCreateOptions.IgnoreColorProfile, Img.BitmapCacheOption.OnLoad); } catch (NotSupportedException) { x.Problem = Regex.IsMatch(x.Path, @"\.hei[cf]$", RegexOptions.IgnoreCase) ? L.T("Windows can't open iPhone photos (HEIC) yet: get “HEIF Image Extensions” from the Microsoft Store, it's free.") : L.T("Windows can't open this kind of picture."); return; } catch (FileFormatException) { x.Problem = L.T("The file is damaged."); return; }
                if (d.Frames.Count > 1) { x.Problem = L.T("Has several pages or moves, so it stays."); return; } var b = d.Frames[0]; double k = side == 0 ? 1 : Math.Min(1, side / (double)Math.Max(b.PixelWidth, b.PixelHeight)); Img.BitmapSource small = k < 1 ? new Img.TransformedBitmap(b, new System.Windows.Media.ScaleTransform(k, k)) : (Img.BitmapSource)b; if (SeeThrough(b)) { if (k >= 1) { x.Problem = L.T("Has see-through parts, so only a smaller size would help."); return; } var p = new Img.PngBitmapEncoder(); p.Frames.Add(Img.BitmapFrame.Create(small)); using (var m = new MemoryStream()) { p.Save(m); made = m.ToArray(); } if (made.Length < x.Was * 0.9) Write(x, made, ".png"); else x.Problem = L.T("Small already"); return; }
                Img.BitmapMetadata meta = null; try { var old = b.Metadata as Img.BitmapMetadata; if (old != null && old.Format == "jpg") meta = old.Clone(); else if (old != null) { meta = new Img.BitmapMetadata("jpg"); if (old.DateTaken != null) meta.DateTaken = old.DateTaken; foreach (var q in new[] { "/app1/ifd/{ushort=274}" }) { object v = null; try { v = old.GetQuery("/ifd/{ushort=274}"); } catch (Exception) { } if (v != null) meta.SetQuery(q, v); } } } catch (Exception) { meta = null; }
                Func<Img.BitmapMetadata, byte[]> make = w => { var e = new Img.JpegBitmapEncoder { QualityLevel = 82 }; e.Frames.Add(Img.BitmapFrame.Create(small, null, w, b.ColorContexts)); using (var m = new MemoryStream()) { e.Save(m); return m.ToArray(); } }; try { made = make(meta); } catch (Exception) { made = Upright(b, small); }
            }
            if (made.Length < x.Was * 0.9) Write(x, made, ".jpg"); else x.Problem = L.T("Small already");
        }

        // When a camera's own notes can't be copied: the picture is turned the right way round instead.
        static byte[] Upright(Img.BitmapFrame b, Img.BitmapSource small) { int turn = 0; try { object v = ((Img.BitmapMetadata)b.Metadata).GetQuery("System.Photo.Orientation"); int o = Convert.ToInt32(v); turn = o == 3 ? 180 : o == 6 ? 90 : o == 8 ? 270 : 0; } catch (Exception) { } if (turn != 0) small = new Img.TransformedBitmap(small, new System.Windows.Media.RotateTransform(turn)); var e = new Img.JpegBitmapEncoder { QualityLevel = 82 }; e.Frames.Add(Img.BitmapFrame.Create(small)); using (var m = new MemoryStream()) { e.Save(m); return m.ToArray(); } }

        static void Write(One x, byte[] made, string ext) { string to = Target(x.Path, ext); File.WriteAllBytes(to, made); try { File.SetLastWriteTime(to, File.GetLastWriteTime(x.Path)); } catch (IOException) { } x.Out = to; x.Now = made.Length; }

        // What a video needs: about a tenth of a bit for each point of each picture (H.264).
        internal static long Bits(int w, int h, double fps) { return (long)(w * (double)h * Math.Max(10, Math.Min(60, fps)) * 0.09); }

        // height: the shorter side at most, 0 = as it is.
        internal static void Video(One x, int height, Action<double> far, CancellationToken stop)
        {
            Type prof = WinRt.T("Media.MediaProperties.MediaEncodingProfile"), vid = WinRt.T("Media.MediaProperties.VideoEncodingProperties"), aud = WinRt.T("Media.MediaProperties.AudioEncodingProperties"), rate = WinRt.T("Media.MediaProperties.MediaRatio"), quality = WinRt.T("Media.MediaProperties.VideoEncodingQuality"), coder = WinRt.T("Media.Transcoding.MediaTranscoder"), ready = WinRt.T("Media.Transcoding.PrepareTranscodeResult"), file = WinRt.T("Storage.StorageFile"), props = WinRt.T("Storage.FileProperties.VideoProperties"), content = WinRt.T("Storage.FileProperties.StorageItemContentProperties");
            object from; int w, h; double fps; long had; try
            {
                from = WinRt.File_(x.Path, stop); object p = WinRt.Wait(prof.GetMethod("CreateFromFileAsync").Invoke(null, new[] { from }), prof, stop), v = WinRt.Get(p, prof, "Video"); if (v == null) { x.Problem = L.T("There's no picture in this file."); return; } w = (int)(uint)WinRt.Get(v, vid, "Width"); h = (int)(uint)WinRt.Get(v, vid, "Height"); object r = WinRt.Get(v, vid, "FrameRate"); uint a = (uint)WinRt.Get(r, rate, "Numerator"), b = (uint)WinRt.Get(r, rate, "Denominator"); fps = b == 0 || a == 0 ? 30 : a / (double)b; var info = WinRt.Wait(content.GetMethod("GetVideoPropertiesAsync").Invoke(WinRt.Get(from, file, "Properties"), null), props, stop); double secs = ((TimeSpan)WinRt.Get(info, props, "Duration")).TotalSeconds; had = secs > 0.5 ? (long)(x.Was * 8 / secs) : 0;
            }
            catch (OperationCanceledException) { throw; } catch (Exception ex) { Util.Log("Shrink: " + ex.Message); x.Problem = Cant(x.Path); return; }
            if (w < 16 || h < 16) { x.Problem = Cant(x.Path); return; } int low = Math.Min(w, h); double k = height == 0 || low <= height ? 1 : height / (double)low; int nw = (int)Math.Round(w * k / 2) * 2, nh = (int)Math.Round(h * k / 2) * 2; double nf = Math.Min(60, fps); long bits = Math.Max(400000, Bits(nw, nh, nf)); if (had > 0 && bits + 160000 > had * 0.85) { x.Problem = L.T("Small already"); return; }
            object to = prof.GetMethod("CreateMp4").Invoke(null, new[] { Enum.ToObject(quality, 1) }), tv = WinRt.Get(to, prof, "Video"), tr = WinRt.Get(tv, vid, "FrameRate"); /* The sides as they are in the file: for a phone held upright, Windows turns them itself. */ WinRt.Set(tv, vid, "Width", (uint)nw); WinRt.Set(tv, vid, "Height", (uint)nh); WinRt.Set(tv, vid, "Bitrate", (uint)bits); WinRt.Set(tr, rate, "Numerator", (uint)Math.Round(nf * 1000)); WinRt.Set(tr, rate, "Denominator", 1000u);
            string path = Target(x.Path, ".mp4"); bool ok = false; try
            {
                File.WriteAllBytes(path, new byte[0]); object goal = WinRt.File_(path, stop), c = Activator.CreateInstance(coder), can = WinRt.Wait(coder.GetMethod("PrepareFileTranscodeAsync").Invoke(c, new[] { from, goal, to }), ready, stop); if (!(bool)WinRt.Get(can, ready, "CanTranscode")) { Util.Log("Shrink: " + WinRt.Get(can, ready, "FailureReason")); x.Problem = Cant(x.Path); return; } WinRt.Wait(ready.GetMethod("TranscodeAsync").Invoke(can, null), far, stop);
                long now = new FileInfo(path).Length; if (now < 1000) { x.Problem = Cant(x.Path); return; } if (now > x.Was * 0.95) { x.Problem = L.T("Small already"); return; } File.SetLastWriteTime(path, File.GetLastWriteTime(x.Path)); x.Out = path; x.Now = now; ok = true;
            }
            finally { if (!ok) try { File.Delete(path); } catch (Exception) { } }
        }

        static string Cant(string path) { return Regex.IsMatch(path, @"\.(?:mov|mp4|m4v|mkv)$", RegexOptions.IgnoreCase) ? L.T("Windows can't open this video. New phones record in HEVC: “HEVC Video Extensions” from the Microsoft Store adds that.") : L.T("Windows can't open this kind of video."); }

        internal static void Do(One x, int side, int height, Action<double> far, CancellationToken stop) { try { if (x.Video) Video(x, height, far, stop); else Photo(x, side); } catch (OperationCanceledException) { throw; } catch (Exception ex) { Util.Log("Shrink: " + ex); x.Problem = ex is IOException || ex is UnauthorizedAccessException ? ex.Message : L.T("That didn't work with this file."); } }
    }

    class ShrinkDialog : ListDialog
    {
        readonly ComboBox photo, video; readonly Button go, show; List<Shrink.One> files = new List<Shrink.One>(); CancellationTokenSource stop; string where;
        internal static Func<IWin32Window, string[]> Pick = o => { using (var d = new OpenFileDialog { Multiselect = true, CheckFileExists = true, Title = L.T("Pick the photos and videos (Ctrl+A picks all)"), Filter = L.T("Photos and videos") + "|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff;*.heic;*.heif;*.webp;*.mp4;*.mov;*.m4v;*.avi;*.wmv;*.mkv;*.3gp;*.mts;*.m2ts" }) return d.ShowDialog(o) == DialogResult.OK ? d.FileNames : null; };
        public static void Open(IWin32Window owner) { using (var d = new ShrinkDialog()) d.ShowDialog(owner); }

        internal ShrinkDialog() : this(Ui.Combo(210), Ui.Combo(210)) { }
        ShrinkDialog(ComboBox photo, ComboBox video) : base("Shrink photos and videos", 860, 620, "Makes smaller copies, for sending or to save room. They go into a folder called “Smaller” next to the originals, and the originals stay as they are. All of it happens on this PC.", "Look at the copies before you delete an original: what's left out doesn't come back.", Strip(Word("Photos"), photo, Word("  " + L.T("Videos")), video))
        {
            this.photo = photo; this.video = video; foreach (var s in new[] { "For sending (1600 wide)", "For the screen (2560 wide)", "For printing (4000 wide)", "Same size, smaller file" }) photo.Items.Add(L.T(s)); foreach (var s in new[] { "For sending (720p)", "Full HD (1080p)", "1440p", "Same size, smaller file" }) video.Items.Add(L.T(s)); photo.SelectedIndex = Math.Min(3, Math.Max(0, Settings.Int("shrinkPhoto", 1))); video.SelectedIndex = Math.Min(3, Math.Max(0, Settings.Int("shrinkVideo", 1))); photo.AccessibleName = L.T("Photos"); video.AccessibleName = L.T("Videos"); photo.SelectedIndexChanged += (s, e) => { Settings.SetInt("shrinkPhoto", photo.SelectedIndex); Again(); }; video.SelectedIndexChanged += (s, e) => { Settings.SetInt("shrinkVideo", video.SelectedIndex); Again(); };
            Ui.Col(grid, "File", 40); Ui.Col(grid, "Now", 13); Ui.Col(grid, "Smaller", 13); Ui.Col(grid, "", 34); Ui.Wrap(grid, 3); go = Ui.Btn("Make them smaller", async (s, e) => { if (stop != null) stop.Cancel(); else await Go(); }, true); show = Ui.Btn("Open the folder", (s, e) => { if (where != null && Power.Armed) Util.Open(where); }); var pick = Ui.Btn("Pick files…", (s, e) => { var f = Pick(this); if (f != null) Take(f); }); foot.Controls.Add(go); foot.Controls.Add(pick); foot.Controls.Add(show); show.Visible = false; go.Enabled = false;
            AllowDrop = true; DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) && stop == null ? DragDropEffects.Copy : DragDropEffects.None; DragDrop += (s, e) => Take((string[])e.Data.GetData(DataFormats.FileDrop)); FormClosing += (s, e) => { if (stop != null) stop.Cancel(); }; Ui.Empty(grid, "Pick photos and videos, or drop them here.", false);
        }
        internal string Answer { get { return says.Text; } }
        internal void Rules(int p, int v) { photo.SelectedIndex = p; video.SelectedIndex = v; }

        internal void Take(string[] f)
        {
            if (stop != null || f == null) return; files = f.SelectMany(x => Directory.Exists(x) ? Directory.GetFiles(x) : new[] { x }).Where(x => File.Exists(x) && Shrink.Fits(x)).Distinct(StringComparer.OrdinalIgnoreCase).Take(3000).Select(x => new Shrink.One { Path = x, Was = new FileInfo(x).Length, Video = Regex.IsMatch(x, Shrink.VideoEnds, RegexOptions.IgnoreCase) }).OrderByDescending(x => x.Was).ToList(); where = null; show.Visible = false; Again();
        }
        void Again() { if (stop != null) return; foreach (var x in files) { x.Now = -1; x.Out = x.Problem = null; } grid.Rows.Clear(); foreach (var x in files) grid.Rows.Add(Path.GetFileName(x.Path), Util.Size(x.Was), "", ""); if (files.Count > 0) grid.ClearSelection(); go.Enabled = files.Count > 0; int v = files.Count(x => x.Video); Tell(Sev.Info, files.Count == 0 ? "" : L.F("{0}, {1} together.", Util.Plural(files.Count, "file", "files"), Util.Size(files.Sum(x => x.Was))) + (v > 0 ? " " + L.T("Videos take a while.") : "")); }

        internal async Task Go()
        {
            if (stop != null || files.Count == 0) return; var c = stop = new CancellationTokenSource(); int side = Shrink.Sides[photo.SelectedIndex], height = Shrink.Heights[video.SelectedIndex]; photo.Enabled = video.Enabled = false; go.Text = L.T("Stop"); bar.Maximum = 1000; bar.Visible = true; bool cut = false; int n = 0;
            try { foreach (var x in files) { int row = n++; Tell(Sev.Info, L.F("{0} of {1}: {2}", n, files.Count, Path.GetFileName(x.Path))); double done = (n - 1.0) / files.Count; bar.Value = Math.Min(1000, (int)(done * 1000)); if (row < grid.Rows.Count) grid.Rows[row].Cells[3].Value = L.T("Working on it…"); int seen = -1; await Task.Run(() => Shrink.Do(x, side, height, p => { int now = (int)p; if (now == seen) return; seen = now; try { BeginInvoke((Action)(() => { if (closing || IsDisposed || row >= grid.Rows.Count || x.Now >= 0) return; grid.Rows[row].Cells[3].Value = now + "%"; bar.Value = Math.Max(0, Math.Min(1000, (int)((done + p / 100 / files.Count) * 1000))); })); } catch (InvalidOperationException) { } }, c.Token)); if (closing || IsDisposed) return; var cells = grid.Rows[row].Cells; cells[2].Value = x.Now >= 0 ? Util.Size(x.Now) : ""; cells[3].Value = x.Now >= 0 ? L.F("{0}% smaller", (int)Math.Round(100 - x.Now * 100.0 / x.Was)) : x.Problem; cells[3].Style.ForeColor = x.Now >= 0 ? Theme.Good : Theme.Muted; if (x.Out != null) where = Path.GetDirectoryName(x.Out); } }
            catch (OperationCanceledException) { cut = true; } finally { stop = null; if (!closing && !IsDisposed) { photo.Enabled = video.Enabled = true; go.Text = L.T("Make them smaller"); bar.Visible = false; } } if (closing || IsDisposed) return; if (cut && n <= grid.Rows.Count) grid.Rows[n - 1].Cells[3].Value = L.T("Stopped"); var ok = files.Where(x => x.Now >= 0).ToList(); show.Visible = where != null; long save = ok.Sum(x => x.Was - x.Now); Tell(ok.Count == 0 ? Sev.Info : Sev.Good, (cut ? L.T("Stopped.") + " " : "") + (ok.Count == 0 ? L.T("Nothing to make smaller here.") : L.F("{0} made: {1} instead of {2}.", Util.Plural(ok.Count, "smaller copy", "smaller copies"), Util.Size(ok.Sum(x => x.Now)), Util.Size(ok.Sum(x => x.Was))) + " " + L.F("If you keep only the copies, that frees {0}.", Util.Size(save))));
        }
    }
}
