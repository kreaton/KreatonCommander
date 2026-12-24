#nullable enable
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;
using Velopack;
using Velopack.Sources;

namespace KreatonCommander;

/// <summary>
/// Checks GitHub for a newer release when the app starts and downloads it in the background.
/// Nothing is installed without asking: the main window asks once the download is ready, and
/// <see cref="RestartNow"/> installs it and starts the new version. Check for updates still updates right away too.
/// </summary>
internal static class BackgroundUpdate
{
    private static UpdateManager? _manager;
    private static volatile UpdateInfo? _ready;

    /// <summary>Raised (on a background thread) when a new version has been downloaded and is ready to install.</summary>
    public static event Action<string>? UpdateReady;

    /// <summary>The version that is downloaded and ready to install, or null.</summary>
    public static string? ReadyVersion => _ready?.TargetFullRelease.Version.ToString();

    /// <summary>Starts the check and download without waiting. Call after VelopackApp.Build().Run().</summary>
    public static void Start(string releasesUrl, bool prerelease = false)
    {
        var manager = new UpdateManager(new GithubSource(releasesUrl, accessToken: null, prerelease: prerelease));
        if (!manager.IsInstalled)
            return; // run from Visual Studio or a build folder: nothing to update

        _manager = manager;
        _ = Task.Run(async () =>
        {
            try
            {
                var update = await manager.CheckForUpdatesAsync();
                if (update is null) return;
                await manager.DownloadUpdatesAsync(update);
                _ready = update;
                UpdateReady?.Invoke(update.TargetFullRelease.Version.ToString());
            }
            catch (Exception ex)
            {
                // Offline or GitHub unreachable: try again at the next start
                Services.Log.Info($"Couldn't check for updates: {ex.Message}");
            }
        });
    }

    /// <summary>Installs the downloaded update and starts the new version. Save settings first.</summary>
    public static void RestartNow()
    {
        if (_manager is not null && _ready is { } update)
            _manager.ApplyUpdatesAndRestart(update.TargetFullRelease);
    }

    /// <summary>
    /// True if another process runs from this same exe. Velopack closes every process in the install folder
    /// when it installs, without asking, so nothing may be installed then.
    /// </summary>
    public static bool IsAnotherCopyRunning()
    {
        using var self = Process.GetCurrentProcess();
        bool found = false;
        foreach (Process process in Process.GetProcessesByName(self.ProcessName))
        {
            using (process)
            {
                if (process.Id == self.Id) continue;
                try
                {
                    found |= string.Equals(process.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
                }
                catch (InvalidOperationException)
                {
                    // It has just closed.
                }
                catch (Win32Exception)
                {
                    found = true;      // no access (started as administrator): assume it is a copy
                }
            }
        }
        return found;
    }
}
