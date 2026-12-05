using System.Windows.Controls;

namespace KreatonCommander.Help;

/// <summary>
/// A command from the main menu: the Tag it runs, its name, its shortcut (empty if none) and the menu it sits in.
/// </summary>
public sealed record MenuCommand(string Tag, string Name, string Keys, string Menu)
{
    /// <summary>The first of the alternative keys ("Del / Num ." → "Del"), for a button label.</summary>
    public string MainKey => Keys.Split(" / ")[0];

    /// <summary>True when every word of the query is part of the keys, the name or the menu.</summary>
    public bool Matches(string query)
    {
        foreach (var word in query.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Keys.Contains(word, StringComparison.OrdinalIgnoreCase) &&
                !Name.Contains(word, StringComparison.OrdinalIgnoreCase) &&
                !Menu.Contains(word, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    /// <summary>Every menu item that runs a command (has a Tag), in menu order.</summary>
    public static List<MenuCommand> FromMenu(Menu menu)
    {
        var list = new List<MenuCommand>();
        foreach (var top in menu.Items.OfType<MenuItem>())
            Collect(top, Clean(top.Header), list);
        return list;
    }

    private static void Collect(MenuItem parent, string menuName, List<MenuCommand> list)
    {
        foreach (var item in parent.Items.OfType<MenuItem>())
        {
            if (item.Tag is string tag)
                list.Add(new MenuCommand(tag, Clean(item.Header), item.InputGestureText ?? "", menuName));
            Collect(item, menuName, list);
        }
    }

    /// <summary>"Comp_are files..." → "Compare files".</summary>
    private static string Clean(object? header) =>
        (header?.ToString() ?? "").Replace("_", "").TrimEnd('.', ' ');
}
