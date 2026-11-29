using System.Windows;

namespace KreatonCommander.Dialogs;

public partial class InputDialog : Window
{
    private InputDialog() => InitializeComponent();

    /// <summary>Returns the entered text, or null when cancelled.</summary>
    public static string? Ask(Window owner, string title, string prompt, string initial, int? selectLength = null)
    {
        var dlg = new InputDialog { Owner = owner, Title = title };
        dlg.PromptText.Text = prompt;
        dlg.InputBox.Text = initial;
        dlg.Loaded += (_, _) =>
        {
            dlg.InputBox.Focus();
            dlg.InputBox.Select(0, selectLength ?? initial.Length);
        };
        return dlg.ShowDialog() == true ? dlg.InputBox.Text : null;
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
