# Test corpus

`public/` holds Publisher files from open-source test suites; `malformed/` holds deliberately broken files used to check that the importer rejects them safely. Each file keeps its upstream licence:

- Apache POI `test-data/publisher/*` — Apache License 2.0 (https://github.com/apache/poi)
- Apache Tika `testPUBLISHER.pub` — Apache License 2.0 (https://github.com/apache/tika)
- LibreOffice `writerperfect/qa/unit/data/draw/libmspub/pass/*` (`fdo59355-1.pub`, `EDB-*.pub`) — MPL 2.0 (https://github.com/LibreOffice/core)

The test suite must never modify these files. Details: `docs/test_corpus_manifest.md`.
