using System.Text.Json;

namespace KreatonCommander.Services;

/// <summary>Persisted in %AppData%\KreatonCommander\settings.json.</summary>
public sealed class AppSettings
{
    public string? LeftPath { get; set; }
    public string? RightPath { get; set; }
    public bool ShowHidden { get; set; } = true;
    public string Editor { get; set; } = "notepad.exe";
    public double Width { get; set; } = 1200;
    public double Height { get; set; } = 750;
    public double? Left { get; set; }
    public double? Top { get; set; }
    public bool Maximized { get; set; }

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KreatonCommander", "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch { /* corrupt settings: start fresh */ }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch { /* not fatal */ }
    }
}
