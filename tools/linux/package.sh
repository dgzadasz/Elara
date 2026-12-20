#!/usr/bin/env bash
# Builds the Linux release files into dist-linux/:
#   elara-linux-x64.tar.gz   the program, install.sh, license
#   ELARA-x86_64.AppImage    one file that runs on most distributions
#   SHA256SUMS-linux.txt     checksums the updater verifies
# usage: tools/linux/package.sh [version]
set -euo pipefail
cd "$(dirname "$0")/../.."
VERSION="${1:-}"
EXTRA=()
[ -n "$VERSION" ] && EXTRA+=("-p:Version=$VERSION")
OUT=build-linux/out
DIST=dist-linux
rm -rf build-linux "$DIST"
mkdir -p "$DIST"

dotnet publish src/Elara.Linux/Elara.Linux.csproj -c Release -r linux-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true \
  -p:DebugType=none "${EXTRA[@]}" -o "$OUT"
chmod +x "$OUT/elara"
"$OUT/elara" --version

# tarball
PKG=build-linux/elara
mkdir -p "$PKG"
cp "$OUT/elara" LICENSE "$PKG/"
cat > "$PKG/install.sh" <<'SH'
#!/bin/sh
# Installs ELARA for your user (no root): opens the installer.
cd "$(dirname "$0")" && exec ./elara --setup "$@"
SH
chmod +x "$PKG/install.sh"
(cd build-linux && sha256sum elara/elara | sed 's#elara/##' > elara/SHA256SUMS-linux.txt && tar -czf "../$DIST/elara-linux-x64.tar.gz" elara)

# AppImage
APP=build-linux/AppDir
mkdir -p "$APP/usr/bin"
cp "$OUT/elara" "$APP/usr/bin/elara"
cp src/Elara/Assets/logo.png "$APP/elara.png"
cat > "$APP/elara.desktop" <<'DESK'
[Desktop Entry]
Type=Application
Name=ELARA
Comment=Personalize your desktop and see all your peripherals in one place
Exec=elara
Icon=elara
Categories=Settings;DesktopSettings;HardwareSettings;
Terminal=false
DESK
cat > "$APP/AppRun" <<'RUN'
#!/bin/sh
HERE="$(dirname "$(readlink -f "$0")")"
exec "$HERE/usr/bin/elara" "$@"
RUN
chmod +x "$APP/AppRun"
TOOL=build-linux/appimagetool
if [ ! -x "$TOOL" ]; then
  curl -fsSL -o "$TOOL" https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-x86_64.AppImage
  chmod +x "$TOOL"
fi
ARCH=x86_64 APPIMAGE_EXTRACT_AND_RUN=1 "$TOOL" --no-appstream "$APP" "$DIST/ELARA-x86_64.AppImage"

(cd "$DIST" && sha256sum elara-linux-x64.tar.gz ELARA-x86_64.AppImage > SHA256SUMS-linux.txt)
ls -la "$DIST"
