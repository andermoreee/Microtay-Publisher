# Phase 3: Publisher-like Hebrew UI, status

Date: 2026-12-12. Applies to commit `8f6b801` and later.

## What exists

| Area | Where | Verified by |
|---|---|---|
| Command registry: 137 commands, Publisher control ids, Hebrew labels, shortcuts, key tips | `Microtay.Editor/Commands` | `CommandRegistryTests`; list in [`ui_commands.md`](ui_commands.md) (generated) |
| Ribbon layout: בית, הוספה, עיצוב עמוד, דברי דואר, סקירה, תצוגה, plus the contextual tabs כלי תיבת טקסט, כלי ציור and כלי תמונה | `RibbonLayout.cs` | `RibbonLayoutTests` (every item maps to a registered command) |
| Editor session: selection, tools, view options, dirty state, binding-aware margins | `EditorSession.cs` | `EditorActionTests` |
| Canvas interaction: select, marquee, move, 8-handle resize (Shift keeps proportions), rotate, snapping to margins, page, centre and objects (Alt turns it off), create by dragging, arrow-key nudge, Tab, Delete, Esc | `CanvasInteraction.cs` | `CanvasInteractionTests` |
| Viewport: whole-page and page-width fit, zoom at the cursor, centre on selection, scroll clamping | `CanvasViewport.cs` | `CanvasViewportTests` |
| Editing actions: insert text box, shape (17 presets), picture and placeholder; clipboard; z-order; group and ungroup; align and distribute; rotate and flip; fill and line; character and paragraph formatting with logical RTL alignment; pages (insert, delete, move, rename, size, orientation, margins); colour schemes; page background | `EditorActions.cs`, `StandardCommands.cs` | `EditorActionTests` |
| File operations: new, open `.mtp` and `.pub` (import + compatibility report), save and save as `.mtp` (atomic; never over the source `.pub`), draft PDF export, recent files | `EditorApp.cs`, `Microtay.IO.Native/MtpPackage.cs` | `EditorAppTests`, `MtpPackageTests` |
| Renderer: Hebrew/bidi text layout (HarfBuzz, ICU, per-character font fallback, niqqud, justification, columns, overflow), shapes, pictures, tables, page and canvas drawing, thumbnails, PDF | `Microtay.Rendering` | `TextLayoutTests`, `CanvasScreenshotTests` (images below) |
| Rulers in cm; zero at the page's right edge for RTL publications; selection and margins shaded | `RulerRenderer.cs` | `IconAndRulerScreenshotTests` |
| Original icon set (84 icons, drawn in code; no Microsoft artwork) | `Icons.cs` | every command icon key is drawn (test) |
| WPF shell: Fluent.Ribbon window, Hebrew culture and mirroring, backstage, quick access toolbar, page navigator with thumbnails and a page menu, canvas with rulers and scroll bars, status bar (page, position/size, notices, zoom slider), key bindings, dialogs, plain-text editing dialog | `Microtay.App` | **compiles only** (see below) |

## Not verified

- **The WPF application has not been run.** This environment has no Windows machine, so `Microtay.App` was compiled on Linux (`EnableWindowsTargeting`) but never started. No screenshot of the real window exists. The following need checking on Windows:
  - Fluent.Ribbon under `FlowDirection=RightToLeft`: tab order, group mirroring, Hebrew strings of its own controls, and the contextual tab colours.
  - Quick access toolbar: whether the copies follow the enabled state of the source controls.
  - Tooltips on disabled (not yet implemented) controls (`ToolTipService.ShowOnDisabled` with Fluent `ScreenTip.DisableReason`).
  - Canvas: high-DPI scaling, mouse capture during drags, keyboard focus after ribbon clicks.
- The images below are produced by the same renderer and interaction code the canvas uses, drawn off-screen in tests. They are **not** screenshots of the application window.
- Only the plain-text editing dialog is available for text; in-place text editing on the page is Phase 4.

## Renderer output (from tests)

| Image | Shows |
|---|---|
| ![](images/phase3/canvas_hebrew_flyer.png) | New publication: justified Hebrew with numbers and Latin, niqqud, centred title in a scheme colour, rotated star, arrow, picture placeholder, overflow marker, margin guides, selection handles |
| ![](images/phase3/canvas_newsletter_spread.png) | `SampleNewsletter.pub` imported, two-page spread. Each column repeats the story start because libmspub does not provide the frame chain yet (Phase 5) |
| ![](images/phase3/rulers.png) | Rulers: right-to-left horizontal ruler, shaded selection extent (12–18 cm from the right edge) |
| ![](images/phase3/icons.png) | The icon set at 32 and 16 px |

## Known gaps carried into Phase 4 and 5

- In-place text editing, text cursor, and selection of text ranges (Phase 4). Formatting commands now apply to whole selected frames.
- Tables: only rendering of imported tables, no table insert or edit (Phase 4).
- Imported `.pub` content: pictures, shapes, tables, master pages and frame chains are not mapped (Phase 5). The compatibility report lists them.
- Printing (Phase 6). The command is visible and disabled.
- Autosave and recovery (Phase 4).
