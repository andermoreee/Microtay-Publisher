namespace Microtay.Document;

/// <summary>Paragraph base direction. Auto = first strong character (UAX #9 rules P2–P3).</summary>
public enum TextDirection { Auto, LeftToRight, RightToLeft }

/// <summary>Logical alignment: Start/End follow the paragraph direction (start = right in RTL).</summary>
public enum ParagraphAlignment { Start, Center, End, Justify, Distribute }

public enum UnderlineStyle { None, Single, Double, Thick, Dotted, Dashed, Wavy, Words }

/// <summary>
/// Character formatting. Like Office, a run has a Latin font and a separate complex-script font, used for
/// Hebrew and Arabic characters, each with its own size, bold and italic (ADR-0006).
/// </summary>
public sealed record CharacterFormat
{
    public string LatinFont { get; init; } = "Arial";
    public string ComplexScriptFont { get; init; } = "David";
    public double SizePoints { get; init; } = 11;
    public double ComplexScriptSizePoints { get; init; } = 11;
    public bool Bold { get; init; }
    public bool Italic { get; init; }
    public bool ComplexScriptBold { get; init; }
    public bool ComplexScriptItalic { get; init; }
    public UnderlineStyle Underline { get; init; }
    public ColorRef Color { get; init; } = new SchemeColor(SchemeSlot.Text);
    /// <summary>BCP 47 language tag, e.g. "he-IL" or "en-US".</summary>
    public string? Language { get; init; }
    public bool SmallCaps { get; init; }
    public bool AllCaps { get; init; }
    public double Superscript { get; init; } // >0 superscript, <0 subscript, as a fraction of the size
    public double ScalingPercent { get; init; } = 100;
    public double TrackingPoints { get; init; }
    /// <summary>Hyperlink target: a web address, a "mailto:" address, or "#name" for a bookmark in this publication. Null: not a link.</summary>
    public string? Hyperlink { get; init; }
    /// <summary>Name of a bookmark (a link target) on this text. Microtay keeps bookmarks on text, as Word does; Publisher's bookmarks are page objects.</summary>
    public string? Bookmark { get; init; }
    /// <summary>Text outline (WordArt, font dialog "outline"). Null: no outline.</summary>
    public ColorRef? OutlineColor { get; init; }
    public double OutlineWidthPoints { get; init; }
    /// <summary>Drop shadow behind the text. Null: no shadow.</summary>
    public ColorRef? ShadowColor { get; init; }
}

public sealed record ParagraphFormat
{
    public TextDirection Direction { get; init; } = TextDirection.Auto;
    public ParagraphAlignment Alignment { get; init; } = ParagraphAlignment.Start;
    public Emu StartIndent { get; init; }
    public Emu EndIndent { get; init; }
    public Emu FirstLineIndent { get; init; }
    public Emu SpaceBefore { get; init; }
    public Emu SpaceAfter { get; init; }
    /// <summary>Line spacing as a multiple of single spacing (used when ExactLineSpacing is null).</summary>
    public double LineSpacingMultiple { get; init; } = 1.0;
    public Emu? ExactLineSpacing { get; init; }
    public bool AlignToBaselineGrid { get; init; }
    public string? StyleName { get; init; }
    /// <summary>Bullet or numbering; null for a plain paragraph.</summary>
    public ListFormat? List { get; init; }
}

public enum ListKind { Bullet, Number }
/// <summary>Number styles. Hebrew uses letters with their numeric values (א=1 ... י=10, יא=11, טו=15, ק=100), as Office does.</summary>
public enum NumberStyle { Decimal, Hebrew, LowerLatin, UpperLatin, LowerRoman, UpperRoman }

/// <summary>
/// A bulleted or numbered paragraph. The marker sits at the paragraph's start indent; the text is indented by
/// <see cref="Indent"/> more (a hanging indent). Consecutive numbered paragraphs of the same style count on;
/// any other paragraph restarts the count at <see cref="Start"/>.
/// </summary>
public sealed record ListFormat(ListKind Kind)
{
    public string Bullet { get; init; } = "•";
    public NumberStyle Style { get; init; }
    public int Start { get; init; } = 1;
    /// <summary>Text after the number, e.g. "." or ")".</summary>
    public string Suffix { get; init; } = ".";
    public Emu Indent { get; init; } = Emu.FromInches(0.25);

    public string Marker(int n) => Kind == ListKind.Bullet ? Bullet : ListNumbers.Format(n, Style) + Suffix;
}

public static class ListNumbers
{
    public static string Format(int n, NumberStyle style) => style switch
    {
        NumberStyle.Hebrew => Hebrew(n),
        NumberStyle.LowerLatin => Latin(n).ToLowerInvariant(),
        NumberStyle.UpperLatin => Latin(n),
        NumberStyle.LowerRoman => Roman(n).ToLowerInvariant(),
        NumberStyle.UpperRoman => Roman(n),
        _ => n.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    static string Latin(int n)
    {
        if (n < 1) return n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var sb = new System.Text.StringBuilder();
        for (; n > 0; n = (n - 1) / 26) sb.Insert(0, (char)('A' + (n - 1) % 26));
        return sb.ToString();
    }

    static string Roman(int n)
    {
        if (n is < 1 or > 3999) return n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        (int V, string S)[] t = [(1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I")];
        var sb = new System.Text.StringBuilder();
        foreach (var (v, sym) in t) for (; n >= v; n -= v) sb.Append(sym);
        return sb.ToString();
    }

    /// <summary>Hebrew numerals: thousands are not written; 15 and 16 are טו and טז.</summary>
    static string Hebrew(int n)
    {
        if (n < 1) return n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        n %= 1000;
        if (n == 0) n = 1000;
        var sb = new System.Text.StringBuilder();
        for (; n >= 400; n -= 400) sb.Append('ת');
        (int V, char C)[] hundreds = [(300, 'ש'), (200, 'ר'), (100, 'ק')];
        foreach (var (v, c) in hundreds) if (n >= v) { sb.Append(c); n -= v; }
        if (n == 15) return sb.Append("טו").ToString();
        if (n == 16) return sb.Append("טז").ToString();
        if (n >= 10) { sb.Append("יכלמנסעפצ"[n / 10 - 1]); n %= 10; }
        if (n > 0) sb.Append("אבגדהוזחט"[n - 1]);
        return sb.ToString();
    }
}

public sealed class TextRun
{
    public TextRun(string text, CharacterFormat format) { Text = text; Format = format; }
    public string Text { get; set; }
    public CharacterFormat Format { get; set; }
}

public sealed class Paragraph
{
    public Paragraph(ParagraphFormat? format = null) => Format = format ?? new ParagraphFormat();
    public ParagraphFormat Format { get; set; }
    public List<TextRun> Runs { get; init; } = new();
    public string PlainText => string.Concat(Runs.Select(r => r.Text));
}

/// <summary>
/// A story: the text itself, independent of the frames that display it. One story flows through an ordered
/// chain of text frames (linked text boxes) or fills one table cell (ADR-0002).
/// </summary>
public sealed class Story
{
    public Story(ObjectId id) => Id = id;
    public ObjectId Id { get; }
    public List<Paragraph> Paragraphs { get; init; } = new();
    /// <summary>The frames this story flows through, in reading order. Empty for table-cell stories.</summary>
    public List<ObjectId> FrameChain { get; init; } = new();
    public string PlainText => string.Join("\n", Paragraphs.Select(p => p.PlainText));
}
