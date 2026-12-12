using Microtay.Document;
using Microtay.Editor;
using Microtay.Editor.Commands;
using Microtay.History;
using Microtay.IO.Native;
using Microtay.Rendering;
using SkiaSharp;

namespace Microtay.Tests;

public class TableTests
{
    static (EditorSession S, CanvasInteraction I, PagePlacement P, TableShape T) Table(int rows = 3, int cols = 3)
    {
        var (s, i, p) = Ed.Session();
        s.TextGeometry = new TextGeometry(new PageRenderer(s.Document), s);
        var t = TableActions.Insert(s, rows, cols);
        return (s, i, p, t);
    }

    static string Text(EditorSession s, TableShape t, int r, int c) => s.Document.Stories[t.Cells[r][c].StoryId].PlainText;

    static void Type(EditorSession s, TableShape t, int r, int c, string text)
    {
        TableActions.EditCell(s, t, r, c);
        TextEditor.Type(s, text);
    }

    [Fact]
    public void InsertCreatesAGridOfCellsWithTheirOwnStories()
    {
        var (s, _, _, t) = Table(2, 4);
        Assert.Equal(2, t.RowHeights.Count);
        Assert.Equal(4, t.ColumnWidths.Count);
        Assert.True(t.RightToLeft); // Hebrew publication
        Assert.Equal(8, t.Cells.SelectMany(r => r).Select(c => c.StoryId).Distinct().Count(s.Document.Stories.ContainsKey));
        Assert.InRange(t.Bounds.Width.Value - (s.MarginBox(0).Width.Value), -10L, 10L);
        Assert.Equal([t.Id], s.Selection);
        s.History.Undo();
        Assert.Empty(s.ActivePage.Shapes);
        Assert.Empty(s.Document.Stories);
    }

    [Fact]
    public void FirstColumnIsOnTheRightInARightToLeftTable()
    {
        var (_, _, _, t) = Table();
        var first = TableActions.CellRect(t, 0, 0);
        var last = TableActions.CellRect(t, 0, 2);
        Assert.InRange(first.Right.Value - (t.Bounds.Right.Value), -10L, 10L);
        Assert.InRange(last.X.Value - (t.Bounds.X.Value), -10L, 10L);
        Assert.Equal((0, 0), TableActions.CellAt(t, first.CenterX, first.CenterY));
    }

    [Fact]
    public void GridIsScaledToTheTableBounds()
    {
        var (_, _, _, t) = Table(2, 2);
        t.Bounds = new EmuRect(t.Bounds.X, t.Bounds.Y, t.Bounds.Width, new Emu(t.Bounds.Height.Value * 2));
        Assert.InRange(TableActions.CellRect(t, 0, 0).Height.Value - t.Bounds.Height.Value / 2, -10L, 10L);
    }

    [Fact]
    public void TypingInACellAndTabMovesToTheNextCellAddingARowAtTheEnd()
    {
        var (s, _, _, t) = Table(2, 2);
        Type(s, t, 0, 0, "שם");
        Assert.Equal("שם", Text(s, t, 0, 0));
        Assert.True(TextEditor.Key(s, TextKey.Tab, shift: false, ctrl: false));
        Assert.Equal(t.Cells[0][1].StoryId, s.TextEdit!.StoryId);
        TextEditor.Key(s, TextKey.Tab, false, false);
        TextEditor.Key(s, TextKey.Tab, false, false);
        Assert.Equal(t.Cells[1][1].StoryId, s.TextEdit!.StoryId);
        TextEditor.Key(s, TextKey.Tab, false, false); // last cell: a new row
        Assert.Equal(3, t.Cells.Count);
        Assert.Equal(t.Cells[2][0].StoryId, s.TextEdit!.StoryId);
        TextEditor.Key(s, TextKey.Tab, shift: true, ctrl: false);
        Assert.Equal(t.Cells[1][1].StoryId, s.TextEdit!.StoryId);
    }

    [Fact]
    public void InsertRowAndColumnAreUndoable()
    {
        var (s, _, _, t) = Table(2, 2);
        Type(s, t, 0, 0, "א");
        var height = t.Bounds.Height; var x = t.Bounds.X; var width = t.Bounds.Width;
        Assert.True(TableActions.InsertRow(s, below: false));
        Assert.Equal(3, t.Cells.Count);
        Assert.Equal("א", Text(s, t, 1, 0)); // the new row is above
        Assert.True(t.Bounds.Height > height);

        Assert.True(TableActions.InsertColumn(s, left: true)); // RTL: left = after
        Assert.Equal(3, t.ColumnWidths.Count);
        Assert.Equal("א", Text(s, t, 1, 0));
        Assert.True(t.Bounds.X < x); // grows leftwards, the right edge stays
        Assert.InRange(t.Bounds.Right.Value - ((x + width).Value), -10L, 10L);

        s.History.Undo(); s.History.Undo();
        Assert.Equal(2, t.Cells.Count);
        Assert.Equal(2, t.ColumnWidths.Count);
        Assert.Equal(height, t.Bounds.Height);
        Assert.Equal(4, t.Cells.SelectMany(r => r).Count(c => s.Document.Stories.ContainsKey(c.StoryId)));
        Assert.Equal(4 + 0, s.Document.Stories.Count);
        s.History.Redo();
        Assert.Equal(3, t.Cells.Count);
        Assert.Equal(6, s.Document.Stories.Count);
    }

    [Fact]
    public void MergeKeepsTextAndSplitRestoresTheCells()
    {
        var (s, _, _, t) = Table(2, 3);
        Type(s, t, 0, 0, "ראשון");
        Type(s, t, 0, 1, "שני");
        s.TableSelection = new TableCellSelection(t.Id, new CellRange(0, 0, 1, 1));
        Assert.True(TableActions.CanMerge(s));
        Assert.True(TableActions.Merge(s));
        Assert.Equal(2, t.Cells[0][0].RowSpan);
        Assert.Equal(2, t.Cells[0][0].ColumnSpan);
        Assert.True(t.Cells[1][1].Covered);
        Assert.Equal("ראשון\nשני", Text(s, t, 0, 0).Replace("\r", ""));
        Assert.Equal(TableActions.CellRect(t, 0, 0).Width.Value, TableActions.CellRect(t, 0, 0).Width.Value);

        TableActions.EditCell(s, t, 0, 0);
        Assert.True(TableActions.CanSplit(s));
        Assert.True(TableActions.Split(s));
        Assert.False(t.Cells[1][1].Covered);
        Assert.Equal("", Text(s, t, 0, 1)); // the text stays in the first cell, not duplicated

        s.History.Undo(); // split
        s.History.Undo(); // merge
        Assert.Equal(1, t.Cells[0][0].ColumnSpan);
        Assert.Equal("ראשון", Text(s, t, 0, 0));
        Assert.Equal("שני", Text(s, t, 0, 1));
    }

    [Fact]
    public void DeletingARowThroughAMergedCellShrinksIt()
    {
        var (s, _, _, t) = Table(3, 2);
        s.Select(t.Id);
        s.TableSelection = new TableCellSelection(t.Id, new CellRange(0, 0, 2, 0));
        TableActions.Merge(s);
        Assert.Equal(3, t.Cells[0][0].RowSpan);
        TableActions.EditCell(s, t, 1, 1);
        Assert.True(TableActions.DeleteRows(s));
        Assert.Equal(2, t.Cells.Count);
        Assert.Equal(2, t.Cells[0][0].RowSpan);
        Assert.Null(s.TextEdit);
        s.Select(t.Id);
        s.TableSelection = null;
        // Deleting the merged cell's own row moves it down.
        s.TableSelection = new TableCellSelection(t.Id, CellRange.Of(0, 1));
        TableActions.DeleteRows(s);
        Assert.Single(t.Cells);
        Assert.False(t.Cells[0][0].Covered);
        Assert.Equal(1, t.Cells[0][0].RowSpan);
        Assert.All(t.Cells.SelectMany(r => r), c => Assert.True(s.Document.Stories.ContainsKey(c.StoryId)));
    }

    [Fact]
    public void DeletingAllRowsDeletesTheTable()
    {
        var (s, _, _, t) = Table(1, 2);
        TableActions.EditCell(s, t, 0, 0);
        Assert.True(TableActions.DeleteRows(s));
        Assert.Empty(s.ActivePage.Shapes);
    }

    [Fact]
    public void CellAlignmentSetsVerticalAndPhysicalHorizontalAlignment()
    {
        var (s, _, _, t) = Table(2, 2);
        TableActions.EditCell(s, t, 1, 1);
        Assert.True(TableActions.AlignCells(s, VerticalTextAlignment.Bottom, EditorActions.PhysicalAlignment.Left));
        Assert.Equal(VerticalTextAlignment.Bottom, t.Cells[1][1].VerticalAlignment);
        Assert.Equal(ParagraphAlignment.End, s.Document.Stories[t.Cells[1][1].StoryId].Paragraphs[0].Format.Alignment); // RTL: left = end
        Assert.True(TableActions.IsAligned(s, VerticalTextAlignment.Bottom, EditorActions.PhysicalAlignment.Left));
        Assert.Equal(VerticalTextAlignment.Top, t.Cells[0][0].VerticalAlignment);
        s.History.Undo();
        Assert.Equal(VerticalTextAlignment.Top, t.Cells[1][1].VerticalAlignment);
    }

    [Fact]
    public void FillColoursTheSelectedCells()
    {
        var (s, _, _, t) = Table(2, 2);
        s.TableSelection = new TableCellSelection(t.Id, new CellRange(0, 0, 0, 1));
        TableActions.FillCells(s, Fill.Solid(new RgbColor(255, 0, 0)));
        Assert.Equal(FillKind.Solid, t.Cells[0][1].Fill.Kind);
        Assert.Equal(FillKind.None, t.Cells[1][0].Fill.Kind);
    }

    [Fact]
    public void ClickInACellStartsEditingItAndShiftClickSelectsCells()
    {
        var (s, i, p, t) = Table(2, 2);
        s.ClearSelection();
        var r = TableActions.CellRect(t, 1, 0);
        i.PointerDown(p.X + r.CenterX, p.Y + r.CenterY, PointerModifiers.None);
        i.PointerUp(p.X + r.CenterX, p.Y + r.CenterY, PointerModifiers.None);
        Assert.Equal(t.Id, s.TextEdit?.HostId);
        Assert.Equal(t.Cells[1][0].StoryId, s.TextEdit!.StoryId);

        var r2 = TableActions.CellRect(t, 0, 1);
        i.PointerDown(p.X + r2.CenterX, p.Y + r2.CenterY, PointerModifiers.Shift);
        i.PointerUp(p.X + r2.CenterX, p.Y + r2.CenterY, PointerModifiers.Shift);
        Assert.Equal(new CellRange(1, 0, 0, 1), s.TableSelection?.Range);
        Assert.Equal(new CellRange(0, 0, 1, 1), TableActions.Range(s, t));

        i.PointerDown(p.X + r2.CenterX, p.Y + r2.CenterY, PointerModifiers.None);
        i.PointerUp(p.X + r2.CenterX, p.Y + r2.CenterY, PointerModifiers.None);
        Assert.Null(s.TableSelection);
        Assert.Equal(t.Cells[0][1].StoryId, s.TextEdit!.StoryId);
    }

    [Fact]
    public void CellTextHasCaretGeometry()
    {
        var (s, _, _, t) = Table(2, 2);
        Type(s, t, 0, 0, "תא");
        var caret = s.TextGeometry!.Caret(t.Cells[0][0].StoryId, new(0, 0));
        Assert.NotNull(caret);
        var cell = TableActions.CellRect(t, 0, 0);
        Assert.InRange(caret!.Value.X.Value, cell.X.Value, cell.Right.Value);
        Assert.InRange(caret.Value.Top.Value, cell.Y.Value, cell.Bottom.Value);
    }

    [Fact]
    public void TablesSurviveSaveAndLoad()
    {
        var (s, _, _, t) = Table(2, 2);
        Type(s, t, 1, 1, "ערך");
        s.TableSelection = new TableCellSelection(t.Id, new CellRange(0, 0, 0, 1));
        TableActions.Merge(s);
        TableActions.EditCell(s, t, 1, 0);
        TableActions.AlignCells(s, VerticalTextAlignment.Middle, EditorActions.PhysicalAlignment.Center);
        using var ms = new MemoryStream();
        MtpPackage.Write(s.Document, ms);
        ms.Position = 0;
        var back = MtpPackage.Read(ms);
        var t2 = back.Pages[0].Shapes.OfType<TableShape>().Single();
        Assert.Equal(2, t2.Cells[0][0].ColumnSpan);
        Assert.True(t2.Cells[0][1].Covered);
        Assert.Equal(VerticalTextAlignment.Middle, t2.Cells[1][0].VerticalAlignment);
        Assert.Equal("ערך", back.Stories[t2.Cells[1][1].StoryId].PlainText);
    }

    [Theory]
    [InlineData("3x4", 3, 4)]
    [InlineData(" 2 × 5 ", 2, 5)]
    [InlineData("10*1", 10, 1)]
    public void TableSizeParses(string text, int rows, int cols) => Assert.Equal((rows, cols), StandardCommands.ParseTableSize(text));

    [Theory]
    [InlineData("3")]
    [InlineData("0x2")]
    [InlineData("200x2")]
    public void BadTableSizesAreRejected(string text) => Assert.Null(StandardCommands.ParseTableSize(text));

    [Fact]
    public void TableToolsTabsAppearOnlyForASelectedTable()
    {
        var (s, _, _, t) = Table();
        var tabs = RibbonLayout.Tabs.Where(x => x.ContextGroup == "כלי טבלה").ToList();
        Assert.Equal(2, tabs.Count);
        Assert.All(tabs, x => Assert.True(x.Visible!(s)));
        s.ClearSelection();
        Assert.All(tabs, x => Assert.False(x.Visible!(s)));
    }
}

public class TableScreenshotTests
{
    [Fact]
    public void TableWithMergedCellsAndAlignment()
    {
        var (s, i, _) = Ed.Session();
        var pr = new PageRenderer(s.Document);
        s.TextGeometry = new TextGeometry(pr, s);
        var t = TableActions.Insert(s, 4, 3);
        string[][] text = [["מוצר", "כמות", "מחיר"], ["תפוחים", "3", "12.50 ₪"], ["Bananas", "12", "8.90 ₪"], ["סה\"כ", "", "21.40 ₪"]];
        for (int r = 0; r < 4; r++)
            for (int c = 0; c < 3; c++)
                if (text[r][c].Length > 0) { TableActions.EditCell(s, t, r, c); TextEditor.Type(s, text[r][c]); }
        for (int c = 0; c < 3; c++)
        {
            TableActions.EditCell(s, t, 0, c);
            TableActions.FillCells(s, Fill.Solid(new RgbColor(0xDD, 0xE8, 0xF5)));
            TableActions.AlignCells(s, VerticalTextAlignment.Middle, EditorActions.PhysicalAlignment.Center);
        }
        s.TableSelection = new TableCellSelection(t.Id, new CellRange(3, 0, 3, 1));
        TableActions.Merge(s);
        TableActions.EditCell(s, t, 1, 2);
        s.TableSelection = new TableCellSelection(t.Id, new CellRange(1, 1, 2, 2));
        var v = new CanvasViewport(s, i);
        s.View.ZoomMode = ZoomMode.Custom; s.View.Zoom = 1.2;
        s.View.CenterOn = (t.Bounds.CenterX, t.Bounds.CenterY);
        v.Update(900, 320);
        using var bmp = new SKBitmap(900, 320);
        using (var c = new SKCanvas(bmp)) new CanvasRenderer(s, pr).Draw(c, i, 900, 320);
        var dir = Path.Combine(TestPaths.RepoRoot, "artifacts", "screenshots");
        Directory.CreateDirectory(dir);
        using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(dir, "table_editing.png"), data.ToArray());
    }
}
