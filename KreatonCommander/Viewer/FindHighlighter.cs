using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace KreatonCommander.Viewer;

/// <summary>
/// Draws a marker over every find match in a TextBox. Only the matches on the visible
/// lines are drawn, so it stays fast on large files.
/// </summary>
public sealed class FindHighlighter : Adorner
{
    private const int MaxMatches = 100_000;
    private const int MaxDrawn = 5_000;

    private static readonly Brush MatchBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xD7, 0x00)));
    private static readonly Pen MatchPen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(0xB0, 0xE0, 0xA8, 0x00))), 1));
    private static readonly Brush CurrentBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x90, 0xFF, 0x8C, 0x00)));

    private readonly TextBox _box;
    private readonly List<int> _matches = [];
    private int _length;
    private int _current = -1;

    public FindHighlighter(TextBox box) : base(box)
    {
        _box = box;
        IsHitTestVisible = false;
        box.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => InvalidateVisual()));
        box.SizeChanged += (_, _) => InvalidateVisual();
    }

    /// <summary>Number of matches found (capped at <see cref="MaxMatches"/>).</summary>
    public int Count => _matches.Count;
    public bool Capped => _matches.Count >= MaxMatches;

    /// <summary>Finds every occurrence of <paramref name="term"/>; an empty term clears the highlights.</summary>
    public void Search(string term, StringComparison cmp)
    {
        _matches.Clear();
        _current = -1;
        _length = term.Length;
        if (_length > 0)
        {
            var text = _box.Text;
            for (int i = text.IndexOf(term, cmp); i >= 0 && _matches.Count < MaxMatches;
                 i = i + _length <= text.Length ? text.IndexOf(term, i + _length, cmp) : -1)
                _matches.Add(i);
        }
        InvalidateVisual();
    }

    public void Clear() => Search("", StringComparison.Ordinal);

    /// <summary>Marks the match starting at <paramref name="index"/> as the current one.</summary>
    public void SetCurrent(int index)
    {
        _current = index;
        InvalidateVisual();
    }

    /// <summary>1-based position of the current match among all matches, or 0.</summary>
    public int CurrentOrdinal
    {
        get
        {
            int i = _matches.BinarySearch(_current);
            return i >= 0 ? i + 1 : 0;
        }
    }

    public void Refresh() => InvalidateVisual();

    protected override void OnRender(DrawingContext dc)
    {
        if (_matches.Count == 0 || _box.Visibility != Visibility.Visible || _box.Text.Length == 0) return;

        int firstLine = _box.GetFirstVisibleLineIndex();
        int lastLine = _box.GetLastVisibleLineIndex();
        if (firstLine < 0 || lastLine < 0) return;
        int from = _box.GetCharacterIndexFromLineIndex(firstLine);
        int to = _box.GetCharacterIndexFromLineIndex(lastLine) + _box.GetLineLength(lastLine);

        var clip = ViewportRect();
        dc.PushClip(new RectangleGeometry(clip));

        // First match that ends at or after the first visible character
        int k = _matches.BinarySearch(Math.Max(0, from - _length + 1));
        if (k < 0) k = ~k;
        for (int drawn = 0; k < _matches.Count && _matches[k] <= to && drawn < MaxDrawn; k++, drawn++)
        {
            int start = _matches[k];
            bool current = start == _current;
            foreach (var r in MatchRects(start, clip))
                dc.DrawRectangle(current ? CurrentBrush : MatchBrush, MatchPen, r);
        }
        dc.Pop();
    }

    private IEnumerable<Rect> MatchRects(int start, Rect clip)
    {
        var a = _box.GetRectFromCharacterIndex(start);
        var b = _box.GetRectFromCharacterIndex(start + _length - 1, trailingEdge: true);
        if (a.IsEmpty || b.IsEmpty) yield break;
        if (Math.Abs(a.Top - b.Top) < 0.5)
        {
            yield return new Rect(new Point(a.Left, a.Top), new Point(Math.Max(b.Right, a.Left + 1), b.Bottom));
        }
        else
        {
            // Wrapped across lines: mark to the end of the first line and from the start of the last
            yield return new Rect(new Point(a.Left, a.Top), new Point(Math.Max(clip.Right, a.Left + 1), a.Bottom));
            yield return new Rect(new Point(clip.Left, b.Top), new Point(Math.Max(b.Right, clip.Left + 1), b.Bottom));
        }
    }

    /// <summary>The visible text area, excluding the scroll bars.</summary>
    private Rect ViewportRect()
    {
        if (_box.Template?.FindName("PART_ContentHost", _box) is ScrollViewer sv && sv.IsVisible)
        {
            try
            {
                return sv.TransformToAncestor(_box).TransformBounds(new Rect(0, 0, sv.ViewportWidth, sv.ViewportHeight));
            }
            catch (InvalidOperationException) { }
        }
        return new Rect(_box.RenderSize);
    }

    private static T Freeze<T>(T f) where T : Freezable
    {
        f.Freeze();
        return f;
    }
}
