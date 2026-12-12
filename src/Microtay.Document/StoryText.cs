namespace Microtay.Document;

/// <summary>A place in a story's text: paragraph index and character offset (UTF-16) within the paragraph.</summary>
public readonly record struct TextPosition(int Paragraph, int Offset) : IComparable<TextPosition>
{
    public int CompareTo(TextPosition other) => Paragraph != other.Paragraph ? Paragraph.CompareTo(other.Paragraph) : Offset.CompareTo(other.Offset);
    public static bool operator <(TextPosition a, TextPosition b) => a.CompareTo(b) < 0;
    public static bool operator >(TextPosition a, TextPosition b) => a.CompareTo(b) > 0;
    public static bool operator <=(TextPosition a, TextPosition b) => a.CompareTo(b) <= 0;
    public static bool operator >=(TextPosition a, TextPosition b) => a.CompareTo(b) >= 0;
    public static TextPosition Min(TextPosition a, TextPosition b) => a <= b ? a : b;
    public static TextPosition Max(TextPosition a, TextPosition b) => a >= b ? a : b;
}

/// <summary>
/// Text operations on a story: insert, delete and format ranges, keeping runs normalised (adjacent runs with equal
/// formats merged; an empty paragraph keeps one empty run so its format survives). "\n" in inserted text starts a
/// new paragraph; U+2028 is a line break inside a paragraph.
/// </summary>
public static class StoryText
{
    /// <summary>
    /// Field characters: shown as the number of the page the text is on, or the number of pages. They are Unicode
    /// noncharacters (U+FDD0, U+FDD1), which are reserved for internal use and never occur in interchanged text.
    /// </summary>
    public const char PageNumberField = '\uFDD0', PageCountField = '\uFDD1';
    public static bool IsField(char c) => c is PageNumberField or PageCountField;

    public const char LineBreak = '\u2028';

    public static TextPosition Start => new(0, 0);
    public static TextPosition End(Story s) => s.Paragraphs.Count == 0 ? Start : new(s.Paragraphs.Count - 1, Length(s.Paragraphs[^1]));
    public static int Length(Paragraph p) => p.Runs.Sum(r => r.Text.Length);

    /// <summary>Clamps a position into the story (after an undo, for example).</summary>
    public static TextPosition Clamp(Story s, TextPosition p)
    {
        if (s.Paragraphs.Count == 0) return Start;
        int para = Math.Clamp(p.Paragraph, 0, s.Paragraphs.Count - 1);
        return new(para, Math.Clamp(p.Offset, 0, Length(s.Paragraphs[para])));
    }

    /// <summary>Format for text typed at <paramref name="pos"/>: the character before it, else the one after, else the paragraph's empty run.</summary>
    public static CharacterFormat? FormatAt(Story s, TextPosition pos)
    {
        if (s.Paragraphs.Count == 0) return null;
        var p = s.Paragraphs[Math.Clamp(pos.Paragraph, 0, s.Paragraphs.Count - 1)];
        int o = 0;
        TextRun? last = null;
        foreach (var r in p.Runs)
        {
            if (pos.Offset > o && pos.Offset <= o + r.Text.Length) return r.Format;
            if (pos.Offset == 0 && r.Text.Length > 0) return r.Format;
            o += r.Text.Length;
            last = r;
        }
        return last?.Format;
    }

    /// <summary>Formats of every run touched by the range (the format at the caret when the range is empty).</summary>
    public static IEnumerable<CharacterFormat> FormatsIn(Story s, TextPosition a, TextPosition b)
    {
        var (from, to) = (TextPosition.Min(a, b), TextPosition.Max(a, b));
        if (from == to)
        {
            if (FormatAt(s, from) is { } f) yield return f;
            yield break;
        }
        for (int pi = from.Paragraph; pi <= to.Paragraph && pi < s.Paragraphs.Count; pi++)
        {
            int start = pi == from.Paragraph ? from.Offset : 0;
            int end = pi == to.Paragraph ? to.Offset : int.MaxValue;
            int o = 0;
            foreach (var r in s.Paragraphs[pi].Runs)
            {
                int rs = o, re = o + r.Text.Length;
                o = re;
                if (re > start && rs < end) yield return r.Format;
                else if (r.Text.Length == 0 && start == 0 && end > 0) yield return r.Format;
            }
        }
    }

    public static string GetText(Story s, TextPosition a, TextPosition b)
    {
        var (from, to) = (TextPosition.Min(a, b), TextPosition.Max(a, b));
        var parts = new List<string>();
        for (int pi = from.Paragraph; pi <= to.Paragraph && pi < s.Paragraphs.Count; pi++)
        {
            var t = s.Paragraphs[pi].PlainText;
            int start = pi == from.Paragraph ? Math.Min(from.Offset, t.Length) : 0;
            int end = pi == to.Paragraph ? Math.Min(to.Offset, t.Length) : t.Length;
            parts.Add(t[start..Math.Max(start, end)]);
        }
        return string.Join("\n", parts);
    }

    /// <summary>Splits the run containing <paramref name="offset"/> so a run boundary falls there. Returns the index of the first run at or after it.</summary>
    static int SplitAt(Paragraph p, int offset)
    {
        int o = 0;
        for (int i = 0; i < p.Runs.Count; i++)
        {
            var r = p.Runs[i];
            if (offset == o) return i;
            if (offset < o + r.Text.Length)
            {
                int k = offset - o;
                p.Runs.Insert(i + 1, new TextRun(r.Text[k..], r.Format));
                r.Text = r.Text[..k];
                return i + 1;
            }
            o += r.Text.Length;
        }
        return p.Runs.Count;
    }

    /// <summary>Merges neighbouring runs with equal formats and drops empty runs, keeping one run in an empty paragraph.</summary>
    public static void Normalize(Paragraph p, CharacterFormat? emptyFormat = null)
    {
        var fallback = emptyFormat ?? p.Runs.FirstOrDefault()?.Format;
        for (int i = p.Runs.Count - 1; i >= 0; i--)
            if (p.Runs[i].Text.Length == 0) p.Runs.RemoveAt(i);
        for (int i = p.Runs.Count - 1; i > 0; i--)
            if (p.Runs[i].Format == p.Runs[i - 1].Format) { p.Runs[i - 1].Text += p.Runs[i].Text; p.Runs.RemoveAt(i); }
        if (p.Runs.Count == 0 && fallback is not null) p.Runs.Add(new TextRun("", fallback));
    }

    /// <summary>Inserts text ("\n" = new paragraph) with the given format. Returns the position after the inserted text.</summary>
    public static TextPosition Insert(Story s, TextPosition pos, string text, CharacterFormat format)
    {
        if (s.Paragraphs.Count == 0) s.Paragraphs.Add(new Paragraph());
        pos = Clamp(s, pos);
        text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = text.Split('\n');
        var para = s.Paragraphs[pos.Paragraph];
        int idx = SplitAt(para, pos.Offset);
        // The tail of the paragraph after the caret moves to the last new paragraph.
        var tail = para.Runs.Skip(idx).ToList();
        para.Runs.RemoveRange(idx, para.Runs.Count - idx);
        if (lines[0].Length > 0) para.Runs.Add(new TextRun(lines[0], format));
        Normalize(para, format);
        var current = para;
        for (int i = 1; i < lines.Length; i++)
        {
            var np = new Paragraph(current.Format);
            if (lines[i].Length > 0) np.Runs.Add(new TextRun(lines[i], format));
            s.Paragraphs.Insert(pos.Paragraph + i, np);
            Normalize(np, format);
            current = np;
        }
        int endOffset = Length(current);
        current.Runs.AddRange(tail);
        Normalize(current, format);
        return new TextPosition(pos.Paragraph + lines.Length - 1, endOffset);
    }

    /// <summary>Deletes the range, joining paragraphs; the first paragraph keeps its paragraph format.</summary>
    public static TextPosition Delete(Story s, TextPosition a, TextPosition b)
    {
        var (from, to) = (Clamp(s, TextPosition.Min(a, b)), Clamp(s, TextPosition.Max(a, b)));
        if (from == to) return from;
        var first = s.Paragraphs[from.Paragraph];
        var keepFormat = FormatAt(s, from);
        var last = s.Paragraphs[to.Paragraph];
        int lastIdx = SplitAt(last, to.Offset);
        var tail = last.Runs.Skip(lastIdx).ToList();
        int firstIdx = SplitAt(first, from.Offset);
        first.Runs.RemoveRange(firstIdx, first.Runs.Count - firstIdx);
        if (to.Paragraph > from.Paragraph) s.Paragraphs.RemoveRange(from.Paragraph + 1, to.Paragraph - from.Paragraph);
        first.Runs.AddRange(tail);
        Normalize(first, keepFormat);
        return from;
    }

    /// <summary>Applies a character format change to the range.</summary>
    public static void Format(Story s, TextPosition a, TextPosition b, Func<CharacterFormat, CharacterFormat> change)
    {
        var (from, to) = (Clamp(s, TextPosition.Min(a, b)), Clamp(s, TextPosition.Max(a, b)));
        for (int pi = from.Paragraph; pi <= to.Paragraph; pi++)
        {
            var p = s.Paragraphs[pi];
            int len = Length(p);
            int start = pi == from.Paragraph ? from.Offset : 0;
            int end = pi == to.Paragraph ? to.Offset : len;
            if (len == 0)
            {
                // An empty paragraph inside the range takes the format, so text typed there later gets it.
                if (from != to) foreach (var r in p.Runs) r.Format = change(r.Format);
                continue;
            }
            if (end <= start) continue;
            int i0 = SplitAt(p, start), i1 = SplitAt(p, end);
            for (int i = i0; i < i1; i++) p.Runs[i].Format = change(p.Runs[i].Format);
            Normalize(p);
        }
    }

    // ------------------------------------------------------------- word and character boundaries

    static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.NonSpacingMark
        or System.Globalization.UnicodeCategory.SpacingCombiningMark || c is '\'' or '"' or '׳' or '״' or '_';

    static bool IsMark(char c) => char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.NonSpacingMark
        or System.Globalization.UnicodeCategory.EnclosingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark;

    /// <summary>Next caret stop after <paramref name="pos"/>: skips combining marks (niqqud) and surrogate pairs; crosses paragraph ends.</summary>
    public static TextPosition NextChar(Story s, TextPosition pos)
    {
        pos = Clamp(s, pos);
        var t = s.Paragraphs.Count == 0 ? "" : s.Paragraphs[pos.Paragraph].PlainText;
        if (pos.Offset >= t.Length)
            return pos.Paragraph + 1 < s.Paragraphs.Count ? new(pos.Paragraph + 1, 0) : pos;
        int o = pos.Offset + (char.IsHighSurrogate(t[pos.Offset]) && pos.Offset + 1 < t.Length ? 2 : 1);
        while (o < t.Length && IsMark(t[o])) o++;
        return pos with { Offset = o };
    }

    public static TextPosition PreviousChar(Story s, TextPosition pos)
    {
        pos = Clamp(s, pos);
        if (pos.Offset == 0)
            return pos.Paragraph > 0 ? new(pos.Paragraph - 1, Length(s.Paragraphs[pos.Paragraph - 1])) : pos;
        var t = s.Paragraphs[pos.Paragraph].PlainText;
        int o = pos.Offset - 1;
        while (o > 0 && (IsMark(t[o]) || char.IsLowSurrogate(t[o]))) o--;
        return pos with { Offset = o };
    }

    /// <summary>Start of the next word (Ctrl+arrow forward).</summary>
    public static TextPosition NextWord(Story s, TextPosition pos)
    {
        pos = Clamp(s, pos);
        var t = s.Paragraphs.Count == 0 ? "" : s.Paragraphs[pos.Paragraph].PlainText;
        if (pos.Offset >= t.Length) return NextChar(s, pos);
        int o = pos.Offset;
        if (IsWordChar(t[o])) while (o < t.Length && IsWordChar(t[o])) o++;
        else if (!char.IsWhiteSpace(t[o])) o++;
        while (o < t.Length && char.IsWhiteSpace(t[o]) && t[o] != LineBreak) o++;
        return pos with { Offset = o };
    }

    /// <summary>Start of the current or previous word (Ctrl+arrow backward).</summary>
    public static TextPosition PreviousWord(Story s, TextPosition pos)
    {
        pos = Clamp(s, pos);
        if (pos.Offset == 0) return PreviousChar(s, pos);
        var t = s.Paragraphs[pos.Paragraph].PlainText;
        int o = pos.Offset;
        while (o > 0 && char.IsWhiteSpace(t[o - 1]) && t[o - 1] != LineBreak) o--;
        if (o > 0 && IsWordChar(t[o - 1])) while (o > 0 && IsWordChar(t[o - 1])) o--;
        else if (o > 0 && o == pos.Offset) o--;
        return pos with { Offset = o };
    }

    /// <summary>The word around a position (double-click).</summary>
    public static (TextPosition From, TextPosition To) WordAt(Story s, TextPosition pos)
    {
        pos = Clamp(s, pos);
        var t = s.Paragraphs.Count == 0 ? "" : s.Paragraphs[pos.Paragraph].PlainText;
        if (t.Length == 0) return (pos, pos);
        int o = Math.Min(pos.Offset, t.Length - 1);
        if (!IsWordChar(t[o]) && o > 0 && IsWordChar(t[o - 1])) o--;
        if (!IsWordChar(t[o])) return (pos with { Offset = o }, pos with { Offset = o + 1 });
        int a = o, b = o;
        while (a > 0 && IsWordChar(t[a - 1])) a--;
        while (b < t.Length && IsWordChar(t[b])) b++;
        while (b < t.Length && t[b] == ' ') b++; // like Word, the trailing space belongs to the word
        return (pos with { Offset = a }, pos with { Offset = b });
    }
}
