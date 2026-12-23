using System.Diagnostics;
using KreatonCommander.Services;

namespace KreatonCommander.Tests;

/// <summary>Slow drives, temporary folders and file identities.</summary>
public sealed class DiskTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("kc-disk-").FullName;

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public async Task A_drive_that_does_not_answer_does_not_hold_up_the_others()
    {
        using var never = new ManualResetEventSlim();
        var clock = Stopwatch.StartNew();

        var there = await DiskCheck.ReachableAsync([@"C:\a", @"C:\gone", @"X:\slow", @"X:\behind it"], TimeSpan.FromMilliseconds(500),
            path => { if (path[0] == 'X') never.Wait(); return path != @"C:\gone"; });

        Assert.Equal([@"C:\a"], there);
        Assert.InRange(clock.ElapsedMilliseconds, 0, 5000);
        never.Set();
    }

    [Fact]
    public async Task The_nearest_folder_that_exists_is_found()
    {
        Assert.Equal(_root, await DiskCheck.NearestExistingAsync(Path.Combine(_root, "gone", "deeper")));
        Assert.Equal(_root, await DiskCheck.NearestExistingAsync(_root));
    }

    [Fact]
    public void Only_old_temporary_folders_of_the_app_are_removed()
    {
        string Folder(string name, int days, int fileDays)
        {
            var dir = Directory.CreateDirectory(Path.Combine(_root, name)).FullName;
            var file = Path.Combine(dir, "a.txt");
            File.WriteAllText(file, "x");
            File.SetCreationTime(file, DateTime.Now.AddDays(-days));
            File.SetLastWriteTime(file, DateTime.Now.AddDays(-fileDays));
            Directory.SetCreationTime(dir, DateTime.Now.AddDays(-days));
            Directory.SetLastWriteTime(dir, DateTime.Now.AddDays(-days));
            return name;
        }
        Folder("0123abcd", 30, 30);
        var edited = Folder("1123abcd", 30, 1);         // its file was changed yesterday
        var fresh = Folder("2123abcd", 1, 3000);        // just extracted: the file has its old date from the zip
        var other = Folder("My notes", 30, 30);

        Archive.CleanTemp(TimeSpan.FromDays(7), _root);

        Assert.Equal([edited, fresh, other], Directory.GetDirectories(_root).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Paths_to_one_file_have_one_identity_and_copies_have_their_own()
    {
        var file = Path.Combine(_root, "a.txt");
        File.WriteAllText(file, "x");
        File.Copy(file, Path.Combine(_root, "b.txt"));

        Assert.NotNull(SafeFiles.IdentityOf(file));
        Assert.Equal(SafeFiles.IdentityOf(file), SafeFiles.IdentityOf(file.ToUpperInvariant()));
        Assert.NotEqual(SafeFiles.IdentityOf(file), SafeFiles.IdentityOf(Path.Combine(_root, "b.txt")));
        Assert.Null(SafeFiles.IdentityOf(Path.Combine(_root, "gone.txt")));
    }
}
