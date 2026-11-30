# Drives the dev build of Kreaton Commander and captures its windows for the video.
#   shot.ps1 -Keys "{F5}" -Wait 800 -Out copy.png [-Mode all|top|main] [-NoFocus] [-Type "text"]
# Mode all: the main window with every visible window of the app painted over it (menus, dialogs).
# Mode top: only the app's top-most window (a dialog or a separate window such as Search).
# Mode main: only the main window.
param([string]$Keys = "", [string]$Type = "", [int]$Wait = 700, [string]$Out = "", [string]$Mode = "all",
      [switch]$NoFocus, [string]$Dir = "")
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices;
public static class KC {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  public delegate bool EnumProc(IntPtr h, IntPtr p);
  [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr p);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int s);
  [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
  [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool f);
  [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

  public static List<IntPtr> Windows(uint pid) {          // top-level, visible, front to back
    var list = new List<IntPtr>();
    EnumWindows((h, p) => { uint w; GetWindowThreadProcessId(h, out w);
      if (w == pid && IsWindowVisible(h)) { RECT r; GetWindowRect(h, out r); if (r.R - r.L > 20 && r.B - r.T > 10) list.Add(h); }
      return true; }, IntPtr.Zero);
    return list;
  }
  public static void Focus(IntPtr h) {
    uint dummy; var fg = GetForegroundWindow();
    uint a = GetWindowThreadProcessId(fg, out dummy), me = GetCurrentThreadId();
    AttachThreadInput(me, a, true); SetForegroundWindow(h); BringWindowToTop(h); AttachThreadInput(me, a, false);
  }
  static Rectangle Bounds(IntPtr h) {
    RECT f; if (DwmGetWindowAttribute(h, 9, out f, Marshal.SizeOf(typeof(RECT))) != 0) GetWindowRect(h, out f);
    return Rectangle.FromLTRB(f.L, f.T, f.R, f.B);
  }
  static Bitmap Grab(IntPtr h, out Rectangle vis) {
    RECT w; GetWindowRect(h, out w); vis = Bounds(h);
    var full = new Bitmap(Math.Max(1, w.R - w.L), Math.Max(1, w.B - w.T));
    using (var g = Graphics.FromImage(full)) { var dc = g.GetHdc(); PrintWindow(h, dc, 2); g.ReleaseHdc(dc); }
    var crop = new Rectangle(vis.X - w.L, vis.Y - w.T, vis.Width, vis.Height);
    crop.Intersect(new Rectangle(0, 0, full.Width, full.Height));
    var bmp = full.Clone(crop, PixelFormat.Format32bppArgb); full.Dispose();
    vis = new Rectangle(w.L + crop.X, w.T + crop.Y, crop.Width, crop.Height);
    return bmp;
  }
  // Paints the windows back to front onto one picture that covers them all.
  public static void Save(List<IntPtr> wins, string path) {
    var parts = new List<Tuple<Bitmap, Rectangle>>();
    Rectangle all = Rectangle.Empty;
    for (int i = wins.Count - 1; i >= 0; i--) {
      Rectangle r; var b = Grab(wins[i], out r); parts.Add(Tuple.Create(b, r));
      all = all.IsEmpty ? r : Rectangle.Union(all, r);
    }
    using (var canvas = new Bitmap(all.Width, all.Height)) {
      using (var g = Graphics.FromImage(canvas)) {
        g.Clear(Color.White);
        foreach (var p in parts) g.DrawImage(p.Item1, p.Item2.X - all.X, p.Item2.Y - all.Y, p.Item2.Width, p.Item2.Height);
      }
      canvas.Save(path, ImageFormat.Png);
    }
    foreach (var p in parts) p.Item1.Dispose();
  }
}
'@
[KC]::SetProcessDPIAware() | Out-Null
$proc = Get-Process KreatonCommander -ErrorAction Stop | Where-Object { $_.Path -like '*bin\Debug*' } | Select-Object -First 1
$main = $proc.MainWindowHandle
[System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point 2, 300   # no tooltips or hover marks
if (-not $NoFocus) { [KC]::Focus($main); Start-Sleep -Milliseconds 250 }
if ($Keys) { [System.Windows.Forms.SendKeys]::SendWait($Keys) }
if ($Type) { foreach ($ch in $Type.ToCharArray()) { $k = "$ch"; if ('+^%~(){}[]'.Contains($k)) { $k = "{$k}" }; [System.Windows.Forms.SendKeys]::SendWait($k); Start-Sleep -Milliseconds 30 } }
Start-Sleep -Milliseconds $Wait
if ($Out) {
  if (-not $Dir) { $Dir = Join-Path $PSScriptRoot "..\shots" }
  New-Item -ItemType Directory -Force $Dir | Out-Null
  $wins = [KC]::Windows([uint32]$proc.Id)
  switch ($Mode) {
    "top"  { $sel = New-Object 'System.Collections.Generic.List[IntPtr]'; $sel.Add($wins[0]); $wins = $sel }
    "main" { $sel = New-Object 'System.Collections.Generic.List[IntPtr]'; $sel.Add($main); $wins = $sel }
    default { }
  }
  [KC]::Save($wins, (Join-Path $Dir $Out))
  "saved $Out ($($wins.Count) window(s))"
}
