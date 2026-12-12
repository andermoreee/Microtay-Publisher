#!/usr/bin/env bash
# Builds the pinned libmspub (with native/patches applied) and the pubbridge library.
# Output: native/build/deps (libmspub install prefix) and native/build/pubbridge/libpubbridge.{so,dll}.
# Needs: a C++17 compiler, autotools, cmake, pkg-config, boost headers, librevenge, ICU, zlib.
# Linux: apt-get install librevenge-dev libboost-dev libicu-dev zlib1g-dev autoconf automake libtool cmake
# Windows: run from an MSYS2 MINGW64 shell with the matching mingw-w64-x86_64-* packages (see CI workflow).
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
LIBMSPUB_COMMIT=33709dc22b22f81eb6804c304fe322ca80ad43a5
BUILD="$HERE/build"; SRC="$BUILD/src/libmspub"; PREFIX="$BUILD/deps"
mkdir -p "$BUILD/src"
if [ ! -d "$SRC/.git" ]; then git clone --quiet https://github.com/LibreOffice/libmspub "$SRC"; fi
git -C "$SRC" fetch --quiet origin "$LIBMSPUB_COMMIT" 2>/dev/null || true
git -C "$SRC" checkout --quiet --force "$LIBMSPUB_COMMIT"
git -C "$SRC" clean -fdxq
for p in "$HERE"/patches/libmspub-*.patch; do git -C "$SRC" apply "$p"; echo "applied $(basename "$p")"; done
( cd "$SRC" && ./autogen.sh >/dev/null && ./configure --quiet --prefix="$PREFIX" --disable-tools --without-docs --disable-werror \
    --disable-static && make -j"$(nproc)" >/dev/null && make install >/dev/null )
export PKG_CONFIG_PATH="$PREFIX/lib/pkgconfig${PKG_CONFIG_PATH:+:$PKG_CONFIG_PATH}"
cmake -S "$HERE/pubbridge" -B "$BUILD/pubbridge" -DCMAKE_BUILD_TYPE=Release \
      -DCMAKE_BUILD_RPATH="$PREFIX/lib" -DCMAKE_INSTALL_RPATH='$ORIGIN' >/dev/null
cmake --build "$BUILD/pubbridge" --config Release >/dev/null
echo "libmspub $(pkg-config --modversion libmspub-0.1) (patched) -> $PREFIX"
ls "$BUILD/pubbridge" | grep -E 'pubbridge\.(so|dll)$'
