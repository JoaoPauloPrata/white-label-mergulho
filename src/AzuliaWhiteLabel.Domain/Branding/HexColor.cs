using System.Globalization;
using System.Text.RegularExpressions;
using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Branding;

/// <summary>An sRGB color as <c>#rrggbb</c> (lowercase). The only color format a tenant may send.</summary>
public sealed partial record HexColor
{
    public static readonly HexColor White = new("#ffffff");
    public static readonly HexColor Black = new("#000000");

    private HexColor(string value) => Value = value;

    public string Value { get; }

    public static Result<HexColor> Create(string? raw)
    {
        var value = raw?.Trim().ToLowerInvariant() ?? string.Empty;
        return Pattern().IsMatch(value)
            ? Result.Success(new HexColor(value))
            : Result.Failure<HexColor>(BrandingErrors.ColorInvalid);
    }

    // Persistence only: the value was validated when it was stored.
    public static HexColor Restore(string value) => new(value);

    /// <summary>WCAG 2.x relative luminance.</summary>
    public double Luminance()
    {
        static double Channel(string hex)
        {
            var c = int.Parse(hex, NumberStyles.HexNumber) / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(Value[1..3]) + 0.7152 * Channel(Value[3..5]) + 0.0722 * Channel(Value[5..7]);
    }

    /// <summary>WCAG contrast ratio between two colors (1 to 21).</summary>
    public double ContrastWith(HexColor other)
    {
        var (a, b) = (Luminance(), other.Luminance());
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    public override string ToString() => Value;

    [GeneratedRegex("^#[0-9a-f]{6}$")]
    private static partial Regex Pattern();
}
