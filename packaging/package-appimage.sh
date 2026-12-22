#!/usr/bin/env bash
set -euo pipefail

if [[ $# -lt 4 || $# -gt 5 ]]; then
    echo "Usage: $0 <linux-publish-dir> <appimagetool> <runtime-x86_64> <output.AppImage> [apphost]" >&2
    exit 2
fi

publish_dir=$(realpath "$1")
appimage_tool=$(realpath "$2")
runtime_file=$(realpath "$3")
output_file=$(realpath -m "$4")
apphost=${5:-Vic3ModManager}
repo_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)

if [[ ! "$apphost" =~ ^[a-zA-Z0-9._-]+$ || ! -x "$publish_dir/$apphost" ]]; then
    echo "A self-contained Linux x64 publish directory containing the apphost is required." >&2
    exit 1
fi

stage_dir=$(mktemp -d)
trap 'rm -rf -- "$stage_dir"' EXIT
appdir="$stage_dir/Vic3ModHelper.AppDir"
mkdir -p "$appdir/usr/bin" "$(dirname "$output_file")"

cp -a "$publish_dir/." "$appdir/usr/bin/"
cp "$repo_dir/Vic3ModManager/Icons/Vic3ModManagerIcon.png" "$appdir/vic3modhelper.png"
cp "$repo_dir/LICENSE" "$appdir/usr/bin/LICENSE"
cp "$repo_dir/Vic3ModManager/icon_authors.txt" "$appdir/usr/bin/icon_authors.txt"

cat > "$appdir/AppRun" <<LAUNCHER
#!/bin/sh
appdir=\$(CDPATH= cd -- "\$(dirname -- "\$0")" && pwd)
exec "\$appdir/usr/bin/$apphost" "\$@"
LAUNCHER
chmod +x "$appdir/AppRun"

name=Vic3ModHelper
if [[ "$apphost" == "WaylandProbe" ]]; then name="Vic3ModHelper Platform Prototype"; fi
cat > "$appdir/vic3modhelper.desktop" <<DESKTOP
[Desktop Entry]
Name=$name
Exec=$apphost
Icon=vic3modhelper
Type=Application
Categories=Utility;
Terminal=false
DESKTOP

chmod -R a+rX "$appdir"
ARCH=x86_64 "$appimage_tool" --appimage-extract-and-run --no-appstream \
    --runtime-file "$runtime_file" "$appdir" "$output_file"
