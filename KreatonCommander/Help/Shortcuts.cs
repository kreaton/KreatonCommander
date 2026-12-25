using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using KreatonCommander.Commands;
using static KreatonCommander.Commands.AppCommands;
using static KreatonCommander.Commands.CommandId;

namespace KreatonCommander.Help;

/// <summary>One line in the shortcut list: one or more alternative key combinations and what they do.</summary>
public sealed record Shortcut(string[] Keys, string Description);

public sealed record ShortcutGroup(string Title, string? Note, Shortcut[] Items);

/// <summary>
/// The keyboard shortcuts, kept in one place so the shortcuts window and the HTML page show the same list.
/// The keys of the main window's commands come from the command table (Commands/AppCommands); the rest is written here.
/// Keys are written like "Ctrl+Shift+A"; a '+' with a space before it ("Num +") is a key, not a joiner.
/// </summary>
public static partial class Shortcuts
{
    private static Shortcut S(string keys, string description) =>
        new(keys.Split(" / "), description);

    public static readonly ShortcutGroup[] Left =
    [
        new("Panels", null,
        [
            S($"{Keys(SwitchPanel)} / Click", "Switch to the other panel (a click on the empty space below the files works too)"),
            S("Enter", "Open folder, zip file or file"),
            S($"Backspace / Ctrl+PgUp / {Keys(ParentFolder)}", "Parent folder"),
            S("Ctrl+PgDn", "Open folder under the cursor"),
            S(Keys(HistoryBack, HistoryForward), "Back / forward through the last 5 folders browsed in this panel"),
            S("Shift+Enter", "Open with Windows (e.g. a zip in its own app)"),
            S("A–Z", "Jump to the next file starting with the letter (again: the one after)"),
            S(Keys(Filter), "Filter: show only names containing the text (Esc clears)"),
            S(Keys(FocusPath), "Edit the path: type a folder, then Enter (Esc goes back)"),
            S(Keys(DriveActive), "Drive list of the source panel: type the drive letter, then Enter (Esc keeps the drive)"),
            S(Keys(DriveLeft, DriveRight), "Drive list, left / right panel (right-click a drive: properties)"),
            S("Right-click / Menu key", "Windows right-click menu"),
            S(Keys(Properties), "Properties"),
        ]),
        new("Marking", null,
        [
            S("Insert", "Mark and move down"),
            S("Shift+↑ / Shift+↓", "Mark while moving"),
            S("Space", "Mark (on a folder: calculate its size)"),
            S("Ctrl+Click", "Mark with the mouse"),
            S(Keys(MarkAll, UnmarkAll), "Mark all / unmark all"),
            S(Keys(MarkPattern, UnmarkPattern), "Mark / unmark by pattern"),
            S(Keys(InvertMarks), "Invert marks"),
        ]),
        new("Tabs", null,
        [
            S(Keys(NewTab), "New tab"),
            S($"{Keys(CloseTab)} / Middle-click", "Close tab"),
            S(Keys(NextTab, PrevTab), "Next / previous tab"),
        ]),
    ];

    public static readonly ShortcutGroup[] Right =
    [
        new("Files", "Copying into the same folder makes \"name - copy 01\". Zip files open like folders, read-only. " +
            "A cloud by the size: blue = only online, red = downloaded.",
        [
            S(Keys(View), "View"),
            S(Keys(Edit), "Edit"),
            S(Keys(Copy), "Copy to the other panel"),
            S(Keys(Move), "Move to the other panel"),
            S(Keys(Rename), "Rename"),
            S(Keys(MultiRename), "Multi-rename: replace text in the names of the marked files (also in Find results)"),
            S(Keys(CompareFiles), "Compare the left and right file, by line or by content"),
            S(Keys(NewFolder), "New folder"),
            S(Keys(Pack), "Pack into a .zip (or one file into a .gz)"),
            S(Keys(Delete), "Delete to the Recycle Bin"),
            S(Keys(DeletePermanent), "Delete permanently"),
            S(Keys(ClipCopy, ClipCut, ClipPaste), "Copy, cut, paste with the clipboard"),
            S(Keys(CopyPath), "Copy the full path to the clipboard as text"),
        ]),
        new("Drag and drop", "Drop on a folder row to copy or move into that folder.",
        [
            S("Drag", "Between panels: copy"),
            S("Shift+Drag", "Between panels: move"),
            S("Drop", "From Explorer: open the dropped folder"),
            S("Ctrl+Drop / Shift+Drop", "From Explorer: copy / move here"),
            S("Drop a link", "From a browser: save it here as a .url shortcut"),
        ]),
        new("Commands", "The command line runs in PowerShell by default; see Commands → Settings.",
        [
            S(Keys(Hotlist), "Most used folders"),
            S(Keys(BrowseFolder), "Choose a folder to open in this panel"),
            S(Keys(CommandId.Search), "Search names and text in files (Advanced: date, age, size, empty folders, duplicate files); names come from Everything when it runs"),
            S(Keys(Refresh), "Refresh"),
            S(Keys(ToggleHidden), "Show hidden and system files"),
            S(Keys(Swap), "Swap panels"),
            S(Keys(Sync), "Synchronize: make the target panel a copy of the source (shows the changes first)"),
            S(Keys(CompareFolders), "Compare folders: list what differs between source and target, change nothing"),
            S(Keys(CommandId.FolderStats), "Folder statistics: charts of the files per extension and per month or year"),
            S(Keys(LeftToRight), "Left folder to right panel: the right panel opens the left panel's folder"),
            S(Keys(RightToLeft), "Right folder to left panel: the left panel opens the right panel's folder"),
            S(Keys(Explorer), "Open this folder in Explorer"),
            S(Keys(Terminal), "Terminal in this folder"),
            S(Keys(FocusCmd), "Go to the command line (Esc goes back)"),
            S(Keys(NameToCmd, PathToCmd), "File name / full path to the command line (also: drop files on it, or paste copied files)"),
            S(Keys(CommandId.Help), "This list"),
            S(Keys(CommandList), "Find a menu command by key or name: run it, or put it on a button"),
            S("Alt+1–8", "Click button 1 to 8 at the bottom"),
        ]),
        new("Network", null,
        [
            S(Keys(NetConnect), "Connect (map) a network drive"),
            S(Keys(NetDisconnect), "Disconnect a network drive"),
            S(Keys(NetShare), "Share this folder on the network"),
        ]),
        new("Most used folders (Ctrl+D)", "Drag a folder to a new place to pin it there; click its pin to unpin. Unpinned folders are cleared each time the app starts.",
        [
            S("1–9 / 0 / A–F", "Open folder 1 to 16"),
            S("Space", "Pin or unpin"),
            S("Ctrl+↑ / Ctrl+↓", "Move up or down (pins it)"),
            S("Del", "Take off the list"),
        ]),
        new("Find Files (Alt+F7)", "Select several with Ctrl+Click, Shift+Click or Ctrl+A. Copy and move keep the folders below the search folder, or put all in one folder.",
        [
            S("Enter", "Go to the file and close the search"),
            S("F3", "View"),
            S("F5 / F6", "Copy / move the selected results"),
            S("Del / Shift+Del", "Delete to the Recycle Bin / permanently"),
        ]),
        new("Viewer (F3)", null,
        [
            S("1 / 2 / 3 / 4", "Text / Markdown / hex / image"),
            S("W", "Word wrap"),
            S("Ctrl+F / F3", "Find / find next"),
            S("N / P", "Next / previous file"),
            S("Esc", "Close"),
        ]),
    ];

    public static IEnumerable<ShortcutGroup> All => Left.Concat(Right);

    /// <summary>"Ctrl+Shift+A" → ["Ctrl", "Shift", "A"]; "Num +" stays one key.</summary>
    public static string[] SplitCombo(string combo) => Joiner().Split(combo);

    [GeneratedRegex(@"(?<=\S)\+(?=\S)")]
    private static partial Regex Joiner();

    /// <summary>A stand-alone, printable HTML page of the list, for a browser window or Print → Save as PDF.</summary>
    public static string ToHtml()
    {
        static string E(string s) => WebUtility.HtmlEncode(s);

        static void Column(StringBuilder sb, IEnumerable<ShortcutGroup> groups)
        {
            sb.Append("<div class=\"col\">");
            foreach (var g in groups)
            {
                sb.Append("<section><h2>").Append(E(g.Title)).Append("</h2><table>");
                foreach (var item in g.Items)
                {
                    sb.Append("<tr><td class=\"keys\">");
                    sb.Append(string.Join("<span class=\"or\">or</span>", item.Keys.Select(alt =>
                        "<span class=\"combo\">" +
                        string.Join("<span class=\"plus\">+</span>", SplitCombo(alt).Select(k => $"<kbd>{E(k)}</kbd>")) +
                        "</span>")));
                    sb.Append("</td><td>").Append(E(item.Description)).Append("</td></tr>");
                }
                sb.Append("</table>");
                if (g.Note != null) sb.Append("<p class=\"note\">").Append(E(g.Note)).Append("</p>");
                sb.Append("</section>");
            }
            sb.Append("</div>");
        }

        var sb = new StringBuilder();
        sb.Append($$"""
            <!DOCTYPE html>
            <html lang="en"><head><meta charset="utf-8">
            <title>Kreaton Commander – keyboard shortcuts</title>
            <style>
              :root { --indigo: #2B3A9E; --gold: #F2B21B; --ink: #1F2430; --soft: #5B6475; --line: #E3E6EE; }
              * { box-sizing: border-box; }
              body { margin: 0; font: 14px/1.45 "Segoe UI", system-ui, sans-serif; color: var(--ink); background: #F4F5F9; }
              header { background: linear-gradient(120deg, #1E2A78, #2F55D4); color: #fff; padding: 22px 32px; border-bottom: 4px solid var(--gold); }
              header h1 { margin: 0; font-size: 24px; font-weight: 600; }
              header p { margin: 4px 0 0; opacity: .8; }
              main { display: flex; gap: 22px; padding: 22px 32px 32px; align-items: flex-start; }
              .col { flex: 1; display: flex; flex-direction: column; gap: 18px; min-width: 0; }
              section { background: #fff; border: 1px solid var(--line); border-radius: 12px; padding: 14px 18px; break-inside: avoid; }
              h2 { margin: 0 0 8px; font-size: 13px; letter-spacing: .08em; text-transform: uppercase; color: var(--indigo); }
              table { border-collapse: collapse; width: 100%; table-layout: fixed; }
              td { padding: 5px 0; vertical-align: middle; border-top: 1px solid #F0F1F5; }
              tr:first-child td { border-top: none; }
              td.keys { width: 47%; padding-right: 14px; }
              .combo { white-space: nowrap; display: inline-block; margin: 1px 0; }
              kbd { display: inline-block; min-width: 26px; padding: 1px 7px; text-align: center; font: 600 12px/20px "Segoe UI", sans-serif;
                    background: #fff; border: 1px solid #C9CED8; border-bottom-width: 2px; border-radius: 5px; color: var(--ink); }
              .plus { margin: 0 3px; color: var(--soft); }
              .or { margin: 0 6px; color: var(--soft); font-size: 12px; }
              .note { margin: 8px 0 0; color: var(--soft); font-size: 12.5px; }
              @media (max-width: 760px) { main { flex-direction: column; } }
              @media print { body { background: #fff; } header { background: none; color: var(--ink); border-bottom-color: var(--ink); }
                             main { padding: 12px 0; } section { border-color: #ccc; } }
            </style></head>
            <body>
            <header><h1>Kreaton Commander – keyboard shortcuts</h1><p>v{{E(BuildInfo.Version)}} · Everything is also in the menus.</p></header>
            <main>
            """);
        Column(sb, Left);
        Column(sb, Right);
        sb.Append("</main></body></html>");
        return sb.ToString();
    }
}
