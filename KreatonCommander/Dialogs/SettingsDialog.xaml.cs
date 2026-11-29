using System.Windows;
using System.Windows.Controls;
using KreatonCommander.Services;

namespace KreatonCommander.Dialogs;

public partial class SettingsDialog : Window
{
    private readonly AppSettings _settings;

    private SettingsDialog(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        ShellBox.Text = settings.CommandShell;
        ArgsBox.Text = settings.CommandArguments;
        EditorBox.Text = settings.Editor;
        HiddenCheck.IsChecked = settings.ShowHidden;
        StartupCheck.IsChecked = Startup.IsEnabled;
    }

    /// <summary>Edits the settings in place; true when OK was pressed.</summary>
    public static bool Edit(Window owner, AppSettings settings) =>
        new SettingsDialog(settings) { Owner = owner }.ShowDialog() == true;

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        var parts = ((string)((Button)sender).Tag).Split('|');
        ShellBox.Text = parts[0];
        ArgsBox.Text = parts[1];
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ShellBox.Text))
        {
            MessageBox.Show(this, "Enter a shell program.", Title);
            return;
        }
        _settings.CommandShell = ShellBox.Text.Trim();
        _settings.CommandArguments = ArgsBox.Text.Trim();
        _settings.Editor = string.IsNullOrWhiteSpace(EditorBox.Text) ? "notepad.exe" : EditorBox.Text.Trim();
        _settings.ShowHidden = HiddenCheck.IsChecked == true;
        _settings.Save();
        try
        {
            if (StartupCheck.IsChecked == true || Startup.IsEnabled) Startup.Set(StartupCheck.IsChecked == true);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Couldn't change starting with Windows: " + ex.Message, Title);
        }
        DialogResult = true;
    }
}
