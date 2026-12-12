# Test report

Version 0.6.0 (preview). Date: 2026-12-12. Where run: Linux container (.NET 10.0.16, Ubuntu-based, Liberation and Culmus fonts).

## Summary

- **325 automated tests, all passing** (`dotnet test`, 12–14 s).
- **Release build: 0 warnings, 0 errors**, including the WPF application, which compiles on Linux.
- **Not run on Windows.** CI (`.github/workflows/ci.yml`) is set up to build, test, start and package the application on Windows. Its results could not be read from the development environment, so nothing Windows-only is claimed as tested here.
- **Not checked against Microsoft Publisher.** There is no Publisher installation, so no file made by Publisher for comparison (milestone R1). Import fidelity is measured against the public corpus and LibreOffice's rendering of it.

## Tests by area

Tests column: test methods. Theories run several cases each, giving 325 in total.

| Area | File | Tests | What is covered |
|---|---|---|---|
| Editor commands, File operations, save rules | `EditorTests.cs` | 32 | every ribbon command's enable/run; .pub never overwritten; unsaved-changes prompts |
| Text editing | `TextEditingTests.cs` | 25 | caret, selection, typing, delete, bidi caret movement, undo merge |
| Tables | `TableTests.cs` | 17 | insert, rows/columns, merge/split, cell text |
| Insert tools | `InsertToolsTests.cs` | 16 | text, pictures, WordArt, fields, business info, symbols |
| .pub import against the corpus | `PubCompatibilityTests.cs` | 15 | all 23 corpus files import with nothing left unmapped; pictures, shapes, groups, tables, linked stories, masters; WMF player; crop and arrowheads (synthetic) |
| Text formatting and flow | `TextToolsTests.cs`, `TextFlowTests.cs` | 26 | fonts, spacing, lists, columns, linked boxes, autofit, text wrap |
| Rendering, viewport | `RenderingTests.cs`, `ViewportTests.cs` | 20 | Hebrew shaping, zoom/scroll, rulers, hit testing |
| Pages, objects, history | `PageToolsTests.cs`, `ObjectToolsTests.cs`, `HistoryTests.cs` | 29 | masters, page setup, align/arrange, crop, effects, undo/redo |
| QA hardening | `QaHardeningTests.cs` | 8 | out-of-process reader (crash, hang, same output); fuzzing; malformed and truncated files |
| .pub import basics | `PubImportTests.cs` | 7 | bridge, report, original bytes kept |
| Windows integration (portable logic) | `WindowsIntegrationTests.cs` | 6 | settings, portable mode, recent files, command line, packaging files, print layout |
| AutoRecover | `AutoRecoveryTests.cs` | 6 | copies, orphans after a crash, recovery |
| Styles, PDF, .mtp, model, bidi, image export | 6 files | 26 | |
| Golden images | `GoldenImageTests.cs` | 2 (8 cases) | 7 pages against reference pictures |
| Performance | `PerformanceTests.cs` | 2 | 100-page publication; layout caches never stale |
| Command list document | `CommandListDoc.cs` | 1 | `docs/ui_commands.md` is current |

## Import results on the public corpus (23 files)

- **Events left unmapped:** none, in every file.
- **SampleNewsletter.pub:** 63 text boxes, 10 pictures, 14 shapes, 9 groups, 10 linked stories.
- **Rendering:** every page renders. Renders compare well with LibreOffice's import of the same files (`docs/images/phase5/`).
- **Known gaps** (data libmspub does not give, or the format is not documented):
  - text wrap;
  - stored paragraph direction (inferred from the text, with a warning);
  - the stored order of linked boxes (inferred, with a warning);
  - table borders and fills;
  - EMF, TIFF and PICT pictures (kept, shown as marked frames).

  See `docs/phase5_pub_compatibility_status.md`.

## Robustness

| Check | Result |
|---|---|
| 2000 mutated .pub files through the reader, importer and renderer | 476 imported, 275 partly imported, 1249 rejected, **0 crashes, 0 unexpected exceptions** |
| 20000 mutated WMF pictures | no exception, none over 5 s |
| Reader crash / hang (test worker) | reported in Hebrew, editor continues; hang stopped by the timeout |
| Files from public exploit reports | rejected or imported, never fatal |

**Bugs found by these tests and fixed:**

1. An empty picture made the renderer throw (found by fuzzing).
2. A worker that never read its input could block the editor past the timeout (found by the hang test).
3. A test changed a global setting while other tests ran in parallel (found by a flaky run).

## Performance (100 pages, 200 linked boxes, 300 shapes, 100 tables)

| Operation | Time |
|---|---|
| 100 thumbnails, first time | 1.31 s |
| One page at 1600 px | 0.02 s |
| Save .mtp / open .mtp | 0.54 s / 0.21 s |
| PDF, 100 pages | 0.48 s |
| One keystroke at the start of the 200-box story | about 0.08 s (was 0.43 s before the layout caches) |

## Not tested

- **The application window on Windows:** layout, ribbon, dialogs, mouse and keyboard, high DPI, Narrator, high contrast. The CI smoke test will give the first screenshots.
- **On Windows:** the installer, file associations, jump list, printing to a real printer.
- **Against Microsoft Publisher:** import of files made by Publisher, Hebrew `.pub` files in particular (none in the public corpus), and visual comparison with Publisher's own print-out.
- **Coverage-guided fuzzing** of libmspub.
