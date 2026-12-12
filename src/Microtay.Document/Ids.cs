namespace Microtay.Document;

/// <summary>Stable identity of a document object, unique within one publication.</summary>
public readonly record struct ObjectId(long Value)
{
    public override string ToString() => $"#{Value}";
}

/// <summary>Hands out object ids for one publication.</summary>
public sealed class IdAllocator
{
    long next;
    public IdAllocator(long start = 1) => next = start;
    public ObjectId Next() => new(next++);
    /// <summary>The id the next call to Next() returns (for saving).</summary>
    public long NextValue => next;
    /// <summary>Makes sure ids allocated later never collide with an id that came from a file.</summary>
    public void Reserve(ObjectId id) { if (id.Value >= next) next = id.Value + 1; }
}
