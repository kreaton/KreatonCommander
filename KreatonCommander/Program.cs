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
            .SetAutoApplyOnStartup(false) // a downloaded update is only installed when the user says yes
            .Run();

        // Started by the hotkey's shortcut while a copy is running: bring that one to the front instead.
        if (Environment.GetCommandLineArgs().Contains(Services.GlobalHotkey.ActivateArgument) &&
            Services.GlobalHotkey.ActivateRunningCopy())
            return;

        Services.Log.Start(Path.Combine(Services.AppSettings.DataFolder, "log.txt"));

        // Check GitHub for a newer version in the background; the main window asks before installing it.
        BackgroundUpdate.Start(BuildInfo.RepoUrl, prerelease: BuildInfo.IsPreRelease);

        _ = Task.Run(() => Services.Archive.CleanTemp(TimeSpan.FromDays(7)));

        var app = new App();
        app.Run(new MainWindow());
    }
}
