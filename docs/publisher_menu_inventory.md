# Publisher menu and ribbon inventory

**Version baseline:** Publisher for Microsoft 365 (Current Channel), compared with 2013/2016/2019.

**Primary source [SPEC-UI]:** Microsoft's *Office Fluent UI Command Identifiers* spreadsheets, which list every control in Publisher's ribbon, Backstage view and context menus. All 1,520 controls, control by control with version columns, are in **`publisher_ribbon_controls_full.md`** (data: `publisher_controls_m365.csv`).

**How to read this file:**
- English group names below are readable versions of the internal IDs. Where a support article or tutorial confirmed the on-screen label it is marked [WEB]. Otherwise the exact English wording is **UNKNOWN** until checked against a running Publisher.
- **Hebrew column:** our *proposed* term for Microtay's Publisher. It is ✔ where Microsoft's Hebrew support pages used the same term [WEB-HE]. Otherwise it is a design proposal, to be reviewed by a Hebrew editor.

**Version differences (from diffing the spreadsheets):**
- 2013 → 365: every 2013 control still exists in 365.
- New in 365 compared with 2016: only Backstage/cloud items (modern Open/Save places, Help tab, Office Insider, feedback, privacy). These are cloud services, not publishing features.
- **The editing feature set has been effectively frozen since 2013.**
- Publisher 2010 introduced the ribbon and Backstage [WEB]. Publisher 2007 and earlier used menus, toolbars and task panes (Format Publication task pane, Connect Text Boxes toolbar) [WEB: augustana.net 2007 guide; documentation.help 2003].

---

## Quick Access Toolbar (default)
New · Open · Save · Quick Print · Print Preview · Spelling · Undo · Redo · Pointer Mode (touch/mouse) [SPEC-UI]

## File: Backstage view (קובץ)
| Page | Contents [SPEC-UI] | Hebrew |
|---|---|---|
| Home (365) | Create new, recommended and recent documents | בית |
| Info | Business information sets, **Design Checker**, **Commercial Print Information** (colour model, embedded fonts, *Pack and Go*), document thumbnail, file properties, security info | מידע |
| New | Template gallery: featured / built-in categories, templates from Office.com (now retired) | חדש |
| Open (Recent) | Recent documents, places (This PC, OneDrive, SharePoint), Browse | פתיחה |
| Save / Save As | Places; save to the cloud or this PC | שמירה / שמירה בשם |
| Print | Printer selection, copies, **page range**, layout (one page per sheet / multiple pages per sheet / multiple copies per sheet / booklet [WEB]), paper size, one/two-sided, colour/greyscale/composite, **Advanced Output Settings** (marks and bleeds: crop marks, allow bleeds, bleed marks [WEB]), live preview with rulers | הדפסה |
| Share | Email (current page / all pages / as attachment / as PDF / as XPS), email preview | שיתוף |
| Export | Create PDF/XPS, Publish HTML (web page), **Change File Type** (Publisher formats, image formats), **Pack and Go** (save for a photo printer, a commercial printer, or another computer) [SPEC-UI; WEB] | ייצוא |
| Close | | סגירה |
| Account / Help | Office identity, updates, about | חשבון |
| Feedback (365) | Smile / frown / suggestion | משוב |
| Options | Options dialog (see publisher_ui_inventory.md §10) | אפשרויות |

**Save-as formats known from the object model** [DOC-VBA PbFileFormat]: Publication (.pub, current); Publisher 98; Publisher 2000; Web Archive (MHTML); RTF; HTML Filtered; Plain Text; Unicode Text.
**Fixed formats** [DOC-VBA PbFixedFormatType]: PDF, XPS.
**Image formats** in the Save As dialog [WEB]: PNG, JPEG, GIF, TIFF, BMP, EMF; each page is saved as a separate image.

---

## Home tab (בית ✔)
| Group | Commands [SPEC-UI] | Hebrew |
|---|---|---|
| Clipboard | Paste (menu, gallery of paste options, Paste Special), Cut, Copy, Format Painter, Clipboard pane | לוח |
| Font | Font, Size, Grow/Shrink font, Clear formatting, Bold, Italic, Underline, Subscript, Superscript, Change case, Character spacing (gallery + dialog), Font colour (+more colours, tints, eyedropper), Text fill effects, Font dialog; East Asian: phonetic guide, enclose characters | גופן |
| Paragraph | Bullets / Numbering (galleries + dialogs), Decrease/Increase indent, **Left-to-Right / Right-to-Left text direction** (`TextDirectionLeftToRight`, `TextDirectionRightToLeft`), Columns, Show paragraph marks, Align left/centre/right/justify, distributed alignment, Line spacing (gallery, **align to baseline guides**, options), Paragraph spacing, Paragraph dialog | פסקה |
| Styles | Styles gallery, Import styles, New style | סגנונות |
| Objects | Draw text box (horizontal/vertical), Pictures, Table, Shapes | אובייקטים |
| Arrange | Wrap text (gallery, in line, edit wrap points, layout options), Bring forward / to front, Send backward / to back, Align (left/centre/right/top/middle/bottom, **relative to page**), Distribute horizontally/vertically, Group, Ungroup, Rotate (gallery, free rotate, options) | סידור |
| Editing | Find, Replace, Go to page, Select (all / all text in box / select objects) | עריכה |

## Insert tab (הוספה)
| Group | Commands [SPEC-UI] | Hebrew |
|---|---|---|
| Pages | Page (insert blank, insert dialog, duplicate page), Catalog pages | עמודים |
| Tables | Table gallery (grid), Insert table dialog | טבלאות |
| Illustrations | Pictures from file, Online pictures, Shapes, **Picture placeholder** (empty picture frame) | איורים |
| Building Blocks | Page Parts, Calendars, Borders & Accents, Advertisements (each: gallery, "Add selection to library…", "More…"), Building Block Library | אבני בניין |
| Text | Draw text box, **Business Information** (insert, edit sets, add to library), WordArt gallery, Insert file (text from file), Symbol, Date & Time, Object (OLE) | טקסט |
| Links | Hyperlink, Bookmark | קישורים |
| Header & Footer | Header, Footer, Page Number (gallery, insert, format, show on first page) | כותרת עליונה ותחתונה |

## Page Design tab (עיצוב עמוד)
| Group | Commands [SPEC-UI] | Hebrew |
|---|---|---|
| Template | Change Template, Options (page options dialog) | תבנית |
| Page Setup | Margins (gallery + custom), Orientation, Size (gallery, create new, more presets), Page Setup dialog | הגדרת עמוד |
| Layout | Guides (gallery: built-in guide sets; add horizontal/vertical ruler guide; ruler guides dialog; **Grid and Baseline Guides**), Align to label, **Snap to Guides**, **Snap to Objects** | פריסה |
| Pages | Delete, Move, Rename | עמודים |
| Schemes | Colour schemes gallery (+ create new), Font schemes gallery (+ create new, options) | ערכות |
| Page Background | Background (apply picture: fill/tile; format background; more backgrounds), **Master Pages** (gallery, send to master, edit master pages, apply master page) | רקע עמוד |

## Mailings tab (דברי דואר ✔)
| Group | Commands [SPEC-UI] |
|---|---|
| Start | Mail Merge (start / step-by-step wizard), Email Merge (start / wizard), Select Recipients (type new list, use existing list, Outlook contacts), Cancel, Edit Recipient List |
| Write & Insert Fields (כתוב והוסף שדות ✔) | Insert merge field, Address Block, Greeting Line, Picture field, Personalised hyperlink, Field format (date/time, currency, number), Edit address block / greeting line |
| Preview Results | Preview, first/previous/go to/next/last record, Find recipient, Exclude recipient |
| Finish | Finish & Merge (print, merge to new publication, add to existing publication, send email), Follow-up (print / save / export recipient list) |

**Catalog Merge** contextual tab (separate tab set) [SPEC-UI]: data source; layout (catalog page layout, rows/columns, fill across/down); insert text and picture fields; preview; merge to new / existing publication / printer.

## Review tab (סקירה)
| Group | Commands [SPEC-UI] |
|---|---|
| Proofing | Spelling, Research, Thesaurus |
| Language | Translate, **Language** (set proofing language, preferences), IME dictionary, Hangul/Hanja |
| Chinese Translation | Simplified/Traditional, dialog |

Publisher has **no** track changes, comments or compare in its ribbon [SPEC-UI: no such IDs].

## View tab (תצוגה)
| Group | Commands [SPEC-UI] |
|---|---|
| Views | Normal, Master Page |
| Layout | Single Page, Two-Page Spread |
| Show | Boundaries, Guides, Fields, Rulers, Page Navigation, Scratch Area, Graphics Manager, Baselines (horizontal/vertical) |
| Zoom | 100%, Whole Page, Zoom box, Page Width, Selected Objects |
| Window | Arrange All, Cascade, Switch Windows |

## Help tab (עזרה) (365 only)
Help, Contact Support, Feedback, What's New [SPEC-UI].

## Hidden or optional tabs
- **Developer:** Visual Basic, Macros, Macro Security, COM Add-ins.
- **Add-ins:** legacy toolbars and menus.
- **Web:** web page preview, hyperlink, hotspot, navigation bar, bookmark, form controls (textbox, text area, checkbox, option button, list box, submit), web page options.

The Web tab is a remnant of web-publication mode and appears only for web publications [INFERRED from the `TabWeb` IDs; UNKNOWN on-screen trigger].

---

## Contextual tab sets
| Tab set (appears when…) | Tab | Groups [SPEC-UI] |
|---|---|---|
| **Text Box Tools** (a text box is selected or being edited) | Format (עיצוב כלי תיבת טקסט ✔) | **Text**: Text Fit (Best Fit / Shrink on Overflow / Grow Box to Fit / Do Not Autofit), text direction (vertical), Hyphenation, Format Text Box · **Font** (as on Home) · **Alignment**: 9-way alignment in the box, Columns, Margins (gallery + custom) · **Linking**: Create Link, Break, Next, Previous · **WordArt Styles** (text fill/outline/effects: shadow, reflection, glow, bevel) · **Typography**: Drop Cap (gallery + custom), Number style, Ligatures, Stylistic sets, Swash, Stylistic alternates |
| **Drawing Tools** (a shape or line is selected) | Format | **Insert Shapes**: shapes, Edit Shape (edit points, change shape), wrap points, reroute connectors, edit text · **Shape Styles**: style gallery, fill (colour/picture/gradient/texture/pattern, tints, eyedropper), outline (colour, weight, dashes, arrows, pattern), effects (shadow, reflection, glow, soft edges, bevel, 3-D lighting/material/rotation) · **Arrange** · **Size** (height, width, Measurement pane, Size dialog) |
| **Picture Tools** (a picture is selected) | Format | **Insert** · **Adjust**: Corrections (brightness/contrast), Recolour, Set Transparent Colour, Compress Pictures, Change Picture (change / remove), Reset Picture · **Swap**: swap two pictures, swap formatting only · **Picture Styles**: styles, border, effects, **Caption** gallery · **Arrange**: arrange thumbnails + standard arrange · **Crop**: Crop, Crop to Shape, **Fit**, **Fill**, Clear Crop · **Size** |
| **Table Tools** | Design | **Table Formats** (gallery, AutoFormat, fill) · **Borders** (pen weight, colour, border menu incl. **diagonal**) · WordArt Styles · Typography |
| | Layout | **Table**: select cell/column/row/table, view gridlines · **Rows & Columns**: delete / insert above/below/left/right · **Merge**: merge, split, **diagonals** · **Alignment**: 9-way cell alignment, text direction, hyphenation, cell margins · Arrange · **Size**: height, width, **Grow to fit text** |
| **WordArt Tools** (classic WordArt) | Format | **Text**: edit text, spacing (very tight … very loose, kern pairs), even height, vertical, align (left/centre/right/word/letter/stretch justify) · **WordArt Styles** (gallery, change shape, fill, outline, effects) · Arrange · Size |
| **Master Page** (editing masters) | Master Page | Add master, Two-page master, Apply to (all / current / dialog), Duplicate, Rename, Delete · Header/Footer: show header/footer, insert page number, date, time · Close Master Page |

## Context menus (right-click) [SPEC-UI]
- **Workspace / blank page**, **ruler guide**, **multiple selection** (objects / text boxes), **right-drag-drop**, **group**, **OLE object**, **HTML fragment / web control**, **picture**, **drawn object (shape)**, **curve, curve node, curve segment** (edit points), **text** (text box border), **text insertion point**, **text edit**, **spelling**, **preview**.
- **Page navigation pane:**
  - page: insert page, delete, rename, duplicate, move, page numbers, master pages (apply, edit), two-page spread toggle
  - section: merge with previous, page-number format, expand/collapse
  - between pages: insert page in section, insert section
  - master view: add master
- **Text overflow** menus (shown when a box holds overflow text): Text Fit options, **Create Text Box Link**, cut/copy/paste options, delete text / delete object, merge field formats, **Save as Building Block**, **Save as Picture**, group/ungroup, Format Text Box, Look Up, Translate, Zoom, hyperlink (insert/edit/open/remove).
- **Table / table text:** insert, delete or select rows and columns; Font, Paragraph, Character spacing and Bullets dialogs; Format Table; Save as Building Block; Save as Picture.
- **WordArt:** cut/copy/paste/delete, building block, save as picture, group, Format WordArt.
- **Building block formatting:** keep formatting / recover formatting.
