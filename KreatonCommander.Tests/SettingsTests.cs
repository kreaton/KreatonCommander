using KreatonCommander.Services;

namespace KreatonCommander.Tests;

/// <summary>Settings survive a damaged file and a save that was cut off.</summary>
public sealed class SettingsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("kc-settings-").FullName;
    private string File_ => Path.Combine(_dir, "settings.json");

    public void Dispose() => Directory.Delete(_dir, true);

    private void Save(string editor) => new AppSettings { Editor = editor }.SaveTo(File_);

    [Fact]
    public void Saved_settings_come_back_and_nothing_else_is_left_behind()
    {
        Save("one.exe");
        Save("two.exe");

        Assert.Equal("two.exe", AppSettings.LoadFrom(File_).Editor);
        Assert.Equal(["settings.backup.json", "settings.json"], Directory.GetFiles(_dir).Select(Path.GetFileName).Order());
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ \"Editor\": \"thr")]
    [InlineData("null")]
    [InlineData("\0\0\0\0")]
    public void A_damaged_file_gives_the_backup_and_never_becomes_the_backup(string contents)
    {
        Save("one.exe");
        Save("two.exe");
        File.WriteAllText(File_, contents);

        var settings = AppSettings.LoadFrom(File_);
        Assert.Equal("one.exe", settings.Editor);

        settings.SaveTo(File_);
        File.WriteAllText(File_, contents);   // damaged again
        Assert.Equal("one.exe", AppSettings.LoadFrom(File_).Editor);
    }

    [Fact]
    public void A_missing_file_gives_the_backup_and_no_files_the_standard_settings()
    {
        Assert.Equal(new AppSettings().Editor, AppSettings.LoadFrom(File_).Editor);
        Save("one.exe");
        Save("two.exe");
        File.Delete(File_);
        Assert.Equal("one.exe", AppSettings.LoadFrom(File_).Editor);
    }
}
