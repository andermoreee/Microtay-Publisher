using System.Globalization;
using Microtay.Document;
using Microtay.Editor;
using Microtay.Text;
using SkiaSharp;

namespace Microtay.Rendering;

/// <summary>A positioned glyph run ready to draw. Coordinates are page points.</summary>
public sealed class LaidOutRun
{
    public required SKTypeface Typeface { get; init; }
    public required float Size { get; init; }
    public required ShapedText Shaped { get; init; }
    /// <summary>Glyph positions after justification, relative to Origin.</summary>
    public required SKPoint[] Positions { get; init; }
    public required SKPoint Origin { get; set; }
    public required CharacterFormat Format { get; init; }
    public required float Width { get; init; }
}

/// <summary>Horizontal extent of one character on its line (page points). Characters of one cluster (a letter and its niqqud) share a box.</summary>
public readonly record struct CharBox(float X0, float X1, bool Rtl);

/// <summary>One laid-out line: which characters of which paragraph it holds, and where (for the caret, selection and hit testing).</summary>
public sealed class TextLine
{
    public required ObjectId FrameId { get; init; }
    public required int Paragraph { get; init; }
    /// <summary>First character (offset in the paragraph) and the offset after the last, including trailing spaces and a line break.</summary>
    public required int Start { get; init; }
    public required int End { get; init; }
    public required float Top { get; set; }
    public required float Bottom { get; set; }
    public required float Baseline { get; set; }
    /// <summary>Paragraph direction.</summary>
    public required bool Rtl { get; init; }
    /// <summary>Caret x when the line has no visible characters (empty paragraph).</summary>
    public required float EmptyCaretX { get; init; }
    /// <summary>Column the line belongs to.</summary>
    public required SKRect Column { get; init; }
    /// <summary>Box of each character Start..End-1.</summary>
    public required CharBox[] Boxes { get; init; }
    /// <summary>True when this is the paragraph's last line.</summary>
    public required bool LastOfParagraph { get; init; }

    internal void Shift(float dy) { Top += dy; Bottom += dy; Baseline += dy; }
}

/// <summary>Text laid out in one text frame (all its columns).</summary>
public sealed class FrameText
{
    public List<LaidOutRun> Runs { get; } = new();
    /// <summary>Lines in story order (for editing).</summary>
    public List<TextLine> TextLines { get; } = new();
    /// <summary>Story text continues beyond this frame and there is no next frame to show it.</summary>
    public bool Overflows { get; set; }
    /// <summary>Number of lines placed in this frame.</summary>
    public int Lines { get; set; }
}

/// <summary>Where a story may be placed: one frame, split into columns. Rect is the frame's inner area (inside its margins) in page points, unrotated.</summary>
public sealed record TextArea(ObjectId FrameId, SKRect Inner, int Columns, float ColumnGap, VerticalTextAlignment VerticalAlignment);

/// <summary>
/// Basic text layout (Phase 3 scope of ADR-0006): bidi per UAX #9 via ICU, font choice by script with per-character
/// fallback, HarfBuzz shaping, greedy line breaking at spaces and hyphens, logical alignment, justification by
/// widening spaces, indents, spacing, columns and flow through linked frames with overflow detection.
/// Not yet: ICU line breaking (UAX #14), hyphenation, tab stops (a tab is a wide space), text wrap around objects,
/// baseline grid, kerning across format changes. These are Phase 4.
/// </summary>
public static class TextLayoutEngine
{
    const float SuperscriptScale = 0.65f;

    sealed class Segment
    {
        public int Start, Length;
        public required SKTypeface Typeface;
        public float Size;
        public required CharacterFormat Format;
        public bool Rtl;
        public float Ascent, Descent, Gap;
        public float BaselineShift;
        public string? Language;
    }

    sealed class Prepared
    {
        public required string Text;
        public required bool Rtl;
        public required ParagraphFormat Format;
        public required List<Segment> Segments;
        public required float[] Advance;
        public required int[] SegmentOf;
        public float EmptyAscent, EmptyDescent, EmptyGap;
    }

    public static Dictionary<ObjectId, FrameText> Layout(Publication doc, Story story, IReadOnlyList<TextArea> areas, FontCache fonts)
    {
        var result = areas.ToDictionary(a => a.FrameId, _ => new FrameText());
        if (areas.Count == 0) return result;
        bool storyRtl = story.Paragraphs.Count > 0 ? EditorActions.IsRtl(story.Paragraphs[0], doc) : doc.DefaultDirection == TextDirection.RightToLeft;

        // Columns of every frame, in reading order: right to left for a right-to-left story.
        var boxes = new List<(TextArea Area, SKRect Rect)>();
        foreach (var a in areas)
        {
            int n = Math.Max(1, a.Columns);
            float w = (a.Inner.Width - a.ColumnGap * (n - 1)) / n;
            var cols = Enumerable.Range(0, n).Select(i => SKRect.Create(a.Inner.Left + i * (w + a.ColumnGap), a.Inner.Top, Math.Max(w, 1), a.Inner.Height));
            boxes.AddRange((storyRtl ? cols.Reverse() : cols).Select(r => (a, r)));
        }

        int box = 0;
        float y = boxes[0].Rect.Top;
        bool boxEmpty = true;
        var boxRuns = boxes.Select(_ => new List<LaidOutRun>()).ToList();
        var boxLines = boxes.Select(_ => new List<TextLine>()).ToList();
        var boxBottom = new float[boxes.Count];

        for (int paraIndex = 0; paraIndex < story.Paragraphs.Count; paraIndex++)
        {
            var para = story.Paragraphs[paraIndex];
            var p = Prepare(doc, para, fonts);
            float spaceBefore = (float)p.Format.SpaceBefore.ToPoints();
            if (!boxEmpty) y += spaceBefore;
            int pos = 0;
            bool firstLine = true;
            do
            {
                var rect = boxes[box].Rect;
                float startIndent = (float)p.Format.StartIndent.ToPoints(), endIndent = (float)p.Format.EndIndent.ToPoints();
                float fli = firstLine ? (float)p.Format.FirstLineIndent.ToPoints() : 0;
                float avail = Math.Max(1, rect.Width - startIndent - endIndent - fli);
                int end = p.Text.Length == 0 ? 0 : BreakLine(p, pos, avail);
                var (asc, desc, gap) = Metrics(p, pos, end);
                float single = asc + desc + gap;
                float height = p.Format.ExactLineSpacing is { } exact ? (float)exact.ToPoints() : single * (float)p.Format.LineSpacingMultiple;
                if (y + height > rect.Bottom + 0.01f && !boxEmpty)
                {
                    boxBottom[box] = y;
                    if (++box >= boxes.Count) { MarkOverflow(); return Finish(); }
                    y = boxes[box].Rect.Top;
                    boxEmpty = true;
                    continue; // re-break for the new column's width
                }
                float baseline = y + height - desc; // extra line spacing goes above the text
                bool lastLineOfParagraph = end >= p.Text.Length || p.Text[end - 1] == '\u2028';
                var line = PlaceLine(p, pos, end, rect, startIndent, endIndent, fli, baseline, lastLineOfParagraph, fonts, boxRuns[box]);
                boxLines[box].Add(new TextLine
                {
                    FrameId = boxes[box].Area.FrameId, Paragraph = paraIndex, Start = pos, End = end, Top = y, Bottom = y + height, Baseline = baseline,
                    Rtl = p.Rtl, EmptyCaretX = line.EmptyCaretX, Column = rect, Boxes = line.Boxes, LastOfParagraph = end >= p.Text.Length,
                });
                result[boxes[box].Area.FrameId].Lines++;
                y += height;
                boxEmpty = false;
                pos = end;
                firstLine = false;
            } while (pos < p.Text.Length);
            y += (float)p.Format.SpaceAfter.ToPoints();
        }
        boxBottom[box] = y;
        return Finish();

        void MarkOverflow() => result[boxes[^1].Area.FrameId].Overflows = true;

        Dictionary<ObjectId, FrameText> Finish()
        {
            for (int i = 0; i < boxes.Count; i++)
            {
                var (area, rect) = boxes[i];
                float used = (boxBottom[i] == 0 ? rect.Top : boxBottom[i]) - rect.Top;
                float shift = area.VerticalAlignment switch
                {
                    VerticalTextAlignment.Middle => Math.Max(0, (rect.Height - used) / 2),
                    VerticalTextAlignment.Bottom => Math.Max(0, rect.Height - used),
                    _ => 0,
                };
                foreach (var r in boxRuns[i])
                {
                    if (shift != 0) r.Origin = new SKPoint(r.Origin.X, r.Origin.Y + shift);
                    result[area.FrameId].Runs.Add(r);
                }
                foreach (var l in boxLines[i])
                {
                    if (shift != 0) l.Shift(shift);
                    result[area.FrameId].TextLines.Add(l);
                }
            }
            return result;
        }
    }

    // ---------------------------------------------------------------- preparation

    static bool IsComplexScript(int cp) => cp is >= 0x0590 and <= 0x08FF or >= 0xFB1D and <= 0xFDFF or >= 0xFE70 and <= 0xFEFF;

    static Prepared Prepare(Publication doc, Paragraph para, FontCache fonts)
    {
        bool rtl = EditorActions.IsRtl(para, doc);
        var formats = new List<CharacterFormat>();
        var sb = new System.Text.StringBuilder();
        foreach (var run in para.Runs)
        {
            var t = run.Format.AllCaps ? run.Text.ToUpper(CultureInfo.InvariantCulture) : run.Text;
            sb.Append(t);
            for (int i = 0; i < t.Length; i++) formats.Add(run.Format);
        }
        // Tabs render as spaces until tab stops exist; any other stray C0 control becomes zero-width
        // (same length, so per-character formats stay aligned).
        for (int i = 0; i < sb.Length; i++)
            if (sb[i] == (char)9) sb[i] = ' ';
            else if (sb[i] < (char)32) sb[i] = (char)0x200B;
        var text = sb.ToString();
        var levels = new bool[text.Length];
        foreach (var r in IcuBidi.VisualRuns(text, rtl))
            for (int i = r.Start; i < r.Start + r.Length; i++) levels[i] = r.Rtl;

        var segments = new List<Segment>();
        var segOf = new int[text.Length];
        SKTypeface? prevTf = null;
        for (int i = 0; i < text.Length; i++)
        {
            int cp = char.IsHighSurrogate(text[i]) && i + 1 < text.Length ? char.ConvertToUtf32(text[i], text[i + 1]) : text[i];
            var f = formats[i];
            var cat = CharUnicodeInfo.GetUnicodeCategory(text, i);
            bool complex = IsComplexScript(cp) || (levels[i] && !char.IsLetter(text, i));
            SKTypeface tf;
            float size;
            if (cat is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark && prevTf is not null && i > 0)
            {
                tf = prevTf; // niqqud and other marks stay with their base letter's font
                size = segments[segOf[i - 1]].Size;
            }
            else
            {
                tf = complex ? fonts.Resolve(f.ComplexScriptFont, f.ComplexScriptBold, f.ComplexScriptItalic, true)
                             : fonts.Resolve(f.LatinFont, f.Bold, f.Italic, false);
                tf = fonts.ForCharacter(tf, cp);
                size = (float)(complex ? f.ComplexScriptSizePoints : f.SizePoints) * (f.Superscript != 0 ? SuperscriptScale : 1);
            }
            prevTf = tf;
            var last = segments.Count > 0 ? segments[^1] : null;
            if (last is not null && ReferenceEquals(last.Format, f) && last.Rtl == levels[i] && last.Typeface == tf && last.Size == size)
                last.Length++;
            else
            {
                using var font = new SKFont(tf, size);
                var m = font.Metrics;
                segments.Add(new Segment
                {
                    Start = i, Length = 1, Typeface = tf, Size = size, Format = f, Rtl = levels[i],
                    Ascent = -m.Ascent, Descent = m.Descent, Gap = m.Leading,
                    BaselineShift = f.Superscript > 0 ? -(float)(f.ComplexScriptSizePoints * f.Superscript) : f.Superscript < 0 ? (float)(f.SizePoints * -f.Superscript) : 0,
                    Language = f.Language,
                });
            }
            segOf[i] = segments.Count - 1;
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length) { segOf[i + 1] = segments.Count - 1; segments[^1].Length++; i++; }
        }

        var advance = new float[text.Length];
        foreach (var s in segments)
        {
            var shaped = fonts.Shaper(s.Typeface).Shape(text.Substring(s.Start, s.Length), s.Size, s.Rtl, s.Language);
            for (int g = 0; g < shaped.Glyphs.Length; g++)
                advance[s.Start + shaped.CharIndex[g]] += shaped.PenAdvances[g]; // a cluster's width goes to its first character
        }

        var p = new Prepared { Text = text, Rtl = rtl, Format = para.Format, Segments = segments, Advance = advance, SegmentOf = segOf };
        if (text.Length == 0)
        {
            var f = para.Runs.FirstOrDefault()?.Format ?? EditorActions.DefaultCharacterFormat(doc);
            var tf = rtl ? fonts.Resolve(f.ComplexScriptFont, f.ComplexScriptBold, f.ComplexScriptItalic, true) : fonts.Resolve(f.LatinFont, f.Bold, f.Italic, false);
            using var font = new SKFont(tf, (float)(rtl ? f.ComplexScriptSizePoints : f.SizePoints));
            p.EmptyAscent = -font.Metrics.Ascent; p.EmptyDescent = font.Metrics.Descent; p.EmptyGap = font.Metrics.Leading;
        }
        return p;
    }

    // ---------------------------------------------------------------- line breaking

    static bool IsSpace(char c) => c is ' ' or ' ' or ' ' or '　';

    /// <summary>Greedy break: the longest prefix from <paramref name="start"/> that fits (trailing spaces don't count).</summary>
    static int BreakLine(Prepared p, int start, float avail)
    {
        var t = p.Text;
        float w = 0;
        int lastBreak = -1;
        for (int i = start; i < t.Length; i++)
        {
            if (t[i] == '\u2028') return i + 1;
            w += p.Advance[i];
            bool breakAfter = i + 1 < t.Length && ((t[i] == ' ' && t[i + 1] != ' ') || (t[i] == '-' && i > start && !IsSpace(t[i - 1])) || t[i] == '​');
            if (!IsSpace(t[i]) && w > avail + 0.01f)
            {
                if (lastBreak > start) return lastBreak;
                return Math.Max(i, start + 1); // a word longer than the line: break inside it
            }
            if (breakAfter) lastBreak = i + 1;
        }
        return t.Length;
    }

    static (float Ascent, float Descent, float Gap) Metrics(Prepared p, int start, int end)
    {
        if (end <= start) return (p.EmptyAscent, p.EmptyDescent, p.EmptyGap);
        float a = 0, d = 0, g = 0;
        for (int s = p.SegmentOf[start]; s <= p.SegmentOf[end - 1]; s++)
        {
            var seg = p.Segments[s];
            a = Math.Max(a, seg.Ascent + Math.Max(0, -seg.BaselineShift));
            d = Math.Max(d, seg.Descent + Math.Max(0, seg.BaselineShift));
            g = Math.Max(g, seg.Gap);
        }
        return (a, d, g);
    }

    // ---------------------------------------------------------------- placing a line

    static (CharBox[] Boxes, float EmptyCaretX) PlaceLine(Prepared p, int start, int end, SKRect col, float startIndent, float endIndent, float firstIndent,
        float baseline, bool lastLine, FontCache fonts, List<LaidOutRun> output)
    {
        int visibleEnd = end;
        while (visibleEnd > start && (IsSpace(p.Text[visibleEnd - 1]) || p.Text[visibleEnd - 1] == '\u2028')) visibleEnd--;
        var boxes = new CharBox[end - start];
        if (visibleEnd <= start)
        {
            float l0 = col.Left + (p.Rtl ? endIndent : startIndent + firstIndent);
            float r0 = col.Right - (p.Rtl ? startIndent + firstIndent : endIndent);
            float cx = p.Format.Alignment switch
            {
                ParagraphAlignment.Center => (l0 + r0) / 2,
                ParagraphAlignment.End => p.Rtl ? l0 : r0,
                _ => p.Rtl ? r0 : l0,
            };
            for (int i = 0; i < boxes.Length; i++) boxes[i] = new CharBox(cx, cx, p.Rtl);
            return (boxes, cx);
        }
        string lineText = p.Text[start..visibleEnd];

        // Visual order of the line (UAX #9 L1–L2), then each visual run split by font segments.
        var pieces = new List<(Segment Seg, int Start, int End, bool Rtl)>();
        foreach (var vr in IcuBidi.VisualRuns(lineText, p.Rtl))
        {
            int a = start + vr.Start, b = a + vr.Length;
            var parts = new List<(Segment, int, int, bool)>();
            for (int s = p.SegmentOf[a]; s <= p.SegmentOf[b - 1]; s++)
            {
                var seg = p.Segments[s];
                int ps = Math.Max(a, seg.Start), pe = Math.Min(b, seg.Start + seg.Length);
                if (pe > ps) parts.Add((seg, ps, pe, vr.Rtl));
            }
            if (vr.Rtl) parts.Reverse();
            pieces.AddRange(parts);
        }

        var shaped = pieces.Select(x => (x.Seg, Shaped: fonts.Shaper(x.Seg.Typeface).Shape(p.Text[x.Start..x.End], x.Seg.Size, x.Rtl, x.Seg.Language), x.Start)).ToList();
        float width = shaped.Sum(x => x.Shaped.Advance);
        float avail = col.Width - startIndent - endIndent - firstIndent;
        var align = p.Format.Alignment;
        bool justify = (align == ParagraphAlignment.Justify && !lastLine) || align == ParagraphAlignment.Distribute;
        int spaces = justify ? lineText.Count(IsSpace) : 0;
        float extra = justify && spaces > 0 && width < avail ? (avail - width) / spaces : 0;
        if (extra > 0) width = avail;

        // Physical edges of the text area of this line.
        float left = col.Left + (p.Rtl ? endIndent : startIndent + firstIndent);
        float right = col.Right - (p.Rtl ? startIndent + firstIndent : endIndent);
        float x = align switch
        {
            ParagraphAlignment.Center => left + (right - left - width) / 2,
            ParagraphAlignment.End => p.Rtl ? left : right - width,
            _ when justify && extra > 0 => left,
            _ => p.Rtl ? right - width : left,
        };

        float shift = 0;
        float textLeft = x;
        foreach (var (seg, sh, pieceStart) in shaped)
        {
            // Character boxes: each cluster spans its glyphs' advances (plus justification space).
            {
                var starts = sh.CharIndex.Distinct().Order().ToArray();
                float pen = x + shift;
                int g = 0;
                while (g < sh.Glyphs.Length)
                {
                    int ci = sh.CharIndex[g];
                    float x0 = pen;
                    bool space = IsSpace(sh.Text[ci]);
                    while (g < sh.Glyphs.Length && sh.CharIndex[g] == ci)
                    {
                        pen += sh.PenAdvances[g];
                        g++;
                    }
                    if (extra > 0 && space) pen += extra;
                    int next = Array.FindIndex(starts, v => v > ci);
                    int ce = next < 0 ? sh.Text.Length : starts[next];
                    for (int k = ci; k < ce; k++) boxes[pieceStart + k - start] = new CharBox(x0, pen, sh.Text.Length > 0 && seg.Rtl);
                }
            }
            var positions = new SKPoint[sh.Glyphs.Length];
            float runShiftStart = shift;
            for (int g = 0; g < sh.Glyphs.Length; g++)
            {
                positions[g] = new SKPoint(sh.Positions[g].X + shift - runShiftStart, sh.Positions[g].Y);
                bool clusterStart = g == 0 || sh.CharIndex[g] != sh.CharIndex[g - 1];
                if (extra > 0 && clusterStart && IsSpace(sh.Text[sh.CharIndex[g]])) shift += extra;
            }
            output.Add(new LaidOutRun
            {
                Typeface = seg.Typeface, Size = seg.Size, Shaped = sh, Positions = positions, Format = seg.Format,
                Origin = new SKPoint(x + runShiftStart, baseline + seg.BaselineShift), Width = sh.Advance + (shift - runShiftStart),
            });
            x += sh.Advance;
        }
        // Trailing spaces and a line break sit at the line's logical end.
        float textRight = x + shift;
        float endX = p.Rtl ? textLeft : textRight;
        for (int i = visibleEnd; i < end; i++) boxes[i - start] = new CharBox(endX, endX, p.Rtl);
        return (boxes, p.Rtl ? textRight : textLeft);
    }
}
