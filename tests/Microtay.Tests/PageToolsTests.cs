using System.Diagnostics;
using Microtay.Document;
using Microtay.Editor;
using Microtay.Editor.Commands;
using Microtay.History;
using Microtay.IO.Native;
using Microtay.Rendering;
using SkiaSharp;

namespace Microtay.Tests;

public class PageToolsTests
{
    static readonly CommandRegistry Reg = StandardCommands.Create();

    static (EditorApp A, FakeHost H) App(int pages = 1)
    {
        var h = new FakeHost();
        var a = new EditorApp(h);
        for (int i = 1; i < pages; i++) EditorActions.InsertPage(a.Session, after: true);
        a.Session.ActivePageIndex = 0;
        return (a, h);
    }

    static SKBitmap Render(Publication doc, Page page)
    {
        using var r = new PageRenderer(doc);
        var bmp = new SKBitmap((int)PageRenderer.Pt(doc.PageSetup.Width), (int)PageRenderer.Pt(doc.PageSetup.Height));
        using var c = new SKCanvas(bmp);
        r.DrawPage(c, page, screen: false);
        return bmp;
    }

    static SKPoint Px(double xCm, double yCm) => new((float)(xCm / 2.54 * 72), (float)(yCm / 2.54 * 72));

    [Fact]
    public void MasterObjectsShowOnEveryPageAndAreEditedInMasterView()
    {
        var (a, _) = App(pages: 2);
        var s = a.Session;
        Assert.True(Reg["ViewMasterView"].Run(a));
        Assert.True(s.EditingMaster);
        Assert.Equal("A", s.ActiveMaster!.Name);
        var shape = EditorActions.InsertShape(s, Ed.Cm(1, 1, 3, 3), "rect");
        s.Select(shape.Id);
        EditorActions.SetFill(s, Fill.Solid(new RgbColor(255, 0, 0)));
        Assert.Contains(shape, s.ActiveMaster.Shapes);
        Assert.Empty(s.ActivePage.Shapes);

        Assert.True(Reg["ViewNormalView"].Run(a));
        Assert.False(s.EditingMaster);
        Assert.Empty(s.Selection);
        // Not selectable on the page, but drawn on both pages.
        EditorActions.SelectAll(s);
        Assert.Empty(s.Selection);
        foreach (var page in s.Document.Pages)
        {
            using var bmp = Render(s.Document, page);
            var p = Px(2.5, 2.5);
            Assert.Equal(new SKColor(255, 0, 0), bmp.GetPixel((int)p.X, (int)p.Y));
        }
        // A page set to no master shows none of it.
        s.ActivePageIndex = 1;
        Reg["MasterPageGallery"].Run(a, "none");
        using (var bmp = Render(s.Document, s.Document.Pages[1])) Assert.Equal(SKColors.White, bmp.GetPixel((int)Px(2.5, 2.5).X, (int)Px(2.5, 2.5).Y));
        Assert.Null(s.ActiveMaster);
        Assert.False(Reg["ViewMasterView"].IsChecked!(a));
    }

    [Fact]
    public void SecondMasterForOnePage()
    {
        var (a, _) = App(pages: 2);
        var s = a.Session;
        PageTools.SetMasterView(s, true);
        PageTools.SetMasterView(s, false);
        s.ActivePageIndex = 1;
        Reg["MasterPageGallery"].Run(a, "new");
        Assert.True(s.EditingMaster);
        Assert.Equal("B", s.ActiveMaster!.Name);
        Assert.Equal("A", s.Document.MasterFor(s.Document.Pages[0])!.Name);
        var choices = Reg["MasterPageGallery"].Choices!(a);
        Assert.Contains(choices, c => c.Label == "עמוד מאסטר A");
        Reg["MasterPageGallery"].Run(a, s.Document.MasterPages[0].Id.Value.ToString());
        Assert.Equal("A", s.ActiveMaster!.Name);
        Assert.Null(s.ActivePage.MasterId); // the first master is the default
    }

    [Fact]
    public void FooterWithPageNumberIsOnTheMasterAndNumbersEachPage()
    {
        var (a, _) = App(pages: 3);
        var s = a.Session;
        Assert.True(Reg["PageNumbersGalleryPublisher"].Run(a, "footer"));
        Assert.True(s.EditingMaster);
        var footer = Assert.Single(s.ActiveMaster!.Shapes.OfType<TextFrame>());
        Assert.Equal(PageTools.FooterName, footer.Name);
        Assert.True(footer.Bounds.Y.Value > (s.Document.PageSetup.Height - s.ActivePage.Margins.Bottom).Value - Emu.FromCentimeters(0.1).Value);
        Assert.Equal(StoryText.PageNumberField.ToString(), s.Document.Stories[footer.StoryId].PlainText);
        // Again: the same footer, no second number.
        Reg["PageNumbersGalleryPublisher"].Run(a, "footer");
        Assert.Single(s.ActiveMaster.Shapes);
        Assert.Single(s.Document.Stories[footer.StoryId].PlainText);
        // The header goes in the top margin.
        var header = PageTools.HeaderFooter(s, header: true);
        Assert.True(header.Bounds.Bottom <= s.ActivePage.Margins.Top);
        TextEditor.Type(s, "עלון החוג");
        PageTools.SetMasterView(s, false);

        var dir = Path.Combine(TestPaths.RepoRoot, "artifacts", "pdf");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "master_footer.pdf");
        using (var f = File.Create(path))
        using (var pr = new PageRenderer(s.Document)) pr.ExportPdf(f, "footer");
        for (int page = 1; page <= 3; page++)
        {
            var text = Run("pdftotext", "-f", page.ToString(), "-l", page.ToString(), path, "-");
            if (text is null) return; // poppler-utils not installed
            Assert.Contains(page.ToString(), text);
            Assert.Contains("עלון", text);
        }
    }

    static string? Run(string tool, params string[] args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(tool, args) { RedirectStandardOutput = true, RedirectStandardError = true });
            if (p is null) return null;
            var o = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            return o;
        }
        catch (System.ComponentModel.Win32Exception) { return null; }
    }

    [Fact]
    public void PageSetupDialogChangesSizeOrientationMarginsAndBindingAsOneStep()
    {
        var (a, h) = App(pages: 2);
        var s = a.Session;
        h.Answer("ok", ("size", "A5"), ("orientation", "landscape"), ("top", "3"), ("binding", "ltr"));
        Assert.True(Reg["PageSetupDialog"].Run(a));
        Assert.InRange(s.Document.PageSetup.Width.ToCentimeters(), 20.99, 21.01);
        Assert.InRange(s.Document.PageSetup.Height.ToCentimeters(), 14.79, 14.81);
        Assert.All(s.Document.Pages, p => Assert.Equal(Emu.FromCentimeters(3), p.Margins.Top));
        Assert.Equal(Binding.LeftToRight, s.Document.Binding);
        Assert.Equal("A5", PageTools.PageSetupFields(s).Single(f => f.Key == "size").Value);
        s.History.Undo();
        Assert.Equal(PageSetup.A4Portrait, s.Document.PageSetup);
        Assert.Equal(Binding.RightToLeft, s.Document.Binding);
        Assert.All(s.Document.Pages, p => Assert.Equal(Margins.Default, p.Margins));
    }

    [Fact]
    public void GridGuidesAndSnapping()
    {
        Assert.Equal([new Emu(400), new Emu(500)], PageTools.GridLines(new Emu(0), new Emu(900), 2, new Emu(100)));
        Assert.Equal(4, PageTools.GridLines(new Emu(0), new Emu(1000), 3, new Emu(50)).Count());
        var (a, h) = App();
        Reg["LayoutGuidesGallery"].Run(a, "c3");
        Assert.Equal(3, a.Session.Document.Guides.Columns);
        h.Answer("ok", ("rows", "2"), ("baseline", "18"), ("offset", "6"));
        Reg["LayoutGuidesGallery"].Run(a, "dialog");
        var g = a.Session.Document.Guides;
        Assert.Equal((3, 2, 18.0, 6.0), (g.Columns, g.Rows, Math.Round(g.BaselineSpacing.ToPoints(), 3), Math.Round(g.BaselineOffset.ToPoints(), 3)));
        a.Session.History.Undo();
        Assert.Equal(1, a.Session.Document.Guides.Rows);

        // Dragging an object near a column guide snaps its edge to it.
        var (s, i, pl) = Ed.Session();
        PageTools.SetGuides(s, s.Document.Guides with { Columns = 2, ColumnGap = Emu.Zero });
        var mb = s.MarginBox(0);
        long mid = mb.X.Value + mb.Width.Value / 2;
        var shape = EditorActions.InsertShape(s, new EmuRect(new(mid - Emu.FromCentimeters(4).Value), Emu.FromCentimeters(10), Emu.FromCentimeters(3), Emu.FromCentimeters(2)), "rect");
        s.Select(shape.Id);
        var from = (X: shape.Bounds.X.Value / (double)Emu.FromCentimeters(1).Value + 1, Y: 11.0); // inside, away from the resize handles
        Ed.Drag(i, pl, from, (from.X + 0.98, from.Y), steps: 4); // ends 0.02 cm short of the guide
        Assert.Equal(mid, shape.Bounds.Right.Value);
    }

    [Fact]
    public void ParagraphsAlignedToTheBaselineGridSitOnGuides()
    {
        var (s, _, _) = Ed.Session();
        var r = new PageRenderer(s.Document);
        PageTools.SetGuides(s, s.Document.Guides with { BaselineSpacing = Emu.FromPoints(20), BaselineOffset = Emu.FromPoints(5) });
        var f = EditorActions.InsertTextBox(s, Ed.Cm(3, 3.3, 10, 8));
        s.Execute(new ReplaceStoryTextCommand(f.StoryId, "שורה ראשונה\nשורה שנייה\nשלישית"));
        var paras = s.Document.Stories[f.StoryId].Paragraphs;
        s.Execute(new SetParagraphFormatsCommand(paras.ToDictionary(p => p, p => p.Format with { AlignToBaselineGrid = true }), "x"));
        r.Sync(s.History.Version);
        float origin = PageRenderer.Pt(s.ActivePage.Margins.Top) + 5;
        var lines = r.LayoutFor(f)!.TextLines;
        Assert.Equal(3, lines.Count);
        foreach (var l in lines)
        {
            float k = (l.Baseline - origin) / 20;
            Assert.InRange(k - MathF.Round(k), -0.01f, 0.01f);
        }
        Assert.InRange(lines[1].Baseline - lines[0].Baseline, 19.9f, 20.1f); // 12 pt text: one guide per line

        // Without the setting the lines are where the text puts them.
        s.Execute(new SetParagraphFormatsCommand(paras.ToDictionary(p => p, p => p.Format with { AlignToBaselineGrid = false }), "x"));
        r.Sync(s.History.Version);
        Assert.True(r.LayoutFor(f)!.TextLines[1].Baseline - r.LayoutFor(f)!.TextLines[0].Baseline < 19);
    }

    [Fact]
    public void FontSchemeChangesSchemeFontsAndKeepsChosenOnes()
    {
        var (a, _) = App();
        var s = a.Session;
        var f = EditorActions.InsertTextBox(s, Ed.Cm(2, 2, 12, 6));
        s.Execute(new ReplaceStoryTextCommand(f.StoryId, "כותרת\nגוף\nמיוחד"));
        var story = s.Document.Stories[f.StoryId];
        s.Execute(new SetParagraphFormatsCommand(new Dictionary<Paragraph, ParagraphFormat> { [story.Paragraphs[0]] = story.Paragraphs[0].Format with { StyleName = "כותרת 1" } }, "x"));
        s.Execute(new StoryEditCommand(f.StoryId, "x", st => st.Paragraphs[2].Runs[0].Format = st.Paragraphs[2].Runs[0].Format with { ComplexScriptFont = "Gisha" }));
        Assert.True(Reg["SchemeFontsGallery"].Run(a, "קלאסי"));
        Assert.Equal("FrankRuehl", story.Paragraphs[0].Runs[0].Format.ComplexScriptFont);
        Assert.Equal("David", story.Paragraphs[1].Runs[0].Format.ComplexScriptFont);
        Assert.Equal("Times New Roman", story.Paragraphs[1].Runs[0].Format.LatinFont);
        Assert.Equal("Gisha", story.Paragraphs[2].Runs[0].Format.ComplexScriptFont);
        Assert.Equal("FrankRuehl", StyleActions.Resolve(s.Document, "כותרת 1")!.Character.ComplexScriptFont);
        Assert.Equal("David", StyleActions.Resolve(s.Document, "גוף טקסט")!.Character.ComplexScriptFont);
        // From one scheme to the next.
        Reg["SchemeFontsGallery"].Run(a, "פשוט");
        Assert.Equal("Miriam", story.Paragraphs[0].Runs[0].Format.ComplexScriptFont);
        Assert.Equal("Miriam", story.Paragraphs[1].Runs[0].Format.ComplexScriptFont);
        s.History.Undo(); s.History.Undo();
        Assert.Equal("David", story.Paragraphs[0].Runs[0].Format.ComplexScriptFont);
        Assert.Equal(FontScheme.Default, s.Document.FontScheme);
    }

    static string PngFile(SKColor color)
    {
        using var bmp = new SKBitmap(40, 30);
        bmp.Erase(color);
        using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
        var path = Path.Combine(Path.GetTempPath(), $"mt-bg-{Guid.NewGuid():N}.png");
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    [Fact]
    public void PictureBackgroundOnAPageOrTheMaster()
    {
        var (a, h) = App(pages: 2);
        var s = a.Session;
        h.OpenPaths.Enqueue(PngFile(new SKColor(0, 128, 255)));
        Assert.True(Reg["ApplyImageToBackgroundMenu"].Run(a, "fill"));
        Assert.Equal(FillKind.Picture, s.ActivePage.Background.Kind);
        using (var bmp = Render(s.Document, s.Document.Pages[0])) Assert.Equal(new SKColor(0, 128, 255), bmp.GetPixel(100, 100));
        using (var bmp = Render(s.Document, s.Document.Pages[1])) Assert.Equal(SKColors.White, bmp.GetPixel(100, 100));
        Assert.Contains(Reg["ApplyImageToBackgroundMenu"].Choices!(a), c => c.Arg == "remove");
        Reg["ApplyImageToBackgroundMenu"].Run(a, "remove");
        Assert.Equal(FillKind.None, s.ActivePage.Background.Kind);

        // On the master (tiled): every page gets it.
        PageTools.SetMasterView(s, true);
        h.OpenPaths.Enqueue(PngFile(new SKColor(10, 200, 30)));
        Reg["ApplyImageToBackgroundMenu"].Run(a, "tile");
        Assert.True(s.ActiveMaster!.Background.Tile);
        Assert.Equal(FillKind.None, s.ActivePage.Background.Kind);
        using (var bmp = Render(s.Document, s.Document.Pages[1])) Assert.Equal(new SKColor(10, 200, 30), bmp.GetPixel(300, 400));
    }

    [Fact]
    public void MastersGuidesAndSchemesAreSaved()
    {
        var (a, _) = App(pages: 2);
        var s = a.Session;
        PageTools.HeaderFooter(s, header: true);
        TextEditor.Type(s, "כותרת");
        PageTools.SetMasterView(s, false);
        s.ActivePageIndex = 1;
        Reg["MasterPageGallery"].Run(a, "none");
        PageTools.SetGuides(s, s.Document.Guides with { Columns = 4 });
        PageTools.ApplyFontScheme(s, PageTools.FontSchemes[2]);
        var ms = new MemoryStream();
        MtpPackage.Write(s.Document, ms);
        ms.Position = 0;
        var doc = MtpPackage.Read(ms);
        Assert.Equal("כותרת", doc.Stories[doc.MasterPages[0].Shapes.OfType<TextFrame>().Single().StoryId].PlainText);
        Assert.True(doc.Pages[1].IgnoreMaster);
        Assert.Equal(4, doc.Guides.Columns);
        Assert.Equal("מודרני", doc.FontScheme.Name);
    }

    [Fact]
    public void MasterViewAndGuidesDrawOnTheCanvas()
    {
        var (s, i, _) = Ed.Session();
        var pr = new PageRenderer(s.Document);
        s.TextGeometry = new TextGeometry(pr, s);
        PageTools.SetGuides(s, s.Document.Guides with { Columns = 3, Rows = 2 });
        s.View.ShowBaselineGuides = true;
        PageTools.HeaderFooter(s, header: true);
        TextEditor.Type(s, "עלון החוג — כותרת עליונה במאסטר");
        TextEditor.End(s);
        var v = new CanvasViewport(s, i);
        v.Update(560, 760);
        using var bmp = new SKBitmap(560, 760);
        using (var c = new SKCanvas(bmp)) new CanvasRenderer(s, pr).Draw(c, i, 560, 760);
        int banner = 0, grid = 0;
        for (int y = 0; y < 760; y++) for (int x = 0; x < 560; x++)
        {
            var p = bmp.GetPixel(x, y);
            if (p == new SKColor(0xFF, 0xF4, 0xCC)) banner++;
            if (p.Blue > 180 && p.Red < 100 && p.Green > 110 && p.Green < 170) grid++;
        }
        Assert.True(banner > 500);
        Assert.True(grid > 200);
        var dir = Path.Combine(TestPaths.RepoRoot, "artifacts", "screenshots");
        Directory.CreateDirectory(dir);
        using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(dir, "master_view_and_guides.png"), data.ToArray());
    }
}
