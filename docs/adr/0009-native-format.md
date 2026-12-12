# ADR-0009: Native format `.mtp`

**Status:** Proposed. To be decided in Phase 4.

## Direction (to be confirmed)
A zip package (like OOXML): `document.json` (the model, versioned schema), `assets/` (images and fonts as stored), `foreign/` (ADR-0004: original .pub bytes and unknown data), `thumbnail.png`, and `manifest.json` (format version, app version, hashes). Readers refuse newer major versions with a clear Hebrew message and open newer minor versions in read-only mode. Autosave writes the same format to `%LOCALAPPDATA%\Microtay\Recovery`.
