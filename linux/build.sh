#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
out=build/linux
mkdir -p "$out"
mcs -optimize+ -define:LINUX -langversion:5 -codepage:65001 \
    -r:System.Drawing -r:System.Windows.Forms -main:KittyCursor.LinuxProgram \
    -out:"$out/MochiCursor.exe" \
    src/{Activities,CatArt,CatSound,Chase,Core,Grooming,Instincts,Motion,Overlay,PetModels,Raster,SettingsForm,SimpleKitten}.cs \
    linux/*.cs
gcc -std=c11 -fPIC -O2 -shared linux/volume.c -lpulse -o "$out/libmochi-volume.so"
gcc -std=c11 -O2 -fPIC -shared linux/tray.c $(pkg-config --cflags --libs gio-2.0 gdk-pixbuf-2.0) -o "$out/libmochi-tray.so"
gcc -std=c11 -O2 -fPIC -shared linux/label.c $(pkg-config --cflags --libs pangocairo) -lm -o "$out/libmochi-label.so"
mono "$out/MochiCursor.exe" --icon "$out/Mochi.png"
cp linux/launch.sh "$out/"
for shell in 42 46; do
    bash linux/gnome/build.sh "$shell" "$out/gnome-$shell"
done
# The numerical tests use managed code and do not require an X server.
mcs -optimize+ -define:LINUX -langversion:5 -codepage:65001 -r:System.Drawing -r:System.Windows.Forms \
    -main:KittyCursor.LinuxTests -out:build/linux-tests.exe \
    src/{Activities,CatArt,CatSound,Chase,Core,Grooming,Instincts,Motion,Overlay,PetModels,Raster,SettingsForm,SimpleKitten}.cs \
    linux/*.cs tests/{BehaviorTests,PreferenceTests,ChaseTests,InstinctTests,LinuxTests}.cs
mono build/linux-tests.exe
