using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KreatonCommander.Help;

/// <summary>
/// The keyboard shortcuts as a non-modal window, so it can stay open beside the app.
/// Built from <see cref="Shortcuts"/>, the same list the "Open in browser" page uses.
/// </summary>
public partial class ShortcutsWindow : Window
{
    private static readonly Brush Indigo = Frozen("#2B3A9E");
    private static readonly Brush Ink = Frozen("#1F2430");
    private static readonly Brush Soft = Frozen("#5B6475");
    private static readonly Brush Line = Frozen("#E3E6EE");
    private static readonly Brush RowLine = Frozen("#F0F1F5");
    private static readonly Brush KeyBorder = Frozen("#C9CED8");

    public ShortcutsWindow()
    {
        InitializeComponent();
        AppIcon.Source = BitmapDecoder.Create(new Uri("pack://application:,,,/Assets/KreatonCommander.ico"),
            BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.MaxBy(f => f.PixelWidth);

        // Big enough to show everything without scrolling, but never taller or wider than the screen
        var area = SystemParameters.WorkArea;
        Height = Math.Min(Height, area.Height - 40);
        Width = Math.Min(Width, area.Width - 40);

        foreach (var g in Shortcuts.Left) LeftColumn.Children.Add(GroupCard(g));
        foreach (var g in Shortcuts.Right) RightColumn.Children.Add(GroupCard(g));
    }

    private static Brush Frozen(string color)
    {
        var b = (Brush)new BrushConverter().ConvertFromString(color)!;
        b.Freeze();
        return b;
    }

    private static Border GroupCard(ShortcutGroup group)
    {
        var rows = new Grid();
        // Fixed shares rather than Auto: one long combination must not squeeze every description in the card
        rows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(47, GridUnitType.Star) });
        rows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(53, GridUnitType.Star) });

        for (int i = 0; i < group.Items.Length; i++)
        {
            var item = group.Items[i];
            rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // A thin line between rows, spanning both columns
            if (i > 0)
            {
                var sep = new Border { BorderBrush = RowLine, BorderThickness = new Thickness(0, 1, 0, 0) };
                Grid.SetRow(sep, i);
                Grid.SetColumnSpan(sep, 2);
                rows.Children.Add(sep);
            }

            var keys = new WrapPanel { Margin = new Thickness(0, 4, 12, 4), VerticalAlignment = VerticalAlignment.Center };
            for (int a = 0; a < item.Keys.Length; a++)
            {
                // Each combination is one unit, so lines only break between alternatives ("or ...")
                var combo = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 1, 0, 1) };
                if (a > 0) combo.Children.Add(Joiner("or", 6));
                var parts = Shortcuts.SplitCombo(item.Keys[a]);
                for (int p = 0; p < parts.Length; p++)
                {
                    if (p > 0) combo.Children.Add(Joiner("+", 3));
                    combo.Children.Add(KeyCap(parts[p]));
                }
                keys.Children.Add(combo);
            }
            Grid.SetRow(keys, i);
            rows.Children.Add(keys);

            var desc = new TextBlock
            {
                Text = item.Description, Foreground = Ink, TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 5, 0, 5),
            };
            Grid.SetRow(desc, i);
            Grid.SetColumn(desc, 1);
            rows.Children.Add(desc);
        }

        var body = new StackPanel();
        body.Children.Add(new TextBlock
        {
            Text = group.Title.ToUpperInvariant(), Foreground = Indigo, FontSize = 12, FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 0, 6),
        });
        body.Children.Add(rows);
        if (group.Note != null)
            body.Children.Add(new TextBlock
            {
                Text = group.Note, Foreground = Soft, FontSize = 12, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0),
            });

        return new Border
        {
            Background = Brushes.White, BorderBrush = Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10), Padding = new Thickness(16, 12, 16, 12),
            Margin = new Thickness(0, 0, 0, 16), Child = body,
        };
    }

    private static Border KeyCap(string key) => new()
    {
        Background = Brushes.White, BorderBrush = KeyBorder, BorderThickness = new Thickness(1, 1, 1, 2),
        CornerRadius = new CornerRadius(5), Padding = new Thickness(7, 1, 7, 1), MinWidth = 26,
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock
        {
            Text = key, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Ink,
            HorizontalAlignment = HorizontalAlignment.Center,
        },
    };

    private static TextBlock Joiner(string text, double margin) => new()
    {
        Text = text, Foreground = Soft, FontSize = 12, VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(margin, 0, margin, 0),
    };

    private void OpenInBrowser_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var file = Path.Combine(Path.GetTempPath(), "KreatonCommander-shortcuts.html");
            File.WriteAllText(file, Shortcuts.ToHtml());
            Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Couldn't open the page: {ex.Message}", "Keyboard shortcuts",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void TopmostBox_Changed(object sender, RoutedEventArgs e) => Topmost = TopmostBox.IsChecked == true;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Escape or Key.F1) { Close(); e.Handled = true; }
    }
}
