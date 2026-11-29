using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KreatonCommander.Dialogs;
using KreatonCommander.Models;
using KreatonCommander.Services;

namespace KreatonCommander.Controls;

public sealed record DriveEntry(string Root, string Display);

/// <summary>
/// One of the two commander panes. Cursor = the selected row; "marked" items (Insert/Space/Ctrl+click)
/// are what file operations act on, falling back to the item under the cursor.
/// </summary>
public partial class FilePanel : UserControl
{
    private static readonly Brush ActiveHeader = new SolidColorBrush(Color.FromRgb(0xCC, 0xE4, 0xF7));
    private static readonly Brush InactiveHeader = new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xEE));

    private List<FileItem> _items = [];
    private ListCollectionView? _view;
    private string _sortMember = "Name";
    private ListSortDirection _sortDir = ListSortDirection.Ascending;
    private FileSystemWatcher? _watcher;
    private readonly DispatcherTimer _refreshTimer;
    private int _loadVersion;
    private string _quickSearch = "";
    private DateTime _quickSearchTime;
    private bool _suppressDriveChange;

    public FilePanel()
    {
        InitializeComponent();
        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _refreshTimer.Tick += async (_, _) => { _refreshTimer.Stop(); await RefreshAsync(); };
        IsKeyboardFocusWithinChanged += (_, e) =>
        {
            if ((bool)e.NewValue) PanelActivated?.Invoke(this, EventArgs.Empty);
        };
        IsActive = false;
        LoadDrives();
    }

    /// <summary>Raised when the panel receives keyboard focus.</summary>
    public event EventHandler? PanelActivated;

    /// <summary>Raised after a folder was loaded.</summary>
    public event EventHandler? PathChanged;

    /// <summary>Raised by the context menu; the main window executes the command.</summary>
    public event EventHandler<string>? CommandRequested;

    public string CurrentPath { get; private set; } = "";
    public bool ShowHidden { get; set; } = true;
    public FileItem? CurrentItem => FileGrid.SelectedItem as FileItem;

    public bool IsActive
    {
        set => PathBox.Background = value ? ActiveHeader : InactiveHeader;
    }

    /// <summary>Marked items, or the item under the cursor when nothing is marked.</summary>
    public IReadOnlyList<FileItem> GetSelectedOrCurrent()
    {
        var marked = _items.Where(i => i.IsMarked).ToList();
        if (marked.Count > 0) return marked;
        return CurrentItem is { IsParent: false } c ? [c] : [];
    }

    // ------------------------------------------------------------------ loading

    public Task NavigateAsync(string path, string? selectName = null, bool? focus = null) =>
        LoadAsync(path, selectName, null, -1, focus);

    public async Task RefreshAsync(bool? focus = null)
    {
        if (string.IsNullOrEmpty(CurrentPath)) return;
        string path = CurrentPath;
        // Folder deleted underneath us: walk up to the nearest existing parent.
        while (!Directory.Exists(path))
        {
            var parent = Path.GetDirectoryName(path);
            if (parent == null) return;
            path = parent;
        }
        var marked = _items.Where(i => i.IsMarked).Select(i => i.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        await LoadAsync(path, CurrentItem?.Name, marked, FileGrid.SelectedIndex, focus);
    }

    private async Task LoadAsync(string path, string? selectName, HashSet<string>? marks, int fallbackIndex, bool? focus)
    {
        int version = ++_loadVersion;
        string full;
        List<FileItem> items;
        try
        {
            full = Path.GetFullPath(path);
            bool showHidden = ShowHidden;
            items = await Task.Run(() => ReadDirectory(full, showHidden));
        }
        catch (Exception ex)
        {
            if (version == _loadVersion)
            {
                PathBox.Text = CurrentPath;
                MessageBox.Show(Window.GetWindow(this), ex.Message, "Kreaton Commander",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            return;
        }
        if (version != _loadVersion) return; // a newer navigation won

        bool hadFocus = focus ?? (IsKeyboardFocusWithin && !PathBox.IsKeyboardFocusWithin);

        if (marks is { Count: > 0 })
            foreach (var it in items)
                if (marks.Contains(it.Name)) it.IsMarked = true;

        CurrentPath = full;
        PathBox.Text = full;
        _items = items;
        _view = new ListCollectionView(_items) { CustomSort = new FileItemComparer(_sortMember, _sortDir) };
        FileGrid.ItemsSource = _view;
        ApplySortGlyph();
        UpdateDriveCombo();
        UpdateWatcher();
        UpdateStatus();

        FileItem? target = null;
        if (selectName != null)
            target = items.FirstOrDefault(i => string.Equals(i.Name, selectName, StringComparison.OrdinalIgnoreCase));
        if (target == null && _view.Count > 0)
            target = (FileItem)_view.GetItemAt(Math.Clamp(fallbackIndex, 0, _view.Count - 1));
        if (target != null) SetCursor(target, hadFocus);

        PathChanged?.Invoke(this, EventArgs.Empty);
    }

    private static List<FileItem> ReadDirectory(string path, bool showHidden)
    {
        var di = new DirectoryInfo(path);
        if (!di.Exists) throw new DirectoryNotFoundException($"Folder not found:\n{path}");

        var list = new List<FileItem>();
        if (di.Parent != null) list.Add(FileItem.Parent(di.Parent.FullName));

        var opts = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            ReturnSpecialDirectories = false,
            AttributesToSkip = showHidden ? 0 : FileAttributes.Hidden | FileAttributes.System
        };
        foreach (var fsi in di.EnumerateFileSystemInfos("*", opts))
        {
            bool isDir = (fsi.Attributes & FileAttributes.Directory) != 0;
            list.Add(new FileItem(fsi.Name, fsi.FullName, isDir,
                isDir ? -1 : ((FileInfo)fsi).Length, fsi.LastWriteTime, fsi.Attributes));
        }
        return list;
    }

    private void UpdateWatcher()
    {
        _watcher?.Dispose();
        _watcher = null;
        try
        {
            var w = new FileSystemWatcher(CurrentPath)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName |
                               NotifyFilters.LastWrite | NotifyFilters.Size
            };
            FileSystemEventHandler h = (_, _) => ScheduleRefresh();
            w.Created += h;
            w.Deleted += h;
            w.Changed += h;
            w.Renamed += (_, _) => ScheduleRefresh();
            w.EnableRaisingEvents = true;
            _watcher = w;
        }
        catch { /* some locations (e.g. certain network shares) can't be watched */ }
    }

    // Throttled: at most one refresh per 500 ms while changes keep coming.
    private void ScheduleRefresh() =>
        Dispatcher.BeginInvoke(() => { if (!_refreshTimer.IsEnabled) _refreshTimer.Start(); });

    // ------------------------------------------------------------------ drives

    private void LoadDrives()
    {
        var drives = new List<DriveEntry>();
        foreach (var d in DriveInfo.GetDrives())
        {
            string label = "";
            try { if (d.IsReady) label = d.VolumeLabel; } catch { }
            if (string.IsNullOrEmpty(label)) label = d.DriveType.ToString();
            drives.Add(new DriveEntry(d.Name, $"{d.Name.TrimEnd('\\')}  [{label}]"));
        }
        DriveCombo.ItemsSource = drives;
    }

    private void UpdateDriveCombo()
    {
        _suppressDriveChange = true;
        try
        {
            var root = Path.GetPathRoot(CurrentPath) ?? "";
            DriveCombo.SelectedItem = (DriveCombo.ItemsSource as List<DriveEntry>)?
                .FirstOrDefault(d => string.Equals(d.Root, root, StringComparison.OrdinalIgnoreCase));
            try
            {
                var di = new DriveInfo(root);
                FreeSpaceText.Text = $"{Fmt.Human(di.AvailableFreeSpace)} free of {Fmt.Human(di.TotalSize)}";
            }
            catch { FreeSpaceText.Text = ""; }
        }
        finally { _suppressDriveChange = false; }
    }

    public void OpenDriveList()
    {
        DriveCombo.Focus();
        DriveCombo.IsDropDownOpen = true;
    }

    private void DriveCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressDriveChange || DriveCombo.SelectedItem is not DriveEntry d) return;
        if (!DriveCombo.IsDropDownOpen) _ = NavigateAsync(d.Root, focus: true);
    }

    private void DriveCombo_DropDownClosed(object? sender, EventArgs e)
    {
        if (DriveCombo.SelectedItem is DriveEntry d &&
            !string.Equals(Path.GetPathRoot(CurrentPath), d.Root, StringComparison.OrdinalIgnoreCase))
            _ = NavigateAsync(d.Root, focus: true);
        else
            FocusList();
    }

    // ------------------------------------------------------------------ cursor & focus

    public void FocusList()
    {
        var item = CurrentItem ?? (_view is { Count: > 0 } ? (FileItem)_view.GetItemAt(0) : null);
        if (item != null) SetCursor(item, true);
        else FileGrid.Focus();
    }

    public void SelectByName(string name)
    {
        var item = _items.FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
        if (item != null) SetCursor(item, true);
    }

    private void SetCursor(FileItem item, bool focus)
    {
        FileGrid.SelectedItem = item;
        FileGrid.CurrentCell = new DataGridCellInfo(item, FileGrid.Columns[0]);
        FileGrid.ScrollIntoView(item);
        if (!focus) return;
        FileGrid.UpdateLayout();
        if (FileGrid.ItemContainerGenerator.ContainerFromItem(item) is DataGridRow row &&
            FileGrid.Columns[0].GetCellContent(row)?.Parent is DataGridCell cell)
            cell.Focus();
        else
            FileGrid.Focus();
    }

    private void MoveCursor(int delta)
    {
        if (_view == null || _view.Count == 0) return;
        int idx = Math.Clamp(FileGrid.SelectedIndex + delta, 0, _view.Count - 1);
        SetCursor((FileItem)_view.GetItemAt(idx), true);
    }

    private void MoveCursorTo(int index)
    {
        if (_view == null || _view.Count == 0) return;
        SetCursor((FileItem)_view.GetItemAt(Math.Clamp(index, 0, _view.Count - 1)), true);
    }

    // ------------------------------------------------------------------ navigation

    public void OpenCurrent()
    {
        var it = CurrentItem;
        if (it == null) return;
        if (it.IsParent) GoUp();
        else if (it.IsDirectory) _ = NavigateAsync(it.FullPath, focus: true);
        else ShellOpen(it.FullPath);
    }

    public void GoUp()
    {
        var parent = Directory.GetParent(CurrentPath);
        if (parent == null) return;
        _ = NavigateAsync(parent.FullName, Path.GetFileName(CurrentPath.TrimEnd('\\')), true);
    }

    private void ShellOpen(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = CurrentPath });
        }
        catch (Exception ex)
        {
            MessageBox.Show(Window.GetWindow(this), ex.Message, "Open", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void PathBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            var text = Environment.ExpandEnvironmentVariables(PathBox.Text.Trim().Trim('"'));
            if (File.Exists(text))
                _ = NavigateAsync(Path.GetDirectoryName(text)!, Path.GetFileName(text), true);
            else
                _ = NavigateAsync(text, focus: true);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            PathBox.Text = CurrentPath;
            FocusList();
            e.Handled = true;
        }
    }

    // ------------------------------------------------------------------ marking

    private void ToggleMark(FileItem? item)
    {
        if (item == null || item.IsParent) return;
        item.IsMarked = !item.IsMarked;
        UpdateStatus();
    }

    public void MarkAll(bool mark)
    {
        foreach (var i in _items.Where(i => !i.IsParent)) i.IsMarked = mark;
        UpdateStatus();
    }

    public void InvertMarks()
    {
        foreach (var i in _items.Where(i => !i.IsParent && !i.IsDirectory)) i.IsMarked = !i.IsMarked;
        UpdateStatus();
    }

    public void MarkByPattern(bool mark)
    {
        var text = InputDialog.Ask(Window.GetWindow(this)!, mark ? "Mark files" : "Unmark files",
            mark ? "Mark files matching (e.g. *.txt;*.log):" : "Unmark files matching:", "*.*");
        if (text == null) return;
        var patterns = Wildcard.ParsePatterns(text, wrapBareWords: false);
        foreach (var i in _items.Where(i => !i.IsParent && !i.IsDirectory))
            if (Wildcard.IsMatch(i.Name, patterns)) i.IsMarked = mark;
        UpdateStatus();
        FocusList();
    }

    private async void CalculateFolderSize(FileItem item)
    {
        if (!item.IsDirectory || item.IsParent) return;
        StatusText.Text = $"Calculating size of {item.Name}...";
        var path = item.FullPath;
        item.Size = await Task.Run(() => FileOperations.MeasureDirectory(path));
        UpdateStatus();
    }

    public void UpdateStatus()
    {
        long totalBytes = 0, markedBytes = 0;
        int files = 0, dirs = 0, mFiles = 0, mDirs = 0;
        foreach (var i in _items)
        {
            if (i.IsParent) continue;
            if (i.IsDirectory) { dirs++; if (i.IsMarked) mDirs++; }
            else { files++; totalBytes += i.Size; if (i.IsMarked) mFiles++; }
            if (i.IsMarked && i.Size > 0) markedBytes += i.Size;
        }
        StatusText.Text = $"{Fmt.Human(markedBytes)} / {Fmt.Human(totalBytes)} in {mFiles} / {files} files, {mDirs} / {dirs} folders";
    }

    // ------------------------------------------------------------------ sorting

    private void FileGrid_Sorting(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;
        var member = e.Column.SortMemberPath;
        _sortDir = _sortMember == member && _sortDir == ListSortDirection.Ascending
            ? ListSortDirection.Descending
            : ListSortDirection.Ascending;
        _sortMember = member;
        if (_view != null)
        {
            var current = CurrentItem;
            _view.CustomSort = new FileItemComparer(_sortMember, _sortDir);
            if (current != null) SetCursor(current, true);
        }
        ApplySortGlyph();
    }

    private void ApplySortGlyph()
    {
        foreach (var c in FileGrid.Columns)
            c.SortDirection = c.SortMemberPath == _sortMember ? _sortDir : null;
    }

    // ------------------------------------------------------------------ input

    private void FileGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        bool handled = true;
        switch (e.Key)
        {
            case Key.Enter when mods == ModifierKeys.None: OpenCurrent(); break;
            case Key.Back when mods == ModifierKeys.None: GoUp(); break;
            case Key.PageUp when mods == ModifierKeys.Control: GoUp(); break;
            case Key.PageDown when mods == ModifierKeys.Control: OpenCurrent(); break;
            case Key.Insert when mods == ModifierKeys.None: ToggleMark(CurrentItem); MoveCursor(1); break;
            case Key.Space when mods == ModifierKeys.None:
                var cur = CurrentItem;
                ToggleMark(cur);
                if (cur is { IsDirectory: true, IsMarked: true }) CalculateFolderSize(cur);
                break;
            case Key.Down when mods == ModifierKeys.Shift: ToggleMark(CurrentItem); MoveCursor(1); break;
            case Key.Up when mods == ModifierKeys.Shift: ToggleMark(CurrentItem); MoveCursor(-1); break;
            case Key.Home when mods == ModifierKeys.None: MoveCursorTo(0); break;
            case Key.End when mods == ModifierKeys.None: MoveCursorTo(int.MaxValue); break;
            case Key.A when mods == ModifierKeys.Control: MarkAll(true); break;
            case Key.D when mods == ModifierKeys.Control: MarkAll(false); break;
            case Key.Add: MarkByPattern(true); break;
            case Key.Subtract: MarkByPattern(false); break;
            case Key.Multiply: InvertMarks(); break;
            default: handled = false; break;
        }
        e.Handled = handled;
    }

    // Type-ahead: jump to the first item starting with the typed letters.
    private void FileGrid_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0]) || e.Text == " " || _view == null) return;
        var now = DateTime.Now;
        if ((now - _quickSearchTime).TotalMilliseconds > 1000) _quickSearch = "";
        _quickSearchTime = now;
        _quickSearch += e.Text;
        var match = _view.Cast<FileItem>()
            .FirstOrDefault(i => !i.IsParent && i.Name.StartsWith(_quickSearch, StringComparison.OrdinalIgnoreCase));
        if (match != null) SetCursor(match, true);
        e.Handled = true;
    }

    private FileItem? ItemFromEvent(RoutedEventArgs e)
    {
        var d = e.OriginalSource as DependencyObject;
        while (d != null && d is not DataGridRow)
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        return (d as DataGridRow)?.Item as FileItem;
    }

    private void FileGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control && ItemFromEvent(e) is { } item)
        {
            ToggleMark(item);
            SetCursor(item, true);
            e.Handled = true;
        }
    }

    private void FileGrid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (ItemFromEvent(e) is { } item) SetCursor(item, true);
    }

    private void FileGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && ItemFromEvent(e) != null) OpenCurrent();
    }

    private void Menu_Click(object sender, RoutedEventArgs e)
    {
        var cmd = (string)((MenuItem)sender).Tag;
        if (cmd == "Open") OpenCurrent();
        else CommandRequested?.Invoke(this, cmd);
    }
}
