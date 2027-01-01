#!/bin/sh
# Makes a .deb from a self-contained linux-x64 publish folder.
# Usage: packaging/make-deb.sh <publish folder> <version> [output folder]
set -eu
publish=$1
version=$2
out=${3:-.}
root=$(cd "$(dirname "$0")/.." && pwd)
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

app=$work/opt/openboardview-net
mkdir -p "$app" "$work/DEBIAN" "$work/usr/bin" "$work/usr/share/applications" \
  "$work/usr/share/icons/hicolor/256x256/apps" "$work/usr/share/doc/openboardview-net"
cp -r "$publish"/. "$app"/
ln -s /opt/openboardview-net/OpenBoardView "$work/usr/bin/openboardview-net"
cp "$root/src/OpenBoardView.Desktop/Assets/icon.png" "$work/usr/share/icons/hicolor/256x256/apps/openboardview-net.png"
cat "$root/LICENSE" "$root/NOTICE.md" > "$work/usr/share/doc/openboardview-net/copyright"

cat > "$work/usr/share/applications/openboardview-net.desktop" << DESKTOP
[Desktop Entry]
Type=Application
Name=OpenBoardView.NET
Comment=Board file viewer for circuit board repair
Exec=openboardview-net %f
Icon=openboardview-net
Terminal=false
Categories=Development;Electronics;
DESKTOP

# The ICU and SSL package names differ between Debian and Ubuntu releases.
cat > "$work/DEBIAN/control" << CONTROL
Package: openboardview-net
Version: $version
Architecture: amd64
Maintainer: LokiAnomaly <LokiAnomaly@users.noreply.github.com>
Section: electronics
Priority: optional
Depends: libc6, libgcc-s1, libstdc++6, zlib1g, libfontconfig1, libx11-6, libice6, libsm6, libsqlite3-0, libssl3t64 | libssl3, libicu78 | libicu76 | libicu74 | libicu72 | libicu70
Homepage: https://github.com/LokiAnomaly/OpenBoardView.NET
Description: Board file viewer for circuit board repair
 Opens board files, follows nets and keeps notes and measurements.
CONTROL

chmod -R u=rwX,go=rX "$work"
chmod 755 "$app/OpenBoardView"
mkdir -p "$out"
dpkg-deb --root-owner-group --build "$work" "$out/openboardview-net_${version}_amd64.deb"
