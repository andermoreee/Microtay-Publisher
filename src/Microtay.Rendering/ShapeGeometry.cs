using Microtay.Document;
using SkiaSharp;

namespace Microtay.Rendering;

/// <summary>
/// Outlines of the preset shapes offered in Phase 3, drawn into a rectangle. Preset names are the shared Office
/// names (OOXML presetShapeDefinitions); the geometry here is Microtay's own and uses default adjustments only.
/// Unknown presets draw as a rectangle and are reported by <see cref="IsSupported"/>.
/// </summary>
public static class ShapeGeometry
{
    static readonly HashSet<string> Supported =
    [
        "rect", "roundRect", "ellipse", "triangle", "rtTriangle", "diamond", "parallelogram", "trapezoid", "pentagon", "hexagon",
        "rightArrow", "leftArrow", "upArrow", "downArrow", "star5", "plus", "line",
    ];

    public static bool IsSupported(string preset) => Supported.Contains(preset);
    public static bool IsOpen(string preset) => preset == "line";
    public static bool IsOpen(AutoShape a) => a.Preset == AutoShape.CustomPreset ? a.IsOpenPath : IsOpen(a.Preset);

    /// <summary>The outline of a shape: its preset, or its custom outline scaled into r.</summary>
    public static SKPath Path(AutoShape a, SKRect r) =>
        a.Preset == AutoShape.CustomPreset && a.CustomPath is { } cmds ? Custom(cmds, r) : Path(a.Preset, r, a.Adjustments);

    public static SKPath Custom(IReadOnlyList<PathCommand> cmds, SKRect r)
    {
        using var p = new SKPathBuilder();
        float X(double v) => r.Left + (float)v * r.Width;
        float Y(double v) => r.Top + (float)v * r.Height;
        foreach (var c in cmds)
        {
            var q = c.Points;
            switch (c.Kind)
            {
                case 'M' when q.Length >= 2: p.MoveTo(X(q[0]), Y(q[1])); break;
                case 'L' when q.Length >= 2: p.LineTo(X(q[0]), Y(q[1])); break;
                case 'Q' when q.Length >= 4: p.QuadTo(X(q[0]), Y(q[1]), X(q[2]), Y(q[3])); break;
                case 'C' when q.Length >= 6: p.CubicTo(X(q[0]), Y(q[1]), X(q[2]), Y(q[3]), X(q[4]), Y(q[5])); break;
                case 'Z': p.Close(); break;
            }
        }
        return p.Detach();
    }

    public static SKPath Rect(SKRect r)
    {
        using var b = new SKPathBuilder();
        b.AddRect(r, SKPathDirection.Clockwise);
        return b.Detach();
    }

    public static SKPath Path(string preset, SKRect r, IReadOnlyDictionary<string, long>? adjustments = null)
    {
        using var p = new SKPathBuilder();
        float l = r.Left, t = r.Top, w = r.Width, h = r.Height, cx = r.MidX, cy = r.MidY, rr = r.Right, b = r.Bottom;
        float ss = Math.Min(w, h);
        switch (preset)
        {
            case "ellipse": p.AddOval(r, SKPathDirection.Clockwise); break;
            case "roundRect":
                float adj = (adjustments?.GetValueOrDefault("adj", 16667) ?? 16667) / 100000f;
                p.AddRoundRect(new SKRoundRect(r, ss * adj, ss * adj), SKPathDirection.Clockwise);
                break;
            case "triangle": Poly(p, (cx, t), (rr, b), (l, b)); break;
            case "rtTriangle": Poly(p, (l, t), (rr, b), (l, b)); break;
            case "diamond": Poly(p, (cx, t), (rr, cy), (cx, b), (l, cy)); break;
            case "parallelogram": { float o = ss * 0.25f; Poly(p, (l + o, t), (rr, t), (rr - o, b), (l, b)); break; }
            case "trapezoid": { float o = ss * 0.25f; Poly(p, (l + o, t), (rr - o, t), (rr, b), (l, b)); break; }
            case "pentagon": Regular(p, r, 5, -90); break;
            case "hexagon": { float o = ss * 0.25f; Poly(p, (l + o, t), (rr - o, t), (rr, cy), (rr - o, b), (l + o, b), (l, cy)); break; }
            case "rightArrow": { float head = Math.Min(w, h) * 0.5f, bt = t + h * 0.25f, bb = b - h * 0.25f; Poly(p, (l, bt), (rr - head, bt), (rr - head, t), (rr, cy), (rr - head, b), (rr - head, bb), (l, bb)); break; }
            case "leftArrow": { float head = Math.Min(w, h) * 0.5f, bt = t + h * 0.25f, bb = b - h * 0.25f; Poly(p, (rr, bt), (l + head, bt), (l + head, t), (l, cy), (l + head, b), (l + head, bb), (rr, bb)); break; }
            case "upArrow": { float head = Math.Min(w, h) * 0.5f, bl = l + w * 0.25f, br = rr - w * 0.25f; Poly(p, (bl, b), (bl, t + head), (l, t + head), (cx, t), (rr, t + head), (br, t + head), (br, b)); break; }
            case "downArrow": { float head = Math.Min(w, h) * 0.5f, bl = l + w * 0.25f, br = rr - w * 0.25f; Poly(p, (bl, t), (bl, b - head), (l, b - head), (cx, b), (rr, b - head), (br, b - head), (br, t)); break; }
            case "star5": Star(p, r, 5, 0.382f); break;
            case "plus": { float o = ss * 0.25f; Poly(p, (l + o, t), (rr - o, t), (rr - o, t + o), (rr, t + o), (rr, b - o), (rr - o, b - o), (rr - o, b), (l + o, b), (l + o, b - o), (l, b - o), (l, t + o), (l + o, t + o)); break; }
            case "line": p.MoveTo(l, t); p.LineTo(rr, b); break;
            default: p.AddRect(r, SKPathDirection.Clockwise); break;
        }
        return p.Detach();
    }

    static void Poly(SKPathBuilder p, params (float X, float Y)[] pts)
    {
        p.MoveTo(pts[0].X, pts[0].Y);
        foreach (var (x, y) in pts.Skip(1)) p.LineTo(x, y);
        p.Close();
    }

    static void Regular(SKPathBuilder p, SKRect r, int n, float startDeg) =>
        Poly(p, Enumerable.Range(0, n).Select(i =>
        {
            double a = (startDeg + 360.0 * i / n) * Math.PI / 180;
            return (r.MidX + r.Width / 2 * (float)Math.Cos(a), r.MidY + r.Height / 2 * (float)Math.Sin(a));
        }).ToArray());

    static void Star(SKPathBuilder p, SKRect r, int points, float inner) =>
        Poly(p, Enumerable.Range(0, points * 2).Select(i =>
        {
            double a = (-90 + 180.0 * i / points) * Math.PI / 180;
            float k = i % 2 == 0 ? 1 : inner;
            return (r.MidX + r.Width / 2 * k * (float)Math.Cos(a), r.MidY + r.Height / 2 * k * (float)Math.Sin(a));
        }).ToArray());
}
