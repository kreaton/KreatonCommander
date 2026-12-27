using KreatonCommander.Services;

namespace KreatonCommander.Tests;

/// <summary>Multi-rename must refuse names that clash before it touches anything, and never overwrite a file.</summary>
public sealed class MultiRenameTests : IDisposable
{
    private readonly TempTree _tree = new();
    public void Dispose() => _tree.Dispose();

    private RenameRow Row(string relative, string newName = "") =>
        new() { Path = _tree.At(relative), IsDirectory = Directory.Exists(_tree.At(relative)), NewName = newName };

    private static List<string> CheckAndApply(params RenameRow[] rows)
    {
        MultiRename.Check(rows);
        Assert.All(rows, r => Assert.False(r.IsProblem, r.Message));
        return MultiRename.Apply(rows);
    }

    // ------------------------------------------------------------------ new names

    [Theory]
    [InlineData("a.txt", "b", false, false, false, "a.txt.txt", "b.txt")]   // only the last extension is one
    [InlineData("TXT", "md", false, false, true, "a.txt", "a.md")]
    [InlineData("TXT", "md", true, false, true, "a.txt", "a.txt")]
    [InlineData("txt", "md", false, false, false, "a.txt", "a.txt")]            // the extension is left alone
    [InlineData(@"(\d+)-(\d+)", "$2-$1", false, true, false, "10-20.txt", "20-10.txt")]
    [InlineData(".", "_", false, false, false, "a.b.txt", "a_b.txt")]           // plain text, not a pattern
    [InlineData("", "x", false, false, false, "a.txt", "a.txt")]
    public void Text_in_the_name_is_replaced(string find, string replace, bool caseSensitive, bool regex, bool extension, string name, string expected) =>
        Assert.Equal(expected, MultiRename.Renamer(new RenameRule(find, replace, caseSensitive, regex, extension))(name, false));

    [Fact]
    public void A_folder_has_no_extension() =>
        Assert.Equal("v1_2", MultiRename.Renamer(new RenameRule(".", "_", false, false, false))("v1.2", true));

    [Fact]
    public void A_bad_pattern_is_an_argument_error() =>
        Assert.ThrowsAny<ArgumentException>(() => MultiRename.Preview([Row("a.txt")], new RenameRule("(", "", false, true, false)));

    // ------------------------------------------------------------------ checks

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("a?.txt")]
    [InlineData(@"sub\a.txt")]
    [InlineData("a.")]
    [InlineData("a ")]
    [InlineData("con.txt")]
    [InlineData("LPT1")]
    public void Names_that_windows_refuses_are_problems(string name)
    {
        _tree.Write("old.txt");
        var row = Row("old.txt", name);
        MultiRename.Check([row]);
        Assert.Equal(RenameStatus.Invalid, row.Status);
        Assert.NotEmpty(row.Message);
    }

    [Fact]
    public void A_name_can_be_255_characters_long()
    {
        Assert.Null(MultiRename.Problem(new string('a', 255)));
        Assert.NotNull(MultiRename.Problem(new string('a', 256)));
    }

    [Fact]
    public void Two_files_never_get_the_same_name()
    {
        _tree.Write("a1.txt"); _tree.Write("a2.txt"); _tree.Write("A.txt");
        RenameRow[] rows = [Row("a1.txt"), Row("a2.txt"), Row("A.txt")];
        MultiRename.Preview(rows, new RenameRule(@"\d", "", false, true, false));
        Assert.Equal([RenameStatus.Duplicate, RenameStatus.Duplicate, RenameStatus.Unchanged], rows.Select(r => r.Status));

        Assert.Single(MultiRename.Apply(rows));      // refused
        Assert.Equal(["A.txt=x", "a1.txt=x", "a2.txt=x"], _tree.List());
    }

    [Fact]
    public void A_name_that_something_else_has_is_refused_and_nothing_at_all_is_renamed()
    {
        _tree.Write("a.txt"); _tree.Write("b.txt"); _tree.Write("Taken.txt"); _tree.Folder("folder");
        RenameRow[] rows = [Row("a.txt", "taken.TXT"), Row("b.txt", "fine.txt")];
        MultiRename.Check(rows);
        Assert.Equal([RenameStatus.Exists, RenameStatus.Ok], rows.Select(r => r.Status));
        Assert.Single(MultiRename.Apply(rows));
        Assert.True(File.Exists(_tree.At("b.txt")));

        var onFolder = Row("a.txt", "folder");
        MultiRename.Check([onFolder]);
        Assert.Equal(RenameStatus.Exists, onFolder.Status);
    }

    [Fact]
    public void The_same_name_in_two_folders_is_fine()
    {
        _tree.Write(@"one\a.txt", "1"); _tree.Write(@"two\a.txt", "2");
        Assert.Empty(CheckAndApply(Row(@"one\a.txt", "b.txt"), Row(@"two\a.txt", "b.txt")));
        Assert.Equal(("1", "2"), (_tree.Read(@"one\b.txt"), _tree.Read(@"two\b.txt")));
    }

    // ------------------------------------------------------------------ renaming

    [Fact]
    public void Names_can_be_swapped()
    {
        _tree.Write("a.txt", "a"); _tree.Write("b.txt", "b");
        Assert.Empty(CheckAndApply(Row("a.txt", "b.txt"), Row("b.txt", "a.txt")));
        Assert.Equal(["a.txt=b", "b.txt=a"], _tree.List());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Numbered_files_can_move_up_one(bool reversed)
    {
        for (int i = 1; i <= 3; i++) _tree.Write($"{i}.txt", $"{i}");
        var rows = Enumerable.Range(1, 3).Select(i => Row($"{i}.txt", $"{i + 1}.txt"));
        Assert.Empty(CheckAndApply((reversed ? rows.Reverse() : rows).ToArray()));
        Assert.Equal(["2.txt=1", "3.txt=2", "4.txt=3"], _tree.List());
    }

    [Fact]
    public void Only_the_case_can_change()
    {
        _tree.Write("photo.JPG"); _tree.Write(@"dir\a.txt");
        Assert.Empty(CheckAndApply(Row("photo.JPG", "Photo.jpg"), Row("dir", "DIR")));
        Assert.Equal(["DIR\\", "DIR\\a.txt=x", "Photo.jpg=x"], _tree.List());
    }

    [Fact]
    public void A_folder_and_the_files_in_it_can_be_renamed_together()
    {
        _tree.Write(@"dir\sub\a.txt"); _tree.Write(@"dir\stays.txt");
        RenameRow[] rows = [Row("dir", "new"), Row(@"dir\sub", "newsub"), Row(@"dir\sub\a.txt", "b.txt"), Row(@"dir\stays.txt", "stays.txt")];
        Assert.Empty(CheckAndApply(rows));
        Assert.Equal([@"new\", @"new\newsub\", @"new\newsub\b.txt=x", @"new\stays.txt=x"], _tree.List());
        Assert.Equal(["new", @"new\newsub", @"new\newsub\b.txt", @"new\stays.txt"], rows.Select(r => Path.GetRelativePath(_tree.Root, r.Path)));
    }

    [Fact]
    public void A_finished_rename_can_be_undone()
    {
        _tree.Write("a.txt", "a"); _tree.Write("b.txt", "b"); _tree.Write(@"dir\c.txt", "c");
        var before = _tree.List();
        RenameRow[] rows = [Row("a.txt", "b.txt"), Row("b.txt", "a.txt"), Row("dir", "new"), Row(@"dir\c.txt", "d.txt")];
        var old = rows.Select(r => r.Path).ToList();
        Assert.Empty(CheckAndApply(rows));
        Assert.NotEqual(before, _tree.List());

        Assert.Empty(CheckAndApply(MultiRename.UndoRows(rows.Select((r, i) => (old[i], r.Path, r.IsDirectory))).ToArray()));
        Assert.Equal(before, _tree.List());
    }

    // ------------------------------------------------------------------ when it goes wrong

    [Theory]
    [InlineData("a.txt")]
    [InlineData("b.txt")]
    public void A_swap_with_a_file_in_use_is_put_back(string inUse)
    {
        _tree.Write("a.txt", "a"); _tree.Write("b.txt", "b");
        RenameRow[] rows = [Row("a.txt", "b.txt"), Row("b.txt", "a.txt")];
        using (new FileStream(_tree.At(inUse), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.NotEmpty(CheckAndApply(rows));
        Assert.Equal(["a.txt=a", "b.txt=b"], _tree.List());
        Assert.Equal([_tree.At("a.txt"), _tree.At("b.txt")], rows.Select(r => r.Path));
    }

    [Fact]
    public void A_file_that_appears_after_the_check_is_not_overwritten()
    {
        _tree.Write("a.txt", "a"); _tree.Write("b.txt", "b");
        RenameRow[] rows = [Row("a.txt", "new.txt"), Row("b.txt", "c.txt")];
        MultiRename.Check(rows);
        _tree.Write("new.txt", "someone else's");
        Assert.Single(MultiRename.Apply(rows));
        Assert.Equal(["a.txt=a", "c.txt=b", "new.txt=someone else's"], _tree.List());
    }
}
