using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KreatonCommander.Services;

namespace KreatonCommander.Controls;

/// <summary>
/// The command line at the bottom: the folder it runs in, the box with the last commands and the shell's name.
/// It only takes the text; the main window runs the command.
/// </summary>
public partial class CommandLine : UserControl
{
    private AppSettings _settings = new();

    /// <summary>Enter was pressed; the box is emptied afterwards.</summary>
    public event EventHandler<string>? CommandEntered;

    /// <summary>Esc was pressed: back to the panel.</summary>
    public event EventHandler? Left;

    public event EventHandler? SettingsRequested;

    public CommandLine() => InitializeComponent();

    /// <summary>The folder commands run in.</summary>
    public string Folder { set => FolderText.Text = value + ">"; }

    /// <summary>Takes the history and the shell from the settings, and keeps the history there.</summary>
    public void Use(AppSettings settings)
    {
        _settings = settings;
        ShowShell();
        ShowHistory();
    }

    /// <summary>Shows which program runs the command line. Call when that setting has changed.</summary>
    public void ShowShell()
    {
        ShellNote.Text = "→ " + CommandText.ShellName(_settings.CommandShell);
        ShellNote.ToolTip = $"The command line runs with {_settings.CommandShell} {_settings.CommandArguments}\nClick to change it in Settings.";
    }

    private void ShowHistory() => Input.ItemsSource = _settings.CommandHistory.ToList();

    private TextBox? InputText => Input.Template?.FindName("PART_EditableTextBox", Input) as TextBox;

    /// <summary>Puts the cursor at the end of the command line.</summary>
    public void FocusInput()
    {
        Input.Focus();
        if (InputText is { } box)
        {
            box.Focus();
            box.CaretIndex = box.Text.Length;
        }
    }

    /// <summary>Adds names or paths at the cursor (at the end when it isn't in the box).</summary>
    public void Insert(IEnumerable<string> names, bool focus)
    {
        var box = InputText;
        var current = Input.Text;
        var (text, caret) = CommandText.Insert(current, box is { IsKeyboardFocusWithin: true } ? box.CaretIndex : current.Length, names);
        if (text == current) return;
        Input.Text = text;
        if (focus) FocusInput();
        if (box != null) box.CaretIndex = caret;
    }

    private static string[]? DroppedFiles(DragEventArgs e) =>
        e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null;

    private void Input_DragOver(object sender, DragEventArgs e)
    {
        if (DroppedFiles(e) is not { Length: > 0 }) return; // text drags keep the text box's own handling
        e.Effects = DragDropEffects.Copy & e.AllowedEffects;
        if (e.Effects == DragDropEffects.None) e.Effects = DragDropEffects.Link & e.AllowedEffects;
        e.Handled = true;
    }

    /// <summary>Files dropped here (from a panel or Explorer) go in as full paths; nothing is copied.</summary>
    private void Input_Drop(object sender, DragEventArgs e)
    {
        if (DroppedFiles(e) is not { Length: > 0 } files) return;
        e.Handled = true;
        e.Effects = DragDropEffects.Copy & e.AllowedEffects; // tells the source nothing moved
        Insert(files, focus: true);
    }

    private void ShellNote_Click(object sender, MouseButtonEventArgs e) => SettingsRequested?.Invoke(this, EventArgs.Empty);

    private void Input_KeyDown(object sender, KeyEventArgs e)
    {
        // Ctrl+V with files on the clipboard (copied in a panel or in Explorer): their full paths
        if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control && Clipboard.ContainsFileDropList())
        {
            Insert(Clipboard.GetFileDropList().Cast<string>(), focus: true);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (Input.IsDropDownOpen)
            {
                Input.IsDropDownOpen = false;
                return;
            }
            Input.Text = "";
            Left?.Invoke(this, EventArgs.Empty);
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            Input.IsDropDownOpen = false;
            var text = Input.Text.Trim();
            if (text.Length == 0) return;
            CommandText.Remember(_settings.CommandHistory, text);
            ShowHistory();
            CommandEntered?.Invoke(this, text);
            Input.SelectedIndex = -1;
            Input.Text = "";
        }
    }
}
