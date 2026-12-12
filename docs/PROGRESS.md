# Progress report and continuation notes

## 2026-12-12: Phase 1 research, session 1
**Done**
- Set up the research workspace `/home/user/research` (`src/` clones, `corpus/` 26 .pub files, `out/` LibreOffice conversions, `data/` CSV, `tools/`).
- Analysed libmspub source: version detection, Contents block/chunk encoding, Quill text, Escher shapes, images, tables.
- Found and read Repub's independent implementer's guide + writer; found Pubwork's libmspub patches.
- Converted 23 valid samples with LibreOffice; documented fidelity problems with screenshots.
- Built the complete UI control inventory from Microsoft's official control-ID spreadsheets (1,520 controls, 4 versions).
- Extracted the Publisher object model (enumerations, shape types) from Microsoft's VBA docs.
- Ran web searches for behaviours (overflow/linking, guides/snap, masters, rotate/resize modifiers, crop/fit/fill, print/bleed, RTL, shortcuts, retirement).
- Wrote all 8 required documents plus appendix, manifest, sources.

**Blocked**
- Full web pages and screenshots: the network policy blocks Microsoft support/learn and tutorial sites. The attempt to allow them was rejected by the environment service.
- Running Pubwork's corpus-fetch script was declined by the session's safety check. It would add more public .pub files, some with Publisher-made reference PDFs.
- No real Publisher available, so UNKNOWN behaviours and storage remain.

**Decisions so far (preliminary)**
- .PUB = import format first; native `.mtp` save; .PUB writing only as an experimental patch-in-place feature after verification in real Publisher.
- Preliminary stack: .NET + WPF shell, custom Skia/DirectWrite document renderer, libmspub through a C ABI DLL (to be confirmed in Phase 2).

## 2026-12-12: Phase 2 architecture, session 2
**Done**
- Local git repository `microtay-publisher` (branch `main`) with the Phase 1 documents, research tools and the 26-file test corpus (licences in `tests/corpus/README.md`).
- **Spike A** (`spikes/CfbRoundTrip`): OpenMcdf rewrite of every .pub container; 23/23 stream-identical, 3/3 malformed rejected; LibreOffice reads the rewritten files.
- **Spike B** (`native/pubbridge`, `spikes/PubInterop`): libmspub behind a C ABI emitting JSON. Found and patched a fatal metadata-read bug (`native/patches/libmspub-0001`); import rose from 21/23 to 23/23. `native/build-native.sh` builds the pinned, patched libmspub and the bridge.
- **Spike C** (`spikes/HebrewText`): ICU bidi + HarfBuzz + Skia render Hebrew, niqqud, numbers and mixed text correctly to PNG and PDF. Found: per-character font fallback is required; Skia embeds CFF fonts in PDF as Type 3.
- .NET 10 solution `Microtay.slnx`: `Microtay.Document` (model, EMU units, story/frame), `Microtay.History` (commands, merge, transactions, page and z-order commands), `Microtay.Text` (ICU bidi), `Microtay.IO.Pub` (bridge + importer + Hebrew import report, original bytes preserved), `Microtay.App` (minimal mirrored Hebrew WPF window; only a working Close button), `tests/Microtay.Tests`.
- **59 tests pass** (Linux, Debug and Release), including import of all 23 corpus files, page count and size checks against LibreOffice, and rejection of the 3 malformed files.
- ADRs 0001–0007 accepted; 0008 (PDF writer) and 0009 (`.mtp` format) proposed. `technical_architecture.md` rewritten as the Phase 2 design, with all 17 modules mapped to projects and phases.
- GitHub Actions workflow `.github/workflows/ci.yml` (Linux job; Windows job with MSYS2 native build, tests and an unpackaged win-x64 app artifact).

**Not done / blocked**
- **Not pushed to GitHub:** this session has no GitHub account linked, so it can't create or push to a repository. The CI workflow has therefore **never run**; the Windows job (MSYS2 libmspub build, DLL collection, WPF run) is untested.
- The WPF app has only been compiled, never run (no Windows here).
- Test-expectation correction: the 4 reference samples are **A4**, not Letter (confirmed with `pdfinfo` on the LibreOffice output).

**Next (Phase 3, after the push and a green CI)**
1. Get CI green on Windows; fix the MSYS2 build if needed.
2. Evaluate Fluent.Ribbon in RTL; build the command registry and the Home tab from `publisher_ribbon_controls_full.md`.
3. Canvas host: page view, zoom, scroll, selection and move/resize through `SetBoundsCommand`.
4. Start `Microtay.Rendering` (Phase 4 overlap): draw text frames from imported stories.

## How to resume
1. Read `README.md`, then `pub_file_format_research.md` §8–10 and `implementation_roadmap.md` (R1–R5).
2. Re-create the research workspace if the container was reset. Clone with `git clone --depth 1`:
   - github.com/LibreOffice/libmspub
   - github.com/lukem570/repub
   - github.com/Daffyllas/pubwork
   - github.com/OfficeDev/office-fluent-ui-command-identifiers
   - sparse clones of MicrosoftDocs/VBA-Docs (`api/Publisher*`), apache/poi (`test-data/publisher`), apache/tika (`*.pub`), and LibreOffice/core (`writerperfect/qa/unit/data/draw/libmspub`)
3. Next research actions:
   - Obtain paired test files from real Publisher (R1).
   - Write the block-diff tool (R2), starting from `../tools/research/quillchunks.py`.
   - Re-try the documentation sites if network access is granted (R4).
4. Phase 2 may start in parallel with the spikes listed in the roadmap, but Phase 1 stays formally open until R1 has been attempted.
5. Development setup (Linux): `sudo apt-get install librevenge-dev libboost-dev libicu-dev zlib1g-dev autoconf automake libtool cmake pkg-config` and the .NET 10 SDK, then `native/build-native.sh` and `dotnet test Microtay.slnx`.
