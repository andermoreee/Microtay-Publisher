using Microtay.Document;
using Microtay.History;

namespace Microtay.Editor;

/// <summary>Text styles: built-in Hebrew styles, applying, creating and updating styles from the selection.</summary>
public static class StyleActions
{
    public const string Normal = "רגיל";

    /// <summary>Microtay's built-in styles (original definitions), based on the publication's default text format.</summary>
    public static IReadOnlyList<TextStyle> BuiltIn(Publication doc)
    {
        // Body styles use the font scheme's body fonts (as the default format does); headings its heading fonts.
        var d = EditorActions.DefaultCharacterFormat(doc);
        var head = d with { ComplexScriptFont = doc.FontScheme.MajorComplexScript, LatinFont = doc.FontScheme.MajorLatin };
        CharacterFormat Sized(double pt, bool bold = false, bool italic = false, ColorRef? color = null, bool heading = false) => (heading ? head : d) with
        {
            SizePoints = pt, ComplexScriptSizePoints = pt, Bold = bold, ComplexScriptBold = bold,
            Italic = italic, ComplexScriptItalic = italic, Color = color ?? d.Color,
        };
        static Emu Pt(double v) => Emu.FromPoints(v);
        return
        [
            new() { Name = Normal, Character = d },
            new() { Name = "כותרת ראשית", Character = Sized(36, bold: true, color: new SchemeColor(SchemeSlot.Accent1), heading: true), Paragraph = new() { SpaceAfter = Pt(12) } },
            new() { Name = "כותרת 1", Character = Sized(24, bold: true, color: new SchemeColor(SchemeSlot.Accent1), heading: true), Paragraph = new() { SpaceBefore = Pt(12), SpaceAfter = Pt(6) } },
            new() { Name = "כותרת 2", Character = Sized(18, bold: true, heading: true), Paragraph = new() { SpaceBefore = Pt(10), SpaceAfter = Pt(4) } },
            new() { Name = "כותרת 3", Character = Sized(14, bold: true, heading: true), Paragraph = new() { SpaceBefore = Pt(8), SpaceAfter = Pt(3) } },
            new() { Name = "גוף טקסט", Character = Sized(11), Paragraph = new() { Alignment = ParagraphAlignment.Justify, SpaceAfter = Pt(6), LineSpacingMultiple = 1.1 } },
            new() { Name = "ציטוט", Character = Sized(14, italic: true, color: new SchemeColor(SchemeSlot.Accent2)), Paragraph = new() { Alignment = ParagraphAlignment.Center, SpaceBefore = Pt(6), SpaceAfter = Pt(6) } },
            new() { Name = "כיתוב", Character = Sized(9, italic: true), Paragraph = new() { SpaceAfter = Pt(3) } },
        ];
    }

    /// <summary>Styles shown in the gallery: the publication's own, then built-ins it does not define yet.</summary>
    public static IReadOnlyList<TextStyle> Available(Publication doc) =>
        doc.Styles.Concat(BuiltIn(doc).Where(b => doc.FindStyle(b.Name) is null)).ToList();

    public static TextStyle? Resolve(Publication doc, string name) => doc.FindStyle(name) ?? BuiltIn(doc).FirstOrDefault(s => s.Name == name);

    /// <summary>Paragraphs the style commands act on: those touched by the text selection, else all paragraphs of the selected frames.</summary>
    static List<(ObjectId Story, Paragraph Paragraph)> Targets(EditorSession s)
    {
        if (s.TextEdit is { } e)
            return EditorActions.SelectedParagraphsOf(s).Select(p => (e.StoryId, p)).ToList();
        return s.SelectedStories.Where(s.Document.Stories.ContainsKey)
            .SelectMany(id => s.Document.Stories[id].Paragraphs.Select(p => (id, p))).ToList();
    }

    /// <summary>The style of the paragraph at the caret (or of all targeted paragraphs, if they share one).</summary>
    public static string? Current(EditorSession s)
    {
        var names = Targets(s).Select(t => t.Paragraph.Format.StyleName ?? Normal).Distinct().ToList();
        return names.Count == 1 ? names[0] : null;
    }

    static ParagraphFormat Merge(TextStyle style, ParagraphFormat current) =>
        style.Paragraph with { StyleName = style.Name, Direction = style.Paragraph.Direction == TextDirection.Auto ? current.Direction : style.Paragraph.Direction };

    static CharacterFormat Merge(TextStyle style, CharacterFormat current) => style.Character with { Language = current.Language };

    public static bool Apply(EditorSession s, string name)
    {
        var targets = Targets(s);
        if (targets.Count == 0 || Resolve(s.Document, name) is not { } style) return false;
        using (s.History.BeginTransaction($"סגנון: {name}"))
        {
            if (s.Document.FindStyle(name) is null) s.Execute(new SetStyleCommand(style));
            foreach (var group in targets.GroupBy(t => t.Story))
            {
                var paras = group.Select(t => t.Paragraph).ToHashSet();
                s.Execute(new StoryEditCommand(group.Key, $"סגנון: {name}", st =>
                {
                    foreach (var p in st.Paragraphs.Where(paras.Contains))
                    {
                        p.Format = Merge(style, p.Format);
                        foreach (var r in p.Runs) r.Format = Merge(style, r.Format);
                    }
                }));
            }
        }
        if (s.TextEdit is { } e) e.ClearPending();
        return true;
    }

    /// <summary>Defines a new style from the formatting at the caret (or of the first selected paragraph) and applies it there.</summary>
    public static bool NewFromSelection(EditorSession s, string name)
    {
        name = name.Trim();
        var targets = Targets(s);
        if (name.Length == 0 || targets.Count == 0 || s.Document.FindStyle(name) is not null) return false;
        var p = targets[0].Paragraph;
        var character = EditorActions.FirstSelectedFormat(s) ?? p.Runs.FirstOrDefault()?.Format ?? EditorActions.DefaultCharacterFormat(s.Document);
        var style = new TextStyle { Name = name, Paragraph = p.Format with { StyleName = null, Direction = TextDirection.Auto }, Character = character with { Language = null } };
        using (s.History.BeginTransaction($"סגנון חדש: {name}"))
        {
            s.Execute(new SetStyleCommand(style, $"סגנון חדש: {name}"));
            var paras = targets.Select(t => t.Paragraph).ToList();
            s.Execute(new SetParagraphFormatsCommand(paras.ToDictionary(x => x, x => x.Format with { StyleName = name }), $"סגנון חדש: {name}"));
        }
        return true;
    }

    /// <summary>Redefines the current paragraph's style from its formatting and updates every paragraph that uses the style.</summary>
    public static bool UpdateFromSelection(EditorSession s)
    {
        var targets = Targets(s);
        if (targets.Count == 0 || Current(s) is not { } name) return false;
        var p = targets[0].Paragraph;
        var character = EditorActions.FirstSelectedFormat(s) ?? p.Runs.FirstOrDefault()?.Format ?? EditorActions.DefaultCharacterFormat(s.Document);
        var style = new TextStyle { Name = name, Paragraph = p.Format with { StyleName = null, Direction = TextDirection.Auto }, Character = character with { Language = null } };
        using (s.History.BeginTransaction($"עדכון סגנון: {name}"))
        {
            s.Execute(new SetStyleCommand(style, $"עדכון סגנון: {name}"));
            foreach (var story in s.Document.Stories.Values.Where(st => st.Paragraphs.Any(x => (x.Format.StyleName ?? Normal) == name)).ToList())
                s.Execute(new StoryEditCommand(story.Id, $"עדכון סגנון: {name}", st =>
                {
                    foreach (var x in st.Paragraphs.Where(x => (x.Format.StyleName ?? Normal) == name))
                    {
                        x.Format = Merge(style, x.Format);
                        foreach (var r in x.Runs) r.Format = Merge(style, r.Format);
                    }
                }));
        }
        return true;
    }
}
