# Kreaton Commander

A two-panel file manager in the Norton / Total Commander tradition. .NET 10, C#, WPF.

```
dotnet run
```

## Features

- Two panels with tabs (Ctrl+T / Ctrl+W / Ctrl+Tab), real Windows icons, marking, sorting, type-ahead
- Copy / move / delete / rename / new folder with progress and overwrite prompts;
  copying into the same folder makes `name - copy 01.ext`
- Windows shell right-click menu (files and folder background, incl. "Send to", "Open with", "New")
- Drag and drop: between panels copies (Shift moves); from Explorer opens the dropped folder
  (Ctrl copies, Shift moves into the panel); drag out to Explorer and other apps
- Zip files (.zip, .jar, .nupkg, .vsix) open like folders, read-only: view, copy/extract out, drag out
- F3 viewer: text (encoding detection), hex (any file size), image
- Alt+F7 search by name and/or text (plain or regex)
- Ctrl+D: the 10 most used folders
- Command line runs in PowerShell by default; shell, arguments and editor are set in Commands > Settings
- Drive list updates when USB drives are plugged in or removed

Press F1 in the app to see the keyboard shortcuts.

## Layout

| Folder | What's there |
|---|---|
| `MainWindow` | Menu, two panels, command line, F-key bar, all commands (`Execute(string)`), device-change hook |
| `Controls/FilePanel` | One pane: tabs, drive list, path box, file grid, marking, drag and drop, auto-refresh |
| `Models/FileItem` | A row (file / folder / `..` / zip entry) |
| `Services/FileOperations` | Copy / move / delete / extract engine (background thread, progress, overwrite prompts) |
| `Services/Archive` | Zip browsing as virtual folders (`C:\x\pack.zip\docs`) |
| `Services/ShellIcons`, `ShellContextMenu` | Windows shell icons and context menu (COM interop) |
| `Services/AppSettings` | `%AppData%\KreatonCommander\settings.json` |
| `Viewer/` | F3 viewer |
| `Search/` | Alt+F7 search |
| `Dialogs/` | Input, progress, overwrite and settings dialogs |
