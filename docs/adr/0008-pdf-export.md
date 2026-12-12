# ADR-0008: PDF writer for production output

**Status:** Accepted (Phase 4, 2026-12-12). Skia stays the PDF export for version 0.1, labelled as a draft. Production output gets a purpose-built writer that consumes the same glyph runs. That writer is scheduled for after Phase 5 and is not built yet.

## Context
Spike C showed that Skia's PDF backend draws Hebrew correctly and keeps text extractable. It has no PDF/X, CMYK output or tagged PDF. Phase 4 measured the export with poppler's `pdffonts` and `pdftotext`; the cases are in `tests/Microtay.Tests/PdfExportTests.cs`, so any change in them is noticed.

| Case | Result |
|---|---|
| TrueType Hebrew fonts (Frank Ruehl CLM, Miriam CLM, Noto Sans Hebrew) | Embedded as CID TrueType, Identity-H, subset, with ToUnicode. Text is searchable. |
| CFF-based OpenType fonts (David CLM; Inter, used for Latin fallback here) | Embedded as **Type 3** (glyph procedures). Text is still searchable, but print services and preflight tools treat Type 3 badly. |
| Hebrew with brackets, e.g. `מוצר (חדש)` | Extracts correctly. |
| Brackets around Latin text in a Hebrew line, e.g. `תוכנה (Publisher) חדשה` | Brackets come out mirrored and misplaced. Text sits in the PDF in visual order with no `/ActualText`, and the reader does not rebuild the order of neutral characters between scripts. |
| Niqqud | Draws correctly; extraction may split a letter from its marks (observed: `ָׁש לֹום`). |
| Page-number fields | Each page prints its own number (tested per page with `pdftotext -f N`). |

## Decision
1. **Version 0.1: Skia PDF.** The command is labelled "ייצוא ל-PDF (טיוטה)" and its tooltip names the limits above. The export goes through a temporary file, so a failed export never replaces an existing PDF.
2. **Production: our own PDF writer** (new project `Microtay.Pdf`), fed the `LaidOutRun` glyph runs the screen renderer already produces (one shaping path, ADR-0006). It will do the following:
   - embed CFF as FontFile3 (CIDFontType0C) and TrueType as CIDFontType2;
   - write a ToUnicode map, and `/ActualText` on right-to-left runs and on niqqud clusters;
   - support CMYK and spot colours;
   - write PDF/X-4 (and X-1a where required) output intents;
   - write a tagged structure later.
3. **PDFsharp was not evaluated further.** A writer that takes our pre-shaped glyph runs unchanged is needed either way, and whether PDFsharp 6 accepts glyph-id input remains unverified. Option 2 (convert CFF to TrueType before Skia embeds it) is rejected: it is lossy, adds a font-licensing question, and fixes neither `/ActualText` nor PDF/X.

## Consequences
- Until the production writer exists, documents for commercial printing should use TrueType fonts. The Type 3 limitation is stated in the UI.
- Acceptance checks for the writer, using the criteria below: `pdffonts` shows no Type 3; `pdftotext` returns logical-order Hebrew with correct brackets and niqqud; veraPDF validates PDF/X-4. Acrobat behaviour is checked when a Windows machine with Acrobat is available (UNKNOWN until then).

## Criteria (unchanged)
Hebrew text extraction in Acrobat and pdftotext, CFF embedding, CMYK and spot colours, PDF/X validation (veraPDF), file size, licence.
