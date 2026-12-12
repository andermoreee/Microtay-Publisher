using Microtay.Document;
using Microtay.Editor;
using Microtay.History;
using Microtay.Rendering;
using SkiaSharp;

namespace Microtay.Tests;

public class StoryTextTests
{
    static readonly CharacterFormat F = new();
    static readonly CharacterFormat B = new() { Bold = true, ComplexScriptBold = true };

    static Story Make(params string[] paragraphs)
    {
        var s = new Story(new ObjectId(1));
        foreach (var p in paragraphs) s.Paragraphs.Add(new Paragraph { Runs = { new TextRun(p, F) } });
        return s;
    }

    [Fact]
    public void InsertSplitsParagraphsAndReturnsTheEnd()
    {
        var s = Make("שלום עולם");
        var end = StoryText.Insert(s, new(0, 4), " רב\nחדש", F);
        Assert.Equal("שלום רב\nחדש עולם", s.PlainText);
        Assert.Equal(new TextPosition(1, 3), end);
    }

    [Fact]
    public void DeleteJoinsParagraphsKeepingTheFirstFormat()
    {
        var s = Make("אחת", "שתיים", "שלוש");
        s.Paragraphs[0].Format = new ParagraphFormat { Alignment = ParagraphAlignment.Center };
        StoryText.Delete(s, new(0, 2), new(2, 1));
        Assert.Equal("אחלוש", s.PlainText);
        Assert.Single(s.Paragraphs);
        Assert.Equal(ParagraphAlignment.Center, s.Paragraphs[0].Format.Alignment);
    }

    [Fact]
    public void FormatSplitsRunsAndNormalises()
    {
        var s = Make("abcdef");
        StoryText.Format(s, new(0, 2), new(0, 4), f => B);
        Assert.Equal(["ab", "cd", "ef"], s.Paragraphs[0].Runs.Select(r => r.Text));
        StoryText.Format(s, new(0, 0), new(0, 6), f => B);
        Assert.Equal("abcdef", Assert.Single(s.Paragraphs[0].Runs).Text);
    }

    [Fact]
    public void EmptyParagraphKeepsItsFormat()
    {
        var s = Make("x");
        s.Paragraphs[0].Runs[0].Format = B;
        StoryText.Delete(s, new(0, 0), new(0, 1));
        Assert.Equal(B, Assert.Single(s.Paragraphs[0].Runs).Format);
        Assert.Equal(B, StoryText.FormatAt(s, new(0, 0)));
    }

    [Fact]
    public void CaretStepsOverNiqqudAsOneCharacter()
    {
        var s = Make("שָׁלוֹם");
        var p1 = StoryText.NextChar(s, new(0, 0));
        Assert.Equal(3, p1.Offset); // ש + qamats + shin dot
        Assert.Equal(new TextPosition(0, 0), StoryText.PreviousChar(s, p1));
    }

    [Fact]
    public void WordBoundaries()
    {
        var s = Make("ספר חדש, מאוד");
        Assert.Equal(4, StoryText.NextWord(s, new(0, 0)).Offset);
        Assert.Equal(4, StoryText.PreviousWord(s, new(0, 6)).Offset);
        var (a, b) = StoryText.WordAt(s, new(0, 5));
        Assert.Equal((4, 7), (a.Offset, b.Offset));
    }
}

public class StoryEditCommandTests
{
    [Fact]
    public void UndoRestoresTheSameParagraphObjects()
    {
        var doc = new Publication(); doc.AddPage();
        var story = doc.NewStory();
        story.Paragraphs.Add(new Paragraph { Runs = { new TextRun("אחת", new()) } });
        var original = story.Paragraphs[0];
        var h = new HistoryStack(doc);
        h.Execute(new StoryEditCommand(story.Id, "x", st => StoryText.Insert(st, new(0, 3), "\nשתיים", new())));
        Assert.Equal(2, story.Paragraphs.Count);
        // A later paragraph-format command holds a reference to the first paragraph: it must stay the same object.
        h.Undo();
        Assert.Same(original, Assert.Single(story.Paragraphs));
        h.Redo();
        Assert.Same(original, story.Paragraphs[0]);
        Assert.Equal("אחת\nשתיים", story.PlainText);
    }

    [Fact]
    public void TypingMergesUntilSealed()
    {
        var doc = new Publication(); doc.AddPage();
        var story = doc.NewStory();
        story.Paragraphs.Add(new Paragraph { Runs = { new TextRun("", new()) } });
        var h = new HistoryStack(doc);
        var pos = new TextPosition(0, 0);
        foreach (var ch in "שלום")
        {
            var at = pos;
            h.Execute(new StoryEditCommand(story.Id, "הקלדה", st => StoryText.Insert(st, at, ch.ToString(), new()), "typing"));
            pos = pos with { Offset = pos.Offset + 1 };
        }
        h.SealLast();
        h.Execute(new StoryEditCommand(story.Id, "הקלדה", st => StoryText.Insert(st, new(0, 4), "!", new()), "typing"));
        h.Undo();
        Assert.Equal("שלום", story.PlainText);
        h.Undo();
        Assert.Equal("", story.PlainText);
    }
}

public class TextEditorTests
{
    static (EditorSession S, CanvasInteraction I, PagePlacement P, TextFrame F) Box(string text, double w = 12, double h = 4)
    {
        var (s, i, p) = Ed.Session();
        s.TextGeometry = new TextGeometry(new PageRenderer(s.Document), s);
        var f = EditorActions.InsertTextBox(s, Ed.Cm(3, 3, w, h));
        if (text.Length > 0) s.Execute(new ReplaceStoryTextCommand(f.StoryId, text));
        TextEditor.End(s);
        s.ClearSelection();
        return (s, i, p, f);
    }

    [Fact]
    public void TypingInsertsAtTheCaretAndUndoesAsOneStep()
    {
        var (s, _, _, f) = Box("");
        TextEditor.Begin(s, f);
        foreach (var ch in "שלום עולם") TextEditor.Type(s, ch.ToString());
        Assert.Equal("שלום עולם", s.Document.Stories[f.StoryId].PlainText);
        Assert.Equal(new TextPosition(0, 9), s.TextEdit!.Caret);
        s.History.Undo();
        Assert.Equal("", s.Document.Stories[f.StoryId].PlainText);
    }

    [Fact]
    public void LeftArrowMovesForwardInHebrew()
    {
        var (s, _, _, f) = Box("אבג");
        TextEditor.Begin(s, f, new TextPosition(0, 0));
        TextEditor.Key(s, TextKey.Left, shift: false, ctrl: false);
        Assert.Equal(1, s.TextEdit!.Caret.Offset);
        TextEditor.Key(s, TextKey.Right, shift: false, ctrl: false);
        Assert.Equal(0, s.TextEdit.Caret.Offset);
    }

    [Fact]
    public void RightArrowMovesForwardInEnglish()
    {
        var (s, _, _, f) = Box("abc");
        TextEditor.Begin(s, f, new TextPosition(0, 0));
        EditorActions.SetDirection(s, rtl: false); // new boxes in a Hebrew publication start right-to-left
        TextEditor.Key(s, TextKey.Right, shift: true, ctrl: false);
        Assert.Equal(1, s.TextEdit!.Caret.Offset);
        Assert.True(s.TextEdit.HasRange);
    }

    [Fact]
    public void EnterSplitsAndBackspaceJoins()
    {
        var (s, _, _, f) = Box("שלום עולם");
        TextEditor.Begin(s, f, new TextPosition(0, 4));
        TextEditor.Key(s, TextKey.Enter, false, false);
        var story = s.Document.Stories[f.StoryId];
        Assert.Equal(2, story.Paragraphs.Count);
        Assert.Equal(new TextPosition(1, 0), s.TextEdit!.Caret);
        TextEditor.Key(s, TextKey.Backspace, false, false);
        Assert.Equal("שלום עולם", story.PlainText);
        Assert.Equal(new TextPosition(0, 4), s.TextEdit.Caret);
    }

    [Fact]
    public void BoldWithASelectionFormatsOnlyTheSelection()
    {
        var (s, _, _, f) = Box("שלום עולם");
        TextEditor.Begin(s, f);
        TextEditor.Select(s, new(0, 0), new(0, 4));
        EditorActions.ToggleBold(s);
        var runs = s.Document.Stories[f.StoryId].Paragraphs[0].Runs;
        Assert.Equal(2, runs.Count);
        Assert.True(runs[0].Format.ComplexScriptBold);
        Assert.False(runs[1].Format.ComplexScriptBold);
        Assert.Equal("שלום", runs[0].Text);
    }

    [Fact]
    public void BoldWithoutASelectionAppliesToTheNextTypedText()
    {
        var (s, _, _, f) = Box("שלום");
        TextEditor.Begin(s, f);
        EditorActions.ToggleBold(s);
        Assert.True(EditorActions.AllRuns(s, x => x.ComplexScriptBold)); // the toggle shows "on"
        TextEditor.Type(s, "!");
        var runs = s.Document.Stories[f.StoryId].Paragraphs[0].Runs;
        Assert.Equal(["שלום", "!"], runs.Select(r => r.Text));
        Assert.True(runs[1].Format.ComplexScriptBold);
    }

    [Fact]
    public void AlignmentAppliesToTheCaretParagraphOnly()
    {
        var (s, _, _, f) = Box("אחת\nשתיים");
        TextEditor.Begin(s, f, new TextPosition(1, 1));
        EditorActions.SetAlignment(s, EditorActions.PhysicalAlignment.Center);
        var paras = s.Document.Stories[f.StoryId].Paragraphs;
        Assert.Equal(ParagraphAlignment.Start, paras[0].Format.Alignment);
        Assert.Equal(ParagraphAlignment.Center, paras[1].Format.Alignment);
    }

    [Fact]
    public void ClickInsideATextBoxPlacesTheCaretAndBorderDragMoves()
    {
        var (s, i, p, f) = Box("שלום עולם");
        // Hebrew is right-aligned: a click just inside the right end of the first line is the start of the text.
        var start = s.TextGeometry!.Caret(f.StoryId, new(0, 0))!.Value;
        var (x, y) = (p.X + start.X - Emu.FromCentimeters(0.03), p.Y + Emu.FromCentimeters(3.5));
        i.PointerDown(x, y, PointerModifiers.None);
        i.PointerUp(x, y, PointerModifiers.None);
        Assert.Equal(f.Id, s.TextEdit?.HostId);
        Assert.Equal(new TextPosition(0, 0), s.TextEdit!.Caret);

        TextEditor.End(s);
        s.ClearSelection();
        // The top border band (within 6 px of the edge) selects and moves the box.
        Ed.Drag(i, p, (8, 3.02), (10, 5.02));
        Assert.Null(s.TextEdit);
        Assert.Equal(Emu.FromCentimeters(5).Value, f.Bounds.X.Value, Emu.FromCentimeters(0.05).Value);
    }

    [Fact]
    public void DragSelectsTextAndDoubleClickSelectsAWord()
    {
        var (s, i, p, f) = Box("שלום עולם");
        var start = s.TextGeometry!.Caret(f.StoryId, new(0, 0))!.Value;
        var (x0, y0) = (p.X + start.X - Emu.FromCentimeters(0.03), p.Y + Emu.FromCentimeters(3.5));
        i.PointerDown(x0, y0, PointerModifiers.None);
        var (x1, y1) = Ed.At(p, 3.5, 3.5);
        i.PointerMove(x1, y1, PointerModifiers.None);
        i.PointerUp(x1, y1, PointerModifiers.None);
        Assert.Equal(new TextPosition(0, 0), s.TextEdit!.From);
        Assert.Equal(new TextPosition(0, 9), s.TextEdit.To);

        i.PointerDown(x0, y0, PointerModifiers.None, clickCount: 2);
        i.PointerUp(x0, y0, PointerModifiers.None);
        Assert.Equal("שלום ", TextEditor.SelectedText(s));
    }

    [Fact]
    public void CopyAndPasteTextThroughTheClipboard()
    {
        var host = new FakeHost();
        var app = new EditorApp(host);
        var s = app.Session;
        var f = EditorActions.InsertTextBox(s, Ed.Cm(3, 3, 10, 3));
        s.Execute(new ReplaceStoryTextCommand(f.StoryId, "שלום עולם"));
        TextEditor.Begin(s, f);
        TextEditor.Select(s, new(0, 5), new(0, 9));
        Assert.True(app.Copy());
        Assert.Equal("עולם", host.Clipboard);
        TextEditor.MoveTo(s, new(0, 0));
        host.Clipboard = "אמר ";
        Assert.True(app.Paste());
        Assert.Equal("אמר שלום עולם", s.Document.Stories[f.StoryId].PlainText);
    }

    [Fact]
    public void UndoWhileEditingKeepsTheCaretValid()
    {
        var (s, _, _, f) = Box("");
        TextEditor.Begin(s, f);
        TextEditor.Type(s, "שלום עולם");
        s.History.Undo();
        Assert.Equal(new TextPosition(0, 0), s.TextEdit!.Caret);
        s.History.Undo(); // removes the text box itself
        Assert.Null(s.TextEdit);
    }
}

public class TextGeometryTests
{
    static (EditorSession S, TextGeometry G, TextFrame F) Setup(string text, TextDirection dir = TextDirection.Auto)
    {
        var (s, _, _) = Ed.Session();
        var g = new TextGeometry(new PageRenderer(s.Document), s);
        var f = EditorActions.InsertTextBox(s, Ed.Cm(2, 2, 8, 6));
        s.Execute(new ReplaceStoryTextCommand(f.StoryId, text));
        return (s, g, f);
    }

    [Fact]
    public void CaretMovesLeftThroughHebrew()
    {
        var (s, g, f) = Setup("שלום");
        var xs = Enumerable.Range(0, 5).Select(o => g.Caret(f.StoryId, new(0, o))!.Value.X.Value).ToList();
        Assert.Equal(xs.OrderDescending(), xs); // each step is further left
        Assert.True(xs[0] - xs[4] > 0);
        // Right-aligned: the start is near the frame's right inner edge.
        Assert.InRange(xs[0], (f.Bounds.Right - Emu.FromCentimeters(0.3)).Value, f.Bounds.Right.Value);
    }

    [Fact]
    public void HitTestRoundTripsEveryCaretStop()
    {
        var (s, g, f) = Setup("שלום world 123 עולם");
        var len = s.Document.Stories[f.StoryId].Paragraphs[0].PlainText.Length;
        for (int o = 0; o <= len; o++)
        {
            var c = g.Caret(f.StoryId, new(0, o))!.Value;
            var mid = new Emu((c.Top.Value + c.Bottom.Value) / 2);
            var hit = g.HitTest(f.StoryId, f.Id, c.X, mid);
            Assert.NotNull(hit);
            // At a direction boundary two offsets share one x; the hit must give one of them back at the same x.
            var back = g.Caret(f.StoryId, hit!.Value)!.Value;
            Assert.InRange(Math.Abs(back.X.Value - c.X.Value), 0, Emu.FromCentimeters(0.02).Value);
        }
    }

    [Fact]
    public void UpAndDownMoveBetweenLines()
    {
        var (s, g, f) = Setup("שורה ראשונה\nשורה שנייה\nשורה שלישית");
        var c = g.Caret(f.StoryId, new(1, 3))!.Value;
        var up = g.Vertical(f.StoryId, new(1, 3), -1, c.X)!.Value;
        Assert.Equal(0, up.Paragraph);
        var down = g.Vertical(f.StoryId, new(1, 3), 1, c.X)!.Value;
        Assert.Equal(2, down.Paragraph);
        Assert.Null(g.Vertical(f.StoryId, new(2, 0), 1, c.X));
    }

    [Fact]
    public void WrappedLineEndKeepsTheCaretOnTheLine()
    {
        var (s, g, f) = Setup(string.Join(" ", Enumerable.Repeat("מילה", 20)));
        var end = g.LineBoundary(f.StoryId, new(0, 0), end: true);
        var cStart = g.Caret(f.StoryId, new(0, 0))!.Value;
        var cEnd = g.Caret(f.StoryId, end)!.Value;
        Assert.Equal(cStart.Top, cEnd.Top);
        Assert.True(end.Offset > 0);
    }

    [Fact]
    public void SelectionOfMixedTextIsSeveralRectangles()
    {
        var (s, g, f) = Setup("שלום world עולם");
        // Select "ום wor": crosses a direction change, so the highlight is not one contiguous box.
        var rects = g.SelectionRects(f.StoryId, new(0, 2), new(0, 8));
        Assert.True(rects.Count >= 2);
        Assert.All(rects, r => Assert.True(r.Rect.Width.Value > 0));
    }
}

public class TextEditingScreenshotTests
{
    [Fact]
    public void EditingCaretAndSelection()
    {
        var (s, i, _) = Ed.Session();
        var pr = new PageRenderer(s.Document);
        s.TextGeometry = new TextGeometry(pr, s);
        var f = EditorActions.InsertTextBox(s, Ed.Cm(2, 2, 12, 4));
        s.Execute(new ReplaceStoryTextCommand(f.StoryId, "שלום עולם, זהו טקסט בעברית with English and 2026 numbers.\nפסקה שנייה."));
        TextEditor.Begin(s, f);
        EditorActions.FormatText(s, "x", x => x); // no-op: keeps the code path covered
        TextEditor.Select(s, new(0, 5), new(0, 34));
        var v = new CanvasViewport(s, i);
        s.View.ZoomMode = ZoomMode.Custom; s.View.Zoom = 1.5;
        s.View.CenterOn = (Emu.FromCentimeters(8), Emu.FromCentimeters(4));
        v.Update(800, 300);
        using var bmp = new SKBitmap(800, 300);
        using (var c = new SKCanvas(bmp)) new CanvasRenderer(s, pr).Draw(c, i, 800, 300);
        var dir = Path.Combine(TestPaths.RepoRoot, "artifacts", "screenshots");
        Directory.CreateDirectory(dir);
        using (var data = bmp.Encode(SKEncodedImageFormat.Png, 100)) File.WriteAllBytes(Path.Combine(dir, "text_editing_selection.png"), data.ToArray());

        TextEditor.MoveTo(s, new(1, 4));
        using var bmp2 = new SKBitmap(800, 300);
        using (var c = new SKCanvas(bmp2)) new CanvasRenderer(s, pr).Draw(c, i, 800, 300);
        using (var data = bmp2.Encode(SKEncodedImageFormat.Png, 100)) File.WriteAllBytes(Path.Combine(dir, "text_editing_caret.png"), data.ToArray());
    }
}
