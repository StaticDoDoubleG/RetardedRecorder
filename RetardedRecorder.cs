// RetardedRecorder launcher + classic UI.
// Windows 10 1809+ (build 17763) -> starts the WinUI 3 UI (ui\RetardedRecorderUI.exe) if it is present.
// Windows 7 / 8 / 8.1, or when the WinUI build is missing or fails -> WinForms UI below (.NET Framework 4.x).
// Run with --classic to force the WinForms UI.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RetardedRecorder
{
    static class Program
    {
        [DllImport("ntdll.dll")] static extern int RtlGetVersion(ref OSVERSIONINFOEX v);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct OSVERSIONINFOEX
        {
            public int Size, Major, Minor, Build, Platform;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string CSD;
            public short SpMajor, SpMinor, Suite; public byte Type, Reserved;
        }

        public static int OsBuild()
        {
            var v = new OSVERSIONINFOEX(); v.Size = Marshal.SizeOf(typeof(OSVERSIONINFOEX));
            try { RtlGetVersion(ref v); return v.Major >= 10 ? v.Build : 0; } catch { return 0; }
        }

        [STAThread]
        static void Main(string[] args)
        {
            bool classic = Array.IndexOf(args, "--classic") >= 0;
            if (!classic && OsBuild() >= 17763 && TryStartWinUI()) return;

            bool created;
            using (var mutex = new System.Threading.Mutex(true, "RetardedRecorder_SingleInstance", out created))
            {
                if (!created) return;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new ClassicForm());
            }
        }

        static bool TryStartWinUI()
        {
            string ui = Path.Combine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ui"), "RetardedRecorderUI.exe");
            if (!File.Exists(ui)) return false;
            try
            {
                Process p = Process.Start(ui);
                if (p.WaitForExit(2500) && p.ExitCode != 0) return false; // died at once -> classic UI
                return true;
            }
            catch { return false; }
        }
    }

    class ClassicForm : Form, ICaptureHost
    {
        const string AppName = "RetardedRecorder";
        CaptureEngine engine;
        Button btnRecFull, btnRecRegion, btnShotRegion, btnShotFull;
        Label lblStatus, lblTime;
        Panel filePane;
        TableLayoutPanel outer;
        ListView fileList;
        Timer timer;

        static string RecFullText(bool stop) { return (stop ? L.T("■ 정지", "■ Stop") : L.T("● 전체 화면 녹화", "● Record screen")) + "\nCtrl+Shift+R"; }
        static string RecRegionText(bool stop) { return (stop ? L.T("■ 정지", "■ Stop") : L.T("● 영역 녹화", "● Record area")) + "\nCtrl+Shift+3"; }

        public ClassicForm()
        {
            Text = AppName;
            Font = new Font("Segoe UI", 9.75f);
            AutoScaleMode = AutoScaleMode.None;           // layout sizes itself from the text instead
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(6, 6, 10, 10);
            Icon = MakeIcon();

            engine = new CaptureEngine(this);

            // ---- left: hamburger file pane ----
            fileList = new ListView { View = View.Details, HeaderStyle = ColumnHeaderStyle.None, FullRowSelect = true, MultiSelect = false,
                Activation = ItemActivation.OneClick, HotTracking = true, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, ShowItemToolTips = true };
            fileList.Columns.Add("", 230);
            fileList.ItemActivate += delegate { if (fileList.SelectedItems.Count > 0) CaptureEngine.OpenFile((string)fileList.SelectedItems[0].Tag); };
            var paneTitle = new Label { Text = L.T("캡처한 파일", "Captured files"), Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 8, 0, 6), Font = new Font("Segoe UI", 9.75f, FontStyle.Bold) };
            filePane = new Panel { Width = 250, Dock = DockStyle.Fill, Visible = false, Padding = new Padding(4, 0, 8, 0), Margin = new Padding(0) };
            filePane.Controls.Add(fileList); filePane.Controls.Add(paneTitle);

            // ---- right: controls ----
            var root = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

            var top = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0) };
            var btnMenu = new Button { Text = "☰", AutoSize = true, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI Symbol", 12f), Margin = new Padding(3, 3, 6, 3) };
            btnMenu.FlatAppearance.BorderSize = 0;
            new ToolTip().SetToolTip(btnMenu, L.T("캡처한 파일 목록", "Captured files"));
            btnMenu.Click += delegate
            {
                bool open = !filePane.Visible;
                outer.ColumnStyles[0] = open ? new ColumnStyle(SizeType.Absolute, btnRecFull.Width + btnRecFull.Width / 3) : new ColumnStyle(SizeType.AutoSize);
                filePane.Visible = open;
                if (open) RefreshFiles();
            };
            top.Controls.Add(btnMenu); top.Controls.Add(Header(L.T("녹화", "Record")));
            root.Controls.Add(top, 0, 0); root.SetColumnSpan(top, 2);

            btnRecFull = Big(RecFullText(false));
            btnRecRegion = Big(RecRegionText(false));
            btnRecFull.ForeColor = btnRecRegion.ForeColor = Color.FromArgb(200, 30, 30);
            btnRecFull.Click += delegate { engine.ToggleRecord(false); };
            btnRecRegion.Click += delegate { engine.ToggleRecord(true); };
            root.Controls.Add(btnRecFull, 0, 1); root.Controls.Add(btnRecRegion, 1, 1);

            var h2 = Header(L.T("스크린샷", "Screenshot")); root.Controls.Add(h2, 0, 2); root.SetColumnSpan(h2, 2);
            btnShotRegion = Big(L.T("영역 캡처", "Capture area") + "\nCtrl+Shift+1");
            btnShotFull = Big(L.T("전체 캡처", "Capture screen") + "\nCtrl+Shift+2");
            btnShotRegion.Click += delegate { engine.CaptureRegion(); };
            btnShotFull.Click += delegate { engine.CaptureFull(); };
            root.Controls.Add(btnShotRegion, 0, 3); root.Controls.Add(btnShotFull, 1, 3);

            var bottom = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 8, 0, 0) };
            var bPics = Small(L.T("이미지 폴더", "Images")); bPics.Click += delegate { CaptureEngine.OpenDir(engine.PictureDir); };
            var bVids = Small(L.T("영상 폴더", "Videos")); bVids.Click += delegate { CaptureEngine.OpenDir(engine.VideoDir); };
            var chkTop = new CheckBox { Text = L.T("항상 위", "Always on top"), AutoSize = true, Margin = new Padding(8, 7, 3, 3) };
            chkTop.CheckedChanged += delegate { TopMost = chkTop.Checked; };
            lblTime = new Label { AutoSize = true, ForeColor = Color.FromArgb(200, 30, 30), Font = new Font("Consolas", 11f, FontStyle.Bold), Margin = new Padding(8, 6, 3, 3) };
            bottom.Controls.AddRange(new Control[] { bPics, bVids, chkTop, lblTime });
            root.Controls.Add(bottom, 0, 4); root.SetColumnSpan(bottom, 2);

            lblStatus = new Label { AutoSize = true, MaximumSize = new Size(360, 0), ForeColor = Color.DimGray, Cursor = Cursors.Hand, Margin = new Padding(3, 8, 3, 0),
                Text = L.T("준비됨 · 녹화 중에는 창이 작업 표시줄로 내려가고, 다시 누르면 정지됩니다",
                           "Ready · While recording the window goes to the taskbar; click it to stop") };
            lblStatus.Click += delegate { engine.RevealLast(); };
            root.Controls.Add(lblStatus, 0, 5); root.SetColumnSpan(lblStatus, 2);

            // outer: [file pane | controls]; the pane column collapses while the pane is hidden
            outer = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            outer.Controls.Add(filePane, 0, 0);
            outer.Controls.Add(root, 1, 0);
            Controls.Add(outer);
            Shown += delegate { lblStatus.MaximumSize = new Size(btnRecFull.Width * 2, 0); };

            engine.StatusChanged += delegate(string msg, bool err) { lblStatus.ForeColor = err ? Color.FromArgb(200, 30, 30) : Color.DimGray; lblStatus.Text = msg; };
            engine.RecordingChanged += UpdateRecUi;
            engine.FilesChanged += delegate { if (filePane.Visible) RefreshFiles(); };

            timer = new Timer { Interval = 500 };
            timer.Tick += delegate
            {
                var t = engine.Elapsed;
                lblTime.Text = string.Format("● {0:00}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds);
                Text = engine.MinimizedForRecording ? lblTime.Text + L.T(" 녹화 중 - 클릭하면 정지", " Recording - click to stop") : AppName;
            };
        }

        void RefreshFiles()
        {
            fileList.BeginUpdate();
            fileList.Items.Clear();
            foreach (FileInfo f in engine.RecentFiles(200))
            {
                var item = new ListViewItem(f.LastWriteTime.ToString("MM-dd HH:mm:ss") + "  " + f.Extension.TrimStart('.').ToUpperInvariant());
                item.Tag = f.FullName;
                item.ToolTipText = f.Name;
                fileList.Items.Add(item);
            }
            if (fileList.Items.Count == 0) fileList.Items.Add(new ListViewItem(L.T("(아직 없음)", "(none yet)")) { ForeColor = Color.Gray, Tag = null });
            fileList.Columns[0].Width = fileList.ClientSize.Width - 4;
            fileList.EndUpdate();
        }

        static Label Header(string text)
        {
            return new Label { Text = text, AutoSize = true, Font = new Font("Segoe UI", 9.75f, FontStyle.Bold), Margin = new Padding(3, 8, 3, 2) };
        }

        static Button Big(string text)
        {
            return new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowOnly, Dock = DockStyle.Fill,
                MinimumSize = new Size(175, 0), Padding = new Padding(10, 6, 10, 6), Margin = new Padding(3) };
        }

        static Button Small(string text)
        {
            return new Button { Text = text, AutoSize = true, Padding = new Padding(6, 2, 6, 2), Margin = new Padding(3) };
        }

        void UpdateRecUi()
        {
            bool rec = engine.IsRecording;
            btnRecFull.Text = RecFullText(rec && !engine.RecordingRegion);
            btnRecRegion.Text = RecRegionText(rec && engine.RecordingRegion);
            btnRecFull.Enabled = !rec || !engine.RecordingRegion;
            btnRecRegion.Enabled = !rec || engine.RecordingRegion;
            btnShotRegion.Enabled = btnShotFull.Enabled = !rec;
            if (rec) timer.Start(); else { timer.Stop(); lblTime.Text = ""; Text = AppName; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            string failed = engine.RegisterHotkeys();
            if (failed.Length > 0)
            {
                lblStatus.ForeColor = Color.FromArgb(200, 30, 30);
                lblStatus.Text = L.T("단축키 등록 실패(다른 프로그램이 사용 중):", "Hotkey registration failed (in use by another app):") + failed;
            }
        }

        protected override void WndProc(ref Message m)
        {
            // Taskbar click on the minimized window while recording = stop
            if (m.Msg == 0x0112 && (m.WParam.ToInt32() & 0xFFF0) == 0xF120 && engine != null && engine.IsRecording && engine.MinimizedForRecording)
                engine.StopRecord();
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e) { engine.Dispose(); base.OnFormClosing(e); }

        // ICaptureHost
        public Rectangle WindowBounds { get { return Bounds; } }
        public void HideForShot() { if (WindowState != FormWindowState.Minimized) { Opacity = 0; Application.DoEvents(); System.Threading.Thread.Sleep(120); } }
        public void ShowAfterShot() { Opacity = 1; }
        public void MinimizeForRecording() { WindowState = FormWindowState.Minimized; }
        public void RestoreAfterRecording() { WindowState = FormWindowState.Normal; Activate(); }
        public void RunOnUi(Action a) { if (IsHandleCreated) BeginInvoke(a); }

        static Icon MakeIcon()
        {
            try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { return SystemIcons.Application; }
        }
    }
}
