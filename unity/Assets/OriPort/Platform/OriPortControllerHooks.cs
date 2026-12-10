// OriPort platform layer. GPL-3.0-or-later.
// The launcher's Vibration switch (controls.ini "vibration"). (Pausing when a controller disconnects needs the game's own
// types: GameGlue/OriPortTouchState.cs.)
using UnityEngine;

public static class OriPortControllerHooks
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init() { OriPortVirtualPad.VibrationEnabled = OriPortSettings.Load("controls.ini").GetOn("vibration", true); }
}
