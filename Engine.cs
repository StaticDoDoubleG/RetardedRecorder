// RetardedRecorder shared engine: screenshot (GDI), recording (ffmpeg gdigrab), region selector, global hotkeys.
// C# 5 syntax only: compiled both by Windows' built-in csc.exe (.NET Framework, Win7+) and by the .NET 8 WinUI 3 app (Win10+).
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RetardedRecorder
{
    // UI language follows the Windows display language: Korean if it is Korean, English otherwise.
    public static class L
    {
        public static readonly bool Ko = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ko";
        public static string T(string ko, string en) { return Ko ? ko : en; }
    }

    // What the engine needs from whichever UI hosts it.
    public interface ICaptureHost
    {
        Rectangle WindowBounds { get; }   // in physical screen pixels
        void HideForShot();               // make the window invisible for a moment
        void ShowAfterShot();
        void MinimizeForRecording();
        void RestoreAfterRecording();
        void RunOnUi(Action a);
    }

    public class CaptureEngine : IDisposable
    {
        readonly ICaptureHost host;
        readonly HotkeyWindow hotkeys;
        Process ffmpeg;
        string currentVideo;
        readonly Stopwatch watch = new Stopwatch();
        bool busy;

        public readonly string PictureDir, VideoDir;
        public string LastFile { get; private set; }
        public bool IsRecording { get { return ffmpeg != null; } }
        public bool RecordingRegion { get; private set; }
        public bool MinimizedForRecording { get; private set; }
        public TimeSpan Elapsed { get { return watch.Elapsed; } }

        public event Action<string, bool> StatusChanged;   // message, isError
        public event Action RecordingChanged;
        public event Action FilesChanged;                  // a new screenshot / video was saved

        public CaptureEngine(ICaptureHost host)
        {
            this.host = host;
            PictureDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "RetardedRecorder");
            VideoDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "RetardedRecorder");
            hotkeys = new HotkeyWindow(this);
        }

        public string RegisterHotkeys() { return hotkeys.RegisterAll(); }

        public void Dispose()
        {
            if (ffmpeg != null) StopRecord();
            hotkeys.Dispose();
        }

        void Status(string msg, bool error) { var h = StatusChanged; if (h != null) h(msg, error); }
        void Changed() { var h = RecordingChanged; if (h != null) h(); }

        // ---------- Screenshot ----------
        static Bitmap Grab(Rectangle r)
        {
            var bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
                g.CopyFromScreen(r.Left, r.Top, 0, 0, r.Size, CopyPixelOperation.SourceCopy);
            return bmp;
        }

        public void CaptureFull()
        {
            if (busy || IsRecording) return;
            busy = true;
            host.HideForShot();
            try { using (var bmp = Grab(SystemInformation.VirtualScreen)) SaveShot(bmp); }
            finally { host.ShowAfterShot(); busy = false; }
        }

        public void CaptureRegion()
        {
            if (busy || IsRecording) return;
            busy = true;
            host.HideForShot();
            try
            {
                Rectangle r = SelectRegion();
                if (r.Width > 1 && r.Height > 1) using (var bmp = Grab(r)) SaveShot(bmp);
            }
            finally { host.ShowAfterShot(); busy = false; }
        }

        static Rectangle SelectRegion()
        {
            Rectangle vs = SystemInformation.VirtualScreen;
            using (var frozen = Grab(vs))
            using (var sel = new RegionSelector(frozen, vs))
            {
                if (sel.ShowDialog() != DialogResult.OK) return Rectangle.Empty;
                Rectangle r = sel.Selection;
                r.Offset(vs.Left, vs.Top);
                return r;
            }
        }

        void SaveShot(Bitmap bmp)
        {
            try
            {
                Directory.CreateDirectory(PictureDir);
                string path = Path.Combine(PictureDir, "RetardedRecorder_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png");
                bmp.Save(path, ImageFormat.Png);
                try { Clipboard.SetImage(bmp); } catch { }
                LastFile = path;
                FireFilesChanged();
                Status(L.T("이미지 저장 + 클립보드 복사: ", "Saved + copied to clipboard: ") + Path.GetFileName(path), false);
            }
            catch (Exception ex) { Status(L.T("저장 실패: ", "Save failed: ") + ex.Message, true); }
        }

        // ---------- Recording ----------
        public static string FindFfmpeg()
        {
            string[] near = {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg.exe"),
                Path.Combine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."), "ffmpeg.exe") };
            foreach (string p in near) if (File.Exists(p)) return Path.GetFullPath(p);
            foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                try { string p = Path.Combine(dir.Trim().Trim('"'), "ffmpeg.exe"); if (File.Exists(p)) return p; }
                catch { }
            }
            return null;
        }

        public void ToggleRecord(bool region)
        {
            if (ffmpeg != null) { StopRecord(); return; }
            if (busy) return;

            string exe = FindFfmpeg();
            if (exe == null) { Status(L.T("ffmpeg.exe가 없습니다. RetardedRecorder.exe 옆에 두세요.", "ffmpeg.exe not found. Put it next to RetardedRecorder.exe."), true); return; }

            Rectangle r;
            if (region)
            {
                busy = true; host.HideForShot();
                try { r = SelectRegion(); } finally { host.ShowAfterShot(); busy = false; }
            }
            else r = SystemInformation.VirtualScreen;
            if (r.Width < 16 || r.Height < 16) return;
            r.Width &= ~1; r.Height &= ~1;

            Directory.CreateDirectory(VideoDir);
            currentVideo = Path.Combine(VideoDir, "RetardedRecorder_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".mp4");
            string args = string.Format(
                "-hide_banner -loglevel error -y -f gdigrab -framerate 30 -draw_mouse 1 -offset_x {0} -offset_y {1} -video_size {2}x{3} -i desktop " +
                "-c:v libx264 -preset ultrafast -crf 23 -pix_fmt yuv420p -movflags +faststart \"{4}\"",
                r.Left, r.Top, r.Width, r.Height, currentVideo);

            var psi = new ProcessStartInfo(exe, args);
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            psi.RedirectStandardInput = true; psi.RedirectStandardError = true;
            try
            {
                ffmpeg = Process.Start(psi);
                ffmpeg.ErrorDataReceived += delegate { };
                ffmpeg.BeginErrorReadLine();
                ffmpeg.EnableRaisingEvents = true;
                ffmpeg.Exited += OnExited;
            }
            catch (Exception ex) { ffmpeg = null; Status(L.T("녹화 시작 실패: ", "Failed to start recording: ") + ex.Message, true); return; }

            RecordingRegion = region;
            watch.Reset(); watch.Start();
            Status(L.T("녹화 중: ", "Recording: ") + r.Width + "x" + r.Height, false);
            Changed();
            if (r.IntersectsWith(host.WindowBounds)) { MinimizedForRecording = true; host.MinimizeForRecording(); }
        }

        void OnExited(object sender, EventArgs e)
        {
            host.RunOnUi(delegate
            {
                if (ffmpeg == null) return;
                ffmpeg = null;
                EndRecordingUi();
                Status(L.T("녹화가 예기치 않게 종료되었습니다.", "Recording stopped unexpectedly."), true);
            });
        }

        public void StopRecord()
        {
            Process p = ffmpeg;
            if (p == null) return;
            ffmpeg = null;
            try
            {
                p.StandardInput.Write("q");
                p.StandardInput.Flush();
                if (!p.WaitForExit(10000)) p.Kill();
            }
            catch { }
            LastFile = currentVideo;
            EndRecordingUi();
            FireFilesChanged();
            Status(L.T("영상 저장: ", "Video saved: ") + Path.GetFileName(currentVideo), false);
        }

        void EndRecordingUi()
        {
            watch.Stop();
            Changed();
            if (MinimizedForRecording) { MinimizedForRecording = false; host.RestoreAfterRecording(); }
        }

        // ---------- Misc ----------
        void FireFilesChanged() { var h = FilesChanged; if (h != null) h(); }

        // Saved screenshots + videos, newest first.
        public FileInfo[] RecentFiles(int max)
        {
            var list = new System.Collections.Generic.List<FileInfo>();
            foreach (string dir in new[] { PictureDir, VideoDir })
            {
                try
                {
                    if (!Directory.Exists(dir)) continue;
                    foreach (string p in Directory.GetFiles(dir, "RetardedRecorder_*"))
                    {
                        string ext = Path.GetExtension(p).ToLowerInvariant();
                        if (ext == ".png" || ext == ".mp4") list.Add(new FileInfo(p));
                    }
                }
                catch { }
            }
            list.Sort(delegate(FileInfo a, FileInfo b) { return b.LastWriteTime.CompareTo(a.LastWriteTime); });
            if (list.Count > max) list.RemoveRange(max, list.Count - max);
            return list.ToArray();
        }

        public static bool IsVideo(FileInfo f) { return f.Extension.ToLowerInvariant() == ".mp4"; }

        public static void OpenFile(string path)
        {
            try { var psi = new ProcessStartInfo(path); psi.UseShellExecute = true; Process.Start(psi); } catch { }
        }

        public void RevealLast()
        {
            if (LastFile != null && File.Exists(LastFile))
                Process.Start("explorer.exe", "/select,\"" + LastFile + "\"");
        }

        public static void OpenDir(string dir)
        {
            Directory.CreateDirectory(dir);
            Process.Start("explorer.exe", "\"" + dir + "\"");
        }

        // Hidden message-only window that receives WM_HOTKEY (works under both WinForms and WinUI message loops).
        class HotkeyWindow : NativeWindow, IDisposable
        {
            [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
            [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
            const uint CTRL_SHIFT_NOREPEAT = 0x2 | 0x4 | 0x4000;
            readonly CaptureEngine engine;

            public HotkeyWindow(CaptureEngine engine)
            {
                this.engine = engine;
                var cp = new CreateParams();
                cp.Parent = new IntPtr(-3); // HWND_MESSAGE
                CreateHandle(cp);
            }

            public string RegisterAll()
            {
                string failed = "";
                if (!RegisterHotKey(Handle, 1, CTRL_SHIFT_NOREPEAT, (uint)Keys.D1)) failed += " Ctrl+Shift+1";
                if (!RegisterHotKey(Handle, 2, CTRL_SHIFT_NOREPEAT, (uint)Keys.D2)) failed += " Ctrl+Shift+2";
                if (!RegisterHotKey(Handle, 3, CTRL_SHIFT_NOREPEAT, (uint)Keys.R)) failed += " Ctrl+Shift+R";
                if (!RegisterHotKey(Handle, 4, CTRL_SHIFT_NOREPEAT, (uint)Keys.D3)) failed += " Ctrl+Shift+3";
                return failed;
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x0312)
                {
                    switch (m.WParam.ToInt32())
                    {
                        case 1: engine.CaptureRegion(); break;
                        case 2: engine.CaptureFull(); break;
                        case 3: engine.ToggleRecord(false); break;
                        case 4: engine.ToggleRecord(true); break;
                    }
                }
                base.WndProc(ref m);
            }

            public void Dispose()
            {
                for (int i = 1; i <= 4; i++) UnregisterHotKey(Handle, i);
                DestroyHandle();
            }
        }
    }

    // Full-screen overlay over a frozen screenshot; drag to pick a rectangle, Esc / right-click to cancel.
    public class RegionSelector : Form
    {
        readonly Bitmap frozen;
        Point start;
        bool dragging;
        public Rectangle Selection;

        public RegionSelector(Bitmap frozen, Rectangle bounds)
        {
            this.frozen = frozen;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            TopMost = true;
            ShowInTaskbar = false;
            Cursor = Cursors.Cross;
            DoubleBuffered = true;
            KeyPreview = true;
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); Activate(); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) DialogResult = DialogResult.Cancel; }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { DialogResult = DialogResult.Cancel; return; }
            dragging = true; start = e.Location; Selection = Rectangle.Empty;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!dragging) return;
            Selection = Rectangle.FromLTRB(Math.Min(start.X, e.X), Math.Min(start.Y, e.Y), Math.Max(start.X, e.X), Math.Max(start.Y, e.Y));
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (!dragging) return;
            dragging = false;
            DialogResult = (Selection.Width > 1 && Selection.Height > 1) ? DialogResult.OK : DialogResult.Cancel;
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.DrawImageUnscaled(frozen, 0, 0);
            using (var dim = new SolidBrush(Color.FromArgb(110, 0, 0, 0)))
            using (var region = new Region(ClientRectangle))
            {
                if (Selection.Width > 0) region.Exclude(Selection);
                g.FillRegion(dim, region);
            }
            if (Selection.Width > 0)
            {
                using (var pen = new Pen(Color.FromArgb(40, 160, 255), 1)) g.DrawRectangle(pen, Selection);
                string label = Selection.Width + " x " + Selection.Height;
                using (var font = new Font("Segoe UI", 9))
                using (var bg = new SolidBrush(Color.FromArgb(180, 0, 0, 0)))
                {
                    SizeF sz = g.MeasureString(label, font);
                    float y = Selection.Top - sz.Height - 2; if (y < 0) y = Selection.Top + 2;
                    g.FillRectangle(bg, Selection.Left, y, sz.Width, sz.Height);
                    g.DrawString(label, font, Brushes.White, Selection.Left, y);
                }
            }
            else
            {
                using (var font = new Font("Segoe UI", 11))
                    g.DrawString(L.T("드래그해서 영역 선택  ·  Esc/우클릭 취소", "Drag to select an area  ·  Esc / right-click to cancel"), font, Brushes.White, 20, 20);
            }
        }
    }
}
