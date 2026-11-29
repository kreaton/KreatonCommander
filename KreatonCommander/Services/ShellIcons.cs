using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KreatonCommander.Services;

/// <summary>
/// Small Windows shell icons. Most files share one icon per extension (looked up without touching the disk);
/// files that carry their own icon (.exe, .lnk, .ico ...) are looked up per path. Call on the UI thread.
/// </summary>
public static class ShellIcons
{
    private static readonly Dictionary<string, ImageSource?> ByExtension = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, ImageSource?> ByPath = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> PerFileExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".exe", ".lnk", ".ico", ".url", ".cpl", ".msc", ".scr", ".appref-ms" };

    private const string FolderKey = "<folder>";

    public static ImageSource? Get(string fullPath, bool isDirectory, bool isVirtual)
    {
        if (isDirectory)
        {
            bool isRoot = !isVirtual && Path.GetPathRoot(fullPath)?.Length == fullPath.Length;
            return isRoot ? Cached(ByPath, fullPath, () => Load(fullPath, 0, useAttributes: false))
                          : Cached(ByExtension, FolderKey, () => Load("folder", FileAttributeDirectory, useAttributes: true));
        }

        var ext = Path.GetExtension(fullPath);
        if (!isVirtual && PerFileExtensions.Contains(ext))
        {
            if (ByPath.Count > 5000) ByPath.Clear();
            return Cached(ByPath, fullPath, () => Load(fullPath, 0, useAttributes: false));
        }
        return Cached(ByExtension, ext, () => Load("file" + ext, FileAttributeNormal, useAttributes: true));
    }

    private static ImageSource? Cached(Dictionary<string, ImageSource?> cache, string key, Func<ImageSource?> load)
    {
        if (!cache.TryGetValue(key, out var icon))
            cache[key] = icon = load();
        return icon;
    }

    private static ImageSource? Load(string path, uint attributes, bool useAttributes)
    {
        var info = new SHFILEINFO();
        uint flags = SHGFI_ICON | SHGFI_SMALLICON | (useAttributes ? SHGFI_USEFILEATTRIBUTES : 0);
        var result = SHGetFileInfo(path, attributes, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), flags);
        if (result == IntPtr.Zero || info.hIcon == IntPtr.Zero) return null;
        try
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch { return null; }
        finally { DestroyIcon(info.hIcon); }
    }

    private const uint SHGFI_ICON = 0x100;
    private const uint SHGFI_SMALLICON = 0x1;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x10;
    private const uint FileAttributeDirectory = 0x10;
    private const uint FileAttributeNormal = 0x80;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
