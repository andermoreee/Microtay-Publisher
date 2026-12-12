namespace Microtay.Document;

/// <summary>Colour scheme slots, in the order Publisher stores them.</summary>
public enum SchemeSlot { Background, Text, Accent1, Accent2, Accent3, Accent4, Accent5, Hyperlink, FollowedHyperlink }

/// <summary>
/// A colour as the document stores it. Scheme colours stay symbolic (resolved only when drawing), so changing
/// the colour scheme recolours the publication, as in Publisher. Tint: -1 (black) .. 0 .. +1 (white).
/// </summary>
public abstract record ColorRef
{
    public static ColorRef Black { get; } = new RgbColor(0, 0, 0);
    public static ColorRef White { get; } = new RgbColor(255, 255, 255);
}
public sealed record RgbColor(byte R, byte G, byte B, byte A = 255) : ColorRef;
public sealed record SchemeColor(SchemeSlot Slot, double Tint = 0) : ColorRef;

public sealed record ColorScheme(string Name, IReadOnlyDictionary<SchemeSlot, RgbColor> Colors)
{
    public RgbColor Resolve(ColorRef c) => c switch
    {
        RgbColor rgb => rgb,
        SchemeColor s => ApplyTint(Colors.TryGetValue(s.Slot, out var baseColor) ? baseColor : new RgbColor(0, 0, 0), s.Tint),
        _ => throw new ArgumentOutOfRangeException(nameof(c)),
    };

    static RgbColor ApplyTint(RgbColor c, double tint)
    {
        byte Mix(byte v) => tint >= 0
            ? (byte)Math.Round(v + (255 - v) * Math.Min(tint, 1))
            : (byte)Math.Round(v * (1 + Math.Max(tint, -1)));
        return new RgbColor(Mix(c.R), Mix(c.G), Mix(c.B), c.A);
    }
}
