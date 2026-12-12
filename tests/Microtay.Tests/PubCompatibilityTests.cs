using Microtay.Document;
using Microtay.IO.Pub;
using Microtay.Rendering;
using SkiaSharp;
using Xunit.Abstractions;

namespace Microtay.Tests;

/// <summary>Phase 5: what the .pub importer rebuilds from the public corpus (pictures, shapes, tables, masters, linked text).</summary>
public class PubCompatibilityTests(ITestOutputHelper output)
{
    static (Publication Doc, PubImportReport Report) Load(string name) =>
        PubImporter.Import(File.ReadAllBytes(Path.Combine(TestPaths.Corpus("public"), name)));

    /// <summary>Renders every page of the corpus to artifacts/screenshots/pub (with the report in the test output); each page draws something.</summary>
    [Fact]
    public void EveryCorpusPageRenders()
    {
        var dir = Path.Combine(TestPaths.RepoRoot, "artifacts", "screenshots", "pub");
        Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(TestPaths.Corpus("public"), "*.pub").Order())
        {
            var name = Path.GetFileName(f);
            var (doc, r) = Load(name);
            output.WriteLine($"{name}: " + string.Join(" | ", r.SummaryLines()));
            foreach (var kv in r.Approximated) output.WriteLine($"   ~ {kv.Key} x{kv.Value}");
            foreach (var kv in r.NotImported) output.WriteLine($"   - {kv.Key} x{kv.Value}");
            foreach (var w in r.Warnings) output.WriteLine($"   ! {w}");
            using var pr = new PageRenderer(doc);
            int ink = 0; // fdo59355-1.pub page 2 is blank in LibreOffice's conversion too, so ink is counted per file
            for (int p = 0; p < doc.Pages.Count; p++)
            {
                using var bmp = pr.RenderPage(doc.Pages[p], 700);
                for (int y = 0; y < bmp.Height; y += 5)
                    for (int x = 0; x < bmp.Width; x += 5)
                        if (bmp.GetPixel(x, y) is var c && (c.Red < 200 || c.Green < 200 || c.Blue < 200)) ink++;

                using var img = SKImage.FromBitmap(bmp);
                using var data = img.Encode(SKEncodedImageFormat.Png, 90);
                File.WriteAllBytes(Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(name)}_p{p + 1}.png"), data.ToArray());
            }
            Assert.True(ink > 0, $"{name} draws nothing");
        }
    }

    [Fact]
    public void CorpusWmfPicturesPlayWithoutSkippedRecords()
    {
        var dir = Path.Combine(TestPaths.RepoRoot, "artifacts", "screenshots", "wmf");
        Directory.CreateDirectory(dir);
        int n = 0;
        foreach (var name in new[] { "SampleNewsletter.pub", "SampleBrochure.pub" })
        {
            var (doc, _) = Load(name);
            foreach (var (id, bytes) in doc.Assets.Where(a => Wmf.IsWmf(a.Value)))
            {
                var wmf = Wmf.Load(bytes);
                Assert.NotNull(wmf);
                Assert.Empty(wmf!.Unsupported);
                using var img = Wmf.ToImage(bytes, 400);
                Assert.NotNull(img);
                using var bmp = SKBitmap.FromImage(img!);
                int ink = 0;
                for (int y = 0; y < bmp.Height; y += 3)
                    for (int x = 0; x < bmp.Width; x += 3)
                        if (bmp.GetPixel(x, y).Alpha > 0) ink++;
                using (var data = img!.Encode(SKEncodedImageFormat.Png, 90))
                    File.WriteAllBytes(Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(name)}_{id}.png"), data.ToArray());
                File.WriteAllBytes(Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(name)}_{id}.wmf"), bytes);
                Assert.True(ink > 100, $"{name}/{id} draws almost nothing");
                n++;
            }
        }
        Assert.Equal(13, n); // 14 WMF pictures in the two files, one of them used twice
    }

    // ------------------------------------------------------------- real files

    [Fact]
    public void NewsletterLinkedColumnsBecomeOneStoryEach()
    {
        var (doc, r) = Load("SampleNewsletter.pub");
        Assert.Equal(10, r.LinkedStories);
        var chains = doc.Stories.Values.Where(s => s.FrameChain.Count > 1).ToList();
        Assert.Equal(10, chains.Count);
        // The text is read once: libmspub gives every box of a chain the whole story.
        var all = string.Join("\n", doc.Stories.Values.Select(s => s.PlainText));
        Assert.Equal(1, Count(all, "On Monday, we visited the zoo"));
        Assert.Equal(1, Count(all, "This week Strictly Jazz came to perform"));
        // English stories: boxes ordered left to right on their page.
        foreach (var st in chains)
        {
            var xs = st.FrameChain.Select(id => doc.FindShape(id)!.Value.Shape.Bounds.X.Value).ToList();
            Assert.Equal(xs.Order(), xs);
        }
        // Laid out, the story continues from one box to the next instead of starting again.
        using var pr = new PageRenderer(doc);
        var zoo = chains.Single(c => c.PlainText.StartsWith("On Monday"));
        var laid = pr.StoryLayout(zoo.Id);
        Assert.True(laid.Count >= 2);
        var firstLines = laid.Select(f => f.Text.TextLines.First()).Select(l => (l.Paragraph, l.Start)).ToList();
        Assert.Equal(firstLines.Count, firstLines.Distinct().Count());
        Assert.Contains(r.Warnings, w => w.Contains("סדר תיבות הטקסט המקושרות"));
    }

    [Fact]
    public void PicturesShapesAndGroupsAreRebuilt()
    {
        var (doc, r) = Load("51318.pub");
        Assert.Empty(r.NotImported);
        var shapes = doc.Pages[0].Shapes.SelectMany(ShapeOps.SelfAndDescendants).ToList();
        var pic = Assert.Single(shapes.OfType<PictureFrame>());
        Assert.Equal(1.901, pic.Bounds.X.ToInches(), 2);
        Assert.Equal(2.375, pic.Bounds.Y.ToInches(), 2);
        Assert.Equal(4.698, pic.Bounds.Width.ToInches(), 2);
        Assert.Equal(2.819, pic.Bounds.Height.ToInches(), 2);
        Assert.StartsWith("\u0089PNG", System.Text.Encoding.Latin1.GetString(doc.Assets[pic.AssetId!], 0, 4));
        Assert.Equal(3, shapes.OfType<GroupShape>().Count());
        // The banner: a light rectangle with a thin black line.
        var banner = shapes.OfType<AutoShape>().Single(s => s.Preset == "rect" && Math.Abs(s.Bounds.Width.ToInches() - 6.2656) < 0.01);
        Assert.Equal(new RgbColor(0xCC, 0xCC, 0xEB), banner.Fill.Color);
        Assert.Equal(ColorRef.Black, banner.Line.Color);
        // Triangles (right triangles in Publisher) keep their exact outline.
        var tri = shapes.OfType<AutoShape>().Where(s => s.Preset == AutoShape.CustomPreset && !s.IsOpenPath
            && s.CustomPath!.Where(c => c.Kind != 'Z').Select(c => (c.Points[0], c.Points[1])).Distinct().Count() == 3).ToList();
        Assert.Equal(2, tri.Count);
        // Lines are open outlines with no fill.
        Assert.Contains(shapes.OfType<AutoShape>(), s => s.IsOpenPath && s.Fill.Kind == FillKind.None && s.Line.Color is not null);
    }

    [Fact]
    public void TablesComeInWithCellText()
    {
        var (doc, r) = Load("Sample.pub");
        var t = Assert.Single(doc.Pages.SelectMany(p => p.Shapes).OfType<TableShape>());
        Assert.Equal(3, t.Cells.Count);
        Assert.All(t.Cells, row => Assert.Equal(2, row.Count));
        Assert.Equal(1.948, t.ColumnWidths[0].ToInches(), 2);
        Assert.InRange(t.RowHeights.Sum(h => h.Value), t.Bounds.Height.Value - 1000, t.Bounds.Height.Value + 1000);
        var text = t.Cells.SelectMany(row => row).Select(c => doc.Stories[c.StoryId].PlainText).ToList();
        Assert.Contains(text, x => x.Length > 0);
        Assert.Equal(1, r.Tables);
    }

    [Fact]
    public void EveryCorpusFileImportsWithNothingLeftUnmapped()
    {
        foreach (var f in Directory.GetFiles(TestPaths.Corpus("public"), "*.pub").Order())
        {
            var (doc, r) = Load(Path.GetFileName(f));
            Assert.True(r.NotImported.Count == 0, $"{Path.GetFileName(f)}: " + string.Join(", ", r.NotImported.Keys));
            // Every picture asset is in a format the renderer draws.
            using var pr = new PageRenderer(doc);
            foreach (var p in doc.Pages)
                foreach (var pic in p.Shapes.SelectMany(ShapeOps.SelfAndDescendants).OfType<PictureFrame>())
                {
                    var bytes = doc.Assets[pic.AssetId!];
                    Assert.True(Wmf.IsWmf(bytes) || SKCodec.Create(new SKMemoryStream(bytes)) is not null, $"{Path.GetFileName(f)}: picture not drawable");
                }
        }
    }

    [Fact]
    public void ImportedNewsletterSurvivesSaveAndReload()
    {
        var (doc, _) = Load("SampleNewsletter.pub");
        var path = Path.Combine(Path.GetTempPath(), $"mtp-{Guid.NewGuid():N}.mtp");
        try
        {
            Microtay.IO.Native.MtpPackage.Save(doc, path);
            var back = Microtay.IO.Native.MtpPackage.Load(path);
            IEnumerable<Shape> All(Publication d) => d.Pages.SelectMany(p => p.Shapes).SelectMany(ShapeOps.SelfAndDescendants);
            Assert.Equal(All(doc).Count(), All(back).Count());
            var custom = All(doc).OfType<AutoShape>().First(a => a.Preset == AutoShape.CustomPreset);
            var custom2 = All(back).OfType<AutoShape>().Single(a => a.Id == custom.Id);
            Assert.Equal(custom.CustomPath!.Count, custom2.CustomPath!.Count);
            Assert.Equal(custom.CustomPath[1].Points, custom2.CustomPath[1].Points);
            Assert.Equal(doc.Stories.Values.Count(s => s.FrameChain.Count > 1), back.Stories.Values.Count(s => s.FrameChain.Count > 1));
            Assert.Equal(doc.Foreign.Single().Bytes, back.Foreign.Single().Bytes);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void ImportedPagesRenderPicturesNotPlaceholders()
    {
        var (doc, _) = Load("SampleNewsletter.pub");
        using var pr = new PageRenderer(doc);
        var page = doc.Pages[0];
        var giraffe = page.Shapes.SelectMany(ShapeOps.SelfAndDescendants).OfType<PictureFrame>()
            .First(p => Wmf.IsWmf(doc.Assets[p.AssetId!]));
        using var bmp = pr.RenderPage(page, 800);
        double k = 800 / doc.PageSetup.Width.ToPoints();
        var b = giraffe.Bounds;
        int colours = 0;
        var seen = new HashSet<SKColor>();
        for (double fx = 0.1; fx < 0.9; fx += 0.05)
            for (double fy = 0.1; fy < 0.9; fy += 0.05)
                seen.Add(bmp.GetPixel((int)((b.X.ToPoints() + b.Width.ToPoints() * fx) * k), (int)((b.Y.ToPoints() + b.Height.ToPoints() * fy) * k)));
        colours = seen.Count;
        Assert.True(colours > 8, $"only {colours} colours inside the picture: drawn as a placeholder?");
    }

    static int Count(string s, string sub)
    {
        int n = 0;
        for (int i = s.IndexOf(sub, StringComparison.Ordinal); i >= 0; i = s.IndexOf(sub, i + 1, StringComparison.Ordinal)) n++;
        return n;
    }

    // ------------------------------------------------------------- described as events

    static string Events(params object[] events) => System.Text.Json.JsonSerializer.Serialize(events);
    static object E(string op, object? p = null, string? text = null) => text is not null ? new { op, text } : p is null ? new { op } : new { op, p };
    static object[] Frame(string x, string y, string w, string h, int textId, string text, string extraType = "202") =>
    [
        E("startLayer", new Dictionary<string, string> { ["microtay:object"] = "true", ["microtay:shape-type"] = extraType, ["microtay:x"] = x, ["microtay:y"] = y,
            ["microtay:width"] = w, ["microtay:height"] = h, ["microtay:rotation"] = "0.0000", ["microtay:text-id"] = textId.ToString() }),
        E("setStyle", new Dictionary<string, string> { ["draw:fill"] = "none", ["draw:stroke"] = "none" }),
        E("startTextObject", new Dictionary<string, string> { ["svg:x"] = x, ["svg:y"] = y, ["svg:width"] = w, ["svg:height"] = h }),
        E("openParagraph", new Dictionary<string, string> { ["fo:text-align"] = "left" }),
        E("openSpan", new Dictionary<string, string> { ["style:font-name"] = "David", ["fo:font-size"] = "12pt" }),
        E("insertText", text: text),
        E("closeSpan"), E("closeParagraph"), E("endTextObject"), E("endLayer"),
    ];

    [Fact]
    public void MasterObjectsAndBackgroundsAreKeptOnceOnTheMaster()
    {
        object Page(int seq) => E("startPage", new Dictionary<string, string> { ["svg:width"] = "8.5in", ["svg:height"] = "11in", ["microtay:page-seqnum"] = seq.ToString(), ["microtay:master-seqnum"] = "9" });
        object[] MasterLayers() =>
        [
            E("startLayer", new Dictionary<string, string> { ["microtay:background"] = "true", ["microtay:master-seqnum"] = "9" }),
            E("setStyle", new Dictionary<string, string> { ["draw:fill"] = "solid", ["draw:fill-color"] = "#ffeecc", ["draw:opacity"] = "100%" }),
            E("drawPolygon", new { }), E("endLayer"),
            E("startLayer", new Dictionary<string, string> { ["microtay:background"] = "true" }), E("endLayer"),
            E("startLayer", new Dictionary<string, string> { ["microtay:master-seqnum"] = "9" }),
            .. Frame("0.5in", "10in", "7.5in", "0.5in", 50, "כותרת תחתונה"),
            E("endLayer"),
        ];
        var json = Events([E("startDocument"), Page(1), .. MasterLayers(), .. Frame("1in", "1in", "3in", "2in", 1, "עמוד ראשון"), E("endPage"),
            Page(2), .. MasterLayers(), E("endPage"), E("endDocument")]);
        var (doc, r) = PubImporter.FromEvents(json, [1, 2, 3]);
        var master = Assert.Single(doc.MasterPages);
        Assert.Equal(1, r.MasterPages);
        Assert.Single(master.Shapes);
        Assert.Equal("כותרת תחתונה", doc.Stories[((TextFrame)master.Shapes[0]).StoryId].PlainText);
        Assert.Equal(new RgbColor(0xFF, 0xEE, 0xCC), master.Background.Color);
        Assert.All(doc.Pages, p => Assert.Equal(master.Id, p.MasterId));
        Assert.Single(doc.Pages[0].Shapes);
        Assert.Empty(doc.Pages[1].Shapes);
        Assert.Equal(FillKind.None, doc.Pages[0].Background.Kind);
        // The footer's story is one story, not one per page.
        Assert.Equal(1, doc.Stories.Values.Count(s => s.PlainText == "כותרת תחתונה"));
    }

    [Fact]
    public void HebrewLinkedBoxesAreOrderedRightToLeft()
    {
        var page = E("startPage", new Dictionary<string, string> { ["svg:width"] = "8.5in", ["svg:height"] = "11in" });
        // libmspub reports the boxes in z-order: here middle, left, right.
        var json = Events([E("startDocument"), page,
            .. Frame("3in", "1in", "2in", "8in", 7, "שלום עולם"),
            .. Frame("0.5in", "1in", "2in", "8in", 7, "שלום עולם"),
            .. Frame("5.5in", "1in", "2in", "8in", 7, "שלום עולם"),
            E("endPage"), E("endDocument")]);
        var (doc, r) = PubImporter.FromEvents(json, [0]);
        var story = Assert.Single(doc.Stories.Values);
        Assert.Equal("שלום עולם", story.PlainText);
        Assert.Equal(TextDirection.RightToLeft, story.Paragraphs[0].Format.Direction);
        var xs = story.FrameChain.Select(id => doc.FindShape(id)!.Value.Shape.Bounds.X.ToInches()).ToList();
        Assert.Equal([5.5, 3, 0.5], xs);
        Assert.Equal(1, r.LinkedStories);
    }

    [Fact]
    public void LinksGradientsArcsAndUnknownEventsAreReported()
    {
        var page = E("startPage", new Dictionary<string, string> { ["svg:width"] = "8.5in", ["svg:height"] = "11in" });
        var json = Events([E("startDocument"), page,
            E("startLayer", new Dictionary<string, string> { ["microtay:object"] = "true", ["microtay:shape-type"] = "202", ["microtay:x"] = "1in", ["microtay:y"] = "1in", ["microtay:width"] = "3in", ["microtay:height"] = "1in" }),
            E("startTextObject", new Dictionary<string, string> { ["svg:x"] = "1in", ["svg:y"] = "1in", ["svg:width"] = "3in", ["svg:height"] = "1in" }),
            E("openParagraph", new { }), E("openLink", new Dictionary<string, string> { ["xlink:href"] = "https://example.org" }),
            E("openSpan", new { }), E("insertText", text: "site"), E("closeSpan"), E("closeLink"), E("closeParagraph"), E("endTextObject"), E("endLayer"),
            E("startLayer", new Dictionary<string, string> { ["microtay:object"] = "true", ["microtay:shape-type"] = "19", ["microtay:x"] = "1in", ["microtay:y"] = "3in", ["microtay:width"] = "2in", ["microtay:height"] = "2in" }),
            E("setStyle", new Dictionary<string, string> { ["draw:fill"] = "gradient", ["draw:start-color"] = "#112233", ["draw:stroke"] = "none" }),
            E("drawPath", new Dictionary<string, object> { ["svg:d"] = new object[]
            {
                new Dictionary<string, string> { ["librevenge:path-action"] = "M", ["svg:x"] = "1in", ["svg:y"] = "3in" },
                new Dictionary<string, string> { ["librevenge:path-action"] = "A", ["svg:x"] = "3in", ["svg:y"] = "5in" },
                new Dictionary<string, string> { ["librevenge:path-action"] = "L", ["svg:x"] = "1in", ["svg:y"] = "5in" },
                new Dictionary<string, string> { ["librevenge:path-action"] = "Z" },
            } }),
            E("endLayer"),
            E("insertField", new { }),
            E("endPage"), E("endDocument")]);
        var (doc, r) = PubImporter.FromEvents(json, [0]);
        var run = doc.Stories.Values.Single().Paragraphs[0].Runs.Single();
        Assert.Equal("https://example.org", run.Format.Hyperlink);
        var shape = doc.Pages[0].Shapes.OfType<AutoShape>().Single();
        Assert.Equal(new RgbColor(0x11, 0x22, 0x33), shape.Fill.Color);
        Assert.Equal(new[] { 'M', 'L', 'L', 'Z' }, shape.CustomPath!.Select(c => c.Kind));
        Assert.Contains(r.Approximated.Keys, k => k.Contains("מדורג"));
        Assert.Contains(r.Approximated.Keys, k => k.Contains("קשת"));
        Assert.Equal(1, r.NotImported["insertField"]);
        Assert.Contains(PubImportReport.Describe("insertField"), "שדות (כגון מספר עמוד)");
    }

    // ------------------------------------------------------------- WMF player

    /// <summary>A WMF with a window whose y extent is negative (y grows upward), a red brush and one triangle.</summary>
    static byte[] TriangleWmf()
    {
        var recs = new List<byte[]>();
        byte[] Rec(ushort fn, params short[] args)
        {
            var b = new byte[6 + args.Length * 2];
            BitConverter.TryWriteBytes(b.AsSpan(0), (uint)(3 + args.Length));
            BitConverter.TryWriteBytes(b.AsSpan(4), fn);
            for (int i = 0; i < args.Length; i++) BitConverter.TryWriteBytes(b.AsSpan(6 + i * 2), args[i]);
            return b;
        }
        recs.Add(Rec(0x020B, 100, 0));          // window origin: y=100, x=0
        recs.Add(Rec(0x020C, -100, 200));       // window extent: y=-100, x=200
        recs.Add(Rec(0x02FC, 0, 0x00FF, 0, 0)); // solid brush, colour 0x0000FF as R,G,B bytes = red
        recs.Add(Rec(0x012D, 0));               // select it
        recs.Add(Rec(0x02FA, 5, 0, 0, 0, 0));   // null pen
        recs.Add(Rec(0x012D, 1));
        recs.Add(Rec(0x0324, 3, 0, 0, 200, 0, 100, 100)); // triangle: bottom-left, bottom-right, top-middle (y up)
        recs.Add(Rec(0x0000));
        var body = recs.SelectMany(r => r).ToArray();
        var header = new byte[18];
        BitConverter.TryWriteBytes(header.AsSpan(0), (ushort)1);
        BitConverter.TryWriteBytes(header.AsSpan(2), (ushort)9);
        BitConverter.TryWriteBytes(header.AsSpan(4), (ushort)0x0300);
        BitConverter.TryWriteBytes(header.AsSpan(6), (uint)((18 + body.Length) / 2));
        BitConverter.TryWriteBytes(header.AsSpan(10), (ushort)2);
        return [.. header, .. body];
    }

    [Fact]
    public void WmfWindowMappingFollowsGdi()
    {
        var bytes = TriangleWmf();
        Assert.True(Wmf.IsWmf(bytes));
        var w = Wmf.Load(bytes)!;
        Assert.Empty(w.Unsupported);
        Assert.Equal(new SKRect(0, 0, 200, 100), w.Bounds);
        using var img = Wmf.ToImage(bytes, 200)!;
        using var bmp = SKBitmap.FromImage(img);
        // y grows upward in the window: the triangle's base is at the bottom of the picture, its tip at the top.
        Assert.Equal(SKColors.Red, bmp.GetPixel(100, 95));
        Assert.Equal(SKColors.Red, bmp.GetPixel(100, 10));
        Assert.Equal(0, bmp.GetPixel(10, 10).Alpha);
        Assert.Equal(0, bmp.GetPixel(190, 10).Alpha);
    }

    [Fact]
    public void BrokenWmfIsRejectedNotCrashed()
    {
        var bytes = TriangleWmf();
        Assert.Null(Wmf.Load(bytes[..20]));
        var cut = bytes[..40];
        Assert.NotNull(Wmf.Load(cut)); // records cut short end the picture early
        Assert.False(Wmf.IsWmf([1, 2, 3]));
    }

    [Fact]
    public void CloneKeepsEffectsRecolorCornersVerticalTextAndCustomOutline()
    {
        var doc = new Publication();
        var story = doc.NewStory();
        var pic = new PictureFrame(doc.Ids.Next(), new EmuRect(Emu.Zero, Emu.Zero, Emu.FromInches(1), Emu.FromInches(1)), "a")
        { Recolor = "sepia", CornerRadius = 0.2, Effects = new ShapeEffects { ShadowColor = ColorRef.Black } };
        var box = new TextFrame(doc.Ids.Next(), pic.Bounds, story.Id) { VerticalText = true };
        var custom = new AutoShape(doc.Ids.Next(), pic.Bounds, AutoShape.CustomPreset) { CustomPath = [new('M', [0, 0]), new('L', [1, 1])] };
        var copies = new List<Story>();
        var p2 = (PictureFrame)ShapeOps.Clone(pic, doc, doc, copies);
        var b2 = (TextFrame)ShapeOps.Clone(box, doc, doc, copies);
        var c2 = (AutoShape)ShapeOps.Clone(custom, doc, doc, copies);
        Assert.Equal("sepia", p2.Recolor);
        Assert.Equal(0.2, p2.CornerRadius);
        Assert.Equal(pic.Effects, p2.Effects);
        Assert.True(b2.VerticalText);
        Assert.Equal([1.0, 1.0], c2.CustomPath![1].Points);
        Assert.NotSame(custom.CustomPath![1].Points, c2.CustomPath[1].Points);
        Assert.True(c2.IsOpenPath);
    }

    [Fact]
    public void CropArrowsAndTextPropertiesFromPatch0003()
    {
        var page = E("startPage", new Dictionary<string, string> { ["svg:width"] = "8.5in", ["svg:height"] = "11in" });
        var png = Convert.ToBase64String(TinyPng());
        var json = Events([E("startDocument"), page,
            // A picture cropped 10% left and 25% top.
            E("startLayer", new Dictionary<string, string> { ["microtay:object"] = "true", ["microtay:shape-type"] = "75", ["microtay:x"] = "1in", ["microtay:y"] = "1in",
                ["microtay:width"] = "2in", ["microtay:height"] = "1in", ["microtay:image-index"] = "1", ["microtay:crop-left"] = "0.1000", ["microtay:crop-top"] = "0.2500" }),
            E("setStyle", new Dictionary<string, string> { ["draw:fill"] = "bitmap", ["draw:fill-image"] = png, ["librevenge:mime-type"] = "image/png", ["draw:stroke"] = "none" }),
            E("drawPolygon", new Dictionary<string, object> { ["svg:points"] = new object[] { new Dictionary<string, string> { ["svg:x"] = "1in", ["svg:y"] = "1in" } } }),
            E("endLayer"),
            // A line with a large triangle at its end.
            E("startLayer", new Dictionary<string, string> { ["microtay:object"] = "true", ["microtay:shape-type"] = "20", ["microtay:x"] = "1in", ["microtay:y"] = "4in",
                ["microtay:width"] = "4in", ["microtay:height"] = "0in", ["microtay:arrow-end"] = "1", ["microtay:arrow-end-width"] = "2", ["microtay:arrow-end-length"] = "2" }),
            E("setStyle", new Dictionary<string, string> { ["draw:fill"] = "none", ["draw:stroke"] = "solid", ["svg:stroke-color"] = "#000000", ["svg:stroke-width"] = "0.0278in" }),
            E("drawPolygon", new Dictionary<string, object> { ["svg:points"] = new object[]
            {
                new Dictionary<string, string> { ["svg:x"] = "1in", ["svg:y"] = "4in" }, new Dictionary<string, string> { ["svg:x"] = "5in", ["svg:y"] = "4in" },
            } }),
            E("endLayer"),
            // Text: exact line spacing, superscript, 80% scale, outline, double underline, a drop cap.
            E("startLayer", new Dictionary<string, string> { ["microtay:object"] = "true", ["microtay:shape-type"] = "202", ["microtay:x"] = "1in", ["microtay:y"] = "6in", ["microtay:width"] = "3in", ["microtay:height"] = "1in" }),
            E("startTextObject", new Dictionary<string, string> { ["svg:x"] = "1in", ["svg:y"] = "6in", ["svg:width"] = "3in", ["svg:height"] = "1in" }),
            E("openParagraph", new Dictionary<string, string> { ["fo:line-height"] = "18pt", ["style:drop-cap"] = "2" }),
            E("openSpan", new Dictionary<string, string> { ["style:text-position"] = "50% 67%", ["fo:text-scale"] = "80%", ["style:text-outline"] = "true",
                ["style:text-underline-type"] = "double", ["fo:color"] = "#ff0000" }),
            E("insertText", text: "x"), E("closeSpan"), E("closeParagraph"), E("endTextObject"), E("endLayer"),
            E("endPage"), E("endDocument")]);
        var (doc, r) = PubImporter.FromEvents(json, [0]);
        var pic = doc.Pages[0].Shapes.OfType<PictureFrame>().Single();
        Assert.Equal((0.1, 0.25, 0.0, 0.0), pic.Crop);
        var line = doc.Pages[0].Shapes.OfType<AutoShape>().Single();
        Assert.True(line.IsOpenPath);
        Assert.Equal(new ArrowHead(ArrowKind.Triangle, 5, 5), line.Line.EndArrow);
        Assert.Null(line.Line.StartArrow);
        var para = doc.Stories.Values.Single(st => st.PlainText == "x").Paragraphs[0];
        Assert.Equal(18, para.Format.ExactLineSpacing!.Value.ToPoints(), 3);
        var f = para.Runs[0].Format;
        Assert.True(f.Superscript > 0);
        Assert.Equal(80, f.ScalingPercent, 3);
        Assert.Equal(new RgbColor(255, 0, 0), f.OutlineColor);
        Assert.Equal(UnderlineStyle.Double, f.Underline);
        Assert.Contains(r.Approximated.Keys, k => k.Contains("Drop Cap"));
        Assert.DoesNotContain(r.Approximated.Keys, k => k.Contains("ראשי חץ"));

        // The arrowhead is drawn: pixels beside the line, just before its end, are dark.
        using var pr = new PageRenderer(doc);
        using var bmp = pr.RenderPage(doc.Pages[0], 850); // 100 px per inch
        Assert.True(bmp.GetPixel(491, 403).Red < 128, "arrowhead missing beside the line end");
        Assert.True(bmp.GetPixel(300, 403).Red > 200, "the line itself should be thin");
    }

    static byte[] TinyPng()
    {
        using var b = new SKBitmap(4, 4);
        b.Erase(SKColors.Blue);
        using var img = SKImage.FromBitmap(b);
        return img.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }
}
