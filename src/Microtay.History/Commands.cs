using Microtay.Document;

namespace Microtay.History;

/// <summary>Adds a shape to a page (or master, or the scratch area) at a z-order index.</summary>
public sealed class AddShapeCommand(IList<Shape> target, Shape shape, int? index = null) : IDocumentCommand
{
    int insertedAt;
    public string Description => "הוספת אובייקט";
    public void Execute(Publication doc) { insertedAt = Math.Clamp(index ?? target.Count, 0, target.Count); target.Insert(insertedAt, shape); }
    public void Undo(Publication doc) => target.RemoveAt(insertedAt);
}

public sealed class DeleteShapeCommand(ObjectId id) : IDocumentCommand
{
    IList<Shape>? owner; Shape? shape; int index;
    public string Description => "מחיקת אובייקט";
    public void Execute(Publication doc)
    {
        var hit = doc.FindShape(id) ?? throw new InvalidOperationException($"shape {id} not found");
        (shape, owner) = hit;
        index = owner.IndexOf(shape);
        owner.RemoveAt(index);
    }
    public void Undo(Publication doc) => owner!.Insert(index, shape!);
}

/// <summary>Moves and/or resizes shapes. Consecutive changes to the same set of shapes merge (one drag = one undo step).</summary>
public sealed class SetBoundsCommand : IDocumentCommand
{
    readonly Dictionary<ObjectId, (EmuRect Before, EmuRect After)> changes;
    public SetBoundsCommand(Publication doc, IReadOnlyDictionary<ObjectId, EmuRect> newBounds)
    {
        changes = newBounds.ToDictionary(kv => kv.Key,
            kv => ((doc.FindShape(kv.Key) ?? throw new InvalidOperationException($"shape {kv.Key} not found")).Shape.Bounds, kv.Value));
    }
    public string Description => "הזזה או שינוי גודל";
    public void Execute(Publication doc) { foreach (var (id, c) in changes) doc.FindShape(id)!.Value.Shape.Bounds = c.After; }
    public void Undo(Publication doc) { foreach (var (id, c) in changes) doc.FindShape(id)!.Value.Shape.Bounds = c.Before; }
    public bool TryMerge(IDocumentCommand next)
    {
        if (next is not SetBoundsCommand n || !n.changes.Keys.ToHashSet().SetEquals(changes.Keys)) return false;
        foreach (var id in changes.Keys) changes[id] = (changes[id].Before, n.changes[id].After);
        return true;
    }
}

public enum ZOrderChange { BringForward, SendBackward, BringToFront, SendToBack }

public sealed class ChangeZOrderCommand(ObjectId id, ZOrderChange change) : IDocumentCommand
{
    IList<Shape>? owner; int from;
    public string Description => change switch
    {
        ZOrderChange.BringForward => "הבאה קדימה",
        ZOrderChange.SendBackward => "שליחה אחורה",
        ZOrderChange.BringToFront => "הבאה לחזית",
        _ => "שליחה לרקע",
    };
    public void Execute(Publication doc)
    {
        var (shape, list) = doc.FindShape(id) ?? throw new InvalidOperationException($"shape {id} not found");
        owner = list; from = list.IndexOf(shape);
        int to = change switch
        {
            ZOrderChange.BringForward => Math.Min(from + 1, list.Count - 1),
            ZOrderChange.SendBackward => Math.Max(from - 1, 0),
            ZOrderChange.BringToFront => list.Count - 1,
            _ => 0,
        };
        list.RemoveAt(from); list.Insert(to, shape);
    }
    public void Undo(Publication doc)
    {
        var shape = owner!.First(s => s.Id == id);
        owner!.Remove(shape); owner.Insert(from, shape);
    }
}

public sealed class InsertPageCommand(int index) : IDocumentCommand
{
    Page? page;
    public string Description => "הוספת עמוד";
    public Page? Page => page;
    public void Execute(Publication doc)
    {
        if (page is null) page = doc.AddPage(index);
        else doc.Pages.Insert(index, page); // redo re-inserts the same page object (same id)
    }
    public void Undo(Publication doc) => doc.Pages.Remove(page!);
}

public sealed class DeletePageCommand(ObjectId pageId) : IDocumentCommand
{
    Page? page; int index;
    public string Description => "מחיקת עמוד";
    public void Execute(Publication doc)
    {
        if (doc.Pages.Count <= 1) throw new InvalidOperationException("a publication must keep at least one page");
        index = doc.Pages.FindIndex(p => p.Id == pageId);
        if (index < 0) throw new InvalidOperationException($"page {pageId} not found");
        page = doc.Pages[index];
        doc.Pages.RemoveAt(index);
    }
    public void Undo(Publication doc) => doc.Pages.Insert(index, page!);
}

public sealed class MovePageCommand(int from, int to) : IDocumentCommand
{
    public string Description => "העברת עמוד";
    public void Execute(Publication doc) => Move(doc, from, to);
    public void Undo(Publication doc) => Move(doc, to, from);
    static void Move(Publication doc, int a, int b) { var p = doc.Pages[a]; doc.Pages.RemoveAt(a); doc.Pages.Insert(b, p); }
}
