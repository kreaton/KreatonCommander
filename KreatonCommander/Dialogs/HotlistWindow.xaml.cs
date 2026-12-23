using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KreatonCommander.Services;

namespace KreatonCommander.Dialogs;

/// <summary>
/// The Ctrl+D list. Keys 1-9, 0, A-F open a folder; rows can be dragged to a new position (which pins
/// them there), and the pin button pins or unpins. Closes when it loses focus, like a menu.
/// </summary>
public partial class HotlistWindow : Window
{
    private const string PinGlyph = "\uE718";      // outline pin
    private const string PinnedGlyph = "\uE840";   // filled pin
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private static readonly Brush Ink = Frozen("#1F2430");
    private static readonly Brush Soft = Frozen("#5B6475");
    private static readonly Brush Indigo = Frozen("#2B3A9E");
    private static readonly Brush Gold = Frozen("#E39A0B");
    private static readonly Brush KeyBorder = Frozen("#C9CED8");
    private static readonly Brush SelectedBg = Frozen("#E4E9FB");
    private static readonly Brush DragBg = Frozen("#FFF4D6");

    private readonly AppSettings _settings;
    private readonly Func<string, bool> _exists;
    private readonly Action<string> _open;
    private List<HotlistEntry> _entries = [];
    private int _selected;

    // Dragging: the row being dragged, where the press started, and whether it has moved far enough
    private Border? _dragRow;
    private Point _dragStart;
    private bool _dragging;
    private bool _closing;

    public HotlistWindow(AppSettings settings, Func<string, bool> exists, Action<string> open)
    {
        InitializeComponent();
        _settings = settings;
        _exists = exists;
        _open = open;
        Reload();

        // Keep the whole list on screen
        Loaded += (_, _) =>
        {
            // The screen the list opened on (over the active panel), not the primary screen
            var area = ScreenArea.WorkAreaOf(this);
            if (Top + ActualHeight > area.Bottom) Top = Math.Max(area.Top, area.Bottom - ActualHeight);
            if (Left + ActualWidth > area.Right) Left = Math.Max(area.Left, area.Right - ActualWidth);
        };
    }

    private static Brush Frozen(string color)
    {
        var b = (Brush)new BrushConverter().ConvertFromString(color)!;
        b.Freeze();
        return b;
    }

    /// <summary>Rebuilds the rows from the settings, keeping the selection on <paramref name="selectPath"/> if given.</summary>
    private void Reload(string? selectPath = null)
    {
        _entries = Hotlist.Build(_settings, _exists);
        Rows.Children.Clear();
        if (_entries.Count == 0)
        {
            Rows.Children.Add(new TextBlock
            {
                Text = "No folders visited yet. Folders you open show up here, the most used first.",
                Foreground = Soft, Margin = new Thickness(10, 12, 10, 12), TextWrapping = TextWrapping.Wrap,
            });
            return;
        }
        for (int i = 0; i < _entries.Count; i++) Rows.Children.Add(MakeRow(_entries[i]));
        if (selectPath != null)
            _selected = Math.Max(0, _entries.FindIndex(e => string.Equals(e.Path, selectPath, StringComparison.OrdinalIgnoreCase)));
        Select(Math.Clamp(_selected, 0, _entries.Count - 1));
    }

    private Border MakeRow(HotlistEntry entry)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });

        var keyCap = new Border
        {
            Background = Brushes.White, BorderBrush = KeyBorder, BorderThickness = new Thickness(1, 1, 1, 2),
            CornerRadius = new CornerRadius(5), Width = 24, Height = 22, VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock
            {
                FontWeight = FontWeights.SemiBold, FontSize = 12, Foreground = Ink,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        grid.Children.Add(keyCap);

        var name = Path.GetFileName(entry.Path.TrimEnd('\\'));
        if (string.IsNullOrEmpty(name)) name = entry.Path;   // a drive root like C:\
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        text.Children.Add(new TextBlock
        {
            Text = name, FontWeight = FontWeights.SemiBold, Foreground = entry.Exists ? Ink : Soft,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        text.Children.Add(new TextBlock
        {
            Text = entry.Exists ? entry.Path : entry.Path + "  (not available)", FontSize = 11.5, Foreground = Soft,
            TextTrimming = TextTrimming.CharacterEllipsis, FontStyle = entry.Exists ? FontStyles.Normal : FontStyles.Italic,
        });
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        var visits = new TextBlock
        {
            Text = entry.Visits > 0 ? $"{entry.Visits}×" : "", Foreground = Soft, FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0),
            ToolTip = "Times visited",
        };
        Grid.SetColumn(visits, 2);
        grid.Children.Add(visits);

        var pinIcon = new TextBlock
        {
            FontFamily = IconFont, FontSize = 15, Text = entry.Pinned ? PinnedGlyph : PinGlyph,
            Foreground = entry.Pinned ? Gold : Soft,
        };
        var pin = new Button
        {
            Content = pinIcon, Width = 30, Height = 28, Cursor = Cursors.Hand, Focusable = false,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            ToolTip = entry.Pinned ? "Unpin – usage decides its place again" : "Pin to this position",
            Opacity = entry.Pinned ? 1 : 0.35, Tag = "pin",
        };
        pin.Click += (_, _) => TogglePin(entry);
        Grid.SetColumn(pin, 3);
        grid.Children.Add(pin);

        var row = new Border
        {
            Child = grid, Padding = new Thickness(8, 5, 4, 5), CornerRadius = new CornerRadius(6),
            Background = Brushes.Transparent, Cursor = Cursors.Hand, Tag = entry,
            ToolTip = entry.Path,
        };
        // An unpinned row shows its pin clearly only while the mouse is over it
        row.MouseEnter += (_, _) => { if (!_dragging) pin.Opacity = 1; };
        row.MouseLeave += (_, _) => pin.Opacity = entry.Pinned ? 1 : 0.35;
        row.PreviewMouseLeftButtonDown += Row_PreviewMouseLeftButtonDown;
        return row;
    }

    /// <summary>Highlights a row and renumbers the key caps to match the current order.</summary>
    private void Select(int index)
    {
        _selected = index;
        for (int i = 0; i < Rows.Children.Count; i++)
        {
            if (Rows.Children[i] is not Border row) continue;
            row.Background = row == _dragRow && _dragging ? DragBg : i == index ? SelectedBg : Brushes.Transparent;
            var keyText = (TextBlock)((Border)((Grid)row.Child).Children[0]).Child;
            keyText.Text = Hotlist.KeyFor(i);
        }
        if (Rows.Children.Count > index && index >= 0) ((FrameworkElement)Rows.Children[index]).BringIntoView();
    }

    private void Open(int index)
    {
        if (index < 0 || index >= _entries.Count) return;
        var entry = _entries[index];
        if (!entry.Exists) return;   // a pinned folder on a drive that isn't there now
        CloseList();
        _open(entry.Path);
    }

    private void TogglePin(HotlistEntry entry)
    {
        Hotlist.TogglePin(_settings, entry.Path, _entries.IndexOf(entry));
        _settings.Save();
        Reload(entry.Path);
    }

    /// <summary>Moves a row to a new position and saves it (the moved folder becomes pinned).</summary>
    private void Commit(string movedPath)
    {
        var order = Rows.Children.OfType<Border>().Select(r => ((HotlistEntry)r.Tag).Path).ToList();
        Hotlist.ApplyOrder(_settings, order, movedPath);
        _settings.Save();
        Reload(movedPath);
    }

    // ------------------------------------------------------------------ mouse: click opens, drag moves

    private void Row_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // The pin button handles its own click
        for (var d = e.OriginalSource as DependencyObject; d != null && d != sender; d = VisualTreeHelper.GetParent(d))
            if (d is Button) return;

        _dragRow = (Border)sender;
        _dragStart = e.GetPosition(Rows);
        _dragging = false;
        Select(Rows.Children.IndexOf(_dragRow));
        Rows.CaptureMouse();
        e.Handled = true;
    }

    private void Rows_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragRow == null || e.LeftButton != MouseButtonState.Pressed) return;
        var pos = e.GetPosition(Rows);
        if (!_dragging)
        {
            if (Math.Abs(pos.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            _dragging = true;
            Rows.Cursor = Cursors.SizeNS;
        }

        // Live reorder: the dragged row takes the place of the row under the mouse
        int from = Rows.Children.IndexOf(_dragRow);
        int to = from;
        for (int i = 0; i < Rows.Children.Count; i++)
        {
            var r = (FrameworkElement)Rows.Children[i];
            var top = r.TranslatePoint(new Point(0, 0), Rows).Y;
            if (pos.Y >= top && pos.Y < top + r.ActualHeight) { to = i; break; }
        }
        if (pos.Y < 0) to = 0;
        if (pos.Y >= Rows.ActualHeight) to = Rows.Children.Count - 1;
        if (to != from)
        {
            Rows.Children.RemoveAt(from);
            Rows.Children.Insert(to, _dragRow);
        }
        Select(to);
    }

    private void Rows_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragRow == null) return;
        var row = _dragRow;
        var wasDragging = _dragging;
        EndDrag();
        var entry = (HotlistEntry)row.Tag;
        if (wasDragging) Commit(entry.Path);
        else Open(_entries.IndexOf(entry));
    }

    private void Rows_LostMouseCapture(object sender, MouseEventArgs e)
    {
        // Capture lost without a button release (e.g. Alt+Tab): put the rows back as they were
        if (_dragRow != null && Mouse.LeftButton != MouseButtonState.Pressed)
        {
            EndDrag();
            Reload();
        }
    }

    private void EndDrag()
    {
        _dragRow = null;
        _dragging = false;
        Rows.Cursor = null;
        if (Rows.IsMouseCaptured) Rows.ReleaseMouseCapture();
    }

    // ------------------------------------------------------------------ keyboard

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        int count = _entries.Count;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Escape:
            case Key.D when ctrl:
                CloseList(); return;
            case Key.Up when ctrl: MoveSelected(-1); return;
            case Key.Down when ctrl: MoveSelected(+1); return;
            case Key.Up: if (count > 0) Select((_selected - 1 + count) % count); return;
            case Key.Down: if (count > 0) Select((_selected + 1) % count); return;
            case Key.Home: if (count > 0) Select(0); return;
            case Key.End: if (count > 0) Select(count - 1); return;
            case Key.Enter: Open(_selected); return;
            case Key.Space: if (count > 0) TogglePin(_entries[_selected]); return;
            case Key.Delete:
                if (count > 0)
                {
                    Hotlist.Remove(_settings, _entries[_selected].Path);
                    _settings.Save();
                    Reload();
                }
                return;
        }

        // 1-9, 0, A-F (also on the number pad)
        char? ch = e.Key switch
        {
            >= Key.D0 and <= Key.D9 => (char)('0' + (e.Key - Key.D0)),
            >= Key.NumPad0 and <= Key.NumPad9 => (char)('0' + (e.Key - Key.NumPad0)),
            >= Key.A and <= Key.F => (char)('A' + (e.Key - Key.A)),
            _ => null,
        };
        if (ch != null && Keyboard.Modifiers == ModifierKeys.None)
        {
            var index = Hotlist.IndexForKey(ch.Value);
            if (index >= 0 && index < count) Open(index);
            return;
        }
        e.Handled = false;
    }

    private void MoveSelected(int delta)
    {
        int to = _selected + delta;
        if (_entries.Count == 0 || to < 0 || to >= _entries.Count) return;
        var row = Rows.Children[_selected];
        Rows.Children.RemoveAt(_selected);
        Rows.Children.Insert(to, row);
        _selected = to;
        Commit(((HotlistEntry)((Border)row).Tag).Path);
    }

    // ------------------------------------------------------------------ closing

    private void ClearUnpinned_Click(object sender, RoutedEventArgs e)
    {
        Hotlist.ClearUnpinned(_settings);
        _settings.Save();
        Reload();
    }

    private void Window_Deactivated(object? sender, EventArgs e) => CloseList();

    /// <summary>Also for Alt+F4: closing deactivates the window, which must not close it once more.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _closing = true;
        base.OnClosing(e);
    }

    private void CloseList()
    {
        if (_closing) return;
        Close();
    }
}
