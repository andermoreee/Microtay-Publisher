using Microtay.Document;
using Microtay.History;

namespace Microtay.Editor;

/// <summary>The caret on screen: a vertical segment in the host shape's unrotated coordinates (page EMU).</summary>
public readonly record struct CaretGeometry(ObjectId HostId, Emu X, Emu Top, Emu Bottom, bool Rtl);

/// <summary>
/// Where laid-out text is (implemented by the renderer, which owns text layout). Coordinates are page EMU in the
/// host shape's unrotated frame unless stated otherwise.
/// </summary>
public interface ITextGeometry
{
    /// <summary>The text position nearest to a page point (in rotated page space) inside a host shape; null if the host shows none of the story.</summary>
    TextPosition? HitTest(ObjectId storyId, ObjectId hostId, Emu pageX, Emu pageY);
    /// <summary>Caret at a position; null if the position is not laid out (overflow text).</summary>
    CaretGeometry? Caret(ObjectId storyId, TextPosition pos);
    /// <summary>Start or end of the line holding the position.</summary>
    TextPosition LineBoundary(ObjectId storyId, TextPosition pos, bool end);
    /// <summary>Position on the line above (direction -1) or below (+1) nearest to x; null if there is no such line.</summary>
    TextPosition? Vertical(ObjectId storyId, TextPosition pos, int direction, Emu x);
    /// <summary>Highlight rectangles of a range, per host shape.</summary>
    IReadOnlyList<(ObjectId HostId, EmuRect Rect)> SelectionRects(ObjectId storyId, TextPosition from, TextPosition to);
    /// <summary>Height a text box needs to show all its text (Grow Text Box to Fit).</summary>
    Emu FitHeight(TextFrame frame);
}

/// <summary>In-place text editing state: which story, which shape shows the caret, caret and selection anchor.</summary>
public sealed class TextEditState(ObjectId storyId, ObjectId hostId)
{
    public ObjectId StoryId { get; } = storyId;
    /// <summary>The shape the editing started in (it stays selected while editing).</summary>
    public ObjectId HostId { get; internal set; } = hostId;
    public TextPosition Anchor { get; internal set; }
    public TextPosition Caret { get; internal set; }
    /// <summary>Format for the next typed text, set by a formatting command with an empty selection.</summary>
    public CharacterFormat? Pending { get; internal set; }
    /// <summary>Horizontal position kept while moving up and down.</summary>
    internal Emu? DesiredX { get; set; }
    /// <summary>Caret position after the last typed character, to merge typing into one undo step.</summary>
    internal TextPosition? TypingEnd { get; set; }

    public bool HasRange => Anchor != Caret;
    internal void ClearPending() => Pending = null;
    public TextPosition From => TextPosition.Min(Anchor, Caret);
    public TextPosition To => TextPosition.Max(Anchor, Caret);
}

public enum TextKey { Left, Right, Up, Down, Home, End, Backspace, Delete, Enter, Escape, Tab }

/// <summary>
/// In-place text editing: caret movement, selection, typing, deleting and clipboard text. Every change is a
/// <see cref="StoryEditCommand"/>, so it can be undone; consecutive typing is one undo step.
/// Left and Right follow the paragraph direction: in a right-to-left paragraph Left moves forward in the text,
/// i.e. the caret moves left on screen over Hebrew (logical caret movement, as Word's default).
/// </summary>
public static class TextEditor
{
    public static bool IsEditing(EditorSession s) => s.TextEdit is not null;

    public static ObjectId? StoryOf(Shape s) => s switch
    {
        TextFrame t => t.StoryId,
        AutoShape { StoryId: { } id } => id,
        _ => null,
    };

    /// <summary>Starts editing the text of a shape, with the caret at <paramref name="at"/> (default: end of the story).</summary>
    public static bool Begin(EditorSession s, Shape host, TextPosition? at = null) =>
        StoryOf(host) is { } storyId && Begin(s, host, storyId, at);

    /// <summary>Starts editing a given story shown by a host shape (a table cell's story in a table).</summary>
    public static bool Begin(EditorSession s, Shape host, ObjectId storyId, TextPosition? at = null)
    {
        if (!s.Document.Stories.TryGetValue(storyId, out var story)) return false;
        if (story.Paragraphs.Count == 0)
            s.Execute(new StoryEditCommand(storyId, "עריכת טקסט", st => st.Paragraphs.Add(new Paragraph { Runs = { new TextRun("", EditorActions.DefaultCharacterFormat(s.Document)) } })));
        var pos = StoryText.Clamp(story, at ?? StoryText.End(story));
        s.History.SealLast();
        s.SetTextEdit(new TextEditState(storyId, host.Id) { Anchor = pos, Caret = pos });
        if (s.Selection.Count != 1 || s.Selection[0] != host.Id) s.Select(host.Id);
        return true;
    }

    public static void End(EditorSession s)
    {
        if (s.TextEdit is null) return;
        s.History.SealLast();
        s.SetTextEdit(null);
    }

    static Story? Story(EditorSession s) => s.TextEdit is { } e && s.Document.Stories.TryGetValue(e.StoryId, out var st) ? st : null;

    /// <summary>Moves the caret; with <paramref name="extend"/> the selection grows from the anchor.</summary>
    public static void MoveTo(EditorSession s, TextPosition pos, bool extend = false, bool keepDesiredX = false)
    {
        if (s.TextEdit is not { } e || Story(s) is not { } story) return;
        pos = StoryText.Clamp(story, pos);
        e.Caret = pos;
        if (!extend) e.Anchor = pos;
        e.Pending = null;
        if (!keepDesiredX) e.DesiredX = null;
        if (e.TypingEnd != pos) { e.TypingEnd = null; s.History.SealLast(); }
        s.OnChanged();
    }

    public static void Select(EditorSession s, TextPosition from, TextPosition to)
    {
        if (s.TextEdit is not { } e || Story(s) is not { } story) return;
        e.Anchor = StoryText.Clamp(story, from);
        e.Caret = StoryText.Clamp(story, to);
        e.Pending = null; e.DesiredX = null; e.TypingEnd = null;
        s.History.SealLast();
        s.OnChanged();
    }

    public static void SelectAll(EditorSession s)
    {
        if (Story(s) is { } story) Select(s, StoryText.Start, StoryText.End(story));
    }

    public static void SelectWord(EditorSession s, TextPosition at)
    {
        if (Story(s) is not { } story) return;
        var (a, b) = StoryText.WordAt(story, at);
        Select(s, a, b);
    }

    public static void SelectParagraph(EditorSession s, TextPosition at)
    {
        if (Story(s) is not { } story) return;
        at = StoryText.Clamp(story, at);
        var end = at.Paragraph + 1 < story.Paragraphs.Count ? new TextPosition(at.Paragraph + 1, 0) : StoryText.End(story);
        Select(s, new TextPosition(at.Paragraph, 0), end);
    }

    public static string SelectedText(EditorSession s) =>
        s.TextEdit is { } e && Story(s) is { } story ? StoryText.GetText(story, e.From, e.To) : "";

    // ------------------------------------------------------------------ typing

    /// <summary>Types text at the caret, replacing the selection. "\n" starts a new paragraph.</summary>
    public static bool Type(EditorSession s, string text)
    {
        if (s.TextEdit is not { } e || Story(s) is not { } story || text.Length == 0) return false;
        text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        var format = e.Pending ?? TypingFormat(story, e.From) ?? EditorActions.DefaultCharacterFormat(s.Document);
        var (from, to) = (e.From, e.To);
        // Plain typing joins the previous typing step (moving the caret seals it); replacing a selection or a new paragraph is its own step.
        string? mergeKey = !e.HasRange && !text.Contains('\n') ? "typing" : null;
        if (mergeKey is null) s.History.SealLast();
        TextPosition end = from;
        s.Execute(new StoryEditCommand(e.StoryId, "הקלדה", st =>
        {
            var at = StoryText.Delete(st, from, to);
            end = StoryText.Insert(st, at, text, format);
        }, mergeKey));
        if (mergeKey is null) s.History.SealLast();
        e.Anchor = e.Caret = end;
        e.TypingEnd = text.Contains('\n') ? null : end;
        e.Pending = null; e.DesiredX = null;
        s.OnChanged();
        return true;
    }

    /// <summary>
    /// The format typed text takes: the text before the caret, except that a link or bookmark goes on only when the
    /// caret is inside it (typing just after a link is plain text, as in Word).
    /// </summary>
    static CharacterFormat? TypingFormat(Story story, TextPosition at)
    {
        var f = StoryText.FormatAt(story, at);
        if (f is null || (f.Hyperlink is null && f.Bookmark is null)) return f;
        var next = StoryText.NextChar(story, at);
        var after = next == at ? null : StoryText.FormatsIn(story, at, next).FirstOrDefault();
        if (after?.Hyperlink != f.Hyperlink) f = f with { Hyperlink = null };
        if (after?.Bookmark != f.Bookmark) f = f with { Bookmark = null };
        return f;
    }

    /// <summary>Pastes plain text (formatted like the text at the caret) as one undo step.</summary>
    public static bool Paste(EditorSession s, string text)
    {
        if (s.TextEdit is null || text.Length == 0) return false;
        s.History.SealLast();
        s.TextEdit.TypingEnd = null;
        bool ok = Type(s, text);
        s.History.SealLast();
        if (s.TextEdit is { } e) e.TypingEnd = null;
        return ok;
    }

    public static bool DeleteSelection(EditorSession s, string description = "מחיקה")
    {
        if (s.TextEdit is not { } e || !e.HasRange) return false;
        var (from, to) = (e.From, e.To);
        s.History.SealLast();
        s.Execute(new StoryEditCommand(e.StoryId, description, st => StoryText.Delete(st, from, to)));
        s.History.SealLast();
        e.Anchor = e.Caret = from;
        e.TypingEnd = null;
        s.OnChanged();
        return true;
    }

    /// <summary>Backspace (forward = false) or Delete (forward = true); with <paramref name="word"/>, a whole word.</summary>
    public static bool Erase(EditorSession s, bool forward, bool word)
    {
        if (s.TextEdit is not { } e || Story(s) is not { } story) return false;
        if (e.HasRange) return DeleteSelection(s);
        var other = forward
            ? (word ? StoryText.NextWord(story, e.Caret) : StoryText.NextChar(story, e.Caret))
            : (word ? StoryText.PreviousWord(story, e.Caret) : PreviousForBackspace(story, e.Caret));
        if (other == e.Caret) return false;
        var (from, to) = (TextPosition.Min(other, e.Caret), TextPosition.Max(other, e.Caret));
        // Consecutive Backspace/Delete presses are one undo step, as in Word.
        s.Execute(new StoryEditCommand(e.StoryId, "מחיקה", st => StoryText.Delete(st, from, to), forward ? "delete" : "backspace"));
        e.Anchor = e.Caret = from;
        e.TypingEnd = from;
        e.DesiredX = null; e.Pending = null;
        s.OnChanged();
        return true;
    }

    /// <summary>Backspace after a letter with niqqud removes the last mark first (one character), like Windows text boxes.</summary>
    static TextPosition PreviousForBackspace(Story story, TextPosition pos)
    {
        if (pos.Offset == 0) return StoryText.PreviousChar(story, pos);
        var t = story.Paragraphs[pos.Paragraph].PlainText;
        int o = pos.Offset - 1;
        if (o > 0 && char.IsLowSurrogate(t[o])) o--;
        return pos with { Offset = o };
    }

    // ------------------------------------------------------------------ keys

    /// <summary>Handles an editing key. Returns false if the key does nothing here.</summary>
    public static bool Key(EditorSession s, TextKey key, bool shift, bool ctrl)
    {
        if (s.TextEdit is not { } e || Story(s) is not { } story) return false;
        var g = s.TextGeometry;
        var para = story.Paragraphs.Count > 0 ? story.Paragraphs[Math.Clamp(e.Caret.Paragraph, 0, story.Paragraphs.Count - 1)] : null;
        bool rtl = para is not null && EditorActions.IsRtl(para, s.Document);
        switch (key)
        {
            case TextKey.Escape:
                End(s);
                return true;
            case TextKey.Enter:
                return Type(s, shift ? StoryText.LineBreak.ToString() : "\n");
            case TextKey.Tab:
                if (s.Document.FindShape(e.HostId)?.Shape is TableShape) return TableActions.NextCell(s, backwards: shift);
                return Type(s, "\t");
            case TextKey.Backspace:
                return Erase(s, forward: false, word: ctrl);
            case TextKey.Delete:
                return Erase(s, forward: true, word: ctrl);
            case TextKey.Left or TextKey.Right:
            {
                bool forward = (key == TextKey.Right) != rtl;
                if (e.HasRange && !shift && !ctrl) { MoveTo(s, forward ? e.To : e.From); return true; }
                var p = forward ? (ctrl ? StoryText.NextWord(story, e.Caret) : StoryText.NextChar(story, e.Caret))
                                : (ctrl ? StoryText.PreviousWord(story, e.Caret) : StoryText.PreviousChar(story, e.Caret));
                MoveTo(s, p, shift);
                return true;
            }
            case TextKey.Home or TextKey.End:
            {
                bool toEnd = key == TextKey.End;
                var p = ctrl ? (toEnd ? StoryText.End(story) : StoryText.Start)
                    : g is not null ? g.LineBoundary(e.StoryId, e.Caret, toEnd)
                    : new TextPosition(e.Caret.Paragraph, toEnd ? StoryText.Length(story.Paragraphs[e.Caret.Paragraph]) : 0);
                MoveTo(s, p, shift);
                return true;
            }
            case TextKey.Up or TextKey.Down:
            {
                int dir = key == TextKey.Up ? -1 : 1;
                if (ctrl)
                {
                    // Ctrl+Up/Down: start of this/previous or next paragraph.
                    int pi = e.Caret.Paragraph;
                    var p = dir < 0 ? new TextPosition(e.Caret.Offset == 0 ? Math.Max(0, pi - 1) : pi, 0)
                                    : pi + 1 < story.Paragraphs.Count ? new TextPosition(pi + 1, 0) : StoryText.End(story);
                    MoveTo(s, p, shift);
                    return true;
                }
                if (g is null) return false;
                var x = e.DesiredX ?? g.Caret(e.StoryId, e.Caret)?.X;
                if (x is null) return false;
                var target = g.Vertical(e.StoryId, e.Caret, dir, x.Value) ?? (dir < 0 ? StoryText.Start : StoryText.End(story));
                MoveTo(s, target, shift, keepDesiredX: true);
                e.DesiredX = x;
                return true;
            }
        }
        return false;
    }

    // ------------------------------------------------------------------ formatting helpers used by EditorActions

    /// <summary>Formats of the selected text, or the format typing would use when the selection is empty.</summary>
    internal static IEnumerable<CharacterFormat> SelectedFormats(EditorSession s)
    {
        if (s.TextEdit is not { } e || Story(s) is not { } story) return [];
        if (!e.HasRange) return [e.Pending ?? StoryText.FormatAt(story, e.Caret) ?? EditorActions.DefaultCharacterFormat(s.Document)];
        return StoryText.FormatsIn(story, e.From, e.To).ToList();
    }

    /// <summary>Paragraphs touched by the selection (the caret's paragraph when it is empty).</summary>
    internal static IEnumerable<Paragraph> SelectedParagraphs(EditorSession s)
    {
        if (s.TextEdit is not { } e || Story(s) is not { } story || story.Paragraphs.Count == 0) return [];
        int a = Math.Clamp(e.From.Paragraph, 0, story.Paragraphs.Count - 1), b = Math.Clamp(e.To.Paragraph, 0, story.Paragraphs.Count - 1);
        return story.Paragraphs.Skip(a).Take(b - a + 1).ToList();
    }

    internal static bool Format(EditorSession s, string description, Func<CharacterFormat, CharacterFormat> change)
    {
        if (s.TextEdit is not { } e || Story(s) is not { } story) return false;
        if (!e.HasRange)
        {
            // No selection: the change applies to what is typed next.
            e.Pending = change(e.Pending ?? StoryText.FormatAt(story, e.Caret) ?? EditorActions.DefaultCharacterFormat(s.Document));
            s.OnChanged();
            return true;
        }
        var (from, to) = (e.From, e.To);
        s.History.SealLast();
        s.Execute(new StoryEditCommand(e.StoryId, description, st => StoryText.Format(st, from, to, change)));
        s.History.SealLast();
        return true;
    }

    /// <summary>Keeps the editing state valid after undo/redo or deletions.</summary>
    internal static void Validate(EditorSession s)
    {
        if (s.TextEdit is not { } e) return;
        if (!s.Document.Stories.TryGetValue(e.StoryId, out var story) || s.Document.FindShape(e.HostId) is null) { s.SetTextEdit(null); return; }
        e.Caret = StoryText.Clamp(story, e.Caret);
        e.Anchor = StoryText.Clamp(story, e.Anchor);
    }
}
