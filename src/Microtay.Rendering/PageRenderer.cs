using System.Text;
using Microtay.Document;
using SkiaSharp;

namespace Microtay.Rendering;

/// <summary>
/// Draws pages of a publication with Skia: the one renderer for screen, thumbnails and PDF (ADR-0006).
/// Drawing unit is the point (1/72 inch), origin at the page's top-left. Text layout is cached per story and
/// recomputed when <see cref="Sync"/> sees a new document revision.
/// </summary>
public sealed class PageRenderer(Publication doc, FontCache? fonts = null) : IDisposable
{
    public const float EmuPerPoint = Emu.PerPoint;
    readonly FontCache fonts = fonts ?? FontCache.Shared;
    readonly Dictionary<ObjectId, Dictionary<ObjectId, FrameText>> textCache = new();
    readonly Dictionary<string, SKImage?> images = new();
    long revision = -1;

    public Publication Document => doc;

    /// <summary>Clears cached layout when the document changed (pass the history version).</summary>
    public void Sync(long documentRevision)
    {
        if (documentRevision == revision) return;
        revision = documentRevision;
        textCache.Clear();
        foreach (var key in images.Keys.Where(k => !doc.Assets.ContainsKey(k)).ToList()) { images[key]?.Dispose(); images.Remove(key); }
    }

    public static float Pt(Emu e) => e.Value / EmuPerPoint;
    public static SKRect Pt(EmuRect r) => SKRect.Create(Pt(r.X), Pt(r.Y), Pt(r.Width), Pt(r.Height));

    public SKColor Color(ColorRef c, double opacity = 1)
    {
        var rgb = doc.ColorScheme.Resolve(c);
        return new SKColor(rgb.R, rgb.G, rgb.B, (byte)Math.Round(rgb.A * Math.Clamp(opacity, 0, 1)));
    }

    /// <summary>Draws a page: background and objects. <paramref name="screen"/> adds on-screen-only marks (empty picture placeholders).</summary>
    public void DrawPage(SKCanvas c, Page page, bool screen)
    {
        var size = SKRect.Create(0, 0, Pt(doc.PageSetup.Width), Pt(doc.PageSetup.Height));
        using (var paper = new SKPaint { Color = SKColors.White }) c.DrawRect(size, paper);
        if (page.Background is { Kind: FillKind.Solid, Color: { } bg })
            using (var paint = new SKPaint { Color = Color(bg, page.Background.Opacity) }) c.DrawRect(size, paint);
        DrawShapes(c, page.Shapes, screen);
    }

    public void DrawShapes(SKCanvas c, IEnumerable<Shape> shapes, bool screen)
    {
        foreach (var s in shapes) DrawShape(c, s, screen);
    }

    public void DrawShape(SKCanvas c, Shape s, bool screen)
    {
        var r = Pt(s.Bounds);
        int save = c.Save();
        if (s.Rotation != 0) c.RotateDegrees((float)s.Rotation, r.MidX, r.MidY);
        if (s.FlipHorizontal || s.FlipVertical) c.Scale(s.FlipHorizontal ? -1 : 1, s.FlipVertical ? -1 : 1, r.MidX, r.MidY);
        switch (s)
        {
            case GroupShape g:
                c.RestoreToCount(save);
                save = c.Save();
                if (g.Rotation != 0) c.RotateDegrees((float)g.Rotation, r.MidX, r.MidY);
                foreach (var child in g.Children) DrawShape(c, child, screen);
                break;
            case AutoShape a:
                using (var path = ShapeGeometry.Path(a.Preset, r, a.Adjustments))
                {
                    if (!ShapeGeometry.IsOpen(a.Preset)) FillPath(c, path, s.Fill);
                    StrokePath(c, path, s.Line, defaultForOpen: ShapeGeometry.IsOpen(a.Preset));
                }
                if (a.StoryId is { } sid) DrawText(c, TextFor(sid, [AreaOf(a)])[a.Id], s, screen);
                break;
            case TextFrame t:
                using (var path = ShapeGeometry.Rect(r)) { FillPath(c, path, s.Fill); StrokePath(c, path, s.Line); }
                if (LayoutFor(t) is { } text)
                {
                    // Flipping a text box flips the box, not the letters: draw the text with rotation only.
                    if (s.FlipHorizontal || s.FlipVertical)
                    {
                        c.RestoreToCount(save);
                        save = c.Save();
                        if (s.Rotation != 0) c.RotateDegrees((float)s.Rotation, r.MidX, r.MidY);
                    }
                    DrawText(c, text, s, screen);
                }
                break;
            case PictureFrame p:
                DrawPicture(c, p, r, screen);
                using (var path = ShapeGeometry.Rect(r)) StrokePath(c, path, s.Line);
                break;
            case TableShape tb:
                DrawTable(c, tb, r, screen);
                break;
        }
        c.RestoreToCount(save);
    }

    static SKRect Inset(SKRect r, float d) => new(r.Left + d, r.Top + d, Math.Max(r.Left + d, r.Right - d), Math.Max(r.Top + d, r.Bottom - d));

    void FillPath(SKCanvas c, SKPath path, Fill fill)
    {
        if (fill is not { Kind: FillKind.Solid, Color: { } color }) return;
        using var paint = new SKPaint { Color = Color(color, fill.Opacity), IsAntialias = true, Style = SKPaintStyle.Fill };
        c.DrawPath(path, paint);
    }

    void StrokePath(SKCanvas c, SKPath path, LineStyle line, bool defaultForOpen = false)
    {
        var color = line.Color ?? (defaultForOpen ? ColorRef.Black : null);
        if (color is null) return;
        float width = line.Width > Emu.Zero ? Pt(line.Width) : (defaultForOpen ? 1 : 0);
        if (width <= 0) return;
        using var paint = new SKPaint { Color = Color(color), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width };
        if (line.Dash is "dash" or "dot")
            paint.PathEffect = SKPathEffect.CreateDash(line.Dash == "dash" ? [width * 4, width * 2] : [width, width * 2], 0);
        c.DrawPath(path, paint);
    }

    // ---------------------------------------------------------------- text

    /// <summary>Text of a text frame, laid out through the frame chain of its story.</summary>
    public FrameText? LayoutFor(TextFrame frame)
    {
        if (!doc.Stories.TryGetValue(frame.StoryId, out var story)) return null;
        var chain = story.FrameChain.Count > 0 ? story.FrameChain : [frame.Id];
        var areas = chain.Select(id => doc.FindShape(id)?.Shape).OfType<TextFrame>().Select(AreaOf).ToList();
        if (areas.All(a => a.FrameId != frame.Id)) areas = [AreaOf(frame)];
        return TextFor(frame.StoryId, areas).GetValueOrDefault(frame.Id);
    }

    /// <summary>Text area of a shape with text: inside 0.1 inch, vertically centred (Publisher's default for shapes).</summary>
    static TextArea AreaOf(AutoShape a) => new(a.Id, Inset(Pt(a.Bounds), 7.2f), 1, 0, VerticalTextAlignment.Middle);

    /// <summary>
    /// The whole story laid out, frame by frame in reading order (for text editing). Each entry is the shape that
    /// shows part of the story and the text it shows.
    /// </summary>
    public IReadOnlyList<(Shape Host, FrameText Text)> StoryLayout(ObjectId storyId)
    {
        if (!doc.Stories.TryGetValue(storyId, out var story)) return [];
        if (story.FrameChain.Count > 0)
        {
            var frames = story.FrameChain.Select(id => doc.FindShape(id)?.Shape).OfType<TextFrame>().ToList();
            if (frames.Count > 0)
            {
                var laid = TextFor(storyId, frames.Select(AreaOf).ToList());
                return frames.Where(f => laid.ContainsKey(f.Id)).Select(f => ((Shape)f, laid[f.Id])).ToList();
            }
        }
        var host = doc.Pages.SelectMany(p => p.Shapes).Concat(doc.ScratchArea).SelectMany(ShapeOps.SelfAndDescendants)
            .FirstOrDefault(x => x is TextFrame t && t.StoryId == storyId || x is AutoShape { StoryId: { } id } && id == storyId);
        return host switch
        {
            TextFrame t when LayoutFor(t) is { } text => [(t, text)],
            AutoShape a => [(a, TextFor(storyId, [AreaOf(a)])[a.Id])],
            _ => [],
        };
    }

    static TextArea AreaOf(TextFrame f)
    {
        var r = Pt(f.Bounds);
        var inner = new SKRect(r.Left + Pt(f.MarginLeft), r.Top + Pt(f.MarginTop), r.Right - Pt(f.MarginRight), r.Bottom - Pt(f.MarginBottom));
        if (inner.Width < 1) inner.Right = inner.Left + 1;
        if (inner.Height < 1) inner.Bottom = inner.Top + 1;
        return new TextArea(f.Id, inner, f.Columns, Pt(f.ColumnGap), f.VerticalAlignment);
    }

    Dictionary<ObjectId, FrameText> TextFor(ObjectId storyId, IReadOnlyList<TextArea> areas)
    {
        if (textCache.TryGetValue(storyId, out var cached) && areas.All(a => cached.ContainsKey(a.FrameId))) return cached;
        var story = doc.Stories.GetValueOrDefault(storyId) ?? new Story(storyId);
        var laid = TextLayoutEngine.Layout(doc, story, areas, fonts);
        textCache[storyId] = laid;
        return laid;
    }

    void DrawText(SKCanvas c, FrameText text, Shape frame, bool screen)
    {
        using var paint = new SKPaint { IsAntialias = true };
        foreach (var run in text.Runs)
        {
            paint.Color = Color(run.Format.Color);
            using var font = new SKFont(run.Typeface, run.Size) { Subpixel = true, Edging = SKFontEdging.SubpixelAntialias };
            using var blob = Blob(run, font);
            if (blob is not null) c.DrawText(blob, run.Origin.X, run.Origin.Y, paint);
            if (run.Format.Underline != UnderlineStyle.None)
            {
                float uy = run.Origin.Y + (font.Metrics.UnderlinePosition ?? run.Size * 0.1f);
                float th = Math.Max(0.5f, font.Metrics.UnderlineThickness ?? run.Size / 18f);
                using var line = new SKPaint { Color = paint.Color, StrokeWidth = th, IsAntialias = true };
                c.DrawLine(run.Origin.X, uy, run.Origin.X + run.Width, uy, line);
            }
        }
    }

    static SKTextBlob? Blob(LaidOutRun run, SKFont font)
    {
        if (run.Shaped.Glyphs.Length == 0) return null;
        var utf8 = Encoding.UTF8.GetBytes(run.Shaped.Text);
        using var builder = new SKTextBlobBuilder();
        var buffer = builder.AllocatePositionedTextRun(font, run.Shaped.Glyphs.Length, utf8.Length, null);
        buffer.SetGlyphs(run.Shaped.Glyphs);
        buffer.SetPositions(run.Positions);
        buffer.SetText(utf8);
        buffer.SetClusters(run.Shaped.Clusters);
        return builder.Build();
    }

    // ---------------------------------------------------------------- pictures and tables

    SKImage? Image(string assetId)
    {
        if (images.TryGetValue(assetId, out var img)) return img;
        img = doc.Assets.TryGetValue(assetId, out var bytes) ? SKImage.FromEncodedData(bytes) : null;
        images[assetId] = img;
        return img;
    }

    void DrawPicture(SKCanvas c, PictureFrame p, SKRect r, bool screen)
    {
        if (p.AssetId is null)
        {
            if (!screen) return; // an empty placeholder doesn't print
            using var bg = new SKPaint { Color = new SKColor(0xF0, 0xF0, 0xF0) };
            c.DrawRect(r, bg);
            DrawPictureIcon(c, r, new SKColor(0x9A, 0x9A, 0x9A));
            return;
        }
        var img = Image(p.AssetId);
        if (img is null)
        {
            // Bytes kept, format not drawable here (e.g. WMF/EMF before Phase 4): show a marked box, never drop it.
            using var hatch = new SKPaint { Color = new SKColor(0xE8, 0xE0, 0xD0) };
            c.DrawRect(r, hatch);
            DrawPictureIcon(c, r, new SKColor(0xB0, 0x80, 0x40));
            return;
        }
        var (cl, ct, cr, cb) = p.Crop;
        var src = SKRect.Create((float)(img.Width * cl), (float)(img.Height * ct),
            (float)(img.Width * (1 - cl - cr)), (float)(img.Height * (1 - ct - cb)));
        using var paint = new SKPaint { IsAntialias = true };
        c.DrawImage(img, src, r, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
    }

    static void DrawPictureIcon(SKCanvas c, SKRect r, SKColor color)
    {
        float s = Math.Min(r.Width, r.Height) * 0.3f;
        if (s < 4) return;
        var icon = SKRect.Create(r.MidX - s / 2, r.MidY - s * 0.4f, s, s * 0.8f);
        using var paint = new SKPaint { Color = color, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = Math.Max(1, s / 20) };
        c.DrawRect(icon, paint);
        c.DrawPoints(SKPointMode.Polygon,
        [
            new(icon.Left, icon.Bottom), new(icon.Left + icon.Width * 0.4f, icon.Top + icon.Height * 0.45f),
            new(icon.Left + icon.Width * 0.6f, icon.Top + icon.Height * 0.7f), new(icon.Left + icon.Width * 0.75f, icon.Top + icon.Height * 0.55f),
            new(icon.Right, icon.Bottom),
        ], paint);
        c.DrawCircle(icon.Left + icon.Width * 0.75f, icon.Top + icon.Height * 0.25f, icon.Height * 0.1f, paint);
    }

    void DrawTable(SKCanvas c, TableShape t, SKRect r, bool screen)
    {
        if (t.ColumnWidths.Count == 0 || t.RowHeights.Count == 0) return;
        float[] xs = new float[t.ColumnWidths.Count + 1], ys = new float[t.RowHeights.Count + 1];
        for (int i = 0; i < t.ColumnWidths.Count; i++) xs[i + 1] = xs[i] + Pt(t.ColumnWidths[i]);
        for (int i = 0; i < t.RowHeights.Count; i++) ys[i + 1] = ys[i] + Pt(t.RowHeights[i]);
        SKRect Cell(int row, int col, int rs, int cs)
        {
            float x0 = xs[col], x1 = xs[Math.Min(col + cs, xs.Length - 1)];
            if (t.RightToLeft) (x0, x1) = (xs[^1] - x1, xs[^1] - x0); // column 0 at the right
            return new SKRect(r.Left + x0, r.Top + ys[row], r.Left + x1, r.Top + ys[Math.Min(row + rs, ys.Length - 1)]);
        }
        using var grid = new SKPaint { Color = new SKColor(0, 0, 0), Style = SKPaintStyle.Stroke, StrokeWidth = 0.5f, IsAntialias = true };
        for (int row = 0; row < t.Cells.Count && row < t.RowHeights.Count; row++)
            for (int col = 0; col < t.Cells[row].Count && col < t.ColumnWidths.Count; col++)
            {
                var cell = t.Cells[row][col];
                if (cell.Covered) continue;
                var cr = Cell(row, col, cell.RowSpan, cell.ColumnSpan);
                using (var path = ShapeGeometry.Rect(cr)) FillPath(c, path, cell.Fill);
                c.DrawRect(cr, grid);
                var area = new TextArea(cell.StoryId, Inset(cr, 2), 1, 0, VerticalTextAlignment.Top);
                DrawText(c, TextFor(cell.StoryId, [area])[cell.StoryId], t, screen);
            }
    }

    // ---------------------------------------------------------------- whole-document outputs

    /// <summary>Renders one page to a bitmap of the given width in pixels (page navigator thumbnails, previews).</summary>
    public SKBitmap RenderPage(Page page, int widthPx)
    {
        float scale = widthPx / Pt(doc.PageSetup.Width);
        int heightPx = Math.Max(1, (int)Math.Round(Pt(doc.PageSetup.Height) * scale));
        var bmp = new SKBitmap(widthPx, heightPx);
        using var c = new SKCanvas(bmp);
        c.Clear(SKColors.White);
        c.Scale(scale);
        DrawPage(c, page, screen: true);
        return bmp;
    }

    /// <summary>Draft PDF of all pages. Text stays searchable (glyph runs carry their text).</summary>
    public void ExportPdf(Stream output, string? title = null)
    {
        var meta = new SKDocumentPdfMetadata
        {
            Title = title ?? doc.Metadata.GetValueOrDefault("title") ?? "", Creator = "Microtay's Publisher", Producer = "Microtay's Publisher (Skia)",
            RasterDpi = 300,
        };
        using var pdf = SKDocument.CreatePdf(output, meta);
        foreach (var page in doc.Pages)
        {
            var c = pdf.BeginPage(Pt(doc.PageSetup.Width), Pt(doc.PageSetup.Height));
            DrawPage(c, page, screen: false);
            pdf.EndPage();
        }
        pdf.Close();
    }

    public void Dispose()
    {
        foreach (var i in images.Values) i?.Dispose();
        images.Clear();
    }
}
