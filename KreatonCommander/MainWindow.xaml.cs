using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KreatonCommander.Controls;
using KreatonCommander.Dialogs;
using KreatonCommander.Models;
using KreatonCommander.Search;
using KreatonCommander.Services;
using KreatonCommander.Viewer;

namespace KreatonCommander;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private FilePanel _active;
    private SearchWindow? _search;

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

        ShowHiddenMenu.IsChecked = _settings.ShowHidden;
        foreach (var p in new[] { LeftPanel, RightPanel })
        {
            p.ShowHidden = _settings.ShowHidden;
            p.PanelActivated += (s, _) => SetActive((FilePanel)s!);
            p.PathChanged += (s, _) => { if (s == _active) UpdateCmdPath(); };
            p.CommandRequested += (_, cmd) => Execute(cmd);
        }

        Loaded += async (_, _) =>
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            await LeftPanel.NavigateAsync(ValidOr(_settings.LeftPath, home), focus: false);
            await RightPanel.NavigateAsync(ValidOr(_settings.RightPath, home), focus: false);
            SetActive(LeftPanel);
            LeftPanel.FocusList();
        };
    }

    private static string ValidOr(string? path, string fallback) =>
        !string.IsNullOrEmpty(path) && Directory.Exists(path) ? path : fallback;

    private FilePanel Other => _active == LeftPanel ? RightPanel : LeftPanel;

    private void SetActive(FilePanel panel)
    {
        _active = panel;
        LeftPanel.IsActive = panel == LeftPanel;
        RightPanel.IsActive = panel == RightPanel;
        UpdateCmdPath();
    }

    private void UpdateCmdPath() => CmdPathText.Text = _active.CurrentPath + ">";

    // ------------------------------------------------------------------ keyboard

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
        bool inText = Keyboard.FocusedElement is TextBox;
        const ModifierKeys none = ModifierKeys.None;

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
            case "DriveLeft": LeftPanel.OpenDriveList(); break;
            case "DriveRight": RightPanel.OpenDriveList(); break;
            case "Refresh": await _active.RefreshAsync(focus: true); break;
            case "ToggleHidden": await ToggleHiddenAsync(); break;
            case "Swap": await SwapAsync(); break;
            case "SameFolder": await Other.NavigateAsync(_active.CurrentPath, _active.CurrentItem?.Name, focus: false); break;
            case "ClipCopy": ClipboardSet(cut: false); break;
            case "ClipCut": ClipboardSet(cut: true); break;
            case "ClipPaste": await PasteAsync(); break;
            case "NameToCmd": NameToCommandLine(); break;
            case "Properties": if (_active.CurrentItem is { } it) Native.ShowProperties(it.FullPath); break;
            case "MarkAll": _active.MarkAll(true); break;
            case "UnmarkAll": _active.MarkAll(false); break;
            case "MarkPattern": _active.MarkByPattern(true); break;
            case "UnmarkPattern": _active.MarkByPattern(false); break;
            case "InvertMarks": _active.InvertMarks(); break;
            case "Explorer": Start("explorer.exe", $"\"{_active.CurrentPath}\""); break;
            case "Cmd": Start("cmd.exe", "", _active.CurrentPath); break;
            case "Help": ShowHelp(); break;
            case "Exit": Close(); break;
        }
    }

    // ------------------------------------------------------------------ view / edit / search

    private void ViewCurrent()
    {
        if (_active.CurrentItem is { IsDirectory: false } it)
            new ViewerWindow(it.FullPath).Show();
    }

    private void EditCurrent()
    {
        if (_active.CurrentItem is { IsDirectory: false } it)
            Start(_settings.Editor, $"\"{it.FullPath}\"", _active.CurrentPath);
    }

    private void OpenSearch()
    {
        if (_search is { IsLoaded: true })
        {
            _search.SetFolder(_active.CurrentPath);
            _search.Activate();
            return;
        }
        _search = new SearchWindow(_active.CurrentPath, GoToFile, path => new ViewerWindow(path).Show()) { Owner = this };
        _search.Show();
    }

    private async void GoToFile(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (dir == null) return;
        Activate();
        await _active.NavigateAsync(dir, Path.GetFileName(path), focus: true);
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
        string verb = move ? "Move" : "Copy";
        var target = InputDialog.Ask(this, verb, $"{verb} {Describe(items)} to:",
            Path.TrimEndingDirectorySeparator(Other.CurrentPath) + Path.DirectorySeparatorChar);
        if (string.IsNullOrWhiteSpace(target)) return;

        string fullTarget;
        try { fullTarget = Path.GetFullPath(Path.Combine(_active.CurrentPath, target.Trim().Trim('"'))); }
        catch (Exception ex) { Warn(ex.Message); return; }

        var sources = items.Select(i => i.FullPath).ToList();
        await RunWithProgressAsync(move ? "Moving" : "Copying",
            (op, ct) => op.CopyOrMove(sources, fullTarget, move, ct));
        _active.MarkAll(false);
        await RefreshBothAsync();
    }

    private async Task DeleteAsync(bool permanent)
    {
        var items = _active.GetSelectedOrCurrent();
        if (items.Count == 0) return;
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
        if (_active.CurrentItem is not { IsParent: false } it) return;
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
        var files = new StringCollection();
        files.AddRange(items.Select(i => i.FullPath).ToArray());
        var data = new DataObject();
        data.SetFileDropList(files);
        // 2 = DROPEFFECT_MOVE, 5 = COPY|LINK (what Explorer uses for copy)
        data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(cut ? 2 : 5)));
        Clipboard.SetDataObject(data, copy: true);
    }

    private async Task PasteAsync()
    {
        if (!Clipboard.ContainsFileDropList()) return;
        var files = Clipboard.GetFileDropList().Cast<string>().ToList();
        bool move = Clipboard.GetData("Preferred DropEffect") is MemoryStream ms &&
                    ms.Length >= 4 && (BitConverter.ToInt32(ms.ToArray(), 0) & 2) != 0;
        var target = _active.CurrentPath;
        await RunWithProgressAsync(move ? "Moving" : "Copying",
            (op, ct) => op.CopyOrMove(files, target + Path.DirectorySeparatorChar, move, ct));
        if (move) Clipboard.Clear();
        await RefreshBothAsync();
    }

    // ------------------------------------------------------------------ misc commands

    private async Task ToggleHiddenAsync()
    {
        _settings.ShowHidden = !_settings.ShowHidden;
        ShowHiddenMenu.IsChecked = _settings.ShowHidden;
        LeftPanel.ShowHidden = RightPanel.ShowHidden = _settings.ShowHidden;
        await RefreshBothAsync();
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
                _ = _active.NavigateAsync(Path.Combine(_active.CurrentPath, Environment.ExpandEnvironmentVariables(arg)), focus: true);
        }
        else
        {
            // /k keeps the console open so output stays visible.
            Start("cmd.exe", "/k " + text, _active.CurrentPath);
            _active.FocusList();
        }
        CmdBox.Clear();
    }

    private void Start(string file, string args, string? workingDir = null)
    {
        try
        {
            Process.Start(new ProcessStartInfo(file, args)
            {
                UseShellExecute = true,
                WorkingDirectory = workingDir ?? _active.CurrentPath
            });
        }
        catch (Exception ex) { Warn(ex.Message); }
    }

    private void Warn(string message) =>
        MessageBox.Show(this, message, "Kreaton Commander", MessageBoxButton.OK, MessageBoxImage.Warning);

    private void ShowHelp() => MessageBox.Show(this, """
        Panels
          Tab                  switch panel
          Enter / Backspace    open / parent folder (also Ctrl+PgDn / Ctrl+PgUp)
          Letters              jump to file (type-ahead)
          Insert, Shift+Up/Dn  mark and move
          Space                mark (folders: calculate size)
          Ctrl+click           mark with mouse
          Ctrl+A / Ctrl+D      mark all / unmark all
          Num + / Num - / *    mark / unmark by pattern / invert
          Alt+F1 / Alt+F2      drive list left / right

        Files
          F3 view   F4 edit   F5 copy   F6 move   Shift+F6 / F2 rename
          F7 new folder   F8 / Del delete   Shift+F8 / Shift+Del delete permanently
          Ctrl+C / Ctrl+X / Ctrl+V  clipboard   Alt+Enter properties

        Commands
          Alt+F7 search    Ctrl+R refresh    Ctrl+H hidden files
          Ctrl+U swap panels    Ctrl+. other panel = this folder
          Ctrl+Enter  file name to command line

        Viewer:  1 text, 3 hex, W wrap, Ctrl+F find, F3 next, N/P next/prev file, Esc close
        """, "Keyboard shortcuts");

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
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
