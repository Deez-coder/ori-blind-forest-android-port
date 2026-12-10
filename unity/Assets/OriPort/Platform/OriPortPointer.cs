// OriPort platform layer. GPL-3.0-or-later.
// The finger as the game's mouse, for menus and the map (the game's menus already take a mouse), and what the game tells
// the touch controls. The touch view eats all touches, so Unity's own Input never sees them; the converter's `ilpatch`
// sends the game's mouse reads here. Off Android everything is Unity's own input.
using UnityEngine;

public static class OriPortPointer
{
    const int MouseBit = 1 << 24;          // TouchControlsView.MOUSE

    static int s_buttons;
    static Vector2 s_position = new Vector2(0.5f, 0.5f);
    static float s_wheel, s_wheelRead;
    static bool Touch => Application.platform == RuntimePlatform.Android;

    public static void Set(int buttons, Vector2 position, float wheel) { s_buttons = buttons; s_position = position; s_wheel = wheel; }

    // In place of UnityEngine.Input's.
    // (The game reads the mouse before any button, so this poll is the frame's first: without it a click went to the last place.)
    public static Vector3 MousePosition
    {
        get
        {
            if (!Touch) return Input.mousePosition;
            OriPortVirtualPad.Refresh();
            return new Vector3(s_position.x * Screen.width, s_position.y * Screen.height, 0f);
        }
    }
    public static bool GetKey(KeyCode key) => Touch && key == KeyCode.Mouse0 ? (s_buttons & MouseBit) != 0 : Input.GetKey(key);
    public static bool AnyKey
    {
        get
        {
            if (!Touch) return Input.anyKey;
            OriPortVirtualPad.Refresh();
            return s_buttons != 0 || OriPortVirtualPad.AnyPadButton || Input.anyKey;
        }
    }
    public static float GetAxis(string name)
    {
        if (!Touch || name != "Mouse ScrollWheel") return Input.GetAxis(name);
        float d = s_wheel - s_wheelRead; s_wheelRead = s_wheel;
        return d;
    }
}
