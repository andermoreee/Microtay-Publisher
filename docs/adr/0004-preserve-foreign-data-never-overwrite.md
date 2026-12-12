# ADR-0004: Preserve foreign data; never overwrite a user's original

**Status:** Accepted (Phase 2, 2026-12-12)

## Context
The brief: *"Never overwrite a user's original document without explicit confirmation."* and *"Never silently destroy unsupported objects. Provide compatibility warnings and preserve original files."* Import from .pub is lossy for now (`docs/compatibility_matrix.md`: 25 of 75 features not supported).

## Decision
1. **Original bytes travel with the document.** On import the whole .pub is stored as `ForeignData("pub", "original", bytes)` and is written into the native `.mtp` package. Nothing in the original is lost, even when we can't interpret it. (Implemented; tested on all 23 corpus files.)
2. **Opening a .pub never makes it the save target.** *Save* on an imported document asks for a new `.mtp` name. Saving back to `.pub` (once a writer exists) goes through *Save As* with an explicit warning, and the default is a new file name, never the source path.
3. **Compatibility report.** Every import produces a report: what was imported, what was approximated, and what was not imported, by category and count, in Hebrew. The user sees it after opening (a dismissable bar plus a detailed dialog) and can open it again from *File → Info*.
4. **Unknown objects get placeholders.** When an object is recognised but not supported, a locked, labelled placeholder (bounding box, name, "לא נתמך") is put in its place on the page, so the layout doesn't change silently. (Phase 5; libmspub doesn't give object identity yet.)
5. **All saves are atomic:** write to a temp file in the same folder, flush, then replace. If the target exists, keep the previous version as `~name.mtp.bak` until the new save succeeds.

## Consequences
- `.mtp` files that came from .pub are larger (they include the original).
- A later, better importer can re-import from the embedded original, so users benefit from importer improvements without needing the source file.
