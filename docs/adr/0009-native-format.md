# ADR-0009: Native format `.mtp`

**Status:** Accepted for version 0.1, implemented in Phase 3 (`src/Microtay.IO.Native/MtpPackage.cs`, `MtpPackageTests`): zip with `manifest.json` (format, version, SHA-256 per entry), `document.json`, `assets/`, `foreign/`. Styles, master pages and the autosave journal are decided in Phase 4.

## Direction (to be confirmed)
A zip package (like OOXML): `document.json` (the model, versioned schema), `assets/` (images and fonts as stored), `foreign/` (ADR-0004: original .pub bytes and unknown data), `thumbnail.png`, and `manifest.json` (format version, app version, hashes). Readers refuse newer major versions with a clear Hebrew message and open newer minor versions in read-only mode. Autosave writes the same format to `%LOCALAPPDATA%\Microtay\Recovery`.
