using System.Runtime.InteropServices;
using Microtay.Document;
using Microtay.Editor;
using Microtay.History;
using Microtay.IO.Pub;
using Microtay.Rendering;
using SkiaSharp;

namespace Microtay.Tests;

/// <summary>
/// Phase 7: rendered pages compared with reference pictures in tests/golden/&lt;os&gt;/, to catch unintended
/// changes in layout or drawing. Fonts differ between systems, so each OS has its own references. Only Linux
/// references exist so far: on other systems the renders go to artifacts/golden and the test says it compared nothing.
/// To accept a deliberate change: MICROTAY_UPDATE_GOLDEN=1 dotnet test, then look at the new pictures before committing them.
/// </summary>
public class GoldenImageTests(Xunit.Abstractions.ITestOutputHelper output)
{
    const int Width = 600;
    const int ChannelTolerance = 32;
    const double MaxDifferentFraction = 0.004;

    static string Os => OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";

    public static IEnumerable<object[]> Cases() =>
    [
        ["SampleNewsletter.pub", 0], ["SampleNewsletter.pub", 1], ["SampleBrochure.pub", 0], ["51318.pub", 0],
        ["Sample.pub", 0], ["LinkAt10And20And30.pub", 0], ["hebrew-synthetic", 0],
    ];

    [Theory]
    [MemberData(nameof(Cases))]
    public void PageMatchesReference(string file, int page)
    {
        var doc = file == "hebrew-synthetic" ? HebrewPage() : PubImporter.Import(File.ReadAllBytes(Path.Combine(TestPaths.Corpus("public"), file))).Doc;
        using var r = new PageRenderer(doc);
        using var bmp = r.RenderPage(doc.Pages[page], Width);
        var name = $"{Path.GetFileNameWithoutExtension(file)}_p{page + 1}.png";
        var goldenDir = Path.Combine(TestPaths.RepoRoot, "tests", "golden", Os);
        var golden = Path.Combine(goldenDir, name);
        var outDir = Path.Combine(TestPaths.RepoRoot, "artifacts", "golden", Os);
        Directory.CreateDirectory(outDir);
        Save(bmp, Path.Combine(outDir, name));

        if (Environment.GetEnvironmentVariable("MICROTAY_UPDATE_GOLDEN") == "1")
        {
            Directory.CreateDirectory(goldenDir);
            Save(bmp, golden);
            File.WriteAllText(Path.Combine(goldenDir, "fonts.txt"), FontFingerprint(doc));
            output.WriteLine($"reference written: {golden}");
            return;
        }
        var fontsFile = Path.Combine(goldenDir, "fonts.txt");
        if (!Directory.Exists(goldenDir))
        {
            output.WriteLine($"No references for {Os} yet: nothing compared. Render saved to {outDir}.");
            return;
        }
        if (File.Exists(fontsFile) && File.ReadAllText(fontsFile).Trim() != FontFingerprint(doc))
        {
            output.WriteLine($"The references were made with other fonts ({File.ReadAllText(fontsFile).Trim()}; here: {FontFingerprint(doc)}): nothing compared.");
            return;
        }
        Assert.True(File.Exists(golden), $"missing reference {golden} (run with MICROTAY_UPDATE_GOLDEN=1 and review it)");
        using var expected = SKBitmap.Decode(golden);
        Assert.Equal((expected.Width, expected.Height), (bmp.Width, bmp.Height));
        var (diff, map) = Compare(expected, bmp);
        if (diff > MaxDifferentFraction)
        {
            Save(map, Path.Combine(outDir, Path.GetFileNameWithoutExtension(name) + "_diff.png"));
            Assert.Fail($"{name}: {diff:P2} of pixels differ (limit {MaxDifferentFraction:P2}); see artifacts/golden/{Os}");
        }
        output.WriteLine($"{name}: {diff:P3} of pixels differ");
    }

    [Fact]
    public void ComparisonNoticesAMovedObject()
    {
        var doc = HebrewPage();
        using var r1 = new PageRenderer(doc);
        using var a = r1.RenderPage(doc.Pages[0], Width);
        var shape = doc.Pages[0].Shapes.OfType<AutoShape>().First();
        shape.Bounds = shape.Bounds with { X = shape.Bounds.X + Emu.FromCentimeters(1) };
        using var r2 = new PageRenderer(doc);
        using var b = r2.RenderPage(doc.Pages[0], Width);
        Assert.Equal(0, Compare(a, a).Fraction);
        Assert.True(Compare(a, b).Fraction > MaxDifferentFraction);
    }

    /// <summary>The font files the default Latin and Hebrew fonts resolve to on this machine.</summary>
    static string FontFingerprint(Publication doc)
    {
        var fc = new FontCache();
        string Name(SKTypeface t) => $"{t.FamilyName} {(t.IsBold ? "Bold" : "Regular")}";
        return string.Join("; ", new[]
        {
            Name(fc.Resolve(doc.FontScheme.MinorLatin, false, false, false)),
            Name(fc.Resolve(doc.FontScheme.MinorComplexScript, false, false, true)),
            Name(fc.Resolve(doc.FontScheme.MinorComplexScript, true, false, true)),
        });
    }

    static (double Fraction, SKBitmap Map) Compare(SKBitmap a, SKBitmap b)
    {
        var map = new SKBitmap(a.Width, a.Height);
        long bad = 0;
        for (int y = 0; y < a.Height; y++)
            for (int x = 0; x < a.Width; x++)
            {
                SKColor p = a.GetPixel(x, y), q = b.GetPixel(x, y);
                bool differs = Math.Abs(p.Red - q.Red) > ChannelTolerance || Math.Abs(p.Green - q.Green) > ChannelTolerance
                    || Math.Abs(p.Blue - q.Blue) > ChannelTolerance || Math.Abs(p.Alpha - q.Alpha) > ChannelTolerance;
                if (differs) bad++;
                map.SetPixel(x, y, differs ? SKColors.Red : p.WithAlpha(60));
            }
        return ((double)bad / (a.Width * a.Height), map);
    }

    static void Save(SKBitmap bmp, string path)
    {
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
    }

    /// <summary>A page built in code: Hebrew heading and body with numbers and English, a shape, a table.</summary>
    static Publication HebrewPage()
    {
        var s = new EditorSession(new Publication { PageSetup = PageSetup.A4Portrait }, DocumentOrigin.New);
        var fmt = EditorActions.DefaultCharacterFormat(s.Document);
        var head = EditorActions.InsertTextBox(s, Ed.Cm(2, 2, 17, 3));
        s.Execute(new StoryEditCommand(head.StoryId, "t", st => StoryText.Insert(st, StoryText.Start, "עלון הקהילה – גיליון 12", fmt with { SizePoints = 28, ComplexScriptSizePoints = 28, Bold = true, ComplexScriptBold = true })));
        var body = EditorActions.InsertTextBox(s, Ed.Cm(2, 6, 17, 10));
        s.Execute(new StoryEditCommand(body.StoryId, "t", st => StoryText.Insert(st, StoryText.Start,
            "הישיבה הבאה תתקיים ביום ג', 15.3.2027 בשעה 19:30 באולם המרכזי.\nנושאים: תקציב 2027 (₪120,000), שיפוץ ה-Lobby, ובחירת ועד חדש.\nלפרטים: 03-1234567 או info@example.org", fmt with { SizePoints = 14, ComplexScriptSizePoints = 14 })));
        EditorActions.InsertShape(s, Ed.Cm(2, 17, 4, 4), "ellipse");
        s.Select([]);
        TableActions.Insert(s, 3, 3);
        return s.Document;
    }
}
