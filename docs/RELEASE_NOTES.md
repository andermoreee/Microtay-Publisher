# Release notes

## 0.6.0 – preview (2026-12-12)

The first complete preview of Microtay's Publisher: a Hebrew, right-to-left desktop publishing program for Windows that opens Microsoft Publisher files.

> **Status, plainly**
> - Built and tested automatically on Linux (325 tests). **The Windows application has not yet been started by a person.** The Windows CI job builds it, starts it unattended (smoke test) and packages it, but its results have not been reviewed yet.
> - .pub import is measured on 23 public sample files. **It has not been compared with Microsoft Publisher itself.**
> - This is for testing, not for production work. Keep your original files; Microtay never changes them anyway.

### Included

- **Opening .pub files** (Publisher 97 to 2016/365 format), through a patched libmspub:
  - text with formatting, linked text boxes;
  - pictures (PNG, JPEG, GIF, BMP, and Publisher's WMF clip art, drawn by a built-in player), shapes, groups, tables;
  - master pages, backgrounds, crop, arrowheads, rotation and flips.
  - A Hebrew compatibility report lists everything approximated or not imported.
  - The reader runs in a separate process: a damaged file cannot close the program.
- **Editing:** a Hebrew Fluent ribbon; 148 of 163 commands work, and the rest are shown disabled and marked as planned.
  - Text editing with correct bidi caret movement, styles, lists, columns, linked boxes, autofit, text wrap.
  - Tables, shapes, pictures with crop and recolour, WordArt, fields, master pages, headers and footers, guides and snapping, find and replace, undo/redo.
- **Saving** in the native `.mtp` format (a zip of JSON). An imported publication keeps the original `.pub` bytes inside it. Replacing a file always asks first.
- **AutoRecover** every 5 minutes, with recovery after a crash.
- **Output:** draft PDF (searchable text), PNG/JPEG export, printing through the Windows print dialog.
- **Windows integration:**
  - per-user installer in Hebrew and a portable zip;
  - `.mtp` association; for `.pub`, only an entry in "Open with" (opt-in);
  - recent files and the taskbar jump list; per-monitor DPI; long paths.

### Known issues and limits

- **Paragraph direction and linked-box order** in imported .pub files are inferred (the stored values are not documented); the report says so.
- **Not imported from .pub:** text wrap, table borders and fills, gradients (first colour only), EMF/TIFF/PICT pictures (kept, shown as marked frames).
- **No .pub saving.**
- **No mail merge, spelling, templates or building blocks; no CMYK or PDF/X.**
- **Printing** sends pages as 300 DPI pictures.
- **Typing in a very long linked story** (hundreds of boxes) lays the whole story out again: about 0.1 s per key at 200 boxes, more beyond that.
- **Not code-signed:** Windows SmartScreen warns on first run.

### Documents

- User guide (Hebrew): `docs/user_guide_he.md`
- Building: `docs/BUILDING.md`
- Test report: `docs/test_report.md`
- Compatibility matrix: `docs/compatibility_matrix.md`
- Per-phase status: `docs/phase3_ui_status.md` … `docs/phase7_qa_status.md`

### Licence

**Not yet chosen**: this is the project owner's decision. Third-party components keep their own licences:
- libmspub: MPL 2.0;
- librevenge: MPL 2.0 / LGPL;
- Fluent.Ribbon: MIT;
- SkiaSharp and HarfBuzzSharp: MIT;
- ICU: Unicode licence;
- Culmus fonts: GPL with font exception;
- Liberation fonts: OFL.

Before any public binary release, the licence must be chosen and the third-party notices bundled.
