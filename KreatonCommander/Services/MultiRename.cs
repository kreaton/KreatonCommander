using System.Text.RegularExpressions;

namespace KreatonCommander.Services;

/// <summary>What to replace in the names: plain text (or a regular expression) and what to put instead.</summary>
public sealed record RenameRule(string Find, string Replace, bool CaseSensitive, bool UseRegex, bool IncludeExtension);

public enum RenameStatus { Unchanged, Ok, Invalid, Duplicate, Exists }

/// <summary>One file or folder in the multi-rename list: its name now, the name it will get, and whether that can be done.</summary>
public sealed class RenameRow
{
    public required string Path { get; set; }
    public required bool IsDirectory { get; init; }
    public string Folder => System.IO.Path.GetDirectoryName(Path) ?? "";
    public string OldName => System.IO.Path.GetFileName(Path);
    public string NewName { get; set; } = "";
    public RenameStatus Status { get; set; }
    public string Message { get; set; } = "";
    public bool Changes => Status == RenameStatus.Ok;
    public bool IsProblem => Status is RenameStatus.Invalid or RenameStatus.Duplicate or RenameStatus.Exists;
}

/// <summary>
/// Renames many files and folders at once by replacing text in their names. <see cref="Preview"/> works out
/// every new name and checks it before anything happens: no two results may end up with the same name in a
/// folder, no new name may hit a file or folder that is already there, and every name must be valid in Windows.
/// <see cref="Apply"/> then renames, also when names are swapped or only change case.
/// </summary>
public static class MultiRename
{
    private static readonly char[] Invalid = System.IO.Path.GetInvalidFileNameChars();
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    /// <summary>Turns the rule into a function from old name to new name. Throws ArgumentException for a bad regular expression.</summary>
    public static Func<string, bool, string> Renamer(RenameRule rule)
    {
        if (rule.Find.Length == 0) return (name, _) => name;
        Func<string, string> replace;
        if (rule.UseRegex)
        {
            var regex = new Regex(rule.Find, RegexOptions.CultureInvariant | (rule.CaseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase));
            replace = s => regex.Replace(s, rule.Replace);
        }
        else
        {
            var cmp = rule.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            replace = s => s.Replace(rule.Find, rule.Replace, cmp);
        }
        return (name, isDirectory) =>
        {
            if (rule.IncludeExtension || isDirectory) return replace(name);
            var ext = System.IO.Path.GetExtension(name);
            var stem = name[..^ext.Length];
            return replace(stem) + ext;
        };
    }

    /// <summary>The rows with their new names and checks. Throws ArgumentException for a bad regular expression.</summary>
    public static void Preview(IReadOnlyList<RenameRow> rows, RenameRule rule)
    {
        var rename = Renamer(rule);
        foreach (var r in rows)
            r.NewName = rename(r.OldName, r.IsDirectory);
        Check(rows);
    }

    /// <summary>Checks the new names the rows already have: valid, not the same twice, not taken in the folder.</summary>
    public static void Check(IReadOnlyList<RenameRow> rows)
    {
        foreach (var r in rows)
        {
            r.Message = "";
            if (r.NewName == r.OldName) { r.Status = RenameStatus.Unchanged; continue; }
            r.Status = RenameStatus.Ok;
            if (Problem(r.NewName) is { } why) { r.Status = RenameStatus.Invalid; r.Message = why; }
        }

        var inList = new HashSet<string>(rows.Select(r => r.Path), StringComparer.OrdinalIgnoreCase);
        foreach (var folder in rows.GroupBy(r => r.Folder, StringComparer.OrdinalIgnoreCase))
        {
            // Names the rows will have afterwards: two alike is a clash, whether renamed or not
            foreach (var same in folder.GroupBy(r => r.Changes || r.Status == RenameStatus.Invalid ? r.NewName : r.OldName,
                                                StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            {
                foreach (var r in same.Where(r => r.Status == RenameStatus.Ok))
                {
                    r.Status = RenameStatus.Duplicate;
                    var others = same.Where(o => o != r).Select(o => o.OldName).ToList();
                    r.Message = $"Same new name as {string.Join(", ", others.Take(3))}{(others.Count > 3 ? "…" : "")}";
                }
            }

            // A name taken by something that stays (not in the list) can't be used
            HashSet<string> existing;
            try { existing = new HashSet<string>(Directory.EnumerateFileSystemEntries(folder.Key).Where(p => !inList.Contains(p)).Select(System.IO.Path.GetFileName)!, StringComparer.OrdinalIgnoreCase); }
            catch { existing = []; }
            foreach (var r in folder.Where(r => r.Status == RenameStatus.Ok && existing.Contains(r.NewName)))
            {
                r.Status = RenameStatus.Exists;
                r.Message = "A file or folder with this name is already there";
            }
        }
    }

    /// <summary>Why a name can't be used in Windows, or null when it can.</summary>
    public static string? Problem(string name)
    {
        if (name.Trim().Length == 0) return "The new name is empty";
        if (name.IndexOfAny(Invalid) >= 0) return "Contains a character not allowed in names: \\ / : * ? \" < > |";
        if (name.EndsWith(' ') || name.EndsWith('.')) return "A name can't end with a space or a dot";
        if (Reserved.Contains(System.IO.Path.GetFileNameWithoutExtension(name).TrimEnd())) return "A name reserved by Windows";
        if (name.Length > 255) return "Longer than 255 characters";
        return null;
    }

    /// <summary>
    /// Renames the rows that change (only when none has a problem). A row whose name another row is to get,
    /// or whose name only changes case, first gets a temporary name, so swaps and chains work. The deepest
    /// paths go first, so a file and the folder it is in can both be renamed. Returns the problems; a rename
    /// that fails is put back where possible. Each row's Path is updated to where it is now.
    /// </summary>
    public static List<string> Apply(IReadOnlyList<RenameRow> rows)
    {
        var errors = new List<string>();
        if (rows.Any(r => r.IsProblem)) { errors.Add("Some new names have problems; nothing was renamed."); return errors; }
        var renamedFolders = new List<(string Old, string New)>();

        foreach (var level in rows.Where(r => r.Changes).GroupBy(r => Depth(r.Path)).OrderByDescending(g => g.Key))
        {
            var changing = level.ToList();
            var targets = new HashSet<string>(changing.Select(r => System.IO.Path.Combine(r.Folder, r.NewName)), StringComparer.OrdinalIgnoreCase);
            var moves = changing.Select(r => (Row: r, Current: r.Path, Final: System.IO.Path.Combine(r.Folder, r.NewName))).ToList();

            // Step 1: names that are in the way of another rename (or of their own case change) step aside
            for (int i = 0; i < moves.Count; i++)
            {
                var m = moves[i];
                if (!targets.Contains(m.Current)) continue;
                var temp = TempName(m.Current);
                if (Move(m.Current, temp, m.Row.IsDirectory, errors)) moves[i] = m with { Current = temp };
                else moves[i] = m with { Final = "" };   // couldn't step aside: leave it
            }

            // Step 2: everything to its new name
            foreach (var (row, current, final) in moves)
            {
                if (final.Length == 0) continue;
                if (Move(current, final, row.IsDirectory, errors))
                {
                    if (row.IsDirectory) renamedFolders.Add((row.Path, final));
                    row.Path = final;
                    continue;
                }
                if (current != row.Path) Move(current, row.Path, row.IsDirectory, errors);   // back from the temporary name
            }
        }

        // What was inside a renamed folder is now below its new name
        foreach (var (oldDir, newDir) in renamedFolders.OrderByDescending(f => Depth(f.Old)))
            foreach (var r in rows.Where(r => r.Path.StartsWith(oldDir + "\\", StringComparison.OrdinalIgnoreCase)))
                r.Path = newDir + r.Path[oldDir.Length..];
        return errors;
    }

    /// <summary>
    /// The rows that put a finished rename back: each file or folder at its new path gets its old name again.
    /// Run <see cref="Check"/> and <see cref="Apply"/> on them.
    /// </summary>
    public static List<RenameRow> UndoRows(IEnumerable<(string OldPath, string NewPath, bool IsDirectory)> done) =>
        done.Select(d => new RenameRow { Path = d.NewPath, IsDirectory = d.IsDirectory, NewName = System.IO.Path.GetFileName(d.OldPath) })
            .ToList();

    private static int Depth(string path) => path.Count(c => c == '\\');

    private static string TempName(string path)
    {
        for (int n = 1; ; n++)
        {
            var temp = $"{path}.kc-rename-{n}";
            if (!File.Exists(temp) && !Directory.Exists(temp)) return temp;
        }
    }

    private static bool Move(string from, string to, bool isDirectory, List<string> errors)
    {
        try
        {
            if (isDirectory) Directory.Move(from, to);
            else File.Move(from, to);
            return true;
        }
        catch (Exception ex) { errors.Add($"{System.IO.Path.GetFileName(from)}: {ex.Message}"); return false; }
    }
}
