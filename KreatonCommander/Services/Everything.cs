using System.Diagnostics;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Interop;
using Microsoft.Win32;

namespace KreatonCommander.Services;

/// <summary>
/// Voidtools Everything, used when it is running to find files by name in milliseconds instead of walking the folders.
/// Everything reads the NTFS file tables and follows their change journals, so its answers are live; it knows names,
/// sizes and modified dates, nothing about contents. It is optional: everything that uses it falls back to walking.
///
/// The talking is Everything's window-message IPC, the protocol its SDK DLL wraps (everything_ipc.h), so no DLL ships:
/// find its hidden window, ask simple questions with WM_USER, and send a search as WM_COPYDATA (EVERYTHING_IPC_QUERY2).
/// The answer (EVERYTHING_IPC_LIST2) comes back as a WM_COPYDATA to a message-only window of ours, so searches must be
/// started on the UI thread, whose message loop delivers it.
/// </summary>
public static class Everything
{
    // 1.4 uses the plain class name; 1.5 adds its instance name, "(1.5a)" for the alpha/beta.
    private static readonly string[] WindowClasses = ["EVERYTHING_TASKBAR_NOTIFICATION", "EVERYTHING_TASKBAR_NOTIFICATION_(1.5a)"];
    private const int WM_USER = 0x0400, WM_COPYDATA = 0x004A;
    private const int COPYDATA_QUERY2W = 18;
    private const int GET_MAJOR_VERSION = 0, GET_MINOR_VERSION = 1, GET_REVISION = 2, GET_BUILD_NUMBER = 3;
    private const int IS_DB_LOADED = 401;

    [Flags]
    private enum Request : uint { Name = 0x1, Path = 0x2, FullPathAndFileName = 0x4, Extension = 0x8, Size = 0x10, DateCreated = 0x20, DateModified = 0x40 }

    private const uint SortNameAscending = 1;
    public const string DownloadPage = "https://www.voidtools.com/downloads/";

    private static IntPtr FindWindowHandle()
    {
        foreach (var c in WindowClasses)
            if (FindWindow(c, null) is var h && h != IntPtr.Zero) return h;
        return IntPtr.Zero;
    }

    /// <summary>Running and done loading its database: searches will be answered. Cheap enough for a timer.</summary>
    public static bool IsAvailable
    {
        get
        {
            var h = FindWindowHandle();
            return h != IntPtr.Zero && SendMessage(h, WM_USER, IS_DB_LOADED, IntPtr.Zero) != IntPtr.Zero;
        }
    }

    public static EverythingStatus GetStatus()
    {
        var exe = InstalledExe();
        var h = FindWindowHandle();
        if (h == IntPtr.Zero)
            return exe is null
                ? new EverythingStatus(EverythingState.NotInstalled, null, null)
                : new EverythingStatus(EverythingState.Installed, FileVersion(exe), exe);
        int Ask(int cmd, int argument = 0) => (int)SendMessage(h, WM_USER, cmd, argument);
        var version = $"{Ask(GET_MAJOR_VERSION)}.{Ask(GET_MINOR_VERSION)}.{Ask(GET_REVISION)}.{Ask(GET_BUILD_NUMBER)}";
        var state = Ask(IS_DB_LOADED) != 0 ? EverythingState.Ready : EverythingState.Loading;
        return new EverythingStatus(state, version, exe);
    }

    /// <summary>The version stamped in Everything.exe, as "1.4.1.1026"; null if it can't be read.</summary>
    private static string? FileVersion(string exe)
    {
        try
        {
            var v = FileVersionInfo.GetVersionInfo(exe);
            return v.FileMajorPart == 0 && v.FileMinorPart == 0 ? null
                : $"{v.FileMajorPart}.{v.FileMinorPart}.{v.FileBuildPart}.{v.FilePrivatePart}";
        }
        catch (Exception) { return null; }
    }

    /// <summary>Everything.exe from the registry (uninstall entry or App Paths) or the usual folders; null if not installed.</summary>
    public static string? InstalledExe()
    {
        string?[] candidates =
        [
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\Everything.exe", "", null) as string,
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Everything", "DisplayIcon", null) as string,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Everything", "Everything.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Everything", "Everything.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Everything", "Everything.exe"),
        ];
        foreach (var c in candidates)
        {
            var p = c?.Split(',')[0].Trim('"');   // DisplayIcon can be "path,0"
            if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
        }
        return null;
    }

    /// <summary>Starts the installed Everything in the background (to the tray, no window).</summary>
    public static void Start(string exe) =>
        Process.Start(new ProcessStartInfo(exe, "-startup") { UseShellExecute = true });

    /// <summary>Opens Everything's own search window.</summary>
    public static void ShowWindow(string exe) =>
        Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });

    /// <summary>
    /// Downloads the current x64 installer from voidtools.com (the newest stable "Everything-x.y.z.w.x64-Setup.exe" link
    /// on its download page; not Lite, which has no IPC), checks that it is validly signed by voidtools, and returns its path.
    /// </summary>
    public static async Task<string> DownloadInstallerAsync(IProgress<string>? progress, CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("KreatonCommander");
        progress?.Report("Looking up the newest version...");
        var page = await http.GetStringAsync(DownloadPage, ct);
        var match = Regex.Match(page, @"href=""(/Everything-(\d+\.\d+\.\d+\.\d+)\.x64-Setup\.exe)""");
        if (!match.Success) throw new InvalidOperationException("Couldn't find the installer link on voidtools.com.");
        var url = new Uri(new Uri(DownloadPage), match.Groups[1].Value);
        progress?.Report($"Downloading Everything {match.Groups[2].Value}...");

        var folder = Path.Combine(Path.GetTempPath(), "KreatonCommander");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, Path.GetFileName(url.LocalPath));
        using (var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;
            await using var input = await response.Content.ReadAsStreamAsync(ct);
            await using var output = File.Create(file);
            var buffer = new byte[81920];
            long done = 0, shown = -1;
            int n;
            while ((n = await input.ReadAsync(buffer, ct)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, n), ct);
                done += n;
                if (total is > 0 && done * 100 / total.Value is var percent && percent != shown)
                {
                    shown = percent;
                    progress?.Report($"Downloading Everything {match.Groups[2].Value}... {percent}%");
                }
            }
        }

        progress?.Report("Checking the signature...");
        if (!IsSignedByVoidtools(file))
        {
            File.Delete(file);
            throw new InvalidOperationException("The downloaded installer isn't validly signed by voidtools, so it was deleted and not run.");
        }
        return file;
    }

    /// <summary>Authenticode: a valid, trusted signature (WinVerifyTrust) whose signer is voidtools.</summary>
    public static bool IsSignedByVoidtools(string file)
    {
        try
        {
            // Reading the signer of a signed file has no X509CertificateLoader equivalent yet.
#pragma warning disable SYSLIB0057
            var raw = X509Certificate.CreateFromSignedFile(file).GetRawCertData();
#pragma warning restore SYSLIB0057
            var signer = X509CertificateLoader.LoadCertificate(raw);
            if (!signer.Subject.Contains("O=voidtools", StringComparison.OrdinalIgnoreCase)) return false;
        }
        catch (Exception) { return false; }   // not signed at all
        return WinTrust.Verify(file);
    }

    /// <summary>
    /// Whether Everything can answer for this folder: it must be running and loaded, the folder on a local NTFS drive,
    /// and Everything must actually know it (a drive can be left out of its index). An empty folder counts as known.
    /// </summary>
    public static async Task<bool> CoversAsync(EverythingClient client, string folder)
    {
        if (!IsAvailable) return false;
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(folder)!);
            if (drive.DriveType != DriveType.Fixed || !string.Equals(drive.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase))
                return false;
        }
        catch (Exception) { return false; }
        var reply = await client.SearchAsync(PathTerm(folder, subfolders: true), 0, 1);
        if (reply.Total > 0) return true;
        try { return !Directory.EnumerateFileSystemEntries(folder).Any(); }   // something there that Everything doesn't know
        catch (Exception) { return false; }
    }

    /// <summary>The search term that limits to a folder: everything below it, or (parent:) its own entries only.</summary>
    public static string PathTerm(string folder, bool subfolders)
    {
        var f = Path.GetFullPath(folder).TrimEnd('\\');
        return subfolders ? $"\"{f}\\\"" : $"parent:\"{f}{(f.Length == 2 ? "\\" : "")}\"";
    }

    /// <summary>Find Files' name patterns (already "*word*" for bare words) as one Everything OR group.</summary>
    public static string NameTerm(string[] patterns) =>
        patterns.Length == 1 && patterns[0] == "*" ? "" :
        "<" + string.Join("|", patterns.Select(p => $"\"{p}\"")) + ">";   // quoted: spaces, ! and & are literal

    private static EverythingClient? _client;

    /// <summary>The app's one connection; first used on the UI thread, which must also be the thread that uses it.</summary>
    public static EverythingClient Client => _client ??= new EverythingClient();

    internal static IntPtr Window => FindWindowHandle();

    internal static IntPtr Send(IntPtr hwnd, int msg, IntPtr wParam, ref COPYDATASTRUCT data) => SendMessage(hwnd, msg, wParam, ref data);

    [StructLayout(LayoutKind.Sequential)]
    internal struct COPYDATASTRUCT
    {
        public IntPtr dwData;
        public int cbData;
        public IntPtr lpData;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref COPYDATASTRUCT lParam);

    /// <summary>
    /// One connection to Everything: a message-only window that receives the replies. Create and use it on the UI thread.
    /// </summary>
    public sealed class EverythingClient : IDisposable
    {
        private readonly HwndSource _replyWindow;
        private readonly Dictionary<uint, TaskCompletionSource<byte[]>> _waiting = [];
        private uint _nextReplyId = 0x4B43;

        public EverythingClient()
        {
            _replyWindow = new HwndSource(new HwndSourceParameters("KreatonCommander.EverythingReply")
            {
                ParentWindow = new IntPtr(-3), WindowStyle = 0, Width = 0, Height = 0,   // HWND_MESSAGE: invisible mailbox
            });
            _replyWindow.AddHook(WndProc);
            // If Everything runs as administrator, its replies come from a higher integrity level.
            ChangeWindowMessageFilterEx(_replyWindow.Handle, WM_COPYDATA, 1, IntPtr.Zero);
        }

        /// <summary>One page of results, sorted by name: full path, size (-1 for folders), modified (UTC), folder or not.</summary>
        public async Task<EverythingReply> SearchAsync(string search, uint offset, uint max, CancellationToken ct = default)
        {
            var everything = Window;
            if (everything == IntPtr.Zero) throw new InvalidOperationException("Everything is not running.");
            var id = _nextReplyId++;
            var tcs = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiting[id] = tcs;

            // EVERYTHING_IPC_QUERY2: reply_hwnd, reply_copydata_message, search_flags, offset, max_results,
            // request_flags, sort_type, then the search text (UTF-16, null-terminated).
            var text = Encoding.Unicode.GetBytes(search + "\0");
            var query = new byte[28 + text.Length];
            uint[] header = [(uint)_replyWindow.Handle.ToInt64(), id, 0, offset, max,
                (uint)(Request.FullPathAndFileName | Request.Size | Request.DateModified), SortNameAscending];
            for (int i = 0; i < header.Length; i++) BitConverter.TryWriteBytes(query.AsSpan(i * 4), header[i]);
            text.CopyTo(query, 28);

            var pinned = GCHandle.Alloc(query, GCHandleType.Pinned);
            try
            {
                var cds = new COPYDATASTRUCT { dwData = COPYDATA_QUERY2W, cbData = query.Length, lpData = pinned.AddrOfPinnedObject() };
                if (Send(everything, WM_COPYDATA, _replyWindow.Handle, ref cds) == IntPtr.Zero)
                {
                    _waiting.Remove(id);
                    throw new InvalidOperationException("Everything refused the search.");
                }
            }
            finally
            {
                pinned.Free();
            }
            try
            {
                var reply = await tcs.Task.WaitAsync(TimeSpan.FromMinutes(1), ct);
                return Parse(reply);
            }
            finally
            {
                _waiting.Remove(id);
            }
        }

        // EVERYTHING_IPC_LIST2: totitems, numitems, offset, request_flags, sort_type, then {flags, data_offset} per item.
        // Each item's fields lie at data_offset in the bit order of the request flags Everything says it filled.
        private static EverythingReply Parse(byte[] reply)
        {
            uint U32(int at) => BitConverter.ToUInt32(reply, at);
            var count = (int)U32(4);
            var got = (Request)U32(12);
            var items = new List<EverythingItem>(count);
            for (int i = 0; i < count; i++)
            {
                var isFolder = (U32(20 + i * 8) & 3) != 0;   // EVERYTHING_IPC_FOLDER | EVERYTHING_IPC_DRIVE
                var at = (int)U32(24 + i * 8);
                string? name = null, path = null, full = null;
                long size = -1, modified = 0;
                string Str()
                {
                    var n = (int)U32(at);
                    var s = Encoding.Unicode.GetString(reply, at + 4, n * 2);
                    at += 4 + (n + 1) * 2;
                    return s;
                }
                long I64() { var v = BitConverter.ToInt64(reply, at); at += 8; return v; }
                if (got.HasFlag(Request.Name)) name = Str();
                if (got.HasFlag(Request.Path)) path = Str();
                if (got.HasFlag(Request.FullPathAndFileName)) full = Str();
                if (got.HasFlag(Request.Extension)) Str();
                if (got.HasFlag(Request.Size)) size = I64();
                if (got.HasFlag(Request.DateCreated)) I64();
                if (got.HasFlag(Request.DateModified)) modified = I64();
                full ??= Path.Combine(path ?? "", name ?? "");
                var utc = modified > 0 ? DateTime.FromFileTimeUtc(modified) : DateTime.MinValue;
                items.Add(new EverythingItem(full, isFolder, size, utc));
            }
            return new EverythingReply(U32(0), items);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg != WM_COPYDATA) return IntPtr.Zero;
            var cds = Marshal.PtrToStructure<COPYDATASTRUCT>(lParam);
            if (!_waiting.TryGetValue((uint)cds.dwData, out var tcs)) return IntPtr.Zero;
            var bytes = new byte[cds.cbData];   // only valid during this message: copy it out
            Marshal.Copy(cds.lpData, bytes, 0, cds.cbData);
            tcs.TrySetResult(bytes);
            handled = true;
            return 1;
        }

        public void Dispose()
        {
            _replyWindow.RemoveHook(WndProc);
            _replyWindow.Dispose();
        }

        [DllImport("user32.dll")]
        private static extern bool ChangeWindowMessageFilterEx(IntPtr hwnd, int message, int action, IntPtr changeInfo);
    }

    private static class WinTrust
    {
        private static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WINTRUST_FILE_INFO
        {
            public int cbStruct;
            public string pcwszFilePath;
            public IntPtr hFile;
            public IntPtr pgKnownSubject;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WINTRUST_DATA
        {
            public int cbStruct;
            public IntPtr pPolicyCallbackData, pSIPClientData;
            public int dwUIChoice, fdwRevocationChecks, dwUnionChoice;
            public IntPtr pFile;
            public int dwStateAction;
            public IntPtr hWVTStateData, pwszURLReference;
            public int dwProvFlags, dwUIContext;
            public IntPtr pSignatureSettings;
        }

        [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
        private static extern int WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid action, ref WINTRUST_DATA data);

        public static bool Verify(string file)
        {
            var info = new WINTRUST_FILE_INFO { cbStruct = Marshal.SizeOf<WINTRUST_FILE_INFO>(), pcwszFilePath = file };
            var pInfo = Marshal.AllocHGlobal(info.cbStruct);
            try
            {
                Marshal.StructureToPtr(info, pInfo, false);
                var data = new WINTRUST_DATA
                {
                    cbStruct = Marshal.SizeOf<WINTRUST_DATA>(),
                    dwUIChoice = 2,            // WTD_UI_NONE
                    fdwRevocationChecks = 0,   // WTD_REVOKE_NONE
                    dwUnionChoice = 1,         // WTD_CHOICE_FILE
                    pFile = pInfo,
                    dwStateAction = 1,         // WTD_STATEACTION_VERIFY
                };
                var result = WinVerifyTrust(IntPtr.Zero, GenericVerifyV2, ref data);
                data.dwStateAction = 2;        // WTD_STATEACTION_CLOSE
                WinVerifyTrust(IntPtr.Zero, GenericVerifyV2, ref data);
                return result == 0;
            }
            finally
            {
                Marshal.FreeHGlobal(pInfo);
            }
        }
    }
}

/// <summary>Not installed; installed but not running; running but still reading its database; ready for searches.</summary>
public enum EverythingState { NotInstalled, Installed, Loading, Ready }

public sealed record EverythingStatus(EverythingState State, string? Version, string? Executable);

public sealed record EverythingItem(string FullPath, bool IsFolder, long Size, DateTime ModifiedUtc);

public sealed record EverythingReply(uint Total, List<EverythingItem> Items);
