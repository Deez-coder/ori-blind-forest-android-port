// OriPort game glue. GPL-3.0-or-later.
// Less memory traffic on phones, same picture. A phone's graphics chip draws in small tiles: when drawing to a texture starts, it first reads the
// texture's old content back from memory, and writes everything back at the end. The game's post-processing paints its full-screen target
// (UberPostProcess.PostTarget, with a depth buffer) completely anew every frame, so last frame's picture and the used-up depth need not be kept.
// That is no loss on a PC, where the game was made. graphics.ini "discard_tiles" = on switches it on: off by default, no gain measured (S24 Ultra, 2026-12-24).
using UnityEngine;

public static class OriPortTiles
{
    static bool s_failed;

    public static void Install()
    {
        bool on = OriPortSettings.Load("graphics.ini").GetOn("discard_tiles", false);
        Debug.Log("[OriPort] old pictures read back: " + (on ? "no" : "yes"));
        if (!on) return;
        Camera.onPreCull += BeforeCamera;
        Camera.onPostRender += AfterCamera;
    }

    // Before the game's camera draws the scene: nothing has touched the target since last frame's picture went to the screen.
    static void BeforeCamera(Camera c)
    {
        if (s_failed) return;
        try
        {
            var post = UberPostProcess.Instance;
            if (post == null || c != post.Camera || post.PostTarget == null || !post.PostTarget.IsCreated()) return;
            post.PostTarget.DiscardContents();
        }
        catch (System.Exception e) { Failed(e); }
    }

    // The interface is the last thing drawn into the target; only its colours are used after that.
    static void AfterCamera(Camera c)
    {
        if (s_failed) return;
        try
        {
            var post = UberPostProcess.Instance;
            var ui = UberUIPostProcess.Instance;
            if (post == null || ui == null || c != ui.Camera || post.PostTarget == null || c.targetTexture != post.PostTarget) return;
            post.PostTarget.DiscardContents(false, true);
        }
        catch (System.Exception e) { Failed(e); }
    }

    static void Failed(System.Exception e)
    {
        s_failed = true;
        Camera.onPreCull -= BeforeCamera;
        Camera.onPostRender -= AfterCamera;
        Debug.LogError("[OriPort] tiles: " + e);
    }
}
