using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using KreatonCommander.Controls;
using KreatonCommander.Dialogs;
using KreatonCommander.Models;
using KreatonCommander.Search;
using KreatonCommander.Services;
using KreatonCommander.Viewer;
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

    // Pre-release builds (0.0.1-alfa) follow GitHub pre-releases; stable builds only stable releases.
    private readonly UpdateManager _updateManager =
        new(new GithubSource(BuildInfo.RepoUrl, accessToken: null, prerelease: BuildInfo.IsPreRelease));

    public MainWindow()
    {
        InitializeComponent();
        _settings = AppSettings.Load();
        _active = LeftPanel;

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

        VersionStatus.Text = "v" + BuildInfo.Version;
        VersionStatus.ToolTip = BuildInfo.Display;
        ShowHiddenMenu.IsChecked = _settings.ShowHidden;
        foreach (var p in new[] { LeftPanel, RightPanel })
        {
            p.ShowHidden = _settings.ShowHidden;
            p.PanelActivated += (s, _) => SetActive((FilePanel)s!);
            p.PathChanged += (s, _) => { if (s == _active) UpdateCmdPath(); };
            p.Navigated += (_, path) => _settings.RecordVisit(path);
            p.CommandRequested += (s, cmd) => { SetActive((FilePanel)s!); Execute(cmd); };
            p.FilesDropped += OnFilesDropped;
        }

        Loaded += async (_, _) =>
        {
            await LeftPanel.InitTabsAsync(StartTabs(_settings.LeftTabs, _settings.LeftPath), _settings.LeftActiveTab);
            await RightPanel.InitTabsAsync(StartTabs(_settings.RightTabs, _settings.RightPath), _settings.RightActiveTab);
            SetActive(LeftPanel);
            LeftPanel.FocusList();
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
        HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // Owner-drawn shell submenus ("Send to", "Open with") need their messages forwarded.
        if (ShellContextMenu.HandleWindowMessage(msg, wParam, lParam, out var result))
        {
            handled = true;
            return result;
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

    private void UpdateCmdPath() => CmdPathText.Text = _active.RealFolder + ">";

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
            (Key.F3, none) => "View",
            (Key.F4, none) => "Edit",
            (Key.F5, none) => "Copy",
            (Key.F6, none) => "Move",
            (Key.F6, ModifierKeys.Shift) => "Rename",
            (Key.F2, none) when !inText => "Rename",
            (Key.F7, none) => "NewFolder",
            (Key.F7, ModifierKeys.Alt) => "Search",
            (Key.F8, none) => "Delete",
            (Key.F8, ModifierKeys.Shift) => "DeletePermanent",
            (Key.Delete, none) when !inText => "Delete",
            (Key.Delete, ModifierKeys.Shift) when !inText => "DeletePermanent",
            (Key.Tab, none) when !inText => "SwitchPanel",
            (Key.Tab, ModifierKeys.Control) => "NextTab",
            (Key.Tab, ctrlShift) => "PrevTab",
            (Key.T, ModifierKeys.Control) => "NewTab",
            (Key.W, ModifierKeys.Control) => "CloseTab",
            (Key.D, ModifierKeys.Control) => "Hotlist",
            (Key.F1, ModifierKeys.Alt) => "DriveLeft",
            (Key.F2, ModifierKeys.Alt) => "DriveRight",
            (Key.R, ModifierKeys.Control) => "Refresh",
            (Key.H, ModifierKeys.Control) => "ToggleHidden",
            (Key.U, ModifierKeys.Control) => "Swap",
            (Key.OemPeriod, ModifierKeys.Control) => "SameFolder",
            (Key.C, ModifierKeys.Control) when !inText => "ClipCopy",
            (Key.X, ModifierKeys.Control) when !inText => "ClipCut",
            (Key.V, ModifierKeys.Control) when !inText => "ClipPaste",
            (Key.Enter, ModifierKeys.Control) when !inText => "NameToCmd",
            (Key.Enter, ModifierKeys.Alt) when !inText => "Properties",
            _ => null
        };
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
            case "Move": await CopyMoveAsync(move: true); break;
            case "Rename": await RenameAsync(); break;
            case "NewFolder": await NewFolderAsync(); break;
            case "Delete": await DeleteAsync(permanent: false); break;
            case "DeletePermanent": await DeleteAsync(permanent: true); break;
            case "Search": OpenSearch(); break;
            case "SwitchPanel": Other.FocusList(); break;
            case "NewTab": _active.NewTab(); break;
            case "CloseTab": _active.CloseTab(); break;
            case "NextTab": _active.NextTab(1); break;
            case "PrevTab": _active.NextTab(-1); break;
            case "Hotlist": ShowHotlist(); break;
            case "DriveLeft": LeftPanel.OpenDriveList(); break;
            case "DriveRight": RightPanel.OpenDriveList(); break;
            case "Refresh": await _active.RefreshAsync(focus: true); break;
            case "ToggleHidden": await SetShowHiddenAsync(!_settings.ShowHidden); break;
            case "Swap": await SwapAsync(); break;
            case "SameFolder": await Other.NavigateAsync(_active.CurrentPath, _active.CurrentItem?.Name, focus: false); break;
            case "ClipCopy": ClipboardSet(cut: false); break;
            case "ClipCut": ClipboardSet(cut: true); break;
            case "ClipPaste": await PasteAsync(); break;
            case "NameToCmd": NameToCommandLine(); break;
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
            case "Help": ShowHelp(); break;
            case "About": new AboutWindow { Owner = this }.ShowDialog(); break;
            case "Update": await CheckForUpdatesAsync(); break;
            case "Exit": Close(); break;
        }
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
        _search = new SearchWindow(_active.RealFolder, GoToFile, path => new ViewerWindow(path).Show()) { Owner = this };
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

    private void ShowHotlist()
    {
        var menu = new ContextMenu
        {
            PlacementTarget = _active,
            Placement = PlacementMode.Relative,
            HorizontalOffset = 30,
            VerticalOffset = 60
        };
        var folders = _settings.MostUsed(10)
            .Where(f => Directory.Exists(f.Path) || Archive.TrySplit(f.Path, out _, out _))
            .ToList();
        if (folders.Count == 0)
            menu.Items.Add(new MenuItem { Header = "(no folders visited yet)", IsEnabled = false });

        for (int i = 0; i < folders.Count; i++)
        {
            var folder = folders[i];
            var key = i == 9 ? "0" : (i + 1).ToString();
            var item = new MenuItem
            {
                // "_1" makes the digit an access key; a literal underscore in a path is doubled.
                Header = $"_{key}   {folder.Path.Replace("_", "__")}",
                InputGestureText = $"{folder.Count}x"
            };
            item.Click += async (_, _) => await _active.NavigateAsync(folder.Path, focus: true);
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var clear = new MenuItem { Header = "_Clear list" };
        clear.Click += (_, _) => { _settings.FolderVisits.Clear(); _settings.Save(); };
        menu.Items.Add(clear);
        menu.Closed += (_, _) => _active.FocusList();
        menu.IsOpen = true;
        if (menu.Items[0] is MenuItem first) first.Focus();
    }

    // ------------------------------------------------------------------ file operations

    private static string Describe(IReadOnlyList<FileItem> items)
    {
        if (items.Count == 1) return $"\"{items[0].Name}\"";
        int dirs = items.Count(i => i.IsDirectory);
        int files = items.Count - dirs;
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
        var msg = permanent
            ? $"Permanently delete {Describe(items)}?\n\nThis cannot be undone."
            : $"Delete {Describe(items)} (to the Recycle Bin)?";
        if (MessageBox.Show(this, msg, "Delete", MessageBoxButton.YesNo,
                permanent ? MessageBoxImage.Warning : MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        var paths = items.Select(i => i.FullPath).ToList();
        await RunWithProgressAsync("Deleting", (op, ct) => op.Delete(paths, !permanent, ct));
        await RefreshBothAsync();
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

    private async Task RunWithProgressAsync(string title, Action<FileOperations, CancellationToken> work)
    {
        var dlg = new ProgressDialog(title) { Owner = this };
        var progress = new Progress<OpProgress>(dlg.Report);
        var op = new FileOperations(progress,
            (src, dst) => Dispatcher.Invoke(() => OverwriteDialog.Ask(dlg, src, dst)));
        IsEnabled = false;
        dlg.Show();
        bool cancelled = false;
        try
        {
            await Task.Run(() => work(op, dlg.Token));
        }
        catch (OperationCanceledException) { cancelled = true; }
        catch (Exception ex) { Warn(ex.Message); }
        finally
        {
            dlg.Finish();
            IsEnabled = true;
            Activate();
        }

        if (op.Errors.Count > 0)
        {
            var shown = string.Join("\n", op.Errors.Take(15));
            if (op.Errors.Count > 15) shown += $"\n... and {op.Errors.Count - 15} more";
            Warn($"{title} finished with {op.Errors.Count} problem(s):\n\n{shown}");
        }
        else if (cancelled)
        {
            Warn($"{title} was cancelled.");
        }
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
        if (!SettingsDialog.Edit(this, _settings)) return;
        if (hidden != _settings.ShowHidden) await SetShowHiddenAsync(_settings.ShowHidden);
        _active.FocusList();
    }

    private async Task SwapAsync()
    {
        string l = LeftPanel.CurrentPath, r = RightPanel.CurrentPath;
        await LeftPanel.NavigateAsync(r, focus: _active == LeftPanel);
        await RightPanel.NavigateAsync(l, focus: _active == RightPanel);
    }

    private void NameToCommandLine()
    {
        if (_active.CurrentItem is not { IsParent: false } it) return;
        var name = it.Name.Contains(' ') ? $"\"{it.Name}\"" : it.Name;
        CmdBox.Text = (CmdBox.Text.Length > 0 && !CmdBox.Text.EndsWith(' ') ? CmdBox.Text + " " : CmdBox.Text) + name + " ";
    }

    private void CmdBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            CmdBox.Clear();
            _active.FocusList();
            e.Handled = true;
            return;
        }
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        var text = CmdBox.Text.Trim();
        if (text.Length == 0) return;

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
        CmdBox.Clear();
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

    private void VersionStatus_Click(object sender, MouseButtonEventArgs e) => Execute("About");

    private async Task CheckForUpdatesAsync()
    {
        if (!_updateManager.IsInstalled)
        {
            MessageBox.Show(this, "Updates are only available in the installed app.", "Update Check",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        try
        {
            var newVersion = await _updateManager.CheckForUpdatesAsync();
            if (newVersion == null)
            {
                MessageBox.Show(this, "No updates available.", "Update Check", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var confirm = MessageBox.Show(this,
                $"A new version ({newVersion.TargetFullRelease.Version}) is available. Do you want to download and install it now?",
                "Update Available", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            await _updateManager.DownloadUpdatesAsync(newVersion);
            Window_Closing(this, new CancelEventArgs()); // save tabs and window position first
            _updateManager.ApplyUpdatesAndRestart(newVersion);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Update failed: {ex.Message}", "Update Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Warn(string message) =>
        MessageBox.Show(this, message, "Kreaton Commander", MessageBoxButton.OK, MessageBoxImage.Warning);

    private void ShowHelp() => MessageBox.Show(this, """
        Panels
          Tab                  switch panel
          Enter / Backspace    open / parent folder (also Ctrl+PgDn / Ctrl+PgUp)
          Shift+Enter          open with Windows (e.g. a zip in its default app)
          Letters              jump to file (type-ahead)
          Insert, Shift+Up/Dn  mark and move
          Space                mark (folders: calculate size)
          Ctrl+click           mark with mouse
          Ctrl+A / Ctrl+Shift+A  mark all / unmark all
          Num + / Num - / *    mark / unmark by pattern / invert
          Alt+F1 / Alt+F2      drive list left / right
          Right-click / Apps   Windows context menu

        Tabs
          Ctrl+T new   Ctrl+W close   Ctrl+Tab / Ctrl+Shift+Tab switch   middle-click closes

        Files
          F3 view   F4 edit   F5 copy   F6 move   Shift+F6 / F2 rename
          F7 new folder   F8 / Del delete   Shift+F8 / Shift+Del delete permanently
          Ctrl+C / Ctrl+X / Ctrl+V  clipboard   Alt+Enter properties
          Copy into the same folder makes "name - copy 01"
          Zip files open like folders (read-only): view, copy out, drag out

        Drag and drop
          Between panels: copy, hold Shift to move. Drop on a folder row to target it.
          From Explorer: opens the dropped folder; hold Ctrl to copy or Shift to move here.

        Commands
          Ctrl+D most used folders   Alt+F7 search   Ctrl+R refresh   Ctrl+H hidden files
          Ctrl+U swap panels    Ctrl+. other panel = this folder
          Ctrl+Enter  file name to command line (runs in PowerShell; see Settings)

        Viewer:  1 text, 3 hex, W wrap, Ctrl+F find, F3 next, N/P next/prev file, Esc close
        """, "Keyboard shortcuts");

    private void Window_Closing(object? sender, CancelEventArgs e)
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
