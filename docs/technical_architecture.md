# Technical architecture (Phase 2)

Status: **Phase 2 design, 2026-12-12.** This replaces the Phase 1 feasibility assessment, which is still in git history (commit `08b05d3`). Decisions are recorded as ADRs in [`adr/`](adr/README.md); this document is the overview. The three Phase 2 spikes that back them are in `spikes/*/RESULT.md`.

## 1. Stack (ADR-0001)
| Layer | Choice | Verified by |
|---|---|---|
| Runtime | C# / **.NET 10 LTS**, self-contained win-x64 | solution builds; 59 tests pass on Linux |
| Shell | **WPF**, `FlowDirection=RightToLeft`, Hebrew resources | `src/Microtay.App` compiles (Linux, `EnableWindowsTargeting`); run on Windows in CI |
| Ribbon | Fluent.Ribbon (MIT); fallback WPF Ribbon | Phase 3 evaluation |
| Document rendering | **SkiaSharp** (screen, raster, print), one renderer | Spike C |
| Bidi | system **ICU** `ubidi_*` (Windows 10 1903+ `icu.dll`) | Spike C; `BidiTests` |
| Shaping | **HarfBuzz** (HarfBuzzSharp) | Spike C (niqqud, mirroring) |
| .pub container | **OpenMcdf 3.4** (MPL-2.0) | Spike A: 23/23 stream-identical round-trip |
| .pub content | **libmspub** `33709dc` + our patches, via the `pubbridge` C ABI | Spike B: 23/23 imports; `PubImportTests` |
| PDF | Skia PDF for drafts; production writer **open** (ADR-0008) | Spike C: CFF fonts become Type 3 |
| Tests | xUnit; corpus-driven; golden images later | `tests/Microtay.Tests` |
| CI | GitHub Actions: Linux (libs + native + tests), Windows (full solution + native via MSYS2) | `.github/workflows/ci.yml` |

## 2. Layering
```
             ┌──────────────────────── Microtay.App (WPF, Hebrew RTL shell) ─────────────────────────┐
             │ ribbon · backstage · page navigator · canvas host · dialogs · status bar · KeyTips      │
             └───────┬──────────────────────┬────────────────────────┬─────────────────────────────────┘
                     │ commands             │ draws                   │ open / save / export
             Microtay.History        Microtay.Rendering*        Microtay.IO.Pub   Microtay.IO.Native*
             (undo, transactions)    (Skia: screen/print/PDF)   (.pub import)     (.mtp, autosave)
                     │                      │                        │                │
                     └───────────► Microtay.Document ◄── Microtay.Text (bidi, shaping, layout) ◄┘
                                   (model, EMU, no UI refs)
                                                                     native/pubbridge ─ libmspub (C++)
   * = created in Phase 4
```
Rules:
- Arrows point at dependencies. `Microtay.Document` depends on nothing; nothing below the App references WPF.
- Only commands change the model (ADR-0007). Renderers, exporters and the UI read it.
- Document text never goes through WPF or DirectWrite text layout (ADR-0006).

## 3. The 17 requested modules
| # | Module | Project | Design | Phase | Status now |
|---|---|---|---|---|---|
| 1 | Application shell | `Microtay.App` | ADR-0001 | 3 | window skeleton |
| 2 | Hebrew RTL UI | `Microtay.App` (Resources, mirroring helpers) | ADR-0001, ADR-0005 | 3 | root window mirrored, `he-IL` |
| 3 | Ribbon | `Microtay.App` (Fluent.Ribbon) | ADR-0001, `publisher_ribbon_controls_full.md` | 3 | – |
| 4 | Document engine | `Microtay.Document` | ADR-0002 | 2 ✔ / 4 | model + tests |
| 5 | Page rendering | `Microtay.Rendering` | ADR-0006 | 4 | spike only |
| 6 | Text engine | `Microtay.Text` | ADR-0006 | 2 / 4 | bidi runs implemented and tested |
| 7 | Image engine | `Microtay.Rendering` (decode, crop, recolour; EMF/WMF via Windows GDI+) | ADR-0001 | 4 | – |
| 8 | Shapes | `Microtay.Document` (presets) + `Microtay.Rendering` (geometry) | ADR-0002 | 4 | model only |
| 9 | Selection and transform | `Microtay.App` (interaction) + `SetBoundsCommand` | ADR-0007 | 3 | commands tested |
| 10 | File import/export | `Microtay.IO.*` | ADR-0003, ADR-0009 | 4–5 | .pub import (text frames) |
| 11 | PUB compatibility layer | `Microtay.IO.Pub`, `native/pubbridge` | ADR-0003, ADR-0004 | 5 | bridge + patched libmspub; report |
| 12 | Undo/redo | `Microtay.History` | ADR-0007 | 2 ✔ | implemented, 10 tests |
| 13 | Printing | `Microtay.App` (WPF print dialog, `PrintTicket`) + `Microtay.Rendering` | ADR-0006 | 6 | – |
| 14 | PDF export | `Microtay.Rendering` | ADR-0008 (open) | 4 | spike only |
| 15 | Templates | `templates/` (original Hebrew `.mtp`) + backstage gallery | ADR-0009 | 6 | – |
| 16 | Autosave/recovery | `Microtay.IO.Native` | ADR-0004, ADR-0009 | 4 | – |
| 17 | Preferences | `Microtay.App` (`%APPDATA%\Microtay\settings.json`) | – | 3 | – |

## 4. Import data flow (.pub)
```
file.pub ──bytes──► pubbridge (libmspub, native) ──JSON events──► PubImporter ──► Publication
   │                                                                   │
   └───────── stored unchanged as ForeignData("pub","original") ◄──────┘     + PubImportReport (Hebrew)
```
Phase 5 adds a second path: OpenMcdf → our structure reader of `Contents`/`Quill`/`Escher` → stories, chains, masters, guides. It is cross-checked against the libmspub path on the corpus. libmspub runs out-of-process with a timeout, so a malformed file can't crash the app.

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
| Production PDF writer (CFF embedding, PDF/X, tagged PDF) | Phase 4, ADR-0008 |
| `.mtp` schema details | Phase 4, ADR-0009 |
| EMF/WMF rendering: GDI+ to bitmap or vector conversion | Phase 4 |
| How .pub stores paragraph direction (**UNKNOWN**) | Phase 5, needs Hebrew .pub samples made in real Publisher |
| Whether a rewritten compound file opens in Microsoft Publisher | Phase 5, needs a Windows machine with Publisher |
