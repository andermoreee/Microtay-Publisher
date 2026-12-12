using Microtay.Document;
using Microtay.Editor;
using SkiaSharp;

namespace Microtay.Rendering;

/// <summary>
/// Horizontal and vertical rulers in centimetres. Zero is at the active page's top edge and, for right-to-left
/// publications, at its right edge (numbers grow leftwards), as Hebrew Publisher does. The selection's extent is
/// shaded and the margins are shown in grey.
/// </summary>
public static class RulerRenderer
{
    public const float Thickness = 20;
    static readonly SKColor Back = new(0xF3, 0xF3, 0xF3);
    static readonly SKColor PageBack = SKColors.White;
    static readonly SKColor MarginBack = new(0xDC, 0xDC, 0xDC);
    static readonly SKColor Tick = new(0x55, 0x55, 0x55);
    static readonly SKColor SelectionBack = new(0xC6, 0xDD, 0xF5);

    /// <summary>Steps between numbered ticks, in centimetres, so labels stay at least ~40 px apart.</summary>
    public static double LabelStep(double pxPerCm)
    {
        foreach (var s in new[] { 0.5, 1, 2, 5, 10, 20, 50 })
            if (s * pxPerCm >= 40) return s;
        return 100;
    }

    public static void DrawHorizontal(SKCanvas c, EditorSession session, CanvasInteraction view, float width)
    {
        var t = view.Transform;
        var page = view.Layout.Placement(session.ActivePageIndex);
        bool rtl = session.Document.DefaultDirection == TextDirection.RightToLeft;
        var setup = session.Document.PageSetup;
        var margins = session.MarginBox(session.ActivePageIndex);
        double x0 = t.ToScreen(page.X, page.Y).X, x1 = t.ToScreen(page.X + setup.Width, page.Y).X;
        double mx0 = t.ToScreen(page.X + margins.X, page.Y).X, mx1 = t.ToScreen(page.X + margins.Right, page.Y).X;
        double origin = rtl ? x1 : x0;
        int sign = rtl ? -1 : 1;
        double pxPerCm = Emu.FromCentimeters(1).Value * t.Scale;

        c.Save();
        c.ClipRect(new SKRect(0, 0, width, Thickness));
        c.Clear(Back);
        using var fill = new SKPaint { IsAntialias = false };
        fill.Color = MarginBack; c.DrawRect(new SKRect((float)x0, 3, (float)x1, Thickness - 1), fill);
        fill.Color = PageBack; c.DrawRect(new SKRect((float)mx0, 3, (float)mx1, Thickness - 1), fill);
        if (SelectionExtent(session, page) is { } sel)
        {
            double s0 = t.ToScreen(sel.X, page.Y).X, s1 = t.ToScreen(sel.Right, page.Y).X;
            fill.Color = SelectionBack; c.DrawRect(new SKRect((float)s0, 3, (float)s1, Thickness - 1), fill);
        }
        Ticks(c, origin, sign, pxPerCm, 0, width, horizontal: true);
        using var border = new SKPaint { Color = new SKColor(0xB0, 0xB0, 0xB0), StrokeWidth = 1 };
        c.DrawLine(0, Thickness - 0.5f, width, Thickness - 0.5f, border);
        c.Restore();
    }

    public static void DrawVertical(SKCanvas c, EditorSession session, CanvasInteraction view, float height)
    {
        var t = view.Transform;
        var page = view.Layout.Placement(session.ActivePageIndex);
        var setup = session.Document.PageSetup;
        var margins = session.MarginBox(session.ActivePageIndex);
        double y0 = t.ToScreen(page.X, page.Y).Y, y1 = t.ToScreen(page.X, page.Y + setup.Height).Y;
        double my0 = t.ToScreen(page.X, page.Y + margins.Y).Y, my1 = t.ToScreen(page.X, page.Y + margins.Bottom).Y;
        double pxPerCm = Emu.FromCentimeters(1).Value * t.Scale;

        c.Save();
        c.ClipRect(new SKRect(0, 0, Thickness, height));
        c.Clear(Back);
        using var fill = new SKPaint();
        fill.Color = MarginBack; c.DrawRect(new SKRect(3, (float)y0, Thickness - 1, (float)y1), fill);
        fill.Color = PageBack; c.DrawRect(new SKRect(3, (float)my0, Thickness - 1, (float)my1), fill);
        if (SelectionExtent(session, page) is { } sel)
        {
            double s0 = t.ToScreen(page.X, sel.Y).Y, s1 = t.ToScreen(page.X, sel.Bottom).Y;
            fill.Color = SelectionBack; c.DrawRect(new SKRect(3, (float)s0, Thickness - 1, (float)s1), fill);
        }
        Ticks(c, y0, 1, pxPerCm, 0, height, horizontal: false);
        using var border = new SKPaint { Color = new SKColor(0xB0, 0xB0, 0xB0), StrokeWidth = 1 };
        c.DrawLine(Thickness - 0.5f, 0, Thickness - 0.5f, height, border);
        c.Restore();
    }

    /// <summary>Selection bounds in world coordinates, or null without a selection.</summary>
    static EmuRect? SelectionExtent(EditorSession s, PagePlacement page)
    {
        if (s.SelectedShapes.Count == 0) return null;
        var b = EmuRect.Union(s.SelectedShapes.Select(x => x.Bounds));
        return new EmuRect(b.X + page.X, b.Y + page.Y, b.Width, b.Height);
    }

    static void Ticks(SKCanvas c, double origin, int sign, double pxPerCm, double from, double to, bool horizontal)
    {
        double label = LabelStep(pxPerCm);
        double minor = label / (pxPerCm * label >= 160 ? 10 : pxPerCm * label >= 80 ? 4 : 2);
        using var tick = new SKPaint { Color = Tick, StrokeWidth = 1 };
        using var font = new SKFont(SKTypeface.FromFamilyName("DejaVu Sans"), 9) { Edging = SKFontEdging.Antialias };
        using var text = new SKPaint { Color = Tick, IsAntialias = true };
        // Range of centimetre values visible: screen = origin + sign * cm * pxPerCm.
        double cmA = (from - origin) / (sign * pxPerCm), cmB = (to - origin) / (sign * pxPerCm);
        double lo = Math.Floor(Math.Min(cmA, cmB) / minor) * minor, hi = Math.Max(cmA, cmB);
        for (double cm = lo; cm <= hi; cm += minor)
        {
            double pos = origin + sign * cm * pxPerCm;
            bool major = Math.Abs(cm / label - Math.Round(cm / label)) < 1e-6;
            float len = major ? 0 : (Math.Abs(cm / (label / 2) - Math.Round(cm / (label / 2))) < 1e-6 ? 6 : 3);
            float p = (float)Math.Round(pos) + 0.5f;
            if (major)
            {
                string s = Math.Round(Math.Abs(cm), 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (horizontal)
                {
                    c.DrawLine(p, Thickness - 6, p, Thickness - 1, tick);
                    c.DrawText(s, p + (sign > 0 ? 2 : -2), 11, sign > 0 ? SKTextAlign.Left : SKTextAlign.Right, font, text);
                }
                else
                {
                    c.DrawLine(Thickness - 6, p, Thickness - 1, p, tick);
                    c.Save();
                    c.RotateDegrees(-90, 11, p - 2);
                    c.DrawText(s, 11, p - 2, SKTextAlign.Right, font, text);
                    c.Restore();
                }
            }
            else if (horizontal) c.DrawLine(p, Thickness - 1 - len, p, Thickness - 1, tick);
            else c.DrawLine(Thickness - 1 - len, p, Thickness - 1, p, tick);
        }
    }
}
