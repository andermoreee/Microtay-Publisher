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

/// <summary>
/// Moves and/or resizes shapes (groups scale their children). Consecutive changes to the same set of shapes
/// merge, so one drag is one undo step. Undo restores the exact earlier bounds of every affected shape.
/// </summary>
public sealed class SetBoundsCommand : IDocumentCommand
{
    readonly Dictionary<ObjectId, EmuRect> after;
    Dictionary<ObjectId, EmuRect>? before; // snapshot of the shapes and all their descendants
    public SetBoundsCommand(Publication doc, IReadOnlyDictionary<ObjectId, EmuRect> newBounds, string? description = null)
    {
        foreach (var id in newBounds.Keys)
            if (doc.FindShape(id) is null) throw new InvalidOperationException($"shape {id} not found");
        after = new(newBounds);
        Description = description ?? "הזזה או שינוי גודל";
    }
    public string Description { get; }
    public void Execute(Publication doc)
    {
        before ??= after.Keys.SelectMany(id => ShapeOps.SelfAndDescendants(doc.FindShape(id)!.Value.Shape))
            .ToDictionary(s => s.Id, s => s.Bounds);
        foreach (var (id, r) in after) ShapeOps.SetBounds(doc.FindShape(id)!.Value.Shape, r);
    }
    public void Undo(Publication doc) { foreach (var (id, r) in before!) doc.FindShape(id)!.Value.Shape.Bounds = r; }
    public bool TryMerge(IDocumentCommand next)
    {
        if (next is not SetBoundsCommand n || !n.after.Keys.ToHashSet().SetEquals(after.Keys) || n.Description != Description) return false;
        foreach (var id in after.Keys) after[id] = n.after[id];
        return true; // 'before' keeps the snapshot from the first step; the shapes already show n's result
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

/// <summary>
/// Changes one property of several shapes (rotation, flip, fill, line, name ...). With <paramref name="mergeable"/>,
/// consecutive changes with the same description to the same shapes become one undo step (e.g. a rotation drag).
/// </summary>
public sealed class SetShapePropertyCommand<T>(IReadOnlyList<ObjectId> ids, string description,
    Func<Shape, T> get, Action<Shape, T> set, Func<T, T> change, bool mergeable = false) : IDocumentCommand
{
    readonly Dictionary<ObjectId, T> old = new();
    readonly IReadOnlyList<ObjectId> targetIds = ids;
    readonly bool canMerge = mergeable;
    Dictionary<ObjectId, T>? applied; // values set by the first Execute (or absorbed from merged commands); redo uses them
    public string Description => description;
    public void Execute(Publication doc)
    {
        if (applied is not null) { foreach (var (id, v) in applied) set(Find(doc, id), v); return; }
        applied = new();
        foreach (var id in targetIds)
        {
            var s = Find(doc, id);
            old[id] = get(s);
            applied[id] = change(old[id]);
            set(s, applied[id]);
        }
    }
    public void Undo(Publication doc) { foreach (var (id, v) in old) set(Find(doc, id), v); }
    public bool TryMerge(IDocumentCommand next)
    {
        if (!canMerge || next is not SetShapePropertyCommand<T> n || !n.canMerge || n.Description != description || !n.targetIds.SequenceEqual(targetIds)) return false;
        applied = new(n.applied!);
        return true;
    }
    static Shape Find(Publication doc, ObjectId id) => (doc.FindShape(id) ?? throw new InvalidOperationException($"shape {id} not found")).Shape;
}

/// <summary>Groups shapes that share one owner list. The group takes the z-position of the topmost member.</summary>
public sealed class GroupCommand(IReadOnlyList<ObjectId> ids) : IDocumentCommand
{
    IList<Shape>? owner; List<(Shape Shape, int Index)>? members; GroupShape? group;
    public string Description => "קיבוץ";
    public GroupShape? Group => group;
    public void Execute(Publication doc)
    {
        if (ids.Count < 2) throw new InvalidOperationException("grouping needs at least two objects");
        if (members is null)
        {
            var hits = ids.Select(id => doc.FindShape(id) ?? throw new InvalidOperationException($"shape {id} not found")).ToList();
            owner = hits[0].Owner;
            if (hits.Any(h => !ReferenceEquals(h.Owner, owner))) throw new InvalidOperationException("objects are on different pages");
            members = hits.Select(h => (h.Shape, owner.IndexOf(h.Shape))).OrderBy(m => m.Item2).ToList();
            group = new GroupShape(doc.Ids.Next(), EmuRect.Union(members.Select(m => m.Shape.Bounds)));
            group.Children.AddRange(members.Select(m => m.Shape));
        }
        int top = members.Max(m => m.Index);
        foreach (var m in members.OrderByDescending(m => m.Index)) owner!.RemoveAt(m.Index);
        owner!.Insert(top - (members.Count - 1), group!);
    }
    public void Undo(Publication doc)
    {
        owner!.Remove(group!);
        foreach (var m in members!) owner.Insert(m.Index, m.Shape);
    }
}

public sealed class UngroupCommand(ObjectId groupId) : IDocumentCommand
{
    IList<Shape>? owner; GroupShape? group; int index;
    public string Description => "פירוק קבוצה";
    public void Execute(Publication doc)
    {
        var (s, o) = doc.FindShape(groupId) ?? throw new InvalidOperationException($"shape {groupId} not found");
        group = s as GroupShape ?? throw new InvalidOperationException("not a group");
        owner = o; index = o.IndexOf(group);
        o.RemoveAt(index);
        for (int i = 0; i < group.Children.Count; i++) o.Insert(index + i, group.Children[i]);
    }
    public void Undo(Publication doc)
    {
        foreach (var c in group!.Children) owner!.Remove(c);
        owner!.Insert(index, group);
    }
}

/// <summary>Adds stories with the shapes that show them (insert text box, paste). Undo removes both.</summary>
public sealed class AddStoriesCommand(IReadOnlyList<Story> stories) : IDocumentCommand
{
    public string Description => "הוספת טקסט";
    public void Execute(Publication doc) { foreach (var s in stories) doc.Stories.Add(s.Id, s); }
    public void Undo(Publication doc) { foreach (var s in stories) doc.Stories.Remove(s.Id); }
}

/// <summary>Applies a character and/or paragraph format change to all text of the given stories.</summary>
public sealed class FormatStoriesCommand(IReadOnlyList<ObjectId> storyIds, string description,
    Func<CharacterFormat, CharacterFormat>? character, Func<ParagraphFormat, ParagraphFormat>? paragraph) : IDocumentCommand
{
    readonly List<(Paragraph P, ParagraphFormat F, CharacterFormat[] Runs)> old = new();
    public string Description => description;
    public void Execute(Publication doc)
    {
        bool first = old.Count == 0;
        foreach (var id in storyIds)
        {
            if (!doc.Stories.TryGetValue(id, out var story)) continue;
            foreach (var p in story.Paragraphs)
            {
                if (first) old.Add((p, p.Format, p.Runs.Select(r => r.Format).ToArray()));
                if (paragraph is not null) p.Format = paragraph(p.Format);
                if (character is not null) foreach (var r in p.Runs) r.Format = character(r.Format);
            }
        }
    }
    public void Undo(Publication doc)
    {
        foreach (var (p, f, runs) in old)
        {
            p.Format = f;
            for (int i = 0; i < runs.Length && i < p.Runs.Count; i++) p.Runs[i].Format = runs[i];
        }
    }
}

/// <summary>
/// Replaces a story's text, paragraph by paragraph ("\n" separates paragraphs). Unchanged paragraphs keep all
/// their formatting; a changed paragraph keeps its paragraph format and the format of its first run.
/// </summary>
public sealed class ReplaceStoryTextCommand(ObjectId storyId, string newText) : IDocumentCommand
{
    List<Paragraph>? oldParagraphs;
    List<Paragraph>? newParagraphs;
    public string Description => "עריכת טקסט";
    public void Execute(Publication doc)
    {
        var story = doc.Stories[storyId];
        if (newParagraphs is null)
        {
            oldParagraphs = story.Paragraphs.ToList();
            var lines = newText.Replace("\r\n", "\n").Split('\n');
            var template = oldParagraphs.LastOrDefault() ?? new Paragraph(new ParagraphFormat { Direction = doc.DefaultDirection });
            newParagraphs = new();
            for (int i = 0; i < lines.Length; i++)
            {
                var src = i < oldParagraphs.Count ? oldParagraphs[i] : template;
                if (i < oldParagraphs.Count && src.PlainText == lines[i]) { newParagraphs.Add(src); continue; }
                var p = new Paragraph(src.Format);
                var fmt = src.Runs.FirstOrDefault()?.Format ?? new CharacterFormat();
                if (lines[i].Length > 0) p.Runs.Add(new TextRun(lines[i], fmt));
                else p.Runs.Add(new TextRun("", fmt)); // keeps the format of an empty paragraph
                newParagraphs.Add(p);
            }
        }
        story.Paragraphs.Clear(); story.Paragraphs.AddRange(newParagraphs);
    }
    public void Undo(Publication doc)
    {
        var story = doc.Stories[storyId];
        story.Paragraphs.Clear(); story.Paragraphs.AddRange(oldParagraphs!);
    }
}

public sealed class SetPageSetupCommand(PageSetup setup) : IDocumentCommand
{
    PageSetup? old;
    public string Description => "שינוי גודל העמוד";
    public void Execute(Publication doc) { old ??= doc.PageSetup; doc.PageSetup = setup; }
    public void Undo(Publication doc) => doc.PageSetup = old!;
}

public sealed class SetMarginsCommand(IReadOnlyList<ObjectId> pageIds, Margins margins) : IDocumentCommand
{
    readonly Dictionary<ObjectId, Margins> old = new();
    public string Description => "שינוי שוליים";
    public void Execute(Publication doc)
    {
        foreach (var p in doc.Pages.Where(p => pageIds.Contains(p.Id))) { old.TryAdd(p.Id, p.Margins); p.Margins = margins; }
    }
    public void Undo(Publication doc) { foreach (var p in doc.Pages) if (old.TryGetValue(p.Id, out var m)) p.Margins = m; }
}

public sealed class RenamePageCommand(ObjectId pageId, string? name) : IDocumentCommand
{
    string? old; bool done;
    public string Description => "שינוי שם עמוד";
    public void Execute(Publication doc) { var p = doc.Pages.First(p => p.Id == pageId); if (!done) { old = p.Name; done = true; } p.Name = name; }
    public void Undo(Publication doc) => doc.Pages.First(p => p.Id == pageId).Name = old;
}

/// <summary>
/// Any change to a story's text or character formatting (typing, deleting, pasting, formatting a range).
/// Undo and redo restore snapshots of the story's paragraphs while keeping the same <see cref="Paragraph"/> objects,
/// so other commands that hold paragraph references stay valid. Consecutive typing merges into one undo step
/// when <see cref="MergeKey"/> matches.
/// </summary>
public sealed class StoryEditCommand(ObjectId storyId, string description, Action<Story> apply, string? mergeKey = null) : IDocumentCommand
{
    sealed record Snapshot(List<(Paragraph Paragraph, ParagraphFormat Format, (string Text, CharacterFormat Format)[] Runs)> Items);

    Snapshot? before, after;
    public string Description => description;
    public ObjectId StoryId => storyId;
    /// <summary>Non-null when the next edit with the same key may join this undo step (e.g. "typing").</summary>
    public string? MergeKey { get; private set; } = mergeKey;

    static Snapshot Take(Story s) =>
        new(s.Paragraphs.Select(p => (p, p.Format, p.Runs.Select(r => (r.Text, r.Format)).ToArray())).ToList());

    static void Restore(Story s, Snapshot snap)
    {
        s.Paragraphs.Clear();
        foreach (var (p, f, runs) in snap.Items)
        {
            p.Format = f;
            p.Runs.Clear();
            p.Runs.AddRange(runs.Select(r => new TextRun(r.Text, r.Format)));
            s.Paragraphs.Add(p);
        }
    }

    public void Execute(Publication doc)
    {
        var story = doc.Stories[storyId];
        if (after is not null) { Restore(story, after); return; }
        before = Take(story);
        apply(story);
        after = Take(story);
    }

    public void Undo(Publication doc) => Restore(doc.Stories[storyId], before!);

    public bool TryMerge(IDocumentCommand next)
    {
        if (next is not StoryEditCommand n || MergeKey is null || n.MergeKey != MergeKey || n.StoryId != storyId || n.after is null) return false;
        after = n.after;
        return true;
    }
}

/// <summary>Adds a text style, or replaces the definition of the style with the same name.</summary>
public sealed class SetStyleCommand(TextStyle style, string description = "סגנון") : IDocumentCommand
{
    TextStyle? previous;
    int index = -1;
    public string Description => description;
    public void Execute(Publication doc)
    {
        index = doc.Styles.FindIndex(s => s.Name == style.Name);
        if (index >= 0) { previous = doc.Styles[index]; doc.Styles[index] = style; }
        else doc.Styles.Add(style);
    }
    public void Undo(Publication doc)
    {
        if (previous is not null) doc.Styles[index] = previous;
        else doc.Styles.RemoveAll(s => ReferenceEquals(s, style));
    }
}

/// <summary>
/// A change to a table's structure: rows, columns, merges, cell properties and bounds. Undo restores a snapshot of
/// the table (same cell objects) and puts back or removes the cell stories the change removed or added.
/// </summary>
public sealed class TableEditCommand(ObjectId tableId, string description, Action<TableShape, Publication> apply) : IDocumentCommand
{
    sealed record CellState(TableCell Cell, int RowSpan, int ColumnSpan, bool Covered, Fill Fill, VerticalTextAlignment VAlign);
    sealed record Snapshot(EmuRect Bounds, List<Emu> Widths, List<Emu> Heights, List<List<CellState>> Cells, Dictionary<ObjectId, Story> Stories);

    Snapshot? before, after;
    public string Description => description;

    TableShape Table(Publication doc) => (TableShape)doc.FindShape(tableId)!.Value.Shape;

    static Snapshot Take(TableShape t, Publication doc) => new(t.Bounds, t.ColumnWidths.ToList(), t.RowHeights.ToList(),
        t.Cells.Select(r => r.Select(c => new CellState(c, c.RowSpan, c.ColumnSpan, c.Covered, c.Fill, c.VerticalAlignment)).ToList()).ToList(),
        t.Cells.SelectMany(r => r).Where(c => doc.Stories.ContainsKey(c.StoryId)).ToDictionary(c => c.StoryId, c => doc.Stories[c.StoryId]));

    static void Restore(TableShape t, Publication doc, Snapshot snap)
    {
        foreach (var id in t.Cells.SelectMany(r => r).Select(c => c.StoryId).Where(id => !snap.Stories.ContainsKey(id)).ToList()) doc.Stories.Remove(id);
        foreach (var (id, story) in snap.Stories) doc.Stories[id] = story;
        t.Bounds = snap.Bounds;
        t.ColumnWidths.Clear(); t.ColumnWidths.AddRange(snap.Widths);
        t.RowHeights.Clear(); t.RowHeights.AddRange(snap.Heights);
        t.Cells.Clear();
        foreach (var row in snap.Cells)
            t.Cells.Add(row.Select(st =>
            {
                st.Cell.RowSpan = st.RowSpan; st.Cell.ColumnSpan = st.ColumnSpan; st.Cell.Covered = st.Covered;
                st.Cell.Fill = st.Fill; st.Cell.VerticalAlignment = st.VAlign;
                return st.Cell;
            }).ToList());
    }

    public void Execute(Publication doc)
    {
        var t = Table(doc);
        if (after is not null) { Restore(t, doc, after); return; }
        before = Take(t, doc);
        apply(t, doc);
        after = Take(t, doc);
    }

    public void Undo(Publication doc) => Restore(Table(doc), doc, before!);
}

/// <summary>Sets one publication-level value (business information, font scheme ...).</summary>
public sealed class SetDocumentValueCommand<T>(string description, Func<Publication, T> get, Action<Publication, T> set, T value) : IDocumentCommand
{
    T? old; bool done;
    public string Description => description;
    public void Execute(Publication doc) { if (!done) { old = get(doc); done = true; } set(doc, value); }
    public void Undo(Publication doc) => set(doc, old!);
}

public sealed class AddMasterPageCommand(MasterPage master) : IDocumentCommand
{
    public string Description => "הוספת עמוד מאסטר";
    public void Execute(Publication doc) => doc.MasterPages.Add(master);
    public void Undo(Publication doc) => doc.MasterPages.Remove(master);
}

/// <summary>Sets which master pages use (null master with ignore = no master).</summary>
public sealed class SetPageMasterCommand(IReadOnlyList<ObjectId> pageIds, ObjectId? masterId, bool ignore) : IDocumentCommand
{
    readonly Dictionary<ObjectId, (ObjectId?, bool)> old = new();
    public string Description => "החלת עמוד מאסטר";
    public void Execute(Publication doc)
    {
        foreach (var p in doc.Pages.Where(p => pageIds.Contains(p.Id))) { old.TryAdd(p.Id, (p.MasterId, p.IgnoreMaster)); p.MasterId = masterId; p.IgnoreMaster = ignore; }
    }
    public void Undo(Publication doc)
    {
        foreach (var p in doc.Pages) if (old.TryGetValue(p.Id, out var v)) (p.MasterId, p.IgnoreMaster) = v;
    }
}

/// <summary>
/// Links an empty text box after another (Create Link): the target shows the continuation of the source's story.
/// The target's own (empty) story is removed; undo brings it back.
/// </summary>
public sealed class LinkTextFramesCommand(ObjectId sourceId, ObjectId targetId) : IDocumentCommand
{
    Story? targetStory; ObjectId sourceStory;
    public string Description => "קישור תיבות טקסט";
    public void Execute(Publication doc)
    {
        var source = (TextFrame)doc.FindShape(sourceId)!.Value.Shape;
        var target = (TextFrame)doc.FindShape(targetId)!.Value.Shape;
        sourceStory = source.StoryId;
        var story = doc.Stories[sourceStory];
        if (story.FrameChain.Count == 0) story.FrameChain.Add(source.Id);
        targetStory = doc.Stories.GetValueOrDefault(target.StoryId);
        if (targetStory is not null) doc.Stories.Remove(targetStory.Id);
        target.StoryId = sourceStory;
        story.FrameChain.Insert(story.FrameChain.IndexOf(source.Id) + 1, target.Id);
    }
    public void Undo(Publication doc)
    {
        var target = (TextFrame)doc.FindShape(targetId)!.Value.Shape;
        doc.Stories[sourceStory].FrameChain.Remove(targetId);
        if (targetStory is not null) { doc.Stories[targetStory.Id] = targetStory; target.StoryId = targetStory.Id; }
    }
}

/// <summary>
/// Breaks the link after a text box: the text stays in the boxes up to it (the rest overflows there), and each
/// following box gets a new empty story of its own.
/// </summary>
public sealed class BreakTextLinkCommand(ObjectId frameId, Func<ObjectId> newId, Func<Paragraph> emptyParagraph) : IDocumentCommand
{
    readonly List<(ObjectId Frame, Story NewStory)> moved = new();
    ObjectId storyId;
    public string Description => "ניתוק קישור";
    public void Execute(Publication doc)
    {
        var frame = (TextFrame)doc.FindShape(frameId)!.Value.Shape;
        storyId = frame.StoryId;
        var chain = doc.Stories[storyId].FrameChain;
        int at = chain.IndexOf(frameId);
        bool first = moved.Count == 0;
        if (first)
            foreach (var id in chain.Skip(at + 1))
            {
                var story = new Story(newId());
                story.Paragraphs.Add(emptyParagraph());
                story.FrameChain.Add(id);
                moved.Add((id, story));
            }
        foreach (var (id, story) in moved)
        {
            chain.Remove(id);
            doc.Stories[story.Id] = story;
            if (doc.FindShape(id)?.Shape is TextFrame t) t.StoryId = story.Id;
        }
    }
    public void Undo(Publication doc)
    {
        var chain = doc.Stories[storyId].FrameChain;
        foreach (var (id, story) in moved)
        {
            doc.Stories.Remove(story.Id);
            chain.Add(id);
            if (doc.FindShape(id)?.Shape is TextFrame t) t.StoryId = storyId;
        }
    }
}
