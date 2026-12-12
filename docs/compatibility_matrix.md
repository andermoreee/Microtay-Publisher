# Compatibility matrix (Phase 1 baseline)

This tracks every major feature through four layers:
1. **Publisher**: does Publisher have it, and where?
2. **In .PUB (known?)**: do we know how it is stored? ✔ known (libmspub/Repub), ◐ partly known, ✖ UNKNOWN
3. **libmspub reads**: does today's open-source reader handle it? ✔ / ◐ / ✖
4. **Microtay plan**: Import / Edit / Save as native / Save as .PUB / PDF

Microtay columns are all **Planned** at this stage; nothing has been implemented yet. They will be updated as phases complete. *Pres* means "preserved through import, round-trip, even if not editable".

| Feature | Publisher location | In .PUB | libmspub reads | Microtay import | Edit | Native save | .PUB save | PDF |
|---|---|---|---|---|---|---|---|---|
| Container (CFB/OLE) | — | ✔ [MS-CFB] | ✔ | Planned | — | — | Planned (patch) | — |
| Version detection 97/98/2000/2002+ | — | ✔ | ✔ | Planned | — | — | — | — |
| Publisher 1.0–95 files | — | ✖ | ✖ | Not planned | | | | |
| Metadata (title, author) | File › Info | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Page size | Page Design › Size | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Orientation | Page Design | ◐ (implied by width/height) | ◐ | Planned | Planned | Planned | Research | Planned |
| Page count and order | Page nav | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Margin / grid / baseline guides | Page Design › Guides | ✖ | ✖ | Defaults + warning | Planned | Planned | ✖ | n/a |
| Ruler guides | rulers | ✖ | ✖ | Warning | Planned | Planned | ✖ | n/a |
| Master pages (single) | View › Master Page | ◐ | ✔ | Planned | Planned | Planned | Research | Planned |
| Two-page masters / ignore master | Master Page tab | ✖ | ✖ | Warning | Planned | Planned | ✖ | Planned |
| Sections, page-number formats | Page nav menu | ✖ | ✖ | Warning | Planned | Planned | ✖ | Planned |
| Page background (colour/picture) | Page Design › Background | ✔ (background shape) | ✔ | Planned | Planned | Planned | Research | Planned |
| Scratch-area objects | workspace | ◐ | UNKNOWN | Planned (Pres) | Planned | Planned | Research | n/a |
| Text content (UTF-16) | text boxes | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Hebrew characters | — | ✔ (UTF-16) | ✔ | Planned | Planned | Planned | Research | Planned |
| **Paragraph direction RTL** | Home › Paragraph | **✖ UNKNOWN** | ✖ | **Heuristic (auto from text) + warning** | Planned | Planned | ✖ | Planned |
| Language tag | Review › Language | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Font family, size, bold, italic | Home › Font | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Underline types, caps, emboss/engrave/outline/shadow text | Font dialog | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Text colour (RGB / scheme) | Font colour | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Character spacing (tracking, kerning, scaling) | Font › Character spacing | ◐ (scaling only) | ◐ | Planned | Planned | Planned | ✖ | Planned |
| OpenType features (ligatures, stylistic sets) | Typography | ✖ | ✖ | Warning | Later | Later | ✖ | Later |
| Alignment, indents, spacing, line spacing | Paragraph | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Tabs | Paragraph › Tabs | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Bullets / numbering | Paragraph | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Drop caps | Typography | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Named text styles | Home › Styles | ◐ (STSH partly) | ◐ | Partial | Planned | Planned | ✖ | n/a |
| Text box margins, vertical alignment | Text Box tab | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Columns in text box | Alignment › Columns | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Linked text boxes (story chains) | Linking group | ◐ (story → boxes known; break offsets via patch) | ◐ | Planned (own layout) | Planned | Planned | Research | Planned |
| Overflow text | overflow indicator | ✔ (in story) | ◐ | Planned | Planned | Planned | Research | n/a |
| Autofit setting | Text Fit | ✖ | ✖ | Warning | Planned | Planned | ✖ | — |
| Continued on/from notices | Format Text Box | ✖ | ✖ | Warning | Later | Later | ✖ | Later |
| Text wrap around objects | Arrange › Wrap Text | ◐ (wrap polygon) | ◐ | Planned | Planned | Planned | Research | Planned |
| Fields: page number, date | Insert | ◐ | ◐ (rendered as text) | Partial | Planned | Planned | ✖ | Planned |
| Hyperlinks, bookmarks | Insert › Links | ✖ | ✖ | Pres (if found) | Later | Later | ✖ | Later |
| Pictures (PNG/JPEG/TIFF/DIB/WMF/EMF/PICT) | Insert › Pictures | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Linked (external) pictures | Graphics Manager | ✖ | ✖ | Warning | Later | Later | ✖ | — |
| Picture crop (rect) | Picture › Crop | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Crop to shape | Picture › Crop to Shape | ◐ (crop type) | ◐ | Planned | Planned | Planned | Research | Planned |
| Brightness, contrast, recolour | Picture › Adjust | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Transparent colour | Set Transparent Colour | ✖ | ✖ | Warning | Planned | Planned | ✖ | Planned |
| Picture placeholder (empty frame) | Insert | UNKNOWN | ✖ | Planned | Planned | Planned | ✖ | — |
| Picture captions | Picture Styles › Caption | ✖ (a group?) | — | Via groups | Later | Later | — | — |
| Preset AutoShapes + adjust handles | Shapes | ✔ (Escher) | ✔ | Planned | Planned | Planned | Research | Planned |
| Freeform / custom geometry | Edit Points | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Lines, arrowheads, dashes | Shape Outline | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Connectors | Reroute Connectors | ◐ | ◐ | Partial | Later | Later | ✖ | Planned |
| Solid / gradient fill | Shape Fill | ✔ (gradient improved by Pubwork patch) | ◐ | Planned | Planned | Planned | Research | Planned |
| Texture / pattern / picture fill | Shape Fill | ◐ | ◐ | Planned | Planned | Planned | Research | Planned |
| Transparency (fill opacity) | Format › Colours and Lines | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Shadow (classic) | Shape Effects › Shadow | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Glow, reflection, soft edges, bevel, 3-D | Shape Effects | ✖ | ✖ | **Pres + warning** | Later | Later | ✖ | Later |
| Rotation, flips | Arrange › Rotate | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Z-order | Arrange | ✔ (directory order) | ✔ | Planned | Planned | Planned | Research | Planned |
| Groups (nested) | Arrange › Group | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Tables: grid, sizes | Insert › Table | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Tables: merged cells | Layout › Merge | ✔ | ✔ | Planned | Planned | Planned | Research | Planned |
| Tables: cell borders, fills | Design › Borders | ◐ | ◐ | Partial | Planned | Planned | ✖ | Planned |
| Tables: diagonal split, cell margins | Layout | ✖ | ✖ | Warning | Planned | Planned | ✖ | Planned |
| Classic WordArt | Insert › WordArt | ◐ (gtext via Pubwork patch) | ✖ upstream | Planned | Planned | Planned | ✖ | Planned |
| Text effects on text boxes (2010+) | WordArt Styles | ✖ | ✖ | Pres + warning | Later | Later | ✖ | Later |
| BorderArt | Format › Colours and Lines › BorderArt | ✔ | ✔ | Planned | Later | Planned | Research | Planned |
| Colour scheme (live references) | Page Design › Schemes | ◐ (scheme refs ✔, scheme name ✖) | ◐ (resolved to RGB) | Planned | Planned | Planned | ✖ | Planned |
| Font scheme | Page Design › Schemes | ✖ | ✖ | Warning | Planned | Planned | ✖ | — |
| CMYK / spot colours, separations | File › Info › Commercial Print | ✖ | ✖ | Warning | Later | Later | ✖ | Later (PDF/X) |
| Embedded fonts (EOT) | Commercial Print / Save options | ✔ | ✔ | Planned | — | Planned | Research | Planned |
| Business information sets | Insert › Business Info | ✖ | ✖ | Text only | Later | Later | ✖ | — |
| Mail merge data source / fields | Mailings | ✖ | ✖ | Warning | Later | Later | ✖ | — |
| Print settings, layout type (booklet…) | File › Print, Page Setup | ✖ | ✖ | Defaults + warning | Planned | Planned | ✖ | — |
| Web publications, form controls | Web tab | ✖ | ✖ | Pres + warning | ✖ | Pres | ✖ | — |
| OLE objects (Excel charts, etc.) | Insert › Object | ◐ (preview picture) | ◐ | Picture fallback | ✖ | Pres | ✖ | Planned (as picture) |
| Alt text | Format › Alt Text | ✖ | ✖ | Warning | Planned | Planned | ✖ | Planned (tagged PDF) |
| Building-block metadata | Insert › Building Blocks | ✖ | ✖ | — | Later | Later | ✖ | — |

## Summary counts (Phase 1)
- Feature rows: 75.
- Storage in .PUB known (✔): 35. Partly known (◐): 15. **UNKNOWN (✖): 25**, mostly layout guides, schemes, print settings, Office-2010 effects, and **RTL direction**.
- The UNKNOWN items are resolvable only with **paired test files made in real Microsoft Publisher**, the top requirement in implementation_roadmap.md (milestone R1).
