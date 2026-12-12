using Microtay.Document;
using Microtay.Editor.Commands;
using Microtay.History;

namespace Microtay.Editor;

/// <summary>Object tools: shape effects, picture recolor, styles and crop, linked and vertical text boxes.</summary>
public static class ObjectTools
{
    static IReadOnlyList<ObjectId> Selected<T>(EditorSession s) where T : Shape => s.SelectedShapes.OfType<T>().Select(x => x.Id).ToList();

    // ---------------------------------------------------------------- shape effects

    static readonly ColorRef Black = new RgbColor(0, 0, 0);

    public static readonly (string Id, string Label, ShapeEffects? Effects)[] EffectPresets =
    [
        ("none", "ללא אפקט", null),
        ("shadow", "צל", new ShapeEffects { ShadowColor = Black, ShadowOffsetX = Emu.FromPoints(3), ShadowOffsetY = Emu.FromPoints(3), ShadowBlur = Emu.FromPoints(4) }),
        ("shadowClose", "צל קרוב", new ShapeEffects { ShadowColor = Black, ShadowOpacity = 0.55, ShadowOffsetX = Emu.FromPoints(1.5), ShadowOffsetY = Emu.FromPoints(1.5), ShadowBlur = Emu.FromPoints(1) }),
        ("shadowSoft", "צל רך מתחת", new ShapeEffects { ShadowColor = Black, ShadowOpacity = 0.3, ShadowOffsetY = Emu.FromPoints(5), ShadowBlur = Emu.FromPoints(12) }),
        ("glow1", "זוהר בצבע הדגשה 1", new ShapeEffects { GlowColor = new SchemeColor(SchemeSlot.Accent1), GlowRadius = Emu.FromPoints(8) }),
        ("glow2", "זוהר בצבע הדגשה 2", new ShapeEffects { GlowColor = new SchemeColor(SchemeSlot.Accent2), GlowRadius = Emu.FromPoints(8) }),
        ("glow3", "זוהר בצבע הדגשה 3", new ShapeEffects { GlowColor = new SchemeColor(SchemeSlot.Accent3), GlowRadius = Emu.FromPoints(8) }),
        ("glowShadow", "זוהר וצל", new ShapeEffects { GlowColor = new SchemeColor(SchemeSlot.Accent1), GlowRadius = Emu.FromPoints(5), ShadowColor = Black, ShadowOffsetX = Emu.FromPoints(3), ShadowOffsetY = Emu.FromPoints(3), ShadowBlur = Emu.FromPoints(4) }),
    ];

    public static bool SetEffects(EditorSession s, ShapeEffects? effects)
    {
        var ids = s.Selection.ToList();
        if (ids.Count == 0) return false;
        s.Execute(new SetShapePropertyCommand<ShapeEffects?>(ids, "אפקטים לצורה", x => x.Effects, (x, v) => x.Effects = v, _ => effects));
        s.History.SealLast();
        return true;
    }

    // ---------------------------------------------------------------- recolor

    public static readonly (string Id, string Label)[] RecolorChoices =
    [
        ("none", "ללא צביעה מחדש"), ("grayscale", "גווני אפור"), ("sepia", "ספיה"), ("washout", "דהוי"), ("blackwhite", "שחור-לבן"),
        ("tint:Accent1", "גוון צבע הדגשה 1"), ("tint:Accent2", "גוון צבע הדגשה 2"), ("tint:Accent3", "גוון צבע הדגשה 3"),
        ("tint:Accent4", "גוון צבע הדגשה 4"), ("tint:Accent5", "גוון צבע הדגשה 5"),
    ];

    public static bool SetRecolor(EditorSession s, string? recolor)
    {
        var ids = Selected<PictureFrame>(s);
        if (ids.Count == 0) return false;
        var value = recolor is null or "none" ? null : recolor;
        s.Execute(new SetShapePropertyCommand<string?>(ids, "צביעה מחדש", x => ((PictureFrame)x).Recolor, (x, v) => ((PictureFrame)x).Recolor = v, _ => value));
        s.History.SealLast();
        return true;
    }

    // ---------------------------------------------------------------- picture styles

    public sealed record PictureStyle(string Id, string Label, LineStyle Line, ShapeEffects? Effects, double CornerRadius);

    public static readonly PictureStyle[] PictureStyles =
    [
        new("none", "ללא סגנון", LineStyle.None, null, 0),
        new("thin", "מסגרת דקה", new LineStyle(new SchemeColor(SchemeSlot.Text), Emu.FromPoints(1)), null, 0),
        new("white", "מסגרת לבנה עבה עם צל", new LineStyle(new RgbColor(255, 255, 255), Emu.FromPoints(8)), EffectPresets[1].Effects, 0),
        new("accent", "מסגרת בצבע הדגשה", new LineStyle(new SchemeColor(SchemeSlot.Accent1), Emu.FromPoints(4)), null, 0),
        new("rounded", "פינות מעוגלות", LineStyle.None, null, 0.12),
        new("roundedShadow", "פינות מעוגלות עם צל", LineStyle.None, EffectPresets[3].Effects, 0.12),
        new("roundedFrame", "פינות מעוגלות ומסגרת", new LineStyle(new SchemeColor(SchemeSlot.Accent1), Emu.FromPoints(3)), null, 0.12),
        new("soft", "צל רך", LineStyle.None, EffectPresets[3].Effects, 0),
    ];

    public static bool SetPictureStyle(EditorSession s, string? id)
    {
        var ids = Selected<PictureFrame>(s);
        if (ids.Count == 0) return false;
        var st = PictureStyles.FirstOrDefault(x => x.Id == id) ?? PictureStyles[0];
        s.Execute(new SetShapePropertyCommand<(LineStyle, ShapeEffects?, double)>(ids, "סגנון תמונה",
            x => (x.Line, x.Effects, ((PictureFrame)x).CornerRadius),
            (x, v) => { x.Line = v.Item1; x.Effects = v.Item2; ((PictureFrame)x).CornerRadius = v.Item3; },
            _ => (st.Line, st.Effects, st.CornerRadius)));
        s.History.SealLast();
        return true;
    }

    // ---------------------------------------------------------------- crop

    static PictureFrame? OnePicture(EditorSession s) => s.SelectedShapes is [PictureFrame { AssetId: not null } p] ? p : null;

    public static bool CanCrop(EditorSession s) => OnePicture(s) is not null;

    /// <summary>Crop mode on or off for the selected picture: its handles then crop, and dragging it moves the picture inside the frame.</summary>
    public static bool ToggleCropMode(EditorSession s)
    {
        if (s.CroppingPicture is not null) { s.CroppingPicture = null; s.OnChanged(); return true; }
        if (OnePicture(s) is not { } p) return false;
        TextEditor.End(s);
        s.CroppingPicture = p.Id;
        s.OnChanged();
        return true;
    }

    static void SetCrop(EditorSession s, PictureFrame p, EmuRect bounds, (double, double, double, double) crop, string description, bool mergeable = false) =>
        s.Execute(new SetShapePropertyCommand<(EmuRect, (double, double, double, double))>([p.Id], description,
            x => (x.Bounds, ((PictureFrame)x).Crop), (x, v) => { x.Bounds = v.Item1; ((PictureFrame)x).Crop = v.Item2; }, _ => (bounds, crop), mergeable));

    /// <summary>
    /// Crop by moving frame edges: the picture keeps its size and place on the page, the frame shows less (or more)
    /// of it. Crops stay within the picture (0..1).
    /// </summary>
    public static (EmuRect Bounds, (double L, double T, double R, double B) Crop) CropTo(EmuRect from, (double L, double T, double R, double B) crop, EmuRect to)
    {
        double fw = from.Width.Value / Math.Max(1e-6, 1 - crop.L - crop.R), fh = from.Height.Value / Math.Max(1e-6, 1 - crop.T - crop.B);
        double imgL = from.X.Value - crop.L * fw, imgT = from.Y.Value - crop.T * fh, imgR = imgL + fw, imgB = imgT + fh;
        double l = Math.Clamp(to.X.Value, imgL, imgR - 1), t = Math.Clamp(to.Y.Value, imgT, imgB - 1);
        double r = Math.Clamp(to.Right.Value, l + 1, imgR), b = Math.Clamp(to.Bottom.Value, t + 1, imgB);
        var bounds = new EmuRect(new((long)Math.Round(l)), new((long)Math.Round(t)), new((long)Math.Round(r - l)), new((long)Math.Round(b - t)));
        return (bounds, ((l - imgL) / fw, (t - imgT) / fh, (imgR - r) / fw, (imgB - b) / fh));
    }

    /// <summary>Moves the picture inside its cropped frame by (dx, dy), as far as the picture reaches.</summary>
    public static (double L, double T, double R, double B) Pan(EmuRect frame, (double L, double T, double R, double B) crop, long dx, long dy)
    {
        double fw = frame.Width.Value / Math.Max(1e-6, 1 - crop.L - crop.R), fh = frame.Height.Value / Math.Max(1e-6, 1 - crop.T - crop.B);
        double ddx = Math.Clamp(dx / fw, -crop.R, crop.L), ddy = Math.Clamp(dy / fh, -crop.B, crop.T);
        return (crop.L - ddx, crop.T - ddy, crop.R + ddx, crop.B + ddy);
    }

    /// <summary>Crop mode, resizing: called by the canvas with the frame before the drag and the frame the handle asks for.</summary>
    public static void CropDrag(EditorSession s, PictureFrame p, EmuRect originalBounds, (double, double, double, double) originalCrop, EmuRect target)
    {
        var (b, c) = CropTo(originalBounds, originalCrop, target);
        SetCrop(s, p, b, c, "חיתוך", mergeable: true);
    }

    /// <summary>Crop mode, dragging the picture: pans it inside the frame.</summary>
    public static void PanDrag(EditorSession s, PictureFrame p, (double, double, double, double) originalCrop, long dx, long dy) =>
        SetCrop(s, p, p.Bounds, Pan(p.Bounds, originalCrop, dx, dy), "הזזת התמונה במסגרת", mergeable: true);

    /// <summary>Fill: crops the picture so it fills the frame without distortion, centred.</summary>
    public static bool CropToFill(EditorApp a)
    {
        var s = a.Session;
        if (OnePicture(s) is not { } p || PixelSize(a, p) is not var (iw, ih)) return false;
        double af = p.Bounds.Width.Value / (double)p.Bounds.Height.Value, ai = iw / (double)ih;
        var crop = ai > af ? ((1 - af / ai) / 2, 0.0, (1 - af / ai) / 2, 0.0) : (0.0, (1 - ai / af) / 2, 0.0, (1 - ai / af) / 2);
        SetCrop(s, p, p.Bounds, crop, "מילוי");
        s.History.SealLast();
        return true;
    }

    /// <summary>Fit: shows the whole picture (no crop) as large as fits in the frame, centred.</summary>
    public static bool CropToFit(EditorApp a)
    {
        var s = a.Session;
        if (OnePicture(s) is not { } p || PixelSize(a, p) is not var (iw, ih)) return false;
        var b = p.Bounds;
        double k = Math.Min(b.Width.Value / (double)iw, b.Height.Value / (double)ih);
        long w = (long)Math.Round(iw * k), h = (long)Math.Round(ih * k);
        SetCrop(s, p, new EmuRect(new(b.CenterX.Value - w / 2), new(b.CenterY.Value - h / 2), new(w), new(h)), (0, 0, 0, 0), "התאמה");
        s.History.SealLast();
        return true;
    }

    public static bool ClearCrop(EditorSession s)
    {
        if (OnePicture(s) is not { } p || p.Crop == (0, 0, 0, 0)) return false;
        // The frame grows back to the whole picture, which keeps its size and place.
        var (cl, ct, cr, cb) = p.Crop;
        double fw = p.Bounds.Width.Value / (1 - cl - cr), fh = p.Bounds.Height.Value / (1 - ct - cb);
        var full = new EmuRect(new((long)(p.Bounds.X.Value - cl * fw)), new((long)(p.Bounds.Y.Value - ct * fh)), new((long)fw), new((long)fh));
        SetCrop(s, p, full, (0, 0, 0, 0), "ביטול חיתוך");
        s.History.SealLast();
        return true;
    }

    public static bool CropDialog(EditorApp a)
    {
        var s = a.Session;
        if (OnePicture(s) is not { } p) return false;
        var (cl, ct, cr, cb) = p.Crop;
        FormField F(string k, string label, double v) => FormField.Number(k, label, Math.Round(v * 100, 2), 0, 99);
        var fields = new[] { F("right", "חיתוך מימין (%)", cr), F("left", "חיתוך משמאל (%)", cl), F("top", "חיתוך מלמעלה (%)", ct), F("bottom", "חיתוך מלמטה (%)", cb),
            FormField.Note("האחוזים הם מגודל התמונה המקורית. התמונה נשארת באותו גודל ובאותו מקום; המסגרת קטנה.") };
        if (a.Host.ShowForm("חיתוך", fields) is not { } r || r.Changed(fields).Count == 0) return false;
        double V(string k, double old) => r.Number(k) is { } v ? Math.Clamp(v / 100, 0, 0.99) : old;
        var nc = (L: V("left", cl), T: V("top", ct), R: V("right", cr), B: V("bottom", cb));
        if (nc.L + nc.R >= 0.99 || nc.T + nc.B >= 0.99) { a.Host.ShowMessage("חיתוך", "החיתוך גדול מדי: לא יישאר דבר מהתמונה.", true); return false; }
        double fw = p.Bounds.Width.Value / (1 - cl - cr), fh = p.Bounds.Height.Value / (1 - ct - cb);
        double imgL = p.Bounds.X.Value - cl * fw, imgT = p.Bounds.Y.Value - ct * fh;
        var bounds = new EmuRect(new((long)(imgL + nc.L * fw)), new((long)(imgT + nc.T * fh)), new((long)(fw * (1 - nc.L - nc.R))), new((long)(fh * (1 - nc.T - nc.B))));
        SetCrop(s, p, bounds, nc, "חיתוך");
        s.History.SealLast();
        return true;
    }

    static (int W, int H)? PixelSize(EditorApp a, PictureFrame p) =>
        p.AssetId is { } id && a.Session.Document.Assets.TryGetValue(id, out var bytes) && a.Host.ProbeImage(bytes) is { } info && info.Width > 0 && info.Height > 0
            ? (info.Width, info.Height) : null;

    // ---------------------------------------------------------------- linked text boxes

    static TextFrame? OneTextFrame(EditorSession s) =>
        s.TextEdit is { } e && s.Document.FindShape(e.HostId)?.Shape is TextFrame te ? te : s.SelectedShapes is [TextFrame t] ? t : null;

    public static bool CanLink(EditorSession s) => OneTextFrame(s) is not null;

    /// <summary>Create Link: the next text box clicked (empty) continues this box's text; a click on an empty spot makes a new box there.</summary>
    public static bool StartLink(EditorSession s)
    {
        if (s.Tool == EditorTool.LinkText) { CancelLink(s); return true; }
        if (OneTextFrame(s) is not { } f) return false;
        TextEditor.End(s);
        s.LinkSource = f.Id;
        s.Tool = EditorTool.LinkText;
        s.OnChanged();
        return true;
    }

    public static void CancelLink(EditorSession s) { s.LinkSource = null; s.Tool = EditorTool.Select; s.OnChanged(); }

    /// <summary>Why a box cannot take the link, or null if it can.</summary>
    public static string? CannotLink(EditorSession s, TextFrame source, TextFrame target)
    {
        if (target.Id == source.Id) return "אי אפשר לקשר תיבה לעצמה.";
        if (target.StoryId == source.StoryId) return "התיבה כבר מקושרת לטקסט הזה.";
        var story = s.Document.Stories.GetValueOrDefault(target.StoryId);
        if (story is not null && story.FrameChain.Count > 1) return "התיבה כבר מקושרת לתיבות אחרות.";
        if (story is not null && story.PlainText.Length > 0) return "אפשר לקשר רק לתיבת טקסט ריקה.";
        return null;
    }

    /// <summary>Links <paramref name="target"/> after the link source. Returns the message to show when it cannot.</summary>
    public static string? CompleteLink(EditorSession s, TextFrame target)
    {
        if (s.LinkSource is not { } sid || s.Document.FindShape(sid)?.Shape is not TextFrame source) { CancelLink(s); return null; }
        if (CannotLink(s, source, target) is { } why) return why;
        s.Execute(new LinkTextFramesCommand(source.Id, target.Id));
        s.History.SealLast();
        CancelLink(s);
        s.Select(target.Id);
        return null;
    }

    /// <summary>Link mode, click on an empty spot: a new text box the size of the source, linked after it.</summary>
    public static TextFrame? LinkToNewBox(EditorSession s, Emu x, Emu y)
    {
        if (s.LinkSource is not { } sid || s.Document.FindShape(sid)?.Shape is not TextFrame source) { CancelLink(s); return null; }
        TextFrame frame;
        using (s.History.BeginTransaction("קישור לתיבה חדשה"))
        {
            frame = EditorActions.InsertTextBox(s, new EmuRect(x, y, source.Bounds.Width, source.Bounds.Height), source.VerticalText);
            s.Execute(new LinkTextFramesCommand(source.Id, frame.Id));
        }
        s.History.SealLast();
        CancelLink(s);
        s.Select(frame.Id);
        return frame;
    }

    public static bool CanBreakLink(EditorSession s) =>
        OneTextFrame(s) is { } f && s.Document.Stories.TryGetValue(f.StoryId, out var st) && st.FrameChain.Count > 1 && st.FrameChain[^1] != f.Id;

    public static bool BreakLink(EditorSession s)
    {
        if (!CanBreakLink(s)) return false;
        var f = OneTextFrame(s)!;
        TextEditor.End(s);
        var fmt = EditorActions.DefaultCharacterFormat(s.Document);
        var dir = s.Document.DefaultDirection;
        s.Execute(new BreakTextLinkCommand(f.Id, () => s.Document.Ids.Next(), () => new Paragraph(new ParagraphFormat { Direction = dir }) { Runs = { new TextRun("", fmt) } }));
        s.History.SealLast();
        s.Select(f.Id);
        return true;
    }

    // ---------------------------------------------------------------- vertical text

    public static bool ToggleVerticalText(EditorSession s)
    {
        var ids = Selected<TextFrame>(s);
        if (ids.Count == 0 && OneTextFrame(s) is { } f) ids = [f.Id];
        if (ids.Count == 0) return false;
        bool on = !s.Document.FindShape(ids[0])!.Value.Shape.Is<TextFrame>(t => t.VerticalText);
        s.Execute(new SetShapePropertyCommand<bool>(ids, "כיוון טקסט", x => ((TextFrame)x).VerticalText, (x, v) => ((TextFrame)x).VerticalText = v, _ => on));
        s.History.SealLast();
        return true;
    }

    public static bool IsVertical(EditorSession s) => OneTextFrame(s) is { VerticalText: true };

    static bool Is<T>(this Shape shape, Func<T, bool> test) where T : Shape => shape is T t && test(t);
}
