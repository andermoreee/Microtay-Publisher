# Phase 5 status: .PUB compatibility (first session, 2026-12-12)

Phase 5 started with the importer. Before this session, opening a .pub gave its pages and text only. Pictures, shapes, tables, groups and master pages were counted in the report and left out. Linked columns showed the whole story again in every column. Now all of those are imported, and nothing in the public corpus is left in the "not imported" list. Details are below, with what is still approximate or unknown.

Nothing here has been compared with real Microsoft Publisher. The corpus has no Publisher-made reference PDFs and no Hebrew files (milestone R1/R3). The comparisons below are with LibreOffice. LibreOffice reads .pub through the same libmspub, so a match only shows that Microtay maps libmspub's output faithfully. It does not show that the result matches Publisher.

## How it works
```
file.pub ─► libmspub (+ patch 0002) ─► pubbridge JSON events ─► event tree ─► PubImporter.Builder ─► Publication
                                                                                     └─► PubImportReport (Hebrew)
```
- **Patch 0002** (`native/patches/libmspub-0002-microtay-object-structure.patch`) is Microtay's own change to libmspub's collector. It adds no file-format knowledge; it passes on what libmspub already knows and otherwise only draws:
  - Every Publisher object is wrapped in a layer marked `microtay:object`. The layer gives the shape type, the unrotated frame, the rotation and flips, the story id, the picture index, and flags for features that are not mapped (arrowheads, clip path, BorderArt, recolour, shadow).
  - Groups are marked `microtay:group`.
  - Each page says its own number and its master's (`microtay:page-seqnum`, `microtay:master-seqnum`).
  - What is drawn from the master, and the backgrounds, are marked as such.
  - `pubbridge` reports version 3.
- **The event tree** (`PubImporter.EventTree`) nests the events by their start and end pairs, so an object's drawing can be read together.
- **The builder** turns each marked object into one Microtay object:

| libmspub drew | Microtay object |
|---|---|
| a text object (shape type 1 or 202) | `TextFrame` with its fill, line, margins, columns and vertical alignment |
| a table object | `TableShape`: column widths, row heights scaled to the frame, merged and covered cells, cell text |
| a picture fill on an object with a picture index | `PictureFrame` |
| an unrotated rectangle or ellipse | `AutoShape` "rect" / "ellipse" |
| any other outline (polygon, polyline, path) | `AutoShape` "custom" with the exact outline, scaled to its bounds (new `CustomPath`) |
| a group layer | `GroupShape` |
| BorderArt pieces | the object and its border pictures in a group (reported) |
| a master layer | the objects go **once** onto a `MasterPage`; pages get its `MasterId` |
| a background layer | `Background` of the page or master (solid or picture) |

- **Linked text boxes.** libmspub gives every box of a chain the whole story, all with the same story id. The text is now read once, and each later box with that id joins the story's frame chain. Microtay's own layout then flows the text through the boxes.
  - The order of the boxes is not in libmspub's output. It is inferred: page by page, then column by column in the story's reading direction (right to left for Hebrew), then top to bottom.
  - The report says the order was inferred.
- **Pictures.** Images are stored once even when several objects use them.
  - PNG, JPEG and GIF are drawn by Skia.
  - **WMF** is drawn by Microtay's new player (`Microtay.Rendering.Wmf`), written from Microsoft's published [MS-WMF] specification. It handles pens, brushes, polygons, polylines, rectangles, ellipses, arcs, clip rectangles, saved states, the window-to-viewport mapping and DIB bitmaps.
  - 13 of the corpus's 24 picture files are WMF clip art. All 13 play with no skipped record.
  - EMF, TIFF and PICT are kept but shown as a marked box, and the report says so.
- **Fixed while doing this:** copying or duplicating an object lost its shadow and glow, picture recolour, rounded corners and vertical text (Phase 4 bug).

## The import report
`PubImportReport` now gives:
- counts of pages, master pages, text boxes, pictures, shapes, tables, groups, linked stories and characters;
- **Approximated**: content that came in but looks different from Publisher, in Hebrew, with counts. For example:
  - a gradient shown in its first colour;
  - a picture cropped to a shape shown as a rectangle;
  - recolour not applied;
  - table borders not read;
  - BorderArt as separate pictures;
  - arcs in paths drawn as straight lines;
- **Not imported**: libmspub events that are not mapped at all, with Hebrew names (fields, lists, embedded fonts);
- warnings:
  - text direction was inferred;
  - the order of linked boxes was inferred;
  - text wrap is not read;
  - rotated text boxes and pictures are unverified.

The WPF report dialog (File → Compatibility report, and after opening a .pub) shows all of these. Its text comes from `PubImportReport`, so it is tested on Linux. The dialog itself has not been seen on Windows.

## Measured on the public corpus
23 files, opened by the tests (`PubCompatibilityTests`, `PubImportTests`):

| File | Pages | Text boxes | Pictures | Shapes | Tables | Groups | Linked stories | Not imported |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| SampleNewsletter.pub | 4 | 63 | 10 | 14 | 0 | 9 | 10 | 0 |
| SampleBrochure.pub | 2 | 20 | 8 | 21 | 0 | 6 | 0 | 0 |
| 51318.pub | 1 | 2 | 1 | 10 | 0 | 3 | 0 | 0 |
| 60685.pub | 1 | 4 | 0 | 37 | 0 | 1 | 0 | 0 |
| Sample.pub (and its 2010/2/3/4 variants) | 2 | 5 | 0 | 1 | 1 | 0 | 0 | 0 |
| Sample98.pub, Sample2000.pub | 3 | 5 | 0 | 1 | 0 | 0 | 0 | 0 |
| the other 9 files | 1–2 | 1–2 | 0 | 0 | 0 | 0 | 0 | 0 |

- Every corpus master page is empty: the headers in these files are ordinary page objects. Master import is therefore tested with libmspub events written by hand (`MasterObjectsAndBackgroundsAreKeptOnceOnTheMaster`).
- Right-to-left ordering of linked boxes, hyperlinks, gradients and path arcs are tested the same way, since no corpus file has them.

| Rendering (Microtay) | Notes |
|---|---|
| ![](images/phase5/SampleNewsletter_p1.png) | Newsletter page 1: the zoo and jazz stories flow through three linked columns; the statue photo (JPEG) and the purple frame shapes. LibreOffice shows the story start again in every column. |
| ![](images/phase5/SampleNewsletter_p2.png) | Page 2: three three-column stories, WMF clip art (newspapers, notepad). Text runs under the clip art, because wrap is not read (below). |
| ![](images/phase5/SampleBrochure_p1.png) | Brochure: shaded panels, framed text, WMF clip art |
| ![](images/phase5/51318_p1.png) | 51318.pub: group of rectangles and triangles, PNG photo, framed text |
| ![](images/phase5/wmf_clipart.png) | The 13 WMF pictures of the corpus, played by `Microtay.Rendering.Wmf` |

## Not done, approximate or UNKNOWN
- **Text wrap around objects** is not in libmspub's output, so imported text can run under pictures, as in LibreOffice. Where Publisher stores it is UNKNOWN to us. The report warns and points to Arrange → Wrap Text.
- **Paragraph direction** is still inferred from the text (UNKNOWN in the file).
- **Linked box order** is inferred from position. Publisher's stored order is not read.
- **Rotation** of text boxes and pictures uses libmspub's angle with the sign turned to Microtay's clockwise convention. No corpus file has a rotated text box or picture, so this is unverified, and the report says so. Rotated shapes are exact, because their drawn outline is used.
- Not read:
  - crop to shape, brightness, contrast, recolour;
  - table borders and cell fills; gradients (first colour only);
  - fields; lists and numbering; tab stops; drop caps; text styles; autofit; embedded fonts;
  - the complex-script (Hebrew) font, which is separate from the Latin font;
  - colour-scheme links (colours arrive as RGB).
- **EMF, TIFF and PICT pictures** are kept but not drawn.
- **Phase 5 items not started**, each blocked by the lack of real Publisher (milestones R1 and R3):
  - the visual regression against Publisher-made PDFs (roadmap item 4);
  - the experimental patch-in-place .pub writer (item 5): it can only ship once Publisher is shown to open its output without repair prompts;
  - our own reader of the `Contents`/`Quill`/`Escher` streams (architecture §4), which would find wrap, chain order and direction. It is only worth writing once paired files can confirm what it reads.
- Unknown data is kept: the whole original .pub is stored unchanged inside every .mtp made from it (ADR-0004). It is not split into individual blocks.

## Tests
**300 tests pass** (Linux); the Release build has no warnings. New in `PubCompatibilityTests`:
- linked columns: one story per chain, its text read once, its boxes in order, layout continuing from box to box;
- pictures, shapes and groups with their positions and colours, exact triangle outlines, and open lines;
- tables with column widths, row heights and cell text;
- nothing unmapped in any corpus file, and every picture in a drawable format;
- save to .mtp and reload, keeping custom outlines, chains and the original bytes;
- the giraffe WMF drawn as a picture on the page, not as a placeholder;
- masters and backgrounds kept once on the master; Hebrew chains ordered right to left; links, gradients, arcs and unknown events (synthetic events);
- WMF window mapping, as GDI does it, checked with a hand-made metafile; broken WMFs rejected without a crash; all corpus WMFs play with no skipped record;
- cloning keeps effects, recolour, corners, vertical text and custom outlines;
- every corpus page renders.

## Patch 0003 (crop, arrowheads, text effects)

- `libmspub-0003-microtay-crop-and-arrows.patch` reads the MS-ODRAW crop properties (cropFromTop, cropFromBottom, cropFromLeft, cropFromRight; 16.16 fixed point) and passes them, with the arrowhead styles and sizes libmspub already parsed, on the object layer.
- The importer now maps:
  - crop → `PictureFrame.Crop`;
  - arrowheads → `LineStyle.StartArrow`/`EndArrow`, drawn by the renderer;
  - superscript/subscript, character scaling, outline and shadow text, underline types, exact line spacing.
- Drop caps, font relief (emboss/engrave) and picture brightness are reported as approximations.
- None of the 23 corpus files uses crop or arrowheads, so these are covered only by a synthetic-event test (`CropArrowsAndTextPropertiesFromPatch0003`). They are marked ◐ until checked against a file saved by Publisher.
- The arrowhead size mapping (small/medium/large → 2/3/5 times the line width) is our choice, not a documented Publisher measurement: UNKNOWN how Publisher sizes them exactly.
