#!/bin/sh
# Builds liboriportsteam.so (arm64) for Ori BF Port's Steam Cloud sync, with the Android NDK, and puts it
# where Unity picks it up: unity/Assets/Plugins/Android/arm64-v8a/.
#
#   ./steam/build.sh [path-to-ndk]
#
# The NDK path: the argument, or $ANDROID_NDK_HOME / $ANDROID_NDK_ROOT, or the first one it finds under
# $ANDROID_SDK_ROOT. Needs zlib and liblog, which the NDK provides.

set -e
HERE=$(cd "$(dirname "$0")" && pwd)
REPO=$(cd "$HERE/.." && pwd)
SRC="$HERE/native"
OUT="$REPO/unity/Assets/Plugins/Android/arm64-v8a"

NDK=${1:-${ANDROID_NDK_HOME:-${ANDROID_NDK_ROOT:-}}}
if [ -z "$NDK" ] && [ -n "$ANDROID_SDK_ROOT" ]; then
    for d in "$ANDROID_SDK_ROOT"/ndk/*; do [ -d "$d" ] && NDK=$d; done
fi
[ -d "$NDK/toolchains/llvm/prebuilt" ] || { echo "No NDK found: pass its path as the first argument."; exit 1; }

PREBUILT=$(ls "$NDK/toolchains/llvm/prebuilt" | head -n 1)
CC="$NDK/toolchains/llvm/prebuilt/$PREBUILT/bin/aarch64-linux-android26-clang"
[ -x "$CC" ] || { echo "No arm64 clang in $NDK."; exit 1; }

FLAGS="-std=gnu11 -O2 -fPIC -DNDEBUG -D_REENTRANT -D_GNU_SOURCE -Wall -Wno-unused-parameter -Wno-unused-function -fvisibility=hidden"
INC="-I$SRC -I$SRC/cm"

mkdir -p "$OUT"
"$CC" $FLAGS $INC \
    "$SRC"/cm/native_steamcm.c \
    "$SRC"/cm/native_steamproto.c \
    "$SRC"/cm/native_steamauth.c \
    "$SRC"/cm/native_qr.c \
    "$SRC"/cm/native_sha1.c \
    "$SRC"/cm/native_zip.c \
    "$SRC"/steam_cloud.c \
    "$SRC"/android_steam_jni.c \
    "$SRC"/ori_steam_jni.c \
    "$SRC"/ori_shim.c \
    -shared -o "$OUT/liboriportsteam.so" \
    -lz -llog

echo "built  $OUT/liboriportsteam.so"