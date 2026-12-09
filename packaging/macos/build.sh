#!/usr/bin/env bash
# Builds the macOS Apple Silicon release artifact:
#   RVZStudio_<version>_osx-arm64.dmg
#
# Usage: bash packaging/macos/build.sh [osx-arm64]
set -euo pipefail

RID="${1:-osx-arm64}"
if [ "$RID" != "osx-arm64" ]; then
    echo "Only osx-arm64 is released: $RID" >&2
    exit 2
fi

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$ROOT"

VERSION="$(sed -n 's:.*<FileVersion>\(.*\)</FileVersion>.*:\1:p' RVZStudio/RVZStudio.csproj | head -n1)"
if [ -z "$VERSION" ]; then
    echo "Could not read FileVersion from RVZStudio/RVZStudio.csproj" >&2
    exit 1
fi

PUBLISH_DIR="$ROOT/publish/$RID"
OUT_DIR="$ROOT/RVZStudio/bin/Release"
STAGE="$ROOT/packaging/macos/.stage"

rm -rf "$PUBLISH_DIR" "$STAGE"
mkdir -p "$PUBLISH_DIR" "$OUT_DIR" "$STAGE"

echo "Publishing RVZStudio for $RID (version $VERSION)..."
dotnet publish RVZStudio/RVZStudio.csproj \
    -c Release \
    -r "$RID" \
    -o "$PUBLISH_DIR" \
    --self-contained false \
    -p:PublishSingleFile=true \
    -p:IncludeNativeLibrariesForSelfExtract=true

for file in LICENSE.txt ReadMe.md; do
    if [ -f "$ROOT/$file" ]; then
        cp "$ROOT/$file" "$PUBLISH_DIR/"
    fi
done
cp "$ROOT/docs/WhatsNew.md" "$PUBLISH_DIR/WhatsNew.md"

APP="$STAGE/dmg-root/RVZStudio.app"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp -a "$PUBLISH_DIR/." "$APP/Contents/MacOS/"
chmod +x "$APP/Contents/MacOS/RVZStudio"

# Build the .icns from the checked-in 1024x1024 PNG.
ICONSET="$STAGE/RVZStudio.iconset"
mkdir -p "$ICONSET"
for size in 16 32 128 256 512; do
    sips -z "$size" "$size" "$ROOT/RVZStudio/icon/icon.png" \
        --out "$ICONSET/icon_${size}x${size}.png" >/dev/null
    sips -z "$((size * 2))" "$((size * 2))" "$ROOT/RVZStudio/icon/icon.png" \
        --out "$ICONSET/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns "$ICONSET" -o "$APP/Contents/Resources/icon.icns"

cat > "$APP/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleDevelopmentRegion</key>
    <string>en</string>
    <key>CFBundleDisplayName</key>
    <string>RVZStudio</string>
    <key>CFBundleExecutable</key>
    <string>RVZStudio</string>
    <key>CFBundleIconFile</key>
    <string>icon.icns</string>
    <key>CFBundleIdentifier</key>
    <string>com.purelogiccode.rvzstudio</string>
    <key>CFBundleInfoDictionaryVersion</key>
    <string>6.0</string>
    <key>CFBundleName</key>
    <string>RVZStudio</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>$VERSION</string>
    <key>CFBundleVersion</key>
    <string>$VERSION</string>
    <key>LSApplicationCategoryType</key>
    <string>public.app-category.utilities</string>
    <key>LSMinimumSystemVersion</key>
    <string>11.0</string>
    <key>NSHighResolutionCapable</key>
    <true/>
</dict>
</plist>
EOF

# Ad-hoc signing is enough for a locally built, unnotarized application. It does
# not replace Developer ID signing/notarization, but it lets macOS validate the
# bundle structure and nested helper executables.
codesign --force --deep --sign - "$APP" >/dev/null 2>&1 || true

ln -s /Applications "$STAGE/dmg-root/Applications"

hdiutil create \
    -volname "RVZStudio" \
    -srcfolder "$STAGE/dmg-root" \
    -ov \
    -format UDZO \
    "$OUT_DIR/RVZStudio_${VERSION}_${RID}.dmg"

rm -rf "$STAGE"
echo "Created RVZStudio_${VERSION}_${RID}.dmg"
