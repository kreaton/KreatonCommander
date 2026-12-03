using System.Collections;
using System.ComponentModel;
using System.IO.Enumeration;
using System.Runtime.InteropServices;
using KreatonCommander.Models;

namespace KreatonCommander.Services;

public static class Fmt
{
    public static string Size(long bytes) => bytes < 0 ? "" : bytes.ToString("N0");

    public static string Human(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB", "PB"];
        double v = bytes;
        int i = 0;
        while (v >= 1024 && i < units.Length - 1) { v /= 1024; i++; }
        return i == 0 ? $"{bytes} B" : $"{v:0.#} {units[i]}";
    }
}

public static class Wildcard
{
    /// <summary>Splits "*.cs;*.xaml" into patterns. A bare word without wildcards becomes *word*.</summary>
    public static string[] ParsePatterns(string text, bool wrapBareWords)
    {
        var parts = text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p == "*.*" ? "*" : p)
            .Select(p => wrapBareWords && p.IndexOfAny(['*', '?']) < 0 ? $"*{p}*" : p)
            .ToArray();
        return parts.Length == 0 ? ["*"] : parts;
    }

    public static bool IsMatch(ReadOnlySpan<char> name, string[] patterns)
    {
        foreach (var p in patterns)
            if (FileSystemName.MatchesSimpleExpression(p, name, ignoreCase: true))
                return true;
        return false;
    }
}

/// <summary>Keeps ".." first, folders before files, natural (Explorer-like) name order.</summary>
public sealed class FileItemComparer(string member, ListSortDirection direction) : IComparer
{
    public int Compare(object? x, object? y)
    {
        var a = (FileItem)x!;
        var b = (FileItem)y!;
        if (a.IsParent) return -1;
        if (b.IsParent) return 1;
        if (a.IsDirectory != b.IsDirectory) return a.IsDirectory ? -1 : 1;

        int r = member switch
        {
            "Ext" => string.Compare(a.Ext, b.Ext, StringComparison.OrdinalIgnoreCase),
            "Size" => a.Size.CompareTo(b.Size),
            "Modified" => a.Modified.CompareTo(b.Modified),
            "Attributes" => string.CompareOrdinal(a.AttrText, b.AttrText),
            _ => 0
        };
        if (direction == ListSortDirection.Descending) r = -r;
        // Equal values (same date, same size...) are always listed by name, A-Z; sorting by Name itself turns around
        bool byName = member is not ("Ext" or "Size" or "Modified" or "Attributes");
        if (r == 0) r = byName && direction == ListSortDirection.Descending
            ? Native.StrCmpLogicalW(b.Name, a.Name)
            : Native.StrCmpLogicalW(a.Name, b.Name);
        return r;
    }
}

internal static class Native
{
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    public static extern int StrCmpLogicalW(string a, string b);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHELLEXECUTEINFO
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        public string? lpVerb;
        public string? lpFile;
        public string? lpParameters;
        public string? lpDirectory;
        public int nShow;
        public IntPtr hInstApp;
        public IntPtr lpIDList;
        public string? lpClass;
        public IntPtr hkeyClass;
        public uint dwHotKey;
        public IntPtr hIcon;
        public IntPtr hProcess;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO info);

    private const uint SEE_MASK_INVOKEIDLIST = 0x0000000C;

    public static void ShowProperties(string path)
    {
        var info = new SHELLEXECUTEINFO
        {
            cbSize = Marshal.SizeOf<SHELLEXECUTEINFO>(),
            lpVerb = "properties",
            lpFile = path,
            nShow = 1,
            fMask = SEE_MASK_INVOKEIDLIST
        };
        ShellExecuteEx(ref info);
    }
}
