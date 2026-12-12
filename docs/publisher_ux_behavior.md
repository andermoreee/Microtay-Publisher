# Publisher UX behaviour

Each rule is written as a testable statement. **Confidence:**
- **H**: from official Microsoft text, or two or more agreeing sources
- **M**: one credible source, or older-version docs
- **L/UNKNOWN**: conflicting or no source; needs someone to observe it in real Publisher

Sources are listed in `sources.md`.

## 1. Selection
| # | Behaviour | Conf. | Source |
|---|---|---|---|
| S1 | Clicking an object selects it and shows its handles. Clicking text inside a text box puts the cursor in the text **and** selects the box (the text box tools appear) | H | MS docs, general |
| S2 | Shift+click (and Ctrl+click) adds an object to or removes it from the selection | M | 2003 docs; to verify Ctrl |
| S3 | Dragging a marquee on empty page or workspace selects the objects *fully* inside it | M | UNKNOWN whether partial overlap selects |
| S4 | Ctrl+A selects all objects on the page; inside text it selects all text in the story | M | `SelectAll`, `SelectAllTextboxText` IDs |
| S5 | Esc while editing text exits text editing and leaves the box selected | M | UNKNOWN |
| S6 | Master-page objects can't be selected in Normal view (they must be edited in Master Page view, Ctrl+M) | H | MS docs |
| S7 | Tab / Shift+Tab cycle selection through objects in z-order when no text is being edited | L | UNKNOWN |

## 2. Moving, resizing and rotating
| # | Behaviour | Conf. | Source |
|---|---|---|---|
| M1 | Dragging an object moves it, snapping to guides and objects when snapping is on | H | TeachUcomp, MS |
| M2 | **Nudge:** arrow keys move the selected object(s). **Alt+arrow** gives a fine nudge (Publisher 2003 list). Sources conflict for newer versions (Ctrl/Shift+arrow) | L | documentation.help 2003; tutorialtactic |
| M3 | The nudge distance is configurable (Options › Advanced › "Arrow keys nudge objects by …") | M | UNKNOWN in 365 |
| M4 | **Shift+drag a corner handle** keeps proportions. **Ctrl+drag a handle** resizes from the centre. **Ctrl+Shift** does both | M | documentation.help 2003 "Resize an object" |
| M5 | Pictures keep their proportions by default when dragged by a corner | L | UNKNOWN |
| M6 | **Rotation handle:** free rotation. **Shift+drag** rotates in **15° steps**. **Ctrl+drag** rotates around the opposite handle | H | MS "Rotate or flip objects" |
| M7 | Arrange › Rotate gallery: rotate left/right 90°, flip vertical/horizontal, free rotate, more rotation options | H | SPEC-UI |
| M8 | Shift+drag (moving) constrains movement to horizontal or vertical | L | UNKNOWN |
| M9 | **Ctrl+drag** (moving) creates a copy; right-drag shows a "move here / copy here" menu | M | `ContextMenuRightDragDrop` exists; Ctrl copy UNKNOWN |
| M10 | The status bar and Measurement pane update position and size live during a drag | M | — |

## 3. Snapping and alignment
- **Snap to Guides** snaps to margin, grid and ruler guides. **Snap to Objects** snaps to page edges, page centres and other objects' edges and centres. Both are toggles on Page Design › Layout [H].
- Holding **Alt while dragging** temporarily turns snapping off [L, UNKNOWN for Publisher; common Office behaviour].
- Dynamic alignment lines appear while dragging (2010+) [L, UNKNOWN rules].
- Align and Distribute act on 2+ objects, or on 1 object with **Relative to Margin Guides/Page** [H, SPEC-UI `AlignRelativeToPage`].
- **Baseline alignment:** a paragraph can be set to align its lines to the baseline grid [H, SPEC-UI].

## 4. Text editing
| # | Behaviour | Conf. |
|---|---|---|
| T1 | Draw Text Box: the cursor becomes a crosshair; click-drag sets the size; a click alone creates a default box [M] | M |
| T2 | **Overflow:** text that doesn't fit is stored in overflow, and an **overflow indicator (…)** appears on the box edge [H, MS "Manage text overflow"] | H |
| T3 | **Linking:** select the box, then Create Link (or click the overflow indicator). The cursor becomes a "pitcher"; click an empty text box to flow text into it. Pressing Esc cancels [H] | H |
| T4 | A text box being linked to must be empty; text boxes with **autofit** (Best Fit / Shrink) cannot be part of a chain [H, MS "About connecting text boxes"] | H |
| T5 | Break link: the text that flowed beyond the first box goes back into overflow of the first box [H] | H |
| T6 | Next/Previous arrows on linked boxes jump between boxes; Ctrl+Shift+Tab/Tab may also do this (UNKNOWN) | M |
| T7 | "Continued on page X" / "Continued from page X" notices are switched on per text box in Format Text Box; they are hidden when the next box is on the same page or on a master [M, 2003 docs] | M |
| T8 | **Text Fit:** Best Fit (resize text to fit the box), Shrink Text on Overflow, Grow Text Box to Fit, Do Not Autofit [H, SPEC-UI + DOC-VBA PbTextAutoFitType] | H |
| T9 | Columns inside a text box (number + spacing); text flows column to column [H] | H |
| T10 | Hyphenation per text box (automatic, zone) [H, SPEC-UI] | H |
| T11 | **Text direction:** the Home › Paragraph LTR/RTL buttons set paragraph direction. In 2003, the default flow for new text boxes was set in Options › Complex Scripts. The RTL options appear only when an RTL editing language is enabled [M, 2003 docs; SPEC-UI] | M |
| T12 | Typing replaces the selection; Ctrl+Z works per typing burst (coalescing UNKNOWN) | L |
| T13 | Paste options gallery: keep source formatting / merge formatting / keep text only [M, SPEC-UI `PasteGallery`] | M |

## 5. Pictures
| # | Behaviour | Conf. |
|---|---|---|
| P1 | **Crop:** click Crop; black crop handles appear; drag them. Dragging the picture inside the crop moves it within the frame. Shift+drag rotates within 15° [H, MS "Crop a picture"] | H |
| P2 | **Fit** scales the picture to sit wholly inside the frame (may leave gaps). **Fill** scales it to cover the frame and crops the overflow [H] | H |
| P3 | **Change Picture** replaces the image but keeps the frame size and position [M] | M |
| P4 | **Reset Picture** discards formatting changes [M] | M |
| P5 | **Picture placeholder:** an empty frame with an icon; clicking the icon opens Insert Picture. The picture is fitted or filled into the frame [M] | M |
| P6 | **Swap:** select two pictures, then Swap exchanges them (or only their formatting); dragging a picture onto another shows a swap icon (2010+) [M, SPEC-UI `PictureSwapTwoPicture`] | M |
| P7 | **Arrange Thumbnails:** pictures imported in bulk land on the scratch area and can be arranged [M, SPEC-UI `ArrangeThumbnails`] | M |

## 6. Pages
- Insert page (before/after, count, duplicate objects), delete, duplicate, move, rename; drag in the navigation pane to reorder [H].
- **Two-page spread** view; master pages per page or spread; **Ctrl+M** toggles master view [M, sources conflict for 365].
- Sections with independent page numbering, from the navigation pane context menu [H, SPEC-UI].

## 7. Clipboard, undo, history
- Cut/Copy/Paste, Ctrl+X/C/V; Paste Special; Office Clipboard pane [H].
- Pasting an object places it at the same position if that spot is free, otherwise slightly offset [L, UNKNOWN].
- Ctrl+Z / Ctrl+Y undo and redo with a **multi-level history** (count UNKNOWN; 2003 had 20 levels [L]) [M].
- Format Painter: single click applies once, double click locks it [M, standard Office].

## 8. Zoom and scroll
- Zoom box with presets (Whole Page, Page Width, Selected Objects, 100%, plus percentages) [H, DOC-VBA PbZoom, SPEC-UI].
- Ctrl+mouse wheel zooms [M]. **F9** toggles 100% / the previous zoom [M; one source says print preview, so this conflicts].
- Mouse wheel scrolls vertically; Shift+wheel scrolls horizontally [L].

## 9. Keyboard shortcuts (consolidated; verify against Microsoft's official list)
| Keys | Action | Conf. |
|---|---|---|
| Ctrl+N / O / S / P | New / Open / Save / Print | H |
| Ctrl+Z / Ctrl+Y | Undo / Redo | H |
| Ctrl+X / C / V | Cut / Copy / Paste | H |
| Ctrl+B / I / U | Bold / Italic / Underline | H |
| Ctrl+Shift+> / < | Increase / decrease font size | M |
| Ctrl+L / E / R / J | Align left / centre / right / justify | M |
| Ctrl+M | Toggle master page / foreground | M |
| Ctrl+Shift+G | Group / ungroup (toggle) | M (conflicting sources) |
| Ctrl+Shift+N / Ctrl+Enter | Insert page (UNKNOWN) | L |
| Alt+arrow | Nudge | M |
| Ctrl+F / Ctrl+H | Find / Replace | H |
| F7 | Spelling | H |
| F9 | Zoom toggle | L |
| Alt / F10 | KeyTips | H |

Hebrew-specific additions for Microtay: **Ctrl+Right Shift** = RTL paragraph and **Ctrl+Left Shift** = LTR paragraph, matching Word and Windows conventions. Hebrew KeyTips.

## 10. Microtay RTL interaction decisions (proposed; see technical_architecture.md)
- In an RTL page, "align left/right" on objects keep their *geometric* meaning. Paragraph alignment uses *start/end* semantics, labelled "ימין/שמאל" according to paragraph direction.
- Arrow-key nudging is geometric (→ moves right), not logical.
- Text cursor movement in mixed text follows visual order for arrow keys and logical order for Home/End, as Windows does.
