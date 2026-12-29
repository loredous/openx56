using System.Globalization;

namespace OpenX56.Core.Lighting;

public readonly record struct RgbColor(byte Red, byte Green, byte Blue)
{
    /// <summary>Parses RRGGBB, with or without a leading #.</summary>
    public static bool TryParse(string? text, out RgbColor color)
    {
        color = default;
        var hex = text?.StartsWith('#') == true ? text[1..] : text;
        if (hex?.Length != 6 || !uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
            return false;
        color = new((byte)(value >> 16), (byte)(value >> 8), (byte)value);
        return true;
    }

    public override string ToString() => $"#{Red:X2}{Green:X2}{Blue:X2}";
}
