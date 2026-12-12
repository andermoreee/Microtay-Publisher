using Microtay.Document;

namespace Microtay.Editor;

/// <summary>Where a page is drawn on the canvas, in canvas ("world") EMU coordinates.</summary>
public readonly record struct PagePlacement(int PageIndex, Emu X, Emu Y)
{
    public Emu ToPageX(Emu worldX) => worldX - X;
    public Emu ToPageY(Emu worldY) => worldY - Y;
}

/// <summary>
/// Arranges the visible page or two-page spread on the canvas, with a pasteboard (the scratch area) around it.
/// Spreads follow the binding (ADR-0005): with right-to-left binding the lower page number is on the right.
/// Page 1 is always shown alone, as in a printed book.
/// </summary>
public sealed class CanvasLayout
{
    CanvasLayout(IReadOnlyList<PagePlacement> pages, Emu width, Emu height, Emu pageWidth, Emu pageHeight)
    { Pages = pages; WorldWidth = width; WorldHeight = height; PageWidth = pageWidth; PageHeight = pageHeight; }

    public IReadOnlyList<PagePlacement> Pages { get; }
    public Emu WorldWidth { get; }
    public Emu WorldHeight { get; }
    public Emu PageWidth { get; }
    public Emu PageHeight { get; }
    /// <summary>Bounds of the page or spread (without pasteboard), in world coordinates.</summary>
    public EmuRect SpreadBounds => new(Pages[0].X, Pages[0].Y, new(PageWidth.Value * Pages.Count), PageHeight);

    public static Emu PasteboardFor(PageSetup setup) => new(Math.Max(Emu.FromInches(2).Value, Math.Max(setup.Width.Value, setup.Height.Value) / 4));

    public static IReadOnlyList<int> SpreadPages(int pageIndex, int pageCount, bool twoPage, Binding binding)
    {
        if (!twoPage || pageIndex == 0) return [pageIndex];
        int start = pageIndex % 2 == 1 ? pageIndex : pageIndex - 1;
        var pair = start + 1 < pageCount ? new[] { start, start + 1 } : new[] { start };
        if (binding == Binding.RightToLeft) Array.Reverse(pair);
        return pair;
    }

    public static CanvasLayout For(EditorSession s)
    {
        var setup = s.Document.PageSetup;
        var pb = PasteboardFor(setup);
        var visual = SpreadPages(s.ActivePageIndex, s.Document.Pages.Count, s.View.TwoPageSpread, s.Document.Binding);
        var placements = visual.Select((p, i) => new PagePlacement(p, new(pb.Value + i * setup.Width.Value), pb)).ToList();
        return new CanvasLayout(placements,
            new(2 * pb.Value + visual.Count * setup.Width.Value), new(2 * pb.Value + setup.Height.Value), setup.Width, setup.Height);
    }

    public PagePlacement Placement(int pageIndex) => Pages.FirstOrDefault(p => p.PageIndex == pageIndex, Pages[0]);

    /// <summary>The page under a world point; outside every page, the nearest page horizontally (objects there are on the scratch area of that page's view).</summary>
    public PagePlacement NearestPage(Emu worldX)
    {
        foreach (var p in Pages)
            if (worldX < p.X + PageWidth) return p;
        return Pages[^1];
    }

    public bool IsOnPage(Emu worldX, Emu worldY) =>
        Pages.Any(p => worldX >= p.X && worldX <= p.X + PageWidth && worldY >= p.Y && worldY <= p.Y + PageHeight);
}

/// <summary>
/// Maps canvas world EMU to device-independent pixels (WPF units, 96 per inch) for a zoom level and scroll position.
/// When the content is smaller than the viewport it is centred.
/// </summary>
public readonly record struct ViewTransform(double Scale, double OffsetX, double OffsetY)
{
    public const double Dpi = 96;
    public static double ScaleFor(double zoom) => zoom * Dpi / Emu.PerInch;

    public (double X, double Y) ToScreen(Emu x, Emu y) => (x.Value * Scale - OffsetX, y.Value * Scale - OffsetY);
    public (Emu X, Emu Y) ToWorld(double sx, double sy) => (new((long)Math.Round((sx + OffsetX) / Scale)), new((long)Math.Round((sy + OffsetY) / Scale)));
    /// <summary>EMU covered by one screen pixel (for hit tolerances).</summary>
    public Emu PixelsToEmu(double px) => new((long)Math.Round(px / Scale));

    public static ViewTransform For(CanvasLayout layout, double zoom, double viewportWidth, double viewportHeight, double scrollX, double scrollY)
    {
        double scale = ScaleFor(zoom);
        double cw = layout.WorldWidth.Value * scale, ch = layout.WorldHeight.Value * scale;
        double ox = cw <= viewportWidth ? -(viewportWidth - cw) / 2 : Math.Clamp(scrollX, 0, cw - viewportWidth);
        double oy = ch <= viewportHeight ? -(viewportHeight - ch) / 2 : Math.Clamp(scrollY, 0, ch - viewportHeight);
        return new ViewTransform(scale, ox, oy);
    }

    /// <summary>Zoom that fits the page/spread (WholePage) or its width (PageWidth) into the viewport with a small margin.</summary>
    public static double FitZoom(CanvasLayout layout, ZoomMode mode, double viewportWidth, double viewportHeight, double marginPx = 24)
    {
        var spread = layout.SpreadBounds;
        double perZoom = ScaleFor(1);
        double zw = (viewportWidth - 2 * marginPx) / (spread.Width.Value * perZoom);
        double zh = (viewportHeight - 2 * marginPx) / (spread.Height.Value * perZoom);
        double z = mode == ZoomMode.PageWidth ? zw : Math.Min(zw, zh);
        return Math.Clamp(z, ViewOptions.MinZoom, ViewOptions.MaxZoom);
    }
}
