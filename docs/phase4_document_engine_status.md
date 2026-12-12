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

## Renderer output (from tests)

| Image | Shows |
|---|---|
| ![](images/phase4/text_editing_selection.png) | Selection across Hebrew, English and numbers |
| ![](images/phase4/table_editing.png) | RTL table: header fill, merged total row, selected cell range |
| ![](images/phase4/text_wrap.png) | Square wrap on both sides of a picture; page-number fields ("עמוד 1 מתוך 1") |

## Not done in Phase 4
- **Commands still planned for Phase 4** (32, listed in [ui_commands.md](ui_commands.md)):
  - find and replace;
  - bullets and numbering;
  - character and paragraph spacing, change case;
  - font and paragraph dialogs, format painter;
  - text box linking, vertical text boxes;
  - crop, picture styles and recolour;
  - scheme fonts, page setup dialog, layout and baseline guides;
  - header and footer, symbol, date and time, hyperlink, bookmark, WordArt, text from file.
- **Master pages** are neither imported nor drawn. Page-number positions (header and footer) depend on them, so page numbers are only inserted into the box being edited.
- **Production PDF writer** (ADR-0008).
- Text fit and Grow Text Box apply to single text boxes only. Wrap ignores rotated text boxes and uses the bounding box of rotated objects.
- Field numbers in a linked story use the page where each paragraph starts.

## Not verified
All of Phase 3's list (`phase3_ui_status.md` § Not verified) still applies, and in addition:
- IME composition (Hebrew keyboards, and e.g. Japanese IME) and the caret blink in the real WPF window;
- Tab inside a table cell not being taken by WPF focus navigation;
- clipboard round-trip with Word and Publisher;
- AutoRecover's lock files on NTFS, across two app windows and after a real crash;
- image export file dialogs.

## Tests
**224 tests pass** (Linux, Debug and Release); the full solution builds in Release with no warnings. The new test classes are:
- `TextEditingTests`, `StyleTests`, `TableTests`;
- `AutoRecoveryTests`;
- `TextFlowTests` (fit, wrap, fields);
- `PdfExportTests` (pdffonts and pdftotext);
- `ImageExportTests`.
