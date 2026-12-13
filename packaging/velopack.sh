#!/usr/bin/env bash
set -euo pipefail

output=velopack
version=$INSTALLER_VERSION
mkdir -p "$output"
tool_dir=$(mktemp -d)
trap 'rm -rf -- "$tool_dir"' EXIT
dotnet tool install vpk --version 1.2.161 --tool-path "$tool_dir"
vpk="$tool_dir/vpk"
if [[ "$RID" == win-* ]]; then vpk="$vpk.exe"; fi

# Seed the channel with the latest compatible stable full package for delta generation.
# A first release can be built independently of older, unmanaged downloads.
base=$(gh api --paginate "repos/$GH_REPO/releases" | jq -sr --arg rid "$RID" --arg version "$version" '
  def components: split(".") | map(tonumber);
  (flatten | map(select(.draft == false and .prerelease == false))) as $releases
  | [$releases[] as $release | $release.assets[]
     | select(.name | endswith("-" + $rid + "-full.nupkg"))
     | .name as $name
     | $name | capture("^CoalPDF-(?<version>[0-9]+\\.[0-9]+\\.[0-9]+)-" + $rid + "-full\\.nupkg$")
     | .version as $base | select(($base | components) < ($version | components))
     | {tag: $release.tag_name, name: $name, version: ($base | components)}]
  | sort_by(.version) | last // empty | [.tag, .name] | @tsv')
if [[ -n "$base" ]]; then
  IFS=$'\t' read -r tag asset <<< "$base"
  gh release download "$tag" --pattern "$asset" --dir "$output"
fi

options=()
case "$RID" in
  win-*)
    entry=CoalPDF.exe
    icon=src/CoalPDF.Desktop/Assets/CoalPDF.ico
    options+=(--noPortable)
    ;;
  osx-*)
    entry=CoalPDF
    icon=publish/CoalPDF.icns
    options+=(--noPortable --bundleId io.github.incendiocodm.coalpdf)
    ;;
  linux-*)
    entry=CoalPDF
    icon=src/CoalPDF.Desktop/Assets/CoalPDF.png
    if ! command -v mksquashfs >/dev/null; then
      sudo apt-get update
      sudo apt-get install -y squashfs-tools
    fi
    ;;
esac

"$vpk" --skip-updates pack --packId CoalPDF --packVersion "$version" --packDir "publish/$PACKAGE" \
  --packTitle CoalPDF --packAuthors CoalPDF --mainExe "$entry" --icon "$icon" \
  --runtime "$RID" --channel "$RID" --outputDir "$output" --delta BestSpeed "${options[@]}"

test -s "$output/CoalPDF-$version-$RID-full.nupkg"
test -s "$output/releases.$RID.json"
case "$RID" in
  win-*)
    mv "$output/CoalPDF-$RID-Setup.exe" "$output/CoalPDF-$RID-Velopack-Setup.exe"
    ;;
  osx-*) test -s "$output/CoalPDF-$RID-Setup.pkg" ;;
  linux-*) test -x "$output/CoalPDF-$RID.AppImage" ;;
esac
