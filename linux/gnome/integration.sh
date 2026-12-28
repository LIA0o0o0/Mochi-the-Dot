#!/usr/bin/env bash
# Launch the packaged extension and real AppRun in a private, nested GNOME
# session. Only the throwaway copy of extension.js has test instrumentation.
set -euo pipefail
stage=$(mktemp -d)
trap 'rm -rf -- "$stage"' EXIT
uuid=mochi-cursor@mochi-the-dot.github.io
version=$(gnome-shell --version | sed -nE 's/.* ([0-9]+)\..*/\1/p')
case "$version" in 42|46) ;; *) echo "Unsupported shell $version" >&2; exit 1 ;; esac
cp -a -- "${1:-build/MochiCursor-Linux}" "$stage/app"
ext="$stage/data/gnome-shell/extensions/$uuid"
mkdir -p "$ext" "$stage/config/mochi-cursor" "$stage/run/mochi-cursor" "$stage/cache"
chmod 700 "$stage/run"
cp "$stage/app/usr/lib/mochi/gnome-$version/"{extension.js,metadata.json} "$ext/"
printf '%s\n' "$stage/app/AppRun" > "$stage/config/mochi-cursor/launcher"
printf 'Pointer=1\nPet=2\nSize=48\nSounds=False\nHideFromCapture=False\n' > "$stage/config/mochi-cursor/preferences.ini"
touch "$stage/run/mochi-cursor/active"
python3 - "$ext/extension.js" <<'PY'
import sys
from pathlib import Path
p = Path(sys.argv[1])
s = p.read_text()
def after(anchor, statements):
    global s
    assert s.count(anchor) == 1, anchor
    s = s.replace(anchor, anchor + '\n' + statements)
after('this._actor.show();', """
        if (!this._testFrames) this._testFrames = 0;
        this._testFrames++;
        if (this._testFrames === 3 && this._actor.visible && !this._actor.reactive &&
            w > 10 && h > 10 && pointer === 1 && pixels.some(x => x !== 0))
            GLib.file_set_contents(GLib.get_user_runtime_dir() + '/frames', 'ok');
""")
after('this._hidden = true;\n            this._tracker.set_pointer_visible(false);', """
            if (!this._tracker.get_pointer_visible())
                GLib.file_set_contents(GLib.get_user_runtime_dir() + '/hidden', 'ok');
""")
after('this._stop(false);', """
        if (this._tracker.get_pointer_visible() && !this._actor.visible && !this._child)
            GLib.file_set_contents(GLib.get_user_runtime_dir() + '/restored', 'ok');
""")
p.write_text(s)
PY
cat >"$stage/run.sh" <<'EOS'
set -euo pipefail
cd "$HOME"
uuid=mochi-cursor@mochi-the-dot.github.io
# Containers usually have no system bus. Use a second isolated bus and never
# let the nested compositor bind to the host's system or user services.
mapfile -t bus < <(dbus-daemon --session --fork --print-address=1 --print-pid=1)
export DBUS_SYSTEM_BUS_ADDRESS=${bus[0]}
pid=
cleanup() {
    status=$?
    if [[ $status != 0 ]]; then
        timeout 4 gnome-extensions info "$uuid" || true
        tail -n 125 "$HOME/gnome.log" || true
        ls -la "$XDG_RUNTIME_DIR" || true
    fi
    if [[ -n $pid ]]; then kill "$pid" 2>/dev/null || true; fi
    kill "${bus[1]}" 2>/dev/null || true
}
trap cleanup EXIT
gsettings set org.gnome.shell disable-user-extensions false
gsettings set org.gnome.shell enabled-extensions "['$uuid']"
gnome-shell --nested --wayland --mode=user > "$HOME/gnome.log" 2>&1 &
pid=$!
for ((i=0;i<120;i++)); do
    if [[ -f run/frames && -f run/hidden ]]; then break; fi
    if ! kill -0 "$pid" 2>/dev/null; then echo "Nested Shell exited"; exit 1; fi
    if (( i == 20 )); then timeout 5 gnome-extensions enable "$uuid" || true; fi
    xdotool mousemove "$((310+i))" 300 || true
    sleep .25
done
[[ -f run/frames && -f run/hidden ]] || { echo "Missing native hide or renderer frames"; exit 1; }
timeout 10 gnome-extensions disable "$uuid"
for ((i=0;i<40;i++)); do
    if [[ -f run/restored ]]; then break; fi
    sleep .2
done
[[ -f run/restored ]] || { echo "Pointer did not recover after disable"; exit 1; }
echo "PASS $(gnome-shell --version) nested Wayland, real Mochi frames, cursor hidden and restored"
EOS
user=$(id -un)
runas=()
if (( EUID == 0 )); then
    user=nobody
    chown -R "$user" "$stage"
    runas=(runuser -u "$user" --)
fi
cd "$stage"
"${runas[@]}" env -i PATH=/usr/local/bin:/usr/bin:/bin USER="$user" LOGNAME="$user" HOME="$stage" \
    LANG=C.UTF-8 XDG_CURRENT_DESKTOP=GNOME XDG_SESSION_TYPE=wayland XDG_RUNTIME_DIR="$stage/run" \
    XDG_CONFIG_HOME="$stage/config" XDG_DATA_HOME="$stage/data" XDG_CACHE_HOME="$stage/cache" \
    LIBGL_ALWAYS_SOFTWARE=1 NO_AT_BRIDGE=1 GIO_USE_VFS=local \
    xvfb-run -a -s '-screen 0 1280x800x24 +extension GLX -nolisten tcp' \
    dbus-run-session -- bash "$stage/run.sh"
