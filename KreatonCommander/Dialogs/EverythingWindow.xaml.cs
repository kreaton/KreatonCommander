using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Navigation;
using System.Windows.Threading;
using KreatonCommander.Services;

namespace KreatonCommander.Dialogs;

/// <summary>
/// Opened from the magnifier in the title bar: whether Everything is ready, and the one step to get there:
/// start it when installed, or download the installer from voidtools.com (checked to be signed by voidtools) and run it.
/// </summary>
public partial class EverythingWindow : Window
{
    private static readonly SolidColorBrush Orange = new(Color.FromRgb(0xF2, 0x8C, 0x28));
    private readonly AppSettings _settings;
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(1) };
    private EverythingStatus _status = new(EverythingState.NotInstalled, null, null);
    private CancellationTokenSource? _download;
    private bool _busy;

    public EverythingWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        UseCheck.IsChecked = settings.UseEverything;
        _refresh.Tick += (_, _) => Refresh();
        Loaded += (_, _) => { Refresh(); _refresh.Start(); };
        Closing += Window_Closing;
    }

    private void Refresh()
    {
        try { _status = Everything.GetStatus(); }
        catch (Exception) { _status = new EverythingStatus(EverythingState.NotInstalled, null, null); }

        bool on = UseCheck.IsChecked == true;
        bool lit = _status.State == EverythingState.Ready && on;
        Glass.Foreground = lit ? Orange : new SolidColorBrush(Color.FromRgb(0xDF, 0xE1, 0xE5));
        (StateText.Text, DetailsText.Text, ActionButton.Content) = _status.State switch
        {
            EverythingState.Ready when on => ($"Running · version {_status.Version}",
                "Ready: Find Files gets names from Everything, and the magnifier in the title bar is orange.",
                "Open Everything"),
            EverythingState.Ready => ($"Running · version {_status.Version} · turned off",
                "Everything is running, but Find Files doesn't use it and walks the folders. Tick the box below to use it.",
                "Open Everything"),
            EverythingState.Loading => ($"Starting · version {_status.Version}",
                "Everything is reading its database. The first time, it reads each drive's file table, which takes a few seconds per drive.",
                "Open Everything"),
            EverythingState.Installed => (_status.Version is { } v ? $"Installed, not running · version {v}" : "Installed, not running",
                $"Everything is installed ({_status.Executable}) but not running, so Find Files walks the folders.",
                "Start Everything"),
            _ => ("Not installed",
                "Everything isn't installed, so Find Files walks the folders. The installer is about 2 MB from voidtools.com; " +
                "it is checked to be signed by voidtools before it runs, and Windows asks you to allow it.",
                "Download and install"),
        };
        ActionButton.IsEnabled = !_busy;
    }

    private async void Action_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            switch (_status.State)
            {
                case EverythingState.Ready:
                case EverythingState.Loading:
                    Everything.ShowWindow(_status.Executable ?? "Everything.exe");
                    break;
                case EverythingState.Installed:
                    Everything.Start(_status.Executable!);
                    ShowProgress("Starting Everything...");
                    break;
                default:
                    await DownloadAndInstallAsync();
                    break;
            }
        }
        catch (Exception ex)
        {
            ShowProgress(ex.Message);
        }
        Refresh();
    }

    private async Task DownloadAndInstallAsync()
    {
        _busy = true;
        ActionButton.IsEnabled = false;
        _download = new CancellationTokenSource();
        try
        {
            var installer = await Everything.DownloadInstallerAsync(new Progress<string>(ShowProgress), _download.Token);
            ShowProgress("Running the installer: allow it when Windows asks, then follow its steps.");
            Process? setup;
            try { setup = Process.Start(new ProcessStartInfo(installer) { UseShellExecute = true }); }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)   // the user said no to the UAC prompt
            {
                ShowProgress("The installer wasn't allowed to run. Try again when you're ready.");
                return;
            }
            if (setup != null) await setup.WaitForExitAsync(_download.Token);
            try { File.Delete(installer); } catch (IOException) { }

            var status = Everything.GetStatus();
            if (status.State == EverythingState.Installed && status.Executable != null)
                Everything.Start(status.Executable);   // the installer usually starts it; make sure
            ShowProgress(status.State == EverythingState.NotInstalled
                ? "Everything doesn't seem to be installed: the installer may have been cancelled."
                : "Everything is installed.");
        }
        catch (OperationCanceledException)
        {
            ShowProgress("Cancelled.");
        }
        finally
        {
            _download.Dispose();
            _download = null;
            _busy = false;
            ActionButton.IsEnabled = true;
        }
    }

    private void ShowProgress(string text)
    {
        ProgressText.Text = text;
        ProgressText.Visibility = Visibility.Visible;
    }

    private void UseCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return;
        _settings.UseEverything = UseCheck.IsChecked == true;
        _settings.Save();
        Refresh();
    }

    private void Link_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        _refresh.Stop();
        _download?.Cancel();
    }
}
