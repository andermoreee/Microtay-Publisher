using Microtay.Document;
using Microtay.Editor;

namespace Microtay.Rendering;

/// <summary>
/// <see cref="ITextGeometry"/> over the renderer's text layout: caret positions, hit testing, line navigation and
/// selection highlight. Layout is refreshed from the session's history version before every query.
/// </summary>
public sealed class TextGeometry(PageRenderer pages, EditorSession session) : ITextGeometry
{
    const float EndOfParagraphMark = 4; // points: highlight width for a selected paragraph end

    IReadOnlyList<(Shape Host, FrameText Text)> Layout(ObjectId storyId)
    {
        pages.Sync(session.History.Version);
        return pages.StoryLayout(storyId);
    }

    public Emu FitHeight(TextFrame frame)
    {
        pages.Sync(session.History.Version);
        return pages.FitHeight(frame);
    }

    static Emu E(float pt) => new((long)Math.Round(pt * PageRenderer.EmuPerPoint));
    static float P(Emu e) => PageRenderer.Pt(e);

    /// <summary>All lines of the story in reading order, with their host shape.</summary>
    List<(Shape Host, TextLine Line)> Lines(ObjectId storyId) =>
        Layout(storyId).SelectMany(h => h.Text.TextLines.Select(l => (h.Host, l))).ToList();

    /// <summary>Index of the line that shows the caret at <paramref name="pos"/>; -1 if it is not laid out.</summary>
    static int LineOf(List<(Shape Host, TextLine Line)> lines, TextPosition pos)
    {
        for (int i = 0; i < lines.Count; i++)
        {
            var l = lines[i].Line;
            if (l.Paragraph != pos.Paragraph) continue;
            if (pos.Offset >= l.Start && pos.Offset < l.End) return i;
            // The end of a wrapped line belongs to the next line; the end of the paragraph to its last line.
            if (pos.Offset == l.End && (l.LastOfParagraph || l.End == l.Start)) return i;
        }
        return -1;
    }

    static float CaretX(TextLine l, int offset)
    {
        int n = l.End - l.Start;
        if (n == 0) return l.EmptyCaretX;
        if (offset < l.End)
        {
            var b = l.Boxes[offset - l.Start];
            return b.Rtl ? b.X1 : b.X0; // leading edge
        }
        var last = l.Boxes[n - 1];
        return last.Rtl ? last.X0 : last.X1; // trailing edge of the last character
    }

    public CaretGeometry? Caret(ObjectId storyId, TextPosition pos)
    {
        var lines = Lines(storyId);
        int i = LineOf(lines, pos);
        if (i < 0) return null;
        var (host, l) = lines[i];
        return new CaretGeometry(host.Id, E(CaretX(l, pos.Offset)), E(l.Top), E(l.Bottom), l.Rtl);
    }

    /// <summary>The offset in a line nearest to x (page points, unrotated).</summary>
    static int OffsetAt(TextLine l, float x)
    {
        int n = l.End - l.Start;
        if (n == 0) return l.Start;
        // Characters whose box contains x; clusters (letter + niqqud) count as one.
        for (int k = 0; k < n; k++)
        {
            var b = l.Boxes[k];
            if (b.X1 <= b.X0 || x < b.X0 || x > b.X1) continue;
            int ce = k + 1;
            while (ce < n && l.Boxes[ce] == b) ce++;
            float mid = (b.X0 + b.X1) / 2;
            bool before = b.Rtl ? x >= mid : x < mid;
            return l.Start + (before ? k : ce);
        }
        // Outside the text: the side the paragraph starts on gives the line start, the other side its end.
        var visible = l.Boxes.Where(b => b.X1 > b.X0).ToList();
        if (visible.Count == 0) return l.Start;
        float left = visible.Min(b => b.X0), right = visible.Max(b => b.X1);
        bool atStartSide = l.Rtl ? x > right : x < left;
        if (atStartSide) return l.Start;
        return VisualEnd(l);
    }

    /// <summary>The line's end for the caret: before a trailing space or line break of a wrapped line, so the caret stays on it.</summary>
    static int VisualEnd(TextLine l)
    {
        if (l.LastOfParagraph || l.End == l.Start) return l.End;
        return l.End - 1;
    }

    public TextPosition? HitTest(ObjectId storyId, ObjectId hostId, Emu pageX, Emu pageY)
    {
        var lines = Lines(storyId).Where(x => x.Host.Id == hostId).ToList();
        if (lines.Count == 0) return null;
        var host = lines[0].Host;
        var (ux, uy) = (pageX, pageY);
        var rotation = ShapeOps.TextRotation(host);
        if (rotation != 0)
        {
            var (rx, ry) = CanvasInteraction.RotatePoint(pageX.Value, pageY.Value, host.Bounds.CenterX.Value, host.Bounds.CenterY.Value, -rotation);
            (ux, uy) = (new Emu((long)Math.Round(rx)), new Emu((long)Math.Round(ry)));
        }
        float x = P(ux), y = P(uy);
        // Prefer lines of the column under x; then the line under y, else the nearest one.
        var inColumn = lines.Where(t => x >= t.Line.Column.Left && x <= t.Line.Column.Right).ToList();
        var pool = inColumn.Count > 0 ? inColumn : lines;
        var best = pool.MinBy(t => y < t.Line.Top ? t.Line.Top - y : y >= t.Line.Bottom ? y - t.Line.Bottom + 0.001f : 0)!.Line;
        return new TextPosition(best.Paragraph, OffsetAt(best, x));
    }

    public TextPosition LineBoundary(ObjectId storyId, TextPosition pos, bool end)
    {
        var lines = Lines(storyId);
        int i = LineOf(lines, pos);
        if (i < 0) return pos;
        var l = lines[i].Line;
        return new TextPosition(l.Paragraph, end ? VisualEnd(l) : l.Start);
    }

    public TextPosition? Vertical(ObjectId storyId, TextPosition pos, int direction, Emu x)
    {
        var lines = Lines(storyId);
        int i = LineOf(lines, pos);
        int j = i + Math.Sign(direction);
        if (i < 0 || j < 0 || j >= lines.Count) return null;
        var l = lines[j].Line;
        return new TextPosition(l.Paragraph, OffsetAt(l, P(x)));
    }

    public IReadOnlyList<(ObjectId HostId, EmuRect Rect)> SelectionRects(ObjectId storyId, TextPosition from, TextPosition to)
    {
        var result = new List<(ObjectId, EmuRect)>();
        if (from == to) return result;
        foreach (var (host, l) in Lines(storyId))
        {
            var lineStart = new TextPosition(l.Paragraph, l.Start);
            var lineEnd = new TextPosition(l.Paragraph, l.End);
            if (lineEnd < from || lineStart >= to) continue;
            int a = Math.Max(l.Start, l.Paragraph == from.Paragraph ? from.Offset : l.Start);
            int b = Math.Min(l.End, l.Paragraph == to.Paragraph ? to.Offset : l.End);
            // Merge the boxes of the selected characters into visual intervals.
            var intervals = new List<(float X0, float X1)>();
            for (int k = a; k < b; k++)
            {
                var box = l.Boxes[k - l.Start];
                if (box.X1 <= box.X0) continue;
                intervals.Add((box.X0, box.X1));
            }
            // A selection that runs past the paragraph end shows a small mark after the text.
            bool includesParagraphEnd = l.LastOfParagraph && new TextPosition(l.Paragraph, l.End) < to;
            if (includesParagraphEnd)
            {
                float ex = CaretX(l, l.End);
                intervals.Add(l.Rtl ? (ex - EndOfParagraphMark, ex) : (ex, ex + EndOfParagraphMark));
            }
            foreach (var (x0, x1) in Merge(intervals))
                result.Add((host.Id, new EmuRect(E(x0), E(l.Top), E(x1 - x0), E(l.Bottom - l.Top))));
        }
        return result;
    }

    static IEnumerable<(float X0, float X1)> Merge(List<(float X0, float X1)> intervals)
    {
        if (intervals.Count == 0) yield break;
        intervals.Sort((p, q) => p.X0.CompareTo(q.X0));
        var cur = intervals[0];
        foreach (var iv in intervals.Skip(1))
        {
            if (iv.X0 <= cur.X1 + 0.5f) cur = (cur.X0, Math.Max(cur.X1, iv.X1));
            else { yield return cur; cur = iv; }
        }
        yield return cur;
    }
}
