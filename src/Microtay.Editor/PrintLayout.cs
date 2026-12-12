namespace Microtay.Editor;

/// <summary>Printing arithmetic, kept out of the WPF layer so that it is tested.</summary>
public static class PrintLayout
{
    /// <summary>Resolution pages are rendered at for the printer.</summary>
    public const int Dpi = 300;

    /// <summary>
    /// Where a page goes on the paper's printable area: actual size when it fits, otherwise scaled down to fit
    /// (never up), centred. Units are whatever the caller uses for both (WPF: 1/96 inch).
    /// </summary>
    public static (double X, double Y, double Width, double Height, bool Reduced) Fit(double pageW, double pageH, double areaW, double areaH)
    {
        if (pageW <= 0 || pageH <= 0 || areaW <= 0 || areaH <= 0) return (0, 0, 0, 0, false);
        double s = Math.Min(1, Math.Min(areaW / pageW, areaH / pageH));
        double w = pageW * s, h = pageH * s;
        return ((areaW - w) / 2, (areaH - h) / 2, w, h, s < 0.999);
    }

    /// <summary>Page indexes (0-based) for a 1-based inclusive range from the print dialog, clamped to the document; null range = all.</summary>
    public static IReadOnlyList<int> Pages((int From, int To)? range, int pageCount)
    {
        if (pageCount <= 0) return [];
        if (range is not { } r) return Enumerable.Range(0, pageCount).ToList();
        int a = Math.Clamp(Math.Min(r.From, r.To), 1, pageCount), b = Math.Clamp(Math.Max(r.From, r.To), 1, pageCount);
        return Enumerable.Range(a - 1, b - a + 1).ToList();
    }
}
