using System.IO;
using System.Text;

namespace KreatonCommander.Services;

/// <summary>The text side of the command line: what "cd" means, quoting, the shell's arguments and the history.</summary>
public static class CommandText
{
    private const int HistorySize = 10;

    /// <summary>The folder of a "cd" command, with variables like %TEMP% filled in; "" for "cd" alone, null for another command.</summary>
    public static string? ChangeFolder(string text)
    {
        if (!text.Equals("cd", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("cd ", StringComparison.OrdinalIgnoreCase))
            return null;
        return Environment.ExpandEnvironmentVariables(text[2..].Trim().Trim('"'));
    }

    /// <summary>The arguments that make the shell run a command. In the template, {0} stands for the command.</summary>
    public static string ShellArguments(string template, string command) =>
        template.Replace("{0}", template.Contains("\"{0}\"") ? EscapeForQuotedArgument(command) : command);

    /// <summary>Escapes text for use inside "..." on a Windows command line (quotes and the backslashes before them).</summary>
    private static string EscapeForQuotedArgument(string text)
    {
        var sb = new StringBuilder();
        int backslashes = 0;
        foreach (var c in text)
        {
            if (c == '\\') { backslashes++; continue; }
            if (c == '"') sb.Append('\\', backslashes * 2 + 1).Append('"');
            else sb.Append('\\', backslashes).Append(c);
            backslashes = 0;
        }
        sb.Append('\\', backslashes * 2); // a trailing backslash must not escape the closing quote
        return sb.ToString();
    }

    /// <summary>
    /// Adds names or paths to a command line at a position, quoted when they have spaces and with a space on each side.
    /// Returns the new text and where the cursor goes.
    /// </summary>
    public static (string Text, int Caret) Insert(string current, int at, IEnumerable<string> names)
    {
        var text = string.Join(" ", names.Select(n => n.Contains(' ') ? $"\"{n}\"" : n));
        if (text.Length == 0) return (current, at);
        if (at > 0 && current[at - 1] != ' ') text = " " + text;
        if (at >= current.Length || current[at] != ' ') text += " ";
        return (current.Insert(at, text), at + text.Length);
    }

    /// <summary>Puts a command first in the history (once), keeping the last 10.</summary>
    public static void Remember(List<string> history, string command)
    {
        history.RemoveAll(c => c.Equals(command, StringComparison.Ordinal));
        history.Insert(0, command);
        if (history.Count > HistorySize) history.RemoveRange(HistorySize, history.Count - HistorySize);
    }

    /// <summary>The name of the program that runs the command line, e.g. "PowerShell 7".</summary>
    public static string ShellName(string shell)
    {
        var exe = Path.GetFileName(shell.Trim('"'));
        return exe.ToLowerInvariant() switch
        {
            "pwsh.exe" or "pwsh" => "PowerShell 7",
            "powershell.exe" or "powershell" => "Windows PowerShell",
            "cmd.exe" or "cmd" => "Command Prompt (cmd)",
            "wsl.exe" or "wsl" => "WSL",
            "bash.exe" or "bash" => "Bash",
            _ => exe,
        };
    }
}
