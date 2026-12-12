using System.IO.Compression;
using System.Text.Json;
using Microtay.Document;
using Microtay.IO.Native;
using Microtay.IO.Pub;

namespace Microtay.Tests;

public class MtpPackageTests
{
    static Publication Sample()
    {
        var doc = new Publication();
        var page = doc.AddPage();
        page.Name = "שער";
        var story = doc.NewStory();
        var p = new Paragraph(new ParagraphFormat { Direction = TextDirection.RightToLeft, Alignment = ParagraphAlignment.Center });
        p.Runs.Add(new TextRun("שלום ", new CharacterFormat { Bold = true, Color = new SchemeColor(SchemeSlot.Accent1, 0.25) }));
        p.Runs.Add(new TextRun("world", new CharacterFormat { LatinFont = "Calibri", Language = "en-US" }));
        story.Paragraphs.Add(p);
        var frame = new TextFrame(doc.Ids.Next(), new EmuRect(Emu.FromCentimeters(2), Emu.FromCentimeters(3), Emu.FromCentimeters(10), Emu.FromCentimeters(4)), story.Id)
        { Columns = 2, Rotation = 15, Fill = Fill.Solid(new RgbColor(250, 240, 200)), Line = new LineStyle(ColorRef.Black, Emu.FromPoints(1)) };
        story.FrameChain.Add(frame.Id);
        var shape = new AutoShape(doc.Ids.Next(), new EmuRect(Emu.Zero, Emu.Zero, Emu.FromInches(1), Emu.FromInches(1)), "roundRect");
        shape.Adjustments["adj"] = 16667;
        var pic = new PictureFrame(doc.Ids.Next(), new EmuRect(Emu.FromInches(2), Emu.FromInches(2), Emu.FromInches(1), Emu.FromInches(1)), "img1") { Crop = (0.1, 0, 0.2, 0) };
        var group = new GroupShape(doc.Ids.Next(), EmuRect.Union([shape.Bounds, pic.Bounds]));
        group.Children.AddRange([shape, pic]);
        page.Shapes.AddRange([frame, group]);
        doc.ScratchArea.Add(new AutoShape(doc.Ids.Next(), default, "ellipse"));
        doc.Assets["img1"] = [1, 2, 3, 4, 5];
        doc.Foreign.Add(new ForeignData("pub", "original", [9, 8, 7]));
        doc.Metadata["title"] = "בדיקה";
        return doc;
    }

    static string Json(Publication d) => JsonSerializer.Serialize(d, MtpPackage.JsonOptions);

    static Publication RoundTrip(Publication doc)
    {
        using var ms = new MemoryStream();
        MtpPackage.Write(doc, ms);
        ms.Position = 0;
        return MtpPackage.Read(ms);
    }

    [Fact]
    public void RoundTripKeepsEverything()
    {
        var doc = Sample();
        var back = RoundTrip(doc);
        Assert.Equal(Json(doc), Json(back));
        Assert.Equal(doc.Ids.NextValue, back.Ids.NextValue);
        Assert.Equal(doc.Assets["img1"], back.Assets["img1"]);
        Assert.Equal(doc.Foreign[0], back.Foreign[0] with { Bytes = doc.Foreign[0].Bytes });
        Assert.Equal(doc.Foreign[0].Bytes, back.Foreign[0].Bytes);
        var group = Assert.IsType<GroupShape>(back.Pages[0].Shapes[1]);
        Assert.Equal("roundRect", Assert.IsType<AutoShape>(group.Children[0]).Preset);
        Assert.Equal((0.1, 0, 0.2, 0), Assert.IsType<PictureFrame>(group.Children[1]).Crop);
        Assert.Equal(new SchemeColor(SchemeSlot.Accent1, 0.25), back.Stories.Values.Single().Paragraphs[0].Runs[0].Format.Color);
        Assert.Equal("שער", back.Pages[0].Name);
    }

    [Theory]
    [MemberData(nameof(PubImportTests.PublicCorpus), MemberType = typeof(PubImportTests))]
    public void ImportedCorpusRoundTripsWithOriginalBytes(string name)
    {
        var bytes = File.ReadAllBytes(Path.Combine(TestPaths.Corpus("public"), name));
        var (doc, _) = PubImporter.Import(bytes);
        var back = RoundTrip(doc);
        Assert.Equal(Json(doc), Json(back));
        Assert.Equal(bytes, back.Foreign.Single(f => f.Key == "original").Bytes);
    }

    [Fact]
    public void CorruptedEntryIsDetected()
    {
        using var ms = new MemoryStream();
        MtpPackage.Write(Sample(), ms);
        ms.Position = 0;
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Update, leaveOpen: true))
        {
            var e = zip.GetEntry("assets/0")!;
            e.Delete();
            using var s = zip.CreateEntry("assets/0").Open();
            s.Write([0, 0, 0]);
        }
        ms.Position = 0;
        var ex = Assert.Throws<InvalidDataException>(() => MtpPackage.Read(ms));
        Assert.Contains("assets/0", ex.Message);
    }

    [Fact]
    public void NotAZipOrWrongFormatIsRejected()
    {
        Assert.ThrowsAny<InvalidDataException>(() => MtpPackage.Read(new MemoryStream([1, 2, 3])));
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        using (var s = zip.CreateEntry("manifest.json").Open()) s.Write("{\"format\":\"microtay-publication\",\"version\":\"7.0\"}"u8);
        ms.Position = 0;
        var ex = Assert.Throws<InvalidDataException>(() => MtpPackage.Read(ms));
        Assert.Contains("7.0", ex.Message);
    }

    [Fact]
    public void SaveIsAtomicAndReplacesExistingFile()
    {
        var dir = Directory.CreateTempSubdirectory("mtp");
        try
        {
            var path = Path.Combine(dir.FullName, "פרסום.mtp");
            var doc = Sample();
            MtpPackage.Save(doc, path);
            doc.Pages[0].Name = "שונה";
            MtpPackage.Save(doc, path);
            Assert.Equal("שונה", MtpPackage.Load(path).Pages[0].Name);
            Assert.Equal(["פרסום.mtp"], dir.GetFiles().Select(f => f.Name)); // no temp or backup files left
        }
        finally { dir.Delete(true); }
    }
}
