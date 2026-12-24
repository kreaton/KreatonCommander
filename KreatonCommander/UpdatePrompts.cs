using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Velopack;
using Velopack.Sources;

namespace KreatonCommander;

/// <summary>
/// Updates as the user sees them: the notice at the bottom right, the question when a version has been downloaded, and
/// Help → Check for updates. <see cref="BackgroundUpdate"/> does the downloading at the start.
/// </summary>
/// <param name="notice">The version text at the bottom right of the window.</param>
/// <param name="saveState">Saves tabs and settings; called before the app restarts.</param>
internal sealed class UpdatePrompts(Window owner, TextBlock notice, OperationRunner operations, Action saveState)
{
    // Pre-release builds (0.0.1-beta) follow GitHub pre-releases; stable builds only stable releases.
    private readonly UpdateManager _updateManager =
        new(new GithubSource(BuildInfo.RepoUrl, accessToken: null, prerelease: BuildInfo.IsPreRelease));

    /// <summary>Shows the version now, and the notice when a newer one has been downloaded.</summary>
    public void Start()
    {
        notice.Text = "v" + BuildInfo.Version;
        notice.ToolTip = BuildInfo.Display;
        BackgroundUpdate.UpdateReady += v => owner.Dispatcher.BeginInvoke(() => ShowReady(v));
    }

    /// <summary>Call when the window is up: asks about a version that was ready before that.</summary>
    public void WindowLoaded()
    {
        if (BackgroundUpdate.ReadyVersion is string version) ShowReady(version);
    }

    /// <summary>Asks to install the downloaded version. False when there is none.</summary>
    public bool OfferReady()
    {
        if (BackgroundUpdate.ReadyVersion is not string version) return false;
        Confirm(version);
        return true;
    }

    private bool _updateAsked;

    /// <summary>
    /// A new version has been downloaded: the version at the bottom right turns into a notice, and the app asks
    /// once whether to install it now. Nothing is installed without a yes; the notice stays clickable.
    /// </summary>
    private void ShowReady(string version)
    {
        notice.Text = $"Update {version} ready – install";
        notice.Foreground = new SolidColorBrush(Color.FromRgb(0x2F, 0x55, 0xD4));
        notice.FontWeight = FontWeights.SemiBold;
        notice.ToolTip = $"{BuildInfo.Display}\nVersion {version} is downloaded. Click to install it and restart.";

        // Ask once, when the window is up and no other dialog is open (otherwise the notice is enough)
        if (_updateAsked || !owner.IsLoaded || operations.Busy || ComponentDispatcher.IsThreadModal) return;
        _updateAsked = true;
        Confirm(version);
    }

    private void Confirm(string version)
    {
        var answer = MessageBox.Show(owner,
            $"A new version of Kreaton Commander ({version}) has been downloaded.\n\n" +
            "Install it now? The app restarts, and your tabs and settings are kept.\n\n" +
            "If you choose No, you can install it later by clicking the notice at the bottom right.",
            "Update ready", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes || operations.WarnIfWorking("restart") || WarnIfAnotherCopyRunning(owner)) return;
        saveState();
        BackgroundUpdate.RestartNow();
    }

    /// <summary>True, with a message, while another copy is open: installing would close it, even in the middle of copying files.</summary>
    private static bool WarnIfAnotherCopyRunning(Window window)
    {
        if (!BackgroundUpdate.IsAnotherCopyRunning()) return false;
        MessageBox.Show(window,
            "Another Kreaton Commander is open, and installing the update would close it without saving its tabs.\n\n" +
            "Close it first, and then install the update from here.",
            "Update ready", MessageBoxButton.OK, MessageBoxImage.Information);
        return true;
    }

    /// <summary>Help → Check for updates: asks, downloads and restarts.</summary>
    /// <param name="window">The window the messages belong to (About has the same button).</param>
    public async Task CheckAsync(Window window)
    {
        if (!_updateManager.IsInstalled)
        {
            MessageBox.Show(window, "Updates are only available in the installed app.", "Update Check",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        try
        {
            var newVersion = await _updateManager.CheckForUpdatesAsync();
            if (newVersion == null)
            {
                MessageBox.Show(window, $"You have the latest version (v{BuildInfo.Version}).", "Update Check", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var confirm = MessageBox.Show(window,
                $"A new version ({newVersion.TargetFullRelease.Version}) is available. Do you want to download and install it now?",
                "Update Available", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            await _updateManager.DownloadUpdatesAsync(newVersion);
            if (operations.WarnIfWorking("restart")) return;   // started while the update was downloading
            if (WarnIfAnotherCopyRunning(window)) return;
            saveState();
            _updateManager.ApplyUpdatesAndRestart(newVersion);
        }
        catch (Exception ex)
        {
            Services.Log.Error("Update failed", ex);
            MessageBox.Show(window, $"Update failed: {ex.Message}", "Update Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
