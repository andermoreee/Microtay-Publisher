# ADR-0007: Command-based history (undo/redo)

**Status:** Accepted (Phase 2, 2026-12-12). Implemented in `src/Microtay.History`, tested in `tests/Microtay.Tests/HistoryTests.cs`.

## Decision
- **Every** change to a document goes through an `IDocumentCommand` (`Execute`, `Undo`, Hebrew `Description` for the Undo/Redo menu). Nothing in the UI edits the model directly.
- `HistoryStack` keeps undo and redo lists. A new command clears redo. The default limit is 500 steps.
- **Merging:** consecutive commands may merge (`TryMerge`): for example, 30 mouse-move steps of one drag become a single *Move* step. `SealLast()` ends merging at mouse-up, so two drags stay two steps.
- **Transactions:** `BeginTransaction(description)` groups several commands (for example, *Paste* adds shapes and a story) into one undo step; scopes can nest, and only the outermost scope commits.
- Commands identify objects by `ObjectId`, not by reference, so they survive delete/undo cycles.
- `Version` increments on every execute, undo, or redo. Autosave and the "modified" marker use it.

## Consequences
- Every feature is defined together with its command and tests, so undo is never an afterthought.
- Commands are the natural unit for autosave journals and, later, macro recording.
