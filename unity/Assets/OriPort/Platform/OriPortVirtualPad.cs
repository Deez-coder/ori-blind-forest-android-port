// OriPort platform layer. GPL-3.0-or-later.
//
// One virtual Xbox-style controller that the game reads through XboxControllerInput (builder rules put it at
// the top of GetAxis / GetButton). It merges:
//   - the on-screen touch controls (state pushed by the Android side each frame, SetTouchState), and
//   - any real controller (Gamepad.java reads it, SetPadState).
// On Android it is the only source ("Exclusive"); on PC it is merged with the game's own XInput/keyboard path,
// so the touch path can be tested in the editor.
//
// Button and axis numbers are the game's XboxControllerInput.Button / .Axis values.
using System;
using UnityEngine;

public static class OriPortVirtualPad
{
    // XboxControllerInput.Button
    public const int ButtonA = 0, ButtonX = 1, ButtonY = 2, ButtonB = 3, LeftTrigger = 4, RightTrigger = 5,
                     LeftShoulder = 6, RightShoulder = 7, LeftStick = 8, RightStick = 9, Select = 10, Start = 11,
                     ButtonCount = 14;
    // XboxControllerInput.Axis
    public const int LeftStickX = 0, LeftStickY = 1, RightStickX = 2, RightStickY = 3, DpadX = 4, DpadY = 5,
                     AxisCount = 6;
    // Touch state bits: bit n = Button n (0..11); d-pad as bits 16..19.
    public const int TouchDpadUp = 16, TouchDpadDown = 17, TouchDpadLeft = 18, TouchDpadRight = 19;

    public const float TriggerThreshold = 0.5f;

    public static bool Active => true;
    public static bool Exclusive => Application.platform == RuntimePlatform.Android;

    /// <summary>The last input came from a real controller: prompts show its buttons.</summary>
    public static bool GamepadInUse { get; private set; }
    /// <summary>The controller in use was disconnected (until the next controller input).</summary>
    public static bool GamepadLost { get; private set; }
    public static bool AnyPadButton => s_padButtons != 0;

    static int s_touchButtons, s_padButtons;
    static Vector2 s_touchLeft, s_touchRight, s_padLeft, s_padRight;
    static readonly bool[] s_buttons = new bool[ButtonCount];
    static readonly float[] s_axes = new float[AxisCount];
    static int s_frame = -1;
    static bool s_refreshing;

    /// <summary>
    /// Pulled once per frame, the first time the game reads input (the game reads in FixedUpdate, which runs
    /// before Update, so pushing from an Update would always be a frame late). Set by OriPortAndroid.
    /// </summary>
    public static Action PollTouch;

    /// <summary>Touch state: button bits (game numbers, d-pad 16..19); sticks -1..1, y up.</summary>
    public static void SetTouchState(int buttons, Vector2 leftStick, Vector2 rightStick)
    {
        s_touchButtons = buttons;
        s_touchLeft = Vector2.ClampMagnitude(leftStick, 1f);
        s_touchRight = Vector2.ClampMagnitude(rightStick, 1f);
        if (!s_refreshing) s_frame = -1;   // pushed from outside: recombine on next read
    }

    /// <summary>A real controller's state, in the same form.</summary>
    public static void SetPadState(int buttons, Vector2 leftStick, Vector2 rightStick, bool inUse, bool lost)
    {
        s_padButtons = buttons;
        s_padLeft = leftStick;
        s_padRight = rightStick;
        GamepadInUse = inUse;
        GamepadLost = lost;
    }

    public static float GetAxis(int axis)
    {
        Refresh();
        return axis >= 0 && axis < AxisCount ? s_axes[axis] : 0f;
    }

    public static bool GetButton(int button)
    {
        Refresh();
        return button >= 0 && button < ButtonCount && s_buttons[button];
    }

    // Hooks for the IL-patched game DLL (converter `ilpatch`): same logic as the builder's source rules for
    // XboxControllerInput.GetAxis/GetButton. True = answer with `value`; false = fall through to XInput.
    public static bool TryGetAxis(int axis, out float value)
    {
        value = 0f;
        if (!Active) return false;
        value = GetAxis(axis);
        return Exclusive || value != 0f;
    }

    public static bool TryGetButton(int button, out bool pressed)
    {
        pressed = false;
        if (!Active) return false;
        pressed = GetButton(button);
        return Exclusive || pressed;
    }

    /// <summary>The launcher's Vibration switch (controls.ini), set at boot.</summary>
    public static bool VibrationEnabled = true;

    /// <summary>Set by OriPortAndroid: the controller's motors, until the next call.</summary>
    public static Action<float, float> Rumble;

    /// <summary>Rumble from the game (0..1 low/high frequency motors), when it changes.</summary>
    public static void Vibrate(Vector2 magnitude)
    {
        if (!VibrationEnabled) magnitude = Vector2.zero;
        if (Rumble != null) Rumble(Mathf.Clamp01(magnitude.x), Mathf.Clamp01(magnitude.y));
    }

    // Combined once per rendered frame (the game reads from FixedUpdate too, several times a frame).
    internal static void Refresh()
    {
        if (s_frame == Time.frameCount) return;
        s_frame = Time.frameCount;

        if (PollTouch != null)
        {
            s_refreshing = true;
            try { PollTouch(); }
            finally { s_refreshing = false; }
        }

        for (int i = 0; i < ButtonCount; i++) s_buttons[i] = ((s_touchButtons | s_padButtons) & (1 << i)) != 0;
        s_axes[LeftStickX] = s_touchLeft.x;
        s_axes[LeftStickY] = s_touchLeft.y;
        s_axes[RightStickX] = s_touchRight.x;
        s_axes[RightStickY] = s_touchRight.y;
        s_axes[DpadX] = Bit(TouchDpadRight) - Bit(TouchDpadLeft);
        s_axes[DpadY] = Bit(TouchDpadUp) - Bit(TouchDpadDown);
        MaxAxis(LeftStickX, LeftStickY, s_padLeft);
        MaxAxis(RightStickX, RightStickY, s_padRight);
    }

    static float Bit(int bit) => ((s_touchButtons | s_padButtons) & (1 << bit)) != 0 ? 1f : 0f;

    // Takes whichever source is pushed further, per stick, so touch and pad never fight.
    static void MaxAxis(int x, int y, Vector2 v)
    {
        const float deadzone = 0.15f;
        if (v.sqrMagnitude < deadzone * deadzone) return;
        if (v.sqrMagnitude > s_axes[x] * s_axes[x] + s_axes[y] * s_axes[y])
        {
            s_axes[x] = v.x;
            s_axes[y] = v.y;
        }
    }
}
