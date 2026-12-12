using Microtay.Document;
using Microtay.History;

namespace Microtay.Editor;

[Flags]
public enum PointerModifiers { None = 0, Shift = 1, Control = 2, Alt = 4 }

/// <summary>Resize handle positions, plus the rotation handle above the top edge.</summary>
public enum Handle { None, TopLeft, Top, TopRight, Right, BottomRight, Bottom, BottomLeft, Left, Rotate }

public enum CursorKind { Arrow, Move, SizeNWSE, SizeNESW, SizeNS, SizeWE, Rotate, Cross, Text }

public enum NavigationKey { Left, Right, Up, Down, Delete, Escape, Tab }

/// <summary>A guide line that the dragged object snapped to; drawn while dragging. Vertical when IsVertical (x = Position).</summary>
public readonly record struct SnapLine(bool IsVertical, Emu Position, int PageIndex);

/// <summary>
/// Pointer and keyboard behaviour of the canvas: select, move, resize, rotate, marquee-select and draw new
/// objects. Works in canvas world coordinates; the UI converts screen pixels with <see cref="ViewTransform"/>.
/// Every document change goes through the session's history, and one drag is one undo step.
/// </summary>
public sealed class CanvasInteraction(EditorSession session)
{
    enum Mode { Idle, Pressed, Moving, Resizing, Rotating, Marquee, Creating, SelectingText }

    public const double HandleSizePx = 8;
    public const double SnapDistancePx = 6;
    /// <summary>A press that moves less than this is a click, not a drag.</summary>
    public const double DragThresholdPx = 3;
    /// <summary>Largest width of a text box's border band (screen pixels): pressing there selects and moves the box; inside it places the caret.</summary>
    public const double TextBorderPx = 6;

    Mode mode;
    /// <summary>Placement of the active page: shapes' coordinates are relative to it.</summary>
    PagePlacement page => Layout.Placement(session.ActivePageIndex);
    (Emu X, Emu Y) start;
    Handle handle;
    Dictionary<ObjectId, (EmuRect Bounds, double Rotation)> original = new();
    EmuRect originalUnion;
    (double, double, double, double) originalCrop;
    bool clickedSelected;
    ObjectId? clickedId;

    public ViewTransform Transform { get; set; } = new(ViewTransform.ScaleFor(1), 0, 0);
    public CanvasLayout Layout { get; set; } = CanvasLayout.For(session);

    /// <summary>Rubber band (marquee selection or new-object outline), in world coordinates; null when none.</summary>
    public EmuRect? RubberBand { get; private set; }
    public IReadOnlyList<SnapLine> SnapLines { get; private set; } = [];
    public CursorKind Cursor { get; private set; }

    Emu Px(double px) => Transform.PixelsToEmu(px);

    // ------------------------------------------------------------------ pointer

    public void PointerDown(Emu x, Emu y, PointerModifiers mods, int clickCount = 1)
    {
        var under = Layout.NearestPage(x);
        if (under.PageIndex != session.ActivePageIndex && Layout.IsOnPage(x, y)) session.ActivePageIndex = under.PageIndex;
        start = (x, y);
        SnapLines = [];

        if (session.Tool == EditorTool.LinkText)
        {
            // Create Link: an empty text box takes the text that does not fit; an empty spot gets a new box.
            var target = HitTest(x, y);
            if (target is TextFrame tf) session.Notice = ObjectTools.CompleteLink(session, tf);
            else if (target is null && Layout.IsOnPage(x, y)) { ObjectTools.LinkToNewBox(session, page.ToPageX(x), page.ToPageY(y)); session.Notice = null; }
            else session.Notice = "אפשר לקשר רק לתיבת טקסט ריקה.";
            mode = Mode.Idle;
            session.OnChanged();
            return;
        }
        if (session.Tool != EditorTool.Select)
        {
            mode = Mode.Creating;
            RubberBand = new EmuRect(x, y, Emu.Zero, Emu.Zero);
            return;
        }

        // A handle of the current selection takes priority over objects underneath.
        handle = HandleAt(x, y);
        if (handle != Handle.None)
        {
            Capture();
            mode = handle == Handle.Rotate ? Mode.Rotating : Mode.Resizing;
            return;
        }

        // While editing text, a press inside the edited shape places the caret or extends the selection.
        if (session.TextEdit is { } edit && session.Document.FindShape(edit.HostId)?.Shape is { } host && IsInside(host, x, y, inset: false))
        {
            // In a table: another cell starts editing there; Shift+click selects a range of cells.
            if (host is TableShape table && CellUnder(table, x, y) is { } rc && TableActions.Find(table, edit.StoryId) is { } cur)
            {
                if ((mods & PointerModifiers.Shift) != 0 && rc != cur)
                {
                    session.TableSelection = new TableCellSelection(table.Id, new CellRange(cur.Row, cur.Col, rc.Row, rc.Col));
                    mode = Mode.Idle;
                    return;
                }
                session.TableSelection = null;
                if (rc != cur) TableActions.EditCell(session, table, rc.Row, rc.Col);
            }
            PlaceCaret(host, x, y, mods, clickCount);
            return;
        }

        var hit = HitTest(x, y);
        if (hit is null)
        {
            if ((mods & (PointerModifiers.Shift | PointerModifiers.Control)) == 0) session.ClearSelection();
            mode = Mode.Marquee;
            RubberBand = new EmuRect(x, y, Emu.Zero, Emu.Zero);
            return;
        }

        // Publisher: a press inside a text box (not on its border) starts typing there; a double-click on a shape with text too.
        bool modifier = (mods & (PointerModifiers.Shift | PointerModifiers.Control)) != 0;
        if (!modifier && hit is TableShape tbl && IsInside(tbl, x, y, inset: true) && CellUnder(tbl, x, y) is { } cell)
        {
            TableActions.EditCell(session, tbl, cell.Row, cell.Col);
            PlaceCaret(tbl, x, y, PointerModifiers.None, clickCount);
            return;
        }
        if (!modifier && TextStoryOf(hit) is not null && (hit is TextFrame && IsInside(hit, x, y, inset: true) || clickCount >= 2))
        {
            TextEditor.Begin(session, hit);
            PlaceCaret(hit, x, y, PointerModifiers.None, clickCount);
            return;
        }

        clickedId = hit.Id;
        clickedSelected = session.Selection.Contains(hit.Id);
        if ((mods & (PointerModifiers.Shift | PointerModifiers.Control)) != 0)
        {
            session.ToggleSelection(hit.Id);
            if (!session.Selection.Contains(hit.Id)) { mode = Mode.Idle; return; }
        }
        else if (!clickedSelected) session.Select(hit.Id);
        Capture();
        mode = Mode.Pressed;
    }

    public void PointerMove(Emu x, Emu y, PointerModifiers mods)
    {
        if (mode == Mode.Idle) { Cursor = HoverCursor(x, y); return; }
        long dx = x.Value - start.X.Value, dy = y.Value - start.Y.Value;
        switch (mode)
        {
            case Mode.Pressed:
                if (Math.Max(Math.Abs(dx), Math.Abs(dy)) < Px(DragThresholdPx).Value) return;
                mode = Mode.Moving;
                goto case Mode.Moving;
            case Mode.Moving:
                if ((mods & PointerModifiers.Shift) != 0) { if (Math.Abs(dx) > Math.Abs(dy)) dy = 0; else dx = 0; }
                if (CroppedPicture() is { } panned)
                {
                    // Crop mode: the picture moves inside its frame.
                    ObjectTools.PanDrag(session, panned, originalCrop, dx, dy);
                    Cursor = CursorKind.Move;
                    break;
                }
                var moved = originalUnion.Offset(new(dx), new(dy));
                var (sx, sy) = (mods & PointerModifiers.Alt) == 0 ? Snap(moved, edges: true) : (0, 0);
                Apply(original.ToDictionary(kv => kv.Key, kv => kv.Value.Bounds.Offset(new(dx + sx), new(dy + sy))), "הזזה");
                Cursor = CursorKind.Move;
                break;
            case Mode.Resizing:
                var target = ResizedUnion(x, y, mods);
                if (CroppedPicture() is { } cropped) ObjectTools.CropDrag(session, cropped, originalUnion, originalCrop, target);
                else Apply(MapBounds(originalUnion, target), "שינוי גודל");
                break;
            case Mode.Rotating:
                Rotate(x, y, mods);
                break;
            case Mode.SelectingText:
                if (session.TextEdit is { } e && session.TextGeometry?.HitTest(e.StoryId, e.HostId, page.ToPageX(x), page.ToPageY(y)) is { } pos)
                    TextEditor.MoveTo(session, pos, extend: true);
                Cursor = CursorKind.Text;
                break;
            case Mode.Marquee:
            case Mode.Creating:
                var r = EmuRect.FromPoints(start.X, start.Y, x, y);
                if (mode == Mode.Creating && (mods & PointerModifiers.Shift) != 0)
                {
                    long side = Math.Max(r.Width.Value, r.Height.Value);
                    r = EmuRect.FromPoints(start.X, start.Y, new(start.X.Value + Math.Sign(dx == 0 ? 1 : dx) * side), new(start.Y.Value + Math.Sign(dy == 0 ? 1 : dy) * side));
                }
                RubberBand = r;
                session.OnChanged();
                break;
        }
    }

    public void PointerUp(Emu x, Emu y, PointerModifiers mods)
    {
        // Format Painter: the click or text selection that ends here receives the picked-up formats.
        bool paint = session.FormatPainter is not null && mode is Mode.SelectingText or Mode.Pressed;
        switch (mode)
        {
            case Mode.Pressed:
                // A click on an object in a multiple selection selects only that object.
                if (clickedSelected && clickedId is { } id && (mods & (PointerModifiers.Shift | PointerModifiers.Control)) == 0 && session.Selection.Count > 1)
                    session.Select(id);
                break;
            case Mode.Marquee:
                if (RubberBand is { } band && band.Width.Value > 0 && band.Height.Value > 0)
                {
                    var local = band.Offset(-page.X, -page.Y);
                    var ids = session.EditableShapes(session.ActivePageIndex).Select(s => s.Shape)
                        .Where(s => local.Contains(s.Bounds)).Select(s => s.Id);
                    session.Select((mods & (PointerModifiers.Shift | PointerModifiers.Control)) != 0 ? session.Selection.Concat(ids) : ids);
                }
                break;
            case Mode.Creating:
                CreateObject(RubberBand!.Value);
                break;
        }
        session.History.SealLast();
        if (paint) TextTools.ApplyPaintedFormat(session);
        mode = Mode.Idle;
        RubberBand = null;
        SnapLines = [];
        clickedId = null;
        session.OnChanged();
    }

    // ------------------------------------------------------------------ keyboard

    /// <summary>Handles navigation keys. Returns false if the key was not used.</summary>
    public bool KeyDown(NavigationKey key, PointerModifiers mods)
    {
        if (session.TextEdit is not null)
        {
            var tk = key switch
            {
                NavigationKey.Left => TextKey.Left, NavigationKey.Right => TextKey.Right, NavigationKey.Up => TextKey.Up,
                NavigationKey.Down => TextKey.Down, NavigationKey.Delete => TextKey.Delete, NavigationKey.Tab => TextKey.Tab,
                _ => TextKey.Escape,
            };
            return TextEditor.Key(session, tk, (mods & PointerModifiers.Shift) != 0, (mods & PointerModifiers.Control) != 0);
        }
        switch (key)
        {
            case NavigationKey.Escape:
                if (session.Tool != EditorTool.Select) { session.Tool = EditorTool.Select; session.LinkSource = null; session.Notice = null; session.OnChanged(); return true; }
                if (session.CroppingPicture is not null) { session.CroppingPicture = null; session.OnChanged(); return true; }
                if (!session.HasSelection) return false;
                session.ClearSelection();
                return true;
            case NavigationKey.Delete:
                return EditorActions.DeleteSelection(session);
            case NavigationKey.Tab:
                var shapes = session.ActiveSurface.Shapes;
                if (shapes.Count == 0) return false;
                int cur = session.SelectedShapes.Count == 1 ? shapes.IndexOf(session.SelectedShapes[0]) : -1;
                int next = (mods & PointerModifiers.Shift) != 0 ? (cur <= 0 ? shapes.Count - 1 : cur - 1) : (cur + 1) % shapes.Count;
                session.Select(shapes[next].Id);
                return true;
            default:
                if (!session.HasSelection) return false;
                // Arrow keys move in the direction of the arrow on screen, in Hebrew and English documents alike (ADR-0005).
                var step = (mods & PointerModifiers.Alt) != 0 ? NudgeFine : Nudge;
                long dx = key == NavigationKey.Left ? -step.Value : key == NavigationKey.Right ? step.Value : 0;
                long dy = key == NavigationKey.Up ? -step.Value : key == NavigationKey.Down ? step.Value : 0;
                session.Execute(new SetBoundsCommand(session.Document,
                    session.SelectedShapes.ToDictionary(s => s.Id, s => s.Bounds.Offset(new(dx), new(dy))), "הזזה"));
                return true;
        }
    }

    /// <summary>Arrow-key step: 1 mm; with Alt, 0.1 mm.</summary>
    public static Emu Nudge { get; } = Emu.FromCentimeters(0.1);
    public static Emu NudgeFine { get; } = Emu.FromCentimeters(0.01);

    // ------------------------------------------------------------------ hit testing

    /// <summary>Topmost shape under the point (page shapes above scratch-area shapes), honouring rotation.</summary>
    public Shape? HitTest(Emu x, Emu y)
    {
        var (px, py) = (page.ToPageX(x), page.ToPageY(y));
        var tol = Px(2);
        var list = session.EditableShapes(session.ActivePageIndex).Select(s => s.Shape).ToList();
        for (int i = list.Count - 1; i >= 0; i--)
        {
            var s = list[i];
            var (lx, ly) = Unrotate(s, px, py);
            var b = s.Bounds;
            if (lx >= b.X - tol && lx <= b.Right + tol && ly >= b.Y - tol && ly <= b.Bottom + tol) return s;
        }
        return null;
    }

    /// <summary>Handle of the selection under the point. A single shape shows rotated handles; several shapes share one box.</summary>
    public Handle HandleAt(Emu x, Emu y)
    {
        var sel = session.SelectedShapes;
        if (sel.Count == 0) return Handle.None;
        var (px, py) = (page.ToPageX(x), page.ToPageY(y));
        double tol = HandleSizePx / 2 + 2;
        foreach (var (h, hx, hy) in HandlePositions())
        {
            var (sx, sy) = Transform.ToScreen(hx + page.X, hy + page.Y);
            var (tx, ty) = Transform.ToScreen(x, y);
            if (Math.Abs(sx - tx) <= tol && Math.Abs(sy - ty) <= tol) return h;
        }
        return Handle.None;
    }

    /// <summary>Handle centres in page coordinates (for drawing and hit testing).</summary>
    public IEnumerable<(Handle Handle, Emu X, Emu Y)> HandlePositions()
    {
        var sel = session.SelectedShapes;
        if (sel.Count == 0) yield break;
        var single = sel.Count == 1 ? sel[0] : null;
        var b = single?.Bounds ?? EmuRect.Union(sel.Select(s => s.Bounds));
        long l = b.X.Value, t = b.Y.Value, r = b.Right.Value, bt = b.Bottom.Value, cx = (l + r) / 2, cy = (t + bt) / 2;
        var pts = new (Handle, long, long)[]
        {
            (Handle.TopLeft, l, t), (Handle.Top, cx, t), (Handle.TopRight, r, t), (Handle.Right, r, cy),
            (Handle.BottomRight, r, bt), (Handle.Bottom, cx, bt), (Handle.BottomLeft, l, bt), (Handle.Left, l, cy),
            (Handle.Rotate, cx, t - Px(24).Value),
        };
        foreach (var (h, hx, hy) in pts)
        {
            if (single is null && h == Handle.Rotate) continue;
            var (wx, wy) = single is null ? ((double)hx, (double)hy) : RotatePoint(hx, hy, cx, cy, single.Rotation);
            yield return (h, new((long)Math.Round(wx)), new((long)Math.Round(wy)));
        }
    }

    CursorKind HoverCursor(Emu x, Emu y)
    {
        if (session.Tool != EditorTool.Select) return CursorKind.Cross;
        if (HandleAt(x, y) == Handle.None)
        {
            if (session.TextEdit is { } e && session.Document.FindShape(e.HostId)?.Shape is { } host && IsInside(host, x, y, inset: false)) return CursorKind.Text;
            if (HitTest(x, y) is TextFrame or TableShape && IsInside(HitTest(x, y)!, x, y, inset: true)) return CursorKind.Text;
        }
        return HandleAt(x, y) switch
        {
            Handle.TopLeft or Handle.BottomRight => CursorKind.SizeNWSE,
            Handle.TopRight or Handle.BottomLeft => CursorKind.SizeNESW,
            Handle.Top or Handle.Bottom => CursorKind.SizeNS,
            Handle.Left or Handle.Right => CursorKind.SizeWE,
            Handle.Rotate => CursorKind.Rotate,
            _ => HitTest(x, y) is null ? CursorKind.Arrow : CursorKind.Move,
        };
    }

    // ------------------------------------------------------------------ operations

    void Capture()
    {
        original = session.SelectedShapes.ToDictionary(s => s.Id, s => (s.Bounds, s.Rotation));
        originalCrop = CroppedPicture()?.Crop ?? default;
        originalUnion = EmuRect.Union(original.Values.Select(v => v.Bounds));
    }

    /// <summary>The picture being cropped, when crop mode is on and it is the only selected object.</summary>
    PictureFrame? CroppedPicture() =>
        session.CroppingPicture is { } id && session.SelectedShapes is [PictureFrame p] && p.Id == id ? p : null;

    void Apply(Dictionary<ObjectId, EmuRect> bounds, string description)
    {
        if (bounds.All(kv => session.Document.FindShape(kv.Key)!.Value.Shape.Bounds == kv.Value)) return;
        session.Execute(new SetBoundsCommand(session.Document, bounds, description));
    }

    /// <summary>New union rectangle while dragging a handle. Shift on a corner keeps the proportions.</summary>
    EmuRect ResizedUnion(Emu x, Emu y, PointerModifiers mods)
    {
        var b = originalUnion;
        var (px, py) = (page.ToPageX(x).Value, page.ToPageY(y).Value);
        double rot = original.Count == 1 ? original.Values.First().Rotation : 0;
        if (rot != 0) (px, py) = UnrotateRaw(px, py, b.CenterX.Value, b.CenterY.Value, rot);
        long l = b.X.Value, t = b.Y.Value, r = b.Right.Value, bt = b.Bottom.Value;
        bool left = handle is Handle.TopLeft or Handle.Left or Handle.BottomLeft;
        bool right = handle is Handle.TopRight or Handle.Right or Handle.BottomRight;
        bool top = handle is Handle.TopLeft or Handle.Top or Handle.TopRight;
        bool bottom = handle is Handle.BottomLeft or Handle.Bottom or Handle.BottomRight;
        if (left) l = Math.Min(px, r - 1); if (right) r = Math.Max(px, l + 1);
        if (top) t = Math.Min(py, bt - 1); if (bottom) bt = Math.Max(py, t + 1);
        if ((mods & PointerModifiers.Shift) != 0 && (left || right) && (top || bottom) && b.Width.Value > 0 && b.Height.Value > 0)
        {
            double ratio = b.Width.Value / (double)b.Height.Value;
            long w = r - l, h = bt - t;
            if (w / (double)h > ratio) w = (long)Math.Round(h * ratio); else h = (long)Math.Round(w / ratio);
            if (left) l = r - w; else r = l + w;
            if (top) t = bt - h; else bt = t + h;
        }
        var result = new EmuRect(new(l), new(t), new(r - l), new(bt - t));
        if (rot != 0)
        {
            // Keep the opposite handle where it is on the page: the centre moved, so the rotation pivot moved.
            var (ax, ay) = AnchorOf(b);
            var (wx0, wy0) = RotatePoint(ax, ay, b.CenterX.Value, b.CenterY.Value, rot);
            var (ax1, ay1) = AnchorOf(result);
            var (wx1, wy1) = RotatePoint(ax1, ay1, result.CenterX.Value, result.CenterY.Value, rot);
            result = result.Offset(new((long)Math.Round(wx0 - wx1)), new((long)Math.Round(wy0 - wy1)));
        }
        else if ((mods & PointerModifiers.Alt) == 0)
        {
            var (sx, sy) = Snap(result, edges: false, movingLeft: left, movingTop: top);
            if (left) result = result with { X = result.X + new Emu(sx), Width = result.Width - new Emu(sx) };
            else if (right) result = result with { Width = result.Width + new Emu(sx) };
            if (top) result = result with { Y = result.Y + new Emu(sy), Height = result.Height - new Emu(sy) };
            else if (bottom) result = result with { Height = result.Height + new Emu(sy) };
        }
        return result;

        (long, long) AnchorOf(EmuRect r) => (
            left ? r.Right.Value : right ? r.X.Value : r.CenterX.Value,
            top ? r.Bottom.Value : bottom ? r.Y.Value : r.CenterY.Value);
    }

    /// <summary>Scales every original bounds from one union rectangle to another (resizing several objects together).</summary>
    Dictionary<ObjectId, EmuRect> MapBounds(EmuRect from, EmuRect to)
    {
        double sx = from.Width.Value == 0 ? 1 : to.Width.Value / (double)from.Width.Value;
        double sy = from.Height.Value == 0 ? 1 : to.Height.Value / (double)from.Height.Value;
        return original.ToDictionary(kv => kv.Key, kv =>
        {
            var b = kv.Value.Bounds;
            return new EmuRect(
                new(to.X.Value + (long)Math.Round((b.X.Value - from.X.Value) * sx)),
                new(to.Y.Value + (long)Math.Round((b.Y.Value - from.Y.Value) * sy)),
                new(Math.Max(1, (long)Math.Round(b.Width.Value * sx))), new(Math.Max(1, (long)Math.Round(b.Height.Value * sy))));
        });
    }

    void Rotate(Emu x, Emu y, PointerModifiers mods)
    {
        var (id, (b, _)) = original.First();
        double cx = b.CenterX.Value, cy = b.CenterY.Value;
        double angle = Math.Atan2(page.ToPageX(x).Value - cx, -(page.ToPageY(y).Value - cy)) * 180 / Math.PI;
        if ((mods & PointerModifiers.Shift) != 0) angle = Math.Round(angle / 15) * 15;
        angle = (angle % 360 + 360) % 360;
        session.Execute(new SetShapePropertyCommand<double>([id], "סיבוב", s => s.Rotation, (s, v) => s.Rotation = v, _ => angle, mergeable: true));
        Cursor = CursorKind.Rotate;
    }

    void CreateObject(EmuRect band)
    {
        var local = band.Offset(-page.X, -page.Y);
        // A click without a drag creates an object of default size at the click point.
        if (local.Width < Px(DragThresholdPx * 2) || local.Height < Px(DragThresholdPx * 2))
            local = session.Tool switch
            {
                EditorTool.TextBox => new EmuRect(local.X, local.Y, Emu.FromCentimeters(6), Emu.FromCentimeters(2)),
                EditorTool.VerticalTextBox => new EmuRect(local.X, local.Y, Emu.FromCentimeters(2), Emu.FromCentimeters(6)),
                _ => new EmuRect(local.X, local.Y, Emu.FromCentimeters(3), Emu.FromCentimeters(3)),
            };
        Shape shape = session.Tool switch
        {
            EditorTool.TextBox => EditorActions.InsertTextBox(session, local),
            EditorTool.VerticalTextBox => EditorActions.InsertTextBox(session, local, vertical: true),
            EditorTool.Shape => EditorActions.InsertShape(session, local, session.ShapePreset),
            _ => EditorActions.InsertPicturePlaceholder(session, local),
        };
        session.Tool = EditorTool.Select;
        session.Select(shape.Id);
        // A new text box is ready for typing, as in Publisher.
        if (shape is TextFrame tf) TextEditor.Begin(session, tf);
    }

    /// <summary>True if the point is inside the shape; with <paramref name="inset"/>, inside its border band.</summary>
    bool IsInside(Shape s, Emu x, Emu y, bool inset)
    {
        var (lx, ly) = Unrotate(s, page.ToPageX(x), page.ToPageY(y));
        var b = s.Bounds;
        long d = 0;
        if (inset)
        {
            // The band never covers text: it is at most the frame's inner margin (but at least 3 px, to stay grabbable).
            d = Px(TextBorderPx).Value;
            if (s is TextFrame t)
                d = Math.Min(d, Math.Max(Px(3).Value, new[] { t.MarginLeft, t.MarginRight, t.MarginTop, t.MarginBottom }.Min(m => m.Value)));
            d = Math.Min(d, Math.Min(b.Width.Value, b.Height.Value) / 4);
        }
        return lx.Value >= b.X.Value + d && lx.Value <= b.Right.Value - d && ly.Value >= b.Y.Value + d && ly.Value <= b.Bottom.Value - d;
    }

    /// <summary>The visible table cell under a canvas point.</summary>
    (int Row, int Col)? CellUnder(TableShape t, Emu x, Emu y)
    {
        var (lx, ly) = Unrotate(t, page.ToPageX(x), page.ToPageY(y));
        return TableActions.CellAt(t, lx, ly);
    }

    /// <summary>Puts the caret at the point (Shift extends; double-click selects a word, triple-click a paragraph).</summary>
    void PlaceCaret(Shape host, Emu x, Emu y, PointerModifiers mods, int clickCount)
    {
        var e = session.TextEdit!;
        var pos = session.TextGeometry?.HitTest(e.StoryId, host.Id, page.ToPageX(x), page.ToPageY(y));
        if (pos is { } p)
        {
            if (clickCount == 2) TextEditor.SelectWord(session, p);
            else if (clickCount >= 3) TextEditor.SelectParagraph(session, p);
            else TextEditor.MoveTo(session, p, extend: (mods & PointerModifiers.Shift) != 0);
        }
        mode = clickCount >= 2 ? Mode.Idle : Mode.SelectingText;
        Cursor = CursorKind.Text;
    }

    /// <summary>
    /// Snaps a rectangle being moved (edges and centre) or resized (moving edges only) to page edges, margins
    /// and other objects on the page. Returns the correction to add and records the lines for display.
    /// </summary>
    (long Dx, long Dy) Snap(EmuRect r, bool edges, bool movingLeft = true, bool movingTop = true)
    {
        var lines = new List<SnapLine>();
        long tol = Px(SnapDistancePx).Value;
        var xs = new List<long>(); var ys = new List<long>();
        var pg = session.ActiveSurface;
        if (session.View.SnapToGuides)
        {
            var mb = session.MarginBox(session.ActivePageIndex);
            xs.AddRange([0, Layout.PageWidth.Value, mb.X.Value, mb.Right.Value, Layout.PageWidth.Value / 2]);
            ys.AddRange([0, Layout.PageHeight.Value, mb.Y.Value, mb.Bottom.Value, Layout.PageHeight.Value / 2]);
            var g = session.Document.Guides;
            xs.AddRange(PageTools.GridLines(mb.X, mb.Width, g.Columns, g.ColumnGap).Select(e => e.Value));
            ys.AddRange(PageTools.GridLines(mb.Y, mb.Height, g.Rows, g.RowGap).Select(e => e.Value));
        }
        if (session.View.SnapToObjects)
            foreach (var s in pg.Shapes.Where(s => !original.ContainsKey(s.Id)))
            {
                xs.AddRange([s.Bounds.X.Value, s.Bounds.Right.Value, s.Bounds.CenterX.Value]);
                ys.AddRange([s.Bounds.Y.Value, s.Bounds.Bottom.Value, s.Bounds.CenterY.Value]);
            }
        long[] mx = edges ? [r.X.Value, r.Right.Value, r.CenterX.Value] : [movingLeft ? r.X.Value : r.Right.Value];
        long[] my = edges ? [r.Y.Value, r.Bottom.Value, r.CenterY.Value] : [movingTop ? r.Y.Value : r.Bottom.Value];
        long dx = Best(mx, xs, tol), dy = Best(my, ys, tol);
        if (dx != long.MaxValue) lines.AddRange(mx.Where(v => xs.Contains(v + dx)).Select(v => new SnapLine(true, new(v + dx), page.PageIndex)));
        else dx = 0;
        if (dy != long.MaxValue) lines.AddRange(my.Where(v => ys.Contains(v + dy)).Select(v => new SnapLine(false, new(v + dy), page.PageIndex)));
        else dy = 0;
        SnapLines = lines;
        return (dx, dy);

        static long Best(long[] moving, List<long> targets, long tol)
        {
            long best = long.MaxValue;
            foreach (var m in moving)
                foreach (var t in targets)
                    if (Math.Abs(t - m) <= tol && Math.Abs(t - m) < Math.Abs(best)) best = t - m;
            return best;
        }
    }

    // ------------------------------------------------------------------ helpers

    static ObjectId? TextStoryOf(Shape s) => s switch
    {
        TextFrame t => (ObjectId?)t.StoryId,
        AutoShape { StoryId: { } id } => id,
        _ => null,
    };

    static (Emu X, Emu Y) Unrotate(Shape s, Emu x, Emu y)
    {
        if (s.Rotation == 0) return (x, y);
        var (ux, uy) = UnrotateRaw(x.Value, y.Value, s.Bounds.CenterX.Value, s.Bounds.CenterY.Value, s.Rotation);
        return (new(ux), new(uy));
    }

    static (long, long) UnrotateRaw(long x, long y, long cx, long cy, double degrees)
    {
        var (rx, ry) = RotatePoint(x, y, cx, cy, -degrees);
        return ((long)Math.Round(rx), (long)Math.Round(ry));
    }

    /// <summary>Rotates a point clockwise (y down) around a centre.</summary>
    public static (double X, double Y) RotatePoint(double x, double y, double cx, double cy, double degrees)
    {
        double a = degrees * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
        double dx = x - cx, dy = y - cy;
        return (cx + dx * c - dy * s, cy + dx * s + dy * c);
    }
}
