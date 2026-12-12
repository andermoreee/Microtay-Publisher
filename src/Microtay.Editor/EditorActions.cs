using Microtay.Document;
using Microtay.History;
using Microtay.Text;

namespace Microtay.Editor;

public enum ObjectAlignment { Left, Center, Right, Top, Middle, Bottom, DistributeHorizontally, DistributeVertically }

/// <summary>
/// Editing operations behind the ribbon, keyboard and canvas. Each one is a single undo step.
/// Methods return false (and change nothing) when they don't apply to the current selection.
/// </summary>
public static class EditorActions
{
    // ------------------------------------------------------------------ insert

    public static TextFrame InsertTextBox(EditorSession s, EmuRect bounds, bool vertical = false)
    {
        var doc = s.Document;
        var story = new Story(doc.Ids.Next());
        var para = new Paragraph(new ParagraphFormat { Direction = doc.DefaultDirection });
        para.Runs.Add(new TextRun("", DefaultCharacterFormat(doc)));
        story.Paragraphs.Add(para);
        var frame = new TextFrame(doc.Ids.Next(), bounds, story.Id) { VerticalText = vertical };
        story.FrameChain.Add(frame.Id);
        using (s.History.BeginTransaction("הוספת תיבת טקסט"))
        {
            s.Execute(new AddStoriesCommand([story]));
            s.Execute(new AddShapeCommand(s.ActiveSurface.Shapes, frame));
        }
        return frame;
    }

    public static CharacterFormat DefaultCharacterFormat(Publication doc) => new()
    {
        LatinFont = doc.FontScheme.MinorLatin, ComplexScriptFont = doc.FontScheme.MinorComplexScript, SizePoints = 12, ComplexScriptSizePoints = 12,
        Language = doc.DefaultDirection == TextDirection.RightToLeft ? "he-IL" : null,
    };

    public static AutoShape InsertShape(EditorSession s, EmuRect bounds, string preset)
    {
        var shape = new AutoShape(s.Document.Ids.Next(), bounds, preset)
        {
            Fill = Fill.Solid(new SchemeColor(SchemeSlot.Accent1, 0.6)),
            Line = new LineStyle(new SchemeColor(SchemeSlot.Accent1), Emu.FromPoints(1)),
        };
        if (preset == "line") { shape.Fill = Fill.None; }
        s.Execute(new AddShapeCommand(s.ActiveSurface.Shapes, shape));
        return shape;
    }

    public static PictureFrame InsertPicturePlaceholder(EditorSession s, EmuRect bounds)
    {
        var p = new PictureFrame(s.Document.Ids.Next(), bounds, null) { Wrap = TextWrap.Square };
        s.Execute(new AddShapeCommand(s.ActiveSurface.Shapes, p));
        return p;
    }

    /// <summary>
    /// Inserts a picture. The image is kept byte-for-byte as an asset; the frame gets the image's aspect ratio and
    /// is centred on the page, no larger than the area inside the margins.
    /// </summary>
    public static PictureFrame InsertPicture(EditorSession s, byte[] imageBytes, int pixelWidth, int pixelHeight, double dpiX = 96, double dpiY = 96)
    {
        var doc = s.Document;
        var assetId = "img-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(imageBytes))[..16].ToLowerInvariant();
        double w = pixelWidth / (dpiX <= 0 ? 96 : dpiX) * Emu.PerInch, h = pixelHeight / (dpiY <= 0 ? 96 : dpiY) * Emu.PerInch;
        var m = s.ActivePage.Margins;
        double maxW = doc.PageSetup.Width.Value - m.Inside.Value - m.Outside.Value, maxH = doc.PageSetup.Height.Value - m.Top.Value - m.Bottom.Value;
        double k = Math.Min(1, Math.Min(maxW / w, maxH / h));
        long fw = (long)(w * k), fh = (long)(h * k);
        var bounds = new EmuRect(new((doc.PageSetup.Width.Value - fw) / 2), new((doc.PageSetup.Height.Value - fh) / 2), new(fw), new(fh));
        // New pictures wrap text square, as in Publisher.
        var frame = new PictureFrame(doc.Ids.Next(), bounds, assetId) { Wrap = TextWrap.Square };
        using (s.History.BeginTransaction("הוספת תמונה"))
        {
            if (!doc.Assets.ContainsKey(assetId)) s.Execute(new AddAssetCommand(assetId, imageBytes));
            s.Execute(new AddShapeCommand(s.ActiveSurface.Shapes, frame));
        }
        s.Select(frame.Id);
        return frame;
    }

    // ------------------------------------------------------------------ delete, clipboard

    public static bool DeleteSelection(EditorSession s)
    {
        var sel = s.SelectedShapes;
        if (sel.Count == 0) return false;
        using (s.History.BeginTransaction("מחיקה"))
            foreach (var shape in sel) s.Execute(new DeleteShapeCommand(shape.Id));
        s.ClearSelection();
        return true;
    }

    public static bool Copy(EditorSession s)
    {
        var sel = s.SelectedShapes;
        if (sel.Count == 0) return false;
        EditorClipboard.Set(s.Document, sel);
        s.OnChanged();
        return true;
    }

    public static bool Cut(EditorSession s) => Copy(s) && DeleteSelection(s);

    public static bool Paste(EditorSession s)
    {
        if (EditorClipboard.Content is not { } clip) return false;
        var doc = s.Document;
        var stories = new List<Story>();
        var shapes = clip.Shapes.Select(sh => ShapeOps.Clone(sh, clip.Source, doc, stories)).ToList();
        // Pasting onto the page the objects came from: offset the copy so it doesn't hide the original.
        var page = s.ActiveSurface;
        if (shapes.Any(n => page.Shapes.Any(o => o.Bounds == n.Bounds)))
            foreach (var sh in shapes) ShapeOps.SetBounds(sh, sh.Bounds.Offset(Emu.FromCentimeters(0.5), Emu.FromCentimeters(0.5)));
        using (s.History.BeginTransaction("הדבקה"))
        {
            foreach (var (id, bytes) in clip.Assets)
                if (!doc.Assets.ContainsKey(id)) s.Execute(new AddAssetCommand(id, bytes));
            if (stories.Count > 0) s.Execute(new AddStoriesCommand(stories));
            foreach (var sh in shapes) s.Execute(new AddShapeCommand(page.Shapes, sh));
        }
        s.Select(shapes.Select(x => x.Id));
        return true;
    }

    public static bool Duplicate(EditorSession s) => Copy(s) && Paste(s);

    public static void SelectAll(EditorSession s) => s.Select(s.ActiveSurface.Shapes.Select(x => x.Id));

    // ------------------------------------------------------------------ arrange

    public static bool ChangeZOrder(EditorSession s, ZOrderChange change)
    {
        var sel = s.SelectedShapes;
        if (sel.Count == 0) return false;
        // Order of processing keeps the selected objects' order among themselves:
        // to front, bottom one first; to back, top one first; one step forward, top one first; one step back, bottom one first.
        int Index(Shape x) => s.Document.FindShape(x.Id)!.Value.Owner.IndexOf(x);
        var ordered = change is ZOrderChange.BringToFront or ZOrderChange.SendBackward
            ? sel.OrderBy(Index).ToList() : sel.OrderByDescending(Index).ToList();
        using (s.History.BeginTransaction(new ChangeZOrderCommand(sel[0].Id, change).Description))
            foreach (var shape in ordered) s.Execute(new ChangeZOrderCommand(shape.Id, change));
        return true;
    }

    public static bool Group(EditorSession s)
    {
        var sel = s.SelectedShapes;
        if (sel.Count < 2) return false;
        var owners = sel.Select(x => s.Document.FindShape(x.Id)!.Value.Owner).Distinct().Count();
        if (owners != 1) return false;
        var cmd = new GroupCommand(sel.Select(x => x.Id).ToList());
        s.Execute(cmd);
        s.Select(cmd.Group!.Id);
        return true;
    }

    public static bool Ungroup(EditorSession s)
    {
        var groups = s.SelectedShapes.OfType<GroupShape>().ToList();
        if (groups.Count == 0) return false;
        var children = groups.SelectMany(g => g.Children.Select(c => c.Id)).ToList();
        using (s.History.BeginTransaction("פירוק קבוצה"))
            foreach (var g in groups) s.Execute(new UngroupCommand(g.Id));
        s.Select(children);
        return true;
    }

    /// <summary>Aligns the selection. One object aligns to the page margins; several align to each other.</summary>
    public static bool Align(EditorSession s, ObjectAlignment a)
    {
        var sel = s.SelectedShapes;
        if (sel.Count == 0) return false;
        bool distribute = a is ObjectAlignment.DistributeHorizontally or ObjectAlignment.DistributeVertically;
        if (distribute && sel.Count < 3) return false;
        var reference = sel.Count == 1 ? s.MarginBox(s.ActivePageIndex) : EmuRect.Union(sel.Select(x => x.Bounds));
        var result = new Dictionary<ObjectId, EmuRect>();
        if (distribute)
        {
            bool h = a == ObjectAlignment.DistributeHorizontally;
            var ordered = sel.OrderBy(x => h ? x.Bounds.X.Value : x.Bounds.Y.Value).ToList();
            long total = ordered.Sum(x => h ? x.Bounds.Width.Value : x.Bounds.Height.Value);
            long span = h ? reference.Width.Value : reference.Height.Value;
            double gap = (span - total) / (double)(ordered.Count - 1);
            double pos = h ? reference.X.Value : reference.Y.Value;
            foreach (var x in ordered)
            {
                var b = x.Bounds;
                result[x.Id] = h ? b with { X = new((long)Math.Round(pos)) } : b with { Y = new((long)Math.Round(pos)) };
                pos += (h ? b.Width.Value : b.Height.Value) + gap;
            }
        }
        else
            foreach (var x in sel)
            {
                var b = x.Bounds;
                result[x.Id] = a switch
                {
                    ObjectAlignment.Left => b with { X = reference.X },
                    ObjectAlignment.Center => b with { X = new(reference.CenterX.Value - b.Width.Value / 2) },
                    ObjectAlignment.Right => b with { X = reference.Right - b.Width },
                    ObjectAlignment.Top => b with { Y = reference.Y },
                    ObjectAlignment.Middle => b with { Y = new(reference.CenterY.Value - b.Height.Value / 2) },
                    _ => b with { Y = reference.Bottom - b.Height },
                };
            }
        s.Execute(new SetBoundsCommand(s.Document, result, "יישור אובייקטים"));
        return true;
    }

    public static bool Rotate(EditorSession s, double degrees)
    {
        var ids = s.SelectedShapes.Select(x => x.Id).ToList();
        if (ids.Count == 0) return false;
        s.Execute(new SetShapePropertyCommand<double>(ids, "סיבוב", x => x.Rotation, (x, v) => x.Rotation = v,
            r => ((r + degrees) % 360 + 360) % 360));
        return true;
    }

    public static bool Flip(EditorSession s, bool horizontal)
    {
        var ids = s.SelectedShapes.Select(x => x.Id).ToList();
        if (ids.Count == 0) return false;
        s.Execute(horizontal
            ? new SetShapePropertyCommand<bool>(ids, "היפוך אופקי", x => x.FlipHorizontal, (x, v) => x.FlipHorizontal = v, v => !v)
            : new SetShapePropertyCommand<bool>(ids, "היפוך אנכי", x => x.FlipVertical, (x, v) => x.FlipVertical = v, v => !v));
        return true;
    }

    public static bool SetFill(EditorSession s, Fill fill) => SetProperty(s, "מילוי צורה", x => x.Fill, (x, v) => x.Fill = v, fill);
    public static bool SetLine(EditorSession s, LineStyle line) => SetProperty(s, "קו מתאר", x => x.Line, (x, v) => x.Line = v, line);

    static bool SetProperty<T>(EditorSession s, string description, Func<Shape, T> get, Action<Shape, T> set, T value)
    {
        var ids = s.SelectedShapes.Select(x => x.Id).ToList();
        if (ids.Count == 0) return false;
        s.Execute(new SetShapePropertyCommand<T>(ids, description, get, set, _ => value));
        return true;
    }

    // ------------------------------------------------------------------ text (whole selected frames)

    static IEnumerable<CharacterFormat> SelectedRunFormats(EditorSession s) => s.TextEdit is not null ? TextEditor.SelectedFormats(s) :
        s.SelectedStories.Where(s.Document.Stories.ContainsKey)
            .SelectMany(id => s.Document.Stories[id].Paragraphs).SelectMany(p => p.Runs).Select(r => r.Format);

    static IEnumerable<Paragraph> SelectedParagraphs(EditorSession s) => s.TextEdit is not null ? TextEditor.SelectedParagraphs(s) :
        s.SelectedStories.Where(s.Document.Stories.ContainsKey).SelectMany(id => s.Document.Stories[id].Paragraphs);

    public static bool HasText(EditorSession s) => SelectedParagraphs(s).Any();
    internal static IEnumerable<Paragraph> SelectedParagraphsOf(EditorSession s) => SelectedParagraphs(s);
    internal static CharacterFormat? FirstSelectedFormat(EditorSession s) => SelectedRunFormats(s).FirstOrDefault();
    internal static IEnumerable<CharacterFormat> SelectedRunFormatsOf(EditorSession s) => SelectedRunFormats(s);

    /// <summary>True if every run of the selected frames satisfies the predicate (for toggle-button state).</summary>
    public static bool AllRuns(EditorSession s, Func<CharacterFormat, bool> predicate)
    {
        var runs = SelectedRunFormats(s).ToList();
        return runs.Count > 0 && runs.All(predicate);
    }

    /// <summary>The common value of the selected text, or null if it varies.</summary>
    public static T? Common<T>(EditorSession s, Func<CharacterFormat, T> value) where T : struct
    {
        var vals = SelectedRunFormats(s).Select(value).Distinct().ToList();
        return vals.Count == 1 ? vals[0] : null;
    }
    public static string? CommonFont(EditorSession s)
    {
        var vals = SelectedRunFormats(s).Select(f => f.ComplexScriptFont).Distinct().ToList();
        return vals.Count == 1 ? vals[0] : null;
    }

    public static bool FormatText(EditorSession s, string description, Func<CharacterFormat, CharacterFormat> change)
    {
        if (s.TextEdit is not null) return TextEditor.Format(s, description, change);
        if (!HasText(s)) return false;
        s.Execute(new FormatStoriesCommand(s.SelectedStories, description, change, null));
        return true;
    }

    public static bool ToggleBold(EditorSession s)
    {
        bool on = !AllRuns(s, f => f.Bold && f.ComplexScriptBold);
        return FormatText(s, "מודגש", f => f with { Bold = on, ComplexScriptBold = on });
    }
    public static bool ToggleItalic(EditorSession s)
    {
        bool on = !AllRuns(s, f => f.Italic && f.ComplexScriptItalic);
        return FormatText(s, "נטוי", f => f with { Italic = on, ComplexScriptItalic = on });
    }
    public static bool ToggleUnderline(EditorSession s)
    {
        bool on = !AllRuns(s, f => f.Underline != UnderlineStyle.None);
        return FormatText(s, "קו תחתון", f => f with { Underline = on ? UnderlineStyle.Single : UnderlineStyle.None });
    }
    public static bool ToggleSuperscript(EditorSession s, bool superscript)
    {
        bool on = !AllRuns(s, f => superscript ? f.Superscript > 0 : f.Superscript < 0);
        return FormatText(s, superscript ? "כתב עילי" : "כתב תחתי", f => f with { Superscript = on ? (superscript ? 0.33 : -0.25) : 0 });
    }
    public static bool SetFont(EditorSession s, string font) =>
        FormatText(s, "גופן", f => f with { LatinFont = font, ComplexScriptFont = font });
    public static bool SetFontSize(EditorSession s, double points) =>
        points is >= 1 and <= 1638 && FormatText(s, "גודל גופן", f => f with { SizePoints = points, ComplexScriptSizePoints = points });

    /// <summary>Publisher's grow/shrink font steps.</summary>
    public static readonly double[] FontSizeSteps = [6, 7, 8, 9, 10, 10.5, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72, 96, 120, 144, 192, 288];
    public static bool GrowFont(EditorSession s, bool grow) =>
        FormatText(s, grow ? "הגדלת גופן" : "הקטנת גופן", f =>
        {
            double cur = f.ComplexScriptSizePoints;
            double next = grow ? FontSizeSteps.FirstOrDefault(v => v > cur, Math.Min(cur + 12, 1638))
                               : FontSizeSteps.LastOrDefault(v => v < cur, Math.Max(cur - 1, 1));
            return f with { SizePoints = next, ComplexScriptSizePoints = next };
        });
    public static bool SetTextColor(EditorSession s, ColorRef color) => FormatText(s, "צבע גופן", f => f with { Color = color });
    public static bool ClearFormatting(EditorSession s)
    {
        var d = DefaultCharacterFormat(s.Document);
        return FormatText(s, "ניקוי עיצוב", f => d with { Language = f.Language });
    }

    public static bool FormatParagraphs(EditorSession s, string description, Func<Paragraph, ParagraphFormat, ParagraphFormat> change)
    {
        if (!HasText(s)) return false;
        // The change needs the paragraph's text (to resolve Auto direction), so it is computed per paragraph up front.
        var map = SelectedParagraphs(s).ToDictionary(p => p, p => change(p, p.Format));
        s.Execute(new SetParagraphFormatsCommand(map, description));
        return true;
    }

    /// <summary>Resolved direction of a paragraph: its own setting, else its first strong character, else the publication default.</summary>
    public static bool IsRtl(Paragraph p, Publication doc) => p.Format.Direction switch
    {
        TextDirection.RightToLeft => true,
        TextDirection.LeftToRight => false,
        _ => IcuBidi.FirstStrongIsRtl(p.PlainText) ?? doc.DefaultDirection == TextDirection.RightToLeft,
    };

    /// <summary>The alignment buttons are physical (left/right on screen); the model stores logical start/end (ADR-0005).</summary>
    public enum PhysicalAlignment { Left, Center, Right, Justify, Distribute }

    public static bool SetAlignment(EditorSession s, PhysicalAlignment a) =>
        FormatParagraphs(s, "יישור פסקה", (p, f) => f with { Alignment = ToLogical(a, IsRtl(p, s.Document)) });

    public static ParagraphAlignment ToLogical(PhysicalAlignment a, bool rtl) => a switch
    {
        PhysicalAlignment.Left => rtl ? ParagraphAlignment.End : ParagraphAlignment.Start,
        PhysicalAlignment.Right => rtl ? ParagraphAlignment.Start : ParagraphAlignment.End,
        PhysicalAlignment.Center => ParagraphAlignment.Center,
        PhysicalAlignment.Justify => ParagraphAlignment.Justify,
        _ => ParagraphAlignment.Distribute,
    };

    public static PhysicalAlignment ToPhysical(ParagraphAlignment a, bool rtl) => a switch
    {
        ParagraphAlignment.Start => rtl ? PhysicalAlignment.Right : PhysicalAlignment.Left,
        ParagraphAlignment.End => rtl ? PhysicalAlignment.Left : PhysicalAlignment.Right,
        ParagraphAlignment.Center => PhysicalAlignment.Center,
        ParagraphAlignment.Justify => PhysicalAlignment.Justify,
        _ => PhysicalAlignment.Distribute,
    };

    public static bool AllParagraphs(EditorSession s, Func<Paragraph, bool> predicate)
    {
        var ps = SelectedParagraphs(s).ToList();
        return ps.Count > 0 && ps.All(predicate);
    }

    /// <summary>
    /// Sets the paragraph direction. The on-screen alignment is kept (a right-aligned paragraph stays right-aligned),
    /// which is how the direction buttons behave in Office.
    /// </summary>
    public static bool SetDirection(EditorSession s, bool rtl) =>
        FormatParagraphs(s, rtl ? "כיוון טקסט מימין לשמאל" : "כיוון טקסט משמאל לימין", (p, f) =>
        {
            var physical = ToPhysical(f.Alignment, IsRtl(p, s.Document));
            return f with { Direction = rtl ? TextDirection.RightToLeft : TextDirection.LeftToRight, Alignment = ToLogical(physical, rtl),
                            StartIndent = f.EndIndent, EndIndent = f.StartIndent };
        });

    public static bool SetLineSpacing(EditorSession s, double multiple) =>
        FormatParagraphs(s, "מרווח שורות", (_, f) => f with { LineSpacingMultiple = multiple, ExactLineSpacing = null });

    public static bool Indent(EditorSession s, bool increase) =>
        FormatParagraphs(s, increase ? "הגדלת כניסה" : "הקטנת כניסה", (_, f) =>
            f with { StartIndent = new(Math.Max(0, f.StartIndent.Value + (increase ? 1 : -1) * Emu.FromCentimeters(1).Value)) });

    // ------------------------------------------------------------------ pages

    public static Page InsertPage(EditorSession s, bool after = true)
    {
        int index = s.ActivePageIndex + (after ? 1 : 0);
        var cmd = new InsertPageCommand(index);
        s.Execute(cmd);
        cmd.Page!.Margins = s.ActivePage.Margins;
        s.ActivePageIndex = index;
        return cmd.Page;
    }

    public static bool DeletePage(EditorSession s)
    {
        if (s.Document.Pages.Count <= 1) return false;
        s.Execute(new DeletePageCommand(s.ActivePage.Id));
        return true;
    }

    public static bool MovePage(EditorSession s, int to)
    {
        int from = s.ActivePageIndex;
        to = Math.Clamp(to, 0, s.Document.Pages.Count - 1);
        if (to == from) return false;
        s.Execute(new MovePageCommand(from, to));
        s.ActivePageIndex = to;
        return true;
    }

    public static void SetPageSize(EditorSession s, Emu width, Emu height)
    {
        bool landscape = s.Document.PageSetup.Landscape;
        var setup = landscape == width > height ? new PageSetup(width, height) : new PageSetup(height, width);
        s.Execute(new SetPageSetupCommand(setup));
    }

    public static void SetOrientation(EditorSession s, bool landscape)
    {
        var p = s.Document.PageSetup;
        if (p.Landscape == landscape) return;
        s.Execute(new SetPageSetupCommand(new PageSetup(p.Height, p.Width)));
    }

    public static void SetMargins(EditorSession s, Margins m) =>
        s.Execute(new SetMarginsCommand(s.Document.Pages.Select(p => p.Id).ToList(), m));

    // ---------------------------------------------------------------- text fit, wrapping, fields

    public static bool SetAutoFit(EditorSession s, AutoFit fit)
    {
        var ids = s.SelectedShapes.OfType<TextFrame>().Select(f => f.Id).ToList();
        if (ids.Count == 0) return false;
        // The bounds are part of the change: undoing Grow Text Box to Fit gives the box its old height back.
        s.Execute(new SetShapePropertyCommand<(AutoFit, EmuRect)>(ids, "התאמת טקסט",
            x => (((TextFrame)x).AutoFit, x.Bounds), (x, v) => { ((TextFrame)x).AutoFit = v.Item1; x.Bounds = v.Item2; }, v => (fit, v.Item2)));
        return true;
    }

    /// <summary>Text fit shared by the selected text boxes; null if they differ or none is selected.</summary>
    public static AutoFit? CurrentAutoFit(EditorSession s)
    {
        var fits = s.SelectedShapes.OfType<TextFrame>().Select(f => f.AutoFit).Distinct().ToList();
        return fits.Count == 1 ? fits[0] : null;
    }

    /// <summary>
    /// Grow Text Box to Fit: the height of such a box follows its text (top edge fixed). The height is derived from
    /// the text, so it is set here after every change rather than recorded as a command of its own.
    /// Only boxes not linked to others and not rotated are fitted.
    /// </summary>
    public static void ApplyGrowToFit(EditorSession s)
    {
        if (s.TextGeometry is not { } g) return;
        foreach (var f in s.Document.Pages.SelectMany(p => p.Shapes).Concat(s.Document.ScratchArea).SelectMany(ShapeOps.SelfAndDescendants).OfType<TextFrame>())
        {
            if (f.AutoFit != AutoFit.GrowBox || f.Rotation != 0 || f.VerticalText) continue;
            if (s.Document.Stories.TryGetValue(f.StoryId, out var story) && story.FrameChain.Count > 1) continue;
            var h = g.FitHeight(f);
            if (h.Value < Emu.FromPoints(6).Value) h = Emu.FromPoints(6);
            if (Math.Abs(h.Value - f.Bounds.Height.Value) > 100) f.Bounds = f.Bounds with { Height = h };
        }
    }

    public static bool SetWrap(EditorSession s, TextWrap wrap)
    {
        var ids = s.Selection.ToList();
        if (ids.Count == 0) return false;
        s.Execute(new SetShapePropertyCommand<TextWrap>(ids, "גלישת טקסט", x => x.Wrap, (x, v) => x.Wrap = v, _ => wrap));
        return true;
    }

    public static TextWrap? CurrentWrap(EditorSession s)
    {
        var w = s.SelectedShapes.Select(x => x.Wrap).Distinct().ToList();
        return w.Count == 1 ? w[0] : null;
    }

    /// <summary>Inserts a page-number (or page-count) field at the caret.</summary>
    public static bool InsertField(EditorSession s, char field) =>
        s.TextEdit is not null && StoryText.IsField(field) && TextEditor.Type(s, field.ToString());
}

/// <summary>Adds an image or font to the publication's asset store.</summary>
public sealed class AddAssetCommand(string id, byte[] bytes) : IDocumentCommand
{
    public string Description => "הוספת תמונה";
    public void Execute(Publication doc) => doc.Assets[id] = bytes;
    public void Undo(Publication doc) => doc.Assets.Remove(id);
}

public sealed class SetParagraphFormatsCommand(IReadOnlyDictionary<Paragraph, ParagraphFormat> formats, string description) : IDocumentCommand
{
    readonly Dictionary<Paragraph, ParagraphFormat> old = new();
    public string Description => description;
    public void Execute(Publication doc)
    {
        foreach (var (p, f) in formats) { old.TryAdd(p, p.Format); p.Format = f; }
    }
    public void Undo(Publication doc) { foreach (var (p, f) in old) p.Format = f; }
}

/// <summary>Objects copied in Microtay. Holds deep copies, so later edits don't change what is pasted.</summary>
public static class EditorClipboard
{
    public sealed record Contents(Publication Source, IReadOnlyList<Shape> Shapes, IReadOnlyDictionary<string, byte[]> Assets);
    public static Contents? Content { get; private set; }

    public static void Set(Publication source, IEnumerable<Shape> shapes)
    {
        var holder = new Publication();
        var stories = new List<Story>();
        var copies = shapes.Select(s => ShapeOps.Clone(s, source, holder, stories)).ToList();
        foreach (var st in stories) holder.Stories[st.Id] = st;
        var assets = copies.SelectMany(ShapeOps.SelfAndDescendants).OfType<PictureFrame>()
            .Where(p => p.AssetId is not null && source.Assets.ContainsKey(p.AssetId))
            .ToDictionary(p => p.AssetId!, p => source.Assets[p.AssetId!]);
        Content = new Contents(holder, copies, assets);
    }

    public static void Clear() => Content = null;

}
