# How Kreaton Commander is built

This document is for developers. It describes the design, the components and every class. For what the app does and how to build it, see the [README](../README.md).

## Overview

```
┌──────────────────────── KreatonCommander (WPF) ─────────────────────────┐
│ Program, App, BackgroundUpdate, UpdatePrompts, BuildInfo                │
│                                                                         │
│ AppCommands ──► MainWindow ──┬── FilePanel (left), FilePanel (right)    │
│ (menus, keys,       │        ├── CommandLine                            │
│  buttons, help)     │        └── Search, Viewer, Dialogs, Help          │
│                     ▼                                                   │
│              OperationRunner ── progress, questions, problems           │
│                     │ runs in the background                            │
│                     ▼                                                   │
│ Services: FileOperations ──► SafeFiles, CloudFiles, RecycleBin          │
│           FolderSync, SearchTransfer, Archive, Packer, FileLocks ...    │
│           Everything, ShellContextMenu, GlobalHotkey, AppSettings ...   │
└─────────────────────────────────────────────────────────────────────────┘
```

| Project | Purpose | Depends on |
|---|---|---|
| `KreatonCommander` | The Windows app, all of it | WPF, WebView2, Markdig, Velopack, Kreaton.DatePickers |
| `KreatonCommander.Tests` | xUnit tests | KreatonCommander |

There is no separate library without UI. Instead, the classes that do the work, mostly in `Services`, open no windows of their own, and that is what makes them testable. A few of them (`ShellIcons`, `ListFont`, `ScreenArea`, `WebLink`) use WPF types, and `Network` and `ShellContextMenu` show Windows' own dialogs and menu.

## Design decisions

**One table of commands.** `AppCommands` lists every command of the main window with its name, keys and menu. The menus, the key presses, the F12 list, the eight buttons and the keys in the F1 help all come from it. `MainWindow.RunAsync` says what each command does, and a command missing there is a build error.

**A target is only replaced by a finished file.** `SafeFiles.Replace` writes a temporary file beside the target, and that takes the target's name when it is complete. Cancel, an error or a full disk leaves the old file as it was. Copying, extracting, packing and saving the settings all go through it.

**Links are not followed.** A junction or symbolic link leads to files that belong somewhere else, so walking, deleting and synchronizing stop at it. The exception is a link that the user chose, such as a folder to copy or search in. `SafeFiles.IsLink` is the one place that tells links from cloud files, which are reparse points too.

**Not seeing a file doesn't mean it is gone.** A folder that can't be read is reported and left alone, never taken for empty. Synchronize would otherwise delete everything in the other one.

**Looking never downloads.** Opening an online-only cloud file makes Windows download it. The panels read only names, sizes, dates and attributes, and text and duplicate searches leave such files out and say how many. Copying has to download, and frees the space again afterwards.

**Problems are collected, not thrown.** One file that fails doesn't stop the other thousand. `FileOperations.Errors` gathers the problems, and `OperationRunner` shows them at the end and logs them.

**The engine asks through callbacks.** `FileOperations` runs on a background thread and knows no windows. Overwriting, locked files and cloud files that can't be recycled are questions it asks through functions it is given, so the tests can answer them.

**Look first, then change.** Synchronize, multi-rename and Remove empty folders first work out what will happen and show it. Removing an empty folder checks again that it is still empty.

**A zip looks like a folder.** A place inside an archive is written as an ordinary path, `C:\x\pack.zip\docs`, so tabs, history and most used folders need no special case. Archives are read-only. What needs a real file, such as viewing or dragging, gets a temporary copy.

**Slow drives don't freeze the window.** A sleeping disk or a server that is gone can take many seconds to answer. Folders, drives and free space are read in the background, and a late answer is dropped when the panel has moved on.

**Everything is optional.** With voidtools' Everything running, a search by name gets its names from there. The patterns and filters are checked again by the app, and any folder that Everything can't answer for is walked, so the results are the same.

**Little network traffic.** The app contacts GitHub for updates, and voidtools.com when the user chooses to install Everything. A Markdown file in the viewer can show pictures from the web, but its scripts never run.

## The app

These are in the project's root folder.

| Class | File | Responsibility |
|---|---|---|
| `Program` | `Program.cs` | Entry point. Runs Velopack's hooks first, hands over to a running copy when started by the hotkey, then starts the log, the update check and the window |
| `App` | `App.xaml(.cs)` | The WPF application. Logs and shows unexpected errors, and enables the ANSI and OEM code pages |
| `MainWindow` | `MainWindow.xaml(.cs)` | Two panels, title bar, command line and button bar. Knows which panel is active, carries out the commands, and saves the state on closing |
| `OperationRunner`, `WorkResult` | `OperationRunner.cs` | Runs work in the background with a progress window, asks its questions, shows its problems, and keeps the app from closing meanwhile |
| `BackgroundUpdate` | `BackgroundUpdate.cs` | Checks for and downloads an update at the start, and installs it when told to. Also tells whether another copy is open |
| `UpdatePrompts` | `UpdatePrompts.cs` | Updates as the user sees them: the notice, the question, and "Check for updates" |
| `BuildInfo` | `BuildInfo.cs` | Version, commit and build time, stamped in by `Directory.Build.props` |

### Commands

| Class | File | Responsibility |
|---|---|---|
| `CommandId` | `AppCommand.cs` | The commands. Their names are saved in the settings |
| `AppCommand` | `AppCommand.cs` | One command: menu text, keys, which of them work while typing, and who handles them |
| `CommandMenu` | `AppCommand.cs` | One menu in the title bar |
| `AppCommands` | `AppCommands.cs` | The table itself, and looking up a command by key, id or saved name |

### Controls and Models

| Class | File | Responsibility |
|---|---|---|
| `FilePanel` | `Controls/FilePanel.xaml(.cs)` | One panel: tabs, drives, path bar, file list, cursor and marks, filter, drag and drop, and refreshing when files change |
| `PanelTab` | `Controls/FilePanel.xaml.cs` | A tab: its folder and its last five folders |
| `DriveEntry` | `Controls/FilePanel.xaml.cs` | A drive in the drive list |
| `FilesDroppedEventArgs` | `Controls/FilePanel.xaml.cs` | Files dropped on a panel, and where they go |
| `CommandLine` | `Controls/CommandLine.xaml(.cs)` | The box at the bottom, with its history. Only takes the text; the window runs it |
| `StatChart`, `PieChart`, `DateBars`, `PieSlice` | `Controls/StatCharts.cs` | The drawn charts of Folder statistics, and what they share |
| `FileItem` | `Models/FileItem.cs` | A row in a panel: a file, a folder, `..` or an entry in a zip. Loads its icon when first shown |

### Services: working with files

| Class | File | Responsibility |
|---|---|---|
| `FileOperations` | `FileOperations.cs` | Copies, moves, deletes, extracts and carries out a sync, with progress, questions and Cancel |
| `ConflictChoice`, `ConflictAnswer`, `LockedChoice` | `FileOperations.cs` | The answers to its questions |
| `OpProgress`, `DeleteTarget`, `FileLockedException` | `FileOperations.cs` | How far it is, something to delete, and an error that names the program holding a file |
| `SafeFiles` | `SafeFiles.cs` | The rules where a mistake costs data: replacing, deleting, links, and whether two paths are the same file |
| `CloudFiles`, `CloudState` | `CloudFiles.cs` | Recognises cloud files without downloading them, and makes a downloaded one online-only again |
| `RecycleBin` | `RecycleBin.cs` | Sends to the Recycle Bin without any window from Windows |
| `FileLocks` | `FileLocks.cs` | Which programs have a file open, from the Windows Restart Manager |
| `FolderSync`, `SyncAction`, `SyncKind` | `FolderSync.cs` | Compares two folders and lists the steps that make the target a copy. Changes nothing itself |
| `SearchTransfer`, `TransferItem`, `TransferOptions` | `SearchTransfer.cs` | Works out where copied or moved search results go, and which are already there |
| `MultiRename`, `RenameRule`, `RenameRow`, `RenameStatus` | `MultiRename.cs` | New names from a rule, the checks on them, renaming (also swaps), and undo |
| `EmptyFolders` | `EmptyFolders.cs` | Finds empty folders and removes them, deepest first |
| `Archive` | `Archive.cs` | Lists a zip as folders, extracts to temporary copies and cleans them up, and refuses entries that point outside the target |
| `Packer` | `Packer.cs` | Packs into a .zip, or one file into a .gz |
| `FileHash` | `FileHash.cs` | SHA-256 of a file or its first part |
| `FileCompare`, `DiffLine`, `DiffKind`, `ContentResult` | `FileCompare.cs` | Compares two files by line (Myers' diff) or by byte |
| `FolderStats`, `Tally`, `Period` | `FolderStats.cs` | Counts files and bytes per extension and month |

### Services: Windows and the rest

| Class | File | Responsibility |
|---|---|---|
| `AppSettings`, `FolderVisit`, `PinnedFolder` | `AppSettings.cs` | What is remembered between runs, in `settings.json` with a backup |
| `Log` | `Log.cs` | `log.txt`: starts, errors and what file operations could not do |
| `Hotlist`, `HotlistEntry` | `Hotlist.cs` | The Ctrl+D list: pinned folders in their places, the most used in between |
| `CommandText` | `CommandText.cs` | The text side of the command line: `cd`, quoting, arguments and history |
| `DiskCheck` | `DiskCheck.cs` | Whether folders exist, asked in the background and with a time limit |
| `Everything` | `Everything.cs` | Finds, starts and downloads voidtools' Everything, checks the installer's signature, and builds search terms |
| `EverythingClient` | `Everything.cs` | Sends searches to it and receives the replies, as window messages |
| `EverythingState`, `EverythingStatus`, `EverythingItem`, `EverythingReply` | `Everything.cs` | Whether it is ready, and what it answers |
| `GlobalHotkey`, `HotkeyCombo`, `HotkeyMode` | `GlobalHotkey.cs` | The key that starts the app or brings it forward, on the Start-menu shortcut or registered by the running app |
| `Startup` | `Startup.cs` | Start with Windows, through the registry's Run key |
| `Network` | `Network.cs` | Windows' dialogs for mapping and sharing, and the share behind a drive letter |
| `ShellContextMenu` | `ShellContextMenu.cs` | The real right-click menu of Windows (COM) |
| `ShellIcons` | `ShellIcons.cs` | The icons of Windows, cached per extension where possible |
| `WebLink` | `WebLink.cs` | Saves a link dragged from a browser as a `.url` file |
| `ScreenArea` | `ScreenArea.cs` | The work area of the screen a window is on |
| `ListFont` | `ListFont.cs` | Font size and row height of the file lists |
| `Fmt`, `Wildcard` | `Util.cs` | Sizes as text, and `*.cs;*.xaml` patterns |
| `FileItemComparer` | `Util.cs` | The order of the rows: `..`, folders, files, with names sorted as in Explorer |
| `Native` | `Util.cs` | Windows' name comparison and Properties window (internal) |

### Search

| Class | File | Responsibility |
|---|---|---|
| `FileSearch` | `FileSearch.cs` | The search itself: names, text, empty folders or duplicates. Needs no window |
| `SearchQuery`, `SearchKind` | `FileSearch.cs` | What to look for |
| `SearchFilter` | `SearchResult.cs` | The limits on date and size |
| `SearchResult` | `SearchResult.cs` | One line in the list |
| `SearchWindow` | `SearchWindow.xaml(.cs)` | Find Files: reads the criteria, shows the results, and passes operations on them to the main window |
| `SearchCopyDialog` | `SearchCopyDialog.xaml(.cs)` | Where the results go, and whether they keep their folders |

### Viewer

| Class | File | Responsibility |
|---|---|---|
| `ViewerWindow` | `ViewerWindow.xaml(.cs)` | F3: text, Markdown, hex and images, with encoding detection and find |
| `HexView` | `HexView.cs` | Draws the visible lines straight from the file, so any size works |
| `FindHighlighter` | `FindHighlighter.cs` | Marks the matches on the visible lines |
| `MarkdownPage` | `MarkdownPage.cs` | Turns Markdown into the page that WebView2 shows (internal) |

### Dialogs

| Class | Responsibility |
|---|---|
| `ProgressDialog` | How far an operation is, with Cancel |
| `OverwriteDialog` | The file exists: overwrite, rename or skip |
| `LockedDialog` | A program has the file open: retry, skip or cancel |
| `InputDialog` | Asks for one line of text |
| `SyncScopeDialog`, `SyncDialog` | Whether to include subfolders, and the list of changes to confirm |
| `CompareWindow` | Two files side by side, or byte by byte |
| `FolderStatsWindow` | The charts and the list beside them |
| `MultiRenameWindow` | The rule and a preview of every name. Remembers the last rename for undo |
| `PackDialog` | Name, format, folder and compression |
| `HotlistWindow` | The most used folders, with pins and dragging |
| `EverythingWindow` | Whether Everything is ready, and the step to get there |
| `SettingsDialog` | The settings |
| `AboutWindow` | Version, credits, and "Check for updates" |

Each is in `Dialogs`, in a `.xaml` and `.xaml.cs` file of the same name.

### Help

| Class | File | Responsibility |
|---|---|---|
| `Shortcuts`, `ShortcutGroup`, `Shortcut` | `Shortcuts.cs` | The F1 list. Takes the keys of commands from `AppCommands` |
| `ShortcutsWindow` | `ShortcutsWindow.xaml(.cs)` | Shows it, or opens it as a web page |
| `CommandListWindow` | `CommandListWindow.xaml(.cs)` | F12: finds a command, runs it, or puts it on a button |
| `RegexHelpWindow` | `RegexHelpWindow.xaml(.cs)` | Help for regular expressions in multi-rename |
| `RegexSamples`, `RegexSample`, `RegexToken` | `RegexSamples.cs` | Its contents. The results shown are worked out by `MultiRename` |

## How things flow

**A key press.** `MainWindow` sees every key first and asks `AppCommands.ForKey`, which knows whether the cursor is in a text box, so that Del there deletes a letter and not a file. A command found goes to `Execute` and `RunAsync`. Keys marked `handledHere: false`, such as Ctrl+A and Num +, are left to the panel's own list or to Windows.

**Opening a folder.** `FilePanel.NavigateAsync` reads the folder or zip in the background and then replaces the rows. Each load has a number, and one that has been overtaken by a newer is dropped. The panel then watches the folder, and refreshes at most twice a second while files change. A refresh keeps marks, cursor and filter. If the folder is gone, it goes to the nearest one above that exists.

**A copy.** `MainWindow.CopyMoveAsync` asks for the target and calls `OperationRunner.RunFilesAsync`, which locks the window, shows the progress and starts `FileOperations.CopyOrMove`. A move within a drive is tried as a rename first. Otherwise each file goes through the overwrite question, `SafeFiles.Replace` and, if a program has it open, the locked question. Files of 16 MB and more are copied in parts, so progress and Cancel work inside them. At the end the problems are shown and both panels refresh.

**A delete.** Files go to the Recycle Bin one by one. Windows would delete an online-only cloud file for good without saying so, so those, and cloud files whose service refuses the Recycle Bin, are set aside and asked about together.

**A sync.** `FolderSync.Compare` only looks, and fills `Actions`. `SyncDialog` shows them, and `FileOperations.Synchronize` carries them out: deletions first, then new folders and files. Before each deletion it checks that the source is still there. Times within 2 seconds count as the same, because some drives store them that coarsely.

**A search.** `SearchWindow` makes a `SearchQuery` and starts `FileSearch.RunAsync`. Results arrive from any thread in a queue, which a timer empties into the list. Duplicates are found by size, then by a hash of the first 64 KB, then of the whole file. One file reached by two paths counts once, so that deleting the extra copy never deletes the only one.

**Working on search results.** `SearchWindow` gets functions from `MainWindow` for copy, move, rename and delete, so results get the same questions and progress as files in the panels, and the panels refresh too.

**The hotkey.** The key sits on the Start-menu shortcut, which starts the app with `--activate`. If a copy is running, the new process signals it to come forward, and ends. A key with the Windows key can't be on a shortcut, so the running app registers it.

**The settings.** They are read once at the start, and saved on closing. Some windows, such as Settings and the most used folders, also save their changes at once. The previous file is kept as `settings.backup.json`, which is used when the file is damaged. The damaged one is kept as `settings.damaged.json`.

**An update.** `BackgroundUpdate` downloads a new version in the background at the start, and `UpdatePrompts` asks once whether to install it. Nothing is installed without a yes. It also has to wait while a file operation runs or another copy is open, because the installer closes every copy.

## Adding a command

1. Add it to `CommandId`. Never rename one: the names are saved in the settings.
2. Put it in `AppCommands`, in a menu or in `KeyOnly`. Keys that a text box needs itself, such as Del, must not work while typing: pass `typing: No`.
3. Say what it does in `MainWindow.RunAsync`. The build fails until that is there.
4. If it has a key, show it in `Help/Shortcuts`. A test fails until it is there.
5. Update the README's list of shortcuts, and the user guide.

## Adding a file operation

1. Put the work in a class without windows. Report through `IProgress<OpProgress>` and stop through the `CancellationToken`.
2. Write through `SafeFiles.Replace`, delete through `SafeFiles` or `RecycleBin`, and walk folders with `SafeFiles.FilesIn` or `NotThroughLinks`.
3. Before reading contents that the user didn't ask to copy, check `CloudFiles.IsOnlineOnly`.
4. Run it with `OperationRunner.RunAsync`, or with `RunFilesAsync` if it uses `FileOperations`. Then call `RefreshBothAsync`.
5. Refuse it inside a zip with `WarnIfArchive`, unless it works there.
6. Test it with a `TempTree`: Cancel, a folder that can't be read, a link, and a file in use.

## Adding a setting

1. Add a property to `AppSettings`, with its standard value. Older settings files don't have it and get that value.
2. Show it in `SettingsDialog`, and save it there.
3. Put it into effect at the start in the `MainWindow` constructor, and after a change in `EditSettingsAsync`.

A property that is renamed loses what users had chosen.

## Tests

| Class | Covers |
|---|---|
| `DataSafetyTests` | Nothing is lost: Cancel and errors while overwriting, links, a file that is its own target, and a sync that must not delete too much |
| `FileOperationsTests` | Each answer to the overwrite question, merging folders, copying into the same folder, and deleting |
| `FileSearchTests` | Names, sizes, text, empty folders, duplicates, and Cancel |
| `OnlineOnlyTests` | Searches don't download cloud files |
| `SearchTransferTests` | Where search results go, and skipping identical files |
| `MultiRenameTests` | Rules, clashes, swaps, undo, and files in use |
| `EmptyFoldersTests` | What counts as empty, and files that arrive after the search |
| `ArchiveTests`, `PackerTests` | Unpacking and packing |
| `FolderStatsTests` | Counting per extension and date, and the steps of the axis |
| `DiskTests` | Slow drives, cleaning up temporary copies, and recognising one file under two paths |
| `SettingsTests` | Settings that survive damage |
| `CommandTableTests` | Every command is in the table once, its keys work, and the help shows them |
| `CommandTextTests` | `cd`, quoting and history |

`TempTree` is a temporary folder with short ways to fill it, look at it, make links and take away access. `OnReport` runs something at each progress report, such as Cancel. The tests use real files, and `OnlineOnlyTests` registers a temporary folder with Windows as a cloud folder, so no cloud service or network is needed. The windows themselves have no tests.
