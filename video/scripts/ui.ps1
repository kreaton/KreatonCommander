# UI Automation steps on the dev build's windows, by element name (x:Name = AutomationId).
#   ui.ps1 expand:AdvancedExpander "set:AgeBox=60" "select:AgeDirection=Newer than" invoke:StartButton toggle:SizeCheck
param([Parameter(ValueFromRemainingArguments = $true)][string[]]$Steps)
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$proc = Get-Process KreatonCommander | Where-Object { $_.Path -like '*bin\Debug*' } | Select-Object -First 1
$root = [System.Windows.Automation.AutomationElement]::RootElement
$pidCond = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::ProcessIdProperty), $proc.Id
function Find-El([string]$id) {
  $c = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::AutomationIdProperty), $id
  foreach ($w in $root.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond)) {
    $e = $w.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $c)
    if ($e) { return $e }
  }
  throw "Not found: $id"
}
foreach ($s in $Steps) {
  $verb, $rest = $s -split ':', 2
  $name, $value = $rest -split '=', 2
  $e = Find-El $name
  switch ($verb) {
    'expand'   { $e.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand() }
    'collapse' { $e.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() }
    'set'      { $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($value) }
    'invoke'   { $e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
    'toggle'   { $e.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle() }
    'focus'    { $e.SetFocus() }
    'clickright' {   # a mouse click near the element's right end (e.g. a dropdown arrow), then the mouse moves away
      Add-Type -AssemblyName System.Windows.Forms
      Add-Type -Name M -Namespace U -MemberDefinition '[DllImport("user32.dll")] public static extern void mouse_event(int f, int x, int y, int d, int e);'
      $r = $e.Current.BoundingRectangle
      [System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point ([int]($r.Right - 8)), ([int]($r.Top + $r.Height / 2))
      [U.M]::mouse_event(2, 0, 0, 0, 0); [U.M]::mouse_event(4, 0, 0, 0, 0); Start-Sleep -Milliseconds 300
      [System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point 2, 300
    }
    'select'   {
      $e.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Start-Sleep -Milliseconds 200
      $nc = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::NameProperty), $value
      $item = $e.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $nc)
      if (-not $item) { throw "No item $value in $name" }
      $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
      $e.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
    }
  }
  Start-Sleep -Milliseconds 150
}
"ok"
