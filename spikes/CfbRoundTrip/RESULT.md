# Spike A result: compound-file (CFB) round-trip of .pub files

**Question:** can .NET read every storage and stream of a Publisher file and write an equivalent compound file without losing any bytes? This underpins ADR-0004 (preserve unknown data) and any future patch-in-place .pub writer.

**Method:** OpenMcdf 3.4.0 (MPL-2.0) on .NET 10. For each corpus file the spike enumerates all entries, copies the full tree (storages with their CLSIDs, and streams) into a new compound file, re-opens the copy, and compares every stream by size + SHA-256 and every storage CLSID.

```
dotnet run -- ../../tests/corpus/public <out-dir>
```

**Results (2026-12-12):**
- `tests/corpus/public`: **23 of 23 files identical** at stream level (16 entries each for the 2002+ files; 5 for the Publisher 97 file `fdo59355-1.pub`).
- `tests/corpus/malformed`: 3 of 3 rejected cleanly (`FileFormatException: Invalid header signature`), with no crash.
- The rewritten copies were opened by an independent reader (LibreOffice 24.2 / libmspub 0.1.4). All 23 converted. For SampleNewsletter, Sample2000 and fdo59355-1, the extracted text is identical to the conversion of the original file.

**Caveat:** the *file* bytes differ: the sector allocation is rebuilt, and the header's minor version and DIFAT layout may differ. Only stream content and the directory tree are preserved. Whether **Microsoft Publisher** opens a rewritten container is not verified (no Publisher available); this is part of roadmap item R1.

**Decision:** use OpenMcdf for container access. For a future .pub writer, prefer *in-place* stream replacement (OpenMcdf transacted mode, or rewriting only changed sectors) over rebuilding the file, to keep the original layout as far as possible.
