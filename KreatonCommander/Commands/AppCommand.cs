namespace KreatonCommander.Commands;

/// <summary>
/// Every command of the main window. The names are saved in the settings (the buttons at the bottom): don't rename them.
/// </summary>
public enum CommandId
{
    View, Edit, Copy, Move, Rename, Pack, NewFolder, Delete, DeletePermanent, RemoveEmpty, BrowseFolder,
    DriveActive, ToggleHidden, ClipCopy, ClipCut, ClipPaste, CopyPath, Properties, Exit, MarkAll, UnmarkAll,
    MarkPattern, UnmarkPattern, InvertMarks, NewTab, CloseTab, NextTab, PrevTab, Hotlist, Filter, Search, Refresh,
    Swap, LeftToRight, RightToLeft, MultiRename, CompareFiles, CompareFolders, Sync, FolderStats, Explorer, Terminal,
    FocusPath, FocusCmd, NameToCmd, PathToCmd, Settings, NetConnect, NetDisconnect, NetShare, Help, CommandList, OpenLog,
    Update, About, SwitchPanel, ParentFolder, HistoryBack, HistoryForward, DriveLeft, DriveRight,
}

/// <summary>One command: its name in the menu, its keys and where they work.</summary>
/// <param name="Header">The menu text, with _ before the access key.</param>
/// <param name="Keys">The keys as shown, alternatives separated by " / ": "F2 / Shift+F6". Empty when it has none.</param>
/// <param name="KeysWhileTyping">Those of the keys that also work with the cursor in a text box.</param>
/// <param name="HandledHere">False: the keys are only shown; the file list or Windows acts on them.</param>
/// <param name="Menu">The menu it sits in, or "" for a command with only a key.</param>
public sealed record AppCommand(CommandId Id, string Header, string Keys, string KeysWhileTyping, bool HandledHere,
    string? Tip = null, bool Checkable = false, string Menu = "")
{
    /// <summary>"Comp_are files..." → "Compare files".</summary>
    public string Name { get; } = Clean(Header);

    public IEnumerable<string> AllKeys => Keys.Split(" / ", StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The first of the alternative keys ("Del / F8" → "Del"), for a button label.</summary>
    public string MainKey => AllKeys.FirstOrDefault() ?? "";

    /// <summary>True when every word of the query is part of the keys, the name or the menu.</summary>
    public bool Matches(string query) => query.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word =>
        Keys.Contains(word, StringComparison.OrdinalIgnoreCase) ||
        Name.Contains(word, StringComparison.OrdinalIgnoreCase) ||
        Menu.Contains(word, StringComparison.OrdinalIgnoreCase));

    internal static string Clean(string header) => header.Replace("_", "").TrimEnd('.', ' ');
}

/// <summary>One of the menus in the title bar; null stands for a separator line.</summary>
public sealed class CommandMenu(string header, AppCommand?[] items)
{
    public string Header { get; } = header;
    public IReadOnlyList<AppCommand?> Items { get; } =
        items.Select(c => c is null ? null : c with { Menu = AppCommand.Clean(header) }).ToList();
}
