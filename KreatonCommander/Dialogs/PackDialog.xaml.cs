using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;

namespace KreatonCommander.Dialogs;

/// <summary>Asks for the archive's format, name, folder and compression before packing.</summary>
public partial class PackDialog : Window
{
    private readonly string _otherFolder, _hereFolder, _zipBase, _gzBase;

    public string ResultPath { get; private set; } = "";
    public bool GZip => GzRadio.IsChecked == true;
    public CompressionLevel Level => Enum.Parse<CompressionLevel>((string)((ComboBoxItem)LevelBox.SelectedItem).Tag);

    /// <param name="items">What will be packed.</param>
    /// <param name="baseName">Suggested name without extension.</param>
    /// <param name="otherFolder">The other panel's folder, or null when it can't take files (inside a zip).</param>
    /// <param name="hereFolder">The active panel's folder.</param>
    /// <param name="singleFile">True when exactly one file (no folder) is packed, so .gz is possible.</param>
    public PackDialog(IReadOnlyList<string> items, string baseName, string? otherFolder, string hereFolder, bool singleFile)
    {
        InitializeComponent();
        _otherFolder = otherFolder ?? hereFolder;
        _hereFolder = hereFolder;
        _zipBase = baseName;
        _gzBase = items.Count == 1 ? Path.GetFileName(items[0]) : baseName;   // notes.txt -> notes.txt.gz

        HeadText.Text = items.Count == 1 ? $"Pack \"{Path.GetFileName(items[0])}\"" : $"Pack {items.Count} items";
        ItemsText.Text = string.Join(",  ", items.Take(8).Select(i => Path.GetFileName(Path.TrimEndingDirectorySeparator(i)))) +
                         (items.Count > 8 ? $"  … and {items.Count - 8} more" : "");

        OtherText.Text = "The other panel:  " + _otherFolder;
        HereText.Text = "This panel:  " + hereFolder;
        OtherRadio.IsEnabled = otherFolder != null;
        (otherFolder != null ? OtherRadio : HereRadio).IsChecked = true;

        GzRadio.IsEnabled = singleFile;
        if (!singleFile) GzRadio.ToolTip = "GZip holds a single file. Use zip for folders or several files.";
        NameBox.Text = baseName + ".zip";
        ZipRadio.IsChecked = true;

        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.Select(0, baseName.Length);
        };
    }

    // The usual names: notes.zip, but notes.txt.gz (gzip keeps the file's own extension)
    private void Format_Changed(object sender, RoutedEventArgs e)
    {
        if (NameBox == null || _zipBase == null) return;
        NameBox.Text = GZip ? _gzBase + ".gz" : _zipBase + ".zip";
    }

    private void Pack_Click(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            MessageBox.Show(this, "Enter a valid file name.", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var ext = GZip ? ".gz" : ".zip";
        if (!name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) name += ext;
        ResultPath = Path.Combine(OtherRadio.IsChecked == true ? _otherFolder : _hereFolder, name);

        if (File.Exists(ResultPath) &&
            MessageBox.Show(this, $"{ResultPath}\n\nalready exists. Replace it?", Title,
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        if (Directory.Exists(ResultPath))
        {
            MessageBox.Show(this, "There is a folder with that name.", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        DialogResult = true;
    }
}
