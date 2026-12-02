using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using KreatonCommander.Services;

namespace KreatonCommander.Dialogs;

public partial class SettingsDialog : Window
{
    private readonly AppSettings _settings;

    private SettingsDialog(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        ShellBox.Text = settings.CommandShell;
        ArgsBox.Text = settings.CommandArguments;
        EditorBox.Text = settings.Editor;
        HiddenCheck.IsChecked = settings.ShowHidden;
        StartupCheck.IsChecked = Startup.IsEnabled;

        _canStart = GlobalHotkey.CanStart;
        KeyBox.ItemsSource = HotkeyCombo.Keys.ToList();
        var hotkey = HotkeyCombo.Parse(settings.Hotkey);
        var shown = hotkey ?? HotkeyCombo.Default;
        _loadingHotkey = true;
        HotkeyCheck.IsChecked = hotkey != null;
        CtrlCheck.IsChecked = shown.Ctrl;
        AltCheck.IsChecked = shown.Alt;
        ShiftCheck.IsChecked = shown.Shift;
        WinCheck.IsChecked = shown.Win;
        KeyBox.SelectedItem = shown.Key;
        _loadingHotkey = false;
        UpdateHotkeyStatus();

        FontBox.ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        SizeBox.ItemsSource = new[] { "8", "8.5", "9", "9.5", "10", "10.5", "11", "12", "13", "14", "16" };
        SpacingBox.ItemsSource = Enumerable.Range(0, 11).Select(i => i.ToString()).ToList();
        SetListFont(settings.ListFontFamily, settings.ListFontSize, settings.ListLineSpacing);
    }

    private void SetListFont(string family, double points, double spacing)
    {
        _loadingFont = true;
        FontBox.Text = family;
        SizeBox.Text = points.ToString(CultureInfo.InvariantCulture);
        SpacingBox.Text = spacing.ToString(CultureInfo.InvariantCulture);
        _loadingFont = false;
        UpdatePreview();
    }

    private bool _loadingFont;

    private string ChosenFamily => string.IsNullOrWhiteSpace(FontBox.Text) ? ListFont.DefaultFamily : FontBox.Text.Trim();

    private double ChosenPoints =>
        double.TryParse(SizeBox.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            ? Math.Clamp(v, 6, 24) : ListFont.DefaultPoints;

    private double ChosenSpacing =>
        double.TryParse(SpacingBox.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            ? Math.Clamp(v, 0, 20) : ListFont.DefaultSpacing;

    private void ListFont_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingFont) return;
        // SelectionChanged fires before the text box shows the new item
        Dispatcher.BeginInvoke(UpdatePreview, System.Windows.Threading.DispatcherPriority.Background);
    }

    private void ListFontDefault_Click(object sender, RoutedEventArgs e) =>
        SetListFont(ListFont.DefaultFamily, ListFont.DefaultPoints, ListFont.DefaultSpacing);

    /// <summary>Three sample rows in the chosen font and spacing, the second one marked like in a panel.</summary>
    private void UpdatePreview()
    {
        var font = ListFont.Family(ChosenFamily);
        double size = ListFont.Pixels(ChosenPoints), height = ListFont.RowHeight(font, ChosenPoints, ChosenSpacing);
        Preview.Children.Clear();
        (string Name, string Ext, string Size, bool Marked, bool Cursor)[] rows =
        [
            ("Documents", "", "<DIR>", false, false),
            ("Budget 2026", "xlsx", "48.512", true, false),
            ("Notes", "txt", "1.204", false, true),
        ];
        foreach (var r in rows)
        {
            var row = new Grid { Height = height, Background = r.Cursor ? new SolidColorBrush(Color.FromRgb(0xCC, 0xE8, 0xFF)) : Brushes.White };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
            var brush = r.Marked ? new SolidColorBrush(Color.FromRgb(0xD0, 0, 0)) : Brushes.Black;
            var weight = r.Marked ? FontWeights.Bold : FontWeights.Normal;
            string[] texts = [r.Name, r.Ext, r.Size];
            for (int i = 0; i < 3; i++)
            {
                var t = new TextBlock
                {
                    Text = texts[i], FontFamily = font, FontSize = size, Foreground = brush, FontWeight = weight,
                    VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(i == 0 ? 6 : 0, 0, i == 2 ? 8 : 0, 0),
                    TextAlignment = i == 2 ? TextAlignment.Right : TextAlignment.Left,
                };
                Grid.SetColumn(t, i);
                row.Children.Add(t);
            }
            Preview.Children.Add(row);
        }
    }

    // ------------------------------------------------------------------ hotkey

    private readonly bool _canStart;
    private bool _loadingHotkey;

    private HotkeyCombo ChosenHotkey => new(CtrlCheck.IsChecked == true, AltCheck.IsChecked == true,
        ShiftCheck.IsChecked == true, WinCheck.IsChecked == true, KeyBox.SelectedItem is char c ? c : 'K');

    private void Hotkey_Changed(object sender, RoutedEventArgs e)
    {
        if (!_loadingHotkey) UpdateHotkeyStatus();
    }

    /// <summary>Says whether the chosen key is free, and what it will do.</summary>
    private void UpdateHotkeyStatus()
    {
        bool on = HotkeyCheck.IsChecked == true;
        HotkeyPanel.IsEnabled = on;
        if (!on)
        {
            HotkeyStatus.Text = "";
            HotkeyStatus.Visibility = Visibility.Collapsed;
            return;
        }
        HotkeyStatus.Visibility = Visibility.Visible;
        var combo = ChosenHotkey;
        var problem = HotkeyProblem(combo);
        if (problem != null)
        {
            HotkeyStatus.Foreground = new SolidColorBrush(Color.FromRgb(0xC0, 0x1C, 0x1C));
            HotkeyStatus.Text = problem;
            return;
        }
        HotkeyStatus.Foreground = new SolidColorBrush(Color.FromRgb(0x1E, 0x7B, 0x34));
        var state = GlobalHotkey.Active == combo ? $"{combo} is set." : $"{combo} is free.";
        HotkeyStatus.Text = state + " " + (combo.Win
            ? "With the Windows key, it only brings Kreaton Commander to the front while it runs: Windows can't start a program with it."
            : _canStart
                ? "It starts Kreaton Commander, or brings it to the front if it's running."
                : "This copy has no Start-menu shortcut, so the key only brings it to the front while it runs.");
    }

    /// <summary>Why the key can't be used, or null.</summary>
    private static string? HotkeyProblem(HotkeyCombo combo) =>
        !combo.HasModifier ? "Also choose Ctrl, Alt or Windows: a key with only Shift is just typing."
        : GlobalHotkey.IsTaken(combo) ? $"{combo} is taken by another program or by Windows. Choose another key."
        : null;

    /// <summary>Edits the settings in place; true when OK was pressed.</summary>
    public static bool Edit(Window owner, AppSettings settings) =>
        new SettingsDialog(settings) { Owner = owner }.ShowDialog() == true;

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        var parts = ((string)((Button)sender).Tag).Split('|');
        ShellBox.Text = parts[0];
        ArgsBox.Text = parts[1];
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ShellBox.Text))
        {
            MessageBox.Show(this, "Enter a shell program.", Title);
            return;
        }
        string? hotkey = null;
        if (HotkeyCheck.IsChecked == true)
        {
            var combo = ChosenHotkey;
            if (HotkeyProblem(combo) is { } problem)
            {
                MessageBox.Show(this, problem, Title);
                return;
            }
            hotkey = combo.ToString();
        }
        _settings.Hotkey = hotkey;
        _settings.CommandShell = ShellBox.Text.Trim();
        _settings.CommandArguments = ArgsBox.Text.Trim();
        _settings.Editor = string.IsNullOrWhiteSpace(EditorBox.Text) ? "notepad.exe" : EditorBox.Text.Trim();
        _settings.ShowHidden = HiddenCheck.IsChecked == true;
        _settings.ListFontFamily = ChosenFamily;
        _settings.ListFontSize = ChosenPoints;
        _settings.ListLineSpacing = ChosenSpacing;
        _settings.Save();
        try
        {
            if (StartupCheck.IsChecked == true || Startup.IsEnabled) Startup.Set(StartupCheck.IsChecked == true);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Couldn't change starting with Windows: " + ex.Message, Title);
        }
        DialogResult = true;
    }
}
