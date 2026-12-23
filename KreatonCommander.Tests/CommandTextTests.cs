using KreatonCommander.Services;

namespace KreatonCommander.Tests;

/// <summary>The command line's text rules: cd, quoting, arguments for the shell and the history.</summary>
public class CommandTextTests
{
    [Theory]
    [InlineData("cd ..", "..")]
    [InlineData("CD \"C:\\Program Files\"", @"C:\Program Files")]
    [InlineData("cd", "")]
    [InlineData("cdrecord x", null)]
    [InlineData("dir", null)]
    public void Cd_gives_the_folder(string text, string? folder) => Assert.Equal(folder, CommandText.ChangeFolder(text));

    [Theory]
    [InlineData("-Command \"{0}\"", "echo \"a b\"", "-Command \"echo \\\"a b\\\"\"")]
    [InlineData("-Command \"{0}\"", @"dir C:\", "-Command \"dir C:\\\\\"")]   // the last \ must not escape the quote
    [InlineData("/k {0}", "echo \"a b\"", "/k echo \"a b\"")]
    public void The_command_reaches_the_shell_whole(string template, string command, string arguments) =>
        Assert.Equal(arguments, CommandText.ShellArguments(template, command));

    [Fact]
    public void Names_are_quoted_and_spaced()
    {
        Assert.Equal(("del a.txt \"b c.txt\" ", 20), CommandText.Insert("del", 3, ["a.txt", "b c.txt"]));
        Assert.Equal(("copy a.txt D:", 11), CommandText.Insert("copy D:", 5, ["a.txt"]));
        Assert.Equal(("x", 1), CommandText.Insert("x", 1, []));
    }

    [Fact]
    public void History_keeps_the_last_ten_once()
    {
        var history = new List<string>();
        for (int i = 1; i <= 12; i++) CommandText.Remember(history, "c" + i);
        CommandText.Remember(history, "c5");

        Assert.Equal(["c5", "c12", "c11", "c10", "c9", "c8", "c7", "c6", "c4", "c3"], history);
    }
}
