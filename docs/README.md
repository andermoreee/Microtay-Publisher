# Microtay's Publisher: project documentation (Phase 1: research)

| File | Contents |
|---|---|
| `publisher_ui_inventory.md` | Window, ribbon, panes, rulers, guides, handles, status bar, dialogs, options, file management |
| `publisher_menu_inventory.md` | Every tab, group and command (summary), with proposed Hebrew terms |
| `publisher_ribbon_controls_full.md` / `publisher_controls_m365.csv` | **All 1,520 Publisher UI controls** from Microsoft's official control-ID lists, with 2013/2016/2019/365 presence |
| `publisher_ux_behavior.md` | Interaction rules (selection, transform, snapping, text, pictures, pages, shortcuts), with confidence levels |
| `publisher_document_engine.md` | Publisher's document model (from the official object model) and engine requirements, incl. Hebrew/bidi |
| `pub_file_format_research.md` | .PUB format: container, streams, chunks, text, shapes, versions, **feasibility verdict**, UNKNOWN list |
| `compatibility_matrix.md` | 75 features × (Publisher / .PUB storage known / libmspub / Microtay plan) |
| `technical_architecture.md` | Stack options, module map, preliminary decisions (final choice = Phase 2) |
| `implementation_roadmap.md` | Research milestones still open, phases 2–8, risks |
| `test_corpus_manifest.md` | 26 public .pub test files, versions, parser path, conversion results |
| `sources.md` | Every source used, with access status |
| `PROGRESS.md` | Progress report and continuation instructions |
| `images/` | Our own renders of sample .pub files through LibreOffice (fidelity evidence). No Microsoft screenshots |
| `../tools/research/` | `pubinspect.py`, `quillchunks.py` |

## Evidence tags
| Tag | Meaning |
|---|---|
| [SPEC-UI] | Microsoft *Office Fluent UI Command Identifiers*, Publisher control lists (official) |
| [DOC-VBA] | Microsoft Publisher VBA object-model reference (official) |
| [SPEC] | Microsoft Open Specifications (MS-CFB, MS-ODRAW, MS-OLEPS) |
| [SRC:x] | Read in source code of x (libmspub, repub, pubwork) |
| [OBS] | Observed in this session on real files |
| [WEB] / [WEB-HE] | Web search summaries of Microsoft support pages / third-party tutorials (English / Hebrew). Full pages could not be fetched, see sources.md |
| [INFERRED] | Reasoned guess, flagged as such |
| UNKNOWN | Could not be established |

## Phase 1 status: what's done and what remains
Done:
- UI and menu inventory: complete at control-ID level.
- Document model: from the official object model.
- .PUB format: analysed from two independent readers and checked against 23 real files.
- Feasibility verdict: import yes; .PUB save unproven.

Remaining, and it can't be done without outside input:
- verifying on-screen labels, exact dialog fields, and behaviours marked UNKNOWN in real Publisher
- paired test files from real Publisher, to resolve the 25 UNKNOWN storage items, **including RTL direction**

See `implementation_roadmap.md` R1–R5.
