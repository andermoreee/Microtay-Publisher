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
