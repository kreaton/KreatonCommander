using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using KreatonCommander.Services;

namespace KreatonCommander.Dialogs;

/// <summary>Compares two files: side by side line by line, or byte by byte.</summary>
public partial class CompareWindow : Window
{
    private static readonly Brush RemovedBg = Frozen("#FDE2E2");
    private static readonly Brush AddedBg = Frozen("#DDF3E0");
    private static readonly Brush ChangedBg = Frozen("#FFF1C2");
    private static readonly Brush GapBg = Frozen("#F0F1F5");

    /// <summary>A diff row with its colours, for the list.</summary>
    private sealed record Row(DiffKind Kind, string LeftNo, string? Left, string RightNo, string? Right, Brush? LeftBg, Brush? RightBg);

    private readonly string _left, _right;
    private readonly bool _text;
    private string[]? _leftLines, _rightLines;
    private List<Row> _rows = [];
    private bool _ready;

    public CompareWindow(string left, string right, string leftLabel, string rightLabel)
    {
        InitializeComponent();
        _left = left;
        _right = right;
        LeftName.Text = leftLabel;
        RightName.Text = rightLabel;
        Title = $"Compare – {Path.GetFileName(leftLabel)} ↔ {Path.GetFileName(rightLabel)}";

        _text = SafeLooksLikeText(left) && SafeLooksLikeText(right);
        ByLineRadio.IsEnabled = _text;
        ByLineRadio.ToolTip = _text ? null : "One of the files isn't text";
        _ready = true;
        (_text ? ByLineRadio : ByContentRadio).IsChecked = true;
    }

    private static Brush Frozen(string color)
    {
        var b = (Brush)new BrushConverter().ConvertFromString(color)!;
        b.Freeze();
        return b;
    }

    private static bool SafeLooksLikeText(string path)
    {
        try { return FileCompare.LooksLikeText(path); }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private bool ByLine => ByLineRadio.IsChecked == true;

    private void Mode_Changed(object sender, RoutedEventArgs e) => Run();
    private void Options_Changed(object sender, RoutedEventArgs e) { if (ByLine) Run(); }

    private async void Run()
    {
        if (!_ready) return;
        bool byLine = ByLine;
        Lines.Visibility = byLine ? Visibility.Visible : Visibility.Collapsed;
        ContentPanel.Visibility = byLine ? Visibility.Collapsed : Visibility.Visible;
        NavButtons.Visibility = byLine ? Visibility.Visible : Visibility.Collapsed;
        IgnoreCaseBox.IsEnabled = IgnoreSpaceBox.IsEnabled = byLine;
        SummaryText.Text = "Comparing…";
        SummaryText.Foreground = Brushes.Black;
        Cursor = Cursors.Wait;
        try
        {
            if (byLine) await RunByLineAsync();
            else await RunByContentAsync();
        }
        catch (Exception ex)
        {
            SummaryText.Text = "Couldn't compare: " + ex.Message;
            SummaryText.Foreground = Brushes.Firebrick;
        }
        finally { Cursor = null; }
    }

    private async Task RunByLineAsync()
    {
        bool ignoreCase = IgnoreCaseBox.IsChecked == true, ignoreSpace = IgnoreSpaceBox.IsChecked == true;
        var diff = await Task.Run(() =>
        {
            _leftLines ??= FileCompare.ReadLines(_left);
            _rightLines ??= FileCompare.ReadLines(_right);
            return FileCompare.DiffLines(_leftLines, _rightLines, ignoreCase, ignoreSpace);
        });

        _rows = diff.Select(d => new Row(d.Kind,
            d.LeftNo?.ToString() ?? "", d.Left, d.RightNo?.ToString() ?? "", d.Right,
            d.Kind switch { DiffKind.Changed => ChangedBg, DiffKind.Removed => RemovedBg, DiffKind.Added => GapBg, _ => null },
            d.Kind switch { DiffKind.Changed => ChangedBg, DiffKind.Added => AddedBg, DiffKind.Removed => GapBg, _ => null })).ToList();
        Lines.ItemsSource = _rows;

        int changed = diff.Count(d => d.Kind == DiffKind.Changed);
        int removed = diff.Count(d => d.Kind == DiffKind.Removed);
        int added = diff.Count(d => d.Kind == DiffKind.Added);
        int blocks = Blocks().Count;
        if (blocks == 0)
        {
            SummaryText.Text = $"The files have the same lines ({_leftLines!.Length})" +
                               (ignoreCase || ignoreSpace ? ", with the ignore options on." : ".");
            SummaryText.Foreground = Frozen("#2F7D32");
        }
        else
        {
            SummaryText.Text = $"{blocks} difference(s): {changed} changed, {removed} only left, {added} only right   " +
                               $"·   {_leftLines!.Length} lines left, {_rightLines!.Length} lines right";
            SummaryText.Foreground = Frozen("#9A3412");
            GoTo(Blocks()[0]);
        }
    }

    private async Task RunByContentAsync()
    {
        var r = await Task.Run(() => FileCompare.CompareBytes(_left, _right));
        if (r.Identical)
        {
            ContentHeadline.Text = "The files are identical";
            ContentHeadline.Foreground = Frozen("#2F7D32");
            ContentDetails.Text = $"Both are {r.LeftSize:N0} bytes, and every byte is the same.";
            ContentBytes.Text = "";
            SummaryText.Text = "Identical";
            SummaryText.Foreground = Frozen("#2F7D32");
            return;
        }

        ContentHeadline.Text = "The files are different";
        ContentHeadline.Foreground = Frozen("#9A3412");
        ContentDetails.Text =
            $"Left: {r.LeftSize:N0} bytes   ·   Right: {r.RightSize:N0} bytes" +
            (r.LeftSize == r.RightSize ? "   (same size)" : $"   (differ by {Math.Abs(r.LeftSize - r.RightSize):N0} bytes)") +
            $"\nFirst difference at byte {r.FirstDifference:N0} (0x{r.FirstDifference:X})." +
            $"\n{r.DifferentBytes:N0} byte(s) differ" + (r.LeftSize == r.RightSize ? "." : ", counting the bytes only one file has.");
        ContentBytes.Text = $"From 0x{r.FirstDifference:X8}:\nLeft   {Hex(r.LeftBytes)}\nRight  {Hex(r.RightBytes)}";
        SummaryText.Text = $"Different – first at byte {r.FirstDifference:N0}";
        SummaryText.Foreground = Frozen("#9A3412");
    }

    private static string Hex(byte[] bytes) =>
        bytes.Length == 0 ? "(end of file)"
            : string.Join(" ", bytes.Select(b => b.ToString("X2"))).PadRight(48) + "  " +
              new string(bytes.Select(b => b is >= 32 and < 127 ? (char)b : '·').ToArray());

    // ------------------------------------------------------------------ jumping between differences

    /// <summary>Index of the first row of each block of differing rows.</summary>
    private List<int> Blocks()
    {
        var list = new List<int>();
        for (int i = 0; i < _rows.Count; i++)
            if (_rows[i].Kind != DiffKind.Same && (i == 0 || _rows[i - 1].Kind == DiffKind.Same)) list.Add(i);
        return list;
    }

    private void GoTo(int index)
    {
        if (index < 0 || index >= _rows.Count) return;
        Lines.SelectedIndex = index;
        // Show a little context above the difference
        Lines.ScrollIntoView(_rows[Math.Max(0, index - 3)]);
        Lines.ScrollIntoView(_rows[index]);
    }

    private void Jump(int direction)
    {
        var blocks = Blocks();
        if (blocks.Count == 0) return;
        int current = Math.Max(Lines.SelectedIndex, direction > 0 ? -1 : int.MaxValue);
        var next = direction > 0 ? blocks.FirstOrDefault(b => b > current, blocks[0]) : blocks.LastOrDefault(b => b < current, blocks[^1]);
        GoTo(next);
    }

    private void Next_Click(object sender, RoutedEventArgs e) => Jump(+1);
    private void Prev_Click(object sender, RoutedEventArgs e) => Jump(-1);

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
        else if (e.Key == Key.F8 && ByLine) Jump(Keyboard.Modifiers == ModifierKeys.Shift ? -1 : +1);
        else return;
        e.Handled = true;
    }
}
