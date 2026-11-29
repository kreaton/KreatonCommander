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
    public bool IsDirectory { get; init; }
    public long Size { get; init; }
    public DateTime Modified { get; init; }
    public int? Line { get; init; }
    public string? Preview { get; init; }
    public string SizeText => IsDirectory ? "<DIR>" : Fmt.Size(Size);
}

/// <summary>Alt+F7: find files by name, optionally containing text.</summary>
public partial class SearchWindow : Window
{
    private readonly Action<string> _goTo;
    private readonly Action<string> _view;
    private readonly ObservableCollection<SearchResult> _results = [];
    private readonly ConcurrentQueue<SearchResult> _pending = new();
    private readonly DispatcherTimer _flushTimer;
    private readonly Stopwatch _clock = new();
    private CancellationTokenSource? _cts;
    private long _scanned;
    private volatile string _currentDir = "";

    public SearchWindow(string folder, Action<string> goTo, Action<string> view)
    {
        InitializeComponent();
        _goTo = goTo;
        _view = view;
        FolderBox.Text = folder;
        ResultsGrid.ItemsSource = _results;
        _flushTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _flushTimer.Tick += (_, _) => Flush();
        Loaded += (_, _) => { PatternBox.Focus(); PatternBox.SelectAll(); };
    }

    public void SetFolder(string folder)
    {
        if (_cts == null) FolderBox.Text = folder;
    }

    private void TextBox_TextChanged(object sender, TextChangedEventArgs e) =>
        TextCheck.IsChecked = FindTextBox.Text.Length > 0;

    // ------------------------------------------------------------------ search

    private async Task StartSearchAsync()
    {
        if (_cts != null) return;

        var patterns = Wildcard.ParsePatterns(PatternBox.Text, wrapBareWords: true);
        var folders = FolderBox.Text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Environment.ExpandEnvironmentVariables).ToArray();
        if (folders.Length == 0) { StatusText.Text = "Enter a folder to search in."; return; }

        Func<string, int>? matcher = null;
        if (TextCheck.IsChecked == true && FindTextBox.Text.Length > 0)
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
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        StartButton.IsEnabled = false;
        CancelButton.IsEnabled = true;
        _clock.Restart();
        _flushTimer.Start();

        string outcome;
        try
        {
            await Task.Run(() => RunSearch(folders, patterns, options, matcher, encoding, skipBinary, ct), ct);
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
        Flush();
        StatusText.Text = $"{outcome}: {_results.Count:N0} found, {_scanned:N0} entries scanned in {_clock.Elapsed.TotalSeconds:0.0} s";
        if (_results.Count > 0 && ResultsGrid.SelectedIndex < 0) ResultsGrid.SelectedIndex = 0;
    }

    private void RunSearch(string[] folders, string[] patterns, EnumerationOptions options,
        Func<string, int>? matcher, Encoding encoding, bool skipBinary, CancellationToken ct)
    {
        foreach (var root in folders)
        {
            if (!Directory.Exists(root)) continue;

            var entries = new FileSystemEnumerable<SearchResult>(root,
                (ref FileSystemEntry e) => new SearchResult
                {
                    FullPath = e.ToFullPath(),
                    Name = e.FileName.ToString(),
                    Folder = e.Directory.ToString(),
                    IsDirectory = e.IsDirectory,
                    Size = e.IsDirectory ? 0 : e.Length,
                    Modified = e.LastWriteTimeUtc.LocalDateTime
                }, options)
            {
                ShouldIncludePredicate = (ref FileSystemEntry e) =>
                {
                    ct.ThrowIfCancellationRequested();
                    if ((Interlocked.Increment(ref _scanned) & 255) == 0) _currentDir = e.Directory.ToString();
                    if (matcher != null && e.IsDirectory) return false; // text search: files only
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
                                FullPath = r.FullPath, Name = r.Name, Folder = r.Folder, Size = r.Size,
                                Modified = r.Modified, Line = h.Line, Preview = h.Preview
                            });
                    });
            }
        }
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

    private void Flush()
    {
        int n = 0;
        while (n < 5000 && _pending.TryDequeue(out var r)) { _results.Add(r); n++; }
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

    private void ResultsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => GoToSelected();

    private void ResultsGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { GoToSelected(); e.Handled = true; }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F3) { ViewSelected(); e.Handled = true; }
        else if (e.Key == Key.Escape)
        {
            if (_cts != null) _cts.Cancel();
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
    private void GoTo_Click(object sender, RoutedEventArgs e) => GoToSelected();
    private void View_Click(object sender, RoutedEventArgs e) => ViewSelected();
    private void Window_Closing(object? sender, CancelEventArgs e) => _cts?.Cancel();
}
