# Kreaton Commander

[![Release](https://img.shields.io/github/v/release/kreaton/KreatonCommander?include_prereleases)](https://github.com/kreaton/KreatonCommander/releases)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
![Status: alfa](https://img.shields.io/badge/status-alfa-orange)
![Windows](https://img.shields.io/badge/platform-Windows-lightgrey)
![.NET 10](https://img.shields.io/badge/.NET-10-lightgrey)
![WPF](https://img.shields.io/badge/UI-WPF-lightgrey)
[![GitHub stars](https://img.shields.io/github/stars/kreaton/KreatonCommander?style=flat&logo=github&color=yellow)](https://github.com/kreaton/KreatonCommander/stargazers)

⭐ If Kreaton Commander earns a place on your machine, [star it on GitHub](https://github.com/kreaton/KreatonCommander) — it's free, made by one developer, and stars are how other people find it.

<img src="KreatonCommander/Assets/KreatonCommander-256.png" alt="Kreaton Commander icon" width="128" />

**A two-panel file manager in the Norton and Total Commander tradition.**

Kreaton Commander shows two folders side by side, so copying and moving is one key away. It views files, searches names and file contents, opens zip files like folders, and uses the real Windows icons and right-click menu.

> [!WARNING]
> **This is an early pre-release (alfa).** It's a first rough cut: expect missing features and rough edges, and keep backups of files you care about. Copy, move and delete work on real files. Delete uses the Recycle Bin unless you hold Shift.

## Install

Open the **[releases page](https://github.com/kreaton/KreatonCommander/releases)**, pick the newest release, and download and run **KreatonCommander-win-Setup.exe**. If your PC doesn't have the .NET 10 Desktop Runtime yet, the installer adds it.

The installer isn't code-signed, so Windows may warn you about it. To continue, choose **More info → Run anyway**.

To get a newer version later, open **Help → Check for updates**. While the app is in alfa, it updates to newer pre-releases. To remove the app, use **Settings → Apps → Installed apps** in Windows.

## What it does

- **Two panels with tabs.** Ctrl+T opens a tab, Ctrl+W closes it, Ctrl+Tab switches. Tabs are remembered between runs.
- **Copy, move, delete, rename, new folder**, with progress and overwrite prompts. Copying into the same folder makes `name - copy 01.ext`.
- **Real Windows icons and the Windows right-click menu**, including *Send to*, *Open with* and *New*.
- **Drag and drop.** Between panels it copies; hold Shift to move. A folder dragged in from Explorer opens in the panel; hold Ctrl to copy or Shift to move into it instead. You can also drag files out to Explorer and other apps.
- **Zip files open like folders** (.zip, .jar, .nupkg, .vsix), read-only: view, copy out and drag out.
- **F3 viewer** for text (with encoding detection), rendered Markdown (.md files open rendered; press 1 for the plain text, 2 to go back), hex (any file size) and images.
- **Alt+F7 search** by name and/or text inside files, plain or regex.
- **Synchronize panels** (Ctrl+Shift+S) makes the other panel's folder a copy of the active one. It first asks whether to include all subfolders or only the files in the folder itself (then subfolders on both sides are left alone). It copies new files, updates files that are older in the other panel and deletes files that are only there. Nothing changes until you have seen the counts and the full list and chosen **Sync**, and deleted files go to the Recycle Bin unless you untick it. Files that are newer in the other panel are left alone.
- **Compare files** (Ctrl+Shift+C) compares the file selected in the left panel with the one in the right panel. *By line* shows the two side by side with changed, removed and added lines coloured, and F8 jumps to the next difference. *By content* compares the bytes and tells you whether the files are identical, or where they first differ.
- When both panels show the same folder, both path bars turn red-ish and say *(Same directory)*.
- Right-click the drive list for the drive's Windows properties.
- The **Network** menu connects (maps) and disconnects network drives and shares the active folder. Network drives are in the drive list with their share (`\\server\share`); a mapped drive that is not reachable shows as *disconnected*, and choosing it reconnects it.
- **Ctrl+D** lists the 16 folders you use most, with keys 1–9, 0 and A–F. Pin a folder to keep it in place, or drag it to a new position, which pins it there. Click the pin again to unpin it.
- **Command line** at the bottom runs in PowerShell by default; the note to its right shows which program runs it (click it to change). Its dropdown, or Up/Down, has the last 10 commands. The shell, its arguments and the F4 editor are set in **Commands → Settings**.
- **Start with Windows**: tick it in **Commands → Settings** to open Kreaton Commander when you sign in. Uninstalling removes it again.
- **USB drives** show up in the drive list as soon as they're plugged in.

## Shortcuts

| Action | Shortcut |
| --- | --- |
| Switch panel | Tab |
| Open / parent folder | Enter / Backspace |
| Open with Windows | Shift+Enter |
| View / edit | F3 / F4 |
| Copy / move to the other panel | F5 / F6 |
| Rename | F2 or Shift+F6 |
| New folder | F7 |
| Delete (Recycle Bin) / delete permanently | F8 or Del / Shift+Del |
| Mark / mark all / unmark all | Insert or Space / Ctrl+A / Ctrl+Shift+A |
| Mark or unmark by pattern / invert | Num + / Num − / Num * |
| New tab / close tab / next tab | Ctrl+T / Ctrl+W / Ctrl+Tab |
| Filter the panel by name (Esc clears) | Ctrl+F |
| Most used folders | Ctrl+D |
| Choose a folder for the active panel | Ctrl+O |
| Search | Alt+F7 |
| Drive list left / right | Alt+F1 / Alt+F2 |
| Swap panels / other panel to this folder | Ctrl+U / Ctrl+. |
| Synchronize the other panel with this one | Ctrl+Shift+S |
| Compare the left and right file | Ctrl+Shift+C |
| Show hidden files / refresh | Ctrl+H / Ctrl+R |
| Properties | Alt+Enter |

Press **F1** in the app for the full list. It opens in its own window that can stay beside the app, and **Open in browser** turns it into a page you can keep in a tab, print or save as PDF. Everything is also in the menus.

## Good to know

- Letters typed in a panel jump to the first matching file. **Ctrl+F** instead shows only the files and folders whose name contains what you type (`*` and `?` work too). Copy, delete and marking then work on the rows shown; Esc or opening another folder brings the rest back.
- Space on a folder calculates its size.
- Panels refresh by themselves when files change on disk.
- Your tabs, window position, settings and most used folders are kept in `%AppData%\KreatonCommander\settings.json`.
- The **ⓘ** button at the top right opens About, with **Check for updates** and the keyboard shortcuts. The version is also at the bottom right of the window; hover over it to see the build time and commit.

---

## For developers

The app is built with WPF on .NET 10. The Windows icons and right-click menu come from the Windows shell through COM interop. Installs and updates use [Velopack](https://velopack.io).

To run it from source, you need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0):

```powershell
dotnet run --project KreatonCommander
```

| Folder | What's there |
|---|---|
| `MainWindow` | Menu, two panels, command line, F-key bar, all commands (`Execute(string)`), device-change hook, update check |
| `Controls/FilePanel` | One panel: tabs, drive list, path box, file grid, marking, drag and drop, auto-refresh |
| `Models/FileItem` | A row (file, folder, `..` or zip entry) |
| `Services/FileOperations` | Copy, move, delete and extract engine (background thread, progress, overwrite prompts) |
| `Services/Archive` | Zip browsing as virtual folders (`C:\x\pack.zip\docs`) |
| `Services/ShellIcons`, `ShellContextMenu` | Windows shell icons and right-click menu (COM interop) |
| `Services/AppSettings` | `%AppData%\KreatonCommander\settings.json` |
| `Viewer/` | F3 viewer |
| `Search/` | Alt+F7 search |
| `Dialogs/` | Input, progress, overwrite, settings and About dialogs |
| `tools/make-icon.cs` | Draws the app icon: `dotnet run tools/make-icon.cs -- KreatonCommander/Assets` |

### Releases

Every push to `main` builds the app on GitHub Actions and publishes a new release (`.github/workflows/release.yml`). To push without releasing, add `[skip ci]` to the commit message. You can also start a release by hand from the repository's Actions tab, or run `KreatonCommander\BuildRelease.ps1` locally. Add `-LocalOnly` to build without uploading.

The repository must stay public, because **Check for updates** reads its releases without logging in.

### Versioning

Versions look like **0.0.1-alfa**, and the full build reads like `v0.0.1-alfa · 2026-11-29 19:30 · 30711c7` (version · build time · commit).

- **Major.Minor** is set by hand with `<MajorMinor>` in [`Directory.Build.props`](Directory.Build.props). Raise it for bigger changes.
- **The pre-release label** is set with `<PreReleaseLabel>` in the same file (now `alfa`). While it's set, releases are published as GitHub pre-releases and the app's update check follows pre-releases. Empty it for the first stable release.
- **The last number** is worked out by `BuildRelease.ps1`: one higher than the latest release with the same Major.Minor. The first release starts at 1 for 0.0 and at 0 otherwise. It's passed to the build as `-p:BuildNumber=…`, and local builds use 0.
- **The commit** is added by the .NET SDK from git. The build time is stamped in by `Directory.Build.props`, and `KreatonCommander/BuildInfo.cs` puts it all together.

## License & Authorship

This project is distributed under the terms of the [MIT License](LICENSE).

**AI authorship note:** Most of the source code in this repository was generated with AI coding agents (Claude Code), under my direction and review. Purely AI-generated material may not be eligible for copyright protection in some jurisdictions. To the extent any part of this project is protected by copyright, it is licensed under the MIT License, and the license's warranty and liability disclaimers apply to the project as a whole.

<!-- notices:start -->
### Independent development

Kreaton Commander is an independent, personal project developed by Per Hejndorf. It is not affiliated with, endorsed by or sponsored by Microsoft, Ghisler Software (Total Commander) or any other rights holder. Product names and logos are trademarks of their respective owners and are used only to identify the services and tools the project works with.

### Third-party notices and asset provenance

[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) lists every third-party library, font and online service the project uses, with version, licence, source and whether it was modified. It also records where the icons, images, audio and video came from and how they are licensed.
<!-- notices:end -->
