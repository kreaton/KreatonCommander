using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace KreatonCommander.Viewer;

/// <summary>
/// Draws only the visible lines of a file as hex, reading straight from the stream,
/// so it works for files of any size.
/// </summary>
public sealed class HexView : FrameworkElement
{
    private const int BytesPerLine = 16;
    private readonly Typeface _typeface = new("Consolas");
    private FileStream? _stream;
    private long _length;
    private long _topLine;
    private ScrollBar? _scrollBar;
    private bool _syncingScrollBar;

    public HexView()
    {
        Focusable = true;
        FocusVisualStyle = null;
    }

    public double FontSize { get; set; } = 13;
    private double LineHeight => Math.Ceiling(FontSize * 1.35);
    private long TotalLines => (_length + BytesPerLine - 1) / BytesPerLine;
    private int VisibleLines => Math.Max(1, (int)(ActualHeight / LineHeight));

    public ScrollBar? ScrollBar
    {
        get => _scrollBar;
        set
        {
            if (_scrollBar != null) _scrollBar.ValueChanged -= OnScroll;
            _scrollBar = value;
            if (_scrollBar != null) _scrollBar.ValueChanged += OnScroll;
            UpdateScrollBar();
        }
    }

    public void Open(string path)
    {
        Close();
        _stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        _length = _stream.Length;
        _topLine = 0;
        UpdateScrollBar();
        InvalidateVisual();
    }

    public void Close()
    {
        _stream?.Dispose();
        _stream = null;
        _length = 0;
    }

    public void Redraw()
    {
        UpdateScrollBar();
        InvalidateVisual();
    }

    private void OnScroll(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncingScrollBar) return;
        _topLine = (long)e.NewValue;
        InvalidateVisual();
    }

    private void ScrollTo(long line)
    {
        _topLine = Math.Clamp(line, 0, Math.Max(0, TotalLines - VisibleLines));
        UpdateScrollBar();
        InvalidateVisual();
    }

    private void UpdateScrollBar()
    {
        if (_scrollBar == null) return;
        _syncingScrollBar = true;
        _scrollBar.Minimum = 0;
        _scrollBar.Maximum = Math.Max(0, TotalLines - VisibleLines);
        _scrollBar.ViewportSize = VisibleLines;
        _scrollBar.LargeChange = VisibleLines;
        _scrollBar.SmallChange = 1;
        _scrollBar.Value = _topLine;
        _syncingScrollBar = false;
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        ScrollTo(_topLine);
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.White, null, new Rect(RenderSize)); // also makes the whole area hit-testable
        if (_stream == null) return;

        long offset = _topLine * BytesPerLine;
        int count = (int)Math.Min((long)(VisibleLines + 1) * BytesPerLine, Math.Max(0, _length - offset));
        var buffer = new byte[count];
        _stream.Position = offset;
        int read = _stream.ReadAtLeast(buffer, count, throwOnEndOfStream: false);

        double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var sb = new StringBuilder(80);
        for (int line = 0; line * BytesPerLine < read; line++)
        {
            int start = line * BytesPerLine;
            int n = Math.Min(BytesPerLine, read - start);
            sb.Clear();
            sb.Append((offset + start).ToString("X8")).Append("  ");
            for (int i = 0; i < BytesPerLine; i++)
            {
                sb.Append(i < n ? buffer[start + i].ToString("X2") + " " : "   ");
                if (i == 7) sb.Append(' ');
            }
            sb.Append(' ');
            for (int i = 0; i < n; i++)
            {
                byte b = buffer[start + i];
                sb.Append(b is >= 32 and < 127 ? (char)b : '.');
            }

            var ft = new FormattedText(sb.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                _typeface, FontSize, Brushes.Black, pixelsPerDip);
            ft.SetForegroundBrush(Brushes.SteelBlue, 0, 8);
            ft.SetForegroundBrush(Brushes.DarkSlateGray, 60, ft.Text.Length - 60);
            dc.DrawText(ft, new Point(6, line * LineHeight));
        }
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        Focus();
        base.OnMouseDown(e);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        ScrollTo(_topLine - e.Delta / 120 * 3);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        switch (e.Key)
        {
            case Key.Down: ScrollTo(_topLine + 1); break;
            case Key.Up: ScrollTo(_topLine - 1); break;
            case Key.PageDown: ScrollTo(_topLine + VisibleLines); break;
            case Key.PageUp: ScrollTo(_topLine - VisibleLines); break;
            case Key.Home when ctrl: ScrollTo(0); break;
            case Key.End when ctrl: ScrollTo(long.MaxValue); break;
            case Key.Home: ScrollTo(0); break;
            case Key.End: ScrollTo(long.MaxValue); break;
            default: return;
        }
        e.Handled = true;
    }
}
