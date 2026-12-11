// OriPort game glue. GPL-3.0-or-later.
// Things with a rigidbody sometimes get a position that is not a number (cause unknown, docs/knowledge/the-game.md), and a save keeps it. Once a
// second: such a thing goes back to where it was a moment ago, and the log says what it was doing.
using System.Collections.Generic;
using UnityEngine;

public class OriPortBadPositions : MonoBehaviour
{
    public static void Install()
    {
        var go = new GameObject("OriPort bad positions");
        DontDestroyOnLoad(go);
        go.AddComponent<OriPortBadPositions>();
    }

    sealed class Good { public Vector3 Position, Scale; public Quaternion Rotation; public float Time; }

    readonly Dictionary<Rigidbody, Good> m_good = new Dictionary<Rigidbody, Good>();
    readonly List<Rigidbody> m_gone = new List<Rigidbody>();
    float m_next;
    int m_logged;
    bool m_failed;

    void FixedUpdate()
    {
        if (m_failed || Time.unscaledTime < m_next) return;
        m_next = Time.unscaledTime + 1f;
        try { Look(); }
        catch (System.Exception e) { m_failed = true; Debug.LogError("[OriPort] bad positions: " + e); }
    }

    void Look()
    {
        m_gone.Clear();
        foreach (var k in m_good.Keys) if (k == null) m_gone.Add(k);
        for (int i = 0; i < m_gone.Count; i++) m_good.Remove(m_gone[i]);

        var bodies = Object.FindObjectsOfType(typeof(Rigidbody));
        for (int i = 0; i < bodies.Length; i++)
        {
            var body = (Rigidbody)bodies[i];
            var t = body.transform;
            Vector3 p = t.position, s = t.localScale;
            var q = t.rotation;
            if (Fine(p.x + p.y + p.z) && Fine(s.x + s.y + s.z) && Fine(q.x + q.y + q.z + q.w))
            {
                Good now;
                if (!m_good.TryGetValue(body, out now)) m_good[body] = now = new Good();
                now.Position = p; now.Scale = s; now.Rotation = q; now.Time = Time.unscaledTime;
                continue;
            }
            Good g;
            bool known = m_good.TryGetValue(body, out g);
            if (m_logged++ < 20) Debug.LogWarning("[OriPort] bad position: " + Path(t) + " " + body.gameObject.scene.name + ", position " + p + ", rotation " + q + ", scale " + s +
                ", velocity " + body.velocity + ", kinematic " + body.isKinematic + (known ? ", was at " + g.Position.ToString("F2") + " " + (Time.unscaledTime - g.Time).ToString("0.0") + " s ago, put back" : ", never seen good"));
            if (!known) continue;
            t.localScale = g.Scale;
            t.rotation = g.Rotation;
            t.position = g.Position;
            if (!body.isKinematic) { body.velocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            var move = body.GetComponent<PlatformMovement>();
            if (move != null) move.LocalSpeed = Vector2.zero;
        }
    }

    static bool Fine(float f) { return !float.IsNaN(f) && !float.IsInfinity(f); }

    static string Path(Transform t)
    {
        string s = t.name;
        for (var p = t.parent; p != null; p = p.parent) s = p.name + "/" + s;
        return s;
    }
}
