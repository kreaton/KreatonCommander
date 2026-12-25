using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KreatonCommander.Controls;
using KreatonCommander.Services;

namespace KreatonCommander.Dialogs;

/// <summary>What is in a folder: a pie chart of the extensions, or bars per month or year, by number of files or by size.</summary>
public partial class FolderStatsWindow : Window
{
    /// <summary>In this order neighbouring slices can also be told apart by colour-blind people.</summary>
    private static readonly Brush[] Colours =
        new[] { "#257DE0", "#F47230", "#00B894", "#F2A600", "#EE7FAC", "#008A17", "#6A4CE2" }.Select(StatChart.Frozen).ToArray();
    private static readonly Brush OtherColour = StatChart.Frozen("#B4BAC6");

    /// <summary>A line of the list. No colour: a period.</summary>
    private sealed record Row(string Name, string Files, string Size, string Share, Brush? Fill)
    {
        public Visibility FillVisibility => Fill == null ? Visibility.Collapsed : Visibility.Visible;
        public string Spoken => $"{Name}: {Files} files, {Size}, {Share}";
    }

    private readonly IReadOnlyList<string> _folders;
    private readonly CancellationTokenSource _cancel = new();
    private readonly Dictionary<string, Brush> _colours = [];
    private FolderStats? _stats;
    private bool _scanning;

    public FolderStatsWindow(IReadOnlyList<string> folders)
    {
        InitializeComponent();
        _folders = folders;
        FolderName.Text = string.Join("; ", folders);
        FolderName.ToolTip = string.Join("\n", folders);
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folders[0]));
        Title = "Folder statistics – " + (folders.Count > 1 ? $"{folders.Count} folders" : name.Length > 0 ? name : folders[0]);
        Bars.Scroll = BarsScroll;
        Loaded += async (_, _) => await ScanAsync();
        Closed += (_, _) => _cancel.Cancel();
    }

    private async Task ScanAsync()
    {
        if (_scanning) return;
        _scanning = true;
        Options.IsEnabled = RefreshButton.IsEnabled = false;
        // The first time in the middle of the empty chart; on a refresh the old chart stays until the new numbers are there
        var status = _stats == null ? EmptyText : SummaryText;
        status.Text = "Counting files…";
        SummaryText.ClearValue(ForegroundProperty);
        var progress = new Progress<long>(n => { if (_scanning) status.Text = $"Counting files… {n:N0}"; });
        try
        {
            var stats = await Task.Run(() => FolderStats.Scan(_folders, progress, _cancel.Token));
            if (_cancel.IsCancellationRequested) return;
            _stats = null;   // filling the list must not draw the old numbers
            FillExtensions(stats);
            _stats = stats;
            ShowChart();
        }
        catch (OperationCanceledException) { return; }   // closed before it was done
        catch (Exception ex)
        {
            if (_stats == null) EmptyText.Text = "";
            SummaryText.Text = "Couldn't count the files: " + ex.Message;
            SummaryText.Foreground = Brushes.Firebrick;
        }
        finally { _scanning = false; }
        Options.IsEnabled = _stats != null;
        RefreshButton.IsEnabled = true;
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ScanAsync();

    /// <summary>Fills the drop-down list, keeping the chosen extension while there are still files with it.</summary>
    private void FillExtensions(FolderStats stats)
    {
        var chosen = (ExtensionBox.SelectedItem as ComboBoxItem)?.Tag as string;
        ExtensionBox.Items.Clear();
        ExtensionBox.Items.Add(new ComboBoxItem { Content = "All extensions" });   // no Tag: no filter
        foreach (var (ext, t) in stats.ByExtension(bySize: false))
            ExtensionBox.Items.Add(new ComboBoxItem { Content = $"{NameOf(ext)} ({t.Files:N0})", Tag = ext });
        ExtensionBox.SelectedItem = ExtensionBox.Items.Cast<ComboBoxItem>().FirstOrDefault(i => chosen != null && i.Tag as string == chosen)
                                    ?? ExtensionBox.Items[0];
    }

    private static string NameOf(string ext) => ext.Length == 0 ? "(none)" : "." + ext;
    private static string FilesText(long n) => n == 1 ? "1 file" : $"{n:N0} files";

    private void Options_Changed(object sender, RoutedEventArgs e) => ShowChart();
    private void Extension_Changed(object sender, SelectionChangedEventArgs e) => ShowChart();

    private void ShowChart()
    {
        if (_stats == null) return;
        bool byDate = ByDateRadio.IsChecked == true, bySize = SizeRadio.IsChecked == true;
        DateOptions.Visibility = BarsScroll.Visibility = byDate ? Visibility.Visible : Visibility.Collapsed;
        Pie.Visibility = byDate ? Visibility.Collapsed : Visibility.Visible;
        if (byDate) ShowDates(_stats, bySize);
        else ShowExtensions(_stats, bySize);
    }

    private void ShowExtensions(FolderStats stats, bool bySize)
    {
        long ValueOf(Tally t) => bySize ? t.Bytes : t.Files;
        double total = ValueOf(stats.Total);
        var all = stats.ByExtension(bySize);
        // One left over gets no grey "other" for itself when there is a colour for it
        var top = all.Take(Colours.Length).Where(e => ValueOf(e.Value) > 0).ToList();
        var rest = all.Skip(top.Count).ToList();
        AssignColours(top.Select(e => e.Key).ToList());

        string Tip(string name, Tally t) => $"{name}\n{FilesText(t.Files)}, {Fmt.Human(t.Bytes)}\n{Share(ValueOf(t), total)} of the {(bySize ? "size" : "files")}";
        var slices = top.Select(e => new PieSlice(NameOf(e.Key), ValueOf(e.Value), _colours[e.Key], Tip(NameOf(e.Key), e.Value))).ToList();
        var other = rest.Aggregate(default(Tally), (sum, e) => sum + e.Value);
        if (ValueOf(other) > 0) slices.Add(new("Other", ValueOf(other), OtherColour, Tip($"Other ({rest.Count} extensions)", other)));
        Pie.Show(slices);

        NameColumn.Header = "Extension";
        List.ItemsSource = all.Select(e => RowFor(NameOf(e.Key), e.Value, ValueOf(e.Value), total, _colours.GetValueOrDefault(e.Key, OtherColour))).ToList();
        EmptyText.Text = stats.Total.Files == 0 ? "There are no files here" : total == 0 ? "All files are empty" : "";
        ShowSummary($"{FilesText(stats.Total.Files)}, {Fmt.Human(stats.Total.Bytes)}, {(all.Count == 1 ? "1 extension" : $"{all.Count:N0} extensions")}", default);
    }

    /// <summary>An extension keeps its colour when switching between files and size; new ones get the colours that are free.</summary>
    private void AssignColours(List<string> shown)
    {
        foreach (var gone in _colours.Keys.Except(shown).ToList()) _colours.Remove(gone);
        foreach (var ext in shown.Where(e => !_colours.ContainsKey(e)).ToList())
            _colours[ext] = Colours.First(c => !_colours.ContainsValue(c));
    }

    private void ShowDates(FolderStats stats, bool bySize)
    {
        long ValueOf(Tally t) => bySize ? t.Bytes : t.Files;
        var ext = (ExtensionBox.SelectedItem as ComboBoxItem)?.Tag as string;
        var dates = stats.ByDate(ext, perYear: YearRadio.IsChecked == true);
        var sum = dates.Aggregate(default(Tally), (s, d) => s + d.Value);
        Bars.Show(dates, bySize);
        // More months than fit: start with the newest
        Dispatcher.BeginInvoke(BarsScroll.ScrollToRightEnd, DispatcherPriority.Loaded);

        NameColumn.Header = "Last modified";
        List.ItemsSource = dates.Where(d => d.Value.Files > 0).Reverse()
            .Select(d => RowFor(d.Key.ToString(), d.Value, ValueOf(d.Value), ValueOf(sum), null)).ToList();
        EmptyText.Text = dates.Count == 0 ? "There are no files with a date here" : "";
        string range = dates.Count == 0 ? "" : $", last modified {dates[0].Key} to {dates[^1].Key}";
        ShowSummary($"{(ext == null ? "" : NameOf(ext) + ": ")}{FilesText(sum.Files)}, {Fmt.Human(sum.Bytes)}{range}", stats.Undated(ext));
    }

    private void ShowSummary(string text, Tally undated)
    {
        if (undated.Files > 0) text += $" – {FilesText(undated.Files)} without a real date left out";
        if (_stats!.Unreadable > 0) text += $" – {(_stats.Unreadable == 1 ? "1 folder" : $"{_stats.Unreadable:N0} folders")} couldn't be read";
        SummaryText.Text = text;
    }

    private static Row RowFor(string name, Tally t, long value, double total, Brush? fill) =>
        new(name, t.Files.ToString("N0"), Fmt.Human(t.Bytes), Share(value, total), fill);

    private static string Share(long value, double total) =>
        total <= 0 || value == 0 ? "0%" : value / total < 0.001 ? $"<{0.1:0.0}%" : $"{value / total * 100:0.0}%";

    private async void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F5 || (e.Key == Key.R && Keyboard.Modifiers == ModifierKeys.Control))
        {
            e.Handled = true;
            await ScanAsync();
            return;
        }
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Close();
    }
}
