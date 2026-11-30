using System.IO.Compression;

namespace KreatonCommander.Services;

/// <summary>
/// Packs files and folders into a .zip, or a single file into a .gz, with .NET's own System.IO.Compression.
/// Folders keep their structure inside the zip; empty folders are kept too.
/// </summary>
public static class Packer
{
    private const int Buffer = 1 << 16;

    /// <summary>Creates <paramref name="zipPath"/> with the given files and folders at its top level.</summary>
    public static void CreateZip(string zipPath, IReadOnlyList<string> items, CompressionLevel level,
        IProgress<OpProgress> progress, CancellationToken ct)
    {
        // What goes in: (full path on disk, name inside the zip), folders as entries ending in '/'
        var entries = new List<(string Path, string Name, bool IsFolder, long Size)>();
        foreach (var item in items)
        {
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(item));
            if (Directory.Exists(item)) AddFolder(item, name, entries, ct);
            else entries.Add((item, name, false, new FileInfo(item).Length));
        }
        long total = entries.Sum(e => e.Size) + entries.Count, done = 0;

        var temp = zipPath + ".partial";
        try
        {
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                var buffer = new byte[Buffer];
                foreach (var e in entries)
                {
                    ct.ThrowIfCancellationRequested();
                    progress.Report(new OpProgress(e.Name, total > 0 ? (double)done / total : 0));
                    if (e.IsFolder)
                    {
                        zip.CreateEntry(e.Name + "/");
                        done++;
                        continue;
                    }
                    var entry = zip.CreateEntry(e.Name, level);
                    entry.LastWriteTime = File.GetLastWriteTime(e.Path);
                    using var src = new FileStream(e.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, Buffer);
                    using var dst = entry.Open();
                    int n;
                    while ((n = src.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        ct.ThrowIfCancellationRequested();
                        dst.Write(buffer, 0, n);
                        done += n;
                        progress.Report(new OpProgress(e.Name, total > 0 ? (double)done / total : 0));
                    }
                    done++;
                }
            }
            File.Move(temp, zipPath, overwrite: true);
            progress.Report(new OpProgress("Done", 1));
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);   // cancelled or failed: no half-written archive
        }
    }

    private static void AddFolder(string folder, string name, List<(string, string, bool, long)> entries, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0 };
        bool empty = true;
        foreach (var e in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", options).OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
        {
            empty = false;
            var childName = name + "/" + e.Name;
            if (e is DirectoryInfo d)
            {
                // Links (junctions, symlinks) are not followed: they may point back up or out of the folder
                if (d.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                AddFolder(d.FullName, childName, entries, ct);
            }
            else entries.Add((e.FullName, childName, false, ((FileInfo)e).Length));
        }
        if (empty) entries.Add((folder, name, true, 0));
    }

    /// <summary>Compresses one file into <paramref name="gzPath"/> (gzip keeps a single file, no folders).</summary>
    public static void CreateGZip(string file, string gzPath, CompressionLevel level, IProgress<OpProgress> progress, CancellationToken ct)
    {
        var name = Path.GetFileName(file);
        long total = new FileInfo(file).Length, done = 0;
        var temp = gzPath + ".partial";
        try
        {
            using (var src = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, Buffer))
            using (var dst = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, Buffer))
            using (var gz = new GZipStream(dst, level))
            {
                var buffer = new byte[Buffer];
                int n;
                while ((n = src.Read(buffer, 0, buffer.Length)) > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    gz.Write(buffer, 0, n);
                    done += n;
                    progress.Report(new OpProgress(name, total > 0 ? (double)done / total : 1));
                }
            }
            File.Move(temp, gzPath, overwrite: true);
            progress.Report(new OpProgress("Done", 1));
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
