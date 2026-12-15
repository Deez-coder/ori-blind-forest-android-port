// OriPort game glue. GPL-3.0-or-later.
// Ginso Tree portals show "anticipation" effects (white specks pouring out, a glow) at both ends while Ori is near one; the portal fades them out when
// Ori leaves. The effects come from the game's object pool and live outside the portal's scene, and the portal only tracks them while it runs:
//   - a checkpoint coming back (a death, loading a save) sends them back to the pool, but the portal keeps pointing at them; the pool can hand the
//     same object to another portal, and the first one then starts and stops an effect somewhere else;
//   - a scene the game keeps in memory is switched off, and its portal stops updating with its effects still showing.
// Testers saw them pouring in places Ori wasn't near. Once a second this keeps the game's own rule: an effect belongs to an awake portal, and one
// that went back to the pool is forgotten, so the portal makes a fresh one next time.
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

public class OriPortPortals : MonoBehaviour
{
    public static void Install()
    {
        var go = new GameObject("OriPort portals");
        DontDestroyOnLoad(go);
        go.AddComponent<OriPortPortals>();
    }

    static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly FieldInfo s_enter = typeof(Portal).GetField("m_anticipationEnterEffect", Private);
    static readonly FieldInfo s_exit = typeof(Portal).GetField("m_anticipationExitEffect", Private);
    static readonly FieldInfo s_enterAnim = typeof(Portal).GetField("m_anticipationEnterEffectAnimator", Private);
    static readonly FieldInfo s_exitAnim = typeof(Portal).GetField("m_anticipationExitEffectAnimator", Private);
    static readonly FieldInfo s_inside = typeof(Portal).GetField("m_wasOriInsideAnticipationZone", Private);

    float m_next;
    int m_lines;
    bool m_failed;
    readonly HashSet<GameObject> m_owned = new HashSet<GameObject>();

    void Update()
    {
        if (m_failed || Time.unscaledTime < m_next) return;
        m_next = Time.unscaledTime + 1f;
        if (s_enter == null || s_exit == null || s_inside == null) { m_failed = true; Debug.LogError("[OriPort] portals: Portal fields not found"); return; }
        try { Look(); }
        catch (System.Exception e) { m_failed = true; Debug.LogError("[OriPort] portals: " + e); }
    }

    void Look()
    {
        var portals = FindObjectsOfType<Portal>(true);
        if (portals.Length == 0) { m_next = Time.unscaledTime + 5f; return; }          // searching every loaded object costs a moment: seldom where there are none
        m_owned.Clear();
        // First the awake portals' effects that are really showing: those must not be taken from them.
        foreach (var p in portals)
            if (p != null && p.isActiveAndEnabled)
                foreach (var f in new[] { s_enter, s_exit })
                {
                    var fx = f.GetValue(p) as GameObject;
                    if (fx != null && fx.activeInHierarchy) m_owned.Add(fx);
                }
        foreach (var p in portals)
        {
            if (p == null) continue;
            bool awake = p.isActiveAndEnabled;
            Check(p, s_enter, s_enterAnim, awake);
            Check(p, s_exit, s_exitAnim, awake);
        }
    }

    void Check(Portal p, FieldInfo field, FieldInfo animator, bool awake)
    {
        var fx = field.GetValue(p) as GameObject;
        if (fx == null) return;
        string why = null;
        if (!fx.activeInHierarchy) why = "went back to the pool";                     // pooled: forget it, the portal makes a new one
        else if (!awake) why = "its portal's scene is switched off";
        else
        {
            // The pool gave it to another portal: it is no longer where this one put it (its own centre, or the other end's).
            Vector3 at = field == s_enter ? p.CenterPosition : p.Other != null ? p.Other.CenterPosition : fx.transform.position;
            if (((Vector2)(fx.transform.position - at)).sqrMagnitude > 1f) { field.SetValue(p, null); if (animator != null) animator.SetValue(p, null); s_inside.SetValue(p, false); Line(p, fx, "now used by another portal"); return; }
        }
        if (why == null) return;
        if (fx.activeInHierarchy && !m_owned.Contains(fx)) InstantiateUtility.Destroy(fx);
        field.SetValue(p, null);
        if (animator != null) animator.SetValue(p, null);
        s_inside.SetValue(p, false);                                                  // so Ori near it again starts a fresh effect
        Line(p, fx, why);
    }

    void Line(Portal p, GameObject fx, string why)
    {
        if (m_lines++ < 40) Debug.Log("[OriPort] portal " + p.name + ": anticipation effect " + fx.name + " dropped, " + why);
    }
}
