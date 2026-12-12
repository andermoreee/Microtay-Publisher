using System.Runtime.InteropServices;
using System.Text;
using HarfBuzzSharp;
using SkiaSharp;
using HbBuffer = HarfBuzzSharp.Buffer;
using HbFont = HarfBuzzSharp.Font;

namespace Microtay.Rendering;

/// <summary>
/// Finds typefaces for document fonts, with fallback (ADR-0006): first the requested family, then families that
/// cover Hebrew or Latin, then any installed font that has the character. Missing fonts are recorded so the UI can
/// report them rather than silently substituting.
/// </summary>
public sealed class FontCache : IDisposable
{
    readonly Dictionary<(string, bool, bool), SKTypeface> typefaces = new();
    readonly Dictionary<(SKTypeface, int), SKTypeface> fallback = new();
    readonly Dictionary<SKTypeface, HbShaper> shapers = new();
    readonly HashSet<string> missing = new(StringComparer.OrdinalIgnoreCase);
    readonly object gate = new();

    /// <summary>Used when a font is not installed, in order of preference.</summary>
    public static readonly string[] HebrewFallbacks = ["David", "Arial", "David CLM", "Noto Sans Hebrew", "DejaVu Sans"];
    public static readonly string[] LatinFallbacks = ["Arial", "Liberation Sans", "DejaVu Sans", "Noto Sans"];

    public static FontCache Shared { get; } = new();

    /// <summary>Requested fonts that are not installed (substituted when drawing).</summary>
    public IReadOnlyCollection<string> MissingFonts { get { lock (gate) return missing.ToList(); } }

    public SKTypeface Resolve(string family, bool bold, bool italic, bool hebrew)
    {
        lock (gate)
        {
            var key = (family, bold, italic);
            if (typefaces.TryGetValue(key, out var tf)) return tf;
            var style = new SKFontStyle(bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal, SKFontStyleWidth.Normal,
                italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);
            tf = Match(family, style);
            if (tf is null)
            {
                missing.Add(family);
                foreach (var f in hebrew ? HebrewFallbacks : LatinFallbacks)
                    if ((tf = Match(f, style)) is not null) break;
            }
            tf ??= SKTypeface.Default;
            typefaces[key] = tf;
            return tf;
        }
    }

    static SKTypeface? Match(string family, SKFontStyle style)
    {
        var tf = SKFontManager.Default.MatchFamily(family, style);
        return tf is not null && tf.FamilyName.Equals(family, StringComparison.OrdinalIgnoreCase) ? tf : null;
    }

    /// <summary>A typeface that has a glyph for the character: the preferred one if it does, else a system fallback.</summary>
    public SKTypeface ForCharacter(SKTypeface preferred, int codepoint)
    {
        if (codepoint < 0x21) return preferred;
        using (var probe = new SKFont(preferred)) if (probe.ContainsGlyph(codepoint)) return preferred;
        lock (gate)
        {
            if (fallback.TryGetValue((preferred, codepoint), out var tf)) return tf;
            tf = SKFontManager.Default.MatchCharacter(preferred.FamilyName, preferred.FontStyle, ["he", "en"], codepoint) ?? preferred;
            fallback[(preferred, codepoint)] = tf;
            return tf;
        }
    }

    public HbShaper Shaper(SKTypeface typeface)
    {
        lock (gate)
        {
            if (!shapers.TryGetValue(typeface, out var s)) shapers[typeface] = s = new HbShaper(typeface);
            return s;
        }
    }

    public void Dispose()
    {
        foreach (var s in shapers.Values) s.Dispose();
        shapers.Clear();
    }
}

/// <summary>A run of shaped glyphs in visual order, with positions relative to the run's origin, in points.</summary>
public sealed class ShapedText
{
    public required string Text { get; init; }
    public required ushort[] Glyphs { get; init; }
    public required SKPoint[] Positions { get; init; }
    /// <summary>Per glyph: UTF-8 byte offset of its cluster in Text (for PDF text extraction).</summary>
    public required uint[] Clusters { get; init; }
    /// <summary>Per glyph: UTF-16 index of its cluster in Text.</summary>
    public required int[] CharIndex { get; init; }
    /// <summary>Per glyph: how far the pen moved (HarfBuzz x-advance), in points.</summary>
    public required float[] PenAdvances { get; init; }
    public required float Advance { get; init; }
}

/// <summary>HarfBuzz shaping for one typeface (OpenType GSUB/GPOS: niqqud, ligatures, kerning).</summary>
public sealed class HbShaper : IDisposable
{
    const int UnitsScale = 1024;
    readonly Blob blob; readonly Face face; readonly HbFont font;
    readonly object gate = new();

    public HbShaper(SKTypeface typeface)
    {
        using var stream = typeface.OpenStream(out int ttcIndex);
        var bytes = new byte[stream.Length];
        stream.Read(bytes, bytes.Length);
        var handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        blob = new Blob(handle.AddrOfPinnedObject(), bytes.Length, MemoryMode.ReadOnly, () => handle.Free());
        face = new Face(blob, ttcIndex);
        font = new HbFont(face);
        font.SetScale(UnitsScale, UnitsScale);
        font.SetFunctionsOpenType();
    }

    // Shaped results are reused: layout shapes the same paragraph pieces again on every edit. ShapedText is immutable.
    readonly Dictionary<(string, float, bool, string?), ShapedText> cache = new();
    const int CacheLimit = 50_000;

    public ShapedText Shape(string text, float size, bool rtl, string? language = null)
    {
        lock (gate)
        {
            var key = (text, size, rtl, language);
            if (cache.TryGetValue(key, out var hit)) return hit;
            if (cache.Count >= CacheLimit) cache.Clear();
            return cache[key] = ShapeUncached(text, size, rtl, language);
        }
    }

    ShapedText ShapeUncached(string text, float size, bool rtl, string? language)
    {
        float scale = size / UnitsScale;
        {
            using var buffer = new HbBuffer();
            buffer.AddUtf16(text);
            buffer.Direction = rtl ? Direction.RightToLeft : Direction.LeftToRight;
            if (language is not null) buffer.Language = new Language(language);
            buffer.GuessSegmentProperties();
            font.Shape(buffer);
            var infos = buffer.GetGlyphInfoSpan();
            var pos = buffer.GetGlyphPositionSpan();
            var utf8 = Utf8Offsets(text);
            var glyphs = new ushort[infos.Length];
            var points = new SKPoint[infos.Length];
            var clusters = new uint[infos.Length];
            var chars = new int[infos.Length];
            var advances = new float[infos.Length];
            float pen = 0;
            for (int i = 0; i < infos.Length; i++)
            {
                glyphs[i] = (ushort)infos[i].Codepoint;
                chars[i] = (int)infos[i].Cluster;
                clusters[i] = utf8[chars[i]];
                points[i] = new SKPoint(pen + pos[i].XOffset * scale, -pos[i].YOffset * scale);
                advances[i] = pos[i].XAdvance * scale;
                pen += advances[i];
            }
            return new ShapedText { Text = text, Glyphs = glyphs, Positions = points, Clusters = clusters, CharIndex = chars, PenAdvances = advances, Advance = pen };
        }
    }

    static uint[] Utf8Offsets(string text)
    {
        var o = new uint[text.Length + 1];
        uint b = 0;
        for (int i = 0; i < text.Length; i++)
        {
            o[i] = b;
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length) { o[i + 1] = b; b += 4; i++; }
            else b += (uint)Encoding.UTF8.GetByteCount(text.AsSpan(i, 1));
        }
        o[text.Length] = b;
        return o;
    }

    public void Dispose() { font.Dispose(); face.Dispose(); blob.Dispose(); }
}
