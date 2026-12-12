# Implementation roadmap

Phases follow the project brief. Each milestone has an exit criterion. Nothing counts as complete until its tests pass and the compatibility matrix is updated.

## Research milestones before Phase 2 can be "complete"
| ID | Milestone | Needs | Exit criterion |
|---|---|---|---|
| R1 | **Paired-file corpus from real Publisher** (365 or 2016–2024): about 60 tiny files, each toggling one feature (RTL vs LTR paragraph, guides, two-page master, glow, scheme name, autofit, continued notices, sections…), each with a Publisher-exported PDF | **The user, or a Windows machine with licensed Publisher** | Files in `research/corpus/paired/` with manifest |
| R2 | Diff tool: block-level and Quill-chunk diff of paired files | R1 | Each ✖ in the compatibility matrix becomes ✔/◐ or stays "confirmed UNKNOWN" |
| R3 | Hebrew real-world corpus (≥20 legitimate Hebrew .pub files with Publisher PDFs) | User / community | Manifest + licences |
| R4 | Blocked sources | Network access to support.microsoft.com and learn.microsoft.com (the environment change was rejected this session), or the user pastes the pages | Official shortcut list, exact Format-dialog fields, Hebrew UI labels verified |
| R5 | Legal review of using Repub's disassembly-derived docs | Counsel | Written guidance |

## Phase 2: Architecture (est. 1–2 weeks)
- Spikes:
  - Skia+HarfBuzz vs DirectWrite Hebrew rendering
  - WPF RTL ribbon (Fluent.Ribbon)
  - libmspub built for Windows x64 and called from C# (vcpkg or CI)
  - OpenMcdf round-trip of an untouched .pub, verified byte-identical
- Output: final `technical_architecture.md`, solution skeleton, CI on GitHub Actions (Windows).

## Phase 3: Shell and Hebrew UX (3–4 weeks)
- RTL window and ribbon with all 8 tabs plus contextual tabs. Unimplemented controls are visibly marked "בקרוב".
- Workspace: rulers, page canvas, scratch area, zoom, page navigation, status bar.
- Exit: UI automation tests (FlaUI) for every tab; screenshot baselines at 100/150/200% DPI.

## Phase 4: Document engine (8–12 weeks; the largest phase)
1. Model + history (undo/redo for every command), native `.mtp` save/load with schema tests.
2. Text engine: bidi, shaping, line breaking, columns, chains, overflow, autofit, wrap, styles.
3. Pictures, shapes (presets), tables, WordArt, grouping, z-order, align/distribute, guides/snap.
4. Masters, sections, fields.
5. Printing + PDF + image export.
- Exit: golden-image tests for text (Hebrew, English, mixed), round-trip tests, PDF text extraction tests (correct logical order for RTL).

## Phase 5: .PUB compatibility (6–10 weeks, overlapping Phase 4)
1. Import through libmspub (+ Pubwork-style patches: gradients, WordArt, story offsets) into the Microtay model, with our own layout.
2. A raw CFB walker records every block and chunk, so unknown data is preserved in `.mtp` (D3).
3. Compatibility report UI.
4. Visual regression: our render vs Publisher's PDFs (R1/R3), SSIM threshold per page.
5. **Experimental** patch-in-place `.pub` writer (text edits, moves, colour changes) behind a feature flag. Ship only if R1 machine verification shows Publisher opens the output without repair prompts.
- Exit: compatibility matrix updated with measured results per feature.

## Phase 6: Windows integration (2–3 weeks)
- Installer (MSIX + WiX/Inno .exe), portable build, icon, `.pub`/`.mtp` file associations (default "open with", never claim .pub silently), recent files/jump list, autosave and crash recovery, high DPI, multiple monitors.

## Phase 7: QA (continuous + 2 weeks hardening)
- Unit, integration, golden-image, fuzzing (libFuzzer/SharpFuzz on the .pub importer, using oss-fuzz corpora), and performance (100-page newsletter) tests.

## Phase 8: Release
- `Microtay's Publisher.exe`, installer, source, documentation, compatibility matrix with measured results, test report, Hebrew user guide.

## Top risks
| Risk | Impact | Mitigation |
|---|---|---|
| RTL storage in .PUB never found | Hebrew .pub files import with wrong direction | Auto-detect direction from the text (UAX#9 first-strong) and report it; R1 paired files |
| .PUB writing not achievable | Users can't round-trip to Publisher | Be explicit: import-only + PDF; patch-in-place for simple edits |
| No access to real Publisher | Can't verify fidelity or writer | Ask the user early (R1); possibly Publisher 2024 perpetual on a test machine (its legal status after retirement to be confirmed) |
| Font licensing (Hebrew system fonts) | Rendering differs on machines without the fonts | Font substitution table + embed fonts in PDF |
| Scope (Publisher has ~1,500 controls) | Schedule | Prioritise by template usage; keep "בקרוב" markers honest |
