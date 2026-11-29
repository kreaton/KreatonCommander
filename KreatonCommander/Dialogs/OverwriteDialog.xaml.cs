using System.Windows;
using System.Windows.Controls;
using KreatonCommander.Services;

namespace KreatonCommander.Dialogs;

public partial class OverwriteDialog : Window
{
    private ConflictChoice _choice = ConflictChoice.Cancel;

    private OverwriteDialog() => InitializeComponent();

    public static ConflictChoice Ask(Window? owner, string src, string dst)
    {
        var dlg = new OverwriteDialog { Owner = owner };
        dlg.TargetName.Text = dst;
        dlg.TargetInfo.Text = Describe(dst);
        dlg.SourceInfo.Text = Describe(src);
        dlg.ShowDialog();
        return dlg._choice;
    }

    private static string Describe(string path)
    {
        var fi = new FileInfo(path);
        return fi.Exists ? $"{Fmt.Size(fi.Length)} bytes   {fi.LastWriteTime:yyyy-MM-dd HH:mm:ss}" : "";
    }

    private void Choice_Click(object sender, RoutedEventArgs e)
    {
        _choice = Enum.Parse<ConflictChoice>((string)((Button)sender).Tag);
        DialogResult = true;
    }
}
