using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO.Enumeration;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using KreatonCommander.Services;

namespace KreatonCommander.Search;

public sealed class SearchResult
{
    public required string FullPath { get; init; }
    public required string Name { get; init; }
    public required string Folder { get; init; }
    /// <summary>The searched folder this was found under (copy/move can keep the folders below it).</summary>
    public string Root { get; init; } = "";
    public bool IsDirectory { get; init; }
    public long Size { get; init; }
    public DateTime Modified { get; init; }
    public int? Line { get; init; }
    public string? Preview { get; init; }
    /// <summary>Duplicate search: the number of the group of identical files (1, 2, ...); 0 otherwise.</summary>
    public int Group { get; init; }
    public bool OddGroup => Group % 2 == 1;
    public string SizeText => IsDirectory ? "<DIR>" : Fmt.Size(Size);
}

/// <summary>
/// The advanced criteria: last modified between two times (UTC, either end open) and size between two
/// limits (either end open). A size limit leaves folders out, since they have no size of their own.
/// </summary>
public sealed record SearchFilter(DateTime? ModifiedFrom, DateTime? ModifiedTo, long? MinSize, long? MaxSize)
{
    public bool IsEmpty => ModifiedFrom == null && ModifiedTo == null && MinSize == null && MaxSize == null;

    public bool Matches(DateTimeOffset modifiedUtc, long size, bool isDirectory)
    {
        var t = modifiedUtc.UtcDateTime;
        if (ModifiedFrom is { } from && t < from) return false;
        if (ModifiedTo is { } to && t >= to) return false;
        if (MinSize != null || MaxSize != null)
        {
            if (isDirectory) return false;
            if (MinSize is { } min && size < min) return false;
            if (MaxSize is { } max && size > max) return false;
        }
        return true;
    }
}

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
    private long _scanned;
    private volatile string _currentDir = "";
    private string _summary = "";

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
        if (FindTextBox.Text.Length > 0)
        {
            var text = FindTextBox.Text;
            bool caseSensitive = CaseCheck.IsChecked == true;
            if (RegexCheck.IsChecked == true)
            {
                Regex regex;
                try
                {
                    regex = new Regex(text, RegexOptions.Compiled | RegexOptions.CultureInvariant |
                                            (caseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase));
                }
                catch (ArgumentException ex) { StatusText.Text = $"Invalid regular expression: {ex.Message}"; return; }
                matcher = line => { var m = regex.Match(line); return m.Success ? m.Index : -1; };
            }
            else
            {
                var cmp = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                matcher = line => line.IndexOf(text, cmp);
            }
        }

        var encoding = ((ComboBoxItem)EncodingCombo.SelectedItem).Tag switch
        {
            "ansi" => Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.ANSICodePage),
            "oem" => Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage),
            "utf16" => Encoding.Unicode,
            _ => Encoding.UTF8
        };
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = SubdirsCheck.IsChecked == true,
            IgnoreInaccessible = true,
            ReturnSpecialDirectories = false,
            AttributesToSkip = HiddenCheck.IsChecked == true ? 0 : FileAttributes.Hidden | FileAttributes.System
        };
        bool skipBinary = SkipBinaryCheck.IsChecked == true;

        _results.Clear();
        _pending.Clear();
        _scanned = 0;
        _summary = "";
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        StartButton.IsEnabled = false;
        CancelButton.IsEnabled = true;
        _clock.Restart();
        _flushTimer.Start();

        string outcome;
        try
        {
            // A plain name search: let Everything answer for the folders it knows, and walk only the rest
            var walk = folders;
            if (_settings.UseEverything && matcher == null && !emptyFolders && !duplicates && HiddenCheck.IsChecked == true)
                walk = await RunEverythingSearchAsync(folders, patterns, filter, options.RecurseSubdirectories, ct);
            await Task.Run(() =>
            {
                if (emptyFolders) RunEmptyFolderSearch(walk, patterns, filter, options, ct);
                else if (duplicates) RunDuplicateSearch(walk, patterns, filter, options, ct);
                else RunSearch(walk, patterns, filter, options, matcher, encoding, skipBinary, ct);
            }, ct);
            outcome = "Done";
        }
        catch (OperationCanceledException) { outcome = "Cancelled"; }
        catch (Exception ex) { outcome = $"Error: {ex.Message}"; }
        finally
        {
            _flushTimer.Stop();
            _cts.Dispose();
            _cts = null;
            StartButton.IsEnabled = true;
            CancelButton.IsEnabled = false;
        }
        Flush(all: true);
        StatusText.Text = $"{outcome}: {_results.Count:N0} found, {_scanned:N0} entries scanned in {_clock.Elapsed.TotalSeconds:0.0} s{_summary}";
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
    /// Asks Everything for the names under each folder it covers and queues the matches like the walk does. Returns the
    /// folders it couldn't answer for (not running, network or non-NTFS drive, not in its index, an error), to walk.
    /// The patterns and the date/size filter are checked here too, so the results are the same as from walking.
    /// Runs on the UI thread: Everything's replies arrive as window messages.
    /// </summary>
    private async Task<string[]> RunEverythingSearchAsync(string[] folders, string[] patterns, SearchFilter filter,
        bool subfolders, CancellationToken ct)
    {
        const uint PageSize = 50_000;
        var walk = new List<string>();
        int answered = 0;
        var client = Everything.Client;
        foreach (var folder in folders)
        {
            ct.ThrowIfCancellationRequested();
            if (!Directory.Exists(folder)) continue;
            var root = Path.GetFullPath(folder);
            if (!await Everything.CoversAsync(client, root)) { walk.Add(folder); continue; }

            _currentDir = root + "  (Everything)";
            var prefix = root.TrimEnd('\\') + "\\";
            var query = $"{Everything.PathTerm(root, subfolders)} {Everything.NameTerm(patterns)}".Trim();
            var found = new List<SearchResult>();
            try
            {
                uint offset = 0, total;
                do
                {
                    var page = await client.SearchAsync(query, offset, PageSize, ct);
                    total = page.Total;
                    offset += (uint)page.Items.Count;
                    Interlocked.Add(ref _scanned, page.Items.Count);
                    foreach (var item in page.Items)
                    {
                        if (!item.FullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                        var name = Path.GetFileName(item.FullPath);
                        if (!Wildcard.IsMatch(name, patterns)) continue;
                        var size = item.IsFolder || item.Size < 0 ? 0 : item.Size;
                        if (!filter.IsEmpty && !filter.Matches(new DateTimeOffset(item.ModifiedUtc), size, item.IsFolder)) continue;
                        found.Add(new SearchResult
                        {
                            FullPath = item.FullPath, Name = name, Folder = Path.GetDirectoryName(item.FullPath) ?? "",
                            Root = root, IsDirectory = item.IsFolder, Size = size,
                            Modified = item.ModifiedUtc == DateTime.MinValue ? DateTime.MinValue : item.ModifiedUtc.ToLocalTime(),
                        });
                    }
                    if (page.Items.Count == 0) break;
                } while (offset < total);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                walk.Add(folder);   // Everything stopped or refused: walk this one after all
                continue;
            }
            foreach (var r in found) _pending.Enqueue(r);
            answered++;
        }
        if (answered > 0)
            _summary = walk.Count == 0 ? " · names from Everything" : $" · {answered} folder(s) from Everything, {walk.Count} walked";
        return walk.ToArray();
    }

    private void RunSearch(string[] folders, string[] patterns, SearchFilter filter, EnumerationOptions options,
        Func<string, int>? matcher, Encoding encoding, bool skipBinary, CancellationToken ct)
    {
        foreach (var folder in folders)
        {
            if (!Directory.Exists(folder)) continue;
            var root = Path.GetFullPath(folder);

            var entries = new FileSystemEnumerable<SearchResult>(root,
                (ref FileSystemEntry e) => new SearchResult
                {
                    FullPath = e.ToFullPath(),
                    Name = e.FileName.ToString(),
                    Folder = e.Directory.ToString(),
                    Root = root,
                    IsDirectory = e.IsDirectory,
                    Size = e.IsDirectory ? 0 : e.Length,
                    Modified = e.LastWriteTimeUtc.LocalDateTime
                }, options)
            {
                ShouldRecursePredicate = SafeFiles.NotThroughLinks<SearchResult>,   // as Everything does
                ShouldIncludePredicate = (ref FileSystemEntry e) =>
                {
                    ct.ThrowIfCancellationRequested();
                    if ((Interlocked.Increment(ref _scanned) & 255) == 0) _currentDir = e.Directory.ToString();
                    if (matcher != null && e.IsDirectory) return false; // text search: files only
                    if (!filter.IsEmpty && !filter.Matches(e.LastWriteTimeUtc, e.IsDirectory ? 0 : e.Length, e.IsDirectory)) return false;
                    return Wildcard.IsMatch(e.FileName, patterns);
                }
            };

            if (matcher == null)
            {
                foreach (var r in entries) _pending.Enqueue(r);
            }
            else
            {
                Parallel.ForEach(entries,
                    new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Environment.ProcessorCount },
                    r =>
                    {
                        var hit = SearchInFile(r.FullPath, matcher, encoding, skipBinary, ct);
                        if (hit is { } h)
                            _pending.Enqueue(new SearchResult
                            {
                                FullPath = r.FullPath, Name = r.Name, Folder = r.Folder, Root = r.Root, Size = r.Size,
                                Modified = r.Modified, Line = h.Line, Preview = h.Preview
                            });
                    });
            }
        }
    }

    /// <summary>
    /// Finds folders with no files in them at any depth. A folder that holds only empty folders is empty too,
    /// and then only it is listed, not the ones inside it, so deleting it removes the whole empty tree.
    /// Every file counts, hidden or not; links and junctions count as content and are not followed.
    /// </summary>
    private void RunEmptyFolderSearch(string[] folders, string[] patterns, SearchFilter filter,
        EnumerationOptions options, CancellationToken ct)
    {
        var scan = new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0, ReturnSpecialDirectories = false };
        bool recurse = options.RecurseSubdirectories;
        var skip = options.AttributesToSkip;

        foreach (var folder in folders)
        {
            if (!Directory.Exists(folder)) continue;
            var root = Path.GetFullPath(folder);
            var found = new List<SearchResult>();
            Scan(new DirectoryInfo(root), true, found);
            foreach (var r in found) _pending.Enqueue(r);

            // Returns whether the folder is empty. Results for its subtree go to 'found' (the outermost
            // empty folders) and are passed on once it is known that no folder above them is empty.
            bool Scan(DirectoryInfo dir, bool isRoot, List<SearchResult> output)
            {
                ct.ThrowIfCancellationRequested();
                _currentDir = dir.FullName;
                var below = new List<SearchResult>();
                bool empty = true;
                try
                {
                    foreach (var fsi in dir.EnumerateFileSystemInfos("*", scan))
                    {
                        Interlocked.Increment(ref _scanned);
                        if (fsi is not DirectoryInfo sub || IsLink(sub)) { empty = false; continue; }
                        // Without subfolders only the search folder's own folders are listed, but they are still looked into
                        if (!Scan(sub, false, below)) empty = false;
                    }
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                {
                    empty = false;   // can't look inside: never call it empty
                }

                bool listed = !isRoot && empty && Lists(dir);
                if (listed) output.Add(Result(dir));
                else if (!isRoot && !recurse) { }   // a folder further down is not listed without subfolders
                else output.AddRange(below);
                if (!empty && output != found)
                {
                    // Nothing above can be empty any more: hand these on now, so results appear while searching
                    foreach (var r in output) _pending.Enqueue(r);
                    output.Clear();
                }
                return empty;
            }

            bool Lists(DirectoryInfo dir) =>
                (dir.Attributes & skip) == 0 &&
                (filter.IsEmpty || filter.Matches(dir.LastWriteTimeUtc, 0, isDirectory: true)) &&
                Wildcard.IsMatch(dir.Name, patterns);

            SearchResult Result(DirectoryInfo dir) => new()
            {
                FullPath = dir.FullName, Name = dir.Name, Folder = dir.Parent?.FullName ?? "", Root = root,
                IsDirectory = true, Modified = dir.LastWriteTime
            };
        }

        static bool IsLink(DirectoryInfo d)
        {
            try { return SafeFiles.IsLink(d); }
            catch { return true; }
        }
    }

    /// <summary>
    /// Finds files with the same content, whatever their names and dates. Files are first grouped by size;
    /// within a size, by a SHA-256 of the first 64 KB, and those still alike by a SHA-256 of the whole file.
    /// Groups are listed largest files first. Empty files and online-only cloud files (which would have to be
    /// downloaded to be read) are left out.
    /// </summary>
    private void RunDuplicateSearch(string[] folders, string[] patterns, SearchFilter filter,
        EnumerationOptions options, CancellationToken ct)
    {
        var files = new List<SearchResult>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // overlapping search folders
        int cloudSkipped = 0;
        using (CloudFiles.ExposePlaceholders())   // so online-only files show as such on this thread
        {
            foreach (var folder in folders)
            {
                if (!Directory.Exists(folder)) continue;
                var root = Path.GetFullPath(folder);
                var entries = new FileSystemEnumerable<SearchResult>(root,
                    (ref FileSystemEntry e) => new SearchResult
                    {
                        FullPath = e.ToFullPath(), Name = e.FileName.ToString(), Folder = e.Directory.ToString(),
                        Root = root, Size = e.Length, Modified = e.LastWriteTimeUtc.LocalDateTime
                    }, options)
                {
                    // Through a link the same file would be found twice and look like its own duplicate
                    ShouldRecursePredicate = SafeFiles.NotThroughLinks<SearchResult>,
                    ShouldIncludePredicate = (ref FileSystemEntry e) =>
                    {
                        ct.ThrowIfCancellationRequested();
                        if ((Interlocked.Increment(ref _scanned) & 255) == 0) _currentDir = e.Directory.ToString();
                        if (e.IsDirectory || e.Length == 0) return false;
                        if (!filter.IsEmpty && !filter.Matches(e.LastWriteTimeUtc, e.Length, false)) return false;
                        if (!Wildcard.IsMatch(e.FileName, patterns)) return false;
                        if (CloudFiles.IsOnlineOnly(e.Attributes)) { cloudSkipped++; return false; }
                        return true;
                    }
                };
                foreach (var r in entries)
                    if (seen.Add(r.FullPath)) files.Add(r);
            }
        }

        var candidates = files.GroupBy(f => f.Size).Where(g => g.Count() > 1).SelectMany(g => g).ToList();
        int compared = 0;
        const int PrefixBytes = 1 << 16;
        var parallel = new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount) };

        // Hashes the files in parallel; a file that can't be read gets null and drops out
        Dictionary<SearchResult, string?> HashAll(IEnumerable<SearchResult> list, bool whole)
        {
            var hashes = new ConcurrentDictionary<SearchResult, string?>();
            Parallel.ForEach(list, parallel, f =>
            {
                _currentDir = $"comparing {f.FullPath}";
                hashes[f] = FileHash.Sha256(f.FullPath, ct, whole ? long.MaxValue : PrefixBytes);
                if (whole || f.Size <= PrefixBytes) Interlocked.Increment(ref compared);
            });
            return new Dictionary<SearchResult, string?>(hashes);
        }

        var prefix = HashAll(candidates, whole: false);
        var groups = new List<List<SearchResult>>();
        var needWhole = new List<SearchResult>();
        foreach (var g in candidates.GroupBy(f => (f.Size, Hash: prefix[f])).Where(g => g.Key.Hash != null && g.Count() > 1))
        {
            if (g.Key.Size <= PrefixBytes) groups.Add(g.ToList());   // the first 64 KB was the whole file
            else needWhole.AddRange(g);
        }
        var whole = HashAll(needWhole, whole: true);
        foreach (var g in needWhole.GroupBy(f => (f.Size, Hash: whole[f])).Where(g => g.Key.Hash != null && g.Count() > 1))
            groups.Add(g.ToList());

        int number = 0;
        long spare = 0;
        int listed = 0;
        foreach (var g in groups.OrderByDescending(g => g[0].Size).ThenBy(g => g.Min(f => f.FullPath), StringComparer.OrdinalIgnoreCase))
        {
            number++;
            spare += g[0].Size * (g.Count - 1);
            foreach (var f in g.OrderBy(f => f.FullPath, StringComparer.OrdinalIgnoreCase))
            {
                _pending.Enqueue(new SearchResult
                {
                    FullPath = f.FullPath, Name = f.Name, Folder = f.Folder, Root = f.Root, Size = f.Size,
                    Modified = f.Modified, Group = number, Preview = $"Group {number}: {g.Count} identical files"
                });
                listed++;
            }
        }
        _summary = $". {listed:N0} files in {number:N0} {(number == 1 ? "group" : "groups")} of identical files; deleting the extra copies frees {Fmt.Human(spare)}"
                   + (cloudSkipped > 0 ? $". {cloudSkipped:N0} online-only cloud files left out" : "");
    }

    private static (int Line, string Preview)? SearchInFile(string path, Func<string, int> matcher,
        Encoding encoding, bool skipBinary, CancellationToken ct)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
                1 << 16, FileOptions.SequentialScan);
            if (skipBinary && LooksBinary(fs)) return null;
            fs.Position = 0;
            using var reader = new StreamReader(fs, encoding, detectEncodingFromByteOrderMarks: true, bufferSize: 1 << 16);
            int lineNo = 0;
            while (reader.ReadLine() is { } line)
            {
                lineNo++;
                if ((lineNo & 1023) == 0) ct.ThrowIfCancellationRequested();
                int idx = matcher(line);
                if (idx >= 0) return (lineNo, MakePreview(line, idx));
            }
        }
        catch (OperationCanceledException) { throw; }
        catch { /* locked / unreadable: skip */ }
        return null;
    }

    private static bool LooksBinary(FileStream fs)
    {
        Span<byte> buf = stackalloc byte[4096];
        int n = fs.ReadAtLeast(buf, buf.Length, throwOnEndOfStream: false);
        if (n >= 2 && ((buf[0] == 0xFF && buf[1] == 0xFE) || (buf[0] == 0xFE && buf[1] == 0xFF))) return false;
        return buf[..n].Contains((byte)0);
    }

    private static string MakePreview(string line, int idx)
    {
        const int before = 60, max = 220;
        int start = Math.Max(0, idx - before);
        var s = line.Substring(start, Math.Min(max, line.Length - start)).Replace('\t', ' ').Trim();
        return start > 0 ? "…" + s : s;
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
        if (_cts != null)
            StatusText.Text = $"Searching... {_results.Count:N0} found, {Interlocked.Read(ref _scanned):N0} scanned   {_currentDir}";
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
        var targets = selected
            .Where(r => !folders.Any(f => r.FullPath.StartsWith(f, StringComparison.OrdinalIgnoreCase)))
            .Select(r => new DeleteTarget(r.FullPath, r.IsDirectory, IsCloud(r.FullPath)))
            .ToList();

        int index = ResultsGrid.SelectedIndex;
        IsEnabled = false;
        bool done;
        try { done = await _delete(this, targets, permanent); }
        finally { IsEnabled = true; }
        Activate();
        if (!done) { ResultsGrid.Focus(); return; }

        int before = _results.Count;
        foreach (var r in _results.Where(r => !File.Exists(r.FullPath) && !Directory.Exists(r.FullPath)).ToList())
            _results.Remove(r);
        StatusText.Text = $"{before - _results.Count:N0} deleted, {_results.Count:N0} left";
        if (_results.Count > 0)
        {
            ResultsGrid.SelectedIndex = Math.Clamp(index, 0, _results.Count - 1);
            ResultsGrid.ScrollIntoView(ResultsGrid.SelectedItem);
        }
        ResultsGrid.Focus();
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
            int before = _results.Count;
            foreach (var r in _results.Where(r => !File.Exists(r.FullPath) && !Directory.Exists(r.FullPath)).ToList())
                _results.Remove(r);
            StatusText.Text = $"{before - _results.Count:N0} moved to {target}, {_results.Count:N0} left{skipNote}";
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
