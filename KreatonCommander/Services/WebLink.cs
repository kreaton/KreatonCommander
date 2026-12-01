using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;

namespace KreatonCommander.Services;

/// <summary>
/// A link dragged from a web browser (the address bar, a link or a tab), saved as a Windows Internet shortcut (.url)
/// that opens the page in the default browser.
/// </summary>
public static partial class WebLink
{
    /// <summary>True when the drag carries a web address and no files.</summary>
    public static bool IsPresent(IDataObject data) =>
        !data.GetDataPresent(DataFormats.FileDrop) && TryGet(data, out _, out _);

    /// <summary>The address and, when the browser gives one, the page title.</summary>
    public static bool TryGet(IDataObject data, out string url, out string? title)
    {
        title = null;
        url = Read(data, "UniformResourceLocatorW") ?? Read(data, "UniformResourceLocator") ?? "";
        // Firefox: "text/x-moz-url" is the address, a new line, then the title.
        if (Read(data, "text/x-moz-url") is { } moz)
        {
            var parts = moz.Split('\n', 2);
            if (url.Length == 0) url = parts[0];
            if (parts.Length > 1) title = parts[1];
        }
        if (url.Length == 0 && Read(data, DataFormats.UnicodeText) is { } text) url = text;
        url = url.Trim().Split('\0')[0].Trim();
        if (!IsWebAddress(url)) { url = ""; return false; }

        // Chrome and Edge offer the link as a virtual "Page title.url" file; its name is the title.
        title ??= DescriptorName(data);
        if (title is { Length: > 0 } && title.EndsWith(".url", StringComparison.OrdinalIgnoreCase)) title = title[..^4];
        return true;
    }

    /// <summary>Writes "&lt;title&gt;.url" in the folder ("- copy 01" when the name is taken) and returns its path.</summary>
    public static string Save(string folder, string url, string? title)
    {
        var name = FileName(string.IsNullOrWhiteSpace(title) ? new Uri(url).Host : title);
        var path = Path.Combine(folder, name + ".url");
        if (File.Exists(path) || Directory.Exists(path)) path = FileOperations.UniqueCopyName(path);
        // The Internet shortcut format: an INI file. UTF-8 so non-ASCII addresses survive.
        File.WriteAllText(path, $"[InternetShortcut]\r\nURL={url}\r\n", new UTF8Encoding(false));
        return path;
    }

    private static bool IsWebAddress(string s) =>
        Uri.TryCreate(s, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);

    /// <summary>A title made safe as a file name: no characters Windows forbids, no trailing dots, not too long.</summary>
    private static string FileName(string title)
    {
        var s = string.Concat(title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? ' ' : c));
        s = Spaces().Replace(s, " ").Trim().TrimEnd('.');
        if (s.Length > 120) s = s[..120].Trim();
        return s.Length == 0 ? "Link" : s;
    }

    private static string? Read(IDataObject data, string format)
    {
        try
        {
            if (!data.GetDataPresent(format)) return null;
            return data.GetData(format) switch
            {
                string s => s,
                MemoryStream ms => format.EndsWith('W') || format.StartsWith("text/")
                    ? Encoding.Unicode.GetString(ms.ToArray())
                    : Encoding.Default.GetString(ms.ToArray()),
                _ => null,
            };
        }
        catch { return null; } // some sources fail on formats they announce
    }

    /// <summary>The first file name in a FILEGROUPDESCRIPTORW: a count, then 592-byte entries with the name at offset 72.</summary>
    private static string? DescriptorName(IDataObject data)
    {
        try
        {
            if (!data.GetDataPresent("FileGroupDescriptorW") || data.GetData("FileGroupDescriptorW") is not MemoryStream ms) return null;
            var bytes = ms.ToArray();
            if (bytes.Length < 4 + 592 || BitConverter.ToInt32(bytes, 0) < 1) return null;
            var name = Encoding.Unicode.GetString(bytes, 4 + 72, 520);
            var end = name.IndexOf('\0');
            return end >= 0 ? name[..end] : name;
        }
        catch { return null; }
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
