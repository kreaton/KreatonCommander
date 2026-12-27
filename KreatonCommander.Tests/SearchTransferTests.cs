using KreatonCommander.Services;

namespace KreatonCommander.Tests;

/// <summary>Copying or moving search results must never send two files to the same name.</summary>
public sealed class SearchTransferTests : IDisposable
{
    private readonly TempTree _tree = new();
    private readonly List<string> _errors = [];
    private int _skipped;
    public void Dispose() => _tree.Dispose();

    private string[] Plan(bool keepFolders, bool move, bool skipIdentical, params string[] items) =>
        SearchTransfer.Plan(items.Select(i => new TransferItem(_tree.At(i), Directory.Exists(_tree.At(i)), _tree.At("src"))),
                _tree.At("dst"), new TransferOptions(keepFolders, move, skipIdentical), _errors, null, default, out _skipped)
            .Select(p => $"{Path.GetRelativePath(_tree.Root, p.Src)} > {Path.GetRelativePath(_tree.Root, p.Dst)}").ToArray();

    [Fact]
    public void Files_with_the_same_name_are_numbered_when_they_go_into_one_folder()
    {
        _tree.Write("src/a/i.jpg"); _tree.Write("src/b/I.JPG"); _tree.Write("src/c/i.jpg"); _tree.Write("dst/i (2).jpg");
        Assert.Equal([@"src\a\i.jpg > dst\i.jpg", @"src\b\I.JPG > dst\I (3).JPG", @"src\c\i.jpg > dst\i (4).jpg"],
            Plan(false, false, false, "src/a/i.jpg", "src/b/I.JPG", "src/c/i.jpg"));
    }

    [Fact]
    public void Kept_folders_are_those_below_the_searched_one()
    {
        _tree.Write("src/a/i.jpg"); _tree.Write("src/b/i.jpg"); _tree.Write("other/x.jpg");
        Assert.Equal([@"src\a\i.jpg > dst\a\i.jpg", @"src\b > dst\b", @"other\x.jpg > dst\x.jpg"],
            Plan(true, true, false, "src/a/i.jpg", "src/b", "src/b/i.jpg", "other/x.jpg"));     // b takes its file along
    }

    [Fact]
    public void A_folder_is_taken_apart_when_flattening()
    {
        _tree.Write("src/a/1.txt"); _tree.Write("src/a/deep/2.txt"); _tree.Folder("src/a/empty");
        Assert.Equal([@"src\a\1.txt > dst\1.txt", @"src\a\deep\2.txt > dst\2.txt"], Plan(false, true, false, "src/a"));
    }

    [Fact]
    public void Identical_files_are_skipped_by_their_contents()
    {
        _tree.Write("src/new.txt", "aaa"); _tree.Write("src/there.txt", "bbb"); _tree.Write("src/twin.txt", "aaa");
        _tree.Write("src/zero1.txt", ""); _tree.Write("src/zero2.txt", ""); _tree.Write("dst/other name.txt", "bbb");
        Assert.Equal([@"src\new.txt > dst\new.txt", @"src\zero1.txt > dst\zero1.txt", @"src\zero2.txt > dst\zero2.txt"],
            Plan(false, true, true, "src/new.txt", "src/there.txt", "src/twin.txt", "src/zero1.txt", "src/zero2.txt"));
        Assert.Equal(2, _skipped);
    }

    [Fact]
    public void Subfolders_of_the_target_only_count_when_folders_are_kept()
    {
        _tree.Write("src/a.txt", "aaa"); _tree.Write("dst/sub/b.txt", "aaa");
        Assert.Single(Plan(false, false, true, "src/a.txt"));
        Assert.Empty(Plan(true, false, true, "src/a.txt"));
    }

    [Fact]
    public void A_file_that_is_in_the_target_already_stays_on_a_move_and_is_copied_beside_itself()
    {
        _tree.Write("dst/a.txt");
        Assert.Empty(Plan(false, true, false, "dst/a.txt"));
        Assert.Equal([@"dst\a.txt > dst\a - copy 01.txt"], Plan(false, false, false, "dst/a.txt"));
    }

    [Fact]
    public void A_folder_that_holds_the_target_is_refused()
    {
        _tree.Folder("dst");
        SearchTransfer.Plan([new TransferItem(_tree.Root, true, Path.GetDirectoryName(_tree.Root)!)], _tree.At("dst"),
            new TransferOptions(true, true, false), _errors, null, default, out _);
        Assert.Contains("into itself", Assert.Single(_errors));
    }
}
