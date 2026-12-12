# Technical architecture: Phase 1 feasibility assessment

This document scopes the options and records preliminary decisions. **The final technology choice is the Phase 2 deliverable**; the recommendations here are inputs to it.

## 1. Requirements that drive the choice
1. Native Windows 10/11 `.exe`, installer, file associations, high DPI, multiple monitors.
2. **Hebrew-first RTL UI** (mirrored chrome) **and** a professional RTL/bidi *document* text engine. The two are separate problems.
3. Precise, consistent rendering for screen, print and PDF from **one layout engine**, so that what you see is what prints.
4. .PUB import from C/C++ (libmspub) and/or a managed port.
5. Long-term maintainability; open-source dependencies with permissive or weak-copyleft licences.

## 2. Candidate stacks
| Stack | RTL UI | Document rendering | PDF | .PUB reader | Risks | Assessment |
|---|---|---|---|---|---|---|
| **C# / .NET 8–10 + WPF** | `FlowDirection=RightToLeft` mirrors the whole visual tree; mature [knowledge] | Custom canvas with DirectWrite (via Win2D or SharpDX/Vortice) or SkiaSharp + HarfBuzzSharp | PDFsharp (MIT), QuestPDF, or SkiaSharp PDF backend | P/Invoke to libmspub (MPL-2.0, as a separate DLL) or a C# port | WPF's own text stack is weak for print-precise layout, so the document canvas must not rely on WPF text | **Strong candidate.** The ribbon can use the built-in `System.Windows.Controls.Ribbon` or Fluent.Ribbon (MIT), which supports RTL |
| C# + **WinUI 3** (Windows App SDK) | `FlowDirection` supported; newer controls | Win2D (DirectWrite/Direct2D) is excellent for text and graphics | as above | as above | No first-party ribbon; packaging and deployment complexity; younger ecosystem | Candidate; more custom UI work |
| C# + **Avalonia** | RTL supported (`FlowDirection`) | Skia + HarfBuzz built in | Skia PDF | as above | Not "native Windows" look; RTL maturity must be tested | Good fallback; cross-platform bonus |
| C++ + **Qt 6** | Excellent RTL (`setLayoutDirection`) | QPainter/HarfBuzz; QPdfWriter | built in | libmspub links directly | LGPL/commercial licensing; C++ cost | Viable; heavier engineering |
| Rust (as Repub does) | egui/iced RTL immature | Skia/vello | — | Repub's parser | UI RTL is a blocker today | Not recommended for a Hebrew UI |
| Electron/web | CSS `dir=rtl` is excellent | Canvas/HTML; print fidelity is hard | pdf-lib | libmspub in WebAssembly (as Pubwork does) | Not native; memory use; print precision | Not recommended |

**Preliminary recommendation for Phase 2 to validate:**
- **.NET (LTS) + WPF shell** with an RTL ribbon (Fluent.Ribbon).
- A **custom document engine and canvas** on **SkiaSharp + HarfBuzzSharp + ICU bidi** (or DirectWrite through Vortice), so that screen, print and PDF use one renderer.
- **libmspub** loaded through a thin C ABI DLL for .PUB import (MPL-2.0 permits this and keeps our code under our own licence), with a managed CFB library (OpenMcdf) for byte-level preservation.
- The DirectWrite vs Skia choice gets a **Phase 2 spike**: render the same Hebrew/English test paragraph set and compare quality, speed and PDF output.

## 3. Module map (requested 17 modules)
```
Microtay.App (shell, WPF)  ──►  Microtay.UI.Rtl (mirroring, Hebrew resources, KeyTips)
        │                          Microtay.UI.Ribbon (tabs, contextual tabs, galleries, commands)
        ▼
Microtay.Commands ──► Microtay.History (undo/redo, command pattern, transactions)
        ▼
Microtay.Document (model: Publication, Page, Master, Story, Frame, Shape, Table, Styles, Schemes; EMU units)
   ├─ Microtay.Text      (story layout, bidi UAX#9, shaping, line breaking, hyphenation, chains, columns, wrap)
   ├─ Microtay.Imaging   (decode/crop/recolour; PNG/JPEG/TIFF/BMP/GIF/SVG/EMF/WMF)
   ├─ Microtay.Geometry  (presets from OOXML presetShapeDefinitions, paths, fills, effects)
   └─ Microtay.Interaction (hit-test, selection, handles, snapping, guides, transforms)
Microtay.Render (one scene → screen / print / PDF / image)
   ├─ Microtay.Print (Win32/XPS print, imposition: booklet, n-up; marks and bleed)
   └─ Microtay.Export.Pdf, Microtay.Export.Image
Microtay.IO.Native   (.mtp: zip container + JSON/XML model + assets; versioned schema)
Microtay.IO.Pub      (import: libmspub bridge + own CFB walker; compatibility report; raw-block preservation)
Microtay.IO.PubWrite (experimental patch-in-place writer; feature-flagged)
Microtay.Templates   (original Hebrew templates; building blocks)
Microtay.Recovery    (autosave journal, crash recovery)
Microtay.Settings    (preferences, recent files, MRU, file associations)
```

## 4. Key preliminary decisions (to confirm in Phase 2)
| ID | Decision | Rationale |
|---|---|---|
| D1 | Internal unit = EMU (int64) | Lossless with .PUB and OOXML |
| D2 | Story/frame separation (like Publisher and InDesign) | Required for linked boxes and overflow |
| D3 | Native format = zip package (`.mtp`), schema-versioned, **with an `original/` folder holding the source .pub byte-for-byte**, plus a sidecar of unknown blocks | Never destroy data; lets the patch-in-place writer work later |
| D4 | .PUB import shows a compatibility report listing every ✖/◐ item it met | "Never silently destroy" |
| D5 | Saving an imported .pub defaults to `.mtp`; writing `.pub` requires explicit opt-in, a new file name, and a warning | User-safety rule |
| D6 | One renderer for screen/print/PDF | WYSIWYG fidelity |
| D7 | Document coordinates stay physical (top-left origin, as in .PUB); RTL only changes *UI presentation* (ruler numbering, nav pane, default anchoring) | Keeps .PUB geometry exact |
| D8 | Spreads support right-to-left binding (Hebrew books: page 1 on the left of a spread is *wrong*) | Hebrew publishing convention |
| D9 | No Microsoft assets (icons, templates, BorderArt, clip art); original icon set | Legal |
| D10 | libmspub stays an unmodified upstream DLL plus our patches, kept as separate MPL files | MPL compliance; upstream contributions |

## 5. Build and distribution feasibility (in this cloud environment)
- This environment is Linux. .NET can be installed here (package registries are reachable) and **can compile a WPF app with `EnableWindowsTargeting=true`**, but it **cannot run or test** the WPF UI.
- Proper UI testing and installer (MSIX/WiX/Inno Setup) validation need Windows: either the user's machine attached to the session, or **GitHub Actions `windows-latest` runners**. This is recommended, and it also produces the `.exe` artifacts.
- Native libmspub for Windows: build with MSVC or MinGW (boost, librevenge, ICU, zlib) in CI; vcpkg has `libmspub`/`librevenge` ports (to verify in Phase 2).
