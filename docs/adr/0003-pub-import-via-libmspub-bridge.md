# ADR-0003: .pub import through libmspub, behind a C ABI

**Status:** Accepted (Phase 2, 2026-12-12). Evidence: `spikes/PubInterop/RESULT.md`, `spikes/CfbRoundTrip/RESULT.md`.

## Context
Microsoft hasn't published the .pub format (`docs/pub_file_format_research.md`). The best open implementation is **libmspub** (MPL-2.0, used by LibreOffice). It reads Publisher 97 to 2019 files, but emits a *drawing* (positioned shapes and text) through librevenge, not the document structure. Repub (Rust) documents more structure, but parts of its knowledge come from disassembly of MSPUB.EXE; we use it only as a pointer to verify independently, never as a source of copied code or tables.

## Decision
1. **Bridge:** `native/pubbridge` is a small C++ library with a stable C ABI (`mtp_pub_to_json`, `mtp_pub_free`, `mtp_pub_is_supported`, `mtp_pub_bridge_version`). It implements `librevenge::RVNGDrawingInterface` and writes every callback as JSON. C# calls it via `LibraryImport` (`Microtay.IO.Pub/PubBridge.cs`).
2. **Pinned and patched upstream:** we build libmspub at commit `33709dc` (0.1.6+) with our patches in `native/patches/`, never a system or vcpkg copy. Patch 0001 stops a metadata read error aborting the whole import; it turned 21/23 into 23/23 corpus imports. Patches are offered upstream.
3. **Mapping:** `PubImporter` maps events to the model: pages, text frames → stories, paragraphs, spans and character formats. Anything not mapped is **counted in the import report** and shown to the user, not dropped silently (ADR-0004).
4. **Phase 5: structure reader.** Our own C# reader of the `Contents`, `Quill/QuillSub/CONTENTS` and `Escher` streams (container via OpenMcdf) recovers what libmspub flattens or omits: linked-frame chains, master pages, styles, guides, scheme, and RTL paragraph direction (currently **UNKNOWN** in the format). It is cross-checked against libmspub on the corpus; where they disagree, the test fails.
5. **Writing .pub** is out of scope until the structure reader exists and output is verified in real Microsoft Publisher. Any future writer is patch-in-place (rewrite only changed streams in the original container), never generate-from-scratch.

## Consequences
- The native library must be built for each platform: Linux via `native/build-native.sh`; Windows via MSYS2/MINGW64 in CI (`.github/workflows/ci.yml`). MinGW runtime DLLs ship next to `pubbridge.dll`.
- MPL-2.0 is file-level copyleft: our patches to libmspub files are published under MPL-2.0; our own code isn't affected.
- The JSON stream costs some speed (25 ms for the largest corpus file, debug build), acceptable for import. It gives a diffable intermediate format for tests.
- A malformed file can crash native code. Phase 5 runs the bridge in a separate worker process with a timeout so a crash can't take down the app or lose open work.
