# ADR-0002: Document model

**Status:** Accepted (Phase 2, 2026-12-12). Implemented in `src/Microtay.Document`.

## Context
Publisher separates text content ("stories") from the frames that show it. One story flows through a chain of linked text boxes and can continue on another page; frames have their own columns and margins. A model that puts text inside the box can't represent linked frames, overflow, or import Publisher files faithfully (see `docs/publisher_document_engine.md`).

## Decision
- `Publication` owns pages, master pages, a scratch area, **stories** (by id), assets (by id), a colour scheme, metadata, and **foreign data** (ADR-0004).
- A `TextFrame` references a `StoryId`. The `Story` holds paragraphs and the ordered `FrameChain`. Text layout fills the chain in order; overflow is a computed state, not stored data.
- Shapes: `TextFrame`, `PictureFrame` (references an asset; crop), `AutoShape` (preset geometry + adjustments, optional story), `GroupShape`, `TableShape` (column widths, row heights, cells with stories, `RightToLeft`). Z-order is the list order on the page.
- **Units:** all lengths are `Emu` (`long`; 914,400 per inch, 12,700 per point, 360,000 per cm): the unit of Publisher's files and of Office drawing. Conversions are exact for in/pt/cm; there's no floating-point drift on save/load.
- **Identity:** `ObjectId` from a per-publication `IdAllocator`. Ids are stable across undo/redo and saves; imported ids can be reserved.
- **Formatting:** `CharacterFormat` and `ParagraphFormat` are immutable records. Character format has separate Latin and complex-script font, size, bold and italic (as Word and Publisher do), so Hebrew and English in one run can use different fonts. Styles are referenced by name.
- **Colours:** `ColorRef` is either `RgbColor` or `SchemeColor(slot, tint)`, so changing the scheme recolours the publication, as in Publisher.

## Consequences
- Commands (ADR-0007) edit the model; renderers and exporters only read it.
- Master pages are separate objects and can't be flattened. libmspub flattens them (ADR-0003), so the first importer produces pages without masters; the structure reader fixes this in Phase 5.
- Not yet modelled (planned, Phase 4): text styles collection, layout guides, baseline grid, mail-merge fields, building-block metadata, wrap polygons.
