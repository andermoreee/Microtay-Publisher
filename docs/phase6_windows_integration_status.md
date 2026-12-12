# Phase 6: Windows integration, status

Date: 2026-12-12. Everything here was written and compiled on Linux. **None of it has been run on Windows yet.**
The Windows CI job (`.github/workflows/ci.yml`) is set up to run it. Its results could not be read from this environment (no working GitHub token), so the status column says what was checked here.

| Item | Where | Status |
|---|---|---|
| Per-monitor DPI (PerMonitorV2), long paths, Windows 10/11, runs without admin rights | `src/Microtay.App/app.manifest` | compiled; unverified on Windows |
| Application icon (16–256 px, Hebrew letter Mem on a page) | `src/Microtay.App/Assets/microtay.ico`, made by `tools/icon/make_icon.py` | ✔ checked: file structure tested |
| Executable name `MicrotayPublisher.exe`, version 0.6.0 | `Microtay.App.csproj` | compiled |
| Settings folder `%APPDATA%\Microtay`; AutoRecover in `%LOCALAPPDATA%\Microtay\AutoRecover` | `Microtay.Editor/AppSettings.cs` | ✔ tested on Linux |
| Portable mode: `portable.txt` beside the .exe keeps all data in `Data\` beside it | `AppSettings.For` | ✔ tested on Linux |
| Recent files saved across restarts (damaged file → empty list, written atomically) | `AppSettings.LoadRecent/SaveRecent` | ✔ tested on Linux |
| Recent file gone → asks whether to remove it from the list | `EditorApp.OpenRecent` | ✔ tested on Linux |
| Command-line open (quoted, relative paths; missing file → message) | `EditorApp.OpenFromCommandLine` | ✔ tested on Linux |
| Taskbar jump list: "new publication" + 10 recent files | `Microtay.App/TaskbarJumpList.cs` | compiled; unverified on Windows |
| Installer: per-user, Hebrew (RTL) wizard with English, file types opt-in | `installer/MicrotayPublisher.iss` | written; **not compiled** (needs Inno Setup on Windows; CI builds it) |
| Portable zip | CI step | written; unverified |
| Printing: Windows print dialog (printer, pages, copies); pages rendered at 300 DPI, actual size or reduced to fit | `Microtay.App/Printing.cs`, `Microtay.Editor/PrintLayout.cs` | layout arithmetic ✔ tested; printing itself unverified on Windows |
| Unattended smoke test: starts the real window, opens a .pub, saves screenshots and a report | `Microtay.App/SmokeTest.cs`, CI step | compiled; unverified |

## File types

- `.mtp` (our format): the installer offers to open it with a double-click. The box is ticked by default, and the user can untick it.
- `.pub`: the installer **never** makes Microtay the default program for `.pub`, so Microsoft Publisher keeps it. The option, unticked by default, only adds Microtay to the "Open with" list.
  - On Windows 10 and 11 only the user can change a file type's default program (Settings, or "Always use this app" in "Open with"). A program cannot set it silently, and this one does not try.
- Microtay is also registered under `Applications\MicrotayPublisher.exe` with `.mtp` and `.pub` as supported types.
- Uninstalling removes only the registry values and keys the installer wrote. Publications, settings and AutoRecover copies are kept.

## One window per publication

- Each publication opens in its own window, as in Publisher. Opening a file from Explorer starts a new window.
- There is no single-instance handling. It is not needed for this model.

## Smoke test

`MicrotayPublisher.exe --smoke-test <out-dir> [file]`:

1. Shows the main window and saves `window-empty.png`.
2. Opens the file read-only and saves `window-document.png`.
3. Opens the Backstage and saves `window-backstage.png`.
4. Writes `smoke-report.txt` (window size, DPI scale, number of commands, ribbon tabs, import summary, every dialog that would have been shown) and exits.

Exit codes: 0 = fine, 1 = error, 2 = timeout after 90 s.

CI uploads the results as the `smoke-test-windows` artifact. These will be the first pictures of the real window.

## Not done in Phase 6

- **Code signing:** needs a certificate the project owner must buy. Without it, Windows SmartScreen warns on first run.
- **MSIX package:** not made. The installer is Inno Setup, chosen because it supports a per-user install without admin rights and has an official Hebrew translation.
- **Explorer thumbnails and preview for `.mtp`:** needs a COM shell extension. Not started.

## Printing (added in Phase 8)

- File → Print (Ctrl+P) opens the Windows print dialog. The paper's orientation follows the publication.
- Each page is rendered by the same renderer as the screen and PDF, at 300 DPI. It prints at actual size, or reduced and centred when larger than the printable area (the user is told).
- Pages are sent as pictures, not vector text: sharp on paper, but large print jobs.
- Not done: printer marks (crop marks, bleed), duplex booklet imposition, and colour management.
- The commands that were labelled "planned for Phase 6" (mail merge, spelling, thesaurus, field codes) are now labelled "future version". They were not done in Phase 6.
