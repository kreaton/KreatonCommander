using System.IO.Enumeration;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace KreatonCommander.Services;

/// <summary>
/// The parts of copying and deleting where a mistake costs data, shared by everything that writes or deletes files:
/// a target is only replaced by a finished file, and folder links are never followed when deleting.
/// </summary>
public static class SafeFiles
{
    /// <summary>
    /// A symbolic link or junction: a folder or file that is really somewhere else. Cloud files and folders are
    /// reparse points too, but they are not links.
    /// </summary>
    public static bool IsLink(string path) => IsLink(path, File.GetAttributes(path));

    public static bool IsLink(FileSystemInfo entry) => IsLink(entry.FullName, entry.Attributes);

    private static bool IsLink(string path, FileAttributes attributes) =>
        (attributes & FileAttributes.ReparsePoint) != 0 && CloudFiles.Of(path, attributes) == CloudState.None;

    /// <summary>
    /// For walking a folder tree: goes into subfolders but not through folder links. What is behind a link belongs to
    /// another folder, and would be found twice when that folder is walked too.
    /// </summary>
    public static bool NotThroughLinks<T>(ref FileSystemEntry entry) =>
        (entry.Attributes & FileAttributes.ReparsePoint) == 0 || !IsLink(entry.ToFullPath(), entry.Attributes);

    /// <summary>
    /// Every file in a folder and its subfolders, hidden ones too, without following folder links. Folders that can't be
    /// read are left out. The folder itself may be a link: then it was chosen on purpose.
    /// </summary>
    public static IEnumerable<FileInfo> FilesIn(string folder, bool recurse = true) =>
        new FileSystemEnumerable<FileInfo>(folder, (ref FileSystemEntry e) => (FileInfo)e.ToFileSystemInfo(),
            new EnumerationOptions { RecurseSubdirectories = recurse, IgnoreInaccessible = true, AttributesToSkip = 0 })
        {
            ShouldIncludePredicate = (ref FileSystemEntry e) => !e.IsDirectory,
            ShouldRecursePredicate = NotThroughLinks<FileInfo>,
        };

    /// <summary>
    /// The disk's own number for a file: the same for every path that leads to it. Null when the file can't be opened or
    /// the disk doesn't number its files.
    /// </summary>
    public static string? IdentityOf(string path)
    {
        try
        {
            using var file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            const int fileIdInfo = 18;
            if (!GetFileInformationByHandleEx(file, fileIdInfo, out var id, Marshal.SizeOf<FileIdInfo>())) return null;
            return id is { Low: 0, High: 0 } or { Low: ulong.MaxValue } ? null : $"{id.Volume:X}:{id.High:X}:{id.Low:X}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileIdInfo { public ulong Volume, Low, High; }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int infoClass, out FileIdInfo info, int size);

    /// <summary>
    /// Creates or replaces <paramref name="dst"/>: <paramref name="write"/> writes a temporary file next to it, which
    /// takes the target's name only when it is complete. After an error or Cancel an existing target is unchanged.
    /// </summary>
    /// <param name="src">The file being copied, or null when the contents come from somewhere else (a zip).</param>
    public static void Replace(string? src, string dst, Action<string> write)
    {
        if (File.Exists(dst))
        {
            // A link to a file stays a link: replace the file it points to
            if (IsLink(dst) && File.ResolveLinkTarget(dst, returnFinalTarget: true) is { Exists: true } real) dst = real.FullName;

            // Find out before copying whether the target may be written. With the source held open this also refuses a
            // target that is the source itself under another path (subst, network share), which a move would then delete.
            using var held = src == null ? null : new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var probe = new FileStream(dst, FileMode.Open, FileAccess.Write, FileShare.None);
        }

        var temp = Path.Combine(Path.GetDirectoryName(dst)!, $"~kc-{Guid.NewGuid():N}.partial");
        try
        {
            write(temp);
            File.Move(temp, dst, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(temp)) DeleteFile(temp); } catch { /* the first error is the one to report */ }
            throw;
        }
    }

    public static void ClearReadOnly(string path)
    {
        var attr = File.GetAttributes(path);
        if ((attr & FileAttributes.ReadOnly) != 0)
            File.SetAttributes(path, attr & ~FileAttributes.ReadOnly);
    }

    /// <summary>Deletes a file for good, also a read-only one.</summary>
    public static void DeleteFile(string path)
    {
        ClearReadOnly(path);
        File.Delete(path);
    }

    /// <summary>
    /// Deletes a folder and everything in it for good. A folder link is removed itself; what it points to is not touched.
    /// Deletes as much as it can, then throws the first error.
    /// </summary>
    public static void DeleteFolder(string path)
    {
        if (IsLink(path))
        {
            Directory.Delete(path, recursive: false);
            return;
        }

        Exception? first = null;
        var all = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false };
        foreach (var e in new DirectoryInfo(path).EnumerateFileSystemInfos("*", all).ToList())
        {
            try
            {
                if (e is DirectoryInfo) DeleteFolder(e.FullName);
                else DeleteFile(e.FullName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { first ??= ex; }
        }
        if (first != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(first);
        ClearReadOnly(path);
        Directory.Delete(path, recursive: false);
    }
}
