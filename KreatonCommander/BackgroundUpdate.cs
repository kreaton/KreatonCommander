#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using Velopack;
using Velopack.Sources;

namespace KreatonCommander;

/// <summary>
/// Checks GitHub for a newer release when the app starts and then every hour while it runs, and downloads it
/// in the background. A downloaded update is installed when the app closes (so the next start runs it),
/// or right away with <see cref="RestartNow"/>. Check for updates still updates right away too.
/// </summary>
internal static class BackgroundUpdate
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    private static UpdateManager? _manager;
    private static volatile UpdateInfo? _ready;

    /// <summary>Raised (on a background thread) when a new version has been downloaded and is ready to install.</summary>
    public static event Action<string>? UpdateReady;

    /// <summary>The version that is downloaded and ready to install, or null.</summary>
    public static string? ReadyVersion => _ready?.TargetFullRelease.Version.ToString();

    /// <summary>Starts checking without waiting. Call after VelopackApp.Build().Run().</summary>
    public static void Start(string releasesUrl, bool prerelease = false)
    {
        var manager = new UpdateManager(new GithubSource(releasesUrl, accessToken: null, prerelease: prerelease));
        if (!manager.IsInstalled)
            return; // run from Visual Studio or a build folder: nothing to update

        _manager = manager;
        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(Interval);
            do
            {
                await CheckAndDownloadAsync(manager);
            }
            while (await timer.WaitForNextTickAsync());
        });
    }

    private static async Task CheckAndDownloadAsync(UpdateManager manager)
    {
        try
        {
            var update = await manager.CheckForUpdatesAsync();
            if (update is null || Equals(update.TargetFullRelease.Version, _ready?.TargetFullRelease.Version))
                return;
            await manager.DownloadUpdatesAsync(update);
            _ready = update;
            UpdateReady?.Invoke(update.TargetFullRelease.Version.ToString());
        }
        catch
        {
            // Offline or GitHub unreachable: try again at the next check
        }
    }

    /// <summary>Installs the downloaded update and starts the new version. Save settings first.</summary>
    public static void RestartNow()
    {
        if (_manager is not null && _ready is { } update)
            _manager.ApplyUpdatesAndRestart(update.TargetFullRelease);
    }

    /// <summary>
    /// Call when the app has closed. If an update has been downloaded, hands it to Velopack's updater, which waits
    /// for this process to exit and installs it silently without restarting the app.
    /// A download that hasn't finished is dropped and starts over at the next start.
    /// </summary>
    public static void ApplyOnExit()
    {
        if (_manager is null || _ready is not { } update)
            return;

        try
        {
            _manager.WaitExitThenApplyUpdates(update.TargetFullRelease, silent: true, restart: false);
        }
        catch
        {
            // Never stop the app from closing over an update
        }
    }
}
