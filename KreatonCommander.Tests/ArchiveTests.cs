using System.IO.Compression;
using KreatonCommander.Services;

namespace KreatonCommander.Tests;

/// <summary>Unpacking files from a zip to a temporary folder, to view, edit or copy them.</summary>
public sealed class ArchiveTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("kc-zip-").FullName;
    private readonly string _zip, _temp;

    public ArchiveTests()
    {
        _zip = Path.Combine(_root, "a.zip");
        _temp = Directory.CreateDirectory(Path.Combine(_root, "temp")).FullName;
        using var zip = ZipFile.Open(_zip, ZipArchiveMode.Create);
        void Add(string name, byte[] contents)
        {
            var entry = zip.CreateEntry(name);
            entry.LastWriteTime = new DateTime(2020, 2, 2, 12, 0, 0);
            using var s = entry.Open();
            s.Write(contents);
        }
        Add("docs/one.txt", "one"u8.ToArray());
        Add("docs/sub/two.txt", "two"u8.ToArray());
        Add("docs/big.bin", new byte[8 << 20]);
    }

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void Files_and_folders_are_unpacked_with_their_dates()
    {
        var items = Archive.List(_zip, "docs/").Where(i => i.Name is "one.txt" or "sub").ToList();

        var paths = Archive.ExtractToTemp(items, root: _temp);

        Assert.Equal(["one.txt", "sub"], paths.Select(Path.GetFileName).Order());
        var one = paths.Single(p => p.EndsWith("one.txt"));
        Assert.Equal("one", File.ReadAllText(one));
        Assert.Equal(new DateTime(2020, 2, 2, 12, 0, 0), File.GetLastWriteTime(one));
        Assert.Equal("two", File.ReadAllText(Path.Combine(paths.Single(p => p.EndsWith("sub")), "two.txt")));
    }

    [Fact]
    public void Cancel_leaves_no_half_unpacked_file()
    {
        var big = Archive.List(_zip, "docs/").Where(i => i.Name == "big.bin").ToList();
        using var cts = new CancellationTokenSource();

        Assert.ThrowsAny<OperationCanceledException>(() => Archive.ExtractToTemp(big, new CancelAtFirstReport(cts), cts.Token, _temp));

        Assert.Empty(Directory.GetFileSystemEntries(_temp));
    }

    private sealed class CancelAtFirstReport(CancellationTokenSource cts) : IProgress<OpProgress>
    {
        public void Report(OpProgress value) => cts.Cancel();
    }
}
