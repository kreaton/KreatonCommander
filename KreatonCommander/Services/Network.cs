using System.Runtime.InteropServices;
using System.Text;

namespace KreatonCommander.Services;

/// <summary>Windows' own dialogs for mapping, disconnecting and sharing, and the share behind a drive letter.</summary>
internal static class Network
{
    private const int RESOURCETYPE_DISK = 1;
    private const int NO_ERROR = 0;
    private const int ERROR_CONNECTION_UNAVAIL = 1201;
    private const uint SHOP_FILEPATH = 2;

    [DllImport("mpr.dll")]
    private static extern int WNetConnectionDialog(IntPtr hwnd, int type);

    [DllImport("mpr.dll")]
    private static extern int WNetDisconnectDialog(IntPtr hwnd, int type);

    [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
    private static extern int WNetGetConnection(string localName, StringBuilder remoteName, ref int length);

    [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
    private static extern int WNetRestoreSingleConnection(IntPtr hwnd, string device, bool useUI);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool SHObjectProperties(IntPtr hwnd, uint type, string name, string? page);

    /// <summary>Windows' "Map Network Drive" dialog. True when a drive was connected.</summary>
    public static bool Connect(IntPtr owner) => WNetConnectionDialog(owner, RESOURCETYPE_DISK) == NO_ERROR;

    /// <summary>Windows' "Disconnect Network Drives" dialog. True when a drive was disconnected.</summary>
    public static bool Disconnect(IntPtr owner) => WNetDisconnectDialog(owner, RESOURCETYPE_DISK) == NO_ERROR;

    /// <summary>A folder's properties, opened on the Sharing tab.</summary>
    public static void ShowSharing(IntPtr owner, string folder) => SHObjectProperties(owner, SHOP_FILEPATH, folder, "Sharing");

    /// <summary>
    /// Reconnects a remembered network drive that isn't connected now, asking for a password if needed.
    /// 0 on success, otherwise the Windows error code.
    /// </summary>
    public static int Reconnect(IntPtr owner, string driveRoot) =>
        WNetRestoreSingleConnection(owner, driveRoot.TrimEnd('\\'), true);

    /// <summary>
    /// Mapped drive letters Windows remembers but can't reach now (left out of the normal drive list),
    /// as (root, share).
    /// </summary>
    public static IEnumerable<(string Root, string Remote)> DisconnectedDrives(ISet<string> known)
    {
        for (char c = 'A'; c <= 'Z'; c++)
        {
            var root = c + @":\";
            if (known.Contains(root)) continue;
            var (remote, connected) = GetConnection(root);
            if (remote != null && !connected) yield return (root, remote);
        }
    }

    /// <summary>The share a drive letter is mapped to (\\server\share), and whether it is reachable now.</summary>
    public static (string? Remote, bool Connected) GetConnection(string driveRoot)
    {
        var local = driveRoot.TrimEnd('\\');   // "Z:"
        int length = 512;
        var sb = new StringBuilder(length);
        int result = WNetGetConnection(local, sb, ref length);
        return result switch
        {
            NO_ERROR => (sb.ToString(), true),
            ERROR_CONNECTION_UNAVAIL => (sb.ToString(), false),
            _ => (null, false),
        };
    }
}
