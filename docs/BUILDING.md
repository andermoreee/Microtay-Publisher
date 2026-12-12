# Building Microtay's Publisher

## What you need

| | Linux (libraries, tests) | Windows (the application) |
|---|---|---|
| .NET SDK | 10.0 | 10.0 |
| Native build | g++, cmake, autoconf, automake, libtool, pkg-config, librevenge, boost, ICU, zlib | MSYS2 MINGW64 with the same packages (see `.github/workflows/ci.yml`) |
| Fonts for golden-image tests | `fonts-liberation`, `culmus` | — |
| Installer | — | Inno Setup 6.3 or later |

## 1. Native .pub reader (libmspub + pubbridge)

```bash
native/build-native.sh
```

The script:

1. Checks out libmspub at the pinned commit `33709dc`.
2. Applies `native/patches/libmspub-000*.patch` in order. The patches add object structure, crop and arrowheads to libmspub's output.
3. Builds `native/build/pubbridge/libpubbridge.so`, or `libpubbridge.dll` on Windows.

On Windows, run it in an MSYS2 MINGW64 shell. The CI job then collects `pubbridge.dll` and the MinGW DLLs it needs into `native/build/win-x64`.

## 2. Libraries and tests

```bash
dotnet build Microtay.slnx -c Release
dotnet test Microtay.slnx -c Release
```

- On Linux the WPF application compiles (`EnableWindowsTargeting`) but cannot start.
- **Long fuzz campaign:**
  ```bash
  MICROTAY_FUZZ_ITERATIONS=2000 dotnet test --filter "FullyQualifiedName~Mutated"
  ```
- **Accept a deliberate rendering change:** run the command below, then look at the new pictures in `tests/golden/<os>/` before committing.
  ```bash
  MICROTAY_UPDATE_GOLDEN=1 dotnet test --filter "FullyQualifiedName~GoldenImage"
  ```
- **After changing commands:** regenerate `docs/ui_commands.md` with
  ```bash
  MICROTAY_UPDATE_DOCS=1 dotnet test
  ```
- **Test output:** written under `artifacts/` (screenshots, PDFs, fuzz inputs, timings, golden diffs).

## 3. The Windows application

```powershell
dotnet publish src/Microtay.App -c Release -r win-x64 --self-contained -o artifacts/MicrotayPublisher
Copy-Item native/build/win-x64/* artifacts/MicrotayPublisher/
```

- **Result:** `artifacts/MicrotayPublisher/MicrotayPublisher.exe` and its files. It needs no installed .NET.
- **Without `pubbridge.dll`:** the program runs, but opening a `.pub` shows a message.
- **Smoke test:** starts the window, opens a file read-only, saves screenshots and `smoke-report.txt`, and exits with 0 on success.
  ```powershell
  artifacts/MicrotayPublisher/MicrotayPublisher.exe --smoke-test artifacts/smoke tests/corpus/public/Sample.pub
  ```

## 4. Installer and portable zip

```powershell
iscc /DAppVersion=0.6.0 /DSourceDir=..\artifacts\MicrotayPublisher installer\MicrotayPublisher.iss
```

- **Installer:** writes `artifacts/installer/MicrotayPublisher-0.6.0-setup-x64.exe`. It installs per user, needs no administrator rights, and has a Hebrew wizard. See `installer/MicrotayPublisher.iss` for its file-type rules.
- **Portable version:** the same folder, plus an empty file named `portable.txt` beside the .exe. Settings and AutoRecover copies then go to a `Data` folder beside it. CI makes both; see the `windows` job.

## 5. Continuous integration

`.github/workflows/ci.yml` runs on every push.

- **linux:** native build, all projects, all tests.
- **windows:**
  1. Native build (MSYS2), all projects and tests.
  2. Self-contained publish and the smoke test.
  3. Installer and portable zip.
  4. Uploads: the application, the installer and portable zip, smoke-test screenshots, and test results.

Code signing is not set up. It needs a certificate the project owner must buy, and until then Windows SmartScreen warns on first run.
