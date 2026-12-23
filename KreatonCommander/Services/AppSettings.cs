using System.Text.Json;

namespace KreatonCommander.Services;

public sealed class FolderVisit
{
    public string Path { get; set; } = "";
    public int Count { get; set; }
    public DateTime LastVisit { get; set; }
}

/// <summary>A folder pinned to a fixed position (0-based slot) in the Ctrl+D list.</summary>
public sealed class PinnedFolder
{
    public string Path { get; set; } = "";
    public int Slot { get; set; }
}

/// <summary>Persisted in %AppData%\KreatonCommander\settings.json.</summary>
public sealed class AppSettings
{
    // Panels: open tabs per side (older settings files only have LeftPath/RightPath).
    public string? LeftPath { get; set; }
    public string? RightPath { get; set; }
    public List<string>? LeftTabs { get; set; }
    public List<string>? RightTabs { get; set; }
    public int LeftActiveTab { get; set; }
    public int RightActiveTab { get; set; }

    public bool ShowHidden { get; set; } = true;
    /// <summary>File list font, size in points and extra pixels between rows.</summary>
    public string ListFontFamily { get; set; } = ListFont.DefaultFamily;
    public double ListFontSize { get; set; } = ListFont.DefaultPoints;
    public double ListLineSpacing { get; set; } = ListFont.DefaultSpacing;
    /// <summary>The last commands typed in the command line, newest first.</summary>
    public List<string> CommandHistory { get; set; } = [];
    /// <summary>The last names searched for in Find Files (Alt+F7), newest first.</summary>
    public List<string> SearchHistory { get; set; } = [];

    public const int SearchHistorySize = 10;

    /// <summary>Puts a searched-for name first in the history (once), keeping the newest ten.</summary>
    public void RecordSearch(string pattern)
    {
        pattern = pattern.Trim();
        if (pattern.Length == 0) return;
        SearchHistory.RemoveAll(p => string.Equals(p, pattern, StringComparison.OrdinalIgnoreCase));
        SearchHistory.Insert(0, pattern);
        if (SearchHistory.Count > SearchHistorySize) SearchHistory.RemoveRange(SearchHistorySize, SearchHistory.Count - SearchHistorySize);
    }
    /// <summary>Last choice in Synchronize and Compare folders: subfolders too, or only this folder's files.</summary>
    public bool SyncSubfolders { get; set; } = true;
    /// <summary>Find Files asks Everything (voidtools) for names when it is running, instead of walking the folders.</summary>
    public bool UseEverything { get; set; } = true;
    public string Editor { get; set; } = "notepad.exe";

    /// <summary>The key that starts the app or brings it to the front, such as "Ctrl+Alt+K"; null when off.</summary>
    public string? Hotkey { get; set; }

    /// <summary>Program that runs the bottom command line.</summary>
    public string CommandShell { get; set; } = DefaultShell();

    /// <summary>Arguments; {0} is replaced by the typed command. Inside "{0}" quotes are escaped.</summary>
    public string CommandArguments { get; set; } = "-NoExit -Command \"{0}\"";

    /// <summary>The menu commands (their CommandId names) on the eight buttons at the bottom, 1 to 8.</summary>
    public string[]? Buttons { get; set; }

    public List<FolderVisit> FolderVisits { get; set; } = [];
    public List<PinnedFolder> PinnedFolders { get; set; } = [];

    public double Width { get; set; } = 1200;
    public double Height { get; set; } = 750;
    public double? Left { get; set; }
    public double? Top { get; set; }
    public bool Maximized { get; set; }

    /// <summary>PowerShell 7 (pwsh) when installed, otherwise Windows PowerShell.</summary>
    public static string DefaultShell()
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in path.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                if (File.Exists(System.IO.Path.Combine(dir.Trim(), "pwsh.exe"))) return "pwsh.exe";
            }
            catch { }
        }
        return "powershell.exe";
    }

    public void RecordVisit(string folder)
    {
        var v = FolderVisits.FirstOrDefault(f => string.Equals(f.Path, folder, StringComparison.OrdinalIgnoreCase));
        if (v == null)
        {
            v = new FolderVisit { Path = folder };
            FolderVisits.Add(v);
        }
        v.Count++;
        v.LastVisit = DateTime.Now;
        if (FolderVisits.Count > 300)
            FolderVisits = FolderVisits.OrderByDescending(f => f.Count).ThenByDescending(f => f.LastVisit).Take(200).ToList();
    }

    public IEnumerable<FolderVisit> MostUsed(int count) =>
        FolderVisits.OrderByDescending(f => f.Count).ThenByDescending(f => f.LastVisit).Take(count);

    /// <summary>%AppData%\KreatonCommander: the settings and the log.</summary>
    public static string DataFolder { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KreatonCommander");

    private static string FilePath => System.IO.Path.Combine(DataFolder, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static AppSettings Load() => LoadFrom(FilePath);

    /// <summary>
    /// Reads the settings; from the backup when the file is damaged or gone. A damaged file is kept as settings.damaged.json,
    /// so the next save doesn't make it the backup.
    /// </summary>
    public static AppSettings LoadFrom(string file)
    {
        try
        {
            if (Read(file) is { } settings) return settings;
        }
        catch (JsonException ex)
        {
            Log.Error("The settings file is damaged; using the backup", ex);
            try { File.Move(file, System.IO.Path.ChangeExtension(file, ".damaged.json"), overwrite: true); }
            catch (Exception move) { Log.Error("Couldn't set the damaged settings file aside", move); }
        }
        catch (Exception ex) { Log.Error("Couldn't read the settings; using the backup", ex); }

        try { return Read(BackupOf(file)) ?? new AppSettings(); }
        catch (Exception ex)
        {
            Log.Error("Couldn't read the backup of the settings either; starting with the standard ones", ex);
            return new AppSettings();
        }
    }

    /// <summary>The settings in a file, or null when it doesn't exist.</summary>
    private static AppSettings? Read(string file) => !File.Exists(file) ? null
        : JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(file)) ?? throw new JsonException("The file holds no settings.");

    private static string BackupOf(string file) => System.IO.Path.ChangeExtension(file, ".backup.json");

    public void Save()
    {
        try { SaveTo(FilePath); }
        catch (Exception ex) { Log.Error("Couldn't save the settings", ex); }   // not fatal
    }

    /// <summary>Saves the settings and keeps the ones before as a backup. Both files are only ever replaced by a finished one.</summary>
    public void SaveTo(string file)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(this, JsonOptions);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
        try
        {
            if (File.Exists(file)) SafeFiles.Replace(null, BackupOf(file), temp => File.Copy(file, temp));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Error("Couldn't back up the settings", ex); }
        SafeFiles.Replace(null, file, temp =>
        {
            using var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write);
            stream.Write(json);
            stream.Flush(flushToDisk: true);   // on the disk before it takes the name, also when the power goes
        });
    }
}
