# Compatibility matrix (final for 0.6.0, Phase 8)

This tracks every major feature through four layers:
1. **Publisher**: does Publisher have it, and where?
2. **In .PUB (known?)**: do we know how it is stored? ✔ known (libmspub/Repub), ◐ partly known, ✖ UNKNOWN
3. **libmspub reads**: does today's open-source reader handle it? ✔ / ◐ / ✖
4. **Microtay plan**: Import / Edit / Save as native / Save as .PUB / PDF

The Microtay columns were updated at the end of Phase 5 and checked again for release 0.6.0 (2026-12-12) and give what is **built and tested**, not plans. "corpus" means measured on the public .pub corpus (docs/test_corpus_manifest.md); "synthetic test" means tested with libmspub events written by hand, because no corpus file has the feature. ✔ done, ◐ partly (the note says how), ✖ not done. **No Microtay column is checked against real Microsoft Publisher yet**: that needs the paired files of milestone R1. The .PUB save column is ✖ throughout: no .pub writer exists (Phase 5 item 5 needs R1 to verify its output). In every case the original .pub bytes are kept unchanged inside the .mtp.

| Feature | Publisher location | In .PUB | libmspub reads | Microtay import | Edit | Native save | .PUB save | PDF |
|---|---|---|---|---|---|---|---|---|
| Container (CFB/OLE) | — | ✔ [MS-CFB] | ✔ | ✔ (original kept byte for byte) | — | ✔ (original inside .mtp) | ✖ | — |
| Version detection 97/98/2000/2002+ | — | ✔ | ✔ | ✔ corpus: 97, 98, 2000, 2002+, 2010 | — | — | ✖ | — |
| Publisher 1.0–95 files | — | ✖ | ✖ | ✖ not planned |  |  | ✖ |  |
| Metadata (title, author) | File › Info | ✔ | ✔ | ✔ | ✖ | ✔ | ✖ | ◐ |
| Page size | Page Design › Size | ✔ | ✔ | ✔ | ✔ | ✔ | ✖ | ✔ |
| Orientation | Page Design | ◐ (implied by width/height) | ◐ | ✔ (from size) | ✔ | ✔ | ✖ | ✔ |
| Page count and order | Page nav | ✔ | ✔ | ✔ corpus | ✔ | ✔ | ✖ | ✔ |
| Margin / grid / baseline guides | Page Design › Guides | ✖ | ✖ | ✖ defaults, report | ✔ | ✔ | ✖ | n/a |
| Ruler guides | rulers | ✖ | ✖ | ✖ | ✖ | ✖ | ✖ | n/a |
| Master pages (single) | View › Master Page | ◐ | ✔ | ◐ built (synthetic test); every corpus master is empty | ✔ | ✔ | ✖ | ✔ |
| Two-page masters / ignore master | Master Page tab | ✖ | ✖ | ◐ pages without master → ignore | ◐ ignore only | ✔ | ✖ | ✔ |
| Sections, page-number formats | Page nav menu | ✖ | ✖ | ✖ | ✖ | ✖ | ✖ | ✖ |
| Page background (colour/picture) | Page Design › Background | ✔ (background shape) | ✔ | ◐ solid, picture (no corpus sample) | ✔ | ✔ | ✖ | ✔ |
| Scratch-area objects | workspace | ◐ | UNKNOWN | UNKNOWN (libmspub drops them?) | ✔ | ✔ | ✖ | n/a |
| Text content (UTF-16) | text boxes | ✔ | ✔ | ✔ corpus | ✔ | ✔ | ✖ | ✔ |
| Hebrew characters | — | ✔ (UTF-16) | ✔ | ✔ (no Hebrew .pub sample yet) | ✔ | ✔ | ✖ | ✔ |
| **Paragraph direction RTL** | Home › Paragraph | **✖ UNKNOWN** | ✖ | **Heuristic (first strong character) + warning** | ✔ | ✔ | ✖ | ✔ |
| Language tag | Review › Language | ✔ | ✔ | ✔ | ✔ | ✔ | ✖ | — |
| Font family, size, bold, italic | Home › Font | ✔ | ✔ | ✔ (one font for Latin and Hebrew) | ✔ | ✔ | ✖ | ✔ |
| Underline types, caps, emboss/engrave/outline/shadow text | Font dialog | ✔ | ✔ | ◐ underline types, outline, shadow, superscript, scaling (synthetic test; no corpus file uses them) | ◐ | ✔ | ✖ | ✔ |
| Text colour (RGB / scheme) | Font colour | ✔ | ✔ | ◐ RGB (scheme link lost) | ✔ | ✔ | ✖ | ✔ |
| Character spacing (tracking, kerning, scaling) | Font › Character spacing | ◐ (scaling only) | ◐ | ✖ | ✔ | ✔ | ✖ | ✔ |
| OpenType features (ligatures, stylistic sets) | Typography | ✖ | ✖ | ✖ | ✖ | ✖ | ✖ | ✖ |
| Alignment, indents, spacing, line spacing | Paragraph | ✔ | ✔ | ✔ corpus | ✔ | ✔ | ✖ | ✔ |
| Tabs | Paragraph › Tabs | ✔ | ✔ | ◐ tab characters; tab stops ✖ | ✖ | ✖ | ✖ | ◐ |
| Bullets / numbering | Paragraph | ✔ | ✔ | ✖ (list events counted) | ✔ | ✔ | ✖ | ✔ |
| Drop caps | Typography | ✔ | ✔ | ✖ | ✖ | ✖ | ✖ | ✖ |
| Named text styles | Home › Styles | ◐ (STSH partly) | ◐ | ✖ | ✔ | ✔ | ✖ | n/a |
| Text box margins, vertical alignment | Text Box tab | ✔ | ✔ | ✔ corpus | ✔ | ✔ | ✖ | ✔ |
| Columns in text box | Alignment › Columns | ✔ | ✔ | ✔ | ✔ | ✔ | ✖ | ✔ |
| Linked text boxes (story chains) | Linking group | ◐ (story → boxes known; break offsets via patch) | ◐ | ◐ corpus: chains by story id; order inferred + warning | ✔ | ✔ | ✖ | ✔ |
| Overflow text | overflow indicator | ✔ (in story) | ◐ | ✔ (own layout) | ✔ | ✔ | ✖ | n/a |
| Autofit setting | Text Fit | ✖ | ✖ | ✖ | ✔ | ✔ | ✖ | — |
| Continued on/from notices | Format Text Box | ✖ | ✖ | ✖ | ✖ | ✖ | ✖ | ✖ |
| Text wrap around objects | Arrange › Wrap Text | ◐ (wrap polygon) | ◐ | ✖ not in libmspub output; warning | ✔ | ✔ | ✖ | ✔ |
| Fields: page number, date | Insert | ◐ | ◐ (rendered as text) | ✖ (counted) | ✔ page number | ✔ | ✖ | ✔ |
| Hyperlinks, bookmarks | Insert › Links | ✖ | ✖ | ◐ links (synthetic test); bookmarks ✖ | ✔ | ✔ | ✖ | ✔ |
| Pictures (PNG/JPEG/TIFF/DIB/WMF/EMF/PICT) | Insert › Pictures | ✔ | ✔ | ◐ corpus: PNG, JPEG, GIF, WMF drawn; EMF/TIFF/PICT kept, shown as marked box | ✔ | ✔ | ✖ | ✔ |
| Linked (external) pictures | Graphics Manager | ✖ | ✖ | ✖ | ✖ | ✖ | ✖ | — |
| Picture crop (rect) | Picture › Crop | ✔ | ✔ | ◐ crop values read by patch 0003 (synthetic test; no corpus file is cropped) | ✔ | ✔ | ✖ | ✔ |
| Crop to shape | Picture › Crop to Shape | ◐ (crop type) | ◐ | ◐ shown as rectangle + report | ✖ | ✖ | ✖ | ◐ |
| Brightness, contrast, recolour | Picture › Adjust | ✔ | ✔ | ✖ report (brightness value read, not applied) | ◐ recolor presets | ✔ | ✖ | ✔ |
| Transparent colour | Set Transparent Colour | ✖ | ✖ | ✖ | ✖ | ✖ | ✖ | ✖ |
| Picture placeholder (empty frame) | Insert | UNKNOWN | ✖ | UNKNOWN | ✔ | ✔ | ✖ | — |
| Picture captions | Picture Styles › Caption | ✖ (a group?) | — | ◐ as separate text boxes | ✖ | ✔ | ✖ | ✔ |
| Preset AutoShapes + adjust handles | Shapes | ✔ (Escher) | ✔ | ◐ rectangle/ellipse as presets, others as exact outlines | ◐ presets | ✔ | ✖ | ✔ |
| Freeform / custom geometry | Edit Points | ✔ | ✔ | ✔ exact outline (corpus) | ◐ move/resize only | ✔ | ✖ | ✔ |
| Lines, arrowheads, dashes | Shape Outline | ✔ | ✔ | ◐ lines, dashes, arrowheads (arrowheads: synthetic test only) | ◐ | ✔ | ✖ | ✔ |
| Connectors | Reroute Connectors | ◐ | ◐ | ◐ as outlines | ✖ | ✔ | ✖ | ✔ |
| Solid / gradient fill | Shape Fill | ✔ (gradient improved by Pubwork patch) | ◐ | ◐ solid ✔; gradient → first colour + report | ◐ solid | ✔ | ✖ | ✔ |
| Texture / pattern / picture fill | Shape Fill | ◐ | ◐ | ◐ picture and tiled picture fills | ✔ picture | ✔ | ✖ | ✔ |
| Transparency (fill opacity) | Format › Colours and Lines | ✔ | ✔ | ✔ | ✖ | ✔ | ✖ | ✔ |
| Shadow (classic) | Shape Effects › Shadow | ✔ | ✔ | ◐ offset shadows (no corpus sample) | ✔ | ✔ | ✖ | ✔ |
| Glow, reflection, soft edges, bevel, 3-D | Shape Effects | ✖ | ✖ | ✖ | ◐ glow | ✔ glow | ✖ | ◐ glow |
| Rotation, flips | Arrange › Rotate | ✔ | ✔ | ◐ exact for shapes; text boxes and pictures unverified + warning | ✔ | ✔ | ✖ | ✔ |
| Z-order | Arrange | ✔ (directory order) | ✔ | ✔ | ✔ | ✔ | ✖ | ✔ |
| Groups (nested) | Arrange › Group | ✔ | ✔ | ✔ corpus | ✔ | ✔ | ✖ | ✔ |
| Tables: grid, sizes | Insert › Table | ✔ | ✔ | ✔ corpus | ✔ | ✔ | ✖ | ✔ |
| Tables: merged cells | Layout › Merge | ✔ | ✔ | ◐ (no corpus sample) | ✔ | ✔ | ✖ | ✔ |
| Tables: cell borders, fills | Design › Borders | ◐ | ◐ | ✖ report | ◐ fills | ✔ | ✖ | ✔ |
| Tables: diagonal split, cell margins | Layout | ✖ | ✖ | ✖ | ✖ | ✖ | ✖ | ✖ |
| Classic WordArt | Insert › WordArt | ◐ (gtext via Pubwork patch) | ✖ upstream | ✖ | ◐ styles | ✔ | ✖ | ✔ |
| Text effects on text boxes (2010+) | WordArt Styles | ✖ | ✖ | ✖ | ◐ outline, shadow | ✔ | ✖ | ✔ |
| BorderArt | Format › Colours and Lines › BorderArt | ✔ | ✔ | ◐ pieces as pictures in a group + report | ✖ | ✔ | ✖ | ✔ |
| Colour scheme (live references) | Page Design › Schemes | ◐ (scheme refs ✔, scheme name ✖) | ◐ (resolved to RGB) | ◐ resolved to RGB | ✔ | ✔ | ✖ | ✔ |
| Font scheme | Page Design › Schemes | ✖ | ✖ | ✖ | ✔ | ✔ | ✖ | — |
| CMYK / spot colours, separations | File › Info › Commercial Print | ✖ | ✖ | ✖ | ✖ | ✖ | ✖ | ✖ |
| Embedded fonts (EOT) | Commercial Print / Save options | ✔ | ✔ | ✖ (counted) | — | ✖ | ✖ | ✖ |
| Business information sets | Insert › Business Info | ✖ | ✖ | ✖ | ✔ (per publication) | ✔ | ✖ | — |
| Mail merge data source / fields | Mailings | ✖ | ✖ | ✖ | ✖ | ✖ | ✖ | — |
| Print settings, layout type (booklet…) | File › Print, Page Setup | ✖ | ✖ | ✖ | ✖ | ✖ | ✖ | — |
| Printing (Windows print dialog) | File › Print | n/a | n/a | n/a | ◐ prints at 300 DPI as pictures; no marks, booklet or colour management (Windows not yet verified) | — | — | — |
| Web publications, form controls | Web tab | ✖ | ✖ | ✖ (original kept) | ✖ | ✔ original | ✖ | — |
| OLE objects (Excel charts, etc.) | Insert › Object | ◐ (preview picture) | ◐ | ◐ preview picture if libmspub draws one | ✖ | ✔ original | ✖ | ◐ |
| Alt text | Format › Alt Text | ✖ | ✖ | ✖ | ✖ | ✔ | ✖ | ✖ |
| Building-block metadata | Insert › Building Blocks | ✖ | ✖ | ✖ | ✖ | ✖ | ✖ | — |

## Summary counts (Phase 1 research columns)
- Feature rows: 75.
- Storage in .PUB known (✔): 35. Partly known (◐): 15. **UNKNOWN (✖): 25**, mostly layout guides, schemes, print settings, Office-2010 effects, and **RTL direction**.
- The UNKNOWN items are resolvable only with **paired test files made in real Microsoft Publisher**, the top requirement in implementation_roadmap.md (milestone R1).
