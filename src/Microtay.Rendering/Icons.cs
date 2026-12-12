using SkiaSharp;

namespace Microtay.Rendering;

/// <summary>
/// The application's own icon set, drawn from simple geometry on a 16×16 grid so it scales to any size.
/// No Microsoft artwork is used (the brief requires an original look). Keys are <c>UiCommand.Icon</c> values.
/// </summary>
public static class Icons
{
    static readonly SKColor Ink = new(0x33, 0x3A, 0x45);
    static readonly SKColor Accent = new(0x1F, 0x6F, 0xC5);
    static readonly SKColor Warm = new(0xD0, 0x5C, 0x2C);
    static readonly SKColor Green = new(0x2E, 0x8B, 0x57);
    static readonly SKColor Paper = SKColors.White;

    public static IReadOnlyList<string> Known { get; } =
    [
        "align", "alignright", "aligncenter", "alignleft", "justify", "background", "bold", "bringforward", "changeshape",
        "clearformat", "columns", "copy", "cut", "delete", "edittext", "fill", "fontcolor", "group", "growfont", "indent",
        "italic", "linespacing", "lineweight", "ltr", "margins", "new", "normalview", "open", "orientation", "outdent",
        "outline", "page", "pagedelete", "pagemove", "pagerename", "pagesize", "paste", "pdf", "picture",
        "pictureplaceholder", "redo", "report", "rotate", "rtl", "save", "saveas", "scheme", "selectall", "sendbackward",
        "shapes", "shrinkfont", "singlepage", "subscript", "superscript", "textbox", "twopages", "underline", "undo",
        "ungroup", "valign", "zoom100", "zoompage", "zoomselection", "zoomwidth",
        "print", "painter", "case", "spacing", "bullets", "numbering", "pilcrow", "distribute", "styles", "textboxvertical",
        "table", "online", "wrap", "replace", "find", "guides", "spelling", "masterview", "link", "crop",
        "rowabove", "rowbelow", "colleft", "colright", "rowdelete", "coldelete", "tabledelete", "mergecells", "splitcells",
        "cell-tr", "cell-tc", "cell-tl", "cell-mr", "cell-mc", "cell-ml", "cell-br", "cell-bc", "cell-bl", "textfit", "pagenumber",
        "business", "wordart", "textfile", "symbol", "datetime", "hyperlink", "bookmark", "header", "footer", "schemefonts", "linkbreak", "effects", "recolor", "picturestyles",
    ];

    public static bool Has(string? key) => key is not null && Known.Contains(key);

    /// <summary>Renders an icon to a premultiplied BGRA bitmap of size×size pixels. Unknown keys draw a neutral square.</summary>
    public static SKBitmap Render(string? key, int size)
    {
        var bmp = new SKBitmap(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var c = new SKCanvas(bmp);
        c.Clear(SKColors.Transparent);
        c.Scale(size / 16f);
        Draw(c, key);
        return bmp;
    }

    static SKPaint Stroke(SKColor color, float w = 1.2f) =>
        new() { Color = color, Style = SKPaintStyle.Stroke, StrokeWidth = w, IsAntialias = true, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
    static SKPaint Fill(SKColor color) => new() { Color = color, Style = SKPaintStyle.Fill, IsAntialias = true };

    static void Sheet(SKCanvas c, float l = 3.5f, float t = 1.5f, float r = 12.5f, float b = 14.5f)
    {
        using var f = Fill(Paper); using var s = Stroke(Ink, 1f);
        c.DrawRect(l, t, r - l, b - t, f); c.DrawRect(l, t, r - l, b - t, s);
    }

    static void Lines(SKCanvas c, float l, float r, float top, int count, float gap = 2f, SKColor? color = null, float w = 1f)
    {
        using var s = Stroke(color ?? Ink, w);
        for (int i = 0; i < count; i++) c.DrawLine(l, top + i * gap, r, top + i * gap, s);
    }

    static void Letter(SKCanvas c, string text, float x, float y, float size, SKColor color, bool bold = false, bool italic = false)
    {
        using var tf = SKTypeface.FromFamilyName("DejaVu Serif", bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal,
            SKFontStyleWidth.Normal, italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);
        using var font = new SKFont(tf, size) { Edging = SKFontEdging.Antialias, Embolden = bold };
        using var p = Fill(color);
        c.DrawText(text, x, y, SKTextAlign.Center, font, p);
    }

    static void Arrow(SKCanvas c, float x1, float y1, float x2, float y2, SKColor color, float w = 1.3f)
    {
        using var s = Stroke(color, w);
        c.DrawLine(x1, y1, x2, y2, s);
        double a = Math.Atan2(y2 - y1, x2 - x1);
        for (int k = -1; k <= 1; k += 2)
        {
            double b = a + Math.PI + k * 0.6;
            c.DrawLine(x2, y2, x2 + (float)(3 * Math.Cos(b)), y2 + (float)(3 * Math.Sin(b)), s);
        }
    }

    /// <summary>A small table grid for the table-tools icons.</summary>
    static void SmallGrid(SKCanvas c, float l, float t, float w = 13, float h = 8)
    {
        using var p = Stroke(Ink, 1f);
        c.DrawRect(l, t, w, h, p);
        c.DrawLine(l, t + h / 2, l + w, t + h / 2, p);
        c.DrawLine(l + w / 2, t, l + w / 2, t + h, p);
    }

    static void Cross(SKCanvas c, SKPaint p)
    {
        p.StrokeWidth = 1.6f;
        c.DrawLine(9.5f, 9.5f, 14.5f, 14.5f, p);
        c.DrawLine(14.5f, 9.5f, 9.5f, 14.5f, p);
    }

    static void Magnifier(SKCanvas c)
    {
        using var s = Stroke(Ink, 1.3f); using var h = Stroke(Ink, 2.2f);
        c.DrawCircle(6.5f, 6.5f, 4.5f, s);
        c.DrawLine(10f, 10f, 14f, 14f, h);
    }

    static void Path(SKCanvas c, SKPaint p, params (float X, float Y)[] pts)
    {
        using var b = new SKPathBuilder();
        b.MoveTo(pts[0].X, pts[0].Y);
        for (int i = 1; i < pts.Length; i++) b.LineTo(pts[i].X, pts[i].Y);
        if (p.Style == SKPaintStyle.Fill) b.Close();
        using var path = b.Detach();
        c.DrawPath(path, p);
    }

    static void Draw(SKCanvas c, string? key)
    {
        using var ink = Stroke(Ink); using var accent = Stroke(Accent); using var accentFill = Fill(Accent);
        using var inkFill = Fill(Ink); using var warm = Stroke(Warm); using var warmFill = Fill(Warm);
        switch (key)
        {
            case "new": Sheet(c); using (var p = Stroke(Green, 1.6f)) { c.DrawLine(8, 5, 8, 11, p); c.DrawLine(5, 8, 11, 8, p); } break;
            case "open":
                Path(c, Fill(new SKColor(0xF2, 0xC2, 0x4F)), (1.5f, 4), (6, 4), (7.5f, 5.5f), (14.5f, 5.5f), (14.5f, 13.5f), (1.5f, 13.5f));
                Path(c, ink, (1.5f, 4), (6, 4), (7.5f, 5.5f), (14.5f, 5.5f), (14.5f, 13.5f), (1.5f, 13.5f), (1.5f, 4));
                break;
            case "save" or "saveas":
                c.DrawRoundRect(2, 2, 12, 12, 1.5f, 1.5f, accentFill);
                c.DrawRect(4.5f, 2.5f, 7, 4, Fill(Paper)); c.DrawRect(4.5f, 9, 7, 4.5f, Fill(Paper));
                if (key == "saveas") { using var p = Stroke(Warm, 1.6f); c.DrawLine(9, 14, 14.5f, 8.5f, p); }
                break;
            case "pdf": Sheet(c); c.DrawRect(2, 8, 12, 5, warmFill); using (var p = Stroke(Paper, 1f)) { c.DrawLine(4, 10.5f, 12, 10.5f, p); } break;
            case "report": Sheet(c); Lines(c, 5.5f, 10.5f, 5, 4, 2); c.DrawCircle(12, 12, 3, warmFill); using (var p = Stroke(Paper, 1.2f)) { c.DrawLine(12, 10.5f, 12, 12.3f, p); c.DrawPoint(12, 13.6f, p); } break;
            case "undo": Arrow(c, 12, 11, 4, 6, Accent); using (var p = Stroke(Accent, 1.3f)) c.DrawArc(new SKRect(4, 5, 14, 14), -100, 120, false, p); break;
            case "redo": Arrow(c, 4, 11, 12, 6, Accent); using (var p = Stroke(Accent, 1.3f)) c.DrawArc(new SKRect(2, 5, 12, 14), -80, -120, false, p); break;
            case "cut":
                using (var p = Stroke(Ink, 1.2f)) { c.DrawCircle(5, 12, 2, p); c.DrawCircle(11, 12, 2, p); c.DrawLine(6, 10.5f, 11, 2, p); c.DrawLine(10, 10.5f, 5, 2, p); }
                break;
            case "copy": Sheet(c, 2, 1.5f, 10, 11.5f); Sheet(c, 6, 4.5f, 14, 14.5f); break;
            case "paste":
                c.DrawRoundRect(2.5f, 2.5f, 9, 12, 1, 1, Fill(new SKColor(0xC8, 0x9B, 0x5E)));
                c.DrawRect(5, 1.5f, 4, 2.5f, inkFill); Sheet(c, 7, 6, 14, 14.5f);
                break;
            case "delete": using (var p = Stroke(Warm, 2f)) { c.DrawLine(4, 4, 12, 12, p); c.DrawLine(12, 4, 4, 12, p); } break;
            case "selectall": using (var p = new SKPaint { Color = Accent, Style = SKPaintStyle.Stroke, StrokeWidth = 1, PathEffect = SKPathEffect.CreateDash([2, 1.5f], 0) }) c.DrawRect(2, 2, 12, 12, p); Lines(c, 4.5f, 11.5f, 5, 4, 2); break;
            case "bold": Letter(c, "B", 8, 13, 13, Ink, bold: true); break;
            case "italic": Letter(c, "I", 8, 13, 13, Ink, italic: true); break;
            case "underline": Letter(c, "U", 8, 11.5f, 12, Ink); using (var p = Stroke(Ink, 1.2f)) c.DrawLine(3, 14, 13, 14, p); break;
            case "superscript": Letter(c, "x", 6, 13, 12, Ink); Letter(c, "2", 12.5f, 7, 7, Accent); break;
            case "subscript": Letter(c, "x", 6, 11, 12, Ink); Letter(c, "2", 12.5f, 15, 7, Accent); break;
            case "growfont": Letter(c, "A", 6, 13.5f, 13, Ink); Path(c, accentFill, (11.5f, 6), (15, 6), (13.25f, 2.5f)); break;
            case "shrinkfont": Letter(c, "A", 6, 13.5f, 10, Ink); Path(c, accentFill, (11.5f, 3), (15, 3), (13.25f, 6.5f)); break;
            case "fontcolor": Letter(c, "A", 8, 11, 11, Ink); c.DrawRect(2, 12.5f, 12, 2.5f, warmFill); break;
            case "clearformat": Letter(c, "A", 6.5f, 12, 12, Ink); using (var p = Stroke(Warm, 1.6f)) { c.DrawLine(9.5f, 9.5f, 14.5f, 14.5f, p); c.DrawLine(14.5f, 9.5f, 9.5f, 14.5f, p); } break;
            case "alignright": Lines(c, 2, 14, 3, 1); Lines(c, 6, 14, 6.5f, 1); Lines(c, 2, 14, 10, 1); Lines(c, 8, 14, 13.5f, 1); break;
            case "alignleft": Lines(c, 2, 14, 3, 1); Lines(c, 2, 10, 6.5f, 1); Lines(c, 2, 14, 10, 1); Lines(c, 2, 8, 13.5f, 1); break;
            case "aligncenter": Lines(c, 2, 14, 3, 1); Lines(c, 4, 12, 6.5f, 1); Lines(c, 2, 14, 10, 1); Lines(c, 5, 11, 13.5f, 1); break;
            case "justify": Lines(c, 2, 14, 3, 4, 3.5f); break;
            case "align": using (var p = Stroke(Accent, 1.2f)) c.DrawLine(2, 1.5f, 2, 14.5f, p); c.DrawRect(3, 3, 10, 3.5f, inkFill); c.DrawRect(3, 9.5f, 6, 3.5f, inkFill); break;
            case "valign": using (var p = Stroke(Accent, 1.2f)) c.DrawLine(1.5f, 8, 14.5f, 8, p); c.DrawRect(3, 4, 3.5f, 8, inkFill); c.DrawRect(9.5f, 5.5f, 3.5f, 5, inkFill); break;
            case "rtl": Lines(c, 2, 14, 3, 3, 2.5f); Arrow(c, 14, 12.5f, 3, 12.5f, Accent); break;
            case "ltr": Lines(c, 2, 14, 3, 3, 2.5f); Arrow(c, 2, 12.5f, 13, 12.5f, Accent); break;
            case "indent": Lines(c, 2, 14, 3, 1); Lines(c, 2, 8, 6.5f, 2, 3.5f); Lines(c, 2, 14, 13.5f, 1); Path(c, accentFill, (14, 6), (14, 11), (10.5f, 8.5f)); break;
            case "outdent": Lines(c, 2, 14, 3, 1); Lines(c, 2, 8, 6.5f, 2, 3.5f); Lines(c, 2, 14, 13.5f, 1); Path(c, accentFill, (10.5f, 6), (10.5f, 11), (14, 8.5f)); break;
            case "linespacing": Lines(c, 7, 14.5f, 3, 4, 3.3f); Arrow(c, 3, 8, 3, 2, Accent, 1f); Arrow(c, 3, 8, 3, 14, Accent, 1f); break;
            case "columns": Lines(c, 1.5f, 7, 3, 5, 2.5f); Lines(c, 9, 14.5f, 3, 5, 2.5f); break;
            case "textbox": using (var p = Stroke(Accent, 1f)) c.DrawRect(1.5f, 2.5f, 13, 11, p); Letter(c, "A", 8, 12, 10, Ink); break;
            case "edittext": Lines(c, 2, 10, 4, 3, 3); using (var p = Stroke(Warm, 2f)) c.DrawLine(8, 14, 14.5f, 7.5f, p); break;
            case "picture" or "pictureplaceholder":
                if (key == "picture") c.DrawRect(1.5f, 2.5f, 13, 11, Fill(new SKColor(0xDD, 0xEE, 0xFA)));
                using (var p = key == "picture" ? Stroke(Ink, 1f) : new SKPaint { Color = Ink, Style = SKPaintStyle.Stroke, StrokeWidth = 1, IsAntialias = true, PathEffect = SKPathEffect.CreateDash([1.5f, 1.2f], 0) })
                    c.DrawRect(1.5f, 2.5f, 13, 11, p);
                Path(c, Fill(Green), (2.5f, 12.5f), (6.5f, 7), (9, 10), (10.5f, 8.5f), (13.5f, 12.5f));
                c.DrawCircle(11, 5.5f, 1.3f, Fill(new SKColor(0xF2, 0xC2, 0x4F)));
                break;
            case "shapes": case "changeshape":
                c.DrawRect(1.5f, 6.5f, 7, 7, Fill(new SKColor(0xDD, 0xEE, 0xFA))); c.DrawRect(1.5f, 6.5f, 7, 7, ink);
                c.DrawCircle(10.5f, 5.5f, 4, Fill(new SKColor(0xF7, 0xD8, 0xC8))); c.DrawCircle(10.5f, 5.5f, 4, warm);
                if (key == "changeshape") Arrow(c, 9, 14, 14.5f, 9.5f, Accent, 1f);
                break;
            case "fill": Path(c, Fill(new SKColor(0xF2, 0xC2, 0x4F)), (3, 7), (8, 2), (13, 7), (8, 12)); Path(c, ink, (3, 7), (8, 2), (13, 7), (8, 12), (3, 7)); c.DrawCircle(13.5f, 12, 1.5f, accentFill); break;
            case "outline": using (var p = Stroke(Accent, 1.8f)) c.DrawRect(2.5f, 2.5f, 11, 11, p); break;
            case "lineweight": using (var a = Stroke(Ink, 0.7f)) c.DrawLine(2, 3, 14, 3, a); using (var b = Stroke(Ink, 1.4f)) c.DrawLine(2, 7, 14, 7, b); using (var d = Stroke(Ink, 2.6f)) c.DrawLine(2, 12, 14, 12, d); break;
            case "bringforward": c.DrawRect(1.5f, 1.5f, 8, 8, Fill(new SKColor(0xBB, 0xBB, 0xBB))); c.DrawRect(6.5f, 6.5f, 8, 8, accentFill); break;
            case "sendbackward": c.DrawRect(6.5f, 6.5f, 8, 8, accentFill); c.DrawRect(1.5f, 1.5f, 8, 8, Fill(new SKColor(0xBB, 0xBB, 0xBB))); break;
            case "group" or "ungroup":
                using (var p = new SKPaint { Color = Accent, Style = SKPaintStyle.Stroke, StrokeWidth = 1, IsAntialias = true, PathEffect = key == "ungroup" ? SKPathEffect.CreateDash([1.5f, 1.5f], 0) : null })
                    c.DrawRect(1.5f, 1.5f, 13, 13, p);
                c.DrawRect(3.5f, 3.5f, 5, 5, inkFill); c.DrawCircle(10.5f, 10.5f, 2.6f, warmFill);
                break;
            case "rotate": using (var p = Stroke(Accent, 1.3f)) c.DrawArc(new SKRect(2.5f, 2.5f, 13.5f, 13.5f), 200, 280, false, p); Path(c, accentFill, (1, 6), (5.5f, 6), (3, 9.5f)); break;
            case "page" or "singlepage": Sheet(c); Lines(c, 5.5f, 10.5f, 5, 4, 2); break;
            case "twopages": Sheet(c, 1, 2.5f, 8, 13.5f); Sheet(c, 8, 2.5f, 15, 13.5f); break;
            case "normalview": Sheet(c, 2, 2.5f, 14, 13.5f); using (var p = Stroke(Accent, 1f)) c.DrawRect(4, 4.5f, 8, 7, p); break;
            case "pagedelete": Sheet(c); using (var p = Stroke(Warm, 1.8f)) { c.DrawLine(9, 9, 14.5f, 14.5f, p); c.DrawLine(14.5f, 9, 9, 14.5f, p); } break;
            case "pagemove": Sheet(c, 2, 1.5f, 10, 12.5f); Arrow(c, 9, 13, 15, 13, Accent); break;
            case "pagerename": Sheet(c); Letter(c, "א", 8, 11, 8, Accent); break;
            case "pagesize": Sheet(c, 4, 1.5f, 12, 14.5f); Arrow(c, 8, 8, 2, 8, Accent, 1f); Arrow(c, 8, 8, 14, 8, Accent, 1f); break;
            case "orientation": Sheet(c, 1.5f, 1.5f, 8.5f, 11.5f); Sheet(c, 5.5f, 8, 15, 14.5f); break;
            case "margins": Sheet(c, 2.5f, 1.5f, 13.5f, 14.5f); using (var p = new SKPaint { Color = new SKColor(0xD0, 0x5C, 0xC8), Style = SKPaintStyle.Stroke, StrokeWidth = 1, IsAntialias = true, PathEffect = SKPathEffect.CreateDash([1.5f, 1f], 0) }) c.DrawRect(5, 4, 6, 8, p); break;
            case "background": c.DrawRect(2.5f, 1.5f, 11, 13, Fill(new SKColor(0xDD, 0xEE, 0xFA))); c.DrawRect(2.5f, 1.5f, 11, 13, ink); Path(c, Fill(Green), (3, 14), (7, 8), (13, 14)); break;
            case "scheme": c.DrawRect(1.5f, 3, 4, 10, accentFill); c.DrawRect(6, 3, 4, 10, warmFill); c.DrawRect(10.5f, 3, 4, 10, Fill(Green)); break;
            case "zoom100": Magnifier(c); Letter(c, "1", 6.5f, 9, 6, Accent); break;
            case "zoompage": Magnifier(c); using (var p = Stroke(Accent, 0.9f)) c.DrawRect(4.5f, 4, 4, 5, p); break;
            case "zoomwidth": Magnifier(c); using (var p = Stroke(Accent, 0.9f)) c.DrawLine(3.5f, 6.5f, 9.5f, 6.5f, p); break;
            case "zoomselection": Magnifier(c); c.DrawRect(5, 5, 3, 3, accentFill); break;
            case "print":
                Sheet(c, 4.5f, 1.5f, 11.5f, 6); c.DrawRoundRect(1.5f, 5.5f, 13, 6, 1, 1, Fill(new SKColor(0x88, 0x92, 0xA0)));
                Sheet(c, 4.5f, 9, 11.5f, 14.5f); Lines(c, 6, 10, 11, 2, 2);
                break;
            case "painter": c.DrawRoundRect(2, 2, 10, 4.5f, 1, 1, Fill(new SKColor(0xF2, 0xC2, 0x4F))); c.DrawRoundRect(2, 2, 10, 4.5f, 1, 1, ink); using (var p = Stroke(Ink, 1.2f)) { c.DrawLine(12, 4, 14, 4, p); c.DrawLine(14, 4, 14, 8, p); c.DrawLine(14, 8, 7, 8, p); c.DrawLine(7, 8, 7, 10, p); } c.DrawRect(5.5f, 10, 3, 5, inkFill); break;
            case "case": Letter(c, "A", 5, 13, 12, Ink); Letter(c, "a", 11.5f, 13, 10, Accent); break;
            case "spacing": Letter(c, "AV", 8, 10, 9, Ink); Arrow(c, 8, 13.5f, 2, 13.5f, Accent, 1f); Arrow(c, 8, 13.5f, 14, 13.5f, Accent, 1f); break;
            case "bullets": for (int k = 0; k < 3; k++) { c.DrawCircle(13, 3.5f + k * 4.5f, 1.2f, accentFill); Lines(c, 2, 10.5f, 3.5f + k * 4.5f, 1); } break;
            case "numbering": for (int k = 0; k < 3; k++) { Letter(c, (k + 1).ToString(), 13, 5.5f + k * 4.5f, 5.5f, Accent); Lines(c, 2, 10.5f, 3.5f + k * 4.5f, 1); } break;
            case "pilcrow": Letter(c, "\u00B6", 8, 13, 13, Ink); break;
            case "distribute": using (var p = Stroke(Accent, 1f)) { c.DrawLine(1.5f, 2, 1.5f, 14, p); c.DrawLine(14.5f, 2, 14.5f, 14, p); } Lines(c, 1.5f, 14.5f, 4, 4, 3); break;
            case "styles": Letter(c, "A", 4.5f, 8, 8, Ink, bold: true); Letter(c, "A", 11, 8, 8, Accent, italic: true); Lines(c, 2, 14, 11, 2, 2.5f); break;
            case "textboxvertical": using (var p = Stroke(Accent, 1f)) c.DrawRect(2.5f, 1.5f, 11, 13, p); using (var p = Stroke(Ink, 1f)) { c.DrawLine(10.5f, 3.5f, 10.5f, 12.5f, p); c.DrawLine(8, 3.5f, 8, 12.5f, p); c.DrawLine(5.5f, 3.5f, 5.5f, 9, p); } break;
            case "table": c.DrawRect(1.5f, 2.5f, 13, 3.5f, accentFill); using (var p = Stroke(Ink, 1f)) { c.DrawRect(1.5f, 2.5f, 13, 11, p); c.DrawLine(1.5f, 6, 14.5f, 6, p); c.DrawLine(1.5f, 9.75f, 14.5f, 9.75f, p); c.DrawLine(5.8f, 2.5f, 5.8f, 13.5f, p); c.DrawLine(10.2f, 2.5f, 10.2f, 13.5f, p); } break;
            case "online": using (var p = Stroke(Accent, 1.1f)) { c.DrawCircle(8, 8, 6, p); c.DrawOval(8, 8, 2.6f, 6, p); c.DrawLine(2, 8, 14, 8, p); } break;
            case "wrap": c.DrawRect(5.5f, 5, 5, 6, accentFill); Lines(c, 1.5f, 14.5f, 2.5f, 1); Lines(c, 1.5f, 4, 6, 3, 2.5f); Lines(c, 12, 14.5f, 6, 3, 2.5f); Lines(c, 1.5f, 14.5f, 13.5f, 1); break;
            case "replace": Letter(c, "a", 4.5f, 7, 8, Ink); Letter(c, "b", 11.5f, 14, 8, Accent); Arrow(c, 4, 10, 4, 14, Warm, 1f); Arrow(c, 12, 6, 12, 2, Warm, 1f); break;
            case "find": Magnifier(c); break;
            case "business": // a business card
                using (var f = Fill(Paper)) c.DrawRoundRect(1.5f, 3.5f, 13, 9, 1, 1, f);
                using (var p = Stroke(Ink, 1f)) c.DrawRoundRect(1.5f, 3.5f, 13, 9, 1, 1, p);
                using (var f = Fill(Accent)) c.DrawCircle(11, 7, 1.8f, f);
                Lines(c, 3.5f, 8, 6, 3, 2f); break;
            case "header": Sheet(c); using (var f = Fill(Accent)) c.DrawRect(5, 3, 6, 2, f); Lines(c, 5, 11, 7.5f, 3, 2f); break;
            case "footer": Sheet(c); Lines(c, 5, 11, 4, 3, 2f); using (var f = Fill(Accent)) c.DrawRect(5, 11, 6, 2, f); break;
            case "schemefonts": Letter(c, "א", 5, 13, 11, Accent, bold: true); Letter(c, "a", 11.5f, 13, 9, Ink); break;
            case "linkbreak":
                using (var p = Stroke(Accent, 1.6f)) { c.DrawRoundRect(1, 5.5f, 6.5f, 5, 2.5f, 2.5f, p); c.DrawRoundRect(8.5f, 5.5f, 6.5f, 5, 2.5f, 2.5f, p); }
                using (var p = Stroke(Warm, 1.2f)) { c.DrawLine(8, 2, 8, 4, p); c.DrawLine(8, 12, 8, 14, p); }
                break;
            case "effects":
                using (var f = Fill(new SKColor(0, 0, 0, 70))) c.DrawRoundRect(4.5f, 4.5f, 10, 10, 1.5f, 1.5f, f);
                c.DrawRoundRect(2, 2, 10, 10, 1.5f, 1.5f, accentFill); break;
            case "recolor":
                using (var f = Fill(new SKColor(0x88, 0x88, 0x88))) c.DrawRect(2, 3, 6, 10, f);
                using (var f = Fill(new SKColor(0xB0, 0x86, 0x50))) c.DrawRect(8, 3, 6, 10, f);
                using (var p = Stroke(Ink, 1f)) c.DrawRect(2, 3, 12, 10, p); break;
            case "picturestyles":
                using (var f = Fill(Paper)) c.DrawRect(1.5f, 2.5f, 13, 11, f);
                using (var p = Stroke(Ink, 1f)) c.DrawRect(1.5f, 2.5f, 13, 11, p);
                using (var f = Fill(Green)) c.DrawRoundRect(3.5f, 4.5f, 9, 7, 2, 2, f); break;
            case "wordart": Letter(c, "A", 8, 14, 15, Accent, bold: true); using (var p = Stroke(Warm, 0.8f)) c.DrawLine(2, 14.5f, 14, 14.5f, p); break;
            case "textfile":
                Sheet(c, 3, 1.5f, 13, 14.5f); Lines(c, 5, 11, 5, 4, 2.2f);
                Arrow(c, 8, 9, 8, 15, Accent, 1.4f); break;
            case "symbol": Letter(c, "\u03A9", 8, 13.5f, 13, Ink); break;
            case "datetime":
                using (var f = Fill(Paper)) c.DrawRect(2, 3, 12, 11, f);
                using (var p = Stroke(Ink, 1f)) c.DrawRect(2, 3, 12, 11, p);
                using (var f = Fill(Warm)) c.DrawRect(2, 3, 12, 3, f);
                using (var f = Fill(Ink)) for (int r = 0; r < 2; r++) for (int k = 0; k < 3; k++) c.DrawRect(4 + k * 3.2f, 8 + r * 3, 1.8f, 1.6f, f);
                break;
            case "hyperlink":
                using (var p = Stroke(Accent, 1.4f)) { c.DrawRoundRect(1.5f, 3.5f, 7.5f, 4.5f, 2.2f, 2.2f, p); c.DrawRoundRect(7, 3.5f, 7.5f, 4.5f, 2.2f, 2.2f, p); }
                using (var p = Stroke(Accent, 1.2f)) c.DrawLine(2, 12.5f, 14, 12.5f, p); break;
            case "bookmark":
                Path(c, accentFill, (4.5f, 1.5f), (11.5f, 1.5f), (11.5f, 14.5f), (8, 11), (4.5f, 14.5f)); break;
            case "guides": Sheet(c, 2.5f, 1.5f, 13.5f, 14.5f); using (var p = Stroke(new SKColor(0x2E, 0x9C, 0xD8), 1f)) { c.DrawLine(8, 1.5f, 8, 14.5f, p); c.DrawLine(2.5f, 8, 13.5f, 8, p); } break;
            case "spelling": Lines(c, 2, 14, 3, 2, 3, Ink, 1.4f); using (var p = Stroke(Green, 1.6f)) { c.DrawLine(4, 12, 7, 14.5f, p); c.DrawLine(7, 14.5f, 13, 10, p); } break;
            case "masterview": Sheet(c, 1.5f, 1.5f, 10.5f, 12.5f); Sheet(c, 5.5f, 3.5f, 14.5f, 14.5f); c.DrawRect(7, 5, 6, 2, accentFill); break;
            case "link": using (var p = Stroke(Accent, 1.6f)) { c.DrawRoundRect(1.5f, 5.5f, 8, 5, 2.5f, 2.5f, p); c.DrawRoundRect(6.5f, 5.5f, 8, 5, 2.5f, 2.5f, p); } break;
            case "crop": using (var p = Stroke(Ink, 1.6f)) { c.DrawLine(4.5f, 1.5f, 4.5f, 11.5f, p); c.DrawLine(4.5f, 11.5f, 14.5f, 11.5f, p); c.DrawLine(1.5f, 4.5f, 11.5f, 4.5f, p); c.DrawLine(11.5f, 4.5f, 11.5f, 14.5f, p); } break;
            case "textfit":
                using (var p = Stroke(Ink, 1f)) c.DrawRect(1.5f, 1.5f, 13, 13, p);
                Letter(c, "A", 3, 12, 10, Accent, bold: true); Letter(c, "a", 9.5f, 12, 6, Ink);
                break;
            case "pagenumber": Sheet(c); Letter(c, "1", 6, 13, 7, Accent, bold: true); break;
            case "rowabove": SmallGrid(c, 1.5f, 6.5f); c.DrawRect(1.5f, 1.5f, 13, 4, accentFill); break;
            case "rowbelow": SmallGrid(c, 1.5f, 1.5f); c.DrawRect(1.5f, 10.5f, 13, 4, accentFill); break;
            case "colleft": SmallGrid(c, 6.5f, 1.5f, 8); c.DrawRect(1.5f, 1.5f, 4, 13, accentFill); break;
            case "colright": SmallGrid(c, 1.5f, 1.5f, 8); c.DrawRect(10.5f, 1.5f, 4, 13, accentFill); break;
            case "rowdelete": SmallGrid(c, 1.5f, 1.5f); Cross(c, warm); break;
            case "coldelete": SmallGrid(c, 1.5f, 1.5f, 8); Cross(c, warm); break;
            case "tabledelete": SmallGrid(c, 1.5f, 1.5f, 13, 13); Cross(c, warm); break;
            case "mergecells":
                using (var p = Stroke(Ink, 1f)) c.DrawRect(1.5f, 3.5f, 13, 9, p);
                Arrow(c, 2.5f, 8, 7, 8, Accent, 1.1f); Arrow(c, 13.5f, 8, 9, 8, Accent, 1.1f); break;
            case "splitcells":
                using (var p = Stroke(Ink, 1f)) { c.DrawRect(1.5f, 3.5f, 13, 9, p); c.DrawLine(8, 3.5f, 8, 12.5f, p); }
                Arrow(c, 6.5f, 8, 2.5f, 8, Accent, 1.1f); Arrow(c, 9.5f, 8, 13.5f, 8, Accent, 1.1f); break;
            case { } k when k.StartsWith("cell-") && k.Length == 7:
                using (var p = Stroke(Ink, 1f)) c.DrawRect(1.5f, 1.5f, 13, 13, p);
                float top = k[5] switch { 't' => 3.5f, 'm' => 6.5f, _ => 9.5f };
                for (int i = 0; i < 2; i++)
                {
                    float w = i == 0 ? 7 : 4.5f;
                    float left = k[6] switch { 'r' => 12.5f - w, 'c' => 8 - w / 2, _ => 3.5f };
                    c.DrawRect(left, top + i * 2.5f, w, 1.2f, accentFill);
                }
                break;
            default:
                using (var p = Stroke(new SKColor(0x88, 0x88, 0x88), 1f)) c.DrawRoundRect(3, 3, 10, 10, 2, 2, p);
                c.DrawCircle(8, 8, 1.5f, Fill(new SKColor(0x88, 0x88, 0x88)));
                break;
        }
    }
}
