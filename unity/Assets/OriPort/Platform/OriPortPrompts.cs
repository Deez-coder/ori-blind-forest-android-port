// OriPort platform layer. GPL-3.0-or-later.
// The game's prompts ("Press [Jump] to jump") show touch buttons instead of Xbox ones while touch is in use.
//
// The game draws a prompt's icon from a letter: "<icon>e</>" is the A button. Touch buttons get letters it doesn't use
// (OriPortTouchState.cs in the glue gives each one its picture); Prompt() puts them in before the game's own parser runs.
using System.IO;
using UnityEngine;

public static class OriPortTouchUi
{
    public delegate int Query();
    /// <summary>What the game is doing, as TouchControlsView.setUi's bits. Set by the glue (OriPortTouchState).</summary>
    public static Query State;
    /// <summary>The glue has put the pictures in: until then prompts stay the game's.</summary>
    public static bool IconsReady;

    /// <summary>Letter, picture (icons/prompts/NAME.png, written by TouchRenderer.java).</summary>
    public static readonly string[] Icons =
    {
        "0", "JUMP", "1", "FLAME", "2", "BASH", "3", "DASH", "4", "GLIDE", "5", "CHARGE", "6", "BURST", "7", "STOMP", "8", "SOUL", "9", "MAP",
        "+", "CLIMB", "=", "PAUSE", ":", "STICK", ";", "BACK", "%", "OK", "&", "COPY", "~", "DELETE", "?", "LEGEND", "!", "FOCUS",
        "(", "LEFT", ")", "RIGHT", "|", "UP", "_", "DOWN",
    };

    static readonly string[] Both =
    {
        "[Jump]", "0", "[SpiritFlame]", "1", "[Listen]", "1", "[StructureInteraction]", "1", "[Bash]", "2", "[Dash]", "3", "[Glide]", "4",
        "[ChargeJumpCharge]", "5", "[LightSpheres]", "6", "[SoulFlame]", "8", "[Rekindle]", "8", "[Map]", "9", "[Grab]", "+", "[Climb]", "+",
        "[PickUp]", "+", "[Inventory]", "=", "[SkillTree]", "=", "[SaveSlotCopy]", "&", "[SaveSlotDelete]", "~", "[MapLegend]", "?", "[MapFocus]", "!",
        "[Up]", "|", "[Down]", "_", "[Left]", "(", "[Right]", ")",
    };
    static readonly string[] InPlay = { "[Start]", "0", "[Accept]", "0", "[Cancel]", "8", "[Stick]", ":" };
    static readonly string[] InMenus = { "[Start]", "%", "[Accept]", "%", "[Cancel]", ";" };

    /// <summary>First thing in MessageParserUtility.ProcessString.</summary>
    public static string Prompt(string s)
    {
        if (!IconsReady || string.IsNullOrEmpty(s) || s.IndexOf('[') < 0 || OriPortVirtualPad.GamepadInUse) return s;
        int mode = State() & 7;   // asked now: a menu that is just opening already counts
        bool menu = mode == 0 || mode == 2;
        s = Put(Put(s, Both), menu ? InMenus : InPlay);
        // Touch does these with swipes and pinches, which need no picture: the words stay.
        return menu ? s.Replace("[Stick] ", "").Replace("[MapZoom] ", "").Replace("[SaveSlotBackup] ", "") : s;
    }
    static string Put(string s, string[] names)
    {
        for (int i = 0; i < names.Length; i += 2)
            if (s.IndexOf(names[i], System.StringComparison.Ordinal) >= 0) s = s.Replace(names[i], "<icon>" + names[i + 1] + "</>");
        return s;
    }

    /// <summary>A touch button's picture, or null (not on a phone, not written yet).</summary>
    public static Texture2D Picture(string name)
    {
        if (OriPortPaths.ConfigDir == null) return null;
        string path = Path.Combine(Path.GetDirectoryName(OriPortPaths.ConfigDir), "icons", "prompts", name + ".png");
        if (!File.Exists(path)) return null;
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = "touch " + name, wrapMode = TextureWrapMode.Clamp };
        if (!t.LoadImage(File.ReadAllBytes(path), true)) return null;
        return t;
    }
}
