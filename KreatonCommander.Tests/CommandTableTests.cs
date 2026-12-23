using System.Windows.Input;
using KreatonCommander.Commands;
using KreatonCommander.Help;

namespace KreatonCommander.Tests;

/// <summary>The command table: every command is in it once, its keys work, and the help shows them.</summary>
public class CommandTableTests
{
    [Fact]
    public void Every_command_is_in_the_table_once() =>
        Assert.Equal(Enum.GetValues<CommandId>().Order(), AppCommands.All.Select(c => c.Id).Order());

    [Fact]
    public void Every_shown_key_runs_its_command()
    {
        foreach (var c in AppCommands.All)
            foreach (var text in c.AllKeys)
            {
                var (key, modifiers) = AppCommands.ParseKey(text);
                Assert.Equal(c.HandledHere ? c.Id : null, AppCommands.ForKey(key, modifiers, typing: false));
            }
    }

    [Fact]
    public void Keys_that_work_while_typing_are_among_the_shown_keys()
    {
        foreach (var c in AppCommands.All)
            Assert.Subset(c.AllKeys.ToHashSet(), c.KeysWhileTyping.Split(" / ", StringSplitOptions.RemoveEmptyEntries).ToHashSet());
    }

    [Theory]
    [InlineData(Key.Delete, ModifierKeys.None)]
    [InlineData(Key.Delete, ModifierKeys.Shift)]
    [InlineData(Key.C, ModifierKeys.Control)]
    [InlineData(Key.X, ModifierKeys.Control)]
    [InlineData(Key.V, ModifierKeys.Control)]
    public void Editing_keys_stay_with_the_text_box(Key key, ModifierKeys modifiers)
    {
        Assert.Null(AppCommands.ForKey(key, modifiers, typing: true));   // Del would delete files while editing text
        Assert.NotNull(AppCommands.ForKey(key, modifiers, typing: false));
    }

    [Fact]
    public void The_help_shows_the_keys_of_every_command()
    {
        var shown = Shortcuts.All.SelectMany(g => g.Items).SelectMany(i => i.Keys).ToHashSet();
        var missing = AppCommands.All.Where(c => c.Id != CommandId.Exit && c.AllKeys.Any(k => !shown.Contains(k))).Select(c => c.Id);
        Assert.Empty(missing);
    }

    [Fact]
    public void Saved_buttons_are_found_by_name_and_unknown_ones_are_not()
    {
        foreach (var c in AppCommands.InMenus) Assert.Equal(c.Id, AppCommands.FromSetting(c.Id.ToString()));
        Assert.Null(AppCommands.FromSetting("NoSuchCommand"));
        Assert.Null(AppCommands.FromSetting(null));
        Assert.Equal(8, AppCommands.DefaultButtons.Count);
        Assert.All(AppCommands.DefaultButtons, id => Assert.Contains(AppCommands.InMenus, c => c.Id == id));
    }
}
