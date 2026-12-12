using System.Globalization;
using System.Text;
using System.Text.Json;
using Microtay.Document;
using Microtay.Text;

namespace Microtay.IO.Pub;

/// <summary>What an import kept, what it changed and what it could not keep yet. Shown to the user after opening a .pub (ADR-0004).</summary>
public sealed class PubImportReport
{
    public PubBridgeStatus BridgeStatus { get; internal set; }
    public int Pages { get; internal set; }
    public int MasterPages { get; internal set; }
    public int TextFrames { get; internal set; }
    public int Pictures { get; internal set; }
    public int Shapes { get; internal set; }
    public int Tables { get; internal set; }
    public int Groups { get; internal set; }
    /// <summary>Stories shown in more than one text box (linked text boxes).</summary>
    public int LinkedStories { get; internal set; }
    public int Characters { get; internal set; }
    public int ParagraphsWithInferredDirection { get; internal set; }
    /// <summary>Content that came in, but not exactly as in Publisher: Hebrew description → count.</summary>
    public Dictionary<string, int> Approximated { get; } = new();
    /// <summary>libmspub event name → count, for content this importer version doesn't map at all.</summary>
    public Dictionary<string, int> NotImported { get; } = new();
    public List<string> Warnings { get; } = new();

    internal void Approximate(string what) => Approximated[what] = Approximated.GetValueOrDefault(what) + 1;

    /// <summary>A Hebrew name for an unmapped libmspub event.</summary>
    public static string Describe(string op) => op switch
    {
        "drawGraphicObject" => "תמונות",
        "drawPolygon" or "drawPath" or "drawRectangle" or "drawEllipse" or "drawPolyline" => $"צורות ({op})",
        "startTableObject" or "openTableRow" or "openTableCell" => $"טבלאות ({op})",
        "setStyle" => "סגנונות מילוי וקו",
        "startLayer" or "startMasterPage" => $"עמודי מאסטר ושכבות ({op})",
        "insertField" => "שדות (כגון מספר עמוד)",
        "openOrderedListLevel" or "openUnorderedListLevel" or "openListElement" => $"רשימות ({op})",
        "defineEmbeddedFont" => "גופנים מוטבעים",
        _ => op,
    };

    /// <summary>The report as text lines (Hebrew): a summary, then warnings, approximations and what was not imported.</summary>
    public IEnumerable<string> SummaryLines()
    {
        yield return $"עמודים: {Pages}   עמודי מאסטר: {MasterPages}   תיבות טקסט: {TextFrames}   תמונות: {Pictures}   צורות: {Shapes}   טבלאות: {Tables}   קבוצות: {Groups}";
        if (LinkedStories > 0) yield return $"כתבות בתיבות טקסט מקושרות: {LinkedStories}";
        yield return $"תווים: {Characters:N0}";
    }
}

/// <summary>
/// .pub importer. libmspub (with Microtay's patches, native/patches) reads the file and reports it as drawing
/// events; patch 0002 marks each Publisher object, group, master page and background, and gives each text box
/// its story id. This class rebuilds the Microtay model from those events: pages and master pages, text boxes
/// with formatted text (linked boxes share one story), pictures, shapes with their exact outline, tables and
/// groups. What it cannot map is counted in the report. The original file is always kept unchanged in
/// Publication.Foreign (ADR-0004).
/// </summary>
public static class PubImporter
{
    /// <summary>
    /// When set, libmspub runs in a separate process (<see cref="PubWorker"/>): the application sets it at start-up.
    /// When null, it runs in this process (tests, tools).
    /// </summary>
    public static PubWorkerCommand? Worker { get; set; }

    public static (Publication Doc, PubImportReport Report) Import(byte[] pubFile) => Import(pubFile, Worker);

    /// <summary>Imports with an explicit worker (null = in this process).</summary>
    public static (Publication Doc, PubImportReport Report) Import(byte[] pubFile, PubWorkerCommand? worker)
    {
        var report = new PubImportReport();
        PubBridgeStatus status;
        var json = worker is { } w ? w.ToJson(pubFile, out status) : PubBridge.ToJson(pubFile, out status);
        report.BridgeStatus = status;
        if (json is null)
            throw new InvalidDataException(status == PubBridgeStatus.Unsupported
                ? "הקובץ אינו פרסום Publisher נתמך." : $"קריאת הקובץ נכשלה ({status}).");
        if (status == PubBridgeStatus.ParseFailed) report.Warnings.Add("הקובץ נקרא באופן חלקי בלבד.");
        return FromEvents(json, pubFile, report);
    }

    /// <summary>
    /// Builds a publication from pubbridge's JSON event stream (what libmspub reported for a file). Used by
    /// <see cref="Import"/>, and by tests that describe a publication as events.
    /// </summary>
    public static (Publication Doc, PubImportReport Report) FromEvents(string json, byte[] original, PubImportReport? report = null)
    {
        report ??= new PubImportReport();
        using var events = JsonDocument.Parse(json);
        var doc = new Builder(report, original).Build(EventTree.Parse(events.RootElement));
        return (doc, report);
    }

    // ------------------------------------------------------------------ event tree

    /// <summary>libmspub's events nested by their start/end pairs, so an object's events can be read together.</summary>
    internal sealed class Node
    {
        public required string Op { get; init; }
        public JsonElement P { get; init; }
        public string? Text { get; init; }
        public List<Node> Kids { get; } = new();
        public bool Flag(string key) => Str(P, key) == "true";
        public string? this[string key] => Str(P, key);
        public IEnumerable<Node> Descendants() => Kids.SelectMany(k => k.Descendants().Prepend(k));
    }

    internal static class EventTree
    {
        static readonly Dictionary<string, string> Ends = new()
        {
            ["endDocument"] = "startDocument", ["endPage"] = "startPage", ["endMasterPage"] = "startMasterPage",
            ["endLayer"] = "startLayer", ["endEmbeddedGraphics"] = "startEmbeddedGraphics", ["closeGroup"] = "openGroup",
            ["endTextObject"] = "startTextObject", ["endTableObject"] = "startTableObject", ["closeTableRow"] = "openTableRow",
            ["closeTableCell"] = "openTableCell", ["closeParagraph"] = "openParagraph", ["closeSpan"] = "openSpan",
            ["closeLink"] = "openLink", ["closeListElement"] = "openListElement",
            ["closeOrderedListLevel"] = "openOrderedListLevel", ["closeUnorderedListLevel"] = "openUnorderedListLevel",
        };
        static readonly HashSet<string> Starts = [.. Ends.Values];

        public static Node Parse(JsonElement events)
        {
            var root = new Node { Op = "root" };
            var stack = new Stack<Node>();
            stack.Push(root);
            foreach (var e in events.EnumerateArray())
            {
                var op = e.GetProperty("op").GetString()!;
                if (Ends.TryGetValue(op, out var start))
                {
                    // Close up to the matching start; an unmatched end (malformed stream) is ignored.
                    if (stack.Any(n => n.Op == start))
                        while (stack.Count > 1 && stack.Pop().Op != start) { }
                    continue;
                }
                var node = new Node
                {
                    Op = op,
                    P = e.TryGetProperty("p", out var p) ? p.Clone() : default,
                    Text = e.TryGetProperty("text", out var t) ? t.GetString() : null,
                };
                stack.Peek().Kids.Add(node);
                if (Starts.Contains(op)) stack.Push(node);
            }
            return root;
        }
    }

    // ------------------------------------------------------------------ builder

    sealed class Builder(PubImportReport report, byte[] original)
    {
        readonly Publication doc = new() { DefaultDirection = TextDirection.Auto, Binding = Binding.LeftToRight };
        readonly Dictionary<int, MasterPage> masters = new();
        readonly HashSet<int> mastersWithShapes = new();
        readonly Dictionary<int, Story> storiesByTextId = new();
        readonly Dictionary<ObjectId, int> pageOrder = new();
        readonly HashSet<Page> pagesWithoutMaster = new();
        int surfaceIndex;
        bool rotationSeen;

        public Publication Build(Node root)
        {
            doc.Pages.Clear();
            doc.Foreign.Add(new ForeignData("pub", "original", original));
            foreach (var n in root.Descendants().Where(n => n.Op == "setDocumentMetaData")) ReadMetadata(n.P, doc);
            Walk(root);

            if (doc.Pages.Count == 0) { doc.AddPage(); report.Warnings.Add("לא נמצאו עמודים בקובץ; נוצר עמוד ריק."); }
            if (doc.MasterPages.Count > 0)
                foreach (var p in pagesWithoutMaster) p.IgnoreMaster = true;
            OrderChains();
            if (report.ParagraphsWithInferredDirection > 0)
                report.Warnings.Add($"כיוון הטקסט (ימין-לשמאל / שמאל-לימין) של {report.ParagraphsWithInferredDirection} פסקאות נקבע לפי התוכן, כי הוא עדיין אינו נקרא מהקובץ.");
            if (report.Pictures + report.Shapes > 0 && report.TextFrames > 0)
                report.Warnings.Add("גלישת טקסט סביב תמונות וצורות עדיין אינה נקראת מהקובץ (לא ידוע היכן היא שמורה), ולכן טקסט עשוי לעבור מתחת לתמונה. ניתן לקבוע גלישה בכרטיסייה סידור ← גלישת טקסט.");
            if (rotationSeen)
                report.Warnings.Add("בקובץ יש אובייקטים מסובבים. כיוון הסיבוב נלקח מ-libmspub ועדיין לא הושווה לפרסום שנפתח ב-Publisher.");
            return doc;
        }

        /// <summary>Builds every page; anything outside a page is counted as not imported.</summary>
        void Walk(Node n)
        {
            foreach (var k in n.Kids)
            {
                if (k.Op == "startPage") BuildPage(k);
                else if (k.Op == "startDocument") Walk(k);
                else Count(k.Op);
            }
        }

        void BuildPage(Node pageNode)
        {
            var page = doc.AddPage();
            pageOrder[page.Id] = surfaceIndex++;
            report.Pages++;
            if (doc.Pages.Count == 1 && Length(pageNode.P, "svg:width") is { } w && Length(pageNode.P, "svg:height") is { } h)
                doc.PageSetup = new PageSetup(w, h);
            if (Int(pageNode["microtay:master-seqnum"]) is not { } masterSeq) pagesWithoutMaster.Add(page);

            foreach (var k in pageNode.Kids)
            {
                if (k.Op == "startLayer" && k.Flag("microtay:background"))
                {
                    PageBase target = Int(k["microtay:master-seqnum"]) is { } ms ? Master(ms) : page;
                    // A master's background is drawn again on every page that uses it; read it once.
                    if (target.Background.Kind == FillKind.None && BackgroundFill(k) is { } fill) target.Background = fill;
                }
                else if (k.Op == "startLayer" && !k.Flag("microtay:object") && !k.Flag("microtay:group") && Int(k["microtay:master-seqnum"]) is { } ms)
                {
                    bool first = mastersWithShapes.Add(ms);
                    var master = Master(ms);
                    page.MasterId = master.Id;
                    // libmspub draws a master's objects again on every page that uses it; keep them once, on the master.
                    if (first) foreach (var shape in BuildAll(k.Kids, master)) master.Shapes.Add(shape);
                }
                else foreach (var shape in Build(k, page)) page.Shapes.Add(shape);
            }
        }

        MasterPage Master(int seq)
        {
            if (masters.TryGetValue(seq, out var m)) return m;
            m = new MasterPage(doc.Ids.Next()) { Name = ((char)('A' + Math.Min(masters.Count, 25))).ToString() };
            masters[seq] = m;
            pageOrder[m.Id] = -1000 + masters.Count; // master text comes before page text when ordering chains
            doc.MasterPages.Add(m);
            report.MasterPages++;
            return m;
        }

        IEnumerable<Shape> BuildAll(IEnumerable<Node> nodes, PageBase surface) => nodes.SelectMany(n => Build(n, surface)).ToList();

        /// <summary>The shapes one event (and its children) becomes on a surface.</summary>
        IEnumerable<Shape> Build(Node n, PageBase surface)
        {
            switch (n.Op)
            {
                case "startLayer" when n.Flag("microtay:object"):
                    return BuildObject(n, surface) is { } s ? [s] : [];
                case "startLayer" when n.Flag("microtay:group"):
                {
                    var kids = BuildAll(n.Kids, surface).ToList();
                    if (kids.Count == 0) return [];
                    if (kids.Count == 1) return kids;
                    report.Groups++;
                    return [new GroupShape(doc.Ids.Next(), Union(kids.Select(k => k.Bounds))) { Children = kids }];
                }
                case "startLayer":
                    return BuildAll(n.Kids, surface);
                // Unmarked drawing (a libmspub build without patch 0002, or content outside any object).
                case "startTextObject":
                    return [TextBox(n, null, Rect(n.P), surface)];
                case "drawPolygon" or "drawPolyline" or "drawPath" or "drawRectangle" or "drawEllipse" or "drawGraphicObject" or "setStyle":
                    Count(n.Op);
                    return [];
                default:
                    Count(n.Op);
                    return [];
            }
        }

        /// <summary>One Publisher object: a text box, picture, table or shape, rebuilt from its marked layer.</summary>
        Shape? BuildObject(Node obj, PageBase surface)
        {
            int type = Int(obj["microtay:shape-type"]) ?? 1;
            double rotation = Double(obj["microtay:rotation"]) ?? 0;
            var frame = new EmuRect(Length(obj.P, "microtay:x") ?? Emu.Zero, Length(obj.P, "microtay:y") ?? Emu.Zero,
                Length(obj.P, "microtay:width") ?? Emu.Zero, Length(obj.P, "microtay:height") ?? Emu.Zero);
            bool rotated = Math.Abs(NormalizeDegrees(rotation)) > 0.01;

            // The drawing inside: style changes, outlines, an optional text or table object, extra pictures.
            JsonElement style = default;
            Fill? fill = null; LineStyle? line = null; ShapeEffects? effects = null;
            var outline = new List<(Node Draw, JsonElement Style)>();
            Node? text = null, table = null;
            var extraPictures = new List<Node>();
            foreach (var d in Flatten(obj))
            {
                switch (d.Op)
                {
                    case "setStyle":
                        style = d.P;
                        break;
                    case "drawPolygon" or "drawPolyline" or "drawPath" or "drawRectangle" or "drawEllipse":
                        outline.Add((d, style));
                        if (Str(style, "draw:fill") is { } f && f != "none" && fill is null) fill = FillFrom(style);
                        if (Str(style, "draw:stroke") is "solid" or "dash" && line is null) line = LineFrom(style);
                        if (Str(style, "draw:shadow") == "visible" && effects is null) effects = ShadowFrom(style);
                        if (Str(style, "draw:color-mode") is not null || Str(style, "draw:luminance") is not null)
                            report.Approximate("צביעה מחדש או בהירות של תמונה (התמונה מוצגת בצבעיה המקוריים)");
                        break;
                    case "startTextObject": text ??= d; break;
                    case "startTableObject": table ??= d; break;
                    case "drawGraphicObject": extraPictures.Add(d); break;
                    default: Count(d.Op); break;
                }
            }
            if (line is not null && Arrow(obj, "begin") is { } a0) line = line with { StartArrow = a0 };
            if (line is not null && Arrow(obj, "end") is { } a1) line = line with { EndArrow = a1 };
            if (obj.Flag("microtay:picture-brightness")) report.Approximate("בהירות או ניגודיות של תמונה (מוצגת כמקור)");
            if (obj.Flag("microtay:clip-path")) report.Approximate("תמונה החתוכה לצורה (מוצגת כמלבן)");

            Shape? main;
            if (table is not null)
            {
                main = Table(table, frame);
            }
            else if (text is not null && (type is 1 or 202 || outline.Count == 0))
            {
                main = TextBox(text, Int(obj["microtay:text-id"]), frame, surface);
                main.Fill = fill ?? Fill.None;
                main.Line = line ?? LineStyle.None;
                if (rotated) { main.Rotation = NormalizeDegrees(-(Double(text["librevenge:rotate"]) ?? rotation)); rotationSeen = true; }
            }
            else if (fill is { Kind: FillKind.Picture } && obj["microtay:image-index"] is not null)
            {
                main = new PictureFrame(doc.Ids.Next(), frame, fill.AssetId) { Line = line ?? LineStyle.None, Crop = CropOf(obj) };
                if (rotated) { main.Rotation = NormalizeDegrees(-rotation); rotationSeen = true; }
                if (Bool(obj["microtay:flip-horizontal"])) main.FlipHorizontal = true;
                if (Bool(obj["microtay:flip-vertical"])) main.FlipVertical = true;
                if (type is not (1 or 75)) report.Approximate("תמונה בתוך צורה שאינה מלבן (מוצגת כמלבן)");
                report.Pictures++;
            }
            else if (outline.Count > 0)
            {
                main = Outline(outline, type, rotated, frame);
                if (main is null) return null;
                main.Fill = main is AutoShape { IsOpenPath: true } ? Fill.None : fill ?? Fill.None;
                main.Line = line ?? LineStyle.None;
                if (text is not null && main is AutoShape a)
                {
                    a.StoryId = StoryFor(text, Int(obj["microtay:text-id"]), a.Id, out _);
                    report.Approximate("טקסט בתוך צורה (השוליים והיישור האנכי לפי ברירת המחדל של Microtay)");
                }
                report.Shapes++;
            }
            else if (text is not null)
            {
                main = TextBox(text, Int(obj["microtay:text-id"]), frame, surface);
            }
            else
            {
                if (extraPictures.Count == 0) return null; // nothing visible (no fill, no line, no text)
                main = null;
            }
            if (main is not null && effects is not null) main.Effects = effects;

            if (extraPictures.Count == 0) return main;
            // Border art: libmspub draws its pieces as separate pictures around the object.
            var parts = new List<Shape>();
            if (main is not null) parts.Add(main);
            foreach (var g in extraPictures) if (Picture(g) is { } p) parts.Add(p);
            report.Approximate("מסגרת אמנותית (Border Art) – יובאה כתמונות נפרדות");
            if (parts.Count == 1) return parts[0];
            report.Groups++;
            return new GroupShape(doc.Ids.Next(), Union(parts.Select(p => p.Bounds))) { Children = parts };
        }

        /// <summary>
        /// Picture crop from [MS-ODRAW] cropFromTop/Bottom/Left/Right (patch 0003), as fractions of the picture.
        /// libmspub draws the whole picture into the frame, so the crop is applied here.
        /// </summary>
        static (double, double, double, double) CropOf(Node obj)
        {
            double C(string side) => Math.Clamp(Double(obj["microtay:crop-" + side]) ?? 0, -1, 0.99);
            double l = Math.Max(0, C("left")), t = Math.Max(0, C("top")), r = Math.Max(0, C("right")), b = Math.Max(0, C("bottom"));
            if (l + r >= 0.99) l = r = 0;
            if (t + b >= 0.99) t = b = 0;
            return (l, t, r, b);
        }

        /// <summary>libmspub's arrow (patch 0003): style TRIANGLE=1, STEALTH=2, ROTATED_SQUARE=3, CIRCLE=4, LINE=5; size SMALL/MEDIUM/LARGE.</summary>
        static ArrowHead? Arrow(Node obj, string end)
        {
            if (Int(obj["microtay:arrow-" + end]) is not { } style || style == 0) return null;
            double Size(string key) => (Int(obj[$"microtay:arrow-{end}-{key}"]) ?? 1) switch { 0 => 2, 2 => 5, _ => 3 };
            var kind = style switch { 2 => ArrowKind.Stealth, 3 => ArrowKind.Diamond, 4 => ArrowKind.Oval, 5 => ArrowKind.Open, _ => ArrowKind.Triangle };
            return new ArrowHead(kind, Size("width"), Size("length"));
        }

        static IEnumerable<Node> Flatten(Node n) =>
            n.Kids.SelectMany(k => k.Op == "startLayer" && !k.Flag("microtay:object") ? Flatten(k)
                : k.Op is "startTextObject" or "startTableObject" ? [k] : Flatten(k).Prepend(k));

        /// <summary>A shape from its drawn outline: a preset for unrotated rectangles and ellipses, else its exact outline.</summary>
        Shape? Outline(List<(Node Draw, JsonElement Style)> outline, int type, bool rotated, EmuRect frame)
        {
            if (!rotated && type == 1) return new AutoShape(doc.Ids.Next(), frame, "rect");
            if (!rotated && type == 3) return new AutoShape(doc.Ids.Next(), frame, "ellipse");
            // The stroke outline is the visible edge; without a stroke, the fill outline.
            var draws = outline.Where(o => Str(o.Style, "draw:stroke") is "solid" or "dash").Select(o => o.Draw).ToList();
            if (draws.Count == 0) draws = outline.Select(o => o.Draw).ToList();
            var abs = new List<(char Kind, List<(double X, double Y)> Pts)>();
            foreach (var d in draws) AbsolutePath(d, abs);
            var pts = abs.SelectMany(c => c.Pts).ToList();
            if (pts.Count == 0) return null;
            // libmspub draws a straight line (Publisher shape type 20) as a closed two-point polygon: keep it open.
            if (type == 20 || pts.Distinct().Count() <= 2) abs.RemoveAll(c => c.Kind == 'Z');
            double minX = pts.Min(p => p.X), minY = pts.Min(p => p.Y), maxX = pts.Max(p => p.X), maxY = pts.Max(p => p.Y);
            double w = maxX - minX, h = maxY - minY;
            var cmds = abs.Select(c => new PathCommand(c.Kind, c.Pts.SelectMany(p => new[]
            {
                w > 1e-9 ? (p.X - minX) / w : 0.5, h > 1e-9 ? (p.Y - minY) / h : 0.5,
            }).ToArray())).ToList();
            var bounds = new EmuRect(Emu.FromInches(minX), Emu.FromInches(minY), Emu.FromInches(w), Emu.FromInches(h));
            return new AutoShape(doc.Ids.Next(), bounds, AutoShape.CustomPreset) { CustomPath = cmds };
        }

        /// <summary>Appends the outline of one drawing event, in inches on the page.</summary>
        void AbsolutePath(Node d, List<(char, List<(double, double)>)> path)
        {
            switch (d.Op)
            {
                case "drawPolygon" or "drawPolyline":
                {
                    var pts = Points(d.P, "svg:points").ToList();
                    if (pts.Count == 0) return;
                    path.Add(('M', [pts[0]]));
                    foreach (var p in pts.Skip(1)) path.Add(('L', [p]));
                    if (d.Op == "drawPolygon") path.Add(('Z', []));
                    break;
                }
                case "drawRectangle":
                {
                    double x = In(d["svg:x"]), y = In(d["svg:y"]), w = In(d["svg:width"]), h = In(d["svg:height"]);
                    path.Add(('M', [(x, y)])); path.Add(('L', [(x + w, y)])); path.Add(('L', [(x + w, y + h)])); path.Add(('L', [(x, y + h)])); path.Add(('Z', []));
                    break;
                }
                case "drawEllipse":
                {
                    double cx = In(d["svg:cx"]), cy = In(d["svg:cy"]), rx = In(d["svg:rx"]), ry = In(d["svg:ry"]);
                    const double k = 0.5522847498;
                    path.Add(('M', [(cx + rx, cy)]));
                    path.Add(('C', [(cx + rx, cy + k * ry), (cx + k * rx, cy + ry), (cx, cy + ry)]));
                    path.Add(('C', [(cx - k * rx, cy + ry), (cx - rx, cy + k * ry), (cx - rx, cy)]));
                    path.Add(('C', [(cx - rx, cy - k * ry), (cx - k * rx, cy - ry), (cx, cy - ry)]));
                    path.Add(('C', [(cx + k * rx, cy - ry), (cx + rx, cy - k * ry), (cx + rx, cy)]));
                    path.Add(('Z', []));
                    break;
                }
                case "drawPath":
                    if (d.P.ValueKind != JsonValueKind.Object || !d.P.TryGetProperty("svg:d", out var segs) || segs.ValueKind != JsonValueKind.Array) return;
                    (double, double) last = (0, 0);
                    foreach (var seg in segs.EnumerateArray())
                    {
                        (double, double) P(string sx, string sy) => (In(Str(seg, sx)), In(Str(seg, sy)));
                        switch (Str(seg, "librevenge:path-action"))
                        {
                            case "M": last = P("svg:x", "svg:y"); path.Add(('M', [last])); break;
                            case "L": last = P("svg:x", "svg:y"); path.Add(('L', [last])); break;
                            case "H": last = (In(Str(seg, "svg:x")), last.Item2); path.Add(('L', [last])); break;
                            case "V": last = (last.Item1, In(Str(seg, "svg:y"))); path.Add(('L', [last])); break;
                            case "C": last = P("svg:x", "svg:y"); path.Add(('C', [P("svg:x1", "svg:y1"), P("svg:x2", "svg:y2"), last])); break;
                            case "Q": last = P("svg:x", "svg:y"); path.Add(('Q', [P("svg:x1", "svg:y1"), last])); break;
                            case "Z": path.Add(('Z', [])); break;
                            case "A":
                                // Elliptical arcs: drawn as a straight line to the arc's end.
                                last = P("svg:x", "svg:y"); path.Add(('L', [last]));
                                report.Approximate("קשת בצורה (מוצגת כקו ישר)");
                                break;
                        }
                    }
                    break;
            }
        }

        static IEnumerable<(double X, double Y)> Points(JsonElement p, string key)
        {
            if (p.ValueKind != JsonValueKind.Object || !p.TryGetProperty(key, out var v) || v.ValueKind != JsonValueKind.Array) yield break;
            foreach (var pt in v.EnumerateArray()) yield return (In(Str(pt, "svg:x")), In(Str(pt, "svg:y")));
        }

        PictureFrame? Picture(Node g)
        {
            if (g.P.ValueKind != JsonValueKind.Object || Str(g.P, "office:binary-data") is not { } data) return null;
            var id = AddAsset(data);
            if (id is null) return null;
            report.Pictures++;
            return new PictureFrame(doc.Ids.Next(), Rect(g.P), id);
        }

        // -------------------------------------------------------------- text

        TextFrame TextBox(Node t, int? textId, EmuRect bounds, PageBase surface)
        {
            var frame = new TextFrame(doc.Ids.Next(), bounds, default)
            {
                MarginLeft = Length(t.P, "fo:padding-left") ?? Emu.Zero,
                MarginRight = Length(t.P, "fo:padding-right") ?? Emu.Zero,
                MarginTop = Length(t.P, "fo:padding-top") ?? Emu.Zero,
                MarginBottom = Length(t.P, "fo:padding-bottom") ?? Emu.Zero,
                Columns = int.TryParse(t["fo:column-count"], out var cols) && cols > 0 ? cols : 1,
                ColumnGap = Length(t.P, "fo:column-gap") ?? Emu.Zero,
                VerticalAlignment = t["draw:textarea-vertical-align"] switch
                {
                    "middle" => VerticalTextAlignment.Middle,
                    "bottom" => VerticalTextAlignment.Bottom,
                    _ => VerticalTextAlignment.Top,
                },
            };
            frame.StoryId = StoryFor(t, textId, frame.Id, out _);
            report.TextFrames++;
            return frame;
        }

        /// <summary>
        /// The story a text box shows. libmspub gives every box of a linked chain the whole story; boxes with the
        /// same text id are one chain, so the text is read once and the box joins the chain.
        /// </summary>
        ObjectId StoryFor(Node t, int? textId, ObjectId frameId, out bool joined)
        {
            joined = false;
            if (textId is { } tid && storiesByTextId.TryGetValue(tid, out var existing))
            {
                joined = true;
                existing.FrameChain.Add(frameId);
                return existing.Id;
            }
            var story = doc.NewStory();
            story.Paragraphs.AddRange(Paragraphs(t.Kids));
            story.FrameChain.Add(frameId);
            if (textId is { } id) storiesByTextId[id] = story;
            return story.Id;
        }

        List<Paragraph> Paragraphs(IEnumerable<Node> nodes)
        {
            var result = new List<Paragraph>();
            foreach (var n in nodes)
            {
                switch (n.Op)
                {
                    case "openParagraph":
                    {
                        var para = new Paragraph(ParagraphFrom(n.P));
                        if (n["style:drop-cap"] is not null) report.Approximate("אות פתיח (Drop Cap) – מוצגת כטקסט רגיל");
                        AddRuns(n.Kids, para, new CharacterFormat(), null);
                        if (para.Runs.Count == 0) para.Runs.Add(new TextRun("", new CharacterFormat()));
                        FixDirection(para, report);
                        result.Add(para);
                        break;
                    }
                    case "openOrderedListLevel" or "openUnorderedListLevel" or "openListElement":
                        Count(n.Op);
                        result.AddRange(Paragraphs(n.Kids));
                        break;
                    default: Count(n.Op); break;
                }
            }
            return result;
        }

        void AddRuns(IEnumerable<Node> nodes, Paragraph para, CharacterFormat format, string? link)
        {
            var text = new StringBuilder();
            void Flush()
            {
                if (text.Length == 0) return;
                para.Runs.Add(new TextRun(text.ToString(), link is null ? format : format with { Hyperlink = link }));
                report.Characters += text.Length;
                text.Clear();
            }
            foreach (var n in nodes)
            {
                switch (n.Op)
                {
                    case "openSpan":
                        Flush();
                        if (n["style:font-relief"] is not null) report.Approximate("טקסט מובלט או חרוט (מוצג כטקסט רגיל)");
                        AddRuns(n.Kids, para, SpanFrom(n.P), link);
                        break;
                    case "openLink": Flush(); AddRuns(n.Kids, para, format, n["xlink:href"] ?? link); break;
                    case "insertText": AppendText(text, n.Text); break;
                    case "insertSpace": text.Append(' '); break;
                    case "insertTab": text.Append('\t'); break;
                    case "insertLineBreak": text.Append('\u2028'); break;
                    default: Count(n.Op); break;
                }
            }
            Flush();
        }

        /// <summary>
        /// The order of the boxes of a linked story is not in libmspub's output, so it is inferred: page by page,
        /// then column by column in the story's reading direction (right to left for Hebrew), then top to bottom.
        /// </summary>
        void OrderChains()
        {
            foreach (var story in doc.Stories.Values.Where(s => s.FrameChain.Count > 1))
            {
                report.LinkedStories++;
                bool rtl = story.Paragraphs.Select(p => p.Format.Direction).FirstOrDefault(d => d != TextDirection.Auto) == TextDirection.RightToLeft;
                var placed = story.FrameChain.Select(id => (Id: id, Hit: doc.FindShape(id))).Where(x => x.Hit is not null).Select(x =>
                {
                    var owner = x.Hit!.Value.Owner;
                    int surface = doc.Pages.Concat<PageBase>(doc.MasterPages).Where(p => ReferenceEquals(p.Shapes, owner) || ContainsDeep(p.Shapes, x.Id))
                        .Select(p => pageOrder.GetValueOrDefault(p.Id)).DefaultIfEmpty(int.MaxValue).First();
                    var b = x.Hit.Value.Shape.Bounds;
                    return (x.Id, surface, X: b.X.Value + b.Width.Value / 2, b.Y.Value);
                }).ToList();
                var ordered = placed.OrderBy(p => p.surface).ThenBy(p => rtl ? -p.X : p.X).ThenBy(p => p.Value).Select(p => p.Id).ToList();
                story.FrameChain.Clear();
                story.FrameChain.AddRange(ordered);
            }
            if (report.LinkedStories > 0)
                report.Warnings.Add($"סדר תיבות הטקסט המקושרות ב-{report.LinkedStories} כתבות נקבע לפי מיקומן (עמוד, עמודה בכיוון הקריאה, מלמעלה למטה), כי הסדר השמור בקובץ עדיין אינו נקרא.");
        }

        static bool ContainsDeep(List<Shape> list, ObjectId id) =>
            list.Any(s => s.Id == id || s is GroupShape g && ContainsDeep(g.Children, id));

        // -------------------------------------------------------------- tables

        TableShape Table(Node t, EmuRect frame)
        {
            var table = new TableShape(doc.Ids.Next(), frame);
            if (t.P.ValueKind == JsonValueKind.Object && t.P.TryGetProperty("librevenge:table-columns", out var cols) && cols.ValueKind == JsonValueKind.Array)
                foreach (var c in cols.EnumerateArray()) table.ColumnWidths.Add(Length(c, "style:column-width") ?? Emu.Zero);
            var rows = t.Kids.Where(k => k.Op == "openTableRow").ToList();
            int ncols = Math.Max(table.ColumnWidths.Count, rows.Select(r => r.Kids.Count(c => c.Op is "openTableCell" or "insertCoveredTableCell")).DefaultIfEmpty(0).Max());
            while (table.ColumnWidths.Count < ncols) table.ColumnWidths.Add(new Emu(frame.Width.Value / Math.Max(1, ncols)));
            foreach (var r in rows)
            {
                table.RowHeights.Add(Length(r.P, "librevenge:row-height") ?? new Emu(frame.Height.Value / Math.Max(1, rows.Count)));
                var row = new List<TableCell>();
                foreach (var c in r.Kids.Where(c => c.Op is "openTableCell" or "insertCoveredTableCell"))
                {
                    var story = doc.NewStory();
                    var paras = c.Op == "openTableCell" ? Paragraphs(c.Kids) : [];
                    if (paras.Count == 0) paras.Add(new Paragraph(new ParagraphFormat()) { Runs = { new TextRun("", new CharacterFormat()) } });
                    story.Paragraphs.AddRange(paras);
                    row.Add(new TableCell(story.Id)
                    {
                        Covered = c.Op == "insertCoveredTableCell",
                        ColumnSpan = Int(c["table:number-columns-spanned"]) ?? 1,
                        RowSpan = Int(c["table:number-rows-spanned"]) ?? 1,
                    });
                }
                while (row.Count < ncols)
                {
                    var story = doc.NewStory();
                    story.Paragraphs.Add(new Paragraph(new ParagraphFormat()) { Runs = { new TextRun("", new CharacterFormat()) } });
                    row.Add(new TableCell(story.Id));
                }
                table.Cells.Add(row);
            }
            // Fit rows to the frame the file gives (libmspub's row heights can be minimums).
            long sum = table.RowHeights.Sum(h => h.Value);
            if (sum > 0 && Math.Abs(sum - frame.Height.Value) > 1000)
                for (int i = 0; i < table.RowHeights.Count; i++) table.RowHeights[i] = new Emu(table.RowHeights[i].Value * frame.Height.Value / sum);
            report.Tables++;
            report.Approximate("טבלאות: גבולות התאים, צבעי התאים וכיוון הטבלה עדיין אינם נקראים");
            return table;
        }

        // -------------------------------------------------------------- styles

        Fill? BackgroundFill(Node layer)
        {
            foreach (var d in layer.Descendants())
                if (d.Op == "setStyle" && Str(d.P, "draw:fill") is { } f && f != "none")
                    return FillFrom(d.P);
            return null;
        }

        Fill FillFrom(JsonElement style)
        {
            double opacity = Percent(Str(style, "draw:opacity")) ?? 1;
            switch (Str(style, "draw:fill"))
            {
                case "solid" when ParseColor(Str(style, "draw:fill-color")) is { } c:
                    return Fill.Solid(c, opacity);
                case "bitmap" when Str(style, "draw:fill-image") is { } data && AddAsset(data) is { } id:
                    if (Str(style, "librevenge:mime-type") is { } mime && !Drawable.Contains(mime))
                        report.Approximate($"תמונות בתבנית {mime} (נשמרו, אך מוצגות כמסגרת מסומנת)");
                    return Fill.Picture(id, tile: Str(style, "style:repeat") == "repeat");
                case "gradient":
                    report.Approximate("מילוי מדורג (מוצג בצבע אחיד)");
                    var g = ParseColor(Str(style, "draw:start-color")) ?? ParseColor(Str(style, "draw:fill-color"));
                    if (g is null && style.TryGetProperty("svg:linearGradient", out var stops) && stops.ValueKind == JsonValueKind.Array)
                        g = stops.EnumerateArray().Select(s => ParseColor(Str(s, "svg:stop-color"))).FirstOrDefault(c => c is not null);
                    return g is { } gc ? Fill.Solid(gc, opacity) : Fill.None;
                default:
                    report.Approximate($"מילוי מסוג {Str(style, "draw:fill")} (לא יובא)");
                    return Fill.None;
            }
        }

        static LineStyle LineFrom(JsonElement style) => new(
            ParseColor(Str(style, "svg:stroke-color")) ?? ColorRef.Black,
            Length(style, "svg:stroke-width") ?? Emu.FromPoints(0.75),
            Str(style, "draw:stroke") == "dash" ? "dash" : "solid");

        static ShapeEffects ShadowFrom(JsonElement style) => new()
        {
            ShadowColor = ParseColor(Str(style, "draw:shadow-color")) ?? (ColorRef)new RgbColor(128, 128, 128),
            ShadowOpacity = Percent(Str(style, "draw:shadow-opacity")) ?? 1,
            ShadowOffsetX = Length(style, "draw:shadow-offset-x") ?? Emu.Zero,
            ShadowOffsetY = Length(style, "draw:shadow-offset-y") ?? Emu.Zero,
        };

        /// <summary>Picture formats the renderer draws (WMF through Microtay.Rendering.Wmf).</summary>
        static readonly HashSet<string> Drawable = ["image/png", "image/jpeg", "image/gif", "image/bmp", "image/wmf", "image/x-wmf"];

        readonly Dictionary<string, string> assetsByData = new();

        /// <summary>Keeps a base64 image once (the same picture can fill many objects) and returns its asset id.</summary>
        string? AddAsset(string base64)
        {
            if (assetsByData.TryGetValue(base64, out var known)) return known;
            byte[] bytes;
            try { bytes = Convert.FromBase64String(base64); }
            catch (FormatException) { report.Approximate("תמונה שלא ניתן היה לפענח"); return null; }
            if (bytes.Length == 0) { report.Approximate("תמונה ריקה (ללא נתונים)"); return null; }
            var id = "pub-image-" + (assetsByData.Count + 1);
            doc.Assets[id] = bytes;
            assetsByData[base64] = id;
            return id;
        }

        void Count(string op) => PubImporter.Count(report, op);
    }

    // ------------------------------------------------------------------ helpers shared with tests

    /// <summary>
    /// libmspub passes Publisher's raw paragraph terminators through insertText: CR ends a paragraph (paragraphs
    /// already arrive as open/closeParagraph, so it is dropped) and a lone LF is a soft line break. Other C0
    /// control characters have no visible meaning and are dropped; tab is kept.
    /// </summary>
    public static void AppendText(StringBuilder sb, string? s)
    {
        if (s is null) return;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == (char)13) continue;
            if (c == (char)10)
            {
                if (i > 0 && s[i - 1] == (char)13) continue;
                sb.Append((char)0x2028);
                continue;
            }
            if (c < (char)32 && c != (char)9) continue;
            // U+FDD0–U+FDEF are Unicode noncharacters: never valid in interchanged text, and used internally for
            // page-number fields. One arriving from a file is shown as the replacement character, not as a field.
            if (c is >= '﷐' and <= '﷯') { sb.Append('�'); continue; }
            sb.Append(c);
        }
    }

    static readonly HashSet<string> Structural =
    [
        "startDocument", "setDocumentMetaData", "startLayer", "openParagraph", "openSpan", "openLink", "insertText",
        "insertSpace", "insertTab", "insertLineBreak", "openTableRow", "openTableCell", "insertCoveredTableCell",
    ];

    static void Count(PubImportReport r, string op)
    {
        if (op.StartsWith("close") || op.StartsWith("end") || Structural.Contains(op)) return; // only count what opens content
        r.NotImported[op] = r.NotImported.GetValueOrDefault(op) + 1;
    }

    /// <summary>
    /// Where Publisher stores paragraph direction in .pub is still unknown (docs/pub_file_format_research.md §10),
    /// so it is inferred from the first strong character. Absolute left/right alignment is converted to
    /// logical start/end for that direction.
    /// </summary>
    static void FixDirection(Paragraph para, PubImportReport report)
    {
        bool? rtl = IcuBidi.FirstStrongIsRtl(para.PlainText);
        if (rtl is null) return;
        report.ParagraphsWithInferredDirection++;
        var f = para.Format with { Direction = rtl.Value ? TextDirection.RightToLeft : TextDirection.LeftToRight };
        if (rtl.Value && f.Alignment is ParagraphAlignment.Start or ParagraphAlignment.End)
            f = f with
            {
                Alignment = f.Alignment == ParagraphAlignment.Start ? ParagraphAlignment.End : ParagraphAlignment.Start,
                StartIndent = f.EndIndent, EndIndent = f.StartIndent,
            };
        para.Format = f;
    }

    // In libmspub's output "left" and "right" are physical; we first read them as if LTR, then FixDirection swaps.
    static ParagraphFormat ParagraphFrom(JsonElement p) => new()
    {
        Alignment = Str(p, "fo:text-align") switch
        {
            "center" => ParagraphAlignment.Center,
            "right" or "end" => ParagraphAlignment.End,
            "justify" => ParagraphAlignment.Justify,
            _ => ParagraphAlignment.Start,
        },
        StartIndent = Length(p, "fo:margin-left") ?? Emu.Zero,
        EndIndent = Length(p, "fo:margin-right") ?? Emu.Zero,
        FirstLineIndent = Length(p, "fo:text-indent") ?? Emu.Zero,
        SpaceBefore = Length(p, "fo:margin-top") ?? Emu.Zero,
        SpaceAfter = Length(p, "fo:margin-bottom") ?? Emu.Zero,
        LineSpacingMultiple = Str(p, "fo:line-height") is { } lh && lh.EndsWith('%')
            && double.TryParse(lh.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var pct) ? pct / 100 : 1.0,
        ExactLineSpacing = Str(p, "fo:line-height") is { } lp && !lp.EndsWith('%') ? ParseLength(lp) : null,
    };

    static CharacterFormat SpanFrom(JsonElement p)
    {
        var font = Str(p, "style:font-name") ?? "Arial";
        double size = Length(p, "fo:font-size")?.ToPoints() ?? 11;
        bool bold = Str(p, "fo:font-weight") == "bold", italic = Str(p, "fo:font-style") == "italic";
        string? lang = Str(p, "fo:language") is { } l ? (Str(p, "fo:country") is { } c ? $"{l}-{c}" : l) : null;
        return new CharacterFormat
        {
            // libmspub reports one font per span; until the complex-script font is decoded, use it for both slots.
            LatinFont = font, ComplexScriptFont = font,
            SizePoints = size, ComplexScriptSizePoints = size,
            Bold = bold, ComplexScriptBold = bold, Italic = italic, ComplexScriptItalic = italic,
            Underline = UnderlineFrom(p),
            Color = ParseColor(Str(p, "fo:color")) ?? ColorRef.Black,
            Language = lang,
            SmallCaps = Str(p, "fo:font-variant") == "small-caps",
            AllCaps = Str(p, "fo:text-transform") == "uppercase",
            Superscript = Str(p, "style:text-position") switch { { } tp when tp.StartsWith("-") => -0.33, { } => 0.33, null => 0 },
            ScalingPercent = Percent(Str(p, "fo:text-scale")) is { } sc ? sc * 100 : 100,
            OutlineColor = Str(p, "style:text-outline") == "true" ? ParseColor(Str(p, "fo:color")) ?? ColorRef.Black : null,
            OutlineWidthPoints = Str(p, "style:text-outline") == "true" ? 0.5 : 0,
            ShadowColor = Str(p, "fo:text-shadow") is not null ? new RgbColor(128, 128, 128) : null,
        };
    }

    static UnderlineStyle UnderlineFrom(JsonElement p)
    {
        if (Str(p, "style:text-underline-type") is null or "none") return UnderlineStyle.None;
        if (Str(p, "style:text-underline-type") == "double") return UnderlineStyle.Double;
        if (Str(p, "style:text-underline-mode") == "skip-white-space") return UnderlineStyle.Words;
        return Str(p, "style:text-underline-style") switch
        {
            "dotted" => UnderlineStyle.Dotted,
            "dash" or "long-dash" or "dot-dash" or "dot-dot-dash" => UnderlineStyle.Dashed,
            "wave" => UnderlineStyle.Wavy,
            _ => Str(p, "style:text-underline-width") is "bold" or "thick" ? UnderlineStyle.Thick : UnderlineStyle.Single,
        };
    }

    static void ReadMetadata(JsonElement p, Publication doc)
    {
        if (p.ValueKind != JsonValueKind.Object) return;
        foreach (var kv in p.EnumerateObject())
            if (kv.Value.ValueKind == JsonValueKind.String) doc.Metadata[kv.Name] = kv.Value.GetString()!;
    }

    static EmuRect Rect(JsonElement p) => new(
        Length(p, "svg:x") ?? Emu.Zero, Length(p, "svg:y") ?? Emu.Zero,
        Length(p, "svg:width") ?? Emu.Zero, Length(p, "svg:height") ?? Emu.Zero);

    static EmuRect Union(IEnumerable<EmuRect> rects)
    {
        var list = rects.ToList();
        long l = list.Min(r => r.X.Value), t = list.Min(r => r.Y.Value);
        long rr = list.Max(r => r.X.Value + r.Width.Value), b = list.Max(r => r.Y.Value + r.Height.Value);
        return new EmuRect(new Emu(l), new Emu(t), new Emu(rr - l), new Emu(b - t));
    }

    static string? Str(JsonElement p, string key) =>
        p.ValueKind == JsonValueKind.Object && p.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static int? Int(string? s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;
    static bool Bool(string? s) => s == "true";
    static double? Double(string? s) =>
        s is not null && double.TryParse(s.TrimEnd('°'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
    static double? Percent(string? s) =>
        s is not null && s.EndsWith('%') && double.TryParse(s.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v / 100 : null;
    static double In(string? s) => ParseLength(s)?.ToInches() ?? 0;

    /// <summary>Degrees in (-180, 180].</summary>
    static double NormalizeDegrees(double d)
    {
        d %= 360;
        if (d > 180) d -= 360;
        if (d <= -180) d += 360;
        return d;
    }

    /// <summary>Parses librevenge lengths: "1.5in", "12pt", "100twip", or a bare number in inches.</summary>
    public static Emu? Length(JsonElement p, string key) => ParseLength(Str(p, key));

    public static Emu? ParseLength(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        string num; Func<double, Emu> conv;
        if (s.EndsWith("in")) { num = s[..^2]; conv = Emu.FromInches; }
        else if (s.EndsWith("pt")) { num = s[..^2]; conv = Emu.FromPoints; }
        else if (s.EndsWith("twip")) { num = s[..^4]; conv = v => Emu.FromPoints(v / 20); }
        else if (s.EndsWith("cm")) { num = s[..^2]; conv = Emu.FromCentimeters; }
        else { num = s; conv = Emu.FromInches; }
        return double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? conv(v) : null;
    }

    static RgbColor? ParseColor(string? s) =>
        s is { Length: 7 } && s[0] == '#' && int.TryParse(s.AsSpan(1), NumberStyles.HexNumber, null, out var v)
            ? new RgbColor((byte)(v >> 16), (byte)(v >> 8), (byte)v) : null;
}
