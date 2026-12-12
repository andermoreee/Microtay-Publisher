# ADR-0006: Text engine

**Status:** Accepted (Phase 2, 2026-12-12). Evidence: `spikes/HebrewText/RESULT.md`.

## Decision
The document text engine (`Microtay.Text`, extended in Phase 4) owns the whole pipeline. Nothing is delegated to WPF, DirectWrite or Skia's paragraph module:

1. **Itemisation:** paragraph → runs by format, script, and bidi level. Bidi uses the **system ICU** `ubidi_*` C API (UAX #9), loaded at run time: `icu.dll` on Windows 10 1903+, `libicuuc.so.N` on Linux. (Implemented: `IcuBidi.VisualRuns`, `FirstStrongIsRtl`.)
2. **Font selection and fallback:** the complex-script font for Hebrew/Arabic runs, the Latin font for the rest; per-character fallback when a glyph is missing (the spike showed Noto Sans Hebrew has no digits or Latin, which rendered as boxes).
3. **Shaping:** HarfBuzz (HarfBuzzSharp) per run with explicit direction and language: niqqud positioning, ligatures and kerning come from the font's OpenType tables.
4. **Line breaking:** ICU line-break iterator (UAX #14) plus Publisher rules (hyphenation off for Hebrew by default; Latin hyphenation later). Lines are filled in *logical* order, then each line is reordered visually (UAX #9 L1–L4).
5. **Justification:** stretch spaces. For Hebrew, there's no kashida and letters are never stretched. Distribute and last-line options come later.
6. **Frame flow:** columns, then next frame in the story's chain, then overflow indicator. Text wrap around shapes (bounding box first, then tight wrap).
7. **Output:** positioned glyph runs carrying the source text and cluster map. The renderer draws them to the screen, to a printer, or to PDF (ADR-0008); PDF text stays searchable and copyable.

## Consequences
- Windows 10 1903 is the minimum OS version.
- Results are identical on screen, print and PDF because all three take the same glyph positions.
- Hard work moves into our code (line breaking, justification, fallback); it's covered by golden-image and text-extraction tests.
