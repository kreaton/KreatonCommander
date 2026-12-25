using KreatonCommander.Controls;
using KreatonCommander.Services;

namespace KreatonCommander.Tests;

/// <summary>Folder statistics: the counts per extension and per month, on real files.</summary>
public sealed class FolderStatsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("kc-stats-").FullName;

    public void Dispose()
    {
        foreach (var link in Directory.GetDirectories(_root, "link*")) Directory.Delete(link);   // the link, not what it points to
        Directory.Delete(_root, true);
    }

    [Fact]
    public void Extensions_are_counted_in_all_subfolders_whatever_their_case()
    {
        Make("a.jpg", 10, "2024-01-05"); Make("sub/b.JPG", 20, "2024-01-05"); Make("sub/deep/c.mov", 500, "2024-01-05");
        Make("README", 1, "2024-01-05"); Make(".gitignore", 1, "2024-01-05");
        File.SetAttributes(Path.Combine(_root, "a.jpg"), FileAttributes.Hidden);
        var stats = Scan();

        Assert.Equal(new Tally(5, 532), stats.Total);
        Assert.Equal([("", new Tally(2, 2)), ("jpg", new(2, 30)), ("mov", new(1, 500))],
            stats.ByExtension(bySize: false).Select(e => (e.Key, e.Value)));
        Assert.Equal(["mov", "jpg", ""], stats.ByExtension(bySize: true).Select(e => e.Key));
    }

    [Fact]
    public void Months_and_years_include_the_empty_ones_between()
    {
        Make("a.jpg", 10, "2023-11-30"); Make("b.jpg", 20, "2024-02-01"); Make("c.mov", 5, "2024-02-09"); Make("d.mov", 5, "2026-01-01");
        var stats = Scan();

        Assert.Equal([("2023-11", 1), ("2023-12", 0), ("2024-01", 0), ("2024-02", 1)], Dates(stats, "jpg", perYear: false));
        Assert.Equal([("2023", 1), ("2024", 2), ("2025", 0), ("2026", 1)], Dates(stats, null, perYear: true));
        Assert.Empty(stats.ByDate("txt", perYear: true));
    }

    [Fact]
    public void Dates_that_are_not_real_are_left_out_and_counted()
    {
        Make("a.jpg", 10, "2024-02-01"); Make("b.jpg", 20, "1980-01-01"); Make("c.mov", 5, "2090-01-01");
        var stats = Scan();

        Assert.Equal([("2024", 1)], Dates(stats, null, perYear: true));
        Assert.Equal(new Tally(2, 25), stats.Undated(null));
        Assert.Equal(new Tally(1, 20), stats.Undated("jpg"));
    }

    [Fact]
    public void Folder_links_are_not_followed_and_missing_folders_are_reported()
    {
        Make("real/a.jpg", 10, "2024-02-01");
        using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe",
                   $"/c mklink /J \"{Path.Combine(_root, "link")}\" \"{Path.Combine(_root, "real")}\"") { CreateNoWindow = true })!)
            p.WaitForExit();
        Assert.True(Directory.Exists(Path.Combine(_root, "link")));

        var stats = FolderStats.Scan([_root, Path.Combine(_root, "gone")], null, default);
        Assert.Equal(1, stats.Total.Files);
        Assert.Equal(1, stats.Unreadable);
    }

    [Fact]
    public void Scanning_can_be_cancelled()
    {
        Make("a.jpg", 10, "2024-02-01");
        Assert.Throws<OperationCanceledException>(() => FolderStats.Scan([_root], null, new CancellationToken(true)));
    }

    [Theory]
    [InlineData(0, false, 1)]
    [InlineData(3, false, 1)]
    [InlineData(90, false, 20)]
    [InlineData(2595, false, 1000)]
    [InlineData(4L << 30, true, 1L << 30)]
    [InlineData(90L << 20, true, 20L << 20)]
    [InlineData(1000L << 20, true, 200L << 20)]
    public void Axis_steps_are_round(long max, bool bytes, long step) => Assert.Equal(step, DateBars.Step(max, bytes));

    private FolderStats Scan() => FolderStats.Scan([_root], null, default);

    private static IEnumerable<(string, int)> Dates(FolderStats stats, string? ext, bool perYear) =>
        stats.ByDate(ext, perYear).Select(p => (p.Key.ToString(), (int)p.Value.Files));

    private void Make(string name, int size, string date)
    {
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[size]);
        File.SetLastWriteTime(path, DateTime.Parse(date, System.Globalization.CultureInfo.InvariantCulture));
    }
}
