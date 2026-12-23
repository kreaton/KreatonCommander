using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using KreatonCommander.Controls;
using KreatonCommander.Dialogs;
using KreatonCommander.Models;
using KreatonCommander.Search;
using KreatonCommander.Services;
using KreatonCommander.Viewer;
using KreatonCommander.Help;
using Velopack;
using Velopack.Sources;

namespace KreatonCommander;

public partial class MainWindow : Window
{
    private const int WM_DEVICECHANGE = 0x0219;
    private const int DBT_DEVICEARRIVAL = 0x8000;
    private const int DBT_DEVICEREMOVECOMPLETE = 0x8004;

    private readonly AppSettings _settings;
    private readonly DispatcherTimer _driveTimer;
    private FilePanel _active;
    private SearchWindow? _search;
    private readonly List<MenuCommand> _commands;
    private readonly string[] _buttons;

    // Pre-release builds (0.0.1-beta) follow GitHub pre-releases; stable builds only stable releases.
    private readonly UpdateManager _updateManager =
        new(new GithubSource(BuildInfo.RepoUrl, accessToken: null, prerelease: BuildInfo.IsPreRelease));

    public MainWindow()
    {
        InitializeComponent();
        _settings = AppSettings.Load();
        _active = LeftPanel;

        // Most used folders start each run afresh; only the pinned ones are kept
        Hotlist.ClearUnpinned(_settings);

        _commands = MenuCommand.FromMenu(MainMenu);
        _buttons = new string[8];
        for (int i = 0; i < _buttons.Length; i++)
            _buttons[i] = _settings.Buttons is { } saved && i < saved.Length && _commands.Any(c => c.Tag == saved[i])
                ? saved[i] : AppSettings.DefaultButtons[i];
        UpdateButtons();

        Width = _settings.Width;
        Height = _settings.Height;
        if (_settings.Left is double l && _settings.Top is double t &&
            l >= SystemParameters.VirtualScreenLeft && t >= SystemParameters.VirtualScreenTop &&
            l < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100 &&
            t < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = l;
            Top = t;
        }
        if (_settings.Maximized) WindowState = WindowState.Maximized;

        // Drive arrival/removal messages come in bursts; reload the drive lists once they settle.
        _driveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _driveTimer.Tick += async (_, _) =>
        {
            _driveTimer.Stop();
            await LeftPanel.ReloadDrivesAsync();
            await RightPanel.ReloadDrivesAsync();
        };

        Title = "Kreaton Commander v" + BuildInfo.Version;
        TitleIcon.Source = IconFrame(20);
        SourceInitialized += (_, _) => TitleIcon.Source = IconFrame(20 * VisualTreeHelper.GetDpi(this).DpiScaleX);
        VersionStatus.Text = "v" + BuildInfo.Version;
        VersionStatus.ToolTip = BuildInfo.Display;
        BackgroundUpdate.UpdateReady += v => Dispatcher.BeginInvoke(() => ShowUpdateReady(v));
        ShowHiddenMenu.IsChecked = _settings.ShowHidden;
        foreach (var p in new[] { LeftPanel, RightPanel })
        {
            p.ShowHidden = _settings.ShowHidden;
            p.ApplyListFont(_settings.ListFontFamily, _settings.ListFontSize, _settings.ListLineSpacing);
            p.PanelActivated += (s, _) => SetActive((FilePanel)s!);
            p.PathChanged += (s, _) =>
            {
                if (s == _active) UpdateCmdPath();
                UpdateSameFolder();
            };
            p.Navigated += (_, path) => _settings.RecordVisit(path);
            p.CommandRequested += (s, cmd) => { SetActive((FilePanel)s!); Execute(cmd); };
            p.FilesDropped += OnFilesDropped;
        }

        Application.Current.SessionEnding += OnSessionEnding;
        UpdateShellNote();
        LoadCommandHistory();
        Loaded += async (_, _) =>
        {
            StartEverythingWatch();
            await LeftPanel.InitTabsAsync(StartTabs(_settings.LeftTabs, _settings.LeftPath), _settings.LeftActiveTab);
            await RightPanel.InitTabsAsync(StartTabs(_settings.RightTabs, _settings.RightPath), _settings.RightActiveTab);
            SetActive(LeftPanel);
            LeftPanel.FocusList();
            if (BackgroundUpdate.ReadyVersion is string ready) ShowUpdateReady(ready);
        };
    }

    private static List<string> StartTabs(List<string>? tabs, string? legacyPath)
    {
        var list = (tabs ?? (legacyPath != null ? [legacyPath] : []))
            .Where(p => !string.IsNullOrEmpty(p) && (Directory.Exists(p) || Archive.TrySplit(p, out _, out _)))
            .ToList();
        if (list.Count == 0) list.Add(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        return list;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
        GlobalHotkey.Apply(hwnd, _settings.Hotkey);
        GlobalHotkey.ListenForActivation(() => Dispatcher.BeginInvoke(() => GlobalHotkey.BringToFront(hwnd)));
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // Owner-drawn shell submenus ("Send to", "Open with") need their messages forwarded.
        if (ShellContextMenu.HandleWindowMessage(msg, wParam, lParam, out var result))
        {
            handled = true;
            return result;
        }
        if (GlobalHotkey.IsOurs(msg, wParam))
        {
            GlobalHotkey.BringToFront(hwnd);
            handled = true;
            return IntPtr.Zero;
        }
        if (msg == WM_DEVICECHANGE && (wParam == DBT_DEVICEARRIVAL || wParam == DBT_DEVICEREMOVECOMPLETE))
        {
            _driveTimer.Stop();
            _driveTimer.Start();
        }
        return IntPtr.Zero;
    }

    private FilePanel Other => _active == LeftPanel ? RightPanel : LeftPanel;

    private void SetActive(FilePanel panel)
    {
        _active = panel;
        LeftPanel.IsActive = panel == LeftPanel;
        RightPanel.IsActive = panel == RightPanel;
        UpdateCmdPath();
    }

    private void UpdateCmdPath()
    {
        CmdPathText.Text = _active.RealFolder + ">";
        UpdateFolderWidget();
    }

    // ------------------------------------------------------------------ title bar

    /// <summary>The folder widget in the title bar: the active panel's folder name, the full path as tooltip.</summary>
    private void UpdateFolderWidget()
    {
        var path = _active.CurrentPath;
        var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar));
        FolderWidgetText.Text = string.IsNullOrEmpty(name) ? path : name;
        FolderWidget.ToolTip = $"{path}\nClick for the most used folders (Ctrl+D)";
    }

    /// <summary>The frame of the app icon closest to the given size in pixels.</summary>
    private static System.Windows.Media.ImageSource? IconFrame(double pixels)
    {
        try
        {
            var decoder = new System.Windows.Media.Imaging.IconBitmapDecoder(
                new Uri("pack://application:,,,/Assets/KreatonCommander.ico"),
                System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            return decoder.Frames.Where(f => f.PixelWidth >= pixels).OrderBy(f => f.PixelWidth).FirstOrDefault()
                   ?? decoder.Frames.OrderByDescending(f => f.PixelWidth).First();
        }
        catch { return null; }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void MaxRestore_Click(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }

    private void CloseWindow_Click(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        bool max = WindowState == WindowState.Maximized;
        MaxButton.Content = max ? "\uE923" : "\uE922";
        MaxButton.ToolTip = max ? "Restore" : "Maximize";
        UpdateMaximizedMargin();
        // The window has its maximized size only once the state change is through: measure again then
        if (max) Dispatcher.BeginInvoke(UpdateMaximizedMargin, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Space kept free at the left screen edge when maximized, so the content does not sit flush against it.
    /// The title bar still reaches all the way to the edge.
    /// </summary>
    private const double MaximizedLeftGutter = 1;

    /// <summary>
    /// A maximized window reaches past the screen edges by its invisible resize border:
    /// keep the content inside the screen, plus a small gutter on the left.
    /// </summary>
    private void UpdateMaximizedMargin()
    {
        if (WindowState != WindowState.Maximized)
        {
            Root.Margin = new Thickness(0);
            TitleBar.Margin = new Thickness(0);
            return;
        }
        // The overhang is the sizing frame plus the padded border, in physical pixels at this window's DPI.
        // SystemParameters.WindowResizeBorderThickness leaves out the padded border, so it is too small;
        // the window rect is no help either while the window is still on its way to being maximized.
        var dpi = VisualTreeHelper.GetDpi(this);
        var dpiValue = (uint)Math.Round(96 * dpi.DpiScaleX);
        int padded = GetSystemMetricsForDpi(SM_CXPADDEDBORDER, dpiValue);
        double x = (GetSystemMetricsForDpi(SM_CXFRAME, dpiValue) + padded) / dpi.DpiScaleX;
        double y = (GetSystemMetricsForDpi(SM_CYFRAME, dpiValue) + padded) / dpi.DpiScaleY;
        var sys = SystemParameters.WindowResizeBorderThickness;
        var over = new Thickness(Math.Max(x, sys.Left), Math.Max(y, sys.Top), Math.Max(x, sys.Right), Math.Max(y, sys.Bottom));
        Root.Margin = new Thickness(over.Left + MaximizedLeftGutter, over.Top, over.Right, over.Bottom);
        TitleBar.Margin = new Thickness(-MaximizedLeftGutter, 0, 0, 0);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        if (WindowState == WindowState.Maximized)
            Dispatcher.BeginInvoke(UpdateMaximizedMargin, DispatcherPriority.Loaded);
    }

    private const int SM_CXFRAME = 32, SM_CYFRAME = 33, SM_CXPADDEDBORDER = 92;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int index, uint dpi);

    private static string AsFolderTarget(string path) =>
        path.EndsWith(Path.DirectorySeparatorChar) ? path : path + Path.DirectorySeparatorChar;

    // ------------------------------------------------------------------ keyboard

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
        bool inText = Keyboard.FocusedElement is TextBox;
        const ModifierKeys none = ModifierKeys.None;
        const ModifierKeys ctrlShift = ModifierKeys.Control | ModifierKeys.Shift;

        string? cmd = (key, mods) switch
        {
            (Key.F1, none) => "Help",
            (Key.F12, none) => "CommandList",
            (Key.F3, none) => "View",
            (Key.F4, none) => "Edit",
            (Key.F5, none) => "Copy",
            (Key.F6, none) => "Move",
            (Key.F2, none) when !inText => "Rename",
            (Key.F6, ModifierKeys.Shift) when !inText => "Rename",
            (Key.M, ModifierKeys.Control) when !inText => "MultiRename",
            (Key.F7, none) => "NewFolder",
            (Key.F7, ModifierKeys.Alt) => "Search",
            (Key.F5, ModifierKeys.Alt) => "Pack",
            (Key.Delete, none) when !inText => "Delete",
            (Key.F8, none) => "Delete",
            (Key.Delete, ModifierKeys.Shift) when !inText => "DeletePermanent",
            (Key.Tab, none) when !inText => "SwitchPanel",
            (Key.Tab, ModifierKeys.Control) => "NextTab",
            (Key.Tab, ctrlShift) => "PrevTab",
            (Key.T, ModifierKeys.Control) => "NewTab",
            (Key.W, ModifierKeys.Control) => "CloseTab",
            (Key.D, ModifierKeys.Control) => "Hotlist",
            (Key.O, ModifierKeys.Control) => "BrowseFolder",
            (Key.F, ModifierKeys.Control) => "Filter",
            (Key.S, ctrlShift) => "Sync",
            (Key.C, ctrlShift) when !inText => "CopyPath",
            (Key.C, ModifierKeys.Control | ModifierKeys.Alt) when !inText => "CompareFiles",
            (Key.E, ModifierKeys.Control) => "Explorer",
            (Key.T, ModifierKeys.Control | ModifierKeys.Alt) => "Terminal",
            (Key.N, ctrlShift) => "NetConnect",
            (Key.D, ctrlShift) => "NetDisconnect",
            (Key.H, ctrlShift) => "NetShare",
            (Key.Down, ModifierKeys.Alt) when !inText => "DriveActive",
            (Key.Up, ModifierKeys.Alt) when !inText => "ParentFolder",
            (Key.F1, ModifierKeys.Alt) => "DriveLeft",
            (Key.F2, ModifierKeys.Alt) => "DriveRight",
            (Key.R, ModifierKeys.Control) => "Refresh",
            (Key.Left, ModifierKeys.Alt) when !inText => "HistoryBack",
            (Key.Right, ModifierKeys.Alt) when !inText => "HistoryForward",
            (Key.H, ModifierKeys.Control) => "ToggleHidden",
            (Key.U, ModifierKeys.Control) => "Swap",
            (Key.Right, ModifierKeys.Control) when !inText => "LeftToRight",
            (Key.Left, ModifierKeys.Control) when !inText => "RightToLeft",
            (Key.F, ctrlShift) => "CompareFolders",
            (Key.C, ModifierKeys.Control) when !inText => "ClipCopy",
            (Key.X, ModifierKeys.Control) when !inText => "ClipCut",
            (Key.V, ModifierKeys.Control) when !inText => "ClipPaste",
            (Key.Enter, ModifierKeys.Control) when !inText => "NameToCmd",
            (Key.Enter, ctrlShift) when !inText => "PathToCmd",
            (Key.Down, ModifierKeys.Control) when !inText => "FocusCmd",
            (Key.L, ModifierKeys.Control) => "FocusPath",
            (Key.D, ModifierKeys.Alt) => "FocusPath",
            (Key.Enter, ModifierKeys.Alt) when !inText => "Properties",
            _ => null
        };
        // Alt+1 to Alt+8 click the buttons at the bottom
        if (cmd == null && mods == ModifierKeys.Alt && CommandListWindow.SlotFor(key) is int slot)
            cmd = _buttons[slot];
        if (cmd == null) return;
        e.Handled = true;
        Execute(cmd);
    }

    private void Cmd_Click(object sender, RoutedEventArgs e) => Execute((string)((FrameworkElement)sender).Tag);

    private async void Execute(string cmd)
    {
        switch (cmd)
        {
            case "View": ViewCurrent(); break;
            case "Edit": EditCurrent(); break;
            case "Copy": await CopyMoveAsync(move: false); break;
            case "Pack": await PackAsync(); break;
            case "Move": await CopyMoveAsync(move: true); break;
            case "Rename": await RenameAsync(); break;
            case "MultiRename": await MultiRenameAsync(); break;
            case "NewFolder": await NewFolderAsync(); break;
            case "Delete": await DeleteAsync(permanent: false); break;
            case "DeletePermanent": await DeleteAsync(permanent: true); break;
            case "RemoveEmpty": await RemoveEmptyFoldersAsync(); break;
            case "Search": OpenSearch(); break;
            case "SwitchPanel": Other.FocusList(); break;
            case "NewTab": _active.NewTab(); break;
            case "CloseTab": _active.CloseTab(); break;
            case "NextTab": _active.NextTab(1); break;
            case "PrevTab": _active.NextTab(-1); break;
            case "Hotlist": ShowHotlist(); break;
            case "BrowseFolder": await _active.BrowseFolderAsync(); break;
            case "Filter": _active.ShowFilter(); break;
            case "Sync": await SyncPanelsAsync(compareOnly: false); break;
            case "CompareFolders": await SyncPanelsAsync(compareOnly: true); break;
            case "CompareFiles": CompareFiles(); break;
            case "DriveActive": _active.OpenDriveList(); break;
            case "DriveLeft": LeftPanel.OpenDriveList(); break;
            case "DriveRight": RightPanel.OpenDriveList(); break;
            case "Refresh": await _active.RefreshAsync(focus: true); break;
            case "HistoryBack": await _active.GoHistoryAsync(-1); break;
            case "HistoryForward": await _active.GoHistoryAsync(1); break;
            case "ToggleHidden": await SetShowHiddenAsync(!_settings.ShowHidden); break;
            case "Swap": await SwapAsync(); break;
            case "LeftToRight": await RightPanel.NavigateAsync(LeftPanel.CurrentPath, LeftPanel.CurrentItem?.Name, focus: _active == RightPanel); break;
            case "RightToLeft": await LeftPanel.NavigateAsync(RightPanel.CurrentPath, RightPanel.CurrentItem?.Name, focus: _active == LeftPanel); break;
            case "ClipCopy": ClipboardSet(cut: false); break;
            case "ClipCut": ClipboardSet(cut: true); break;
            case "ClipPaste": await PasteAsync(); break;
            case "CopyPath": CopyPathToClipboard(); break;
            case "NameToCmd": NameToCommandLine(fullPath: false); break;
            case "PathToCmd": NameToCommandLine(fullPath: true); break;
            case "FocusCmd": FocusCommandLine(); break;
            case "FocusPath": _active.FocusPath(); break;
            case "ParentFolder": _active.GoUp(); break;
            case "Properties":
                if (_active.CurrentItem is { IsArchiveEntry: false } it) Native.ShowProperties(it.FullPath);
                break;
            case "MarkAll": _active.MarkAll(true); break;
            case "UnmarkAll": _active.MarkAll(false); break;
            case "MarkPattern": _active.MarkByPattern(true); break;
            case "UnmarkPattern": _active.MarkByPattern(false); break;
            case "InvertMarks": _active.InvertMarks(); break;
            case "Explorer": Start("explorer.exe", $"\"{_active.RealFolder}\""); break;
            case "Terminal": Start(_settings.CommandShell, "", _active.RealFolder); break;
            case "Settings": await EditSettingsAsync(); break;
            case "NetConnect": await NetworkDialogAsync(connect: true); break;
            case "NetDisconnect": await NetworkDialogAsync(connect: false); break;
            case "NetShare": ShareFolder(); break;
            case "Help": ShowShortcuts(); break;
            case "CommandList": ShowCommandList(); break;
            case "About": ShowAbout(); break;
            case "Update": await CheckForUpdatesAsync(this); break;
            case "Exit": Close(); break;
        }
    }

    /// <summary>Marks both path bars when the panels show the same folder (so a copy would go nowhere).</summary>
    private void UpdateSameFolder()
    {
        bool same = LeftPanel.CurrentPath.Length > 0 &&
                    string.Equals(Path.TrimEndingDirectorySeparator(LeftPanel.CurrentPath),
                                  Path.TrimEndingDirectorySeparator(RightPanel.CurrentPath), StringComparison.OrdinalIgnoreCase);
        LeftPanel.SameAsOther = RightPanel.SameAsOther = same;
    }

    // ------------------------------------------------------------------ network

    private async Task NetworkDialogAsync(bool connect)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        bool changed = connect ? Network.Connect(hwnd) : Network.Disconnect(hwnd);
        if (!changed) return;
        await LeftPanel.ReloadDrivesAsync();
        await RightPanel.ReloadDrivesAsync();
    }

    private void ShareFolder()
    {
        if (WarnIfArchive(_active)) return;
        var folder = _active.RealFolder;
        if (folder.StartsWith(@"\\") || Network.GetConnection(Path.GetPathRoot(folder) ?? "").Remote != null)
        {
            Warn("This folder is already on the network. Share folders that are on this computer's own drives.");
            return;
        }
        Network.ShowSharing(new WindowInteropHelper(this).Handle, folder);
    }

    private bool WarnIfArchive(FilePanel panel)
    {
        if (!panel.InArchive) return false;
        Warn("Archives are read-only: files can be viewed and copied out (F5), but not changed.");
        return true;
    }

    // ------------------------------------------------------------------ view / edit / search

    private void ViewCurrent()
    {
        if (_active.CurrentItem is not { IsDirectory: false } it) return;
        var path = _active.ExtractForUse([it]).FirstOrDefault();
        if (path != null) new ViewerWindow(path).Show();
    }

    private void EditCurrent()
    {
        if (_active.CurrentItem is not { IsDirectory: false } it) return;
        var path = _active.ExtractForUse([it]).FirstOrDefault(); // archive entries: a temporary copy
        if (path != null) Start(_settings.Editor, $"\"{path}\"", _active.RealFolder);
    }

    private void OpenSearch()
    {
        if (_search is { IsLoaded: true })
        {
            _search.SetFolder(_active.RealFolder);
            _search.Activate();
            return;
        }
        _search = new SearchWindow(_active.RealFolder, GoToFile, path => new ViewerWindow(path).Show(),
            DeleteFromSearchAsync, DefaultTarget, CopyFromSearchAsync, MultiRenameFromSearchAsync, _settings) { Owner = this };
        _search.Show();
    }

    private async void GoToFile(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (dir == null) return;
        Activate();
        await _active.NavigateAsync(dir, Path.GetFileName(path), focus: true);
    }

    // ------------------------------------------------------------------ most used folders (Ctrl+D)

    /// <summary>Ctrl+D: the most used and pinned folders, opened over the active panel.</summary>
    private void ShowHotlist()
    {
        var panel = _active;
        var list = new HotlistWindow(_settings,
            path => Directory.Exists(path) || Archive.TrySplit(path, out _, out _),
            async path => await panel.NavigateAsync(path, focus: true))
        { Owner = this };

        // Top-left of the panel's file list, plus a little, in WPF units (PointToScreen gives device pixels)
        var corner = panel.PointToScreen(new Point(20, 40));
        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget != null) corner = source.CompositionTarget.TransformFromDevice.Transform(corner);
        list.Left = corner.X;
        list.Top = corner.Y;
        list.Closed += (_, _) => { Activate(); panel.FocusList(); };
        list.Show();
        list.Activate();
    }

    // ------------------------------------------------------------------ file operations

    private static string Describe(IReadOnlyList<FileItem> items) =>
        Describe(items.Count == 1 ? items[0].Name : null,
            items.Count(i => !i.IsDirectory), items.Count(i => i.IsDirectory));

    /// <summary>"\"name\"" for one item, else "3 files and 1 folder".</summary>
    private static string Describe(string? singleName, int files, int dirs)
    {
        if (singleName != null) return $"\"{singleName}\"";
        var parts = new List<string>();
        if (files > 0) parts.Add(files == 1 ? "1 file" : $"{files} files");
        if (dirs > 0) parts.Add(dirs == 1 ? "1 folder" : $"{dirs} folders");
        return string.Join(" and ", parts);
    }

    private async Task CopyMoveAsync(bool move)
    {
        var items = _active.GetSelectedOrCurrent();
        if (items.Count == 0) return;
        if (move && WarnIfArchive(_active)) return;

        string verb = _active.InArchive ? "Extract" : move ? "Move" : "Copy";
        var target = InputDialog.Ask(this, verb, $"{verb} {Describe(items)} to:",
            AsFolderTarget(Other.InArchive ? Other.RealFolder : Other.CurrentPath));
        if (string.IsNullOrWhiteSpace(target)) return;

        string fullTarget;
        try { fullTarget = Path.GetFullPath(Path.Combine(_active.RealFolder, target.Trim().Trim('"'))); }
        catch (Exception ex) { Warn(ex.Message); return; }
        if (!Directory.Exists(fullTarget) && Archive.TrySplit(fullTarget, out _, out _))
        {
            Warn("Copying into archives is not supported yet.");
            return;
        }

        if (_active.InArchive)
        {
            var archive = _active.ArchiveFile!;
            var inner = _active.ArchiveInner;
            var entries = items.Select(i => i.EntryName!).ToList();
            await RunWithProgressAsync("Extracting", (op, ct) => op.ExtractFromArchive(archive, entries, inner, fullTarget, ct));
        }
        else
        {
            var sources = items.Select(i => i.FullPath).ToList();
            await RunWithProgressAsync(move ? "Moving" : "Copying",
                (op, ct) => op.CopyOrMove(sources, fullTarget, move, ct));
        }
        _active.MarkAll(false);
        await RefreshBothAsync();
    }

    private async void OnFilesDropped(object? sender, FilesDroppedEventArgs e)
    {
        if (sender is not FilePanel target) return;
        var files = e.Files.ToList();
        var folder = AsFolderTarget(e.TargetFolder);
        await RunWithProgressAsync(e.Move ? "Moving" : "Copying", (op, ct) => op.CopyOrMove(files, folder, e.Move, ct));
        SetActive(target);
        await RefreshBothAsync();
    }

    private async Task DeleteAsync(bool permanent)
    {
        var items = _active.GetSelectedOrCurrent();
        if (items.Count == 0 || WarnIfArchive(_active)) return;
        var targets = items.Select(i => new DeleteTarget(i.FullPath, i.IsDirectory, i.IsCloud)).ToList();
        if (await DeletePathsAsync(this, targets, permanent))
            await RefreshBothAsync();
    }

    /// <summary>
    /// Asks (owned by <paramref name="owner"/>), then deletes with progress: to the Recycle Bin, or permanently.
    /// Cloud files that can't be recycled get their own question. False when the user said no.
    /// </summary>
    public async Task<bool> DeletePathsAsync(Window owner, IReadOnlyList<DeleteTarget> items, bool permanent)
    {
        if (items.Count == 0) return false;
        int cloud = items.Count(i => i.IsCloud);
        bool allCloud = cloud == items.Count;
        string fromCloud = allCloud ? " from the cloud" : "";
        string what = Describe(items.Count == 1 ? Path.GetFileName(items[0].Path) : null,
            items.Count(i => !i.IsDirectory), items.Count(i => i.IsDirectory));
        var msg = permanent
            ? $"Permanently delete {what}{fromCloud}?\n\nThis cannot be undone."
            : $"Delete {what}{fromCloud} (to the Recycle Bin)?";
        if (allCloud)
            msg += items.Count == 1
                ? "\n\nIt is in the cloud: this deletes it there too, on all your devices."
                : "\n\nThey are in the cloud: this deletes them there too, on all your devices.";
        else if (cloud > 0)
            msg += $"\n\n{cloud} of them {(cloud == 1 ? "is a cloud file" : "are cloud files")}: " +
                   $"{(cloud == 1 ? "it is" : "they are")} deleted from the cloud too, on all your devices.";
        if (MessageBox.Show(owner, msg, "Delete", MessageBoxButton.YesNo,
                permanent ? MessageBoxImage.Warning : MessageBoxImage.Question) != MessageBoxResult.Yes)
            return false;
        var paths = items.Select(i => i.Path).ToList();
        await RunWithProgressAsync("Deleting", (op, ct) => op.Delete(paths, !permanent, ct));
        return true;
    }

    /// <summary>For the search window: the folder F5 would suggest (the other panel's).</summary>
    private string DefaultTarget() => AsFolderTarget(Other.InArchive ? Other.RealFolder : Other.CurrentPath);

    /// <summary>For the search window: copy or move the planned pairs with progress, then refresh the panels.</summary>
    /// Returns how many identical files were skipped.
    private async Task<int> CopyFromSearchAsync(IReadOnlyList<TransferItem> items, string target, TransferOptions options)
    {
        int skipped = 0;
        await RunWithProgressAsync(options.Move ? "Moving" : "Copying", (op, ct) =>
        {
            var errors = new List<string>();
            var plan = SearchTransfer.Plan(items, target, options, errors, op.ReportStatus, ct, out skipped);
            op.Errors.AddRange(errors);
            op.CopyOrMovePairs(plan, options.Move, ct);
        });
        await RefreshBothAsync();
        return skipped;
    }

    /// <summary>For the search window: delete, then refresh the panels, which may show what went.</summary>
    private async Task<bool> DeleteFromSearchAsync(Window owner, IReadOnlyList<DeleteTarget> items, bool permanent)
    {
        if (!await DeletePathsAsync(owner, items, permanent)) return false;
        await RefreshBothAsync();
        return true;
    }

    /// <summary>
    /// Removes the empty folders inside the marked folders, or inside the current folder when nothing is marked.
    /// Lists what it found and asks first. Only folders with no files at all, also hidden ones, are removed.
    /// </summary>
    private async Task RemoveEmptyFoldersAsync()
    {
        if (WarnIfArchive(_active)) return;
        var marked = _active.GetSelectedOrCurrent().Where(i => i.IsMarked && i.IsDirectory).ToList();
        bool useMarked = marked.Count > 0;
        var roots = useMarked ? marked.Select(i => i.FullPath).ToList() : [_active.CurrentPath];
        string where = useMarked ? $"in {Describe(marked)}" : $"in {_active.CurrentPath}";

        List<string> empty;
        Mouse.OverrideCursor = Cursors.Wait;
        try { empty = await Task.Run(() => EmptyFolders.Find(roots, includeRoots: useMarked, CancellationToken.None)); }
        finally { Mouse.OverrideCursor = null; }

        if (empty.Count == 0)
        {
            MessageBox.Show(this, $"There are no empty folders {where}.", "Remove empty folders",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        const int shown = 15;
        var top = EmptyFolders.TopMost(empty);
        string Relative(string p) => useMarked ? Path.GetRelativePath(_active.CurrentPath, p) : Path.GetRelativePath(roots[0], p);
        var lines = top.Take(shown).Select(p => "    " + Relative(p)).ToList();
        if (top.Count > shown) lines.Add($"    ... and {top.Count - shown} more");
        string count = empty.Count == 1 ? "1 empty folder" : $"{empty.Count} empty folders";
        string inside = empty.Count > top.Count ? "\n(with the empty folders inside them)" : "";
        var msg = $"Remove {count} {where}?\n\n{string.Join("\n", lines)}{inside}\n\n" +
                  "They hold no files, not even hidden ones, so nothing is lost.";
        if (MessageBox.Show(this, msg, "Remove empty folders", MessageBoxButton.YesNo, MessageBoxImage.Question)
            != MessageBoxResult.Yes)
            return;

        var errors = await Task.Run(() => EmptyFolders.Remove(empty, CancellationToken.None));
        _active.MarkAll(false);
        await RefreshBothAsync();
        if (errors.Count > 0)
            Warn($"{errors.Count} of the folders could not be removed:\n\n" + string.Join("\n", errors.Take(10)));
    }

    private async Task NewFolderAsync()
    {
        if (WarnIfArchive(_active)) return;
        var name = InputDialog.Ask(this, "New folder", "New folder name (use \\ for nested folders):", "");
        if (string.IsNullOrWhiteSpace(name)) return;
        name = name.Trim();
        try { Directory.CreateDirectory(Path.Combine(_active.CurrentPath, name)); }
        catch (Exception ex) { Warn(ex.Message); return; }
        var first = name.Split('\\', '/')[0];
        await _active.NavigateAsync(_active.CurrentPath, first, focus: true);
    }

    private async Task RenameAsync()
    {
        if (_active.CurrentItem is not { IsParent: false } it || WarnIfArchive(_active)) return;
        var newName = InputDialog.Ask(this, "Rename", $"Rename \"{it.Name}\" to:", it.Name,
            it.IsDirectory || it.Ext.Length == 0 ? it.Name.Length : it.BaseName.Length);
        if (string.IsNullOrWhiteSpace(newName) || newName == it.Name) return;
        var dst = Path.Combine(Path.GetDirectoryName(it.FullPath)!, newName.Trim());
        try
        {
            if (it.IsDirectory) Directory.Move(it.FullPath, dst);
            else File.Move(it.FullPath, dst);
        }
        catch (Exception ex) { Warn(ex.Message); return; }
        await _active.NavigateAsync(_active.CurrentPath, Path.GetFileName(dst), focus: true);
    }

    /// <summary>Ctrl+M: replace text in the names of the marked files and folders (or the one under the cursor).</summary>
    private async Task MultiRenameAsync()
    {
        if (WarnIfArchive(_active)) return;
        var items = _active.GetSelectedOrCurrent();
        if (items.Count == 0) return;
        var done = MultiRenameWindow.Ask(this, items.Select(i => (i.FullPath, i.IsDirectory)));
        if (done is not { Count: > 0 }) return;
        // Keep the cursor on the same file under its new name
        var current = _active.CurrentItem?.FullPath;
        var renamed = done.FirstOrDefault(d => string.Equals(d.OldPath, current, StringComparison.OrdinalIgnoreCase)).NewPath ?? current;
        await _active.NavigateAsync(_active.CurrentPath, renamed == null ? null : Path.GetFileName(renamed), focus: true);
        await Other.RefreshAsync(focus: false);
    }

    /// <summary>For the search window: rename its selected results, then refresh the panels.</summary>
    private async Task<IReadOnlyList<(string OldPath, string NewPath)>?> MultiRenameFromSearchAsync(Window owner,
        IReadOnlyList<(string Path, bool IsDirectory)> items)
    {
        var done = MultiRenameWindow.Ask(owner, items);
        if (done is { Count: > 0 }) await RefreshBothAsync();
        return done;
    }

    private static bool AskPermanentCloudDelete(Window owner, IReadOnlyList<string> paths)
    {
        const int shown = 10;
        var lines = paths.Take(shown).Select(p => "    " + Path.GetFileName(p)).ToList();
        if (paths.Count > shown) lines.Add($"    ... and {paths.Count - shown} more");
        string what = paths.Count == 1 ? "This cloud file or folder" : $"These {paths.Count} cloud files and folders";
        var msg = $"{what} can't go to the Recycle Bin: the cloud service doesn't allow it, " +
                  "or the file is only online (not downloaded).\n\n" +
                  $"{string.Join("\n", lines)}\n\n" +
                  "Delete permanently? This also removes them from the cloud. " +
                  "The cloud service may keep them for a while under Recently deleted on its web site.";
        return MessageBox.Show(owner, msg, "Delete cloud files", MessageBoxButton.YesNo, MessageBoxImage.Warning)
               == MessageBoxResult.Yes;
    }

    /// <summary>The progress windows of the file operations running now (Find Files can start one beside another).</summary>
    private readonly List<ProgressDialog> _work = [];

    private void BeginWork(ProgressDialog progress)
    {
        _work.Add(progress);
        IsEnabled = false;
        progress.Show();
    }

    private void EndWork(ProgressDialog progress)
    {
        _work.Remove(progress);
        progress.Finish();
        IsEnabled = _work.Count == 0;
        Activate();
    }

    private enum WorkResult { Done, Cancelled, Failed }

    /// <summary>
    /// Runs a file operation in the background with a progress window. The main window is locked meanwhile and can't be
    /// closed. An error that stops the operation is shown here; <paramref name="failed"/> goes before it.
    /// </summary>
    private async Task<WorkResult> RunWorkAsync(string title, Action<ProgressDialog, IProgress<OpProgress>> work, string failed = "")
    {
        var dlg = new ProgressDialog(title) { Owner = this };
        IProgress<OpProgress> progress = new Progress<OpProgress>(dlg.Report);   // made here, so reports come back to this thread
        BeginWork(dlg);
        string error;
        try
        {
            await Task.Run(() => work(dlg, progress));
            return WorkResult.Done;
        }
        catch (OperationCanceledException) { return WorkResult.Cancelled; }
        catch (Exception ex) { error = ex.Message; }
        finally { EndWork(dlg); }
        Warn(failed + error);
        return WorkResult.Failed;
    }

    /// <summary>True, with a message, while a file operation runs: closing or restarting now would cut it off halfway.</summary>
    private bool WarnIfWorking(string action)
    {
        if (_work.Count == 0) return false;
        Warn($"Kreaton Commander can't {action} now: \"{_work[^1].Title}\" is still running.\n\n" +
             "Wait until it is done, or press Cancel in its window first.");
        if (_work.Count > 0) _work[^1].Activate();
        return true;
    }

    /// <summary>Copy, move, delete, extract or synchronize: with the questions they may ask, and their problems listed at the end.</summary>
    private async Task RunWithProgressAsync(string title, Action<FileOperations, CancellationToken> work)
    {
        List<string> errors = [];
        var result = await RunWorkAsync(title, (dlg, progress) =>
        {
            var op = new FileOperations(progress, (src, dst) => Dispatcher.Invoke(() => OverwriteDialog.Ask(dlg, src, dst)))
            {
                ConfirmPermanentCloudDelete = paths => Dispatcher.Invoke(() => AskPermanentCloudDelete(dlg, paths)),
                AskLocked = (path, message) => Dispatcher.Invoke(() => LockedDialog.Ask(dlg, path, message)),
            };
            errors = op.Errors;
            work(op, dlg.Token);
        });

        if (errors.Count > 0)
        {
            var shown = string.Join("\n", errors.Take(15));
            if (errors.Count > 15) shown += $"\n... and {errors.Count - 15} more";
            Warn($"{title} {(result == WorkResult.Done ? "finished" : "stopped")} with {errors.Count} problem(s):\n\n{shown}");
        }
        else if (result == WorkResult.Cancelled)
        {
            Warn($"{title} was cancelled. What was done before that is kept.");
        }
    }

    /// <summary>
    /// Synchronize (Ctrl+Shift+S) makes the target panel's folder a copy of the source: compares first
    /// (subfolders too, if wanted), shows what will change, and only then copies, updates and deletes.
    /// Compare folders (Ctrl+Shift+F) does the same comparison and only lists the differences; from there
    /// Synchronize is one click away.
    /// </summary>
    private async Task SyncPanelsAsync(bool compareOnly)
    {
        string title = compareOnly ? "Compare folders" : "Synchronize";
        if (_active.InArchive || Other.InArchive)
        {
            Warn($"{(compareOnly ? "Comparing folders" : "Synchronizing")} works on folders only, not inside zip files.");
            return;
        }
        var check = new FolderSync(_active.CurrentPath, Other.CurrentPath);
        if (check.Problem() is { } problem)
        {
            Warn(problem);
            return;
        }

        // 0. Subfolders too, or only this folder's files?
        if (SyncScopeDialog.Ask(this, check.Source, check.Target, _settings.SyncSubfolders, compareOnly) is not { } subfolders) return;
        _settings.SyncSubfolders = subfolders;
        var sync = new FolderSync(check.Source, check.Target, subfolders);

        // 1. Compare
        if (await RunWorkAsync("Comparing folders", (dlg, progress) => sync.Compare(progress, dlg.Token), "Comparing failed: ")
            != WorkResult.Done) return;

        if (compareOnly)
        {
            if (!sync.Actions.Any(a => a.Kind != SyncKind.Skipped))
            {
                MessageBox.Show(this, subfolders
                        ? "The folders are the same: no file or folder is missing on either side, and no file is newer on one side."
                        : "The files in the folders are the same: none is missing on either side or newer on one side.",
                    title, MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            // The differences; "Synchronize..." goes on to the normal sync question
            if (new SyncDialog(sync, compareOnly: true) { Owner = this }.ShowDialog() != true) return;
        }

        if (!sync.HasChanges)
        {
            var leftAlone = sync.Actions.Count(a => a.Kind == SyncKind.NewerInTarget);
            var unreadable = sync.Actions.Count(a => a.Kind == SyncKind.Unreadable);
            MessageBox.Show(this,
                (unreadable > 0 ? $"Nothing to synchronize, but {unreadable} folder(s) couldn't be read and were not compared."
                    : subfolders ? "The folders are already in sync." : "The files in the folders are already in sync.") +
                (leftAlone > 0 ? $"\n\n{leftAlone} file(s) are newer in the target and were left alone." : ""),
                "Synchronize", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // 2. Confirm
        var confirm = new SyncDialog(sync) { Owner = this };
        if (confirm.ShowDialog() != true) return;

        // 3. Execute
        bool recycle = confirm.ToRecycleBin;
        await RunWithProgressAsync("Synchronizing", (op, ct) => op.Synchronize(sync, recycle, ct));
        await RefreshBothAsync();
    }

    /// <summary>Compares the file selected in the left panel with the one selected in the right panel.</summary>
    private void CompareFiles()
    {
        var left = SingleFile(LeftPanel, "left");
        if (left == null) return;
        var right = SingleFile(RightPanel, "right");
        if (right == null) return;

        // Files inside a zip are extracted to a temporary folder first
        var leftPath = LeftPanel.ExtractForUse([left]).FirstOrDefault();
        var rightPath = RightPanel.ExtractForUse([right]).FirstOrDefault();
        if (leftPath == null || rightPath == null) return;
        new CompareWindow(leftPath, rightPath, left.FullPath, right.FullPath) { Owner = this }.Show();
    }

    /// <summary>The one marked file in a panel, or the file under the cursor when nothing is marked.</summary>
    private FileItem? SingleFile(FilePanel panel, string side)
    {
        var picked = panel.GetSelectedOrCurrent();
        if (picked.Count == 1 && !picked[0].IsDirectory) return picked[0];
        Warn(picked.Count > 1
            ? $"Mark only one file in the {side} panel (or none, to use the file under the cursor)."
            : $"Put the cursor on a file in the {side} panel. Folders can't be compared this way – use Compare folders (Ctrl+Shift+F).");
        return null;
    }

    /// <summary>Packs the marked items (or the one under the cursor) into a .zip, or one file into a .gz.</summary>
    private async Task PackAsync()
    {
        if (_active.InArchive)
        {
            Warn("These files are inside a zip file. Copy them out first (F5), then pack them.");
            return;
        }
        var picked = _active.GetSelectedOrCurrent().Where(i => !i.IsParent).ToList();
        if (picked.Count == 0) return;
        var items = picked.Select(i => i.FullPath).ToList();
        bool singleFile = picked.Count == 1 && !picked[0].IsDirectory;

        // notes.txt -> notes.zip, folder Photos -> Photos.zip, several items -> the folder's own name
        var folderName = Path.GetFileName(Path.TrimEndingDirectorySeparator(_active.RealFolder));
        var baseName = picked.Count == 1
            ? (picked[0].IsDirectory ? picked[0].Name : Path.GetFileNameWithoutExtension(picked[0].Name))
            : string.IsNullOrEmpty(folderName) ? "Archive" : folderName;

        var dialog = new PackDialog(items, baseName, Other.InArchive ? null : Other.RealFolder, _active.RealFolder, singleFile) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        var target = dialog.ResultPath;
        bool gzip = dialog.GZip;
        var level = dialog.Level;

        var result = await RunWorkAsync(gzip ? "Packing into .gz" : "Packing into .zip", (dlg, progress) =>
        {
            if (gzip) Packer.CreateGZip(items[0], target, level, progress, dlg.Token);
            else Packer.CreateZip(target, items, level, progress, dlg.Token);
        }, "Packing failed: ");

        if (result == WorkResult.Done)
        {
            _active.MarkAll(false);
            // Show the new archive: put the cursor on it in the panel that has its folder
            var folder = Path.GetDirectoryName(target)!;
            var panel = string.Equals(folder, Other.RealFolder, StringComparison.OrdinalIgnoreCase) ? Other : _active;
            await (panel == _active ? Other : _active).RefreshAsync(focus: false);
            await panel.NavigateAsync(folder, Path.GetFileName(target), focus: panel == _active);
            if (panel != _active) _active.FocusList();
        }
        else await RefreshBothAsync();
    }

    private async Task RefreshBothAsync()
    {
        await Other.RefreshAsync(focus: false);
        await _active.RefreshAsync(focus: true);
    }

    // ------------------------------------------------------------------ clipboard

    private void ClipboardSet(bool cut)
    {
        var items = _active.GetSelectedOrCurrent();
        if (items.Count == 0) return;
        if (cut && WarnIfArchive(_active)) return;
        var paths = _active.ExtractForUse(items);
        if (paths.Count == 0) return;
        var files = new StringCollection();
        files.AddRange(paths.ToArray());
        var data = new DataObject();
        data.SetFileDropList(files);
        // 2 = DROPEFFECT_MOVE, 5 = COPY|LINK (what Explorer uses for copy)
        data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(cut ? 2 : 5)));
        Clipboard.SetDataObject(data, copy: true);
    }

    /// <summary>Ctrl+Shift+C: the full paths of the marked items (or the one under the cursor) as text, one per line.</summary>
    private void CopyPathToClipboard()
    {
        var paths = _active.GetSelectedOrCurrent().Where(i => !i.IsParent).Select(i => i.FullPath).ToList();
        if (paths.Count == 0) paths.Add(_active.CurrentPath);   // on "..": the folder itself
        try { Clipboard.SetText(string.Join(Environment.NewLine, paths)); }
        catch (System.Runtime.InteropServices.COMException) { }   // clipboard busy in another program
    }

    private async Task PasteAsync()
    {
        if (!Clipboard.ContainsFileDropList() || WarnIfArchive(_active)) return;
        var files = Clipboard.GetFileDropList().Cast<string>().ToList();
        bool move = Clipboard.GetData("Preferred DropEffect") is MemoryStream ms &&
                    ms.Length >= 4 && (BitConverter.ToInt32(ms.ToArray(), 0) & 2) != 0;
        var target = AsFolderTarget(_active.CurrentPath);
        await RunWithProgressAsync(move ? "Moving" : "Copying", (op, ct) => op.CopyOrMove(files, target, move, ct));
        if (move) Clipboard.Clear();
        await RefreshBothAsync();
    }

    // ------------------------------------------------------------------ misc commands

    private async Task SetShowHiddenAsync(bool show)
    {
        _settings.ShowHidden = show;
        ShowHiddenMenu.IsChecked = show;
        LeftPanel.ShowHidden = RightPanel.ShowHidden = show;
        await RefreshBothAsync();
    }

    private async Task EditSettingsAsync()
    {
        bool hidden = _settings.ShowHidden;
        string? hotkey = _settings.Hotkey;
        if (!SettingsDialog.Edit(this, _settings)) return;
        if (hotkey != _settings.Hotkey &&
            GlobalHotkey.Apply(new WindowInteropHelper(this).Handle, _settings.Hotkey) == HotkeyMode.Taken)
            MessageBox.Show(this, $"{_settings.Hotkey} is taken by another program or by Windows, so it doesn't work now.", "Settings");
        foreach (var p in new[] { LeftPanel, RightPanel })
            p.ApplyListFont(_settings.ListFontFamily, _settings.ListFontSize, _settings.ListLineSpacing);
        UpdateShellNote();
        if (hidden != _settings.ShowHidden) await SetShowHiddenAsync(_settings.ShowHidden);
        _active.FocusList();
    }

    private async Task SwapAsync()
    {
        string l = LeftPanel.CurrentPath, r = RightPanel.CurrentPath;
        await LeftPanel.NavigateAsync(r, focus: _active == LeftPanel);
        await RightPanel.NavigateAsync(l, focus: _active == RightPanel);
    }

    /// <summary>Ctrl+Enter / Ctrl+Shift+Enter: the names or full paths of the marked files (or the one under the cursor).</summary>
    private void NameToCommandLine(bool fullPath)
    {
        var items = _active.GetSelectedOrCurrent().Where(i => !i.IsParent).ToList();
        if (items.Count == 0) return;
        InsertIntoCommandLine(items.Select(i => fullPath ? i.FullPath : i.Name), focus: false);
    }

    private TextBox? CmdTextBox => CmdBox.Template?.FindName("PART_EditableTextBox", CmdBox) as TextBox;

    /// <summary>Ctrl+Down: the cursor to the end of the command line.</summary>
    private void FocusCommandLine()
    {
        CmdBox.Focus();
        if (CmdTextBox is { } box)
        {
            box.Focus();
            box.CaretIndex = box.Text.Length;
        }
    }

    /// <summary>
    /// Adds names or paths at the command line's cursor (at the end when it isn't in the box),
    /// quoted when they have spaces and with a space on each side.
    /// </summary>
    private void InsertIntoCommandLine(IEnumerable<string> names, bool focus)
    {
        var text = string.Join(" ", names.Select(n => n.Contains(' ') ? $"\"{n}\"" : n));
        if (text.Length == 0) return;
        var box = CmdTextBox;
        var current = CmdBox.Text;
        int at = box != null && box.IsKeyboardFocusWithin ? box.CaretIndex : current.Length;
        if (at > 0 && current[at - 1] != ' ') text = " " + text;
        if (at >= current.Length || current[at] != ' ') text += " ";
        CmdBox.Text = current.Insert(at, text);
        if (focus) FocusCommandLine();
        if (box != null) box.CaretIndex = at + text.Length;
    }

    private static string[]? DroppedFiles(DragEventArgs e) =>
        e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null;

    private void CmdBox_DragOver(object sender, DragEventArgs e)
    {
        if (DroppedFiles(e) is not { Length: > 0 }) return; // text drags keep the text box's own handling
        e.Effects = DragDropEffects.Copy & e.AllowedEffects;
        if (e.Effects == DragDropEffects.None) e.Effects = DragDropEffects.Link & e.AllowedEffects;
        e.Handled = true;
    }

    /// <summary>Files dropped on the command line (from a panel or Explorer) go in as full paths; nothing is copied.</summary>
    private void CmdBox_Drop(object sender, DragEventArgs e)
    {
        if (DroppedFiles(e) is not { Length: > 0 } files) return;
        e.Handled = true;
        e.Effects = DragDropEffects.Copy & e.AllowedEffects; // tells the source nothing moved
        InsertIntoCommandLine(files, focus: true);
    }

    private const int CommandHistorySize = 10;

    private void LoadCommandHistory()
    {
        CmdBox.ItemsSource = null;
        CmdBox.ItemsSource = _settings.CommandHistory.ToList();
    }

    /// <summary>Puts a command first in the history (once), keeping the last 10.</summary>
    private void RememberCommand(string command)
    {
        var list = _settings.CommandHistory;
        list.RemoveAll(c => c.Equals(command, StringComparison.Ordinal));
        list.Insert(0, command);
        if (list.Count > CommandHistorySize) list.RemoveRange(CommandHistorySize, list.Count - CommandHistorySize);
        LoadCommandHistory();
    }

    /// <summary>Shows which program runs the command line, e.g. "PowerShell 7".</summary>
    private void UpdateShellNote()
    {
        var shell = _settings.CommandShell;
        var exe = Path.GetFileName(shell.Trim('"'));
        ShellNote.Text = "→ " + exe.ToLowerInvariant() switch
        {
            "pwsh.exe" or "pwsh" => "PowerShell 7",
            "powershell.exe" or "powershell" => "Windows PowerShell",
            "cmd.exe" or "cmd" => "Command Prompt (cmd)",
            "wsl.exe" or "wsl" => "WSL",
            "bash.exe" or "bash" => "Bash",
            _ => exe,
        };
        ShellNote.ToolTip = $"The command line runs with {shell} {_settings.CommandArguments}\nClick to change it in Settings.";
    }

    private async void ShellNote_Click(object sender, MouseButtonEventArgs e) => await EditSettingsAsync();

    private void CmdBox_KeyDown(object sender, KeyEventArgs e)
    {
        // Ctrl+V with files on the clipboard (copied in a panel or in Explorer): their full paths
        if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control && Clipboard.ContainsFileDropList())
        {
            InsertIntoCommandLine(Clipboard.GetFileDropList().Cast<string>(), focus: true);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape)
        {
            if (CmdBox.IsDropDownOpen)
            {
                CmdBox.IsDropDownOpen = false;
                e.Handled = true;
                return;
            }
            CmdBox.Text = "";
            _active.FocusList();
            e.Handled = true;
            return;
        }
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        CmdBox.IsDropDownOpen = false;
        var text = CmdBox.Text.Trim();
        if (text.Length == 0) return;
        RememberCommand(text);

        if (text.Equals("cd", StringComparison.OrdinalIgnoreCase) || text.StartsWith("cd ", StringComparison.OrdinalIgnoreCase))
        {
            var arg = text[2..].Trim().Trim('"');
            if (arg.Length > 0)
                _ = _active.NavigateAsync(Path.Combine(_active.RealFolder, Environment.ExpandEnvironmentVariables(arg)), focus: true);
        }
        else
        {
            RunInShell(text);
            _active.FocusList();
        }
        CmdBox.SelectedIndex = -1;
        CmdBox.Text = "";
    }

    /// <summary>Runs the typed command with the configured shell (PowerShell by default).</summary>
    private void RunInShell(string command)
    {
        var template = _settings.CommandArguments;
        var arg = template.Contains("\"{0}\"") ? EscapeForQuotedArgument(command) : command;
        Start(_settings.CommandShell, template.Replace("{0}", arg), _active.RealFolder);
    }

    /// <summary>Escapes text for use inside "..." on a Windows command line (quotes and the backslashes before them).</summary>
    private static string EscapeForQuotedArgument(string text)
    {
        var sb = new StringBuilder();
        int backslashes = 0;
        foreach (var c in text)
        {
            if (c == '\\') { backslashes++; continue; }
            if (c == '"') sb.Append('\\', backslashes * 2 + 1).Append('"');
            else sb.Append('\\', backslashes).Append(c);
            backslashes = 0;
        }
        sb.Append('\\', backslashes * 2); // a trailing backslash must not escape the closing quote
        return sb.ToString();
    }

    private void Start(string file, string args, string? workingDir = null)
    {
        try
        {
            Process.Start(new ProcessStartInfo(file, args)
            {
                UseShellExecute = true,
                WorkingDirectory = workingDir ?? _active.RealFolder
            });
        }
        catch (Exception ex) { Warn($"{file}: {ex.Message}"); }
    }

    private void VersionStatus_Click(object sender, MouseButtonEventArgs e)
    {
        if (BackgroundUpdate.ReadyVersion is string version) ConfirmUpdate(version);
        else Execute("About");
    }

    private bool _updateAsked;

    /// <summary>
    /// A new version has been downloaded: the version at the bottom right turns into a notice, and the app asks
    /// once whether to install it now. Nothing is installed without a yes; the notice stays clickable.
    /// </summary>
    private void ShowUpdateReady(string version)
    {
        VersionStatus.Text = $"Update {version} ready – install";
        VersionStatus.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x2F, 0x55, 0xD4));
        VersionStatus.FontWeight = FontWeights.SemiBold;
        VersionStatus.ToolTip = $"{BuildInfo.Display}\nVersion {version} is downloaded. Click to install it and restart.";

        // Ask once, when the window is up and no other dialog is open (otherwise the notice is enough)
        if (_updateAsked || !IsLoaded || _work.Count > 0 || System.Windows.Interop.ComponentDispatcher.IsThreadModal) return;
        _updateAsked = true;
        ConfirmUpdate(version);
    }

    private void ConfirmUpdate(string version)
    {
        var answer = MessageBox.Show(this,
            $"A new version of Kreaton Commander ({version}) has been downloaded.\n\n" +
            "Install it now? The app restarts, and your tabs and settings are kept.\n\n" +
            "If you choose No, you can install it later by clicking the notice at the bottom right.",
            "Update ready", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes || WarnIfWorking("restart")) return;
        SaveState();
        BackgroundUpdate.RestartNow();
    }

    private async Task CheckForUpdatesAsync(Window owner)
    {
        if (!_updateManager.IsInstalled)
        {
            MessageBox.Show(owner, "Updates are only available in the installed app.", "Update Check",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        try
        {
            var newVersion = await _updateManager.CheckForUpdatesAsync();
            if (newVersion == null)
            {
                MessageBox.Show(owner, $"You have the latest version (v{BuildInfo.Version}).", "Update Check", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var confirm = MessageBox.Show(owner,
                $"A new version ({newVersion.TargetFullRelease.Version}) is available. Do you want to download and install it now?",
                "Update Available", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            await _updateManager.DownloadUpdatesAsync(newVersion);
            if (WarnIfWorking("restart")) return;   // started while the update was downloading
            SaveState();
            _updateManager.ApplyUpdatesAndRestart(newVersion);
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner, $"Update failed: {ex.Message}", "Update Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Warn(string message) =>
        MessageBox.Show(this, message, "Kreaton Commander", MessageBoxButton.OK, MessageBoxImage.Warning);

    private ShortcutsWindow? _shortcuts;

    /// <summary>F1: the shortcut list, non-modal so it can stay open beside the app. F1 again brings it forward.</summary>
    private void ShowShortcuts()
    {
        if (_shortcuts is { IsLoaded: true })
        {
            if (_shortcuts.WindowState == WindowState.Minimized) _shortcuts.WindowState = WindowState.Normal;
            _shortcuts.Activate();
            return;
        }
        _shortcuts = new ShortcutsWindow { Owner = this };
        _shortcuts.Closed += (_, _) => { _shortcuts = null; Activate(); };
        _shortcuts.Show();
    }

    /// <summary>F12: find a menu command by key or name, run it, or put it on a button.</summary>
    private void ShowCommandList()
    {
        var list = new CommandListWindow(_commands, _buttons, () =>
        {
            _settings.Buttons = [.. _buttons];
            UpdateButtons();
        }) { Owner = this };
        list.ShowDialog();
        _active.FocusList();
        if (list.RunCommand is string cmd) Execute(cmd);
    }

    /// <summary>Draws the eight buttons at the bottom: a blue numbered dot at the top left, then key and name.</summary>
    private void UpdateButtons()
    {
        ButtonBar.Children.Clear();
        for (int i = 0; i < _buttons.Length; i++)
        {
            var c = _commands.FirstOrDefault(c => c.Tag == _buttons[i]);
            var dot = CommandListWindow.Dot(i + 1);
            dot.Margin = new Thickness(4, 0, 0, 0);
            dot.HorizontalAlignment = HorizontalAlignment.Left;
            dot.VerticalAlignment = VerticalAlignment.Center;
            dot.ToolTip = null;

            // One line, the size of the menus in the title bar: the command's name, and its key dimmer beside it
            var text = new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(22, 0, 6, 0),
            };
            text.Children.Add(new TextBlock { Text = c?.Name ?? "", FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis });
            if (c?.MainKey.Length > 0)
                text.Children.Add(new TextBlock
                {
                    Text = c.MainKey, FontSize = 11, Foreground = System.Windows.Media.Brushes.DimGray,
                    Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                });
            var content = new Grid();
            content.Children.Add(text);
            content.Children.Add(dot);

            var button = new Button
            {
                Content = content, Tag = _buttons[i],
                ToolTip = $"{c?.Name} ({(c?.Keys.Length > 0 ? c.Keys + ", " : "")}Alt+{i + 1})" +
                          "\nF12 puts another command on this button.",
            };
            button.Click += Cmd_Click;
            ButtonBar.Children.Add(button);
        }
    }

    private void ShowAbout() =>
        new AboutWindow(CheckForUpdatesAsync, ShowShortcuts) { Owner = this }.ShowDialog();

    private void InfoButton_Click(object sender, RoutedEventArgs e) => ShowAbout();

    // ------------------------------------------------------------------ Everything (voidtools)

    private static readonly SolidColorBrush EverythingOrange = Freeze(new SolidColorBrush(Color.FromRgb(0xF2, 0x8C, 0x28)));
    private DispatcherTimer? _everythingTimer;
    private (EverythingState State, bool On)? _everythingShown;

    private static SolidColorBrush Freeze(SolidColorBrush b) { b.Freeze(); return b; }

    /// <summary>Keeps the magnifier in the title bar showing whether Everything is ready; a window lookup every few seconds.</summary>
    private void StartEverythingWatch()
    {
        UpdateEverythingButton();
        _everythingTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _everythingTimer.Tick += (_, _) => UpdateEverythingButton();
        _everythingTimer.Start();
    }

    /// <summary>Orange only when Everything is ready and turned on in its pane, so Find Files really uses it.</summary>
    private void UpdateEverythingButton()
    {
        EverythingState state;
        try { state = Everything.IsAvailable ? EverythingState.Ready : Everything.GetStatus().State; }
        catch { state = EverythingState.NotInstalled; }
        bool on = _settings.UseEverything;
        if (_everythingShown == (state, on)) return;
        _everythingShown = (state, on);

        string? version = null;
        try { version = Everything.GetStatus().Version; } catch { }   // only when something changed: cheap enough
        var name = version is null ? "Everything" : $"Everything {version}";
        if (state == EverythingState.Ready && on) EverythingIcon.Foreground = EverythingOrange;
        else EverythingIcon.ClearValue(TextBlock.ForegroundProperty);
        EverythingButton.ToolTip = state switch
        {
            EverythingState.Ready when on => $"{name} is running: Find Files gets names from it in milliseconds",
            EverythingState.Ready => $"{name} is running, but turned off for Find Files: click to turn it on",
            EverythingState.Loading => $"{name} is starting (reading its database)",
            EverythingState.Installed => $"{name} is installed but not running: click to start it",
            _ => "Everything is not installed: click to get it (makes Find Files much faster)",
        };
    }

    private void EverythingButton_Click(object sender, RoutedEventArgs e)
    {
        new EverythingWindow(_settings) { Owner = this }.ShowDialog();
        _everythingShown = null;
        UpdateEverythingButton();
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (WarnIfWorking("close")) e.Cancel = true;
        else SaveState();
    }

    /// <summary>Windows is shutting down or signing out: hold it while files are being worked on. Windows then asks the user.</summary>
    private void OnSessionEnding(object sender, SessionEndingCancelEventArgs e)
    {
        if (_work.Count > 0) e.Cancel = true;
    }

    /// <summary>Saves the tabs, the window position and the other settings.</summary>
    private void SaveState()
    {
        _settings.LeftTabs = LeftPanel.TabPaths.ToList();
        _settings.RightTabs = RightPanel.TabPaths.ToList();
        _settings.LeftActiveTab = LeftPanel.ActiveTabIndex;
        _settings.RightActiveTab = RightPanel.ActiveTabIndex;
        _settings.LeftPath = LeftPanel.CurrentPath;
        _settings.RightPath = RightPanel.CurrentPath;
        _settings.Maximized = WindowState == WindowState.Maximized;
        var bounds = RestoreBounds;
        if (!bounds.IsEmpty)
        {
            _settings.Left = bounds.Left;
            _settings.Top = bounds.Top;
            _settings.Width = bounds.Width;
            _settings.Height = bounds.Height;
        }
        _settings.Save();
    }
}
