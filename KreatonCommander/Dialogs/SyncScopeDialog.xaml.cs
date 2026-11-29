using System.Windows;

namespace KreatonCommander.Dialogs;

/// <summary>Asks whether a sync covers subfolders too, or only the files in the folder itself.</summary>
public partial class SyncScopeDialog : Window
{
    public bool IncludeSubfolders { get; private set; }

    private SyncScopeDialog(string source, string target, bool lastChoice)
    {
        InitializeComponent();
        FoldersText.Text = $"From {source}\nTo {target}";
        Loaded += (_, _) => (lastChoice ? AllButton : TopButton).Focus();
    }

    /// <summary>True to include subfolders, false for this folder only, null when cancelled.</summary>
    public static bool? Ask(Window owner, string source, string target, bool lastChoice)
    {
        var d = new SyncScopeDialog(source, target, lastChoice) { Owner = owner };
        return d.ShowDialog() == true ? d.IncludeSubfolders : null;
    }

    private void All_Click(object sender, RoutedEventArgs e) { IncludeSubfolders = true; DialogResult = true; }
    private void Top_Click(object sender, RoutedEventArgs e) { IncludeSubfolders = false; DialogResult = true; }
}
