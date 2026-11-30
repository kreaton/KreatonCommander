using System.Windows.Media;

namespace KreatonCommander.Services;

/// <summary>The font and line spacing of the file lists, turned into WPF sizes.</summary>
public static class ListFont
{
    public const string DefaultFamily = "Segoe UI";
    public const double DefaultPoints = 9;      // like Total Commander's default
    public const double DefaultSpacing = 1;     // extra pixels per row: Segoe UI 9 pt gives 17-pixel rows

    /// <summary>Font size in WPF units (1/96 inch) for a size in points.</summary>
    public static double Pixels(double points) => points * 96.0 / 72.0;

    public static FontFamily Family(string? name)
    {
        try { return new FontFamily(string.IsNullOrWhiteSpace(name) ? DefaultFamily : name); }
        catch { return new FontFamily(DefaultFamily); }
    }

    /// <summary>Row height: the font's own line height plus the extra spacing, never smaller than the 16-pixel icons.</summary>
    public static double RowHeight(FontFamily family, double points, double spacing) =>
        Math.Max(17, Math.Ceiling(Pixels(points) * family.LineSpacing) + spacing);
}
