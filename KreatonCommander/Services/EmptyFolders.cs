using System.IO;

namespace KreatonCommander.Services;

/// <summary>
/// Finds and removes empty folders: folders with no files anywhere below them, only other empty folders.
/// Hidden and system files count as files. Links (junctions, symlinks) and folders that can't be read
/// are never treated as empty.
/// </summary>
public static class EmptyFolders
{
    private static readonly EnumerationOptions Everything = new()
    {
        AttributesToSkip = 0,
        IgnoreInaccessible = false,
        RecurseSubdirectories = false,
    };

    /// <summary>
    /// Every empty folder under the roots, deepest first, so they can be removed in that order.
    /// A root that is empty itself is included when <paramref name="includeRoots"/> is true.
    /// </summary>
    public static List<string> Find(IEnumerable<string> roots, bool includeRoots, CancellationToken ct)
    {
        var found = new List<string>();
        foreach (var root in roots)
        {
            if (IsLink(root)) continue;
            if (includeRoots)
                Scan(root, found, ct);
            else
                foreach (var sub in SubfoldersOrNull(root) ?? [])
                    Scan(sub, found, ct);
        }
        return found;
    }

    /// <summary>The empty folders that aren't inside another empty folder: what the user sees disappear.</summary>
    public static List<string> TopMost(IReadOnlyList<string> empty)
    {
        var set = new HashSet<string>(empty, StringComparer.OrdinalIgnoreCase);
        return empty.Where(p => Path.GetDirectoryName(p) is not { } parent || !set.Contains(parent))
                    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                    .ToList();
    }

    /// <summary>
    /// Removes the folders deepest first. Each is removed only if it is still empty, so a file
    /// created since the scan is never lost. Returns the errors, one line per folder.
    /// </summary>
    public static List<string> Remove(IReadOnlyList<string> deepestFirst, CancellationToken ct)
    {
        var errors = new List<string>();
        foreach (var dir in deepestFirst)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var info = new DirectoryInfo(dir);
                if (!info.Exists) continue;
                if (info.Attributes.HasFlag(FileAttributes.ReadOnly))
                    info.Attributes &= ~FileAttributes.ReadOnly;
                Directory.Delete(dir, recursive: false); // fails if anything is in it
            }
            catch (Exception ex)
            {
                errors.Add($"{dir}: {ex.Message}");
            }
        }
        return errors;
    }

    /// <summary>Adds the empty folders in and below <paramref name="dir"/> to the list and says whether it is empty.</summary>
    private static bool Scan(string dir, List<string> found, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (IsLink(dir)) return false;
        try
        {
            bool empty = !Directory.EnumerateFiles(dir, "*", Everything).Any();
            foreach (var sub in Directory.EnumerateDirectories(dir, "*", Everything).ToList())
                empty &= Scan(sub, found, ct);
            if (empty) found.Add(dir);
            return empty;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static IEnumerable<string>? SubfoldersOrNull(string dir)
    {
        try { return Directory.EnumerateDirectories(dir, "*", Everything).ToList(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static bool IsLink(string dir)
    {
        try { return File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint); }
        catch { return true; }
    }
}
