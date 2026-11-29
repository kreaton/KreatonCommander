using Velopack;

namespace KreatonCommander;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        // Must be the first thing to run: handles Velopack's install/update/uninstall hooks
        // and may exit the process. Don't swallow exceptions here.
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ => { try { Services.Startup.Set(false); } catch { } })
            .Run();

        var app = new App();
        app.Run(new MainWindow());
    }
}
