using System;
using System.IO;
using System.Threading;
using System.Windows;

namespace JustFrame.DeskTray
{
    internal static class Program
    {
        [STAThread]
        public static void Main()
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, @"Local\JustFrame_DeskTray_SingleInstance_Mutex", out createdNew))
            {
                if (!createdNew)
                {
                    if (NativeMethods.WakeupMessage != 0)
                    {
                        NativeMethods.PostMessage(NativeMethods.HWND_BROADCAST, NativeMethods.WakeupMessage, IntPtr.Zero, IntPtr.Zero);
                    }
                    return;
                }

                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                DataStore store = new DataStore(baseDir);

                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                app.DispatcherUnhandledException += delegate (object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
                {
                    store.LogError(e.Exception);
                    e.Handled = true;
                };

                try
                {
                    MainWindow win = new MainWindow(store);
                    win.Show();
                    app.Run();
                }
                catch (Exception ex)
                {
                    store.LogError(ex);
                }
            }
        }
    }
}
