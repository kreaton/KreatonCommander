using KreatonCommander.Services;

namespace KreatonCommander.Help;

/// <summary>One piece of regular expression syntax and what it means.</summary>
public sealed record RegexToken(string Code, string Meaning);

/// <summary>
/// A ready-made rule for the multi-rename window. The result shown is worked out by <see cref="MultiRename"/>
/// itself, so the help can't promise something the rename doesn't do.
/// </summary>
public sealed record RegexSample(string Title, string Find, string Replace, string Before, bool IncludeExtension = false)
{
    public string After => MultiRename.Renamer(new RenameRule(Find, Replace, false, true, IncludeExtension))(Before, false);
    public string ReplaceShown => Replace switch { "" => "(empty)", " " => "(one space)", _ => Replace };
    public string ExtensionNote => IncludeExtension ? "with Include extension" : "";
}

/// <summary>The syntax list and the samples in the regular expression help.</summary>
public static class RegexSamples
{
    public static RegexToken[] FindTokens { get; } =
    [
        new("^   $", "Start / end of the name"),
        new(".", "Any one character"),
        new(@"\d   \D", "A digit / anything but a digit"),
        new(@"\s", "A space"),
        new("[abc]   [^abc]", "One of these characters / any other character"),
        new("+   *   ?", "One or more / any number, also none / one or none of what is before it"),
        new("{4}   {2,}", "Exactly 4 / at least 2 of what is before it"),
        new(".+?", "As few characters as possible, instead of as many as possible"),
        new("jpg|png", "Either jpg or png"),
        new("( )", "A group: remembers what it found, for use in Replace"),
        new(@"\.   \(   \)", @"A real dot or bracket. Put \ before any of . ( ) [ ] { } + * ? ^ $ | \"),
    ];

    public static RegexToken[] ReplaceTokens { get; } =
    [
        new("$1   $2", "What the first / second ( ) group found"),
        new("${1}", "The same, needed when a digit follows: ${1}2025"),
        new("$&", "Everything that was found"),
        new("$$", "A real $"),
    ];

    public static RegexSample[] Samples { get; } =
    [
        new("Add an extension", "^(.+)$", "$1.zip", "pick&zipViby", true),
        new("Change the extension", @"\.jpeg$", ".jpg", "Sunset.jpeg", true),
        new("Add text in front", "^", "Holiday ", "IMG_0012.jpg"),
        new("Add text at the end", "$", " edited", "IMG_0012.jpg"),
        new("Remove (1), (2)... at the end", @"\s*\(\d+\)$", "", "Report (2).pdf"),
        new("Remove everything from a word on", @"\s*- copy.*$", "", "Budget - copy 01.xlsx"),
        new("Remove the first 4 characters", "^.{4}", "", "IMG_0012.jpg"),
        new("Underscores and dots to spaces", "[_.]+", " ", "My_summer.holiday.mp4"),
        new("Several spaces to one", @"\s{2,}", " ", "Letter   to  Anna.docx"),
        new("Swap the parts around a dash", "^(.+?) - (.+)$", "$2 - $1", "Yesterday - Beatles.mp3"),
        new("Put dashes in a date", @"(\d{4})(\d{2})(\d{2})", "$1-$2-$3", "IMG_20251224.jpg"),
        new("Turn a date around", @"(\d{2})-(\d{2})-(\d{4})", "$3-$2-$1", "Party 24-12-2025.jpg"),
        new("Two digits in single-digit numbers", @"(?<!\d)(\d)(?!\d)", "0$1", "Track 7.mp3"),
        new("Put a year before the number", @"^(\D+)(\d+)$", "${1}2025-$2", "IMG_0012.jpg"),
    ];
}
