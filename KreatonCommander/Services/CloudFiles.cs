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
