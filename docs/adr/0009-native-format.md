# ADR-0009: Native format `.mtp`

**Status:** Accepted for version 0.1, implemented in Phase 3 (`src/Microtay.IO.Native/MtpPackage.cs`, `MtpPackageTests`): zip with `manifest.json` (format, version, SHA-256 per entry), `document.json`, `assets/`, `foreign/`. Phase 4 added the following to `document.json`; all are additive and need no version change:
- `Styles`: named text styles, each with paragraph and character formats;
- per cell: `VerticalAlignment`;
- per shape: `Wrap` and `WrapDistance`;
- per text box: `AutoFit`, now in use;
- page-number and page-count fields, stored in the text as U+FDD0 and U+FDD1. These are Unicode noncharacters reserved for internal use. The .pub importer turns any it meets into U+FFFD, so imported text never turns into fields.

AutoRecover writes ordinary `.mtp` copies (no journal) to `%LOCALAPPDATA%\Microtay\AutoRecover`, see `AutoRecovery.cs`. Master pages are still open.

## Direction (to be confirmed)
A zip package (like OOXML): `document.json` (the model, versioned schema), `assets/` (images and fonts as stored), `foreign/` (ADR-0004: original .pub bytes and unknown data), `thumbnail.png`, and `manifest.json` (format version, app version, hashes). Readers refuse newer major versions with a clear Hebrew message and open newer minor versions in read-only mode. Autosave writes the same format to `%LOCALAPPDATA%\Microtay\AutoRecover` (decided in Phase 4).
