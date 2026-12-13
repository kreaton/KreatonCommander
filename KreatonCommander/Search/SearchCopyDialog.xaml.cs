using System.Windows;
using KreatonCommander.Services;

namespace KreatonCommander.Search;

/// <summary>Where to copy or move search results, and whether to keep their folders or put them all in one.</summary>
public partial class SearchCopyDialog : Window
{
    private static bool _keepFolders = true;   // remembered while the program runs
    private static bool _skipIdentical;
    private readonly TransferItem _sample;

    private SearchCopyDialog(TransferItem sample)
    {
        InitializeComponent();
        _sample = sample;
    }

    public string Target => TargetBox.Text.Trim().Trim('"');
    public bool KeepFolders => KeepFoldersCheck.IsChecked == true;
    public bool SkipIdentical => SkipIdenticalCheck.IsChecked == true;

    /// <summary>Null when cancelled.</summary>
    public static (string Target, bool KeepFolders, bool SkipIdentical)? Ask(Window owner, bool move, string what, string target, TransferItem sample)
    {
        var dlg = new SearchCopyDialog(sample) { Owner = owner, Title = move ? "Move" : "Copy" };
        dlg.Prompt.Text = $"{(move ? "Move" : "Copy")} {what} to:";
        dlg.TargetBox.Text = target;
        dlg.KeepFoldersCheck.IsChecked = _keepFolders;
        dlg.SkipIdenticalCheck.IsChecked = _skipIdentical;
        dlg.ShowExample();
        dlg.Loaded += (_, _) => { dlg.TargetBox.Focus(); dlg.TargetBox.SelectAll(); };
        if (dlg.ShowDialog() != true) return null;
        _keepFolders = dlg.KeepFolders;
        _skipIdentical = dlg.SkipIdentical;
        return (dlg.Target, dlg.KeepFolders, dlg.SkipIdentical);
    }

    private void ShowExample()
    {
        var name = System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(_sample.Path));
        var rel = System.IO.Path.GetRelativePath(_sample.Root, _sample.Path);
        Example.Text = KeepFolders
            ? $"For example {rel} goes to …\\{rel}. Results with the same name can't collide."
            : $"For example {rel} goes to …\\{name}. Results with the same name are numbered: \"name (2)\", \"name (3)\"…  A selected folder's files go in one by one.";
    }

    private void Keep_Changed(object sender, RoutedEventArgs e)
    {
        if (IsInitialized && _sample != null) ShowExample();
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { InitialDirectory = System.IO.Directory.Exists(Target) ? Target : "" };
        if (dlg.ShowDialog(this) == true) TargetBox.Text = dlg.FolderName;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (Target.Length == 0) { TargetBox.Focus(); return; }
        DialogResult = true;
    }
}
