using System;
using System.IO;
using System.Runtime.InteropServices;
using RetardedRecorder;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Rect = System.Drawing.Rectangle;

namespace RetardedRecorderUI
{
    public sealed partial class MainWindow : Window, ICaptureHost
    {
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);

        const string AppName = "RetardedRecorder";
        const int BaseWidth = 440, BaseHeight = 400, PaneWidth = 280;

        readonly CaptureEngine engine;
        readonly AppWindow appWindow;
        readonly OverlappedPresenter presenter;
        readonly IntPtr hwnd;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };

        public MainWindow()
        {
            InitializeComponent();
            Title = AppName;

            hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            appWindow = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(hwnd));
            presenter = OverlappedPresenter.Create();
            presenter.IsMaximizable = false;
            presenter.IsResizable = false;
            appWindow.SetPresenter(presenter);

            ResizeForPane(false);
            var area = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary).WorkArea;
            appWindow.Move(new Windows.Graphics.PointInt32(area.X + (area.Width - appWindow.Size.Width) / 2, area.Y + (area.Height - appWindow.Size.Height) / 2));

            // App-drawn title bar (Mica runs under it); caption buttons follow the theme.
            ExtendsContentIntoTitleBar = true;
            SetTitleBar(AppTitleBar);
            appWindow.TitleBar.ButtonBackgroundColor = Colors.Transparent;
            appWindow.TitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
            Shell.ActualThemeChanged += (s, e) => ApplyCaptionColors();
            Shell.Loaded += (s, e) => ApplyCaptionColors();
            Activated += (s, e) => TitleText.Opacity = e.WindowActivationState == WindowActivationState.Deactivated ? 0.5 : 1.0;

            if (MicaController.IsSupported()) SystemBackdrop = new MicaBackdrop();                       // Windows 11
            else if (DesktopAcrylicController.IsSupported()) SystemBackdrop = new DesktopAcrylicBackdrop(); // Windows 10

            // app icon: taskbar / Alt+Tab and the app-drawn title bar
            string baseDir = AppContext.BaseDirectory;
            appWindow.SetIcon(Path.Combine(baseDir, "app.ico"));
            TitleIcon.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(Path.Combine(baseDir, "icon64.png")));

            ApplyTexts();

            engine = new CaptureEngine(this);
            engine.StatusChanged += (msg, err) =>
            {
                StatusText.Text = msg;
                StatusText.Foreground = err ? new SolidColorBrush(Windows.UI.Color.FromArgb(255, 224, 48, 48))
                                            : (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];
            };
            engine.RecordingChanged += UpdateRecUi;
            engine.FilesChanged += () => { if (Split.IsPaneOpen) RefreshFiles(); };
            string failed = engine.RegisterHotkeys();
            if (failed.Length > 0) StatusText.Text = L.T("단축키 등록 실패(다른 프로그램이 사용 중):", "Hotkey registration failed (in use by another app):") + failed;

            timer.Tick += (s, e) =>
            {
                var t = engine.Elapsed;
                TimeText.Text = string.Format("● {0:00}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds);
                appWindow.Title = engine.MinimizedForRecording ? TimeText.Text + L.T(" 녹화 중 - 클릭하면 정지", " Recording - click to stop") : AppName;
                TitleText.Text = AppName + "  " + TimeText.Text + L.T(" 녹화 중", " recording");
            };

            // Taskbar click on the minimized window while recording = stop
            appWindow.Changed += (s, e) =>
            {
                if (e.DidPresenterChange || e.DidSizeChange)
                    if (engine.IsRecording && engine.MinimizedForRecording && presenter.State != OverlappedPresenterState.Minimized)
                        engine.StopRecord();
            };

            Closed += (s, e) => engine.Dispose();
        }

        // All visible text follows the Windows display language (Korean / English).
        void ApplyTexts()
        {
            HdrRecord.Text = L.T("녹화", "Record");
            HdrShot.Text = L.T("스크린샷", "Screenshot");
            RecFullTitle.Text = L.T("● 전체 화면 녹화", "● Record screen");
            RecRegionTitle.Text = L.T("● 영역 녹화", "● Record area");
            ShotRegionTitle.Text = L.T("영역 캡처", "Capture area");
            ShotFullTitle.Text = L.T("전체 캡처", "Capture screen");
            BtnPics.Content = L.T("이미지 폴더", "Images");
            BtnVids.Content = L.T("영상 폴더", "Videos");
            ChkTop.Content = L.T("항상 위", "Always on top");
            PaneTitle.Text = L.T("캡처한 파일", "Captured files");
            ToolTipService.SetToolTip(BtnMenu, L.T("캡처한 파일 목록", "Captured files"));
            StatusText.Text = L.T("준비됨 · 녹화 중에는 창이 작업 표시줄로 내려가고, 다시 누르면 정지됩니다",
                                  "Ready · While recording the window goes to the taskbar; click it to stop");
        }

        void ResizeForPane(bool open)
        {
            double scale = GetDpiForWindow(hwnd) / 96.0;
            int w = BaseWidth + (open ? PaneWidth : 0);
            appWindow.Resize(new Windows.Graphics.SizeInt32((int)(w * scale), (int)(BaseHeight * scale)));
        }

        void Menu_Click(object s, RoutedEventArgs e)
        {
            try
            {
                Split.IsPaneOpen = !Split.IsPaneOpen;
                ResizeForPane(Split.IsPaneOpen);
                if (Split.IsPaneOpen) RefreshFiles();
            }
            catch (Exception ex) { StatusText.Text = L.T("오류: ", "Error: ") + ex.Message; }
        }

        void RefreshFiles()
        {
            FileList.Items.Clear();
            FileInfo[] files = engine.RecentFiles(200);
            if (files.Length == 0)
            {
                FileList.Items.Add(new TextBlock { Text = L.T("(아직 없음)", "(none yet)"), Opacity = 0.6, Margin = new Thickness(4, 8, 0, 0) });
                return;
            }
            foreach (FileInfo f in files)
            {
                bool video = CaptureEngine.IsVideo(f);
                var row = new StackPanel { Padding = new Thickness(0, 4, 0, 4), Tag = f.FullName };
                var text = row;
                text.Children.Add(new TextBlock { Text = f.LastWriteTime.ToString(L.Ko ? "M월 d일 HH:mm:ss" : "MMM d, HH:mm:ss"), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
                text.Children.Add(new TextBlock { Text = (video ? L.T("영상", "Video") : L.T("이미지", "Image")) + " · " + FormatSize(f.Length), FontSize = 12, Opacity = 0.7 });
                ToolTipService.SetToolTip(row, f.Name);
                FileList.Items.Add(row);
            }
        }

        static string FormatSize(long b)
        {
            if (b >= 1 << 20) return (b / 1048576.0).ToString("0.0") + " MB";
            return (b / 1024.0).ToString("0") + " KB";
        }

        void File_Click(object s, ItemClickEventArgs e)
        {
            var row = e.ClickedItem as FrameworkElement;
            if (row != null && row.Tag is string path) CaptureEngine.OpenFile(path);
        }

        void ApplyCaptionColors()
        {
            bool dark = Shell.ActualTheme == ElementTheme.Dark;
            var fg = dark ? Colors.White : Colors.Black;
            var tb = appWindow.TitleBar;
            tb.ButtonForegroundColor = fg;
            tb.ButtonHoverForegroundColor = fg;
            tb.ButtonPressedForegroundColor = fg;
            tb.ButtonInactiveForegroundColor = dark ? Windows.UI.Color.FromArgb(255, 120, 120, 120) : Windows.UI.Color.FromArgb(255, 150, 150, 150);
            tb.ButtonHoverBackgroundColor = dark ? Windows.UI.Color.FromArgb(25, 255, 255, 255) : Windows.UI.Color.FromArgb(25, 0, 0, 0);
            tb.ButtonPressedBackgroundColor = dark ? Windows.UI.Color.FromArgb(40, 255, 255, 255) : Windows.UI.Color.FromArgb(40, 0, 0, 0);
        }

        void UpdateRecUi()
        {
            bool rec = engine.IsRecording;
            string stop = L.T("■ 정지", "■ Stop");
            RecFullTitle.Text = rec && !engine.RecordingRegion ? stop : L.T("● 전체 화면 녹화", "● Record screen");
            RecRegionTitle.Text = rec && engine.RecordingRegion ? stop : L.T("● 영역 녹화", "● Record area");
            BtnRecFull.IsEnabled = !rec || !engine.RecordingRegion;
            BtnRecRegion.IsEnabled = !rec || engine.RecordingRegion;
            BtnShotRegion.IsEnabled = BtnShotFull.IsEnabled = !rec;
            if (rec) timer.Start(); else { timer.Stop(); TimeText.Text = ""; appWindow.Title = AppName; TitleText.Text = AppName; }
        }

        void RecFull_Click(object s, RoutedEventArgs e) { engine.ToggleRecord(false); }
        void RecRegion_Click(object s, RoutedEventArgs e) { engine.ToggleRecord(true); }
        void ShotRegion_Click(object s, RoutedEventArgs e) { engine.CaptureRegion(); }
        void ShotFull_Click(object s, RoutedEventArgs e) { engine.CaptureFull(); }
        void Pics_Click(object s, RoutedEventArgs e) { CaptureEngine.OpenDir(engine.PictureDir); }
        void Vids_Click(object s, RoutedEventArgs e) { CaptureEngine.OpenDir(engine.VideoDir); }
        void Status_Click(object s, RoutedEventArgs e) { engine.RevealLast(); }
        void Top_Changed(object s, RoutedEventArgs e) { presenter.IsAlwaysOnTop = ChkTop.IsChecked == true; }

        // ICaptureHost
        public Rect WindowBounds => new Rect(appWindow.Position.X, appWindow.Position.Y, appWindow.Size.Width, appWindow.Size.Height);
        public void HideForShot() { if (presenter.State != OverlappedPresenterState.Minimized) { appWindow.Hide(); System.Threading.Thread.Sleep(250); } }
        public void ShowAfterShot() { if (!appWindow.IsVisible) appWindow.Show(); }
        public void MinimizeForRecording() { presenter.Minimize(); }
        public void RestoreAfterRecording() { presenter.Restore(); Activate(); }
        public void RunOnUi(Action a) { DispatcherQueue.TryEnqueue(() => a()); }
    }
}
