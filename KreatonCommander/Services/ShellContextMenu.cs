using System.Runtime.InteropServices;
using System.Windows.Input;

namespace KreatonCommander.Services;

/// <summary>
/// Shows the real Explorer right-click menu for files/folders (all in one folder), or the
/// folder background menu (New, Paste, ...). Owner-drawn submenus ("Send to", "Open with")
/// need the host window to forward menu messages via <see cref="HandleWindowMessage"/>.
/// </summary>
public static class ShellContextMenu
{
    private static IContextMenu2? _active2;
    private static IContextMenu3? _active3;

    /// <summary>Returns the canonical verb that was invoked when the caller should handle it itself ("rename"), else null.</summary>
    public static string? ShowForItems(IntPtr hwnd, IReadOnlyList<string> paths, int screenX, int screenY)
    {
        if (paths.Count == 0) return null;
        var absolute = new List<IntPtr>();
        try
        {
            foreach (var p in paths)
            {
                if (SHParseDisplayName(p, IntPtr.Zero, out var pidl, 0, out _) != 0 || pidl == IntPtr.Zero) return null;
                absolute.Add(pidl);
            }

            var iidFolder = typeof(IShellFolder).GUID;
            if (SHBindToParent(absolute[0], ref iidFolder, out var parentObj, out _) != 0) return null;
            var parent = (IShellFolder)Marshal.GetObjectForIUnknown(parentObj);
            Marshal.Release(parentObj);

            var children = new IntPtr[absolute.Count];
            for (int i = 0; i < absolute.Count; i++)
            {
                if (SHBindToParent(absolute[i], ref iidFolder, out var tmp, out children[i]) != 0) return null;
                Marshal.Release(tmp);
            }

            var iidMenu = typeof(IContextMenu).GUID;
            if (parent.GetUIObjectOf(hwnd, (uint)children.Length, children, ref iidMenu, IntPtr.Zero, out var menuPtr) != 0)
                return null;
            var directory = Path.GetDirectoryName(paths[0]);
            return Run(hwnd, menuPtr, screenX, screenY, directory, handleRename: true);
        }
        finally
        {
            foreach (var pidl in absolute) Marshal.FreeCoTaskMem(pidl);
        }
    }

    /// <summary>Menu for the folder itself (right-click on empty space): New, Paste, Properties ...</summary>
    public static void ShowForFolderBackground(IntPtr hwnd, string folder, int screenX, int screenY)
    {
        if (SHParseDisplayName(folder, IntPtr.Zero, out var pidl, 0, out _) != 0 || pidl == IntPtr.Zero) return;
        try
        {
            var iidFolder = typeof(IShellFolder).GUID;
            if (SHBindToObject(IntPtr.Zero, pidl, IntPtr.Zero, ref iidFolder, out var folderPtr) != 0) return;
            var shellFolder = (IShellFolder)Marshal.GetObjectForIUnknown(folderPtr);
            Marshal.Release(folderPtr);
            var iidMenu = typeof(IContextMenu).GUID;
            if (shellFolder.CreateViewObject(hwnd, ref iidMenu, out var menuPtr) != 0) return;
            Run(hwnd, menuPtr, screenX, screenY, folder, handleRename: false);
        }
        finally { Marshal.FreeCoTaskMem(pidl); }
    }

    private static string? Run(IntPtr hwnd, IntPtr menuPtr, int x, int y, string? directory, bool handleRename)
    {
        var menu = (IContextMenu)Marshal.GetObjectForIUnknown(menuPtr);
        Marshal.Release(menuPtr);
        IntPtr hmenu = CreatePopupMenu();
        try
        {
            uint flags = CMF_NORMAL | CMF_EXPLORE | CMF_CANRENAME;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) flags |= CMF_EXTENDEDVERBS;
            menu.QueryContextMenu(hmenu, 0, CmdFirst, CmdLast, flags);

            _active2 = menu as IContextMenu2;
            _active3 = menu as IContextMenu3;
            uint cmd = TrackPopupMenuEx(hmenu, TPM_RETURNCMD | TPM_RIGHTBUTTON, x, y, hwnd, IntPtr.Zero);
            _active2 = null;
            _active3 = null;
            if (cmd == 0) return null;

            var verb = GetVerb(menu, cmd - CmdFirst);
            if (handleRename && string.Equals(verb, "rename", StringComparison.OrdinalIgnoreCase))
                return "rename";

            var dirPtr = directory != null ? Marshal.StringToHGlobalUni(directory) : IntPtr.Zero;
            try
            {
                var info = new CMINVOKECOMMANDINFOEX
                {
                    cbSize = Marshal.SizeOf<CMINVOKECOMMANDINFOEX>(),
                    fMask = CMIC_MASK_UNICODE | CMIC_MASK_PTINVOKE |
                            (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? CMIC_MASK_CONTROL_DOWN : 0) |
                            (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? CMIC_MASK_SHIFT_DOWN : 0),
                    hwnd = hwnd,
                    lpVerb = (IntPtr)(cmd - CmdFirst),
                    lpVerbW = (IntPtr)(cmd - CmdFirst),
                    lpDirectoryW = dirPtr,
                    nShow = SW_SHOWNORMAL,
                    ptInvoke = new POINT { X = x, Y = y }
                };
                menu.InvokeCommand(ref info);
            }
            finally
            {
                if (dirPtr != IntPtr.Zero) Marshal.FreeHGlobal(dirPtr);
            }
            return verb;
        }
        finally
        {
            // The menu object is not released explicitly: some handlers (e.g. "Send to > Compressed folder")
            // keep working asynchronously after InvokeCommand returns. The GC releases it later.
            DestroyMenu(hmenu);
        }
    }

    private static string? GetVerb(IContextMenu menu, uint offset)
    {
        var buffer = Marshal.AllocHGlobal(512);
        try
        {
            if (menu.GetCommandString((UIntPtr)offset, GCS_VERBW, IntPtr.Zero, buffer, 256) != 0) return null;
            return Marshal.PtrToStringUni(buffer);
        }
        catch { return null; }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    /// <summary>Forward from the owner window's WndProc while a menu is open (submenus, owner-drawn items).</summary>
    public static bool HandleWindowMessage(int msg, IntPtr wParam, IntPtr lParam, out IntPtr result)
    {
        result = IntPtr.Zero;
        if (_active2 == null && _active3 == null) return false;
        if (msg is not (WM_INITMENUPOPUP or WM_DRAWITEM or WM_MEASUREITEM or WM_MENUCHAR)) return false;
        try
        {
            if (_active3 != null)
                return _active3.HandleMenuMsg2((uint)msg, wParam, lParam, out result) == 0;
            return _active2!.HandleMenuMsg((uint)msg, wParam, lParam) == 0;
        }
        catch { return false; }
    }

    // ------------------------------------------------------------------ interop

    private const uint CmdFirst = 1, CmdLast = 0x7FFF;
    private const uint CMF_NORMAL = 0, CMF_EXPLORE = 0x4, CMF_CANRENAME = 0x10, CMF_EXTENDEDVERBS = 0x100;
    private const uint TPM_RETURNCMD = 0x100, TPM_RIGHTBUTTON = 0x2;
    private const uint GCS_VERBW = 4;
    private const uint CMIC_MASK_UNICODE = 0x4000, CMIC_MASK_PTINVOKE = 0x20000000;
    private const uint CMIC_MASK_SHIFT_DOWN = 0x10000000, CMIC_MASK_CONTROL_DOWN = 0x40000000;
    private const int SW_SHOWNORMAL = 1;
    private const int WM_INITMENUPOPUP = 0x117, WM_DRAWITEM = 0x2B, WM_MEASUREITEM = 0x2C, WM_MENUCHAR = 0x120;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CMINVOKECOMMANDINFOEX
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        public IntPtr lpVerb;
        public IntPtr lpParameters;
        public IntPtr lpDirectory;
        public int nShow;
        public uint dwHotKey;
        public IntPtr hIcon;
        public IntPtr lpTitle;
        public IntPtr lpVerbW;
        public IntPtr lpParametersW;
        public IntPtr lpDirectoryW;
        public IntPtr lpTitleW;
        public POINT ptInvoke;
    }

    [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellFolder
    {
        [PreserveSig] int ParseDisplayName(IntPtr hwnd, IntPtr pbc, [MarshalAs(UnmanagedType.LPWStr)] string name, ref uint eaten, out IntPtr pidl, ref uint attributes);
        [PreserveSig] int EnumObjects(IntPtr hwnd, int flags, out IntPtr enumIdList);
        [PreserveSig] int BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int BindToStorage(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);
        [PreserveSig] int CreateViewObject(IntPtr hwndOwner, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int GetAttributesOf(uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, ref uint rgfInOut);
        [PreserveSig] int GetUIObjectOf(IntPtr hwndOwner, uint cidl, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] IntPtr[] apidl, ref Guid riid, IntPtr reserved, out IntPtr ppv);
        [PreserveSig] int GetDisplayNameOf(IntPtr pidl, uint flags, IntPtr name);
        [PreserveSig] int SetNameOf(IntPtr hwnd, IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string name, uint flags, out IntPtr pidlOut);
    }

    [ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX info);
        [PreserveSig] int GetCommandString(UIntPtr idCmd, uint type, IntPtr reserved, IntPtr name, uint cchMax);
    }

    [ComImport, Guid("000214F4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu2
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX info);
        [PreserveSig] int GetCommandString(UIntPtr idCmd, uint type, IntPtr reserved, IntPtr name, uint cchMax);
        [PreserveSig] int HandleMenuMsg(uint msg, IntPtr wParam, IntPtr lParam);
    }

    [ComImport, Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu3
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX info);
        [PreserveSig] int GetCommandString(UIntPtr idCmd, uint type, IntPtr reserved, IntPtr name, uint cchMax);
        [PreserveSig] int HandleMenuMsg(uint msg, IntPtr wParam, IntPtr lParam);
        [PreserveSig] int HandleMenuMsg2(uint msg, IntPtr wParam, IntPtr lParam, out IntPtr result);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string name, IntPtr bindingContext, out IntPtr pidl, uint sfgaoIn, out uint sfgaoOut);

    [DllImport("shell32.dll")]
    private static extern int SHBindToParent(IntPtr pidl, ref Guid riid, out IntPtr ppv, out IntPtr pidlLast);

    [DllImport("shell32.dll")]
    private static extern int SHBindToObject(IntPtr psf, IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr hmenu);

    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenuEx(IntPtr hmenu, uint flags, int x, int y, IntPtr hwnd, IntPtr tpm);
}
