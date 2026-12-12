# Native components

## pubbridge
`pubbridge/` is a small C ABI shared library (`pubbridge.dll` / `libpubbridge.so`) over **libmspub** (MPL-2.0). It returns everything libmspub reports for a .pub file as a JSON array of librevenge drawing events. The C# importer (`Microtay.IO.Pub`) turns those events into the Microtay document model. See `pubbridge/pubbridge.h` for the API.

The bridge passes property values through in librevenge's own string form, and it returns the partial result when libmspub reports a failure (status `MTP_PUB_PARSE_FAILED`), so the importer can tell the user what was lost instead of failing outright.

## libmspub: pinned version and patches
- Upstream: https://github.com/LibreOffice/libmspub at commit `33709dc` (0.1.6 + fixes, Nov 2026).
- Patches in `patches/` (MPL-2.0, like the files they modify; to be offered upstream):
  - `libmspub-0001-metadata-errors-not-fatal.patch`: an exception while reading OLE metadata (title, author, times) aborted the whole import. With librevenge's own compound-file reader this happens for `SampleBrochure.pub` and `SampleNewsletter.pub` (stops at stream offset 152 during metadata parsing). The upstream comment already says metadata must not be fatal.

## Building on Linux (development)
```bash
sudo apt-get install libmspub-dev librevenge-dev libboost-dev   # system 0.1.4; the patched build is preferred
cmake -S native/pubbridge -B native/build/pubbridge -DCMAKE_BUILD_TYPE=Release
cmake --build native/build/pubbridge
```
To use the pinned and patched libmspub, build it from source (autotools: `./autogen.sh && ./configure --disable-tools --without-docs && make install`) with the patches applied, and point `PKG_CONFIG_PATH` at it.

## Building on Windows
Done by CI (`.github/workflows/ci.yml` (Linux and Windows jobs; not yet run: the repository has not been pushed to GitHub)). Toolchain decision in `docs/adr/0003-pub-import-via-libmspub-bridge.md`.
