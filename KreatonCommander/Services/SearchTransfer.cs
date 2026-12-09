namespace KreatonCommander.Services;

/// <summary>A search result to copy or move: where it is, and which searched folder it was found under.</summary>
public sealed record TransferItem(string Path, bool IsDirectory, string Root);
/// <summary>
/// Works out where copied or moved search results go. Keeping the folders puts each one at its path below
/// the searched folder, so two results can't collide. Flattening puts them all straight into the target;
/// results with the same name are numbered "name (2).ext", "name (3).ext"... A file already in the target
/// keeps its name, so the normal overwrite question decides about it.
/// </summary>
public static class SearchTransfer
{
    public static List<(string Src, string Dst)> Plan(IEnumerable<TransferItem> items, string target, bool keepFolders,
        bool move, List<string> errors)
    {
        target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));
        var list = items.ToList();

        // Anything inside a chosen folder goes with that folder
        var folders = list.Where(i => i.IsDirectory).Select(i => Path.TrimEndingDirectorySeparator(i.Path) + "\\").ToList();
        list = list.Where(i => !folders.Any(f => i.Path.StartsWith(f, StringComparison.OrdinalIgnoreCase))).ToList();

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var plan = new List<(string, string)>();
        foreach (var item in list)
        {
            var src = Path.TrimEndingDirectorySeparator(item.Path);
            string? rel = keepFolders ? RelativeBelow(item.Root, src) : null;
            var dst = rel != null ? Path.Combine(target, rel) : Path.Combine(target, Path.GetFileName(src));

            if (!keepFolders && used.Contains(dst)) dst = Numbered(dst, used);

            if (string.Equals(src, dst, StringComparison.OrdinalIgnoreCase))
            {
                if (move) continue;                               // already there
                dst = FileOperations.UniqueCopyName(src);         // "name - copy 01.ext", as in the panels
            }
            if (item.IsDirectory && dst.StartsWith(src + "\\", StringComparison.OrdinalIgnoreCase))
            {
                errors.Add($"{src}: cannot copy a folder into itself");
                continue;
            }
            used.Add(dst);
            plan.Add((src, dst));
        }
        return plan;
    }

    /// <summary>"C:\a" + "C:\a\b\c.txt" → "b\c.txt"; null when the path isn't below the root.</summary>
    private static string? RelativeBelow(string root, string path)
    {
        var rel = Path.GetRelativePath(Path.TrimEndingDirectorySeparator(root), path);
        return rel == "." || rel.StartsWith("..") || Path.IsPathRooted(rel) ? null : rel;
    }

    /// <summary>"x\IMG.jpg" → "x\IMG (2).jpg", the first number not taken in this copy or on disk.</summary>
    private static string Numbered(string path, HashSet<string> used)
    {
        var dir = Path.GetDirectoryName(path)!;
        var name = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (int n = 2; ; n++)
        {
            var candidate = Path.Combine(dir, $"{name} ({n}){ext}");
            if (!used.Contains(candidate) && !File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        }
    }
}
