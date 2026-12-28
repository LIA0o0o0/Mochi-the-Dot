#!/bin/bash
# Exercise the normal first launch on a private CI display, including the tray
# and the second-process controls. Capture the visible X11 child windows.
set -euo pipefail
app="$1"
export XDG_CONFIG_HOME
XDG_CONFIG_HOME=$(mktemp -d)
xdotool mousemove 64 80
"$app" &
pid=$!
trap 'kill "$pid" 2>/dev/null || true' EXIT
for i in {1..150}; do
    kill -0 "$pid"
    win=$(xdotool search --onlyvisible --name '糯米貓設定' | head -n 1 || true)
    if [[ -n $win ]]; then break; fi
    sleep .1
done
if [[ -z $win ]]; then
    xdotool search --onlyvisible --name '.*' getwindowname %@ || true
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
screenshot pets
xdotool mousemove "$((X + WIDTH * 413 / 674))" "$((Y + HEIGHT * 30 / 466))" click 1
sleep .4
screenshot actions
"$app" --toggle
sleep .5
xdotool getwindowname "$win" | grep -F '已暫停'
"$app" --toggle
sleep .5
"$app" --quit
wait "$pid"
trap - EXIT
echo "PASS X11 first launch, settings pages, pause, resume and exit"
