using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using KreatonCommander.Commands;
using KreatonCommander.Controls;
using KreatonCommander.Dialogs;
using KreatonCommander.Models;
using KreatonCommander.Search;
using KreatonCommander.Services;
using KreatonCommander.Viewer;
using KreatonCommander.Help;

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
    private readonly CommandId[] _buttons;
    private MenuItem? _showHiddenMenu;

    private readonly OperationRunner _operations;
    private readonly UpdatePrompts _updates;

    public MainWindow()
    {
        InitializeComponent();
        _operations = new OperationRunner(this);
        _updates = new UpdatePrompts(this, VersionStatus, _operations, SaveState);
        _settings = AppSettings.Load();
        _active = LeftPanel;

        // Most used folders start each run afresh; only the pinned ones are kept
        Hotlist.ClearUnpinned(_settings);

        BuildMenu();
        _buttons = AppCommands.DefaultButtons.Select((id, i) => AppCommands.FromSetting(_settings.Buttons?.ElementAtOrDefault(i)) ?? id).ToArray();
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
        _updates.Start();
        _showHiddenMenu!.IsChecked = _settings.ShowHidden;
        foreach (var p in new[] { LeftPanel, RightPanel })
        {
            p.Operations = _operations;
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
        CommandLine.Use(_settings);
        CommandLine.CommandEntered += (_, text) => RunTypedCommand(text);
        CommandLine.Left += (_, _) => _active.FocusList();
        CommandLine.SettingsRequested += (_, _) => Execute(CommandId.Settings);
        Loaded += async (_, _) =>
        {
            StartEverythingWatch();
            var left = Task.Run(() => StartTabs(_settings.LeftTabs, _settings.LeftPath));   // a drive may be slow to answer
            var right = Task.Run(() => StartTabs(_settings.RightTabs, _settings.RightPath));
            try
            {
                await LeftPanel.InitTabsAsync(await left, _settings.LeftActiveTab);
                await RightPanel.InitTabsAsync(await right, _settings.RightActiveTab);
            }
            finally { _panelsReady = true; }
            SetActive(LeftPanel);
            LeftPanel.FocusList();
            _updates.WindowLoaded();
        };
    }

    /// <summary>False while the tabs of last time are being opened: there is no folder to work in yet.</summary>
    private bool _panelsReady;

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
        CommandLine.Folder = _active.RealFolder;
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

        var cmd = AppCommands.ForKey(key, mods, inText);
        // Alt+1 to Alt+8 click the buttons at the bottom
        if (cmd == null && mods == ModifierKeys.Alt && CommandListWindow.SlotFor(key) is int slot)
            cmd = _buttons[slot];
        if (cmd is not { } id) return;
        e.Handled = true;
        Execute(id);
    }

    private void Cmd_Click(object sender, RoutedEventArgs e) => Execute((CommandId)((FrameworkElement)sender).Tag);

    private async void Execute(CommandId id)
    {
        if (_panelsReady || id is CommandId.Exit or CommandId.Help or CommandId.About or CommandId.OpenLog) await RunAsync(id);
    }

    /// <summary>What each command does. A command missing here is a build error (CS8509).</summary>
    private Task RunAsync(CommandId id)
    {
        static Task Do(Action action) { action(); return Task.CompletedTask; }

#pragma warning disable CS8524 // a number that isn't a command: can't happen
        return id switch
        {
            CommandId.View => ViewCurrentAsync(),
            CommandId.Edit => EditCurrentAsync(),
            CommandId.Copy => CopyMoveAsync(move: false),
            CommandId.Pack => PackAsync(),
            CommandId.Move => CopyMoveAsync(move: true),
            CommandId.Rename => RenameAsync(),
            CommandId.MultiRename => MultiRenameAsync(),
            CommandId.NewFolder => NewFolderAsync(),
            CommandId.Delete => DeleteAsync(permanent: false),
            CommandId.DeletePermanent => DeleteAsync(permanent: true),
            CommandId.RemoveEmpty => RemoveEmptyFoldersAsync(),
            CommandId.Search => Do(OpenSearch),
            CommandId.SwitchPanel => Do(Other.FocusList),
            CommandId.NewTab => Do(_active.NewTab),
            CommandId.CloseTab => Do(_active.CloseTab),
            CommandId.NextTab => Do(() => _active.NextTab(1)),
            CommandId.PrevTab => Do(() => _active.NextTab(-1)),
            CommandId.Hotlist => ShowHotlistAsync(),
            CommandId.BrowseFolder => _active.BrowseFolderAsync(),
            CommandId.Filter => Do(_active.ShowFilter),
            CommandId.Sync => SyncPanelsAsync(compareOnly: false),
            CommandId.CompareFolders => SyncPanelsAsync(compareOnly: true),
            CommandId.CompareFiles => CompareFilesAsync(),
            CommandId.FolderStats => Do(ShowFolderStats),
            CommandId.DriveActive => Do(_active.OpenDriveList),
            CommandId.DriveLeft => Do(LeftPanel.OpenDriveList),
            CommandId.DriveRight => Do(RightPanel.OpenDriveList),
            CommandId.Refresh => _active.RefreshAsync(focus: true),
            CommandId.HistoryBack => _active.GoHistoryAsync(-1),
            CommandId.HistoryForward => _active.GoHistoryAsync(1),
            CommandId.ToggleHidden => SetShowHiddenAsync(!_settings.ShowHidden),
            CommandId.Swap => SwapAsync(),
            CommandId.LeftToRight => RightPanel.NavigateAsync(LeftPanel.CurrentPath, LeftPanel.CurrentItem?.Name, focus: _active == RightPanel),
            CommandId.RightToLeft => LeftPanel.NavigateAsync(RightPanel.CurrentPath, RightPanel.CurrentItem?.Name, focus: _active == LeftPanel),
            CommandId.ClipCopy => ClipboardSetAsync(cut: false),
            CommandId.ClipCut => ClipboardSetAsync(cut: true),
            CommandId.ClipPaste => PasteAsync(),
            CommandId.CopyPath => Do(CopyPathToClipboard),
            CommandId.NameToCmd => Do(() => NameToCommandLine(fullPath: false)),
            CommandId.PathToCmd => Do(() => NameToCommandLine(fullPath: true)),
            CommandId.FocusCmd => Do(CommandLine.FocusInput),
            CommandId.FocusPath => Do(_active.FocusPath),
            CommandId.ParentFolder => Do(_active.GoUp),
            CommandId.Properties => Do(ShowProperties),
            CommandId.MarkAll => Do(() => _active.MarkAll(true)),
            CommandId.UnmarkAll => Do(() => _active.MarkAll(false)),
            CommandId.MarkPattern => Do(() => _active.MarkByPattern(true)),
            CommandId.UnmarkPattern => Do(() => _active.MarkByPattern(false)),
            CommandId.InvertMarks => Do(_active.InvertMarks),
            CommandId.Explorer => Do(() => Start("explorer.exe", $"\"{_active.RealFolder}\"")),
            CommandId.Terminal => Do(() => Start(_settings.CommandShell, "", _active.RealFolder)),
            CommandId.Settings => EditSettingsAsync(),
            CommandId.NetConnect => NetworkDialogAsync(connect: true),
            CommandId.NetDisconnect => NetworkDialogAsync(connect: false),
            CommandId.NetShare => Do(ShareFolder),
            CommandId.Help => Do(ShowShortcuts),
            CommandId.CommandList => Do(ShowCommandList),
            CommandId.OpenLog => Do(OpenLog),
            CommandId.About => Do(ShowAbout),
            CommandId.Update => _updates.CheckAsync(this),
            CommandId.Exit => Do(Close),
        };
#pragma warning restore CS8524
    }

    private void OpenLog()
    {
        if (File.Exists(Log.FilePath)) new ViewerWindow(Log.FilePath).Show();
        else Warn("There is no log file yet.");
    }

    private void ShowProperties()
    {
        if (_active.CurrentItem is { IsArchiveEntry: false } it) Native.ShowProperties(it.FullPath);
    }

    /// <summary>Fills the menus in the title bar from the command table.</summary>
    private void BuildMenu()
    {
        foreach (var menu in AppCommands.Menus)
        {
            var top = new MenuItem { Header = menu.Header };
            foreach (var c in menu.Items)
            {
                if (c == null) { top.Items.Add(new Separator()); continue; }
                var item = new MenuItem { Header = c.Header, InputGestureText = c.Keys, Tag = c.Id, IsCheckable = c.Checkable, ToolTip = c.Tip };
                item.Click += Cmd_Click;
                top.Items.Add(item);
                if (c.Id == CommandId.ToggleHidden) _showHiddenMenu = item;
            }
            MainMenu.Items.Add(top);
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

    private async Task ViewCurrentAsync()
    {
        if (_active.CurrentItem is not { IsDirectory: false } it) return;
        var path = (await _active.ExtractForUseAsync([it])).FirstOrDefault();
        if (path != null) new ViewerWindow(path).Show();
    }

    private async Task EditCurrentAsync()
    {
        if (_active.CurrentItem is not { IsDirectory: false } it) return;
        var path = (await _active.ExtractForUseAsync([it])).FirstOrDefault(); // archive entries: a temporary copy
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
    private async Task ShowHotlistAsync()
    {
        var panel = _active;
        // A folder on a drive that doesn't answer in time is shown as not available, instead of keeping the list waiting
        var folders = _settings.PinnedFolders.Select(p => p.Path).Concat(_settings.FolderVisits.Select(v => v.Path)).ToList();
        var there = await DiskCheck.ReachableAsync(folders, TimeSpan.FromMilliseconds(700));
        if (OwnedWindows.OfType<HotlistWindow>().Any()) return;   // Ctrl+D pressed twice
        var list = new HotlistWindow(_settings,
            there.Contains,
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

        if (_active.InArchive)
        {
            var archive = _active.ArchiveFile!;
            var inner = _active.ArchiveInner;
            var entries = items.Select(i => i.EntryName!).ToList();
            await _operations.RunFilesAsync("Extracting", (op, ct) => op.ExtractFromArchive(archive, entries, inner, fullTarget, ct));
        }
        else
        {
            var sources = items.Select(i => i.FullPath).ToList();
            await _operations.RunFilesAsync(move ? "Moving" : "Copying",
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
        await _operations.RunFilesAsync(e.Move ? "Moving" : "Copying", (op, ct) => op.CopyOrMove(files, folder, e.Move, ct));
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
        await _operations.RunFilesAsync("Deleting", (op, ct) => op.Delete(paths, !permanent, ct));
        return true;
    }

    /// <summary>For the search window: the folder F5 would suggest (the other panel's).</summary>
    private string DefaultTarget() => AsFolderTarget(Other.InArchive ? Other.RealFolder : Other.CurrentPath);

    /// <summary>For the search window: copy or move the planned pairs with progress, then refresh the panels.</summary>
    /// Returns how many identical files were skipped.
    private async Task<int> CopyFromSearchAsync(IReadOnlyList<TransferItem> items, string target, TransferOptions options)
    {
        int skipped = 0;
        await _operations.RunFilesAsync(options.Move ? "Moving" : "Copying", (op, ct) =>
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
        if (await _operations.RunAsync("Comparing folders", (dlg, progress) => sync.Compare(progress, dlg.Token), "Comparing failed: ")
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
        await _operations.RunFilesAsync("Synchronizing", (op, ct) => op.Synchronize(sync, recycle, ct));
        await RefreshBothAsync();
    }

    /// <summary>Compares the file selected in the left panel with the one selected in the right panel.</summary>
    private async Task CompareFilesAsync()
    {
        var left = SingleFile(LeftPanel, "left");
        if (left == null) return;
        var right = SingleFile(RightPanel, "right");
        if (right == null) return;

        // Files inside a zip are extracted to a temporary folder first
        var leftPath = (await LeftPanel.ExtractForUseAsync([left])).FirstOrDefault();
        if (leftPath == null) return;
        var rightPath = (await RightPanel.ExtractForUseAsync([right])).FirstOrDefault();
        if (rightPath == null) return;
        new CompareWindow(leftPath, rightPath, left.FullPath, right.FullPath) { Owner = this }.Show();
    }

    /// <summary>
    /// Charts of the marked folders, or of the folder under the cursor. On a file or "..", of the folder the panel shows.
    /// </summary>
    private void ShowFolderStats()
    {
        if (_active.InArchive)
        {
            Warn("Folder statistics don't work inside a zip file. Copy the files out first (F5).");
            return;
        }
        var folders = _active.GetSelectedOrCurrent().Where(i => i.IsDirectory).Select(i => i.FullPath).ToList();
        if (folders.Count == 0) folders.Add(_active.CurrentPath);
        new FolderStatsWindow(folders) { Owner = this }.Show();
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

        List<string> unreadable = [];
        var result = await _operations.RunAsync(gzip ? "Packing into .gz" : "Packing into .zip", (dlg, progress) =>
        {
            if (gzip) Packer.CreateGZip(items[0], target, level, progress, dlg.Token);
            else unreadable = Packer.CreateZip(target, items, level, progress, dlg.Token);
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
            if (unreadable.Count > 0)
            {
                var shown = string.Join("\n", unreadable.Take(10));
                if (unreadable.Count > 10) shown += $"\n... and {unreadable.Count - 10} more";
                Warn($"{Path.GetFileName(target)} is not complete. Windows denied access to {unreadable.Count} folder(s), " +
                     $"so they are empty in the zip:\n\n{shown}\n\nKeep the originals of these folders.");
            }
        }
        else await RefreshBothAsync();
    }

    private async Task RefreshBothAsync()
    {
        await Other.RefreshAsync(focus: false);
        await _active.RefreshAsync(focus: true);
    }

    // ------------------------------------------------------------------ clipboard

    private async Task ClipboardSetAsync(bool cut)
    {
        var items = _active.GetSelectedOrCurrent();
        if (items.Count == 0) return;
        if (cut && WarnIfArchive(_active)) return;
        var paths = await _active.ExtractForUseAsync(items);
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
        await _operations.RunFilesAsync(move ? "Moving" : "Copying", (op, ct) => op.CopyOrMove(files, target, move, ct));
        if (move) Clipboard.Clear();
        await RefreshBothAsync();
    }

    // ------------------------------------------------------------------ misc commands

    private async Task SetShowHiddenAsync(bool show)
    {
        _settings.ShowHidden = show;
        _showHiddenMenu!.IsChecked = show;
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
        CommandLine.ShowShell();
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
        CommandLine.Insert(items.Select(i => fullPath ? i.FullPath : i.Name), focus: false);
    }

    /// <summary>A command typed in the command line: "cd" opens a folder in the active panel, the rest goes to the shell.</summary>
    private void RunTypedCommand(string text)
    {
        if (!_panelsReady) return;
        if (CommandText.ChangeFolder(text) is { } folder)
        {
            if (folder.Length > 0) _ = _active.NavigateAsync(Path.Combine(_active.RealFolder, folder), focus: true);
            return;
        }
        Start(_settings.CommandShell, CommandText.ShellArguments(_settings.CommandArguments, text), _active.RealFolder);
        _active.FocusList();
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
        if (!_updates.OfferReady()) Execute(CommandId.About);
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
        var list = new CommandListWindow(_buttons, () =>
        {
            _settings.Buttons = [.. _buttons.Select(b => b.ToString())];
            UpdateButtons();
        }) { Owner = this };
        list.ShowDialog();
        _active.FocusList();
        if (list.RunCommand is { } cmd) Execute(cmd);
    }

    /// <summary>Draws the eight buttons at the bottom: a blue numbered dot at the top left, then key and name.</summary>
    private void UpdateButtons()
    {
        ButtonBar.Children.Clear();
        for (int i = 0; i < _buttons.Length; i++)
        {
            var c = AppCommands.Get(_buttons[i]);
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
            text.Children.Add(new TextBlock { Text = c.Name, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis });
            if (c.MainKey.Length > 0)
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
                ToolTip = $"{c.Name} ({(c.Keys.Length > 0 ? c.Keys + ", " : "")}Alt+{i + 1})" +
                          "\nF12 puts another command on this button.",
            };
            button.Click += Cmd_Click;
            ButtonBar.Children.Add(button);
        }
    }

    private void ShowAbout() =>
        new AboutWindow(_updates.CheckAsync, ShowShortcuts) { Owner = this }.ShowDialog();

    private void InfoButton_Click(object sender, RoutedEventArgs e) => ShowAbout();

    // ------------------------------------------------------------------ Everything (voidtools)

    private static readonly SolidColorBrush EverythingOrange = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xC0, 0x61)));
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
        if (_operations.WarnIfWorking("close")) e.Cancel = true;
        else SaveState();
    }

    /// <summary>Windows is shutting down or signing out: hold it while files are being worked on. Windows then asks the user.</summary>
    private void OnSessionEnding(object sender, SessionEndingCancelEventArgs e)
    {
        if (_operations.Busy) e.Cancel = true;
    }

    /// <summary>Saves the tabs, the window position and the other settings.</summary>
    private void SaveState()
    {
        if (_panelsReady)   // or closing right after the start would lose the tabs
        {
            _settings.LeftTabs = LeftPanel.TabPaths.ToList();
            _settings.RightTabs = RightPanel.TabPaths.ToList();
            _settings.LeftActiveTab = LeftPanel.ActiveTabIndex;
            _settings.RightActiveTab = RightPanel.ActiveTabIndex;
            _settings.LeftPath = LeftPanel.CurrentPath;
            _settings.RightPath = RightPanel.CurrentPath;
        }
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
