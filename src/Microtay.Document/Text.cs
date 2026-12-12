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
