using System.Threading;
using Microsoft.UI.Xaml;

namespace RetardedRecorderUI
{
    public partial class App : Application
    {
        Window window;
        static Mutex mutex;

        public App() { InitializeComponent(); }

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            bool created;
            mutex = new Mutex(true, "RetardedRecorder_SingleInstance", out created); // shared with the classic UI
            if (!created) { Exit(); return; }
            window = new MainWindow();
            window.Activate();
        }
    }
}
