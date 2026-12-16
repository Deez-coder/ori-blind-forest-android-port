#!/bin/sh
# OriPort.Glue.dll: OriPort's own code that uses the game's types (unity/Assets/OriPort/GameGlue), compiled against the
# patched game DLLs. usage: build-glue.sh <patched DLL dir> (writes OriPort.Glue.dll there). The video adapter is left out:
# the converter writes that one into the game DLL.
set -e
D="$1"; R="$(cd "$(dirname "$0")/../.." && pwd)"; E="C:/Program Files/Unity/Hub/Editor/2022.3.62f3/Editor/Data"
CSC="$(ls -d "/c/Program Files/dotnet/sdk/"*/Roslyn/bincore/csc.dll | tail -1)"; M="$E/MonoBleedingEdge/lib/mono/unityaot-linux"; U="$E/Managed/UnityEngine"
W="$(cygpath -m "$R")"; T="$D/glue-ref"; mkdir -p "$T"
for m in CoreModule ParticleSystemModule InputLegacyModule AndroidJNIModule PhysicsModule ImageConversionModule; do set -- "$@" "-r:$U/UnityEngine.$m.dll"; done; shift
# The app's own assembly, for reference only (the app compiles the real one).
dotnet "$(cygpath -m "$CSC")" -nologo -nostdlib -noconfig -t:library -out:"$T/OriPort.Runtime.dll" "-r:$M/mscorlib.dll" "-r:$M/System.dll" "-r:$M/System.Core.dll" "-r:$M/Facades/netstandard.dll" "$@" "$W/unity/Assets/OriPort/Platform/OriPortVirtualPad.cs" "$W/unity/Assets/OriPort/Platform/OriPortPointer.cs" "$W/unity/Assets/OriPort/Platform/OriPortPrompts.cs" "$W/unity/Assets/OriPort/Platform/OriPortPaths.cs" "$W/unity/Assets/OriPort/Platform/OriPortSettings.cs" "$W/unity/Assets/OriPort/Platform/OriPortMark.cs" "$W/unity/Assets/OriPort/Platform/OriPortOnScreen.cs"
dotnet "$(cygpath -m "$CSC")" -nologo -nostdlib -noconfig -t:library -out:"$D/OriPort.Glue.dll" "-r:$M/mscorlib.dll" "-r:$M/System.dll" "-r:$M/System.Core.dll" "-r:$M/Facades/netstandard.dll" "$@" "-r:$T/OriPort.Runtime.dll" "-r:$D/Assembly-CSharp.dll" "-r:$D/Assembly-CSharp-firstpass.dll" "$W/unity/Assets/OriPort/GameGlue/OriPortTouchState.cs" "$W/unity/Assets/OriPort/GameGlue/OriPortBlocks.cs" "$W/unity/Assets/OriPort/GameGlue/OriPortBadPositions.cs" "$W/unity/Assets/OriPort/GameGlue/OriPortPortals.cs" "$W/unity/Assets/OriPort/GameGlue/OriPortEffects.cs" "$W/unity/Assets/OriPort/GameGlue/OriPortTiles.cs" "$W/unity/Assets/OriPort/GameGlue/OriPortBlockMove.cs"
rm -r "$T"
