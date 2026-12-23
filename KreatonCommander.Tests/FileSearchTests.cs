using System.Collections.Concurrent;
using System.Diagnostics;
using KreatonCommander.Search;

namespace KreatonCommander.Tests;

/// <summary>Find Files: names, text, empty folders and duplicates, on real files.</summary>
public sealed class FileSearchTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("kc-search-").FullName;

    public void Dispose()
    {
        foreach (var link in Directory.GetDirectories(_root, "link*")) Directory.Delete(link);   // the link, not what it points to
        Directory.Delete(_root, true);
    }

    [Fact]
    public async Task Names_match_the_pattern_in_all_subfolders()
    {
        Make("a.txt", "x"); Make("sub/b.txt", "x"); Make("sub/c.jpg", "x");

        Assert.Equal(["a.txt", @"sub\b.txt"], await Find(q => q with { Patterns = ["*.txt"] }));
        Assert.Equal(["a.txt"], await Find(q => q with { Patterns = ["*.txt"], Subfolders = false }));
    }

    [Fact]
    public async Task Size_and_hidden_limit_the_result()
    {
        Make("small.txt", "x"); Make("big.txt", new string('x', 100));
        File.SetAttributes(Make("hidden.txt", new string('x', 100)), FileAttributes.Hidden);

        Assert.Equal(["big.txt", "hidden.txt"], await Find(q => q with { Filter = new(null, null, 50, null) }));
        Assert.Equal(["big.txt", "small.txt"], await Find(q => q with { HiddenToo = false }));
    }

    [Fact]
    public async Task Text_is_found_with_its_line()
    {
        Make("a.txt", "one\ntwo Needle\n"); Make("b.txt", "nothing"); Make("c.bin", "\0needle");

        var hits = await Run(new SearchQuery([_root]) { Text = FileSearch.TextMatcher("needle", false, false) });

        var hit = Assert.Single(hits);
        Assert.Equal(("a.txt", 2, "two Needle"), (hit.Name, hit.Line, hit.Preview));
        Assert.Empty(await Run(new SearchQuery([_root]) { Text = FileSearch.TextMatcher("needle", false, true) }));
        Assert.Single(await Run(new SearchQuery([_root]) { Text = FileSearch.TextMatcher("ne+dle$", true, false) }));
        Assert.ThrowsAny<ArgumentException>(() => FileSearch.TextMatcher("(", true, false));
    }

    [Fact]
    public async Task Only_the_outermost_empty_folder_is_listed()
    {
        Directory.CreateDirectory(At("empty/inner"));
        Directory.CreateDirectory(At("used/empty too"));
        Make("used/a.txt", "x");

        Assert.Equal(["empty", @"used\empty too"], await Find(q => q with { Kind = SearchKind.EmptyFolders }));
    }

    [Fact]
    public async Task Duplicates_are_grouped_by_content()
    {
        Make("a.txt", "same"); Make("sub/b.txt", "same"); Make("c.txt", "diff"); Make("e1", ""); Make("e2", "");
        var big = new string('x', 100_000);   // over 64 KB: alike at the start, different at the end
        Make("big1", big + "1"); Make("big2", big + "2"); Make("big3", big + "2");

        var hits = await Run(new SearchQuery([_root]) { Kind = SearchKind.Duplicates });

        Assert.Equal(["big2:1", "big3:1", "a.txt:2", "b.txt:2"], hits.Select(h => $"{h.Name}:{h.Group}"));
    }

    [Fact]
    public async Task A_file_is_never_a_duplicate_of_itself()
    {
        Make("real/only.txt", "just one");
        Link("link", "real");

        // Through a link inside the folder, and with the link and its target both searched
        Assert.Empty(await Run(new SearchQuery([_root]) { Kind = SearchKind.Duplicates }));
        Assert.Empty(await Run(new SearchQuery([At("real"), At("link")]) { Kind = SearchKind.Duplicates }));
    }

    [Fact]
    public async Task A_real_copy_is_still_found_when_a_link_shows_the_files_twice()
    {
        Make("real/one.txt", "copies"); Make("real/two.txt", "copies");
        Link("link", "real");

        var hits = await Run(new SearchQuery([At("real"), At("link")]) { Kind = SearchKind.Duplicates });
        Assert.Equal(["one.txt", "two.txt"], hits.Select(h => h.Name).Order());
    }

    [Fact]
    public async Task Cancel_stops_the_search()
    {
        Make("a.txt", "x");
        var search = new FileSearch(new SearchQuery([_root]), _ => { }, new CancellationToken(true));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => search.RunAsync(false));
    }

    // ------------------------------------------------------------------ helpers

    private string At(string relative) => Path.Combine(_root, relative.Replace('/', '\\'));

    private string Make(string relative, string contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(relative))!);
        File.WriteAllText(At(relative), contents);
        return At(relative);
    }

    private void Link(string link, string target)
    {
        using var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{At(link)}\" \"{At(target)}\"") { CreateNoWindow = true })!;
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
    }

    private static async Task<List<SearchResult>> Run(SearchQuery query)
    {
        var found = new ConcurrentQueue<SearchResult>();
        await new FileSearch(query, found.Enqueue, default).RunAsync(useEverything: false);
        return [.. found];
    }

    /// <summary>The found files and folders below the root, in order of name.</summary>
    private async Task<IEnumerable<string>> Find(Func<SearchQuery, SearchQuery> change) =>
        (await Run(change(new SearchQuery([_root])))).Select(r => Path.GetRelativePath(_root, r.FullPath)).Order(StringComparer.Ordinal);
}
