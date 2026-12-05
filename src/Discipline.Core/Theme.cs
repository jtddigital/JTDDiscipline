using System.Globalization;
using System.Text.RegularExpressions;

namespace Discipline.Core;

/// <summary>Accent color theming [TH-01..05].</summary>
public static partial class Theme
{
    public const string DarkInk = "#0C1004";
    public const string LightInk = "#FFFFFF";
    public const string DefaultAccent = "#C8FF3D";

    public sealed record Preset(string Key, string Name, string Hex);

    public static IReadOnlyList<Preset> Presets { get; } =
    [
        new("volt", "Volt", "#C8FF3D"),
        new("electric", "Electric", "#4DA8FF"),
        new("ember", "Ember", "#FF7A3D"),
        new("violet", "Violet", "#A98BFF"),
        new("rose", "Rose", "#FF5C8D"),
        new("mint", "Mint", "#3DFFC5"),
        new("gold", "Gold", "#FFC93D"),
        new("ice", "Ice", "#E6EEF7"),
    ];

    [GeneratedRegex("^#?[0-9a-fA-F]{6}$")]
    private static partial Regex HexRegex();

    /// <summary>Normalises to #RRGGBB, or returns null if invalid.</summary>
    public static string? Normalize(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        hex = hex.Trim();
        if (!HexRegex().IsMatch(hex)) return null;
        return "#" + hex.TrimStart('#').ToUpperInvariant();
    }

    public static double Luminance(string hex)
    {
        var h = Normalize(hex) ?? throw new ArgumentException($"Not a color: {hex}", nameof(hex));
        double Channel(int i)
        {
            var c = int.Parse(h.AsSpan(1 + i * 2, 2), NumberStyles.HexNumber) / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(0) + 0.7152 * Channel(1) + 0.0722 * Channel(2);
    }

    public static double Contrast(string a, string b)
    {
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>Text color for controls filled with the accent: whichever contrasts more [TH-03].</summary>
    public static string InkFor(string accent) =>
        Contrast(accent, DarkInk) >= Contrast(accent, LightInk) ? DarkInk : LightInk;
}
