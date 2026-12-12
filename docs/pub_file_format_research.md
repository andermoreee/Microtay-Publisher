# Microsoft Publisher .PUB file format: research and feasibility

Status: Phase 1 research, 2026-12-12. Evidence tags are defined in `README.md`.

> **Bottom line**
> - **Reading .PUB (Publisher 2002 to 365): feasible, with gaps.** A reverse-engineered reader (libmspub, MPL-2.0) has existed since 2012 and is maintained (0.1.6, Nov 2026). It covers the main structures. A second, independent reader (Repub, Rust, MIT/Apache) appeared in 2026.
> - **Reading Publisher 97/98/2000: partial.** libmspub has separate, simpler parsers for these versions.
> - **Writing .PUB that real Publisher opens: unproven.** No published writer is known to produce files that Microsoft Publisher opens; Repub's experimental writer is verified only by re-importing into itself. Microsoft has published **no specification** of the .PUB format.
> - **Recommendation:** treat .PUB as an **import** format. Save to a native, fully specified format, plus PDF and images. Develop a "patch-in-place" .PUB writer as a separate research track, and only ship it once files are verified in a real copy of Publisher.

---

## 1. Sources

| Source | What it is | Status |
|---|---|---|
| libmspub (github.com/LibreOffice/libmspub, ~16,500 lines of C++) | Reverse-engineered reader used by LibreOffice, Scribus, Inkscape and Pubwork | Read and analysed here [SRC:libmspub] |
| Repub `crates/repub-format-pub/docs/00–04` (github.com/lukem570/repub) | Implementer's guide written as C structs, with a "no unknown blocks" ledger of unresolved bytes. Its authors state it is cross-checked against libmspub **and Ghidra analysis of MSPUB.EXE** | Read here [SRC:repub-docs]. ⚠ Provenance: built partly from disassembly of Microsoft's binary, see §9 |
| Apache POI HPBF (`poi-scratchpad/.../hpbf`) | Java, mostly text extraction, abandoned ~2008 | Cloned. Minor value |
| Pubwork (github.com/Daffyllas/pubwork, MPL-2.0) | Browser app; libmspub compiled to WebAssembly, plus a 243-line patch (gradients, legacy WordArt, linked-box story offsets) | Read here [SRC:pubwork] |
| [MS-CFB] Compound File Binary format | Official Microsoft spec of the container | Applies [SPEC]; learn.microsoft.com was blocked here, so I worked from secondary knowledge and libraries (olefile) |
| [MS-ODRAW] Office Drawing Binary format ("Escher"/OfficeArt) | Official Microsoft spec for shape records | Applies to `Escher/*` streams [SPEC]. Same blocking applies |
| Publisher VBA object model (github.com/MicrosoftDocs/VBA-Docs, 1,704 Publisher pages) | Official API documentation | Describes the logical model, not bytes [DOC-VBA] |
| Steve-Parker.org "Publisher Reverse Engineering" (2007) | Early independent attempt | Search summary only [WEB] |
| Aspose.PUB (commercial) / "Aspose.PUB FOSS" (MIT, "coming soon") | Commercial reader/converter | Search summary: read/convert only, no .PUB save [WEB] |

## 2. Container

- **Publisher 98 and later: an OLE2 / Compound File Binary (CFB) file.** The magic bytes are `D0 CF 11 E0 A1 B1 1A E1`, and the root CLSID observed was `00021201-0000-0000-00C0-000000000046` [OBS: fdo59355-1.pub]. CFB is fully specified by Microsoft in [MS-CFB], so the container is *not* a blocker. Mature libraries exist: OpenMcdf (.NET, MPL), olefile (Python), cfb (Rust), and the POIFS library in Apache POI.
- Streams observed in all 20 files that libmspub handles with its 2002+ parser [OBS: corpus]:

| Stream | Purpose | Notes |
|---|---|---|
| `Contents` | Document structure: pages, shapes, tables, groups, fonts, palette, border art | Proprietary "block/chunk" encoding (§3) |
| `Quill/QuillSub/CONTENTS` | All text ("stories") and text formatting | Proprietary "CHNKINK" chunk container (§4); the name comes from Microsoft's "Quill" text engine [INFERRED from the stream name] |
| `Quill/QuillSub/CompObj` (86 B) | OLE class identity of the text sub-storage | Standard |
| `Escher/EscherStm` | Shape geometry, fill, line, shadow, picture references | OfficeArt records per [MS-ODRAW] |
| `Escher/EscherDelayStm` | Image bytes (BLIPs) | PNG/JPEG/JPEG-CMYK/TIFF/DIB/PICT stored raw; WMF/EMF zlib-compressed [SRC:libmspub MSPUBParser.cpp:367-445] |
| `Envelope` | Envelope/print settings | 0 bytes in every sample. Layout UNKNOWN |
| `Internal` | Small flag block | Layout UNKNOWN (Repub ledger U4) |
| `\x05SummaryInformation`, `\x05DocumentSummaryInformation` | Standard OLE property sets (title, author, …) | Specified in [MS-OLEPS]; libmspub reads them |

- **Compression:** the format as a whole is not compressed, beyond the CFB sector layout. Inside it, **WMF/EMF metafiles are zlib-deflated** [SRC:libmspub `inflateData`]. Repub ledger item U3 asks whether a Quill chunk flag (always `0x01000000`) signals compression; that is UNKNOWN.
- **Publisher 1.0–3.0 / 95** files are not CFB. libmspub rejects them, and their structure is UNKNOWN to this research.

## 3. Version detection and the `Contents` stream

**Version detection** [SRC:libmspub MSPUBDocument.cpp `getVersion`]:
- `Contents` must start with `E8 AC vv 00`.
- `vv = 0x2C` means "2k2", Publisher 2002 and later. Files saved by **Publisher 2010** in our corpus still use 0x2C [OBS: Sample_2010.pub, Sample2_2010.pub].
- `vv = 0x22` means "2k". If a Quill stream is present, libmspub uses the Publisher 2000 parser; if not, it uses the Publisher 97/98 parser.
- No other version bytes are known. Whether Publisher 2013–365 ever write anything other than 0x2C is UNKNOWN; none of our samples were made by those versions, and this is a corpus gap.

**`Contents` layout** [SRC:libmspub MSPUBParser.cpp:447-546; SRC:repub-docs 00/01]:
- **Header:** 0x1A bytes, then a `u32 trailerOffset` at offset 0x1A. The first 26 bytes are not interpreted beyond the magic (Repub ledger U1).
- **Trailer:** `u32 length`, then three blocks. The one of type `0x90` or `0x8A` is the **chunk directory**.
- **Chunk directory:** a sequence of chunk records `{type, offset, parentSeqNum}`. A record's index in the directory is its **SeqNum**, and the SeqNum equals the Escher shape id (`spid`).
- **Block encoding:** every block is `u8 id, u8 type, data`. The data length depends on the type: 0, 2, 4, 8, 16 or 24 bytes, or variable with a leading `u32` length for container and string types `0x80, 0x82, 0x88, 0x8A, 0x90, 0x98, 0xA0, 0xC0`. The size table is in [SRC:libmspub MSPUBParser.cpp:210-251].
- **Chunk types** [SRC:libmspub MSPUBContentChunkType.h]: SHAPE `0x01`, TABLE `0x10`, ALTSHAPE `0x20`, GROUP `0x30`, LOGO `0x31`, PAGE `0x43`, DOCUMENT `0x44`, BORDER_ART `0x46`, PALETTE `0x5C`, CELLS `0x63`, FONT `0x6C`. The source comment says: "Please fill this in … as you discover what a given chunk type means". In other words, other chunk types exist and are UNKNOWN.
- **Known block IDs** [SRC:libmspub MSPUBBlockID.h], selected:
  - Document: width/height in EMU, page list.
  - Page: shape list, background shape, master-page name/applied-master name.
  - Shape: width/height, crop, text id, border-art id, vertical alignment.
  - Table: rows, columns, row/column size array, cells chunk.
  - Characters: bold, italic, underline, size, colour, font index, locale, small caps, all caps, outline, shadow, emboss, engrave, scaling, super/subscript.
  - Paragraphs: alignment, line spacing, space before/after, indents, drop caps, tabs, list info (bullet char, numbering type and delimiter, restart).
- **Units:** EMU (914,400 per inch; 12,700 per point). Angles are 16.16 fixed point [SRC:repub-docs 00].

## 4. Text: the Quill stream

- **Container:** starts with `"CHNKINK "`. A directory of 24-byte chunk references begins at 0x18 (`u16 marker, char[4] name, u16 id, u32 ?, char[4] name2, u32 offset, u32 length`), and directories are chained by a "next" offset [SRC:libmspub MSPUBParser.cpp:1006-1071; OBS: tools/quillchunks.py].
- **Chunk names observed** [OBS: Sample.pub, SampleNewsletter.pub, Sample2000.pub]: `TEXT`, `STSH`×3, `FDPP`, `FDPC`, `SYID`, `SGP `, `INK `, `BTEP`, `BTEC`, `FONT`, `TCD `, `TOKN`×n, `STRS`, `MCLD`, `PL  `.

| Chunk | Meaning | Status |
|---|---|---|
| `TEXT` | All story text, concatenated, **UTF-16LE** (2 bytes per character) | Read [SRC] |
| `STRS` | Length of each story (in characters) | Read [SRC]. libmspub's own comment calls the layout an assumption |
| `SYID` | Story IDs; links a shape's "text id" to a story | Read [SRC] |
| `FDPC` / `FDPP` | Character / paragraph formatting runs (512-byte pages, like Word's FKPs) | Read [SRC]. Only part of each record is mapped (Repub U8/U9) |
| `STSH` | Style sheets. libmspub only reads the 2nd one, as default styles | Partial |
| `FONT` | Font table (names, embedded EOT fonts) | Read [SRC]; embedded fonts are passed through as EOT |
| `TCD ` | Table-cell text boundaries | Read [SRC] |
| `PL  ` | Text colour palette | Read [SRC] |
| `TOKN`, `MCLD`, `SGP `, `INK `, `BTEP`, `BTEC` | Not interpreted by libmspub. `BTEP`/`BTEC` look like bin tables for FDPP/FDPC by analogy with Word [INFERRED] | **UNKNOWN** |

- **Hebrew/RTL text:** the text is UTF-16, so Hebrew characters survive. However:
  - **libmspub maps no paragraph-direction (RTL) property.** No such block ID exists in MSPUBBlockID.h.
  - The VBA model shows that Publisher stores direction per text range (`PbTextDirection`: LeftToRight=1, RightToLeft=2, Mixed) [DOC-VBA].
  - **Where direction is stored in the file is UNKNOWN.** Finding it requires paired test files (same text, LTR vs RTL) made in real Publisher. This is the single most important unknown for a Hebrew-first product.
  - The locale ID (`LOCALE_ID 0x12`) *is* parsed, so a Hebrew language tag (1037) can be read [SRC].
- **Linked text boxes:** a story can span several boxes. libmspub exposes text per shape but not reliably *where in the story each box starts*. Pubwork patched libmspub to expose "which story this box shows and where it starts, so linked boxes can flow" [SRC:pubwork libmspub.patch]. Our own conversion of SampleNewsletter.pub with stock LibreOffice shows overflowing and duplicated text in linked columns ([image](images/lo_import_SampleNewsletter_p1-1.png)) [OBS]. **Conclusion:** we must lay out text ourselves from the story; we cannot trust the importer's line breaks.

## 5. Shapes, images, tables: the Escher streams

- `EscherStm` follows the OfficeArt record format ([MS-ODRAW]): containers, shape records with `spid`, and FOPT property tables.
- **Properties libmspub applies** [SRC:libmspub MSPUBParser.cpp, `FIELDID_*`]:
  - Geometry: rotation, flips, preset shape type plus adjust values 1–3, custom geometry (vertices, segments, guides), wrap polygon.
  - Fill: solid, gradient (angle, focus, shade array), picture/texture, opacity, back colour.
  - Line: width, colour, dashing, end caps, arrowheads; separate top/left/bottom/right lines for border-art boxes.
  - Shadow: type, colour, offsets, opacity.
  - Text: margins, column count and spacing.
  - Picture: brightness, contrast, recolour, crop.
- **Not applied** (Repub U11; libmspub silently ignores them): 3-D, glow, reflection, soft edges, bevel, perspective, Office-2010+ effects.
  - Modern Publisher (2010+) offers Shadow/Reflection/Glow/Soft Edges/Bevel/3-D Rotation in the ribbon [SPEC-UI: `ObjectEffectGlowGallery`, `ReflectionGallery`, `_3DRotationGallery` …].
  - How these effects are stored is **UNKNOWN**. Possibly they are FOPT properties from the 2010+ OfficeArt extensions, or extra blobs.
- **Legacy WordArt** stores its text in FOPT `gtext` properties. Upstream libmspub ignores it; Pubwork's patch reads it [SRC:pubwork].
- **Images:** BLIP types EMF, WMF, PICT, JPEG, JPEG-CMYK, PNG, DIB, TIFF [SRC]. The original image bytes are kept, so lossless round-trip of images is possible.
- **Tables:**
  - Rows, columns, row heights and column widths, and merged cell ranges (start/end row/col) are read [SRC MSPUBParser.cpp:785-930].
  - Per-cell fill and borders are partly read; cell margins are TODO (`0x09–0x0e`).
  - Diagonal cell splits (`BordersDiagonalPublisher`, `CellDiagonalsGallery` exist in the UI) are UNKNOWN in the file.
- **Border art** (Publisher's decorative picture borders) is read, with images and stretch flags [SRC parseBorderArtChunk].

## 6. Pages, masters, document

- Page width and height in EMU live in the document chunk. **All pages share one size**: there is no per-page size in libmspub, which matches Publisher's model where page size is per publication [DOC-VBA `PageSetup`].
- Page types are normal/master/scratch, by sequence-number mapping [SRC getPageTypeBySeqNum]. The VBA model also has `pbPageLeftPage`/`pbPageRightPage`/`pbPageScratchPage` [DOC-VBA PbPageType].
- Master pages: libmspub reads `THIS_MASTER_NAME`/`APPLIED_MASTER_NAME` and applies master shapes [SRC]. Two-page masters and "ignore master" flags are UNKNOWN.
- **The scratch area** (objects parked off-page) exists in the model (`ScratchArea` object [DOC-VBA]). Whether libmspub preserves scratch-area objects is UNKNOWN; an importer must not drop them.
- **Not found in any reader:**
  - layout guides (margin/column/row/baseline guides), ruler guides
  - colour scheme / font scheme *names*
  - sections and page numbering formats
  - mail-merge data-source links, hyperlinks, bookmarks, alt text, building-block metadata
  - print settings and commercial-print settings (CMYK, spot colours), web-mode properties

  All of these are **UNKNOWN in the file**, though known to exist in the model [DOC-VBA: LayoutGuides, RulerGuides, ColorScheme, Sections, MailMerge, Hyperlinks, AdvancedPrintOptions, Plates, WebPageOptions].

## 7. Practical verification in this environment

- **Corpus:** 26 files were collected (see `test_corpus_manifest.md`). 23 are valid; 3 are malformed crash samples that are correctly rejected.
- **Conversion:** all 23 valid files convert with LibreOffice 24.2 (libmspub 0.1.4).
- **Fidelity is visibly imperfect** [OBS]:
  - SampleNewsletter: linked text columns overflow and overlap, and the masthead text runs past its frame.
  - SampleBrochure: text overflows its panel.

  Some of this may come from font substitution, since the original fonts aren't installed. Even so, the failures are structural. Screenshots: `images/lo_import_SampleNewsletter_p1-1.png`, `images/lo_import_SampleBrochure_p1-1.png`.
- **No reference renderings** from real Publisher were available, so a visual diff against "truth" was not possible.
- Tools written: `../tools/research/pubinspect.py` (lists streams, version byte, metadata) and `../tools/research/quillchunks.py` (lists the Quill chunk directory).

## 8. Feasibility of writing .PUB

| Approach | Description | Risk | Verdict |
|---|---|---|---|
| A. Native writer from scratch | Emit CFB plus Contents/Quill/Escher for any document | **Very high.** Every field we don't understand (Repub ledger U1–U11; UNKNOWN chunk types; `TOKN`/`MCLD`) must get a value that real Publisher accepts. There is no spec, and no way to test without real Publisher | Research only |
| B. Patch-in-place (round-trip) | Keep the original file's bytes; change only structures we fully understand (text runs, positions, colours); copy everything else unchanged | High but bounded. Edits stay local and unknown data is kept byte-for-byte | **Most promising .PUB save path.** Requires a reference Publisher install for every test |
| C. Import-only .PUB | Open .PUB, then save as the native format / PDF / images; never overwrite the .pub | Low | **Ship this first** |
| D. Export through an intermediate format | e.g. ODG/IDML/DOCX | Medium; lossy | Optional export targets |

Hard rules carried into later phases:
- Never overwrite the original .pub without explicit confirmation.
- Keep unparsed blocks and streams verbatim.
- Show a compatibility report on every import.
- Label saving to .PUB "experimental" until it is verified in Microsoft Publisher.

## 9. Legal notes (not legal advice)

- Interoperability reverse engineering of *file formats* is a widely relied-on practice; libmspub has been shipped by LibreOffice since 2012.
- Repub states it used **Ghidra disassembly of MSPUB.EXE**. Microsoft's licence terms restrict reverse engineering of its software, and whether the EU Software Directive interoperability exception or other doctrines apply depends on jurisdiction.
- **Recommendation:** use libmspub (MPL-2.0) and our own observations of files as primary sources. Treat Repub's docs as a cross-reference and do not copy them verbatim. Get legal review before relying on knowledge derived from disassembly. Record where each piece of format knowledge came from (the source tags in this document).

## 10. UNKNOWN list (to resolve with paired test files from real Publisher)

1. Where paragraph/run **text direction (RTL)** is stored. **Critical.**
2. Contents header bytes 0–0x19; `Internal` and `Envelope` streams.
3. Quill chunks `TOKN`, `MCLD`, `SGP `, `INK `, `BTEP`, `BTEC`; the full FDPC/FDPP/STSH records.
4. Unmapped chunk types and block IDs: guides, sections, schemes, hyperlinks, alt text, mail merge, print settings.
5. Storage of Office-2010+ effects (glow, reflection, bevel, 3-D, soft edges, artistic picture styles).
6. Whether Publisher 2013/2016/2019/2021/2024/365 change the format (all known samples are ≤2010).
7. Two-page masters, ignore-master flags, scratch area, page numbering format and sections.
8. How Publisher reacts to unknown or invalid values (needed for any writer).
