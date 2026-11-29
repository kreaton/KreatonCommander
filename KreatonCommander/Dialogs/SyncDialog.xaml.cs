using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KreatonCommander.Services;

namespace KreatonCommander.Dialogs;

/// <summary>Shows what a sync will do (counts and the full list) and asks to go ahead.</summary>
public partial class SyncDialog : Window
{
    public bool ToRecycleBin => RecycleBox.IsChecked == true;

    public SyncDialog(FolderSync sync)
    {
        InitializeComponent();
        SourceText.Text = sync.Source;
        TargetText.Text = sync.Target;
        ScopeText.Text = sync.IncludeSubfolders
            ? "This folder and all its subfolders"
            : "Only the files in this folder (subfolders left alone)";

        var a = sync.Actions;
        var copies = a.Where(x => x.Kind == SyncKind.Copy).ToList();
        var updates = a.Where(x => x.Kind == SyncKind.Update).ToList();
        var newFolders = a.Count(x => x.Kind == SyncKind.NewFolder);
        var deletes = a.Where(x => x.Kind == SyncKind.Delete).ToList();
        int deletedFiles = deletes.Sum(x => x.Files);
        int deletedFolders = deletes.Count(x => x.IsDirectory);
        var newer = a.Count(x => x.Kind == SyncKind.NewerInTarget);
        var skipped = a.Count(x => x.Kind == SyncKind.Skipped);

        Line("New files to copy", $"{copies.Count}", copies.Count > 0 ? $"{Fmt.Human(copies.Sum(x => x.Bytes))}" +
            (newFolders > 0 ? $", in {newFolders} new folder(s)" : "") : "", "#2F7D32");
        Line("Files to update (older in the target)", $"{updates.Count}",
            updates.Count > 0 ? Fmt.Human(updates.Sum(x => x.Bytes)) : "", "#2B3A9E");
        Line("Only in the target, to delete", $"{deletedFiles} file(s)" + (deletedFolders > 0 ? $", {deletedFolders} folder(s)" : ""),
            deletes.Count > 0 ? Fmt.Human(deletes.Sum(x => x.Bytes)) : "", deletes.Count > 0 ? "#C92A2A" : "#2F7D32");
        if (newer > 0) Line("Newer in the target – left alone", $"{newer}", "", "#9A6700");
        if (skipped > 0) Line("Folder links – not followed, left alone", $"{skipped}", "", "#5B6475");

        if (deletes.Count > 0)
        {
            DeleteWarning.Visibility = Visibility.Visible;
            DeleteWarningText.Text = $"{deletedFiles} file(s)" + (deletedFolders > 0 ? $" and {deletedFolders} folder(s)" : "") +
                                     $" in {sync.Target} are not in the source and will be deleted.";
        }

        int changes = copies.Count + updates.Count + deletes.Count + newFolders;
        SyncButton.Content = $"Sync {changes} change(s)";
        // Changes first, then what is left alone
        ActionList.ItemsSource = a.OrderBy(x => x.Kind switch
        {
            SyncKind.Delete => 0, SyncKind.NewFolder or SyncKind.Copy => 1, SyncKind.Update => 2, _ => 3,
        }).ThenBy(x => x.Relative, StringComparer.OrdinalIgnoreCase).ToList();
        Loaded += (_, _) => SyncButton.Focus();
    }

    private void Line(string label, string count, string detail, string color)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        var brush = (Brush)new BrushConverter().ConvertFromString(color)!;
        row.Children.Add(new TextBlock { Text = label, Foreground = (Brush)new BrushConverter().ConvertFromString("#1F2430")! });
        var c = new TextBlock { Text = count, FontWeight = FontWeights.SemiBold, Foreground = brush };
        Grid.SetColumn(c, 1);
        row.Children.Add(c);
        var d = new TextBlock { Text = detail, Foreground = (Brush)new BrushConverter().ConvertFromString("#5B6475")! };
        Grid.SetColumn(d, 2);
        row.Children.Add(d);
        Summary.Children.Add(row);
    }

    private void Sync_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
