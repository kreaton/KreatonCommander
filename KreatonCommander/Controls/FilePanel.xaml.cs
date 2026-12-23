using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using KreatonCommander.Commands;
using KreatonCommander.Dialogs;
using KreatonCommander.Models;
using KreatonCommander.Services;

namespace KreatonCommander.Controls;

/// <summary>A drive in the drive list. <see cref="Disconnected"/>: a mapped network drive that isn't reachable now.</summary>
public sealed record DriveEntry(string Root, string Display, bool Disconnected = false);

/// <summary>One tab of a panel: just a remembered location.</summary>
public sealed class PanelTab : INotifyPropertyChanged
{
    private string _path;
    private bool _isActive;

    public PanelTab(string path) => _path = path;

    public string? SelectedName { get; set; }

    /// <summary>The last folders browsed in this tab, oldest first, for back/forward (Alt+Left/Right).</summary>
    public List<string> History { get; } = [];
    public int HistoryIndex { get; set; } = -1;
    public const int HistorySize = 5;

    /// <summary>Records a visit: drops anything ahead of the current entry and keeps the last five.</summary>
    public void Record(string path)
    {
        if (HistoryIndex >= 0 && string.Equals(History[HistoryIndex], path, StringComparison.OrdinalIgnoreCase)) return;
        if (HistoryIndex < History.Count - 1) History.RemoveRange(HistoryIndex + 1, History.Count - HistoryIndex - 1);
        History.Add(path);
        if (History.Count > HistorySize) History.RemoveRange(0, History.Count - HistorySize);
        HistoryIndex = History.Count - 1;
    }

    public string Path
    {
        get => _path;
        set { _path = value; Changed(nameof(Path)); Changed(nameof(Title)); }
    }

    public string Title
    {
        get
        {
            var name = System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(_path));
            return string.IsNullOrEmpty(name) ? _path.TrimEnd('\\') : name;
        }
    }

    public bool IsActive
    {
        get => _isActive;
        set { _isActive = value; Changed(nameof(IsActive)); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

public sealed class FilesDroppedEventArgs(IReadOnlyList<string> files, string targetFolder, bool move) : EventArgs
{
    public IReadOnlyList<string> Files { get; } = files;
    public string TargetFolder { get; } = targetFolder;
    public bool Move { get; } = move;
}

/// <summary>
/// One of the two commander panes. Cursor = the selected row; "marked" items (Insert/Space/Ctrl+click)
/// are what file operations act on, falling back to the item under the cursor.
/// A location can be a real folder or a folder inside a zip file (read-only).
/// </summary>
public partial class FilePanel : UserControl
{
    // Path bar: the active panel's is solid and bold, the other's pale with grey text
    private static readonly Brush ActiveHeader = Frozen(0x2F, 0x55, 0xD4);
    private static readonly Brush ActiveHeaderText = Brushes.White;
    private static readonly Brush InactiveHeader = Frozen(0xEC, 0xEE, 0xF2);
    private static readonly Brush InactiveHeaderText = Frozen(0x6B, 0x72, 0x80);
    private static readonly Brush ActiveArchiveHeader = Frozen(0xE0, 0x9A, 0x10);
    private static readonly Brush ArchiveHeader = Frozen(0xFF, 0xF1, 0xC9);
    private static readonly Brush ActiveArchiveHeaderText = Frozen(0x2B, 0x1A, 0x00);

    // Both panels on the same folder: the path text turns red-ish
    private static readonly Brush SameActiveText = Frozen(0xFF, 0xB4, 0xB4);
    private static readonly Brush SameInactiveText = Frozen(0xC9, 0x2A, 0x2A);
    private static readonly Brush SameArchiveText = Frozen(0x8B, 0x10, 0x10);

    private static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    /// <summary>Panel a drag started from (drag and drop is synchronous, so a static is enough).</summary>
    private static FilePanel? _dragSource;

    private List<FileItem> _items = [];
    private ListCollectionView? _view;
    private string _filter = "";
    private string[]? _filterPatterns;   // set when the filter has * or ?
    // Folders open newest first (subfolders before files, as always)
    private string _sortMember = "Modified";
    private ListSortDirection _sortDir = ListSortDirection.Descending;
    private FileSystemWatcher? _watcher;
    private readonly DispatcherTimer _refreshTimer;
    private int _loadVersion;
    /// <summary>The folder being opened, or the current one.</summary>
    private string _openingPath = "";
    private string _quickSearch = "";
    private DateTime _quickSearchTime;
    private bool _suppressDriveChange;
    private bool _isActive;
    private string? _archiveFile;
    private string _archiveInner = "";
    private Point _dragStart;
    private FileItem? _dragItem;
    private FileItem? _rightClickItem;
    private readonly ObservableCollection<PanelTab> _tabs = [];
    private PanelTab? _activeTab;

    public FilePanel()
    {
        InitializeComponent();
        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _refreshTimer.Tick += async (_, _) =>
        {
            if (DriveCombo.IsDropDownOpen) return;   // a refresh would close the open list: try again at the next tick
            _refreshTimer.Stop();
            await RefreshAsync();
        };
        IsKeyboardFocusWithinChanged += (_, e) =>
        {
            if ((bool)e.NewValue) PanelActivated?.Invoke(this, EventArgs.Empty);
        };
        TabStrip.ItemsSource = _tabs;
        IsActive = false;
        Dispatcher.InvokeAsync(LoadDrivesAsync);   // once the app runs: before that an await doesn't come back to this thread
    }

    /// <summary>Raised when the panel receives keyboard focus.</summary>
    public event EventHandler? PanelActivated;

    /// <summary>Raised after every load (also refreshes).</summary>
    public event EventHandler? PathChanged;

    /// <summary>Raised when the panel moved to a different location (for the most-used list).</summary>
    public event EventHandler<string>? Navigated;

    /// <summary>Commands the main window executes (context menu, shell "rename").</summary>
    public event EventHandler<CommandId>? CommandRequested;

    /// <summary>Files dropped to be copied/moved into this panel.</summary>
    public event EventHandler<FilesDroppedEventArgs>? FilesDropped;

    public string CurrentPath { get; private set; } = "";
    public bool ShowHidden { get; set; } = true;
    public FileItem? CurrentItem => FileGrid.SelectedItem as FileItem;

    /// <summary>True when showing the inside of a zip file.</summary>
    public bool InArchive => _archiveFile != null;
    public string? ArchiveFile => _archiveFile;
    public string ArchiveInner => _archiveInner;

    /// <summary>A real folder on disk: the current folder, or the folder holding the open archive.</summary>
    public string RealFolder => _archiveFile != null ? Path.GetDirectoryName(_archiveFile)! : CurrentPath;

    public bool IsActive
    {
        set
        {
            _isActive = value;
            UpdateHeader();
        }
    }

    private bool _sameAsOther;

    /// <summary>Set when the other panel shows the same folder: the path bar says so.</summary>
    public bool SameAsOther
    {
        get => _sameAsOther;
        set
        {
            if (_sameAsOther == value) return;
            _sameAsOther = value;
            UpdateHeader();
        }
    }

    private void UpdateHeader()
    {
        PathBox.Background = InArchive
            ? (_isActive ? ActiveArchiveHeader : ArchiveHeader)
            : (_isActive ? ActiveHeader : InactiveHeader);
        PathBox.Foreground = _sameAsOther
            ? (!_isActive ? SameInactiveText : InArchive ? SameArchiveText : SameActiveText)
            : (!_isActive ? InactiveHeaderText : InArchive ? ActiveArchiveHeaderText : ActiveHeaderText);
        SameFolderNote.Foreground = PathBox.Foreground;

        // Source (the active panel, where F5/F6 copy from) or target, in the bar's own colours
        PathBar.Background = PathBox.Background;  // one colour under the label and the path: no seam between them
        RoleText.Text = _isActive ? "Source" : "Target";
        RolePill.Background = _isActive ? PathBox.Foreground : Brushes.Transparent;
        RolePill.BorderBrush = PathBox.Foreground;
        RoleText.Foreground = _isActive ? PathBox.Background : PathBox.Foreground;
        RolePill.ToolTip = _isActive
            ? "Source: the active panel. Copy (F5) and Move (F6) take the files from here."
            : "Target: Copy (F5) and Move (F6) put the files here. Click the panel or press Tab to make it the source.";
        SameFolderNote.Visibility = _sameAsOther ? Visibility.Visible : Visibility.Collapsed;
        PlaceSameFolderNote();
        PathBox.CaretBrush = PathBox.Foreground;
        PathBox.SelectionBrush = _isActive && !InArchive ? Brushes.White : null;
    }

    private void PathBox_TextChanged(object sender, TextChangedEventArgs e) => PlaceSameFolderNote();
    private void PathBox_SizeChanged(object sender, SizeChangedEventArgs e) => PlaceSameFolderNote();

    /// <summary>Puts the "(Same directory)" note right after the path text (or at the right end when the path is long).</summary>
    private void PlaceSameFolderNote()
    {
        if (!_sameAsOther) return;
        var typeface = new Typeface(PathBox.FontFamily, PathBox.FontStyle, PathBox.FontWeight, PathBox.FontStretch);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double Width(string text, Typeface face) => new FormattedText(text, System.Globalization.CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight, face, PathBox.FontSize, Brushes.Black, dpi).WidthIncludingTrailingWhitespace;
        double textEnd = PathBox.Padding.Left + 4 + Width(PathBox.Text, typeface);
        double note = Width(SameFolderNote.Text, new Typeface(PathBox.FontFamily, FontStyles.Italic, FontWeights.Normal, PathBox.FontStretch));
        double left = Math.Min(textEnd + 8, Math.Max(0, PathBox.ActualWidth - note - 8));
        SameFolderNote.Margin = new Thickness(left, 0, 0, 0);
    }

    /// <summary>Sets the file list's font, size (points) and extra spacing between rows.</summary>
    public void ApplyListFont(string family, double points, double spacing)
    {
        var font = ListFont.Family(family);
        FileGrid.FontFamily = font;
        FileGrid.FontSize = ListFont.Pixels(points);
        FileGrid.RowHeight = ListFont.RowHeight(font, points, spacing);
    }

    /// <summary>Marked items, or the item under the cursor when nothing is marked.</summary>
    public IReadOnlyList<FileItem> GetSelectedOrCurrent()
    {
        var marked = Visible.Where(i => i.IsMarked).ToList();
        if (marked.Count > 0) return marked;
        return CurrentItem is { IsParent: false } c ? [c] : [];
    }

    // ------------------------------------------------------------------ tabs

    public IReadOnlyList<string> TabPaths => _tabs.Select(t => t.Path).ToList();
    public int ActiveTabIndex => _activeTab == null ? 0 : _tabs.IndexOf(_activeTab);

    public async Task InitTabsAsync(IReadOnlyList<string> paths, int activeIndex)
    {
        _tabs.Clear();
        foreach (var p in paths) _tabs.Add(new PanelTab(p));
        if (_tabs.Count == 0) _tabs.Add(new PanelTab(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        SetActiveTab(_tabs[Math.Clamp(activeIndex, 0, _tabs.Count - 1)]);
        UpdateTabStrip();
        await NavigateAsync(_activeTab!.Path, focus: false);
    }

    public void NewTab()
    {
        var tab = new PanelTab(CurrentPath) { SelectedName = CurrentItem?.Name };
        _tabs.Insert(ActiveTabIndex + 1, tab);
        SetActiveTab(tab);
        UpdateTabStrip();
        FocusList();
    }

    public void CloseTab() => CloseTab(_activeTab);

    private void CloseTab(PanelTab? tab)
    {
        if (tab == null || _tabs.Count <= 1) return;
        int idx = _tabs.IndexOf(tab);
        _tabs.Remove(tab);
        UpdateTabStrip();
        if (tab == _activeTab) _ = ActivateTabAsync(_tabs[Math.Min(idx, _tabs.Count - 1)]);
    }

    public void NextTab(int delta)
    {
        if (_tabs.Count <= 1) return;
        int idx = (ActiveTabIndex + delta + _tabs.Count) % _tabs.Count;
        _ = ActivateTabAsync(_tabs[idx]);
    }

    private async Task ActivateTabAsync(PanelTab tab)
    {
        if (_activeTab != null) _activeTab.SelectedName = CurrentItem?.Name;
        SetActiveTab(tab);
        await NavigateAsync(tab.Path, tab.SelectedName, focus: true);
    }

    private void SetActiveTab(PanelTab tab)
    {
        if (_activeTab != null) _activeTab.IsActive = false;
        _activeTab = tab;
        tab.IsActive = true;
    }

    private void UpdateTabStrip() =>
        TabStrip.Visibility = _tabs.Count > 1 ? Visibility.Visible : Visibility.Collapsed;

    private void Tab_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not PanelTab tab) return;
        if (e.ChangedButton == MouseButton.Middle) CloseTab(tab);
        else if (e.ChangedButton == MouseButton.Left && tab != _activeTab) _ = ActivateTabAsync(tab);
        e.Handled = true;
    }

    // ------------------------------------------------------------------ loading

    /// <summary>Opens the Windows folder picker and shows the chosen folder in this panel.</summary>
    public async Task BrowseFolderAsync()
    {
        PanelActivated?.Invoke(this, EventArgs.Empty);
        var folder = RealFolder;
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Open folder in this panel",
            InitialDirectory = await Task.Run(() => Directory.Exists(folder)) ? folder : "",
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
            await NavigateAsync(dialog.FolderName, focus: true);
        else
            FocusList();
    }

    private async void BrowseButton_Click(object sender, RoutedEventArgs e) => await BrowseFolderAsync();

    // Right-click on the drive list (closed: the current drive; open: the drive under the mouse) shows its properties
    private void DriveCombo_PreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (DriveCombo.SelectedItem is DriveEntry drive) ShowDriveProperties(drive);
        e.Handled = true;
    }

    private void DriveItem_PreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is DriveEntry drive)
        {
            DriveCombo.IsDropDownOpen = false;
            ShowDriveProperties(drive);
        }
        e.Handled = true;
    }

    private static void ShowDriveProperties(DriveEntry drive) => Native.ShowProperties(drive.Root);

    public Task NavigateAsync(string path, string? selectName = null, bool? focus = null) =>
        LoadAsync(path, selectName, null, -1, focus);

    /// <summary>Back (-1) or forward (+1) through the last folders browsed in this tab.</summary>
    public async Task GoHistoryAsync(int delta)
    {
        var tab = _activeTab;
        if (tab == null) return;
        // Skip folders that are gone (deleted, drive removed).
        int from = tab.HistoryIndex;
        if (from + delta < 0 || from + delta >= tab.History.Count) return;
        var history = tab.History.ToList();
        int idx = await Task.Run(() =>
        {
            int i = from + delta;
            while (i >= 0 && i < history.Count && !DiskCheck.LocationExists(history[i])) i += delta;
            return i;
        });
        if (tab != _activeTab || tab.HistoryIndex != from || !tab.History.SequenceEqual(history)) return;   // went somewhere else meanwhile
        if (delta < 0)
        {
            tab.History.RemoveRange(idx + 1, from - idx - 1);
            tab.HistoryIndex = idx + 1;
        }
        else
        {
            tab.History.RemoveRange(from + 1, idx - from - 1);
            idx = from + 1;
        }
        if (idx < 0 || idx >= tab.History.Count) return;
        string target = tab.History[idx];
        // Going back up to a parent: put the cursor on the folder we came out of.
        string? select = null;
        var prefix = Path.TrimEndingDirectorySeparator(target) + "\\";
        if (CurrentPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            select = CurrentPath[prefix.Length..].Split('\\')[0];
        if (await LoadAsync(target, select, null, -1, true, recordHistory: false)) tab.HistoryIndex = idx;
    }

    public async Task RefreshAsync(bool? focus = null)
    {
        if (string.IsNullOrEmpty(CurrentPath)) return;
        // Location gone (folder deleted, USB stick pulled): walk up to the nearest existing parent.
        var folder = CurrentPath;
        var path = await DiskCheck.NearestExistingAsync(folder);
        if (_openingPath != folder) return;   // another folder is being opened: don't pull the panel back

        var marked = _items.Where(i => i.IsMarked).Select(i => i.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        await LoadAsync(path, CurrentItem?.Name, marked, FileGrid.SelectedIndex, focus);
    }

    private sealed record Location(List<FileItem> Items, string? Archive, string Inner);

    private async Task<bool> LoadAsync(string path, string? selectName, HashSet<string>? marks, int fallbackIndex, bool? focus,
        bool recordHistory = true)
    {
        int version = ++_loadVersion;
        string full;
        Location location;
        try
        {
            full = Path.GetFullPath(path);
            if (full.Length > 3) full = Path.TrimEndingDirectorySeparator(full);
            _openingPath = full;
            bool showHidden = ShowHidden;
            location = await Task.Run(() => ReadLocation(full, showHidden));
        }
        catch (Exception ex)
        {
            if (version == _loadVersion)
            {
                _openingPath = CurrentPath;
                PathBox.Text = CurrentPath;
                MessageBox.Show(Window.GetWindow(this), ex.Message, "Kreaton Commander",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            return false;
        }
        if (version != _loadVersion) return false; // a newer navigation won

        bool hadFocus = focus ?? (IsKeyboardFocusWithin && !PathBox.IsKeyboardFocusWithin);
        bool moved = !string.Equals(full, CurrentPath, StringComparison.OrdinalIgnoreCase);

        if (marks is { Count: > 0 })
            foreach (var it in location.Items)
                if (marks.Contains(it.Name)) it.IsMarked = true;

        CurrentPath = full;
        _archiveFile = location.Archive;
        _archiveInner = location.Inner;
        if (_activeTab != null)
        {
            _activeTab.Path = full;
            if (recordHistory) _activeTab.Record(full);
        }
        PathBox.Text = full;
        UpdateHeader();
        if (moved) ClearFilterState();   // a filter belongs to one folder; a refresh keeps it
        _items = location.Items;
        _view = new ListCollectionView(_items) { CustomSort = new FileItemComparer(_sortMember, _sortDir) };
        if (_filter.Length > 0) _view.Filter = FilterMatches;
        FileGrid.ItemsSource = _view;
        ApplySortGlyph();
        UpdateDriveCombo();
        UpdateWatcher();
        UpdateStatus();

        FileItem? target = null;
        if (selectName != null)
            target = _items.FirstOrDefault(i => string.Equals(i.Name, selectName, StringComparison.OrdinalIgnoreCase));
        if (target == null && _view.Count > 0)
            target = (FileItem)_view.GetItemAt(Math.Clamp(fallbackIndex, 0, _view.Count - 1));
        if (target != null) SetCursor(target, hadFocus);

        PathChanged?.Invoke(this, EventArgs.Empty);
        if (moved) Navigated?.Invoke(this, full);
        return true;
    }

    private static Location ReadLocation(string path, bool showHidden)
    {
        if (Directory.Exists(path)) return new Location(ReadDirectory(path, showHidden), null, "");
        if (Archive.TrySplit(path, out var archive, out var inner))
            return new Location(Archive.List(archive, inner), archive, inner);
        throw new DirectoryNotFoundException($"Folder not found:\n{path}");
    }

    private static List<FileItem> ReadDirectory(string path, bool showHidden)
    {
        var di = new DirectoryInfo(path);
        var list = new List<FileItem>();
        if (di.Parent != null) list.Add(FileItem.Parent(di.Parent.FullName));

        var opts = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            ReturnSpecialDirectories = false,
            AttributesToSkip = showHidden ? 0 : FileAttributes.Hidden | FileAttributes.System
        };
        using var exposed = CloudFiles.ExposePlaceholders();   // to tell downloaded cloud files from normal ones
        foreach (var fsi in di.EnumerateFileSystemInfos("*", opts))
        {
            bool isDir = (fsi.Attributes & FileAttributes.Directory) != 0;
            list.Add(new FileItem(fsi.Name, fsi.FullName, isDir,
                isDir ? -1 : ((FileInfo)fsi).Length, fsi.LastWriteTime, fsi.Attributes)
                { Cloud = CloudFiles.Of(fsi.FullName, fsi.Attributes) });
        }
        return list;
    }

    private void UpdateWatcher()
    {
        _watcher?.Dispose();
        _watcher = null;
        if (InArchive) return;
        try
        {
            var w = new FileSystemWatcher(CurrentPath)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName |
                               NotifyFilters.LastWrite | NotifyFilters.Size |
                               NotifyFilters.Attributes   // a cloud file downloaded or freed
            };
            FileSystemEventHandler h = (_, _) => ScheduleRefresh();
            w.Created += h;
            w.Deleted += h;
            w.Changed += h;
            w.Renamed += (_, _) => ScheduleRefresh();
            w.Error += (_, _) => ScheduleRefresh(); // e.g. the drive went away
            w.EnableRaisingEvents = true;
            _watcher = w;
        }
        catch { /* some locations (e.g. certain network shares) can't be watched */ }
    }

    // Throttled: at most one refresh per 500 ms while changes keep coming.
    private void ScheduleRefresh() =>
        Dispatcher.BeginInvoke(() => { if (!_refreshTimer.IsEnabled) _refreshTimer.Start(); });

    // ------------------------------------------------------------------ drives

    private int _drivesVersion;

    /// <summary>Reads the drives in the background: a sleeping disk or an empty card reader can take seconds to answer.</summary>
    private async Task LoadDrivesAsync()
    {
        int version = ++_drivesVersion;
        var drives = await Task.Run(ReadDrives);
        // Unchanged: keep the list (replacing it while the dropdown opens leaves the dropdown too narrow)
        if (version != _drivesVersion || DriveCombo.ItemsSource is List<DriveEntry> current && current.SequenceEqual(drives)) return;

        // In the open list the arrow keys may have moved the selection: keep it there
        var root = DriveCombo is { IsDropDownOpen: true, SelectedItem: DriveEntry selected } ? selected.Root : Path.GetPathRoot(RealFolder);
        _suppressDriveChange = true;
        DriveCombo.ItemsSource = drives;
        DriveCombo.SelectedItem = EntryOf(root);
        _suppressDriveChange = false;
    }

    private DriveEntry? EntryOf(string? root) => (DriveCombo.ItemsSource as List<DriveEntry>)?
        .FirstOrDefault(d => string.Equals(d.Root, root, StringComparison.OrdinalIgnoreCase));

    private static List<DriveEntry> ReadDrives()
    {
        var drives = new List<DriveEntry>();
        foreach (var d in DriveInfo.GetDrives())
        {
            if (d.DriveType == DriveType.Network)
            {
                // Show the share, and don't touch the drive itself (an unreachable server would make us wait)
                var (remote, connected) = Network.GetConnection(d.Name);
                var text = remote ?? "Network";
                if (!connected && remote != null) text += " – disconnected";
                drives.Add(new DriveEntry(d.Name, $"{d.Name.TrimEnd('\\')}  [{text}]", !connected && remote != null));
                continue;
            }
            string label = "";
            try { if (d.IsReady) label = d.VolumeLabel; } catch { }
            if (string.IsNullOrEmpty(label)) label = d.DriveType.ToString();
            drives.Add(new DriveEntry(d.Name, $"{d.Name.TrimEnd('\\')}  [{label}]"));
        }
        // Remembered network drives that are unreachable now aren't in DriveInfo's list: add them in order
        var known = new HashSet<string>(drives.Select(d => d.Root), StringComparer.OrdinalIgnoreCase);
        foreach (var (root, remote) in Network.DisconnectedDrives(known))
            drives.Add(new DriveEntry(root, $"{root.TrimEnd('\\')}  [{remote} – disconnected]", true));
        drives.Sort((a, b) => string.Compare(a.Root, b.Root, StringComparison.OrdinalIgnoreCase));
        return drives;
    }

    /// <summary>Re-reads the drive list (USB stick plugged in / removed) and leaves a drive that disappeared.</summary>
    public async Task ReloadDrivesAsync()
    {
        await LoadDrivesAsync();
        UpdateDriveCombo();
        var root = Path.GetPathRoot(RealFolder);
        if (!string.IsNullOrEmpty(root) && !await Task.Run(() => Directory.Exists(root)) &&
            string.Equals(root, Path.GetPathRoot(RealFolder), StringComparison.OrdinalIgnoreCase))
            await NavigateAsync(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), focus: false);
    }

    private void UpdateDriveCombo()
    {
        var root = Path.GetPathRoot(RealFolder) ?? "";
        _suppressDriveChange = true;
        DriveCombo.SelectedItem = EntryOf(root);
        _suppressDriveChange = false;
        _ = ShowFreeSpaceAsync(root);
    }

    private string _freeSpaceRoot = "";

    private async Task ShowFreeSpaceAsync(string root)
    {
        if (root != _freeSpaceRoot) FreeSpaceText.Text = "";   // not the other drive's numbers while this one is asked
        _freeSpaceRoot = root;
        var text = await Task.Run(() =>
        {
            try
            {
                var drive = new DriveInfo(root);
                return $"{Fmt.Human(drive.AvailableFreeSpace)} free of {Fmt.Human(drive.TotalSize)}";
            }
            catch { return ""; }
        });
        if (root == _freeSpaceRoot) FreeSpaceText.Text = text;
    }

    private DriveEntry? _driveBeforeList;

    public void OpenDriveList()
    {
        DriveCombo.Focus();
        DriveCombo.IsDropDownOpen = true;
    }

    /// <summary>Esc in the open drive list keeps the drive (the arrow keys already moved the selection).</summary>
    private void DriveCombo_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || !DriveCombo.IsDropDownOpen) return;
        _suppressDriveChange = true;
        try { DriveCombo.SelectedItem = _driveBeforeList; }
        finally { _suppressDriveChange = false; }
        DriveCombo.IsDropDownOpen = false;
        e.Handled = true;
    }

    private async void DriveCombo_DropDownOpened(object? sender, EventArgs e)
    {
        UpdateDriveCombo();
        _driveBeforeList = DriveCombo.SelectedItem as DriveEntry;
        WidenDropDown();
        await LoadDrivesAsync();
        if (!DriveCombo.IsDropDownOpen) return;
        _driveBeforeList = EntryOf(_driveBeforeList?.Root);
        WidenDropDown();
    }

    /// <summary>Makes the open drive list as wide as its longest entry (network shares are long).</summary>
    private void WidenDropDown()
    {
        if (DriveCombo.Template.FindName("PART_Popup", DriveCombo) is not System.Windows.Controls.Primitives.Popup { Child: FrameworkElement child }
            || DriveCombo.ItemsSource is not List<DriveEntry> drives) return;
        var typeface = new Typeface(DriveCombo.FontFamily, DriveCombo.FontStyle, DriveCombo.FontWeight, DriveCombo.FontStretch);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double widest = drives.Count == 0 ? 0 : drives.Max(d => new FormattedText(d.Display,
            System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, DriveCombo.FontSize,
            Brushes.Black, dpi).WidthIncludingTrailingWhitespace);
        child.MinWidth = Math.Max(DriveCombo.ActualWidth, widest + 30);
    }

    private void DriveCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressDriveChange || DriveCombo.SelectedItem is not DriveEntry d) return;
        if (!DriveCombo.IsDropDownOpen) _ = GoToDriveAsync(d);
    }

    /// <summary>Opens a drive; a disconnected network drive is reconnected first (Windows may ask for a password).</summary>
    private async Task GoToDriveAsync(DriveEntry d)
    {
        if (d.Disconnected)
        {
            var owner = new System.Windows.Interop.WindowInteropHelper(Window.GetWindow(this)).Handle;
            Mouse.OverrideCursor = Cursors.Wait;
            int error;
            try { error = Network.Reconnect(owner, d.Root); }
            finally { Mouse.OverrideCursor = null; }
            if (error != 0)
            {
                if (error != 1223)   // 1223: the user cancelled the password prompt
                    MessageBox.Show(Window.GetWindow(this),
                        $"Couldn't reconnect {d.Display}:\n{new System.ComponentModel.Win32Exception(error).Message}",
                        "Network drive", MessageBoxButton.OK, MessageBoxImage.Warning);
                UpdateDriveCombo();
                FocusList();
                return;
            }
            await LoadDrivesAsync();
        }
        await NavigateAsync(d.Root, focus: true);
    }

    private void DriveCombo_DropDownClosed(object? sender, EventArgs e)
    {
        if (DriveCombo.SelectedItem is DriveEntry d &&
            !string.Equals(Path.GetPathRoot(RealFolder), d.Root, StringComparison.OrdinalIgnoreCase))
            _ = GoToDriveAsync(d);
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

    public void OpenCurrent(bool shellOpen = false)
    {
        var it = CurrentItem;
        if (it == null) return;
        if (it.IsParent) { GoUp(); return; }
        if (it.IsDirectory) { _ = NavigateAsync(it.FullPath, focus: true); return; }

        if (it.IsArchiveEntry)
        {
            _ = OpenArchiveEntryAsync(it, shellOpen);
            return;
        }
        if (!shellOpen && Archive.IsArchive(it.FullPath)) _ = NavigateAsync(it.FullPath, focus: true);
        else ShellOpen(it.FullPath);
    }

    private async Task OpenArchiveEntryAsync(FileItem entry, bool shellOpen)
    {
        var temp = await ExtractForUseAsync([entry]);
        if (temp.Count == 0) return;
        if (!shellOpen && Archive.IsArchive(temp[0])) await NavigateAsync(temp[0], focus: true);
        else ShellOpen(temp[0]);
    }

    public void GoUp()
    {
        var parent = Path.GetDirectoryName(CurrentPath);
        if (parent == null) return;
        _ = NavigateAsync(parent, Path.GetFileName(CurrentPath), true);
    }

    /// <summary>From this size on, unpacking gets a progress window instead of a wait cursor.</summary>
    private const long LargeExtract = 32 << 20;

    /// <summary>Runs work in the background with a progress window; set by the main window.</summary>
    internal OperationRunner? Operations { get; set; }

    /// <summary>
    /// Real files as they are; archive items unpacked to a temp folder. Large ones are unpacked in the background with a
    /// progress window. Shows errors; returns nothing after an error or Cancel.
    /// </summary>
    public async Task<List<string>> ExtractForUseAsync(IReadOnlyList<FileItem> items)
    {
        if (Operations == null || !IsLargeExtract(items)) return ExtractForUse(items);
        List<string> paths = [];
        await Operations.RunAsync("Unpacking", (dlg, progress) => paths = Archive.ExtractToTemp(items, progress, dlg.Token));
        if (_isActive) FocusList();   // the window was locked meanwhile
        return paths;
    }

    private static bool IsLargeExtract(IReadOnlyList<FileItem> items)
    {
        if (items.Count == 0 || items[0].ArchiveFile is not { } archive) return false;
        try { return Archive.MeasureEntries(archive, items.Select(i => i.EntryName!).ToList()) >= LargeExtract; }
        catch (Exception) { return false; }   // extracting it shows the error
    }

    /// <summary>
    /// The same, but it blocks the window until everything is unpacked: for dragging, where Windows needs the files while
    /// the mouse button is down.
    /// </summary>
    private List<string> ExtractForUse(IReadOnlyList<FileItem> items)
    {
        if (items.Count == 0) return [];
        if (!items[0].IsArchiveEntry) return items.Select(i => i.FullPath).ToList();
        try
        {
            Mouse.OverrideCursor = Cursors.Wait;
            return Archive.ExtractToTemp(items);
        }
        catch (Exception ex)
        {
            MessageBox.Show(Window.GetWindow(this), ex.Message, "Archive", MessageBoxButton.OK, MessageBoxImage.Warning);
            return [];
        }
        finally { Mouse.OverrideCursor = null; }
    }

    private void ShellOpen(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = RealFolder });
        }
        catch (Exception ex)
        {
            MessageBox.Show(Window.GetWindow(this), ex.Message, "Open", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>Ctrl+L / Alt+D: edit the path, selected so typing replaces it.</summary>
    public void FocusPath()
    {
        PathBox.Focus();
        PathBox.SelectAll();
    }

    /// <summary>Opens a folder. For a file (when <paramref name="showFile"/>): opens its folder with the cursor on it.</summary>
    private async Task OpenPathAsync(string path, bool showFile)
    {
        if (showFile && await Task.Run(() => File.Exists(path)))
            await NavigateAsync(Path.GetDirectoryName(path)!, Path.GetFileName(path), true);
        else
            await NavigateAsync(path, focus: true);
    }

    private void PathBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            var text = Environment.ExpandEnvironmentVariables(PathBox.Text.Trim().Trim('"'));
            _ = OpenPathAsync(text, showFile: !Archive.IsArchive(text));
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            PathBox.Text = CurrentPath;
            FocusList();
            e.Handled = true;
        }
    }

    // ------------------------------------------------------------------ filter (Ctrl+F)

    /// <summary>The rows shown now: all of them, or the ones the filter lets through.</summary>
    private IEnumerable<FileItem> Visible => _view?.Cast<FileItem>() ?? _items;

    public bool IsFiltered => _filter.Length > 0;

    /// <summary>Shows the filter bar and puts the cursor in it.</summary>
    public void ShowFilter()
    {
        PanelActivated?.Invoke(this, EventArgs.Empty);
        FilterBar.Visibility = Visibility.Visible;
        FilterBox.Focus();
        FilterBox.SelectAll();
    }

    private bool FilterMatches(object o)
    {
        if (o is not FileItem item || item.IsParent) return true;   // ".." always stays, to get out
        return _filterPatterns != null
            ? Wildcard.IsMatch(item.Name, _filterPatterns)
            : item.Name.Contains(_filter, StringComparison.OrdinalIgnoreCase);
    }

    private void FilterBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _filter = FilterBox.Text.Trim();
        _filterPatterns = _filter.IndexOfAny(['*', '?']) >= 0 ? Wildcard.ParsePatterns(_filter, wrapBareWords: false) : null;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        if (_view == null) return;
        var current = CurrentItem;
        _view.Filter = _filter.Length > 0 ? FilterMatches : null;

        int shown = Visible.Count(i => !i.IsParent), total = _items.Count(i => !i.IsParent);
        FilterCount.Text = _filter.Length > 0 ? $"{shown} of {total}" : "";
        FilterBox.Foreground = _filter.Length > 0 && shown == 0 ? Brushes.Firebrick : Brushes.Black;

        // Keep the cursor where it was if that row is still shown, otherwise go to the first match
        var target = current != null && !current.IsParent && _view.Contains(current) && FilterMatches(current)
            ? current
            : Visible.FirstOrDefault(i => !i.IsParent) ?? Visible.FirstOrDefault();
        if (target != null) SetCursor(target, false);
        UpdateStatus();
    }

    private void FilterBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                CloseFilter();
                e.Handled = true;
                break;
            case Key.Enter:
            case Key.Down:
            case Key.Tab when Keyboard.Modifiers == ModifierKeys.None:
                FocusList();   // the filter stays; the list now works on the rows shown
                e.Handled = true;
                break;
        }
    }

    private void FilterClose_Click(object sender, RoutedEventArgs e) => CloseFilter();

    /// <summary>Removes the filter and shows every row again, keeping the cursor on the same item.</summary>
    public void CloseFilter()
    {
        var current = CurrentItem;
        ClearFilterState();
        if (_view != null) _view.Filter = null;
        if (current != null) SetCursor(current, false);
        UpdateStatus();
        FocusList();
    }

    private void ClearFilterState()
    {
        _filter = "";
        _filterPatterns = null;
        FilterBar.Visibility = Visibility.Collapsed;
        FilterCount.Text = "";
        // Clearing the text would raise TextChanged and filter again; detach while clearing
        FilterBox.TextChanged -= FilterBox_TextChanged;
        FilterBox.Text = "";
        FilterBox.TextChanged += FilterBox_TextChanged;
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
        foreach (var i in Visible.Where(i => !i.IsParent)) i.IsMarked = mark;
        UpdateStatus();
    }

    public void InvertMarks()
    {
        foreach (var i in Visible.Where(i => !i.IsParent && !i.IsDirectory)) i.IsMarked = !i.IsMarked;
        UpdateStatus();
    }

    public void MarkByPattern(bool mark)
    {
        var text = InputDialog.Ask(Window.GetWindow(this)!, mark ? "Mark files" : "Unmark files",
            mark ? "Mark files matching (e.g. *.txt;*.log):" : "Unmark files matching:", "*.*");
        if (text == null) return;
        var patterns = Wildcard.ParsePatterns(text, wrapBareWords: false);
        foreach (var i in Visible.Where(i => !i.IsParent && !i.IsDirectory))
            if (Wildcard.IsMatch(i.Name, patterns)) i.IsMarked = mark;
        UpdateStatus();
        FocusList();
    }

    private async void CalculateFolderSize(FileItem item)
    {
        if (!item.IsDirectory || item.IsParent) return;
        StatusText.Text = $"Calculating size of {item.Name}...";
        if (item.IsArchiveEntry)
        {
            item.Size = Archive.MeasureEntries(item.ArchiveFile!, [item.EntryName!]);
        }
        else
        {
            var path = item.FullPath;
            item.Size = await Task.Run(() => FileOperations.MeasureDirectory(path));
        }
        UpdateStatus();
    }

    public void UpdateStatus()
    {
        long totalBytes = 0, markedBytes = 0;
        int files = 0, dirs = 0, mFiles = 0, mDirs = 0;
        foreach (var i in Visible)
        {
            if (i.IsParent) continue;
            if (i.IsDirectory) { dirs++; if (i.IsMarked) mDirs++; }
            else { files++; totalBytes += i.Size; if (i.IsMarked) mFiles++; }
            if (i.IsMarked && i.Size > 0) markedBytes += i.Size;
        }
        StatusText.Text = $"{Fmt.Human(markedBytes)} / {Fmt.Human(totalBytes)} in {mFiles} / {files} files, {mDirs} / {dirs} folders"
                          + (_filter.Length > 0 ? "   (filtered)" : "")
                          + (InArchive ? "   (archive, read-only)" : "");
    }

    // ------------------------------------------------------------------ sorting

    private void FileGrid_Sorting(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;
        var member = e.Column.SortMemberPath;
        // A click on the sorted column turns it around; a new column starts newest first for Date, A-Z for the rest
        _sortDir = _sortMember == member
            ? (_sortDir == ListSortDirection.Ascending ? ListSortDirection.Descending : ListSortDirection.Ascending)
            : (member == "Modified" ? ListSortDirection.Descending : ListSortDirection.Ascending);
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

    // ------------------------------------------------------------------ keyboard

    private void FileGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        bool handled = true;
        switch (e.Key)
        {
            case Key.Enter when mods == ModifierKeys.None: OpenCurrent(); break;
            case Key.Enter when mods == ModifierKeys.Shift: OpenCurrent(shellOpen: true); break;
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
            case Key.A when mods == (ModifierKeys.Control | ModifierKeys.Shift): MarkAll(false); break;
            case Key.Add: MarkByPattern(true); break;
            case Key.Subtract: MarkByPattern(false); break;
            case Key.Multiply: InvertMarks(); break;
            case Key.Escape when _filter.Length > 0 || FilterBar.IsVisible: CloseFilter(); break;
            default: handled = false; break;
        }
        e.Handled = handled;
    }

    // Type-ahead: jump to the next item starting with the typed letters, from the cursor down and
    // round to the top. Typing the same letter again ("d", "d", "d") steps through all items with that
    // letter; typing more letters quickly ("doc") narrows the search and keeps the cursor if it still fits.
    private void FileGrid_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0]) || e.Text == " " || _view == null) return;
        var now = DateTime.Now;
        if ((now - _quickSearchTime).TotalMilliseconds > 1000) _quickSearch = "";
        _quickSearchTime = now;
        _quickSearch += e.Text;

        // One letter, or the same letter repeated: step to the next item with that letter
        bool step = _quickSearch.All(c => char.ToUpperInvariant(c) == char.ToUpperInvariant(_quickSearch[0]));
        var prefix = step ? _quickSearch[..1] : _quickSearch;

        var items = _view.Cast<FileItem>().ToList();
        int current = CurrentItem is { } cur ? items.IndexOf(cur) : -1;
        int start = step ? current + 1 : Math.Max(current, 0);
        for (int n = 0; n < items.Count; n++)
        {
            var item = items[(start + n) % items.Count];
            if (!item.IsParent && item.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                SetCursor(item, true);
                break;
            }
        }
        e.Handled = true;
    }

    // ------------------------------------------------------------------ mouse

    private static FileItem? ItemFromSource(object? source)
    {
        var d = source as DependencyObject;
        while (d != null && d is not DataGridRow)
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        return (d as DataGridRow)?.Item as FileItem;
    }

    private void FileGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var item = ItemFromSource(e.OriginalSource);
        if (Keyboard.Modifiers == ModifierKeys.Control && item != null)
        {
            ToggleMark(item);
            SetCursor(item, true);
            e.Handled = true;
            return;
        }
        // A click below the rows doesn't focus the grid by itself: make this the active panel,
        // keeping its cursor where it was. Not on the scroll bar, so dragging the thumb still works.
        if (item == null && !IsKeyboardFocusWithin && !IsInScrollBar(e.OriginalSource))
            FocusList();
        _dragItem = item is { IsParent: false } ? item : null;
        _dragStart = e.GetPosition(FileGrid);
    }

    private static bool IsInScrollBar(object? source)
    {
        for (var d = source as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is System.Windows.Controls.Primitives.ScrollBar) return true;
        return false;
    }

    private void FileGrid_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) => _dragItem = null;

    private void FileGrid_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragItem == null || e.LeftButton != MouseButtonState.Pressed) return;
        var pos = e.GetPosition(FileGrid);
        if (Math.Abs(pos.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;
        var start = _dragItem;
        _dragItem = null;
        StartDrag(start);
    }

    private void StartDrag(FileItem start)
    {
        var items = start.IsMarked ? GetSelectedOrCurrent() : [start];
        var paths = ExtractForUse(items);
        if (paths.Count == 0) return;
        var data = new DataObject(DataFormats.FileDrop, paths.ToArray());
        var allowed = InArchive ? DragDropEffects.Copy : DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link;
        _dragSource = this;
        try { DragDrop.DoDragDrop(FileGrid, data, allowed); }
        finally { _dragSource = null; }
    }

    private void FileGrid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        _rightClickItem = ItemFromSource(e.OriginalSource);
        if (_rightClickItem != null) SetCursor(_rightClickItem, true);
        else FileGrid.Focus();
    }

    private void FileGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && ItemFromSource(e.OriginalSource) != null) OpenCurrent();
    }

    // ------------------------------------------------------------------ context menu

    private void FileGrid_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        bool fromKeyboard = e.CursorLeft < 0 && e.CursorTop < 0;
        var item = fromKeyboard ? CurrentItem : _rightClickItem;
        _rightClickItem = null;

        if (InArchive) return; // own menu (extract/view) - the shell knows nothing about zip entries here
        e.Handled = true;
        ShowShellMenu(item, fromKeyboard);
    }

    public void ShowShellMenu(FileItem? item, bool atCursorRow)
    {
        if (InArchive) return;
        var window = Window.GetWindow(this);
        if (window == null) return;
        var hwnd = new WindowInteropHelper(window).Handle;

        Point screen;
        if (atCursorRow && item != null &&
            FileGrid.ItemContainerGenerator.ContainerFromItem(item) is DataGridRow row)
            screen = row.PointToScreen(new Point(40, row.ActualHeight));
        else
        {
            GetCursorPos(out var p);
            screen = new Point(p.X, p.Y);
        }

        try
        {
            if (item == null || item.IsParent)
            {
                ShellContextMenu.ShowForFolderBackground(hwnd, CurrentPath, (int)screen.X, (int)screen.Y);
                return;
            }
            var items = item.IsMarked ? GetSelectedOrCurrent() : [item];
            var verb = ShellContextMenu.ShowForItems(hwnd, items.Select(i => i.FullPath).ToList(), (int)screen.X, (int)screen.Y);
            if (verb == "rename") CommandRequested?.Invoke(this, CommandId.Rename);
        }
        catch (Exception ex)
        {
            MessageBox.Show(window, ex.Message, "Context menu", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void MenuOpen_Click(object sender, RoutedEventArgs e) => OpenCurrent();

    private void Menu_Click(object sender, RoutedEventArgs e) =>
        CommandRequested?.Invoke(this, (CommandId)((MenuItem)sender).Tag);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT point);

    // ------------------------------------------------------------------ drop target

    /// <summary>
    /// Between panels: copy (Shift = move). From outside the app: open the dropped folder
    /// (or the folder of a dropped file); hold Ctrl to copy or Shift to move it here instead.
    /// A web address from a browser becomes an Internet shortcut (.url) in this folder, or in the folder row it's dropped on.
    /// </summary>
    private DragDropEffects DropEffect(DragEventArgs e, out string? targetFolder)
    {
        targetFolder = null;
        if (WebLink.IsPresent(e.Data))
        {
            if (InArchive) return DragDropEffects.None;
            targetFolder = ItemFromSource(e.OriginalSource) is { IsDirectory: true } folder ? folder.FullPath : CurrentPath;
            return (e.AllowedEffects & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : e.AllowedEffects & DragDropEffects.Link;
        }
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return DragDropEffects.None;
        bool shift = e.KeyStates.HasFlag(DragDropKeyStates.ShiftKey);
        bool ctrl = e.KeyStates.HasFlag(DragDropKeyStates.ControlKey);
        bool fromApp = _dragSource != null;

        if (!fromApp && !shift && !ctrl)
            return e.AllowedEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link : DragDropEffects.Copy;
        if (InArchive) return DragDropEffects.None;

        var row = ItemFromSource(e.OriginalSource);
        targetFolder = row is { IsDirectory: true } ? row.FullPath : CurrentPath;
        if (fromApp && _dragSource == this && row is not { IsDirectory: true }) return DragDropEffects.None;

        var wanted = shift ? DragDropEffects.Move : DragDropEffects.Copy;
        return (e.AllowedEffects & wanted) != 0 ? wanted : e.AllowedEffects & DragDropEffects.Copy;
    }

    private void Panel_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = DropEffect(e, out _);
        e.Handled = true;
    }

    private void Panel_Drop(object sender, DragEventArgs e)
    {
        var effect = DropEffect(e, out var target);
        e.Handled = true;
        // We perform moves ourselves; never report Move back, or Explorer (as the source) could delete the
        // originals before our copy has run.
        e.Effects = effect == DragDropEffects.Move ? DragDropEffects.Copy : effect;
        if (effect != DragDropEffects.None && target != null && WebLink.TryGet(e.Data, out var url, out var title) && !e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            SaveWebLink(target, url, title);
            return;
        }
        if (effect == DragDropEffects.None || e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files)
            return;

        if (target == null)
        {
            // Dropped from outside: go there.
            var first = files[0];
            Window.GetWindow(this)?.Activate();
            _ = OpenPathAsync(first, showFile: true);
            return;
        }
        var move = effect == DragDropEffects.Move;
        // Let the drag source's DoDragDrop return before the (modal-ish) copy starts.
        Dispatcher.BeginInvoke(() => FilesDropped?.Invoke(this, new FilesDroppedEventArgs(files, target, move)));
    }

    /// <summary>Saves the dropped web address as "Page title.url" and puts the cursor on it.</summary>
    private void SaveWebLink(string folder, string url, string? title)
    {
        Window.GetWindow(this)?.Activate();
        try
        {
            var path = WebLink.Save(folder, url, title);
            _ = string.Equals(folder, CurrentPath, StringComparison.OrdinalIgnoreCase)
                ? NavigateAsync(folder, Path.GetFileName(path), focus: true)
                : RefreshAsync(focus: true);
        }
        catch (Exception ex)
        {
            MessageBox.Show(Window.GetWindow(this), $"Could not save the link in {folder}.\n\n{ex.Message}", "Kreaton Commander",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
