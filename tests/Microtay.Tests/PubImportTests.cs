using Microtay.Document;
using Microtay.IO.Pub;

namespace Microtay.Tests;

/// <summary>
/// .pub import through the native libmspub bridge. Needs native/build-native.sh to have been run;
/// without the native library these tests fail (DllNotFoundException) rather than being skipped silently.
/// </summary>
public class PubImportTests
{
    public static TheoryData<string> PublicCorpus()
    {
        var data = new TheoryData<string>();
        foreach (var f in Directory.GetFiles(TestPaths.Corpus("public"), "*.pub").Order()) data.Add(Path.GetFileName(f));
        return data;
    }

    [Theory]
    [MemberData(nameof(PublicCorpus))]
    public void EveryPublicCorpusFileImportsFullyAndKeepsOriginalBytes(string name)
    {
        var bytes = File.ReadAllBytes(Path.Combine(TestPaths.Corpus("public"), name));
        var (doc, report) = PubImporter.Import(bytes);
        Assert.Equal(PubBridgeStatus.Ok, report.BridgeStatus);
        Assert.NotEmpty(doc.Pages);
        Assert.True(doc.PageSetup.Width > Emu.Zero && doc.PageSetup.Height > Emu.Zero);
        var original = Assert.Single(doc.Foreign, f => f.SourceFormat == "pub" && f.Key == "original");
        Assert.Equal(bytes, original.Bytes);
    }

    [Fact]
    public void ImportedTextHasNoRawControlCharacters()
    {
        foreach (var name in new[] { "SampleNewsletter.pub", "Sample.pub", "Sample2000.pub" })
        {
            var (doc, _) = PubImporter.Import(File.ReadAllBytes(Path.Combine(TestPaths.Corpus("public"), name)));
            var bad = doc.Stories.Values.SelectMany(s => s.Paragraphs).SelectMany(p => p.Runs)
                .SelectMany(r => r.Text).Where(c => c < (char)32 && c != (char)9).ToList();
            Assert.Empty(bad);
        }
    }

    [Fact]
    public void AppendTextDropsCrAndMapsLoneLfToLineSeparator()
    {
        var sb = new System.Text.StringBuilder();
        string cr = ((char)13).ToString(), lf = ((char)10).ToString();
        PubImporter.AppendText(sb, "a" + cr + lf + "b" + lf + "c" + cr + ((char)7) + "\td");
        Assert.Equal("ab" + (char)0x2028 + "c" + (char)9 + "d", sb.ToString());
    }

    [Theory]
    [InlineData("SampleNewsletter.pub", 4, 8.2677, 11.6929)]
    [InlineData("Sample.pub", 2, 8.2677, 11.6929)]
    [InlineData("Sample2000.pub", 3, 8.2677, 11.6929)]
    [InlineData("fdo59355-1.pub", 2, 8.2677, 11.6929)]
    public void PageCountAndSizeMatchLibreOfficeConversion(string name, int pages, double widthIn, double heightIn)
    {
        var (doc, report) = PubImporter.Import(File.ReadAllBytes(Path.Combine(TestPaths.Corpus("public"), name)));
        Assert.Equal(pages, doc.Pages.Count);
        Assert.Equal(pages, report.Pages);
        Assert.Equal(widthIn, doc.PageSetup.Width.ToInches(), 2);
        Assert.Equal(heightIn, doc.PageSetup.Height.ToInches(), 2);
    }

    [Fact]
    public void NewsletterTextArrivesInStoriesAndFrames()
    {
        var (doc, report) = PubImporter.Import(File.ReadAllBytes(Path.Combine(TestPaths.Corpus("public"), "SampleNewsletter.pub")));
        Assert.Equal(63, report.TextFrames);
        Assert.Equal(report.TextFrames, doc.Pages.SelectMany(p => p.Shapes).OfType<TextFrame>().Count() + doc.ScratchArea.OfType<TextFrame>().Count());
        var allText = string.Join("\n", doc.Stories.Values.Select(s => s.PlainText));
        Assert.Contains("Living and Learning", allText);
        Assert.Contains("Strictly Jazz", allText);
        // Pictures and shapes are not mapped yet: the report must say so instead of dropping them silently.
        Assert.True(report.NotImported.ContainsKey("setStyle"));
        Assert.True(report.NotImported.GetValueOrDefault("drawPolygon") + report.NotImported.GetValueOrDefault("drawPath") > 0);
    }

    [Theory]
    [InlineData("EDB-22310-1.pub")]
    [InlineData("EDB-22655-1.pub")]
    [InlineData("EDB-29664-1.pub")]
    public void MalformedFilesAreRejectedWithHebrewMessage(string name)
    {
        var ex = Assert.Throws<InvalidDataException>(() => PubImporter.Import(File.ReadAllBytes(Path.Combine(TestPaths.Corpus("malformed"), name))));
        Assert.Contains("Publisher", ex.Message);
    }

    [Theory]
    [InlineData("1in", 914_400)]
    [InlineData("0.5in", 457_200)]
    [InlineData("12pt", 152_400)]
    [InlineData("8.5000pt", 107_950)]
    [InlineData("240twip", 152_400)]
    [InlineData("2.54cm", 914_400)]
    public void LengthParsing(string s, long emu) => Assert.Equal(emu, PubImporter.ParseLength(s)!.Value.Value);
}
