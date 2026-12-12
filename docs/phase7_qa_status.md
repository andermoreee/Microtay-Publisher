# Phase 7: QA hardening, status

Date: 2026-12-12. All checks below ran in this Linux container. Windows CI is set up to run the same suite. Its results could not be read from here.

## The .pub reader runs in a separate process

The editor no longer runs libmspub (native C++) inside its own process.

- **How it works:** the editor starts itself again as `MicrotayPublisher.exe --pub-worker` and passes the .pub bytes through stdin. The worker returns libmspub's events through stdout (`Microtay.IO.Pub/PubWorker.cs`).
- **If the reader fails on a file:** whether it crashes, hangs (killed after 60 s) or stops without output, the user sees a Hebrew message ("the Publisher reader stopped on this file; the file was not changed"). The editor, its open window and its unsaved work carry on.
- **Tests:** a test host plays a worker that crashes (`--crash`) and one that hangs (`--hang`). A test also checks that the worker gives byte-for-byte the same events as running in-process.
- **A bug the tests found:** the parent wrote stdin on its own thread before applying the timeout. A worker that never read stdin blocked it forever, so the 60 s limit never applied. Stdin is now written on a separate task.
- **Not done:** a memory limit for the worker (a Windows job object). A file that makes libmspub allocate without limit is still stopped only by the timeout.

## Fuzzing

`QaHardeningTests` mutates real files with byte flips, random runs, inserted and removed bytes, and truncation. Each mutated file goes through the worker, the importer and the renderer (first 4 pages). Only a clean rejection (`InvalidDataException`) is allowed; any other exception fails the test.

| Campaign | Iterations | Result |
|---|---|---|
| Mutated .pub (5 seed files) | 2000 | 476 imported, 275 partly imported, 1249 rejected; **0 reader crashes**, **0 importer/renderer exceptions** (after the fix below) |
| Mutated WMF (13 pictures from the corpus) | 20000 | no exception, none slower than 5 s |
| Truncated newsletter (0–99.9 %) | 7 | all rejected or partly imported |
| Files from public exploit reports (`tests/corpus/malformed`) | 3 | rejected or imported, never fatal |

- **Bug found and fixed:** mutation 341 of `SampleNewsletter.pub` produced a picture with no bytes. The renderer threw (`SKImage.FromEncodedData` on an empty buffer).
  - The importer now reports empty pictures instead of keeping them.
  - The renderer draws any picture it cannot decode as a marked frame.
  - Regression test: `RegressionEmptyPictureFoundByFuzzing`.
- The normal test run uses 12 .pub mutations and 250 WMF mutations to stay fast. To run a long campaign: `MICROTAY_FUZZ_ITERATIONS=2000 dotnet test --filter "FullyQualifiedName~Mutated"`.
- This is mutation fuzzing driven by tests, not coverage-guided fuzzing (libFuzzer/AFL on libmspub). That would find more and is still to do.

## Performance: 100-page publication

`PerformanceTests.HundredPagePublication` builds 100 A4 pages: 200 linked text boxes holding one Hebrew story of 3000 sentences, plus 300 shapes and 100 tables. Measured in this container:

| Operation | Time |
|---|---|
| Build the document | 0.04 s |
| Render 100 thumbnails (200 px), first time | 1.31 s |
| Render 100 thumbnails again (layout cached) | 0.33 s |
| Render one page at 1600 px | 0.02 s |
| Type one letter at the start of the 200-box story, redraw page 100 | 0.43 s at first; **about 0.08 s** after the caches below |
| Undo | 0.003 s |
| Save .mtp (64 KB) / open .mtp | 0.54 s / 0.21 s |
| Export PDF, 100 pages (638 KB) | 0.48 s |

**Improved:** typing in a very long linked story still lays out the whole chain again, but two caches now stop it from shaping all the text again:

- each paragraph's preparation (bidi and shaping), reused while its text, formats and context are unchanged;
- each font's shaping results.

A keystroke at the start of the 200-box story went from 0.43 s to about 0.08 s (0.26 s in one run of three). `LayoutCachesNeverShowStaleText` checks that changed text, formats and font schemes are never shown stale. Laying out only from the edited box onward would cut this further. Not done.

The test's limits are far above these numbers. They catch large regressions without failing on a slow CI machine.

## Golden-image tests

`GoldenImageTests` renders 7 pages and compares them with reference pictures in `tests/golden/linux/`:

- 6 pages from the corpus;
- 1 Hebrew page built in code, with numbers, ₪, an e-mail address, a table and a shape.

How the comparison works:

- **Tolerance:** a pixel counts as different when any channel differs by more than 32. A page fails when more than 0.4 % of its pixels differ, and a diff picture is written to `artifacts/golden/`.
- **Fonts:** the references record the fonts they were made with (`fonts.txt`: Liberation Sans, David CLM). Linux CI installs those fonts. With other fonts, the test says it compared nothing instead of failing.
- **Windows:** has no references yet. Its renders are saved for review.
- **Self-test:** `ComparisonNoticesAMovedObject` checks that moving a shape 1 cm is detected.

I checked the Hebrew reference by eye, and measured that ₪ sits on the left of its number, as UAX #9 requires.

## Still to do in QA

- Run everything on Windows: the app itself, the smoke test, the installer.
- Accessibility check (Narrator, keyboard-only use, high contrast) on the real window.
- Coverage-guided fuzzing of libmspub; a memory limit for the worker.
- Visual comparison against PDFs printed by Microsoft Publisher (needs Publisher; see R1/R3 in the risk register).
