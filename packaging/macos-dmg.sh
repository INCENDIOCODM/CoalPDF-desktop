#!/usr/bin/env bash
set -euo pipefail
umask 022

source_dir=$1
output=$2
version=$3
assets_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
icon_source="$assets_dir/../src/CoalPDF.Desktop/Assets/CoalPDF.png"
stage=$(mktemp -d)
trap 'rm -rf -- "$stage"' EXIT

app="$stage/image/CoalPDF.app"
iconset="$stage/CoalPDF.iconset"
test -x "$source_dir/CoalPDF"
mkdir -p "$app/Contents/"{MacOS,Resources} "$iconset"
cp -a "$source_dir/." "$app/Contents/MacOS/"
ln -s /Applications "$stage/image/Applications"

for size in 16 32 128 256 512; do
  sips -z "$size" "$size" "$icon_source" --out "$iconset/icon_${size}x${size}.png" > /dev/null
  sips -z "$((size * 2))" "$((size * 2))" "$icon_source" --out "$iconset/icon_${size}x${size}@2x.png" > /dev/null
done
iconutil -c icns "$iconset" -o "$app/Contents/Resources/CoalPDF.icns"
if [[ $# -ge 4 ]]; then
  cp "$app/Contents/Resources/CoalPDF.icns" "$4"
fi

cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>CoalPDF</string>
  <key>CFBundleDisplayName</key><string>CoalPDF</string>
  <key>CFBundleIdentifier</key><string>io.github.incendiocodm.coalpdf</string>
  <key>CFBundleExecutable</key><string>CoalPDF</string>
  <key>CFBundleIconFile</key><string>CoalPDF.icns</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>$version</string>
  <key>CFBundleVersion</key><string>$version</string>
  <key>LSApplicationCategoryType</key><string>public.app-category.productivity</string>
  <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
PLIST

chmod -R a+rX "$app"
plutil -lint "$app/Contents/Info.plist"
codesign --force --deep --sign - "$app"
codesign --verify --deep --strict "$app"
hdiutil create -volname CoalPDF -srcfolder "$stage/image" -format UDZO -ov "$output"
hdiutil verify "$output"
