# Spike B result: libmspub bridge and C# interop

**Question:** can a .NET app use libmspub reliably, and what does it give us?

**Method:** `native/pubbridge` (C ABI, ~150 lines of C++) implements librevenge's `RVNGDrawingInterface` and serialises every callback to JSON. `spikes/PubInterop` calls it via `LibraryImport` (P/Invoke source generator) and summarises each corpus file.

**Results (2026-12-12, Linux x64, .NET 10):**

| libmspub | imported | partial/failed | malformed rejected |
|---|---|---|---|
| system 0.1.4, unpatched | 21 / 23 | 2 (SampleBrochure, SampleNewsletter: no output at all) | 3 / 3 |
| 0.1.6 (`33709dc`) + patch 0001 | **23 / 23** | 0 | 3 / 3 |

- **Root cause of the 2 failures:** an exception thrown while reading OLE metadata escapes and aborts the whole parse. LibreOffice doesn't hit this because it supplies its own compound-file stream implementation. Fixed by `native/patches/libmspub-0001-metadata-errors-not-fatal.patch`.
- **Speed:** largest file (SampleNewsletter, 4 pages, 1,712 events) parses in 25 ms, including JSON (debug build).
- **Content received** (SampleNewsletter): 4 pages, 63 text objects, 23,348 characters, 10 pictures as bitmap fills (1 JPEG, 9 WMF), 85 polygons/paths, solid/none/bitmap fills, 36 distinct property keys (positions/sizes in inches; text frame padding and column gap; span font, size, colour, language; paragraph alignment and margins).
- **Not received** (confirms the Phase 1 findings): linked-chain order and story offsets for text frames, master-page structure (masters are flattened onto pages: `startMasterPage` = 0), layout guides, scheme names, effects, RTL direction.

**Decisions:**
1. Use libmspub through `pubbridge` for the first importer, building our **own pinned and patched libmspub** rather than the system or vcpkg package.
2. The JSON event stream is an intermediate format: easy to test, version and diff.
3. libmspub's output is drawing-oriented (flattened masters, fixed line positions). The **structure-level importer** (stories, chains, masters, unknown-block preservation) needs our own reader of the Contents/Quill streams, alongside libmspub, cross-checked against it. That becomes Phase 5 work (ADR-0003).
