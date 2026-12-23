using System.Windows;
using KreatonCommander.Help;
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
    /// <summary>The last multi-rename (old path, new path), so Undo can put the names back. Kept while the program runs.</summary>
    private static List<(string OldPath, string NewPath, bool IsDirectory)> _lastBatch = [];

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
        UndoButton.IsEnabled = _lastBatch.Count > 0;
        UndoButton.ToolTip = _lastBatch.Count == 0 ? "Nothing to undo yet"
            : $"Put back the names from the last multi-rename: {Describe(_lastBatch)}";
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

    private RegexHelpWindow? _regexHelp;

    /// <summary>The ? button: opens the regular expression help, or brings it to the front when it is open.</summary>
    private void RegexHelp_Click(object sender, RoutedEventArgs e)
    {
        if (_regexHelp != null) { _regexHelp.Activate(); return; }
        _regexHelp = new RegexHelpWindow(UseSample) { Owner = this };
        _regexHelp.Closed += (_, _) => _regexHelp = null;
        _regexHelp.Show();
    }

    private void UseSample(RegexSample sample)
    {
        RegexCheck.IsChecked = true;
        CaseCheck.IsChecked = false;
        ExtensionCheck.IsChecked = sample.IncludeExtension;
        FindBox.Text = sample.Find;
        ReplaceBox.Text = sample.Replace;
        Activate();
        ReplaceBox.Focus();
        ReplaceBox.SelectAll();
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
        var renamed = before.Where(b => !string.Equals(b.Old, b.Row.Path, StringComparison.Ordinal)).ToList();
        _done = renamed.Select(b => (b.Old, b.Row.Path)).ToList();
        if (renamed.Count > 0) _lastBatch = renamed.Select(b => (b.Old, b.Row.Path, b.Row.IsDirectory)).ToList();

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

    private static string Describe(List<(string OldPath, string NewPath, bool IsDirectory)> batch)
    {
        var (oldPath, newPath, _) = batch[0];
        var first = $"{Path.GetFileName(newPath)} → {Path.GetFileName(oldPath)}";
        return batch.Count == 1 ? first : $"{batch.Count:N0} names, e.g. {first}";
    }

    /// <summary>
    /// Puts back the names from the last multi-rename, whichever files this window was opened for. Checked
    /// first like a rename: if a file has gone, or its old name is taken now, nothing is changed.
    /// </summary>
    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (_lastBatch.Count == 0) return;
        if (MessageBox.Show(this, $"Undo the last multi-rename?\n\n{Describe(_lastBatch)}", "Multi-rename",
                MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

        var rows = MultiRename.UndoRows(_lastBatch);
        var missing = rows.Where(r => !(r.IsDirectory ? Directory.Exists(r.Path) : File.Exists(r.Path))).ToList();
        if (missing.Count == 0) MultiRename.Check(rows);
        var problems = missing.Select(r => $"{r.OldName}: not there any more")
            .Concat(rows.Where(r => r.IsProblem).Select(r => $"{r.OldName} → {r.NewName}: {r.Message}")).ToList();
        if (problems.Count > 0)
        {
            var shown = string.Join("\n", problems.Take(15)) + (problems.Count > 15 ? $"\n... and {problems.Count - 15} more" : "");
            MessageBox.Show(this, $"The last rename can't be undone, so nothing was changed:\n\n{shown}", "Multi-rename",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var before = rows.Where(r => r.Changes).Select(r => (Row: r, Old: r.Path)).ToList();
        var errors = MultiRename.Apply(rows);
        _done = before.Where(b => !string.Equals(b.Old, b.Row.Path, StringComparison.Ordinal)).Select(b => (b.Old, b.Row.Path)).ToList();
        // What couldn't be put back stays undoable
        var putBack = new HashSet<string>(_done.Select(d => d.Item1), StringComparer.OrdinalIgnoreCase);
        _lastBatch = _lastBatch.Where(b => !putBack.Contains(b.NewPath)).ToList();

        if (errors.Count > 0)
        {
            var shown = string.Join("\n", errors.Take(15)) + (errors.Count > 15 ? $"\n... and {errors.Count - 15} more" : "");
            MessageBox.Show(this, $"{_done.Count:N0} put back, {errors.Count:N0} problem(s):\n\n{shown}", "Multi-rename",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        DialogResult = true;
    }
}
