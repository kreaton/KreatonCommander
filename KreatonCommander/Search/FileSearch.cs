using System.Collections.Concurrent;
using System.IO.Enumeration;
using System.Text;
using System.Text.RegularExpressions;
using KreatonCommander.Services;

namespace KreatonCommander.Search;

public enum SearchKind { Names, EmptyFolders, Duplicates }

/// <summary>What to look for. The defaults find every file and folder.</summary>
public sealed record SearchQuery(IReadOnlyList<string> Folders)
{
    public SearchKind Kind { get; init; }
    public string[] Patterns { get; init; } = ["*"];
    public SearchFilter Filter { get; init; } = new(null, null, null, null);
    public bool Subfolders { get; init; } = true;
    public bool HiddenToo { get; init; } = true;

    /// <summary>Finds the text in a line: its position, or -1. Null: don't look inside files. See <see cref="FileSearch.TextMatcher"/>.</summary>
    public Func<string, int>? Text { get; init; }
    public Encoding Encoding { get; init; } = Encoding.UTF8;
    public bool SkipBinary { get; init; } = true;
}

/// <summary>
/// One search of Find Files: by name and text, for empty folders or for duplicate files. It knows nothing of the window:
/// results go to <paramref name="onFound"/>, from any thread, while it runs. Folder links are not followed, unless the
/// link itself is the folder to search.
/// </summary>
public sealed class FileSearch(SearchQuery query, Action<SearchResult> onFound, CancellationToken ct)
{
    private long _scanned;
    private volatile string _currentFolder = "";

    /// <summary>Files and folders looked at until now.</summary>
    public long Scanned => Interlocked.Read(ref _scanned);

    /// <summary>What it is doing now, for the status line.</summary>
    public string CurrentFolder => _currentFolder;

    /// <summary>More about the result, to put after the counts; known when the search is done.</summary>
    public string Summary { get; private set; } = "";

    private EnumerationOptions Options { get; } = new()
    {
        RecurseSubdirectories = query.Subfolders,
        IgnoreInaccessible = true,
        ReturnSpecialDirectories = false,
        AttributesToSkip = query.HiddenToo ? 0 : FileAttributes.Hidden | FileAttributes.System
    };

    /// <param name="useEverything">Let Everything answer a plain name search for the folders it knows. Needs the UI thread.</param>
    public async Task RunAsync(bool useEverything)
    {
        var walk = query.Folders;
        if (useEverything && query is { Kind: SearchKind.Names, Text: null, HiddenToo: true }) walk = await AskEverythingAsync();
        await Task.Run(() =>
        {
            switch (query.Kind)
            {
                case SearchKind.EmptyFolders: FindEmptyFolders(walk); break;
                case SearchKind.Duplicates: FindDuplicates(walk); break;
                default: FindNames(walk); break;
            }
        }, ct);
    }

    /// <summary>For <see cref="SearchQuery.Text"/>. Throws an ArgumentException when the regular expression is wrong.</summary>
    public static Func<string, int> TextMatcher(string text, bool isRegex, bool caseSensitive)
    {
        if (!isRegex)
        {
            var comparison = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            return line => line.IndexOf(text, comparison);
        }
        var regex = new Regex(text, RegexOptions.Compiled | RegexOptions.CultureInvariant |
                                    (caseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase));
        return line => regex.Match(line) is { Success: true } m ? m.Index : -1;
    }

    /// <summary>
    /// Asks Everything for the names under each folder it covers and queues the matches like the walk does. Returns the
    /// folders it couldn't answer for (not running, network or non-NTFS drive, not in its index, an error), to walk.
    /// The patterns and the date/size filter are checked here too, so the results are the same as from walking.
    /// Runs on the UI thread: Everything's replies arrive as window messages.
    /// </summary>
    private async Task<IReadOnlyList<string>> AskEverythingAsync()
    {
        const uint PageSize = 50_000;
        var walk = new List<string>();
        int answered = 0;
        var client = Everything.Client;
        foreach (var folder in query.Folders)
        {
            ct.ThrowIfCancellationRequested();
            if (!await Task.Run(() => Directory.Exists(folder), ct)) continue;
            var root = Path.GetFullPath(folder);
            if (!await Everything.CoversAsync(client, root)) { walk.Add(folder); continue; }

            _currentFolder = root + "  (Everything)";
            var prefix = root.TrimEnd('\\') + "\\";
            var terms = $"{Everything.PathTerm(root, query.Subfolders)} {Everything.NameTerm(query.Patterns)}".Trim();
            var found = new List<SearchResult>();
            try
            {
                uint offset = 0, total;
                do
                {
                    var page = await client.SearchAsync(terms, offset, PageSize, ct);
                    total = page.Total;
                    offset += (uint)page.Items.Count;
                    Interlocked.Add(ref _scanned, page.Items.Count);
                    foreach (var item in page.Items)
                    {
                        if (!item.FullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                        var name = Path.GetFileName(item.FullPath);
                        if (!Wildcard.IsMatch(name, query.Patterns)) continue;
                        var size = item.IsFolder || item.Size < 0 ? 0 : item.Size;
                        if (!query.Filter.IsEmpty && !query.Filter.Matches(new DateTimeOffset(item.ModifiedUtc), size, item.IsFolder)) continue;
                        found.Add(new SearchResult
                        {
                            FullPath = item.FullPath, Name = name, Folder = Path.GetDirectoryName(item.FullPath) ?? "",
                            Root = root, IsDirectory = item.IsFolder, Size = size,
                            Modified = item.ModifiedUtc == DateTime.MinValue ? DateTime.MinValue : item.ModifiedUtc.ToLocalTime(),
                        });
                    }
                    if (page.Items.Count == 0) break;
                } while (offset < total);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                walk.Add(folder);   // Everything stopped or refused: walk this one after all
                continue;
            }
            foreach (var r in found) onFound(r);
            answered++;
        }
        if (answered > 0)
            Summary = walk.Count == 0 ? " · names from Everything" : $" · {answered} folder(s) from Everything, {walk.Count} walked";
        return walk;
    }

    /// <summary>
    /// Finds files and folders by name; with a text to find, only files that contain it. Online-only cloud files are not
    /// searched for text: opening one would download it.
    /// </summary>
    private void FindNames(IReadOnlyList<string> folders)
    {
        int cloudSkipped = 0;
        foreach (var folder in folders)
        {
            if (!Directory.Exists(folder)) continue;
            var root = Path.GetFullPath(folder);

            var entries = new FileSystemEnumerable<SearchResult>(root,
                (ref FileSystemEntry e) => new SearchResult
                {
                    FullPath = e.ToFullPath(),
                    Name = e.FileName.ToString(),
                    Folder = e.Directory.ToString(),
                    Root = root,
                    IsDirectory = e.IsDirectory,
                    Size = e.IsDirectory ? 0 : e.Length,
                    Modified = e.LastWriteTimeUtc.LocalDateTime
                }, Options)
            {
                ShouldRecursePredicate = SafeFiles.NotThroughLinks<SearchResult>,   // as Everything does
                ShouldIncludePredicate = (ref FileSystemEntry e) =>
                {
                    ct.ThrowIfCancellationRequested();
                    if ((Interlocked.Increment(ref _scanned) & 255) == 0) _currentFolder = e.Directory.ToString();
                    if (query.Text != null && e.IsDirectory) return false; // text search: files only
                    if (!query.Filter.IsEmpty && !query.Filter.Matches(e.LastWriteTimeUtc, e.IsDirectory ? 0 : e.Length, e.IsDirectory)) return false;
                    return Wildcard.IsMatch(e.FileName, query.Patterns);
                }
            };

            if (query.Text is not { } matcher)
            {
                foreach (var r in entries) onFound(r);
            }
            else
            {
                Parallel.ForEach(entries,
                    new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Environment.ProcessorCount },
                    r =>
                    {
                        if (CloudFiles.IsOnlineOnly(r.FullPath)) { Interlocked.Increment(ref cloudSkipped); return; }
                        var hit = SearchInFile(r.FullPath, matcher, query.Encoding, query.SkipBinary, ct);
                        if (hit is { } h)
                            onFound(new SearchResult
                            {
                                FullPath = r.FullPath, Name = r.Name, Folder = r.Folder, Root = r.Root, Size = r.Size,
                                Modified = r.Modified, Line = h.Line, Preview = h.Preview
                            });
                    });
            }
        }
        if (cloudSkipped > 0) Summary = LeftOut(cloudSkipped);
    }

    private static string LeftOut(int cloudFiles) =>
        $". {cloudFiles:N0} online-only cloud {(cloudFiles == 1 ? "file" : "files")} left out";

    /// <summary>
    /// Finds folders with no files in them at any depth. A folder that holds only empty folders is empty too,
    /// and then only it is listed, not the ones inside it, so deleting it removes the whole empty tree.
    /// Every file counts, hidden or not; links and junctions count as content and are not followed.
    /// </summary>
    private void FindEmptyFolders(IReadOnlyList<string> folders)
    {
        var scan = new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0, ReturnSpecialDirectories = false };
        bool recurse = query.Subfolders;
        var skip = Options.AttributesToSkip;

        foreach (var folder in folders)
        {
            if (!Directory.Exists(folder)) continue;
            var root = Path.GetFullPath(folder);
            var found = new List<SearchResult>();
            Scan(new DirectoryInfo(root), true, found);
            foreach (var r in found) onFound(r);

            // Returns whether the folder is empty. Results for its subtree go to 'found' (the outermost
            // empty folders) and are passed on once it is known that no folder above them is empty.
            bool Scan(DirectoryInfo dir, bool isRoot, List<SearchResult> output)
            {
                ct.ThrowIfCancellationRequested();
                _currentFolder = dir.FullName;
                var below = new List<SearchResult>();
                bool empty = true;
                try
                {
                    foreach (var fsi in dir.EnumerateFileSystemInfos("*", scan))
                    {
                        Interlocked.Increment(ref _scanned);
                        if (fsi is not DirectoryInfo sub || IsLink(sub)) { empty = false; continue; }
                        // Without subfolders only the search folder's own folders are listed, but they are still looked into
                        if (!Scan(sub, false, below)) empty = false;
                    }
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                {
                    empty = false;   // can't look inside: never call it empty
                }

                bool listed = !isRoot && empty && Lists(dir);
                if (listed) output.Add(Result(dir));
                else if (!isRoot && !recurse) { }   // a folder further down is not listed without subfolders
                else output.AddRange(below);
                if (!empty && output != found)
                {
                    // Nothing above can be empty any more: hand these on now, so results appear while searching
                    foreach (var r in output) onFound(r);
                    output.Clear();
                }
                return empty;
            }

            bool Lists(DirectoryInfo dir) =>
                (dir.Attributes & skip) == 0 &&
                (query.Filter.IsEmpty || query.Filter.Matches(dir.LastWriteTimeUtc, 0, isDirectory: true)) &&
                Wildcard.IsMatch(dir.Name, query.Patterns);

            SearchResult Result(DirectoryInfo dir) => new()
            {
                FullPath = dir.FullName, Name = dir.Name, Folder = dir.Parent?.FullName ?? "", Root = root,
                IsDirectory = true, Modified = dir.LastWriteTime
            };
        }

        static bool IsLink(DirectoryInfo d)
        {
            try { return SafeFiles.IsLink(d); }
            catch { return true; }
        }
    }

    /// <summary>
    /// Finds files with the same content, whatever their names and dates. Files are first grouped by size;
    /// within a size, by a SHA-256 of the first 64 KB, and those still alike by a SHA-256 of the whole file.
    /// Groups are listed largest files first. A file that can be reached under two paths counts once. Empty files and online-only cloud files (which would have to be
    /// downloaded to be read) are left out.
    /// </summary>
    private void FindDuplicates(IReadOnlyList<string> folders)
    {
        var files = new List<SearchResult>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // overlapping search folders
        int cloudSkipped = 0;
        using (CloudFiles.ExposePlaceholders())   // so online-only files show as such on this thread
        {
            foreach (var folder in folders)
            {
                if (!Directory.Exists(folder)) continue;
                var root = Path.GetFullPath(folder);
                var entries = new FileSystemEnumerable<SearchResult>(root,
                    (ref FileSystemEntry e) => new SearchResult
                    {
                        FullPath = e.ToFullPath(), Name = e.FileName.ToString(), Folder = e.Directory.ToString(),
                        Root = root, Size = e.Length, Modified = e.LastWriteTimeUtc.LocalDateTime
                    }, Options)
                {
                    // Through a link the same file would be found twice and look like its own duplicate
                    ShouldRecursePredicate = SafeFiles.NotThroughLinks<SearchResult>,
                    ShouldIncludePredicate = (ref FileSystemEntry e) =>
                    {
                        ct.ThrowIfCancellationRequested();
                        if ((Interlocked.Increment(ref _scanned) & 255) == 0) _currentFolder = e.Directory.ToString();
                        if (e.IsDirectory || e.Length == 0) return false;
                        if (!query.Filter.IsEmpty && !query.Filter.Matches(e.LastWriteTimeUtc, e.Length, false)) return false;
                        if (!Wildcard.IsMatch(e.FileName, query.Patterns)) return false;
                        if (CloudFiles.IsOnlineOnly(e.Attributes)) { cloudSkipped++; return false; }
                        return true;
                    }
                };
                foreach (var r in entries)
                    if (seen.Add(r.FullPath)) files.Add(r);
            }
        }

        var candidates = files.GroupBy(f => f.Size).Where(g => g.Count() > 1).SelectMany(g => g).ToList();
        int compared = 0;
        const int PrefixBytes = 1 << 16;
        var parallel = new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount) };

        // Hashes the files in parallel; a file that can't be read gets null and drops out
        Dictionary<SearchResult, string?> HashAll(IEnumerable<SearchResult> list, bool whole)
        {
            var hashes = new ConcurrentDictionary<SearchResult, string?>();
            Parallel.ForEach(list, parallel, f =>
            {
                _currentFolder = $"comparing {f.FullPath}";
                hashes[f] = FileHash.Sha256(f.FullPath, ct, whole ? long.MaxValue : PrefixBytes);
                if (whole || f.Size <= PrefixBytes) Interlocked.Increment(ref compared);
            });
            return new Dictionary<SearchResult, string?>(hashes);
        }

        var prefix = HashAll(candidates, whole: false);
        var groups = new List<List<SearchResult>>();
        var needWhole = new List<SearchResult>();
        foreach (var g in candidates.GroupBy(f => (f.Size, Hash: prefix[f])).Where(g => g.Key.Hash != null && g.Count() > 1))
        {
            if (g.Key.Size <= PrefixBytes) groups.Add(g.ToList());   // the first 64 KB was the whole file
            else needWhole.AddRange(g);
        }
        var whole = HashAll(needWhole, whole: true);
        foreach (var g in needWhole.GroupBy(f => (f.Size, Hash: whole[f])).Where(g => g.Key.Hash != null && g.Count() > 1))
            groups.Add(g.ToList());

        // One file can be reached under two paths (a folder link, a mapped drive, a hard link): deleting the "extra copy"
        // would then delete the only one. Ask the disk which are really the same file, and list each file once.
        groups = groups
            .Select(g => g.OrderBy(r => r.FullPath, StringComparer.OrdinalIgnoreCase)
                          .DistinctBy(r => SafeFiles.IdentityOf(r.FullPath) ?? r.FullPath).ToList())
            .Where(g => g.Count > 1).ToList();

        int number = 0;
        long spare = 0;
        int listed = 0;
        foreach (var g in groups.OrderByDescending(g => g[0].Size).ThenBy(g => g.Min(f => f.FullPath), StringComparer.OrdinalIgnoreCase))
        {
            number++;
            spare += g[0].Size * (g.Count - 1);
            foreach (var f in g.OrderBy(f => f.FullPath, StringComparer.OrdinalIgnoreCase))
            {
                onFound(new SearchResult
                {
                    FullPath = f.FullPath, Name = f.Name, Folder = f.Folder, Root = f.Root, Size = f.Size,
                    Modified = f.Modified, Group = number, Preview = $"Group {number}: {g.Count} identical files"
                });
                listed++;
            }
        }
        Summary = $". {listed:N0} files in {number:N0} {(number == 1 ? "group" : "groups")} of identical files; deleting the extra copies frees {Fmt.Human(spare)}"
                   + (cloudSkipped > 0 ? LeftOut(cloudSkipped) : "");
    }

    private static (int Line, string Preview)? SearchInFile(string path, Func<string, int> matcher,
        Encoding encoding, bool skipBinary, CancellationToken ct)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
                1 << 16, FileOptions.SequentialScan);
            if (skipBinary && LooksBinary(fs)) return null;
            fs.Position = 0;
            using var reader = new StreamReader(fs, encoding, detectEncodingFromByteOrderMarks: true, bufferSize: 1 << 16);
            int lineNo = 0;
            while (reader.ReadLine() is { } line)
            {
                lineNo++;
                if ((lineNo & 1023) == 0) ct.ThrowIfCancellationRequested();
                int idx = matcher(line);
                if (idx >= 0) return (lineNo, MakePreview(line, idx));
            }
        }
        catch (OperationCanceledException) { throw; }
        catch { /* locked / unreadable: skip */ }
        return null;
    }

    private static bool LooksBinary(FileStream fs)
    {
        Span<byte> buf = stackalloc byte[4096];
        int n = fs.ReadAtLeast(buf, buf.Length, throwOnEndOfStream: false);
        if (n >= 2 && ((buf[0] == 0xFF && buf[1] == 0xFE) || (buf[0] == 0xFE && buf[1] == 0xFF))) return false;
        return buf[..n].Contains((byte)0);
    }

    private static string MakePreview(string line, int idx)
    {
        const int before = 60, max = 220;
        int start = Math.Max(0, idx - before);
        var s = line.Substring(start, Math.Min(max, line.Length - start)).Replace('\t', ' ').Trim();
        return start > 0 ? "…" + s : s;
    }
}
