using Microtay.Document;
using Microtay.Editor;
using SkiaSharp;

namespace Microtay.Rendering;

/// <summary>
/// Draws the editing canvas in device-independent pixels: pasteboard, the page or spread, objects, and on-screen
/// aids (margin guides, object boundaries, selection handles, rubber band, snap lines, overflow markers).
/// The UI calls this from its paint handler; tests call it to produce screenshots.
/// </summary>
public sealed class CanvasRenderer(EditorSession session, PageRenderer pages)
{
    public static readonly SKColor Pasteboard = new(0xE4, 0xE4, 0xE4);
    public static readonly SKColor Guide = new(0xD0, 0x5C, 0xC8);   // margin guides (magenta, as in Publisher)
    public static readonly SKColor Boundary = new(0x90, 0x90, 0x90);
    public static readonly SKColor Selection = new(0x1F, 0x6F, 0xC5);
    public static readonly SKColor Overflow = new(0xC0, 0x30, 0x30);

    public void Draw(SKCanvas c, CanvasInteraction interaction, double viewportWidth, double viewportHeight)
    {
        pages.Sync(session.History.Version);
        var t = interaction.Transform;
        var layout = interaction.Layout;
        float pxPerPt = (float)(t.Scale * PageRenderer.EmuPerPoint);
        c.Clear(Pasteboard);

        foreach (var pl in layout.Pages)
        {
            var page = session.Document.Pages[pl.PageIndex];
            var (sx, sy) = t.ToScreen(pl.X, pl.Y);
            var rect = SKRect.Create((float)sx, (float)sy, PageRenderer.Pt(layout.PageWidth) * pxPerPt, PageRenderer.Pt(layout.PageHeight) * pxPerPt);
            using (var shadow = new SKPaint { Color = new SKColor(0, 0, 0, 50), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 3) })
                c.DrawRect(rect.Left + 2, rect.Top + 2, rect.Width, rect.Height, shadow);
            int save = c.Save();
            c.ClipRect(rect);
            c.Translate(rect.Left, rect.Top);
            c.Scale(pxPerPt);
            if (session.EditingMaster && session.Document.MasterFor(page) is { } master) pages.DrawMasterPage(c, master, screen: true);
            else pages.DrawPage(c, page, screen: true);
            c.RestoreToCount(save);
            if (session.View.ShowBaselineGuides) DrawBaselineGuides(c, rect, pxPerPt, pl.PageIndex);
            if (session.View.ShowGuides) { DrawMargins(c, page, rect, pxPerPt, pl.PageIndex, layout); DrawGridGuides(c, rect, pxPerPt, pl.PageIndex); }
        }

        // Scratch-area objects and the parts of page objects that stick out beyond the page.
        var active = layout.Placement(session.ActivePageIndex);
        var (ax, ay) = t.ToScreen(active.X, active.Y);
        int s2 = c.Save();
        c.Translate((float)ax, (float)ay);
        c.Scale(pxPerPt);
        if (session.View.ShowScratchArea)
        {
            using (var dim = new SKPaint { Color = SKColors.White.WithAlpha(110) })
            {
                // Objects outside the page are drawn faded, as on Publisher's scratch area.
                c.SaveLayer(dim);
                var pageRect = SKRect.Create(0, 0, PageRenderer.Pt(layout.PageWidth), PageRenderer.Pt(layout.PageHeight));
                c.ClipRect(pageRect, SKClipOperation.Difference);
                pages.DrawShapes(c, session.ActiveSurface.Shapes, screen: true);
                c.Restore();
            }
            pages.DrawShapes(c, session.Document.ScratchArea, screen: true);
        }
        if (session.CroppingPicture is { } cropId && session.Document.FindShape(cropId)?.Shape is PictureFrame cropped) pages.DrawCropGhost(c, cropped);
        c.RestoreToCount(s2);

        // On-screen aids for the active page, in pixels.
        IEnumerable<Shape> visible = session.ActiveSurface.Shapes;
        if (session.View.ShowScratchArea) visible = visible.Concat(session.Document.ScratchArea);
        if (session.View.ShowBoundaries)
            foreach (var s in visible) Outline(c, t, active, s, Boundary, dashed: true);
        foreach (var tf in visible.OfType<TextFrame>())
            if (pages.LayoutFor(tf) is { Overflows: true }) OverflowMarker(c, t, active, tf);

        if (session.View.ShowFormattingMarks) DrawFormattingMarks(c, t, active, pxPerPt, visible);
        DrawTextEditing(c, t, active, pxPerPt);
        DrawSelection(c, interaction, t, active);
        if (interaction.RubberBand is { } band)
        {
            var (x0, y0) = t.ToScreen(band.X, band.Y);
            var (x1, y1) = t.ToScreen(band.Right, band.Bottom);
            using var p = new SKPaint { Color = Selection, Style = SKPaintStyle.Stroke, StrokeWidth = 1, PathEffect = SKPathEffect.CreateDash([4, 3], 0) };
            using var f = new SKPaint { Color = Selection.WithAlpha(24) };
            var r = new SKRect((float)x0, (float)y0, (float)x1, (float)y1);
            c.DrawRect(r, f); c.DrawRect(r, p);
        }
        Banners(c);
        foreach (var line in interaction.SnapLines)
        {
            var pl = layout.Placement(line.PageIndex);
            using var p = new SKPaint { Color = new SKColor(0xE0, 0x10, 0x90), StrokeWidth = 1 };
            if (line.IsVertical)
            {
                var (x, _) = t.ToScreen(pl.X + line.Position, pl.Y);
                c.DrawLine((float)x, 0, (float)x, (float)viewportHeight, p);
            }
            else
            {
                var (_, y) = t.ToScreen(pl.X, pl.Y + line.Position);
                c.DrawLine(0, (float)y, (float)viewportWidth, (float)y, p);
            }
        }
    }

    /// <summary>Blink phase of the caret, toggled by the UI's timer.</summary>
    public bool CaretVisible { get; set; } = true;
    static readonly SKColor TextHighlight = new(0x33, 0x88, 0xEE, 0x60);

    TextGeometry? ownGeometry;
    ITextGeometry Geometry => session.TextGeometry ?? (ownGeometry ??= new TextGeometry(pages, session));

    /// <summary>Selection highlight and caret of in-place text editing, in the host shape's rotation.</summary>
    void DrawTextEditing(SKCanvas c, ViewTransform t, PagePlacement pl, float pxPerPt)
    {
        if (session.TextEdit is not { } e) return;
        var g = Geometry;
        var (ox, oy) = t.ToScreen(pl.X, pl.Y);
        void InHost(ObjectId hostId, Action draw)
        {
            if (session.Document.FindShape(hostId)?.Shape is not { } host) return;
            int save = c.Save();
            c.Translate((float)ox, (float)oy);
            c.Scale(pxPerPt);
            var b = PageRenderer.Pt(host.Bounds);
            var rot = ShapeOps.TextRotation(host);
            if (rot != 0) c.RotateDegrees((float)rot, b.MidX, b.MidY);
            draw();
            c.RestoreToCount(save);
        }
        if (session.TableSelection is { } ts && session.Document.FindShape(ts.TableId)?.Shape is TableShape table)
        {
            // A range of cells: every cell in it highlighted, no caret.
            using var fill = new SKPaint { Color = TextHighlight };
            var n = ts.Range.Normalized;
            InHost(table.Id, () =>
            {
                for (int r = n.Row0; r <= n.Row1 && r < table.Cells.Count; r++)
                    for (int col = n.Col0; col <= n.Col1 && col < table.Cells[r].Count; col++)
                        if (!table.Cells[r][col].Covered) c.DrawRect(PageRenderer.Pt(TableActions.CellRect(table, r, col)), fill);
            });
            return;
        }
        if (e.HasRange)
        {
            using var fill = new SKPaint { Color = TextHighlight };
            foreach (var (hostId, r) in g.SelectionRects(e.StoryId, e.From, e.To))
                InHost(hostId, () => c.DrawRect(PageRenderer.Pt(r), fill));
        }
        else if (CaretVisible && g.Caret(e.StoryId, e.Caret) is { } caret)
        {
            InHost(caret.HostId, () =>
            {
                float w = Math.Max(1.5f / pxPerPt, 0.5f);
                using var p = new SKPaint { Color = SKColors.Black, IsAntialias = false };
                float x = PageRenderer.Pt(caret.X);
                c.DrawRect(SKRect.Create(x - w / 2, PageRenderer.Pt(caret.Top), w, PageRenderer.Pt(caret.Bottom - caret.Top)), p);
            });
        }
    }

    static readonly SKColor MarkColor = new(0x2E, 0x6C, 0xC0);

    /// <summary>Formatting marks of every story shown on the active page: ¶ at paragraph ends, ↵ at line breaks, · on spaces.</summary>
    void DrawFormattingMarks(SKCanvas c, ViewTransform t, PagePlacement pl, float pxPerPt, IEnumerable<Shape> visible)
    {
        var (ox, oy) = t.ToScreen(pl.X, pl.Y);
        var stories = visible.SelectMany(ShapeOps.SelfAndDescendants).SelectMany(x => x switch
        {
            TextFrame f => [f.StoryId],
            AutoShape { StoryId: { } id } => [id],
            TableShape tb => tb.Cells.SelectMany(r => r).Where(cell => !cell.Covered).Select(cell => cell.StoryId),
            _ => Enumerable.Empty<ObjectId>(),
        }).Distinct().ToList();
        using var paint = new SKPaint { Color = MarkColor, IsAntialias = true };
        using var font = new SKFont(SKTypeface.Default, 9);
        foreach (var id in stories)
        {
            if (!session.Document.Stories.TryGetValue(id, out var story)) continue;
            foreach (var (host, text) in pages.StoryLayout(id))
            {
                int save = c.Save();
                c.Translate((float)ox, (float)oy);
                c.Scale(pxPerPt);
                var b = PageRenderer.Pt(host.Bounds);
                var rot = ShapeOps.TextRotation(host);
                if (rot != 0) c.RotateDegrees((float)rot, b.MidX, b.MidY);
                foreach (var line in text.TextLines)
                {
                    if (line.Paragraph >= story.Paragraphs.Count) continue;
                    var ptext = story.Paragraphs[line.Paragraph].PlainText;
                    font.Size = Math.Max(4, (line.Bottom - line.Top) * 0.6f); // marks follow the text size, as in Word
                    float mid = (line.Top + line.Baseline) / 2 + font.Size * 0.3f;
                    for (int i = line.Start; i < line.End && i < ptext.Length; i++)
                    {
                        var box = line.Boxes[i - line.Start];
                        if (ptext[i] == ' ' && box.X1 > box.X0) c.DrawText("·", (box.X0 + box.X1) / 2, mid, SKTextAlign.Center, font, paint);
                        if (ptext[i] == '\u2028') DrawMark("↵", box.X0, line.Rtl);
                    }
                    if (line.LastOfParagraph)
                    {
                        float x = line.End > line.Start ? (line.Rtl ? line.Boxes.Min(bx => bx.X0) : line.Boxes.Max(bx => bx.X1)) : line.EmptyCaretX;
                        DrawMark("¶", x, line.Rtl);
                    }
                    void DrawMark(string mark, float x, bool rtl)
                    {
                        float w = font.MeasureText(mark);
                        c.DrawText(mark, rtl ? x - w - 1 : x + 1, line.Baseline, SKTextAlign.Left, font, paint);
                    }
                }
                c.RestoreToCount(save);
            }
        }
    }

    void DrawMargins(SKCanvas c, Page page, SKRect pageRect, float pxPerPt, int index, CanvasLayout layout)
    {
        var mb = session.MarginBox(index);
        var r = SKRect.Create(pageRect.Left + PageRenderer.Pt(mb.X) * pxPerPt, pageRect.Top + PageRenderer.Pt(mb.Y) * pxPerPt,
            PageRenderer.Pt(mb.Width) * pxPerPt, PageRenderer.Pt(mb.Height) * pxPerPt);
        if (r.Width <= 0 || r.Height <= 0) return;
        using var p = new SKPaint { Color = Guide, Style = SKPaintStyle.Stroke, StrokeWidth = 1, PathEffect = SKPathEffect.CreateDash([3, 3], 0) };
        c.DrawRect(r, p);
    }

    static readonly SKColor GridGuide = new(0x3C, 0x8C, 0xD8);       // grid guides (blue)
    static readonly SKColor BaselineGuide = new(0xE0, 0xA0, 0x40, 0xB0); // baseline guides (light orange)

    /// <summary>The column and row guides inside the margins: a pair of lines at each gap.</summary>
    void DrawGridGuides(SKCanvas c, SKRect pageRect, float pxPerPt, int index)
    {
        var g = session.Document.Guides;
        if (g.Columns <= 1 && g.Rows <= 1) return;
        var mb = session.MarginBox(index);
        using var p = new SKPaint { Color = GridGuide, Style = SKPaintStyle.Stroke, StrokeWidth = 1, PathEffect = SKPathEffect.CreateDash([3, 3], 0) };
        float X(Emu e) => pageRect.Left + PageRenderer.Pt(e) * pxPerPt;
        float Y(Emu e) => pageRect.Top + PageRenderer.Pt(e) * pxPerPt;
        foreach (var x in PageTools.GridLines(mb.X, mb.Width, g.Columns, g.ColumnGap)) c.DrawLine(X(x), Y(mb.Y), X(x), Y(mb.Bottom), p);
        foreach (var y in PageTools.GridLines(mb.Y, mb.Height, g.Rows, g.RowGap)) c.DrawLine(X(mb.X), Y(y), X(mb.Right), Y(y), p);
    }

    void DrawBaselineGuides(SKCanvas c, SKRect pageRect, float pxPerPt, int index)
    {
        var g = session.Document.Guides;
        float spacing = PageRenderer.Pt(g.BaselineSpacing) * pxPerPt;
        if (spacing < 3) return; // too dense to be of use at this zoom
        var mb = session.MarginBox(index);
        using var p = new SKPaint { Color = BaselineGuide, StrokeWidth = 1 };
        float left = pageRect.Left + PageRenderer.Pt(mb.X) * pxPerPt, right = pageRect.Left + PageRenderer.Pt(mb.Right) * pxPerPt;
        float bottom = pageRect.Top + PageRenderer.Pt(mb.Bottom) * pxPerPt;
        for (float y = pageRect.Top + PageRenderer.Pt(mb.Y + g.BaselineOffset) * pxPerPt; y <= bottom + 0.5f; y += spacing)
        {
            float py = MathF.Floor(y) + 0.5f; // on a pixel row, so every guide looks the same
            c.DrawLine(left, py, right, py, p);
        }
    }

    /// <summary>Notes across the top of the canvas: master view, and what to do in link and crop modes.</summary>
    void Banners(SKCanvas c)
    {
        float top = 8;
        if (session.EditingMaster)
            top = Banner(c, $"עמוד מאסטר {session.ActiveMaster?.Name} — התוכן כאן מופיע בכל העמודים שמשתמשים בו. לחזרה: תצוגה, רגילה", top);
        if (session.Tool == EditorTool.LinkText)
            top = Banner(c, "קישור תיבות טקסט: לחצו על תיבת טקסט ריקה, או על מקום ריק בעמוד ליצירת תיבה חדשה. Esc לביטול.", top);
        if (session.CroppingPicture is not null)
            top = Banner(c, "חיתוך: גררו ידית כדי לחתוך, וגררו את התמונה כדי להזיז אותה בתוך המסגרת. Esc לסיום.", top);
        if (session.Notice is { Length: > 0 } notice) Banner(c, notice, top, warning: true);
    }

    /// <summary>One banner line, laid out by the text engine (so Hebrew with Latin words reads correctly). Returns the next line's top.</summary>
    float Banner(SKCanvas c, string text, float top, bool warning = false)
    {
        var id = new ObjectId(-1);
        var format = new CharacterFormat { LatinFont = "Arial", ComplexScriptFont = "Arial", SizePoints = 13, ComplexScriptSizePoints = 13,
            Color = warning ? new RgbColor(0x8A, 0x1F, 0x11) : new RgbColor(0x5A, 0x46, 0x00) };
        var story = new Story(id) { Paragraphs = { new Paragraph(new ParagraphFormat { Direction = TextDirection.RightToLeft }) { Runs = { new TextRun(text, format) } } } };
        var laid = TextLayoutEngine.Layout(session.Document, story, [new TextArea(id, SKRect.Create(0, 0, 3000, 200), 1, 0, VerticalTextAlignment.Top)], FontCache.Shared)[id];
        if (laid.Runs.Count == 0 || laid.TextLines.Count == 0) return top;
        float left = laid.Runs.Min(r => r.Origin.X), right = laid.Runs.Max(r => r.Origin.X + r.Width);
        var line = laid.TextLines[0];
        float h = line.Bottom - line.Top + 8;
        using (var bg = new SKPaint { Color = warning ? new SKColor(0xFD, 0xE2, 0xDD) : new SKColor(0xFF, 0xF4, 0xCC) })
            c.DrawRect(8, top, right - left + 24, h, bg);
        int save = c.Save();
        c.Translate(20 - left, top + 4 - line.Top);
        using var ink = new SKPaint { IsAntialias = true };
        foreach (var run in laid.Runs)
        {
            ink.Color = pages.Color(run.Format.Color);
            using var font = new SKFont(run.Typeface, run.Size) { Subpixel = true };
            using var blob = PageRenderer.Blob(run, font);
            if (blob is not null) c.DrawText(blob, run.Origin.X, run.Origin.Y, ink);
        }
        c.RestoreToCount(save);
        return top + h + 4;
    }

    static SKPoint[] Corners(ViewTransform t, PagePlacement pl, Shape s)
    {
        var b = s.Bounds;
        long cx = b.CenterX.Value, cy = b.CenterY.Value;
        return new[] { (b.X.Value, b.Y.Value), (b.Right.Value, b.Y.Value), (b.Right.Value, b.Bottom.Value), (b.X.Value, b.Bottom.Value) }
            .Select(p => CanvasInteraction.RotatePoint(p.Item1, p.Item2, cx, cy, s.Rotation))
            .Select(p => t.ToScreen(pl.X + new Emu((long)p.X), pl.Y + new Emu((long)p.Y)))
            .Select(p => new SKPoint((float)p.X, (float)p.Y)).ToArray();
    }

    static void Outline(SKCanvas c, ViewTransform t, PagePlacement pl, Shape s, SKColor color, bool dashed)
    {
        var pts = Corners(t, pl, s);
        using var p = new SKPaint { Color = color, Style = SKPaintStyle.Stroke, StrokeWidth = 1, IsAntialias = true };
        if (dashed) p.PathEffect = SKPathEffect.CreateDash([2, 2], 0);
        c.DrawPoints(SKPointMode.Polygon, [.. pts, pts[0]], p);
    }

    static void OverflowMarker(SKCanvas c, ViewTransform t, PagePlacement pl, TextFrame f)
    {
        var pts = Corners(t, pl, f);
        var br = pts[2];
        var box = SKRect.Create(br.X - 22, br.Y + 3, 18, 13);
        using var fill = new SKPaint { Color = SKColors.White };
        using var border = new SKPaint { Color = Overflow, Style = SKPaintStyle.Stroke, StrokeWidth = 1 };
        using var dot = new SKPaint { Color = Overflow, IsAntialias = true };
        c.DrawRect(box, fill); c.DrawRect(box, border);
        for (int i = 0; i < 3; i++) c.DrawCircle(box.Left + 5 + i * 4, box.MidY + 1, 1.2f, dot); // "…": text doesn't fit
    }

    void DrawSelection(SKCanvas c, CanvasInteraction interaction, ViewTransform t, PagePlacement pl)
    {
        var sel = session.SelectedShapes;
        if (sel.Count == 0) return;
        foreach (var s in sel) Outline(c, t, pl, s, Selection, dashed: false);
        var handles = interaction.HandlePositions().ToList();
        if (sel.Count > 1)
        {
            var u = EmuRect.Union(sel.Select(x => x.Bounds));
            var (x0, y0) = t.ToScreen(pl.X + u.X, pl.Y + u.Y);
            var (x1, y1) = t.ToScreen(pl.X + u.Right, pl.Y + u.Bottom);
            using var p = new SKPaint { Color = Selection, Style = SKPaintStyle.Stroke, StrokeWidth = 1, PathEffect = SKPathEffect.CreateDash([4, 2], 0) };
            c.DrawRect(new SKRect((float)x0, (float)y0, (float)x1, (float)y1), p);
        }
        using var fill = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var stroke = new SKPaint { Color = Selection, Style = SKPaintStyle.Stroke, StrokeWidth = 1, IsAntialias = true };
        float h = (float)CanvasInteraction.HandleSizePx;
        foreach (var (handle, hx, hy) in handles)
        {
            var (x, y) = t.ToScreen(pl.X + hx, pl.Y + hy);
            if (handle == Handle.Rotate)
            {
                using var rot = new SKPaint { Color = new SKColor(0x2E, 0xA0, 0x43), IsAntialias = true };
                c.DrawCircle((float)x, (float)y, h / 2 + 1, rot);
                c.DrawCircle((float)x, (float)y, h / 2 + 1, stroke);
                continue;
            }
            var r = SKRect.Create((float)x - h / 2, (float)y - h / 2, h, h);
            if (handle is Handle.TopLeft or Handle.TopRight or Handle.BottomLeft or Handle.BottomRight) { c.DrawOval(r, fill); c.DrawOval(r, stroke); }
            else { c.DrawRect(r, fill); c.DrawRect(r, stroke); }
        }
    }
}
