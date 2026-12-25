using System.IO.Enumeration;

namespace KreatonCommander.Services;

/// <summary>A number of files and their size together.</summary>
public readonly record struct Tally(long Files, long Bytes)
{
    public static Tally operator +(Tally a, Tally b) => new(a.Files + b.Files, a.Bytes + b.Bytes);
}

/// <summary>A month, or a whole year when <see cref="Month"/> is 0.</summary>
public readonly record struct Period(int Year, int Month) : IComparable<Period>
{
    public int CompareTo(Period other) => (Year, Month).CompareTo((other.Year, other.Month));
    public Period Next => Month switch { 0 => new(Year + 1, 0), 12 => new(Year + 1, 1), _ => new(Year, Month + 1) };
    public override string ToString() => Month == 0 ? $"{Year}" : $"{Year}-{Month:00}";
}

/// <summary>
/// What is in one or more folders and their subfolders: files and bytes per extension and per month last modified.
/// Reads only names, sizes and dates, so online-only cloud files are counted without downloading them.
/// </summary>
public sealed class FolderStats
{
    /// <summary>Earlier dates are not real ones: 1601 and 1980-01-01 are what Windows and zip programs write for "no date".</summary>
    private static readonly DateTime FirstRealDate = new(1980, 1, 2);

    /// <summary>Key: extension in lower case without the dot ("" for none) and month; month null when the date isn't a real one.</summary>
    private readonly Dictionary<(string Ext, Period? Month), Tally> _tallies = [];

    public Tally Total { get; private set; }

    /// <summary>Folders that couldn't be read; what is in them isn't counted.</summary>
    public int Unreadable { get; private set; }

    /// <summary>Counts every file, hidden ones too, without following folder links.</summary>
    /// <param name="progress">Gets the number of files so far, now and then.</param>
    public static FolderStats Scan(IEnumerable<string> folders, IProgress<long>? progress, CancellationToken ct)
    {
        var stats = new FolderStats();
        var lastDate = DateTime.Now.AddDays(1);
        long nextReport = 1000;
        foreach (var folder in folders)
        {
            Walker walker;
            try { walker = new Walker(folder); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { stats.Unreadable++; continue; }
            using (walker)
            {
                while (walker.MoveNext())
                {
                    ct.ThrowIfCancellationRequested();
                    if (walker.Current is not { } file) continue;   // a folder: only there so that Cancel is quick
                    stats.Add(file.Ext, file.Modified, file.Bytes, lastDate);
                    if (stats.Total.Files < nextReport) continue;
                    progress?.Report(stats.Total.Files);
                    nextReport += 1000;
                }
                stats.Unreadable += walker.Errors;
            }
        }
        return stats;
    }

    private void Add(string ext, DateTime modified, long bytes, DateTime lastDate)
    {
        Period? month = modified >= FirstRealDate && modified <= lastDate ? new Period(modified.Year, modified.Month) : null;
        var one = new Tally(1, bytes);
        _tallies[(ext, month)] = _tallies.GetValueOrDefault((ext, month)) + one;
        Total += one;
    }

    /// <summary>Files and bytes per extension, the largest first.</summary>
    public List<KeyValuePair<string, Tally>> ByExtension(bool bySize) =>
        _tallies.GroupBy(t => t.Key.Ext)
            .Select(g => KeyValuePair.Create(g.Key, Sum(g)))
            .OrderByDescending(e => bySize ? e.Value.Bytes : e.Value.Files)
            .ThenBy(e => e.Key, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// Files and bytes per month or year, oldest first, with the empty periods in between.
    /// </summary>
    /// <param name="ext">Only this extension; null for all.</param>
    public List<KeyValuePair<Period, Tally>> ByDate(string? ext, bool perYear)
    {
        var found = _tallies.Where(t => t.Key.Month != null && (ext == null || t.Key.Ext == ext))
            .GroupBy(t => perYear ? t.Key.Month!.Value with { Month = 0 } : t.Key.Month!.Value)
            .ToDictionary(g => g.Key, Sum);
        var all = new List<KeyValuePair<Period, Tally>>();
        if (found.Count == 0) return all;
        var last = found.Keys.Max();
        for (var p = found.Keys.Min(); p.CompareTo(last) <= 0; p = p.Next)
            all.Add(new(p, found.GetValueOrDefault(p)));
        return all;
    }

    /// <summary>The files ByDate leaves out because their date isn't a real one.</summary>
    public Tally Undated(string? ext) => Sum(_tallies.Where(t => t.Key.Month == null && (ext == null || t.Key.Ext == ext)));

    private static Tally Sum(IEnumerable<KeyValuePair<(string, Period?), Tally>> tallies) =>
        tallies.Aggregate(default(Tally), (sum, t) => sum + t.Value);

    private readonly record struct Entry(string Ext, DateTime Modified, long Bytes);

    /// <summary>Walks a folder tree and counts the folders it can't read instead of stopping.</summary>
    private sealed class Walker(string folder) : FileSystemEnumerator<Entry?>(folder,
        new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = false, AttributesToSkip = 0 })
    {
        public int Errors { get; private set; }

        protected override bool ShouldRecurseIntoEntry(ref FileSystemEntry entry) => SafeFiles.NotThroughLinks<Entry?>(ref entry);

        protected override Entry? TransformEntry(ref FileSystemEntry entry)
        {
            if (entry.IsDirectory) return null;
            var name = entry.FileName;
            int dot = name.LastIndexOf('.');   // the same rule as the Ext column: ".gitignore" has no extension
            return new(dot > 0 ? name[(dot + 1)..].ToString().ToLowerInvariant() : "",
                entry.LastWriteTimeUtc.LocalDateTime, entry.Length);
        }

        protected override bool ContinueOnError(int error) { Errors++; return true; }
    }
}
