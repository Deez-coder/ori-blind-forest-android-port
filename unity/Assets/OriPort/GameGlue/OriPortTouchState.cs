// OriPort game glue. GPL-3.0-or-later.
// Tells the touch controls what the game is doing: a menu, the map or play, and which abilities Ori has. Uses the game's
// own types, so it is compiled against the player's game DLL (the phone app ships it as OriPort.Glue.dll, loaded after
// the game's). Bits: TouchControlsView.setUi.
using Game;
using UnityEngine;

public static class OriPortTouchState
{
    const int Menu = 0, Play = 1, Map = 2, Story = 3;
    const int AimBash = 1 << 3, AimBurst = 1 << 4, Charged = 1 << 5, Climbing = 1 << 6, Careful = 1 << 7, Slots = 1 << 20, Nav = 1 << 21, Resume = 1 << 22;
    // TouchLayout's order, from bit 8.
    const int Jump = 1 << 8, Flame = 1 << 9, Bash = 1 << 10, Dash = 1 << 11, Glide = 1 << 12, Charge = 1 << 13, Burst = 1 << 14,
              Stomp = 1 << 15, Soul = 1 << 16, MapButton = 1 << 17, Pause = 1 << 18;

    [RuntimeInitializeOnLoadMethod]
    public static void Install() { OriPortTouchUi.State = Read; OriPortBlocks.Install(); OriPortBadPositions.Install(); OriPortPortals.Install(); OriPortEffects.Install(); OriPortTiles.Install(); }

    static bool s_pausedForPad, s_wasPaused;

    static int Read()
    {
        if (s_icons == null && Time.frameCount >= s_nextLook) { s_nextLook = Time.frameCount + 60; PutIcons(); }
        var machine = GameStateMachine.Instance;
        if (machine == null) return Menu;
        var state = machine.CurrentState;
        bool paused = UI.MainMenuVisible;
        if (paused && !s_wasPaused && Characters.Sein != null && Characters.Sein.Active)
            try { OriPortOnScreen.Log(Characters.Sein.Position); } catch (System.Exception e) { Debug.LogWarning("[OriPort] on screen: " + e.Message); }
        s_wasPaused = paused;
        if (paused)
        {
            if (UI.Menu.ResumeScreenVisible) return Menu | Resume;
            var screen = UI.Menu.CurrentScreen;
            if (screen == MenuScreenManager.Screens.WorldMap) return Map | Nav;
            return Menu | Nav | (screen == MenuScreenManager.Screens.SkillTree ? Careful : 0);
        }
        if (state == GameStateMachine.State.Logos || state == GameStateMachine.State.StartScreen) return Menu;
        if (state == GameStateMachine.State.TitleScreen)
            return Menu | Nav | (SaveSlotsUI.Instance != null && SaveSlotsUI.Instance.IsVisible ? Slots : 0);

        var sein = Characters.Sein;
        if (sein == null || !sein.Active) return Story;
        // As on an Xbox: the controller in use went away, so the game pauses instead of playing on with no controls.
        if (!OriPortVirtualPad.GamepadLost) s_pausedForPad = false;
        else if (!s_pausedForPad) { s_pausedForPad = true; Debug.Log("[OriPort] controller disconnected: pausing"); UI.Menu.ShowResumeScreen(); }
        int ui = Play | Jump | Pause;
        var has = sein.PlayerAbilities;
        var can = sein.Abilities;
        if (has.SpiritFlame.HasAbility || WaitsForFlame(sein)) ui |= Flame;
        // The prologue's Ori has abilities, and 3 energy, switched on that it can't use: real abilities come after the Spirit Flame. Real energy can come
        // before it: a new game starts at 0 and has one cell on the way to Sein.
        bool real = has.SpiritFlame.HasAbility;
        if (real && has.Bash.HasAbility || AtWell()) ui |= Bash;
        if (real && has.Dash.HasAbility) ui |= Dash;
        if (real && (has.ChargeJump.HasAbility || has.ChargeDash.HasAbility)) ui |= Charge;
        if (real && has.Grenade.HasAbility) ui |= Burst;
        if (real && has.Stomp.HasAbility) ui |= Stomp;
        if (sein.Energy != null && sein.Energy.Max > 0f && (real || sein.Energy.Max < 3f)) ui |= Soul;
        if (GameMapUI.Instance != null) ui |= MapButton;

        bool grab = NearGrab(sein);
        if (grab || real && (has.Glide.HasAbility || has.Climb.HasAbility)) ui |= Glide;
        if (grab || !has.Glide.HasAbility || sein.Controller.IsGrabbingWall || has.Climb.HasAbility && can.WallSlide != null && can.WallSlide.IsOnWall) ui |= Climbing;
        if (can.Bash != null && can.Bash.IsBashing) ui |= AimBash;
        else if (can.Grenade != null && can.Grenade.IsAiming) ui |= AimBurst;
        if (can.ChargeJumpCharging != null && can.ChargeJumpCharging.IsCharged) ui |= Charged;
        return ui;
    }

    // The touch buttons' pictures in the game's icon font: each a copy of its A button with another picture, under a letter
    // the font doesn't use (OriPortTouchUi.Icons).
    static TextBoxIconsFontGenerator s_icons;
    static int s_nextLook;
    static void PutIcons()
    {
        var found = Resources.FindObjectsOfTypeAll<TextBoxIconsFontGenerator>();
        if (found.Length == 0 || found[0].BitmapFont == null) return;
        var font = found[0];
        var model = font.FindIcon('e');
        if (model == null || model.Icon == null) return;
        var chars = font.BitmapFont.asciiChars;
        var shelf = new GameObject("OriPort prompt icons");        // inactive, so the models on it are never drawn
        shelf.SetActive(false);
        Object.DontDestroyOnLoad(shelf);
        int put = 0;
        for (int i = 0; i < OriPortTouchUi.Icons.Length; i += 2)
        {
            char letter = OriPortTouchUi.Icons[i][0];
            if (font.FindIcon(letter) != null) continue;
            var picture = OriPortTouchUi.Picture(OriPortTouchUi.Icons[i + 1]);
            if (picture == null) continue;
            var icon = (GameObject)Object.Instantiate(model.Icon);
            icon.name = "touch " + OriPortTouchUi.Icons[i + 1];
            icon.transform.SetParent(shelf.transform, false);
            icon.transform.localScale = model.Icon.transform.localScale * Bigger;
            foreach (var r in icon.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = new Material(r.sharedMaterial) { mainTexture = picture };
            foreach (var f in icon.GetComponentsInChildren<MeshFilter>(true)) if (f.sharedMesh != null) f.sharedMesh = Square(f.sharedMesh.bounds);
            font.Icons.Add(new TextBoxIconsFontGenerator.IconData { Character = letter.ToString(), Icon = icon, Width = model.Width * Bigger });
            var like = chars['e' - '!'];
            chars[letter - '!'] = new CatlikeCoding.TextBox.BitmapFontChar
            {
                id = letter, uMin = like.uMin, uMax = like.uMax, vMin = like.vMin, vMax = like.vMax, xOffset = like.xOffset, yOffset = like.yOffset,
                width = like.width * Bigger, height = like.height, advance = like.advance * Bigger, kerningIds = new int[0], kernings = new float[0],
            };
            put++;
        }
        if (put == 0) { Object.Destroy(shelf); return; }
        s_icons = font;
        OriPortTouchUi.IconsReady = true;
        Debug.Log("[OriPort] prompts: " + put + " touch icons");
    }
    const float Bigger = 1.2f;

    // The game's icons are cut to the shape of its own button picture, which trims ours (the ring and the stick's frame).
    // A whole square, larger because our ring has a margin around it.
    static Mesh Square(Bounds b)
    {
        float h = Mathf.Max(b.extents.x, b.extents.y) * 1.2f;
        Vector3 c = b.center, x = new Vector3(h, 0f, 0f), y = new Vector3(0f, h, 0f);
        return new Mesh
        {
            name = "OriPort icon",
            vertices = new[] { c - x - y, c + x - y, c - x + y, c + x + y },
            uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) },
            colors = new[] { Color.white, Color.white, Color.white, Color.white },
            triangles = new[] { 0, 2, 1, 1, 2, 3 },
        };
    }

    // Finding Sein (sunkenGladesOriRoom) waits for the Spirit Flame button, which Ori doesn't have until then.
    static Object[] s_waits;
    static int s_nextWaits;
    static bool WaitsForFlame(SeinCharacter sein)
    {
        if (s_waits == null || Time.frameCount >= s_nextWaits)
        {
            s_nextWaits = Time.frameCount + 60;
            s_waits = Object.FindObjectsOfType(typeof(ButtonPressedCondition));
        }
        for (int i = 0; i < s_waits.Length; i++)
        {
            var w = s_waits[i] as ButtonPressedCondition;
            if (w != null && w.Button == Core.Input.Button.ButtonX && Vector2.Distance(w.transform.position, sein.Position) < 15f) return true;
        }
        return false;
    }

    static bool AtWell()
    {
        for (int i = 0; i < SavePedestal.All.Count; i++) if (SavePedestal.All[i].IsInside) return true;
        return false;
    }

    // Something Glide/Grab works on that needs no ability: a block, a lever, something to carry.
    static bool NearGrab(SeinCharacter sein)
    {
        var can = sein.Abilities;
        if (can.GrabBlock != null && (can.GrabBlock.InRange || can.GrabBlock.IsGrabbing)) return true;
        if (can.Carry != null && (can.Carry.IsCarrying || can.Carry.IsPickingUp)) return true;
        for (int i = 0; i < Lever.All.Count; i++)
            if (Vector3.Distance(sein.Position, Lever.All[i].Position) < Lever.All[i].Radius) return true;
        if (can.Carry != null)
            for (int i = 0; i < Items.Carryables.Count; i++)
            {
                var c = Items.Carryables[i] as Component;
                if (c != null && Vector3.Distance(c.transform.position, sein.Position) < can.Carry.CarryRange + 2f) return true;
            }
        return false;
    }
}
