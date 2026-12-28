#!/usr/bin/env bash
set -euo pipefail

app=${1:?Pass the published Linux executable}
unset DISPLAY
export XDG_RUNTIME_DIR
XDG_RUNTIME_DIR=$(mktemp -d)
export WAYLAND_DISPLAY=wayland-vic3-tests
weston --backend=headless-backend.so --socket="$WAYLAND_DISPLAY" --idle-time=0 \
    --width=1440 --height=960 >"$XDG_RUNTIME_DIR/weston.log" 2>&1 &
compositor=$!
cleanup() {
    kill "$compositor" 2>/dev/null || true
    wait "$compositor" || true
    rm -rf -- "$XDG_RUNTIME_DIR"
}
trap cleanup EXIT
for attempt in {1..100}; do
    if [[ -S "$XDG_RUNTIME_DIR/$WAYLAND_DISPLAY" ]]; then
        timeout 180 dbus-run-session -- "$app" --smoke-test
        exit 0
    fi
    sleep 0.1
done
cat "$XDG_RUNTIME_DIR/weston.log"
exit 1
