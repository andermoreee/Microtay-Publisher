# Technical architecture (Phase 2, updated in Phase 3)

Status: **Phase 2 design, 2026-12-12.** This replaces the Phase 1 feasibility assessment, which is still in git history (commit `08b05d3`). Decisions are recorded as ADRs in [`adr/`](adr/README.md); this document is the overview. The three Phase 2 spikes that back them are in `spikes/*/RESULT.md`.

## 1. Stack (ADR-0001)
| Layer | Choice | Verified by |
|---|---|---|
| Runtime | C# / **.NET 10 LTS**, self-contained win-x64 | solution builds; 300 tests pass on Linux (Phase 5, first session) |
| Shell | **WPF**, `FlowDirection=RightToLeft`, Hebrew resources | `src/Microtay.App` compiles (Linux, `EnableWindowsTargeting`); run on Windows in CI |
| Ribbon | Fluent.Ribbon 11.0.2 (MIT) | ribbon built from the command registry; compiles, not yet run on Windows |
| Document rendering | **SkiaSharp** 4.159 (screen, raster, print), one renderer; canvas via SkiaSharp.Views.WPF | Spike C; `Microtay.Rendering` + screenshot tests |
| Bidi | system **ICU** `ubidi_*` (Windows 10 1903+ `icu.dll`) | Spike C; `BidiTests` |
| Shaping | **HarfBuzz** (HarfBuzzSharp) | Spike C (niqqud, mirroring) |
| .pub container | **OpenMcdf 3.4** (MPL-2.0) | Spike A: 23/23 stream-identical round-trip |
| .pub content | **libmspub** `33709dc` + our patches, via the `pubbridge` C ABI | Spike B: 23/23 imports; `PubImportTests` |
| PDF | Skia PDF as the draft export for v0.1; own production writer later (ADR-0008, accepted) | Measured in `PdfExportTests`: CFF fonts become Type 3; brackets around Latin text in Hebrew extract wrongly |
| Tests | xUnit; corpus-driven; golden images later | `tests/Microtay.Tests` |
| CI | GitHub Actions: Linux (libs + native + tests), Windows (full solution + native via MSYS2) | `.github/workflows/ci.yml` |

## 2. Layering
```
             ┌──────────────────────── Microtay.App (WPF, Hebrew RTL shell) ─────────────────────────┐
             │ ribbon · backstage · page navigator · canvas host · dialogs · status bar · KeyTips      │
             └───────┬──────────────────────┬────────────────────────┬─────────────────────────────────┘
                     │ commands             │ draws                   │ open / save / export
             Microtay.History        Microtay.Rendering         Microtay.IO.Pub   Microtay.IO.Native 
             (undo, transactions)    (Skia: screen/print/PDF)   (.pub import)     (.mtp, autosave)
                     │                      │                        │                │
                     └───────────► Microtay.Document ◄── Microtay.Text (bidi, shaping, layout) ◄┘
                                   (model, EMU, no UI refs)
                                                                     native/pubbridge ─ libmspub (C++)
   Microtay.Editor (Phase 3) sits between the App and these libraries: session, selection, command registry,
   ribbon layout, canvas interaction and viewport. It has no WPF references, so it is tested on Linux.
```
Rules:
- Arrows point at dependencies. `Microtay.Document` depends on nothing; nothing below the App references WPF (`Microtay.Rendering` uses SkiaSharp only).
- Only commands change the model (ADR-0007). Renderers, exporters and the UI read it.
- Document text never goes through WPF or DirectWrite text layout (ADR-0006).

## 3. The 17 requested modules
| # | Module | Project | Design | Phase | Status now |
|---|---|---|---|---|---|
| 1 | Application shell | `Microtay.App` + `Microtay.Editor` (`EditorApp`) | ADR-0001 | 3 | backstage, page navigator, canvas, status bar; compiled, not run |
| 2 | Hebrew RTL UI | `Microtay.App` | ADR-0001, ADR-0005 | 3 | `he-IL` culture, mirrored window, LTR canvas, RTL rulers |
| 3 | Ribbon | `Microtay.Editor/Commands` (registry, layout) + `Microtay.App` (Fluent.Ribbon) | ADR-0001, `publisher_ribbon_controls_full.md` | 3 | 137 commands, 82 implemented ([ui_commands.md](ui_commands.md)) |
| 4 | Document engine | `Microtay.Document` | ADR-0002 | 2 ✔ / 4 | model + tests |
| 5 | Page rendering | `Microtay.Rendering` | ADR-0006 | 3–4 | pages, canvas, thumbnails, rulers |
| 6 | Text engine | `Microtay.Text` + `Microtay.Rendering/TextLayout.cs` | ADR-0006 | 3 / 4 | bidi, shaping, fallback, justify, columns, chains, overflow; in-place editing, text fit, wrap, fields (Phase 4) |
| 7 | Image engine | `Microtay.Rendering` (decode, crop, recolour; EMF/WMF via Windows GDI+) | ADR-0001 | 4 | – |
| 8 | Shapes | `Microtay.Document` (presets) + `Microtay.Rendering` (geometry) | ADR-0002 | 3 / 4 | 17 presets drawn and insertable |
| 9 | Selection and transform | `Microtay.Editor` (`CanvasInteraction`, `CanvasViewport`) + `SetBoundsCommand` | ADR-0007 | 3 | move, resize, rotate, snap, marquee, nudge; tested |
| 10 | File import/export | `Microtay.IO.*` | ADR-0003, ADR-0009 | 3–5 | .pub import (text frames); `.mtp` v0.1 read/write |
| 11 | PUB compatibility layer | `Microtay.IO.Pub`, `native/pubbridge` | ADR-0003, ADR-0004 | 5 | bridge + patched libmspub; report |
| 12 | Undo/redo | `Microtay.History` | ADR-0007 | 2 ✔ | implemented, 10 tests |
| 13 | Printing | `Microtay.App` (WPF print dialog, `PrintTicket`) + `Microtay.Rendering` | ADR-0006 | 6 | – |
| 14 | PDF export | `Microtay.Rendering` | ADR-0008 | 3 / 4 | draft PDF via Skia (CFF fonts become Type 3); image export; production writer after Phase 5 |
| 15 | Templates | `templates/` (original Hebrew `.mtp`) + backstage gallery | ADR-0009 | 6 | – |
| 16 | Autosave/recovery | `Microtay.IO.Native` | ADR-0004, ADR-0009 | 4 | – |
| 17 | Preferences | `Microtay.App` (`%APPDATA%\Microtay\settings.json`) | – | 3 | – |

## 4. Import data flow (.pub)
```
file.pub ──bytes──► pubbridge (libmspub, native) ──JSON events──► PubImporter ──► Publication
   │                                                                   │
   └───────── stored unchanged as ForeignData("pub","original") ◄──────┘     + PubImportReport (Hebrew)
```
Phase 5 (first session) added libmspub patch 0002, which marks objects, groups, masters, backgrounds and story ids in the event stream, so the importer rebuilds pictures, shapes, tables, groups, masters and linked text (docs/phase5_pub_compatibility_status.md). A second path is still planned, once paired Publisher files can verify it: OpenMcdf → our structure reader of `Contents`/`Quill`/`Escher` → stories, chains, masters, guides. It is cross-checked against the libmspub path on the corpus. libmspub runs out-of-process with a timeout, so a malformed file can't crash the app.

## 5. Safety rules built into the architecture
1. Imported originals are kept byte-for-byte and never become the save target (ADR-0004).
2. Saves are atomic (temp file + replace, `.bak` kept until success).
3. Every unmapped object is counted in the import report; Phase 5 adds on-page placeholders.
4. UI controls exist only when their command exists. The shell has no inert buttons; Phase 3 builds the ribbon from the command registry, so an unimplemented command shows as disabled with a "לא מומש עדיין" tooltip.

## 6. Build
- **Linux (dev container, CI):** `native/build-native.sh` builds libmspub (pinned + patched) and `libpubbridge.so`; then `dotnet test Microtay.slnx`. The WPF project compiles but can't run.
- **Windows (CI):** MSYS2 MINGW64 builds libmspub and `pubbridge.dll` with the same script; `dotnet build`/`test` on `windows-latest`; artifact: the unpackaged app folder. The installer (MSIX or Inno Setup) and signing are Phase 6.
- **Minimum OS:** Windows 10 1903 (system ICU).

## 7. Open questions
| Question | Decided in |
|---|---|
| Production PDF writer (CFF embedding, `/ActualText`, PDF/X, tagged PDF) | After Phase 5, ADR-0008 (decided) |
| `.mtp` master pages (styles, fields, wrap and AutoRecover done in Phase 4) | ADR-0009 |
| EMF/WMF rendering | WMF: Microtay's own player from [MS-WMF] (Phase 5). EMF: open |
| How .pub stores paragraph direction (**UNKNOWN**) | Phase 5, needs Hebrew .pub samples made in real Publisher |
| Whether a rewritten compound file opens in Microsoft Publisher | Phase 5, needs a Windows machine with Publisher |
