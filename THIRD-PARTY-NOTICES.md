# Third-party notices

**Kreaton Commander** is © 2026 Per Hejndorf and is licensed under the [MIT License](LICENSE), except where stated below. This file lists the third-party components and assets it uses, each under its own licence. Licence texts and copyright notices are kept by the upstream projects at the *Source* links; where a licence requires its notice to travel with binaries, the upstream package already carries it.

_Last reviewed: 2026-11-30. Versions are the ones resolved in this repository at that date; Dependabot keeps them current, so check the project files for the exact version of a given release._

## Libraries included in the application

| Library | Version | Licence | Source | Modified |
|---|---|---|---|---|
| Markdig (renders Markdown in the F3 viewer) | 1.6.0 | BSD-2-Clause | [NuGet](https://www.nuget.org/packages/Markdig/1.6.0) · [source](https://github.com/xoofx/markdig) | No |
| Microsoft.Web.WebView2 (shows the rendered Markdown) | 1.0.4370.26 | BSD-3-Clause-style (Microsoft WebView2 SDK licence) | [NuGet](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.4370.26) · [source](https://aka.ms/webview) | No |
| Velopack | 1.3.39-g8d2844f | MIT | [NuGet](https://www.nuget.org/packages/Velopack/1.3.39-g8d2844f) · [source](https://github.com/velopack/velopack) | No |

The libraries have no further (transitive) dependencies.

## Used at run time, not included

| Component | Licence | Source |
|---|---|---|
| Microsoft Edge WebView2 Runtime (draws the Markdown view; part of Windows 11, not bundled) | Microsoft software licence terms | [developer.microsoft.com](https://developer.microsoft.com/microsoft-edge/webview2/) |
| Everything by voidtools (optional; Find Files gets names from it when it runs, through the window-message IPC of the Everything SDK's `everything_ipc.h`, written here from scratch; the Everything panel downloads the official installer from voidtools.com and runs it only when validly signed by voidtools) | Freeware, voidtools licence | [voidtools.com](https://www.voidtools.com) |

## Build, test and tooling (not distributed)

Used to build the app or draw its icon only; not part of the shipped application.

| Library | Version | Licence | Source | Modified |
|---|---|---|---|---|
| .NET Desktop Runtime (prerequisite, installed separately; not bundled) | 10.0 | MIT | [dotnet/runtime](https://github.com/dotnet/runtime) | No |

## Icons, images, audio and video

| Asset(s) | Origin | Licence |
|---|---|---|
| `KreatonCommander/Assets/KreatonCommander.ico`, `KreatonCommander-256.png`, `preview.png` | Drawn in code by `tools/make-icon.cs`, written for this project with AI assistance under the author's direction | MIT (as part of this project) |
| `images/screenshot.png` | Screenshot of the app taken for this README, showing a demo folder made for it; the file icons in it are drawn by Windows | MIT (as part of this project); Windows icons under Windows licence terms |
| File and folder icons, the right-click menu | Supplied by Windows at run time through the Windows shell; not included in this repository or the installer | Windows licence terms |
| `KreatonCommander/Assets/bmc-button.png` | Buy Me a Coffee's official yellow button from their brand assets, resized by the author to 256 × 72 px; links to the author's own Buy Me a Coffee page | Buy Me a Coffee brand asset, used as they provide it for creators' links; not covered by this project's MIT License |

Purely AI-generated material may not be protected by copyright in some jurisdictions; to the extent it is, the licence in the table applies.

## Trademarks

Microsoft, Windows, .NET, Microsoft Edge, WebView2 and other Microsoft product names are trademarks of the Microsoft group of companies. All other product names, logos and brands mentioned in this repository, including Norton Commander, are the property of their respective owners. They are used only to identify the services and tools this project works with, and their use does not imply endorsement. Buy Me a Coffee and its cup logo are trademarks of Buy Me a Coffee.
