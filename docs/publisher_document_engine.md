# Publisher's document model, and the engine Microtay needs

**Primary source [DOC-VBA]:** Microsoft's Publisher VBA object model reference (1,704 pages, github.com/MicrosoftDocs/VBA-Docs, `api/Publisher.*`). It is the most authoritative public description of what a Publisher document *contains*. It is cross-checked against what the file parsers read [SRC].

## 1. Object hierarchy (Publisher's logical model)
```
Application
└─ Document  (one publication; PageSetup, ColorScheme, font scheme, LayoutGuides, Sections,
   │          Stories, TextStyles, MasterPages, ScratchArea, MailMerge, Tags, Plates (print separations),
   │          AdvancedPrintOptions, WebNavigationBarSets, BuildingBlocks, PublicationType/Layout)
   ├─ Pages ── Page (PageType: left/right/master/scratch; Background; RulerGuides; Shapes; Master applied)
   │           └─ Shapes ── Shape
   ├─ MasterPages ── Page (+ HeaderFooter)
   ├─ ScratchArea ── Shapes
   └─ Stories ── Story (StoryType: TextFrame / Table / ContinuedFrom / ContinuedOn)
                 └─ TextRange (Font, ParagraphFormat, DropCap, TabStops, Fields, Hyperlinks, PhoneticGuide)
```
**Shape kinds** [DOC-VBA PbShapeType, 31 values]: AutoShape, Callout, CatalogMergeArea, Chart, Comment, Embedded OLE, Form control, Freeform, Group, Group wizard, Line, Linked OLE, Linked picture, Media, OLE control, Picture, **Placeholder** (empty picture frame), Table, **TextEffect (WordArt)**, **TextFrame**, plus 10 web shapes (check box, command button, hot spot, HTML fragment, list box, multi-line text box, navigation bar, option button, single-line text box, web component).

**Shape sub-objects:**
- FillFormat, LineFormat, ShadowFormat, ThreeDFormat, Glow, Reflection, SoftEdge
- PictureFormat (crop, brightness, contrast, recolour, transparency colour)
- TextFrame (margins, columns, autofit, vertical alignment, orientation, continued notices)
- WrapFormat (None / Square / Tight / Through / TopAndBottom, plus wrap side) [DOC-VBA PbWrapType]
- Adjustments, ShapeNodes (freeform points), ConnectorFormat, CalloutFormat
- BorderArtFormat, Hyperlink, LinkFormat, OLEFormat, Tags
- Rotation, flips, z-order position, lock aspect ratio, AlternativeText

## 2. Engine subsystems, Publisher behaviour → Microtay requirement
Statuses: **Req** = required for v1; **Later** = planned; **Pres** = must at least be *preserved* through .PUB import even if not editable.

| Subsystem | Publisher behaviour (evidence) | Microtay requirement | Status |
|---|---|---|---|
| **Units** | EMU internally (914,400/inch) [SRC]; UI units inch/cm/pica/pt/pixel… [DOC-VBA PbUnitType] | Store EMU integers, matching .PUB exactly; display any unit | Req |
| **Publication / page setup** | One page size per publication; orientation; layout types: full page, booklet, envelope, folded card, multiple pages per sheet, labels, business cards [DOC-VBA PageSetup, PbPublicationLayout; WEB] | Same, plus an imposition model for booklets and n-up | Req |
| **Pages** | Pages are left/right in spreads; insert/duplicate/delete/move/rename; sections restart numbering, with number formats [DOC-VBA PbPageNumberFormat, Sections] | Ordered page list; spreads; sections; RTL binding (right-to-left spreads) | Req |
| **Master pages** | Many masters; single or two-page; applied per page; objects and background inherited; header/footer live on masters; page-number fields [WEB; DOC-VBA] | Same, plus a per-page "ignore master" flag | Req |
| **Scratch area** | Off-page objects shared by all pages [DOC-VBA ScratchArea] | Stored; preserved | Req |
| **Guides** | Margin, column/row grid, baseline (with offset), ruler guides; per master [DOC-VBA LayoutGuides, RulerGuides] | Same | Req |
| **Text model** | **Stories** are independent of frames; a story flows through a chain of TextFrames ("continued on/from"); tables are stories too [DOC-VBA PbStoryType] | Story ↔ frame-chain model; layout engine flows text through chains, columns and wrap exclusions | Req |
| **Character formatting** | Font (Latin + complex-script font), size, bold/italic, 18 underline types, colour (incl. scheme colours, tints), super/sub, small/all caps, outline/shadow/emboss/engrave, scaling, tracking, kerning, OpenType features (ligatures, number styles, stylistic sets, swash) [DOC-VBA Font; SPEC-UI Typography; SRC] | All of this; **separate font settings for Hebrew (complex script) and Latin text**, as in Word | Req (OpenType Later) |
| **Paragraph formatting** | Alignment incl. distributed; indents; line spacing (single/1.5/double/exactly/multiple) [DOC-VBA PbLineSpacingRule]; space before/after; tabs with leaders; bullets/numbering; drop caps; widow/orphan control; keep together; **text direction LTR/RTL/mixed** [DOC-VBA PbTextDirection]; baseline alignment | All; **Unicode bidi (UAX #9)** per paragraph | Req |
| **Styles** | Named text styles; import from another publication [SPEC-UI; DOC-VBA TextStyles] | Paragraph + character styles | Req |
| **Autofit / overflow** | None / Shrink on overflow / Best fit (+ grow box) [DOC-VBA PbTextAutoFitType]; overflow indicator; autofit boxes cannot be linked [WEB] | Same | Req |
| **Fields** | Page number, page count, date/time, mail-merge fields, business-information fields [DOC-VBA Fields, PbFieldType] | Same (mail merge Later) | Req |
| **Pictures** | Embedded or linked; crop (rectangular and to shape); fit/fill; recolour; brightness/contrast; transparent colour; compress; captions; placeholders; swap [SPEC-UI; DOC-VBA PictureFormat] | Same; formats: PNG/JPEG/TIFF/BMP/GIF/SVG/EMF/WMF | Req |
| **Shapes** | ~180 Office preset AutoShapes with adjust handles; lines/arrows/connectors; freeforms with edit points; fills (solid, gradient, texture, pattern, picture); line (weight, dash, compound, arrows); shadow; Office 2010 effects (glow, reflection, soft edges, bevel, 3-D) [SPEC-UI; SRC] | Presets from the OOXML preset geometry definitions (ECMA-376, openly specified, the same 21600-unit shapes as Escher [SRC:repub-docs 03]); effects Later but **Pres** | Req |
| **Tables** | Rows/columns, merge/split, **diagonal cell split**, borders, fills, cell margins, 9-way alignment, vertical text, grow-to-fit, table formats [SPEC-UI] | All | Req |
| **WordArt** | Classic WordArt (text on a warped shape, gtext) **and** modern text effects on text boxes [SPEC-UI; SRC:pubwork] | Both; classic WordArt rendered as a path | Req |
| **Grouping, z-order** | Group/ungroup, nested groups; bring/send forward and to front/back [SPEC-UI] | Same | Req |
| **BorderArt** | Decorative image borders around boxes [SRC parseBorderArtChunk] | Same; built-in set needs original art (not Microsoft's) | Later / Pres |
| **Schemes** | Colour scheme: main + 5 accents + hyperlink + followed hyperlink [SRC:repub-docs]; font scheme (major/minor); scheme colours stay live references [SRC] | Same; colour references kept symbolic | Req |
| **Building blocks** | Page parts, calendars, borders & accents, ads, business info; user library [SPEC-UI] | Library of reusable groups | Later |
| **Business information** | Named sets (name, title, org, address, phone, email, tagline, logo) inserted as fields [SPEC-UI `BusinessInfoGallery`] | Same | Later |
| **Mail / email / catalogue merge** | CSV/Excel/Outlook sources; text and picture fields; preview; merge to print, new publication or email [SPEC-UI; DOC-VBA MailMerge] | Same (Outlook Later) | Later |
| **Printing** | Page ranges; n-up; booklet imposition; duplex; crop marks, bleed marks, allow bleeds; composite RGB/CMYK, separations (Plates), spot colours [WEB; DOC-VBA AdvancedPrintOptions, Plates, PbColorModel] | Win32/XPS printing with imposition; marks; CMYK PDF Later | Req |
| **PDF/XPS export** | Options: optimise for (minimum size / standard / high-quality / commercial press), page range, include document properties, accessibility tags [WEB; DOC-VBA PbFixedFormatIntent] | PDF with embedded subset fonts, real text (searchable, RTL-correct ActualText), PDF/X Later | Req |
| **Image export** | PNG/JPEG/GIF/TIFF/BMP/EMF per page, with resolution [WEB] | Same | Req |
| **Design Checker** | Flags overflow, empty frames, off-page objects, low-resolution images, missing fonts, RGB in CMYK jobs | Same, in Hebrew | Later |
| **Web mode** | Legacy web publications (nav bars, form controls) | **Pres only** (import/preserve; no editing) | Pres |
| **Metadata** | OLE summary info (title, author, …) [SRC] | Same | Req |
| **Undo/redo** | Multi-level [WEB] | Command-pattern history, unlimited (memory-capped), coalescing typing | Req |

## 3. Hebrew / bidi requirements for the text engine (Microtay-specific)
1. Paragraph base direction LTR, RTL or *auto* (first strong character). Running text uses the Unicode Bidirectional Algorithm (UAX #9); for Arabic, shaping through HarfBuzz/DirectWrite.
2. RTL paragraphs: alignment start/end, indents mirrored, bullets on the right, tab stops measured from the right, drop caps on the right.
3. Columns in an RTL text box flow **right to left**. Linked frames have no inherent direction; the chain order is logical.
4. Hebrew numbering styles (א, ב, ג …; Hebrew 1/2) alongside Arabic numerals.
5. Niqqud (vowel points) and cantillation marks must position correctly (OpenType mark positioning). Fonts that should be tested: David, Narkisim, Miriam, Frank Ruehl, Arial/Segoe UI Hebrew, Noto Sans/Serif Hebrew, Rubik, Heebo.
6. Hyphenation: Hebrew is normally not hyphenated, and justification is done by spacing. English runs inside Hebrew paragraphs hyphenate by English rules.
7. Separate font slot for complex script: an "RTL font" vs a "Latin font" per run, which is how Office stores it. On .PUB import, map Publisher's complex-script font if present (where Publisher stores it is UNKNOWN; see pub_file_format_research.md §10).
8. Mixed direction inside tables: each cell has its own paragraph direction. Table column order is mirrored when the table itself is RTL.
