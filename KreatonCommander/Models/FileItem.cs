using System.ComponentModel;
using System.Windows.Media;
using KreatonCommander.Services;

namespace KreatonCommander.Models;

/// <summary>One row in a file panel: a file, a folder or the ".." entry.</summary>
public sealed class FileItem : INotifyPropertyChanged
{
    private long _size;
    private bool _isMarked;

    public FileItem(string name, string fullPath, bool isDirectory, long size, DateTime modified,
        FileAttributes attributes, bool isParent = false)
    {
        Name = name;
        FullPath = fullPath;
        IsDirectory = isDirectory;
        IsParent = isParent;
        _size = size;
        Modified = modified;
        Attributes = attributes;

        int dot = name.LastIndexOf('.');
        if (!isDirectory && dot > 0)
        {
            BaseName = name[..dot];
            Ext = name[(dot + 1)..];
        }
        else
        {
            BaseName = name;
            Ext = "";
        }
    }

    public static FileItem Parent(string parentPath) =>
        new("..", parentPath, true, -1, DateTime.MinValue, FileAttributes.Directory, isParent: true);

    public string Name { get; }
    public string BaseName { get; }
    public string Ext { get; }
    public string FullPath { get; }
    public bool IsDirectory { get; }
    public bool IsParent { get; }
    public DateTime Modified { get; }
    public FileAttributes Attributes { get; }

    /// <summary>Set for entries inside a zip: the archive file on disk.</summary>
    public string? ArchiveFile { get; init; }

    /// <summary>Entry name inside the archive ("dir/file.txt", folders end with "/").</summary>
    public string? EntryName { get; init; }

    public bool IsArchiveEntry => ArchiveFile != null;

    /// <summary>Whether this is a cloud file (OneDrive, iCloud ...) and if it is downloaded.</summary>
    public CloudState Cloud { get; init; }

    public bool IsCloud => Cloud != CloudState.None;

    public string CloudTip => IsDirectory ? (IsCloud ? "Cloud folder" : "") : Cloud switch
    {
        CloudState.OnlineOnly => "Cloud file, only online (not downloaded)",
        CloudState.Downloaded => "Cloud file, downloaded on this PC",
        _ => "",
    };

    private ImageSource? _icon;
    private bool _iconLoaded;

    /// <summary>Windows shell icon, loaded on first use (only rows that become visible ask for it).</summary>
    public ImageSource? Icon
    {
        get
        {
            if (!_iconLoaded && !IsParent)
            {
                _iconLoaded = true;
                // An online-only file's own icon (.exe, .ico ...) would make Windows download it: use the type's icon.
                _icon = ShellIcons.Get(FullPath, IsDirectory, IsArchiveEntry || Cloud == CloudState.OnlineOnly);
            }
            return _icon;
        }
    }

    public bool IsHidden => !IsParent && (Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0;

    /// <summary>File size in bytes; for folders -1 until computed (Space).</summary>
    public long Size
    {
        get => _size;
        set
        {
            _size = value;
            OnChanged(nameof(Size));
            OnChanged(nameof(SizeText));
        }
    }

    public bool IsMarked
    {
        get => _isMarked;
        set
        {
            if (_isMarked == value) return;
            _isMarked = value;
            OnChanged(nameof(IsMarked));
        }
    }

    public string SizeText =>
        IsParent ? "" :
        IsDirectory ? (_size >= 0 ? Fmt.Size(_size) : "<DIR>") :
        Fmt.Size(_size);

    public string DateText => IsParent ? "" : Modified.ToString("yyyy-MM-dd HH:mm");

    public string AttrText
    {
        get
        {
            if (IsParent) return "";
            Span<char> a = stackalloc char[4];
            a[0] = (Attributes & FileAttributes.ReadOnly) != 0 ? 'r' : '-';
            a[1] = (Attributes & FileAttributes.Archive) != 0 ? 'a' : '-';
            a[2] = (Attributes & FileAttributes.Hidden) != 0 ? 'h' : '-';
            a[3] = (Attributes & FileAttributes.System) != 0 ? 's' : '-';
            return new string(a);
        }
    }

    // Segoe Fluent Icons / MDL2 glyphs
    public string Glyph => IsParent ? "" : IsDirectory ? "" : "";

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
