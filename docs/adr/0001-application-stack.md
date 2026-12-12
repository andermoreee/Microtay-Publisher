# ADR-0001: Application stack

**Status:** Accepted (Phase 2, 2026-12-12)

## Context
The deliverable is a Windows .EXE (Windows 10/11). The UI must be Hebrew-first and mirrored, with a ribbon. The document surface needs precise, identical output on screen, in print and in PDF, including Hebrew with niqqud and mixed-direction text. The .pub parsing library that exists (libmspub) is C++.

## Decision
- **Language and runtime:** C# on .NET 10 (LTS, supported to Nov 2028). Published self-contained for win-x64 (and later win-arm64).
- **Application shell:** WPF (`net10.0-windows`). `FlowDirection="RightToLeft"` on the root window mirrors the whole chrome; menus, dialogs and the ribbon inherit it.
- **Ribbon:** Fluent.Ribbon (MIT), evaluated in Phase 3. It is the established WPF ribbon with backstage, galleries, contextual tabs and KeyTips. Fallback: WPF's own `System.Windows.Controls.Ribbon`.
- **Document surface:** not WPF text or shapes. A WPF host element shows bitmaps drawn by **our renderer** (SkiaSharp), the same code that prints and exports (ADR-0006, ADR-0008).
- **Native code:** only where no managed option exists: libmspub (via `pubbridge`, ADR-0003). ICU comes from the OS (`icu.dll`, Windows 10 1903+).
- **Project layout:** one assembly per concern, with no UI references below the shell:

| Project | Role | Depends on |
|---|---|---|
| `Microtay.Document` | document model | none |
| `Microtay.History` | commands, undo/redo | Document |
| `Microtay.Text` | bidi, shaping, line layout | Document (later) |
| `Microtay.IO.Pub` | .pub import (bridge + mapping) | Document, Text |
| `Microtay.Rendering` *(Phase 4)* | page renderer: screen, print, PDF | Document, Text |
| `Microtay.IO.Native` *(Phase 4)* | `.mtp` load/save, autosave | Document |
| `Microtay.App` | WPF shell, ribbon, canvas host | all |

## Alternatives considered
- **WinUI 3:** modern, but its RTL support, ribbon availability, and printing/packaging are less mature; it doesn't help the document surface, which we draw ourselves anyway.
- **Avalonia:** cross-platform and Skia-based. Attractive, but there's no mature ribbon, the product is Windows-only by brief, and WPF's Windows integration (printing dialogs, shell, accessibility via UIA) comes for free.
- **Qt/C++:** best native interop with libmspub, but the team and tooling are .NET-centred and Hebrew UI work in Qt Widgets is more manual.
- **Electron/Web:** large footprint; print fidelity and file-system integration are weaker.

## Consequences
- The app builds only for Windows; the libraries and tests run on Linux too (CI uses both). `EnableWindowsTargeting` lets Linux compile the WPF project without running it.
- Two text stacks exist: WPF's for UI chrome, ours for documents. The rule is strict: document content never uses WPF text.
