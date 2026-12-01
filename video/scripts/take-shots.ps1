# Retakes every screenshot of the video into ..\shots, by driving the dev build with the keyboard.
# Run with Windows PowerShell 5.1 after building the app, building the demo folders, mapping them to P:
# and backing up your own settings.json (see README.md). It takes about three minutes.
$v = $PSScriptRoot
function Shot { & powershell -NoProfile -ExecutionPolicy Bypass -File "$v\shot.ps1" @args }
function UI { & powershell -NoProfile -ExecutionPolicy Bypass -File "$v\ui.ps1" @args }
function Restart-App { & pwsh -NoProfile -File "$v\restart.ps1" @args }

Restart-App
Shot -Wait 300

# Most used folders only keep the pinned ones at start, so visit some folders to fill the list.
# In P:\Projects: 1 Archive, 2 Events, 3 Invoices, 4 Music, 5 Photos 2026, 6 Reports, 7 Website.
foreach ($n in 5, 7, 6, 5, 3, 7, 5, 1, 6, 2) {
  Shot -Keys "{HOME}{DOWN $n}{ENTER}" -Wait 700 -NoFocus
  Shot -Keys "{BACKSPACE}" -Wait 700 -NoFocus
}

# The whole window: the logo and the README marked, the cursor on notes
Shot -Keys "{HOME}" -Wait 500 -Out main.png -Mode main
Shot -Keys "{HOME}{DOWN 13}{INSERT}{DOWN 5}{INSERT}{UP 3}" -Wait 700 -Out overview.png -Mode main -NoFocus
Shot -Keys "{F5}" -Wait 900 -Out copy-dialog.png -NoFocus
Shot -Keys "{ENTER}" -Wait 1500 -Out copy-done.png -NoFocus
Shot -Keys "{DOWN 2}{F3}" -Wait 2500 -Out viewer-md.png -Mode top -NoFocus
Shot -Keys "{ESC}" -Wait 1000

Shot -Keys "^f" -Wait 600 -NoFocus
Shot -Type "min" -Wait 900 -Out filter.png -NoFocus
Shot -Keys "{ESC}" -Wait 800 -NoFocus
Shot -Keys "^d" -Wait 1000 -Out hotlist.png -NoFocus
Shot -Keys "{ESC}" -Wait 800 -NoFocus

# Zip files
Shot -Keys "^+a{END}{ENTER}" -Wait 1300 -Out zip-root.png -NoFocus
Shot -Keys "{DOWN}{ENTER}" -Wait 1200 -Out zip-inside.png -NoFocus
Shot -Keys "{BACKSPACE}" -Wait 900 -NoFocus
Shot -Keys "{BACKSPACE}" -Wait 1000 -NoFocus
Shot -Keys "{HOME}{DOWN 8}{INSERT}{DOWN 6}{INSERT}{INSERT}{UP}" -Wait 700 -NoFocus
Shot -Keys "%{F5}" -Wait 1200 -Out pack.png -NoFocus
Shot -Keys "{ESC}" -Wait 800

# Search
Shot -Keys "^+a" -Wait 800 -NoFocus
Shot -Keys "%{F7}" -Wait 1500 -NoFocus
UI "set:FolderBox=P:\" "set:PatternBox=*.*" "toggle:TextCheck" "set:FindTextBox=club" expand:AdvancedExpander
Start-Sleep 1
Shot -Wait 300 -Out search-setup.png -Mode top -NoFocus
UI "toggle:AgeCheck" "select:AgeDirection=Newer than" "set:AgeBox=30" invoke:StartButton
Start-Sleep 3
Shot -Wait 300 -Out search.png -Mode top -NoFocus

# Compare and synchronize: the website against its backup
Restart-App -Left 'P:\Backup\Website' -LeftTabs 'P:\Backup\Website'
Shot -Keys "{HOME}{DOWN 3}{TAB}{HOME}{DOWN 3}{TAB}" -Wait 800 -Out compare-setup.png
Shot -Keys "^+c" -Wait 2000 -Out compare.png -Mode top -NoFocus
Shot -Keys "{ESC}" -Wait 800 -NoFocus
Shot -Keys "{TAB}" -Wait 600
Shot -Keys "^+s" -Wait 1200 -Out sync-scope.png -NoFocus
UI invoke:AllButton
Start-Sleep 2
Shot -Wait 300 -Out sync.png -Mode top -NoFocus
Shot -Keys "{ESC}" -Wait 800 -NoFocus

# Windows, the command line, settings, F1, F12 and the buttons
Restart-App
Shot -Keys "%n" -Wait 900 -Out network-menu.png
Shot -Keys "{ESC}{ESC}" -Wait 600 -NoFocus
Shot -Keys "{HOME}{DOWN 12}+{F10}" -Wait 1800 -Out context.png -NoFocus
Shot -Keys "{ESC}" -Wait 600 -NoFocus
Shot -Keys "{F1}" -Wait 2000 -Out shortcuts.png -Mode top -NoFocus
Shot -Keys "{ESC}" -Wait 800 -NoFocus
Shot -Keys "%c{UP}{ENTER}" -Wait 1500 -Out settings.png -NoFocus
Shot -Keys "{ESC}" -Wait 800 -NoFocus
Shot -Keys "%h{UP}{ENTER}" -Wait 1500 -Out about.png -Mode top -NoFocus
Shot -Keys "{ESC}" -Wait 800 -NoFocus
UI focus:CmdBox
Shot -Type "dir *.docx" -Wait 600 -Out cmdline.png -Mode main -NoFocus
Shot -Keys "{ESC}" -Wait 500 -NoFocus
Shot -Keys "{HOME}{DOWN 15}{INSERT}{INSERT}^+{ENTER}^l" -Wait 700 -Out cmd-paths.png -NoFocus
Shot -Keys "{ESC}^+a" -Wait 500 -NoFocus
Shot -Keys "{F12}" -Wait 1200 -NoFocus
Shot -Type "sync" -Wait 900 -Out f12.png -NoFocus
Shot -Keys "%7" -Wait 900 -Out f12-assigned.png -Mode top -NoFocus
Shot -Keys "{ESC}" -Wait 900 -Out buttons.png -Mode main -NoFocus
Shot -Keys "{TAB}{TAB}^{TAB}" -Wait 1200 -Out photos.png -NoFocus
Shot -Keys "{HOME}{DOWN 4}{F3}" -Wait 2500 -Out viewer-image.png -Mode top -NoFocus
Shot -Keys "{ESC}" -Wait 800 -NoFocus

# A link dropped from a web browser: an Internet shortcut named after the page, with the cursor on it.
# (The drop itself can't be captured, so the file is written the way the app writes it.)
# The dash is made from its code, because Windows PowerShell reads this file as ANSI.
Restart-App
Shot -Keys "{TAB}{HOME}{DOWN 3}" -Wait 900 -Out link-before.png -Mode main -NoFocus
$link = "P:\Projects\Website\Club events $([char]0x2013) Our club.url"
[IO.File]::WriteAllText($link, "[InternetShortcut]`r`nURL=https://example.org/events`r`n")
Shot -Keys "^r" -Wait 900 -NoFocus
Shot -Keys "{HOME}{DOWN 3}" -Wait 700 -Out link-drop.png -Mode main -NoFocus
Remove-Item -LiteralPath $link
"done"
