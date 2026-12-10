#!/bin/sh
# Give the private test app the game's global settings the game code relies on: layer and tag names, layer collisions,
# gravity, time step, voices. usage: sync-game-settings.sh <unity project> <extracted Ori project>
set -e
P="$1"; E="$2"
for f in TagManager TimeManager DynamicsManager; do cp "$E/ProjectSettings/$f.asset" "$P/ProjectSettings/$f.asset"; done
sed 's/Default Speaker Mode: .*/Default Speaker Mode: 2/' "$E/ProjectSettings/AudioManager.asset" > "$P/ProjectSettings/AudioManager.asset"   # stereo
# The physics material every collider without one uses.
guid=$(sed -n 's/.*m_DefaultMaterial:.*guid: \([0-9a-f]*\).*/\1/p' "$E/ProjectSettings/DynamicsManager.asset")
m=$(grep -l "$guid" "$E"/Assets/PhysicMaterial/*.meta || true)
if [ -n "$m" ]; then mkdir -p "$P/Assets/GameSettings"; cp "$m" "${m%.meta}" "$P/Assets/GameSettings/"; echo "default physics material: $(basename "${m%.meta}")"; fi
