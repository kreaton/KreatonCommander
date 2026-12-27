using KreatonCommander.Services;

namespace KreatonCommander.Tests;

/// <summary>Only folders without any file below them may be removed.</summary>
public sealed class EmptyFoldersTests : IDisposable
{
    private readonly TempTree _tree = new();
    public void Dispose() => _tree.Dispose();

    private List<string> Find(string root = "root", bool includeRoots = false) => EmptyFolders.Find([_tree.At(root)], includeRoots, default);
    private string[] Relative(IEnumerable<string> paths) => paths.Select(p => Path.GetRelativePath(_tree.At("root"), p)).ToArray();

    [Fact]
    public void Folders_with_only_empty_folders_in_them_go_and_the_rest_stays()
    {
        _tree.Folder("root/empty/deep/deeper");
        _tree.Folder("root/mixed/empty");
        _tree.Write("root/mixed/full/a.txt");
        var found = Find();
        Assert.Equal(["empty", @"mixed\empty"], Relative(EmptyFolders.TopMost(found)));
        Assert.Equal(4, found.Count);

        File.SetAttributes(_tree.At("root/empty/deep"), FileAttributes.ReadOnly);
        Assert.Empty(EmptyFolders.Remove(found, default));
        Assert.Equal([@"mixed\", @"mixed\full\", @"mixed\full\a.txt=x"], _tree.List("root"));
    }

    [Theory]
    [InlineData(FileAttributes.Hidden)]
    [InlineData(FileAttributes.System | FileAttributes.Hidden)]
    public void A_hidden_file_makes_a_folder_not_empty(FileAttributes attributes)
    {
        File.SetAttributes(_tree.Write("root/a/b/desktop.ini"), attributes);
        Assert.Empty(Find());
    }

    [Fact]
    public void Links_are_neither_empty_nor_followed()
    {
        _tree.Folder("outside/empty");
        _tree.Folder("root");
        _tree.Junction("root/a/link", "outside");
        Assert.Empty(Find());
        Assert.Empty(Find("root/a/link", includeRoots: true));     // chosen itself
    }

    [Fact]
    public void The_chosen_folder_itself_only_goes_when_asked()
    {
        _tree.Folder("root");
        Assert.Empty(Find());
        Assert.Equal([_tree.At("root")], Find(includeRoots: true));
        Assert.Empty(Find("no such folder", includeRoots: true));
    }

    [Fact]
    public void A_file_that_arrives_after_the_search_is_not_lost()
    {
        _tree.Folder("root/a/b");
        _tree.Folder("root/c");
        var found = Find();
        _tree.Write("root/a/b/new.txt", "new");

        Assert.Equal(2, EmptyFolders.Remove(found, default).Count);      // b, and a that holds it
        Assert.Equal([@"a\", @"a\b\", @"a\b\new.txt=new"], _tree.List("root"));
        Assert.Equal(2, EmptyFolders.Remove(found, default).Count);      // c has gone already: no error
    }

    [Fact]
    public void Cancel_removes_nothing_more()
    {
        _tree.Folder("root/a");
        var found = Find();
        Assert.ThrowsAny<OperationCanceledException>(() => EmptyFolders.Remove(found, new CancellationToken(true)));
        Assert.True(Directory.Exists(_tree.At("root/a")));
    }
}
