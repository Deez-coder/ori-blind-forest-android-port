#!/bin/sh
# Copy this spike's sources and OriPort's runtime/Compat code into the private Unity project, plus the converter.
# The patched game DLLs are only read by HybridCLR and the glue code. usage: KIT=<kit folder> sync-game-test.sh <unity project> <patched DLL dir>
set -e
P="$1"; D="$2"; R="$(cd "$(dirname "$0")/../.." && pwd)"
cp -r "$R/converter/HybridClrSpike/Assets/." "$P/Assets/"
# OriPort's own code as the app's assemblies, under the names the patched game DLL references.
rm -rf "$P/Assets/OriPortRuntime" "$P/Assets/OriPortCompat"; mkdir -p "$P/Assets/OriPortRuntime" "$P/Assets/OriPortCompat"
cp "$R"/unity/Assets/OriPort/Platform/*.cs "$P/Assets/OriPortRuntime/"
(cd "$R/unity/Assets/OriPort/Compat" && find . -name '*.cs' | while read f; do mkdir -p "$P/Assets/OriPortCompat/$(dirname "$f")"; cp "$f" "$P/Assets/OriPortCompat/$f"; done)
echo '{ "name": "OriPort.Runtime", "references": ["OriPort.Compat"], "autoReferenced": true }' > "$P/Assets/OriPortRuntime/OriPort.Runtime.asmdef"
echo '{ "name": "OriPort.Compat", "references": [], "autoReferenced": true }' > "$P/Assets/OriPortCompat/OriPort.Compat.asmdef"
# The launcher, the touch controls and the manifest.
mkdir -p "$P/Assets/Plugins/Android"; cp -r "$R/unity/Assets/OriPort/Android/java/com" "$P/Assets/Plugins/Android/"
cp "$R/unity/Assets/OriPort/Android/AndroidManifest.xml" "$P/Assets/Plugins/Android/"
mkdir -p "$P/Assets/AppIcon"; cp "$R"/unity/Assets/OriPort/Android/icon/*.png "$P/Assets/AppIcon/"
# The converter (converter/Phone/build.sh): a program, named like a library because an app may only run what is in its library folder.
mkdir -p "$P/Assets/Plugins/Android/libs/arm64-v8a"
cp "$R/converter/Phone/bin/Release/net8.0/linux-bionic-arm64/publish/oriport-converter" "$P/Assets/Plugins/Android/libs/arm64-v8a/liboriportconverter.so"
# What it needs: see "install" in converter/README.md.
rm -rf "$P/Assets/StreamingAssets"; mkdir -p "$P/Assets/StreamingAssets/game"
if [ -n "$KIT" ]; then cp -r "$KIT" "$P/Assets/StreamingAssets/kit"; (cd "$P/Assets/StreamingAssets/kit/compat-layouts" && for f in *.dll; do mv "$f" "$f.bytes"; done); fi
# HybridCLR's generated C# must not become an Assembly-CSharp (that name is the game's hot-update DLL).
mkdir -p "$P/Assets/HybridCLR/Generate"
echo '{ "name": "HybridCLRGenerated", "references": [], "autoReferenced": false }' > "$P/Assets/HybridCLR/Generate/HybridCLRGenerated.asmdef"
# OriPort's own glue code. The game's own DLLs stay out of the app: each player's phone patches them.
cp "$D/OriPort.Glue.dll" "$P/Assets/StreamingAssets/game/OriPort.Glue.dll.bytes"
ls "$P/Assets/StreamingAssets"
