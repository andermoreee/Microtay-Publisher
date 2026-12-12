# Spike C result: Hebrew and bidirectional text

**Question:** can one renderer (for screen, print and PDF) lay out Hebrew, English and mixed text correctly, and does exported PDF text remain usable?

**Pipeline tested:**
1. **Bidi (UAX #9):** the system ICU C API (`ubidi_*`), called from C# through function pointers (`IcuBidi.cs`). Windows 10 1903+ ships it as `icu.dll` (unversioned exports); Linux as `libicuuc.so.NN` (version-suffixed exports). There's no extra dependency to ship.
2. **Shaping:** HarfBuzz (HarfBuzzSharp 15.0) per visual run, with explicit direction.
3. **Drawing:** SkiaSharp 4.159 positioned text blobs carrying UTF-8 text and clusters, to PNG and to PDF (Skia PDF backend).

Test set: plain Hebrew, Hebrew with niqqud, Hebrew with an English product name and number, brackets and percentages, English with a Hebrew word, phone/date/time. Fonts: David CLM (OTF/CFF), Frank Ruehl CLM (TTF), Noto Sans Hebrew (TTF).

**Results (2026-12-12):**

| Check | Result |
|---|---|
| Visual order of mixed runs (UAX #9) | ✔ correct in all six samples (`results/hebrew_David_CLM.png`) |
| Bracket mirroring in RTL | ✔ `(בסוגריים)` and `[מרובעות]` drawn mirrored |
| Numbers inside Hebrew (`1,250`, `03-1234567`, `12/12/2026`, `14:30`, `3.5%`) | ✔ left to right, correctly placed |
| Niqqud (vowel points) positioning | ✔ marks placed on their letters (OpenType GPOS via HarfBuzz) |
| Fonts lacking Latin/digits (Noto Sans Hebrew) | ✖ boxes (`results/hebrew_Noto_Sans_Hebrew.png`). **Per-character font fallback is required** in the text engine |
| PDF text extraction, plain Hebrew and mixed text | ✔ correct characters; logical order correct in layout mode (`results/*.extracted.txt`) |
| PDF text extraction, niqqud | ◐ characters present but fragmented (marks separated) |
| PDF font embedding, TrueType fonts | ✔ embedded subset CID TrueType |
| PDF font embedding, **CFF/OTF fonts (David CLM)** | ✖ Skia embeds them as **Type 3** (vector, but poor for professional print and search) |

**Decisions:**
1. **Screen and raster rendering:** SkiaSharp + HarfBuzz + system ICU bidi. Confirmed for Phase 4.
2. **The text engine owns** bidi runs, font fallback (by script and by character coverage), line breaking (UAX #14, also from ICU `ubrk_*`), and justification. No UI-toolkit text layout is used for document content.
3. **PDF export is not settled.** Skia's PDF backend is acceptable for drafts. For production, Phase 4 evaluates a dedicated PDF writer with proper CFF embedding (FontFile3), ActualText/Tagged PDF for RTL and niqqud, and CMYK/PDF-X. Candidates: PDFsharp 6, or a purpose-built writer that draws the same glyph runs. The internal representation (positioned glyph runs + source text + clusters) is already independent of the backend.
4. ICU on Windows means a minimum of **Windows 10 version 1903**, which is within the brief (Windows 10/11).
