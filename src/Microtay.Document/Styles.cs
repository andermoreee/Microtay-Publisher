namespace Microtay.Document;

/// <summary>
/// A named text style. As in Publisher, one style sets both paragraph and character formatting; applying it to a
/// paragraph replaces that paragraph's formats (its text direction is kept unless the style sets one).
/// </summary>
public sealed class TextStyle
{
    public required string Name { get; init; }
    public ParagraphFormat Paragraph { get; init; } = new();
    public CharacterFormat Character { get; init; } = new();
}
