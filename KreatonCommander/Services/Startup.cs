using Microsoft.Win32;

namespace KreatonCommander.Services;

/// <summary>Starting with Windows: a value under the current user's Run key.</summary>
public static class Startup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Kreaton Commander";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string;
        }
    }

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(ValueName, $"\"{LaunchPath()}\"");
        else key.DeleteValue(ValueName, false);
    }

    /// <summary>
    /// The program to start. An installed copy runs from a "current" folder that updates replace, so use the
    /// launcher next to it, which always starts the latest version.
    /// </summary>
    private static string LaunchPath()
    {
        var exe = Environment.ProcessPath!;
        var dir = Path.GetDirectoryName(exe)!;
        if (string.Equals(Path.GetFileName(dir), "current", StringComparison.OrdinalIgnoreCase))
        {
            var launcher = Directory.EnumerateFiles(Path.GetDirectoryName(dir)!, "*.exe")
                .FirstOrDefault(f => !Path.GetFileName(f).Equals("Update.exe", StringComparison.OrdinalIgnoreCase));
            if (launcher != null) return launcher;
        }
        return exe;
    }
}
