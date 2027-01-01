#!/usr/bin/env bash
# Builds the Linux launcher: desktop/out/OpenJamboree-x86_64.AppImage
#   desktop/build_appimage.sh <OpenJamboree checkout to package> <upstream version> [launcher revision] [owner/name]
# Inside: the launcher, Python, and that checkout's own release package plus what a player's PC would otherwise have to
# build it with (the runtime, SDL2). Needs setup.py's Linux packages, git, Python 3 and the .NET 10 SDK.
set -euo pipefail
SOURCE=$(realpath "${1:?checkout}") UPSTREAM=${2:?version} REVISION=${3:-0} REPOSITORY=${4:-}
HERE="$(cd "$(dirname "$0")" && pwd)"
OUT="$HERE/out" DOWNLOADS="$HERE/out/downloads"
mkdir -p "$OUT" "$DOWNLOADS"
APP="$(mktemp -d)/AppDir"   # a new one each time, nothing left over from another build

PYTHON_URL=https://github.com/astral-sh/python-build-standalone/releases/download/20261215/cpython-3.14.11%2B20261215-x86_64-unknown-linux-gnu-install_only_stripped.tar.gz
PYTHON_SHA=af8720bd1e0d71d84f3da6cbf0d8ac93fc1bc381e868f173c880a3f134bd0b19
TOOL_URL=https://github.com/AppImage/appimagetool/releases/download/1.9.1/appimagetool-x86_64.AppImage
TOOL_SHA=ed4ce84f0d9caff66f50bcca6ff6f35aae54ce8135408b3fa33abfc3cb384eb0
RUNTIME_URL=https://github.com/AppImage/type2-runtime/releases/download/20251108/runtime-x86_64
RUNTIME_SHA=2fca8b443c92510f1483a883f60061ad09b46b978b2631c807cd873a47ec260d

fetch() {  # url sha256 name: a file gets its name only once its checksum is right
  [ -f "$DOWNLOADS/$3" ] && return
  curl -fsSL --retry 3 "$1" -o "$DOWNLOADS/$3.part"
  echo "$2  $DOWNLOADS/$3.part" | sha256sum -c --quiet || { echo "$3: wrong checksum" >&2; exit 1; }
  mv "$DOWNLOADS/$3.part" "$DOWNLOADS/$3"
}
fetch "$PYTHON_URL" $PYTHON_SHA python.tar.gz
fetch "$TOOL_URL" $TOOL_SHA appimagetool
fetch "$RUNTIME_URL" $RUNTIME_SHA runtime

# upstream's package, with the runtime it was released with already built
( cd "$SOURCE" && python3 setup.py && bash launcher/make_release.sh "$UPSTREAM" )
STAGE="$SOURCE/dist/OpenJamboree-v$UPSTREAM"   # make_release.sh starts it over each time
cp "$SOURCE/bin/runtime_linux_x11" "$STAGE/bin/"
cp -rL "$SOURCE/lib" "$STAGE/lib"
# Ubuntu 22.04 is the oldest system promised (glibc 2.35): a newer symbol would stop the game there
newest=$(objdump -T "$STAGE/bin/runtime_linux_x11" | grep -o 'GLIBC_2\.[0-9]*' | sort -uV | tail -1)
[ "$(printf '%s\nGLIBC_2.35\n' "$newest" | sort -V | tail -1)" = GLIBC_2.35 ] || { echo "the runtime needs $newest" >&2; exit 1; }
python3 "$HERE/package_payload.py" "$STAGE" "$OUT/payload.zip"

SHARE="$APP/usr/share/openjamboree"
mkdir -p "$APP/usr/bin" "$SHARE"
dotnet publish "$HERE/OpenJamboree.Desktop.csproj" -c Release -r linux-x64 --self-contained -o "$APP/usr/bin" -v q -nologo \
  "-p:Version=$UPSTREAM.$REVISION" "-p:UpstreamVersion=$UPSTREAM" "-p:UpdateRepository=$REPOSITORY"
cp "$OUT/payload.zip" "$APP/usr/bin/payload.zip"
# the setup step only needs the interpreter and its library
tar -C "$APP/usr" -xzf "$DOWNLOADS/python.tar.gz" --exclude='python/include' --exclude='python/share' --exclude='python/lib/pkgconfig' \
  --exclude='python/lib/tcl*' --exclude='python/lib/tk*' --exclude='python/lib/itcl*' --exclude='python/lib/thread*' --exclude='python/lib/libt*' \
  --exclude='python/lib/python3.14/test' --exclude='python/lib/python3.14/idlelib' --exclude='python/lib/python3.14/tkinter' \
  --exclude='python/lib/python3.14/turtledemo' --exclude='python/lib/python3.14/ensurepip' --exclude='python/lib/python3.14/site-packages/pip*'
install -m755 "$HERE/linux/prepare_appimage.py" "$SHARE/"
install -m755 "$HERE/linux/AppRun" "$APP/AppRun"
install -m644 "$HERE/linux/openjamboree.desktop" "$APP/"
install -m644 "$HERE/../docs/art/icon-256.png" "$APP/openjamboree.png"
cp "$APP/openjamboree.png" "$APP/.DirIcon"
cp "$HERE/../LICENSE.txt" "$HERE/../NOTICE.txt" "$SHARE/"

chmod +x "$DOWNLOADS/appimagetool"
ARCH=x86_64 VERSION="$UPSTREAM.$REVISION" APPIMAGE_EXTRACT_AND_RUN=1 "$DOWNLOADS/appimagetool" --no-appstream \
  --runtime-file "$DOWNLOADS/runtime" "$APP" "$OUT/OpenJamboree-x86_64.AppImage"
ls -la "$OUT/OpenJamboree-x86_64.AppImage"
