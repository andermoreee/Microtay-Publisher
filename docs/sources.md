# Sources (accessed 2026-12-12)

## Read in full (cloned into research/src, inspected directly)
| Source | Licence | Used for |
|---|---|---|
| github.com/OfficeDev/office-fluent-ui-command-identifiers: `publishercontrols.xlsx` (2013, 2016, 2019, 365 channels) | MIT | Complete ribbon/Backstage/context-menu inventory; version diff |
| github.com/MicrosoftDocs/VBA-Docs: `api/Publisher.*` (1,704 pages) | CC-BY-4.0 / MIT | Document model, enumerations (file formats, text direction, autofit, wrap, units, page types…) |
| github.com/LibreOffice/libmspub (HEAD Nov 2026, 0.1.6) | MPL-2.0 | .PUB format |
| github.com/LibreOffice/core: `writerperfect/qa/unit/data/draw/libmspub` | MPL-2.0 | Test files |
| github.com/apache/poi: `test-data/publisher`, HPBF source | Apache-2.0 | Test files; early format work |
| github.com/apache/tika: `testPUBLISHER.pub` | Apache-2.0 | Test file |
| github.com/lukem570/repub: `crates/repub-format-pub` (+ docs 00–04, TODO) | MIT/Apache-2.0 | Independent parser and experimental writer; format guide (⚠ partly from disassembly) |
| github.com/Daffyllas/pubwork: README, `tools/reader/libmspub.patch`, `tools/fetch-test-files.sh` | MPL-2.0 | libmspub improvements; list of further public corpora (not fetched: running their script was declined by this session's safety check) |

## Web search summaries only (page bodies could not be fetched: hosts not on this session's network allowlist; the attempt to add them was rejected by the environment service)
- Microsoft: "Microsoft Publisher will no longer be supported after October 2026" (support.microsoft.com/publisher); "Keyboard shortcuts in Publisher"; "Manage text overflow in Publisher"; "About connecting text boxes"; "Add text and link text boxes"; "Save as or convert to PDF or XPS"; "Crop a picture in Publisher"; "Rotate or flip objects"; "Understanding the Format object dialog"; "Create a bleed"; "Add and print crop marks"; "Tips for commercial printing"; Hebrew: "משימות בסיסיות ב-Publisher", "הוספת תיבות טקסט וקישור תיבות טקסט", "יצירת מיזוג דואר".
- Microsoft Publisher 2003 documentation mirror (documentation.help): default text direction (Complex Scripts), snapping, resize, rotate, master pages, connecting text boxes, keyboard shortcuts.
- Third parties: TeachUcomp (ribbon, layout guides, master pages), Simon Sez IT (2013 interface), Wiregrass LibGuides, Heights Library PDF, Augustana Publisher 2007 linking guide, universalclass, thewindowsclub, defkey/tutorialtactic (shortcuts, lower confidence), XDA/Neowin/BetaNews/TDF blog (LibreOffice Publisher support, Oct 2026), Computerworld, university IT retirement notices (WashU, W&M, UW-Madison, MUN), Wikipedia (Microsoft Publisher version history), Aspose.PUB pages.

## Not accessible
- support.microsoft.com, learn.microsoft.com (MS-CFB, MS-ODRAW, MS-OLEPS specs), and all tutorial sites: blocked by the environment's network policy.
- GitHub REST API (search): no linked GitHub account; git clone works.
- A running copy of Microsoft Publisher: none available (Linux container).
