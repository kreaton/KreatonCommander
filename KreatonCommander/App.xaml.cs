using System.Text;
using System.Windows;
using System.Windows.Threading;

namespace KreatonCommander;

public partial class App : Application
{
    public App()
    {
        // Enables ANSI / OEM code pages (1252, 850, ...) for the viewer and text search.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        DispatcherUnhandledException += OnUnhandledException;
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "Kreaton Commander - unexpected error",
            MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
