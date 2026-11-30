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

        // Check GitHub for a newer version in the background; it installs after the app closes.
        BackgroundUpdate.Start(BuildInfo.RepoUrl, prerelease: BuildInfo.IsPreRelease);

        var app = new App();
        app.Run(new MainWindow());

        BackgroundUpdate.ApplyOnExit();
    }
}
