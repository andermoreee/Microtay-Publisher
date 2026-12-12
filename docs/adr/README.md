# Architecture decision records

Each record states one decision, why it was made, what was rejected, and its consequences. Status: *Accepted* (in force), *Proposed* (open; to be settled by the named phase), *Superseded*.

| # | Decision | Status |
|---|---|---|
| [0001](0001-application-stack.md) | .NET 10 + WPF shell; document content drawn by our own Skia renderer | Accepted |
| [0002](0002-document-model-story-frame.md) | Document model: stories separate from frames; EMU units; immutable formats | Accepted |
| [0003](0003-pub-import-via-libmspub-bridge.md) | .pub import through a pinned, patched libmspub behind a C ABI; own structure reader later | Accepted |
| [0004](0004-preserve-foreign-data-never-overwrite.md) | Keep original bytes; never overwrite a .pub; report everything not imported | Accepted |
| [0005](0005-physical-coordinates-and-rtl.md) | Physical page coordinates; RTL as a property of text, tables and binding | Accepted |
| [0006](0006-text-engine.md) | Text engine: ICU bidi + HarfBuzz + Skia, with our own font fallback and line breaking | Accepted |
| [0007](0007-command-based-history.md) | All edits are reversible commands on one history stack | Accepted |
| [0008](0008-pdf-export.md) | Skia PDF as draft export for v0.1; own production writer (CFF, `/ActualText`, PDF/X) later | Accepted |
| [0009](0009-native-format.md) | Native format `.mtp` (zip package); styles, fields, wrap and AutoRecover in Phase 4 | Accepted; master pages open |
