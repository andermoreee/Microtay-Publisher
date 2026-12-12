using Microtay.Document;
using Microtay.Editor;
using Microtay.Editor.Commands;
using Microtay.History;
using Microtay.Rendering;
using SkiaSharp;

namespace Microtay.Tests;

public class TextToolsTests
{
    static (EditorApp A, FakeHost H, TextFrame F, PageRenderer R) Box(string text)
    {
        var h = new FakeHost();
        var a = new EditorApp(h);
        var r = new PageRenderer(a.Session.Document);
        a.Session.TextGeometry = new TextGeometry(r, a.Session);
        var f = EditorActions.InsertTextBox(a.Session, Ed.Cm(2, 2, 12, 6));
        a.Session.Execute(new ReplaceStoryTextCommand(f.StoryId, text));
        TextEditor.End(a.Session);
        a.Session.Select(f.Id);
        return (a, h, f, r);
    }

    static readonly CommandRegistry Reg = StandardCommands.Create();
    static string Text(EditorApp a, TextFrame f) => string.Join("\n", a.Session.Document.Stories[f.StoryId].Paragraphs.Select(p => p.PlainText));
    static FrameText Laid(EditorApp a, PageRenderer r, TextFrame f) { r.Sync(a.Session.History.Version); return r.LayoutFor(f)!; }

    [Theory]
    [InlineData("Upper", "HELLO WORLD. שלום")]
    [InlineData("Lower", "hello world. שלום")]
    [InlineData("Title", "Hello World. שלום")]
    [InlineData("Sentence", "Hello world. שלום")]
    [InlineData("Toggle", "HELLO wORLD. שלום")]
    public void ChangeCaseKeepsHebrewAndFormatting(string arg, string expected)
    {
        var (a, _, f, _) = Box("hello World. שלום");
        EditorActions.SetFontSize(a.Session, 20);
        Assert.True(Reg["ChangeCaseGalleryPublisher"].Run(a, arg));
        Assert.Equal(expected, Text(a, f));
        Assert.All(a.Session.Document.Stories[f.StoryId].Paragraphs[0].Runs, r => Assert.Equal(20, r.Format.SizePoints));
        a.Session.History.Undo();
        Assert.Equal("hello World. שלום", Text(a, f));
    }

    [Fact]
    public void ChangeCaseWhileEditingChangesTheSelectionOrTheWordAtTheCaret()
    {
        var (a, _, f, _) = Box("one two three");
        TextEditor.Begin(a.Session, f, new TextPosition(0, 5));
        TextTools.ChangeCase(a.Session, TextCase.Upper);
        Assert.Equal("one TWO three", Text(a, f));
        TextEditor.Select(a.Session, new(0, 8), new(0, 13));
        TextTools.ChangeCase(a.Session, TextCase.Title);
        Assert.Equal("one TWO Three", Text(a, f));
    }

    [Fact]
    public void FontDialogAppliesOnlyChangedFields()
    {
        var (a, h, f, _) = Box("שלום world");
        TextEditor.Begin(a.Session, f);
        TextEditor.Select(a.Session, new(0, 0), new(0, 4));
        EditorActions.SetFontSize(a.Session, 30); // now the sizes are mixed in the whole box
        TextEditor.End(a.Session);
        a.Session.Select(f.Id);
        h.Answer("ok", ("csBold", "true"), ("tracking", "2"), ("scaling", "80"));
        Assert.True(Reg["FontDialog"].Run(a));
        var fields = h.FormsShown.Last().Fields;
        Assert.Equal("", fields.Single(x => x.Key == "csSize").Value); // mixed: shown empty
        var runs = a.Session.Document.Stories[f.StoryId].Paragraphs[0].Runs;
        Assert.All(runs, r => { Assert.True(r.Format.ComplexScriptBold); Assert.Equal(2, r.Format.TrackingPoints); Assert.Equal(80, r.Format.ScalingPercent); });
        Assert.Contains(runs, r => r.Format.ComplexScriptSizePoints == 30); // the mixed size was left alone
        Assert.Contains(runs, r => r.Format.ComplexScriptSizePoints != 30);
    }

    [Fact]
    public void TrackingAndScalingChangeTheLaidOutWidth()
    {
        var (a, _, f, r) = Box("שלום עולם");
        float Width() => Laid(a, r, f).Runs.Sum(x => x.Width);
        float normal = Width();
        Reg["CharacterSpacingGallery"].Run(a, "VeryLoose");
        float loose = Width();
        Assert.InRange(loose - normal, 3 * 8, 3 * 10); // 9 characters × 3 pt
        TextTools.SetTracking(a.Session, 0);
        EditorActions.FormatText(a.Session, "x", x => x with { ScalingPercent = 50 });
        Assert.InRange(Width(), normal * 0.45f, normal * 0.55f);
        // Caret boxes follow: the last character's box ends where the text ends.
        var line = Laid(a, r, f).TextLines[0];
        Assert.InRange(line.Boxes.Max(b => b.X1) - line.Boxes.Min(b => b.X0), normal * 0.45f, normal * 0.55f);
    }

    [Fact]
    public void ParagraphDialogSetsIndentsSpacingAndPhysicalAlignment()
    {
        var (a, h, f, _) = Box("שורה\nשורה");
        h.Answer("ok", ("alignment", "Left"), ("startIndent", "1"), ("after", "12"), ("lineMultiple", "1.5"));
        Assert.True(Reg["ParagraphDialog"].Run(a));
        var p = a.Session.Document.Stories[f.StoryId].Paragraphs[1].Format;
        Assert.Equal(ParagraphAlignment.End, p.Alignment); // RTL: left = end
        Assert.Equal(Emu.FromCentimeters(1), p.StartIndent);
        Assert.Equal(Emu.FromPoints(12), p.SpaceAfter);
        Assert.Equal(1.5, p.LineSpacingMultiple);
    }

    [Fact]
    public void BulletsAndNumberingDrawMarkersAndIndentText()
    {
        var (a, _, f, r) = Box("ראשון\nשני\nשלישי");
        float plainRight = Laid(a, r, f).TextLines[0].Boxes.Max(b => b.X1);
        Assert.True(Reg["NumberingGallery"].Run(a, "Hebrew."));
        var t = Laid(a, r, f);
        Assert.True(t.TextLines[0].Boxes.Max(b => b.X1) < plainRight - 10); // hanging indent: the text moved left (RTL start)
        var markers = t.Runs.Where(x => x.Shaped.Text.EndsWith('.')).Select(x => x.Shaped.Text).ToList();
        Assert.Equal(["א.", "ב.", "ג."], markers);
        Assert.True(t.Runs.First(x => x.Shaped.Text == "א.").Origin.X > t.TextLines[0].Boxes.Max(b => b.X1)); // marker on the right

        Assert.True(Reg["BulletsGallery"].Run(a, "■"));
        Assert.Equal(3, Laid(a, r, f).Runs.Count(x => x.Shaped.Text == "■"));
        Assert.True(Reg["BulletsGallery"].IsChecked!(a));
        Reg["BulletsGallery"].Run(a, null); // the button: toggles off
        Assert.All(a.Session.Document.Stories[f.StoryId].Paragraphs, p => Assert.Null(p.Format.List));
    }

    [Theory]
    [InlineData(NumberStyle.Hebrew, 1, "א")]
    [InlineData(NumberStyle.Hebrew, 11, "יא")]
    [InlineData(NumberStyle.Hebrew, 15, "טו")]
    [InlineData(NumberStyle.Hebrew, 16, "טז")]
    [InlineData(NumberStyle.Hebrew, 100, "ק")]
    [InlineData(NumberStyle.Hebrew, 499, "תצט")]
    [InlineData(NumberStyle.UpperRoman, 14, "XIV")]
    [InlineData(NumberStyle.LowerLatin, 27, "aa")]
    public void NumberFormats(NumberStyle style, int n, string expected) => Assert.Equal(expected, ListNumbers.Format(n, style));

    [Fact]
    public void NumberingCountsOnAndRestartsAfterAPlainParagraph()
    {
        var (a, _, f, r) = Box("א\nב\nרגיל\nג");
        Reg["NumberingGallery"].Run(a, "Decimal.");
        TextEditor.Begin(a.Session, f, new TextPosition(2, 0));
        TextTools.SetList(a.Session, null);
        TextEditor.End(a.Session);
        var markers = Laid(a, r, f).Runs.Select(x => x.Shaped.Text).Where(x => x.EndsWith('.')).ToList();
        Assert.Equal(["1.", "2.", "1."], markers);
    }

    [Fact]
    public void FormatPainterCopiesTextFormatToTheNextSelection()
    {
        var (a, _, f, _) = Box("מקור יעד");
        TextEditor.Begin(a.Session, f);
        TextEditor.Select(a.Session, new(0, 0), new(0, 4));
        EditorActions.ToggleBold(a.Session);
        EditorActions.SetFontSize(a.Session, 24);
        Assert.True(Reg["FormatPainter"].Run(a));
        Assert.True(Reg["FormatPainter"].IsChecked!(a));
        TextEditor.Select(a.Session, new(0, 5), new(0, 8));
        Assert.True(Reg["MtpPasteFormat"].Run(a));
        Assert.Null(a.Session.FormatPainter);
        var last = a.Session.Document.Stories[f.StoryId].Paragraphs[0].Runs.Last();
        Assert.Equal("יעד", last.Text);
        Assert.True(last.Format.ComplexScriptBold);
        Assert.Equal(24, last.Format.ComplexScriptSizePoints);
    }

    [Fact]
    public void FormatPainterCopiesFillBetweenShapes()
    {
        var (a, _, _, _) = Box("x");
        var s = a.Session;
        var one = EditorActions.InsertShape(s, Ed.Cm(2, 10, 2, 2), "rect");
        var two = EditorActions.InsertShape(s, Ed.Cm(6, 10, 2, 2), "ellipse");
        s.Select(one.Id);
        EditorActions.SetFill(s, Fill.Solid(new RgbColor(255, 0, 0)));
        TextTools.PickUpFormat(s);
        s.Select(two.Id);
        TextTools.ApplyPaintedFormat(s);
        Assert.Equal(one.Fill, two.Fill);
    }

    [Fact]
    public void LanguageAndParagraphSpacing()
    {
        var (a, h, f, _) = Box("hello");
        h.Answer("ok", ("lang", "en-US"));
        Assert.True(Reg["SetLanguage"].Run(a));
        Assert.Equal("en-US", a.Session.Document.Stories[f.StoryId].Paragraphs[0].Runs[0].Format.Language);
        Reg["ParagraphSpacing"].Run(a, "after12");
        Assert.Equal(Emu.FromPoints(12), a.Session.Document.Stories[f.StoryId].Paragraphs[0].Format.SpaceAfter);
    }

    [Fact]
    public void FormattingMarksToggleAndDraw()
    {
        var (a, _, f, r) = Box("שלום עולם\nשורה" + "\u2028" + "שבירה");
        Assert.True(Reg["ParagraphMarks"].Run(a));
        Assert.True(a.Session.View.ShowFormattingMarks);
        var (_, i, _) = Ed.Session();
        var v = new CanvasViewport(a.Session, i);
        i = new CanvasInteraction(a.Session) { Layout = CanvasLayout.For(a.Session), Transform = new ViewTransform(ViewTransform.ScaleFor(1), 0, 0) };
        a.Session.View.ZoomMode = ZoomMode.Custom; a.Session.View.Zoom = 1.5;
        a.Session.View.CenterOn = (Emu.FromCentimeters(8), Emu.FromCentimeters(4));
        new CanvasViewport(a.Session, i).Update(700, 300);
        using var bmp = new SKBitmap(700, 300);
        using (var c = new SKCanvas(bmp)) new CanvasRenderer(a.Session, r).Draw(c, i, 700, 300);
        int blue = 0;
        for (int y = 0; y < 300; y++) for (int x = 0; x < 700; x++) { var p = bmp.GetPixel(x, y); if (p.Blue > 150 && p.Red < 100 && p.Green < 160) blue++; }
        Assert.True(blue > 20);
    }
}

public class TextToolsScreenshotTests
{
    [Fact]
    public void ListsSpacingAndMarks()
    {
        var (s, i, _) = Ed.Session();
        var pr = new PageRenderer(s.Document);
        s.TextGeometry = new TextGeometry(pr, s);
        var f = EditorActions.InsertTextBox(s, Ed.Cm(2, 2, 13, 7));
        s.Execute(new ReplaceStoryTextCommand(f.StoryId, "רשימה ממוספרת:\nפריט ראשון\nפריט שני\nפריט שלישי\nתבליטים:\nתפוחים\nבננות\nטקסט מרווח וטקסט צפוף"));
        TextEditor.Begin(s, f, new TextPosition(1, 0));
        TextEditor.Select(s, new(1, 0), new(3, 2));
        TextTools.SetList(s, new ListFormat(ListKind.Number) { Style = NumberStyle.Hebrew });
        TextEditor.Select(s, new(5, 0), new(6, 2));
        TextTools.SetList(s, new ListFormat(ListKind.Bullet) { Bullet = "■" });
        TextEditor.Select(s, new(7, 0), new(7, 10));
        TextTools.SetTracking(s, 3);
        TextEditor.Select(s, new(7, 11), new(7, 21));
        TextTools.SetTracking(s, -1);
        TextEditor.End(s);
        s.ClearSelection();
        s.View.ShowFormattingMarks = true;
        var v = new CanvasViewport(s, i);
        s.View.ZoomMode = ZoomMode.Custom; s.View.Zoom = 1.3;
        s.View.CenterOn = (Emu.FromCentimeters(8.5), Emu.FromCentimeters(5));
        v.Update(760, 420);
        using var bmp = new SKBitmap(760, 420);
        using (var c = new SKCanvas(bmp)) new CanvasRenderer(s, pr).Draw(c, i, 760, 420);
        var dir = Path.Combine(TestPaths.RepoRoot, "artifacts", "screenshots");
        Directory.CreateDirectory(dir);
        using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(dir, "lists_and_marks.png"), data.ToArray());
    }
}
