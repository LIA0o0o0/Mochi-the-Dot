#!/bin/bash
set -euo pipefail
umask 077
here=$(cd -- "$(dirname -- "$0")" && pwd -P)
app=("${MOCHI_MONO:-mono}" "$here/MochiCursor.exe")
launcher=${MOCHI_LAUNCHER:-$here/launch.sh}
export LD_LIBRARY_PATH="$here${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
export LANG="${LANG:-C.UTF-8}"
case "${1:-}" in
    --version|--icon|--x11-test|--smoke) exec "${app[@]}" "$@" ;;
esac

# Use a private, per-login control directory. Never use a shared predictable
# directory under /tmp for the extension's executable path or control files.
config="${XDG_CONFIG_HOME:-$HOME/.config}/mochi-cursor"
runtime="${XDG_RUNTIME_DIR:-/run/user/$(id -u)}/mochi-cursor"
if [[ ! -d "$(dirname "$runtime")" ]]; then runtime="$config/run"; fi
mkdir -p "$config" "$runtime"
export MOCHI_RUNTIME="$runtime"
export MOCHI_SESSION="${XDG_SESSION_TYPE:-x11}"
# System desktop tools need their system libraries and fonts.
host() { env -u FONTCONFIG_FILE -u LD_LIBRARY_PATH -u MONO_PATH -u MONO_CFG_DIR "$@"; }
notice() {
    printf '%s\n' "$1" >&2
    if command -v zenity >/dev/null; then
        host zenity --info --title='Mochi & the Dot' --text="$1" --width=430 || true
    elif command -v notify-send >/dev/null; then
        host notify-send 'Mochi & the Dot' "$1" || true
    fi
}

if [[ ${1:-} == --shell-bridge ]]; then
    export MOCHI_SESSION=wayland
    exec "${app[@]}" --shell-bridge
fi

uuid=mochi-cursor@mochi-the-dot.github.io
extdir="${XDG_DATA_HOME:-$HOME/.local/share}/gnome-shell/extensions/$uuid"
case "${1:-}" in
    --remove-extension)
        if [[ -f "$extdir/metadata.json" ]] && grep -Fq "$uuid" "$extdir/metadata.json"; then
            host gnome-extensions disable "$uuid" || true
            rm -f -- "$runtime/active" "$config/launcher" "$extdir/metadata.json" "$extdir/extension.js"
            rmdir -- "$extdir" 2>/dev/null || true
        fi
        exit 0 ;;
    --quit|--toggle)
        if [[ -e "$runtime/session.lock" ]] && ! flock -n "$runtime/session.lock" true; then
            touch "$runtime/${1#--}"
        elif [[ ${1:-} == --quit ]]; then
            rm -f -- "$runtime/active"
            host gnome-extensions disable "$uuid" || true
        else
            printf '%s\n' 'On Wayland use the panel menu or Ctrl+Alt+M.' >&2
        fi
        exit 0 ;;
esac

if [[ $MOCHI_SESSION == wayland || -n ${WAYLAND_DISPLAY:-} && $MOCHI_SESSION != x11 ]]; then
    if ! command -v gnome-shell >/dev/null || ! command -v gnome-extensions >/dev/null ||
       [[ ${XDG_CURRENT_DESKTOP:-} != *GNOME* ]]; then
        notice 'Wayland 版需要 Ubuntu GNOME 42 或 46。其他桌面請登入 Xorg 工作階段。'
        exit 1
    fi
    version=$(LC_ALL=C host gnome-shell --version | grep -Eo '[0-9]+' | head -1)
    if [[ ! -f "$here/gnome-$version/extension.js" ]]; then
        notice "這個版本支援 GNOME 42 和 46。目前為 GNOME $version，請改用 Xorg。"
        exit 1
    fi
    if [[ ! -x "$launcher" || "$launcher" != /* || "$launcher" == *$'\n'* ]]; then
        notice '請從固定位置執行 AppImage 或解壓後的 AppRun。'
        exit 1
    fi
    install_ext=false
    if ! cmp -s "$here/gnome-$version/extension.js" "$extdir/extension.js" ||
       ! cmp -s "$here/gnome-$version/metadata.json" "$extdir/metadata.json"; then
        if [[ ${1:-} != --install-extension ]]; then
            prompt='Wayland 需安裝 Mochi GNOME 擴充功能，才能讀取桌面的滑鼠位置、按鈕和捲動，並顯示動物游標。僅安裝到你的帳戶。是否安裝並啟用？'
            if command -v zenity >/dev/null; then
                host zenity --question --title='Mochi & the Dot' --text="$prompt" --width=440 || exit 0
            elif [[ -t 0 ]]; then
                read -r -p "$prompt [y/N] " answer
                [[ $answer == [Yy] ]] || exit 0
            else
                notice '要在 Wayland 使用，請從終端機加上 --install-extension，或改用 Xorg。'
                exit 1
            fi
        fi
        install_ext=true
        mkdir -p "$extdir"
        install -m644 "$here/gnome-$version/"{extension.js,metadata.json} "$extdir/"
    fi
    printf '%s\n' "$launcher" > "$config/launcher.tmp"
    mv -f -- "$config/launcher.tmp" "$config/launcher"
    if "$install_ext" && host gnome-extensions info "$uuid" >/dev/null 2>&1; then
        host gnome-extensions disable "$uuid" || true
    fi
    touch "$runtime/active"
    if ! host gnome-extensions enable "$uuid" || ! host gnome-extensions list --enabled | grep -Fxq "$uuid"; then
        notice 'GNOME 尚未載入擴充功能。請登出再登入，然後重新執行 Mochi。若仍未啟動，請在「擴充功能」啟用 Mochi。'
    elif "$install_ext"; then
        notice '已安裝 Mochi 擴充功能。若角色尚未出現，請登出再登入，並重新執行 Mochi。'
    fi
    exit 0
fi

if [[ -z ${DISPLAY:-} ]]; then
    echo 'A graphical Xorg or Ubuntu GNOME Wayland session is required.' >&2
    exit 1
fi
exec 9>"$runtime/session.lock"
if ! flock -n 9; then
    touch "$runtime/settings"
    exit 0
fi
rm -f -- "$runtime/quit" "$runtime/settings" "$runtime/toggle"
exec "${app[@]}"
