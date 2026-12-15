// OriPort game glue. GPL-3.0-or-later.
// The launcher's effect switches for slower phones (graphics.ini, read at start; all on unless switched off):
//   water_reflections   the water's mirror picture: the game draws part of the scene a second time for it, every frame water is on the screen;
//   plants_move         grass and leaves bending as Ori and enemies pass: the game compares each moving thing with every plant around. It also
//                       makes the splashes and their sounds (UberInteractionManager);
//   motion_blur         the same as the game's own option, without changing what the player chose there.
// Everything here is the game's own switch for the effect, so nothing else changes.
using UnityEngine;

public class OriPortEffects : MonoBehaviour
{
    static bool s_reflections, s_plants, s_blur;

    public static void Install()
    {
        var ini = OriPortSettings.Load("graphics.ini");
        s_reflections = ini.GetOn("water_reflections", true);
        s_plants = ini.GetOn("plants_move", true);
        s_blur = ini.GetOn("motion_blur", true);
        Debug.Log("[OriPort] effects: water reflections " + On(s_reflections) + ", moving plants " + On(s_plants) + ", motion blur " + On(s_blur));
        if (s_reflections && s_plants && s_blur) return;
        var go = new GameObject("OriPort effects");
        DontDestroyOnLoad(go);
        go.AddComponent<OriPortEffects>();
    }
    static string On(bool b) { return b ? "on" : "off"; }

    float m_next;
    bool m_failed;

    // New areas bring new water and cameras, so look again a few times a second; nothing is written where it is already off.
    void Update()
    {
        if (m_failed || Time.unscaledTime < m_next) return;
        m_next = Time.unscaledTime + 0.25f;
        try
        {
            if (!s_plants && UberInteractionManager.Instance != null && UberInteractionManager.Instance.DoInteractions) UberInteractionManager.Instance.DoInteractions = false;
            if (!s_blur && UberPostProcess.Instance != null && UberPostProcess.Instance.DoMotionBlur) UberPostProcess.Instance.DoMotionBlur = false;
            if (s_reflections) return;
            for (int i = 0; i < UberWaterControl.All.Count; i++)
            {
                var water = UberWaterControl.All[i];
                if (water == null || water.ReflectResolution == 0) continue;
                water.ReflectResolution = 0;
                foreach (var top in water.GetComponentsInChildren<UberWaterTop>(true))
                {
                    var r = top.GetComponent<Renderer>();
                    if (r != null && r.sharedMaterial != null) r.sharedMaterial.SetTexture("_ReflectionTex", Texture2D.blackTexture);     // the shader's own default: adds nothing
                }
            }
        }
        catch (System.Exception e) { m_failed = true; Debug.LogError("[OriPort] effects: " + e); }
    }
}
