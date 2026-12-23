using System.Windows;
using System.Windows.Input;

namespace KreatonCommander.Help;

/// <summary>
/// Help for regular expressions in the multi-rename window, with samples that can be filled in there.
/// Not modal, so it can stay open beside the window while typing.
/// </summary>
public partial class RegexHelpWindow : Window
{
    private readonly Action<RegexSample> _use;

    public RegexHelpWindow(Action<RegexSample> use)
    {
        InitializeComponent();
        _use = use;
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 40);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width - 40);
    }

    /// <summary>Fills in the sample and closes, so the new names in the window behind can be seen.</summary>
    private void Use_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not RegexSample sample) return;
        Close();
        _use(sample);
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Escape or Key.F1) { Close(); e.Handled = true; }
    }
}
