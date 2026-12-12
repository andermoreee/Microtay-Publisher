using System.Text;
using Microtay.Document;
using Microtay.History;

namespace Microtay.Editor;

/// <summary>
/// Find and replace options. Special codes, as in Office: ^t tab, ^l line break, ^^ a caret; in the replacement
/// also ^p a new paragraph. A match never crosses a paragraph end.
/// </summary>
public sealed record FindOptions(string Text)
{
    public string Replacement { get; init; } = "";
    public bool MatchCase { get; init; }
    public bool WholeWord { get; init; }
    /// <summary>Hebrew points (niqqud) and cantillation marks are skipped, so "שלום" also finds "שָׁלוֹם".</summary>
    public bool IgnoreNiqqud { get; init; } = true;
    public bool Backward { get; init; }
}

/// <summary>A match: the story, the shape that shows it, the page, and the range.</summary>
public sealed record FindMatch(int PageIndex, Shape Host, ObjectId StoryId, TextPosition From, TextPosition To);

/// <summary>Find, replace and replace all over every text box, shape text and table cell of the publication's pages, in page order.</summary>
public static class FindReplace
{
    /// <summary>Every story on the pages once, in reading order, with the shape to edit it in.</summary>
    public static IEnumerable<(int Page, Shape Host, ObjectId Story)> Stories(Publication doc)
    {
        var seen = new HashSet<ObjectId>();
        for (int p = 0; p < doc.Pages.Count; p++)
            foreach (var x in Walk(doc.Pages[p].Shapes))
                if (doc.Stories.ContainsKey(x.Story) && seen.Add(x.Story)) yield return (p, x.Host, x.Story);

        static IEnumerable<(Shape Host, ObjectId Story)> Walk(IEnumerable<Shape> shapes)
        {
            foreach (var sh in shapes)
                switch (sh)
                {
                    case GroupShape g: foreach (var x in Walk(g.Children)) yield return x; break;
                    case TableShape t: foreach (var row in t.Cells) foreach (var c in row) yield return (t, c.StoryId); break;
                    default: if (TextEditor.StoryOf(sh) is { } id) yield return (sh, id); break;
                }
        }
    }

    public static bool IsNiqqud(char c) => c is >= '֑' and <= 'ׇ' and not '־' and not '׀' and not '׃' and not '׆';

    static string Decode(string s, bool replacement)
    {
        var b = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] != '^' || i + 1 >= s.Length) { b.Append(s[i]); continue; }
            switch (s[++i])
            {
                case 't': b.Append('\t'); break;
                case 'l': b.Append(StoryText.LineBreak); break;
                case 'p' when replacement: b.Append('\n'); break;
                case '^': b.Append('^'); break;
                default: b.Append('^').Append(s[i]); break;
            }
        }
        return b.ToString();
    }

    /// <summary>The matches in one paragraph's text, as (start, end) offsets.</summary>
    public static List<(int From, int To)> MatchesIn(string text, FindOptions o)
    {
        var result = new List<(int, int)>();
        var needle = Fold(Decode(o.Text, false), o, null);
        if (needle.Length == 0) return result;
        var map = new List<int>();
        var hay = Fold(text, o, map);
        for (int i = hay.IndexOf(needle, StringComparison.Ordinal); i >= 0; i = hay.IndexOf(needle, i + 1, StringComparison.Ordinal))
        {
            int from = map[i], to = map[i + needle.Length - 1] + 1;
            if (o.IgnoreNiqqud) while (to < text.Length && IsNiqqud(text[to])) to++; // the last letter's points belong to it
            if (o.WholeWord && (IsWordChar(text, from - 1) || IsWordChar(text, to))) continue;
            if (result.Count > 0 && from < result[^1].Item2) continue;
            result.Add((from, to));
        }
        return result;
    }

    static bool IsWordChar(string t, int i) => i >= 0 && i < t.Length && (char.IsLetterOrDigit(t[i]) || IsNiqqud(t[i]) || t[i] is '\'' or '"' or '׳' or '״' && i > 0 && i + 1 < t.Length && char.IsLetter(t[i - 1]) && char.IsLetter(t[i + 1]));

    static string Fold(string s, FindOptions o, List<int>? map)
    {
        var b = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            if (o.IgnoreNiqqud && IsNiqqud(s[i])) continue;
            b.Append(o.MatchCase ? s[i] : char.ToLowerInvariant(s[i]));
            map?.Add(i);
        }
        return b.ToString();
    }

    /// <summary>
    /// The next match after the caret (or before it, searching backward), going on through the following stories
    /// and pages and wrapping around to the start. Starts at the active page when no text is being edited.
    /// </summary>
    public static FindMatch? FindNext(EditorSession s, FindOptions o)
    {
        var stories = Stories(s.Document).ToList();
        if (stories.Count == 0 || Decode(o.Text, false).Length == 0) return null;
        int start; TextPosition at;
        if (s.TextEdit is { } e && stories.FindIndex(x => x.Story == e.StoryId) is var k and >= 0)
            (start, at) = (k, o.Backward ? e.From : e.To);
        else
        {
            start = stories.FindIndex(x => x.Page >= s.ActivePageIndex);
            if (start < 0) start = 0;
            if (o.Backward) start = (start - 1 + stories.Count) % stories.Count;
            at = o.Backward ? new TextPosition(int.MaxValue, int.MaxValue) : StoryText.Start;
        }
        for (int step = 0; step <= stories.Count; step++)
        {
            int i = o.Backward ? ((start - step) % stories.Count + stories.Count) % stories.Count : (start + step) % stories.Count;
            var (page, host, id) = stories[i];
            var story = s.Document.Stories[id];
            var all = new List<(TextPosition, TextPosition)>();
            for (int p = 0; p < story.Paragraphs.Count; p++)
                foreach (var (f, t) in MatchesIn(story.Paragraphs[p].PlainText, o)) all.Add((new(p, f), new(p, t)));
            (TextPosition, TextPosition)? hit;
            if (step == 0) hit = o.Backward ? all.LastOrDefault(m => m.Item2 <= at) : all.FirstOrDefault(m => m.Item1 >= at);
            else if (step == stories.Count) hit = o.Backward ? all.LastOrDefault(m => m.Item1 >= at) : all.FirstOrDefault(m => m.Item2 <= at); // wrapped back to the start story
            else hit = o.Backward ? all.LastOrDefault() : all.FirstOrDefault();
            if (hit is { } h && h != default) return new FindMatch(page, host, id, h.Item1, h.Item2);
        }
        return null;
    }

    /// <summary>Shows a match: goes to its page and selects it in text editing.</summary>
    public static void Show(EditorSession s, FindMatch m)
    {
        if (s.TextEdit is { } e && e.StoryId != m.StoryId) TextEditor.End(s);
        if (s.ActivePageIndex != m.PageIndex) s.ActivePageIndex = m.PageIndex;
        if (s.TextEdit is null) TextEditor.Begin(s, m.Host, m.StoryId, m.From);
        TextEditor.Select(s, m.From, m.To);
    }

    public static bool Next(EditorSession s, FindOptions o)
    {
        s.LastFind = o;
        if (FindNext(s, o) is not { } m) return false;
        Show(s, m);
        return true;
    }

    /// <summary>Replaces the selected match (when the selection is one) and finds the next one. Returns whether a next match was found.</summary>
    public static bool ReplaceNext(EditorSession s, FindOptions o)
    {
        s.LastFind = o;
        if (s.TextEdit is { HasRange: true } e && e.From.Paragraph == e.To.Paragraph)
        {
            var text = s.Document.Stories[e.StoryId].Paragraphs[e.From.Paragraph].PlainText;
            if (MatchesIn(text, o).Contains((e.From.Offset, e.To.Offset)))
            {
                var (storyId, from, to) = (e.StoryId, e.From, e.To);
                var repl = Decode(o.Replacement, true);
                TextPosition end = from;
                s.History.SealLast();
                s.Execute(new StoryEditCommand(storyId, "החלפה", st =>
                {
                    var format = StoryText.FormatsIn(st, from, to).First();
                    var at = StoryText.Delete(st, from, to);
                    end = repl.Length > 0 ? StoryText.Insert(st, at, repl, format) : at;
                }));
                s.History.SealLast();
                TextEditor.Select(s, end, end);
            }
        }
        return Next(s, o);
    }

    /// <summary>Replaces every match in the publication as one undo step. Returns the number replaced.</summary>
    public static int ReplaceAll(EditorSession s, FindOptions o)
    {
        s.LastFind = o;
        var repl = Decode(o.Replacement, true);
        int count = 0;
        TextEditor.End(s);
        using (s.History.BeginTransaction("החלפת הכול"))
            foreach (var (_, _, id) in Stories(s.Document).ToList())
            {
                var story = s.Document.Stories[id];
                var found = Enumerable.Range(0, story.Paragraphs.Count).Select(p => (p, MatchesIn(story.Paragraphs[p].PlainText, o))).Where(x => x.Item2.Count > 0).ToList();
                if (found.Count == 0) continue;
                count += found.Sum(x => x.Item2.Count);
                s.Execute(new StoryEditCommand(id, "החלפת הכול", st =>
                {
                    // From the end, so that earlier positions stay valid even when ^p splits a paragraph.
                    foreach (var (p, ms) in Enumerable.Reverse(found))
                        for (int i = ms.Count - 1; i >= 0; i--)
                        {
                            TextPosition a = new(p, ms[i].From), b = new(p, ms[i].To);
                            var format = StoryText.FormatsIn(st, a, b).First();
                            var at = StoryText.Delete(st, a, b);
                            if (repl.Length > 0) StoryText.Insert(st, at, repl, format);
                        }
                }));
            }
        s.History.SealLast();
        s.OnChanged();
        return count;
    }

    // ---------------------------------------------------------------- the dialog

    /// <summary>
    /// The Find (or Replace) dialog. It stays up between searches: each button does its work and the dialog comes
    /// back with the same values, until Cancel. (Publisher shows a task pane; Microtay uses a dialog.)
    /// </summary>
    public static void ShowDialog(EditorApp a, bool replace)
    {
        var s = a.Session;
        var last = s.LastFind ?? new FindOptions(s.TextEdit is { HasRange: true } e && e.From.Paragraph == e.To.Paragraph ? TextEditor.SelectedText(s) : "");
        if (s.TextEdit is { HasRange: true } e2 && e2.From.Paragraph == e2.To.Paragraph && s.LastFind is not null) last = last with { Text = TextEditor.SelectedText(s) };
        string status = "";
        while (true)
        {
            var fields = new List<FormField> { FormField.Text("find", "חיפוש:", last.Text) };
            if (replace) fields.Add(FormField.Text("replace", "החלפה ב:", last.Replacement));
            fields.Add(FormField.Check("case", "התאמת רישיות", last.MatchCase));
            fields.Add(FormField.Check("word", "מילים שלמות בלבד", last.WholeWord));
            fields.Add(FormField.Check("niqqud", "התעלמות מניקוד", last.IgnoreNiqqud));
            fields.Add(FormField.Choice("dir", "כיוון החיפוש", last.Backward ? "up" : "down", [new("down", "קדימה"), new("up", "אחורה")]));
            fields.Add(FormField.Note("קודים מיוחדים: ^t טאב, ^l שבירת שורה" + (replace ? ", ^p פסקה חדשה (בהחלפה)" : "")));
            if (status.Length > 0) fields.Add(FormField.Note(status));
            List<FormButton> buttons = replace
                ? [new("next", "חיפוש הבא"), new("replace", "החלפה"), new("all", "החלפת הכול")]
                : [new("next", "חיפוש הבא")];
            if (a.Host.ShowForm(replace ? "חיפוש והחלפה" : "חיפוש", fields, buttons) is not { } r) return;
            last = new FindOptions(r.Get("find"))
            {
                Replacement = r.Get("replace"), MatchCase = r.Check("case"), WholeWord = r.Check("word"),
                IgnoreNiqqud = r.Check("niqqud"), Backward = r.Get("dir") == "up",
            };
            s.LastFind = last;
            if (last.Text.Length == 0) { status = "יש להקליד טקסט לחיפוש."; continue; }
            status = r.Button switch
            {
                "replace" => ReplaceNext(s, last) ? "" : "אין מופעים נוספים.",
                "all" => ReplaceAll(s, last) is var n and > 0 ? $"הוחלפו {n} מופעים." : "הטקסט לא נמצא.",
                _ => Next(s, last) ? "" : "הטקסט לא נמצא.",
            };
        }
    }
}
