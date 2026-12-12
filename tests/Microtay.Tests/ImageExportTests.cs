using Microtay.Document;
using Microtay.Editor;
using Microtay.History;
using Microtay.Rendering;
using SkiaSharp;

namespace Microtay.Tests;

public sealed class ImageExportTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), $"imgexport-{Guid.NewGuid():N}");
    public ImageExportTests() => Directory.CreateDirectory(dir);
    public void Dispose() => Directory.Delete(dir, recursive: true);

    [Theory]
    [InlineData("page.png", SKEncodedImageFormat.Png)]
    [InlineData("page.jpg", SKEncodedImageFormat.Jpeg)]
    public void PageIsWrittenAtTheRequestedResolution(string name, SKEncodedImageFormat format)
    {
        var (s, _, _) = Ed.Session(); // A4: 8.27 × 11.69 in
        var tf = EditorActions.InsertTextBox(s, Ed.Cm(2, 2, 10, 2));
        s.Execute(new ReplaceStoryTextCommand(tf.StoryId, "שלום"));
        var path = Path.Combine(dir, name);
        using (var r = new PageRenderer(s.Document)) r.ExportImage(s.Document.Pages[0], path, 100);
        using var codec = SKCodec.Create(path);
        Assert.Equal(format, codec.EncodedFormat);
        Assert.InRange(codec.Info.Width, 826, 828);
        Assert.InRange(codec.Info.Height, 1168, 1170);
        using var bmp = SKBitmap.Decode(path);
        Assert.Equal(SKColors.White, bmp.GetPixel(5, 5)); // paper, no guides or margins drawn
        Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
    }

    [Fact]
    public void AllPagesGetNumberedFilesAndExistingOnesNeedConfirmation()
    {
        var host = new FakeHost();
        var written = new List<(int, string, int)>();
        var app = new EditorApp(host) { ImageExporter = (_, p, f, d) => written.Add((p, f, d)) };
        EditorActions.InsertPage(app.Session);
        EditorActions.InsertPage(app.Session);
        var chosen = Path.Combine(dir, "עלון.png");
        File.WriteAllText(Path.Combine(dir, "עלון-2.png"), "old");

        host.Answers.Enqueue(true);   // all pages
        host.Prompts.Enqueue("200");
        host.SavePaths.Enqueue(chosen);
        host.Answers.Enqueue(false);  // do not replace עלון-2.png
        Assert.False(app.ExportImages());
        Assert.Empty(written);
        Assert.Contains("עלון-2.png", host.Messages.Last());

        host.Answers.Enqueue(true); host.Prompts.Enqueue("200"); host.SavePaths.Enqueue(chosen); host.Answers.Enqueue(true);
        Assert.True(app.ExportImages());
        Assert.Equal([(0, Path.Combine(dir, "עלון-1.png"), 200), (1, Path.Combine(dir, "עלון-2.png"), 200), (2, Path.Combine(dir, "עלון-3.png"), 200)], written);
    }

    [Fact]
    public void CurrentPageOnlyAndBadResolution()
    {
        var host = new FakeHost();
        var written = new List<int>();
        var app = new EditorApp(host) { ImageExporter = (_, p, _, _) => written.Add(p) };
        EditorActions.InsertPage(app.Session);
        app.Session.ActivePageIndex = 1;
        host.Answers.Enqueue(false); host.Prompts.Enqueue("5000");
        Assert.False(app.ExportImages());
        host.Answers.Enqueue(false); host.Prompts.Enqueue("96"); host.SavePaths.Enqueue(Path.Combine(dir, "x"));
        Assert.True(app.ExportImages());
        Assert.Equal([1], written);
    }
}
