using System.Diagnostics;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;

namespace KreatonCommander.Dialogs;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();

        // An .ico holds several sizes; take the largest so the icon stays sharp at 64 px
        var decoder = BitmapDecoder.Create(new Uri("pack://application:,,,/Assets/KreatonCommander.ico"),
            BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        AppIcon.Source = decoder.Frames.MaxBy(f => f.PixelWidth);

        VersionText.Text = BuildInfo.Display;
        CreditText.Text = BuildInfo.Copyright;
        PreReleaseNote.Visibility = BuildInfo.IsPreRelease ? Visibility.Visible : Visibility.Collapsed;
        RepoLink.NavigateUri = new Uri(BuildInfo.RepoUrl);
        RepoLinkText.Text = BuildInfo.RepoUrl.Replace("https://", "");
    }

    private void RepoLink_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }
}
