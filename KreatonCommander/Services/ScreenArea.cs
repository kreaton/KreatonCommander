using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace KreatonCommander.Services;

/// <summary>
/// The work area (the screen minus the taskbar) of the monitor a window is on, in WPF units.
/// SystemParameters.WorkArea only ever gives the primary monitor's.
/// </summary>
public static class ScreenArea
{
    public static Rect WorkAreaOf(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        var monitor = hwnd == IntPtr.Zero ? IntPtr.Zero : MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
            return SystemParameters.WorkArea;

        var r = info.rcWork;
        var topLeft = new Point(r.Left, r.Top);
        var bottomRight = new Point(r.Right, r.Bottom);
        if (PresentationSource.FromVisual(window)?.CompositionTarget is { } target)
        {
            topLeft = target.TransformFromDevice.Transform(topLeft);
            bottomRight = target.TransformFromDevice.Transform(bottomRight);
        }
        return new Rect(topLeft, bottomRight);
    }

    private const uint MONITOR_DEFAULTTONEAREST = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
}
