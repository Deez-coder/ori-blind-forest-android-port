#!/bin/sh
# Builds the next numbered version. usage: release/release.sh <version>, e.g. 0.1.1 (after adding it to CHANGES.md)
# Every APK that is given out gets a new number, even for a small fix. VERSION: "<version> <Android version code>".
set -e
cd "$(dirname "$0")"
V="$1"; read -r OLD CODE < VERSION
case "$V" in [0-9]*.[0-9]*.[0-9]*) ;; *) echo "usage: release.sh <version>, the last one was $OLD"; exit 2;; esac
[ "$(printf '%s\n%s\n' "$OLD" "$V" | sort -V | tail -1)" = "$V" ] && [ "$V" != "$OLD" ] || { echo "$V is not newer than $OLD"; exit 2; }
grep -q "^## $V " CHANGES.md || { echo "write what is new in $V in CHANGES.md first"; exit 2; }
export ORIPORT_VERSION="$V" ORIPORT_CODE=$((CODE + 1))
rm -f "$HOME/re/oriDE/spike/hclr/Builds/OriPort.apk"
bash "$HOME/re/oriDE/spike/step6/apk.sh" "v$V"
cp "$HOME/re/oriDE/spike/hclr/Builds/OriPort.apk" "Ori-BF-Port-$V.apk"      # fails here if the build did
echo "$V $ORIPORT_CODE" > VERSION
echo "Ori-BF-Port-$V.apk built. Now: commit, and git tag v$V"
