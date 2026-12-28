#!/usr/bin/env bash
set -euo pipefail
here=$(cd -- "$(dirname -- "$0")" && pwd)
dir=$(mktemp -d)
trap 'rm -rf -- "$dir"' EXIT
for version in 42 46; do
    bash "$here/build.sh" "$version" "$dir/gnome-$version"
    if command -v node >/dev/null; then
        node --input-type=module --check < "$dir/gnome-$version/extension.js"
    fi
done
export XDG_RUNTIME_DIR="$dir" XDG_CONFIG_HOME="$dir"
mkdir -m 700 "$dir/mochi-cursor"
cat > "$dir/renderer test" <<'EOF'
#!/usr/bin/env bash
set -euo pipefail
[[ $1 == --shell-bridge ]]
for response in 'F -1 10 1 1 1 AAAA/w==' 'P 0 20 1 1 1 AAAA/w==' 'H' 'F 1 10 1 1 0 AAAA/w==' 'F 2 10 1 1 2 AAAA/w==' 'K' 'Q'; do
    read -r message
    [[ $message == '12 34 -50 0 800 600 1 3 0 0 0 0 0' ]]
    echo "$response"
done
EOF
chmod +x "$dir/renderer test"
printf '%s\n' "$dir/renderer test" > "$dir/mochi-cursor/launcher"
touch "$dir/mochi-cursor/active"
cat "$here/bridge.js" "$here/test.js" > "$dir/test.js"
gjs "$dir/test.js"
