using System.Globalization;
using Microtay.Document;
using Microtay.History;

namespace Microtay.Editor.Commands;

/// <summary>Choice lists used by galleries and combo boxes. All are Microtay's own (no Microsoft content).</summary>
public static class Catalogs
{
    /// <summary>Fonts offered in the font box. The UI replaces this with the fonts installed on the computer.</summary>
    public static IReadOnlyList<string> Fonts { get; set; } =
    [
        "David", "Miriam", "Narkisim", "FrankRuehl", "Gisha", "Aharoni", "Levenim MT", "David CLM", "Frank Ruehl CLM",
        "Arial", "Tahoma", "Segoe UI", "Calibri", "Times New Roman", "Courier New",
    ];

    public static readonly double[] FontSizes = [8, 9, 10, 10.5, 11, 12, 14, 16, 18, 20, 24, 28, 36, 48, 72];

    public static readonly (string Preset, string Label)[] ShapePresets =
    [
        ("rect", "מלבן"), ("roundRect", "מלבן מעוגל"), ("ellipse", "אליפסה"), ("triangle", "משולש"), ("rtTriangle", "משולש ישר-זווית"),
        ("diamond", "מעוין"), ("parallelogram", "מקבילית"), ("trapezoid", "טרפז"), ("pentagon", "מחומש"), ("hexagon", "משושה"),
        ("rightArrow", "חץ ימינה"), ("leftArrow", "חץ שמאלה"), ("upArrow", "חץ למעלה"), ("downArrow", "חץ למטה"),
        ("star5", "כוכב בעל 5 קודקודים"), ("plus", "צלב"), ("line", "קו"),
    ];

    public static readonly (string Id, string Label, double WidthCm, double HeightCm)[] PageSizes =
    [
        ("A4", "A4 ‏(21 × 29.7 ס\"מ)", 21, 29.7), ("A5", "A5 ‏(14.8 × 21 ס\"מ)", 14.8, 21), ("A3", "A3 ‏(29.7 × 42 ס\"מ)", 29.7, 42),
        ("Letter", "Letter ‏(8.5 × 11 אינץ')", 21.59, 27.94), ("Legal", "Legal ‏(8.5 × 14 אינץ')", 21.59, 35.56),
        ("B5", "B5 ‏(17.6 × 25 ס\"מ)", 17.6, 25), ("Card", "כרטיס ביקור ‏(9 × 5 ס\"מ)", 9, 5), ("Postcard", "גלויה ‏(10 × 15 ס\"מ)", 10, 15),
    ];

    public static readonly (string Id, string Label, double Inches)[] MarginPresets =
    [
        ("None", "ללא", 0), ("Narrow", "צרים (0.64 ס\"מ)", 0.25), ("Moderate", "בינוניים (1.27 ס\"מ)", 0.5), ("Wide", "רחבים (2.54 ס\"מ)", 1),
    ];

    public static readonly (string Id, string Label, double Inches)[] TextBoxMarginPresets =
    [
        ("None", "ללא", 0), ("Narrow", "צרים", 0.04), ("Moderate", "בינוניים", 0.1), ("Wide", "רחבים", 0.2),
    ];

    public static readonly double[] LineSpacings = [1.0, 1.15, 1.5, 2.0, 2.5, 3.0];

    public static readonly (string Arg, string Label)[] ZoomChoices =
    [
        ("4", "400%"), ("2", "200%"), ("1.5", "150%"), ("1", "100%"), ("0.75", "75%"), ("0.5", "50%"), ("0.33", "33%"), ("0.25", "25%"),
        ("0.1", "10%"), ("page", "עמוד שלם"), ("width", "רוחב עמוד"),
    ];

    /// <summary>Colour schemes made for Microtay.</summary>
    public static readonly ColorScheme[] Schemes =
    [
        Publication.DefaultScheme,
        Scheme("ים", 0x0B3C5D, 0x328CC1, 0x1D2731, 0xD9B310, 0x8FC1E3),
        Scheme("מדבר", 0x8C4A2F, 0xD9934A, 0x5B5141, 0xC9A66B, 0x3E6259),
        Scheme("יער", 0x2E5E3A, 0x6A994E, 0x386641, 0xBC4749, 0xA7C957),
        Scheme("ענבים", 0x4B2C5E, 0x8E5572, 0x2D3047, 0xE0A458, 0xBCAA99),
        Scheme("שחור-לבן", 0x000000, 0x404040, 0x7F7F7F, 0xA6A6A6, 0xD9D9D9),
    ];

    static ColorScheme Scheme(string name, params int[] accents)
    {
        RgbColor C(int v) => new((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        var d = new Dictionary<SchemeSlot, RgbColor>
        {
            [SchemeSlot.Background] = new(255, 255, 255), [SchemeSlot.Text] = new(0, 0, 0),
            [SchemeSlot.Accent1] = C(accents[0]), [SchemeSlot.Accent2] = C(accents[1]), [SchemeSlot.Accent3] = C(accents[2]),
            [SchemeSlot.Accent4] = C(accents[3]), [SchemeSlot.Accent5] = C(accents[4]),
            [SchemeSlot.Hyperlink] = C(accents[1]), [SchemeSlot.FollowedHyperlink] = C(accents[2]),
        };
        return new ColorScheme(name, d);
    }

    /// <summary>Colour choices: "none", scheme slots ("scheme:Accent1:0.6") and fixed colours ("rgb:C00000").</summary>
    public static IReadOnlyList<UiChoice> Colors(bool includeNone)
    {
        var list = new List<UiChoice>();
        if (includeNone) list.Add(new("none", "ללא"));
        string[] slotNames = ["טקסט", "הדגשה 1", "הדגשה 2", "הדגשה 3", "הדגשה 4", "הדגשה 5", "רקע"];
        SchemeSlot[] slots = [SchemeSlot.Text, SchemeSlot.Accent1, SchemeSlot.Accent2, SchemeSlot.Accent3, SchemeSlot.Accent4, SchemeSlot.Accent5, SchemeSlot.Background];
        for (int i = 0; i < slots.Length; i++)
        {
            list.Add(new($"scheme:{slots[i]}:0", $"צבע ערכה: {slotNames[i]}"));
            if (slots[i] != SchemeSlot.Background && slots[i] != SchemeSlot.Text)
                list.Add(new($"scheme:{slots[i]}:0.6", $"צבע ערכה: {slotNames[i]}, בהיר 60%"));
        }
        foreach (var (hex, name) in new[] { ("C00000", "אדום כהה"), ("FF0000", "אדום"), ("FFC000", "כתום"), ("FFFF00", "צהוב"), ("92D050", "ירוק בהיר"),
                     ("00B050", "ירוק"), ("00B0F0", "תכלת"), ("0070C0", "כחול"), ("002060", "כחול כהה"), ("7030A0", "סגול"), ("FFFFFF", "לבן"), ("000000", "שחור") })
            list.Add(new($"rgb:{hex}", name));
        return list;
    }

    /// <summary>Like <see cref="ParseColor"/>, but a choice that is not a colour (for example "fill", "tile", "crop") gives null instead of an error.</summary>
    public static ColorRef? TryParseColor(string? arg)
    {
        if (arg is null || !(arg.StartsWith("rgb:", StringComparison.Ordinal) || arg.StartsWith("scheme:", StringComparison.Ordinal))) return null;
        try { return ParseColor(arg); }
        catch (FormatException) { return null; }
    }

    public static ColorRef? ParseColor(string? arg)
    {
        if (arg is null || arg == "none") return null;
        var parts = arg.Split(':');
        if (parts[0] == "rgb" && parts.Length == 2 && int.TryParse(parts[1], NumberStyles.HexNumber, null, out var v))
            return new RgbColor((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        if (parts[0] == "scheme" && parts.Length == 3 && Enum.TryParse<SchemeSlot>(parts[1], out var slot)
            && double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var tint))
            return new SchemeColor(slot, tint);
        throw new FormatException($"bad colour '{arg}'");
    }

    public static string Format(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Parses a number typed by the user (either decimal separator), optionally followed by a unit word.</summary>
    public static bool TryParseNumber(string? s, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(s)) return false;
        var t = new string(s.Trim().TakeWhile(c => char.IsDigit(c) || c is '.' or ',' or '-').ToArray()).Replace(',', '.');
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}

public sealed class SetColorSchemeCommand(ColorScheme scheme) : IDocumentCommand
{
    ColorScheme? old;
    public string Description => "ערכת צבעים";
    public void Execute(Publication doc) { old ??= doc.ColorScheme; doc.ColorScheme = scheme; }
    public void Undo(Publication doc) => doc.ColorScheme = old!;
}

public sealed class SetPageBackgroundCommand(IReadOnlyList<ObjectId> pageIds, Fill fill) : IDocumentCommand
{
    readonly Dictionary<ObjectId, Fill> old = new();
    public string Description => "רקע עמוד";
    public void Execute(Publication doc)
    {
        foreach (var p in Surfaces(doc).Where(p => pageIds.Contains(p.Id))) { old.TryAdd(p.Id, p.Background); p.Background = fill; }
    }
    public void Undo(Publication doc) { foreach (var p in Surfaces(doc)) if (old.TryGetValue(p.Id, out var f)) p.Background = f; }
    // Pages and master pages.
    static IEnumerable<PageBase> Surfaces(Publication doc) => doc.Pages.Cast<PageBase>().Concat(doc.MasterPages);
}
