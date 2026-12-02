using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace KreatonCommander.Services;

/// <summary>A key combination such as Ctrl+Alt+K, stored in the settings as that text.</summary>
public readonly record struct HotkeyCombo(bool Ctrl, bool Alt, bool Shift, bool Win, char Key)
{
    public static readonly HotkeyCombo Default = new(true, true, false, false, 'K');

    /// <summary>The keys offered: A to Z and 0 to 9.</summary>
    public static IEnumerable<char> Keys => Enumerable.Range('A', 26).Concat(Enumerable.Range('0', 10)).Select(c => (char)c);

    /// <summary>Ctrl, Alt or Windows is needed: a letter with only Shift, or alone, is just typing.</summary>
    public bool HasModifier => Ctrl || Alt || Win;

    public override string ToString()
    {
        var parts = new List<string>();
        if (Ctrl) parts.Add("Ctrl");
        if (Alt) parts.Add("Alt");
        if (Shift) parts.Add("Shift");
        if (Win) parts.Add("Win");
        parts.Add(Key.ToString());
        return string.Join("+", parts);
    }

    public static HotkeyCombo? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length < 2 || parts[^1].Length != 1 || !Keys.Contains(char.ToUpperInvariant(parts[^1][0]))) return null;
        bool Has(string m) => parts[..^1].Contains(m, StringComparer.OrdinalIgnoreCase);
        var combo = new HotkeyCombo(Has("Ctrl"), Has("Alt"), Has("Shift"), Has("Win"), char.ToUpperInvariant(parts[^1][0]));
        return combo.HasModifier ? combo : null;
    }

    /// <summary>The modifiers for RegisterHotKey.</summary>
    internal uint Modifiers => (Alt ? 1u : 0) | (Ctrl ? 2u : 0) | (Shift ? 4u : 0) | (Win ? 8u : 0);

    /// <summary>The modifiers for a shortcut's Shortcut key (HOTKEYF_*); it has no Windows key.</summary>
    internal ushort ShortcutValue => (ushort)(Key | (((Shift ? 1 : 0) | (Ctrl ? 2 : 0) | (Alt ? 4 : 0)) << 8));
}

/// <summary>How the chosen key is in effect.</summary>
public enum HotkeyMode
{
    Off,
    /// <summary>The Shortcut key of the Start-menu (or desktop) shortcut: starts the app, or brings it forward.</summary>
    Shortcut,
    /// <summary>Registered by the running app: brings it forward, but can't start it.</summary>
    RunningOnly,
    /// <summary>Another program or Windows has the key.</summary>
    Taken,
}

/// <summary>
/// A key that starts Kreaton Commander or brings it forward. Without the Windows key it goes on the app's own
/// Start-menu shortcut, which Windows watches even when the app isn't running; the shortcut starts the app with
/// --activate, and if a copy is already running, the new process only tells that one to come forward (see Program).
/// Shortcut keys can't hold the Windows key, so a key with it is registered by the running app instead.
/// </summary>
public static class GlobalHotkey
{
    /// <summary>The argument the shortcut passes, and the event a running copy waits on.</summary>
    public const string ActivateArgument = "--activate";
    private const string EventName = @"Local\KreatonCommander.Activate";

    private const int HotkeyId = 0x4B43; // "KC"
    private const int TestId = 0x4B44;
    private const uint MOD_NOREPEAT = 0x4000;
    private const int ERROR_HOTKEY_ALREADY_REGISTERED = 1409;
    public const int WM_HOTKEY = 0x0312;

    private static IntPtr _window;
    private static bool _registered;

    /// <summary>The key in effect now, and how; null when none.</summary>
    public static HotkeyCombo? Active { get; private set; }
    public static HotkeyMode Mode { get; private set; }

    /// <summary>
    /// Puts the key from the settings in effect: on the shortcut, or registered for <paramref name="window"/>.
    /// Called at start, so a shortcut that an update re-made gets its key back, and after Settings.
    /// </summary>
    public static HotkeyMode Apply(IntPtr window, string? setting)
    {
        _window = window;
        Unregister();
        Active = null;
        var combo = HotkeyCombo.Parse(setting);
        var shortcut = FindShortcut();

        if (combo is not { } c)
        {
            SendMessage(window, WM_SETHOTKEY, 0, IntPtr.Zero);
            if (shortcut != null) TryUpdateShortcut(shortcut, null);
            return Mode = HotkeyMode.Off;
        }
        if (!c.Win && shortcut != null && TryUpdateShortcut(shortcut, c))
        {
            // The window's own activation key: Windows brings a running copy forward with it straight away,
            // without starting a new process through the shortcut.
            SendMessage(window, WM_SETHOTKEY, c.ShortcutValue, IntPtr.Zero);
            Active = c;
            return Mode = HotkeyMode.Shortcut;
        }
        if (shortcut != null) TryUpdateShortcut(shortcut, null);
        SendMessage(window, WM_SETHOTKEY, 0, IntPtr.Zero);
        _registered = RegisterHotKey(window, HotkeyId, c.Modifiers | MOD_NOREPEAT, c.Key);
        if (!_registered) return Mode = HotkeyMode.Taken;
        Active = c;
        return Mode = HotkeyMode.RunningOnly;
    }

    public static void Unregister()
    {
        if (_registered) UnregisterHotKey(_window, HotkeyId);
        _registered = false;
    }

    /// <summary>True for this app's WM_HOTKEY.</summary>
    public static bool IsOurs(int msg, IntPtr wParam) => msg == WM_HOTKEY && wParam == HotkeyId;

    /// <summary>Whether another program or Windows already has the key. Our own key counts as free.</summary>
    public static bool IsTaken(HotkeyCombo combo)
    {
        if (Active == combo) return false;
        if (RegisterHotKey(IntPtr.Zero, TestId, combo.Modifiers | MOD_NOREPEAT, combo.Key))
        {
            UnregisterHotKey(IntPtr.Zero, TestId);
            return false;
        }
        return Marshal.GetLastWin32Error() == ERROR_HOTKEY_ALREADY_REGISTERED;
    }

    /// <summary>Whether this copy of the app has a shortcut the key can go on, so the key can also start it.</summary>
    public static bool CanStart => FindShortcut() != null;

    // ------------------------------------------------------------------ one copy brings another forward

    /// <summary>
    /// In a copy started with --activate: tells a running copy to come forward. False when none is running,
    /// so this copy starts as usual.
    /// </summary>
    public static bool ActivateRunningCopy()
    {
        if (!EventWaitHandle.TryOpenExisting(EventName, out var ev)) return false;
        using (ev)
        {
            AllowSetForegroundWindow(ASFW_ANY); // this process was started by the key, so it may pass the focus on
            ev.Set();
        }
        return true;
    }

    private static EventWaitHandle? _event;

    /// <summary>In the running copy: calls <paramref name="activate"/> (on a pool thread) when another copy asks.</summary>
    public static void ListenForActivation(Action activate)
    {
        _event = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
        ThreadPool.RegisterWaitForSingleObject(_event, (_, _) => activate(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    /// <summary>Restores the window if it's minimized and puts it in front.</summary>
    public static void BringToFront(IntPtr window)
    {
        if (IsIconic(window)) ShowWindow(window, SW_RESTORE);
        SetForegroundWindow(window);
    }

    // ------------------------------------------------------------------ the shortcut

    /// <summary>The Start-menu shortcut to this exe, or else the desktop one; null when there is none (a dev build).</summary>
    private static string? FindShortcut()
    {
        var exe = Environment.ProcessPath;
        if (exe == null) return null;
        string[] folders =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        ];
        foreach (var folder in folders)
        {
            if (!Directory.Exists(folder)) continue;
            IEnumerable<string> links;
            try { links = Directory.EnumerateFiles(folder, "*.lnk", SearchOption.AllDirectories).ToList(); }
            catch { continue; }
            foreach (var link in links)
            {
                try
                {
                    if (string.Equals(ReadTarget(link), exe, StringComparison.OrdinalIgnoreCase)) return link;
                }
                catch { /* not a readable shortcut */ }
            }
        }
        return null;
    }

    private static string ReadTarget(string link)
    {
        var shell = (IShellLinkW)new ShellLink();
        try
        {
            ((IPersistFile)shell).Load(link, 0);
            var path = new StringBuilder(1024);
            shell.GetPath(path, path.Capacity, IntPtr.Zero, 0);
            return path.ToString();
        }
        finally { Marshal.ReleaseComObject(shell); }
    }

    /// <summary>
    /// Gives the shortcut the key and --activate, or with null takes off a key that this app put there. Only writes
    /// when something changes, because Windows reads the shortcut again each time. False if it can't be written.
    /// </summary>
    private static bool TryUpdateShortcut(string link, HotkeyCombo? combo)
    {
        var shell = (IShellLinkW)new ShellLink();
        try
        {
            ((IPersistFile)shell).Load(link, 2 /* STGM_READWRITE */);
            var args = new StringBuilder(1024);
            shell.GetArguments(args, args.Capacity);
            shell.GetHotkey(out var current);
            var others = args.ToString().Replace(ActivateArgument, "").Trim();
            bool ours = args.ToString().Contains(ActivateArgument);

            ushort wantKey;
            string wantArgs;
            if (combo is { } c)
            {
                wantKey = c.ShortcutValue;
                wantArgs = (ActivateArgument + " " + others).Trim();
            }
            else
            {
                if (!ours) return true; // a key the user set on the shortcut by hand stays
                wantKey = 0;
                wantArgs = others;
            }
            if (current == wantKey && args.ToString() == wantArgs) return true;
            shell.SetHotkey(wantKey);
            shell.SetArguments(wantArgs);
            ((IPersistFile)shell).Save(link, true);
            return true;
        }
        catch
        {
            return false;
        }
        finally { Marshal.ReleaseComObject(shell); }
    }

    // ------------------------------------------------------------------ Win32

    private const int SW_RESTORE = 9;
    private const int ASFW_ANY = -1;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    private const int WM_SETHOTKEY = 0x0032;

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, nint wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int cmd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int cch, IntPtr findData, uint flags);
        void GetIDList(out IntPtr pidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int cch);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out ushort hotkey);
        void SetHotkey(ushort hotkey);
        void GetShowCmd(out int showCmd);
        void SetShowCmd(int showCmd);
        void GetIconLocation([MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int cch, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(IntPtr hwnd, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}
