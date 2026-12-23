using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using KreatonCommander.Search;
using KreatonCommander.Services;

namespace KreatonCommander.Tests;

/// <summary>
/// Searching must not download cloud files. Uses real online-only files: a temporary folder is registered with Windows as
/// a cloud folder, without a cloud service behind it.
/// </summary>
public sealed class OnlineOnlyTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("kc-cloud-").FullName;

    public OnlineOnlyTests()
    {
        try
        {
            var registration = new Registration
            {
                Size = Marshal.SizeOf<Registration>(), Name = "KreatonCommander tests", Version = "1", ProviderId = Guid.NewGuid()
            };
            var policies = new Policies { Size = Marshal.SizeOf<Policies>(), Hydration = 1, Population = 3 };   // progressive; the folder is always complete
            Marshal.ThrowExceptionForHR(CfRegisterSyncRoot(_root, ref registration, ref policies, 0));
            MakeOnlineOnly("cloud1.txt");
            MakeOnlineOnly("cloud2.txt");
            File.WriteAllText(Path.Combine(_root, "here.txt"), "the needle");
        }
        catch { Dispose(); throw; }   // xUnit only disposes what was constructed
    }

    public void Dispose()
    {
        CfUnregisterSyncRoot(_root);
        Directory.Delete(_root, true);
    }

    [Fact]
    public void Online_only_files_are_recognised()
    {
        Assert.True(CloudFiles.IsOnlineOnly(Path.Combine(_root, "cloud1.txt")));
        Assert.False(CloudFiles.IsOnlineOnly(Path.Combine(_root, "here.txt")));
        Assert.False(CloudFiles.IsOnlineOnly(Path.Combine(_root, "gone.txt")));
    }

    [Fact]
    public async Task Text_search_leaves_them_out_and_says_so()
    {
        var (found, summary) = await Run(new SearchQuery([_root]) { Text = FileSearch.TextMatcher("needle", false, false) });
        Assert.Equal(["here.txt"], found);
        Assert.Contains("2 online-only cloud files left out", summary);
    }

    [Fact]
    public async Task Name_search_still_lists_them()
    {
        var (found, summary) = await Run(new SearchQuery([_root]) { Patterns = ["cloud*"] });
        Assert.Equal(["cloud1.txt", "cloud2.txt"], found);
        Assert.Equal("", summary);
    }

    [Fact]
    public async Task Duplicate_search_leaves_them_out_and_says_so()
    {
        var (found, summary) = await Run(new SearchQuery([_root]) { Kind = SearchKind.Duplicates });
        Assert.Empty(found);
        Assert.Contains("2 online-only cloud files left out", summary);
    }

    private static async Task<(IEnumerable<string> Found, string Summary)> Run(SearchQuery query)
    {
        var found = new ConcurrentQueue<string>();
        var search = new FileSearch(query, r => found.Enqueue(r.Name), default);
        await search.RunAsync(useEverything: false);
        return (found.Order(), search.Summary);
    }

    // ------------------------------------------------------------------ Windows cloud files API

    private void MakeOnlineOnly(string name)
    {
        var id = Marshal.StringToHGlobalUni(name);
        try
        {
            var now = DateTime.Now.ToFileTime();
            var info = new[] { new Placeholder { Name = name, Created = now, Accessed = now, Written = now, Changed = now,
                Attributes = (uint)FileAttributes.Normal, FileSize = 5000, Identity = id, IdentityLength = name.Length * 2, Flags = 2 /* in sync */ } };
            Marshal.ThrowExceptionForHR(CfCreatePlaceholders(_root, info, 1, 0, out _));
        }
        finally { Marshal.FreeHGlobal(id); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Registration
    {
        public int Size;
        public string Name, Version;
        public IntPtr RootIdentity; public int RootIdentityLength;
        public IntPtr FileIdentity; public int FileIdentityLength;
        public Guid ProviderId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Policies
    {
        public int Size;
        public ushort Hydration, HydrationModifier, Population, PopulationModifier;
        public int InSync, HardLink, Management;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Placeholder
    {
        public string Name;
        public long Created, Accessed, Written, Changed;
        public uint Attributes;
        public long FileSize;
        public IntPtr Identity; public int IdentityLength;
        public int Flags, Result;
        public long Usn;
    }

    [DllImport("cldapi.dll", CharSet = CharSet.Unicode)]
    private static extern int CfRegisterSyncRoot(string path, ref Registration registration, ref Policies policies, int flags);

    [DllImport("cldapi.dll", CharSet = CharSet.Unicode)]
    private static extern int CfUnregisterSyncRoot(string path);

    [DllImport("cldapi.dll", CharSet = CharSet.Unicode)]
    private static extern int CfCreatePlaceholders(string folder, [In, Out] Placeholder[] files, int count, int flags, out int done);
}
