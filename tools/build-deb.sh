#!/usr/bin/env bash
# Buduje pakiet .deb z wyniku `dotnet publish -r linux-x64 --self-contained`.
#
# Użycie: tools/build-deb.sh <katalog_publish> <wersja> <katalog_wyjściowy>
# Przykład:
#   dotnet publish src/KoradPanel.App -c Release -r linux-x64 --self-contained \
#     -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/linux-x64
#   tools/build-deb.sh publish/linux-x64 0.1.0.1 dist
set -euo pipefail

PUBLISH_DIR=${1:?katalog publish}
VERSION=${2:?wersja}
OUT_DIR=${3:?katalog wyjściowy}

PKG=korad-panel
ARCH=amd64
INSTALL_DIR=/opt/$PKG

STAGE=$(mktemp -d)
trap 'rm -rf "$STAGE"' EXIT

# Pliki aplikacji -> /opt/korad-panel
mkdir -p "$STAGE$INSTALL_DIR" "$STAGE/usr/bin" "$STAGE/usr/share/applications" "$STAGE/DEBIAN"
cp -a "$PUBLISH_DIR"/. "$STAGE$INSTALL_DIR"/
rm -f "$STAGE$INSTALL_DIR"/*.pdb
chmod 755 "$STAGE$INSTALL_DIR/KoradPanel"

# Polecenie w PATH
ln -s "$INSTALL_DIR/KoradPanel" "$STAGE/usr/bin/$PKG"

# Wpis w menu aplikacji
cat > "$STAGE/usr/share/applications/$PKG.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=KORAD Panel
Comment=Control KORAD KA/KD laboratory power supplies
Exec=$INSTALL_DIR/KoradPanel
Icon=utilities-terminal
Terminal=false
Categories=Utility;Electronics;
EOF

# Standardowe uprawnienia (mktemp daje 700, umask może dać 775/664)
chmod 755 "$STAGE"
find "$STAGE" -type d -exec chmod 755 {} +
find "$STAGE" -type f -exec chmod 644 {} +
chmod 755 "$STAGE$INSTALL_DIR/KoradPanel"

INSTALLED_SIZE=$(du -sk "$STAGE" | cut -f1)

cat > "$STAGE/DEBIAN/control" <<EOF
Package: $PKG
Version: $VERSION
Section: electronics
Priority: optional
Architecture: $ARCH
Maintainer: Rafał Kucharski
Installed-Size: $INSTALLED_SIZE
Depends: libc6, libgcc-s1, libstdc++6, zlib1g, libicu76 | libicu74 | libicu72 | libicu70, libfontconfig1, libx11-6, libice6, libsm6
Description: KORAD power supply control panel
 Cross-platform application for controlling KORAD KA/KD series
 laboratory power supplies (KA3005P, KD3005P and rebrands).
 .
 Serial port access requires the user to be in the 'dialout' group.
EOF

mkdir -p "$OUT_DIR"
OUT_FILE="$OUT_DIR/${PKG}_${VERSION}_${ARCH}.deb"
dpkg-deb --root-owner-group --build "$STAGE" "$OUT_FILE"
echo "Utworzono: $OUT_FILE"
