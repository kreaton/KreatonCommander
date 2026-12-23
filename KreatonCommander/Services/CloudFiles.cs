using System.Runtime.InteropServices;

namespace KreatonCommander.Services;

public enum CloudState { None, OnlineOnly, Downloaded }

/// <summary>
/// Files and folders of a cloud sync provider (OneDrive, iCloud, Dropbox ...) through the Windows cloud
/// files API. Reads only attributes and the reparse tag, so nothing is downloaded by looking.
/// </summary>
public static class CloudFiles
{
    private const FileAttributes RecallOnOpen = (FileAttributes)0x40000;
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x400000;

    /// <summary>IO_REPARSE_TAG_CLOUD and its variants IO_REPARSE_TAG_CLOUD_1 ... _F (0x9000101A ... 0x9000F01A).</summary>
    private const uint CloudTag = 0x9000001A, CloudTagMask = 0xFFFF0FFF;

    public static CloudState Of(string path, FileAttributes attributes)
    {
        if ((attributes & (RecallOnOpen | RecallOnDataAccess)) != 0) return CloudState.OnlineOnly;
        if ((attributes & FileAttributes.ReparsePoint) == 0) return CloudState.None;
        if (!IsCloudTag(ReparseTag(path))) return CloudState.None;   // a link, junction, dedup file ...
        return (attributes & FileAttributes.Offline) != 0 ? CloudState.OnlineOnly : CloudState.Downloaded;
    }

    /// <summary>True when reading the file's contents would make Windows download it first.</summary>
    public static bool IsOnlineOnly(FileAttributes attributes) =>
        (attributes & (RecallOnOpen | RecallOnDataAccess)) != 0;

    /// <summary>The same for a file by its path. Only looks at the attributes, so it downloads nothing itself.</summary>
    public static bool IsOnlineOnly(string path)
    {
        try
        {
            using var exposed = ExposePlaceholders();
            return IsOnlineOnly(File.GetAttributes(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private const FileAttributes Pinned = (FileAttributes)0x80000, Unpinned = (FileAttributes)0x100000;

    /// <summary>
    /// Reading an online-only file downloads it. When the file was online-only before, this makes it
    /// online-only again afterwards ("Free up space"), so copying doesn't leave a downloaded copy behind.
    /// Returns a scope: dispose it when done reading. Does nothing for other files.
    /// </summary>
    public static FreeAfterScope FreeAfterReading(string path)
    {
        try { return new(IsOnlineOnly(File.GetAttributes(path)) ? path : null); }
        catch { return new(null); }
    }

    public readonly struct FreeAfterScope(string? path) : IDisposable
    {
        public void Dispose() { if (path != null) FreeUpSpace(path); }
    }

    /// <summary>Makes a downloaded cloud file online-only again, like Explorer's "Free up space".</summary>
    public static void FreeUpSpace(string path)
    {
        try
        {
            using (var h = CreateFileW(path, FILE_WRITE_ATTRIBUTES, FileShare.ReadWrite | FileShare.Delete,
                       IntPtr.Zero, FileMode.Open, 0, IntPtr.Zero))
            {
                if (!h.IsInvalid && CfDehydratePlaceholder(h, 0, -1, 0, IntPtr.Zero) == 0) return;
            }
        }
        catch { /* no cloud files API: fall back below */ }
        try
        {
            // Asks the provider to free it up when it gets to it; also keeps it from being downloaded for good
            var attr = File.GetAttributes(path);
            File.SetAttributes(path, (attr & ~Pinned) | Unpinned);
        }
        catch { /* not fatal: the file just stays downloaded */ }
    }

    /// <summary>A copy of a cloud file outside the cloud must not keep the cloud's "always keep / free up" marks.</summary>
    public static void ClearPinMarks(string path)
    {
        try
        {
            var attr = File.GetAttributes(path);
            if ((attr & (Pinned | Unpinned)) != 0) File.SetAttributes(path, attr & ~(Pinned | Unpinned));
        }
        catch { }
    }

    private const uint FILE_WRITE_ATTRIBUTES = 0x100;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string name, uint access, FileShare share,
        IntPtr security, FileMode mode, uint flags, IntPtr template);

    [DllImport("cldapi.dll")]
    private static extern int CfDehydratePlaceholder(Microsoft.Win32.SafeHandles.SafeFileHandle file, long offset, long length,
        int flags, IntPtr overlapped);

    /// <summary>
    /// Windows hides that a downloaded cloud file is a placeholder (it looks like a normal file) from most
    /// programs. Inside this scope the current thread sees the real attributes. Dispose on the same thread.
    /// </summary>
    public static PlaceholderScope ExposePlaceholders() => new(SetThreadMode(PHCM_EXPOSE_PLACEHOLDERS));

    public readonly struct PlaceholderScope(sbyte previous) : IDisposable
    {
        public void Dispose() { if (previous >= 0) SetThreadMode(previous); }
    }

    private const sbyte PHCM_EXPOSE_PLACEHOLDERS = 2;

    private static sbyte SetThreadMode(sbyte mode)
    {
        try { return RtlSetThreadPlaceholderCompatibilityMode(mode); }
        catch { return -1; }   // older Windows: nothing to switch
    }

    [DllImport("ntdll.dll")]
    private static extern sbyte RtlSetThreadPlaceholderCompatibilityMode(sbyte mode);

    private static bool IsCloudTag(uint tag) => (tag & CloudTagMask) == CloudTag;

    private static uint ReparseTag(string path)
    {
        var h = FindFirstFileExW(path, 1 /* FindExInfoBasic */, out var data, 0, IntPtr.Zero, 0);
        if (h == new IntPtr(-1)) return 0;
        FindClose(h);
        return data.dwReserved0;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WIN32_FIND_DATAW
    {
        public uint dwFileAttributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME ftCreationTime, ftLastAccessTime, ftLastWriteTime;
        public uint nFileSizeHigh, nFileSizeLow;
        public uint dwReserved0, dwReserved1;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string cFileName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string cAlternateFileName;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindFirstFileExW(string lpFileName, int fInfoLevelId, out WIN32_FIND_DATAW lpFindFileData,
        int fSearchOp, IntPtr lpSearchFilter, int dwAdditionalFlags);

    [DllImport("kernel32.dll")]
    private static extern bool FindClose(IntPtr hFindFile);
}
