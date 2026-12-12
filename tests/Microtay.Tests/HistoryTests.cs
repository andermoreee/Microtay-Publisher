using Microtay.Document;
using Microtay.History;

namespace Microtay.Tests;

public class HistoryTests
{
    static (Publication doc, Page page, AutoShape a, AutoShape b, HistoryStack h) Setup()
    {
        var doc = new Publication();
        var page = doc.AddPage();
        var a = new AutoShape(doc.Ids.Next(), new EmuRect(Emu.Zero, Emu.Zero, Emu.FromInches(1), Emu.FromInches(1)), "rect");
        var b = new AutoShape(doc.Ids.Next(), new EmuRect(Emu.FromInches(2), Emu.Zero, Emu.FromInches(1), Emu.FromInches(1)), "ellipse");
        page.Shapes.AddRange([a, b]);
        return (doc, page, a, b, new HistoryStack(doc));
    }

    static Dictionary<ObjectId, EmuRect> Moved(Shape s, double dxInches) =>
        new() { [s.Id] = s.Bounds.Offset(Emu.FromInches(dxInches), Emu.Zero) };

    [Fact]
    public void AddUndoRedo()
    {
        var (doc, page, _, _, h) = Setup();
        var c = new AutoShape(doc.Ids.Next(), default, "star5");
        h.Execute(new AddShapeCommand(page.Shapes, c));
        Assert.Equal(3, page.Shapes.Count);
        h.Undo();
        Assert.Equal(2, page.Shapes.Count);
        h.Redo();
        Assert.Same(c, page.Shapes[2]);
    }

    [Fact]
    public void ConsecutiveMovesOfSameShapeMergeIntoOneStep()
    {
        var (doc, _, a, _, h) = Setup();
        var start = a.Bounds;
        for (int i = 0; i < 10; i++) h.Execute(new SetBoundsCommand(doc, Moved(a, 0.1)));
        Assert.Equal(Emu.FromInches(1), a.Bounds.X);
        h.Undo();
        Assert.Equal(start, a.Bounds);
        Assert.False(h.CanUndo);
    }

    [Fact]
    public void SealLastSeparatesTwoDrags()
    {
        var (doc, _, a, _, h) = Setup();
        h.Execute(new SetBoundsCommand(doc, Moved(a, 1)));
        h.SealLast();
        h.Execute(new SetBoundsCommand(doc, Moved(a, 1)));
        h.Undo();
        Assert.Equal(Emu.FromInches(1), a.Bounds.X);
    }

    [Fact]
    public void MovesOfDifferentShapesDoNotMerge()
    {
        var (doc, _, a, b, h) = Setup();
        h.Execute(new SetBoundsCommand(doc, Moved(a, 1)));
        h.Execute(new SetBoundsCommand(doc, Moved(b, 1)));
        h.Undo();
        Assert.Equal(Emu.FromInches(1), a.Bounds.X);
        Assert.Equal(Emu.FromInches(2), b.Bounds.X);
    }

    [Fact]
    public void TransactionUndoesAsOneStepInReverseOrder()
    {
        var (doc, page, a, b, h) = Setup();
        using (h.BeginTransaction("שכפול"))
        {
            h.Execute(new DeleteShapeCommand(a.Id));
            h.Execute(new ChangeZOrderCommand(b.Id, ZOrderChange.SendToBack));
            h.Execute(new SetBoundsCommand(doc, Moved(b, 3)));
        }
        Assert.Single(page.Shapes);
        Assert.Equal("שכפול", h.UndoDescription);
        h.Undo();
        Assert.Equal([a, b], page.Shapes);
        Assert.Equal(Emu.FromInches(2), b.Bounds.X);
        Assert.False(h.CanUndo);
        h.Redo();
        Assert.Equal([b], page.Shapes);
    }

    [Fact]
    public void NewCommandClearsRedo()
    {
        var (doc, _, a, _, h) = Setup();
        h.Execute(new SetBoundsCommand(doc, Moved(a, 1)));
        h.Undo();
        Assert.True(h.CanRedo);
        h.Execute(new ChangeZOrderCommand(a.Id, ZOrderChange.BringToFront));
        Assert.False(h.CanRedo);
    }

    [Fact]
    public void ZOrderCommandsAndUndo()
    {
        var (_, page, a, b, h) = Setup();
        h.Execute(new ChangeZOrderCommand(a.Id, ZOrderChange.BringForward));
        Assert.Equal([b, a], page.Shapes);
        h.Undo();
        Assert.Equal([a, b], page.Shapes);
    }

    [Fact]
    public void PageInsertDeleteMoveRoundTrip()
    {
        var (doc, first, _, _, h) = Setup();
        var insert = new InsertPageCommand(1);
        h.Execute(insert);
        var second = insert.Page!;
        h.Execute(new MovePageCommand(1, 0));
        Assert.Equal([second, first], doc.Pages);
        h.Execute(new DeletePageCommand(first.Id));
        Assert.Equal([second], doc.Pages);
        Assert.Throws<InvalidOperationException>(() => h.Execute(new DeletePageCommand(second.Id)));
        h.Undo(); h.Undo();
        Assert.Equal([first, second], doc.Pages);
        h.Undo();
        Assert.Equal([first], doc.Pages);
        h.Redo();
        Assert.Same(second, doc.Pages[1]);
    }

    [Fact]
    public void HistoryLimitDropsOldestSteps()
    {
        var doc = new Publication();
        var page = doc.AddPage();
        var h = new HistoryStack(doc, limit: 3);
        for (int i = 0; i < 5; i++) h.Execute(new AddShapeCommand(page.Shapes, new AutoShape(doc.Ids.Next(), default, "rect")));
        int undos = 0;
        while (h.CanUndo) { h.Undo(); undos++; }
        Assert.Equal(3, undos);
        Assert.Equal(2, page.Shapes.Count);
    }

    [Fact]
    public void VersionAndChangedEventTrackEdits()
    {
        var (doc, _, a, _, h) = Setup();
        int events = 0;
        h.Changed += (_, _) => events++;
        h.Execute(new SetBoundsCommand(doc, Moved(a, 1)));
        h.Undo();
        h.Redo();
        Assert.Equal(3, events);
        Assert.Equal(3, h.Version);
    }
}
