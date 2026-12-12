using Microtay.Document;

namespace Microtay.History;

/// <summary>
/// Every change to a publication is a command (ADR-0007). Execute and Undo must be exact inverses.
/// Commands store what they need to undo; they never hold UI state.
/// </summary>
public interface IDocumentCommand
{
    /// <summary>Hebrew description shown in the Undo/Redo menus, e.g. "הזזת אובייקט".</summary>
    string Description { get; }
    void Execute(Publication doc);
    void Undo(Publication doc);
    /// <summary>Lets a run of small edits (typing, dragging) become one undo step. Return true if <paramref name="next"/> was absorbed.</summary>
    bool TryMerge(IDocumentCommand next) => false;
}

/// <summary>Several commands that undo and redo as one step.</summary>
public sealed class CompositeCommand : IDocumentCommand
{
    readonly List<IDocumentCommand> commands = new();
    public CompositeCommand(string description) => Description = description;
    public string Description { get; }
    public IReadOnlyList<IDocumentCommand> Commands => commands;
    internal void Add(IDocumentCommand c) => commands.Add(c);
    public void Execute(Publication doc) { foreach (var c in commands) c.Execute(doc); }
    public void Undo(Publication doc) { for (int i = commands.Count - 1; i >= 0; i--) commands[i].Undo(doc); }
}

public sealed class HistoryStack
{
    readonly Publication doc;
    readonly LinkedList<IDocumentCommand> undo = new();
    readonly Stack<IDocumentCommand> redo = new();
    CompositeCommand? openTransaction;
    int transactionDepth;
    bool mergeAllowed = true;

    public HistoryStack(Publication doc, int limit = 500) { this.doc = doc; Limit = limit; }

    /// <summary>Maximum number of undo steps kept; the oldest are dropped first.</summary>
    public int Limit { get; }
    public bool CanUndo => undo.Count > 0 && transactionDepth == 0;
    public bool CanRedo => redo.Count > 0 && transactionDepth == 0;
    public string? UndoDescription => undo.Last?.Value.Description;
    public string? RedoDescription => redo.Count > 0 ? redo.Peek().Description : null;
    /// <summary>Incremented on every change; the document is dirty when it differs from the value at the last save.</summary>
    public long Version { get; private set; }
    public event EventHandler? Changed;

    public void Execute(IDocumentCommand command)
    {
        command.Execute(doc);
        if (openTransaction is not null) openTransaction.Add(command);
        else Push(command);
        redo.Clear();
        Touch();
    }

    /// <summary>Groups everything executed until the returned scope is disposed into one undo step. Scopes nest.</summary>
    public IDisposable BeginTransaction(string description)
    {
        if (transactionDepth++ == 0) openTransaction = new CompositeCommand(description);
        return new Scope(this);
    }

    /// <summary>Stops the next command from merging into the previous one (call at the end of a drag or a typing burst).</summary>
    public void SealLast() => mergeAllowed = false;

    public void Undo()
    {
        if (!CanUndo) return;
        var c = undo.Last!.Value;
        undo.RemoveLast();
        c.Undo(doc);
        redo.Push(c);
        mergeAllowed = false;
        Touch();
    }

    public void Redo()
    {
        if (!CanRedo) return;
        var c = redo.Pop();
        c.Execute(doc);
        undo.AddLast(c);
        mergeAllowed = false;
        Touch();
    }

    void Push(IDocumentCommand c)
    {
        if (mergeAllowed && undo.Last is { } last && last.Value.TryMerge(c)) return;
        undo.AddLast(c);
        mergeAllowed = true;
        while (undo.Count > Limit) undo.RemoveFirst();
    }

    void EndTransaction()
    {
        if (--transactionDepth > 0) return;
        var t = openTransaction!;
        openTransaction = null;
        if (t.Commands.Count > 0) { Push(t); SealLast(); }
    }

    void Touch() { Version++; Changed?.Invoke(this, EventArgs.Empty); }

    sealed class Scope(HistoryStack owner) : IDisposable
    {
        bool done;
        public void Dispose() { if (!done) { done = true; owner.EndTransaction(); } }
    }
}
