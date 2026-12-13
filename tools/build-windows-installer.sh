#!/usr/bin/env bash
# Builds the Windows installer on Linux: the app (dotnet publish win-x64), the .pub reader (patched libmspub and
# pubbridge, cross-compiled with MinGW against MSYS2's Windows builds of librevenge, ICU and zlib), and the NSIS installer.
# Needs: .NET 10 SDK, mingw-w64, nsis, zstd, curl, autotools, Boost headers (libboost-dev), and native/build-native.sh run once
# (for the patched libmspub source). Output: artifacts/installer/MicrotayPublisher-<version>-setup-x64.exe
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"; VERSION="${1:-0.6.0}"
W="$ROOT/artifacts/win-build"; R="$W/msys/mingw64"; MIRROR=https://repo.msys2.org/mingw/mingw64
rm -rf "$W"; mkdir -p "$W/msys" "$W/inc" "$W/native" "$ROOT/artifacts/installer"
for p in librevenge-0.0.7-1 icu-78.3-4 zlib-1.4-3 libgcc-16.2.0-7 libstdc%2B%2B-16.2.0-7 libwinpthread-14.0.0.r777.g38da246f8-2; do
  curl -fsS -o "$W/p.zst" "$MIRROR/mingw-w64-x86_64-$p-any.pkg.tar.zst" && tar --zstd -xf "$W/p.zst" -C "$W/msys"
done
ln -s /usr/include/boost "$W/inc/boost"
cp -r "$ROOT/native/build/src/libmspub" "$W/libmspub"   # patched by native/build-native.sh
( cd "$W/libmspub" && git clean -fdxq && ./autogen.sh >/dev/null 2>&1 &&
  PKG_CONFIG_LIBDIR="$R/lib/pkgconfig" PKG_CONFIG_SYSROOT_DIR="$W/msys" PKG_CONFIG_PATH= \
  ./configure --quiet --host=x86_64-w64-mingw32 CXX=x86_64-w64-mingw32-g++-posix CC=x86_64-w64-mingw32-gcc-posix \
    --prefix="$W/prefix" --disable-tools --without-docs --disable-werror --disable-static CPPFLAGS="-I$W/inc" &&
  make -j"$(nproc)" >/dev/null && make install >/dev/null )
x86_64-w64-mingw32-g++-posix -std=c++17 -O2 -shared -fvisibility=hidden -I"$W/prefix/include/libmspub-0.1" -I"$R/include/librevenge-0.0" \
  "$ROOT/native/pubbridge/pubbridge.cpp" -o "$W/native/pubbridge.dll" -L"$W/prefix/lib" -L"$R/lib" -lmspub-0.1 -lrevenge-stream-0.0 -lrevenge-0.0
cp "$W/prefix/bin/libmspub-0.1.dll" "$W/native/"
for d in librevenge-0.0 librevenge-stream-0.0 libicuuc78 libicuin78 libicudt78 libz-1 libgcc_s_seh-1 libstdc++-6 libwinpthread-1; do cp "$R/bin/$d.dll" "$W/native/"; done
dotnet publish "$ROOT/src/Microtay.App" -c Release -r win-x64 --self-contained -o "$W/stage"
cp "$W/native/"*.dll "$W/stage/"; find "$W/stage" -name '*.pdb' -delete
( cd "$ROOT/installer" && makensis -V2 -DAPPVERSION="$VERSION" -DSOURCEDIR="$W/stage" \
    -DOUTFILE="$ROOT/artifacts/installer/MicrotayPublisher-$VERSION-setup-x64.exe" MicrotayPublisher.nsi )
ls -la "$ROOT/artifacts/installer"
