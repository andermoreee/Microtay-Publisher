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
    /// <summary>True if a word did not fit the line width and was broken inside (Best Fit avoids this).</summary>
    public bool BrokeWord { get; set; }
}

/// <summary>Where a story may be placed: one frame, split into columns. Rect is the frame's inner area (inside its margins) in page points, unrotated.</summary>
public sealed record TextArea(ObjectId FrameId, SKRect Inner, int Columns, float ColumnGap, VerticalTextAlignment VerticalAlignment)
{
    /// <summary>1-based number of the page the area is on, for page-number fields; 0 when not on a page (shown as #).</summary>
    public int PageNumber { get; init; }
    public int PageCount { get; init; }
    /// <summary>Objects the text wraps around, in the same coordinates as Inner.</summary>
    public IReadOnlyList<WrapObstacle> Obstacles { get; init; } = [];
    /// <summary>Baseline guides (first guide and spacing, page points) for paragraphs that align to them; null: none.</summary>
    public (float Origin, float Spacing)? BaselineGrid { get; init; }

    public bool SameAs(TextArea o) => FrameId == o.FrameId && Inner == o.Inner && Columns == o.Columns && ColumnGap == o.ColumnGap
        && VerticalAlignment == o.VerticalAlignment && PageNumber == o.PageNumber && PageCount == o.PageCount && BaselineGrid == o.BaselineGrid && Obstacles.SequenceEqual(o.Obstacles);
}

/// <summary>An area text keeps out of: beside it (square wrap), or above and below only (top and bottom).</summary>
public readonly record struct WrapObstacle(SKRect Rect, bool TopAndBottom);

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
        /// <summary>Extra space after each character (character spacing), in points at the laid-out scale.</summary>
        public float Tracking;
        /// <summary>Horizontal scaling of the glyphs (1 = 100 %).</summary>
        public float ScaleX = 1;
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
        public int Page, PageCount;
    }

    /// <summary>Lines narrower than this are not used beside a wrapped object (points).</summary>
    const float MinWrapWidth = 18;

    /// <summary>
    /// Lays out a story through its areas. <paramref name="scale"/> multiplies font sizes and spacing (text fit).
    /// </summary>
    public static Dictionary<ObjectId, FrameText> Layout(Publication doc, Story story, IReadOnlyList<TextArea> areas, FontCache fonts, float scale = 1)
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
        (float Top, float Height)? pendingBand = null; // a wrapped band with free parts not yet filled
        int listCounter = 0;
        NumberStyle? listStyle = null;
        var bandUsed = new List<SKRect>();
        bool boxEmpty = true;
        var boxRuns = boxes.Select(_ => new List<LaidOutRun>()).ToList();
        var boxLines = boxes.Select(_ => new List<TextLine>()).ToList();
        var boxBottom = new float[boxes.Count];

        for (int paraIndex = 0; paraIndex < story.Paragraphs.Count; paraIndex++)
        {
            var para = story.Paragraphs[paraIndex];
            var p = Prepare(doc, para, fonts, scale, boxes[box].Area.PageNumber, boxes[box].Area.PageCount);
            // Bullets and numbering: consecutive numbered paragraphs of one style count on.
            string? marker = null;
            if (para.Format.List is { } list)
            {
                if (list.Kind == ListKind.Number)
                {
                    listCounter = listStyle == list.Style && listCounter > 0 ? listCounter + 1 : list.Start;
                    listStyle = list.Style;
                }
                else { listCounter = 0; listStyle = null; }
                marker = list.Marker(listCounter);
            }
            else { listCounter = 0; listStyle = null; }
            float listIndent = para.Format.List is { } lf ? (float)lf.Indent.ToPoints() : 0;
            float spaceBefore = (float)p.Format.SpaceBefore.ToPoints() * scale;
            if (!boxEmpty) y += spaceBefore;
            int pos = 0;
            bool firstLine = true;
            do
            {
                var column = boxes[box].Rect;
                float markerIndent = (float)p.Format.StartIndent.ToPoints();
                float startIndent = markerIndent + listIndent, endIndent = (float)p.Format.EndIndent.ToPoints();
                float fli = firstLine && marker is null ? (float)p.Format.FirstLineIndent.ToPoints() : 0;

                // Wrapping: the band of this line minus the objects in it. The line height is estimated from a
                // break at the full column width, then the line is broken again for the space it gets.
                var (rect, height, end, forced, skipTo) = FitLine(p, pos, column, boxes[box].Area.Obstacles, y, startIndent, endIndent, fli, scale);
                if (skipTo is { } next)
                {
                    if (next < column.Bottom) { y = next; continue; }
                    y = column.Bottom + 1; // nothing free below the object in this column: next column or frame
                }
                float desc = Metrics(p, pos, end).Descent;
                // Align to baseline guides: the line moves down until its baseline is on a guide.
                if (p.Format.AlignToBaselineGrid && boxes[box].Area.BaselineGrid is { Spacing: > 0.5f } grid && pendingBand is null)
                {
                    float natural = y + height - desc;
                    float snapped = grid.Origin + MathF.Ceiling((natural - grid.Origin - 0.01f) / grid.Spacing) * grid.Spacing;
                    if (snapped > natural) y += snapped - natural;
                }
                if (y + height > column.Bottom + 0.01f && !boxEmpty || y > column.Bottom)
                {
                    boxBottom[box] = Math.Min(y, column.Bottom);
                    if (++box >= boxes.Count) { MarkOverflow(); return Finish(); }
                    y = boxes[box].Rect.Top;
                    boxEmpty = true;
                    continue; // re-break for the new column's width
                }
                if (forced) result[boxes[box].Area.FrameId].BrokeWord = true;
                float baseline = y + height - desc; // extra line spacing goes above the text
                bool lastLineOfParagraph = end >= p.Text.Length || p.Text[end - 1] == '\u2028';
                var line = PlaceLine(p, pos, end, rect, startIndent, endIndent, fli, baseline, lastLineOfParagraph, fonts, boxRuns[box]);
                if (firstLine && marker is not null) boxRuns[box].Add(MarkerRun(doc, para, p, marker, rect, markerIndent, baseline, scale, fonts));
                boxLines[box].Add(new TextLine
                {
                    FrameId = boxes[box].Area.FrameId, Paragraph = paraIndex, Start = pos, End = end, Top = y, Bottom = y + height, Baseline = baseline,
                    Rtl = p.Rtl, EmptyCaretX = line.EmptyCaretX, Column = rect, Boxes = line.Boxes, LastOfParagraph = end >= p.Text.Length,
                });
                result[boxes[box].Area.FrameId].Lines++;
                // Another free part of the same band (text on both sides of an object) takes the next line.
                if (rect.Right < column.Right - 0.5f || rect.Left > column.Left + 0.5f)
                {
                    pendingBand ??= (y, height);
                    bandUsed.Add(rect);
                }
                if (pendingBand is null || !MoreRoomInBand(column, boxes[box].Area.Obstacles, pendingBand.Value.Top, pendingBand.Value.Height))
                {
                    y = (pendingBand?.Top ?? y) + (pendingBand?.Height ?? height);
                    pendingBand = null;
                    bandUsed.Clear();
                }
                boxEmpty = false;
                pos = end;
                firstLine = false;
            } while (pos < p.Text.Length);
            if (pendingBand is { } band) { y = band.Top + band.Height; pendingBand = null; bandUsed.Clear(); }
            y += (float)p.Format.SpaceAfter.ToPoints() * scale;
        }
        boxBottom[box] = y;
        return Finish();

        void MarkOverflow() => result[boxes[^1].Area.FrameId].Overflows = true;

        // The free parts of a band [top, top+height) of a column, in reading order, minus the parts already used.
        List<SKRect> FreeParts(SKRect column, IReadOnlyList<WrapObstacle> obstacles, float top, float height)
        {
            var parts = new List<(float L, float R)> { (column.Left, column.Right) };
            bool hit = false;
            foreach (var o in obstacles)
            {
                if (o.Rect.Bottom <= top || o.Rect.Top >= top + height || o.Rect.Right <= column.Left || o.Rect.Left >= column.Right) continue;
                hit = true;
                if (o.TopAndBottom) return [];
                parts = parts.SelectMany(pt => new[] { (pt.L, Math.Min(pt.R, o.Rect.Left)), (Math.Max(pt.L, o.Rect.Right), pt.R) }).Where(pt => pt.Item2 - pt.Item1 > 0.01f).ToList();
            }
            if (!hit) return bandUsed.Count == 0 ? [new SKRect(column.Left, top, column.Right, top + height)] : [];
            var rects = parts.Where(pt => pt.R - pt.L >= MinWrapWidth)
                .Select(pt => new SKRect(pt.L, top, pt.R, top + height))
                .Where(r => !bandUsed.Any(u => Math.Abs(u.Left - r.Left) < 0.01f && Math.Abs(u.Right - r.Right) < 0.01f)).ToList();
            if (storyRtl) rects.Reverse();
            return rects;
        }

        bool MoreRoomInBand(SKRect column, IReadOnlyList<WrapObstacle> obstacles, float top, float height) =>
            obstacles.Count > 0 && FreeParts(column, obstacles, top, height).Count > 0;

        // Where the next line goes: its rectangle, height, end and whether a word was broken; or a y to skip to
        // when the band is blocked (top-and-bottom wrap, or no part wide enough).
        (SKRect Rect, float Height, int End, bool Forced, float? SkipTo) FitLine(Prepared p, int pos, SKRect column, IReadOnlyList<WrapObstacle> obstacles,
            float top, float startIndent, float endIndent, float fli, float scale)
        {
            float LineHeight(int e)
            {
                var (asc, desc, gap) = Metrics(p, pos, e);
                return p.Format.ExactLineSpacing is { } exact ? (float)exact.ToPoints() * scale : (asc + desc + gap) * (float)p.Format.LineSpacingMultiple;
            }
            (int End, bool Forced) Break(SKRect r)
            {
                float avail = Math.Max(1, r.Width - startIndent - endIndent - fli);
                if (p.Text.Length == 0) return (0, false);
                int e = BreakLine(p, pos, avail, out bool f);
                return (e, f);
            }
            var full = Break(column);
            float h = LineHeight(full.End);
            if (pendingBand is { } band) { top = band.Top; h = band.Height; }
            if (obstacles.Count == 0) return (column with { Top = top, Bottom = top + h }, h, full.End, full.Forced, null);
            var parts = FreeParts(column, obstacles, top, h);
            if (parts.Count == 0)
            {
                // Blocked: move below the lowest object in the band.
                float next = obstacles.Where(o => o.Rect.Bottom > top && o.Rect.Top < top + h && o.Rect.Right > column.Left && o.Rect.Left < column.Right)
                    .Select(o => o.Rect.Bottom).DefaultIfEmpty(top + h).Max();
                pendingBand = null; bandUsed.Clear();
                return (column, h, pos, false, Math.Max(next, top + 0.5f));
            }
            var part = parts[0];
            var b = Break(part);
            float h2 = pendingBand is not null ? h : LineHeight(b.End);
            return (part, h2, b.End, b.Forced, null);
        }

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

    /// <summary>The bullet or number of a list paragraph, at its start indent, in the format of its first character.</summary>
    static LaidOutRun MarkerRun(Publication doc, Paragraph para, Prepared p, string marker, SKRect rect, float indent, float baseline, float scale, FontCache fonts)
    {
        var f = para.Runs.FirstOrDefault(r => r.Text.Length > 0)?.Format ?? para.Runs.FirstOrDefault()?.Format ?? EditorActions.DefaultCharacterFormat(doc);
        bool complex = p.Rtl || marker.Any(c => IsComplexScript(c));
        var tf = complex ? fonts.Resolve(f.ComplexScriptFont, f.ComplexScriptBold, f.ComplexScriptItalic, true) : fonts.Resolve(f.LatinFont, f.Bold, f.Italic, false);
        tf = fonts.ForCharacter(tf, char.ConvertToUtf32(marker, 0));
        float size = (float)(complex ? f.ComplexScriptSizePoints : f.SizePoints) * scale;
        // A right-to-left marker is shaped right to left: "1." shows as ".1", as in Hebrew Word.
        var sh = fonts.Shaper(tf).Shape(marker, size, p.Rtl, f.Language);
        float x = p.Rtl ? rect.Right - indent - sh.Advance : rect.Left + indent;
        return new LaidOutRun
        {
            Typeface = tf, Size = size, Shaped = sh, Positions = sh.Positions, Format = f with { Underline = UnderlineStyle.None },
            Origin = new SKPoint(x, baseline), Width = sh.Advance,
        };
    }

    // ---------------------------------------------------------------- preparation

    static bool IsComplexScript(int cp) => cp is >= 0x0590 and <= 0x08FF or >= 0xFB1D and <= 0xFDFF or >= 0xFE70 and <= 0xFEFF;

    /// <summary>What a field character shows.</summary>
    static string FieldText(char c, int page, int count) => c == StoryText.PageNumberField
        ? (page > 0 ? page.ToString(CultureInfo.InvariantCulture) : "#")
        : (count > 0 ? count.ToString(CultureInfo.InvariantCulture) : "#");

    /// <summary>Shapes a piece of text; a field (always a piece of its own) is shaped as the number it shows.</summary>
    static ShapedText ShapePiece(FontCache fonts, Segment seg, Prepared? p, string text, bool rtl, int page, int count)
    {
        var shaped = text.Length == 1 && StoryText.IsField(text[0])
            ? fonts.Shaper(seg.Typeface).Shape(FieldText(text[0], page, count), seg.Size, false, seg.Language)
            : fonts.Shaper(seg.Typeface).Shape(text, seg.Size, rtl, seg.Language);
        return seg.Tracking == 0 && seg.ScaleX == 1 ? shaped : Spaced(shaped, seg.Tracking, seg.ScaleX);
    }

    /// <summary>
    /// Character spacing and horizontal scaling applied to shaped text: every advance and position is scaled,
    /// and each cluster gets the extra space after it. Line breaking, caret boxes and drawing all use the result.
    /// </summary>
    static ShapedText Spaced(ShapedText sh, float tracking, float scaleX)
    {
        var pen = new float[sh.PenAdvances.Length];
        var pos = new SKPoint[sh.Positions.Length];
        float add = 0, total = 0;
        for (int g = 0; g < sh.Glyphs.Length; g++)
        {
            pos[g] = new SKPoint(sh.Positions[g].X * scaleX + add, sh.Positions[g].Y);
            pen[g] = sh.PenAdvances[g] * scaleX;
            bool clusterEnd = g + 1 == sh.Glyphs.Length || sh.CharIndex[g + 1] != sh.CharIndex[g];
            if (clusterEnd) { pen[g] += tracking; add += tracking; }
            total += pen[g];
        }
        return new ShapedText { Text = sh.Text, Glyphs = sh.Glyphs, Positions = pos, Clusters = sh.Clusters, CharIndex = sh.CharIndex, PenAdvances = pen, Advance = total };
    }

    /// <summary>
    /// The last preparation of each paragraph, reused while its text, formats and context are unchanged:
    /// typing reflows a long story, but only the edited paragraph is shaped again. Prepared is not changed after creation.
    /// </summary>
    sealed record PrepareKey(FontCache Fonts, TextDirection DocDirection, FontScheme Scheme, float Scale, int Page, int Count, ParagraphFormat Format,
        string[] Texts, CharacterFormat[] Formats)
    {
        public bool Matches(PrepareKey o) => ReferenceEquals(Fonts, o.Fonts) && DocDirection == o.DocDirection && Equals(Scheme, o.Scheme) && Scale == o.Scale && Page == o.Page
            && Count == o.Count && ReferenceEquals(Format, o.Format) && Texts.AsSpan().SequenceEqual(o.Texts)
            && Formats.Length == o.Formats.Length && Formats.Zip(o.Formats).All(x => ReferenceEquals(x.First, x.Second));
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Paragraph, Tuple<PrepareKey, Prepared>> prepared = new();

    static Prepared Prepare(Publication doc, Paragraph para, FontCache fonts, float scale = 1, int page = 0, int count = 0)
    {
        var key = new PrepareKey(fonts, doc.DefaultDirection, doc.FontScheme, scale, page, count, para.Format,
            para.Runs.Select(r => r.Text).ToArray(), para.Runs.Select(r => r.Format).ToArray());
        if (prepared.TryGetValue(para, out var hit) && hit.Item1.Matches(key)) return hit.Item2;
        var result = PrepareUncached(doc, para, fonts, scale, page, count);
        prepared.AddOrUpdate(para, Tuple.Create(key, result));
        return result;
    }

    static Prepared PrepareUncached(Publication doc, Paragraph para, FontCache fonts, float scale, int page, int count)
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
                size = (float)(complex ? f.ComplexScriptSizePoints : f.SizePoints) * (f.Superscript != 0 ? SuperscriptScale : 1) * scale;
            }
            prevTf = tf;
            var last = segments.Count > 0 ? segments[^1] : null;
            if (last is not null && ReferenceEquals(last.Format, f) && last.Rtl == levels[i] && last.Typeface == tf && last.Size == size
                && !StoryText.IsField(text[i]) && !StoryText.IsField(text[last.Start]))
                last.Length++;
            else
            {
                using var font = new SKFont(tf, size);
                var m = font.Metrics;
                segments.Add(new Segment
                {
                    Start = i, Length = 1, Typeface = tf, Size = size, Format = f, Rtl = levels[i],
                    Ascent = -m.Ascent, Descent = m.Descent, Gap = m.Leading,
                    BaselineShift = (f.Superscript > 0 ? -(float)(f.ComplexScriptSizePoints * f.Superscript) : f.Superscript < 0 ? (float)(f.SizePoints * -f.Superscript) : 0) * scale,
                    Language = f.Language,
                    Tracking = (float)f.TrackingPoints * scale,
                    ScaleX = f.ScalingPercent is > 0 and not 100 ? (float)(f.ScalingPercent / 100) : 1,
                });
            }
            segOf[i] = segments.Count - 1;
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length) { segOf[i + 1] = segments.Count - 1; segments[^1].Length++; i++; }
        }

        var advance = new float[text.Length];
        foreach (var s in segments)
        {
            var piece = text.Substring(s.Start, s.Length);
            var shaped = ShapePiece(fonts, s, null, piece, s.Rtl, page, count);
            if (piece.Length == 1 && StoryText.IsField(piece[0])) { advance[s.Start] = shaped.Advance; continue; }
            for (int g = 0; g < shaped.Glyphs.Length; g++)
                advance[s.Start + shaped.CharIndex[g]] += shaped.PenAdvances[g]; // a cluster's width goes to its first character
        }

        var p = new Prepared { Text = text, Rtl = rtl, Format = para.Format, Segments = segments, Advance = advance, SegmentOf = segOf, Page = page, PageCount = count };
        if (text.Length == 0)
        {
            var f = para.Runs.FirstOrDefault()?.Format ?? EditorActions.DefaultCharacterFormat(doc);
            var tf = rtl ? fonts.Resolve(f.ComplexScriptFont, f.ComplexScriptBold, f.ComplexScriptItalic, true) : fonts.Resolve(f.LatinFont, f.Bold, f.Italic, false);
            using var font = new SKFont(tf, (float)(rtl ? f.ComplexScriptSizePoints : f.SizePoints) * scale);
            p.EmptyAscent = -font.Metrics.Ascent; p.EmptyDescent = font.Metrics.Descent; p.EmptyGap = font.Metrics.Leading;
        }
        return p;
    }

    // ---------------------------------------------------------------- line breaking

    static bool IsSpace(char c) => c is ' ' or ' ' or ' ' or '　';

    /// <summary>Greedy break: the longest prefix from <paramref name="start"/> that fits (trailing spaces don't count).</summary>
    static int BreakLine(Prepared p, int start, float avail, out bool forced)
    {
        forced = false;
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
                forced = true;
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

        var shaped = pieces.Select(x => (x.Seg, Shaped: ShapePiece(fonts, x.Seg, p, p.Text[x.Start..x.End], x.Rtl, p.Page, p.PageCount), x.Start,
            Field: x.End - x.Start == 1 && StoryText.IsField(p.Text[x.Start]))).ToList();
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
        foreach (var (seg, sh, pieceStart, field) in shaped)
        {
            // Character boxes: each cluster spans its glyphs' advances (plus justification space).
            if (field) boxes[pieceStart - start] = new CharBox(x + shift, x + shift + sh.Advance, seg.Rtl);
            else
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
