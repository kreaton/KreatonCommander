using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using KreatonCommander.Services;

namespace KreatonCommander.Tests;

/// <summary>A temp folder of its own for one test, with short ways to fill it and look at it.</summary>
public sealed class TempTree : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("kc-tests-").FullName;

    public void Dispose()
    {
        if (Directory.Exists(Root)) SafeFiles.DeleteFolder(Root);
    }

    public string At(string relative) => Path.GetFullPath(Path.Combine(Root, relative));

    public string Write(string relative, string text = "x")
    {
        var path = At(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    public string Folder(string relative) => Directory.CreateDirectory(At(relative)).FullName;

    public string Read(string relative) => File.ReadAllText(At(relative));

    /// <summary>Everything in a folder as "sub\file.txt=contents" and "sub\", in order.</summary>
    public string[] List(string relative = "") =>
        new DirectoryInfo(At(relative)).EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 })
            .Select(e => Path.GetRelativePath(At(relative), e.FullName) + (e is DirectoryInfo ? "\\" : "=" + File.ReadAllText(e.FullName)))
            .Order(StringComparer.Ordinal).ToArray();

    /// <summary>Runs something while the current user may not list a folder.</summary>
    public void WhileUnreadable(string relative, Action action)
    {
        var dir = new DirectoryInfo(At(relative));
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
        var security = dir.GetAccessControl();
        security.AddAccessRule(rule);
        dir.SetAccessControl(security);
        try { action(); }
        finally
        {
            security.RemoveAccessRule(rule);
            dir.SetAccessControl(security);
        }
    }

    public void Junction(string link, string target)
    {
        Folder(Path.GetDirectoryName(link)!);
        using var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{At(link)}\" \"{At(target)}\"")
            { CreateNoWindow = true, RedirectStandardOutput = true })!;
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
    }
}

/// <summary>Progress that runs an action at each report, on the calling thread.</summary>
internal sealed class OnReport(Action<OpProgress>? action = null) : IProgress<OpProgress>
{
    public void Report(OpProgress value) => action?.Invoke(value);
}
