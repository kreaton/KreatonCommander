using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KreatonCommander.Services;

namespace KreatonCommander.Help;

/// <summary>
/// F12: every command in the menus with its shortcut, searchable by part of a key or a name.
/// A command can be run from here, or put on one of the eight buttons at the bottom of the main window.
/// </summary>
public partial class CommandListWindow : Window
{
    private static readonly Brush Ink = Frozen("#1F2430");
    private static readonly Brush Soft = Frozen("#5B6475");
    private static readonly Brush KeyBorder = Frozen("#C9CED8");
    private static readonly Brush Blue = Frozen("#2F55D4");

    private readonly IReadOnlyList<MenuCommand> _commands;
    private readonly string[] _buttons;
    private readonly Action _buttonsChanged;

    /// <summary>The command to run once this window has closed, if the user chose one.</summary>
    public string? RunCommand { get; private set; }

    /// <param name="buttons">The eight button commands; changed in place.</param>
    /// <param name="buttonsChanged">Called after a change, so the main window can redraw its buttons.</param>
    public CommandListWindow(IReadOnlyList<MenuCommand> commands, string[] buttons, Action buttonsChanged)
    {
        InitializeComponent();
        _commands = commands;
        _buttons = buttons;
        _buttonsChanged = buttonsChanged;

        for (int i = 0; i < buttons.Length; i++)
        {
            int slot = i;
            var b = new Button { Content = (i + 1).ToString(), Style = (Style)Resources["SlotButton"] };
            b.Click += (_, _) => Assign(slot);
            SlotButtons.Children.Add(b);
        }

        Fill();
        Loaded += (_, _) => SearchBox.Focus();
    }

    private static Brush Frozen(string color)
    {
        var b = (Brush)new BrushConverter().ConvertFromString(color)!;
        b.Freeze();
        return b;
    }

    private MenuCommand? Selected => (List.SelectedItem as FrameworkElement)?.Tag as MenuCommand;

    /// <summary>Lists the commands that match the search text, keeping the selection when it still matches.</summary>
    private void Fill()
    {
        var keep = Selected?.Tag;
        var query = SearchBox.Text.Trim();
        List.Items.Clear();
        foreach (var c in _commands.Where(c => c.Matches(query)))
            List.Items.Add(Row(c));

        var again = List.Items.Cast<FrameworkElement>().FirstOrDefault(r => ((MenuCommand)r.Tag).Tag == keep);
        List.SelectedItem = again ?? (List.Items.Count > 0 ? List.Items[0] : null);
        if (List.SelectedItem != null) List.ScrollIntoView(List.SelectedItem);
        UpdateSlotButtons();
    }

    private Grid Row(MenuCommand c)
    {
        var row = new Grid { Tag = c, Margin = new Thickness(2, 3, 2, 3) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });

        var keys = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        var alternatives = c.Keys.Split(" / ", StringSplitOptions.RemoveEmptyEntries);
        for (int a = 0; a < alternatives.Length; a++)
        {
            var combo = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 1, 0, 1) };
            if (a > 0) combo.Children.Add(Joiner("or", 5));
            var parts = Shortcuts.SplitCombo(alternatives[a]);
            for (int p = 0; p < parts.Length; p++)
            {
                if (p > 0) combo.Children.Add(Joiner("+", 2));
                combo.Children.Add(KeyCap(parts[p]));
            }
            keys.Children.Add(combo);
        }
        if (alternatives.Length == 0) keys.Children.Add(Joiner("no key", 0));
        row.Children.Add(keys);

        var name = new TextBlock { Text = c.Name, Foreground = Ink, VerticalAlignment = VerticalAlignment.Center,
                                   TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(8, 0, 8, 0) };
        Grid.SetColumn(name, 1);
        row.Children.Add(name);

        var menu = new TextBlock { Text = c.Menu, Foreground = Soft, FontSize = 12, VerticalAlignment = VerticalAlignment.Center,
                                   Margin = new Thickness(0, 0, 10, 0) };
        Grid.SetColumn(menu, 2);
        row.Children.Add(menu);

        // The buttons this command is on, as the same blue numbered dots as on the buttons
        var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        for (int i = 0; i < _buttons.Length; i++)
            if (_buttons[i] == c.Tag) dots.Children.Add(Dot(i + 1));
        Grid.SetColumn(dots, 3);
        row.Children.Add(dots);
        return row;
    }

    private static Border KeyCap(string key) => new()
    {
        Background = Brushes.White, BorderBrush = KeyBorder, BorderThickness = new Thickness(1, 1, 1, 2),
        CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 0, 6, 0), MinWidth = 22,
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = key, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Ink,
                                HorizontalAlignment = HorizontalAlignment.Center },
    };

    private static TextBlock Joiner(string text, double margin) => new()
    {
        Text = text, Foreground = Soft, FontSize = 12, VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(margin, 0, margin, 0),
    };

    internal static Border Dot(int number) => new()
    {
        Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = Blue, Margin = new Thickness(3, 0, 0, 0),
        ToolTip = $"On button {number} (Alt+{number})",
        Child = new TextBlock { Text = number.ToString(), Foreground = Brushes.White, FontSize = 10, FontWeight = FontWeights.Bold,
                                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
    };

    private void UpdateSlotButtons()
    {
        var sel = Selected;
        for (int i = 0; i < SlotButtons.Children.Count; i++)
        {
            var b = (Button)SlotButtons.Children[i];
            var now = _commands.FirstOrDefault(c => c.Tag == _buttons[i]);
            b.IsEnabled = sel != null;
            b.ToolTip = (sel == null ? "" : $"Put \"{sel.Name}\" on button {i + 1} (Alt+{i + 1})\n") +
                        $"Now: {(now == null ? "empty" : now.Name)}";
        }
        RunButton.IsEnabled = sel != null;
    }

    private void Assign(int slot)
    {
        if (Selected is not { } c) return;
        _buttons[slot] = c.Tag;
        _buttonsChanged();
        Fill();
    }

    private void ResetButtons_Click(object sender, RoutedEventArgs e)
    {
        AppSettings.DefaultButtons.CopyTo(_buttons, 0);
        _buttonsChanged();
        Fill();
    }

    private void Run()
    {
        if (Selected is not { } c) return;
        RunCommand = c.Tag;
        Close();
    }

    private void Run_Click(object sender, RoutedEventArgs e) => Run();

    private void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(List, d) is ListBoxItem) Run();
    }

    private void List_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateSlotButtons();

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Fill();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;

        // Alt+1 to Alt+8: put the selected command on that button
        if (mods == ModifierKeys.Alt && SlotFor(key) is int slot)
        {
            Assign(slot);
            e.Handled = true;
            return;
        }
        if (mods != ModifierKeys.None) return;

        switch (key)
        {
            case Key.Enter:
                Run();
                e.Handled = true;
                break;
            case Key.Escape:
                Close();
                e.Handled = true;
                break;
            case Key.F12:
                Close();
                e.Handled = true;
                break;
            // The arrow keys move through the list while typing in the search box
            case Key.Down or Key.Up or Key.PageDown or Key.PageUp when List.Items.Count > 0:
                int step = key switch { Key.Down => 1, Key.Up => -1, Key.PageDown => 10, _ => -10 };
                List.SelectedIndex = Math.Clamp(List.SelectedIndex + step, 0, List.Items.Count - 1);
                List.ScrollIntoView(List.SelectedItem);
                SearchBox.Focus();
                e.Handled = true;
                break;
        }
    }

    /// <summary>The button (0-7) a key 1-8 stands for, on the main keys or the number pad.</summary>
    internal static int? SlotFor(Key key) => key switch
    {
        >= Key.D1 and <= Key.D8 => key - Key.D1,
        >= Key.NumPad1 and <= Key.NumPad8 => key - Key.NumPad1,
        _ => null,
    };
}
