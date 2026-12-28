# Kreaton Commander

[![Release](https://img.shields.io/github/v/release/kreaton/KreatonCommander?include_prereleases)](https://github.com/kreaton/KreatonCommander/releases)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
![Status: beta](https://img.shields.io/badge/status-beta-yellow)
![Windows](https://img.shields.io/badge/platform-Windows-lightgrey)
![.NET 10](https://img.shields.io/badge/.NET-10-lightgrey)
![WPF](https://img.shields.io/badge/UI-WPF-lightgrey)
[![GitHub stars](https://img.shields.io/github/stars/kreaton/KreatonCommander?style=flat&logo=github&color=yellow)](https://github.com/kreaton/KreatonCommander/stargazers)

⭐ If Kreaton Commander earns a place on your machine, [star it on GitHub](https://github.com/kreaton/KreatonCommander) — it's free, made by one developer, and stars are how other people find it. I'd also be grateful if you <a href="https://www.buymeacoffee.com/phejndorf"><img src="https://img.shields.io/badge/buy%20me%20a%20coffee-FFDD00?style=flat&logo=buymeacoffee&logoColor=black" alt="buy me a coffee ☕" align="top"></a> to show your appreciation.

⬇️ **[Download the installer](https://github.com/kreaton/KreatonCommander/releases)** · [How to install](#install)

![Kreaton Commander with two folders side by side, two files marked in the active left panel](images/screenshot.png)

📖 **[Read the illustrated Guide to Kreaton Commander](docs/Guide%20to%20Kreaton%20Commander.pdf)** (PDF booklet, from the first start to advanced use)

**A two-panel file manager for Windows.**

Kreaton Commander shows two folders side by side, so copying and moving is one key away. It views files, compares and synchronizes folders, searches names and file contents, opens zip files like folders and packs new ones, and uses the real Windows icons and right-click menu.

▶️ **[Watch the six-minute introduction on YouTube](https://youtu.be/DjgbKSL25FI)**

> [!WARNING]
> **This is a pre-release (beta).** It is nearly finished, but there may still be rough edges, and keep backups of files you care about. Copy, move, delete and synchronize work on real files. Deleting uses the Recycle Bin unless you hold Shift.

## Install

Open the **[releases page](https://github.com/kreaton/KreatonCommander/releases)**, pick the newest release, and download and run **KreatonCommander-win-Setup.exe**. If your PC doesn't have the .NET 10 Desktop Runtime yet, the installer adds it.

The installer isn't code-signed and not many people have downloaded it yet, so expect warnings along the way.

The [illustrated install guide](https://kreaton.github.io/WindowsApps/#install) shows each step, and also covers [other blockers](https://kreaton.github.io/WindowsApps/#blocked) such as Smart App Control, antivirus and work PCs.

**You only need to install it once: the app updates itself.** Each time the app starts, it checks for a newer version and downloads it in the background, then asks whether to install it. **Yes** restarts it with the new version, keeping your tabs and settings. With **No**, nothing is installed, and the version at the bottom right says **Update … ready – install** until you click it. To update right away, click the ⓘ button (or **Help → Check for updates**). While the app is in beta, it updates to newer pre-releases. To remove the app, use **Settings → Apps → Installed apps** in Windows.

New to the app? The illustrated **[Guide to Kreaton Commander](docs/Guide%20to%20Kreaton%20Commander.pdf)** (PDF booklet) takes you from the first start to advanced use.

## What it does

### Files and folders

- **Two panels with tabs:** Ctrl+T opens a tab, Ctrl+W closes it and Ctrl+Tab switches. Tabs are remembered between runs. The active panel's path bar is blue and says **Source**, the other one says **Target**, so you always see which way F5/F6 copy and move; Tab or a click anywhere in a panel, also on the empty space below the files, makes it the active one. When both panels show the same folder, both path bars turn red and say *(Same directory)*.
- **Newest first:** folders open sorted by date, newest first, with subfolders before files. Click a column header to sort by it; click again to turn it around.
- **Copy, move, delete, rename and new folder,** with progress and overwrite prompts. When a file already exists you can overwrite or skip it, do the same for all of them, or choose *Overwrite all older/same size*: from then on a file is replaced when it is older than the new one or the same size, and kept otherwise. *Rename* keeps both and copies the new file under a name you can edit (prefilled as `name - copy 01.ext`); *Rename all* does that for every clash. When a program has a file open, the message names it ("The file is locked by Microsoft Word (WINWORD.EXE). Close it and press Retry.") and offers *Retry*, *Skip* and *Cancel*; the program is found through the Windows Restart Manager. Copying into the same folder makes `name - copy 01.ext`.
- **Cloud files** (OneDrive, iCloud, Dropbox and others that use the Windows cloud files API) have a small cloud at the left of the Size column: blue when the file is only online, red when it is downloaded on this PC, grey for a cloud folder. Showing them never downloads anything. Deleting works on files that are only online too, without downloading them first. Cloud files that can't go to the Recycle Bin (iCloud Drive allows none, and a file that is only online can't go there either) are listed, and you're asked whether to delete them permanently. Copying a file that is only online downloads it to read it, then makes it online-only again, so no downloaded copy is left behind; moving works from iCloud Drive too.
- **Multi-rename** (Ctrl+M, Commands menu, and in the Find results): replace a piece of text in the names of all the marked files and folders at once, e.g. `(1)` with `_edited`, or with nothing to remove it. Regular expressions (with `$1` groups) and the extension are optional; the **?** button beside *Regular expression* opens help with samples you can fill in with one click. Every new name is shown before anything happens, and **Rename** only works when no two files would get the same name, no new name is already taken in the folder, and every name is valid in Windows; the problems are shown in red. Swapping names and changing only upper/lower case work too. **Undo last rename** in the same window puts the names from the last multi-rename back (while the program runs), after checking that every file is still there and no old name has been taken since.
- **Remove empty folders** (Files menu): finds the folders with no files in them, inside the marked folders or the current folder, lists them and asks before removing them. A hidden file keeps its folder.
- **Real Windows icons and the Windows right-click menu,** including *Send to*, *Open with* and *New*.
- **Drag and drop:** between panels it copies; hold Shift to move. A folder dragged in from Explorer opens in the panel; hold Ctrl to copy or Shift to move into it instead. You can also drag files out to Explorer and other apps. Drag a link, the address bar or a tab from a web browser onto a panel and it is saved there as an Internet shortcut named after the page (`Page title.url`), which opens the page in your browser; drop it on a folder row to save it in that folder.
- **Zip files open like folders** (.zip, .jar, .nupkg, .vsix), read-only: view, copy out and drag out.
- **Pack** (Alt+F5) puts the marked files and folders into a new .zip, keeping the folders' structure, or a single file into a .gz. You choose the name, whether it goes in the other panel or this one, and the compression. It uses .NET's own compression, so nothing extra is installed. If Windows denies access to a folder, the rest is still packed and you are told which folders are missing.
- **Filter:** Ctrl+F shows only the files and folders whose name contains what you type.
- **Most used folders:** Ctrl+D lists the 16 folders you use most, with keys 1–9, 0 and A–F. Pin a folder to keep it in place, or drag it to a new position, which pins it there. Click the pin again to unpin it. Each time the app starts, the list begins afresh: only the pinned folders are kept.

### Viewing, comparing and synchronizing

- **F3 viewer** for text (with encoding detection), hex (any file size) and images, also HEIC photos from iPhones (with Microsoft's free *HEIF Image Extensions* from the Microsoft Store; without them the viewer says so). Markdown files (.md) open rendered, with tables, images and links; press 1 for the plain text and 2 to go back.
- **Compare files** (Ctrl+Alt+C) compares the file selected in the left panel with the one in the right panel. *By line* shows the two side by side with changed, removed and added lines coloured, and F8 jumps to the next difference. *By content* compares the bytes and tells you whether the files are identical, or where they first differ.
- **Synchronize** (Commands menu, Ctrl+Shift+S) makes the target panel's folder a copy of the source. It first asks whether to include all subfolders or only the files in the folder itself. It copies new files, updates files that are older in the other panel and deletes files that are only there; files that are newer in the other panel are left alone. Nothing changes until you have seen the counts and the full list and chosen **Sync**, and deleted files go to the Recycle Bin unless you untick it.
- **Compare folders** (Commands menu, Ctrl+Shift+F) does the same comparison but changes nothing: it lists what is only in the source, only in the target, or newer on one side, with counts and sizes. If you then want the target to match, **Synchronize...** in the same window takes you to the normal sync question.
- **Folder statistics** (Commands menu, Ctrl+I) shows what is in the marked folders, or the folder under the cursor, subfolders included. **By extension** is a pie chart of the seven largest extensions and the rest together; **By date** has a bar per month or year the files were last modified, for all files or one extension. Both count files or size, and a list beside the chart has every number. **Refresh** (Ctrl+R or F5) counts again. Only names, sizes and dates are read, so cloud files are not downloaded.
- **Search** (Alt+F7) by name and/or text inside files, plain or regex. Text is not searched in cloud files that are only online, so nothing is downloaded; the status line says how many were left out. The name box keeps your last ten searches in a drop-down list. Open **Advanced search** (Alt+A) to also limit by age (older or newer than so many minutes, hours, days, weeks, months or years), by the date last modified (a year, a month or any two days, picked or typed such as `2001`, `2001-03` or `2001-` for that year and later; it starts as this year) and by size (between two sizes), or find **empty folders** only (no files anywhere inside; a folder holding only empty folders is listed once, so one delete clears it), or find **duplicate files** only: files with the same content, whatever their names and dates, listed in groups (largest files first, every other group tinted). Right-click and choose **Select extra copies** to select all but the first file of each group, then Delete keeps one copy of each. Empty files and online-only cloud files are left out, so nothing is downloaded. When the section is folded away, its header shows which of these are still on. With [Everything](https://www.voidtools.com) (free, by voidtools) running, a search by name gets its names from Everything instead of walking the folders: a whole drive takes a fraction of a second instead of minutes. This happens for searches without **Find text**, with hidden/system files included, in folders on local NTFS drives Everything indexes. Everything else is walked as before, and the results are the same either way; the status line says so when Everything answered. To always walk, click the magnifier in the title bar and untick **Use Everything in Find Files when it is running**. Double-click a result, press Enter or click **Go to file** to go to it in the active panel and close the search. Select results (Ctrl+click, Shift+click, Ctrl+A) to **copy** (F5), **move** (F6) or **delete** (Del, Shift+Del) them right there. Copy and move keep each result's folders below the searched folder, so nothing collides; untick that to put them all in one folder, where results with the same name are numbered `name (2).ext` (a selected folder's files go in one by one, so the copy is flat). Tick **Skip identical files** to leave out every file whose content is already in the target, or was already copied in the same run, whatever its name: an easy way to gather photos from many folders into one without duplicates.

### Drives and network

- **Drive list** with your disks, USB drives (as soon as they're plugged in) and network drives, which show their share (`\\server\share`). A mapped drive that can't be reached shows as *disconnected*, and choosing it reconnects it. Right-click a drive for its Windows properties.
- **Network menu:** connect (map) and disconnect network drives, and share the active folder on the network.

### Command line and settings

- **Command line** at the bottom, run by PowerShell by default. The note to its right shows which program runs it; click it to change it. Its dropdown, or Up/Down, has the last 10 commands, and `cd path` changes the panel's folder. **Ctrl+↓** puts the cursor in it and Esc goes back to the panel. Ctrl+Enter adds the names of the marked files (or the one under the cursor) and Ctrl+Shift+Enter their full paths. Ctrl+Shift+C (Files → Copy path to clipboard) puts those full paths on the clipboard as text instead, one per line. You can also drop files on it from a panel or Explorer, or copy files (Ctrl+C) and paste them into it, which adds their full paths.
- **Settings** (Commands → Settings): the command-line program and its arguments, the F4 editor, hidden files, the file lists' font, size and line spacing (Segoe UI 9 pt by default, with a preview), and **Start with Windows**, which opens Kreaton Commander when you sign in. Uninstalling removes it again. A **hotkey** (Ctrl+Alt+K, or your own choice of Ctrl, Alt, Shift and Windows plus a letter or digit) starts Kreaton Commander, or brings it to the front if it's running. Settings says if another program or Windows already has the key. The key goes on the Start-menu shortcut, so Windows can start the app with it. A shortcut key can't include the Windows key, so a key with it only brings a running Kreaton Commander to the front.

## Keyboard shortcuts

| Action | Shortcut |
| --- | --- |
| Switch panel | Tab |
| Open / parent folder | Enter / Backspace or Alt+↑ |
| Back / forward through the last folders | Alt+← / Alt+→ |
| Edit the path of the active panel | Ctrl+L or Alt+D |
| Open with Windows | Shift+Enter |
| View / edit | F3 / F4 |
| Copy / move to the other panel | F5 / F6 |
| Rename | F2 / Shift+F6 |
| Multi-rename (replace text in the marked names) | Ctrl+M |
| New folder | F7 |
| Pack into a .zip / .gz | Alt+F5 |
| Delete (Recycle Bin) / delete permanently | Del or F8 / Shift+Del |
| Compare the left and right file | Ctrl+Alt+C |
| Mark / mark all / unmark all | Insert or Space / Ctrl+A / Ctrl+Shift+A |
| Mark or unmark by pattern / invert | Num + / Num − / Num * |
| New tab / close tab / next tab | Ctrl+T / Ctrl+W / Ctrl+Tab |
| Filter the panel by name (Esc clears) | Ctrl+F |
| Most used folders | Ctrl+D |
| Choose a folder for the active panel | Ctrl+O |
| Search | Alt+F7 |
| Change drive in the source panel (type the letter, Enter) | Alt+↓ |
| Drive list left / right | Alt+F1 / Alt+F2 |
| Swap panels | Ctrl+U |
| Open the left folder in the right panel / the right folder in the left panel | Ctrl+→ / Ctrl+← |
| Synchronize (make the target panel a copy of the source) | Ctrl+Shift+S |
| Compare folders (list the differences, change nothing) | Ctrl+Shift+F |
| Folder statistics (charts per extension and date) | Ctrl+I |
| Open the folder in Explorer / terminal here | Ctrl+E / Ctrl+Alt+T |
| Connect / disconnect a network drive | Ctrl+Shift+N / Ctrl+Shift+D |
| Share this folder on the network | Ctrl+Shift+H |
| Show hidden files / refresh | Ctrl+H / Ctrl+R |
| Properties | Alt+Enter |
| Go to the command line | Ctrl+↓ |
| File name / full path to the command line | Ctrl+Enter / Ctrl+Shift+Enter |
| Copy the full path to the clipboard as text | Ctrl+Shift+C |
| Find a command, run it or put it on a button | F12 |
| The eight buttons at the bottom | Alt+1 … Alt+8 |

Press **F1** in the app for the full list, including the viewer's keys. It opens in its own window that can stay beside the app, and **Open in browser** turns it into a page you can keep in a tab, print or save as PDF. Everything is also in the menus.

**Help → Shortcuts** (F12) lists every command in the menus. Type part of a key or a name to find one, such as `ctrl+s` or `copy`. Press Enter to run it, or put it on one of the eight buttons at the bottom of the window; each has a blue number from 1 to 8, and Alt+1 to Alt+8 click them. **Reset** puts the standard eight back.

## Good to know

- Letters typed in a panel jump to the next matching file below the cursor, going round to the top. Press the same letter again to step through all files that start with it, or type a few letters quickly to narrow it down.
- In the **Ctrl+F** filter, `*` and `?` work too, and copy, delete and marking work on the rows shown; Esc or opening another folder brings the rest back.
- Space on a folder calculates its size.
- Panels refresh by themselves when files change on disk.
- In the Markdown view, links to other files open in the viewer and web links open in your browser. Scripts in a Markdown file never run.
- Your tabs, window position, settings, command history and most used folders are kept in `%AppData%\KreatonCommander\settings.json`, with the version before it as a backup. If the file is ever damaged, the backup is used.
- **Help → Open log file** shows what went wrong and when: errors, and files that could not be copied or deleted. It can hold file names and stays on your computer (`%AppData%\KreatonCommander\log.txt`).
- Temporary copies of files opened from a zip are removed at the start of the app once they haven't changed for a week.
- The title bar holds the menus and a folder button that shows the active folder and opens the most used folders. At its right, the gear opens **Settings**, the magnifier (orange while Everything is running and turned on; its tooltip gives Everything's version) shows whether Everything is ready, turns its use on or off, starts it, or downloads and installs it from voidtools.com (only an installer signed by voidtools is run), and the **ⓘ** button opens About, with **Check for updates** and the keyboard shortcuts.
- The version is at the bottom right of the window; hover over it to see the build time and commit.

---

## For developers

The app is built with WPF on .NET 10. The Windows icons and right-click menu come from the Windows shell through COM interop, Markdown is rendered with [Markdig](https://github.com/xoofx/markdig) and shown in WebView2, and installs and updates use [Velopack](https://velopack.io).

| Folder | What's there |
|---|---|
| `MainWindow` | Two panels, title bar and button bar, what each command does (`RunAsync`), device-change hook |
| `Commands/AppCommands` | The one list of commands: names, keys and menus. The menus, keys, F12 list, buttons and the keys in the help come from it |
| `OperationRunner` | Runs copy, delete, compare, pack etc. in the background with a progress window; keeps the app from closing meanwhile |
| `BackgroundUpdate`, `UpdatePrompts` | Checks for and downloads updates at start; asks before installing, and Check for updates |
| `Controls/CommandLine`, `Services/CommandText` | The command line: the box, and its quoting, history and `cd` |
| `Controls/FilePanel` | One panel: tabs, drive list, path bar, file grid, marking, filter, drag and drop, auto-refresh |
| `Models/FileItem` | A row (file, folder, `..` or zip entry) |
| `Services/FileOperations` | Copy, move, delete and extract engine (background thread, progress, overwrite prompts) |
| `Services/FileLocks` | Which program has a file open (Windows Restart Manager), for the "locked by" message |
| `Services/EmptyFolders` | Finds empty folders and removes them, deepest first and only if still empty |
| `Services/FolderStats`, `Controls/StatCharts` | Folder statistics: the counts per extension and month, and the pie and bar charts |
| `Services/FolderSync`, `FileCompare` | Synchronize and Compare folders (the comparison; `FileOperations` carries it out) and the line diff / byte compare |
| `Services/SafeFiles` | Shared rules that protect files: replace only by a finished file, never follow folder links |
| `Services/Archive` | Zip browsing as virtual folders (`C:\x\pack.zip\docs`) |
| `Services/Packer` | Pack into .zip / .gz (System.IO.Compression) |
| `Services/ShellIcons`, `ShellContextMenu` | Windows shell icons and right-click menu (COM interop) |
| `Services/Network`, `Startup`, `GlobalHotkey` | Map, disconnect and share dialogs; start with Windows; the hotkey that starts the app or brings it to the front |
| `Services/Everything` | Optional name search through Everything (voidtools): its window-message IPC, status, and the signed installer download |
| `Services/AppSettings`, `Log` | `settings.json` (with a backup) and `log.txt` in `%AppData%\KreatonCommander` |
| `Services/DiskCheck` | Asks whether folders exist without blocking the window on a slow drive |
| `Search/FileSearch` | The search engines of Find Files: names, text, empty folders, duplicates. No window needed |
| `Viewer/` | F3 viewer: text, Markdown, hex and image |
| `Search/` | Alt+F7 search |
| `Dialogs/` | Sync, compare, settings, About and the smaller dialogs |
| `Help/` | The F1 shortcuts window and the F12 command list |
| `tools/make-icon.cs` | Draws the app icon: `dotnet run tools/make-icon.cs -- KreatonCommander/Assets` |

[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) explains the design, the components and every class, and how to add a command, a file operation or a setting.

### Build and run

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). You can also open `KreatonCommander.slnx` in a Visual Studio version that supports .NET 10.

The date picker comes from [Kreaton.DatePickers](https://github.com/kreaton/DatePickers) on GitHub Packages, which wants a GitHub sign-in also for public packages. Do this once per PC, in PowerShell and with your own user name:

```powershell
gh auth refresh -h github.com -s read:packages
dotnet nuget add source https://nuget.pkg.github.com/kreaton/index.json --name kreaton --username USER --password (gh auth token)
```

Then:

```powershell
dotnet build KreatonCommander.slnx
```

```powershell
dotnet run --project KreatonCommander
```

### Releases

Every push to `main` builds the app on GitHub Actions and publishes a new release (`.github/workflows/release.yml`). To push without releasing, add `[skip ci]` to the commit message. You can also start a release by hand from the repository's Actions tab, or run `KreatonCommander\BuildRelease.ps1` locally. Add `-LocalOnly` to build without uploading.

The repository must stay public, because the update check reads its releases without logging in.

### Versioning

Versions look like **0.0.1-beta**, and the full build reads like `v0.0.1-beta · 2026-11-29 19:30 · 30711c7` (version · build time · commit).

- **Major.Minor** is set by hand with `<MajorMinor>` in [`Directory.Build.props`](Directory.Build.props). Raise it for bigger changes.
- **The pre-release label** is set with `<PreReleaseLabel>` in the same file (now `beta`). While it's set, releases are published as GitHub pre-releases and the app's update check follows pre-releases. Empty it for the first stable release.
- **The last number** is worked out by `BuildRelease.ps1`: one higher than the latest release with the same Major.Minor. The first release starts at 1 for 0.0 and at 0 otherwise. It's passed to the build as `-p:BuildNumber=…`, and local builds use 0.
- **The commit** is added by the .NET SDK from git. The build time is stamped in by `Directory.Build.props`, and `KreatonCommander/BuildInfo.cs` puts it all together.

## Changelog

See [CHANGELOG.md](https://github.com/kreaton/KreatonCommander/blob/changelog/CHANGELOG.md) for what changed in each release. It is rebuilt from the commit history after every release (`.github/workflows/changelog.yml`).

## License & Authorship

This project is distributed under the terms of the [MIT License](LICENSE).

**AI authorship note:** Most of the source code in this repository was generated with AI coding agents (Claude Code), under my direction and review. Purely AI-generated material may not be eligible for copyright protection in some jurisdictions. To the extent any part of this project is protected by copyright, it is licensed under the MIT License, and the license's warranty and liability disclaimers apply to the project as a whole.

<!-- notices:start -->
### Independent development

Kreaton Commander is an independent, personal project developed by Per Hejndorf. It is not affiliated with, endorsed by or sponsored by Microsoft or any other rights holder. Product names and logos are trademarks of their respective owners and are used only to identify the services and tools the project works with.

### Third-party notices and asset provenance

[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) lists every third-party library, font and online service the project uses, with version, licence, source and whether it was modified. It also records where the icons, images, audio and video came from and how they are licensed.
<!-- notices:end -->
