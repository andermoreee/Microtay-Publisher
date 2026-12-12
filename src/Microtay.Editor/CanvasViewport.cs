using Microtay.Document;

namespace Microtay.Editor;

/// <summary>
/// Scrolling and zoom of the canvas: turns the session's <see cref="ViewOptions"/> (zoom mode, zoom, centre request)
/// and the control's size into the <see cref="CanvasInteraction"/>'s layout and transform. Platform-neutral so the WPF
/// canvas only forwards sizes, wheel and scroll-bar events.
/// </summary>
public sealed class CanvasViewport(EditorSession session, CanvasInteraction interaction)
{
    public EditorSession Session { get; } = session;
    public CanvasInteraction Interaction { get; } = interaction;

    /// <summary>Scroll position in screen pixels from the top-left of the world (pasteboard included).</summary>
    public double ScrollX { get; private set; }
    public double ScrollY { get; private set; }
    /// <summary>Size of the whole world (pasteboard included) at the current zoom, in pixels.</summary>
    public double ContentWidth { get; private set; }
    public double ContentHeight { get; private set; }
    public double ViewportWidth { get; private set; } = 1;
    public double ViewportHeight { get; private set; } = 1;

    int lastSpreadFirstPage = -1;
    double lastZoom = -1;

    /// <summary>Recomputes layout and transform. Call before drawing and after any size, zoom or page change.</summary>
    public void Update(double viewportWidth, double viewportHeight)
    {
        var v = Session.View;
        ViewportWidth = Math.Max(1, viewportWidth);
        ViewportHeight = Math.Max(1, viewportHeight);
        v.ViewportWidth = ViewportWidth;
        v.ViewportHeight = ViewportHeight;

        var layout = CanvasLayout.For(Session);
        Interaction.Layout = layout;
        bool spreadChanged = layout.Pages[0].PageIndex != lastSpreadFirstPage;
        lastSpreadFirstPage = layout.Pages[0].PageIndex;

        if (v.ZoomMode != ZoomMode.Custom) v.Zoom = ViewTransform.FitZoom(layout, v.ZoomMode, ViewportWidth, ViewportHeight);
        double scale = ViewTransform.ScaleFor(v.Zoom);
        ContentWidth = layout.WorldWidth.Value * scale;
        ContentHeight = layout.WorldHeight.Value * scale;

        if (v.CenterOn is { } target)
        {
            // CenterOn is in the active page's coordinates.
            var placement = layout.Placement(Session.ActivePageIndex);
            ScrollX = (placement.X + target.X).Value * scale - ViewportWidth / 2;
            ScrollY = (placement.Y + target.Y).Value * scale - ViewportHeight / 2;
            v.CenterOn = null;
        }
        else if (v.ZoomMode != ZoomMode.Custom || spreadChanged || lastZoom < 0)
        {
            // Fit modes and newly shown spreads start centred on the spread (top-aligned when taller than the view).
            var spread = layout.SpreadBounds;
            ScrollX = spread.CenterX.Value * scale - ViewportWidth / 2;
            ScrollY = v.ZoomMode == ZoomMode.PageWidth
                ? spread.Y.Value * scale - 24
                : spread.CenterY.Value * scale - ViewportHeight / 2;
        }
        else if (Math.Abs(v.Zoom - lastZoom) > 1e-9)
        {
            // Zoom changed by a command: keep the view centre fixed.
            double k = v.Zoom / lastZoom;
            ScrollX = (ScrollX + ViewportWidth / 2) * k - ViewportWidth / 2;
            ScrollY = (ScrollY + ViewportHeight / 2) * k - ViewportHeight / 2;
        }
        lastZoom = v.Zoom;
        Clamp();
        Interaction.Transform = ViewTransform.For(layout, v.Zoom, ViewportWidth, ViewportHeight, ScrollX, ScrollY);
    }

    void Clamp()
    {
        ScrollX = ContentWidth <= ViewportWidth ? 0 : Math.Clamp(ScrollX, 0, ContentWidth - ViewportWidth);
        ScrollY = ContentHeight <= ViewportHeight ? 0 : Math.Clamp(ScrollY, 0, ContentHeight - ViewportHeight);
    }

    public bool CanScrollX => ContentWidth > ViewportWidth;
    public bool CanScrollY => ContentHeight > ViewportHeight;

    public void ScrollTo(double x, double y)
    {
        ScrollX = x; ScrollY = y;
        Clamp();
        Interaction.Transform = ViewTransform.For(Interaction.Layout, Session.View.Zoom, ViewportWidth, ViewportHeight, ScrollX, ScrollY);
    }

    public void ScrollBy(double dx, double dy) => ScrollTo(ScrollX + dx, ScrollY + dy);

    /// <summary>Zooms by <paramref name="factor"/> keeping the world point under the screen point (sx, sy) in place.</summary>
    public void ZoomAt(double factor, double sx, double sy)
    {
        var v = Session.View;
        var (wx, wy) = Interaction.Transform.ToWorld(sx, sy);
        double zoom = Math.Clamp(v.Zoom * factor, ViewOptions.MinZoom, ViewOptions.MaxZoom);
        v.Zoom = zoom;
        v.ZoomMode = ZoomMode.Custom;
        lastZoom = zoom;
        double scale = ViewTransform.ScaleFor(zoom);
        ContentWidth = Interaction.Layout.WorldWidth.Value * scale;
        ContentHeight = Interaction.Layout.WorldHeight.Value * scale;
        // ViewTransform.For centres content smaller than the viewport; otherwise offset = scroll.
        ScrollTo(wx.Value * scale - sx, wy.Value * scale - sy);
    }

    /// <summary>Wheel step used by Ctrl+wheel (one notch = 10%).</summary>
    public const double WheelZoomStep = 1.1;
}
