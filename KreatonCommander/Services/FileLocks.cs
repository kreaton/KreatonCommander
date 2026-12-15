using System.Diagnostics;
using System.Runtime.InteropServices;

namespace KreatonCommander.Services;

/// <summary>
/// Which programs have a file open, through the Windows Restart Manager (the same thing Windows uses to
/// say "close Word to continue"). For a folder the files inside are asked about, up to a limit.
/// </summary>
public static class FileLocks
{
    private const int MaxFilesInFolder = 2000;

    /// <summary>"Microsoft Word (WINWORD.EXE)" for each program holding the path; empty when none is known.</summary>
    public static IReadOnlyList<string> Lockers(string path)
    {
        try
        {
            string[] files;
            if (Directory.Exists(path))
                files = new DirectoryInfo(path)
                    .EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 })
                    .Take(MaxFilesInFolder).Select(f => f.FullName).ToArray();
            else if (File.Exists(path))
                files = [path];
            else
                return [];
            return files.Length == 0 ? [] : Query(files);
        }
        catch { return []; }
    }

    /// <summary>"The file is locked by X. Close it and press Retry." (or the folder / several programs variant)</summary>
    public static string Message(string path, IReadOnlyList<string> who, bool retry = true)
    {
        var names = who.Count == 1 ? who[0] : string.Join(", ", who.Take(who.Count - 1)) + " and " + who[^1];
        var what = Directory.Exists(path) ? "A file in the folder is" : "The file is";
        var close = who.Count == 1 ? "it" : "them";
        return retry ? $"{what} locked by {names}. Close {close} and press Retry."
                     : $"{what} locked by {names}.";
    }

    private static IReadOnlyList<string> Query(string[] files)
    {
        var key = new char[CCH_RM_SESSION_KEY + 1];
        if (RmStartSession(out uint session, 0, key) != 0) return [];
        try
        {
            if (RmRegisterResources(session, (uint)files.Length, files, 0, null, 0, null) != 0) return [];
            uint needed = 0, count = 0, reasons = 0;
            int rc = RmGetList(session, out needed, ref count, null, ref reasons);
            if (rc != ERROR_MORE_DATA || needed == 0) return [];
            var infos = new RM_PROCESS_INFO[needed];
            count = needed;
            if (RmGetList(session, out needed, ref count, infos, ref reasons) != 0) return [];
            var result = new List<string>();
            foreach (var info in infos.Take((int)count))
            {
                var label = Describe(info);
                if (!result.Contains(label, StringComparer.OrdinalIgnoreCase)) result.Add(label);
            }
            return result;
        }
        finally { RmEndSession(session); }
    }

    private static string Describe(RM_PROCESS_INFO info)
    {
        string app = info.strAppName?.Trim() ?? "";
        string exe = "";
        try
        {
            using var p = Process.GetProcessById(info.Process.dwProcessId);
            exe = p.ProcessName + ".exe";
            try { exe = Path.GetFileName(p.MainModule?.FileName ?? exe); } catch { /* elevated or 32/64-bit mismatch */ }
        }
        catch { /* the program ended meanwhile */ }
        if (app.Length == 0) return exe.Length > 0 ? exe : $"process {info.Process.dwProcessId}";
        return exe.Length == 0 || app.Equals(exe, StringComparison.OrdinalIgnoreCase) ? app : $"{app} ({exe})";
    }

    private const int CCH_RM_SESSION_KEY = 32, CCH_RM_MAX_APP_NAME = 255, CCH_RM_MAX_SVC_NAME = 63, ERROR_MORE_DATA = 234;

    [StructLayout(LayoutKind.Sequential)]
    private struct RM_UNIQUE_PROCESS
    {
        public int dwProcessId;
        public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct RM_PROCESS_INFO
    {
        public RM_UNIQUE_PROCESS Process;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CCH_RM_MAX_APP_NAME + 1)] public string strAppName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CCH_RM_MAX_SVC_NAME + 1)] public string strServiceShortName;
        public int ApplicationType;
        public uint AppStatus;
        public uint TSSessionId;
        [MarshalAs(UnmanagedType.Bool)] public bool bRestartable;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmStartSession(out uint pSessionHandle, int dwSessionFlags, char[] strSessionKey);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmEndSession(uint pSessionHandle);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmRegisterResources(uint pSessionHandle, uint nFiles, string[] rgsFilenames,
        uint nApplications, RM_UNIQUE_PROCESS[]? rgApplications, uint nServices, string[]? rgsServiceNames);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmGetList(uint dwSessionHandle, out uint pnProcInfoNeeded, ref uint pnProcInfo,
        [In, Out] RM_PROCESS_INFO[]? rgAffectedApps, ref uint lpdwRebootReasons);
}
