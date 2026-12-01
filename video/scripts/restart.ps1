# Closes the dev build of Kreaton Commander, puts the demo layout into its settings and starts it again.
# Run with PowerShell 7 (pwsh; Windows PowerShell writes dates the app cannot read) after `subst P: <demo root>` (see README.md). Back up your own settings.json first.
param([string]$Left = 'P:\Projects', [string]$Right = 'P:\Projects\Website', [string[]]$LeftTabs = @('P:\Projects', 'P:\Projects\Photos 2026'),
      [int]$Width = 1454, [int]$Height = 967, [double]$FontSize = 11, [double]$Spacing = 1.1)
$repo = Resolve-Path "$PSScriptRoot\..\.."
$exe = "$repo\KreatonCommander\bin\Debug\net10.0-windows\KreatonCommander.exe"
Get-Process KreatonCommander -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | ForEach-Object {
  $_.CloseMainWindow() | Out-Null; $_.WaitForExit(5000) | Out-Null; if (-not $_.HasExited) { $_.Kill() }
}
$file = "$env:APPDATA\KreatonCommander\settings.json"
$s = Get-Content $file -Raw | ConvertFrom-Json
$s.LeftTabs = $LeftTabs; $s.LeftActiveTab = [Math]::Max(0, [array]::IndexOf($LeftTabs, $Left)); $s.LeftPath = $Left
$s.RightTabs = @($Right); $s.RightActiveTab = 0; $s.RightPath = $Right
$now = [datetime]'2026-11-30T09:00:00'
$s.FolderVisits = @(
  @{Path = 'P:\Projects'; Count = 41; LastVisit = $now }, @{Path = 'P:\Projects\Photos 2026'; Count = 25; LastVisit = $now },
  @{Path = 'P:\Projects\Website'; Count = 19; LastVisit = $now }, @{Path = 'P:\Projects\Reports'; Count = 12; LastVisit = $now },
  @{Path = 'P:\Projects\Invoices'; Count = 9; LastVisit = $now }, @{Path = 'P:\Backup'; Count = 6; LastVisit = $now },
  @{Path = 'P:\Projects\Events'; Count = 5; LastVisit = $now }, @{Path = 'P:\Projects\Music'; Count = 4; LastVisit = $now })
$s.PinnedFolders = @(@{Path = 'P:\Projects'; Slot = 0 })
$s.CommandHistory = @('git status', 'ipconfig', 'dir *.jpg', 'notepad notes.txt', 'ping example.com')
$s.Maximized = $false; $s.Width = $Width; $s.Height = $Height; $s.Left = 80; $s.Top = 40; $s.ShowHidden = $false
$s.ListFontSize = $FontSize; $s.ListLineSpacing = $Spacing
$s | Add-Member -NotePropertyName Buttons -NotePropertyValue $null -Force
$s | ConvertTo-Json -Depth 5 | Set-Content $file -Encoding utf8
Start-Process $exe
Start-Sleep -Seconds 4
"started"
