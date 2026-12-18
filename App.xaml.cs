using System;
using System.Windows;

namespace VortexDownloader
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            for (int i = 0; i < e.Args.Length; i++)
            {
                if (string.Equals(e.Args[i], "--smoke-test", StringComparison.OrdinalIgnoreCase))
                {
                    ShutdownMode = ShutdownMode.OnExplicitShutdown;
                    MainWindow win = new MainWindow();
                    win.RunSmokeCheck();
                    Shutdown(0);
                    return;
                }
            }

            base.OnStartup(e);
            DispatcherUnhandledException += delegate(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs args)
            {
                MessageBox.Show(
                    "An unexpected error occurred:\n" + args.Exception.Message,
                    "Vortex Downloader",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                args.Handled = true;
            };
        }
    }
}
