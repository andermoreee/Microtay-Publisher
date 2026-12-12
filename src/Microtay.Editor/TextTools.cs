using System.Globalization;
using Microtay.Document;
using Microtay.Editor.Commands;
using Microtay.History;

namespace Microtay.Editor;

public enum TextCase { Sentence, Lower, Upper, Title, Toggle }

/// <summary>Formats picked up by the Format Painter.</summary>
public sealed record PainterFormat(CharacterFormat? Character, ParagraphFormat? Paragraph, Fill? Fill, LineStyle? Line);

/// <summary>Text formatting beyond the basic buttons: dialogs, case, spacing, lists, format painter, language.</summary>
public static class TextTools
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ---------------------------------------------------------------- the text a command acts on

    /// <summary>Per story: the paragraph range and character range in the first and last paragraph that a text command changes.</summary>
    static IEnumerable<(ObjectId Story, TextPosition From, TextPosition To)> Targets(EditorSession s)
    {
        if (s.TextEdit is { } e)
        {
            if (e.HasRange) { yield return (e.StoryId, e.From, e.To); yield break; }
            // No selection: the word at the caret, as Office does for case changes.
            var story = s.Document.Stories[e.StoryId];
            var (a, b) = StoryText.WordAt(story, e.Caret);
            yield return (e.StoryId, a, b);
            yield break;
        }
        foreach (var id in s.SelectedStories.Where(s.Document.Stories.ContainsKey))
            yield return (id, StoryText.Start, StoryText.End(s.Document.Stories[id]));
    }

    /// <summary>Rewrites the characters in the target range of each paragraph with a same-length transform of the paragraph's text.</summary>
    static bool Rewrite(EditorSession s, string description, Func<string, int, int, string> transform)
    {
        var targets = Targets(s).ToList();
        if (targets.Count == 0) return false;
        s.History.SealLast();
        using (s.History.BeginTransaction(description))
            foreach (var (id, from, to) in targets)
                s.Execute(new StoryEditCommand(id, description, st =>
                {
                    for (int i = from.Paragraph; i <= to.Paragraph && i < st.Paragraphs.Count; i++)
                    {
                        var para = st.Paragraphs[i];
                        var text = para.PlainText;
                        int a = i == from.Paragraph ? from.Offset : 0, b = i == to.Paragraph ? to.Offset : text.Length;
                        var result = transform(text, Math.Clamp(a, 0, text.Length), Math.Clamp(b, 0, text.Length));
                        if (result.Length != text.Length) throw new InvalidOperationException("text transforms keep the length");
                        int pos = 0;
                        foreach (var run in para.Runs) { run.Text = result.Substring(pos, run.Text.Length); pos += run.Text.Length; }
                    }
                }));
        s.History.SealLast();
        return true;
    }

    // ---------------------------------------------------------------- change case

    public static bool ChangeCase(EditorSession s, TextCase c) => Rewrite(s, "שינוי רישיות", (text, a, b) =>
    {
        var chars = text.ToCharArray();
        for (int i = a; i < b; i++)
        {
            char ch = chars[i];
            chars[i] = c switch
            {
                TextCase.Lower => char.ToLowerInvariant(ch),
                TextCase.Upper => char.ToUpperInvariant(ch),
                TextCase.Toggle => char.IsUpper(ch) ? char.ToLowerInvariant(ch) : char.ToUpperInvariant(ch),
                TextCase.Title => WordStart(text, i) ? char.ToUpperInvariant(ch) : char.ToLowerInvariant(ch),
                _ => SentenceStart(text, i) ? char.ToUpperInvariant(ch) : char.ToLowerInvariant(ch),
            };
        }
        return new string(chars);
    });

    static bool WordStart(string t, int i) => i == 0 || !(char.IsLetterOrDigit(t[i - 1]) || t[i - 1] is '\'' or '’');

    static bool SentenceStart(string t, int i)
    {
        int j = i - 1;
        while (j >= 0 && !char.IsLetterOrDigit(t[j]) && t[j] is not ('.' or '!' or '?' or '\u2028')) j--;
        return j < 0 || t[j] is '.' or '!' or '?' or '\u2028';
    }

    // ---------------------------------------------------------------- character spacing

    public static readonly (string Arg, string Label, double Points)[] SpacingPresets =
        [("VeryTight", "צפוף מאוד (‎-3‎ נק')", -3), ("Tight", "צפוף (‎-1.5‎ נק')", -1.5), ("Normal", "רגיל", 0), ("Loose", "מרווח (1.5 נק')", 1.5), ("VeryLoose", "מרווח מאוד (3 נק')", 3)];

    public static bool SetTracking(EditorSession s, double points) => EditorActions.FormatText(s, "מרווח תווים", f => f with { TrackingPoints = points });

    // ---------------------------------------------------------------- language

    public static readonly (string Tag, string Label)[] Languages =
        [("he-IL", "עברית"), ("en-US", "אנגלית (ארה\"ב)"), ("en-GB", "אנגלית (בריטניה)"), ("ar-SA", "ערבית"), ("ru-RU", "רוסית"), ("fr-FR", "צרפתית"),
         ("es-ES", "ספרדית"), ("de-DE", "גרמנית"), ("yi", "יידיש"), ("am-ET", "אמהרית")];

    public static bool SetLanguage(EditorSession s, string tag) => EditorActions.FormatText(s, "שפה", f => f with { Language = tag });

    // ---------------------------------------------------------------- bullets and numbering

    public static readonly (string Arg, string Label)[] BulletChoices =
        [("•", "עיגול מלא •"), ("○", "עיגול ריק ○"), ("■", "ריבוע ■"), ("◆", "מעוין ◆"), ("✓", "סימן ✓"), ("➢", "חץ ➢"), ("–", "קו –"), ("none", "ללא")];

    public static readonly (string Arg, string Label, NumberStyle Style, string Suffix)[] NumberChoices =
        [("Decimal.", "1. 2. 3.", NumberStyle.Decimal, "."), ("Decimal)", "1) 2) 3)", NumberStyle.Decimal, ")"),
         ("Hebrew.", "א. ב. ג.", NumberStyle.Hebrew, "."), ("Hebrew)", "א) ב) ג)", NumberStyle.Hebrew, ")"),
         ("LowerLatin.", "a. b. c.", NumberStyle.LowerLatin, "."), ("UpperLatin.", "A. B. C.", NumberStyle.UpperLatin, "."),
         ("LowerRoman.", "i. ii. iii.", NumberStyle.LowerRoman, "."), ("UpperRoman.", "I. II. III.", NumberStyle.UpperRoman, ".")];

    public static bool SetList(EditorSession s, ListFormat? list) =>
        EditorActions.FormatParagraphs(s, list is null ? "ביטול רשימה" : list.Kind == ListKind.Bullet ? "תבליטים" : "מספור", (_, f) => f with { List = list });

    /// <summary>The bullet button itself: bullets on, or off if every selected paragraph already has one.</summary>
    public static bool ToggleBullets(EditorSession s) =>
        SetList(s, EditorActions.AllParagraphs(s, p => p.Format.List?.Kind == ListKind.Bullet) ? null : new ListFormat(ListKind.Bullet));

    public static bool ToggleNumbering(EditorSession s) =>
        SetList(s, EditorActions.AllParagraphs(s, p => p.Format.List?.Kind == ListKind.Number) ? null
            : new ListFormat(ListKind.Number));

    /// <summary>Changes the first number of the selected numbered paragraphs.</summary>
    public static bool SetListStart(EditorSession s, int start) =>
        EditorActions.FormatParagraphs(s, "מספור", (_, f) => f.List is { Kind: ListKind.Number } l ? f with { List = l with { Start = start } } : f);

    // ---------------------------------------------------------------- paragraph spacing

    public static readonly (string Arg, string Label)[] ParagraphSpacingChoices =
        [("none", "ללא רווח לפני ואחרי"), ("after6", "6 נק' אחרי פסקה"), ("after12", "12 נק' אחרי פסקה"), ("before6", "6 נק' לפני פסקה"), ("before12", "12 נק' לפני פסקה")];

    public static bool SetParagraphSpacing(EditorSession s, string arg) => EditorActions.FormatParagraphs(s, "מרווח פסקאות", (_, f) => arg switch
    {
        "none" => f with { SpaceBefore = Emu.Zero, SpaceAfter = Emu.Zero },
        "after6" => f with { SpaceAfter = Emu.FromPoints(6) },
        "after12" => f with { SpaceAfter = Emu.FromPoints(12) },
        "before6" => f with { SpaceBefore = Emu.FromPoints(6) },
        "before12" => f with { SpaceBefore = Emu.FromPoints(12) },
        _ => f,
    });

    // ---------------------------------------------------------------- font dialog

    static (bool Same, T? Value) CommonOf<T>(EditorSession s, Func<CharacterFormat, T> get)
    {
        var vals = EditorActions.SelectedRunFormatsOf(s).Select(get).Distinct().ToList();
        return vals.Count == 1 ? (true, vals[0]) : (false, default);
    }

    static string Num<T>(EditorSession s, Func<CharacterFormat, T> get) where T : IFormattable =>
        CommonOf(s, get) is (true, { } v) ? v.ToString(null, Inv) : "";

    public static string ColorArg(ColorRef c) => c switch
    {
        RgbColor r => $"rgb:{r.R:X2}{r.G:X2}{r.B:X2}",
        SchemeColor sc => $"scheme:{sc.Slot}:{sc.Tint.ToString(Inv)}",
        _ => "",
    };

    static readonly (string Arg, string Label, UnderlineStyle Style)[] Underlines =
        [("None", "ללא", UnderlineStyle.None), ("Single", "יחיד", UnderlineStyle.Single), ("Double", "כפול", UnderlineStyle.Double),
         ("Thick", "עבה", UnderlineStyle.Thick), ("Dotted", "מנוקד", UnderlineStyle.Dotted), ("Dashed", "מקווקו", UnderlineStyle.Dashed),
         ("Wavy", "גלי", UnderlineStyle.Wavy), ("Words", "מילים בלבד", UnderlineStyle.Words)];

    public static IReadOnlyList<FormField> FontFields(EditorSession s)
    {
        var fonts = Catalogs.Fonts.Select(f => new UiChoice(f, f)).ToList();
        string Font(Func<CharacterFormat, string> get) => CommonOf(s, get) is (true, { } v) ? v : "";
        string Check(Func<CharacterFormat, bool> get) => CommonOf(s, get) is (true, var v) ? (v ? "true" : "false") : "false";
        var colors = Catalogs.Colors(includeNone: false).ToList();
        var color = CommonOf(s, f => f.Color) is (true, { } c) ? ColorArg(c) : "";
        if (color.Length > 0 && colors.All(x => x.Arg != color)) colors.Insert(0, new UiChoice(color, "הצבע הנוכחי"));
        var position = CommonOf(s, f => Math.Sign(f.Superscript)) is (true, var sign) ? sign switch { 1 => "super", -1 => "sub", _ => "normal" } : "";
        return
        [
            FormField.Choice("csFont", "גופן עברי", Font(f => f.ComplexScriptFont), fonts, editable: true),
            new FormField("csSize", "גודל (עברית)", FieldKind.Number, Num(s, f => f.ComplexScriptSizePoints)) { Min = 1, Max = 1638 },
            FormField.Check("csBold", "מודגש (עברית)", Check(f => f.ComplexScriptBold) == "true"),
            FormField.Check("csItalic", "נטוי (עברית)", Check(f => f.ComplexScriptItalic) == "true"),
            FormField.Choice("latinFont", "גופן לטיני", Font(f => f.LatinFont), fonts, editable: true),
            new FormField("latinSize", "גודל (לטינית)", FieldKind.Number, Num(s, f => f.SizePoints)) { Min = 1, Max = 1638 },
            FormField.Check("bold", "מודגש (לטינית)", Check(f => f.Bold) == "true"),
            FormField.Check("italic", "נטוי (לטינית)", Check(f => f.Italic) == "true"),
            FormField.Choice("underline", "קו תחתון", CommonOf(s, f => f.Underline) is (true, var u) ? u.ToString() : "", Underlines.Select(x => new UiChoice(x.Arg, x.Label)).ToList()),
            FormField.Choice("color", "צבע", color, colors),
            FormField.Choice("position", "מיקום", position, [new("normal", "רגיל"), new("super", "כתב עילי"), new("sub", "כתב תחתי")]),
            FormField.Check("smallCaps", "רישיות קטנות", Check(f => f.SmallCaps) == "true"),
            FormField.Check("allCaps", "כל האותיות רישיות", Check(f => f.AllCaps) == "true"),
            new FormField("scaling", "קנה מידה אופקי (%)", FieldKind.Number, Num(s, f => f.ScalingPercent)) { Min = 1, Max = 600 },
            new FormField("tracking", "מרווח תווים (נק')", FieldKind.Number, Num(s, f => f.TrackingPoints)) { Min = -100, Max = 100 },
            FormField.Check("outline", "קו מתאר", Check(f => f.OutlineColor is not null) == "true"),
            FormField.Check("shadow", "צל", Check(f => f.ShadowColor is not null) == "true"),
        ];
    }

    /// <summary>Applies the fields of the font dialog the user changed (and only those).</summary>
    public static bool ApplyFont(EditorSession s, IReadOnlyList<FormField> fields, FormResult r)
    {
        var changed = r.Changed(fields);
        if (changed.Count == 0) return false;
        double? N(string k) => changed.Contains(k) ? r.Number(k) : null;
        bool? B(string k) => changed.Contains(k) ? r.Check(k) : null;
        string? T(string k) => changed.Contains(k) && r.Get(k).Trim().Length > 0 ? r.Get(k).Trim() : null;
        var underline = changed.Contains("underline") ? Underlines.FirstOrDefault(x => x.Arg == r.Get("underline")).Style : (UnderlineStyle?)null;
        var color = changed.Contains("color") ? Catalogs.ParseColor(r.Get("color")) : null;
        return EditorActions.FormatText(s, "גופן", f =>
        {
            if (T("csFont") is { } cf) f = f with { ComplexScriptFont = cf };
            if (T("latinFont") is { } lf) f = f with { LatinFont = lf };
            if (N("csSize") is { } cs) f = f with { ComplexScriptSizePoints = cs };
            if (N("latinSize") is { } ls) f = f with { SizePoints = ls };
            if (B("csBold") is { } cb) f = f with { ComplexScriptBold = cb };
            if (B("csItalic") is { } ci) f = f with { ComplexScriptItalic = ci };
            if (B("bold") is { } b) f = f with { Bold = b };
            if (B("italic") is { } i) f = f with { Italic = i };
            if (underline is { } u) f = f with { Underline = u };
            if (color is not null) f = f with { Color = color };
            if (changed.Contains("position")) f = f with { Superscript = r.Get("position") switch { "super" => 0.3, "sub" => -0.1, _ => 0 } };
            if (B("smallCaps") is { } sc) f = f with { SmallCaps = sc };
            if (B("allCaps") is { } ac) f = f with { AllCaps = ac };
            if (N("scaling") is { } sx) f = f with { ScalingPercent = sx };
            if (N("tracking") is { } tr) f = f with { TrackingPoints = tr };
            if (B("outline") is { } ol) f = ol ? f.OutlineColor is null ? f with { OutlineColor = f.Color, OutlineWidthPoints = 0.75, Color = new SchemeColor(SchemeSlot.Background) } : f
                                               : f with { OutlineColor = null, OutlineWidthPoints = 0 };
            if (B("shadow") is { } sh) f = f with { ShadowColor = sh ? f.ShadowColor ?? new RgbColor(128, 128, 128) : null };
            return f;
        });
    }

    // ---------------------------------------------------------------- paragraph dialog

    static string ParaNum(EditorSession s, Func<Paragraph, double> get)
    {
        var vals = EditorActions.SelectedParagraphsOf(s).Select(get).Distinct().ToList();
        return vals.Count == 1 ? FormField.Fmt(vals[0]) : "";
    }

    public static IReadOnlyList<FormField> ParagraphFields(EditorSession s)
    {
        var paras = EditorActions.SelectedParagraphsOf(s).ToList();
        string Common(Func<Paragraph, string> get) { var v = paras.Select(get).Distinct().ToList(); return v.Count == 1 ? v[0] : ""; }
        static double Cm(Emu e) => e.ToCentimeters();
        return
        [
            FormField.Choice("alignment", "יישור", Common(p => EditorActions.ToPhysical(p.Format.Alignment, EditorActions.IsRtl(p, s.Document)).ToString()),
                [new("Right", "לימין"), new("Center", "למרכז"), new("Left", "לשמאל"), new("Justify", "מיושר לשני הצדדים"), new("Distribute", "פיזור")]),
            FormField.Choice("direction", "כיוון", Common(p => p.Format.Direction.ToString()),
                [new("RightToLeft", "מימין לשמאל"), new("LeftToRight", "משמאל לימין"), new("Auto", "לפי הטקסט")]),
            new FormField("startIndent", "כניסה בתחילת השורה (ס\"מ)", FieldKind.Number, ParaNum(s, p => Cm(p.Format.StartIndent))) { Min = -50, Max = 50 },
            new FormField("endIndent", "כניסה בסוף השורה (ס\"מ)", FieldKind.Number, ParaNum(s, p => Cm(p.Format.EndIndent))) { Min = -50, Max = 50 },
            new FormField("firstIndent", "כניסת שורה ראשונה (ס\"מ)", FieldKind.Number, ParaNum(s, p => Cm(p.Format.FirstLineIndent))) { Min = -50, Max = 50 },
            new FormField("before", "רווח לפני (נק')", FieldKind.Number, ParaNum(s, p => p.Format.SpaceBefore.ToPoints())) { Min = 0, Max = 1584 },
            new FormField("after", "רווח אחרי (נק')", FieldKind.Number, ParaNum(s, p => p.Format.SpaceAfter.ToPoints())) { Min = 0, Max = 1584 },
            new FormField("lineMultiple", "מרווח שורות (כפולות)", FieldKind.Number, ParaNum(s, p => p.Format.LineSpacingMultiple)) { Min = 0.25, Max = 10 },
            new FormField("lineExact", "מרווח שורות מדויק (נק', 0 = לפי כפולות)", FieldKind.Number, ParaNum(s, p => p.Format.ExactLineSpacing?.ToPoints() ?? 0)) { Min = 0, Max = 1584 },
            FormField.Check("baseline", "יישור לקווי הבסיס", paras.Count > 0 && paras.All(p => p.Format.AlignToBaselineGrid)),
        ];
    }

    public static bool ApplyParagraph(EditorSession s, IReadOnlyList<FormField> fields, FormResult r)
    {
        var changed = r.Changed(fields);
        if (changed.Count == 0) return false;
        double? N(string k) => changed.Contains(k) ? r.Number(k) : null;
        return EditorActions.FormatParagraphs(s, "פסקה", (p, f) =>
        {
            if (changed.Contains("direction") && Enum.TryParse<TextDirection>(r.Get("direction"), out var d)) f = f with { Direction = d };
            if (changed.Contains("alignment") && Enum.TryParse<EditorActions.PhysicalAlignment>(r.Get("alignment"), out var a))
            {
                bool rtl = f.Direction switch { TextDirection.RightToLeft => true, TextDirection.LeftToRight => false, _ => EditorActions.IsRtl(p, s.Document) };
                f = f with { Alignment = EditorActions.ToLogical(a, rtl) };
            }
            if (N("startIndent") is { } si) f = f with { StartIndent = Emu.FromCentimeters(si) };
            if (N("endIndent") is { } ei) f = f with { EndIndent = Emu.FromCentimeters(ei) };
            if (N("firstIndent") is { } fi) f = f with { FirstLineIndent = Emu.FromCentimeters(fi) };
            if (N("before") is { } b) f = f with { SpaceBefore = Emu.FromPoints(b) };
            if (N("after") is { } af) f = f with { SpaceAfter = Emu.FromPoints(af) };
            if (N("lineMultiple") is { } lm) f = f with { LineSpacingMultiple = lm, ExactLineSpacing = changed.Contains("lineExact") ? f.ExactLineSpacing : null };
            if (N("lineExact") is { } le) f = f with { ExactLineSpacing = le > 0 ? Emu.FromPoints(le) : null };
            if (changed.Contains("baseline")) f = f with { AlignToBaselineGrid = r.Check("baseline") };
            return f;
        });
    }

    // ---------------------------------------------------------------- format painter

    /// <summary>Picks up the formats of the selection (text at the caret, or the selected object and its text).</summary>
    public static bool PickUpFormat(EditorSession s)
    {
        var ch = EditorActions.FirstSelectedFormat(s);
        var para = EditorActions.SelectedParagraphsOf(s).FirstOrDefault()?.Format;
        Shape? shape = s.TextEdit is null && s.SelectedShapes.Count > 0 ? s.SelectedShapes[0] : null;
        if (ch is null && shape is null) return false;
        s.FormatPainter = new PainterFormat(ch, para, shape?.Fill, shape?.Line);
        s.OnChanged();
        return true;
    }

    /// <summary>Applies picked-up formats to the current selection and ends the Format Painter. Returns false if there was nothing to apply to.</summary>
    public static bool ApplyPaintedFormat(EditorSession s)
    {
        if (s.FormatPainter is not { } fp) return false;
        bool applied = false;
        using (s.History.BeginTransaction("מברשת עיצוב"))
        {
            if (s.TextEdit is { } e)
            {
                if (!e.HasRange) { var (a, b) = StoryText.WordAt(s.Document.Stories[e.StoryId], e.Caret); TextEditor.Select(s, a, b); }
                if (fp.Character is { } c) applied |= EditorActions.FormatText(s, "מברשת עיצוב", _ => c);
                if (fp.Paragraph is { } pf) applied |= EditorActions.FormatParagraphs(s, "מברשת עיצוב", (_, old) => pf with { StyleName = pf.StyleName ?? old.StyleName });
            }
            else if (s.SelectedShapes.Count > 0)
            {
                if (fp.Fill is { } fill) applied |= EditorActions.SetFill(s, fill);
                if (fp.Line is { } line) applied |= EditorActions.SetLine(s, line);
                if (fp.Character is { } c && EditorActions.HasText(s)) applied |= EditorActions.FormatText(s, "מברשת עיצוב", _ => c);
            }
        }
        s.FormatPainter = null;
        s.OnChanged();
        return applied;
    }
}
