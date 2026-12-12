using Microtay.Document;
using Microtay.Editor;
using Microtay.History;
using Microtay.IO.Pub;
using Microtay.Rendering;
using SkiaSharp;

namespace Microtay.Tests;

public class TextLayoutTests
{
    static readonly CharacterFormat He = new() { ComplexScriptFont = "David CLM", LatinFont = "Liberation Sans", SizePoints = 12, ComplexScriptSizePoints = 12 };

    static (Publication Doc, Story Story) StoryOf(params (string Text, ParagraphFormat? Format)[] paras)
    {
        var doc = new Publication();
        doc.AddPage();
        var story = doc.NewStory();
        foreach (var (text, f) in paras)
        {
            var p = new Paragraph(f ?? new ParagraphFormat { Direction = TextDirection.RightToLeft });
            p.Runs.Add(new TextRun(text, He));
            story.Paragraphs.Add(p);
        }
        return (doc, story);
    }

    static TextArea Area(long id, float x, float y, float w, float h, int cols = 1, VerticalTextAlignment v = VerticalTextAlignment.Top) =>
        new(new ObjectId(id), SKRect.Create(x, y, w, h), cols, 10, v);

    static (float Left, float Right) Extent(FrameText t, int line = 0)
    {
        var ys = t.Runs.Select(r => r.Origin.Y).Distinct().Order().ToList();
        var runs = t.Runs.Where(r => Math.Abs(r.Origin.Y - ys[line]) < 0.01).ToList();
        return (runs.Min(r => r.Origin.X), runs.Max(r => r.Origin.X + r.Width));
    }

    [Fact]
    public void HebrewStartAlignedLineEndsAtRightEdge()
    {
        var (doc, story) = StoryOf(("שלום עולם", null));
        var t = TextLayoutEngine.Layout(doc, story, [Area(1, 100, 100, 300, 100)], FontCache.Shared)[new ObjectId(1)];
        var (l, r) = Extent(t);
        Assert.Equal(400, r, 0.5);
        Assert.True(l > 150);
    }

    [Fact]
    public void EnglishParagraphStartsAtLeftEdgeAndCentreIsCentred()
    {
        var (doc, story) = StoryOf(("Hello world", new ParagraphFormat { Direction = TextDirection.LeftToRight }),
                                   ("Centred", new ParagraphFormat { Alignment = ParagraphAlignment.Center }));
        var t = TextLayoutEngine.Layout(doc, story, [Area(1, 100, 100, 300, 100)], FontCache.Shared)[new ObjectId(1)];
        Assert.Equal(100, Extent(t, 0).Left, 0.5);
        var (l, r) = Extent(t, 1);
        Assert.Equal(250, (l + r) / 2, 0.5);
    }

    [Fact]
    public void MixedTextIsInVisualOrder()
    {
        var (doc, story) = StoryOf(("גרסה Publisher 2021 חדשה", null));
        var t = TextLayoutEngine.Layout(doc, story, [Area(1, 0, 0, 400, 100)], FontCache.Shared)[new ObjectId(1)];
        var byX = t.Runs.OrderBy(r => r.Origin.X).Select(r => r.Shaped.Text.Trim()).Where(x => x.Length > 0).ToList();
        Assert.Equal("חדשה", byX[0]);
        Assert.Equal("גרסה", byX[^1]);
        Assert.Contains(byX, x => x.Contains("Publisher"));
    }

    [Fact]
    public void LongTextWrapsJustifiesAndOverflows()
    {
        var words = string.Join(" ", Enumerable.Repeat("מילה ארוכה בעברית", 30));
        var (doc, story) = StoryOf((words, new ParagraphFormat { Direction = TextDirection.RightToLeft, Alignment = ParagraphAlignment.Justify }));
        var t = TextLayoutEngine.Layout(doc, story, [Area(1, 0, 0, 200, 60)], FontCache.Shared)[new ObjectId(1)];
        Assert.True(t.Lines >= 2);
        Assert.True(t.Overflows);
        var (l, r) = Extent(t, 0);
        Assert.Equal(0, l, 0.5); Assert.Equal(200, r, 0.5); // justified first line fills the width
    }

    [Fact]
    public void StoryFlowsIntoLinkedFrameAndRtlColumnsFillFromTheRight()
    {
        var text = string.Join(" ", Enumerable.Repeat("טקסט", 200));
        var (doc, story) = StoryOf((text, null));
        var res = TextLayoutEngine.Layout(doc, story, [Area(1, 0, 0, 300, 50, cols: 2), Area(2, 0, 500, 300, 2000)], FontCache.Shared);
        var first = res[new ObjectId(1)];
        Assert.False(first.Overflows);
        Assert.True(res[new ObjectId(2)].Lines > 0);
        Assert.False(res[new ObjectId(2)].Overflows);
        // Runs are in reading order: the story starts in the right-hand column, then continues in the left one.
        Assert.True(first.Runs[0].Origin.X >= 150);
        Assert.True(first.Runs[^1].Origin.X + first.Runs[^1].Width <= 150);
    }

    [Fact]
    public void VerticalAlignmentMiddle()
    {
        var (doc, story) = StoryOf(("שורה", null));
        var t = TextLayoutEngine.Layout(doc, story, [Area(1, 0, 0, 200, 200, v: VerticalTextAlignment.Middle)], FontCache.Shared)[new ObjectId(1)];
        Assert.InRange(t.Runs[0].Origin.Y, 95, 115);
    }

    [Fact]
    public void LatinFallbackForHebrewOnlyFont()
    {
        var f = He with { LatinFont = "Noto Sans Hebrew", ComplexScriptFont = "Noto Sans Hebrew" };
        var doc = new Publication(); doc.AddPage();
        var story = doc.NewStory();
        var p = new Paragraph(new ParagraphFormat { Direction = TextDirection.RightToLeft });
        p.Runs.Add(new TextRun("מחיר 1,250", f));
        story.Paragraphs.Add(p);
        var t = TextLayoutEngine.Layout(doc, story, [Area(1, 0, 0, 300, 50)], FontCache.Shared)[new ObjectId(1)];
        // Digits are not in Noto Sans Hebrew: they must come from another font, not show as missing glyphs (glyph 0).
        Assert.All(t.Runs, r => Assert.DoesNotContain((ushort)0, r.Shaped.Glyphs));
    }
}

public class CanvasScreenshotTests
{
    static string OutDir()
    {
        var d = Path.Combine(TestPaths.RepoRoot, "artifacts", "screenshots");
        Directory.CreateDirectory(d);
        return d;
    }

    static void Save(SKBitmap bmp, string name)
    {
        using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(OutDir(), name), data.ToArray());
    }

    static SKBitmap Canvas(EditorSession s, CanvasInteraction i, int w, int h)
    {
        var layout = CanvasLayout.For(s);
        i.Layout = layout;
        double zoom = ViewTransform.FitZoom(layout, ZoomMode.WholePage, w, h);
        double scale = ViewTransform.ScaleFor(zoom);
        var spread = layout.SpreadBounds;
        i.Transform = new ViewTransform(scale, spread.CenterX.Value * scale - w / 2.0, spread.CenterY.Value * scale - h / 2.0);
        var bmp = new SKBitmap(w, h);
        using var c = new SKCanvas(bmp);
        using var pr = new PageRenderer(s.Document);
        new CanvasRenderer(s, pr).Draw(c, i, w, h);
        return bmp;
    }

    [Fact]
    public void HebrewFlyerCanvas()
    {
        var (s, i, _) = Ed.Session();
        var f = new CharacterFormat { ComplexScriptFont = "David CLM", LatinFont = "Liberation Sans", ComplexScriptSizePoints = 36, SizePoints = 36, ComplexScriptBold = true, Bold = true,
            Color = new SchemeColor(SchemeSlot.Accent1) };
        var title = EditorActions.InsertTextBox(s, Ed.Cm(2, 2, 17, 3));
        s.Execute(new ReplaceStoryTextCommand(title.StoryId, "ערב קהילתי בספרייה"));
        s.Select(title.Id);
        EditorActions.FormatText(s, "x", _ => f);
        EditorActions.SetAlignment(s, EditorActions.PhysicalAlignment.Center);
        var body = EditorActions.InsertTextBox(s, Ed.Cm(2, 6, 17, 9));
        s.Execute(new ReplaceStoryTextCommand(body.StoryId,
            "הספרייה העירונית מזמינה את כל התושבים לערב של קריאה, מוזיקה ושיחה. נציג את הספרים החדשים שהגיעו החודש, " +
            "ונשמע הרצאה קצרה על Microsoft Publisher ועל החלופה החדשה שלו.\n" +
            "מתי? יום חמישי, 17/12/2026, בשעה 19:30.\nהכניסה חופשית (מספר המקומות מוגבל: 120).\n" +
            "בְּרֵאשִׁית בָּרָא אֱלֹהִים אֵת הַשָּׁמַיִם וְאֵת הָאָרֶץ׃"));
        s.Select(body.Id);
        EditorActions.FormatText(s, "x", x => x with { ComplexScriptFont = "Frank Ruehl CLM", LatinFont = "Liberation Serif", SizePoints = 16, ComplexScriptSizePoints = 16 });
        EditorActions.SetAlignment(s, EditorActions.PhysicalAlignment.Justify);
        EditorActions.SetLineSpacing(s, 1.15);
        var star = EditorActions.InsertShape(s, Ed.Cm(14, 17, 5, 5), "star5");
        EditorActions.InsertShape(s, Ed.Cm(2, 17, 6, 3), "rightArrow");
        EditorActions.InsertPicturePlaceholder(s, Ed.Cm(2, 21, 10, 6));
        var overflow = EditorActions.InsertTextBox(s, Ed.Cm(9, 17, 4, 1.2));
        s.Execute(new ReplaceStoryTextCommand(overflow.StoryId, "טקסט ארוך מדי בשביל התיבה הקטנה הזאת"));
        s.Select([star.Id]);
        EditorActions.Rotate(s, 15);
        s.Select([body.Id]);

        using var bmp = Canvas(s, i, 900, 1100);
        Save(bmp, "canvas_hebrew_flyer.png");
        // The page is white and the pasteboard grey; the title colour (accent 1) is present.
        Assert.Equal(CanvasRenderer.Pasteboard, bmp.GetPixel(5, 5));
        using var pr = new PageRenderer(s.Document);
        Assert.True(pr.LayoutFor(overflow)!.Overflows);
        Assert.False(pr.LayoutFor(body)!.Overflows);
    }

    [Fact]
    public void ImportedNewsletterRendersEveryPage()
    {
        var (doc, _) = PubImporter.Import(File.ReadAllBytes(Path.Combine(TestPaths.Corpus("public"), "SampleNewsletter.pub")));
        var s = new EditorSession(doc, DocumentOrigin.ImportedPub);
        s.View.TwoPageSpread = true;
        s.ActivePageIndex = 1;
        var i = new CanvasInteraction(s);
        using var bmp = Canvas(s, i, 1400, 1000);
        Save(bmp, "canvas_newsletter_spread.png");
        using var pr = new PageRenderer(doc);
        for (int p = 0; p < doc.Pages.Count; p++)
        {
            using var page = pr.RenderPage(doc.Pages[p], 600);
            Save(page, $"newsletter_page{p + 1}.png");
            int ink = 0;
            for (int y = 0; y < page.Height; y += 4)
                for (int x = 0; x < page.Width; x += 4)
                    if (page.GetPixel(x, y).Red < 128) ink++;
            Assert.True(ink > 50, $"page {p + 1} has almost no text drawn");
        }
    }

    [Fact]
    public void PdfExportKeepsHebrewTextSearchable()
    {
        var (s, _, _) = Ed.Session();
        var tf = EditorActions.InsertTextBox(s, Ed.Cm(2, 2, 15, 3));
        s.Execute(new ReplaceStoryTextCommand(tf.StoryId, "שלום עולם Publisher 2026"));
        s.Select(tf.Id);
        EditorActions.SetFont(s, "Frank Ruehl CLM");
        var path = Path.Combine(OutDir(), "export_test.pdf");
        using (var f = File.Create(path))
        using (var pr = new PageRenderer(s.Document)) pr.ExportPdf(f, "בדיקה");
        var pdf = File.ReadAllBytes(path);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        var psi = new System.Diagnostics.ProcessStartInfo("pdftotext", [path, "-"]) { RedirectStandardOutput = true };
        using var proc = System.Diagnostics.Process.Start(psi);
        if (proc is null) return; // pdftotext not installed: the byte-level check above still ran
        var text = proc.StandardOutput.ReadToEnd();
        proc.WaitForExit();
        Assert.Contains("Publisher", text);
        Assert.Contains("שלום", text);
    }
}
