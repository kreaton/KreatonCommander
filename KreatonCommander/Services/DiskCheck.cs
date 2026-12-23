namespace KreatonCommander.Services;

/// <summary>
/// Whether folders are there. A sleeping disk or a server that doesn't answer can take many seconds, so the windows ask
/// through the async methods here and stay usable meanwhile.
/// </summary>
public static class DiskCheck
{
    /// <summary>A folder, or a place inside a zip file.</summary>
    public static bool LocationExists(string path) => Directory.Exists(path) || Archive.TrySplit(path, out _, out _);

    /// <summary>The path itself, or the nearest folder above it that exists; the user's own folder when none does.</summary>
    public static Task<string> NearestExistingAsync(string path) => Task.Run(() =>
    {
        string? p = path;
        while (p != null && !LocationExists(p)) p = Path.GetDirectoryName(p);
        return p ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    });

    /// <summary>
    /// Those of the paths that exist, without waiting longer than <paramref name="patience"/>: a path that hasn't been
    /// answered for by then counts as not there. Each drive or server is asked on its own, so a slow one doesn't hold up the others.
    /// </summary>
    public static async Task<HashSet<string>> ReachableAsync(IEnumerable<string> paths, TimeSpan patience, Func<string, bool>? exists = null)
    {
        exists ??= LocationExists;
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var checks = paths.Distinct(StringComparer.OrdinalIgnoreCase)
            .GroupBy(p => Path.GetPathRoot(p) ?? "", StringComparer.OrdinalIgnoreCase)
            .Select(drive => Task.Run(() =>
            {
                foreach (var path in drive)
                    if (exists(path))
                        lock (found) found.Add(path);
            })).ToList();
        await Task.WhenAny(Task.WhenAll(checks), Task.Delay(patience));
        lock (found) return new HashSet<string>(found, found.Comparer);   // late answers don't change what was returned
    }
}
