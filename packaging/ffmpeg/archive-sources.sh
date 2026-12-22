#!/usr/bin/env bash
set -euo pipefail

output_dir=$(realpath "${1:?Specify the FFmpeg build output directory}")
recipe_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
staging_dir=$(mktemp -d)
trap 'rm -rf -- "$staging_dir"' EXIT
source_package="$staging_dir/Vic3ModHelper-FFmpeg-9.1-source"
mkdir -p "$source_package/sources" "$source_package/build"
(cd "$output_dir/ffmpeg-sources" && sha256sum -c "$recipe_dir/SOURCES.sha256")
while read -r checksum archive; do
    cp "$output_dir/ffmpeg-sources/$archive" "$source_package/sources/"
done < "$recipe_dir/SOURCES.sha256"
for file in ffmpeg-9.1.tar.xz.asc ffmpeg-devel.asc; do
    if [[ -f "$output_dir/ffmpeg-sources/$file" ]]; then
        cp "$output_dir/ffmpeg-sources/$file" "$source_package/sources/"
    fi
done
cp "$recipe_dir/"{Dockerfile,SOURCES.sha256,NOTICE.txt,*.sh,README.md} "$source_package/build/"
cp "$output_dir/ffmpeg/linux-x64/BUILD-INFO.txt" "$source_package/build/linux-x64-BUILD-INFO.txt"
cp "$output_dir/ffmpeg/win-x64/BUILD-INFO.txt" "$source_package/build/win-x64-BUILD-INFO.txt"
tar -C "$staging_dir" -czf "$output_dir/Vic3ModHelper-FFmpeg-9.1-source.tar.gz" "$(basename "$source_package")"
