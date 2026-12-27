using System.IO.Compression;
using KreatonCommander.Services;

namespace KreatonCommander.Tests;

/// <summary>Every answer to "the file exists", merging folders, and deleting. See also <see cref="DataSafetyTests"/>.</summary>
public sealed class FileOperationsTests : IDisposable
{
    private readonly TempTree _tree = new();
    private readonly List<string> _asked = [];
    private readonly DateTime _started = DateTime.UtcNow.AddSeconds(-5);
    public void Dispose() => _tree.Dispose();

    private FileOperations Operations(ConflictChoice answer = ConflictChoice.Cancel, string? newName = null) =>
        new(new OnReport(), (_, dst) => { _asked.Add(Path.GetFileName(dst)); return new ConflictAnswer(answer, newName); });

    private FileOperations Run(string[] sources, string target, bool move, ConflictChoice answer = ConflictChoice.Cancel, string? newName = null)
    {
        var op = Operations(answer, newName);
        op.CopyOrMove(sources.Select(_tree.At).ToList(), _tree.At(target), move, default);
        return op;
    }

    /// <summary>Two files that exist on both sides, and one that doesn't.</summary>
    private void Conflicts()
    {
        foreach (var name in new[] { "a.txt", "b.txt" }) { _tree.Write("src/" + name, "new"); _tree.Write("dst/" + name, "old"); }
        _tree.Write("src/c.txt", "new");
    }

    private static readonly string[] All = ["src/a.txt", "src/b.txt", "src/c.txt"];

    // ------------------------------------------------------------------ conflicts

    [Theory]
    [InlineData(ConflictChoice.Overwrite, 2, "a.txt=new", "b.txt=new", "c.txt=new")]
    [InlineData(ConflictChoice.OverwriteAll, 1, "a.txt=new", "b.txt=new", "c.txt=new")]
    [InlineData(ConflictChoice.Skip, 2, "a.txt=old", "b.txt=old", "c.txt=new")]
    [InlineData(ConflictChoice.SkipAll, 1, "a.txt=old", "b.txt=old", "c.txt=new")]
    [InlineData(ConflictChoice.RenameAll, 1, "a - copy 01.txt=new", "a.txt=old", "b - copy 01.txt=new", "b.txt=old", "c.txt=new")]
    public void Each_answer_does_what_it_says(ConflictChoice choice, int questions, params string[] result)
    {
        foreach (bool move in new[] { false, true })
        {
            if (Directory.Exists(_tree.At("dst"))) Directory.Delete(_tree.At("dst"), true);
            _asked.Clear();
            Conflicts();
            Assert.Empty(Run(All, "dst", move, choice).Errors);
            Assert.Equal(result, _tree.List("dst"));
            Assert.Equal(questions, _asked.Count);
            // A move leaves only what was skipped
            bool skipped = choice is ConflictChoice.Skip or ConflictChoice.SkipAll;
            Assert.Equal(!move ? 3 : skipped ? 2 : 0, _tree.List("src").Length);
        }
    }

    [Fact]
    public void Cancel_stops_before_the_file_is_touched()
    {
        Conflicts();
        Assert.ThrowsAny<OperationCanceledException>(() => Run(All, "dst", true));
        Assert.Equal(("new", "old"), (_tree.Read("src/a.txt"), _tree.Read("dst/a.txt")));
        Assert.True(File.Exists(_tree.At("src/b.txt")));
    }

    [Fact]
    public void A_chosen_name_that_is_taken_too_is_asked_about_again()
    {
        _tree.Write("src/a.txt", "new"); _tree.Write("dst/a.txt", "old"); _tree.Write("dst/b.txt", "other");
        var answers = new Queue<ConflictAnswer>([new(ConflictChoice.Rename, _tree.At("dst/b.txt")), new(ConflictChoice.Rename, _tree.At("dst/c.txt"))]);
        new FileOperations(new OnReport(), (_, _) => answers.Dequeue()).CopyOrMove([_tree.At("src/a.txt")], _tree.At("dst"), false, default);
        Assert.Equal(["a.txt=old", "b.txt=other", "c.txt=new"], _tree.List("dst"));
    }

    [Theory]
    [InlineData(-1, "longer", true)]      // the target is older
    [InlineData(1, "longer", false)]      // newer, another size
    [InlineData(1, "old", true)]          // newer, the same size
    [InlineData(0, "longer", false)]
    public void Overwriting_only_older_files_keeps_newer_ones(int targetAgeDays, string old, bool overwritten)
    {
        var time = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(_tree.Write("src/a.txt", "new"), time);
        File.SetLastWriteTimeUtc(_tree.Write("dst/a.txt", old), time.AddDays(targetAgeDays));
        Run(["src/a.txt"], "dst", false, ConflictChoice.OverwriteAllOlderOrSameSize);
        Assert.Equal(overwritten ? "new" : old, _tree.Read("dst/a.txt"));
    }

    // ------------------------------------------------------------------ folders

    [Fact]
    public void A_copied_folder_is_merged_with_the_one_that_is_there()
    {
        _tree.Write("src/dir/a.txt", "new"); _tree.Write("src/dir/sub/b.txt", "new"); _tree.Folder("src/dir/empty");
        _tree.Write("dst/dir/a.txt", "old"); _tree.Write("dst/dir/own.txt", "own");
        var before = _tree.List("src");
        Assert.Empty(Run(["src/dir"], "dst", false, ConflictChoice.Overwrite).Errors);
        Assert.Equal([@"dir\", @"dir\a.txt=new", @"dir\empty\", @"dir\own.txt=own", @"dir\sub\", @"dir\sub\b.txt=new"], _tree.List("dst"));
        Assert.Equal(before, _tree.List("src"));
    }

    [Fact]
    public void Moving_into_a_folder_that_is_there_leaves_only_what_was_skipped()
    {
        _tree.Write("src/dir/a.txt", "new"); _tree.Write("src/dir/sub/b.txt", "new"); _tree.Write("dst/dir/a.txt", "old");
        Assert.Empty(Run(["src/dir"], "dst", true, ConflictChoice.Skip).Errors);
        Assert.Equal([@"dir\", @"dir\a.txt=new"], _tree.List("src"));
        Assert.Equal([@"dir\", @"dir\a.txt=old", @"dir\sub\", @"dir\sub\b.txt=new"], _tree.List("dst"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_link_inside_a_folder_is_reported_and_left(bool move)
    {
        _tree.Write("outside/x.txt"); _tree.Write("src/dir/a.txt"); _tree.Folder("dst/dir");
        _tree.Junction("src/dir/link", "outside");
        Assert.Contains("link", Assert.Single(Run(["src/dir"], "dst", move).Errors));
        Assert.Equal([@"dir\", @"dir\a.txt=x"], _tree.List("dst"));
        Assert.True(File.Exists(_tree.At("src/dir/link/x.txt")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_folder_does_not_go_into_itself(bool move)
    {
        _tree.Write("dir/a.txt"); _tree.Folder("dir/sub"); _tree.Folder("dir2");
        Assert.Single(Run(["dir"], "dir/sub", move).Errors);
        Assert.Equal([@"a.txt=x", @"sub\"], _tree.List("dir"));
        Assert.Empty(Run(["dir"], "dir2", move).Errors);       // only the name starts the same
        Assert.True(File.Exists(_tree.At("dir2/dir/a.txt")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_file_and_a_folder_with_the_same_name_do_not_replace_each_other(bool move)
    {
        _tree.Write("src/one", "file"); _tree.Write("src/two/a.txt");
        _tree.Write("dst/one/b.txt"); _tree.Write("dst/two", "file");
        var before = (_tree.List("src"), _tree.List("dst"));
        Assert.Equal(2, Run(["src/one", "src/two"], "dst", move, ConflictChoice.Overwrite).Errors.Count);
        Assert.Equal(before.Item1, _tree.List("src"));
        Assert.Equal(before.Item2, _tree.List("dst"));
    }

    // ------------------------------------------------------------------ targets

    [Fact]
    public void Copying_into_the_same_folder_makes_numbered_copies_and_moving_does_nothing()
    {
        _tree.Write("d/a.b.txt"); _tree.Write("d/.config"); _tree.Write("d/v1.0/x.txt");
        for (int i = 0; i < 2; i++) Assert.Empty(Run(["d/a.b.txt", "d/.config", "d/v1.0"], "d", false).Errors);
        Assert.Equal([".config", ".config - copy 01", ".config - copy 02", "a.b - copy 01.txt", "a.b - copy 02.txt", "a.b.txt"],
            Directory.GetFiles(_tree.At("d")).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal("x", _tree.Read("d/v1.0 - copy 02/x.txt"));

        var before = _tree.List("d");
        Assert.Empty(Run(["d/a.b.txt", "d/v1.0"], "d", true).Errors);
        Assert.Equal(before, _tree.List("d"));
    }

    [Fact]
    public void A_target_that_is_not_there_is_a_new_name_for_one_file_and_a_folder_for_several()
    {
        _tree.Write("a.txt", "a"); _tree.Write("b.txt", "b");
        Run(["a.txt"], "new/name.txt", false);
        Run(["a.txt", "b.txt"], "folder", true);
        Assert.Equal([@"folder\", @"folder\a.txt=a", @"folder\b.txt=b", @"new\", @"new\name.txt=a"], _tree.List());
    }

    [Fact]
    public void Files_are_not_copied_into_an_archive()
    {
        _tree.Write("a.txt", "a"); _tree.Write("in/b.txt");
        ZipFile.CreateFromDirectory(_tree.At("in"), _tree.At("x.zip"));
        var zip = File.ReadAllBytes(_tree.At("x.zip"));
        Assert.Throws<IOException>(() => Run(["a.txt"], @"x.zip\sub", true));
        Assert.Equal(zip, File.ReadAllBytes(_tree.At("x.zip")));
        Assert.Equal("a", _tree.Read("a.txt"));
    }

    [Fact]
    public void An_archive_cannot_write_outside_the_target()
    {
        using (var zip = ZipFile.Open(_tree.At("x.zip"), ZipArchiveMode.Create))
            foreach (var name in new[] { "../evil.txt", "good.txt" })
                using (var w = new StreamWriter(zip.CreateEntry(name).Open())) w.Write("z");
        var op = Operations();
        op.ExtractFromArchive(_tree.At("x.zip"), ["../evil.txt", "good.txt"], "", _tree.At("out"), default);
        Assert.Contains("unsafe path", Assert.Single(op.Errors));
        Assert.Equal(["good.txt=z"], _tree.List("out"));
        Assert.False(File.Exists(_tree.At("evil.txt")));
    }

    // ------------------------------------------------------------------ delete

    [Fact]
    public void Deleted_files_and_folders_can_be_found_in_the_recycle_bin()
    {
        // Names of their own, so the entries can be found again and taken out of the user's real Recycle Bin
        string file = _tree.Write("keep-me.txt", "contents"), folder = _tree.At("dir");
        _tree.Write("dir/sub/a.txt", "a");
        try
        {
            var op = Operations();
            op.Delete([file, folder], toRecycleBin: true, default);
            Assert.Empty(op.Errors);
            Assert.Empty(_tree.List());

            Assert.Equal("contents", File.ReadAllText(Assert.Single(Recycled(file)).Contents));
            Assert.Equal("a", File.ReadAllText(Path.Combine(Assert.Single(Recycled(folder)).Contents, "sub", "a.txt")));
        }
        finally
        {
            foreach (var (info, contents) in Recycled(_tree.Root))
            {
                if (Directory.Exists(contents)) SafeFiles.DeleteFolder(contents);
                else if (File.Exists(contents)) SafeFiles.DeleteFile(contents);
                SafeFiles.DeleteFile(info);
            }
        }
    }

    /// <summary>
    /// The current user's Recycle Bin entries that came from a path or below it. Windows keeps two files for each:
    /// "$I..." with the original path, and "$R..." with the contents. Only entries made during the test are opened.
    /// </summary>
    private List<(string Info, string Contents)> Recycled(string original)
    {
        var bin = Path.Combine(Path.GetPathRoot(original)!, "$Recycle.Bin", System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value);
        if (!Directory.Exists(bin)) return [];
        var result = new List<(string, string)>();
        foreach (var entry in new DirectoryInfo(bin).EnumerateFiles("$I*", new EnumerationOptions { AttributesToSkip = 0 }))
        {
            if (entry.LastWriteTimeUtc < _started) continue;
            var info = entry.FullName;
            byte[] data;
            try { data = File.ReadAllBytes(info); } catch (IOException) { continue; }
            if (data.Length < 28) continue;
            var path = System.Text.Encoding.Unicode.GetString(data[28..]).TrimEnd('\0');
            if (path.Equals(original, StringComparison.OrdinalIgnoreCase) || path.StartsWith(original + "\\", StringComparison.OrdinalIgnoreCase))
                result.Add((info, Path.Combine(bin, "$R" + Path.GetFileName(info)[2..])));
        }
        return result;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_file_in_use_is_reported_and_the_others_are_still_deleted(bool toRecycleBin)
    {
        var locked = _tree.Write("locked.txt");
        var op = Operations();
        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.Read))
            op.Delete(toRecycleBin ? [locked] : [locked, _tree.Write("free.txt")], toRecycleBin, default);
        Assert.Contains("locked.txt", Assert.Single(op.Errors));
        Assert.Equal(["locked.txt=x"], _tree.List());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_file_that_has_gone_is_reported(bool toRecycleBin)
    {
        var op = Operations();
        op.Delete([_tree.At("gone.txt")], toRecycleBin, default);
        Assert.StartsWith(_tree.At("gone.txt"), Assert.Single(op.Errors));
    }

    [Fact]
    public void Cancel_deletes_nothing_more()
    {
        _tree.Write("a.txt"); _tree.Write("b.txt");
        using var cts = new CancellationTokenSource();
        var op = new FileOperations(new OnReport(p => { if (p.CurrentItem.EndsWith("b.txt")) cts.Cancel(); }), (_, _) => default);
        Assert.ThrowsAny<OperationCanceledException>(() => op.Delete([_tree.At("a.txt"), _tree.At("b.txt"), _tree.Write("c.txt")], false, cts.Token));
        Assert.True(File.Exists(_tree.At("c.txt")));
        Assert.False(File.Exists(_tree.At("a.txt")));
    }

    // ------------------------------------------------------------------ sync

    [Fact]
    public void Folders_inside_each_other_are_not_synced()
    {
        _tree.Folder("a/sub"); _tree.Folder("ab");
        string? Problem(string source, string target) => new FolderSync(_tree.At(source), _tree.At(target)).Problem();
        Assert.Contains("copy it into itself", Problem("a", "a/sub"));
        Assert.Contains("delete it", Problem("a/sub", "a"));
        Assert.Contains("same folder", Problem("a", "A/"));
        Assert.Contains("source folder doesn't exist", Problem("none", "a"));
        Assert.Contains("target folder doesn't exist", Problem("a", "none"));
        Assert.Null(Problem("a", "ab"));
    }
}
