#!/bin/bash
# Exercise the normal first launch on a private CI display, including the tray
# and the second-process controls. Capture the visible X11 child windows.
set -euo pipefail
app="$1"
export MOCHI_TEST_FONTS=1
export XDG_CONFIG_HOME
XDG_CONFIG_HOME=$(mktemp -d)
xdotool mousemove 64 80
"$app" &
pid=$!
trap 'kill "$pid" 2>/dev/null || true' EXIT
# Mono's WM_NAME property may use a legacy encoding. This private
# display contains just our first-launch window and the small overlay.
win=
for i in {1..120}; do
    kill -0 "$pid"
    for candidate in $(xdotool search --onlyvisible --maxdepth 1 --name '.*' || true); do
        eval "$(xdotool getwindowgeometry --shell "$candidate")"
        if (( WIDTH >= 550 && HEIGHT >= 390 && WIDTH < 1100 )); then
            win=$candidate
            break 2
        fi
    done
    sleep .1
done
if [[ -z $win ]]; then
    for candidate in $(xdotool search --onlyvisible --name '.*' || true); do
        xdotool getwindowgeometry "$candidate" || true
    done
    echo "Missing settings window" >&2; exit 1
fi
test -s "$XDG_CONFIG_HOME/mochi-cursor/preferences.ini"
sleep 0.7
eval "$(xdotool getwindowgeometry --shell "$win")"
screenshot() {
    python3 - "build/settings-$(basename "$app")-$1.png" "$X" "$Y" "$WIDTH" "$HEIGHT" <<'PY'
from PIL import ImageGrab
import sys
x, y, w, h = map(int, sys.argv[2:])
screen = ImageGrab.grab(xdisplay=None)
frame = screen.crop((x, y, x+w, y+h)).convert("RGB")
frame.save(sys.argv[1])
assert w >= 550 and h >= 390, (x,y,w,h)
assert len(frame.getcolors(1 << 24)) > 100, "The settings window is blank"
PY
}
xdotool mousemove 85 110
sleep .45
screenshot pets
for page in appearance:335 actions:413 idle:509 other:604; do
    tab=${page#*:}
    xdotool mousemove "$((X + WIDTH * tab / 674))" "$((Y + HEIGHT * 30 / 466))" click 1
    sleep .12
    xdotool mousemove 85 110
    sleep .45
    screenshot "${page%:*}"
done
for state in paused running; do
    "$app" --toggle
    sleep .6
    test ! -e "$XDG_RUNTIME_DIR/mochi-cursor/toggle"
    kill -0 "$pid"
    echo "Processed $state"
done
# Leave the renderer on a stationary pointer long enough to catch a
# libgdiplus state-stack leak when only one bitmap allocation is needed.
sleep 9
kill -0 "$pid"
"$app" --quit
wait "$pid"
trap - EXIT
echo "PASS X11 first launch, settings pages, pause, resume and exit"
