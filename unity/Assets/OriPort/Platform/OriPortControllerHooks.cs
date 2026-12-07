// OriPort platform layer. GPL-3.0-or-later.
// Controller behaviour that needs the game's own types (this file compiles inside the game's assembly):
//   - a gamepad that disconnects while it was in use opens the game's pause screen, as the game does on Xbox
//     (XboxLiveController.OnControllerStateChange -> UI.Menu.ShowResumeScreen), so the player never keeps running
//     with no controls;
//   - the launcher's Vibration switch (controls.ini "vibration").
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public static class OriPortControllerHooks
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init()
    {
        var controls = OriPortSettings.Load("controls.ini");
        OriPortVirtualPad.VibrationEnabled = controls.GetOn("vibration", true);
#if ENABLE_INPUT_SYSTEM
        InputSystem.onDeviceChange += OnDeviceChange;
#endif
    }

#if ENABLE_INPUT_SYSTEM
    static void OnDeviceChange(InputDevice device, InputDeviceChange change)
    {
        if (!(device is Gamepad)) return;
        if (change != InputDeviceChange.Removed && change != InputDeviceChange.Disconnected) return;
        if (!OriPortVirtualPad.GamepadInUse) return;
        Debug.Log($"[OriPort] gamepad disconnected ({device.displayName}): pausing");
        try { Game.UI.Menu.ShowResumeScreen(); }
        catch (System.Exception e) { Debug.LogWarning("[OriPort] could not open the pause screen: " + e.Message); }
    }
#endif
}
