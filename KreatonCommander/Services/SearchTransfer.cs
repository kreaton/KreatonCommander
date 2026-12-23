namespace KreatonCommander.Services;

/// <summary>A search result to copy or move: where it is, and which searched folder it was found under.</summary>
public sealed record TransferItem(string Path, bool IsDirectory, string Root);

/// <summary>How to copy or move search results: keep their folders or flatten, and whether to skip identical files.</summary>
public sealed record TransferOptions(bool KeepFolders, bool Move, bool SkipIdentical);

/// <summary>
/// Works out where copied or moved search results go. Keeping the folders puts each one at its path below
/// the searched folder, so two results can't collide. Flattening puts them all straight into the target;
/// results with the same name are numbered "name (2).ext", "name (3).ext"... A file already in the target
/// keeps its name, so the normal overwrite question decides about it.
/// Flattening, or skipping identical files, takes a selected folder file by file, so its files land in the
/// target (flattened) and each one can be compared.
/// Skipping identical files leaves out a file whose content is already in the target (its own folder when
/// flattening, the whole target tree when keeping folders) or among the files planned before it.
/// </summary>
public static class SearchTransfer
{
    public static List<(string Src, string Dst)> Plan(IEnumerable<TransferItem> items, string target, TransferOptions options,
        List<string> errors, Action<string>? status, CancellationToken ct, out int skipped)
    {
        skipped = 0;
        target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));
        bool keepFolders = options.KeepFolders, move = options.Move;
        var list = items.ToList();

        // Anything inside a chosen folder goes with that folder
        var folders = list.Where(i => i.IsDirectory).Select(i => Path.TrimEndingDirectorySeparator(i.Path) + "\\").ToList();
        list = list.Where(i => !folders.Any(f => i.Path.StartsWith(f, StringComparison.OrdinalIgnoreCase))).ToList();

        if (!keepFolders || options.SkipIdentical) list = FilesOf(list, move, errors, ct);

        var known = options.SkipIdentical ? KnownContent(target, recurse: keepFolders, status, ct) : null;

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var plan = new List<(string, string)>();
        foreach (var item in list)
        {
            ct.ThrowIfCancellationRequested();
            var src = Path.TrimEndingDirectorySeparator(item.Path);

            if (known != null && !item.IsDirectory)
            {
                status?.Invoke($"Comparing {src}");
                if (known.Contains(src, ct)) { skipped++; continue; }
            }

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
            known?.Add(src);   // its content is in the target from now on
        }
        return plan;
    }

    /// <summary>The items with every selected folder replaced by the files in it, at any depth (hidden ones too).</summary>
    private static List<TransferItem> FilesOf(List<TransferItem> items, bool move, List<string> errors, CancellationToken ct)
    {
        var result = new List<TransferItem>();
        foreach (var item in items)
        {
            if (!item.IsDirectory) { result.Add(item); continue; }
            try
            {
                if (move && SafeFiles.IsLink(item.Path))   // moving would take the files away from the folder it points to
                {
                    errors.Add($"{item.Path}: not moved (junction / symbolic link)");
                    continue;
                }
                foreach (var f in SafeFiles.FilesIn(item.Path).Select(f => f.FullName).Order(StringComparer.OrdinalIgnoreCase))
                {
                    ct.ThrowIfCancellationRequested();
                    result.Add(new TransferItem(f, false, item.Root));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { errors.Add($"{item.Path}: {ex.Message}"); }
        }
        return result;
    }

    /// <summary>The files already in the target, by size; online-only cloud files are left out (reading them would download them).</summary>
    private static ContentIndex KnownContent(string target, bool recurse, Action<string>? status, CancellationToken ct)
    {
        var index = new ContentIndex();
        if (!Directory.Exists(target)) return index;
        status?.Invoke($"Looking at the files in {target}");
        using (CloudFiles.ExposePlaceholders())
        {
            foreach (var f in SafeFiles.FilesIn(target, recurse))
            {
                ct.ThrowIfCancellationRequested();
                if (!CloudFiles.IsOnlineOnly(f.Attributes)) index.Add(f.FullName, f.Length);
            }
        }
        return index;
    }

    /// <summary>Files by size; a file's hash is worked out only when another file of the same size is compared with it.</summary>
    private sealed class ContentIndex
    {
        private sealed class Entry(string path) { public string Path = path; public string? Hash; public bool Hashed; }
        private readonly Dictionary<long, List<Entry>> _bySize = [];
        private readonly Dictionary<string, string?> _srcHash = new(StringComparer.OrdinalIgnoreCase);

        public void Add(string path, long size)
        {
            if (size == 0) return;   // empty files are not compared
            if (!_bySize.TryGetValue(size, out var list)) _bySize[size] = list = [];
            var e = new Entry(path);
            if (_srcHash.TryGetValue(path, out var h)) { e.Hash = h; e.Hashed = true; }
            list.Add(e);
        }

        public void Add(string path)
        {
            try { Add(path, new FileInfo(path).Length); } catch { }
        }

        public bool Contains(string path, CancellationToken ct)
        {
            long size;
            try { size = new FileInfo(path).Length; } catch { return false; }
            if (size == 0 || !_bySize.TryGetValue(size, out var list)) return false;
            var hash = FileHash.Sha256(path, ct);
            _srcHash[path] = hash;
            if (hash == null) return false;
            foreach (var e in list)
            {
                if (!e.Hashed) { e.Hash = FileHash.Sha256(e.Path, ct); e.Hashed = true; }
                if (e.Hash == hash) return true;
            }
            return false;
        }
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
