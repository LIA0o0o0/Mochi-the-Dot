#!/bin/bash
# Build on Ubuntu 22.04 amd64 to keep the glibc requirement compatible with 24.04.
set -Eeuo pipefail
trap 'echo "Packaging failure on line $LINENO: $BASH_COMMAND" >&2' ERR
cd "$(dirname "$0")/.."
test "$(uname -m)" = x86_64
for input in MochiCursor.exe launch.sh Mochi.png; do
    test -s "build/linux/$input" || { echo "Missing build/linux/$input" >&2; exit 1; }
done
work=$(mktemp -d "$PWD/build/package.XXXXXXXX")
trap 'rm -rf -- "$work"' EXIT
app="$work/MochiCursor-Linux"
lib="$app/usr/lib"
runtime="$lib/mono/4.5"
docs="$app/usr/share/doc/mochi"
mkdir -p "$app/usr/bin" "$lib/mochi" "$runtime" "$app/etc/mono/4.5" \
         "$docs" "$app/usr/share/mochi/fonts" "$app/usr/share/applications"

# Download the tagged binaries only, validating each file before it can run.
fetch() {
    curl --proto '=https' --proto-redir '=https' -fsSL --retry 3 --connect-timeout 20 \
        --max-time 180 "$1" -o "$work/$2"
    printf '%s  %s\n' "$3" "$work/$2" | sha256sum -c -
}
fetch https://github.com/AppImage/appimagetool/releases/download/1.9.1/appimagetool-x86_64.AppImage \
    appimagetool ed4ce84f0d9caff66f50bcca6ff6f35aae54ce8135408b3fa33abfc3cb384eb0
fetch https://github.com/AppImage/type2-runtime/releases/download/20251108/runtime-x86_64 \
    runtime 2fca8b443c92510f1483a883f60061ad09b46b978b2631c807cd873a47ec260d
fetch https://raw.githubusercontent.com/AppImage/type2-runtime/20251108/LICENSE \
    runtime-license aa154fc9070614bbe7921f89db11efd1dba7a1f3a41685958110e2230f9c0ca1
cp "$work/runtime-license" "$docs/AppImage-runtime-LICENSE"
chmod 755 "$work/appimagetool" "$work/runtime"

cp -a build/linux/. "$lib/mochi/"
install -m644 linux/README.md "$app/README.md"
install -m755 linux/AppRun "$app/AppRun"
ln -s ../../AppRun "$app/usr/bin/MochiCursor"
install -m644 linux/packaging/Mochi.desktop "$app/Mochi.desktop"
ln -s ../../../Mochi.desktop "$app/usr/share/applications/Mochi.desktop"
install -m644 build/linux/Mochi.png "$app/Mochi.png"
ln -s Mochi.png "$app/.DirIcon"
desktop-file-validate "$app/Mochi.desktop"

# Include Mono's managed and native components. Resolve system GAC symlinks and
# copy the assemblies themselves; a fresh Ubuntu desktop has no Mono installation.
install -m755 /usr/bin/mono-sgen "$app/usr/bin/mono-sgen"
cp /etc/mono/config "$app/etc/mono/"
cp /etc/mono/4.5/machine.config "$app/etc/mono/4.5/"
for name in mscorlib System System.Core System.Drawing System.Windows.Forms \
        System.Xml System.Xml.Linq System.Configuration System.Data System.Security \
        System.Numerics System.Transactions System.EnterpriseServices \
        System.Runtime.Serialization System.Runtime.Serialization.Formatters.Soap \
        System.Drawing.Design Accessibility I18N I18N.West I18N.CJK Mono.Security \
        Mono.Posix Mono.Data.Tds Mono.WebBrowser Microsoft.CSharp; do
    src="/usr/lib/mono/4.5/$name.dll"
    if [[ -f "$src" ]]; then
        cp -L "$src" "$runtime/"
        config="$(readlink -f "$src").config"
        if [[ -f "$config" ]]; then cp -L "$config" "$runtime/"; fi
    fi
done
for name in mscorlib System System.Core System.Drawing System.Windows.Forms I18N I18N.CJK Mono.Posix; do
    test -f "$runtime/$name.dll" || { echo "Missing $name.dll in Mono 4.5" >&2; exit 1; }
done
for name in libMonoPosixHelper.so libMonoSupportW.so libmono-btls-shared.so libmono-native.so; do
    cp -L "/usr/lib/$name" "$lib/"
done
ln -s libmono-native.so "$lib/libmono-native.so.0"

# Keep desktop integration (X11, Pango, Cairo, fontconfig, glibc) on the host.
# Jammy's libgdiplus uses libtiff.so.5, which Noble replaced with libtiff.so.6.
gdiplus=$(ldconfig -p | awk '$1 == "libgdiplus.so.0" && /x86-64/ && !seen++ {print $NF}')
test -s "$gdiplus" || { echo 'Missing libgdiplus.so.0' >&2; exit 1; }
cp -L "$gdiplus" "$lib/libgdiplus.so.0"
ln -s libgdiplus.so.0 "$lib/libgdiplus.so"
ldd "$gdiplus" > "$work/gdiplus.ldd"
while read -r soname arrow path _; do
    case "$soname" in
        libgif.so.*|libexif.so.*|libtiff.so.*|libjpeg.so.*|libwebp.so.*|libjbig.so.*|libdeflate.so.*|libLerc.so.*)
            cp -L "$path" "$lib/$soname"
            ;;
    esac
done < "$work/gdiplus.ldd"
LD_LIBRARY_PATH="$lib" ldd "$lib/libgdiplus.so.0" > "$work/bundled.ldd"
if grep -q 'not found' "$work/bundled.ldd"; then cat "$work/bundled.ldd" >&2; exit 1; fi

# Register only for this application. Host fonts remain available for fallback.
/usr/bin/python3 linux/packaging/ui-font.py "$app/usr/share/mochi/fonts"
cp linux/packaging/fonts.conf "$app/usr/share/mochi/"
fc-scan --format='%{family} %{style}\n' "$app/usr/share/mochi/fonts/MochiUI-Regular.otf"
FONTCONFIG_FILE="$app/usr/share/mochi/fonts.conf" fc-match 'Mochi UI'

# The managed assemblies and native Mono helpers share the Mono source license.
# Record package versions and include the distribution's third-party notices.
for pkg in mono-runtime-common mono-runtime-sgen libgdiplus fonts-noto-cjk \
        libjpeg-turbo8 libgif7 libexif12 libtiff5 libtiff6 libwebp7 libjbig0 \
        libdeflate0 liblerc3 liblerc4; do
    notice="/usr/share/doc/$pkg/copyright"
    if [[ -f "$notice" ]]; then
        cp -L "$notice" "$docs/$pkg-copyright"
        dpkg-query -W -f='${Package} ${Version}\n' "$pkg" >> "$docs/versions.txt"
    fi
done
cp /usr/share/common-licenses/{GPL-2,GPL-3,LGPL-2,LGPL-2.1,LGPL-3} "$docs/"

# Avoid a FUSE dependency in CI. A tagged, hash-checked type-2 runtime is passed
# explicitly so that appimagetool never substitutes its floating default.
ARCH=x86_64 APPIMAGE_EXTRACT_AND_RUN=1 "$work/appimagetool" \
    --runtime-file "$work/runtime" "$app" "$work/MochiCursor-Linux.AppImage"
install -m755 "$work/MochiCursor-Linux.AppImage" build/MochiCursor-Linux.AppImage
tar -C "$work" --owner=0 --group=0 -czf build/MochiCursor-Linux.tar.gz MochiCursor-Linux
sha256sum build/MochiCursor-Linux.{AppImage,tar.gz}
