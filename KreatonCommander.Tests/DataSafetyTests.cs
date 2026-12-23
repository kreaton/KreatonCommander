using System.Diagnostics;
using System.IO.Compression;
using System.Security.AccessControl;
using System.Security.Principal;
using KreatonCommander.Services;

namespace KreatonCommander.Tests;

/// <summary>Copy, move, delete and sync must never lose a file the user didn't ask to lose. Works in its own temp folder.</summary>
public sealed class DataSafetyTests : IDisposable
{
    private const int Big = 40 << 20;   // over the size from which files are copied in blocks
    private readonly string _root = Directory.CreateTempSubdirectory("kc-tests-").FullName;

    public void Dispose()
    {
        if (Directory.Exists(_root)) SafeFiles.DeleteFolder(_root);
    }

    // ------------------------------------------------------------------ copy

    [Fact]
    public void Cancelled_overwrite_keeps_the_old_file()
    {
        var src = File_("src/big.bin", new byte[Big]);
        var dst = File_("dst/big.bin", "old version");
        using var cts = new CancellationTokenSource();
        var op = Operations(onConflict: cts.Cancel);   // so the cancel arrives once the overwrite has begun

        Assert.ThrowsAny<OperationCanceledException>(() => op.CopyOrMove([src], At("dst"), false, cts.Token));

        Assert.Equal("old version", File.ReadAllText(dst));
        Assert.Single(Directory.GetFiles(At("dst")));   // no temporary file left
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Failed_big_copy_leaves_no_damaged_file(bool targetExists)
    {
        var src = File_("src/big.bin", new byte[Big]);
        Directory.CreateDirectory(At("dst"));
        if (targetExists) File_("dst/big.bin", "old version");
        using var locked = new FileStream(src, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        locked.Lock(Big / 2, 1 << 20);   // reading fails halfway

        var op = Operations();
        op.CopyOrMove([src], At("dst"), false, default);

        Assert.Single(op.Errors);
        Assert.Equal(targetExists ? ["old version"] : [], Directory.GetFiles(At("dst")).Select(File.ReadAllText));
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(Big)]
    public void Overwrite_copies_contents_time_and_attributes(int size)
    {
        var data = new byte[size];
        new Random(1).NextBytes(data);
        var src = File_("src/a.bin", data);
        File.SetLastWriteTimeUtc(src, new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        File.SetAttributes(src, FileAttributes.ReadOnly);
        var dst = File_("dst/a.bin", "old version");
        File.SetAttributes(dst, FileAttributes.ReadOnly);

        var op = Operations();
        op.CopyOrMove([src], At("dst"), false, default);

        Assert.Empty(op.Errors);
        Assert.Equal(data, File.ReadAllBytes(dst));
        Assert.Equal(File.GetLastWriteTimeUtc(src), File.GetLastWriteTimeUtc(dst));
        Assert.True(new FileInfo(dst).IsReadOnly);
        Assert.Single(Directory.GetFiles(At("dst")));
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(Big)]
    public void Moving_a_file_onto_itself_under_another_path_keeps_it(int size)
    {
        var src = File_("src/a.bin", new byte[size]);

        var op = Operations();
        op.CopyOrMovePairs([(src, @"\\?\" + src)], true, default);   // looks like another volume

        Assert.Single(op.Errors);
        Assert.Equal(size, new FileInfo(src).Length);
    }

    [Fact]
    public void Cancelled_extract_keeps_the_old_file()
    {
        File_("in/big.bin", new byte[Big]);
        ZipFile.CreateFromDirectory(At("in"), At("a.zip"));
        var dst = File_("dst/big.bin", "old version");
        using var cts = new CancellationTokenSource();
        var op = Operations(onConflict: cts.Cancel);   // so the cancel arrives once the overwrite has begun

        Assert.ThrowsAny<OperationCanceledException>(() => op.ExtractFromArchive(At("a.zip"), ["big.bin"], "", At("dst"), cts.Token));

        Assert.Equal("old version", File.ReadAllText(dst));
        Assert.Single(Directory.GetFiles(At("dst")));
    }

    // ------------------------------------------------------------------ folder links

    [Fact]
    public void Moving_a_link_onto_a_folder_leaves_the_files_it_points_to()
    {
        var outside = File_("outside/a.txt", "x");
        Junction("src/link", "outside");
        Directory.CreateDirectory(At("dst/link"));   // the target exists, so the link can't just be renamed

        var op = Operations();
        op.CopyOrMove([At("src/link")], At("dst"), true, default);

        Assert.True(File.Exists(outside));
        Assert.True(Directory.Exists(At("src/link")));
        Assert.Single(op.Errors);
    }

    [Theory]
    [InlineData("del")]        // the link is inside the deleted folder
    [InlineData("del/link")]   // the link itself is deleted
    public void Permanent_delete_does_not_touch_what_a_link_points_to(string delete)
    {
        var outside = File_("outside/a.txt", "x");
        File.SetAttributes(outside, FileAttributes.ReadOnly);
        File.SetAttributes(File_("del/own.txt", "x"), FileAttributes.ReadOnly);
        Junction("del/link", "outside");

        var op = Operations();
        op.Delete([At(delete)], false, default);

        Assert.Empty(op.Errors);
        Assert.False(Directory.Exists(At(delete)));
        Assert.True(new FileInfo(outside).IsReadOnly);
    }

    // ------------------------------------------------------------------ sync

    [Theory]
    [InlineData("src")]
    [InlineData("dst")]
    public void Sync_leaves_a_folder_alone_that_cannot_be_read(string side)
    {
        File_("src/sub/a.txt", "x");
        var kept = File_("dst/sub/a.txt", "x");
        File_("dst/sub/b.txt", "x");
        File_("dst/extra.txt", "x");
        var sync = new FolderSync(At("src"), At("dst"));

        using (DenyListing($"{side}/sub")) sync.Compare(new Reports(), default);

        Assert.Contains(sync.Actions, a => a is { Kind: SyncKind.Unreadable, Relative: "sub" });
        Assert.Equal(["extra.txt"], sync.Changes.Select(a => a.Relative));   // the rest is still synced
        sync.Execute(false, new Reports(), default);
        Assert.True(File.Exists(kept));
        Assert.True(File.Exists(At("dst/sub/b.txt")));
    }

    [Fact]
    public void Sync_reports_a_new_folder_that_cannot_be_read()
    {
        File_("src/sub/a.txt", "x");
        Directory.CreateDirectory(At("dst"));
        var sync = new FolderSync(At("src"), At("dst"));

        using (DenyListing("src/sub")) sync.Compare(new Reports(), default);

        Assert.Equal(SyncKind.Unreadable, Assert.Single(sync.Actions).Kind);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Sync_replaces_a_file_by_a_folder_only_when_the_folder_can_be_read(bool readable)
    {
        File_("src/name/a.txt", "x");
        File_("dst/name", "a file with the folder's name");
        var sync = new FolderSync(At("src"), At("dst"));

        using (readable ? null : DenyListing("src/name")) sync.Compare(new Reports(), default);
        sync.Execute(false, new Reports(), default);

        Assert.Empty(sync.Errors);
        Assert.Equal(readable, File.Exists(At("dst/name/a.txt")));
        Assert.Equal(!readable, File.Exists(At("dst/name")));
    }

    [Fact]
    public void Sync_deletes_nothing_when_the_source_has_gone()
    {
        File_("src/a.txt", "x");
        var extra = File_("dst/extra.txt", "x");
        var sync = new FolderSync(At("src"), At("dst"));
        sync.Compare(new Reports(), default);
        Assert.True(sync.HasChanges);
        Directory.Move(At("src"), At("unplugged"));

        Assert.Throws<DirectoryNotFoundException>(() => sync.Execute(false, new Reports(), default));
        Assert.Throws<DirectoryNotFoundException>(() => sync.Compare(new Reports(), default));

        Assert.True(File.Exists(extra));
    }

    [Fact]
    public void Sync_copies_updates_and_deletes()
    {
        File_("src/new/a.txt", "a");
        File_("src/b.txt", "new b");
        File.SetLastWriteTimeUtc(File_("dst/b.txt", "old b"), DateTime.UtcNow.AddDays(-1));
        File_("dst/gone/c.txt", "c");
        var sync = new FolderSync(At("src"), At("dst"));

        sync.Compare(new Reports(), default);
        sync.Execute(false, new Reports(), default);

        Assert.Empty(sync.Errors);
        Assert.Equal("a", File.ReadAllText(At("dst/new/a.txt")));
        Assert.Equal("new b", File.ReadAllText(At("dst/b.txt")));
        Assert.False(Directory.Exists(At("dst/gone")));
    }

    // ------------------------------------------------------------------ helpers

    private string At(string relative) => Path.GetFullPath(Path.Combine(_root, relative));

    private string File_(string relative, string text) => File_(relative, System.Text.Encoding.UTF8.GetBytes(text));

    private string File_(string relative, byte[] data)
    {
        var path = At(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data);
        return path;
    }

    private void Junction(string link, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(link))!);
        using var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{At(link)}\" \"{At(target)}\"")
            { CreateNoWindow = true, RedirectStandardOutput = true })!;
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
    }

    /// <summary>Takes away the right to list a folder until disposed.</summary>
    private Restore DenyListing(string relative)
    {
        var dir = new DirectoryInfo(At(relative));
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
        var security = dir.GetAccessControl();
        security.AddAccessRule(rule);
        dir.SetAccessControl(security);
        return new Restore(() =>
        {
            security.RemoveAccessRule(rule);
            dir.SetAccessControl(security);
        });
    }

    private sealed class Restore(Action undo) : IDisposable { public void Dispose() => undo(); }

    private sealed class Reports : IProgress<OpProgress> { public void Report(OpProgress value) { } }

    private static FileOperations Operations(Action? onConflict = null) => new(new Reports(), (_, _) =>
    {
        onConflict?.Invoke();
        return new ConflictAnswer(ConflictChoice.Overwrite);
    });
}
