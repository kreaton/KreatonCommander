using KreatonCommander.Services;

namespace KreatonCommander.Search;

/// <summary>One line in the list of Find Files.</summary>
public sealed class SearchResult
{
    public required string FullPath { get; init; }
    public required string Name { get; init; }
    public required string Folder { get; init; }
    /// <summary>The searched folder this was found under (copy/move can keep the folders below it).</summary>
    public string Root { get; init; } = "";
    public bool IsDirectory { get; init; }
    public long Size { get; init; }
    public DateTime Modified { get; init; }
    public int? Line { get; init; }
    public string? Preview { get; init; }
    /// <summary>Duplicate search: the number of the group of identical files (1, 2, ...); 0 otherwise.</summary>
    public int Group { get; init; }
    public bool OddGroup => Group % 2 == 1;
    public string SizeText => IsDirectory ? "<DIR>" : Fmt.Size(Size);
}

/// <summary>
/// The advanced criteria: last modified between two times (UTC, either end open) and size between two
/// limits (either end open). A size limit leaves folders out, since they have no size of their own.
/// </summary>
public sealed record SearchFilter(DateTime? ModifiedFrom, DateTime? ModifiedTo, long? MinSize, long? MaxSize)
{
    public bool IsEmpty => ModifiedFrom == null && ModifiedTo == null && MinSize == null && MaxSize == null;

    public bool Matches(DateTimeOffset modifiedUtc, long size, bool isDirectory)
    {
        var t = modifiedUtc.UtcDateTime;
        if (ModifiedFrom is { } from && t < from) return false;
        if (ModifiedTo is { } to && t >= to) return false;
        if (MinSize != null || MaxSize != null)
        {
            if (isDirectory) return false;
            if (MinSize is { } min && size < min) return false;
            if (MaxSize is { } max && size > max) return false;
        }
        return true;
    }
}
