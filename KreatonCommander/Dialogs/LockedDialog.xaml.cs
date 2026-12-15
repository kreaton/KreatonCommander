using System.Windows;
using System.Windows.Controls;
using KreatonCommander.Services;

namespace KreatonCommander.Dialogs;

/// <summary>"The file is locked by Word (WINWORD.EXE). Close it and press Retry." with Retry / Skip / Cancel.</summary>
public partial class LockedDialog : Window
{
    private LockedChoice _choice = LockedChoice.Cancel;

    private LockedDialog() => InitializeComponent();

    public static LockedChoice Ask(Window? owner, string path, string message)
    {
        var dlg = new LockedDialog { Owner = owner };
        dlg.PathText.Text = path;
        dlg.MessageText.Text = message;
        dlg.Loaded += (_, _) => dlg.RetryButton.Focus();
        dlg.ShowDialog();
        return dlg._choice;
    }

    private void Choice_Click(object sender, RoutedEventArgs e)
    {
        _choice = Enum.Parse<LockedChoice>((string)((Button)sender).Tag);
        DialogResult = true;
    }
}
