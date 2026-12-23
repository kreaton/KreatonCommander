namespace KreatonCommander.Services;

/// <summary>
/// The log file, %AppData%\KreatonCommander\log.txt: starts, errors and what file operations could not do. It stays on
/// this computer. It can hold file names, never file contents. Help → Open log file shows it.
/// </summary>
public static class Log
{
    /// <summary>At this size the file becomes log.old.txt and a new one starts.</summary>
    private const long MaxBytes = 512 * 1024;

    private static readonly object Lock = new();

    /// <summary>The log file, or null until <see cref="Start"/>: then nothing is written (as in the tests).</summary>
    public static string? FilePath { get; private set; }

    public static void Start(string file)
    {
        FilePath = file;
        Info($"--- Kreaton Commander {BuildInfo.Display} started on {Environment.OSVersion.VersionString}");
    }

    public static void Info(string message) => Write("     ", message);

    public static void Error(string message, Exception? exception = null) =>
        Write("ERROR", exception == null ? message : $"{message}: {exception}");

    private static void Write(string level, string message)
    {
        if (FilePath is not { } file) return;
        try
        {
            lock (Lock)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                if (new FileInfo(file) is { Exists: true, Length: > MaxBytes })
                    File.Move(file, Path.ChangeExtension(file, ".old.txt"), overwrite: true);
                File.AppendAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} {message}{Environment.NewLine}");
            }
        }
        catch { /* a log that can't be written must not cause errors itself */ }
    }
}
