# .PUB test corpus manifest

Collected 2026-12-12 from public open-source test suites. These files belong to their authors; licences shown are those of the repositories they came from. Originals are kept read-only in `research/corpus/`. **LibreOffice 24.2 (libmspub 0.1.4) → PDF** shows whether the existing open-source importer could convert the file in this environment. A page count that converts is *not* proof of fidelity (see pub_file_format_research.md §7).

| File | Bytes | SHA-256 (first 16) | Container | Contents version byte | Parser path (libmspub) | Escher | Images (DelayStm bytes) | Source | LibreOffice → PDF |
|---|---:|---|---|---|---|---|---:|---|---|
| 51318.pub | 88576 | 3ab75a6a9196e0a5 | OLE/CFB | 0x2c | MSPUBParser (2002+) | yes | 40365 | Apache POI test-data/publisher (Apache-2.0) | OK, 1 page(s) |
| 60685.pub | 119296 | 0d3cecf0ff000a20 | OLE/CFB | 0x2c | MSPUBParser (2002+) | yes | 0 | Apache POI test-data/publisher (Apache-2.0) | OK, 1 page(s) |
| EDB-22310-1.pub | 577536 | 22ed7d33eca78b7d | NOT OLE (malformed fuzz/crash file) | — | rejected | — | — | LibreOffice writerperfect/qa (MPL-2.0); exploit-db crash sample | not attempted |
| EDB-22655-1.pub | 577536 | 7a0debfe71359906 | NOT OLE (malformed fuzz/crash file) | — | rejected | — | — | LibreOffice writerperfect/qa (MPL-2.0); exploit-db crash sample | not attempted |
| EDB-29664-1.pub | 89600 | ff968a8b3492127c | NOT OLE (malformed fuzz/crash file) | — | rejected | — | — | LibreOffice writerperfect/qa (MPL-2.0); exploit-db crash sample | not attempted |
| LinkAt0And10.pub | 64512 | c59b7160c21a531e | OLE/CFB | 0x2c | MSPUBParser (2002+) | yes | 0 | Apache POI test-data/publisher (Apache-2.0) | OK, 1 page(s) |
| LinkAt10.pub | 64512 | f1b7f65cb9646fdd | OLE/CFB | 0x2c | MSPUBParser (2002+) | yes | 0 | Apache POI test-data/publisher (Apache-2.0) | OK, 1 page(s) |
| LinkAt10And20And30.pub | 64512 | 202ac6f82e2a33ef | OLE/CFB | 0x2c | MSPUBParser (2002+) | yes | 0 | Apache POI test-data/publisher (Apache-2.0) | OK, 1 page(s) |
| LinkAt10And20And30And40.pub | 64512 | b54068d4f82dd0ee | OLE/CFB | 0x2c | MSPUBParser (2002+) | yes | 0 | Apache POI test-data/publisher (Apache-2.0) | OK, 1 page(s) |
| LinkAt10Longer.pub | 64512 | a917a9e575f5cfc1 | OLE/CFB | 0x2c | MSPUBParser (2002+) | yes | 0 | Apache POI test-data/publisher (Apache-2.0) | OK, 1 page(s) |
| LinkAt20.pub | 64512 | cec79a2bd2f6bc71 | OLE/CFB | 0x2c | MSPUBParser (2002+) | yes | 0 | Apache POI test-data/publisher (Apache-2.0) | OK, 1 page(s) |
| Sample.pub | 72192 | 6fefdef46b87c767 | OLE/CFB | 0x2c | MSPUBParser (2002+) | yes | 0 | Apache POI test-data/publisher (Apache-2.0) | OK, 2 page(s) |
| Sample2.pub | 72704 | c87ea7cc5606023c | OLE/CFB | 0x2c | MSPUBParser (2002+) | yes | 0 | Apache POI test-data/publisher (Apache-2.0) | OK, 2 page(s) |
| Sample2000.pub | 61440 | 40701ca47b26d047 | OLE/CFB | 0x22 | MSPUBParser2k (2000) | no | 0 | Apache POI test-data/publisher (Apache-2.0) | OK, 3 page(s) |
| Sample2_2010.pub | 73216 | 931ff20980b8f72a | OLE/CFB | 0x2c | MSPUBParser (2002+) | yes | 0 | Apache POI test-data/publisher (Apache-2.0) | OK, 2 page(s) |
| Sample3.pub | 72192 | 424c69173ff08948 | OLE/CFB | 0x2c | MSPUBParser (2002+) | yes | 0 | Apache POI test-data/publisher (Apache-2.0) | OK, 2 page(s) |
| Sample3_2010.pub | 72704 | baa9555a72d9e426 | OLE/CFB | 0x2c | MSPUBParser (2002+) | yes | 0 | Apache POI test-data/publisher (Apache-2.0) | OK, 2 page(s) |
| Sample4.pub | 72192 | 42195f7ad23d9112 | OLE/CFB | 0x2c | MSPUBParser (2002+) | yes | 0 | Apache POI test-data/publisher (Apache-2.0) | OK, 2 page(s) |
| Sample4_2010.pub | 72704 | 544e2043f91aed66 | OLE/CFB | 0x2c | MSPUBParser (2002+) | yes | 0 | Apache POI test-data/publisher (Apache-2.0) | OK, 2 page(s) |
| Sample98.pub | 61440 | 8912f295ff0cd1f5 | OLE/CFB | 0x22 | MSPUBParser2k (2000) | no | 0 | Apache POI test-data/publisher (Apache-2.0) | OK, 3 page(s) |
| SampleBrochure.pub | 161792 | ffed034ac87e679f | OLE/CFB | 0x2c | MSPUBParser (2002+) | yes | 64586 | Apache POI test-data/publisher (Apache-2.0) | OK, 2 page(s) |
| SampleNewsletter.pub | 291840 | 6a825ba26ba35d6e | OLE/CFB | 0x2c | MSPUBParser (2002+) | yes | 127295 | Apache POI test-data/publisher (Apache-2.0) | OK, 4 page(s) |
| Sample_2010.pub | 72704 | f0a90aa566d72eb8 | OLE/CFB | 0x2c | MSPUBParser (2002+) | yes | 0 | Apache POI test-data/publisher (Apache-2.0) | OK, 2 page(s) |
| Simple.pub | 65536 | 2606f530052a818c | OLE/CFB | 0x2c | MSPUBParser (2002+) | yes | 0 | Apache POI test-data/publisher (Apache-2.0) | OK, 1 page(s) |
| fdo59355-1.pub | 10752 | 79f9a8d99ed18faa | OLE/CFB | 0x22 | MSPUBParser97 (97/98) | no | 0 | LibreOffice core writerperfect/qa (MPL-2.0) | OK, 2 page(s) |
| testPUBLISHER.pub | 65536 | 2606f530052a818c | OLE/CFB | 0x2c | MSPUBParser (2002+) | yes | 0 | Apache Tika test-documents (Apache-2.0) | OK, 1 page(s) |

Note: Sample98.pub and Sample2000.pub are stored with version byte 0x22. Sample98 has a Quill stream, so libmspub routes it through the 2000 parser; the file name alone does not tell you the parser path.

**Gap:** none of these files contains Hebrew/RTL text, and none comes with a reference rendering from real Publisher. A Hebrew corpus with Publisher-made PDFs is a hard requirement before Phase 5 (see implementation_roadmap.md).
