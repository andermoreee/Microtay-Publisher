using System.Text;
using Microtay.Document;
using Microtay.Editor;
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
        cachedAreas.Clear();
        pageIndex = null;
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
        var master = doc.MasterFor(page);
        // The page's own background wins over the master's.
        DrawBackground(c, size, page.Background.Kind != FillKind.None || master is null ? page.Background : master.Background);
        if (master is not null)
        {
            // Master objects are drawn behind the page's own, with page-number fields showing this page's number.
            masterContextPage = doc.Pages.IndexOf(page);
            try { DrawShapes(c, master.Shapes, screen); }
            finally { masterContextPage = null; }
        }
        DrawShapes(c, page.Shapes, screen);
    }

    /// <summary>Draws a master page on its own (master view). Page-number fields show "#".</summary>
    public void DrawMasterPage(SKCanvas c, MasterPage master, bool screen)
    {
        var size = SKRect.Create(0, 0, Pt(doc.PageSetup.Width), Pt(doc.PageSetup.Height));
        using (var paper = new SKPaint { Color = SKColors.White }) c.DrawRect(size, paper);
        DrawBackground(c, size, master.Background);
        DrawShapes(c, master.Shapes, screen);
    }

    /// <summary>While a page's master objects are drawn: the page's index, so page-number fields show its number.</summary>
    int? masterContextPage;

    void DrawBackground(SKCanvas c, SKRect size, Fill fill)
    {
        switch (fill)
        {
            case { Kind: FillKind.Solid, Color: { } bg }:
                using (var paint = new SKPaint { Color = Color(bg, fill.Opacity) }) c.DrawRect(size, paint);
                break;
            case { Kind: FillKind.Picture, AssetId: { } id } when Image(id) is { } img:
                using (var paint = new SKPaint { IsAntialias = true, Color = SKColors.White.WithAlpha((byte)Math.Round(255 * Math.Clamp(fill.Opacity, 0, 1))) })
                {
                    var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);
                    if (fill.Tile)
                    {
                        // Tiles at the picture's size taken as 96 dpi (72 pt per 96 px).
                        using var shader = img.ToShader(SKShaderTileMode.Repeat, SKShaderTileMode.Repeat, sampling, SKMatrix.CreateScale(0.75f, 0.75f));
                        paint.Shader = shader;
                        c.DrawRect(size, paint);
                    }
                    else c.DrawImage(img, size, sampling, paint);
                }
                break;
        }
    }

    public void DrawShapes(SKCanvas c, IEnumerable<Shape> shapes, bool screen)
    {
        foreach (var s in shapes) DrawShape(c, s, screen);
    }

    public void DrawShape(SKCanvas c, Shape s, bool screen)
    {
        if (s.Effects is { } fx && EffectFilter(fx) is { } filter)
        {
            // The whole drawing of the object (fill, line, text, picture) casts the shadow and the glow.
            using (filter)
            using (var layer = new SKPaint { ImageFilter = filter })
            {
                c.SaveLayer(layer);
                DrawShapeCore(c, s, screen);
                c.Restore();
            }
        }
        else DrawShapeCore(c, s, screen);
    }

    /// <summary>Shadow and glow as one image filter over the object's drawing (null when the effects draw nothing).</summary>
    SKImageFilter? EffectFilter(ShapeEffects fx)
    {
        SKImageFilter? filter = null;
        if (fx.GlowColor is { } gc && fx.GlowRadius.Value > 0)
        {
            float rad = Pt(fx.GlowRadius);
            using var dilated = SKImageFilter.CreateDilate(rad / 2, rad / 2);
            using var glow = SKImageFilter.CreateDropShadowOnly(0, 0, rad / 2, rad / 2, Color(gc, fx.GlowOpacity), dilated);
            filter = SKImageFilter.CreateMerge([glow, null!]); // the glow, then the object itself
        }
        if (fx.ShadowColor is { } sc)
        {
            float blur = Pt(fx.ShadowBlur) / 2;
            var shadow = SKImageFilter.CreateDropShadow(Pt(fx.ShadowOffsetX), Pt(fx.ShadowOffsetY), blur, blur, Color(sc, fx.ShadowOpacity), filter);
            filter?.Dispose();
            filter = shadow;
        }
        return filter;
    }

    void DrawShapeCore(SKCanvas c, Shape s, bool screen)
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
                using (var path = ShapeGeometry.Path(a, r))
                {
                    if (!ShapeGeometry.IsOpen(a)) FillPath(c, path, s.Fill);
                    StrokePath(c, path, s.Line, defaultForOpen: ShapeGeometry.IsOpen(a));
                    if (ShapeGeometry.IsOpen(a)) DrawArrowHeads(c, path, s.Line);
                }
                if (a.StoryId is { } sid) DrawText(c, TextFor(sid, [AreaOf(a)])[a.Id], s, screen);
                break;
            case TextFrame t:
                using (var path = ShapeGeometry.Rect(r)) { FillPath(c, path, s.Fill); StrokePath(c, path, s.Line); }
                if (LayoutFor(t) is { } text)
                {
                    // Flipping a text box flips the box, not the letters: draw the text with rotation only.
                    // Vertical text turns a further 90°.
                    if (s.FlipHorizontal || s.FlipVertical || t.VerticalText)
                    {
                        c.RestoreToCount(save);
                        save = c.Save();
                        var rot = ShapeOps.TextRotation(s);
                        if (rot != 0) c.RotateDegrees((float)rot, r.MidX, r.MidY);
                    }
                    DrawText(c, text, s, screen);
                }
                break;
            case PictureFrame p:
                DrawPicture(c, p, r, screen);
                using (var path = PictureOutline(p, r)) StrokePath(c, path, s.Line);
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
        if (fill is { Kind: FillKind.Picture })
        {
            // A picture fill (an imported picture or texture fill): stretched over, or tiled across, the outline.
            int save = c.Save();
            c.ClipPath(path, antialias: true);
            DrawBackground(c, path.Bounds, fill);
            c.RestoreToCount(save);
            return;
        }
        if (fill is not { Kind: FillKind.Solid, Color: { } color }) return;
        using var paint = new SKPaint { Color = Color(color, fill.Opacity), IsAntialias = true, Style = SKPaintStyle.Fill };
        c.DrawPath(path, paint);
    }

    /// <summary>Arrowheads at the ends of an open line, pointing along the line's first and last segments.</summary>
    void DrawArrowHeads(SKCanvas c, SKPath path, LineStyle line)
    {
        if (line.StartArrow is null && line.EndArrow is null) return;
        var pts = path.Points;
        if (pts.Length < 2) return;
        var color = line.Color ?? ColorRef.Black;
        float w = line.Width > Emu.Zero ? Pt(line.Width) : 1;
        if (line.StartArrow is { } sa) Head(sa, pts[0], pts.Skip(1).FirstOrDefault(p => p != pts[0], pts[1]));
        if (line.EndArrow is { } ea) Head(ea, pts[^1], pts.Reverse().Skip(1).FirstOrDefault(p => p != pts[^1], pts[^2]));

        void Head(ArrowHead a, SKPoint tip, SKPoint from)
        {
            var d = tip - from;
            float len = d.Length;
            if (len < 1e-3f) return;
            var u = new SKPoint(d.X / len, d.Y / len);
            var n = new SKPoint(-u.Y, u.X);
            float hl = (float)(a.Length * Math.Max(w, 1)), hw = (float)(a.Width * Math.Max(w, 1)) / 2;
            var back = tip - new SKPoint(u.X * hl, u.Y * hl);
            using var b = new SKPathBuilder();
            switch (a.Kind)
            {
                case ArrowKind.Oval:
                    b.AddOval(new SKRect(back.X + u.X * hl / 2 - hw, back.Y + u.Y * hl / 2 - hw, back.X + u.X * hl / 2 + hw, back.Y + u.Y * hl / 2 + hw), SKPathDirection.Clockwise);
                    break;
                case ArrowKind.Diamond:
                    var mid = tip - new SKPoint(u.X * hl / 2, u.Y * hl / 2);
                    b.MoveTo(tip); b.LineTo(mid + new SKPoint(n.X * hw, n.Y * hw)); b.LineTo(back); b.LineTo(mid - new SKPoint(n.X * hw, n.Y * hw)); b.Close();
                    break;
                case ArrowKind.Stealth:
                    var notch = tip - new SKPoint(u.X * hl * 0.7f, u.Y * hl * 0.7f);
                    b.MoveTo(tip); b.LineTo(back + new SKPoint(n.X * hw, n.Y * hw)); b.LineTo(notch); b.LineTo(back - new SKPoint(n.X * hw, n.Y * hw)); b.Close();
                    break;
                case ArrowKind.Open:
                    b.MoveTo(back + new SKPoint(n.X * hw, n.Y * hw)); b.LineTo(tip); b.LineTo(back - new SKPoint(n.X * hw, n.Y * hw));
                    break;
                default:
                    b.MoveTo(tip); b.LineTo(back + new SKPoint(n.X * hw, n.Y * hw)); b.LineTo(back - new SKPoint(n.X * hw, n.Y * hw)); b.Close();
                    break;
            }
            using var head = b.Detach();
            using var paint = new SKPaint { Color = Color(color), IsAntialias = true, Style = a.Kind == ArrowKind.Open ? SKPaintStyle.Stroke : SKPaintStyle.Fill, StrokeWidth = w };
            c.DrawPath(head, paint);
        }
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
        var areas = chain.Select(id => doc.FindShape(id)?.Shape).OfType<TextFrame>().Select(f => AreaOf(f)).ToList();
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
                var laid = TextFor(storyId, frames.Select(f => AreaOf(f)).ToList());
                return frames.Where(f => laid.ContainsKey(f.Id)).Select(f => ((Shape)f, laid[f.Id])).ToList();
            }
        }
        var host = doc.Pages.SelectMany(p => p.Shapes).Concat(doc.ScratchArea).SelectMany(ShapeOps.SelfAndDescendants)
            .FirstOrDefault(x => x is TextFrame t && t.StoryId == storyId || x is AutoShape { StoryId: { } id } && id == storyId
                || x is TableShape tb && TableActions.Find(tb, storyId) is not null);
        return host switch
        {
            TableShape tb when TableActions.Find(tb, storyId) is var (row, col) => [(tb, TextFor(storyId, [CellArea(tb, row, col)])[storyId])],
            TextFrame t when LayoutFor(t) is { } text => [(t, text)],
            AutoShape a => [(a, TextFor(storyId, [AreaOf(a)])[a.Id])],
            _ => [],
        };
    }

    TextArea AreaOf(TextFrame f, float? height = null)
    {
        var r = Pt(ShapeOps.TextBounds(f));
        var inner = new SKRect(r.Left + Pt(f.MarginLeft), r.Top + Pt(f.MarginTop), r.Right - Pt(f.MarginRight), r.Bottom - Pt(f.MarginBottom));
        if (height is { } h) inner.Bottom = inner.Top + h;
        if (inner.Width < 1) inner.Right = inner.Left + 1;
        if (inner.Height < 1) inner.Bottom = inner.Top + 1;
        var (page, top) = PageOf(f.Id);
        int number = page >= 0 ? page + 1 : masterContextPage is { } mp ? mp + 1 : 0;
        return new TextArea(f.Id, inner, f.Columns, Pt(f.ColumnGap), f.VerticalAlignment)
        {
            PageNumber = number, PageCount = doc.Pages.Count,
            BaselineGrid = BaselineGrid(page >= 0 ? page : masterContextPage ?? 0),
            // Wrapping applies to text boxes that are not rotated, around objects in front of them on the same page.
            Obstacles = page >= 0 && f.Rotation == 0 && !f.VerticalText ? ObstaclesFor(f, doc.Pages[page], top) : [],
        };
    }

    /// <summary>The baseline guides in page points: the first guide (top margin plus offset) and the spacing.</summary>
    (float Origin, float Spacing)? BaselineGrid(int page)
    {
        var g = doc.Guides;
        if (g.BaselineSpacing.Value <= 0 || doc.Pages.Count == 0) return null;
        var top = doc.Pages[Math.Clamp(page, 0, doc.Pages.Count - 1)].Margins.Top;
        return (Pt(top + g.BaselineOffset), Pt(g.BaselineSpacing));
    }

    /// <summary>Page index (-1 when not on a page) and the index of the top-level shape that holds a shape.</summary>
    (int Page, int TopIndex) PageOf(ObjectId id)
    {
        pageIndex ??= BuildPageIndex();
        return pageIndex.TryGetValue(id, out var v) ? v : (-1, -1);
    }
    Dictionary<ObjectId, (int, int)>? pageIndex;

    Dictionary<ObjectId, (int, int)> BuildPageIndex()
    {
        var map = new Dictionary<ObjectId, (int, int)>();
        for (int p = 0; p < doc.Pages.Count; p++)
            for (int i = 0; i < doc.Pages[p].Shapes.Count; i++)
                foreach (var x in ShapeOps.SelfAndDescendants(doc.Pages[p].Shapes[i])) map[x.Id] = (p, i);
        return map;
    }

    List<WrapObstacle> ObstaclesFor(TextFrame frame, Page page, int frameTop)
    {
        var list = new List<WrapObstacle>();
        for (int i = frameTop + 1; i < page.Shapes.Count; i++)
        {
            var o = page.Shapes[i];
            if (o.Wrap == TextWrap.None || o is TextFrame t && t.StoryId == frame.StoryId) continue;
            var r = Pt(ShapeOps.RotatedBounds(o));
            float d = Pt(o.WrapDistance);
            list.Add(new WrapObstacle(new SKRect(r.Left - d, r.Top - d, r.Right + d, r.Bottom + d), o.Wrap == TextWrap.TopAndBottom));
        }
        return list;
    }

    Dictionary<ObjectId, FrameText> TextFor(ObjectId storyId, IReadOnlyList<TextArea> areas)
    {
        // A cached layout is used only for the same areas (a frame resized, moved or wrapped differently is laid out again).
        if (textCache.TryGetValue(storyId, out var cached) && cachedAreas.TryGetValue(storyId, out var ca)
            && areas.All(a => cached.ContainsKey(a.FrameId) && ca.FirstOrDefault(x => x.FrameId == a.FrameId) is { } old && old.SameAs(a)))
            return cached;
        var story = doc.Stories.GetValueOrDefault(storyId) ?? new Story(storyId);
        var laid = TextLayoutEngine.Layout(doc, story, areas, fonts, FitScale(story, areas));
        textCache[storyId] = laid;
        cachedAreas[storyId] = areas;
        return laid;
    }
    readonly Dictionary<ObjectId, IReadOnlyList<TextArea>> cachedAreas = new();

    /// <summary>
    /// Text fit of a text box not linked to others: Best Fit scales the text up or down to fill the box (without
    /// breaking words); Shrink On Overflow scales it down only as far as needed. Found by bisection on the scale.
    /// </summary>
    float FitScale(Story story, IReadOnlyList<TextArea> areas)
    {
        if (areas.Count != 1 || doc.FindShape(areas[0].FrameId)?.Shape is not TextFrame { AutoFit: AutoFit.BestFit or AutoFit.ShrinkOnOverflow } frame
            || story.Paragraphs.All(p => p.PlainText.Length == 0)) return 1;
        bool Fits(float scale)
        {
            var t = TextLayoutEngine.Layout(doc, story, areas, fonts, scale)[frame.Id];
            return !t.Overflows && (frame.AutoFit == AutoFit.ShrinkOnOverflow || !t.BrokeWord);
        }
        float lo = 0.05f, hi = frame.AutoFit == AutoFit.BestFit ? 20f : 1f;
        if (Fits(hi)) return hi;
        if (!Fits(lo)) return lo;
        for (int i = 0; i < 14; i++)
        {
            float mid = (lo + hi) / 2;
            if (Fits(mid)) lo = mid; else hi = mid;
        }
        return lo;
    }

    /// <summary>Height of a text box that shows all its text (Grow Text Box to Fit): text height plus margins.</summary>
    public Emu FitHeight(TextFrame f)
    {
        var story = doc.Stories.GetValueOrDefault(f.StoryId) ?? new Story(f.StoryId);
        var area = AreaOf(f, height: 100_000);
        var text = TextLayoutEngine.Layout(doc, story, [area], fonts)[f.Id];
        float used = text.TextLines.Count == 0 ? 0 : text.TextLines.Max(l => l.Bottom) - area.Inner.Top;
        return Emu.FromPoints(used) + f.MarginTop + f.MarginBottom;
    }

    void DrawText(SKCanvas c, FrameText text, Shape frame, bool screen)
    {
        using var paint = new SKPaint { IsAntialias = true };
        var destinations = new HashSet<string>(); // a bookmark broken over lines gets one destination
        foreach (var run in text.Runs)
        {
            paint.Color = Color(run.Format.Color);
            using var font = new SKFont(run.Typeface, run.Size) { Subpixel = true, Edging = SKFontEdging.SubpixelAntialias };
            if (run.Format.ScalingPercent is > 0 and not 100) font.ScaleX = (float)(run.Format.ScalingPercent / 100);
            using var blob = Blob(run, font);
            if (blob is not null)
            {
                if (run.Format.ShadowColor is { } sc)
                {
                    using var shadow = new SKPaint { IsAntialias = true, Color = Color(sc) };
                    float d = Math.Max(1f, run.Size * 0.06f);
                    c.DrawText(blob, run.Origin.X + d, run.Origin.Y + d, shadow);
                }
                c.DrawText(blob, run.Origin.X, run.Origin.Y, paint);
                if (run.Format.OutlineColor is { } oc && run.Format.OutlineWidthPoints > 0)
                {
                    using var outline = new SKPaint { IsAntialias = true, Color = Color(oc), Style = SKPaintStyle.Stroke,
                        StrokeWidth = (float)run.Format.OutlineWidthPoints, StrokeJoin = SKStrokeJoin.Round };
                    c.DrawText(blob, run.Origin.X, run.Origin.Y, outline);
                }
            }
            if (!screen) Annotate(c, run, destinations);
            if (run.Format.Underline != UnderlineStyle.None)
            {
                float uy = run.Origin.Y + (font.Metrics.UnderlinePosition ?? run.Size * 0.1f);
                float th = Math.Max(0.5f, font.Metrics.UnderlineThickness ?? run.Size / 18f);
                using var line = new SKPaint { Color = paint.Color, StrokeWidth = th, IsAntialias = true };
                c.DrawLine(run.Origin.X, uy, run.Origin.X + run.Width, uy, line);
            }
        }
    }

    /// <summary>
    /// PDF only (other canvases ignore annotations): a link over linked text, and a named destination at a
    /// bookmark. Links to "#name" go to the bookmark's destination.
    /// </summary>
    static void Annotate(SKCanvas c, LaidOutRun run, HashSet<string> destinations)
    {
        var rect = new SKRect(run.Origin.X, run.Origin.Y - run.Size * 0.9f, run.Origin.X + run.Width, run.Origin.Y + run.Size * 0.25f);
        if (run.Format.Hyperlink is { Length: > 1 } link)
        {
            if (link.StartsWith('#')) c.DrawLinkDestinationAnnotation(rect, link[1..]);
            else c.DrawUrlAnnotation(rect, link);
        }
        if (run.Format.Bookmark is { } name && destinations.Add(name)) c.DrawNamedDestinationAnnotation(new SKPoint(rect.Left, rect.Top), name);
    }

    internal static SKTextBlob? Blob(LaidOutRun run, SKFont font)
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
        img = !doc.Assets.TryGetValue(assetId, out var bytes) ? null
            : Wmf.IsWmf(bytes) ? Wmf.ToImage(bytes) // Windows Metafile (Publisher clip art): played, then rasterized
            : Decode(bytes);
        images[assetId] = img;
        return img;
    }

    /// <summary>A picture that cannot be decoded (empty, damaged, unknown format) is null: it is drawn as a marked frame.</summary>
    static SKImage? Decode(byte[] bytes)
    {
        if (bytes.Length == 0) return null;
        try { return SKImage.FromEncodedData(bytes); }
        catch (ArgumentException) { return null; }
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
            // Bytes kept, format not drawable here (e.g. EMF): show a marked box, never drop it.
            using var hatch = new SKPaint { Color = new SKColor(0xE8, 0xE0, 0xD0) };
            c.DrawRect(r, hatch);
            DrawPictureIcon(c, r, new SKColor(0xB0, 0x80, 0x40));
            return;
        }
        var (cl, ct, cr, cb) = p.Crop;
        var src = SKRect.Create((float)(img.Width * cl), (float)(img.Height * ct),
            (float)(img.Width * (1 - cl - cr)), (float)(img.Height * (1 - ct - cb)));
        using var paint = new SKPaint { IsAntialias = true };
        using var recolor = RecolorFilter(p.Recolor);
        paint.ColorFilter = recolor;
        int save = c.Save();
        if (p.CornerRadius > 0) using (var outline = PictureOutline(p, r)) c.ClipPath(outline, antialias: true);
        c.DrawImage(img, src, r, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
        c.RestoreToCount(save);
    }

    /// <summary>The picture frame's outline: a rectangle, rounded when the picture has rounded corners.</summary>
    static SKPath PictureOutline(PictureFrame p, SKRect r)
    {
        if (p.CornerRadius <= 0) return ShapeGeometry.Rect(r);
        float rad = (float)(Math.Clamp(p.CornerRadius, 0, 0.5) * Math.Min(r.Width, r.Height));
        using var b = new SKPathBuilder();
        b.AddRoundRect(new SKRoundRect(r, rad, rad));
        return b.Detach();
    }

    /// <summary>Colour matrices of the Recolor gallery (luminance weights of Rec. 709).</summary>
    SKColorFilter? RecolorFilter(string? recolor)
    {
        const float R = 0.2126f, G = 0.7152f, B = 0.0722f;
        switch (recolor)
        {
            case "grayscale":
                return SKColorFilter.CreateColorMatrix([R, G, B, 0, 0, R, G, B, 0, 0, R, G, B, 0, 0, 0, 0, 0, 1, 0]);
            case "sepia":
                return SKColorFilter.CreateColorMatrix([0.393f, 0.769f, 0.189f, 0, 0, 0.349f, 0.686f, 0.168f, 0, 0, 0.272f, 0.534f, 0.131f, 0, 0, 0, 0, 0, 1, 0]);
            case "washout": // faded towards white, as Publisher's Washout
                return SKColorFilter.CreateColorMatrix([0.35f, 0, 0, 0, 0.65f, 0, 0.35f, 0, 0, 0.65f, 0, 0, 0.35f, 0, 0.65f, 0, 0, 0, 1, 0]);
            case "blackwhite": // luminance pushed hard to black or white
                const float k = 12;
                return SKColorFilter.CreateColorMatrix([R * k, G * k, B * k, 0, -0.5f * k, R * k, G * k, B * k, 0, -0.5f * k, R * k, G * k, B * k, 0, -0.5f * k, 0, 0, 0, 1, 0]);
            case { } t when t.StartsWith("tint:") && Enum.TryParse<SchemeSlot>(t[5..], out var slot):
            {
                // Dark parts take the colour, light parts stay light.
                var col = doc.ColorScheme.Resolve(new SchemeColor(slot));
                float cr = col.R / 255f, cg = col.G / 255f, cb = col.B / 255f;
                return SKColorFilter.CreateColorMatrix([
                    R * (1 - cr), G * (1 - cr), B * (1 - cr), 0, cr,
                    R * (1 - cg), G * (1 - cg), B * (1 - cg), 0, cg,
                    R * (1 - cb), G * (1 - cb), B * (1 - cb), 0, cb,
                    0, 0, 0, 1, 0]);
            }
            default: return null;
        }
    }

    /// <summary>
    /// Crop mode (screen only): the parts of the picture cropped away, faded, around the frame, so the user sees
    /// what dragging a crop handle will bring back.
    /// </summary>
    public void DrawCropGhost(SKCanvas c, PictureFrame p)
    {
        if (p.AssetId is null || Image(p.AssetId) is not { } img) return;
        var r = Pt(p.Bounds);
        var (cl, ct, cr, cb) = p.Crop;
        double fw = r.Width / Math.Max(0.01, 1 - cl - cr), fh = r.Height / Math.Max(0.01, 1 - ct - cb);
        var full = SKRect.Create((float)(r.Left - cl * fw), (float)(r.Top - ct * fh), (float)fw, (float)fh);
        int save = c.Save();
        if (p.Rotation != 0) c.RotateDegrees((float)p.Rotation, r.MidX, r.MidY);
        c.ClipRect(r, SKClipOperation.Difference);
        using var paint = new SKPaint { Color = SKColors.White.WithAlpha(90) };
        c.DrawImage(img, full, new SKSamplingOptions(SKFilterMode.Linear), paint);
        using var edge = new SKPaint { Color = new SKColor(0x40, 0x40, 0x40), Style = SKPaintStyle.Stroke, StrokeWidth = 0, PathEffect = SKPathEffect.CreateDash([3, 3], 0) };
        c.DrawRect(full, edge);
        c.RestoreToCount(save);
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

    /// <summary>Text area of a table cell: the cell (grid scaled to the table's bounds) inside 0.04 inch, as in Publisher.</summary>
    static TextArea CellArea(TableShape t, int row, int col) =>
        new(t.Cells[row][col].StoryId, Inset(Pt(TableActions.CellRect(t, row, col)), 2.88f), 1, 0, t.Cells[row][col].VerticalAlignment);

    void DrawTable(SKCanvas c, TableShape t, SKRect r, bool screen)
    {
        if (t.ColumnWidths.Count == 0 || t.RowHeights.Count == 0) return;
        using var grid = new SKPaint { Color = new SKColor(0, 0, 0), Style = SKPaintStyle.Stroke, StrokeWidth = 0.5f, IsAntialias = true };
        for (int row = 0; row < t.Cells.Count && row < t.RowHeights.Count; row++)
            for (int col = 0; col < t.Cells[row].Count && col < t.ColumnWidths.Count; col++)
            {
                var cell = t.Cells[row][col];
                if (cell.Covered) continue;
                var cr = Pt(TableActions.CellRect(t, row, col));
                using (var path = ShapeGeometry.Rect(cr)) FillPath(c, path, cell.Fill);
                c.DrawRect(cr, grid);
                if (doc.Stories.ContainsKey(cell.StoryId))
                    DrawText(c, TextFor(cell.StoryId, [CellArea(t, row, col)])[cell.StoryId], t, screen);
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

    /// <summary>Largest image side written by <see cref="ExportImage"/>, in pixels.</summary>
    public const int MaxImageSide = 16000;

    /// <summary>
    /// Writes one page as a PNG or JPEG at the given resolution (white paper, print appearance: no guides).
    /// The file is written to a temporary name first, so a failure never leaves a damaged file in place of an existing one.
    /// </summary>
    public void ExportImage(Page page, string path, int dpi)
    {
        var fmt = Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg" ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png;
        double inches = doc.PageSetup.Width.Value / (double)Emu.PerInch;
        int width = (int)Math.Clamp(Math.Round(inches * dpi), 1, MaxImageSide);
        float scale = width / Pt(doc.PageSetup.Width);
        int height = Math.Max(1, (int)Math.Round(Pt(doc.PageSetup.Height) * scale));
        if (height > MaxImageSide) { scale *= MaxImageSide / (float)height; width = Math.Max(1, (int)(width * (MaxImageSide / (float)height))); height = MaxImageSide; }
        using var bmp = new SKBitmap(width, height);
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(SKColors.White);
            c.Scale(scale);
            DrawPage(c, page, screen: false);
        }
        using var data = bmp.Encode(fmt, fmt == SKEncodedImageFormat.Jpeg ? 92 : 100);
        var temp = path + ".tmp";
        try
        {
            using (var fs = File.Create(temp)) data.SaveTo(fs);
            File.Move(temp, path, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public void Dispose()
    {
        foreach (var i in images.Values) i?.Dispose();
        images.Clear();
    }
}
