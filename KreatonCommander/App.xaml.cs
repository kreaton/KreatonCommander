using System.Text;
using System.Windows;
using System.Windows.Threading;
using KreatonCommander.Services;

namespace KreatonCommander;

public partial class App : Application
{
    public App()
    {
        // Enables ANSI / OEM code pages (1252, 850, ...) for the viewer and text search.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        DispatcherUnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("The app stopped", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => Log.Error("Unexpected error in the background", e.Exception);
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Unexpected error", e.Exception);
        MessageBox.Show(e.Exception.Message + "\n\nThe details are in the log: Help → Open log file.", "Kreaton Commander - unexpected error",
            MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
