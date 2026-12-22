#!/usr/bin/env bash
set -euo pipefail

if [[ $# -ne 4 ]]; then
    echo "Usage: $0 <linux-publish-dir> <appimagetool> <runtime-x86_64> <output.AppImage>" >&2
    exit 2
fi

repo_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
exec bash "$repo_dir/packaging/package-appimage.sh" "$@" WaylandProbe
