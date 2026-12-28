#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
. /etc/os-release
echo "Testing packaged binaries on $PRETTY_NAME"
if command -v mono; then echo "Expected clean desktop without Mono"; exit 1; fi
bash linux/gnome/test.sh
chmod +x build/MochiCursor-Linux.AppImage
export APPIMAGE_EXTRACT_AND_RUN=1
export XDG_RUNTIME_DIR=$(mktemp -d)
export XDG_CONFIG_HOME="$XDG_RUNTIME_DIR/config"
export XDG_SESSION_TYPE=x11
tar -xzf build/MochiCursor-Linux.tar.gz -C build
for path in build/MochiCursor-Linux.AppImage build/MochiCursor-Linux/AppRun; do
    "$path" --version
    timeout 45 xvfb-run -a "$path" --smoke
    timeout 45 xvfb-run -a bash linux/x11-smoke.sh "$path"
    timeout 45 xvfb-run -a python3 linux/bridge-test.py "$path"
    timeout 60 xvfb-run -a dbus-run-session -- bash linux/desktop-test.sh "$path"
done
