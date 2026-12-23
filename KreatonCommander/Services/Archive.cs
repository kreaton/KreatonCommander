using System.IO.Compression;
using KreatonCommander.Models;

namespace KreatonCommander.Services;

/// <summary>
/// Read-only browsing of zip files as if they were folders. A location inside an archive is written as a
/// normal-looking path: C:\Downloads\pack.zip\docs\readme.txt (entry "docs/readme.txt").
/// </summary>
public static class Archive
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
        { ".zip", ".jar", ".nupkg", ".vsix" };

    private sealed record Entry(string Name, long Length, DateTime Modified);
    private sealed record CacheItem(DateTime Stamp, List<Entry> Entries);

    private static readonly Dictionary<string, CacheItem> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object CacheLock = new();

    public static bool IsArchive(string path) => Extensions.Contains(Path.GetExtension(path));

    /// <summary>Splits a virtual path into the archive file and the entry prefix ("" or "dir/sub/").</summary>
    public static bool TrySplit(string path, out string archive, out string inner)
    {
        archive = "";
        inner = "";
        path = Path.TrimEndingDirectorySeparator(path);
        int start = Path.GetPathRoot(path)?.Length ?? 0;
        for (int i = Math.Max(start, 1); i <= path.Length; i++)
        {
            if (i < path.Length && path[i] != '\\') continue;
            var prefix = path[..i];
            if (Directory.Exists(prefix)) continue;
            if (!File.Exists(prefix) || !IsArchive(prefix)) return false;
            archive = prefix;
            inner = i < path.Length ? path[(i + 1)..].Replace('\\', '/') : "";
            if (inner.Length > 0 && !inner.EndsWith('/')) inner += "/";
            return true;
        }
        return false;
    }

    private static string Normalize(string entryName) => entryName.Replace('\\', '/');

    private static List<Entry> ReadEntries(string archive)
    {
        var stamp = File.GetLastWriteTimeUtc(archive);
        lock (CacheLock)
        {
            if (Cache.TryGetValue(archive, out var c) && c.Stamp == stamp) return c.Entries;
        }
        using var zip = ZipFile.OpenRead(archive);
        var list = zip.Entries
            .Select(e => new Entry(Normalize(e.FullName), e.Length, e.LastWriteTime.LocalDateTime))
            .ToList();
        lock (CacheLock)
        {
            if (Cache.Count > 20) Cache.Clear();
            Cache[archive] = new CacheItem(stamp, list);
        }
        return list;
    }

    /// <summary>Lists one folder level of an archive as panel items.</summary>
    public static List<FileItem> List(string archive, string inner)
    {
        var entries = ReadEntries(archive);
        var items = new List<FileItem>();
        var seenDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string virtualBase = archive + (inner.Length > 0 ? "\\" + inner.TrimEnd('/').Replace('/', '\\') : "");

        // ".." leads to the parent inside the archive, or out to the folder holding it.
        string parent = inner.Length == 0
            ? Path.GetDirectoryName(archive)!
            : Path.GetDirectoryName(virtualBase)!;
        items.Add(FileItem.Parent(parent));

        bool folderExists = inner.Length == 0;
        foreach (var e in entries)
        {
            if (!e.Name.StartsWith(inner, StringComparison.OrdinalIgnoreCase)) continue;
            folderExists = true;
            var rest = e.Name[inner.Length..];
            if (rest.Length == 0) continue;
            int slash = rest.IndexOf('/');
            if (slash >= 0)
            {
                var dir = rest[..slash];
                if (dir.Length == 0 || dir is "." or ".." || !seenDirs.Add(dir)) continue;
                var prefix = inner + dir + "/";
                var dirEntry = entries.FirstOrDefault(x => string.Equals(x.Name, prefix, StringComparison.OrdinalIgnoreCase));
                // Many zip tools store no entry for a folder; then show its newest file's time
                var modified = dirEntry?.Modified ?? entries
                    .Where(x => x.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    .Select(x => x.Modified).DefaultIfEmpty(DateTime.MinValue).Max();
                items.Add(new FileItem(dir, virtualBase + "\\" + dir, true, -1, modified,
                    FileAttributes.Directory) { ArchiveFile = archive, EntryName = inner + dir + "/" });
            }
            else
            {
                items.Add(new FileItem(rest, virtualBase + "\\" + rest, false, e.Length, e.Modified,
                    FileAttributes.Normal) { ArchiveFile = archive, EntryName = e.Name });
            }
        }
        if (!folderExists) throw new DirectoryNotFoundException($"Folder not found in archive:\n{virtualBase}");
        return items;
    }

    /// <summary>Total uncompressed size of the given entries (folders as "dir/" prefixes).</summary>
    public static long MeasureEntries(string archive, IReadOnlyList<string> entryNames) =>
        ReadEntries(archive).Where(e => Matches(e.Name, entryNames)).Sum(e => e.Length);

    public static bool Matches(string name, IReadOnlyList<string> entryNames)
    {
        foreach (var n in entryNames)
        {
            if (n.EndsWith('/') ? name.StartsWith(n, StringComparison.OrdinalIgnoreCase)
                                : string.Equals(name, n, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static string TempRoot => Path.Combine(Path.GetTempPath(), "KreatonCommander");

    /// <summary>
    /// Deletes the temporary copies made for viewing, editing or dragging files out of a zip, when nothing in them has
    /// changed for <paramref name="age"/>. Only folders named the way <see cref="ExtractToTemp"/> does.
    /// </summary>
    public static void CleanTemp(TimeSpan age, string? root = null)
    {
        root ??= TempRoot;
        if (!Directory.Exists(root)) return;
        var limit = DateTime.UtcNow - age;
        foreach (var dir in new DirectoryInfo(root).EnumerateDirectories().ToList())
        {
            if (dir.Name.Length != 8 || !dir.Name.All(char.IsAsciiHexDigitLower) || SafeFiles.IsLink(dir)) continue;
            try
            {
                // A file from a zip has the date it has in there, so its creation counts too
                if (dir.CreationTimeUtc > limit || dir.LastWriteTimeUtc > limit ||
                    SafeFiles.FilesIn(dir.FullName).Any(f => f.CreationTimeUtc > limit || f.LastWriteTimeUtc > limit)) continue;
                SafeFiles.DeleteFolder(dir.FullName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // in use: next time
        }
    }

    /// <summary>Extracts entries to a fresh temp folder and returns the top-level paths (for view, open, drag, clipboard).</summary>
    public static List<string> ExtractToTemp(IReadOnlyList<FileItem> items)
    {
        var result = new List<string>();
        if (items.Count == 0 || items[0].ArchiveFile is not { } archive) return result;
        var tempDir = Path.Combine(TempRoot, Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempDir);
        var names = items.Select(i => i.EntryName!).ToList();
        string baseInner = names[0][..(names[0].TrimEnd('/').LastIndexOf('/') + 1)];

        using var zip = ZipFile.OpenRead(archive);
        foreach (var entry in zip.Entries)
        {
            var name = Normalize(entry.FullName);
            if (!Matches(name, names)) continue;
            var dst = SafeTarget(tempDir, name[baseInner.Length..]);
            if (dst == null) continue;
            if (name.EndsWith('/')) { Directory.CreateDirectory(dst); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            entry.ExtractToFile(dst, overwrite: true);
        }
        foreach (var i in items)
        {
            var p = Path.Combine(tempDir, i.Name);
            if (i.IsDirectory) Directory.CreateDirectory(p);
            result.Add(p);
        }
        return result;
    }

    /// <summary>Resolves a relative entry path under a target folder, refusing paths that escape it ("zip slip").</summary>
    public static string? SafeTarget(string targetDir, string relativeEntry)
    {
        var full = Path.GetFullPath(Path.Combine(targetDir, relativeEntry.Replace('/', '\\')));
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(targetDir)) + "\\";
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full : null;
    }
}
