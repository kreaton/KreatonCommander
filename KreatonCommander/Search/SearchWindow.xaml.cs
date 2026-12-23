using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using KreatonCommander.Services;

namespace KreatonCommander.Search;

/// <summary>Alt+F7: find files by name, optionally containing text.</summary>
public partial class SearchWindow : Window
{
    private readonly Action<string> _goTo;
    private readonly Action<string> _view;
    private readonly Func<Window, IReadOnlyList<DeleteTarget>, bool, Task<bool>> _delete;
    private readonly Func<string> _defaultTarget;
    private readonly Func<IReadOnlyList<TransferItem>, string, TransferOptions, Task<int>> _copy;
    private readonly Func<Window, IReadOnlyList<(string Path, bool IsDirectory)>, Task<IReadOnlyList<(string OldPath, string NewPath)>?>> _rename;
    private readonly AppSettings _settings;
    private readonly ObservableCollection<SearchResult> _results = [];
    private readonly ConcurrentQueue<SearchResult> _pending = new();
    private readonly DispatcherTimer _flushTimer;
    private readonly Stopwatch _clock = new();
    private CancellationTokenSource? _cts;
    private FileSearch? _search;

    public SearchWindow(string folder, Action<string> goTo, Action<string> view,
        Func<Window, IReadOnlyList<DeleteTarget>, bool, Task<bool>> delete,
        Func<string> defaultTarget, Func<IReadOnlyList<TransferItem>, string, TransferOptions, Task<int>> copy,
        Func<Window, IReadOnlyList<(string Path, bool IsDirectory)>, Task<IReadOnlyList<(string OldPath, string NewPath)>?>> rename,
        AppSettings settings)
    {
        InitializeComponent();
        _goTo = goTo;
        _view = view;
        _delete = delete;
        _defaultTarget = defaultTarget;
        _copy = copy;
        _rename = rename;
        _settings = settings;
        PatternBox.ItemsSource = _settings.SearchHistory.ToList();
        if (_settings.SearchHistory.Count > 0) PatternBox.Text = _settings.SearchHistory[0];
        FolderBox.Text = folder;
        // Suggested dates: the last year. Only used when Date between is ticked (or the dates are changed).
        FromDate.SelectedDate = DateTime.Today.AddYears(-1);
        ToDate.SelectedDate = DateTime.Today;
        _prefilled = true;
        ResultsGrid.ItemsSource = _results;
        _flushTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _flushTimer.Tick += (_, _) => Flush();
        Loaded += (_, _) =>
        {
            // The typing part of the editable list: focus it with the text selected, so typing replaces it
            if (PatternBox.Template.FindName("PART_EditableTextBox", PatternBox) is TextBox box) { box.Focus(); box.SelectAll(); }
            else PatternBox.Focus();
        };
    }

    public void SetFolder(string folder)
    {
        if (_cts == null) FolderBox.Text = folder;
    }

    // ------------------------------------------------------------------ advanced

    // Filling in a criterion ticks it; clearing it unticks it
    private void Date_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (!_prefilled) return;   // the suggested dates don't switch the criterion on
        DateCheck.IsChecked = FromDate.SelectedDate != null || ToDate.SelectedDate != null;
    }

    private bool _prefilled;

    private void Age_Changed(object sender, TextChangedEventArgs e) =>
        AgeCheck.IsChecked = AgeBox.Text.Trim().Length > 0;

    private void Size_Changed(object sender, TextChangedEventArgs e) =>
        SizeCheck.IsChecked = MinSizeBox.Text.Trim().Length > 0 || MaxSizeBox.Text.Trim().Length > 0;

    /// <summary>While the section is folded away, its header says which criteria are still on.</summary>
    private void Advanced_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return;   // events from controls while the window is still being built
        var on = new List<string>();
        if (DateCheck.IsChecked == true) on.Add("date");
        if (AgeCheck.IsChecked == true) on.Add("age");
        if (SizeCheck.IsChecked == true) on.Add("size");
        if (EmptyCheck.IsChecked == true) on.Add("empty folders");
        if (DuplicateCheck.IsChecked == true) on.Add("duplicates");
        AdvancedSummary.Text = !AdvancedExpander.IsExpanded && on.Count > 0 ? "   (on: " + string.Join(", ", on) + ")" : "";
    }

    private static bool TryParseNumber(string text, out double value) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out value) ||
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    /// <summary>Reads the advanced criteria. Returns null and shows why when something can't be read.</summary>
    private SearchFilter? ReadFilter()
    {
        DateTime? from = null, to = null;
        long? min = null, max = null;

        if (DateCheck.IsChecked == true)
        {
            // Whole days in local time: "to" includes that day
            from = FromDate.SelectedDate?.Date.ToUniversalTime();
            to = ToDate.SelectedDate?.Date.AddDays(1).ToUniversalTime();
            if (from >= to) { StatusText.Text = "The first date must not be after the second."; return null; }
        }

        if (AgeCheck.IsChecked == true)
        {
            if (!TryParseNumber(AgeBox.Text, out var n) || n < 0)
            {
                StatusText.Text = "Enter the age as a number, e.g. 30.";
                return null;
            }
            var now = DateTime.Now;
            var limit = AgeUnit.SelectedIndex switch
            {
                0 => now.AddMinutes(-n),
                1 => now.AddHours(-n),
                3 => now.AddDays(-7 * n),
                4 => now.AddMonths(-(int)Math.Round(n)),
                5 => now.AddYears(-(int)Math.Round(n)),
                _ => now.AddDays(-n),
            };
            var utc = limit.ToUniversalTime();
            if (AgeDirection.SelectedIndex == 0) to = to is { } t && t < utc ? t : utc;          // older than
            else from = from is { } f && f > utc ? f : utc;                                      // newer than
        }

        if (SizeCheck.IsChecked == true)
        {
            long unit = SizeUnit.SelectedIndex switch { 0 => 1, 2 => 1L << 20, 3 => 1L << 30, _ => 1L << 10 };
            foreach (var (box, isMin) in new[] { (MinSizeBox, true), (MaxSizeBox, false) })
            {
                if (box.Text.Trim().Length == 0) continue;
                if (!TryParseNumber(box.Text, out var v) || v < 0)
                {
                    StatusText.Text = "Enter the sizes as numbers, e.g. 1,5 or 200.";
                    return null;
                }
                var bytes = (long)Math.Round(v * unit);
                if (isMin) min = bytes; else max = bytes;
            }
            if (min > max) { StatusText.Text = "The smallest size must not be larger than the largest."; return null; }
        }

        if (from >= to) { StatusText.Text = "No date fits both the dates and the age."; return null; }
        return new SearchFilter(from, to, min, max);
    }

    // ------------------------------------------------------------------ search

    private async Task StartSearchAsync()
    {
        if (_cts != null) return;

        var patterns = Wildcard.ParsePatterns(PatternBox.Text, wrapBareWords: true);
        RememberPattern(PatternBox.Text);
        var folders = FolderBox.Text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Environment.ExpandEnvironmentVariables).ToArray();
        if (folders.Length == 0) { StatusText.Text = "Enter a folder to search in."; return; }
        if (ReadFilter() is not { } filter) return;
        bool emptyFolders = EmptyCheck.IsChecked == true;
        if (emptyFolders && FindTextBox.Text.Length > 0) { StatusText.Text = "Empty folders contain no text: clear Find text, or untick Empty folders only."; return; }
        if (emptyFolders && SizeCheck.IsChecked == true) { StatusText.Text = "A size finds files only: untick Size between, or Empty folders only."; return; }
        bool duplicates = DuplicateCheck.IsChecked == true;
        if (duplicates && emptyFolders) { StatusText.Text = "Untick either Empty folders only or Duplicate files only."; return; }
        if (duplicates && FindTextBox.Text.Length > 0) { StatusText.Text = "Duplicates are found by content: clear Find text, or untick Duplicate files only."; return; }

        Func<string, int>? matcher = null;
        try
        {
            if (FindTextBox.Text.Length > 0)
                matcher = FileSearch.TextMatcher(FindTextBox.Text, RegexCheck.IsChecked == true, CaseCheck.IsChecked == true);
        }
        catch (ArgumentException ex) { StatusText.Text = $"Invalid regular expression: {ex.Message}"; return; }

        var encoding = ((ComboBoxItem)EncodingCombo.SelectedItem).Tag switch
        {
            "ansi" => Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.ANSICodePage),
            "oem" => Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage),
            "utf16" => Encoding.Unicode,
            _ => Encoding.UTF8
        };
        var query = new SearchQuery(folders)
        {
            Kind = emptyFolders ? SearchKind.EmptyFolders : duplicates ? SearchKind.Duplicates : SearchKind.Names,
            Patterns = patterns, Filter = filter, Text = matcher, Encoding = encoding,
            Subfolders = SubdirsCheck.IsChecked == true, HiddenToo = HiddenCheck.IsChecked == true,
            SkipBinary = SkipBinaryCheck.IsChecked == true,
        };

        _results.Clear();
        _pending.Clear();
        _cts = new CancellationTokenSource();
        var search = _search = new FileSearch(query, _pending.Enqueue, _cts.Token);
        StartButton.IsEnabled = false;
        CancelButton.IsEnabled = true;
        _clock.Restart();
        _flushTimer.Start();

        string outcome;
        try
        {
            await search.RunAsync(_settings.UseEverything);
            outcome = "Done";
        }
        catch (OperationCanceledException) { outcome = "Cancelled"; }
        catch (Exception ex)
        {
            Log.Error("Find Files failed", ex);
            outcome = $"Error: {ex.Message}";
        }
        finally
        {
            _flushTimer.Stop();
            _cts.Dispose();
            _cts = null;
            StartButton.IsEnabled = true;
            CancelButton.IsEnabled = false;
        }
        Flush(all: true);
        StatusText.Text = $"{outcome}: {_results.Count:N0} found, {search.Scanned:N0} entries scanned in {_clock.Elapsed.TotalSeconds:0.0} s{search.Summary}";
        if (_results.Count > 0 && ResultsGrid.SelectedIndex < 0) ResultsGrid.SelectedIndex = 0;
    }

    /// <summary>Keeps the last ten names searched for, newest first, in the list and in the settings.</summary>
    private void RememberPattern(string pattern)
    {
        var text = PatternBox.Text;
        _settings.RecordSearch(pattern);
        _settings.Save();
        PatternBox.ItemsSource = _settings.SearchHistory.ToList();
        PatternBox.Text = text;   // a new list must not change what is typed
    }

    /// <summary>
    /// Moves found results into the list: at most 5000 per timer tick while searching, so the window stays
    /// responsive, and everything that is left when the search ends.
    /// </summary>
    private void Flush(bool all = false)
    {
        if (all && _pending.Count > 5000)
        {
            // Many at once: fill the list while the grid isn't watching, instead of redrawing per result
            ResultsGrid.ItemsSource = null;
            while (_pending.TryDequeue(out var r)) _results.Add(r);
            ResultsGrid.ItemsSource = _results;
            return;
        }
        int n = 0;
        while ((all || n < 5000) && _pending.TryDequeue(out var r)) { _results.Add(r); n++; }
        if (_cts != null && _search != null)
            StatusText.Text = $"Searching... {_results.Count:N0} found, {_search.Scanned:N0} scanned   {_search.CurrentFolder}";
    }

    // ------------------------------------------------------------------ results

    private SearchResult? Selected => ResultsGrid.SelectedItem as SearchResult;

    private void GoToSelected()
    {
        if (Selected is { } r) _goTo(r.FullPath);
    }

    private void ViewSelected()
    {
        if (Selected is { IsDirectory: false } r) _view(r.FullPath);
    }

    /// <summary>Goes to the selected file in the main window and closes the search.</summary>
    private void GoToSelectedAndClose()
    {
        if (Selected == null) return;
        GoToSelected();
        Close();
    }

    private void ResultsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Only a double-click on a result row, not on a column header or the scroll bar.
        if (e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(ResultsGrid, d) is DataGridRow)
            GoToSelectedAndClose();
    }

    private async void ResultsGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { GoToSelectedAndClose(); e.Handled = true; }
        else if (e.Key == Key.Delete)
        {
            e.Handled = true;
            await DeleteSelectedAsync(permanent: Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        }
    }

    private void ResultsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_cts == null && ResultsGrid.SelectedItems.Count > 1)
            StatusText.Text = $"{ResultsGrid.SelectedItems.Count:N0} of {_results.Count:N0} selected";
    }

    /// <summary>
    /// Deletes the selected results through the main window (same question, progress and cloud handling as
    /// in the panels), then takes what is gone off the list.
    /// </summary>
    private async Task DeleteSelectedAsync(bool permanent)
    {
        if (_cts != null) { StatusText.Text = "Wait for the search to finish, or cancel it, before deleting."; return; }
        var selected = ResultsGrid.SelectedItems.Cast<SearchResult>().ToList();
        if (selected.Count == 0) return;

        // A file inside a selected folder goes with the folder
        var folders = selected.Where(r => r.IsDirectory).Select(r => r.FullPath.TrimEnd('\\') + "\\").ToList();
        int index = ResultsGrid.SelectedIndex;
        IsEnabled = false;
        bool done;
        try
        {
            var targets = await Task.Run(() => selected
                .Where(r => !folders.Any(f => r.FullPath.StartsWith(f, StringComparison.OrdinalIgnoreCase)))
                .Select(r => new DeleteTarget(r.FullPath, r.IsDirectory, IsCloud(r.FullPath)))
                .ToList());
            done = await _delete(this, targets, permanent);
        }
        finally { IsEnabled = true; }
        Activate();
        if (!done) { ResultsGrid.Focus(); return; }

        int gone = await RemoveGoneAsync();
        StatusText.Text = $"{gone:N0} deleted, {_results.Count:N0} left";
        if (_results.Count > 0)
        {
            ResultsGrid.SelectedIndex = Math.Clamp(index, 0, _results.Count - 1);
            ResultsGrid.ScrollIntoView(ResultsGrid.SelectedItem);
        }
        ResultsGrid.Focus();
    }

    /// <summary>Takes the results that no longer exist off the list. Returns how many.</summary>
    private async Task<int> RemoveGoneAsync()
    {
        var all = _results.ToList();
        var gone = await Task.Run(() => all.Where(r => !File.Exists(r.FullPath) && !Directory.Exists(r.FullPath)).ToList());
        return gone.Count(_results.Remove);
    }

    private static bool IsCloud(string path)
    {
        try
        {
            using var exposed = CloudFiles.ExposePlaceholders();
            return CloudFiles.Of(path, File.GetAttributes(path)) != CloudState.None;
        }
        catch { return false; }
    }

    /// <summary>
    /// Copies or moves the selected results: asks where to and whether to keep the folders below the search
    /// folder (default) or put them all in one folder, then runs it through the main window.
    /// </summary>
    private async Task CopySelectedAsync(bool move)
    {
        if (_cts != null) { StatusText.Text = $"Wait for the search to finish, or cancel it, before {(move ? "moving" : "copying")}."; return; }
        var selected = ResultsGrid.SelectedItems.Cast<SearchResult>().ToList();
        if (selected.Count == 0) return;
        var items = selected.Select(r => new TransferItem(r.FullPath, r.IsDirectory, r.Root)).ToList();

        int dirs = selected.Count(r => r.IsDirectory), files = selected.Count - dirs;
        string what = selected.Count == 1 ? $"\"{selected[0].Name}\""
            : string.Join(" and ", new[] { files > 0 ? (files == 1 ? "1 file" : $"{files:N0} files") : null,
                                           dirs > 0 ? (dirs == 1 ? "1 folder" : $"{dirs:N0} folders") : null }.OfType<string>());
        if (SearchCopyDialog.Ask(this, move, what, _defaultTarget(), items[0]) is not { } answer) return;

        string target;
        try { target = Path.GetFullPath(Path.Combine(items[0].Root, answer.Target)); }
        catch (Exception ex) { StatusText.Text = ex.Message; return; }

        IsEnabled = false;
        int skipped;
        try { skipped = await _copy(items, target, new TransferOptions(answer.KeepFolders, move, answer.SkipIdentical)); }
        finally { IsEnabled = true; }
        string skipNote = skipped == 0 ? "" : skipped == 1 ? "; 1 identical file skipped" : $"; {skipped:N0} identical files skipped";
        Activate();

        if (move)
        {
            int gone = await RemoveGoneAsync();
            StatusText.Text = $"{gone:N0} moved to {target}, {_results.Count:N0} left{skipNote}";
        }
        else StatusText.Text = $"Copied to {target}{skipNote}";
        ResultsGrid.Focus();
    }

    /// <summary>Ctrl+M: renames the selected results by replacing text in their names; the list follows the new names.</summary>
    private async Task RenameSelectedAsync()
    {
        if (_cts != null) { StatusText.Text = "Wait for the search to finish, or cancel it, before renaming."; return; }
        var selected = ResultsGrid.SelectedItems.Cast<SearchResult>().ToList();
        if (selected.Count == 0) return;
        var done = await _rename(this, selected.Select(r => (r.FullPath, r.IsDirectory)).ToList());
        Activate();
        if (done is not { Count: > 0 }) { ResultsGrid.Focus(); return; }

        var map = done.ToDictionary(d => d.OldPath, d => d.NewPath, StringComparer.OrdinalIgnoreCase);
        ResultsGrid.SelectedItems.Clear();
        for (int i = 0; i < _results.Count; i++)
        {
            var r = _results[i];
            // The result itself, or something inside a renamed folder
            string? moved = map.TryGetValue(r.FullPath, out var n) ? n
                : map.Where(m => r.FullPath.StartsWith(m.Key + "\\", StringComparison.OrdinalIgnoreCase))
                     .Select(m => m.Value + r.FullPath[m.Key.Length..]).FirstOrDefault();
            if (moved == null) continue;
            var updated = new SearchResult
            {
                FullPath = moved, Name = Path.GetFileName(moved), Folder = Path.GetDirectoryName(moved) ?? "", Root = r.Root,
                IsDirectory = r.IsDirectory, Size = r.Size, Modified = r.Modified, Line = r.Line, Preview = r.Preview, Group = r.Group
            };
            _results[i] = updated;
            if (map.ContainsKey(r.FullPath)) ResultsGrid.SelectedItems.Add(updated);
        }
        StatusText.Text = done.Count == 1 ? "1 renamed" : $"{done.Count:N0} renamed";
        ResultsGrid.Focus();
    }

    private async void Rename_Click(object sender, RoutedEventArgs e) => await RenameSelectedAsync();
    private async void Copy_Click(object sender, RoutedEventArgs e) => await CopySelectedAsync(move: false);
    private async void Move_Click(object sender, RoutedEventArgs e) => await CopySelectedAsync(move: true);

    private async void Delete_Click(object sender, RoutedEventArgs e) => await DeleteSelectedAsync(permanent: false);
    private async void DeletePermanently_Click(object sender, RoutedEventArgs e) => await DeleteSelectedAsync(permanent: true);
    private void SelectAll_Click(object sender, RoutedEventArgs e) { ResultsGrid.SelectAll(); ResultsGrid.Focus(); }

    /// <summary>Selects every result of each duplicate group except the first one shown, so Delete keeps one copy.</summary>
    private void SelectExtraCopies_Click(object sender, RoutedEventArgs e)
    {
        ResultsGrid.SelectedItems.Clear();
        var kept = new HashSet<int>();
        foreach (var r in ResultsGrid.Items.OfType<SearchResult>())
            if (r.Group > 0 && !kept.Add(r.Group)) ResultsGrid.SelectedItems.Add(r);
        StatusText.Text = ResultsGrid.SelectedItems.Count > 0
            ? $"{ResultsGrid.SelectedItems.Count:N0} extra copies selected; the first file of each group is kept"
            : "No duplicate groups: tick Duplicate files only under Advanced search and search again.";
        ResultsGrid.Focus();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F3) { ViewSelected(); e.Handled = true; }
        else if (e.Key == Key.M && Keyboard.Modifiers == ModifierKeys.Control && Keyboard.FocusedElement is not TextBox)
        {
            e.Handled = true;
            _ = RenameSelectedAsync();
        }
        else if (e.Key is Key.F5 or Key.F6 && Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            _ = CopySelectedAsync(move: e.Key == Key.F6);
        }
        else if (e.Key == Key.System && e.SystemKey == Key.A && Keyboard.Modifiers == ModifierKeys.Alt)
        {
            // Alt+A: open Advanced search at the first criterion, or close it again
            e.Handled = true;
            AdvancedExpander.IsExpanded = !AdvancedExpander.IsExpanded;
            if (AdvancedExpander.IsExpanded) Dispatcher.BeginInvoke(() => { AgeBox.Focus(); AgeBox.SelectAll(); }, DispatcherPriority.Input);
            else PatternBox.Focus();
        }
        else if (e.Key == Key.Escape)
        {
            if (PatternBox.IsDropDownOpen) PatternBox.IsDropDownOpen = false;   // just close the history list
            else if (_cts != null) _cts.Cancel();
            else Close();
            e.Handled = true;
        }
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { InitialDirectory = FolderBox.Text.Split(';')[0] };
        if (dlg.ShowDialog(this) == true) FolderBox.Text = dlg.FolderName;
    }

    private async void Start_Click(object sender, RoutedEventArgs e) => await StartSearchAsync();
    private void Cancel_Click(object sender, RoutedEventArgs e) => _cts?.Cancel();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private void GoTo_Click(object sender, RoutedEventArgs e) => GoToSelectedAndClose();
    private void View_Click(object sender, RoutedEventArgs e) => ViewSelected();
    private void Window_Closing(object? sender, CancelEventArgs e) => _cts?.Cancel();
}
