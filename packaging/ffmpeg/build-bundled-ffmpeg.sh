#!/usr/bin/env bash
set -euo pipefail

if [[ $# -lt 1 || $# -gt 2 ]]; then
    echo "Usage: $0 <output-directory> [parallel-build-jobs]" >&2
    exit 2
fi
recipe_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
output_dir=$(realpath -m "$1")
jobs=${2:-$(nproc)}
source_dir="$output_dir/ffmpeg-sources"
bundle_dir="$output_dir/ffmpeg"
mkdir -p "$source_dir" "$bundle_dir"

fetch_source() {
    local url=$1
    local filename=${url##*/}
    local expected
    expected=$(awk -v filename="$filename" '$2 == filename {print $1}' "$recipe_dir/SOURCES.sha256")
    if [[ -z "$expected" ]]; then
        echo "No pinned checksum for $filename" >&2
        exit 1
    fi
    if ! (cd "$source_dir" && printf '%s  %s\n' "$expected" "$filename" | sha256sum --check --status); then
        curl --fail --location --retry 3 --output "$source_dir/$filename.download" "$url"
        (cd "$source_dir" && printf '%s  %s\n' "$expected" "$filename.download" | sha256sum --check)
        mv "$source_dir/$filename.download" "$source_dir/$filename"
    fi
}

fetch_source https://ffmpeg.org/releases/ffmpeg-9.1.tar.xz
fetch_source https://downloads.xiph.org/releases/ogg/libogg-1.3.6.tar.xz
fetch_source https://downloads.xiph.org/releases/vorbis/libvorbis-1.3.7.tar.xz
(cd "$source_dir" && sha256sum -c "$recipe_dir/SOURCES.sha256")

image=vic3modhelper/ffmpeg-build:9.1
docker build --tag "$image" "$recipe_dir"
for rid in linux-x64 win-x64; do
    docker run --rm --network none --user "$(id -u):$(id -g)" \
        --mount "type=bind,source=$source_dir,target=/sources,readonly" \
        --mount "type=bind,source=$recipe_dir,target=/recipe,readonly" \
        --mount "type=bind,source=$bundle_dir,target=/output" \
        "$image" bash /recipe/build-in-container.sh "$rid" "$jobs"
done

bash "$recipe_dir/archive-sources.sh" "$output_dir"
