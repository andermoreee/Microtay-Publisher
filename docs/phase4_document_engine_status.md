# Phase 4: document engine, status

Session 4, 2026-12-12. Everything below is tested on Linux. The WPF layer compiles but has not been run; there is no Windows machine in this environment.
Commits: `55bedc8` (text editing), `717de6b` (styles), `03620c8` (tables), `3c27edc` (AutoRecover), `c8a489d` (text fit, wrap, fields), plus the export and docs commit.

## What exists

### In-place text editing (`Microtay.Editor/TextEditing.cs`, `Microtay.Document/StoryText.cs`, `Microtay.Rendering/TextGeometry.cs`)
- Starting to edit:
  - click inside a text box (outside its border band) or double-click a shape with text;
  - F2;
  - drawing a new text box.
- Caret and selection:
  - Shift extends the selection; a double-click selects a word, a triple-click a paragraph;
  - the selection highlight is split correctly across bidi runs.
- Keys:
  - arrows are visual in RTL paragraphs; Ctrl+arrow moves by word;
  - Home/End, Ctrl+Home/End, Up/Down keep their x position;
  - Enter starts a new paragraph, Shift+Enter a line break;
  - Backspace and Delete remove one mark at a time from niqqud clusters.
- Typing, cut, copy and paste of plain text. IME input goes through WPF `TextInput`.
- Undo: consecutive typing merges into one undo step; moving the caret ends the step.
- Formatting with an empty selection applies to the next typed text, as in Office.

### Styles (`StyleActions.cs`)
- Built-in Hebrew styles: רגיל, כותרת ראשית, כותרת 1–3, גוף טקסט, ציטוט, כיתוב.
- A style is applied to the paragraphs with the caret, or to every paragraph of the selected boxes. The paragraph keeps its direction and language.
- New style from the selection; update a style from the selection (every paragraph using it follows).
- Styles are saved in `.mtp`.

### Tables (`TableActions.cs`, `TableEditCommand`)
- Insert from a size gallery or a "3x4" prompt. The table is right-to-left in a Hebrew publication: column 0 is on the right.
- Click a cell to type in it. Tab moves to the next cell (and adds a row in the last cell); Shift+Tab moves back.
- Rows: insert above or below. Columns: insert left or right, physical sides, so the table grows on its end side. Delete rows, columns or the whole table.
- Merging and splitting:
  - Shift+click selects a range of cells;
  - merging keeps the text of every merged cell;
  - splitting keeps the text in the first cell, with no duplicates;
  - deleting through a merged cell shrinks it.
- Nine cell alignments: vertical alignment plus physical horizontal alignment. Cell fill colour.
- Contextual tabs "כלי טבלה": Design and Layout, using Publisher's control ids.
- Every operation is one undoable command, including the stories it adds or removes.

### AutoRecover (`AutoRecovery.cs`)
- What is saved:
  - every 5 minutes, if there are unsaved changes, a copy goes to `%LOCALAPPDATA%\Microtay\AutoRecover`;
  - the user's own file is never written;
  - after an unexpected error, a copy is saved before the error message is shown.
- A lock file marks a running session. On the next start, copies without a lock are offered:
  - Yes opens the copy as an unsaved publication, so saving asks for a name;
  - No deletes the copy;
  - Cancel keeps it for next time.
- Copies are removed when the user saves, or closes and chooses not to save.

### Text fit, wrap and fields
- Text fit (`TextFitMenu`):
  - Best Fit scales text up or down to fill the box without breaking words;
  - Shrink On Overflow scales it down only as far as needed;
  - Grow Text Box to Fit makes the box height follow the text;
  - Do Not Autofit.
  - These apply to text boxes not linked to others. Undoing the text fit restores the box's height.
- Text wrap (`TextWrappingGallery`):
  - options are None, Square and Top and Bottom;
  - text in a text box flows around objects in front of it on the same page;
  - Square wrap fills both sides, in reading order (the right side first in Hebrew).
  - New pictures get Square wrap.
  - Tight, Through and edited wrap points are **not implemented** and not offered.
- Page-number and page-count fields (`PageNumbersGalleryPublisher`, Alt+Shift+P) are inserted at the caret and show the number of the page the box is on (`#` off a page).

### Export
- Save as picture (`MtpExportImage`):
  - the current page or every page, as PNG or JPEG;
  - resolution 72–600 DPI;
  - numbered files that already exist need confirmation.
- PDF: decided in [ADR-0008](adr/0008-pdf-export.md).
  - Skia remains the draft export. Its measured limits: CFF fonts become Type 3, and brackets around Latin text in a Hebrew line extract wrongly.
  - A production writer is planned.

## The remaining Phase 4 commands (session 5)
Commits `b79d8b8`, `b83a79f`, `d59d2fb`, `711c9d7`. No command is marked "planned for Phase 4" any more.

### Text formatting (`TextTools.cs`, `Forms.cs`)
- Dialogs are described by the editor (`FormField`) and built by the UI, so their logic is tested on Linux. They apply **only the fields the user changed**; a field with mixed values shows empty.
- Font dialog (Ctrl+Shift+F; Ctrl+D stays Duplicate):
  - Hebrew and Latin font, size and bold/italic set separately;
  - underline, colour, superscript and subscript, small caps and all caps;
  - horizontal scaling, character spacing (tracking), outline and shadow.
- Paragraph dialog:
  - alignment shown on its physical side;
  - direction, indents (cm), space before and after;
  - line spacing as a multiple or exact;
  - align to baseline guides, which layout honours.
- Character spacing gallery: very tight to very loose (−3 to +3 pt). Layout widens or narrows lines and caret boxes accordingly.
- Change case: upper, lower, sentence, title and toggle. It works on the selection, the word at the caret, or every selected box, keeping formatting and leaving Hebrew alone.
- Bullets and numbering:
  - five bullet characters;
  - numbers as 1, א (Hebrew numerals, with טו/טז), a/A, i/I, with "." or ")";
  - a start number; numbering restarts after a paragraph that is not in the list;
  - hanging indent, with the marker on the start side (right in Hebrew).
- Format Painter (Ctrl+Shift+C picks up, Ctrl+Shift+V or the next click or selection applies):
  - character and paragraph formats for text;
  - fill and line for shapes.
- Formatting marks (Ctrl+Shift+Y): `·` for spaces, `↵` for line breaks, `¶` at paragraph ends, on screen only.
- Language of the text: it sets HarfBuzz's language; there is no spelling yet.

### Find and replace, Insert tab text items (`FindReplace.cs`, `InsertTools.cs`)
- Find (Ctrl+F), Replace (Ctrl+H), Find Next (F3):
  - searches every text box, shape with text and table cell, page by page, from the caret, wrapping around;
  - can search backward;
  - **ignores niqqud by default**, so "שלום" finds "שָׁלוֹם";
  - match case, whole words only;
  - codes `^t` and `^l`, plus `^p` in the replacement;
  - the replacement takes the replaced text's format;
  - Replace All is one undo step.
  - The dialog stays up between searches. Publisher shows a task pane instead.
- Symbol: 31 common symbols (₪, Hebrew geresh, gershayim and maqaf, RLM/LRM, no-break space …), or any Unicode code.
- Date and time:
  - Hebrew and Gregorian formats, including the Hebrew calendar (e.g. "ב' בטבת תשפ"ז");
  - inserted as text: an auto-updating date field is **not implemented**.
- Text from file:
  - UTF-8, UTF-16 or Windows-1255 text, at the caret or in a new box filling the margins;
  - Word files are **not supported** and the message says so.
- Business information:
  - name, title, organisation, address, phone, fax, email, website and tagline;
  - stored in the publication, not per user as in Publisher;
  - insert one field, or all as a card.
- Hyperlink (Ctrl+K):
  - web, `mailto:` (completed from a bare address) or a bookmark;
  - link colour and underline; typing just after a link is not part of it;
  - written to PDF as link annotations.
- Bookmarks:
  - on text, as in Word (Publisher's bookmarks are page objects);
  - add, go to, delete; named destinations in PDF, which `#name` links point to.
- WordArt:
  - six styles of fill, outline and shadow, applied to selected text or to a new text box;
  - warps and 3-D are **not implemented**.

### Masters, page setup, guides (`PageTools.cs`)
- Master pages:
  - master objects draw behind every page that uses the master, in the editor, thumbnails, PDF and images;
  - page-number fields on a master show each page's own number.
- Master view (Ctrl+M) edits the active page's master; a banner says so. The first use creates master "A".
- The master gallery:
  - chooses a page's master;
  - "no master";
  - a new master (B, C …);
  - editing.
- Header and footer:
  - a centred text box in the top or bottom margin of the master;
  - page numbers can go in the footer or header from the page-number menu.
- Page Setup dialog: size (list or custom), orientation, margins for all pages and binding side, as one undo step.
- Layout guides: column and row grids inside the margins (presets and a dialog), drawn in blue. Objects snap to them.
- Baseline guides:
  - spacing and offset are set in the same dialog, and View → Baselines draws them;
  - paragraphs set to align to them put each baseline on a guide.
- Font schemes:
  - six schemes of heading and body fonts (Hebrew and Latin);
  - text in the old scheme's fonts follows, headings by style;
  - fonts the user chose are kept;
  - built-in styles and new text use the scheme.
- Picture background: stretched or tiled, on a page or on the master.

### Objects (`ObjectTools.cs`)
- Text box linking:
  - Create Link, then click an empty box or an empty spot (a new box of the same size);
  - a box with text refuses, with a note;
  - Break Link leaves the text in the boxes up to that one, and the following boxes empty.
  - Undo restores the linked box's own story.
- Vertical text:
  - a drawing tool and a toggle; the text runs down the box, turned 90°;
  - caret, selection and clicks follow the turn.
  - Text wrap and Grow Text Box are off for vertical boxes.
- Crop:
  - crop mode: the handles crop and keep the picture's size and place; dragging moves the picture inside the frame; a faded view shows what was cropped away;
  - Fill, Fit, crop by percentages, and clear crop.
- Recolor: grayscale, sepia, washout, black and white, and tints of the five accent colours. The image bytes are not changed.
- Picture styles: frames, rounded corners and shadows (eight presets).
- Shape effects:
  - shadow (three kinds), glow (three accent colours), and glow with shadow, on any object;
  - reflection, bevel and 3-D are **not implemented**.

## Renderer output (from tests)

| Image | Shows |
|---|---|
| ![](images/phase4/text_editing_selection.png) | Selection across Hebrew, English and numbers |
| ![](images/phase4/table_editing.png) | RTL table: header fill, merged total row, selected cell range |
| ![](images/phase4/text_wrap.png) | Square wrap on both sides of a picture; page-number fields ("עמוד 1 מתוך 1") |
| ![](images/phase4/lists_and_marks.png) | Hebrew numbering (א. ב. ג.), bullets, loose and tight spacing, formatting marks |
| ![](images/phase4/wordart_and_links.png) | The six WordArt styles and a hyperlink |
| ![](images/phase4/master_view_and_guides.png) | Master view with its banner, a header on the master, 3×2 grid guides and baseline guides |
| ![](images/phase4/crop_mode.png) | Crop mode: the cropped-away parts faded around a picture with rounded corners and a shadow |

## Not done in Phase 4
- **Production PDF writer** (ADR-0008).
- **.pub master pages**: master pages made in Microtay work. Whether libmspub's output lets the importer rebuild Publisher's masters (rather than objects repeated on each page) is Phase 5 work.
- Text fit and Grow Text Box apply to single text boxes only. Wrap ignores rotated and vertical text boxes and uses the bounding box of rotated objects.
- Field numbers in a linked story use the page where each paragraph starts.
- Not offered in the UI:
  - Publisher's Tight and Through wrap;
  - WordArt warps;
  - 3-D, bevel and reflection effects;
  - an auto-updating date field;
  - Word files as text source;
  - per-user business information sets.

## Not verified
All of Phase 3's list (`phase3_ui_status.md` § Not verified) still applies, and in addition:
- IME composition (Hebrew keyboards, and e.g. Japanese IME) and the caret blink in the real WPF window;
- Tab inside a table cell not being taken by WPF focus navigation;
- clipboard round-trip with Word and Publisher;
- AutoRecover's lock files on NTFS, across two app windows and after a real crash;
- image export file dialogs.
- every dialog built from `FormField` (font, paragraph, find and replace, page setup, guides, crop, business information, hyperlink, bookmark): layout, tab order and number validation in WPF;
- Find and Replace staying up between searches, as a modal dialog that reopens;
- the crop and link modes with a real mouse, and the canvas banners at Windows DPI settings.

## Tests
**286 tests pass** (Linux, Debug and Release); the full solution builds in Release with no warnings. Session 5 added `TextToolsTests`, `FindReplaceTests`, `InsertToolsTests`, `PageToolsTests` and `ObjectToolsTests`. The session 4 test classes are:
- `TextEditingTests`, `StyleTests`, `TableTests`;
- `AutoRecoveryTests`;
- `TextFlowTests` (fit, wrap, fields);
- `PdfExportTests` (pdffonts and pdftotext);
- `ImageExportTests`.
