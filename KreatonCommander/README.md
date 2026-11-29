# Kreaton Commander

A two-panel file manager in the Norton / Total Commander tradition. .NET 10, C#, WPF.

```
dotnet run
```

## Layout

| Folder | What's there |
|---|---|
| `MainWindow` | Menu, two panels, command line, F-key bar, all commands (`Execute(string)`) |
| `Controls/FilePanel` | One pane: drive list, path box, file grid, marking, sorting, type-ahead, auto-refresh |
| `Models/FileItem` | A row (file / folder / `..`) |
| `Services/FileOperations` | Copy / move / delete engine (background thread, progress, overwrite prompts) |
| `Services/AppSettings` | `%AppData%\KreatonCommander\settings.json` |
| `Viewer/` | F3 viewer: text (encoding detection), hex (any size of file), image |
| `Search/` | Alt+F7: find files by wildcard and/or text (plain or regex), in parallel |
| `Dialogs/` | Input, progress and overwrite dialogs |

Press F1 in the app to see the keyboard shortcuts.
