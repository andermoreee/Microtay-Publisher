using Microtay.Document;
using Microtay.Editor;
using Microtay.Editor.Commands;
using Microtay.History;
using Microtay.IO.Native;
using Microtay.IO.Pub;
using Microtay.Rendering;
using SkiaSharp;

namespace Microtay.Tests;

public class TextFlowTests
{
    static (EditorSession S, PageRenderer R, TextFrame F) Box(string text, EmuRect? bounds = null)
    {
        var (s, _, _) = Ed.Session();
        var r = new PageRenderer(s.Document);
        s.TextGeometry = new TextGeometry(r, s);
        var f = EditorActions.InsertTextBox(s, bounds ?? Ed.Cm(2, 2, 10, 3));
        s.Execute(new ReplaceStoryTextCommand(f.StoryId, text));
        TextEditor.End(s);
        s.Select(f.Id);
        return (s, r, f);
    }

    static FrameText Laid(EditorSession s, PageRenderer r, TextFrame f) { r.Sync(s.History.Version); return r.LayoutFor(f)!; }

    static string Shown(FrameText t) => string.Concat(t.Runs.Select(x => x.Shaped.Text));

    // ---------------------------------------------------------------- page-number fields

    [Fact]
    public void PageNumberFieldShowsThePageItIsOn()
    {
        var (s, r, f) = Box("עמוד ");
        TextEditor.Begin(s, f);
        Assert.True(EditorActions.InsertField(s, StoryText.PageNumberField));
        TextEditor.Type(s, " מתוך ");
        EditorActions.InsertField(s, StoryText.PageCountField);
        Assert.Contains("1", Shown(Laid(s, r, f)));

        s.Execute(new InsertPageCommand(0));
        s.Execute(new InsertPageCommand(0));
        var shown = Shown(Laid(s, r, f));
        Assert.Contains("3", shown); // now the third of three pages
        Assert.DoesNotContain("1", shown);
        // The field is one character of the story: one caret stop.
        Assert.Equal(StoryText.PageNumberField, s.Document.Stories[f.StoryId].PlainText[5]);
    }

    [Fact]
    public void FieldOutsideAPageShowsAHash()
    {
        var (s, r, f) = Box("x");
        TextEditor.Begin(s, f);
        EditorActions.InsertField(s, StoryText.PageNumberField);
        TextEditor.End(s);
        s.ClearSelection();
        s.ActivePage.Shapes.Remove(f);
        s.Document.ScratchArea.Add(f);
        r.Sync(s.History.Version);
        Assert.Contains("#", Shown(r.LayoutFor(f)!));
    }

    [Fact]
    public void ImportedNoncharactersAreNotFields()
    {
        var sb = new System.Text.StringBuilder();
        PubImporter.AppendText(sb, "a﷐b");
        Assert.Equal("a�b", sb.ToString());
    }

    [Fact]
    public void PageNumberGoesAtTheCaretOnlyWhileEditing()
    {
        var app = new EditorApp(new FakeHost());
        var cmd = StandardCommands.Create()["PageNumbersGalleryPublisher"];
        var f = EditorActions.InsertTextBox(app.Session, Ed.Cm(2, 2, 5, 2));
        TextEditor.End(app.Session);
        Assert.Equal(["footer", "header"], cmd.Choices!(app).Select(c => c.Arg)); // without a caret: only the master's footer or header
        TextEditor.Begin(app.Session, f);
        Assert.True(cmd.Run(app, "page"));
        Assert.Equal(StoryText.PageNumberField.ToString(), app.Session.Document.Stories[f.StoryId].PlainText);
    }

    // ---------------------------------------------------------------- text fit

    [Fact]
    public void ShrinkOnOverflowMakesLongTextFit()
    {
        var (s, r, f) = Box(string.Join(" ", Enumerable.Repeat("שלום עולם", 60)), Ed.Cm(2, 2, 6, 2));
        Assert.True(Laid(s, r, f).Overflows);
        EditorActions.SetAutoFit(s, AutoFit.ShrinkOnOverflow);
        var t = Laid(s, r, f);
        Assert.False(t.Overflows);
        Assert.True(t.Runs.Max(x => x.Size) < 11);
        s.History.Undo();
        Assert.True(Laid(s, r, f).Overflows);
    }

    [Fact]
    public void ShrinkLeavesFittingTextAloneButBestFitEnlargesIt()
    {
        var (s, r, f) = Box("קצר", Ed.Cm(2, 2, 8, 4));
        float natural = Laid(s, r, f).Runs.Max(x => x.Size);
        EditorActions.SetAutoFit(s, AutoFit.ShrinkOnOverflow);
        Assert.Equal(natural, Laid(s, r, f).Runs.Max(x => x.Size));
        EditorActions.SetAutoFit(s, AutoFit.BestFit);
        var t = Laid(s, r, f);
        Assert.True(t.Runs.Max(x => x.Size) > 40);
        Assert.False(t.Overflows);
        Assert.False(t.BrokeWord);
        Assert.Equal(AutoFit.BestFit, EditorActions.CurrentAutoFit(s));
    }

    [Fact]
    public void GrowBoxFollowsTheTextAndUndoRestoresTheHeight()
    {
        var (s, _, f) = Box("שורה", Ed.Cm(2, 2, 6, 1));
        var original = f.Bounds;
        EditorActions.SetAutoFit(s, AutoFit.GrowBox);
        var oneLine = f.Bounds.Height;
        Assert.NotEqual(original.Height, oneLine);
        Assert.Equal(original.Y, f.Bounds.Y);
        TextEditor.Begin(s, f);
        for (int i = 0; i < 5; i++) TextEditor.Key(s, TextKey.Enter, false, false);
        TextEditor.Type(s, "עוד");
        Assert.True(f.Bounds.Height.Value > oneLine.Value * 4);
        while (s.Document.Stories[f.StoryId].PlainText != "שורה") s.History.Undo(); // typing and the line breaks
        Assert.InRange(oneLine.Value - f.Bounds.Height.Value, -200L, 200L);
        s.History.Undo(); // the text fit itself
        Assert.Equal(original, f.Bounds);
        Assert.Equal(AutoFit.None, f.AutoFit);
    }

    // ---------------------------------------------------------------- wrapping

    [Fact]
    public void SquareWrapKeepsTextOutOfThePicture()
    {
        var (s, r, f) = Box(string.Join(" ", Enumerable.Repeat("טקסט ארוך שזורם סביב התמונה", 30)), Ed.Cm(2, 2, 14, 10));
        var pic = EditorActions.InsertPicturePlaceholder(s, Ed.Cm(6, 4, 4, 3));
        Assert.Equal(TextWrap.Square, pic.Wrap);
        var picRect = PageRenderer.Pt(pic.Bounds);
        var t = Laid(s, r, f);
        Assert.NotEmpty(t.TextLines);
        foreach (var line in t.TextLines.Where(l => l.Bottom > picRect.Top && l.Top < picRect.Bottom && l.End > l.Start))
            foreach (var b in line.Boxes.Where(b => b.X1 > b.X0))
                Assert.True(b.X1 <= picRect.Left + 0.5f || b.X0 >= picRect.Right - 0.5f, $"box {b.X0}-{b.X1} inside picture {picRect.Left}-{picRect.Right}");
        // Text on both sides: some lines in the band are left of the picture and some right of it.
        var band = t.TextLines.Where(l => l.Bottom > picRect.Top && l.Top < picRect.Bottom).ToList();
        Assert.Contains(band, l => l.Column.Right <= picRect.Left + 0.5f);
        Assert.Contains(band, l => l.Column.Left >= picRect.Right - 0.5f);
    }

    [Fact]
    public void TopAndBottomWrapLeavesTheBandEmpty()
    {
        var (s, r, f) = Box(string.Join(" ", Enumerable.Repeat("מילים", 200)), Ed.Cm(2, 2, 14, 10));
        var pic = EditorActions.InsertPicturePlaceholder(s, Ed.Cm(6, 4, 4, 3));
        s.Select(pic.Id);
        EditorActions.SetWrap(s, TextWrap.TopAndBottom);
        var picRect = PageRenderer.Pt(pic.Bounds);
        var t = Laid(s, r, f);
        Assert.DoesNotContain(t.TextLines, l => l.Bottom > picRect.Top + 1 && l.Top < picRect.Bottom - 1);
        Assert.Contains(t.TextLines, l => l.Top >= picRect.Bottom);
    }

    [Fact]
    public void ObjectsBehindTheTextBoxOrWithoutWrapAreIgnored()
    {
        var (s, r, f) = Box(string.Join(" ", Enumerable.Repeat("מילים", 100)), Ed.Cm(2, 2, 14, 10));
        int before = Laid(s, r, f).Lines;
        var pic = EditorActions.InsertPicturePlaceholder(s, Ed.Cm(6, 4, 4, 3));
        s.Select(pic.Id);
        EditorActions.SetWrap(s, TextWrap.None);
        Assert.Equal(before, Laid(s, r, f).Lines);
        EditorActions.SetWrap(s, TextWrap.Square);
        EditorActions.ChangeZOrder(s, ZOrderChange.SendToBack);
        Assert.Equal(before, Laid(s, r, f).Lines);
    }

    [Fact]
    public void CaretMovesThroughWrappedLines()
    {
        var (s, r, f) = Box(string.Join(" ", Enumerable.Repeat("אבג דה", 80)), Ed.Cm(2, 2, 14, 10));
        EditorActions.InsertPicturePlaceholder(s, Ed.Cm(6, 4, 4, 3));
        TextEditor.Begin(s, f, StoryText.Start);
        var seen = new HashSet<int>();
        for (int i = 0; i < 40; i++)
        {
            Assert.True(TextEditor.Key(s, TextKey.Down, false, false) || i > 0);
            seen.Add(s.TextEdit!.Caret.Offset);
        }
        Assert.True(seen.Count > 10);
        Assert.NotNull(s.TextGeometry!.Caret(f.StoryId, s.TextEdit!.Caret));
    }

    [Fact]
    public void WrapAndFitSurviveSaveAndLoad()
    {
        var (s, _, f) = Box("x");
        EditorActions.SetAutoFit(s, AutoFit.BestFit);
        var pic = EditorActions.InsertPicturePlaceholder(s, Ed.Cm(6, 4, 4, 3));
        s.Select(pic.Id);
        EditorActions.SetWrap(s, TextWrap.TopAndBottom);
        using var ms = new MemoryStream();
        MtpPackage.Write(s.Document, ms);
        ms.Position = 0;
        var back = MtpPackage.Read(ms);
        Assert.Equal(AutoFit.BestFit, back.Pages[0].Shapes.OfType<TextFrame>().Single().AutoFit);
        Assert.Equal(TextWrap.TopAndBottom, back.Pages[0].Shapes.OfType<PictureFrame>().Single().Wrap);
    }
}

public class TextFlowScreenshotTests
{
    [Fact]
    public void WrappedTextAroundAPicture()
    {
        var (s, i, _) = Ed.Session();
        var pr = new PageRenderer(s.Document);
        s.TextGeometry = new TextGeometry(pr, s);
        var f = EditorActions.InsertTextBox(s, Ed.Cm(2, 2, 14, 9));
        s.Execute(new ReplaceStoryTextCommand(f.StoryId, string.Join(" ", Enumerable.Repeat(
            "המוציא לאור של מיקרוטיי מאפשר לטקסט לזרום סביב תמונות ואובייקטים, משני הצדדים, כמו בפרסום מודפס.", 9))));
        TextEditor.Begin(s, f);
        TextEditor.Type(s, "\nעמוד ");
        EditorActions.InsertField(s, StoryText.PageNumberField);
        TextEditor.Type(s, " מתוך ");
        EditorActions.InsertField(s, StoryText.PageCountField);
        TextEditor.End(s);
        var pic = EditorActions.InsertPicturePlaceholder(s, Ed.Cm(7, 4, 4, 3));
        pic.Line = new LineStyle(ColorRef.Black, Emu.FromPoints(1));
        s.ClearSelection();
        var v = new CanvasViewport(s, i);
        s.View.ZoomMode = ZoomMode.Custom; s.View.Zoom = 1.0;
        s.View.CenterOn = (Emu.FromCentimeters(9), Emu.FromCentimeters(6.5));
        v.Update(700, 440);
        using var bmp = new SKBitmap(700, 440);
        using (var c = new SKCanvas(bmp)) new CanvasRenderer(s, pr).Draw(c, i, 700, 440);
        var dir = Path.Combine(TestPaths.RepoRoot, "artifacts", "screenshots");
        Directory.CreateDirectory(dir);
        using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(dir, "text_wrap.png"), data.ToArray());
    }
}
