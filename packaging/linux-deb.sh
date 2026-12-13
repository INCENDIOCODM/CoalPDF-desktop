#!/usr/bin/env bash
set -euo pipefail
umask 022

source_dir=$1
output=$2
version=$3
case "$4" in
  linux-x64) architecture=amd64 ;;
  linux-arm64) architecture=arm64 ;;
  *) printf 'Unsupported Linux RID: %s\n' "$4" >&2; exit 1 ;;
esac
assets_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
stage=$(mktemp -d)
trap 'rm -rf -- "$stage"' EXIT

test -x "$source_dir/CoalPDF"
mkdir -p "$stage"/{DEBIAN,opt/coalpdf,usr/bin}
chmod 755 "$stage"
cp -a "$source_dir/." "$stage/opt/coalpdf/"
chmod -R a+rX "$stage/opt/coalpdf"
ln -s /opt/coalpdf/CoalPDF "$stage/usr/bin/coalpdf"
install -Dm644 "$assets_dir/coalpdf.desktop" "$stage/usr/share/applications/coalpdf.desktop"
install -Dm644 "$assets_dir/coalpdf.png" "$stage/usr/share/icons/hicolor/64x64/apps/coalpdf.png"
cat > "$stage/DEBIAN/control" <<CONTROL
Package: coalpdf
Version: $version
Architecture: $architecture
Maintainer: CoalPDF contributors <INCENDIOCODM@users.noreply.github.com>
Section: office
Priority: optional
Homepage: https://github.com/INCENDIOCODM/CoalPDF-desktop
Depends: libc6, libgcc-s1, libstdc++6, zlib1g, libicu70 | libicu72 | libicu74 | libicu76 | libicu78, libssl3 | libssl3t64, libx11-6, libxext6, libxrandr2, libice6, libsm6, libfontconfig1, libfreetype6, libgl1
Description: PDF reader with reading themes and annotation tools
 CoalPDF is a desktop PDF reader with search, highlights, comments,
 and adjustable page color filters.
CONTROL

dpkg-deb --root-owner-group --build "$stage" "$output"
test "$(dpkg-deb --field "$output" Architecture)" = "$architecture"
dpkg-deb --contents "$output" > /dev/null
