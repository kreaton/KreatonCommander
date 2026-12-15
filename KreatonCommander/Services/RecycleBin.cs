using System.ComponentModel;
using System.Runtime.InteropServices;

namespace KreatonCommander.Services;

/// <summary>
/// Sends a file or folder to the Recycle Bin without any window from Windows: no confirmation, no progress
/// and no error dialog. Errors come back as exceptions, so the caller decides what to ask.
/// </summary>
public static class RecycleBin
{
    public static void Send(string path)
    {
        var op = new SHFILEOPSTRUCT
        {
            wFunc = FO_DELETE,
            pFrom = Path.GetFullPath(path) + "\0\0",
            fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_NOERRORUI | FOF_SILENT,
        };
        int result = SHFileOperation(ref op);
        if (result != 0)
            throw new IOException(Describe(result));
        if (op.fAnyOperationsAborted)
            throw new OperationCanceledException();
    }

    // SHFileOperation returns Win32 codes, an HRESULT, or a few old DE_ codes of its own. The DE_ codes
    // overlap Win32 ones with other meanings: 0x7C would read "The system call level is not correct."
    private static string Describe(int code)
    {
        uint u = unchecked((uint)code);
        if ((u & 0xFFFF0000) == 0x80070000) code = (int)(u & 0xFFFF);
        else switch (code)
        {
            case 0x78: return "Access to it was denied.";
            case 0x79: case 0x81: return "The path is too long.";
            case 0x7C: return "It is in use or can't be reached.";
            case 0x402: case 0x10000: return "Windows could not move it to the Recycle Bin.";
        }
        var msg = new Win32Exception(code).Message;
        return msg.StartsWith("Unknown error", StringComparison.OrdinalIgnoreCase)
            ? $"Could not move it to the Recycle Bin (error 0x{code:X})."
            : msg;
    }

    private const uint FO_DELETE = 3;
    private const ushort FOF_SILENT = 0x4, FOF_NOCONFIRMATION = 0x10, FOF_ALLOWUNDO = 0x40, FOF_NOERRORUI = 0x400;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT lpFileOp);
}
