# build.sh: the converter for Android (arm64), in bin/Release/net8.0/linux-bionic-arm64/publish/oriport-converter
cd "$(dirname "$0")"
NDK="${ANDROID_NDK_ROOT:-/c/Program Files/Unity/Hub/Editor/2022.3.62f3/Editor/Data/PlaybackEngines/AndroidPlayer/NDK}"
export PATH="$NDK/toolchains/llvm/prebuilt/windows-x86_64/bin:$PATH"
dotnet publish -c Release -r linux-bionic-arm64 "$@"
