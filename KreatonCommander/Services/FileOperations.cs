using System.Diagnostics;

namespace KreatonCommander.Services;

/// <summary>Something to delete; IsCloud changes the wording of the question.</summary>
public sealed record DeleteTarget(string Path, bool IsDirectory, bool IsCloud);

/// <summary>OverwriteAllOlderOrSameSize: from here on, overwrite a target that is older than the source
/// or has the same size; skip the rest. Rename: keep both, the new file gets the name in
/// <see cref="ConflictAnswer.NewName"/>; RenameAll: keep both from here on, as "name - copy 01.ext".</summary>
public enum ConflictChoice { Overwrite, OverwriteAll, OverwriteAllOlderOrSameSize, Rename, RenameAll, Skip, SkipAll, Cancel }

/// <summary>The answer to "the target file exists"; NewName is the full new target path for Rename.</summary>
public readonly record struct ConflictAnswer(ConflictChoice Choice, string? NewName = null);

public readonly record struct OpProgress(string CurrentItem, double Fraction);

/// <summary>The answer to "the file is locked by ...".</summary>
public enum LockedChoice { Retry, Skip, Cancel }

/// <summary>A program has the file open; the message names it.</summary>
public sealed class FileLockedException(string message, Exception inner) : IOException(message, inner);

/// <summary>
/// Copy / move / delete engine. Runs on a background thread; conflicts are resolved through
/// a callback (which the UI marshals to a dialog). Per-item errors are collected, not thrown.
/// </summary>
public sealed class FileOperations(IProgress<OpProgress> progress, Func<string, string, ConflictAnswer> askConflict)
{
    private const long StreamCopyThreshold = 16L * 1024 * 1024; // bigger files get byte-level progress

    private ConflictChoice? _conflictForAll;
    private long _totalBytes;
    private long _doneBytes;
    private readonly Stopwatch _reportClock = Stopwatch.StartNew();
    private string _currentItem = "";

    public List<string> Errors { get; } = [];

    public static long MeasureDirectory(string path)
    {
        try { return SafeFiles.FilesIn(path).Sum(f => f.Length); }
        catch { return 0; }
    }

    private static long Measure(string path) =>
        Directory.Exists(path) ? MeasureDirectory(path) : new FileInfo(path).Length;

    private static bool SameVolume(string a, string b) =>
        string.Equals(Path.GetPathRoot(a), Path.GetPathRoot(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>Shows a line of status in the progress window (e.g. while comparing before a copy).</summary>
    public void ReportStatus(string text) => Report(text, true);

    private void Report(string item, bool force = false)
    {
        _currentItem = item;
        if (!force && _reportClock.ElapsedMilliseconds < 50) return;
        _reportClock.Restart();
        progress.Report(new OpProgress(_currentItem, _totalBytes > 0 ? (double)_doneBytes / _totalBytes : 0));
    }

    // ------------------------------------------------------------------ copy / move

    private static void RefuseArchive(string target)
    {
        if (!Directory.Exists(target) && Archive.TrySplit(target, out _, out _))
            throw new IOException("Copying into archives is not supported yet.");
    }

    /// <summary>
    /// target: an existing folder (items go inside it), or - for a single source - a new full path (copy as/rename).
    /// For several sources a non-existing target is created as a folder.
    /// </summary>
    public void CopyOrMove(IReadOnlyList<string> sources, string target, bool move, CancellationToken ct)
    {
        RefuseArchive(target);
        bool targetIsDir = Directory.Exists(target) || target.EndsWith(Path.DirectorySeparatorChar) || sources.Count > 1;
        target = Path.TrimEndingDirectorySeparator(target);

        var pairs = new List<(string Src, string Dst)>();
        foreach (var src in sources)
        {
            var dst = targetIsDir ? Path.Combine(target, Path.GetFileName(Path.TrimEndingDirectorySeparator(src))) : target;
            if (string.Equals(src, dst, StringComparison.OrdinalIgnoreCase))
            {
                if (move) continue;              // moving onto itself: nothing to do
                dst = UniqueCopyName(src);       // copy into the same folder: "name - copy 01.ext"
            }
            if (Directory.Exists(src) && dst.StartsWith(src + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                Errors.Add($"{src}: cannot copy a folder into itself");
                continue;
            }
            pairs.Add((src, dst));
        }
        if (targetIsDir) Directory.CreateDirectory(target);
        CopyOrMovePairs(pairs, move, ct);
    }

    /// <summary>
    /// Copies or moves each source to its own full target path (Find Files: kept folders or flattened).
    /// Missing parent folders are created. Same overwrite questions and progress as a normal copy.
    /// </summary>
    public void CopyOrMovePairs(IReadOnlyList<(string Src, string Dst)> plan, bool move, CancellationToken ct)
    {
        var pairs = new List<(string Src, string Dst)>();
        foreach (var (src, dst) in plan)
        {
            try { Directory.CreateDirectory(Path.GetDirectoryName(dst)!); pairs.Add((src, dst)); }
            catch (Exception ex) { Errors.Add($"{dst}: {ex.Message}"); }
        }

        // Fast path: a move within one volume is just a rename.
        if (move)
        {
            var remaining = new List<(string, string)>();
            foreach (var (src, dst) in pairs)
            {
                ct.ThrowIfCancellationRequested();
                if (SameVolume(src, dst) && !File.Exists(dst) && !Directory.Exists(dst))
                {
                    try
                    {
                        Report(src, true);
                        if (Directory.Exists(src)) Directory.Move(src, dst);
                        else File.Move(src, dst);
                        continue;
                    }
                    catch (IOException) { /* fall back to copy+delete */ }
                    catch (UnauthorizedAccessException ex) { Errors.Add($"{src}: {ex.Message}"); continue; }
                }
                remaining.Add((src, dst));
            }
            pairs = remaining;
        }

        Report("Calculating size...", true);
        _totalBytes = pairs.Sum(p => { ct.ThrowIfCancellationRequested(); return SafeMeasure(p.Src); });

        foreach (var (src, dst) in pairs)
        {
            ct.ThrowIfCancellationRequested();
            if (Directory.Exists(src)) CopyDirectory(src, dst, move, ct);
            else CopyFile(src, dst, move, ct);
        }
        Report("Done", true);
    }

    private long SafeMeasure(string path)
    {
        try { return Measure(path); }
        catch { return 0; }
    }

    private void CopyDirectory(string src, string dst, bool move, CancellationToken ct)
    {
        try
        {
            // Copying a chosen link copies what is in it. Moving would take the files away from the folder it points to.
            if (move && SafeFiles.IsLink(src))
            {
                Errors.Add($"{src}: not moved (junction / symbolic link)");
                return;
            }
            Directory.CreateDirectory(dst);
            foreach (var file in Directory.EnumerateFiles(src))
            {
                ct.ThrowIfCancellationRequested();
                CopyFile(file, Path.Combine(dst, Path.GetFileName(file)), move, ct);
            }
            foreach (var dir in Directory.EnumerateDirectories(src))
            {
                ct.ThrowIfCancellationRequested();
                if (SafeFiles.IsLink(dir))
                {
                    Errors.Add($"{dir}: skipped (junction / symbolic link)");
                    continue;
                }
                CopyDirectory(dir, Path.Combine(dst, Path.GetFileName(dir)), move, ct);
            }
            if (move)
            {
                try { Directory.Delete(src); } catch { /* not empty because something was skipped */ }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { Errors.Add($"{src}: {ex.Message}"); }
    }

    /// <param name="ask">False: replace an existing target without asking (a sync, which was confirmed as a whole).</param>
    private void CopyFile(string src, string dst, bool move, CancellationToken ct, bool ask = true)
    {
        long length = 0;
        try
        {
            length = new FileInfo(src).Length;
            Report(src);

            if (!ask)
            {
                if (File.Exists(dst)) SafeFiles.ClearReadOnly(dst);
            }
            else if (!ShouldWrite(src, ref dst))
            {
                _doneBytes += length;
                return;
            }

            var target = dst;
            WithLockRetry([src, dst], () => WriteFile(src, target, move, length, ct));
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _doneBytes += length;
            Errors.Add($"{src}: {ex.Message}");
        }
    }

    private void WriteFile(string src, string dst, bool move, long length, CancellationToken ct)
    {
        if (move && SameVolume(src, dst))
        {
            try
            {
                File.Move(src, dst, overwrite: true);
                _doneBytes += length;
                return;
            }
            // A cloud provider (iCloud Drive) refuses renaming a file out of its folder:
            // "The operation is not supported by the cloud sync provider." Copy and delete instead.
            catch (IOException) when (File.Exists(src)) { }
        }

        // An online-only cloud file is downloaded to be copied; when it stays (copy), free it up again
        using (move ? default : CloudFiles.FreeAfterReading(src))
        {
            // Written beside the target and renamed when complete: Cancel or an error leaves an existing target as it was
            SafeFiles.Replace(src, dst, temp =>
            {
                if (length < StreamCopyThreshold)
                {
                    File.Copy(src, temp);
                    _doneBytes += length;
                }
                else
                {
                    StreamCopy(src, temp, ct);
                }
            });
        }
        CloudFiles.ClearPinMarks(dst);

        if (move) SafeFiles.DeleteFile(src);
        Report(src);
    }

    private void StreamCopy(string src, string dst, CancellationToken ct)
    {
        var buffer = new byte[1024 * 1024];
        using (var input = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1, FileOptions.SequentialScan))
        using (var output = new FileStream(dst, FileMode.Create, FileAccess.Write, FileShare.None, 1))
        {
            output.SetLength(input.Length);
            int n;
            while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                output.Write(buffer, 0, n);
                _doneBytes += n;
                Report(src);
            }
            output.SetLength(output.Position);   // the source may have become shorter meanwhile
        }
        var fi = new FileInfo(src);
        File.SetCreationTimeUtc(dst, fi.CreationTimeUtc);
        File.SetLastWriteTimeUtc(dst, fi.LastWriteTimeUtc);
        File.SetAttributes(dst, fi.Attributes);
    }

    /// <summary>False when the user chose to skip an existing target. Throws on Cancel.
    /// Rename changes <paramref name="dst"/> to the new name, so both files are kept.</summary>
    private bool ShouldWrite(string src, ref string dst)
    {
        if (!File.Exists(dst)) return true;
        var answer = _conflictForAll is { } all ? new ConflictAnswer(all) : askConflict(src, dst);
        var choice = answer.Choice;
        if (choice is ConflictChoice.OverwriteAll or ConflictChoice.OverwriteAllOlderOrSameSize
                   or ConflictChoice.RenameAll or ConflictChoice.SkipAll)
            _conflictForAll = choice;
        if (choice == ConflictChoice.Cancel) throw new OperationCanceledException();
        if (choice is ConflictChoice.Skip or ConflictChoice.SkipAll) return false;
        if (choice is ConflictChoice.Rename or ConflictChoice.RenameAll)
        {
            var renamed = choice == ConflictChoice.Rename && !string.IsNullOrEmpty(answer.NewName)
                ? answer.NewName
                : UniqueCopyName(dst);
            dst = renamed;
            return ShouldWrite(src, ref dst);   // asks again in the rare case that name got taken meanwhile
        }
        if (choice == ConflictChoice.OverwriteAllOlderOrSameSize)
        {
            var s = new FileInfo(src);
            var d = new FileInfo(dst);
            if (d.LastWriteTimeUtc >= s.LastWriteTimeUtc && d.Length != s.Length) return false;
        }
        SafeFiles.ClearReadOnly(dst);
        return true;
    }

    /// <summary>"report.txt" -> "report - copy 01.txt" (next free number); folders the same without extension.</summary>
    public static string UniqueCopyName(string path)
    {
        var dir = Path.GetDirectoryName(path)!;
        var name = Path.GetFileName(path);
        bool isDir = Directory.Exists(path);
        string baseName = name, ext = "";
        int dot = name.LastIndexOf('.');
        if (!isDir && dot > 0) { baseName = name[..dot]; ext = name[dot..]; }
        for (int n = 1; ; n++)
        {
            var candidate = Path.Combine(dir, $"{baseName} - copy {n:00}{ext}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        }
    }

    // ------------------------------------------------------------------ extract from zip

    /// <summary>Extracts entries (files, or folders as "dir/" prefixes) below <paramref name="baseInner"/> into targetDir.</summary>
    public void ExtractFromArchive(string archive, IReadOnlyList<string> entryNames, string baseInner, string targetDir,
        CancellationToken ct)
    {
        RefuseArchive(targetDir);
        Directory.CreateDirectory(targetDir);
        _totalBytes = Archive.MeasureEntries(archive, entryNames);
        using var zip = System.IO.Compression.ZipFile.OpenRead(archive);
        var buffer = new byte[1024 * 1024];
        foreach (var entry in zip.Entries)
        {
            ct.ThrowIfCancellationRequested();
            var name = entry.FullName.Replace('\\', '/');
            if (!Archive.Matches(name, entryNames)) continue;
            var dst = Archive.SafeTarget(targetDir, name[baseInner.Length..]);
            var display = archive + "\\" + name.Replace('/', '\\');
            if (dst == null) { Errors.Add($"{display}: unsafe path, skipped"); continue; }
            try
            {
                if (name.EndsWith('/')) { Directory.CreateDirectory(dst); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                Report(display);
                if (!ShouldWrite(display, ref dst)) { _doneBytes += entry.Length; continue; }
                SafeFiles.Replace(null, dst, temp =>
                {
                    using (var input = entry.Open())
                    using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        int n;
                        while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            ct.ThrowIfCancellationRequested();
                            output.Write(buffer, 0, n);
                            _doneBytes += n;
                            Report(display);
                        }
                    }
                    File.SetLastWriteTime(temp, entry.LastWriteTime.LocalDateTime);
                });
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { Errors.Add($"{display}: {ex.Message}"); }
        }
        Report("Done", true);
    }

    // ------------------------------------------------------------------ delete

    /// <summary>
    /// Asked (from the worker thread) with cloud files and folders that can't go to the Recycle Bin;
    /// true deletes them permanently. Unset: they are reported as errors.
    /// </summary>
    public Func<IReadOnlyList<string>, bool>? ConfirmPermanentCloudDelete { get; init; }

    public void Delete(IReadOnlyList<string> paths, bool toRecycleBin, CancellationToken ct)
    {
        _totalBytes = paths.Count * DeleteWeight;
        DeleteItems(paths, toRecycleBin, null, ct);
        Report("Done", true);
    }

    /// <summary>What deleting one item counts for in the progress bar, in bytes copied.</summary>
    private const long DeleteWeight = 4096;

    /// <param name="beforeEach">Called before each delete; what it throws stops the operation.</param>
    private void DeleteItems(IReadOnlyList<string> paths, bool toRecycleBin, Action? beforeEach, CancellationToken ct)
    {
        var notRecyclable = new List<string>();
        foreach (var path in paths)
        {
            ct.ThrowIfCancellationRequested();
            beforeEach?.Invoke();
            Report(path, true);
            try
            {
                bool isDir = Directory.Exists(path);
                if (!toRecycleBin) WithLockRetry([path], () => DeletePermanently(path, isDir));
                // Windows deletes an online-only cloud file for good, without a word, when asked to recycle it
                else if (!isDir && CloudFiles.IsOnlineOnly(File.GetAttributes(path))) notRecyclable.Add(path);
                else
                {
                    try { WithLockRetry([path], () => RecycleBin.Send(path)); }
                    // e.g. iCloud Drive: "The operation is not supported by the cloud sync provider."
                    catch (IOException e) when (e is not FileLockedException && IsCloud(path)) { notRecyclable.Add(path); }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException && !ct.IsCancellationRequested)
            {
                Errors.Add($"{path}: {ex.Message}");
            }
            _doneBytes += DeleteWeight;
        }

        if (notRecyclable.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            if (ConfirmPermanentCloudDelete?.Invoke(notRecyclable) == true)
            {
                foreach (var path in notRecyclable)
                {
                    ct.ThrowIfCancellationRequested();
                    beforeEach?.Invoke();
                    Report(path, true);
                    try { WithLockRetry([path], () => DeletePermanently(path, Directory.Exists(path))); }
                    catch (Exception ex) when (ex is not OperationCanceledException && !ct.IsCancellationRequested) { Errors.Add($"{path}: {ex.Message}"); }
                }
            }
            else if (ConfirmPermanentCloudDelete == null)
            {
                foreach (var path in notRecyclable)
                    Errors.Add($"{path}: cloud file, can't go to the Recycle Bin");
            }
        }
    }

    // ------------------------------------------------------------------ synchronize

    /// <summary>
    /// Carries out a compared <see cref="FolderSync"/>: deletions first (frees space, and clears a file standing where a
    /// folder goes), then new folders, copies and updates. Replaces without asking: the user has confirmed the whole list.
    /// </summary>
    public void Synchronize(FolderSync sync, bool toRecycleBin, CancellationToken ct)
    {
        string Target(SyncAction a) => Path.Combine(sync.Target, a.Relative);
        var deletes = sync.Changes.Where(a => a.Kind == SyncKind.Delete).Select(Target).ToList();
        var writes = sync.Changes.Where(a => a.Kind != SyncKind.Delete).ToList();
        _totalBytes = deletes.Count * DeleteWeight + writes.Sum(a => a.Bytes);

        DeleteItems(deletes, toRecycleBin, sync.RequireSource, ct);   // never delete to match a source that has gone
        foreach (var a in writes)
        {
            ct.ThrowIfCancellationRequested();
            var dst = Target(a);
            try { Directory.CreateDirectory(a.Kind == SyncKind.NewFolder ? dst : Path.GetDirectoryName(dst)!); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _doneBytes += a.Bytes;
                Errors.Add($"{dst}: {ex.Message}");
                continue;
            }
            if (a.Kind != SyncKind.NewFolder) CopyFile(Path.Combine(sync.Source, a.Relative), dst, move: false, ct, ask: false);
        }
        Report("Done", true);
    }

    /// <summary>
    /// Asked (from the worker thread) when a file can't be changed because a program has it open:
    /// the path and "The file is locked by X. Close it and press Retry." Unset: reported as an error.
    /// </summary>
    public Func<string, string, LockedChoice>? AskLocked { get; init; }

    /// <summary>
    /// Runs the action; when it fails and a program holds one of the paths open, says which and offers Retry.
    /// Skip (or no one to ask) turns it into an error naming the program. Cancel stops the whole operation.
    /// </summary>
    private void WithLockRetry(string[] paths, Action action)
    {
        while (true)
        {
            try
            {
                action();
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                var path = paths.FirstOrDefault(p => FileLocks.Lockers(p).Count > 0);
                if (path == null) throw;
                var who = FileLocks.Lockers(path);
                if (who.Count == 0) throw;   // let go meanwhile; the next round finds out
                if (AskLocked == null) throw new FileLockedException(FileLocks.Message(path, who, retry: false), ex);
                switch (AskLocked(path, FileLocks.Message(path, who)))
                {
                    case LockedChoice.Retry: continue;
                    case LockedChoice.Cancel: throw new OperationCanceledException();
                    default: throw new FileLockedException(FileLocks.Message(path, who, retry: false), ex);
                }
            }
        }
    }

    private static bool IsCloud(string path)
    {
        try
        {
            using var exposed = CloudFiles.ExposePlaceholders();
            return (File.Exists(path) || Directory.Exists(path)) && CloudFiles.Of(path, File.GetAttributes(path)) != CloudState.None;
        }
        catch { return false; }
    }

    /// <summary>Deletes without the Recycle Bin. Works on online-only cloud files without downloading them.</summary>
    private static void DeletePermanently(string path, bool isDir)
    {
        if (isDir) SafeFiles.DeleteFolder(path);
        else SafeFiles.DeleteFile(path);
    }
}
