# ADR-0008: PDF writer for production output

**Status:** Proposed. To be decided in Phase 4.

## Context
Spike C showed Skia's PDF backend draws Hebrew correctly and keeps text extractable, but embeds CFF/OpenType-CFF fonts (David CLM and many Hebrew fonts) as **Type 3**. That's poor for printing services and search. It has no PDF/X, CMYK output or tagged PDF.

## Options
1. Skia PDF for drafts plus a dedicated writer for production. Candidates: **PDFsharp 6** (MIT; whether it can draw pre-shaped glyph runs is not yet verified), or a purpose-built writer that emits the same glyph runs with FontFile3 (CFF) embedding, ToUnicode maps, `/ActualText` for RTL and niqqud clusters, and PDF/X-1a/X-4 output intents.
2. Skia only, converting CFF fonts to TrueType outlines before embedding (lossy hinting; licensing of converted fonts to check).

## Criteria
Hebrew text extraction in Acrobat and pdftotext, CFF embedding, CMYK and spot colours, PDF/X validation (veraPDF), file size, licence.
