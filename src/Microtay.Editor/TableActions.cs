using Microtay.Document;
using Microtay.History;

namespace Microtay.Editor;

/// <summary>A rectangular range of cells (inclusive), in logical row/column indices.</summary>
public readonly record struct CellRange(int Row0, int Col0, int Row1, int Col1)
{
    public static CellRange Of(int r, int c) => new(r, c, r, c);
    public CellRange Normalized => new(Math.Min(Row0, Row1), Math.Min(Col0, Col1), Math.Max(Row0, Row1), Math.Max(Col0, Col1));
    public bool Contains(int r, int c) { var n = Normalized; return r >= n.Row0 && r <= n.Row1 && c >= n.Col0 && c <= n.Col1; }
    public bool IsSingle => Row0 == Row1 && Col0 == Col1;
}

/// <summary>
/// Tables: insert, rows and columns, merge and split, cell alignment and fill, and moving between cells.
/// Column 0 is the start column: the right-most one in a right-to-left table.
/// </summary>
public static class TableActions
{
    public static readonly Emu DefaultRowHeight = Emu.FromCentimeters(0.8);

    static Story NewCellStory(Publication doc, ObjectId? id = null)
    {
        var story = new Story(id ?? doc.Ids.Next());
        story.Paragraphs.Add(new Paragraph(new ParagraphFormat { Direction = doc.DefaultDirection }) { Runs = { new TextRun("", EditorActions.DefaultCharacterFormat(doc)) } });
        return story;
    }

    /// <summary>Inserts a table across the margin box of the active page, centred vertically.</summary>
    public static TableShape Insert(EditorSession s, int rows, int cols)
    {
        rows = Math.Clamp(rows, 1, 100); cols = Math.Clamp(cols, 1, 50);
        var doc = s.Document;
        var box = s.MarginBox(s.ActivePageIndex);
        var height = new Emu(DefaultRowHeight.Value * rows);
        var y = new Emu(box.Y.Value + Math.Max(0, (box.Height.Value - height.Value) / 2));
        var t = new TableShape(doc.Ids.Next(), new EmuRect(box.X, y, box.Width, height)) { RightToLeft = doc.DefaultDirection == TextDirection.RightToLeft };
        var stories = new List<Story>();
        for (int c = 0; c < cols; c++) t.ColumnWidths.Add(new Emu(box.Width.Value / cols));
        for (int r = 0; r < rows; r++)
        {
            t.RowHeights.Add(DefaultRowHeight);
            var row = new List<TableCell>();
            for (int c = 0; c < cols; c++) { var st = NewCellStory(doc); stories.Add(st); row.Add(new TableCell(st.Id)); }
            t.Cells.Add(row);
        }
        using (s.History.BeginTransaction("הוספת טבלה"))
        {
            s.Execute(new AddStoriesCommand(stories));
            s.Execute(new AddShapeCommand(s.ActiveSurface.Shapes, t));
        }
        s.Select(t.Id);
        return t;
    }

    /// <summary>Row and column of the cell whose story this is.</summary>
    public static (int Row, int Col)? Find(TableShape t, ObjectId storyId)
    {
        for (int r = 0; r < t.Cells.Count; r++)
            for (int c = 0; c < t.Cells[r].Count; c++)
                if (t.Cells[r][c].StoryId == storyId) return (r, c);
        return null;
    }

    /// <summary>Column x-edges and row y-edges in page coordinates, scaled to the table's bounds. xs runs from the start column.</summary>
    public static (long[] Xs, long[] Ys) Grid(TableShape t)
    {
        long sw = Math.Max(1, t.ColumnWidths.Sum(w => w.Value)), sh = Math.Max(1, t.RowHeights.Sum(h => h.Value));
        var xs = new long[t.ColumnWidths.Count + 1];
        var ys = new long[t.RowHeights.Count + 1];
        long acc = 0;
        for (int i = 0; i < t.ColumnWidths.Count; i++) { acc += t.ColumnWidths[i].Value; xs[i + 1] = acc * t.Bounds.Width.Value / sw; }
        acc = 0;
        for (int i = 0; i < t.RowHeights.Count; i++) { acc += t.RowHeights[i].Value; ys[i + 1] = acc * t.Bounds.Height.Value / sh; }
        return (xs, ys);
    }

    /// <summary>Rectangle of a cell (with its spans) in page coordinates, unrotated.</summary>
    public static EmuRect CellRect(TableShape t, int row, int col)
    {
        var (xs, ys) = Grid(t);
        var cell = t.Cells[row][col];
        long x0 = xs[col], x1 = xs[Math.Min(col + cell.ColumnSpan, xs.Length - 1)];
        if (t.RightToLeft) (x0, x1) = (xs[^1] - x1, xs[^1] - x0);
        long y0 = ys[row], y1 = ys[Math.Min(row + cell.RowSpan, ys.Length - 1)];
        return new EmuRect(new(t.Bounds.X.Value + x0), new(t.Bounds.Y.Value + y0), new(x1 - x0), new(y1 - y0));
    }

    /// <summary>The visible (not covered) cell under a point given in the table's unrotated page coordinates.</summary>
    public static (int Row, int Col)? CellAt(TableShape t, Emu x, Emu y)
    {
        for (int r = 0; r < t.Cells.Count; r++)
            for (int c = 0; c < t.Cells[r].Count; c++)
                if (!t.Cells[r][c].Covered && CellRect(t, r, c).Contains(x, y)) return (r, c);
        return null;
    }

    /// <summary>The visible cell that covers (row, col).</summary>
    public static (int Row, int Col) Owner(TableShape t, int row, int col)
    {
        for (int r = row; r >= 0; r--)
            for (int c = col; c >= 0; c--)
            {
                var cell = t.Cells[r][c];
                if (!cell.Covered && r + cell.RowSpan > row && c + cell.ColumnSpan > col) return (r, c);
            }
        return (row, col);
    }

    // ------------------------------------------------------------------ context: which table and cells

    /// <summary>The table being worked on: selected alone, or holding the text being edited.</summary>
    public static TableShape? Current(EditorSession s) =>
        s.SelectedShapes is [TableShape t] ? t : null;

    /// <summary>The cell range commands act on: the selected range, else the cell with the caret, else the first cell.</summary>
    public static CellRange Range(EditorSession s, TableShape t)
    {
        if (s.TableSelection is { } sel && sel.TableId == t.Id) return sel.Range.Normalized;
        if (s.TextEdit is { } e && Find(t, e.StoryId) is { } rc) return CellRange.Of(rc.Row, rc.Col);
        return CellRange.Of(0, 0);
    }

    static void Edit(EditorSession s, TableShape t, string description, Action<TableShape, Publication> change)
    {
        s.Execute(new TableEditCommand(t.Id, description, change));
    }

    /// <summary>Ends text editing in a cell whose story is about to disappear, and clears the cell range.</summary>
    static void Leave(EditorSession s)
    {
        s.TableSelection = null;
        if (s.TextEdit is not null) TextEditor.End(s);
    }

    // ------------------------------------------------------------------ rows and columns

    public static bool InsertRow(EditorSession s, bool below)
    {
        if (Current(s) is not { } t) return false;
        var range = Range(s, t);
        int at = below ? range.Row1 + 1 : range.Row0;
        var refRow = Math.Clamp(below ? range.Row1 : range.Row0, 0, t.RowHeights.Count - 1);
        Edit(s, t, below ? "הוספת שורה מתחת" : "הוספת שורה מעל", (tb, doc) =>
        {
            var h = tb.RowHeights[refRow];
            // Merged cells that span the insertion point grow instead of getting a new cell.
            var row = new List<TableCell>();
            for (int c = 0; c < tb.ColumnWidths.Count; c++)
            {
                var st = NewCellStory(doc); doc.Stories.Add(st.Id, st);
                var cell = new TableCell(st.Id);
                if (at > 0 && at < tb.Cells.Count)
                {
                    var (orow, ocol) = Owner(tb, at, c);
                    if (orow < at) { cell.Covered = true; if (ocol == c) tb.Cells[orow][ocol].RowSpan++; }
                }
                row.Add(cell);
            }
            tb.Cells.Insert(at, row);
            tb.RowHeights.Insert(at, h);
            tb.Bounds = new EmuRect(tb.Bounds.X, tb.Bounds.Y, tb.Bounds.Width, tb.Bounds.Height + ScaledHeight(tb, h));
        });
        return true;
    }

    /// <summary>A model row height expressed in page units (rows are scaled to the bounds).</summary>
    static Emu ScaledHeight(TableShape t, Emu h)
    {
        long sum = t.RowHeights.Sum(x => x.Value) - h.Value;
        return sum <= 0 ? h : new(h.Value * t.Bounds.Height.Value / sum);
    }

    static Emu ScaledWidth(TableShape t, Emu w)
    {
        long sum = t.ColumnWidths.Sum(x => x.Value) - w.Value;
        return sum <= 0 ? w : new(w.Value * t.Bounds.Width.Value / sum);
    }

    /// <summary>Inserts a column on the given screen side of the current cells (left/right are physical; in a right-to-left table "left" is after).</summary>
    public static bool InsertColumn(EditorSession s, bool left)
    {
        if (Current(s) is not { } t) return false;
        var range = Range(s, t);
        bool after = left == t.RightToLeft;
        int at = after ? range.Col1 + 1 : range.Col0;
        int refCol = Math.Clamp(after ? range.Col1 : range.Col0, 0, t.ColumnWidths.Count - 1);
        Edit(s, t, left ? "הוספת עמודה משמאל" : "הוספת עמודה מימין", (tb, doc) =>
        {
            var w = tb.ColumnWidths[refCol];
            for (int r = 0; r < tb.Cells.Count; r++)
            {
                var st = NewCellStory(doc); doc.Stories.Add(st.Id, st);
                var cell = new TableCell(st.Id);
                if (at > 0 && at < tb.ColumnWidths.Count)
                {
                    var (orow, ocol) = Owner(tb, r, at);
                    if (ocol < at) { cell.Covered = true; if (orow == r) tb.Cells[orow][ocol].ColumnSpan++; }
                }
                tb.Cells[r].Insert(at, cell);
            }
            tb.ColumnWidths.Insert(at, w);
            var added = ScaledWidth(tb, w);
            // The table grows on its end side: leftwards in a right-to-left table.
            tb.Bounds = tb.RightToLeft
                ? new EmuRect(tb.Bounds.X - added, tb.Bounds.Y, tb.Bounds.Width + added, tb.Bounds.Height)
                : new EmuRect(tb.Bounds.X, tb.Bounds.Y, tb.Bounds.Width + added, tb.Bounds.Height);
        });
        return true;
    }

    public static bool DeleteRows(EditorSession s)
    {
        if (Current(s) is not { } t) return false;
        var range = Range(s, t);
        if (range.Row1 - range.Row0 + 1 >= t.RowHeights.Count) return DeleteTable(s);
        Leave(s);
        Edit(s, t, "מחיקת שורות", (tb, doc) =>
        {
            for (int r = range.Row1; r >= range.Row0; r--) RemoveRow(tb, doc, r);
        });
        return true;
    }

    public static bool DeleteColumns(EditorSession s)
    {
        if (Current(s) is not { } t) return false;
        var range = Range(s, t);
        if (range.Col1 - range.Col0 + 1 >= t.ColumnWidths.Count) return DeleteTable(s);
        Leave(s);
        Edit(s, t, "מחיקת עמודות", (tb, doc) =>
        {
            for (int c = range.Col1; c >= range.Col0; c--) RemoveColumn(tb, doc, c);
        });
        return true;
    }

    static void RemoveRow(TableShape t, Publication doc, int row)
    {
        for (int c = 0; c < t.ColumnWidths.Count; c++)
        {
            var cell = t.Cells[row][c];
            if (cell.Covered)
            {
                var (orow, ocol) = Owner(t, row, c);
                if (orow < row && ocol == c) t.Cells[orow][ocol].RowSpan--;
            }
            else if (cell.RowSpan > 1 && row + 1 < t.Cells.Count)
            {
                // The cell below takes over the merged area (and keeps this cell's text).
                var below = t.Cells[row + 1][c];
                doc.Stories.Remove(below.StoryId);
                var moved = new TableCell(cell.StoryId) { RowSpan = cell.RowSpan - 1, ColumnSpan = cell.ColumnSpan, Fill = cell.Fill, VerticalAlignment = cell.VerticalAlignment };
                t.Cells[row + 1][c] = moved;
                continue;
            }
            doc.Stories.Remove(cell.StoryId);
        }
        var h = PageHeight(t, row);
        t.Cells.RemoveAt(row);
        t.RowHeights.RemoveAt(row);
        t.Bounds = new EmuRect(t.Bounds.X, t.Bounds.Y, t.Bounds.Width, t.Bounds.Height - h);
    }

    static void RemoveColumn(TableShape t, Publication doc, int col)
    {
        for (int r = 0; r < t.Cells.Count; r++)
        {
            var cell = t.Cells[r][col];
            if (cell.Covered)
            {
                var (orow, ocol) = Owner(t, r, col);
                if (ocol < col && orow == r) t.Cells[orow][ocol].ColumnSpan--;
            }
            else if (cell.ColumnSpan > 1 && col + 1 < t.ColumnWidths.Count)
            {
                var next = t.Cells[r][col + 1];
                doc.Stories.Remove(next.StoryId);
                t.Cells[r][col + 1] = new TableCell(cell.StoryId) { RowSpan = cell.RowSpan, ColumnSpan = cell.ColumnSpan - 1, Fill = cell.Fill, VerticalAlignment = cell.VerticalAlignment };
                continue;
            }
            doc.Stories.Remove(cell.StoryId);
        }
        var w = PageWidth(t, col);
        foreach (var row in t.Cells) row.RemoveAt(col);
        t.ColumnWidths.RemoveAt(col);
        t.Bounds = t.RightToLeft
            ? new EmuRect(t.Bounds.X + w, t.Bounds.Y, t.Bounds.Width - w, t.Bounds.Height)
            : new EmuRect(t.Bounds.X, t.Bounds.Y, t.Bounds.Width - w, t.Bounds.Height);
    }

    static Emu PageHeight(TableShape t, int row) { var (_, ys) = Grid(t); return new(ys[row + 1] - ys[row]); }
    static Emu PageWidth(TableShape t, int col) { var (xs, _) = Grid(t); return new(xs[col + 1] - xs[col]); }

    public static bool DeleteTable(EditorSession s)
    {
        if (Current(s) is not { } t) return false;
        Leave(s);
        return EditorActions.DeleteSelection(s);
    }

    // ------------------------------------------------------------------ merge and split

    public static bool CanMerge(EditorSession s) => Current(s) is { } t && !Range(s, t).IsSingle;

    /// <summary>Merges the selected range into its first cell; the other cells' text is appended as paragraphs.</summary>
    public static bool Merge(EditorSession s)
    {
        if (Current(s) is not { } t) return false;
        var range = Range(s, t);
        if (range.IsSingle) return false;
        // Grow the range to whole merged cells.
        int r0 = range.Row0, c0 = range.Col0, r1 = range.Row1, c1 = range.Col1;
        for (int r = r0; r <= r1; r++)
            for (int c = c0; c <= c1; c++)
            {
                var (or, oc) = Owner(t, r, c);
                var o = t.Cells[or][oc];
                r0 = Math.Min(r0, or); c0 = Math.Min(c0, oc);
                r1 = Math.Max(r1, or + o.RowSpan - 1); c1 = Math.Max(c1, oc + o.ColumnSpan - 1);
            }
        Leave(s);
        var target = t.Cells[r0][c0];
        var others = new List<ObjectId>();
        for (int r = r0; r <= r1; r++)
            for (int c = c0; c <= c1; c++)
                if ((r, c) != (r0, c0) && !t.Cells[r][c].Covered) others.Add(t.Cells[r][c].StoryId);
        using (s.History.BeginTransaction("מיזוג תאים"))
        {
            // Text of the merged cells is kept, appended to the first cell.
            var texts = others.Where(s.Document.Stories.ContainsKey).Select(id => s.Document.Stories[id])
                .Where(st => st.PlainText.Length > 0).SelectMany(st => st.Paragraphs.Select(ShapeOps.CloneParagraph)).ToList();
            if (texts.Count > 0)
                s.Execute(new StoryEditCommand(target.StoryId, "מיזוג תאים", st =>
                {
                    if (st.PlainText.Length == 0) st.Paragraphs.Clear();
                    st.Paragraphs.AddRange(texts);
                }));
            Edit(s, t, "מיזוג תאים", (tb, doc) =>
            {
                for (int r = r0; r <= r1; r++)
                    for (int c = c0; c <= c1; c++)
                    {
                        if ((r, c) == (r0, c0)) continue;
                        var cell = tb.Cells[r][c];
                        cell.Covered = true; cell.RowSpan = 1; cell.ColumnSpan = 1;
                        // Its text moved to the merged cell; an empty story stays, ready for a later split.
                        doc.Stories[cell.StoryId] = NewCellStory(doc, cell.StoryId);
                    }
                target.RowSpan = r1 - r0 + 1;
                target.ColumnSpan = c1 - c0 + 1;
            });
        }
        return true;
    }

    public static bool CanSplit(EditorSession s) =>
        Current(s) is { } t && Range(s, t) is var r && t.Cells[r.Row0][r.Col0] is { } c && (c.RowSpan > 1 || c.ColumnSpan > 1);

    /// <summary>Splits a merged cell back into single cells (the text stays in the first one).</summary>
    public static bool Split(EditorSession s)
    {
        if (!CanSplit(s)) return false;
        var t = Current(s)!;
        var range = Range(s, t);
        var (r0, c0) = Owner(t, range.Row0, range.Col0);
        Edit(s, t, "פיצול תא", (tb, doc) =>
        {
            var cell = tb.Cells[r0][c0];
            for (int r = r0; r < r0 + cell.RowSpan; r++)
                for (int c = c0; c < c0 + cell.ColumnSpan; c++)
                {
                    if ((r, c) == (r0, c0)) continue;
                    var covered = tb.Cells[r][c];
                    covered.Covered = false;
                    // A covered cell keeps its (empty) story, so the cell is ready for text.
                    if (!doc.Stories.ContainsKey(covered.StoryId))
                    {
                        var st = NewCellStory(doc);
                        doc.Stories.Add(st.Id, st);
                        tb.Cells[r][c] = new TableCell(st.Id) { Fill = covered.Fill, VerticalAlignment = covered.VerticalAlignment };
                    }
                }
            cell.RowSpan = 1; cell.ColumnSpan = 1;
        });
        s.TableSelection = null;
        return true;
    }

    // ------------------------------------------------------------------ cell formatting

    /// <summary>Sets vertical alignment of the current cells and the physical horizontal alignment of their text.</summary>
    public static bool AlignCells(EditorSession s, VerticalTextAlignment v, EditorActions.PhysicalAlignment h)
    {
        if (Current(s) is not { } t) return false;
        var range = Range(s, t);
        var cells = Cells(t, range).ToList();
        using (s.History.BeginTransaction("יישור תאים"))
        {
            Edit(s, t, "יישור תאים", (tb, doc) => { foreach (var c in cells) c.VerticalAlignment = v; });
            var paras = cells.Where(c => s.Document.Stories.ContainsKey(c.StoryId)).SelectMany(c => s.Document.Stories[c.StoryId].Paragraphs).ToList();
            s.Execute(new SetParagraphFormatsCommand(paras.ToDictionary(p => p,
                p => p.Format with { Alignment = EditorActions.ToLogical(h, EditorActions.IsRtl(p, s.Document)) }), "יישור תאים"));
        }
        return true;
    }

    /// <summary>True if every current cell has this alignment (for the toggle buttons).</summary>
    public static bool IsAligned(EditorSession s, VerticalTextAlignment v, EditorActions.PhysicalAlignment h)
    {
        if (Current(s) is not { } t) return false;
        var cells = Cells(t, Range(s, t)).ToList();
        return cells.Count > 0 && cells.All(c => c.VerticalAlignment == v && s.Document.Stories.TryGetValue(c.StoryId, out var st)
            && st.Paragraphs.All(p => EditorActions.ToPhysical(p.Format.Alignment, EditorActions.IsRtl(p, s.Document)) == h));
    }

    public static bool FillCells(EditorSession s, Fill fill)
    {
        if (Current(s) is not { } t) return false;
        var cells = Cells(t, Range(s, t)).ToList();
        Edit(s, t, "מילוי תאים", (tb, doc) => { foreach (var c in cells) c.Fill = fill; });
        return true;
    }

    static IEnumerable<TableCell> Cells(TableShape t, CellRange range)
    {
        var n = range.Normalized;
        for (int r = n.Row0; r <= n.Row1 && r < t.Cells.Count; r++)
            for (int c = n.Col0; c <= n.Col1 && c < t.Cells[r].Count; c++)
                if (!t.Cells[r][c].Covered) yield return t.Cells[r][c];
    }

    // ------------------------------------------------------------------ moving between cells

    /// <summary>Starts editing a cell's text.</summary>
    public static bool EditCell(EditorSession s, TableShape t, int row, int col, TextPosition? at = null)
    {
        var (r, c) = Owner(t, row, col);
        s.TableSelection = null;
        return TextEditor.Begin(s, t, t.Cells[r][c].StoryId, at);
    }

    /// <summary>Tab / Shift+Tab: next or previous cell in reading order; Tab in the last cell adds a row (as in Publisher).</summary>
    public static bool NextCell(EditorSession s, bool backwards)
    {
        if (s.TextEdit is not { } e || s.Document.FindShape(e.HostId)?.Shape is not TableShape t || Find(t, e.StoryId) is not { } rc) return false;
        var order = new List<(int, int)>();
        for (int r = 0; r < t.Cells.Count; r++)
            for (int c = 0; c < t.Cells[r].Count; c++)
                if (!t.Cells[r][c].Covered) order.Add((r, c));
        int i = order.IndexOf(rc) + (backwards ? -1 : 1);
        if (i < 0) return true;
        if (i >= order.Count)
        {
            InsertRow(s, below: true);
            t = (TableShape)s.Document.FindShape(t.Id)!.Value.Shape;
            return EditCell(s, t, t.Cells.Count - 1, 0, StoryText.Start);
        }
        var (nr, nc) = order[i];
        var story = s.Document.Stories[t.Cells[nr][nc].StoryId];
        // Like Publisher, the next cell's text is selected.
        EditCell(s, t, nr, nc, StoryText.End(story));
        TextEditor.Select(s, StoryText.Start, StoryText.End(story));
        return true;
    }
}

/// <summary>A range of selected cells in one table (Shift+click while editing a cell).</summary>
public sealed record TableCellSelection(ObjectId TableId, CellRange Range);
