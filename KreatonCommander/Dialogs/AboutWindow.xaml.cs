using System.Diagnostics;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;

namespace KreatonCommander.Dialogs;

/// <summary>About the app, with Check for updates and the shortcut list one click away (the ⓘ button).</summary>
public partial class AboutWindow : Window
{
    private readonly Func<Window, Task> _checkForUpdates;
    private readonly Action _showShortcuts;

    public AboutWindow(Func<Window, Task> checkForUpdates, Action showShortcuts)
    {
        InitializeComponent();
        _checkForUpdates = checkForUpdates;
        _showShortcuts = showShortcuts;

        // An .ico holds several sizes; take the largest so the icon stays sharp at 64 px
        var decoder = BitmapDecoder.Create(new Uri("pack://application:,,,/Assets/KreatonCommander.ico"),
            BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        AppIcon.Source = decoder.Frames.MaxBy(f => f.PixelWidth);

        VersionText.Text = BuildInfo.Display;
        CreditText.Text = BuildInfo.Copyright;
        PreReleaseNote.Visibility = BuildInfo.IsPreRelease ? Visibility.Visible : Visibility.Collapsed;
        RepoLink.NavigateUri = new Uri(BuildInfo.RepoUrl);
        RepoLinkText.Text = BuildInfo.RepoUrl.Replace("https://", "");
        LicenseLink.NavigateUri = new Uri(BuildInfo.RepoUrl + "/blob/main/LICENSE");
        Loaded += (_, _) => CloseButton.Focus();
    }

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        UpdateButton.IsEnabled = false;
        UpdateButton.Content = "Checking…";
        try { await _checkForUpdates(this); }
        finally
        {
            UpdateButton.Content = "Check for updates";
            UpdateButton.IsEnabled = true;
        }
    }

    private void Shortcuts_Click(object sender, RoutedEventArgs e)
    {
        Close();
        _showShortcuts();
    }

    private void Link_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }
}
