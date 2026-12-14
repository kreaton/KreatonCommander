using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KreatonCommander.Services;

namespace KreatonCommander.Dialogs;

public partial class OverwriteDialog : Window
{
    private ConflictChoice _choice = ConflictChoice.Cancel;
    private string _folder = "";

    private OverwriteDialog() => InitializeComponent();

    public static ConflictAnswer Ask(Window? owner, string src, string dst)
    {
        var dlg = new OverwriteDialog { Owner = owner };
        dlg.TargetName.Text = dst;
        dlg.TargetInfo.Text = Describe(dst);
        dlg.SourceInfo.Text = Describe(src);
        dlg._folder = Path.GetDirectoryName(dst) ?? "";
        dlg.NewNameBox.Text = Path.GetFileName(FileOperations.UniqueCopyName(dst));
        dlg.Loaded += (_, _) => dlg.OverwriteButton.Focus();
        dlg.ShowDialog();
        return dlg._choice == ConflictChoice.Rename
            ? new ConflictAnswer(ConflictChoice.Rename, Path.Combine(dlg._folder, dlg.NewNameBox.Text.Trim()))
            : new ConflictAnswer(dlg._choice);
    }

    private static string Describe(string path)
    {
        var fi = new FileInfo(path);
        return fi.Exists ? $"{Fmt.Size(fi.Length)} bytes   {fi.LastWriteTime:yyyy-MM-dd HH:mm:ss}" : "";
    }

    /// <summary>Why the typed name can't be used, or null.</summary>
    private string? NameProblemText()
    {
        var name = NewNameBox.Text.Trim();
        if (name.Length == 0) return "Type a name.";
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return "The name contains a character Windows doesn't allow.";
        if (name.EndsWith('.')) return "The name can't end with a dot.";
        var path = Path.Combine(_folder, name);
        if (File.Exists(path) || Directory.Exists(path)) return "That name is taken too.";
        return null;
    }

    private void NewNameBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (RenameButton == null) return;
        var problem = NameProblemText();
        RenameButton.IsEnabled = problem == null;
        NameProblem.Text = problem ?? "";
        NameProblem.Visibility = problem == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void NewNameBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;          // Enter here means Rename, not the default Overwrite
        if (RenameButton.IsEnabled) Choose(ConflictChoice.Rename);
    }

    private void Choice_Click(object sender, RoutedEventArgs e) =>
        Choose(Enum.Parse<ConflictChoice>((string)((Button)sender).Tag));

    private void Choose(ConflictChoice choice)
    {
        _choice = choice;
        DialogResult = true;
    }
}
