namespace KreatonCommander.Services;

/// <summary>One row of the Ctrl+D list.</summary>
public sealed record HotlistEntry(string Path, int Visits, bool Pinned, bool Exists);

/// <summary>
/// The Ctrl+D list: up to 16 folders (keys 1-9, 0, A-F). Pinned folders keep their position;
/// the free positions are filled with the most used folders, in order of use.
/// </summary>
public static class Hotlist
{
    public const int Size = 16;

    /// <summary>The key shown for a position: 1-9, then 0, then A-F.</summary>
    public static string KeyFor(int index) => index switch
    {
        < 9 => (index + 1).ToString(),
        9 => "0",
        _ => ((char)('A' + index - 10)).ToString(),
    };

    /// <summary>The position a typed key stands for, or -1.</summary>
    public static int IndexForKey(char key)
    {
        key = char.ToUpperInvariant(key);
        if (key is >= '1' and <= '9') return key - '1';
        if (key == '0') return 9;
        if (key is >= 'A' and <= 'F') return 10 + key - 'A';
        return -1;
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    public static List<HotlistEntry> Build(AppSettings settings, Func<string, bool> exists)
    {
        var slots = new HotlistEntry?[Size];
        int Visits(string path) => settings.FolderVisits.FirstOrDefault(v => Same(v.Path, path))?.Count ?? 0;

        // Pinned folders first, at their own positions (a clash moves the later one to the next free slot).
        // They stay even when missing - an unplugged USB drive comes back.
        foreach (var pin in settings.PinnedFolders.OrderBy(p => p.Slot))
        {
            int slot = Math.Clamp(pin.Slot, 0, Size - 1);
            while (slot < Size && slots[slot] != null) slot++;
            if (slot == Size) break;
            slots[slot] = new HotlistEntry(pin.Path, Visits(pin.Path), true, exists(pin.Path));
        }

        // Then the most used folders that still exist, in the free positions from the top
        var fill = settings.FolderVisits
            .Where(v => !settings.PinnedFolders.Any(p => Same(p.Path, v.Path)))
            .OrderByDescending(v => v.Count).ThenByDescending(v => v.LastVisit)
            .Where(v => exists(v.Path))
            .GetEnumerator();
        for (int i = 0; i < Size; i++)
            if (slots[i] == null && fill.MoveNext())
                slots[i] = new HotlistEntry(fill.Current.Path, fill.Current.Count, false, true);

        // Gaps (fewer used folders than positions) close up, so the keys run without holes
        return slots.Where(e => e != null).ToList()!;
    }

    /// <summary>
    /// Saves the order after a drag: the moved folder is pinned (or it would slide back on the next
    /// visit count), and every pinned folder takes its new position.
    /// </summary>
    public static void ApplyOrder(AppSettings settings, IReadOnlyList<string> order, string moved)
    {
        if (!settings.PinnedFolders.Any(p => Same(p.Path, moved)))
            settings.PinnedFolders.Add(new PinnedFolder { Path = moved });
        foreach (var pin in settings.PinnedFolders)
        {
            int index = order.ToList().FindIndex(p => Same(p, pin.Path));
            if (index >= 0) pin.Slot = index;
        }
    }

    /// <summary>Pins a folder where it is now, or unpins it so usage decides its place again.</summary>
    public static void TogglePin(AppSettings settings, string path, int index)
    {
        var pin = settings.PinnedFolders.FirstOrDefault(p => Same(p.Path, path));
        if (pin != null) settings.PinnedFolders.Remove(pin);
        else settings.PinnedFolders.Add(new PinnedFolder { Path = path, Slot = index });
    }

    /// <summary>Takes every unpinned folder off the list (forgets its visits); pinned folders stay.</summary>
    public static void ClearUnpinned(AppSettings settings) =>
        settings.FolderVisits.RemoveAll(v => !settings.PinnedFolders.Any(p => Same(p.Path, v.Path)));

    /// <summary>Takes a folder off the list: unpins it and forgets its visits.</summary>
    public static void Remove(AppSettings settings, string path)
    {
        settings.PinnedFolders.RemoveAll(p => Same(p.Path, path));
        settings.FolderVisits.RemoveAll(v => Same(v.Path, path));
    }
}
