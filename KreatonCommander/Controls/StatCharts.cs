using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using KreatonCommander.Services;

namespace KreatonCommander.Controls;

/// <summary>A drawn chart that lights up the part under the mouse and shows what it stands for.</summary>
public abstract class StatChart : FrameworkElement
{
    protected static readonly Brush Ink = Frozen("#191919"), SoftInk = Frozen("#5B6475"), Line = Frozen("#E3E6EE"), Baseline = Frozen("#A9B0C0");
    private readonly ToolTip _tip = new() { Placement = PlacementMode.Relative };

    /// <summary>The part under the mouse, or -1.</summary>
    protected int Hovered { get; private set; } = -1;

    protected StatChart()
    {
        _tip.PlacementTarget = this;
        Unloaded += (_, _) => _tip.IsOpen = false;
    }

    /// <summary>The part at a point, or -1.</summary>
    protected abstract int HitPart(Point p);
    protected abstract string TipFor(int part);

    protected void Redraw()
    {
        Hovered = -1;
        _tip.IsOpen = false;
        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = e.GetPosition(this);
        Hover(HitPart(p));
        if (Hovered < 0) return;
        _tip.HorizontalOffset = p.X + 14;
        _tip.VerticalOffset = p.Y + 18;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Hover(-1);
    }

    private void Hover(int part)
    {
        if (part == Hovered) return;
        Hovered = part;
        if (part >= 0) _tip.Content = TipFor(part);
        _tip.IsOpen = part >= 0;
        InvalidateVisual();
    }

    protected FormattedText Text(string text, Brush brush, double size = 12, bool bold = false) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
            size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    public static Brush Frozen(string color)
    {
        var b = (Brush)new BrushConverter().ConvertFromString(color)!;
        b.Freeze();
        return b;
    }
}

public sealed record PieSlice(string Label, double Value, Brush Fill, string Tip);

/// <summary>A pie chart, clockwise from the top, with the name and share on or beside each slice that has room for it.</summary>
public sealed class PieChart : StatChart
{
    private IReadOnlyList<PieSlice> _slices = [];
    private double _total;

    public void Show(IReadOnlyList<PieSlice> slices)
    {
        _slices = slices.Where(s => s.Value > 0).ToList();
        _total = _slices.Sum(s => s.Value);
        Redraw();
    }

    private Point Centre => new(ActualWidth / 2, ActualHeight / 2);
    private double Radius => Math.Max(0, Math.Min(ActualWidth / 2 - 90, ActualHeight / 2 - 34));   // room for the labels around it

    private static Point At(Point c, double r, double turn) =>
        new(c.X + r * Math.Sin(turn * 2 * Math.PI), c.Y - r * Math.Cos(turn * 2 * Math.PI));

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));   // so the mouse is seen everywhere
        if (_total <= 0 || Radius <= 0) return;
        var gap = new Pen(Brushes.White, 2);
        double from = 0;
        for (int i = 0; i < _slices.Count; i++)
        {
            var s = _slices[i];
            double part = s.Value / _total, to = from + part, middle = from + part / 2;
            double r = i == Hovered ? Radius + 6 : Radius;
            if (_slices.Count == 1) dc.DrawEllipse(s.Fill, null, Centre, r, r);
            else
            {
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(Centre, true, true);
                    c.LineTo(At(Centre, r, from), true, false);
                    c.ArcTo(At(Centre, r, to), new Size(r, r), 0, part > 0.5, SweepDirection.Clockwise, true, false);
                }
                dc.DrawGeometry(s.Fill, gap, g);
            }
            if (part >= 0.03)   // smaller ones would run into each other: they are in the list
            {
                var name = Text(s.Label, Ink, 13, bold: true);
                name.MaxTextWidth = 80;
                name.MaxLineCount = 1;
                name.Trimming = TextTrimming.CharacterEllipsis;
                var share = Text(part.ToString("P0"), SoftInk);
                double w = Math.Max(name.Width, share.Width), h = name.Height + share.Height;
                // Outside the rim: the text's nearest side touches the ring around the pie
                var at = At(Centre, Radius + 10, middle);
                double x = at.X - w / 2 + Math.Sin(middle * 2 * Math.PI) * w / 2;
                double y = at.Y - h / 2 - Math.Cos(middle * 2 * Math.PI) * h / 2;
                y = Math.Clamp(y, 0, Math.Max(0, ActualHeight - h));
                dc.DrawText(name, new Point(x + (w - name.Width) / 2, y));
                dc.DrawText(share, new Point(x + (w - share.Width) / 2, y + name.Height));
            }
            from = to;
        }
    }

    protected override int HitPart(Point p)
    {
        var v = p - Centre;
        if (_total <= 0 || v.Length > Radius) return -1;
        double turn = Math.Atan2(v.X, -v.Y) / (2 * Math.PI);
        if (turn < 0) turn += 1;
        double to = 0;
        for (int i = 0; i < _slices.Count; i++)
            if (turn <= (to += _slices[i].Value / _total)) return i;
        return _slices.Count - 1;
    }

    protected override string TipFor(int part) => _slices[part].Tip;
}

/// <summary>
/// Bars per month or year, with an axis from zero. When there are more bars than fit, it asks for more width than it is
/// given, for the scroll viewer around it; the axis stays at the left of what is in view.
/// </summary>
public sealed class DateBars : StatChart
{
    private const double AxisWidth = 64, Top = 12, Bottom = 40, MinSlot = 9, MaxBar = 44;
    private static readonly Brush Bar = Frozen("#257DE0"), HoverBar = Frozen("#0F4A96"), Shade = Frozen("#F1F5FC");

    private IReadOnlyList<KeyValuePair<Period, Tally>> _bars = [];
    private bool _bySize;
    private ScrollViewer? _scroll;

    public void Show(IReadOnlyList<KeyValuePair<Period, Tally>> bars, bool bySize)
    {
        _bars = bars;
        _bySize = bySize;
        Redraw();
    }

    /// <summary>The scroll viewer it sits in.</summary>
    public ScrollViewer? Scroll
    {
        get => _scroll;
        set
        {
            _scroll = value;
            if (value == null) return;
            value.ScrollChanged += (_, e) =>
            {
                if (e.ViewportWidthChange != 0) InvalidateMeasure();
                InvalidateVisual();
            };
        }
    }

    private double InView => _scroll is { ViewportWidth: > 0 } s ? s.ViewportWidth : ActualWidth;
    private double Slot => _bars.Count == 0 ? 0 : (ActualWidth - AxisWidth) / _bars.Count;
    private long ValueOf(Tally t) => _bySize ? t.Bytes : t.Files;
    private string Show(long value) => _bySize ? Fmt.Human(value) : value.ToString("N0");

    protected override Size MeasureOverride(Size available) =>
        new(Math.Max(_scroll?.ViewportWidth ?? 0, AxisWidth + _bars.Count * MinSlot), 0);

    /// <summary>The distance between the lines of an axis: at most five of them, at 1, 2 or 5 times a power of ten (of a KB, MB ...).</summary>
    public static long Step(long max, bool bytes)
    {
        double unit = 1;
        if (bytes) while (max / unit >= 1024) unit *= 1024;
        double top = max / unit, power = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(top, 1) / 5)));
        double step = new[] { 1, 2, 5, 10 }.Select(n => n * power).First(s => top / s <= 5);
        return Math.Max(1, (long)Math.Round(step * unit));
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.White, null, new Rect(RenderSize));
        double height = ActualHeight - Top - Bottom, bottom = Top + height;
        if (_bars.Count == 0 || height <= 0) return;
        long max = Math.Max(1, _bars.Max(b => ValueOf(b.Value)));
        long step = Step(max, _bySize);
        double scale = height / (Math.Ceiling((double)max / step) * step);
        double left = _scroll?.HorizontalOffset ?? 0, right = left + InView, slot = Slot;

        if (Hovered >= 0) dc.DrawRectangle(Shade, null, new Rect(AxisWidth + Hovered * slot, Top, slot, height));
        var grid = new Pen(Line, 1);
        for (long v = step; v * scale <= height + 0.5; v += step)
            dc.DrawLine(grid, new Point(left, Snap(bottom - v * scale)), new Point(right, Snap(bottom - v * scale)));

        int first = Math.Max(0, (int)((left - AxisWidth) / slot)), last = Math.Min(_bars.Count - 1, (int)((right - AxisWidth) / slot) + 1);
        double width = Math.Clamp(slot - 2, 1, MaxBar);
        for (int i = first; i <= last; i++)
        {
            long value = ValueOf(_bars[i].Value);
            if (value == 0) continue;
            double x = AxisWidth + (i + 0.5) * slot - width / 2, h = Math.Max(1, value * scale), round = Math.Min(4, Math.Min(width / 2, h));
            var g = new StreamGeometry();   // round at the top, square on the axis
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(x, bottom), true, true);
                c.LineTo(new Point(x, bottom - h + round), false, false);
                c.ArcTo(new Point(x + round, bottom - h), new Size(round, round), 0, false, SweepDirection.Clockwise, false, false);
                c.LineTo(new Point(x + width - round, bottom - h), false, false);
                c.ArcTo(new Point(x + width, bottom - h + round), new Size(round, round), 0, false, SweepDirection.Clockwise, false, false);
                c.LineTo(new Point(x + width, bottom), false, false);
            }
            dc.DrawGeometry(i == Hovered ? HoverBar : Bar, null, g);
        }
        DrawDates(dc, bottom, slot);

        // The axis, over what is scrolled away behind it
        dc.DrawRectangle(Brushes.White, null, new Rect(left, 0, AxisWidth - 4, ActualHeight));
        for (long v = 0; v * scale <= height + 0.5; v += step)
        {
            var t = Text(Show(v), SoftInk);
            dc.DrawText(t, new Point(left + AxisWidth - 10 - t.Width, bottom - v * scale - t.Height / 2));
        }
        dc.DrawLine(new Pen(Baseline, 1), new Point(left + AxisWidth - 4, Snap(bottom)), new Point(right, Snap(bottom)));
    }

    private static double Snap(double y) => Math.Floor(y) + 0.5;

    /// <summary>Month numbers where they fit, with the year below its first month; or the years alone.</summary>
    private void DrawDates(DrawingContext dc, double bottom, double slot)
    {
        bool months = _bars[0].Key.Month != 0;
        bool monthNumbers = months && slot >= 18;
        double freeFrom = 0;
        for (int i = 0; i < _bars.Count; i++)
        {
            var p = _bars[i].Key;
            double middle = AxisWidth + (i + 0.5) * slot;
            if (monthNumbers)
            {
                var m = Text(p.Month.ToString(), SoftInk, 11);
                dc.DrawText(m, new Point(middle - m.Width / 2, bottom + 4));
            }
            if (months && p.Month != 1 && i != 0) continue;
            var y = Text(p.Year.ToString(), Ink);
            double x = months ? middle - slot / 2 + 2 : middle - y.Width / 2;
            // The first, partial year gives way to the next one when they would overlap
            if (i == 0 && months && (13 - p.Month) * slot < y.Width + 8 && _bars.Count > 13 - p.Month) continue;
            if (x < freeFrom) continue;
            if (months && i != 0)
                dc.DrawLine(new Pen(Baseline, 1), new Point(Snap(middle - slot / 2), bottom), new Point(Snap(middle - slot / 2), bottom + (monthNumbers ? 34 : 18)));
            dc.DrawText(y, new Point(x, bottom + (monthNumbers ? 19 : 4)));
            freeFrom = x + y.Width + 8;
        }
    }

    protected override int HitPart(Point p)
    {
        double axis = (_scroll?.HorizontalOffset ?? 0) + AxisWidth;
        if (_bars.Count == 0 || p.X < axis || p.Y < Top || p.Y > ActualHeight - Bottom) return -1;
        int i = (int)((p.X - AxisWidth) / Slot);
        return i < _bars.Count ? i : -1;
    }

    protected override string TipFor(int part)
    {
        var (period, t) = _bars[part];
        return $"{period}\n{t.Files:N0} {(t.Files == 1 ? "file" : "files")}, {Fmt.Human(t.Bytes)}";
    }
}
