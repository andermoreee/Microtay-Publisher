using Microtay.Document;
using Microtay.Editor;
using Microtay.Rendering;
using SkiaSharp;

namespace Microtay.Tests;

public class CanvasViewportTests
{
    static (EditorSession S, CanvasViewport V) Make()
    {
        var (s, i, _) = Ed.Session();
        return (s, new CanvasViewport(s, i));
    }

    [Fact]
    public void WholePageFitsAndCentresThePage()
    {
        var (s, v) = Make();
        v.Update(800, 600);
        var page = v.Interaction.Layout.Placement(0);
        var (x0, y0) = v.Interaction.Transform.ToScreen(page.X, page.Y);
        var (x1, y1) = v.Interaction.Transform.ToScreen(page.X + s.Document.PageSetup.Width, page.Y + s.Document.PageSetup.Height);
        Assert.InRange(y0, 23, 25);
        Assert.InRange(600 - y1, 23, 25);
        Assert.Equal(400, (x0 + x1) / 2, 0);
    }

    [Fact]
    public void PageWidthFillsTheWidthAndStartsAtTheTop()
    {
        var (s, v) = Make();
        s.View.ZoomMode = ZoomMode.PageWidth;
        v.Update(800, 600);
        var page = v.Interaction.Layout.Placement(0);
        var (x0, y0) = v.Interaction.Transform.ToScreen(page.X, page.Y);
        Assert.Equal(24, x0, 0);
        Assert.Equal(24, y0, 0);
        Assert.True(v.CanScrollY);
    }

    [Fact]
    public void ZoomAtKeepsThePointUnderTheCursor()
    {
        var (s, v) = Make();
        s.View.ZoomMode = ZoomMode.Custom; s.View.Zoom = 1;
        v.Update(800, 600);
        var before = v.Interaction.Transform.ToWorld(300, 200);
        v.ZoomAt(2, 300, 200);
        Assert.Equal(2, s.View.Zoom, 3);
        var after = v.Interaction.Transform.ToWorld(300, 200);
        Assert.InRange(Math.Abs((after.X - before.X).Value), 0, Emu.FromCentimeters(0.05).Value);
        Assert.InRange(Math.Abs((after.Y - before.Y).Value), 0, Emu.FromCentimeters(0.05).Value);
    }

    [Fact]
    public void CenterOnScrollsToTheTarget()
    {
        var (s, v) = Make();
        s.View.ZoomMode = ZoomMode.Custom; s.View.Zoom = 3;
        v.Update(800, 600);
        s.View.CenterOn = (Emu.FromCentimeters(15), Emu.FromCentimeters(25));
        v.Update(800, 600);
        var page = v.Interaction.Layout.Placement(0);
        var (x, y) = v.Interaction.Transform.ToScreen(page.X + Emu.FromCentimeters(15), page.Y + Emu.FromCentimeters(25));
        Assert.Equal(400, x, 0);
        Assert.Equal(300, y, 0);
        Assert.Null(s.View.CenterOn);
    }

    [Fact]
    public void ScrollIsClampedToTheWorld()
    {
        var (s, v) = Make();
        s.View.ZoomMode = ZoomMode.Custom; s.View.Zoom = 4;
        v.Update(800, 600);
        v.ScrollTo(-500, 1e9);
        Assert.Equal(0, v.ScrollX);
        Assert.Equal(v.ContentHeight - 600, v.ScrollY, 3);
    }

    [Fact]
    public void ZoomCommandKeepsTheViewCentre()
    {
        var (s, v) = Make();
        s.View.ZoomMode = ZoomMode.Custom; s.View.Zoom = 2;
        v.Update(800, 600);
        v.ScrollTo(v.ScrollX + 100, v.ScrollY + 150);
        var centre = v.Interaction.Transform.ToWorld(400, 300);
        Microtay.Editor.Commands.StandardCommands.SetZoom(s, 3);
        v.Update(800, 600);
        var after = v.Interaction.Transform.ToWorld(400, 300);
        Assert.InRange(Math.Abs((after.X - centre.X).Value), 0, Emu.FromCentimeters(0.05).Value);
    }

    [Theory]
    [InlineData(10, 5)]
    [InlineData(40, 1)]
    [InlineData(100, 0.5)]
    public void RulerLabelStepKeepsLabelsApart(double pxPerCm, double expected) => Assert.Equal(expected, RulerRenderer.LabelStep(pxPerCm));
}

public class IconAndRulerScreenshotTests
{
    static string Out(string name)
    {
        var d = Path.Combine(TestPaths.RepoRoot, "artifacts", "screenshots");
        Directory.CreateDirectory(d);
        return Path.Combine(d, name);
    }

    [Fact]
    public void EveryCommandIconKeyIsDrawn()
    {
        var registry = Microtay.Editor.Commands.StandardCommands.Create();
        var missing = registry.All.Where(c => c.Icon is not null && !Icons.Has(c.Icon)).Select(c => c.Icon).Distinct().ToList();
        Assert.True(missing.Count == 0, string.Join(" ", missing));
    }

    [Fact]
    public void IconSheet()
    {
        const int cell = 48, cols = 10;
        int rows = (Icons.Known.Count + cols - 1) / cols;
        using var sheet = new SKBitmap(cols * cell, rows * cell);
        using (var c = new SKCanvas(sheet))
        {
            c.Clear(SKColors.White);
            for (int k = 0; k < Icons.Known.Count; k++)
            {
                using var big = Icons.Render(Icons.Known[k], 32);
                using var small = Icons.Render(Icons.Known[k], 16);
                float x = k % cols * cell, y = k / cols * cell;
                using (var im = SKImage.FromBitmap(big)) c.DrawImage(im, x + 2, y + 2, SKSamplingOptions.Default);
                using (var im = SKImage.FromBitmap(small)) c.DrawImage(im, x + 30, y + 30, SKSamplingOptions.Default);
                // Something must have been drawn.
                Assert.Contains(Enumerable.Range(0, 32 * 32), p => big.GetPixel(p % 32, p / 32).Alpha > 0);
            }
        }
        using var data = sheet.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Out("icons.png"), data.ToArray());
    }

    [Fact]
    public void Rulers()
    {
        var (s, i, _) = Ed.Session();
        var v = new CanvasViewport(s, i);
        var box = EditorActions.InsertTextBox(s, Ed.Cm(3, 4, 6, 5));
        s.Select(box.Id);
        v.Update(900, 700);
        using var bmp = new SKBitmap(920, 720);
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(SKColors.White);
            c.Save(); c.Translate(RulerRenderer.Thickness, 0);
            RulerRenderer.DrawHorizontal(c, s, i, 900);
            c.Restore();
            c.Translate(0, RulerRenderer.Thickness);
            RulerRenderer.DrawVertical(c, s, i, 700);
            c.Translate(RulerRenderer.Thickness, 0);
            c.ClipRect(new SKRect(0, 0, 900, 700));
            using var pr = new PageRenderer(s.Document);
            new CanvasRenderer(s, pr).Draw(c, i, 900, 700);
        }
        using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Out("rulers.png"), data.ToArray());
    }
}
