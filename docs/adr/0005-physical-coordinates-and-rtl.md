# ADR-0005: Physical coordinates; how RTL is represented

**Status:** Accepted (Phase 2, 2026-12-12)

## Context
In a Hebrew publication, should the object at the top-right be at x = 0? Mirroring the coordinate system makes RTL "native" but breaks every file format (.pub, PDF, EMF, images are all left-origin), every import/export, and every measurement users read off the ruler against printed output.

## Decision
- **The model uses physical coordinates:** origin at the top-left of the page, x to the right, y down, in EMU. That's true for every document, Hebrew or not.
- **Direction is a property of content:** `ParagraphFormat.Direction` (Auto / LTR / RTL), `TableShape.RightToLeft` (column order), `Publication.Binding` (spread order and inside/outside margins) and `Publication.DefaultDirection` (for new text). `Auto` resolves by the first strong character (UAX #9 P2–P3, `IcuBidi.FirstStrongIsRtl`).
- **Alignment and indents are logical:** `Start`/`End`, `StartIndent`/`EndIndent`. Start means right in an RTL paragraph.
- **The UI mirrors the view only:** the ruler counts from the right in an RTL document; arrow-key nudges, the alignment buttons and *Bring forward* behave as a Hebrew user expects. These are mappings in the shell, never changes to stored coordinates.
- **Two-page spreads:** with `Binding.RightToLeft`, page 1 is on the left of the first spread and odd pages are on the left (Hebrew book order). Mirrored master pages and inside/outside margins follow binding.

## Consequences
- Imports with explicit left/right alignment are converted to logical Start/End once the direction is known (`PubImporter.FixDirection`). When the .pub direction is UNKNOWN, direction is inferred from the text, and the report counts inferred paragraphs.
