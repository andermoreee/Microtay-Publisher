using Microtay.Document;
using Microtay.Editor;
using Microtay.Editor.Commands;
using Microtay.History;
using Microtay.IO.Native;
using Microtay.Rendering;
using SkiaSharp;

namespace Microtay.Tests;

public class ObjectToolsTests
{
    static readonly CommandRegistry Reg = StandardCommands.Create();

    static SKBitmap Render(Publication doc, Page page)
    {
        using var r = new PageRenderer(doc);
        var bmp = new SKBitmap((int)PageRenderer.Pt(doc.PageSetup.Width), (int)PageRenderer.Pt(doc.PageSetup.Height));
        using var c = new SKCanvas(bmp);
        r.DrawPage(c, page, screen: false);
        return bmp;
    }

    static (int X, int Y) Px(double xCm, double yCm) => ((int)(xCm / 2.54 * 72), (int)(yCm / 2.54 * 72));

    static byte[] Png(int w, int h, Func<int, int, SKColor> color)
    {
        using var bmp = new SKBitmap(w, h);
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) bmp.SetPixel(x, y, color(x, y));
        using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    sealed class SizedHost : IEditorHost
    {
        readonly FakeHost inner = new();
        public FakeHost Fake => inner;
        public string? PickFileToOpen(string t, string f) => inner.PickFileToOpen(t, f);
        public string? PickFileToSave(string t, string f, string s) => inner.PickFileToSave(t, f, s);
        public bool? Ask(string t, string m) => inner.Ask(t, m);
        public void ShowMessage(string t, string m, bool e = false) => inner.ShowMessage(t, m, e);
        public string? Prompt(string t, string l, string i) => inner.Prompt(t, l, i);
        public (int Width, int Height, double DpiX, double DpiY)? ProbeImage(byte[] bytes)
        {
            using var codec = SKCodec.Create(new MemoryStream(bytes));
            return codec is null ? null : (codec.Info.Width, codec.Info.Height, 96, 96);
        }
        public void ShowImportReport(EditorSession s) => inner.ShowImportReport(s);
        public string? GetClipboardText() => inner.GetClipboardText();
        public void SetClipboardText(string t) => inner.SetClipboardText(t);
        public FormResult? ShowForm(string t, IReadOnlyList<FormField> f, IReadOnlyList<FormButton>? b = null) => inner.ShowForm(t, f, b);
        public string? ReadTextFile(string p) => inner.ReadTextFile(p);
    }

    /// <summary>A 200×100 picture: left half red, right half blue.</summary>
    static (EditorApp A, SizedHost H, PictureFrame P) Picture()
    {
        var h = new SizedHost();
        var a = new EditorApp(h);
        var bytes = Png(200, 100, (x, _) => x < 100 ? new SKColor(255, 0, 0) : new SKColor(0, 0, 255));
        var p = EditorActions.InsertPicture(a.Session, bytes, 200, 100);
        a.Session.ExecuteBounds(p, Ed.Cm(2, 2, 8, 4));
        return (a, h, p);
    }

    [Fact]
    public void ShapeEffectsDrawAShadowAndAGlow()
    {
        var (s, _, _) = Ed.Session();
        var shape = EditorActions.InsertShape(s, Ed.Cm(3, 3, 4, 4), "rect");
        s.Select(shape.Id);
        var app = new EditorApp(new FakeHost());
        Assert.True(ObjectTools.SetEffects(s, ObjectTools.EffectPresets.First(x => x.Id == "shadow").Effects));
        using (var bmp = Render(s.Document, s.ActivePage))
        {
            var (x, y) = Px(7.05, 7.05); // just beyond the bottom-right corner
            Assert.True(bmp.GetPixel(x, y).Red < 230);
            var (x2, y2) = Px(2.9, 2.9); // beyond the top-left corner: no shadow there
            Assert.Equal(SKColors.White, bmp.GetPixel(x2, y2));
        }
        ObjectTools.SetEffects(s, ObjectTools.EffectPresets.First(x => x.Id == "glow1").Effects);
        using (var bmp = Render(s.Document, s.ActivePage))
        {
            var (x, y) = Px(2.9, 5);
            Assert.NotEqual(SKColors.White, bmp.GetPixel(x, y)); // the glow reaches out on every side
        }
        s.History.Undo(); s.History.Undo();
        Assert.Null(shape.Effects);
    }

    [Fact]
    public void RecolorAndPictureStyles()
    {
        var (a, _, p) = Picture();
        var s = a.Session;
        s.Select(p.Id);
        Assert.True(Reg["PictureRecolorGallery"].Run(a, "grayscale"));
        using (var bmp = Render(s.Document, s.ActivePage))
        {
            var c = bmp.GetPixel(Px(3, 4).X, Px(3, 4).Y);
            Assert.Equal(c.Red, c.Green);
            Assert.Equal(c.Green, c.Blue);
        }
        Reg["PictureRecolorGallery"].Run(a, "tint:Accent1");
        Assert.Equal("tint:Accent1", p.Recolor);
        Reg["PictureRecolorGallery"].Run(a, "none");
        Assert.Null(p.Recolor);
        Assert.Equal(new SKColor(255, 0, 0), Render(s.Document, s.ActivePage).GetPixel(Px(3, 4).X, Px(3, 4).Y));

        Reg["PictureStylesGallery"].Run(a, "rounded");
        Assert.Equal(0.12, p.CornerRadius);
        using (var bmp = Render(s.Document, s.ActivePage))
            Assert.Equal(SKColors.White, bmp.GetPixel(Px(2.05, 2.05).X, Px(2.05, 2.05).Y)); // the corner is cut away
        Reg["PictureStylesGallery"].Run(a, "white");
        Assert.Equal(Emu.FromPoints(8), p.Line.Width);
        Assert.NotNull(p.Effects);
        s.History.Undo();
        Assert.Equal(0.12, p.CornerRadius);
        Assert.Null(p.Effects);
    }

    [Fact]
    public void CropFillFitClearAndPercent()
    {
        var (a, h, p) = Picture();
        var s = a.Session;
        s.Select(p.Id);
        s.ExecuteBounds(p, Ed.Cm(2, 2, 4, 4)); // a square frame for a 2:1 picture
        Assert.True(Reg["PictureCrop"].Run(a, "fill"));
        Assert.Equal(0.25, p.Crop.Left, 3);
        Assert.Equal(0.25, p.Crop.Right, 3);
        Assert.Equal(Ed.Cm(2, 2, 4, 4), p.Bounds);
        Reg["PictureCrop"].Run(a, "fit");
        Assert.Equal((0.0, 0.0, 0.0, 0.0), p.Crop);
        Assert.InRange(p.Bounds.Width.ToCentimeters(), 3.99, 4.01);
        Assert.InRange(p.Bounds.Height.ToCentimeters(), 1.99, 2.01);

        // Percent: crop 50 % from the right: only the red half is left, at the same place and size on the page.
        h.Fake.Answer("ok", ("right", "50"));
        Reg["PictureCrop"].Run(a, "dialog");
        Assert.Equal(0.5, p.Crop.Right, 3);
        Assert.InRange(p.Bounds.Width.ToCentimeters(), 1.99, 2.01);
        using (var bmp = Render(s.Document, s.ActivePage))
            Assert.Equal(new SKColor(255, 0, 0), bmp.GetPixel(Px(3.5, 4).X, Px(3.5, 4).Y));
        Assert.True(Reg["PictureCrop"].Run(a, "clear"));
        Assert.InRange(p.Bounds.Width.ToCentimeters(), 3.99, 4.01);
    }

    [Fact]
    public void CropMath()
    {
        var b = new EmuRect(new(1000), new(0), new(1000), new(500));
        // Dragging the left edge 250 to the right crops a quarter of the picture.
        var (nb, c) = ObjectTools.CropTo(b, (0, 0, 0, 0), b with { X = new(1250), Width = new(750) });
        Assert.Equal(0.25, c.L, 6);
        Assert.Equal(new Emu(1250), nb.X);
        // Dragging it back beyond the picture stops at the picture's edge.
        (nb, c) = ObjectTools.CropTo(nb, c, nb with { X = new(500), Width = new(1250) });
        Assert.Equal(0, c.L, 6);
        Assert.Equal(new Emu(1000), nb.X);
        // Panning moves the picture as far as the crop allows.
        var pan = ObjectTools.Pan(new EmuRect(new(0), new(0), new(500), new(500)), (0.25, 0, 0.25, 0), 1000, 0);
        Assert.Equal((0.0, 0.0, 0.5, 0.0), (Math.Round(pan.L, 6), pan.T, Math.Round(pan.R, 6), pan.B));
    }

    [Fact]
    public void CropModeHandlesCropAndDraggingPans()
    {
        var (s, i, pl) = Ed.Session();
        var bytes = Png(200, 100, (x, _) => x < 100 ? new SKColor(255, 0, 0) : new SKColor(0, 0, 255));
        var p = EditorActions.InsertPicture(s, bytes, 200, 100);
        s.ExecuteBounds(p, Ed.Cm(2, 2, 8, 4));
        s.Select(p.Id);
        Assert.True(ObjectTools.ToggleCropMode(s));
        // The right-middle handle, dragged 4 cm to the left: half the picture is cropped away.
        Ed.Drag(i, pl, (10, 4), (6, 4));
        Assert.Equal(0.5, p.Crop.Right, 2);
        Assert.InRange(p.Bounds.Width.ToCentimeters(), 3.98, 4.02);
        // Dragging inside moves the picture in the frame: the blue half comes into view.
        Ed.Drag(i, pl, (4, 4), (0, 4));
        Assert.Equal(0.5, p.Crop.Left, 2);
        Assert.Equal(0, p.Crop.Right, 2);
        Assert.Equal(Ed.Cm(2, 2, 4, 4).X, p.Bounds.X); // the frame stayed
        // Escape ends crop mode; a drag then moves the frame.
        Assert.True(i.KeyDown(NavigationKey.Escape, PointerModifiers.None));
        Assert.Null(s.CroppingPicture);
        // Selecting something else ends it too.
        ObjectTools.ToggleCropMode(s);
        s.ClearSelection();
        Assert.Null(s.CroppingPicture);
    }

    [Fact]
    public void LinkTextBoxesSoTextFlowsOnAndBreakTheLink()
    {
        var (s, i, pl) = Ed.Session();
        var r = new PageRenderer(s.Document);
        s.TextGeometry = new TextGeometry(r, s);
        var one = EditorActions.InsertTextBox(s, Ed.Cm(2, 2, 6, 1.2));
        s.Execute(new ReplaceStoryTextCommand(one.StoryId, string.Join(" ", Enumerable.Repeat("טקסט ארוך שלא נכנס בתיבה", 8))));
        var two = EditorActions.InsertTextBox(s, Ed.Cm(2, 8, 6, 4));
        var full = EditorActions.InsertTextBox(s, Ed.Cm(10, 8, 6, 4));
        s.Execute(new ReplaceStoryTextCommand(full.StoryId, "יש כאן טקסט"));
        TextEditor.End(s);
        r.Sync(s.History.Version);
        Assert.True(r.LayoutFor(one)!.Overflows);

        s.Select(one.Id);
        var app = new EditorApp(new FakeHost());
        Assert.True(ObjectTools.StartLink(s));
        Assert.Equal(EditorTool.LinkText, s.Tool);
        // A box with text refuses, with a note; the empty one takes the link.
        var (fx, fy) = Ed.At(pl, 13, 10);
        i.PointerDown(fx, fy, PointerModifiers.None); i.PointerUp(fx, fy, PointerModifiers.None);
        Assert.Equal("אפשר לקשר רק לתיבת טקסט ריקה.", s.Notice);
        Assert.Equal(EditorTool.LinkText, s.Tool);
        var (tx, ty) = Ed.At(pl, 5, 10);
        i.PointerDown(tx, ty, PointerModifiers.None); i.PointerUp(tx, ty, PointerModifiers.None);
        Assert.Equal(EditorTool.Select, s.Tool);
        Assert.Equal(one.StoryId, two.StoryId);
        Assert.Equal([one.Id, two.Id], s.Document.Stories[one.StoryId].FrameChain);
        r.Sync(s.History.Version);
        Assert.False(r.LayoutFor(one)!.Overflows);
        Assert.True(r.LayoutFor(two)!.Lines > 0);

        // Undo brings the second box's own story back.
        s.History.Undo();
        Assert.NotEqual(one.StoryId, two.StoryId);
        Assert.True(s.Document.Stories.ContainsKey(two.StoryId));
        s.History.Redo();
        Assert.Equal(one.StoryId, two.StoryId);

        // Link to a new box: a click on an empty spot.
        s.Select(two.Id);
        ObjectTools.StartLink(s);
        var (nx, ny) = Ed.At(pl, 2, 14);
        i.PointerDown(nx, ny, PointerModifiers.None); i.PointerUp(nx, ny, PointerModifiers.None);
        Assert.Equal(3, s.Document.Stories[one.StoryId].FrameChain.Count);
        var three = (TextFrame)s.Document.FindShape(s.Document.Stories[one.StoryId].FrameChain[2])!.Value.Shape;
        Assert.Equal(two.Bounds.Size(), three.Bounds.Size());

        // Break after the first box: the others are empty and on their own.
        s.Select(one.Id);
        Assert.True(ObjectTools.CanBreakLink(s));
        Assert.True(ObjectTools.BreakLink(s));
        Assert.Equal([one.Id], s.Document.Stories[one.StoryId].FrameChain);
        Assert.NotEqual(two.StoryId, three.StoryId);
        Assert.Equal("", s.Document.Stories[two.StoryId].PlainText);
        r.Sync(s.History.Version);
        Assert.True(r.LayoutFor(one)!.Overflows);
        s.History.Undo();
        Assert.Equal(3, s.Document.Stories[one.StoryId].FrameChain.Count);
        Assert.Equal(one.StoryId, three.StoryId);
    }

    [Fact]
    public void VerticalTextRunsDownTheBoxAndCanBeEdited()
    {
        var (s, i, pl) = Ed.Session();
        var r = new PageRenderer(s.Document);
        s.TextGeometry = new TextGeometry(r, s);
        s.Tool = EditorTool.VerticalTextBox;
        Ed.Drag(i, pl, (3, 3), (5, 13));
        var f = Assert.Single(s.ActivePage.Shapes.OfType<TextFrame>());
        Assert.True(f.VerticalText);
        Assert.NotNull(s.TextEdit); // ready to type
        TextEditor.Type(s, "כותרת אנכית ארוכה למדי");
        r.Sync(s.History.Version);
        var t = r.LayoutFor(f)!;
        // Laid out across the box's height: one line, as wide as the text, wider than the box is.
        Assert.Single(t.TextLines);
        Assert.True(t.Runs.Sum(x => x.Width) > PageRenderer.Pt(f.Bounds.Width));
        // Drawn running down the box.
        using (var bmp = Render(s.Document, s.ActivePage))
        {
            int ink = 0, minY = int.MaxValue, maxY = 0;
            for (int y = 0; y < bmp.Height; y++) for (int x = Px(3, 0).X; x < Px(5, 0).X; x++)
                if (bmp.GetPixel(x, y).Red < 128) { ink++; minY = Math.Min(minY, y); maxY = Math.Max(maxY, y); }
            Assert.True(ink > 50);
            Assert.True(maxY - minY > 60); // tall, not wide
        }
        // A click on the text places the caret in it.
        var (cx, cy) = Ed.At(pl, 4, 3.3);
        Assert.NotNull(s.TextGeometry.HitTest(f.StoryId, f.Id, cx - pl.X, cy - pl.Y));
        // The toggle turns it back.
        TextEditor.End(s);
        s.Select(f.Id);
        var app = new EditorApp(new FakeHost());
        Assert.True(ObjectTools.ToggleVerticalText(s));
        Assert.False(f.VerticalText);
    }

    [Fact]
    public void EffectsCropAndLinksAreSaved()
    {
        var (a, _, p) = Picture();
        var s = a.Session;
        s.Select(p.Id);
        ObjectTools.SetPictureStyle(s, "roundedShadow");
        ObjectTools.SetRecolor(s, "sepia");
        var f = EditorActions.InsertTextBox(s, Ed.Cm(2, 10, 4, 2), vertical: true);
        var ms = new MemoryStream();
        MtpPackage.Write(s.Document, ms);
        ms.Position = 0;
        var doc = MtpPackage.Read(ms);
        var p2 = (PictureFrame)doc.FindShape(p.Id)!.Value.Shape;
        Assert.Equal("sepia", p2.Recolor);
        Assert.Equal(0.12, p2.CornerRadius);
        Assert.NotNull(p2.Effects!.ShadowColor);
        Assert.True(((TextFrame)doc.FindShape(f.Id)!.Value.Shape).VerticalText);
    }

    [Fact]
    public void CanvasShowsCropGhostAndLinkHint()
    {
        var (s, i, _) = Ed.Session();
        var pr = new PageRenderer(s.Document);
        s.TextGeometry = new TextGeometry(pr, s);
        var bytes = Png(200, 100, (x, y) => new SKColor((byte)x, (byte)(y * 2), 200));
        var p = EditorActions.InsertPicture(s, bytes, 200, 100);
        s.ExecuteBounds(p, Ed.Cm(4, 4, 8, 4));
        s.Select(p.Id);
        ObjectTools.ToggleCropMode(s);
        ObjectTools.CropDrag(s, p, p.Bounds, p.Crop, Ed.Cm(6, 4.5, 4, 3));
        ObjectTools.SetPictureStyle(s, "roundedShadow");
        var v = new CanvasViewport(s, i);
        s.View.ZoomMode = ZoomMode.Custom; s.View.Zoom = 1;
        s.View.CenterOn = (Emu.FromCentimeters(8), Emu.FromCentimeters(6));
        v.Update(640, 360);
        using var bmp = new SKBitmap(640, 360);
        using (var c = new SKCanvas(bmp)) new CanvasRenderer(s, pr).Draw(c, i, 640, 360);
        var dir = Path.Combine(TestPaths.RepoRoot, "artifacts", "screenshots");
        Directory.CreateDirectory(dir);
        using (var data = bmp.Encode(SKEncodedImageFormat.Png, 100)) File.WriteAllBytes(Path.Combine(dir, "crop_mode.png"), data.ToArray());
        int banner = 0;
        for (int y = 0; y < 40; y++) for (int x = 0; x < 640; x++) if (bmp.GetPixel(x, y) == new SKColor(0xFF, 0xF4, 0xCC)) banner++;
        Assert.True(banner > 500);
    }
}

static class ObjectTestExtensions
{
    public static void ExecuteBounds(this EditorSession s, Shape shape, EmuRect bounds) =>
        s.Execute(new SetBoundsCommand(s.Document, new Dictionary<ObjectId, EmuRect> { [shape.Id] = bounds }, "גודל"));
    public static (Emu, Emu) Size(this EmuRect r) => (r.Width, r.Height);
}
