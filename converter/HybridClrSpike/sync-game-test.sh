#!/bin/sh
# Copy this spike's sources and OriPort's runtime/Compat code into the private Unity project, plus the patched game
# DLLs (private: never in the repo). usage: sync-game-test.sh <unity project> <patched DLL dir> [converted bundle]
set -e
P="$1"; D="$2"; R="$(cd "$(dirname "$0")/../.." && pwd)"
cp -r "$R/converter/HybridClrSpike/Assets/." "$P/Assets/"
# OriPort's own code as the app's assemblies, under the names the patched game DLL references.
rm -rf "$P/Assets/OriPortRuntime" "$P/Assets/OriPortCompat"; mkdir -p "$P/Assets/OriPortRuntime" "$P/Assets/OriPortCompat"
cp "$R"/unity/Assets/OriPort/Platform/*.cs "$P/Assets/OriPortRuntime/"
(cd "$R/unity/Assets/OriPort/Compat" && find . -name '*.cs' | while read f; do mkdir -p "$P/Assets/OriPortCompat/$(dirname "$f")"; cp "$f" "$P/Assets/OriPortCompat/$f"; done)
echo '{ "name": "OriPort.Runtime", "references": [], "autoReferenced": true }' > "$P/Assets/OriPortRuntime/OriPort.Runtime.asmdef"
echo '{ "name": "OriPort.Compat", "references": [], "autoReferenced": true }' > "$P/Assets/OriPortCompat/OriPort.Compat.asmdef"
# The touch controls (the manifest in Assets/Plugins/Android starts them with the game).
mkdir -p "$P/Assets/Plugins/Android"; cp -r "$R/unity/Assets/OriPort/Android/java/com" "$P/Assets/Plugins/Android/"
# HybridCLR's generated C# must not become an Assembly-CSharp (that name is the game's hot-update DLL).
mkdir -p "$P/Assets/HybridCLR/Generate"
echo '{ "name": "HybridCLRGenerated", "references": [], "autoReferenced": false }' > "$P/Assets/HybridCLR/Generate/HybridCLRGenerated.asmdef"
mkdir -p "$P/Assets/StreamingAssets/game"
for f in "$D"/*.dll; do cp "$f" "$P/Assets/StreamingAssets/game/$(basename "$f").bytes"; done
if [ -n "$3" ]; then cp "$3" "$P/Assets/StreamingAssets/game/converted.bundle"; fi
ls "$P/Assets/StreamingAssets/game"
