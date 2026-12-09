#!/usr/bin/env bash
# Builds the Linux release artifacts for one runtime identifier:
#   RVZStudio_<version>_<rid>.deb
#   RVZStudio_<version>_<rid>.rpm
#   RVZStudio_<version>_<rid>.AppImage
#   RVZStudio_<version>_<rid>.tar.gz
#
# Usage: bash packaging/linux/build.sh <linux-x64|linux-arm64>
set -euo pipefail

RID="${1:-linux-x64}"
case "$RID" in
    linux-x64)
        DEB_ARCH=amd64
        RPM_ARCH=x86_64
        APPIMAGE_ARCH=x86_64
        ;;
    linux-arm64)
        DEB_ARCH=arm64
        RPM_ARCH=aarch64
        APPIMAGE_ARCH=aarch64
        ;;
    *)
        echo "Unsupported Linux RID: $RID" >&2
        exit 2
        ;;
esac

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$ROOT"

VERSION="$(sed -n 's:.*<FileVersion>\(.*\)</FileVersion>.*:\1:p' RVZStudio/RVZStudio.csproj | head -n1)"
if [ -z "$VERSION" ]; then
    echo "Could not read FileVersion from RVZStudio/RVZStudio.csproj" >&2
    exit 1
fi

PUBLISH_DIR="$ROOT/publish/$RID"
OUT_DIR="$ROOT/RVZStudio/bin/Release"
STAGE="$ROOT/packaging/linux/.stage/$RID"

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

# ---------------------------------------------------------------------------
# tar.gz
# ---------------------------------------------------------------------------
mkdir -p "$STAGE/tar/RVZStudio"
cp -a "$PUBLISH_DIR/." "$STAGE/tar/RVZStudio/"
tar -C "$STAGE/tar" -czf "$OUT_DIR/RVZStudio_${VERSION}_${RID}.tar.gz" RVZStudio
echo "Created RVZStudio_${VERSION}_${RID}.tar.gz"

# ---------------------------------------------------------------------------
# Shared installed layout used by the .deb and .rpm packages.
# ---------------------------------------------------------------------------
INSTALL_ROOT="$STAGE/install"
mkdir -p \
    "$INSTALL_ROOT/opt/rvzstudio" \
    "$INSTALL_ROOT/usr/bin" \
    "$INSTALL_ROOT/usr/share/applications" \
    "$INSTALL_ROOT/usr/share/icons/hicolor/1024x1024/apps" \
    "$INSTALL_ROOT/usr/share/pixmaps"

cp -a "$PUBLISH_DIR/." "$INSTALL_ROOT/opt/rvzstudio/"
ln -s /opt/rvzstudio/RVZStudio "$INSTALL_ROOT/usr/bin/rvzstudio"
cp "$ROOT/RVZStudio/icon/icon.png" "$INSTALL_ROOT/usr/share/icons/hicolor/1024x1024/apps/rvzstudio.png"
cp "$ROOT/RVZStudio/icon/icon.png" "$INSTALL_ROOT/usr/share/pixmaps/rvzstudio.png"

cat > "$INSTALL_ROOT/usr/share/applications/rvzstudio.desktop" <<'EOF'
[Desktop Entry]
Type=Application
Name=RVZStudio
Comment=Convert GameCube and Wii disc images to RVZ
Exec=rvzstudio
Icon=rvzstudio
Terminal=false
Categories=Utility;Game;
Keywords=gamecube;wii;rvz;disc;converter;
EOF

# ---------------------------------------------------------------------------
# .deb
# ---------------------------------------------------------------------------
DEB_ROOT="$STAGE/deb"
mkdir -p "$DEB_ROOT/DEBIAN"
cp -a "$INSTALL_ROOT/." "$DEB_ROOT/"

cat > "$DEB_ROOT/DEBIAN/control" <<EOF
Package: rvzstudio
Version: $VERSION
Section: utils
Priority: optional
Architecture: $DEB_ARCH
Maintainer: PureLogicCode <support@purelogiccode.com>
Homepage: https://github.com/purelogiccode/RVZStudio
Depends: libx11-6, libice6, libsm6, libfontconfig1, libfreetype6, libgl1, libegl1, libxrandr2, libxi6, libxcursor1, libxinerama1, libgbm1
Recommends: dotnet-runtime-11.0
Description: RVZStudio disc image converter
 RVZStudio converts GameCube and Wii disc images to RVZ, verifies RVZ
 integrity and extracts RVZ images back to ISO, WBFS, GCZ, WIA, CISO
 or TGC. This package requires the .NET 11 runtime.
EOF

dpkg-deb --build --root-owner-group "$DEB_ROOT" "$OUT_DIR/RVZStudio_${VERSION}_${RID}.deb"
echo "Created RVZStudio_${VERSION}_${RID}.deb"

# ---------------------------------------------------------------------------
# .rpm
# ---------------------------------------------------------------------------
RPMBUILD="$STAGE/rpmbuild"
mkdir -p "$RPMBUILD"/{BUILD,RPMS,SOURCES,SPECS,SRPMS}

cat > "$RPMBUILD/SPECS/rvzstudio.spec" <<EOF
%global debug_package %{nil}

Name:           rvzstudio
Version:        $VERSION
Release:        1
Summary:        RVZStudio disc image converter
License:        GPL-3.0-or-later
URL:            https://github.com/purelogiccode/RVZStudio
BuildArch:      $RPM_ARCH
Requires:       libX11, libICE, libSM, fontconfig, freetype, mesa-libGL, mesa-libEGL, libXrandr, libXi, libXcursor, libXinerama, mesa-libgbm
Recommends:     dotnet-runtime-11.0

%description
RVZStudio converts GameCube and Wii disc images to RVZ, verifies RVZ
integrity and extracts RVZ images back to ISO, WBFS, GCZ, WIA, CISO
or TGC. This package requires the .NET 11 runtime.

%install
rm -rf %{buildroot}
mkdir -p %{buildroot}/opt/rvzstudio
cp -a "$PUBLISH_DIR/." %{buildroot}/opt/rvzstudio/
mkdir -p %{buildroot}/usr/bin
ln -s /opt/rvzstudio/RVZStudio %{buildroot}/usr/bin/rvzstudio
mkdir -p %{buildroot}/usr/share/applications
mkdir -p %{buildroot}/usr/share/icons/hicolor/1024x1024/apps
mkdir -p %{buildroot}/usr/share/pixmaps
cp "$ROOT/RVZStudio/icon/icon.png" %{buildroot}/usr/share/icons/hicolor/1024x1024/apps/rvzstudio.png
cp "$ROOT/RVZStudio/icon/icon.png" %{buildroot}/usr/share/pixmaps/rvzstudio.png
cp "$INSTALL_ROOT/usr/share/applications/rvzstudio.desktop" %{buildroot}/usr/share/applications/rvzstudio.desktop

%files
/opt/rvzstudio
/usr/bin/rvzstudio
/usr/share/applications/rvzstudio.desktop
/usr/share/icons/hicolor/1024x1024/apps/rvzstudio.png
/usr/share/pixmaps/rvzstudio.png

%changelog
* $(date +'%a %b %d %Y') PureLogicCode <support@purelogiccode.com> - $VERSION-1
- Release $VERSION
EOF

rpmbuild --define "_topdir $RPMBUILD" --define "_build_id_links none" -bb "$RPMBUILD/SPECS/rvzstudio.spec"
cp "$RPMBUILD/RPMS/$RPM_ARCH/rvzstudio-${VERSION}-1.${RPM_ARCH}.rpm" "$OUT_DIR/RVZStudio_${VERSION}_${RID}.rpm"
echo "Created RVZStudio_${VERSION}_${RID}.rpm"

# ---------------------------------------------------------------------------
# .AppImage
# ---------------------------------------------------------------------------
APPDIR="$STAGE/AppDir"
mkdir -p \
    "$APPDIR/usr/bin" \
    "$APPDIR/usr/share/applications" \
    "$APPDIR/usr/share/icons/hicolor/1024x1024/apps"

cp -a "$PUBLISH_DIR/." "$APPDIR/usr/bin/"
cp "$ROOT/RVZStudio/icon/icon.png" "$APPDIR/rvzstudio.png"
cp "$ROOT/RVZStudio/icon/icon.png" "$APPDIR/usr/share/icons/hicolor/1024x1024/apps/rvzstudio.png"

cat > "$APPDIR/rvzstudio.desktop" <<'EOF'
[Desktop Entry]
Type=Application
Name=RVZStudio
Comment=Convert GameCube and Wii disc images to RVZ
Exec=RVZStudio
Icon=rvzstudio
Terminal=false
Categories=Utility;Game;
Keywords=gamecube;wii;rvz;disc;converter;
EOF
cp "$APPDIR/rvzstudio.desktop" "$APPDIR/usr/share/applications/rvzstudio.desktop"

cat > "$APPDIR/AppRun" <<'EOF'
#!/bin/sh
HERE="$(dirname "$(readlink -f "$0")")"
exec "$HERE/usr/bin/RVZStudio" "$@"
EOF
chmod +x "$APPDIR/AppRun"

APPIMAGETOOL="$STAGE/appimagetool-${APPIMAGE_ARCH}.AppImage"
curl -fsSL -o "$APPIMAGETOOL" \
    "https://github.com/AppImage/appimagetool/releases/download/1.9.1/appimagetool-${APPIMAGE_ARCH}.AppImage"
chmod +x "$APPIMAGETOOL"

ARCH="$APPIMAGE_ARCH" "$APPIMAGETOOL" --appimage-extract-and-run --no-appstream \
    "$APPDIR" "$OUT_DIR/RVZStudio_${VERSION}_${RID}.AppImage"
chmod +x "$OUT_DIR/RVZStudio_${VERSION}_${RID}.AppImage"
echo "Created RVZStudio_${VERSION}_${RID}.AppImage"

rm -rf "$STAGE"
echo "Linux packages for $RID are in $OUT_DIR"
