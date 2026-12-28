#!/usr/bin/env bash
set -euo pipefail
here=$(cd -- "$(dirname -- "$0")" && pwd)
version=${1:?expected shell version 42 or 46}
dest=${2:?expected destination extension directory}
case "$version" in
    42|46) ;;
    *) echo "Unsupported GNOME Shell $version" >&2; exit 2 ;;
esac
mkdir -p -- "$dest"
cat "$here/imports-$version.js" "$here/bridge.js" "$here/entry-$version.js" > "$dest/extension.js"
cat > "$dest/metadata.json" <<EOF
{
  "uuid": "mochi-cursor@mochi-the-dot.github.io",
  "name": "Mochi & the Dot",
  "description": "Mochi desktop companion for GNOME Wayland. Requires the Mochi Cursor Linux application.",
  "shell-version": ["$version"],
  "url": "https://github.com/LIA0o0o0/Mochi-the-Dot",
  "version": 1
}
EOF
