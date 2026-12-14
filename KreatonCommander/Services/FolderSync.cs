
namespace KreatonCommander.Services;

public enum SyncKind { NewFolder, Copy, Update, Delete, NewerInTarget, Skipped }

/// <summary>One step of a sync. <see cref="Relative"/> is the path below the source and target folders.</summary>
public sealed record SyncAction(SyncKind Kind, string Relative, bool IsDirectory, long Bytes, int Files)
{
    public string KindText => Kind switch
    {
        SyncKind.NewFolder => "New folder",
        SyncKind.Copy => "Copy",
        SyncKind.Update => "Update",
        SyncKind.Delete => IsDirectory ? "Delete folder" : "Delete",
        SyncKind.NewerInTarget => "Newer in target (left alone)",
        _ => "Skipped (link)",
    };

    /// <summary>What the step says about the two folders, for Compare folders (which changes nothing).</summary>
    public string CompareText => Kind switch
    {
        SyncKind.NewFolder => "Folder only in source",
        SyncKind.Copy => "Only in source",
        SyncKind.Update => "Newer in source",
        SyncKind.Delete => IsDirectory ? "Folder only in target" : "Only in target",
        SyncKind.NewerInTarget => "Newer in target",
        _ => "Folder link (not compared)",
    };

    public string SizeText => IsDirectory
        ? Kind == SyncKind.Delete ? $"{Files} file(s), {Fmt.Human(Bytes)}" : ""
        : Fmt.Human(Bytes);
}

/// <summary>
/// Makes a target folder a copy of a source folder (with its subfolders, or only the files directly in it):
/// copies new files, updates files that are older in the target, and deletes what is only in the target. <see cref="Compare"/> only looks;
/// <see cref="Execute"/> changes the target. Folder links (junctions, symlinks) are never followed or deleted.
/// </summary>
public sealed class FolderSync
{
    /// <summary>FAT and network drives store times with 2-second steps; closer than this counts as the same.</summary>
    private static readonly TimeSpan TimeTolerance = TimeSpan.FromSeconds(2);

    private static readonly EnumerationOptions Entries = new() { IgnoreInaccessible = true, AttributesToSkip = 0 };

    public string Source { get; }
    public string Target { get; }
    /// <summary>False: only the files directly in the folders; subfolders on both sides are left alone.</summary>
    public bool IncludeSubfolders { get; }
    public List<SyncAction> Actions { get; } = [];
    public List<string> Errors { get; } = [];

    public FolderSync(string source, string target, bool includeSubfolders = true)
    {
        IncludeSubfolders = includeSubfolders;
        Source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        Target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));
    }

    /// <summary>Why the two folders can't be synced, or null when they can.</summary>
    public string? Problem()
    {
        if (!Directory.Exists(Source)) return $"The source folder doesn't exist:\n{Source}";
        if (!Directory.Exists(Target)) return $"The target folder doesn't exist:\n{Target}";
        if (string.Equals(Source, Target, StringComparison.OrdinalIgnoreCase)) return "Both panels show the same folder.";
        if (IsInside(Target, Source)) return "The target folder is inside the source folder, so a sync would copy it into itself.";
        if (IsInside(Source, Target)) return "The source folder is inside the target folder, so a sync would delete it.";
        return null;
    }

    private static bool IsInside(string path, string folder) =>
        path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
        (folder.EndsWith(Path.DirectorySeparatorChar) && path.StartsWith(folder, StringComparison.OrdinalIgnoreCase));

    public IEnumerable<SyncAction> Changes => Actions.Where(a => a.Kind is SyncKind.NewFolder or SyncKind.Copy or SyncKind.Update or SyncKind.Delete);
    public bool HasChanges => Changes.Any();

    // ------------------------------------------------------------------ compare

    public void Compare(IProgress<OpProgress> progress, CancellationToken ct)
    {
        Actions.Clear();
        CompareFolder("", progress, ct);
    }

    private void CompareFolder(string rel, IProgress<OpProgress> progress, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        progress.Report(new OpProgress(Path.Combine(Source, rel), 0));
        var src = ListFolder(Path.Combine(Source, rel));
        var dst = ListFolder(Path.Combine(Target, rel));

        foreach (var (name, s) in src.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            var childRel = Path.Combine(rel, name);
            dst.TryGetValue(name, out var d);

            // Files only: anything that is a folder on either side is left alone
            if (!IncludeSubfolders && (s is DirectoryInfo || d is DirectoryInfo)) continue;

            if (IsLink(s) || (d != null && IsLink(d)))
            {
                Actions.Add(new SyncAction(SyncKind.Skipped, childRel, true, 0, 0));
                continue;
            }

            if (s is DirectoryInfo)
            {
                if (d is FileInfo) Actions.Add(DeleteAction(childRel, d));   // a file where the folder should be
                if (d is not DirectoryInfo) AddNewFolder(childRel, (DirectoryInfo)s, ct);
                else CompareFolder(childRel, progress, ct);
            }
            else
            {
                var sf = (FileInfo)s;
                if (d is DirectoryInfo) Actions.Add(DeleteAction(childRel, d));   // a folder where the file should be
                if (d is not FileInfo df)
                    Actions.Add(new SyncAction(SyncKind.Copy, childRel, false, sf.Length, 1));
                else if (sf.LastWriteTimeUtc - df.LastWriteTimeUtc > TimeTolerance)
                    Actions.Add(new SyncAction(SyncKind.Update, childRel, false, sf.Length, 1));
                else if (df.LastWriteTimeUtc - sf.LastWriteTimeUtc > TimeTolerance)
                    Actions.Add(new SyncAction(SyncKind.NewerInTarget, childRel, false, df.Length, 1));
            }
        }

        // Only in the target: delete (a whole folder is one step)
        foreach (var (name, d) in dst.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (src.ContainsKey(name)) continue;
            if (!IncludeSubfolders && d is DirectoryInfo) continue;
            var childRel = Path.Combine(rel, name);
            Actions.Add(IsLink(d) ? new SyncAction(SyncKind.Skipped, childRel, true, 0, 0) : DeleteAction(childRel, d));
        }
    }

    /// <summary>A folder only in the source: create it, then copy everything in it.</summary>
    private void AddNewFolder(string rel, DirectoryInfo dir, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Actions.Add(new SyncAction(SyncKind.NewFolder, rel, true, 0, 0));
        foreach (var e in dir.EnumerateFileSystemInfos("*", Entries).OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
        {
            var childRel = Path.Combine(rel, e.Name);
            if (IsLink(e)) Actions.Add(new SyncAction(SyncKind.Skipped, childRel, true, 0, 0));
            else if (e is DirectoryInfo sub) AddNewFolder(childRel, sub, ct);
            else Actions.Add(new SyncAction(SyncKind.Copy, childRel, false, ((FileInfo)e).Length, 1));
        }
    }

    private static SyncAction DeleteAction(string rel, FileSystemInfo info)
    {
        if (info is FileInfo f) return new SyncAction(SyncKind.Delete, rel, false, f.Length, 1);
        long bytes = 0;
        int files = 0;
        try
        {
            foreach (var file in ((DirectoryInfo)info).EnumerateFiles("*", new EnumerationOptions
                     { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 }))
            {
                bytes += file.Length;
                files++;
            }
        }
        catch (IOException) { }
        return new SyncAction(SyncKind.Delete, rel, true, bytes, files);
    }

    private static Dictionary<string, FileSystemInfo> ListFolder(string path)
    {
        var map = new Dictionary<string, FileSystemInfo>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(path)) return map;
        foreach (var e in new DirectoryInfo(path).EnumerateFileSystemInfos("*", Entries)) map[e.Name] = e;
        return map;
    }

    private static bool IsLink(FileSystemInfo e) =>
        e is DirectoryInfo && e.Attributes.HasFlag(FileAttributes.ReparsePoint);

    // ------------------------------------------------------------------ execute

    /// <summary>
    /// Carries out the plan: deletions first (frees space, and clears a file standing where a folder goes),
    /// then new folders, copies and updates. Per-item problems are collected in <see cref="Errors"/>.
    /// </summary>
    public void Execute(bool toRecycleBin, IProgress<OpProgress> progress, CancellationToken ct)
    {
        Errors.Clear();
        var steps = Actions.Where(a => a.Kind == SyncKind.Delete)
            .Concat(Actions.Where(a => a.Kind is SyncKind.NewFolder or SyncKind.Copy or SyncKind.Update))
            .ToList();
        // Weigh each step by its bytes (deletes and folders count a little), so the bar moves evenly
        double total = steps.Sum(Weight), done = 0;

        foreach (var a in steps)
        {
            ct.ThrowIfCancellationRequested();
            var src = Path.Combine(Source, a.Relative);
            var dst = Path.Combine(Target, a.Relative);
            progress.Report(new OpProgress($"{a.KindText}: {a.Relative}", total > 0 ? done / total : 0));
            try
            {
                switch (a.Kind)
                {
                    case SyncKind.Delete:
                        DeleteEntry(dst, a.IsDirectory, toRecycleBin);
                        break;
                    case SyncKind.NewFolder:
                        Directory.CreateDirectory(dst);
                        break;
                    default:
                        Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                        if (File.Exists(dst))
                        {
                            var attr = File.GetAttributes(dst);
                            if (attr.HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(dst, attr & ~FileAttributes.ReadOnly);
                        }
                        using (CloudFiles.FreeAfterReading(src))   // an online-only source goes back to online-only
                            File.Copy(src, dst, overwrite: true);   // keeps the source's last-write time
                        CloudFiles.ClearPinMarks(dst);
                        break;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Errors.Add($"{a.Relative}: {ex.Message}");
            }
            done += Weight(a);
        }
        progress.Report(new OpProgress("Done", 1));
    }

    private static double Weight(SyncAction a) => a.Kind is SyncKind.Copy or SyncKind.Update ? a.Bytes + 4096 : 4096;

    private static void DeleteEntry(string path, bool isDirectory, bool toRecycleBin)
    {
        if (toRecycleBin)
        {
            // Windows would delete it for good without a word: report it instead
            if (!isDirectory && CloudFiles.IsOnlineOnly(File.GetAttributes(path)))
                throw new IOException("Cloud file that is only online: it can't go to the Recycle Bin. " +
                                      "Untick the Recycle Bin to delete it permanently.");
            RecycleBin.Send(path);   // errors become the sync's error list, no Windows dialog in between
            return;
        }
        if (isDirectory)
        {
            foreach (var f in new DirectoryInfo(path).EnumerateFiles("*", new EnumerationOptions
                     { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 }))
                if (f.IsReadOnly) f.IsReadOnly = false;
            Directory.Delete(path, recursive: true);
        }
        else
        {
            var attr = File.GetAttributes(path);
            if (attr.HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(path, attr & ~FileAttributes.ReadOnly);
            File.Delete(path);
        }
    }
}
