using System.Windows.Input;
using static KreatonCommander.Commands.CommandId;

namespace KreatonCommander.Commands;

/// <summary>
/// The one list of commands. The menus, the keys, the command list (F12), the buttons at the bottom and the keys in the
/// shortcut help all come from here. To add a command: add it to <see cref="CommandId"/>, put it in this list, and say
/// what it does in MainWindow.RunAsync (the build fails until that is there).
/// </summary>
public static class AppCommands
{
    /// <summary>For <c>typing</c>: none of the keys work with the cursor in a text box, which uses them itself.</summary>
    private const string No = "";

    private static AppCommand C(CommandId id, string header, string keys, string? typing = null, bool handledHere = true,
        bool checkable = false, string? tip = null) =>
        new(id, header, keys, typing ?? keys, handledHere, tip, checkable);

    public static IReadOnlyList<CommandMenu> Menus { get; } =
    [
        new("_Files",
        [
            C(View, "_View", "F3"),
            C(Edit, "_Edit", "F4"),
            C(Copy, "_Copy...", "F5"),
            C(Move, "_Move...", "F6"),
            C(Rename, "_Rename...", "F2 / Shift+F6", typing: No),
            C(Pack, "Pac_k into .zip / .gz...", "Alt+F5",
                tip: "Pack the marked files and folders (or the one under the cursor) into a zip file, or a single file into a .gz"),
            C(NewFolder, "_New folder...", "F7"),
            C(Delete, "_Delete", "Del / F8", typing: "F8"),
            C(DeletePermanent, "Delete _permanently", "Shift+Del", typing: No),
            C(RemoveEmpty, "Remove empty _folders...", "",
                tip: "Remove the folders with no files in them, inside the marked folders or the current folder. Asks first."),
            null,
            C(BrowseFolder, "_Open folder...", "Ctrl+O"),
            C(DriveActive, "Chan_ge drive...", "Alt+↓", typing: No,
                tip: "Open the drive list of the source panel: type the drive letter, then Enter. Esc keeps the drive."),
            C(ToggleHidden, "Show h_idden/system files", "Ctrl+H", checkable: true),
            null,
            C(ClipCopy, "Copy to clip_board", "Ctrl+C", typing: No),
            C(ClipCut, "Cu_t to clipboard", "Ctrl+X", typing: No),
            C(ClipPaste, "_Paste", "Ctrl+V", typing: No),
            C(CopyPath, "Copy pat_h to clipboard", "Ctrl+Shift+C", typing: No,
                tip: "Put the full path of the marked files and folders (or the one under the cursor) on the clipboard as text, one per line"),
            null,
            C(Properties, "P_roperties", "Alt+Enter", typing: No),
            null,
            C(Exit, "E_xit", "Alt+F4", handledHere: false),
        ]),
        new("_Mark",
        [
            C(MarkAll, "Mark _all", "Ctrl+A", handledHere: false),
            C(UnmarkAll, "_Unmark all", "Ctrl+Shift+A", handledHere: false),
            C(MarkPattern, "_Mark by pattern...", "Num +", handledHere: false),
            C(UnmarkPattern, "U_nmark by pattern...", "Num -", handledHere: false),
            C(InvertMarks, "_Invert marks", "Num *", handledHere: false),
        ]),
        new("_Tabs",
        [
            C(NewTab, "_New tab", "Ctrl+T"),
            C(CloseTab, "_Close tab", "Ctrl+W"),
            C(NextTab, "Ne_xt tab", "Ctrl+Tab"),
            C(PrevTab, "_Previous tab", "Ctrl+Shift+Tab"),
        ]),
        new("_Commands",
        [
            C(Hotlist, "Most used _folders...", "Ctrl+D"),
            C(Filter, "F_ilter names...", "Ctrl+F"),
            C(CommandId.Search, "_Search files...", "Alt+F7"),
            C(Refresh, "_Refresh", "Ctrl+R"),
            null,
            C(Swap, "S_wap panels", "Ctrl+U"),
            C(LeftToRight, "Left folder _to right panel", "Ctrl+→", typing: No,
                tip: "Open the left panel's folder in the right panel"),
            C(RightToLeft, "Right folder to left p_anel", "Ctrl+←", typing: No,
                tip: "Open the right panel's folder in the left panel"),
            null,
            C(MultiRename, "M_ulti-rename...", "Ctrl+M", typing: No,
                tip: "Rename the marked files and folders at once by replacing text in their names, with a preview that checks for clashes"),
            C(CompareFiles, "_Compare files...", "Ctrl+Alt+C", typing: No,
                tip: "Compare the file selected in the left panel with the one in the right panel, by line or by content"),
            C(CompareFolders, "Compare f_olders...", "Ctrl+Shift+F",
                tip: "List what differs between the source and target folders: only on one side, or newer on one side. Changes nothing."),
            C(Sync, "S_ynchronize...", "Ctrl+Shift+S",
                tip: "Make the target panel's folder a copy of the source: copy new files, update older ones, delete extra ones. Shows the changes first."),
            C(CommandId.FolderStats, "Fol_der statistics...", "Ctrl+I",
                tip: "Charts of what is in the marked folders (or the one under the cursor): files or size per extension, and per month or year"),
            null,
            C(Explorer, "Open in _Explorer", "Ctrl+E"),
            C(Terminal, "Ter_minal here", "Ctrl+Alt+T"),
            null,
            C(FocusPath, "Go to pat_h", "Ctrl+L / Alt+D",
                tip: "Edit the path at the top of the active panel: type a folder and press Enter. Esc goes back to the panel."),
            C(FocusCmd, "Go to command _line", "Ctrl+↓", typing: No,
                tip: "Put the cursor in the command line at the bottom. Esc goes back to the panel."),
            C(NameToCmd, "File _name to command line", "Ctrl+Enter", typing: No,
                tip: "Add the names of the marked files (or the one under the cursor) to the command line"),
            C(PathToCmd, "Full _path to command line", "Ctrl+Shift+Enter", typing: No,
                tip: "Add the full paths of the marked files (or the one under the cursor) to the command line"),
            null,
            C(Settings, "Settin_gs...", ""),
        ]),
        new("_Network",
        [
            C(NetConnect, "_Connect network drive...", "Ctrl+Shift+N",
                tip: "Map a shared folder on the network to a drive letter (Windows' Map Network Drive)"),
            C(NetDisconnect, "_Disconnect network drive...", "Ctrl+Shift+D",
                tip: "Remove a mapped network drive"),
            null,
            C(NetShare, "_Share this folder...", "Ctrl+Shift+H",
                tip: "Share the active panel's folder on the network (the folder's Sharing properties)"),
        ]),
        new("_Help",
        [
            C(CommandId.Help, "_Keyboard shortcuts", "F1"),
            C(CommandList, "_Shortcuts...", "F12",
                tip: "Find a command by part of its key or name, run it, or put it on one of the eight buttons at the bottom"),
            null,
            C(OpenLog, "Open _log file", "",
                tip: "What went wrong and when: errors, and files that could not be copied or deleted. The file stays on this computer."),
            C(Update, "Check for _updates", ""),
            C(About, "_About Kreaton Commander", ""),
        ]),
    ];

    /// <summary>Commands with only a key.</summary>
    private static readonly AppCommand[] KeyOnly =
    [
        C(SwitchPanel, "Switch panel", "Tab", typing: No),
        C(ParentFolder, "Parent folder", "Alt+↑", typing: No),
        C(HistoryBack, "Back", "Alt+←", typing: No),
        C(HistoryForward, "Forward", "Alt+→", typing: No),
        C(DriveLeft, "Drive list, left panel", "Alt+F1"),
        C(DriveRight, "Drive list, right panel", "Alt+F2"),
    ];

    /// <summary>The commands in the menus, in menu order: what F12 lists and what can be put on a button.</summary>
    public static IReadOnlyList<AppCommand> InMenus { get; } = Menus.SelectMany(m => m.Items).OfType<AppCommand>().ToList();

    public static IReadOnlyList<AppCommand> All { get; } = [.. InMenus, .. KeyOnly];

    /// <summary>The commands on the eight buttons at the bottom, until the user chooses others.</summary>
    public static IReadOnlyList<CommandId> DefaultButtons { get; } = [View, Edit, Copy, Move, NewFolder, Delete, CommandId.Search, Exit];

    private static readonly Dictionary<CommandId, AppCommand> ById = All.ToDictionary(c => c.Id);
    private static readonly Dictionary<(Key, ModifierKeys), CommandId> ByKey = KeyMap(c => c.Keys);
    private static readonly Dictionary<(Key, ModifierKeys), CommandId> ByKeyWhileTyping = KeyMap(c => c.KeysWhileTyping);

    public static AppCommand Get(CommandId id) => ById[id];

    /// <summary>The keys of one or more commands as text for the shortcut help: "Alt+F1 / Alt+F2".</summary>
    public static string Keys(params CommandId[] ids) => string.Join(" / ", ids.Select(id => Get(id).Keys));

    /// <summary>The command a key press stands for, or null.</summary>
    /// <param name="typing">The cursor is in a text box.</param>
    public static CommandId? ForKey(Key key, ModifierKeys modifiers, bool typing) =>
        (typing ? ByKeyWhileTyping : ByKey).TryGetValue((key, modifiers), out var id) ? id : null;

    /// <summary>The menu command with this name in the settings, or null when there is none (any more).</summary>
    public static CommandId? FromSetting(string? name) => InMenus.FirstOrDefault(c => c.Id.ToString() == name)?.Id;

    private static Dictionary<(Key, ModifierKeys), CommandId> KeyMap(Func<AppCommand, string> keys) =>
        All.Where(c => c.HandledHere)
           .SelectMany(c => keys(c).Split(" / ", StringSplitOptions.RemoveEmptyEntries).Select(k => (Key: ParseKey(k), c.Id)))
           .ToDictionary(k => k.Key, k => k.Id);

    /// <summary>"Ctrl+Shift+F" → the key F with Ctrl and Shift. Throws when the text isn't a key.</summary>
    public static (Key Key, ModifierKeys Modifiers) ParseKey(string text)
    {
        var parts = Help.Shortcuts.SplitCombo(text);
        var modifiers = ModifierKeys.None;
        foreach (var m in parts[..^1])
            modifiers |= m switch
            {
                "Ctrl" => ModifierKeys.Control,
                "Shift" => ModifierKeys.Shift,
                "Alt" => ModifierKeys.Alt,
                _ => throw new FormatException($"Unknown modifier in {text}"),
            };
        var key = parts[^1] switch
        {
            "←" => Key.Left, "→" => Key.Right, "↑" => Key.Up, "↓" => Key.Down,
            "Del" => Key.Delete, "Enter" => Key.Enter, "Tab" => Key.Tab,
            "Num +" => Key.Add, "Num -" => Key.Subtract, "Num *" => Key.Multiply,
            [>= 'A' and <= 'Z'] letter => Key.A + (letter[0] - 'A'),
            ['F', .. var n] when int.TryParse(n, out var f) && f is >= 1 and <= 12 => Key.F1 + (f - 1),
            _ => throw new FormatException($"Unknown key in {text}"),
        };
        return (key, modifiers);
    }
}
