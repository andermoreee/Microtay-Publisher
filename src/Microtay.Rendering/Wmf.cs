using System.Buffers.Binary;
using SkiaSharp;

namespace Microtay.Rendering;

/// <summary>
/// A Windows Metafile (WMF) player that draws into Skia, following Microsoft's published specification
/// [MS-WMF]. It covers the records clip art uses: pens, brushes, polygons, polylines, rectangles, ellipses,
/// arcs, clipping rectangles, saved states, window mapping and device-independent bitmaps. Text records and
/// pattern brushes are not drawn; they are counted in <see cref="Unsupported"/>. Publisher's own pictures are
/// often WMF; EMF is a different format and is not handled here.
/// </summary>
public sealed class Wmf
{
    /// <summary>Record function name (hex) → count, for records this player skips.</summary>
    public Dictionary<string, int> Unsupported { get; } = new();
    /// <summary>The picture's area in its own logical units (window origin and extent).</summary>
    public SKRect Bounds { get; private set; }
    public SKPicture? Picture { get; private set; }

    public static bool IsWmf(ReadOnlySpan<byte> b) =>
        b.Length >= 22 && (BinaryPrimitives.ReadUInt32LittleEndian(b) == 0x9AC6CDD7
            || (BinaryPrimitives.ReadUInt16LittleEndian(b) is 1 or 2 && BinaryPrimitives.ReadUInt16LittleEndian(b[2..]) == 9));

    /// <summary>Plays a WMF and rasterizes it, at most maxSide pixels on its longer side. Null if it is not a valid WMF.</summary>
    public static SKImage? ToImage(byte[] bytes, int maxSide = 1600)
    {
        var w = Load(bytes);
        if (w?.Picture is null || w.Bounds.Width <= 0 || w.Bounds.Height <= 0) return null;
        float scale = maxSide / Math.Max(w.Bounds.Width, w.Bounds.Height);
        var size = new SKSizeI(Math.Max(1, (int)Math.Round(w.Bounds.Width * scale)), Math.Max(1, (int)Math.Round(w.Bounds.Height * scale)));
        using var surface = SKSurface.Create(new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.Scale(size.Width / w.Bounds.Width, size.Height / w.Bounds.Height);
        surface.Canvas.Translate(-w.Bounds.Left, -w.Bounds.Top);
        surface.Canvas.DrawPicture(w.Picture);
        w.Picture.Dispose();
        return surface.Snapshot();
    }

    public static Wmf? Load(byte[] bytes)
    {
        try { var w = new Wmf(); return w.Play(bytes) ? w : null; }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException or InvalidDataException) { return null; }
    }

    // ------------------------------------------------------------------ state

    abstract record GdiObject;
    sealed record Pen(int Style, float Width, SKColor Color) : GdiObject;
    sealed record Brush(int Style, SKColor Color) : GdiObject;
    sealed record Other : GdiObject;

    sealed class State
    {
        public Pen Pen = new(0, 0, SKColors.Black);
        public Brush Brush = new(0, SKColors.White);
        public bool Winding;
        public SKPoint Position;
        public float OrgX, OrgY, ExtX = 1, ExtY = 1;
        public State Copy() => (State)MemberwiseClone();
    }

    readonly List<GdiObject?> objects = new();
    State st = new();
    readonly Stack<State> saved = new();
    SKCanvas canvas = null!;

    void Skip(int fn) { var k = "0x" + fn.ToString("X4"); Unsupported[k] = Unsupported.GetValueOrDefault(k) + 1; }

    bool Play(byte[] b)
    {
        int pos = 0;
        SKRect? placeable = null;
        if (BinaryPrimitives.ReadUInt32LittleEndian(b) == 0x9AC6CDD7)
        {
            short l = I16(b, 6), t = I16(b, 8), r = I16(b, 10), bt = I16(b, 12);
            placeable = new SKRect(Math.Min(l, r), Math.Min(t, bt), Math.Max(l, r), Math.Max(t, bt));
            pos = 22;
        }
        if (b.Length < pos + 18 || U16(b, pos + 2) != 9) return false;
        int nObjects = U16(b, pos + 10);
        for (int i = 0; i < nObjects; i++) objects.Add(null);
        pos += 18;

        // First pass: the window (the picture's coordinate space) if the file sets one.
        var window = FindWindow(b, pos);
        // The output area: the placeable header's size, else the window's. Logical coordinates are mapped from
        // the window onto it as GDI maps them onto a viewport: the window origin goes to the top left, and a
        // negative extent makes coordinates grow the other way.
        if (window is { } win) { st.OrgX = win.OrgX; st.OrgY = win.OrgY; st.ExtX = win.ExtX; st.ExtY = win.ExtY; }
        else if (placeable is { } pl) { st.OrgX = pl.Left; st.OrgY = pl.Top; st.ExtX = pl.Width; st.ExtY = pl.Height; }
        else return false;
        var area = placeable is { } pb ? pb.Size : new SKSize(Math.Abs(st.ExtX), Math.Abs(st.ExtY));
        if (area.Width <= 0 || area.Height <= 0) return false;
        Bounds = new SKRect(0, 0, area.Width, area.Height);

        using var recorder = new SKPictureRecorder();
        canvas = recorder.BeginRecording(Bounds);
        int baseSave = canvas.Save();
        while (pos + 6 <= b.Length)
        {
            long size = U32(b, pos) * 2L;
            int fn = U16(b, pos + 4);
            if (fn == 0 || size < 6 || pos + size > b.Length) break;
            Record(b, pos + 6, (int)size - 6, fn);
            pos += (int)size;
        }
        canvas.RestoreToCount(baseSave);
        Picture = recorder.EndRecording();
        return true;
    }

    static (float OrgX, float OrgY, float ExtX, float ExtY)? FindWindow(byte[] b, int pos)
    {
        float? ox = null, oy = null, ex = null, ey = null;
        while (pos + 6 <= b.Length)
        {
            long size = U32(b, pos) * 2L;
            int fn = U16(b, pos + 4);
            if (fn == 0 || size < 6 || pos + size > b.Length) break;
            if (fn == 0x020B && ox is null) { oy = I16(b, pos + 6); ox = I16(b, pos + 8); }
            if (fn == 0x020C && ex is null) { ey = I16(b, pos + 6); ex = I16(b, pos + 8); }
            pos += (int)size;
        }
        if (ex is null || ey is null) return null;
        if (ex == 0 || ey == 0) return null;
        return (ox ?? 0, oy ?? 0, ex.Value, ey.Value);
    }

    SKPoint Map(float x, float y)
    {
        // Window → output area (GDI's window-to-viewport mapping with the viewport at Bounds).
        return new SKPoint((x - st.OrgX) * Bounds.Width / st.ExtX, (y - st.OrgY) * Bounds.Height / st.ExtY);
    }

    float ScaleX => Math.Abs(Bounds.Width / st.ExtX);

    void Record(byte[] b, int p, int len, int fn)
    {
        switch (fn)
        {
            case 0x020B: st.OrgY = I16(b, p); st.OrgX = I16(b, p + 2); break;                     // SETWINDOWORG
            case 0x020C: st.ExtY = NonZero(I16(b, p)); st.ExtX = NonZero(I16(b, p + 2)); break;   // SETWINDOWEXT
            case 0x0106: st.Winding = U16(b, p) == 2; break;                                      // SETPOLYFILLMODE
            case 0x001E: saved.Push(st.Copy()); canvas.Save(); break;                             // SAVEDC
            case 0x0127:                                                                          // RESTOREDC
            {
                int n = I16(b, p);
                int count = n < 0 ? -n : saved.Count - n;
                for (int i = 0; i < Math.Max(1, count) && saved.Count > 0; i++) { st = saved.Pop(); canvas.Restore(); }
                break;
            }
            case 0x02FA:                                                                          // CREATEPENINDIRECT
                Create(new Pen(U16(b, p) & 0x0F, I16(b, p + 2), Color(b, p + 6)));
                break;
            case 0x02FC:                                                                          // CREATEBRUSHINDIRECT
            {
                int style = U16(b, p);
                if (style is 2 or 3) Skip(fn); // hatched/pattern: drawn as the solid colour
                Create(new Brush(style, Color(b, p + 2)));
                break;
            }
            case 0x00F7: case 0x01F9: case 0x0142: case 0x02FB: case 0x06FF:                      // palette, pattern brushes, font, region
                if (fn is 0x01F9 or 0x0142) Skip(fn);
                Create(new Other());
                break;
            case 0x012D:                                                                          // SELECTOBJECT
            {
                int i = U16(b, p);
                if (i < objects.Count && objects[i] is { } o)
                {
                    if (o is Pen pen) st.Pen = pen;
                    else if (o is Brush br) st.Brush = br;
                }
                break;
            }
            case 0x01F0: { int i = U16(b, p); if (i < objects.Count) objects[i] = null; break; } // DELETEOBJECT
            case 0x0214: st.Position = new SKPoint(I16(b, p + 2), I16(b, p)); break;              // MOVETO
            case 0x0213:                                                                          // LINETO
            {
                var to = new SKPoint(I16(b, p + 2), I16(b, p));
                using var path = Build(pb => { pb.MoveTo(Map(st.Position.X, st.Position.Y)); pb.LineTo(Map(to.X, to.Y)); });
                Stroke(path);
                st.Position = to;
                break;
            }
            case 0x0324: case 0x0325:                                                             // POLYGON, POLYLINE
            {
                int n = I16(b, p);
                if (n < 2 || len < 2 + n * 4) break;
                using var path = Build(pb => Poly(pb, b, p + 2, n, fn == 0x0324));
                if (fn == 0x0324) FillAndStroke(path); else Stroke(path);
                break;
            }
            case 0x0538:                                                                          // POLYPOLYGON
            {
                int polys = U16(b, p), q = p + 2 + polys * 2;
                using var path = Build(pb =>
                {
                    for (int i = 0; i < polys; i++)
                    {
                        int n = U16(b, p + 2 + i * 2);
                        if (q + n * 4 > p + len) break;
                        Poly(pb, b, q, n, true);
                        q += n * 4;
                    }
                });
                FillAndStroke(path);
                break;
            }
            case 0x041B: case 0x0418: case 0x061C:                                                // RECTANGLE, ELLIPSE, ROUNDRECT
            {
                int o = fn == 0x061C ? 4 : 0;
                var r = Rect(b, p + o);
                using var path = Build(pb =>
                {
                    if (fn == 0x0418) pb.AddOval(r, SKPathDirection.Clockwise);
                    else if (fn == 0x061C)
                    {
                        float rh = Math.Abs(I16(b, p)) * ScaleX / 2, rw = Math.Abs(I16(b, p + 2)) * ScaleX / 2;
                        pb.AddRoundRect(new SKRoundRect(r, rw, rh));
                    }
                    else pb.AddRect(r, SKPathDirection.Clockwise);
                });
                FillAndStroke(path);
                break;
            }
            case 0x0817: case 0x081A: case 0x0830:                                                // ARC, PIE, CHORD
            {
                var r = Rect(b, p + 8);
                var end = Map(I16(b, p + 2), I16(b, p));
                var start = Map(I16(b, p + 6), I16(b, p + 4));
                float a0 = Angle(r, start), a1 = Angle(r, end);
                // GDI draws arcs counter-clockwise from start to end (in a y-down space Skia measures clockwise).
                float sweep = a1 - a0;
                if (sweep >= 0) sweep -= 360;
                using var path = Build(pb =>
                {
                    if (fn == 0x081A) pb.MoveTo(r.MidX, r.MidY);
                    pb.ArcTo(r, a0, sweep, fn != 0x081A);
                    if (fn != 0x0817) pb.Close();
                });
                if (fn == 0x0817) Stroke(path); else FillAndStroke(path);
                break;
            }
            case 0x0416:                                                                          // INTERSECTCLIPRECT
                canvas.ClipRect(Rect(b, p), SKClipOperation.Intersect, antialias: false);
                break;
            case 0x0415:                                                                          // EXCLUDECLIPRECT
                canvas.ClipRect(Rect(b, p), SKClipOperation.Difference, antialias: false);
                break;
            case 0x0F43: Dib(b, p, len, 4 + 2, srcFirst: true); break;                            // STRETCHDIB
            case 0x0B41: if (len > 22) Dib(b, p, len, 4, srcFirst: true); else Skip(fn); break;   // DIBSTRETCHBLT
            case 0x0940: if (len > 18) DibBitBlt(b, p, len); else Skip(fn); break;                // DIBBITBLT
            // State with no effect on what is drawn here: map mode, background mode and colour, ROP2, stretch
            // mode, text alignment and colour, viewport (Bounds already gives the output area), escapes.
            case 0x0103: case 0x0102: case 0x0201: case 0x0104: case 0x0107: case 0x012E: case 0x0209:
            case 0x020D: case 0x020E: case 0x0626: case 0x0234: case 0x0035: case 0x0211: case 0x0412: case 0x0410:
                break;
            default: Skip(fn); break;
        }
    }

    static float NonZero(short v) => v == 0 ? 1 : v;

    void Create(GdiObject o)
    {
        int i = objects.IndexOf(null);
        if (i < 0) { objects.Add(o); return; }
        objects[i] = o;
    }

    SKRect Rect(byte[] b, int p)
    {
        // bottom, right, top, left
        var a = Map(I16(b, p + 6), I16(b, p + 4));
        var c = Map(I16(b, p + 2), I16(b, p));
        return new SKRect(Math.Min(a.X, c.X), Math.Min(a.Y, c.Y), Math.Max(a.X, c.X), Math.Max(a.Y, c.Y));
    }

    static float Angle(SKRect r, SKPoint pt) =>
        (float)(Math.Atan2((pt.Y - r.MidY) / Math.Max(r.Height, 1e-3f), (pt.X - r.MidX) / Math.Max(r.Width, 1e-3f)) * 180 / Math.PI);

    void Poly(SKPathBuilder pb, byte[] b, int q, int n, bool close)
    {
        pb.MoveTo(Map(I16(b, q), I16(b, q + 2)));
        for (int i = 1; i < n; i++) pb.LineTo(Map(I16(b, q + i * 4), I16(b, q + i * 4 + 2)));
        if (close) pb.Close();
    }

    SKPath Build(Action<SKPathBuilder> draw)
    {
        using var pb = new SKPathBuilder();
        draw(pb);
        var path = pb.Detach();
        path.FillType = st.Winding ? SKPathFillType.Winding : SKPathFillType.EvenOdd;
        return path;
    }

    void FillAndStroke(SKPath path)
    {
        if (st.Brush.Style != 1) // BS_NULL
        {
            using var fill = new SKPaint { Color = st.Brush.Color, IsAntialias = true, Style = SKPaintStyle.Fill };
            canvas.DrawPath(path, fill);
        }
        Stroke(path);
    }

    void Stroke(SKPath path)
    {
        var pen = st.Pen;
        if (pen.Style == 5) return; // PS_NULL
        // A zero-width pen is one device pixel wide whatever the scale: drawn as a hairline.
        using var paint = new SKPaint
        {
            Color = pen.Color, IsAntialias = true, Style = SKPaintStyle.Stroke,
            StrokeWidth = pen.Width <= 1 ? 0 : pen.Width * ScaleX,
        };
        float w = Math.Max(1, paint.StrokeWidth);
        paint.PathEffect = pen.Style switch
        {
            1 => SKPathEffect.CreateDash([w * 6, w * 2], 0),               // PS_DASH
            2 => SKPathEffect.CreateDash([w, w * 2], 0),                   // PS_DOT
            3 => SKPathEffect.CreateDash([w * 6, w * 2, w, w * 2], 0),     // PS_DASHDOT
            4 => SKPathEffect.CreateDash([w * 6, w * 2, w, w * 2, w, w * 2], 0),
            _ => null,
        };
        canvas.DrawPath(path, paint);
        paint.PathEffect?.Dispose();
    }

    void Dib(byte[] b, int p, int len, int skip, bool srcFirst)
    {
        // RasterOperation (4) [ColorUsage (2) for STRETCHDIB], then SrcHeight, SrcWidth, YSrc, XSrc, DestHeight, DestWidth, YDest, XDest.
        int q = p + skip;
        short srcH = I16(b, q), srcW = I16(b, q + 2), ySrc = I16(b, q + 4), xSrc = I16(b, q + 6);
        short dstH = I16(b, q + 8), dstW = I16(b, q + 10), yDst = I16(b, q + 12), xDst = I16(b, q + 14);
        DrawDib(b, q + 16, p + len - (q + 16), new SKRect(xSrc, ySrc, xSrc + srcW, ySrc + srcH), xDst, yDst, dstW, dstH);
    }

    void DibBitBlt(byte[] b, int p, int len)
    {
        // RasterOperation (4), YSrc, XSrc, Height, Width, YDest, XDest
        int q = p + 4;
        short ySrc = I16(b, q), xSrc = I16(b, q + 2), h = I16(b, q + 4), w = I16(b, q + 6), yDst = I16(b, q + 8), xDst = I16(b, q + 10);
        DrawDib(b, q + 12, p + len - (q + 12), new SKRect(xSrc, ySrc, xSrc + w, ySrc + h), xDst, yDst, w, h);
    }

    void DrawDib(byte[] b, int start, int count, SKRect src, short x, short y, short w, short h)
    {
        if (count < 12) return;
        using var bmp = DecodeDib(b.AsSpan(start, count));
        if (bmp is null) { Skip(0x0F43); return; }
        var a = Map(x, y); var c = Map(x + w, y + h);
        var dst = new SKRect(Math.Min(a.X, c.X), Math.Min(a.Y, c.Y), Math.Max(a.X, c.X), Math.Max(a.Y, c.Y));
        // DIB rows are stored bottom-up; the decoder already turns them, so source y counts from the top.
        var s = new SKRect(src.Left, bmp.Height - src.Bottom, src.Right, bmp.Height - src.Top);
        if (s.Width <= 0 || s.Height <= 0 || s.Left < 0 || s.Top < 0) s = new SKRect(0, 0, bmp.Width, bmp.Height);
        using var img = SKImage.FromBitmap(bmp);
        canvas.DrawImage(img, s, dst, new SKSamplingOptions(SKFilterMode.Linear));
    }

    /// <summary>A device-independent bitmap (BITMAPINFO and bits) decoded by giving it the BMP file header it lacks.</summary>
    static SKBitmap? DecodeDib(ReadOnlySpan<byte> dib)
    {
        uint headerSize = BinaryPrimitives.ReadUInt32LittleEndian(dib);
        int colors = 0, bitCount;
        uint compression = 0, used = 0;
        if (headerSize == 12) bitCount = BinaryPrimitives.ReadUInt16LittleEndian(dib[10..]);
        else if (headerSize >= 40)
        {
            bitCount = BinaryPrimitives.ReadUInt16LittleEndian(dib[14..]);
            compression = BinaryPrimitives.ReadUInt32LittleEndian(dib[16..]);
            used = BinaryPrimitives.ReadUInt32LittleEndian(dib[32..]);
        }
        else return null;
        if (bitCount <= 8) colors = used != 0 ? (int)used : 1 << bitCount;
        int masks = headerSize == 40 && compression == 3 ? 12 : 0;
        int offset = 14 + (int)headerSize + masks + colors * (headerSize == 12 ? 3 : 4);
        var file = new byte[14 + dib.Length];
        file[0] = (byte)'B'; file[1] = (byte)'M';
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(2), (uint)file.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(10), (uint)offset);
        dib.CopyTo(file.AsSpan(14));
        return SKBitmap.Decode(file);
    }

    static SKColor Color(byte[] b, int p) => new(b[p], b[p + 1], b[p + 2]);
    static short I16(byte[] b, int p) => BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(p));
    static ushort U16(byte[] b, int p) => BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p));
    static uint U32(byte[] b, int p) => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(p));
}
