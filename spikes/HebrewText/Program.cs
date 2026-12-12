// Spike C: Hebrew / bidirectional text with SkiaSharp + HarfBuzz + ICU bidi (UAX #9).
// Renders a test set of paragraphs to PNG and PDF. Each paragraph has an explicit base direction.
// Pipeline per paragraph: ICU bidi -> visual runs -> HarfBuzz shaping per run (direction + script) ->
// glyphs placed in visual order -> Skia text blob with UTF-8 text and clusters (so PDF text extraction works).
using System.Text;
using HarfBuzzSharp;
using SkiaSharp;
using HbBuffer = HarfBuzzSharp.Buffer;
using HbFont = HarfBuzzSharp.Font;

var outDir = args.Length > 0 ? args[0] : ".";
Directory.CreateDirectory(outDir);

var samples = new (string label, string text, bool rtl)[]
{
    ("Hebrew", "שלום עולם! זוהי פסקה בעברית לבדיקת עימוד.", true),
    ("Niqqud", "בְּרֵאשִׁית בָּרָא אֱלֹהִים אֵת הַשָּׁמַיִם וְאֵת הָאָרֶץ׃", true),
    ("Mixed RTL", "המחיר של Microsoft Publisher 2021 היה 1,250 ₪ (כולל מע\"מ).", true),
    ("Brackets", "הטקסט (בסוגריים) ו־[מרובעות] נשאר תקין: 3.5% - 10.", true),
    ("Mixed LTR", "The word שלום means \"peace\"; version 16.0 (2021).", false),
    ("Numbers", "טלפון: 03-1234567, תאריך 12/12/2026, שעה 14:30.", true),
};

var fonts = new[] { "David CLM", "Frank Ruehl CLM", "Noto Sans Hebrew" };
const float FontSize = 22f, Margin = 30f, LineGap = 14f, PageWidth = 900f;

foreach (var family in fonts)
{
    using var typeface = SKTypeface.FromFamilyName(family);
    if (typeface.FamilyName != family) Console.WriteLine($"warning: '{family}' resolved to '{typeface.FamilyName}'");
    using var shaper = new RunShaper(typeface, FontSize);
    float height = Margin * 2 + samples.Length * (FontSize * 2 + LineGap) + FontSize;
    var safe = family.Replace(' ', '_');

    using (var bitmap = new SKBitmap((int)PageWidth, (int)height))
    using (var canvas = new SKCanvas(bitmap))
    {
        canvas.Clear(SKColors.White);
        Draw(canvas, shaper, family);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(outDir, $"hebrew_{safe}.png"), data.ToArray());
    }
    using (var stream = File.Create(Path.Combine(outDir, $"hebrew_{safe}.pdf")))
    using (var doc = SKDocument.CreatePdf(stream))
    {
        var canvas = doc.BeginPage(PageWidth, height);
        Draw(canvas, shaper, family);
        doc.EndPage();
        doc.Close();
    }
    Console.WriteLine($"rendered {family} (bidi: {IcuBidi.Library})");
}

void Draw(SKCanvas canvas, RunShaper shaper, string family)
{
    using var labelFont = new SKFont(SKTypeface.FromFamilyName("Liberation Sans"), 11);
    using var ink = new SKPaint { Color = SKColors.Black, IsAntialias = true };
    using var guide = new SKPaint { Color = new SKColor(0, 120, 215, 80), StrokeWidth = 1 };
    canvas.DrawText(family, Margin, Margin - 10, labelFont, ink);
    float y = Margin + FontSize;
    foreach (var (label, text, rtl) in samples)
    {
        canvas.DrawText($"{label} ({(rtl ? "RTL" : "LTR")} paragraph)", Margin, y - FontSize + 2, labelFont, ink);
        y += FontSize;
        var line = shaper.ShapeParagraph(text, rtl);
        // RTL paragraphs are aligned to the right margin, LTR ones to the left.
        float x = rtl ? PageWidth - Margin - line.Width : Margin;
        canvas.DrawLine(Margin, y + 4, PageWidth - Margin, y + 4, guide);
        foreach (var run in line.Runs)
        {
            using var blob = run.BuildBlob(shaper.SkFont);
            canvas.DrawText(blob, x + run.X, y, ink);
        }
        y += FontSize + LineGap;
    }
}

sealed record ShapedLine(List<ShapedRun> Runs, float Width);

sealed class ShapedRun
{
    public required string Text;          // the run's characters in logical order
    public required uint[] Glyphs;
    public required SKPoint[] Positions;   // relative to the run start, visual order
    public required uint[] Clusters;       // UTF-8 byte offsets into Text, per glyph
    public float X;                        // run origin within the line
    public float Advance;

    public SKTextBlob BuildBlob(SKFont font)
    {
        var utf8 = Encoding.UTF8.GetBytes(Text);
        using var builder = new SKTextBlobBuilder();
        var buffer = builder.AllocatePositionedTextRun(font, Glyphs.Length, utf8.Length, null);
        buffer.SetGlyphs(Glyphs.Select(g => (ushort)g).ToArray());
        buffer.SetPositions(Positions);
        buffer.SetText(utf8);
        buffer.SetClusters(Clusters);
        return builder.Build()!;
    }
}

sealed class RunShaper : IDisposable
{
    readonly Blob blob; readonly Face face; readonly HbFont font;
    public SKFont SkFont { get; }
    readonly float scale;

    public RunShaper(SKTypeface typeface, float size)
    {
        using var stream = typeface.OpenStream(out int ttcIndex);
        var bytes = new byte[stream.Length];
        stream.Read(bytes, bytes.Length);
        unsafe
        {
            var handle = System.Runtime.InteropServices.GCHandle.Alloc(bytes, System.Runtime.InteropServices.GCHandleType.Pinned);
            blob = new Blob(handle.AddrOfPinnedObject(), bytes.Length, MemoryMode.ReadOnly, () => handle.Free());
        }
        face = new Face(blob, ttcIndex);
        font = new HbFont(face);
        const int unitsScale = 512;
        font.SetScale(unitsScale, unitsScale);
        font.SetFunctionsOpenType();
        scale = size / unitsScale;
        SkFont = new SKFont(typeface, size) { Subpixel = true };
    }

    public ShapedLine ShapeParagraph(string text, bool rtl)
    {
        // UAX #9: paragraph level 1 = RTL, 0 = LTR.
        var runs = new List<ShapedRun>();
        float x = 0;
        foreach (var vr in IcuBidi.VisualRuns(text, rtl))
        {
            var run = ShapeRun(text.Substring(vr.Start, vr.Length), vr.Rtl);
            run.X = x;
            x += run.Advance;
            runs.Add(run);
        }
        return new ShapedLine(runs, x);
    }

    ShapedRun ShapeRun(string text, bool rtl)
    {
        using var buffer = new HbBuffer();
        buffer.AddUtf16(text);
        buffer.Direction = rtl ? Direction.RightToLeft : Direction.LeftToRight;
        buffer.GuessSegmentProperties(); // script + language; keeps the direction set above
        font.Shape(buffer);
        var infos = buffer.GetGlyphInfoSpan();
        var pos = buffer.GetGlyphPositionSpan();
        var glyphs = new uint[infos.Length];
        var points = new SKPoint[infos.Length];
        var clusters = new uint[infos.Length];
        // HarfBuzz clusters are UTF-16 indices (AddUtf16); Skia wants UTF-8 byte offsets.
        var utf8Offset = new uint[text.Length + 1];
        for (int i = 0, b = 0; i < text.Length; i++)
        {
            utf8Offset[i] = (uint)b;
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length) { b += 4; utf8Offset[++i] = (uint)b; }
            else b += Encoding.UTF8.GetByteCount(text[i].ToString());
        }
        float pen = 0;
        for (int i = 0; i < infos.Length; i++)
        {
            glyphs[i] = infos[i].Codepoint;
            clusters[i] = utf8Offset[infos[i].Cluster];
            points[i] = new SKPoint(pen + pos[i].XOffset * scale, -pos[i].YOffset * scale);
            pen += pos[i].XAdvance * scale;
        }
        return new ShapedRun { Text = text, Glyphs = glyphs, Positions = points, Clusters = clusters, Advance = pen };
    }

    public void Dispose() { font.Dispose(); face.Dispose(); blob.Dispose(); SkFont.Dispose(); }
}
