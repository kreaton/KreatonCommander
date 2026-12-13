using System.Windows;
using KreatonCommander.Services;

namespace KreatonCommander.Dialogs;

/// <summary>
/// Ctrl+M: renames many files and folders at once by replacing text in their names. Shows every new name
/// before anything happens and only allows Rename when no two names clash and none is taken or invalid.
/// </summary>
public partial class MultiRenameWindow : Window
{
    // Remembered while the program runs
    private static string _find = "", _replace = "";
    private static bool _case, _regex, _extension;

    private readonly List<RenameRow> _rows;

    private MultiRenameWindow(IEnumerable<(string Path, bool IsDirectory)> items)
    {
        InitializeComponent();
        _rows = items.Select(i => new RenameRow { Path = i.Path, IsDirectory = i.IsDirectory }).ToList();
        foreach (var r in _rows) r.NewName = r.OldName;
        Rows.ItemsSource = _rows;
        // The folder only matters when the names come from more than one (Find Files)
        if (_rows.Select(r => r.Folder).Distinct(StringComparer.OrdinalIgnoreCase).Count() <= 1)
            FolderColumn.Visibility = Visibility.Collapsed;

        FindBox.Text = _find;
        ReplaceBox.Text = _replace;
        CaseCheck.IsChecked = _case;
        RegexCheck.IsChecked = _regex;
        ExtensionCheck.IsChecked = _extension;
        Loaded += (_, _) => { FindBox.Focus(); FindBox.SelectAll(); Update(); };
    }

    /// <summary>
    /// Shows the window for these files and folders. Returns the paths they have afterwards (old → new) for
    /// the ones renamed, or null when cancelled.
    /// </summary>
    public static IReadOnlyList<(string OldPath, string NewPath)>? Ask(Window owner, IEnumerable<(string Path, bool IsDirectory)> items)
    {
        var dlg = new MultiRenameWindow(items) { Owner = owner };
        dlg.Title = dlg._rows.Count == 1 ? "Multi-rename: 1 name" : $"Multi-rename: {dlg._rows.Count:N0} names";
        return dlg.ShowDialog() == true ? dlg._done : null;
    }

    private List<(string, string)> _done = [];

    private RenameRule Rule => new(FindBox.Text, ReplaceBox.Text, CaseCheck.IsChecked == true,
        RegexCheck.IsChecked == true, ExtensionCheck.IsChecked == true);

    private void Rule_Changed(object sender, RoutedEventArgs e)
    {
        if (IsLoaded) Update();
    }

    /// <summary>Works out the new names and checks them; Rename is only possible without problems.</summary>
    private void Update()
    {
        try { MultiRename.Preview(_rows, Rule); }
        catch (ArgumentException ex)
        {
            Summary.Text = "Invalid regular expression: " + ex.Message;
            RenameButton.IsEnabled = false;
            return;
        }
        Rows.Items.Refresh();

        int changes = _rows.Count(r => r.Changes), problems = _rows.Count(r => r.IsProblem);
        if (problems > 0)
        {
            Summary.Text = $"{problems:N0} of the new names can't be used (shown in red), so nothing can be renamed yet.";
            Summary.Foreground = System.Windows.Media.Brushes.Firebrick;
            if (_rows.FirstOrDefault(r => r.IsProblem) is { } first) Rows.ScrollIntoView(first);
        }
        else
        {
            Summary.Text = changes == 0 ? (FindBox.Text.Length == 0 ? "Type the text to replace." : "No name contains that text.")
                : changes == 1 ? "1 name will change." : $"{changes:N0} names will change.";
            Summary.Foreground = SystemColors.ControlTextBrush;
        }
        RenameButton.IsEnabled = changes > 0 && problems == 0;
    }

    private void Rename_Click(object sender, RoutedEventArgs e)
    {
        Update();   // the folders may have changed since the last look
        if (!RenameButton.IsEnabled) return;

        var before = _rows.Where(r => r.Changes).Select(r => (Row: r, Old: r.Path)).ToList();
        var errors = MultiRename.Apply(_rows);
        _done = before.Where(b => !string.Equals(b.Old, b.Row.Path, StringComparison.Ordinal))
                      .Select(b => (b.Old, b.Row.Path)).ToList();

        _find = FindBox.Text; _replace = ReplaceBox.Text;
        _case = CaseCheck.IsChecked == true; _regex = RegexCheck.IsChecked == true; _extension = ExtensionCheck.IsChecked == true;

        if (errors.Count > 0)
        {
            var shown = string.Join("\n", errors.Take(15)) + (errors.Count > 15 ? $"\n... and {errors.Count - 15} more" : "");
            MessageBox.Show(this, $"{_done.Count:N0} renamed, {errors.Count:N0} problem(s):\n\n{shown}", "Multi-rename",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        DialogResult = true;
    }
}
