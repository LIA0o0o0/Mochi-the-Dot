#!/usr/bin/env bash
# Run under an isolated Xvfb server, never against an interactive desktop.
# xvfb-run -a bash linux/x11-smoke.sh /path/to/AppRun
set -euo pipefail
if [[ $# == 0 || -z "${DISPLAY:-}" ]]; then
  echo 'usage: xvfb-run -a bash linux/x11-smoke.sh /path/to/AppRun' >&2
  exit 2
fi
log=$(mktemp)
pid=
cleanup() {
  if [[ -n "$pid" ]]; then
    kill "$pid" 2>/dev/null || true
    wait "$pid" 2>/dev/null || true
  fi
  cat "$log"
  rm -f -- "$log"
}
trap cleanup EXIT
"$@" --x11-test >"$log" 2>&1 &
pid=$!
for _ in {1..250}; do
  if grep -q 'READY' "$log"; then break; fi
  kill -0 "$pid" 2>/dev/null || exit 1
  sleep 0.1
done
grep -q 'READY' "$log"
xdotool mousemove 120 96 sleep 0.15 mousemove 320 220 sleep 0.12
xdotool mousedown 1 sleep 0.12 mousemove 340 240 sleep 0.15 mouseup 1
xdotool click 3 sleep 0.12 click 4 sleep 0.12 click 7 sleep 0.12
xdotool key --delay 80 ctrl+alt+m
wait "$pid"
pid=
for message in MOVED LEFT RIGHT WHEEL HORIZONTAL TOGGLED DONE; do
  grep -q "$message" "$log" || { echo "Missing X11 event $message" >&2; exit 1; }
done
