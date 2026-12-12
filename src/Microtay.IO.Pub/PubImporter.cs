using System.Globalization;
using System.Text;
using System.Text.Json;
using Microtay.Document;
using Microtay.Text;

namespace Microtay.IO.Pub;

/// <summary>What an import kept, guessed and could not keep yet. Shown to the user after opening a .pub (ADR-0004).</summary>
public sealed class PubImportReport
{
    public PubBridgeStatus BridgeStatus { get; internal set; }
    public int Pages { get; internal set; }
    public int TextFrames { get; internal set; }
    public int Characters { get; internal set; }
    public int ParagraphsWithInferredDirection { get; internal set; }
    /// <summary>libmspub event name → count, for content this importer version doesn't map yet.</summary>
    public Dictionary<string, int> NotImported { get; } = new();
    public List<string> Warnings { get; } = new();
}

/// <summary>
/// First-stage .pub importer (Phase 2 skeleton): maps page size, pages and text frames with formatted text
/// from libmspub's event stream into the Microtay model. Shapes, pictures, tables and masters are counted in
/// the report and will be mapped in Phase 5. The original file is always kept unchanged in Publication.Foreign.
/// </summary>
public static class PubImporter
{
    public static (Publication Doc, PubImportReport Report) Import(byte[] pubFile)
    {
        var report = new PubImportReport();
        var json = PubBridge.ToJson(pubFile, out var status);
        report.BridgeStatus = status;
        if (json is null)
            throw new InvalidDataException(status == PubBridgeStatus.Unsupported
                ? "הקובץ אינו פרסום Publisher נתמך." : $"קריאת הקובץ נכשלה ({status}).");
        if (status == PubBridgeStatus.ParseFailed) report.Warnings.Add("הקובץ נקרא באופן חלקי בלבד.");

        var doc = new Publication { DefaultDirection = TextDirection.Auto, Binding = Binding.LeftToRight };
        doc.Pages.Clear();
        doc.Foreign.Add(new ForeignData("pub", "original", pubFile));

        using var events = JsonDocument.Parse(json);
        Page? page = null;
        Story? story = null;
        Paragraph? para = null;
        CharacterFormat span = new();
        var text = new StringBuilder();

        void FlushText()
        {
            if (text.Length == 0 || para is null) return;
            para.Runs.Add(new TextRun(text.ToString(), span));
            report.Characters += text.Length;
            text.Clear();
        }

        foreach (var e in events.RootElement.EnumerateArray())
        {
            var op = e.GetProperty("op").GetString()!;
            var p = e.TryGetProperty("p", out var props) ? props : default;
            switch (op)
            {
                case "startDocument": case "endDocument": case "setDocumentMetaData":
                    if (op == "setDocumentMetaData") ReadMetadata(p, doc);
                    break;
                case "startPage":
                    page = doc.AddPage();
                    if (doc.Pages.Count == 1 && Length(p, "svg:width") is { } w && Length(p, "svg:height") is { } h)
                        doc.PageSetup = new PageSetup(w, h);
                    report.Pages++;
                    break;
                case "endPage": page = null; break;
                case "startTextObject":
                    story = doc.NewStory();
                    var frame = new TextFrame(doc.Ids.Next(), Rect(p), story.Id)
                    {
                        MarginLeft = Length(p, "fo:padding-left") ?? Emu.Zero,
                        MarginRight = Length(p, "fo:padding-right") ?? Emu.Zero,
                        MarginTop = Length(p, "fo:padding-top") ?? Emu.Zero,
                        MarginBottom = Length(p, "fo:padding-bottom") ?? Emu.Zero,
                        Columns = int.TryParse(Str(p, "fo:column-count"), out var cols) ? cols : 1,
                        ColumnGap = Length(p, "fo:column-gap") ?? Emu.Zero,
                    };
                    story.FrameChain.Add(frame.Id);
                    (page?.Shapes ?? doc.ScratchArea).Add(frame);
                    report.TextFrames++;
                    break;
                case "endTextObject": FlushText(); story = null; para = null; break;
                case "openParagraph":
                    if (story is null) { Count(report, "paragraph outside text object"); break; }
                    para = new Paragraph(ParagraphFrom(p));
                    story.Paragraphs.Add(para);
                    break;
                case "closeParagraph":
                    FlushText();
                    if (para is not null) FixDirection(para, report);
                    para = null;
                    break;
                case "openSpan": FlushText(); span = SpanFrom(p); break;
                case "closeSpan": FlushText(); span = new CharacterFormat(); break;
                case "insertText": AppendText(text, e.GetProperty("text").GetString()); break;
                case "insertSpace": text.Append(' '); break;
                case "insertTab": text.Append('\t'); break;
                case "insertLineBreak": text.Append('\u2028'); break;
                default: Count(report, op); break;
            }
        }
        if (doc.Pages.Count == 0) { doc.AddPage(); report.Warnings.Add("לא נמצאו עמודים בקובץ; נוצר עמוד ריק."); }
        if (report.ParagraphsWithInferredDirection > 0)
            report.Warnings.Add($"כיוון הטקסט (ימין-לשמאל / שמאל-לימין) של {report.ParagraphsWithInferredDirection} פסקאות נקבע לפי התוכן, כי הוא עדיין אינו נקרא מהקובץ.");
        return (doc, report);
    }

    /// <summary>
    /// libmspub passes Publisher's raw paragraph terminators through insertText: CR ends a paragraph (paragraphs
    /// already arrive as open/closeParagraph, so it is dropped) and a lone LF is a soft line break. Other C0
    /// control characters have no visible meaning and are dropped; tab is kept.
    /// </summary>
    public static void AppendText(System.Text.StringBuilder sb, string? s)
    {
        if (s is null) return;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == (char)13) continue;
            if (c == (char)10)
            {
                if (i > 0 && s[i - 1] == (char)13) continue;
                sb.Append((char)0x2028);
                continue;
            }
            if (c < (char)32 && c != (char)9) continue;
            // U+FDD0–U+FDEF are Unicode noncharacters: never valid in interchanged text, and used internally for
            // page-number fields. One arriving from a file is shown as the replacement character, not as a field.
            if (c is >= '\uFDD0' and <= '\uFDEF') { sb.Append('\uFFFD'); continue; }
            sb.Append(c);
        }
    }

    static void Count(PubImportReport r, string op)
    {
        if (op.StartsWith("close") || op.StartsWith("end")) return; // only count what opens content
        r.NotImported[op] = r.NotImported.GetValueOrDefault(op) + 1;
    }

    /// <summary>
    /// Where Publisher stores paragraph direction in .pub is still unknown (docs/pub_file_format_research.md §10),
    /// so it is inferred from the first strong character. Absolute left/right alignment is converted to
    /// logical start/end for that direction.
    /// </summary>
    static void FixDirection(Paragraph para, PubImportReport report)
    {
        bool? rtl = IcuBidi.FirstStrongIsRtl(para.PlainText);
        if (rtl is null) return;
        report.ParagraphsWithInferredDirection++;
        var f = para.Format with { Direction = rtl.Value ? TextDirection.RightToLeft : TextDirection.LeftToRight };
        if (rtl.Value && f.Alignment is ParagraphAlignment.Start or ParagraphAlignment.End)
            f = f with
            {
                Alignment = f.Alignment == ParagraphAlignment.Start ? ParagraphAlignment.End : ParagraphAlignment.Start,
                StartIndent = f.EndIndent, EndIndent = f.StartIndent,
            };
        para.Format = f;
    }

    // In libmspub's output "left" and "right" are physical; we first read them as if LTR, then FixDirection swaps.
    static ParagraphFormat ParagraphFrom(JsonElement p) => new()
    {
        Alignment = Str(p, "fo:text-align") switch
        {
            "center" => ParagraphAlignment.Center,
            "right" or "end" => ParagraphAlignment.End,
            "justify" => ParagraphAlignment.Justify,
            _ => ParagraphAlignment.Start,
        },
        StartIndent = Length(p, "fo:margin-left") ?? Emu.Zero,
        EndIndent = Length(p, "fo:margin-right") ?? Emu.Zero,
        FirstLineIndent = Length(p, "fo:text-indent") ?? Emu.Zero,
        SpaceBefore = Length(p, "fo:margin-top") ?? Emu.Zero,
        SpaceAfter = Length(p, "fo:margin-bottom") ?? Emu.Zero,
        LineSpacingMultiple = Str(p, "fo:line-height") is { } lh && lh.EndsWith('%')
            && double.TryParse(lh.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var pct) ? pct / 100 : 1.0,
    };

    static CharacterFormat SpanFrom(JsonElement p)
    {
        var font = Str(p, "style:font-name") ?? "Arial";
        double size = Length(p, "fo:font-size")?.ToPoints() ?? 11;
        bool bold = Str(p, "fo:font-weight") == "bold", italic = Str(p, "fo:font-style") == "italic";
        string? lang = Str(p, "fo:language") is { } l ? (Str(p, "fo:country") is { } c ? $"{l}-{c}" : l) : null;
        return new CharacterFormat
        {
            // libmspub reports one font per span; until the complex-script font is decoded, use it for both slots.
            LatinFont = font, ComplexScriptFont = font,
            SizePoints = size, ComplexScriptSizePoints = size,
            Bold = bold, ComplexScriptBold = bold, Italic = italic, ComplexScriptItalic = italic,
            Underline = Str(p, "style:text-underline-type") is null or "none" ? UnderlineStyle.None : UnderlineStyle.Single,
            Color = ParseColor(Str(p, "fo:color")) ?? ColorRef.Black,
            Language = lang,
            SmallCaps = Str(p, "fo:font-variant") == "small-caps",
            AllCaps = Str(p, "fo:text-transform") == "uppercase",
        };
    }

    static void ReadMetadata(JsonElement p, Publication doc)
    {
        if (p.ValueKind != JsonValueKind.Object) return;
        foreach (var kv in p.EnumerateObject())
            if (kv.Value.ValueKind == JsonValueKind.String) doc.Metadata[kv.Name] = kv.Value.GetString()!;
    }

    static EmuRect Rect(JsonElement p) => new(
        Length(p, "svg:x") ?? Emu.Zero, Length(p, "svg:y") ?? Emu.Zero,
        Length(p, "svg:width") ?? Emu.Zero, Length(p, "svg:height") ?? Emu.Zero);

    static string? Str(JsonElement p, string key) =>
        p.ValueKind == JsonValueKind.Object && p.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>Parses librevenge lengths: "1.5in", "12pt", "100twip", or a bare number in inches.</summary>
    public static Emu? Length(JsonElement p, string key) => ParseLength(Str(p, key));

    public static Emu? ParseLength(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        string num; Func<double, Emu> conv;
        if (s.EndsWith("in")) { num = s[..^2]; conv = Emu.FromInches; }
        else if (s.EndsWith("pt")) { num = s[..^2]; conv = Emu.FromPoints; }
        else if (s.EndsWith("twip")) { num = s[..^4]; conv = v => Emu.FromPoints(v / 20); }
        else if (s.EndsWith("cm")) { num = s[..^2]; conv = Emu.FromCentimeters; }
        else { num = s; conv = Emu.FromInches; }
        return double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? conv(v) : null;
    }

    static RgbColor? ParseColor(string? s) =>
        s is { Length: 7 } && s[0] == '#' && int.TryParse(s.AsSpan(1), NumberStyles.HexNumber, null, out var v)
            ? new RgbColor((byte)(v >> 16), (byte)(v >> 8), (byte)v) : null;
}
