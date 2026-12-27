using System.IO.Compression;
using KreatonCommander.Services;

namespace KreatonCommander.Tests;

/// <summary>An archive must hold everything that was packed, and a failed one must leave what was there before.</summary>
public sealed class PackerTests : IDisposable
{
    private readonly TempTree _tree = new();
    public void Dispose() => _tree.Dispose();

    private List<string> Zip(string target, params string[] items) =>
        Packer.CreateZip(_tree.At(target), items.Select(_tree.At).ToList(), CompressionLevel.Fastest, new OnReport(), default);

    private void GZip(string file, string target) =>
        Packer.CreateGZip(_tree.At(file), _tree.At(target), CompressionLevel.Fastest, new OnReport(), default);

    [Fact]
    public void Unpacking_gives_the_same_files_and_folders()
    {
        _tree.Write("in/one.txt", "1"); _tree.Write("in/dir/two.txt", "2"); _tree.Write("in/dir/æøå/three.txt", "3");
        _tree.Write("in/dir/zero.txt", "");
        _tree.Folder("in/dir/empty");
        File.SetAttributes(_tree.Write("in/dir/hidden.txt", "h"), FileAttributes.Hidden);
        Assert.Empty(Zip("out.zip", "in/one.txt", "in/dir"));      // an empty folder is not an unreadable one

        ZipFile.ExtractToDirectory(_tree.At("out.zip"), _tree.At("back"));
        Assert.Equal(_tree.List("in"), _tree.List("back"));
    }

    [Fact]
    public void Files_keep_their_dates()
    {
        var time = new DateTime(2020, 6, 1, 12, 30, 10);
        File.SetLastWriteTime(_tree.Write("a.txt"), time);
        Zip("out.zip", "a.txt");
        using var zip = ZipFile.OpenRead(_tree.At("out.zip"));
        Assert.Equal(time, Assert.Single(zip.Entries).LastWriteTime.DateTime);
    }

    [Theory]
    [InlineData(1975)]
    [InlineData(2110)]
    public void A_date_that_zip_cannot_store_does_not_stop_the_packing(int year)
    {
        File.SetLastWriteTime(_tree.Write("a.txt", "a"), new DateTime(year, 1, 1));
        Zip("out.zip", "a.txt");
        using var zip = ZipFile.OpenRead(_tree.At("out.zip"));
        Assert.Equal("a.txt", Assert.Single(zip.Entries).Name);
    }

    [Fact]
    public void Links_in_a_folder_are_not_followed()
    {
        _tree.Write("in/a.txt");
        _tree.Junction("in/loop", "in");
        Zip("out.zip", "in");
        using var zip = ZipFile.OpenRead(_tree.At("out.zip"));
        Assert.Equal(["in/a.txt"], zip.Entries.Select(e => e.FullName));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_archive_that_is_there_already_is_replaced_only_by_a_finished_one(bool cancelled)
    {
        _tree.Write("a.txt", "new"); _tree.Write("b.txt", "new");
        foreach (var name in new[] { "out.zip", "out.gz" })
        {
            _tree.Write(name, "old");
            using var cts = new CancellationTokenSource();
            var progress = new OnReport(_ => { if (cancelled) cts.Cancel(); });
            Action pack = name == "out.zip"
                ? () => Packer.CreateZip(_tree.At(name), [_tree.At("a.txt"), _tree.At("b.txt")], CompressionLevel.Fastest, progress, cts.Token)
                : () => Packer.CreateGZip(_tree.Write("big.bin", new string('x', 200_000)), _tree.At(name), CompressionLevel.Fastest, progress, cts.Token);
            if (cancelled) Assert.ThrowsAny<OperationCanceledException>(pack);
            else pack();
            Assert.Equal(cancelled, _tree.Read(name) == "old");
        }
        Assert.Equal(["a.txt", "b.txt", "big.bin", "out.gz", "out.zip"], Directory.GetFiles(_tree.Root).Select(Path.GetFileName).Order());
    }

    [Fact]
    public void A_file_that_cannot_be_read_fails_the_archive_instead_of_being_left_out()
    {
        _tree.Write("in/a.txt"); _tree.Write("in/locked.txt"); _tree.Write("out.zip", "old");
        using (new FileStream(_tree.At("in/locked.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.Throws<IOException>(() => Zip("out.zip", "in"));
        Assert.Equal("old", _tree.Read("out.zip"));
    }

    [Theory]
    [InlineData("in/secret")]
    [InlineData("in")]           // the packed folder itself
    public void A_folder_that_cannot_be_read_is_reported_and_the_rest_is_packed(string secret)
    {
        _tree.Write("in/secret/a.txt"); _tree.Write("in/z.txt"); _tree.Write("other.txt");
        List<string> unreadable = [];
        _tree.WhileUnreadable(secret, () => unreadable = Zip("out.zip", "in", "other.txt"));

        Assert.Equal([_tree.At(secret)], unreadable);
        using var zip = ZipFile.OpenRead(_tree.At("out.zip"));
        Assert.Equal(secret == "in" ? ["in/", "other.txt"] : ["in/secret/", "in/z.txt", "other.txt"], zip.Entries.Select(e => e.FullName));
    }

    [Fact]
    public void A_file_of_the_users_that_ends_in_partial_is_kept()
    {
        _tree.Write("a.txt", "a");
        _tree.Write("out.zip.partial", "mine"); _tree.Write("out.gz.partial", "mine");
        Zip("out.zip", "a.txt");
        GZip("a.txt", "out.gz");
        Assert.Equal(("mine", "mine"), (_tree.Read("out.zip.partial"), _tree.Read("out.gz.partial")));
    }

    [Fact]
    public void An_archive_can_be_put_in_the_folder_it_packs()
    {
        _tree.Write("in/a.txt");
        Zip("in/in.zip", "in");
        using var zip = ZipFile.OpenRead(_tree.At("in/in.zip"));
        Assert.Equal(["in/a.txt"], zip.Entries.Select(e => e.FullName));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(300_000)]
    public void A_gz_holds_the_same_bytes(int size)
    {
        var data = new byte[size];
        new Random(1).NextBytes(data);
        File.WriteAllBytes(_tree.At("a.bin"), data);
        GZip("a.bin", "a.bin.gz");

        using var gz = new GZipStream(File.OpenRead(_tree.At("a.bin.gz")), CompressionMode.Decompress);
        using var back = new MemoryStream();
        gz.CopyTo(back);
        Assert.Equal(data, back.ToArray());
    }
}
