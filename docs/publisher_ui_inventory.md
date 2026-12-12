# Publisher UI inventory

Baseline: Publisher for Microsoft 365 / 2016–2021. For each item below:
- **Where:** where it lives in Publisher
- **Behaviour:** what it does
- **Microtay requirement:** what our app must do, and the RTL adaptation where relevant
- **Test:** how to check it
- **Status:** compatibility status

Commands are listed in `publisher_menu_inventory.md`.

**Screenshots:** none of Microsoft Publisher could be captured. It cannot run in this Linux container, and the documentation sites carrying screenshots were blocked by the session's network policy. The layout diagram below is original, and Microsoft-owned images are not copied. The `images/` folder holds our own renders of real .PUB files.

```
LTR Publisher (reference)                         Microtay's Publisher (RTL mirror, proposed)
┌───────────────────────────────────────────┐      ┌───────────────────────────────────────────┐
│ QAT | title bar                  | – □ ×   │      │ × □ – |                  title bar | QAT  │
│ File Home Insert PageDesign … (tabs)       │      │        (tabs) … עיצוב עמוד הוספה בית קובץ │
│ [ribbon groups, left → right]              │      │              [ribbon groups, right → left] │
├────┬──────────────────────────────────────┤      ├──────────────────────────────────────┬────┤
│Page│ ruler (top), ruler (left)            │      │            ruler (top), ruler (right)│ Page│
│Nav │ ┌────── gray scratch area ───────┐   │      │   ┌────── gray scratch area ───────┐ │ Nav │
│pane│ │      ┌─ page ─┐                │   │      │   │                ┌─ page ─┐      │ │pane │
│    │ │      └────────┘                │   │      │   │                └────────┘      │ │     │
├────┴──────────────────────────────────────┤      ├──────────────────────────────────────┴────┤
│ Page 1 of 4 | position | size   zoom ▭── │      │ ──▭ zoom   size | position | עמוד 1 מתוך 4│
└───────────────────────────────────────────┘      └───────────────────────────────────────────┘
```

## 1. Main window
- **Behaviour:** a standard Office window with these parts:
  - title bar with the Quick Access Toolbar
  - ribbon with tabs, which can be collapsed
  - Page Navigation pane, docked left
  - workspace containing rulers, the page or spread, and the gray **scratch area**
  - status bar

  Optional panes: Clipboard, Research, Graphics Manager, Measurement (floating), Building Block Library dialog [SPEC-UI].
- **Microtay requirement:** mirror the layout for RTL. The navigation pane docks right and the vertical ruler sits on the right. Page coordinates are measured from the **page's top-right** in RTL documents, toggleable per document (see technical_architecture.md, decision D7).
- **Test:** screenshot comparison in both directions; the window behaves correctly with docking and at 100–300% DPI.

## 2. Ribbon
- **Behaviour:**
  - Office ribbon with **8 core tabs** (File, Home, Insert, Page Design, Mailings, Review, View, Help) plus contextual tab sets and Master Page view.
  - Galleries with live preview; split buttons; dialog launchers in group corners.
  - **KeyTips** appear when Alt is pressed [WEB: MS keyboard article].
  - Collapse with Ctrl+F1 [UNKNOWN for Publisher specifically; standard Office].
- **Microtay requirement:** groups ordered right to left, with dialog launchers in the *bottom-left* corner. Every visible control must work or be visibly marked "בקרוב" (coming soon). KeyTips use Hebrew letters.
- **Status:** design.

## 3. Page Navigation pane
- **Behaviour:**
  - Thumbnails of pages, or spreads when two-page view is on.
  - Drag to reorder.
  - Right-click menus (insert, delete, duplicate, rename, move page; sections; page numbering; master pages; two-page spread toggle) [SPEC-UI].
  - Can be minimised to page numbers. Switches to master thumbnails in Master Page view.
- **Microtay requirement:** RTL thumbnails, with spreads laid out right page first for Hebrew bound books (decision D8).

## 4. Workspace and scratch area
- **Behaviour:**
  - Gray area surrounding the page.
  - Objects can sit there (the "scratch area"). They are shared across all pages and don't print [DOC-VBA ScratchArea; WEB].
  - View › Scratch Area hides them [SPEC-UI `ScratchAreaShowHide`].
- **Microtay requirement:** the scratch area is stored in the document and preserved on .PUB import.

## 5. Rulers
- **Behaviour:**
  - Horizontal and vertical rulers in the chosen unit (inches, cm, picas, points, pixels [DOC-VBA PbUnitType]).
  - Ruler zero point can be moved (Ctrl+drag in older versions [UNKNOWN for 365]).
  - When a text box is being edited, the ruler shows indents and tab stops.
  - Dragging from a ruler creates a ruler guide [WEB].
- **Microtay requirement:** RTL rulers count right to left. Hebrew/English units with Hebrew labels; cm by default in the Israeli locale.

## 6. Guides and gridlines
| Kind | Where | Behaviour |
|---|---|---|
| Margin guides | Page Design › Guides; Layout Guides dialog | Blue lines at the page margins; per master page [WEB] |
| Column/row (grid) guides | Grid and Baseline Guides dialog | Equal columns and rows with gutters; snap targets [WEB] |
| Baseline guides | same dialog; View › Baselines | Horizontal (and, for East Asian, vertical) baseline grid. Text can align to it: *Line Spacing › Align text to baseline guides* [SPEC-UI `LineSpacingBaselines`] |
| Ruler guides | Drag from a ruler; Guides › Add; Ruler Guides dialog | Green lines, position set exactly in the dialog; on a page or a master [WEB] |
| Built-in guide sets | Guides gallery | Preset column/row grids [SPEC-UI `LayoutGuidesGallery`] |
| Boundaries | View › Boundaries | Dashed object outlines [SPEC-UI] |
| Smart object alignment guides | Shown while dragging | Dynamic alignment lines appear when edges or centres line up (Publisher 2010+) [UNKNOWN exact rules; the search found no source] |

Snapping: **Snap to Guides** (margin, grid, ruler guides) and **Snap to Objects** (page edges, centres, other objects) [WEB: TeachUcomp; SPEC-UI].

## 7. Selection handles
- **Behaviour:**
  - Eight resize handles.
  - A **rotation handle** (green in older versions, a circular arrow in 2013+).
  - Yellow/orange **adjustment handles** on preset shapes [SRC:libmspub adjust values].
  - Crop handles (black bars) in crop mode.
  - Linked-text indicators: **overflow indicator** (ellipsis box) and "go to next/previous box" arrows [WEB: MS "Manage text overflow"].
  - Multiple selections show one combined box. Grouped objects show a group outline, with an "Ungroup" chip in 2010+ [UNKNOWN; to verify].
- **Microtay requirement:** identical semantics; handles that work on touch screens.

## 8. Status bar
- **Behaviour:**
  - Page indicator, e.g. "Page 1 of 4".
  - Object position and size: the x/y and width/height of the selection, clicking which opens the Measurement pane [SPEC-UI `MeasurementsShow`].
  - Single page / two-page view buttons.
  - Zoom slider with percentage.
  - Spell-check status [UNKNOWN exact items].
- **Microtay requirement:** mirrored; Hebrew numerals are not used (Western digits).

## 9. Measurement pane (floating)
- **Behaviour:** precise numeric x, y, width, height, rotation; for text, tracking, scaling, kerning and line spacing [WEB; SPEC-UI].
- **Microtay requirement:** dockable "סרגל מידות" pane.

## 10. Options dialog (File › Options) [DOC-VBA Options; WEB]
- **General:** user name/initials, colour scheme of the UI.
- **Proofing:** AutoCorrect, spelling.
- **Save:** AutoRecover interval, default location.
- **Language:** editing languages including **right-to-left**. Publisher 2003 had a *Complex Scripts* tab where you set the **default text flow** of new text boxes [WEB: documentation.help pbprocSetDefaultTextDir].
- **Advanced:** editing options (drag-and-drop text, automatic selection of whole words, hyphenation zone), units of measurement, display (screen fonts, picture quality), print, mail merge.
- **Customize Ribbon, Quick Access Toolbar, Add-ins, Trust Center.**

## 11. Major dialogs
| Dialog | Opened from | Tabs / contents |
|---|---|---|
| Format Text Box / Shape / Picture / Table / WordArt ("Format Object") | double-click, right-click, group launcher | **Colours and Lines** (fill, line, BorderArt), **Size** (height, width, rotation, scale, original size for pictures), **Layout** (wrapping style and sides, position relative to page, distance from text) [UNKNOWN exact fields], **Picture** (crop, recolour, brightness, contrast), **Text Box** (vertical alignment, Text autofitting, rotate text with shape, margins (default 0.04"), columns, *Include "Continued on page…"* / *"Continued from page…"*), **Alt Text**, **Web** [WEB: MS "Understanding the Format object dialog"; Dickinson guide] |
| Font | Font group launcher | font, style, size, colour, underline style, effects (superscript, subscript, shadow, outline, emboss, engrave, small caps, all caps), OpenType typography (ligatures, number style, stylistic sets) |
| Paragraph | Paragraph launcher | **Indents and Spacing** (alignment, indents, line spacing, before/after, align to baseline), **Line and Paragraph Breaks** (widow/orphan control, keep with next, keep lines together, start in next text box) [UNKNOWN exact list] |
| Bullets and Numbering, Tabs, Drop Cap, Character Spacing (scaling, tracking, kerning) | text groups | — |
| Page Setup | Page Design | page size presets/custom, layout type (full page, booklet, envelope, folded card, multiple pages per sheet), margin guides, orientation |
| Layout Guides / Grid and Baseline Guides / Ruler Guides | Page Design › Guides | margin guides, column/row guides, baseline spacing and offset, ruler-guide positions |
| Insert Page, Delete Page, Move Page, Apply Master Page | Insert / page nav | number of pages, before/after, duplicate objects from page |
| Colour Scheme (Create New), Font Scheme (Create New) | Page Design › Schemes | 6 main colours plus hyperlink and followed-hyperlink colours [SRC:repub-docs scheme slots]; heading and body fonts |
| Design Checker (pane) | File › Info | flags empty frames, text in overflow, objects off the page, low-resolution pictures, etc. |
| Graphics Manager (pane) | View | list of pictures: linked/embedded status, missing links |
| Pack and Go wizard | File › Export | collects fonts and links for a commercial printer, another computer, or a photo printer |
| Mail Merge wizard | Mailings | step-by-step pane |

## 12. File management
- Backstage: Info, New, Open, Save, Save As, Print, Share, Export, Close, Account, Options.
- Office **AutoRecover**, recent file list with pinning, and file-in-use warnings.
- **Microtay requirement:**
  - Hebrew Backstage.
  - Show a **compatibility report** when opening a .PUB.
  - **Never overwrite the original .pub.** The default "Save" of an imported .pub goes to the native format; .PUB output is opt-in and experimental.
